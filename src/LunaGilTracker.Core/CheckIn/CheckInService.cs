using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Backfill;
using LunaGilTracker.Core.Cache;
using LunaGilTracker.Core.History;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Scope;
using LunaGilTracker.Core.Universalis;
using LunaGilTracker.Core.WatchList;

namespace LunaGilTracker.Core.CheckIn;

/// <summary>A history write that did not complete as <see cref="HistoryWriteOutcome.Written"/>.</summary>
/// <param name="Scope">The scope.</param>
/// <param name="ItemId">The item.</param>
/// <param name="Outcome">The writer's outcome, or null when the write threw.</param>
/// <param name="Error">The exception message when the write threw, else null.</param>
public sealed record WriteProblem(MarketScope Scope, uint ItemId, HistoryWriteOutcome? Outcome, string? Error);

/// <summary>What a check-in did.</summary>
/// <param name="Plan">The plan it followed.</param>
/// <param name="ItemsRequested">Items the plan asked Universalis for.</param>
/// <param name="ItemsFresh">Items skipped as fresh.</param>
/// <param name="RequestsPlanned">Requests the plan needed.</param>
/// <param name="RequestsSent">Requests actually sent.</param>
/// <param name="RequestsFailed">Requests that failed.</param>
/// <param name="ItemsWritten">Items whose history was written.</param>
/// <param name="FailedItems">Items Universalis gave no data for; nothing was written for them.</param>
/// <param name="Failure">The first failure kind seen, or null.</param>
/// <param name="Cancelled">True when the user cancelled.</param>
/// <param name="WriteProblems">Writes that were refused or threw.</param>
public sealed record CheckInSummary(
    CheckPlan Plan,
    int ItemsRequested,
    int ItemsFresh,
    int RequestsPlanned,
    int RequestsSent,
    int RequestsFailed,
    int ItemsWritten,
    IReadOnlyList<(MarketScope Scope, uint ItemId)> FailedItems,
    FetchFailureKind? Failure,
    bool Cancelled,
    IReadOnlyList<WriteProblem> WriteProblems)
{
    /// <summary>The whole plan the run followed (prices, data-center list, listings, past sales); null only for a summary built by hand.</summary>
    public CheckInPlan? FullPlan { get; init; }

    /// <summary>
    /// True when the plan was over the request ceiling and the user had not confirmed that total, so nothing at all was sent.
    /// </summary>
    public bool NotSentOverCeiling { get; init; }

    /// <summary>Data-center list requests sent (0 or 1).</summary>
    public int DataCenterListRequestsSent { get; init; }

    /// <summary>Why the data-center list request failed, or null; on failure cross-world listings and past sales were skipped.</summary>
    public FetchFailureKind? DataCenterListFailure { get; init; }

    /// <summary>Listings requests sent.</summary>
    public int ListingRequestsSent { get; init; }

    /// <summary>Listings requests that failed, by data center and why; nothing was written for them.</summary>
    public IReadOnlyList<(string DataCenter, FetchFailureKind Kind)> ListingFailures { get; init; } =
        Array.Empty<(string DataCenter, FetchFailureKind Kind)>();

    /// <summary>The (data center, item) pairs whose listings request was sent and answered with an entry for the item.</summary>
    public IReadOnlyList<(string DataCenter, uint ItemId)> ListingsSeen { get; init; } = Array.Empty<(string DataCenter, uint ItemId)>();

    /// <summary>Past-sales requests sent, larger retries included (a 429 or 5xx retry is not counted again).</summary>
    public int HistoryRequestsSent { get; init; }

    /// <summary>How many of <see cref="HistoryRequestsSent"/> were larger retries.</summary>
    public int RetryLargerSent { get; init; }

    /// <summary>Past-sales pairs whose every world file was written (their backfill state was updated).</summary>
    public int HistoryPairsWritten { get; init; }

    /// <summary>The past-sales pairs the run actually attempted (a request was sent), in plan order; pairs skipped after a failed list fetch or for an item with no market data are not here.</summary>
    public IReadOnlyList<HistoryPairKey> HistoryPairsAttempted { get; init; } = Array.Empty<HistoryPairKey>();

    /// <summary>Past-sales pairs whose request failed, and why; nothing was written and their state was left as it was.</summary>
    public IReadOnlyList<(HistoryPairKey Pair, FetchFailureKind Kind)> HistoryFailures { get; init; } =
        Array.Empty<(HistoryPairKey Pair, FetchFailureKind Kind)>();

    /// <summary>Past-sales pairs still at the cap after the larger retries, and the first UTC day they cover.</summary>
    public IReadOnlyList<(HistoryPairKey Pair, DateOnly CoveredFrom)> Truncations { get; init; } =
        Array.Empty<(HistoryPairKey Pair, DateOnly CoveredFrom)>();

    /// <summary>True when a request ended busy after its retries, so the remaining listings and past-sales requests were not sent.</summary>
    public bool StoppedBusy { get; init; }

    /// <summary>
    /// True when the plan had no travel reach yet (<see cref="CheckInPlan.ReachUnknown"/>), the data-center list arrived during
    /// this check, and the re-planned total (the list request already sent included) was over the request ceiling and not
    /// covered by the user's confirmed total: no cross-world listings or past sales were sent, and the next check sends them.
    /// </summary>
    public bool CrossWorldDeferred { get; init; }

    /// <summary>
    /// The plan the run switched to after the data-center list arrived during this check (built with the real travel reach),
    /// when it fitted the ceiling; null when no re-plan was made or it was deferred. <see cref="FullPlan"/> stays the plan that
    /// was shown before sending. Its own data-center list count is 0 (the list was already fetched).
    /// </summary>
    public CheckInPlan? ReplannedWithReach { get; init; }

    /// <summary>(Scope, item) pairs whose scope has no name: nothing was asked for them ("scope name missing").</summary>
    public IReadOnlyList<(MarketScope Scope, uint ItemId)> ScopeNameMissing { get; init; } = Array.Empty<(MarketScope Scope, uint ItemId)>();

    /// <summary>Items whose past sales were written for every request sent for them.</summary>
    public int HistoryItemsWritten { get; init; }

    /// <summary>Every request sent: prices, the data-center list, listings and past sales.</summary>
    public int TotalRequestsSent => RequestsSent + DataCenterListRequestsSent + ListingRequestsSent + HistoryRequestsSent;
}

/// <summary>
/// Plans a check-in with <see cref="CacheEvaluator"/>, fetches each scope through <see cref="IUniversalisClient"/>, and writes
/// each chunk as it returns (so a cancel or a later failure loses nothing already fetched). Items Universalis gave no data for
/// write nothing. A write the store refuses (newer format) or that throws is reported in the summary, never swallowed, and the
/// item stays due because the newest-stamp index is only updated by a write that succeeded. A caller must not start a second
/// run while one is going.
/// </summary>
/// <remarks>
/// With <see cref="CheckInBackfillOptions"/> (design v0.3 D8) a run also fetches, in this order around the aggregated phase:
/// the data-center list first (when the plan has it), then listings per data center and past sales per (item, scope). The
/// plan's travel reach comes from the last data-center list this service saw. A check that has never seen one plans no
/// cross-world request (<see cref="CheckInPlan.ReachUnknown"/>); when its list request succeeds, the run re-plans with the
/// real reach before the price phase and follows that plan if its total (the list request included) fits the request
/// ceiling or the user's confirmed total, and otherwise sends only what was planned and reports
/// <see cref="CheckInSummary.CrossWorldDeferred"/>. Each past-sales request's <c>entriesWithin</c> is computed when it goes
/// out (<see cref="BackfillPlanner.EntriesWithinAt"/>). A newer-format backfill state is never written.
/// </remarks>
public sealed class CheckInService
{
    private readonly IUniversalisClient _client;
    private readonly HistoryWriter _writer;
    private readonly IHistoryFileGuard? _guard;
    private readonly NewestStampIndex _index;
    private readonly IClock _clock;
    private readonly Func<RuleSettings> _settings;
    private readonly Func<uint?> _homeWorldId;
    private readonly CheckInBackfillOptions? _backfill;
    private readonly IHistoryFileGuard? _backfillGuard;
    private IReadOnlyList<DataCenterInfo>? _knownList;
    private DateTimeOffset _knownListAt;
    private int _listFetches;
    // What was asked for lately, whether or not anything came back (a failed or busy request starts the wait too).
    private readonly AskBook _asks;
    private FetchFailureKind? _listFailure;
    // The past-sales record last read or saved; immutable and swapped whole, so the draw thread reads it without a lock.
    private volatile BackfillState _record = BackfillState.Empty;

    /// <summary>
    /// The last non-empty data-center list this service fetched, whatever its age, or null when it has fetched none.
    /// Read-only and never asks Universalis: it is the list the plan's travel reach is built from.
    /// </summary>
    public IReadOnlyList<DataCenterInfo>? LastKnownDataCenters => _knownList;

    /// <summary>Creates the service.</summary>
    /// <param name="client">The Universalis client.</param>
    /// <param name="writer">The history writer.</param>
    /// <param name="guard">The file guard, or null for a store with no file-safety side.</param>
    /// <param name="index">The newest-stamp index, updated after each write.</param>
    /// <param name="clock">The clock used to judge how long ago an item was asked for.</param>
    /// <param name="settings">Supplies the current settings.</param>
    /// <param name="homeWorldId">
    /// Supplies the home world id, or null when unknown. Used for a world entry's DataTime only when there is no world list
    /// (no <paramref name="backfill"/> world data); otherwise each world entry's own world id is resolved from that list.
    /// </param>
    /// <param name="backfill">What the listings and past-sales phases need, or null for prices only (v0.1 behaviour).</param>
    /// <param name="askStore">Where recent requests are remembered across a restart, or null for this session only.</param>
    /// <exception cref="ArgumentException">Backfill options were given but neither <paramref name="guard"/> nor their store is a file guard.</exception>
    public CheckInService(
        IUniversalisClient client,
        HistoryWriter writer,
        IHistoryFileGuard? guard,
        NewestStampIndex index,
        IClock clock,
        Func<RuleSettings> settings,
        Func<uint?> homeWorldId,
        CheckInBackfillOptions? backfill = null,
        IAskStore? askStore = null)
    {
        _client = client;
        _writer = writer;
        _guard = guard;
        _index = index;
        _clock = clock;
        _settings = settings;
        _homeWorldId = homeWorldId;
        _backfill = backfill;
        _asks = new AskBook(clock, askStore);
        if (backfill is not null)
        {
            _backfillGuard = guard ?? backfill.Store as IHistoryFileGuard
                ?? throw new ArgumentException("Past sales are written through a file guard; the store is not one and none was given.", nameof(backfill));
        }

        DataCenterList = new DataCenterCache(clock, FetchDataCentersAsync);
    }

    /// <summary>
    /// The 6-hour data-center list cache this service plans with. Share it (for example with the scope picker): every list it
    /// fetches is remembered here as the travel reach for the next plan.
    /// </summary>
    public DataCenterCache DataCenterList { get; }

    /// <summary>
    /// Plans a whole check without sending anything: prices, then the data-center list, listings and past sales,
    /// and the limiter's verdict. Reads the backfill state (a corrupt state document is set aside, as the codec asks);
    /// writes nothing else.
    /// </summary>
    /// <param name="entries">The watch entries.</param>
    /// <returns>The plan and its limiter verdict.</returns>
    public CheckInPlan PlanCheck(IReadOnlyList<WatchEntry> entries) =>
        BuildPlan(entries, LiveWorld()).Plan;

    /// <summary>
    /// The first day the last full download of past sales covered for this world and item, from the past-sales record this
    /// service last read or saved; null when there is none. Reads nothing.
    /// </summary>
    /// <param name="world">The world name.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The day, or null.</returns>
    public DateOnly? CoveredSince(string world, uint itemId) => _record.CoveredSince(world, itemId);

    /// <summary>When this scope and item was last looked up and stored, or null.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The time.</returns>
    public DateTimeOffset? LastStored(MarketScope scope, uint itemId) => _index.Find(scope, itemId);

    /// <summary>Plans a check-in without touching the network or the store.</summary>
    /// <param name="entries">The watch entries.</param>
    /// <returns>The plan.</returns>
    public CheckPlan Plan(IReadOnlyList<WatchEntry> entries)
    {
        var now = _clock.UtcNow;
        return CacheEvaluator.Plan(entries, _asks.Stored(_index.Newest, now), now, _asks.Times(now));
    }

    /// <summary>Runs a check-in with no confirmation. A cancel is reported in the summary, not thrown.</summary>
    /// <param name="entries">The watch entries.</param>
    /// <param name="progress">Progress over the whole plan (requests done of requests planned).</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The summary.</returns>
    public Task<CheckInSummary> RunAsync(
        IReadOnlyList<WatchEntry> entries,
        IProgress<FetchProgress>? progress,
        CancellationToken ct) =>
        RunAsync(entries, CheckConfirmation.None, progress is null ? null : new PlainProgress(progress), ct);

    /// <summary>
    /// Runs a whole check in order: the data-center list (when the plan has it), aggregated prices exactly as v0.1, then
    /// listings per data center and past sales per (item, scope), each response written before the next request. Never
    /// sends more requests than the request ceiling, or than the confirmed total when that is larger: <see cref="PlanCheck"/>
    /// counts one request per past-sales pair, and the larger retries a capped pair wants come only out of what that budget
    /// has left after every still-planned request (a refused retry leaves the pair flagged truncated). An over-ceiling plan
    /// sends nothing unless <paramref name="confirmation"/> confirms at least its total. A 429 or 5xx back-off retry inside one request is
    /// not counted again. A cancel is reported in the summary, not thrown.
    /// </summary>
    /// <param name="entries">The watch entries.</param>
    /// <param name="confirmation">The user's answers to the over-ceiling prompt.</param>
    /// <param name="progress">Progress over the whole plan, with the phase, item and data center.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The summary.</returns>
    public Task<CheckInSummary> RunAsync(
        IReadOnlyList<WatchEntry> entries,
        CheckConfirmation confirmation,
        IProgress<CheckProgress>? progress,
        CancellationToken ct) =>
        RunAsync(entries, confirmation, progress, null, ct);

    /// <summary>Takes a <see cref="WorldSnapshot"/> of the world data and the home world id now, on the calling thread.</summary>
    /// <returns>The snapshot to pass to a run.</returns>
    public WorldSnapshot SnapshotWorld() => WorldSnapshot.Take(_backfill?.World, _homeWorldId());

    /// <summary>
    /// As <see cref="RunAsync(IReadOnlyList{WatchEntry}, CheckConfirmation, IProgress{CheckProgress}?, CancellationToken)"/>,
    /// with world data taken beforehand on the caller's thread.
    /// </summary>
    /// <param name="entries">The watch entries.</param>
    /// <param name="confirmation">The user's answers to the over-ceiling prompt.</param>
    /// <param name="progress">Progress over the whole plan, with the phase, item and data center.</param>
    /// <param name="world">The world data for the whole run, or null to read the live source.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The summary.</returns>
    public async Task<CheckInSummary> RunAsync(
        IReadOnlyList<WatchEntry> entries,
        CheckConfirmation confirmation,
        IProgress<CheckProgress>? progress,
        WorldSnapshot? world,
        CancellationToken ct)
    {
        // Sweep P2 (2026-12-12): with a snapshot, every world read of this run comes from it, never from the live source.
        var worldRead = world is null ? LiveWorld() : FromSnapshot(world);
        var ctx = BuildPlan(entries, worldRead);
        var full = ctx.Plan;
        var plan = full.Check;
        var run = new RunState(full.Backfill.TotalRequests, progress);

        if (full.NeedsConfirmation && !(confirmation.ConfirmedRequests >= full.Verdict.Total))
        {
            return Summarize(ctx, run) with { NotSentOverCeiling = true };
        }

        try
        {
            ct.ThrowIfCancellationRequested();
            var crossOk = await DataCenterPhaseAsync(full, run, ct).ConfigureAwait(false);
            var work = ctx;
            if (crossOk && full.ReachUnknown && _knownList is not null)
            {
                // Review R9: the list arrived in this check, so plan again with the real reach. The price plan is kept as is
                // (nothing has been sent for it yet). The list request already sent counts toward the ceiling.
                var next = BuildPlan(entries, worldRead, plan);
                var total = run.ListSent + next.Plan.Backfill.TotalRequests;
                if (total <= next.Settings.RequestCeiling || confirmation.ConfirmedRequests >= total)
                {
                    work = next;
                    run.Replanned = next.Plan;
                    run.Total = run.Done + next.Plan.Backfill.TotalRequests;
                }
                else
                {
                    run.CrossWorldDeferred = true;
                }
            }

            await AggregatedPhaseAsync(plan, run, worldRead, ct).ConfigureAwait(false);
            if (!run.Busy && crossOk)
            {
                await ListingsPhaseAsync(work.Plan.Backfill, run, worldRead, ct).ConfigureAwait(false);
            }

            if (!run.Busy)
            {
                // Sweep F2 (2026-12-12): never more requests than the ceiling, or the confirmed total when that is larger.
                var budget = Math.Max(work.Settings.RequestCeiling, confirmation.ConfirmedRequests ?? 0);
                await HistoryPhaseAsync(work, crossOk, run, budget, worldRead, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            run.Cancelled = true;
        }

        return Summarize(ctx, run);
    }

    private async Task<bool> DataCenterPhaseAsync(CheckInPlan full, RunState run, CancellationToken ct)
    {
        if (full.Backfill.DataCenterListRequests == 0)
        {
            return true;
        }

        var before = _listFetches;
        var result = await DataCenterList.GetAsync(ct).ConfigureAwait(false);
        run.ListSent += _listFetches - before;
        run.Advance(CheckPhase.DataCenterList, 0, 0, 0, 0);
        if (result.Failure is null && result.DataCenters.Count > 0)
        {
            return true;
        }

        run.ListFailure = result.Failure ?? FetchFailureKind.NoData;
        run.Busy |= result.Failure == FetchFailureKind.Busy;
        return false;
    }

    private async Task AggregatedPhaseAsync(CheckPlan plan, RunState run, WorldRead world, CancellationToken ct)
    {
        foreach (var fetch in plan.ToFetch)
        {
            var scope = fetch.Scope;
            var relay = run.Progress is null ? null : new Relay(run.Progress, run.Done, run.Total);
            var answered = 0;
            var announcing = _client as IRequestAnnouncingClient;
            // The ids of the last request the client said it was sending (announcing clients only).
            IReadOnlyList<uint> sent = Array.Empty<uint>();
            Task Answer(FetchResult chunk, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (announcing is null)
                {
                    MarkAsked(fetch.ItemIds, answered++);
                }
                else
                {
                    // The wait runs from the answer, back-off retries included, not only from the send.
                    _asks.Mark(sent);
                }

                run.Sent += chunk.RequestsSent;
                run.FailedRequests += chunk.RequestsFailed;
                run.Failure ??= chunk.Failure;
                run.Busy |= chunk.Failure == FetchFailureKind.Busy;
                run.FailedItems.AddRange(chunk.FailedItemIds.Select(id => (scope, id)));
                if (chunk.Failure is null)
                {
                    run.NoMarketData.UnionWith(chunk.FailedItemIds);
                }

                run.Written += WriteChunk(chunk, run.Problems);
                return Task.CompletedTask;
            }

            ct.ThrowIfCancellationRequested();
            if (announcing is not null)
            {
                // Each request is marked as it goes out, so one never sent is never marked.
                await announcing.GetAggregatedAsync(
                    fetch.ItemIds,
                    scope,
                    DataTimeWorldId(scope, world),
                    ids =>
                    {
                        sent = ids;
                        _asks.Mark(ids);
                    },
                    Answer,
                    relay,
                    ct).ConfigureAwait(false);
            }
            else
            {
                try
                {
                    await _client.GetAggregatedAsync(
                        fetch.ItemIds,
                        scope,
                        DataTimeWorldId(scope, world),
                        Answer,
                        relay,
                        ct).ConfigureAwait(false);
                }
                catch
                {
                    // The request in flight when the run stopped went out all the same; the ones after it never did.
                    MarkAsked(fetch.ItemIds, answered);
                    throw;
                }
            }

            run.Done += fetch.RequestCount;
        }
    }

    private void MarkAsked(IReadOnlyList<uint> itemIds, int chunk) =>
        _asks.Mark(itemIds.Skip(chunk * CacheEvaluator.ChunkSize).Take(CacheEvaluator.ChunkSize));

    // Review3 R1 (2026-12-11): the world whose upload time is a world entry's DataTime is the entry's own world, found by
    // name in the game's world list (an unknown name gives null: no DataTime, so the rules use CapturedAt). A data-center or
    // region entry has no single world (null; the parser takes each listing's own world, OI-155). With no world list at all the home
    // world id is passed, as v0.1 did; the parser then uses it only when that world is in the response.
    private static uint? DataTimeWorldId(MarketScope scope, WorldRead world)
    {
        if (scope.Kind != ScopeKind.World)
        {
            return null;
        }

        var worlds = world.World?.Worlds;
        if (worlds is null || worlds.Count == 0)
        {
            return world.HomeWorldId();
        }

        var name = scope.Name.Trim();
        return worlds.FirstOrDefault(w => w is not null && string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase))?.Id;
    }

    private async Task ListingsPhaseAsync(BackfillPlan backfill, RunState run, WorldRead world, CancellationToken ct)
    {
        var dataCenters = backfill.ListingChunks.Select(c => c.DataCenter).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var planned in backfill.ListingChunks)
        {
            var dcIndex = dataCenters.FindIndex(d => string.Equals(d, planned.DataCenter, StringComparison.OrdinalIgnoreCase)) + 1;
            var ids = planned.ItemIds.Where(id => !run.NoMarketData.Contains(id)).ToList();
            if (ids.Count == 0)
            {
                run.Done++;
                continue;
            }

            ct.ThrowIfCancellationRequested();
            var announcing = _client as IRequestAnnouncingClient;
            // The ids of the request being answered: announced, or (with no notice) the next hundred in order.
            IReadOnlyList<uint> sent = Array.Empty<uint>();
            var replies = 0;
            Task Answer(FetchResult chunk, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var asked = announcing is not null
                    ? sent
                    : ids.Skip(replies++ * CacheEvaluator.ChunkSize).Take(CacheEvaluator.ChunkSize);
                run.ListingSent += chunk.RequestsSent;
                var reply = chunk;
                if (chunk.Failure is { } kind)
                {
                    run.ListingFailures.Add((planned.DataCenter, kind));
                    run.Busy |= kind == FetchFailureKind.Busy;
                }

                else
                {
                    var answered = asked.Except(chunk.FailedItemIds).ToList();
                    run.ListingsSeen.AddRange(answered.Select(id => (planned.DataCenter, id)));
                    var gone = EmptyLooks(planned.DataCenter, answered, chunk.Snapshots, world, run.Problems);
                    if (gone.Count > 0)
                    {
                        reply = chunk with { Snapshots = chunk.Snapshots.Concat(gone).ToList() };
                    }
                }

                WriteChunk(reply, run.Problems);
                return Task.CompletedTask;
            }

            var dataCenter = new MarketScope(ScopeKind.DataCenter, planned.DataCenter);
            if (announcing is not null)
            {
                await announcing.GetListingsAsync(
                    ids,
                    dataCenter,
                    request =>
                    {
                        sent = request;
                        _asks.Mark(request);
                    },
                    Answer,
                    null,
                    ct).ConfigureAwait(false);
            }
            else
            {
                _asks.Mark(ids);
                await _client.GetListingsAsync(ids, dataCenter, Answer, null, ct).ConfigureAwait(false);
            }

            run.Advance(CheckPhase.Listings, 0, 0, dcIndex, dataCenters.Count);
            if (run.Busy)
            {
                return;
            }
        }
    }

    // The worlds of a data center by the last list and the game's world list; empty when either is missing.
    private IEnumerable<string> WorldsOf(string dataCenter, WorldRead world)
    {
        var worldIds = _knownList?.FirstOrDefault(d => string.Equals(d.Name.Trim(), dataCenter.Trim(), StringComparison.OrdinalIgnoreCase))?.WorldIds;
        var worlds = world.World?.Worlds;
        return worldIds is null || worlds is null
            ? Array.Empty<string>()
            : worlds.Where(w => worldIds.Any(id => id == w.Id)).Select(w => w.Name);
    }

    private IEnumerable<string> WorldsCovered(MarketScope scope, WorldRead world) => scope.Kind switch
    {
        ScopeKind.World => new[] { scope.Name.Trim() },
        ScopeKind.DataCenter => WorldsOf(scope.Name, world),
        _ => Array.Empty<string>(),
    };

    // OI-31: a listings reply leaves out a world or quality with nothing listed. Where the last stored look there had a price,
    // store a look with none, or across worlds would go on showing the old listing. Where nothing was stored, or the last look
    // was already empty, nothing is written.
    private List<PriceSnapshot> EmptyLooks(
        string dataCenter, IReadOnlyList<uint> answered, IReadOnlyList<PriceSnapshot> reply, WorldRead world, List<WriteProblem> problems)
    {
        var looks = new List<PriceSnapshot>();
        if (_backfill is null)
        {
            return looks;
        }

        var listed = reply
            .Select(s => (World: s.Key.Scope.Name.Trim().ToUpperInvariant(), s.Key.ItemId, s.Key.Quality))
            .ToHashSet();
        var now = _clock.UtcNow;
        foreach (var name in WorldsOf(dataCenter, world))
        {
            var scope = new MarketScope(ScopeKind.World, name);
            foreach (var itemId in answered)
            {
                var missing = new[] { Quality.Nq, Quality.Hq }
                    .Where(q => !listed.Contains((name.Trim().ToUpperInvariant(), itemId, q)))
                    .ToList();
                if (missing.Count == 0)
                {
                    continue;
                }

                PriceSnapshot[] stored;
                try
                {
                    stored = _backfill.Store.ReadItem(scope, itemId).OfType<SnapLine>().Select(l => l.Snapshot)
                        .Where(s => s.Source == SnapshotSource.UniversalisListings)
                        .ToArray();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    problems.Add(new WriteProblem(scope, itemId, null, ex.Message));
                    continue;
                }

                looks.AddRange(missing
                    .Where(q => stored.Where(s => s.Key.Quality == q).OrderByDescending(s => s.CapturedAt).FirstOrDefault()?.MinListing is not null)
                    .Select(q => new PriceSnapshot(
                        new PriceKey(scope, itemId, q), SnapshotSource.UniversalisListings, now, null, null, null, null, null, null, 0)));
            }
        }

        return looks;
    }

    private async Task HistoryPhaseAsync(PlanContext ctx, bool crossOk, RunState run, int budget, WorldRead world, CancellationToken ct)
    {
        var requests = ctx.Plan.Backfill.HistoryRequests;
        if (requests.Count == 0 || _backfill is null || _backfillGuard is null)
        {
            return;
        }

        var writer = new BackfillWriter(_writer, _backfill.Store, _backfillGuard);
        var rules = _settings();
        var items = requests.Select(r => r.ItemId).Distinct().ToList();
        var scopesPerItem = requests.GroupBy(r => r.ItemId).ToDictionary(g => g.Key, g => g.Count());
        var seenPerItem = new Dictionary<uint, int>();
        var state = ctx.State;
        for (var i = 0; i < requests.Count; i++)
        {
            var request = requests[i];
            var position = seenPerItem[request.ItemId] = seenPerItem.GetValueOrDefault(request.ItemId) + 1;
            var cross = ctx.IsCrossWorld(request);
            if (run.NoMarketData.Contains(request.ItemId) || (cross && !crossOk))
            {
                run.Done++;
                continue;
            }

            // Sweep F2: what this pair may send is what the budget has left once every later planned request keeps its one. A
            // pair with nothing left is not sent at all (only reachable when a client reports more than the plan expected).
            var sentSoFar = (long)run.Sent + run.ListSent + run.ListingSent + run.HistorySent;
            var allowed = budget - sentSoFar - (requests.Count - 1 - i);
            if (allowed < 1)
            {
                run.Done++;
                continue;
            }

            ct.ThrowIfCancellationRequested();

            run.HistoryAttempted.Add(new HistoryPairKey(request.Scope, request.ItemId));
            _asks.Mark(new[] { request.ItemId });

            // Review R10: the window keeps its planned start; what is sent is counted from now (plus an arrival margin).
            var within = BackfillPlanner.EntriesWithinAt(request, ctx.Now, _clock.UtcNow);
            var result = _client is IBudgetedHistoryClient budgeted
                ? await budgeted.GetHistoryAsync(
                    request.ItemId, request.Scope, request.EntriesToReturn, within, ctx.Settings.MaxEntriesToReturn, (int)Math.Min(allowed, int.MaxValue), ct)
                    .ConfigureAwait(false)
                : await _client.GetHistoryAsync(
                    request.ItemId, request.Scope, request.EntriesToReturn, within, ctx.Settings.MaxEntriesToReturn, ct)
                    .ConfigureAwait(false);
            run.HistorySent += result.RequestsSent;
            run.RetryLarger += result.RetryLargerSent;

            // The response is written whole or not at all: a cancel that arrived while it was running writes none of it.
            ct.ThrowIfCancellationRequested();
            var pair = new HistoryPairKey(request.Scope, request.ItemId);
            if (result.Fetch is null || result.Failure is not null)
            {
                var kind = result.Failure ?? FetchFailureKind.NoData;
                run.HistoryFailures.Add((pair, kind));
                run.Busy |= kind == FetchFailureKind.Busy;
            }
            else
            {
                var options = new SummarizerOptions(
                    _clock.UtcNow,
                    ctx.Now - TimeSpan.FromSeconds(request.EntriesWithin),
                    world.World?.HomeWorldName,
                    rules.FullResolutionDays,
                    OnlyWorldsFor(request));
                var summary = DaySummarizer.Summarize(result.Fetch, options);
                if (summary.CutShort)
                {
                    run.Truncations.Add((pair, summary.CoveredFrom));
                }

                var written = writer.Write(summary, rules);
                foreach (var problem in written.Problems)
                {
                    run.Problems.Add(new WriteProblem(
                        new MarketScope(ScopeKind.World, problem.World), request.ItemId, problem.Outcome, problem.Outcome is null ? problem.Detail : null));
                }

                // Review N1: a truncated incremental fetch keeps the pair's old record, so the days between that record and
                // what this response covered are asked again next time. Review R4: a newer-format state is never written.
                // OI-37: "cut short" is the summarizer's verdict against the planned start, not the client's against the sent one.
                var keepOldRecord = summary.CutShort && request.Incremental;
                if (written.AllWritten)
                {
                    run.PairsWritten++;
                    run.ItemsWithPastSales.Add(request.ItemId);
                    if (_backfill.StateStore is { } store && ctx.StateWritable && !keepOldRecord)
                    {
                        state = state.With(new BackfillPairRecord(request.Scope.Name, request.ItemId, _clock.UtcNow, summary.CoveredFrom));
                        // OI-157: a full download says how far back each world it covers now reaches; an incremental one
                        // adds to what is already covered, so the earlier day stands.
                        foreach (var name in request.Incremental ? Enumerable.Empty<string>() : WorldsCovered(request.Scope, world))
                        {
                            state = state.WithCoverage(new WorldCoverage(name, request.ItemId, summary.CoveredFrom));
                        }

                        if (BackfillStateCodec.Save(store, state))
                        {
                            _record = state;
                        }
                        else
                        {
                            run.Problems.Add(new WriteProblem(request.Scope, request.ItemId, null, "The past-sales record could not be saved."));
                        }
                    }
                }
            }

            run.Advance(CheckPhase.PastSales, items.IndexOf(request.ItemId) + 1, items.Count, position, scopesPerItem[request.ItemId]);
            if (run.Busy)
            {
                return;
            }
        }
    }

    // Cross-world off on a world entry keeps only that world (D4 step 8); a data-center scope (cross-world on, or a
    // data-center entry) keeps every world of the data center.
    private static IReadOnlyCollection<string>? OnlyWorldsFor(HistoryRequest request) =>
        request.Scope.Kind == ScopeKind.World ? new[] { request.Scope.Name } : null;

    private PlanContext BuildPlan(IReadOnlyList<WatchEntry> entries, WorldRead world, CheckPlan? keepCheck = null)
    {
        // Sweep F6 (2026-12-12): an entry whose scope has no name is never planned; it is reported instead.
        var missing = entries.Where(e => string.IsNullOrWhiteSpace(e.Scope.Name)).Select(e => (e.Scope, e.ItemId)).Distinct().ToList();
        if (missing.Count > 0)
        {
            entries = entries.Where(e => !string.IsNullOrWhiteSpace(e.Scope.Name)).ToList();
        }

        var check = keepCheck ?? Plan(entries);
        var now = _clock.UtcNow;
        if (_backfill is null)
        {
            var aggregatedOnly = new BackfillPlan
            {
                AggregatedRequests = check.RequestCount,
                ItemsToCheck = check.ToFetch.SelectMany(f => f.ItemIds).Distinct().Count(),
            };
            var unlimited = new BackfillSettings { RequestCeiling = int.MaxValue };
            return new PlanContext(
                new CheckInPlan(check, aggregatedOnly, RequestLimiter.Evaluate(aggregatedOnly, unlimited)) { ScopeNameMissing = missing },
                BackfillState.Empty, unlimited, now, new HashSet<uint>(), new HashSet<string>(), false);
        }

        var settings = _backfill.Settings();
        var freshKeys = check.Fresh.Select(f => (f.Scope, f.ItemId)).ToHashSet();
        var items = entries
            .Select(e => new BackfillItem(e.ItemId, e.Scope, WatchListService.IsCrossWorld(e, settings.TrackAcrossWorlds), freshKeys.Contains((e.Scope, e.ItemId))))
            .ToList();
        var crossItems = items.Where(i => i.CrossWorld && !i.IsFresh).Select(i => i.ItemId).ToHashSet();

        var notes = new List<string>();
        IReadOnlyList<string> reach = Array.Empty<string>();
        if (crossItems.Count > 0 && _knownList is { } list && world.World is { } info)
        {
            var travel = TravelReachResolver.Resolve(settings.ReachKind, info.HomeWorldId ?? world.HomeWorldId(), info.Worlds);
            notes.AddRange(travel.Notes);
            if (travel.Worlds.Count > 0)
            {
                var map = DataCenterMap.Map(travel.Worlds, list);
                notes.AddRange(map.Notes);
                reach = map.DataCenters.Select(d => d.Name).ToList();
            }
        }

        // As BackfillStateCodec.Load (a corrupt document is set aside), but remembering a newer format: that document counts as
        // no record and is never written over (review R4).
        var state = BackfillState.Empty;
        var stateWritable = true;
        if (_backfill.StateStore is { } store)
        {
            var load = BackfillStateCodec.Decode(store.Read());
            if (load.Status == BackfillStateStatus.Corrupt)
            {
                store.SetAside();
            }

            state = load.State;
            _record = state;
            stateWritable = load.Status != BackfillStateStatus.NewerFormat;
        }

        var lastFetched = new Dictionary<HistoryPairKey, DateTimeOffset>();
        foreach (var record in state.Pairs)
        {
            foreach (var kind in new[] { ScopeKind.World, ScopeKind.DataCenter, ScopeKind.Region })
            {
                lastFetched[new HistoryPairKey(new MarketScope(kind, record.DataCenter), record.ItemId)] = record.LastFetchedAt;
            }
        }

        var backfill = BackfillPlanner.Plan(new BackfillPlanInput
        {
            Items = items,
            AggregatedRequests = check.RequestCount,
            ReachDataCenters = reach,
            Settings = settings,
            // A list that failed or was busy is not asked for again either until its wait is over.
            DataCenterListCached = ListFresh(now) || _asks.Waiting(AskBook.DataCenterListKey),
            Now = now,
            LastFetchedAt = lastFetched,
            StoreSalesPerDay = null,
            HomeAggregatedVelocity = null,
        });

        var full = new CheckInPlan(check, backfill, RequestLimiter.Evaluate(backfill, settings))
        {
            ReachDataCenters = reach,
            ReachUnknown = crossItems.Count > 0 && _knownList is null,
            ReachNotes = notes,
            ScopeNameMissing = missing,
        };
        return new PlanContext(full, state, settings, now, crossItems, reach.ToHashSet(StringComparer.OrdinalIgnoreCase), stateWritable);
    }

    private bool ListFresh(DateTimeOffset now)
    {
        if (_knownList is null)
        {
            return false;
        }

        var age = now - _knownListAt;
        return age >= TimeSpan.Zero && age < DataCenterCache.Life;
    }

    private async Task<DataCentersResult> FetchDataCentersAsync(CancellationToken ct)
    {
        if (_asks.Waiting(AskBook.DataCenterListKey))
        {
            // A list already held is handed out again. With none held (a restart), the answer is empty, and names a failure
            // only when this session saw one.
            return _knownList is { } held
                ? new DataCentersResult(held, null)
                : new DataCentersResult(Array.Empty<DataCenterInfo>(), _listFailure);
        }

        _listFetches++;
        // Marked as it is sent, so the wait follows a success, a failure and a cancel alike.
        _asks.Mark(new[] { AskBook.DataCenterListKey });
        var result = await _client.GetDataCentersAsync(ct).ConfigureAwait(false);
        if (result.Failure is null && result.DataCenters.Count > 0)
        {
            _knownList = result.DataCenters;
            _knownListAt = _clock.UtcNow;
        }
        else
        {
            _listFailure = result.Failure;
        }

        return result;
    }

    private static CheckInSummary Summarize(PlanContext ctx, RunState run)
    {
        var plan = ctx.Plan.Check;
        return new CheckInSummary(
            plan,
            plan.ToFetch.Sum(f => f.ItemIds.Count),
            plan.Fresh.Count,
            plan.RequestCount,
            run.Sent,
            run.FailedRequests,
            run.Written,
            run.FailedItems,
            run.Failure,
            run.Cancelled,
            run.Problems)
        {
            FullPlan = ctx.Plan,
            DataCenterListRequestsSent = run.ListSent,
            DataCenterListFailure = run.ListFailure,
            ListingRequestsSent = run.ListingSent,
            ListingFailures = run.ListingFailures,
            ListingsSeen = run.ListingsSeen,
            HistoryRequestsSent = run.HistorySent,
            RetryLargerSent = run.RetryLarger,
            HistoryPairsWritten = run.PairsWritten,
            HistoryItemsWritten = run.ItemsWithPastSales.Except(run.HistoryFailures.Select(f => f.Pair.ItemId)).Count(),
            HistoryPairsAttempted = run.HistoryAttempted,
            HistoryFailures = run.HistoryFailures,
            Truncations = run.Truncations,
            StoppedBusy = run.Busy,
            CrossWorldDeferred = run.CrossWorldDeferred,
            ReplannedWithReach = run.Replanned,
            ScopeNameMissing = ctx.Plan.ScopeNameMissing,
        };
    }

    private int WriteChunk(FetchResult chunk, List<WriteProblem> problems)
    {
        var settings = _settings();
        var written = 0;
        // OI-160: an empty look is written in the same write as its item's snapshots, and never makes an item count as written.
        var looks = chunk.EmptyLooks.ToLookup(s => (s.Key.Scope, s.Key.ItemId));
        foreach (var group in chunk.Snapshots.GroupBy(s => (s.Key.Scope, s.Key.ItemId)))
        {
            var (scope, itemId) = group.Key;
            var lines = group.Select(s => (HistoryLine)new SnapLine(s)).ToList();
            var itemLooks = looks[group.Key].ToArray();
            IReadOnlyList<HistoryLine> lookLines = Array.Empty<HistoryLine>();
            Func<IReadOnlyList<HistoryLine>, IEnumerable<HistoryLine>>? fromStored = itemLooks.Length == 0
                ? null
                : stored => lookLines = EmptyLooksToWrite(itemLooks, stored);
            try
            {
                var outcome = _guard is null
                    ? _writer.Add(scope, itemId, lines, settings, fromStored: fromStored)
                    : _writer.AddGuarded(_guard, scope, itemId, lines, settings, fromStored: fromStored);
                if (outcome == HistoryWriteOutcome.Written)
                {
                    _index.AddRange(lines.Concat(lookLines));
                    written++;
                }
                else
                {
                    problems.Add(new WriteProblem(scope, itemId, outcome, null));
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                problems.Add(new WriteProblem(scope, itemId, null, ex.Message));
            }
        }

        return written;
    }

    // OI-160: an empty look is written only where the stored series of that quality holds a snapshot with some figure, the
    // only case where it can retire anything. A quality that never had a figure gets no line, so its file reads as before.
    private static IReadOnlyList<HistoryLine> EmptyLooksToWrite(IReadOnlyList<PriceSnapshot> looks, IReadOnlyList<HistoryLine> stored) =>
        looks
            .Where(look => stored.OfType<SnapLine>().Select(l => l.Snapshot).Any(s =>
                s.Key == look.Key
                && s.Source != SnapshotSource.UniversalisListings
                && (s.MinListing is not null || s.MinListingDataCenter is not null || s.MinListingRegion is not null
                    || s.AverageSale is not null || s.SalesPerDay is not null)))
            .Select(look => (HistoryLine)new SnapLine(look))
            .ToArray();

    private WorldRead LiveWorld() => new(_backfill?.World, _homeWorldId);

    private static WorldRead FromSnapshot(WorldSnapshot snapshot) =>
        new(snapshot.HasWorldInfo ? snapshot : null, () => snapshot.HomeWorldIdFallback);

    /// <summary>Where one run reads its world data: the live source and delegate, or a snapshot taken beforehand.</summary>
    private sealed record WorldRead(IWorldInfo? World, Func<uint?> HomeWorldId);

    /// <summary>A plan with what the run needs beside it.</summary>
    private sealed record PlanContext(
        CheckInPlan Plan,
        BackfillState State,
        BackfillSettings Settings,
        DateTimeOffset Now,
        HashSet<uint> CrossItems,
        HashSet<string> Reach,
        bool StateWritable)
    {
        // A past-sales request is cross-world when its item is tracked across worlds and it asks a reach data center.
        public bool IsCrossWorld(HistoryRequest request) =>
            CrossItems.Contains(request.ItemId) && request.Scope.Kind == ScopeKind.DataCenter && Reach.Contains(request.Scope.Name.Trim());
    }

    /// <summary>Everything a run counts, and the progress position over the whole plan.</summary>
    private sealed class RunState
    {
        public RunState(int total, IProgress<CheckProgress>? progress)
        {
            Total = total;
            Progress = progress;
        }

        public int Total { get; set; }

        public CheckInPlan? Replanned { get; set; }

        public bool CrossWorldDeferred { get; set; }

        public IProgress<CheckProgress>? Progress { get; }

        public int Done { get; set; }

        public int Sent { get; set; }

        public int FailedRequests { get; set; }

        public int Written { get; set; }

        public FetchFailureKind? Failure { get; set; }

        public bool Cancelled { get; set; }

        public bool Busy { get; set; }

        public int ListSent { get; set; }

        public FetchFailureKind? ListFailure { get; set; }

        public int ListingSent { get; set; }

        public int HistorySent { get; set; }

        public int RetryLarger { get; set; }

        public int PairsWritten { get; set; }

        public HashSet<uint> ItemsWithPastSales { get; } = new();

        public List<HistoryPairKey> HistoryAttempted { get; } = new();

        public List<(MarketScope Scope, uint ItemId)> FailedItems { get; } = new();

        public HashSet<uint> NoMarketData { get; } = new();

        public List<WriteProblem> Problems { get; } = new();

        public List<(string DataCenter, FetchFailureKind Kind)> ListingFailures { get; } = new();

        public List<(string DataCenter, uint ItemId)> ListingsSeen { get; } = new();

        public List<(HistoryPairKey Pair, FetchFailureKind Kind)> HistoryFailures { get; } = new();

        public List<(HistoryPairKey Pair, DateOnly CoveredFrom)> Truncations { get; } = new();

        public void Advance(CheckPhase phase, int item, int items, int dc, int dcs)
        {
            Done++;
            Progress?.Report(new CheckProgress(Done, Total, phase, item, items, dc, dcs));
        }
    }

    /// <summary>Re-bases one scope's per-request progress onto the whole plan.</summary>
    private sealed class Relay : IProgress<FetchProgress>
    {
        private readonly IProgress<CheckProgress> _inner;
        private readonly int _offset;
        private readonly int _total;

        public Relay(IProgress<CheckProgress> inner, int offset, int total)
        {
            _inner = inner;
            _offset = offset;
            _total = total;
        }

        public void Report(FetchProgress value) =>
            _inner.Report(new CheckProgress(_offset + value.CompletedRequests, _total, CheckPhase.Prices, 0, 0, 0, 0));
    }

    /// <summary>Hands the v0.1 caller plain request counts.</summary>
    private sealed class PlainProgress : IProgress<CheckProgress>
    {
        private readonly IProgress<FetchProgress> _inner;

        public PlainProgress(IProgress<FetchProgress> inner) => _inner = inner;

        public void Report(CheckProgress value) => _inner.Report(new FetchProgress(value.CompletedRequests, value.TotalRequests));
    }
}
