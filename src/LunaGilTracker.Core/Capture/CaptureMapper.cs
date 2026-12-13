using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Capture;

/// <summary>One in-game snapshot to write, and the earlier in-game snapshot it replaces, if any.</summary>
/// <param name="Snapshot">The snapshot line to write.</param>
/// <param name="Replaces">The previous in-game snapshot that this one supersedes; null means append a new line.</param>
public sealed record SnapshotWrite(PriceSnapshot Snapshot, PriceSnapshot? Replaces);

/// <summary>Turns captured market-board events into history lines. Pure: no clock, no storage.</summary>
public static class CaptureMapper
{
    /// <summary>Maps an offerings event to in-game snapshots.</summary>
    /// <param name="offerings">The captured event.</param>
    /// <param name="now">The current time (UTC).</param>
    /// <param name="previous">The latest stored in-game snapshot per key.</param>
    /// <param name="settings">The capture settings.</param>
    /// <param name="watchedItemIds">The watched item ids; used only when the settings say to record watched items only.</param>
    /// <returns>The snapshots to write.</returns>
    public static IReadOnlyList<SnapshotWrite> MapOfferings(
        CapturedOfferings offerings,
        DateTimeOffset now,
        IReadOnlyDictionary<PriceKey, PriceSnapshot> previous,
        RuleSettings settings,
        IReadOnlySet<uint>? watchedItemIds)
    {
        var result = new List<SnapshotWrite>();
        if (string.IsNullOrWhiteSpace(offerings.WorldName))
        {
            return result;
        }

        var scope = new MarketScope(ScopeKind.World, offerings.WorldName);
        var groups = offerings.Listings
            .Where(l => !l.OnMannequin && l.UnitPrice > 0)
            .Where(l => Wanted(l.ItemId, settings, watchedItemIds))
            .GroupBy(l => (l.ItemId, l.Hq))
            .OrderBy(g => g.Key.ItemId)
            .ThenBy(g => g.Key.Hq);

        foreach (var g in groups)
        {
            var key = new PriceKey(scope, g.Key.ItemId, g.Key.Hq ? Quality.Hq : Quality.Nq);
            var min = g.Min(l => l.UnitPrice);
            var count = g.Count();
            var snapshot = new PriceSnapshot(
                key, SnapshotSource.InGameOfferings, now, now, min, null, null, null, null, count);
            PriceSnapshot? replaces = null;

            if (previous.TryGetValue(key, out var prev))
            {
                var age = now - prev.CapturedAt;
                if (age >= TimeSpan.Zero && age <= settings.CaptureCoalesce)
                {
                    replaces = prev;
                    snapshot = prev with
                    {
                        MinListing = Math.Min(prev.MinListing ?? min, min),
                        ListingCount = (prev.ListingCount ?? 0) + count,
                    };
                }
                else if (age >= TimeSpan.Zero && age <= settings.CaptureReplace)
                {
                    replaces = prev;
                }
            }

            result.Add(new SnapshotWrite(snapshot, replaces));
        }

        return result;
    }

    /// <summary>Maps a history event to new sale records.</summary>
    /// <param name="history">The captured event.</param>
    /// <param name="now">The current time (UTC).</param>
    /// <param name="existing">Sale records already stored.</param>
    /// <param name="settings">The capture settings.</param>
    /// <param name="watchedItemIds">The watched item ids; used only when the settings say to record watched items only.</param>
    /// <returns>The sale records to write.</returns>
    public static IReadOnlyList<SaleRecord> MapHistory(
        CapturedHistory history,
        DateTimeOffset now,
        IReadOnlyCollection<SaleRecord> existing,
        RuleSettings settings,
        IReadOnlySet<uint>? watchedItemIds)
    {
        var result = new List<SaleRecord>();
        if (string.IsNullOrWhiteSpace(history.WorldName))
        {
            return result;
        }

        var scope = new MarketScope(ScopeKind.World, history.WorldName);
        var seen = new HashSet<(uint, Quality, MarketScope, DateTimeOffset, long, int)>(
            existing.Select(Identity));
        foreach (var sale in history.Sales.Where(x => Wanted(x.ItemId, settings, watchedItemIds)))
        {
            var record = new SaleRecord(
                sale.ItemId, sale.Hq ? Quality.Hq : Quality.Nq, scope, sale.SoldAt, sale.UnitPrice, sale.Quantity, now);
            if (seen.Add(Identity(record)))
            {
                result.Add(record);
            }
        }

        return result;
    }

    private static (uint, Quality, MarketScope, DateTimeOffset, long, int) Identity(SaleRecord r) =>
        (r.ItemId, r.Quality, r.Scope, r.SoldAt, r.UnitPrice, r.Quantity);

    private static bool Wanted(uint itemId, RuleSettings settings, IReadOnlySet<uint>? watchedItemIds) =>
        !settings.OnlyRecordWatched || watchedItemIds is null || watchedItemIds.Contains(itemId);
}
