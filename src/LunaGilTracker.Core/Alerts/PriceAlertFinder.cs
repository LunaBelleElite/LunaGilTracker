using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Rules;

namespace LunaGilTracker.Core.Alerts;

/// <summary>
/// Finds the targets one check hit. Reads the history store only; never requests anything. Only prices that check itself
/// stored count, so an old price is never news.
/// </summary>
public static class PriceAlertFinder
{
    private enum Verdict
    {
        Unknown,
        Above,
        Hit,
    }

    private readonly record struct Judged(PriceAlertKey Key, Verdict Verdict, PriceAlert? Alert)
    {
        /// <summary>The target of the entry that was judged, whether or not it hit.</summary>
        public long? Target { get; init; }
    }

    /// <summary>
    /// Judges every fetched entry by its own target. The entry's own market hits exactly when the sale rules flag it at or
    /// below target (the same rules the watch list rows use, which judge a world entry by the reach lowest); a world entry also looks at the lowest
    /// listing this check stored for each world in reach. The cheapest wins; ties go to the home world, then by world name,
    /// then to the figure with a known age.
    /// </summary>
    /// <param name="entries">The watch list.</param>
    /// <param name="fetched">The (scope, item) pairs this check asked for.</param>
    /// <param name="sight">How much of that was really seen.</param>
    /// <param name="store">The history store.</param>
    /// <param name="rules">The rule settings.</param>
    /// <param name="worlds">The game's worlds.</param>
    /// <param name="now">The current time (UTC).</param>
    /// <param name="checkStartedAt">When the check started, by the same clock that stamped its prices.</param>
    /// <returns>The hits, in watch-list order, and the series to re-arm.</returns>
    public static PriceAlertFindings Find(
        IReadOnlyList<WatchEntry> entries,
        IReadOnlyCollection<(MarketScope Scope, uint ItemId)> fetched,
        PriceAlertSight sight,
        IHistoryStore store,
        RuleSettings rules,
        PriceAlertWorlds worlds,
        DateTimeOffset now,
        DateTimeOffset checkStartedAt)
    {
        var asked = fetched.ToHashSet();
        var home = worlds.All.FirstOrDefault(w => w.Id == worlds.HomeWorldId)?.Name;
        var judged = new List<Judged>();
        foreach (var entry in entries.Where(e => asked.Contains((e.Scope, e.ItemId))))
        {
            // Since 1.11.0.0 every world entry is priced across the whole reach (the per-entry and global cross-world choices are ignored),
            // so its listings are always read; a data-center or region entry is judged by its own scope only.
            var crossWorld = entry.Scope.Kind == ScopeKind.World;
            // "Above target" is only known when everything the series could be judged on was seen. Where the aggregated region figure covers the
            // whole reach (My region), the listings add nothing to what must be seen, so their completeness does not gate it (review fix 2026-12-15).
            var sawAll = !sight.PriceMissed.Contains((entry.Scope, entry.ItemId))
                && (!crossWorld || sight.RegionCoversReach || sight.ListingsComplete.Contains(entry.ItemId));
            judged.AddRange(Judge(entry, store, rules, worlds, home, crossWorld, sawAll, now, checkStartedAt)
                .Select(j => j with { Target = entry.TargetPrice }));
        }

        var hits = new List<PriceAlert>();
        var rearm = new List<PriceAlertKey>();
        // Two entries can cover one series (NQ and Either): they share one memory, so they must give one answer. The
        // target reported and remembered is the highest the series is watched at, whichever entries hit this time, so only
        // an edit changes it.
        foreach (var series in judged.GroupBy(j => j.Key))
        {
            var found = series.Where(j => j.Verdict == Verdict.Hit).Select(j => j.Alert!).ToArray();
            if (found.Length > 0)
            {
                hits.Add(Cheapest(found, home) with { Target = series.Max(j => j.Target)!.Value });
            }
            else if (series.All(j => j.Verdict == Verdict.Above))
            {
                rearm.Add(series.Key);
            }
        }

        return new PriceAlertFindings(hits, rearm);
    }

    private static IEnumerable<Judged> Judge(
        WatchEntry entry, IHistoryStore store, RuleSettings rules, PriceAlertWorlds worlds, string? home,
        bool crossWorld, bool sawAll, DateTimeOffset now, DateTimeOffset checkStartedAt)
    {
        var lines = store.ReadItem(entry.Scope, entry.ItemId);
        var snapshots = lines.OfType<SnapLine>().Select(l => l.Snapshot).ToArray();
        var flags = SaleRules.Evaluate(entry, snapshots, lines.OfType<DayLine>().Select(l => l.Rollup).ToArray(), rules, now);

        // What each world in reach listed in this check.
        var listed = crossWorld
            ? worlds.Reach.Select(w => (World: w, Prices: store.ReadItem(new MarketScope(ScopeKind.World, w.Name), entry.ItemId)
                    .OfType<SnapLine>()
                    .Select(l => l.Snapshot)
                    .Where(s => s.Source == SnapshotSource.UniversalisListings && s.CapturedAt >= checkStartedAt)
                    .ToArray()))
                .ToArray()
            : [];

        foreach (var flag in flags)
        {
            var key = new PriceAlertKey(entry.ItemId, flag.Key.Quality, entry.Scope);
            if (entry.TargetPrice is not { } target)
            {
                yield return new Judged(key, Verdict.Above, null);
                continue;
            }

            if ((entry.Overrides?.SuppressOnThinSales ?? rules.SuppressOnThinSales)
                && flag.Notes.Any(n => n.Kind == FlagNoteKind.ThinSales))
            {
                yield return new Judged(key, Verdict.Unknown, null);
                continue;
            }

            var candidates = new List<PriceAlert>();
            // The same snapshot the rules judged.
            var newest = SaleRules.Judged(snapshots.Where(s => s.Key == flag.Key), entry.Scope);
            var ownKnown = flag.CurrentLowest is not null && newest!.CapturedAt >= checkStartedAt;
            if (ownKnown && flag.Reasons.Contains(FlagReason.AtOrBelowTarget))
            {
                candidates.Add(Own(entry, flag, newest!, worlds, target));
            }

            var anyListed = false;
            foreach (var (world, prices) in listed)
            {
                var listing = prices
                    .Where(s => s.Key.Quality == flag.Key.Quality && s.MinListing is not null)
                    .OrderByDescending(s => s.CapturedAt)
                    .FirstOrDefault();
                if (listing is null)
                {
                    continue;
                }

                anyListed = true;
                if (listing.MinListing!.Value <= target)
                {
                    var seen = listing.DataTime ?? listing.CapturedAt;
                    candidates.Add(new PriceAlert(
                        entry.ItemId, flag.Key.Quality, entry.Scope, listing.MinListing.Value, target,
                        world.Name, Named(world.PhysicalDataCenter), seen, now - seen));
                }
            }

            if (candidates.Count > 0)
            {
                yield return new Judged(key, Verdict.Hit, Cheapest(candidates, home));
            }
            else
            {
                var above = (ownKnown || anyListed) && sawAll;
                yield return new Judged(key, above ? Verdict.Above : Verdict.Unknown, null);
            }
        }
    }

    private static PriceAlert Own(
        WatchEntry entry, SaleFlag flag, PriceSnapshot judged, PriceAlertWorlds worlds, long target)
    {
        var scope = entry.Scope;
        // A reach, data-center or region figure is on the world the service named with it, when the game knows that world (OI-156).
        // A world entry's figure is the reach lowest (1.11.0.0), or the region figure of an older snapshot; with neither the rules
        // judge the world's own price (for example an in-game one).
        var onThisWorld = scope.Kind == ScopeKind.World && judged.MinListingReach is null && judged.MinListingRegion is null;
        var holderId = scope.Kind switch
        {
            ScopeKind.World => ReachLowest.Stored(judged, scope)?.WorldId,
            ScopeKind.Region => judged.MinListingRegionWorldId,
            _ => judged.MinListingDataCenterWorldId,
        };
        var holder = onThisWorld ? null : worlds.All.FirstOrDefault(w => w.Id == holderId);
        var dataCenter = scope.Kind switch
        {
            ScopeKind.World => Named(holder?.PhysicalDataCenter) ?? Named(worlds.All
                .FirstOrDefault(w => string.Equals(w.Name, scope.Name, StringComparison.OrdinalIgnoreCase))?.PhysicalDataCenter),
            ScopeKind.DataCenter => scope.Name,
            _ => Named(holder?.PhysicalDataCenter),
        };
        // A world snapshot's time is the watched world's upload (or another's standing in), so a data-center figure on any
        // other or unnamed world has no known age (review 2026-12-12).
        // Review fix 2026-12-15: a stored holder time (the flag's data time already is it) is the figure's own age wherever the holder is.
        var timed = onThisWorld || scope.Kind != ScopeKind.World
            || ReachLowest.StoredDataTime(judged, scope) is not null
            || (!judged.DataTimeIsStandIn && string.Equals(holder?.Name, scope.Name, StringComparison.OrdinalIgnoreCase));
        return new PriceAlert(
            entry.ItemId, flag.Key.Quality, scope, flag.CurrentLowest!.Value, target,
            onThisWorld ? scope.Name : Named(holder?.Name), dataCenter, timed ? flag.DataTime : null, timed ? flag.DataAge : null);
    }

    private static PriceAlert Cheapest(IEnumerable<PriceAlert> alerts, string? home) => alerts
        .OrderBy(a => a.Price)
        .ThenBy(a => a.WorldName is null ? 2 : string.Equals(a.WorldName, home, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
        .ThenBy(a => a.WorldName, StringComparer.OrdinalIgnoreCase)
        // The same price on the same world can come with and without an age; keep the one that has it (OI-164).
        .ThenBy(a => a.Age is null)
        .First();

    private static string? Named(string? name) => string.IsNullOrWhiteSpace(name) ? null : name;
}
