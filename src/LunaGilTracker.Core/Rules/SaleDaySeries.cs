using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Numerics;

namespace LunaGilTracker.Core.Rules;

/// <summary>
/// The one definition of "one sale value per UTC day" for a quality. Three kinds of stored line can describe the same
/// world-day: full-resolution <see cref="SaleLine"/>s (in-game captures or fetched own-world sales), a fetched
/// <see cref="RollupKind.MarketSales"/> day line, and a compacted <see cref="RollupKind.Sales"/> rollup.
/// </summary>
/// <remarks>
/// <para>The candidate with the largest sale count wins the day. Ties go to the market summary, then full resolution,
/// then the rollup. Candidates are never added together, which is what stops an in-game capture, a fetched summary and a
/// rollup of the same world-day from counting a sale twice.</para>
/// <para>Read-time outlier rule, on full-resolution lines only (stored summaries are taken as stored): when a day has at
/// least <see cref="OutlierMinLines"/> sale lines, those priced below the day's median divided by
/// <see cref="OutlierFactor"/> (integer division) or above the median times it are left out of every figure and counted in
/// <see cref="SaleDayValue.OutliersExcluded"/>. The median is of the day's own lines; with fewer lines nothing is filtered.
/// An outlier never shrinks the day below one sale, because the median itself always passes.</para>
/// <para>A day is partial when its stored summary says so, or when a clock is given and the day is that clock's UTC day.</para>
/// </remarks>
public static class SaleDaySeries
{
    /// <summary>A sale is an outlier when its unit price is below the day's median divided by this, or above the median times it.</summary>
    public const int OutlierFactor = 10;

    /// <summary>The fewest full-resolution lines on a day for the outlier rule to run.</summary>
    public const int OutlierMinLines = 3;

    private const int RankMarket = 0;
    private const int RankFull = 1;
    private const int RankRollup = 2;

    /// <summary>Builds one <see cref="SaleDayValue"/> per UTC day that has any sale information for the quality.</summary>
    /// <param name="lines">History lines of one scope and item; snapshot lines and listing rollups are ignored.</param>
    /// <param name="quality">The quality to build.</param>
    /// <param name="now">The current time, used only to flag today's day as partial; null flags nothing by the clock.</param>
    /// <returns>One value per day, oldest first.</returns>
    public static IReadOnlyList<SaleDayValue> Build(IEnumerable<HistoryLine> lines, Quality quality, DateTimeOffset? now = null)
    {
        DateOnly? today = now is { } n ? DateOnly.FromDateTime(n.UtcDateTime) : null;
        var byDay = new SortedDictionary<DateOnly, List<(int Rank, SaleDayValue Value)>>();
        var sales = new SortedDictionary<DateOnly, List<SaleRecord>>();

        foreach (var line in lines)
        {
            switch (line)
            {
                case SaleLine { Sale: var s } when s.Quality == quality:
                    GroupOf(sales, DateOnly.FromDateTime(s.SoldAt.UtcDateTime)).Add(s);
                    break;
                case DayLine { Rollup: var r } when r.Quality == quality && r.Kind == RollupKind.MarketSales:
                    GroupOf(byDay, r.Day).Add((RankMarket, new SaleDayValue(
                        r.Day, quality, r.Min, r.Median, r.Max, r.Count, r.Units ?? r.Count, SaleDaySource.MarketSummary,
                        r.IsPartialDay || r.Day == today, r.LastSalePrice, r.LastSaleAt, r.OutliersExcluded)));
                    break;
                case DayLine { Rollup: var r } when r.Quality == quality && r.Kind == RollupKind.Sales:
                    GroupOf(byDay, r.Day).Add((RankRollup, new SaleDayValue(
                        r.Day, quality, r.Min, r.Median, r.Max, r.Count, r.Units ?? r.Count, SaleDaySource.Rollup,
                        r.Day == today, null, null)));
                    break;
            }
        }

        foreach (var (day, group) in sales)
        {
            GroupOf(byDay, day).Add((RankFull, FullResolution(day, quality, group, day == today)));
        }

        return byDay.Values
            .Select(c => c.OrderByDescending(x => x.Value.Sales).ThenBy(x => x.Rank).First().Value)
            .ToArray();
    }

    /// <summary>One day's sales of one quality without the outliers; the compactor rolls up the same list (OI-153).</summary>
    internal static List<SaleRecord> KeptAfterOutliers(List<SaleRecord> group)
    {
        if (group.Count < OutlierMinLines)
        {
            return group;
        }

        var m = (Int128)Median.Of(group.Select(s => s.UnitPrice));
        var floor = m / OutlierFactor;
        var ceiling = m * OutlierFactor;
        return group.Where(s => s.UnitPrice >= floor && s.UnitPrice <= ceiling).ToList();
    }

    private static SaleDayValue FullResolution(DateOnly day, Quality quality, List<SaleRecord> group, bool partial)
    {
        var kept = KeptAfterOutliers(group);
        var prices = kept.Select(s => s.UnitPrice).ToList();
        var last = kept.OrderBy(s => s.SoldAt).Last();
        return new SaleDayValue(
            day, quality, prices.Min(), Median.Of(prices), prices.Max(), kept.Count, History.HistoryCompactor.SaturatingInt(kept.Sum(s => (long)s.Quantity)),
            SaleDaySource.FullResolution, partial, last.UnitPrice, last.SoldAt, group.Count - kept.Count);
    }

    private static List<T> GroupOf<T>(SortedDictionary<DateOnly, List<T>> groups, DateOnly day)
    {
        if (!groups.TryGetValue(day, out var list))
        {
            groups[day] = list = new List<T>();
        }

        return list;
    }
}
