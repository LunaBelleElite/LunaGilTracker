using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Cache;

/// <summary>Which (scope, item) pairs the user forced past the cache window.</summary>
public sealed class ForceSet
{
    private readonly HashSet<(MarketScope Scope, uint ItemId)>? _keys;
    private readonly bool _all;

    private ForceSet(bool all, HashSet<(MarketScope Scope, uint ItemId)>? keys)
    {
        _all = all;
        _keys = keys;
    }

    /// <summary>Nothing forced.</summary>
    public static ForceSet None { get; } = new ForceSet(false, null);

    /// <summary>Everything forced ("check all, ignore the 1-hour wait").</summary>
    public static ForceSet All { get; } = new ForceSet(true, null);

    /// <summary>Forces just the given pairs.</summary>
    /// <param name="keys">The pairs to force.</param>
    /// <returns>The force set.</returns>
    public static ForceSet Of(IEnumerable<(MarketScope Scope, uint ItemId)> keys) =>
        new ForceSet(false, new HashSet<(MarketScope Scope, uint ItemId)>(keys));

    /// <summary>Whether the pair is forced.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>True when forced.</returns>
    public bool Contains(MarketScope scope, uint itemId) =>
        _all || (_keys is not null && _keys.Contains((scope, itemId)));
}

/// <summary>Decides what a check-in would fetch, per design section 3. Pure: no network, no store.</summary>
public static class CacheEvaluator
{
    /// <summary>The default freshness window, used when no window is supplied.</summary>
    public static readonly TimeSpan CacheWindow = TimeSpan.FromHours(1);

    /// <summary>The ids per Universalis request.</summary>
    public const int ChunkSize = 100;

    /// <summary>Plans a check-in. An entry whose scope has no name (blank or only spaces) is left out entirely: neither fetched nor fresh.</summary>
    /// <param name="entries">Watch entries, in watch-list order.</param>
    /// <param name="newestByKey">Newest Universalis CapturedAt per (scope, item).</param>
    /// <param name="now">The current UTC time.</param>
    /// <param name="force">Pairs to fetch regardless of age.</param>
    /// <param name="window">How long a snapshot stays fresh; null means <see cref="CacheWindow"/>.</param>
    /// <returns>The plan.</returns>
    public static CheckPlan Plan(
        IEnumerable<WatchEntry> entries,
        IReadOnlyDictionary<(MarketScope Scope, uint ItemId), DateTimeOffset> newestByKey,
        DateTimeOffset now,
        ForceSet force,
        TimeSpan? window = null)
    {
        var freshFor = window ?? CacheWindow;
        var seen = new HashSet<(MarketScope Scope, uint ItemId)>();
        var scopeOrder = new List<MarketScope>();
        var idsByScope = new Dictionary<MarketScope, List<uint>>();
        var fresh = new List<FreshItem>();

        foreach (var entry in entries)
        {
            // Sweep F6 (2026-12-12): a scope with no name cannot be asked for (it would be an empty URL segment).
            if (string.IsNullOrWhiteSpace(entry.Scope.Name))
            {
                continue;
            }

            var key = (entry.Scope, entry.ItemId);
            if (!seen.Add(key))
            {
                continue;
            }

            if (!force.Contains(entry.Scope, entry.ItemId)
                && newestByKey.TryGetValue(key, out var stamp)
                && stamp <= now
                && now - stamp < freshFor)
            {
                fresh.Add(new FreshItem(entry.Scope, entry.ItemId, now - stamp));
                continue;
            }

            if (!idsByScope.TryGetValue(entry.Scope, out var ids))
            {
                ids = new List<uint>();
                idsByScope[entry.Scope] = ids;
                scopeOrder.Add(entry.Scope);
            }

            ids.Add(entry.ItemId);
        }

        var toFetch = scopeOrder
            .Select(s => new ScopeFetch(s, idsByScope[s], (idsByScope[s].Count + ChunkSize - 1) / ChunkSize))
            .ToList();
        return new CheckPlan(toFetch, fresh, toFetch.Sum(f => f.RequestCount));
    }
}
