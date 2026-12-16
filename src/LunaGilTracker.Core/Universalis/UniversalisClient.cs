using System.Net;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Universalis;

/// <summary>
/// Fetches Universalis aggregated data, per-world listings, past sales and the data-center list over an injected <see cref="IHttpGetter"/> and <see cref="IDelay"/>.
/// Distinct ids in first-seen order, 100 per request, one request at a time, 200 ms (never below the plugin's own floor, see <see cref="UniversalisLimits"/>) between requests of ANY kind
/// (never before the client's first or after its last). Only 429 and 5xx are retried (3 retries, 1/2/4 s); any
/// other status, a timeout or a missing status is not. A failed chunk marks its ids failed and the next
/// chunk still runs. After each chunk the optional callback is awaited before the next request. Cancellation throws <see cref="OperationCanceledException"/> and is never a failure.
/// The response shape is taken from sibling documentation and is UNVERIFIED against the live API.
/// </summary>
public sealed class UniversalisClient : IUniversalisClient, IBudgetedHistoryClient, IRequestAnnouncingClient
{
    private const int ChunkSize = 100;
    private const int MaxRetryLarger = 2;
    private const string ApiBase = "https://universalis.app/api/v2/";
    private const string AggregatedUrl = ApiBase + "aggregated/";
    private const string MultiListingFields = "items.itemID,items.listings.pricePerUnit,items.listings.quantity,items.listings.hq,items.listings.onMannequin,items.listings.worldName,items.listings.worldID,items.listings.lastReviewTime,unresolvedItems";
    private const string SingleListingFields = "itemID,listings.pricePerUnit,listings.quantity,listings.hq,listings.onMannequin,listings.worldName,listings.worldID,listings.lastReviewTime";
    private static readonly TimeSpan DefaultGap = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan[] Backoff = { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4) };

    private readonly IHttpGetter _http;
    private readonly IDelay _delay;
    private readonly IClock _clock;
    private readonly TimeSpan _gap;
    private bool _sentAny;

    /// <summary>Creates the client.</summary>
    /// <param name="http">The HTTP getter.</param>
    /// <param name="delay">The delay used for gaps and back-off.</param>
    /// <param name="clock">The clock stamping each snapshot's CapturedAt.</param>
    public UniversalisClient(IHttpGetter http, IDelay delay, IClock clock)
        : this(http, delay, clock, DefaultGap)
    {
    }

    /// <summary>Creates the client with a chosen gap; a gap shorter than <see cref="UniversalisLimits.MinRequestGap"/> is raised to it.</summary>
    /// <param name="http">The HTTP getter.</param>
    /// <param name="delay">The delay used for gaps and back-off.</param>
    /// <param name="clock">The clock stamping each snapshot's CapturedAt.</param>
    /// <param name="gap">The wish for the wait between requests.</param>
    internal UniversalisClient(IHttpGetter http, IDelay delay, IClock clock, TimeSpan gap)
    {
        _http = http;
        _delay = delay;
        _clock = clock;
        _gap = Floor(gap);
    }

    /// <summary>No wait this client uses is ever shorter than the plugin's request floor.</summary>
    private static TimeSpan Floor(TimeSpan wait) => wait < UniversalisLimits.MinRequestGap ? UniversalisLimits.MinRequestGap : wait;

    /// <summary>The URL path segment of a scope name: trimmed, as <see cref="MarketScope"/> equality trims (sweep F6).</summary>
    private static string PathName(string? name) => (name ?? string.Empty).Trim();

    /// <inheritdoc />
    public Task<FetchResult> GetAggregatedAsync(
        IReadOnlyList<uint> itemIds,
        MarketScope scope,
        uint? homeWorldId,
        Func<FetchResult, CancellationToken, Task>? onChunk,
        IProgress<FetchProgress>? progress,
        CancellationToken ct) =>
        AggregatedAsync(itemIds, scope, homeWorldId, null, onChunk, progress, ct);

    /// <inheritdoc />
    public Task<FetchResult> GetAggregatedAsync(
        IReadOnlyList<uint> itemIds,
        MarketScope scope,
        uint? homeWorldId,
        Action<IReadOnlyList<uint>> onSending,
        Func<FetchResult, CancellationToken, Task>? onChunk,
        IProgress<FetchProgress>? progress,
        CancellationToken ct) =>
        AggregatedAsync(itemIds, scope, homeWorldId, onSending, onChunk, progress, ct);

    /// <inheritdoc />
    public Task<FetchResult> GetListingsAsync(
        IReadOnlyList<uint> itemIds,
        MarketScope dataCenter,
        Action<IReadOnlyList<uint>> onSending,
        Func<FetchResult, CancellationToken, Task>? onChunk,
        IProgress<FetchProgress>? progress,
        CancellationToken ct) =>
        ListingsAsync(itemIds, dataCenter, onSending, onChunk, progress, ct);

    /// <inheritdoc />
    public Task<HistoryResult> GetHistoryAsync(
        uint itemId,
        MarketScope scope,
        int entriesToReturn,
        long entriesWithinSeconds,
        int maxEntriesToReturn,
        CancellationToken ct) =>
        GetHistoryAsync(itemId, scope, entriesToReturn, entriesWithinSeconds, maxEntriesToReturn, int.MaxValue, ct);

    /// <inheritdoc />
    public async Task<HistoryResult> GetHistoryAsync(
        uint itemId,
        MarketScope scope,
        int entriesToReturn,
        long entriesWithinSeconds,
        int maxEntriesToReturn,
        int maxRequests,
        CancellationToken ct)
    {
        var windowStart = _clock.UtcNow - TimeSpan.FromSeconds(entriesWithinSeconds);
        var (first, kind) = await RequestHistoryAsync(itemId, scope, entriesToReturn, entriesWithinSeconds, ct).ConfigureAwait(false);
        if (first is null)
        {
            return new HistoryResult(null, 1, 0, kind);
        }

        // D2: up to MaxRetryLarger larger requests, each doubling the last cap (clamped to the maximum). A larger request that
        // ends Busy fails the whole pair as Busy (D8: Busy stops the check); any other failure keeps the last good response,
        // flagged truncated.
        var current = first.Value;
        var cap = entriesToReturn;
        var retries = 0;
        while (IsCapTruncated(current, cap, windowStart))
        {
            // Sweep F2 (2026-12-12): a larger retry is sent only while the pair's request budget has room (the first request counts).
            if (cap >= maxEntriesToReturn || retries >= MaxRetryLarger || 1 + retries >= maxRequests)
            {
                return new HistoryResult(current.Fetch with { Truncated = true }, 1 + retries, retries, null);
            }

            var larger = (int)Math.Min((long)cap * 2, maxEntriesToReturn);
            retries++;
            var (next, nextKind) = await RequestHistoryAsync(itemId, scope, larger, entriesWithinSeconds, ct).ConfigureAwait(false);
            if (next is null)
            {
                return nextKind == FetchFailureKind.Busy
                    ? new HistoryResult(null, 1 + retries, retries, FetchFailureKind.Busy)
                    : new HistoryResult(current.Fetch with { Truncated = true }, 1 + retries, retries, null);
            }

            current = next.Value;
            cap = larger;
        }

        return new HistoryResult(current.Fetch with { Truncated = false }, 1 + retries, retries, null);
    }

    /// <inheritdoc />
    public Task<FetchResult> GetListingsAsync(
        IReadOnlyList<uint> itemIds,
        MarketScope dataCenter,
        Func<FetchResult, CancellationToken, Task>? onChunk,
        IProgress<FetchProgress>? progress,
        CancellationToken ct) =>
        ListingsAsync(itemIds, dataCenter, null, onChunk, progress, ct);

    /// <inheritdoc />
    public async Task<DataCentersResult> GetDataCentersAsync(CancellationToken ct)
    {
        var (body, kind) = await SendAsync(ApiBase + "data-centers", ct).ConfigureAwait(false);
        if (body is null)
        {
            return new DataCentersResult(Array.Empty<DataCenterInfo>(), kind);
        }

        try
        {
            return new DataCentersResult(DataCentersParser.Parse(body), null);
        }
        catch (FormatException)
        {
            return new DataCentersResult(Array.Empty<DataCenterInfo>(), FetchFailureKind.Format);
        }
    }

    private Task<FetchResult> AggregatedAsync(
        IReadOnlyList<uint> itemIds,
        MarketScope scope,
        uint? homeWorldId,
        Action<IReadOnlyList<uint>>? onSending,
        Func<FetchResult, CancellationToken, Task>? onChunk,
        IProgress<FetchProgress>? progress,
        CancellationToken ct) =>
        RunChunksAsync(
            itemIds,
            chunk => AggregatedUrl + Uri.EscapeDataString(PathName(scope.Name)) + "/" + string.Join(",", chunk),
            (body, chunk) => AggregatedParser.Parse(body, scope, chunk, _clock.UtcNow, homeWorldId),
            onSending,
            onChunk,
            progress,
            ct);

    private Task<FetchResult> ListingsAsync(
        IReadOnlyList<uint> itemIds,
        MarketScope dataCenter,
        Action<IReadOnlyList<uint>>? onSending,
        Func<FetchResult, CancellationToken, Task>? onChunk,
        IProgress<FetchProgress>? progress,
        CancellationToken ct) =>
        RunChunksAsync(
            itemIds,
            chunk => ApiBase + Uri.EscapeDataString(PathName(dataCenter.Name)) + "/" + string.Join(",", chunk)
                + "?entries=0&fields=" + (chunk.Count == 1 ? SingleListingFields : MultiListingFields),
            (body, chunk) => ListingsParser.Parse(body, dataCenter, chunk, _clock.UtcNow),
            onSending,
            onChunk,
            progress,
            ct);

    private async Task<((HistoryFetch Fetch, int RawCount)? Parsed, FetchFailureKind? Kind)> RequestHistoryAsync(
        uint itemId,
        MarketScope scope,
        int cap,
        long withinSeconds,
        CancellationToken ct)
    {
        var url = ApiBase + "history/" + Uri.EscapeDataString(PathName(scope.Name)) + "/" + itemId
            + "?entriesToReturn=" + cap + "&entriesWithin=" + withinSeconds;
        var (body, kind) = await SendAsync(url, ct, gap: UniversalisLimits.HistoryRequestGap).ConfigureAwait(false);
        if (body is null)
        {
            return (null, kind);
        }

        try
        {
            var parsed = HistoryParser.ParseCounted(body, scope.Name, cap, itemId, out var negative);

            // Sweep F1 (2026-12-12): entries were there but none could be read: an unreadable reply, never "no sales", so the pair
            // is not recorded as fetched and is asked again next check. A row skipped for a negative price was read (2026-12-12).
            if (parsed.RawEntryCount > 0 && parsed.Fetch.Sales.Count == 0 && negative == 0)
            {
                return (null, FetchFailureKind.Format);
            }

            return (parsed, null);
        }
        catch (FormatException)
        {
            return (null, FetchFailureKind.Format);
        }
    }

    /// <summary>The response is cut off when it holds exactly the cap and its oldest sale is still inside the window.</summary>
    private static bool IsCapTruncated((HistoryFetch Fetch, int RawCount) parsed, int cap, DateTimeOffset windowStart) =>
        parsed.RawCount >= cap
        && parsed.Fetch.Sales.Count > 0
        && parsed.Fetch.Sales.Min(s => s.SoldAt) >= windowStart;

    /// <summary>
    /// Waits the gap (200 ms, never below <see cref="UniversalisLimits.MinRequestGap"/>) when any request was sent before by this client (whatever its kind), then sends with
    /// the retry rules. Never waits before the client's first request. A <paramref name="gap"/> replaces the client's gap for this request
    /// (past-sales requests pass <see cref="UniversalisLimits.HistoryRequestGap"/>); the floor still applies to it.
    /// </summary>
    private async Task<(string? Body, FetchFailureKind? Kind)> SendAsync(string url, CancellationToken ct, Action? beforeSend = null, TimeSpan? gap = null)
    {
        ct.ThrowIfCancellationRequested();
        if (_sentAny)
        {
            await _delay.Delay(Floor(gap ?? _gap), ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
        }

        _sentAny = true;
        beforeSend?.Invoke();
        return await GetWithRetryAsync(url, ct).ConfigureAwait(false);
    }

    private async Task<FetchResult> RunChunksAsync(
        IReadOnlyList<uint> itemIds,
        Func<IReadOnlyList<uint>, string> urlFor,
        Func<string, IReadOnlyList<uint>, ParsedAggregated> parse,
        Action<IReadOnlyList<uint>>? onSending,
        Func<FetchResult, CancellationToken, Task>? onChunk,
        IProgress<FetchProgress>? progress,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var distinct = new List<uint>();
        var seenIds = new HashSet<uint>();
        foreach (var id in itemIds)
        {
            if (seenIds.Add(id))
            {
                distinct.Add(id);
            }
        }

        var chunks = (distinct.Count + ChunkSize - 1) / ChunkSize;
        var snapshots = new List<PriceSnapshot>();
        var emptyLooks = new List<PriceSnapshot>();
        var failedIds = new List<uint>();
        var requestsFailed = 0;
        FetchFailureKind? failure = null;

        for (var i = 0; i < chunks; i++)
        {
            ct.ThrowIfCancellationRequested();
            var chunk = distinct.GetRange(i * ChunkSize, Math.Min(ChunkSize, distinct.Count - (i * ChunkSize)));
            var (body, kind) = await SendAsync(urlFor(chunk), ct, onSending is null ? null : () => onSending(chunk)).ConfigureAwait(false);
            ParsedAggregated? parsed = null;
            if (body is not null)
            {
                try
                {
                    parsed = parse(body, chunk);
                }
                catch (FormatException)
                {
                    kind = FetchFailureKind.Format;
                }
            }

            FetchResult chunkResult;
            if (parsed is null)
            {
                requestsFailed++;
                failure ??= kind;
                failedIds.AddRange(chunk);
                chunkResult = new FetchResult(Array.Empty<PriceSnapshot>(), chunk, 1, 1, kind);
            }
            else
            {
                snapshots.AddRange(parsed.Snapshots);
                emptyLooks.AddRange(parsed.EmptyLooks);
                failedIds.AddRange(parsed.FailedItemIds);
                chunkResult = new FetchResult(parsed.Snapshots, parsed.FailedItemIds, 1, 0, null) { EmptyLooks = parsed.EmptyLooks };
            }

            if (onChunk is not null)
            {
                await onChunk(chunkResult, ct).ConfigureAwait(false);
            }

            progress?.Report(new FetchProgress(i + 1, chunks));
        }

        return new FetchResult(snapshots, failedIds, chunks, requestsFailed, failure) { EmptyLooks = emptyLooks };
    }

    private async Task<(string? Body, FetchFailureKind? Kind)> GetWithRetryAsync(string url, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                return (await _http.GetStringAsync(url, ct).ConfigureAwait(false), null);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                return (null, FetchFailureKind.Timeout);
            }
            catch (HttpRequestException ex)
            {
                var status = ex.StatusCode;
                if (status is null)
                {
                    return (null, FetchFailureKind.Timeout);
                }

                var retryable = status == HttpStatusCode.TooManyRequests || (int)status >= 500;
                if (!retryable)
                {
                    return (null, FetchFailureKind.Refused);
                }

                if (attempt >= Backoff.Length)
                {
                    return (null, FetchFailureKind.Busy);
                }

                await _delay.Delay(Floor(Backoff[attempt]), ct).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                return (null, FetchFailureKind.Timeout);
            }
        }
    }
}
