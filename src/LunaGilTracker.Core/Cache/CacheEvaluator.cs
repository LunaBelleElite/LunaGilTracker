using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Cache;

/// <summary>Decides what a check-in would fetch, per design section 3. Pure: no network, no store.</summary>
public static class CacheEvaluator
{
    /// <summary>No item is asked for again within this long, by any route. Fixed; not a setting.</summary>
    public static readonly TimeSpan CacheWindow = TimeSpan.FromMinutes(15);

    /// <summary>The ids per Universalis request.</summary>
    public const int ChunkSize = 100;

    /// <summary>Plans a check-in. An entry whose scope has no name (blank or only spaces) is left out entirely: neither fetched nor fresh.</summary>
    /// <param name="entries">Watch entries, in watch-list order.</param>
    /// <param name="newestByKey">Newest Universalis CapturedAt per (scope, item).</param>
    /// <param name="now">The current UTC time.</param>
    /// <param name="askedByItem">When each item was last asked for this session, answered or not; null means none.</param>
    /// <returns>The plan.</returns>
    public static CheckPlan Plan(
        IEnumerable<WatchEntry> entries,
        IReadOnlyDictionary<(MarketScope Scope, uint ItemId), DateTimeOffset> newestByKey,
        DateTimeOffset now,
        IReadOnlyDictionary<uint, DateTimeOffset>? askedByItem = null)
    {
        // The wait is per item: the newest look-up of it anywhere, stored or only asked for. A stamp in the future counts as
        // now (AskBook.Stored ends how long one can do that).
        var lastByItem = new Dictionary<uint, DateTimeOffset>();
        var stored = newestByKey.Select(k => (k.Key.ItemId, At: k.Value));
        foreach (var (itemId, stamped) in stored.Concat((askedByItem ?? new Dictionary<uint, DateTimeOffset>()).Select(k => (ItemId: k.Key, At: k.Value))))
        {
            var at = stamped > now ? now : stamped;
            if ((!lastByItem.TryGetValue(itemId, out var best) || at > best))
            {
                lastByItem[itemId] = at;
            }
        }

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

            if (lastByItem.TryGetValue(entry.ItemId, out var stamp)
                && now - stamp < CacheWindow)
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
