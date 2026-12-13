using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Universalis;

/// <summary>
/// A past-sales client that can be told how many requests one pair may use at most, so a check never sends more than
/// the user's request ceiling or confirmed total (the larger retries come out of that budget). <see cref="UniversalisClient"/>
/// implements it; a check run with a client that does not still sends one request per planned pair.
/// </summary>
public interface IBudgetedHistoryClient
{
    /// <summary>
    /// As <c>IUniversalisClient.GetHistoryAsync</c>, but sends at most <paramref name="maxRequests"/> requests for the pair
    /// (the first one included). A response still at its cap when the budget is used up is returned flagged truncated.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <param name="scope">The scope; its trimmed name is the URL path segment.</param>
    /// <param name="entriesToReturn">The first request's entry cap.</param>
    /// <param name="entriesWithinSeconds">The window length in seconds.</param>
    /// <param name="maxEntriesToReturn">The largest cap a retry may use.</param>
    /// <param name="maxRequests">The most requests this pair may send, at least 1 (a smaller value is treated as 1).</param>
    /// <param name="ct">Cancellation; throws <see cref="OperationCanceledException"/> and is never a failure.</param>
    /// <returns>The parsed response (the last readable one) and the requests it took, or the failure kind.</returns>
    Task<HistoryResult> GetHistoryAsync(
        uint itemId,
        MarketScope scope,
        int entriesToReturn,
        long entriesWithinSeconds,
        int maxEntriesToReturn,
        int maxRequests,
        CancellationToken ct);
}
