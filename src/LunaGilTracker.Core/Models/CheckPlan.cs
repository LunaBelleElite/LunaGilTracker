namespace LunaGilTracker.Core.Models;

/// <summary>The items to fetch in one scope.</summary>
/// <param name="Scope">The scope to ask in.</param>
/// <param name="ItemIds">Distinct item ids, in watch-list order.</param>
/// <param name="RequestCount">Requests needed: ceil(n/100), 0 for none.</param>
public sealed record ScopeFetch(MarketScope Scope, IReadOnlyList<uint> ItemIds, int RequestCount);

/// <summary>An item whose cached data is still fresh.</summary>
/// <param name="Scope">The scope.</param>
/// <param name="ItemId">The item.</param>
/// <param name="Age">How old the newest Universalis snapshot is.</param>
public sealed record FreshItem(MarketScope Scope, uint ItemId, TimeSpan Age);

/// <summary>What a check-in would do, computed without touching the network.</summary>
/// <param name="ToFetch">Per-scope fetch lists.</param>
/// <param name="Fresh">Items skipped because they are fresh.</param>
/// <param name="RequestCount">Total requests across scopes.</param>
public sealed record CheckPlan(
    IReadOnlyList<ScopeFetch> ToFetch,
    IReadOnlyList<FreshItem> Fresh,
    int RequestCount);
