using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Numerics;

namespace LunaGilTracker.Core.Rules;

/// <summary>
/// The one definition of "one value per UTC day" for a price series. A day that still has
/// full-resolution snapshots yields the median of that day's listing prices; a day that exists only
/// as a stored rollup yields the stored median. One value per day stops a day with ten check-ins
/// outweighing a day with one.
/// </summary>
public static class DaySeries
{
    /// <summary>Builds the day series from snapshots and stored day rollups.</summary>
    /// <param name="snapshots">Snapshots; only the given quality with a listing price count.</param>
    /// <param name="rollups">Stored day lines; only snapshot-kind rollups of the given quality count.</param>
    /// <param name="quality">The quality to build.</param>
    /// <param name="useReachFigure">
    /// True (since 1.11.0.0, for a world entry) to build from the reach lowest (<see cref="PriceSnapshot.MinListingReach"/>), falling back
    /// per snapshot to the region figure, then the own-scope minimum, where a snapshot has none; a data-center or region snapshot
    /// reads its own scope's minimum either way. False (the default) builds from the own-scope minimum. Stored rollups carry only
    /// the own-scope median, so they are used as they are in both modes. In this mode in-game (<see cref="SnapshotSource.InGameOfferings"/>)
    /// snapshots are left out: their price is the world's own, a different figure from the reach lowest.
    /// </param>
    /// <returns>One value per UTC day, oldest first. If a day has both snapshots and a rollup, the snapshots win.</returns>
    public static IReadOnlyList<DayValue> Build(IEnumerable<PriceSnapshot> snapshots, IEnumerable<DayRollup> rollups, Quality quality, bool useReachFigure = false)
    {
        var byDay = new SortedDictionary<DateOnly, DayValue>();

        foreach (var r in rollups)
        {
            if (r.Kind == RollupKind.Snapshots && r.Quality == quality)
            {
                byDay[r.Day] = new DayValue(r.Day, quality, r.Min, r.Median, r.Max, r.Count, true);
            }
        }

        // Review fix 2026-12-15: an in-game capture's price is the home world's own market-board price, never the reach figure, so
        // in the reach series it would blend two different figures into one day's median (and inflate Typical). It still counts for
        // Standing and Current; it only stays out of this series.
        var full = snapshots
            .Where(s => !useReachFigure || s.Source != SnapshotSource.InGameOfferings)
            .Select(s => (Snap: s, Price: useReachFigure ? ReachLowest.DayPrice(s) : s.MinListing))
            .Where(x => x.Snap.Key.Quality == quality && x.Price is not null)
            .GroupBy(x => DateOnly.FromDateTime(x.Snap.CapturedAt.UtcDateTime));
        foreach (var g in full)
        {
            var prices = g.Select(x => x.Price!.Value).ToArray();
            byDay[g.Key] = new DayValue(g.Key, quality, prices.Min(), Median.Of(prices), prices.Max(), prices.Length, false);
        }

        return byDay.Values.ToArray();
    }

    /// <summary>Builds the day series from a mixed list of history lines.</summary>
    /// <param name="lines">History lines; sale lines are ignored.</param>
    /// <param name="quality">The quality to build.</param>
    /// <returns>One value per UTC day, oldest first.</returns>
    public static IReadOnlyList<DayValue> FromLines(IEnumerable<HistoryLine> lines, Quality quality)
    {
        var all = lines.ToArray();
        return Build(
            all.OfType<SnapLine>().Select(l => l.Snapshot),
            all.OfType<DayLine>().Select(l => l.Rollup),
            quality);
    }
}
