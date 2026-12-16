using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Backfill;

/// <summary>
/// One watched entry as the backfill planner sees it: an item in a scope, whether it is tracked
/// across worlds, and whether the 15-minute wait already covers it.
/// </summary>
/// <param name="ItemId">The item id.</param>
/// <param name="Scope">The entry's own scope.</param>
/// <param name="CrossWorld">Whether the entry's past sales are asked in every reach data center (no caller sets it since 1.11.0.0, which ignores the cross-world choices; listings are planned for every item whatever it says).</param>
/// <param name="IsFresh">True when the cache rule says this (scope, item) needs no fetch.</param>
public sealed record BackfillItem(uint ItemId, MarketScope Scope, bool CrossWorld, bool IsFresh);

/// <summary>Identifies one (scope, item) pair for the per-pair lookups the planner is given.</summary>
/// <param name="Scope">The scope; a data center for cross-world pairs.</param>
/// <param name="ItemId">The item id.</param>
public readonly record struct HistoryPairKey(MarketScope Scope, uint ItemId);

/// <summary>One planned past-sales request: a single item in a single scope.</summary>
/// <param name="ItemId">The item id.</param>
/// <param name="Scope">The scope to ask in: a Universalis data center, or the entry's own scope.</param>
/// <param name="EntriesWithin">The <c>entriesWithin</c> value at plan time, in seconds: the plan's estimate. The value actually sent is re-computed when the request goes out (<c>BackfillPlanner.EntriesWithinAt</c>).</param>
/// <param name="EntriesToReturn">The <c>entriesToReturn</c> cap.</param>
/// <param name="Incremental">True when the window starts at the last fetch rather than covering the full history window.</param>
public sealed record HistoryRequest(uint ItemId, MarketScope Scope, int EntriesWithin, int EntriesToReturn, bool Incremental);

/// <summary>One planned listings request: up to 100 items on one data center.</summary>
/// <param name="DataCenter">The Universalis data-center name.</param>
/// <param name="ItemIds">The item ids in the chunk, in watch-list order.</param>
public sealed record ListingChunk(string DataCenter, IReadOnlyList<uint> ItemIds);

/// <summary>
/// Everything one Check would send beyond what <c>CheckPlan</c> already holds, computed without the
/// network (design v0.3 D2 and D8). Order of use: data-center list, aggregated, listings, past sales.
/// </summary>
public sealed record BackfillPlan
{
    /// <summary>Distinct items the check fetches.</summary>
    public int ItemsToCheck { get; init; }

    /// <summary>Distinct items skipped because every one of their entries is fresh.</summary>
    public int FreshItems { get; init; }

    /// <summary>Aggregated (price) requests, as <c>CheckPlan</c> counts them.</summary>
    public int AggregatedRequests { get; init; }

    /// <summary>1 when the data-center list must be fetched (needed and not cached), else 0.</summary>
    public int DataCenterListRequests { get; init; }

    /// <summary>The listings requests, grouped by data center in reach order.</summary>
    public IReadOnlyList<ListingChunk> ListingChunks { get; init; } = Array.Empty<ListingChunk>();

    /// <summary>The past-sales requests, item by item, in reach order within an item.</summary>
    public IReadOnlyList<HistoryRequest> HistoryRequests { get; init; } = Array.Empty<HistoryRequest>();

    /// <summary>True when cross-world items exist but the reach has no data center, so no cross-world request was planned.</summary>
    public bool CrossWorldSkippedNoReach { get; init; }

    /// <summary>Listings requests planned.</summary>
    public int ListingRequests => ListingChunks.Count;

    /// <summary>Past-sales requests planned.</summary>
    public int HistoryRequestCount => HistoryRequests.Count;

    /// <summary>All requests the plan would send.</summary>
    public int TotalRequests => AggregatedRequests + DataCenterListRequests + ListingRequests + HistoryRequestCount;

    /// <summary>The per-kind counts, keyed by the kind names (<c>Aggregated</c>, <c>DataCenters</c>, <c>Listings</c>, <c>History</c>).</summary>
    public IReadOnlyDictionary<string, int> RequestsByKind => new Dictionary<string, int>
    {
        ["Aggregated"] = AggregatedRequests,
        ["DataCenters"] = DataCenterListRequests,
        ["Listings"] = ListingRequests,
        ["History"] = HistoryRequestCount,
    };
}
