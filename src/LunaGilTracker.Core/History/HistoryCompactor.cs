using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Numerics;

namespace LunaGilTracker.Core.History;

/// <summary>
/// Collapses old history lines into daily rollups. Pure: lines in, lines out, no clock of its own.
/// </summary>
/// <remarks>
/// <para>"Now" is the later of the clock and the newest stored <c>CapturedAt</c> (snapshots and sales), so a clock
/// moved back never ages the future's data.</para>
/// <para>A snapshot is old when it is more than <see cref="RuleSettings.FullResolutionDays"/> days older than now by
/// its <c>CapturedAt</c>; exactly that many days old stays. A sale is old only when its whole UTC day is before the UTC day
/// of now minus that many days (<see cref="IsFullResolutionSaleDay"/>, review R8: the day holding the edge is never split). Old lines collapse into one
/// day line per (kind, quality, UTC day). A snapshot with no price is counted but feeds no figure, and a day with no
/// priced snapshot at all produces no line. When a day already has a day line, the two merge: counts and units add,
/// min and max combine, and the median becomes the count-weighted mean of the two medians (truncated), the one place
/// a median is approximate. Sales are rolled up after the read-time outlier rule of <see cref="Rules.SaleDaySeries"/>
/// (OI-153), so a day reads the same before and after; day lines already stored are not re-filtered. Day lines older than <see cref="RuleSettings.RollupKeepDays"/> UTC days are dropped
/// (0 keeps them forever). Output: day lines sorted by day, kind, quality, then the full-resolution lines in their
/// original order. Compacting the output again changes nothing.</para>
/// <para>Listings snapshots (<see cref="SnapshotSource.UniversalisListings"/>) are never rolled up (review2 R1, 2026-12-11): an old one is dropped,
/// and so is a stored snapshots rollup made only of them, because the rule engine reads every snapshots rollup as a price day.</para>
/// <para><see cref="RollupKind.MarketSales"/> day lines (fetched past sales, history format 2) pass through untouched:
/// they are never merged with anything (not even another with the same day and quality), never created by compaction,
/// and do not move "now". <see cref="RuleSettings.RollupKeepDays"/> drops them like any other day line, and they sort
/// among the day lines by day, kind, quality. Own-world <see cref="SaleLine"/>s of source
/// <see cref="SaleSource.Universalis"/> age and roll into <see cref="RollupKind.Sales"/> rollups exactly like in-game ones.</para>
/// </remarks>
public static class HistoryCompactor
{
    /// <summary>Compacts one item's lines.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="clockNow">The clock's current time.</param>
    /// <param name="settings">The retention settings.</param>
    /// <returns>The compacted lines; the input is not changed.</returns>
    public static IReadOnlyList<HistoryLine> Compact(IReadOnlyList<HistoryLine> lines, DateTimeOffset clockNow, RuleSettings settings)
    {
        var now = EffectiveNow(lines, clockNow);
        var window = TimeSpan.FromDays(settings.FullResolutionDays);
        var kept = new List<HistoryLine>();
        var days = new List<DayRollup>();
        var market = new List<DayRollup>();
        var oldSnaps = new SortedDictionary<(DateOnly, Quality), List<PriceSnapshot>>(Comparer<(DateOnly, Quality)>.Default);
        var oldSales = new SortedDictionary<(DateOnly, Quality), List<SaleRecord>>(Comparer<(DateOnly, Quality)>.Default);
        foreach (var line in lines)
        {
            switch (line)
            {
                case SnapLine s when IsFullResolution(s.Snapshot.CapturedAt, now, window):
                case SaleLine v when IsFullResolutionSaleDay(UtcDay(v.Sale.SoldAt), now, settings.FullResolutionDays):
                    kept.Add(line);
                    break;
                case SnapLine { Snapshot.Source: SnapshotSource.UniversalisListings }:
                    // Review2 R1 (2026-12-11): an old listings snapshot is dropped, never rolled into a rollup SaleRules would judge.
                    break;
                case DayLine { Rollup: var listingsOnly } when IsListingsOnly(listingsOnly):
                    break;
                case SnapLine s:
                    Group(oldSnaps, (UtcDay(s.Snapshot.CapturedAt), s.Snapshot.Key.Quality)).Add(s.Snapshot);
                    break;
                case SaleLine v:
                    Group(oldSales, (UtcDay(v.Sale.SoldAt), v.Sale.Quality)).Add(v.Sale);
                    break;
                case DayLine { Rollup.Kind: RollupKind.MarketSales } m:
                    market.Add(m.Rollup);
                    break;
                case DayLine d:
                    days.Add(d.Rollup);
                    break;
            }
        }

        foreach (var ((day, quality), group) in oldSnaps)
        {
            if (RollUpSnapshots(day, quality, group) is { } r)
            {
                days.Add(r);
            }
        }

        foreach (var ((day, quality), group) in oldSales)
        {
            days.Add(RollUpSales(day, quality, group));
        }

        var merged = days
            .GroupBy(d => (d.Kind, d.Quality, d.Day))
            .Select(g => g.Aggregate(Merge))
            .Concat(market)
            .Where(d => settings.RollupKeepDays <= 0 || d.Day >= DateOnly.FromDateTime(now.UtcDateTime).AddDays(-settings.RollupKeepDays))
            .OrderBy(d => d.Day).ThenBy(d => d.Kind).ThenBy(d => d.Quality);

        var result = new List<HistoryLine>();
        result.AddRange(merged.Select(d => (HistoryLine)new DayLine(d)));
        result.AddRange(kept);
        return result;
    }

    /// <summary>
    /// The "now" the compactor ages lines by: the later of the clock and the newest stored <c>CapturedAt</c> (snapshots and
    /// sales). Anything that has to agree with the compactor about what is recent (the past-sales writer) uses this too.
    /// </summary>
    /// <param name="lines">The lines the compactor would see.</param>
    /// <param name="clockNow">The clock's current time.</param>
    /// <returns>The effective now.</returns>
    public static DateTimeOffset EffectiveNow(IEnumerable<HistoryLine> lines, DateTimeOffset clockNow)
    {
        var now = clockNow;
        foreach (var line in lines)
        {
            var stamp = line switch
            {
                SnapLine s => s.Snapshot.CapturedAt,
                SaleLine s => s.Sale.CapturedAt,
                _ => (DateTimeOffset?)null,
            };
            if (stamp is { } t && t > now)
            {
                now = t;
            }
        }

        return now;
    }

    /// <summary>
    /// The rule for how long a sale stays one line per sale (review R8, 2026-12-11; before it was exact age): a UTC day of sales
    /// stays whole at full resolution while any part of that day is inside the window, that is while the day is not before the UTC
    /// day of <c>now - window</c>. The day that contains the window's edge is therefore never split between lines and a rollup
    /// (the read side takes the larger candidate and never sums, so a split day was undercounted). Snapshots still age by exact time.
    /// </summary>
    /// <param name="day">The UTC day the sale was made on.</param>
    /// <param name="now">The effective now.</param>
    /// <param name="fullResolutionDays">The window in days.</param>
    /// <returns>True when sales of that day stay as lines.</returns>
    public static bool IsFullResolutionSaleDay(DateOnly day, DateTimeOffset now, int fullResolutionDays) =>
        day >= UtcDay(now - TimeSpan.FromDays(fullResolutionDays));

    /// <summary>Clamps a long total into an int; quantities come from the outside, so a sum can leave the int range and must not throw.</summary>
    internal static int SaturatingInt(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);

    private static bool IsListingsOnly(DayRollup r) =>
        r.Kind == RollupKind.Snapshots && r.Sources.Count > 0 && r.Sources.All(s => s == SnapshotSource.UniversalisListings);

    private static bool IsFullResolution(DateTimeOffset at, DateTimeOffset now, TimeSpan window) => now - at <= window;

    private static DateOnly UtcDay(DateTimeOffset t) => DateOnly.FromDateTime(t.UtcDateTime);

    private static List<T> Group<T>(SortedDictionary<(DateOnly, Quality), List<T>> groups, (DateOnly, Quality) key)
    {
        if (!groups.TryGetValue(key, out var list))
        {
            groups[key] = list = new List<T>();
        }

        return list;
    }

    private static DayRollup? RollUpSnapshots(DateOnly day, Quality quality, List<PriceSnapshot> group)
    {
        var prices = group.Where(s => s.MinListing.HasValue).Select(s => s.MinListing!.Value).ToList();
        if (prices.Count == 0)
        {
            return null;
        }

        var latestSpd = group.Where(s => s.SalesPerDay.HasValue).OrderBy(s => s.CapturedAt).Select(s => s.SalesPerDay).LastOrDefault();
        return new DayRollup(
            RollupKind.Snapshots, quality, day, group.Count, null,
            prices.Min(), Median.Of(prices), prices.Max(),
            latestSpd, group.Select(s => s.Source).Distinct().Order().ToList());
    }

    private static DayRollup RollUpSales(DateOnly day, Quality quality, List<SaleRecord> group)
    {
        // OI-153: the read-time outlier rule applies here too. The number left out is not stored: it would force format 2.
        var kept = Rules.SaleDaySeries.KeptAfterOutliers(group);
        var prices = kept.Select(s => s.UnitPrice).ToList();
        return new DayRollup(
            RollupKind.Sales, quality, day, kept.Count, SaturatingInt(kept.Sum(s => (long)s.Quantity)),
            prices.Min(), Median.Of(prices), prices.Max(),
            null, Array.Empty<SnapshotSource>());
    }

    private static DayRollup Merge(DayRollup a, DayRollup b)
    {
        var total = (Int128)a.Count + b.Count;
        var count = SaturatingInt((long)total);
        var median = total <= 0
            ? a.Median
            : (long)(((Int128)a.Median * a.Count + (Int128)b.Median * b.Count) / total);
        return a with
        {
            Count = count,
            Units = a.Units is null && b.Units is null ? null : SaturatingInt((long)(a.Units ?? 0) + (b.Units ?? 0)),
            Min = Math.Min(a.Min, b.Min),
            Median = median,
            Max = Math.Max(a.Max, b.Max),
            LatestSalesPerDay = b.LatestSalesPerDay ?? a.LatestSalesPerDay,
            Sources = a.Sources.Concat(b.Sources).Distinct().Order().ToList(),
        };
    }
}
