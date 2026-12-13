using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Abstractions;

/// <summary>Fetches aggregated market data from Universalis.</summary>
public interface IUniversalisClient
{
    /// <summary>
    /// Fetches aggregated data for items in one scope, 100 ids per request, one request at a time.
    /// </summary>
    /// <param name="itemIds">The item ids; duplicates are dropped, first-seen order kept.</param>
    /// <param name="scope">The scope; its name is the URL path segment and its kind decides which figure is MinListing.</param>
    /// <param name="homeWorldId">Home world id used for DataTime, or null for the newest upload time.</param>
    /// <param name="onChunk">
    /// Optional. Awaited after EACH chunk completes, successful or failed, with that chunk's own result
    /// (its snapshots, its failed ids, its failure kind), strictly in order and before the next request is
    /// sent. It is not called for a chunk that was cancelled while in flight. An exception from it propagates
    /// and no further chunk is requested.
    /// </param>
    /// <param name="progress">Optional progress sink; one report per chunk, after that chunk's callback.</param>
    /// <param name="ct">Cancellation; throws <see cref="OperationCanceledException"/> and is never a failure.</param>
    /// <returns>The aggregate of all chunks: what came back and what did not.</returns>
    Task<FetchResult> GetAggregatedAsync(
        IReadOnlyList<uint> itemIds,
        MarketScope scope,
        uint? homeWorldId,
        Func<FetchResult, CancellationToken, Task>? onChunk,
        IProgress<FetchProgress>? progress,
        CancellationToken ct);

    /// <summary>
    /// Fetches past sales for ONE item in one scope (a data-center or world name), one request at a time.
    /// When a response has exactly as many entries as its cap and its oldest is still inside the window,
    /// asks again with twice that cap, never above <paramref name="maxEntriesToReturn"/>: at most 2
    /// retry-larger requests, so at most 3 requests per call, and none once the cap is already the maximum.
    /// A response still at its cap after the last allowed retry is returned with <c>Truncated</c> set.
    /// A larger request that ends Busy (429 or 5xx after its retries) fails the whole call as
    /// <see cref="FetchFailureKind.Busy"/> with no fetch, so the caller stops sending (design v0.3 D8);
    /// a larger request that fails any other way keeps the last good response, flagged truncated, with no
    /// failure. Buyer names are never read.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <param name="scope">The scope; its name is the URL path segment.</param>
    /// <param name="entriesToReturn">The first request's entry cap.</param>
    /// <param name="entriesWithinSeconds">The window length in seconds.</param>
    /// <param name="maxEntriesToReturn">The largest cap a retry may use.</param>
    /// <param name="ct">Cancellation; throws <see cref="OperationCanceledException"/> and is never a failure.</param>
    /// <returns>
    /// The parsed response (the last readable one) and the requests it took (1 to 3; <c>RetryLargerSent</c> is 0 to 2),
    /// or the failure kind.
    /// </returns>
    Task<HistoryResult> GetHistoryAsync(
        uint itemId,
        MarketScope scope,
        int entriesToReturn,
        long entriesWithinSeconds,
        int maxEntriesToReturn,
        CancellationToken ct);

    /// <summary>
    /// Fetches the lowest listing per world and quality for items in one data center, 100 ids per request,
    /// one request at a time. Each snapshot is a <c>UniversalisListings</c> snapshot for its world.
    /// </summary>
    /// <param name="itemIds">The item ids; duplicates are dropped, first-seen order kept.</param>
    /// <param name="dataCenter">The Universalis data center; its name is the URL path segment.</param>
    /// <param name="onChunk">Optional; awaited after each chunk, in order, before the next request (as <see cref="GetAggregatedAsync"/>).</param>
    /// <param name="progress">Optional progress sink; one report per chunk.</param>
    /// <param name="ct">Cancellation; throws <see cref="OperationCanceledException"/> and is never a failure.</param>
    /// <returns>The aggregate of all chunks.</returns>
    Task<FetchResult> GetListingsAsync(
        IReadOnlyList<uint> itemIds,
        MarketScope dataCenter,
        Func<FetchResult, CancellationToken, Task>? onChunk,
        IProgress<FetchProgress>? progress,
        CancellationToken ct);

    /// <summary>Fetches Universalis's list of data centers and their world ids.</summary>
    /// <param name="ct">Cancellation; throws <see cref="OperationCanceledException"/> and is never a failure.</param>
    /// <returns>The list, or empty with the failure kind.</returns>
    Task<DataCentersResult> GetDataCentersAsync(CancellationToken ct);
}
