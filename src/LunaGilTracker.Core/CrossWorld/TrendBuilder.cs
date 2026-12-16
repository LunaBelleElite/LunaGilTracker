using System.Globalization;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Numerics;

namespace LunaGilTracker.Core.CrossWorld;

/// <summary>The period a trend covers.</summary>
public enum TrendPeriod
{
    /// <summary>The 7 full UTC days before today, plus today (partial).</summary>
    Last7Days,

    /// <summary>The 30 full UTC days before today, plus today (partial).</summary>
    Last30Days,

    /// <summary>The 90 full UTC days before today, plus today (partial).</summary>
    Last90Days,

    /// <summary>Everything stored.</summary>
    AllTime,
}

/// <summary>One day of a trend, with its local labels and marks.</summary>
/// <param name="Day">The stored UTC day.</param>
/// <param name="LocalDate">The local calendar date of that UTC day's 12:00.</param>
/// <param name="LocalLabel">The local date as text, for example "14 Oct".</param>
/// <param name="SpanText">The tooltip text naming the exact local span of the UTC day.</param>
/// <param name="Low">Lowest sale unit price.</param>
/// <param name="Median">Median sale unit price (combined: approximate).</param>
/// <param name="High">Highest sale unit price.</param>
/// <param name="Sales">Sales the figures cover.</param>
/// <param name="Units">Units the figures cover.</param>
/// <param name="Source">Where the day's figures came from; null when a combined day mixes sources.</param>
/// <param name="SourceText">"full", "summary", "rollup" or "mixed".</param>
/// <param name="IsPartial">True for today or a stored partial day.</param>
/// <param name="IsLowest">True for the day with the lowest median.</param>
/// <param name="IsHighest">True for the day with the highest median.</param>
public sealed record TrendDay(
    DateOnly Day,
    DateOnly LocalDate,
    string LocalLabel,
    string SpanText,
    long Low,
    long Median,
    long High,
    int Sales,
    int Units,
    SaleDaySource? Source,
    string SourceText,
    bool IsPartial,
    bool IsLowest,
    bool IsHighest);

/// <summary>A built trend for one period.</summary>
/// <param name="Period">The period.</param>
/// <param name="IsCombined">True when several worlds were combined.</param>
/// <param name="Days">The days in the period, newest first.</param>
/// <param name="Lowest">The lowest-median day, or null.</param>
/// <param name="Highest">The highest-median day, or null.</param>
/// <param name="PeriodMedian">The median of the days' medians, or null when empty.</param>
/// <param name="MedianNote">"approximate (from each world's median)" when combined, else null.</param>
/// <param name="SalesPerDay">Sales per full day, or null when no full day is covered.</param>
/// <param name="FirstStoredDay">The oldest stored day of the whole series, or null.</param>
/// <param name="SummaryText">"Lowest: 1,550 on 14 Oct. Highest: 2,250 on 22 Nov.", or the empty sentence.</param>
/// <param name="IsEmpty">True when the period has no days.</param>
public sealed record TrendResult(
    TrendPeriod Period,
    bool IsCombined,
    IReadOnlyList<TrendDay> Days,
    TrendDay? Lowest,
    TrendDay? Highest,
    long? PeriodMedian,
    string? MedianNote,
    double? SalesPerDay,
    DateOnly? FirstStoredDay,
    string SummaryText,
    bool IsEmpty);

/// <summary>Builds trends from stored sale days. Pure: takes the time and the zone as parameters.</summary>
public static class TrendBuilder
{
    /// <summary>The label shown beside any combined median.</summary>
    public const string CombinedMedianLabel = "approximate (from each world's median)";

    /// <summary>Builds one world's trend.</summary>
    /// <param name="series">The world's days, any order.</param>
    /// <param name="period">The period.</param>
    /// <param name="now">The current time.</param>
    /// <param name="zone">The zone for local labels.</param>
    /// <param name="coveredFrom">The first day the world's downloaded past sales cover, or null for the whole period (1.11.0.0, OI-206).</param>
    /// <returns>The trend.</returns>
    public static TrendResult Build(IReadOnlyList<SaleDayValue> series, TrendPeriod period, DateTimeOffset now, TimeZoneInfo zone, DateOnly? coveredFrom = null) =>
        BuildCore(new[] { series }, false, period, now, zone, new[] { coveredFrom });

    /// <summary>Builds the combined trend of several worlds.</summary>
    /// <param name="worlds">Each world's days.</param>
    /// <param name="period">The period.</param>
    /// <param name="now">The current time.</param>
    /// <param name="zone">The zone for local labels.</param>
    /// <param name="coveredFrom">
    /// Each world's covered-from date, in the order of <paramref name="worlds"/> (null entries and a missing list mean the whole period; 1.11.0.0, OI-206).
    /// </param>
    /// <returns>The trend.</returns>
    public static TrendResult BuildCombined(
        IReadOnlyList<IReadOnlyList<SaleDayValue>> worlds, TrendPeriod period, DateTimeOffset now, TimeZoneInfo zone,
        IReadOnlyList<DateOnly?>? coveredFrom = null) =>
        BuildCore(worlds, true, period, now, zone, coveredFrom);

    /// <summary>The weighted median: the smallest value at which the running weight passes half of the total.</summary>
    /// <param name="items">Values with weights.</param>
    /// <returns>The weighted median.</returns>
    /// <exception cref="ArgumentException">When there are no items.</exception>
    public static long WeightedMedian(IEnumerable<(long Value, int Weight)> items)
    {
        var sorted = items.Select(i => (i.Value, Weight: (long)Math.Max(1, i.Weight))).OrderBy(i => i.Value).ToArray();
        if (sorted.Length == 0)
        {
            throw new ArgumentException("Weighted median of an empty sequence is undefined.", nameof(items));
        }

        var total = sorted.Sum(i => i.Weight);
        long running = 0;
        foreach (var (value, weight) in sorted)
        {
            running += weight;
            if (running * 2 > total)
            {
                return value;
            }
        }

        return sorted[^1].Value;
    }

    /// <summary>
    /// Sales per full day over a period for one series (design v0.3 D7; review R5, 2026-12-11): the kept sales of the period's
    /// full days divided by the number of those days, today (partial) left out. For 7, 30 and 90 days that is 7, 30 or 90 whether or
    /// not the store holds that many days (a slow item that sold once is 1/90 per day, not 1); "All time" divides by the days from
    /// the first stored day to yesterday. Null when the series is empty or holds no full day at all (only today).
    /// </summary>
    /// <param name="series">The world's days.</param>
    /// <param name="period">The period.</param>
    /// <param name="now">The current time.</param>
    /// <param name="coveredFrom">
    /// Added 2026-12-15 (1.11.0.0, OI-206): the first day the world's downloaded past sales cover, or null for the old behaviour
    /// (the whole period). Other worlds hold at most 30 days, so the rate then divides by the days from the later of the period start
    /// and this date to yesterday (at least 1), and counts only the sales of those days. A date after yesterday reads as 0 over 1 day.
    /// </param>
    /// <returns>Sales per day, or null.</returns>
    public static double? SalesPerDay(IReadOnlyList<SaleDayValue> series, TrendPeriod period, DateTimeOffset now, DateOnly? coveredFrom = null)
    {
        if (series.Count == 0)
        {
            return null;
        }

        var today = TodayOf(now);
        var to = today.AddDays(-1);
        var first = series.Min(v => v.Day);
        if (first > to)
        {
            return null;
        }

        var from = StartOf(period, today) ?? first;
        if (coveredFrom is { } covered && covered > from)
        {
            from = covered;
        }

        var days = to.DayNumber - from.DayNumber + 1;
        if (days <= 0)
        {
            if (coveredFrom is null)
            {
                return null;
            }

            days = 1;
        }

        return series.Where(v => v.Day >= from && v.Day <= to).Sum(v => (long)v.Sales) / (double)days;
    }

    /// <summary>The local calendar date of a UTC day's 12:00.</summary>
    /// <param name="utcDay">The UTC day.</param>
    /// <param name="zone">The zone.</param>
    /// <returns>The local date.</returns>
    public static DateOnly LocalDateOf(DateOnly utcDay, TimeZoneInfo zone)
    {
        var noon = new DateTimeOffset(utcDay.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(noon, zone).DateTime);
    }

    private static DateOnly TodayOf(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime);

    private static DateOnly? StartOf(TrendPeriod period, DateOnly today) => period switch
    {
        TrendPeriod.Last7Days => today.AddDays(-7),
        TrendPeriod.Last30Days => today.AddDays(-30),
        TrendPeriod.Last90Days => today.AddDays(-90),
        _ => null,
    };

    private static string Label(DateOnly localDate) => localDate.ToString("d MMM", CultureInfo.InvariantCulture);

    private static string SpanText(DateOnly day, TimeZoneInfo zone)
    {
        var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var from = TimeZoneInfo.ConvertTime(start, zone);
        var to = TimeZoneInfo.ConvertTime(start.AddDays(1), zone);
        const string f = "yyyy-MM-dd HH:mm";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"World clock (UTC) day {day:yyyy-MM-dd}. In your time: {from.ToString(f, CultureInfo.InvariantCulture)} to {to.ToString(f, CultureInfo.InvariantCulture)}.");
    }

    private static string SourceText(SaleDaySource? source) => source switch
    {
        SaleDaySource.FullResolution => "full",
        SaleDaySource.MarketSummary => "summary",
        SaleDaySource.Rollup => "rollup",
        _ => "mixed",
    };

    private static string Mark(string name, TrendDay d) =>
        string.Create(CultureInfo.InvariantCulture, $"{name}: {d.Median:N0} on {d.LocalLabel}{(d.IsPartial ? " (partial day)" : string.Empty)}.");

    private static TrendResult BuildCore(IReadOnlyList<IReadOnlyList<SaleDayValue>> worlds, bool combined, TrendPeriod period, DateTimeOffset now, TimeZoneInfo zone, IReadOnlyList<DateOnly?>? coveredFrom = null)
    {
        var today = TodayOf(now);
        var start = StartOf(period, today);
        var all = worlds.SelectMany(w => w).ToArray();
        DateOnly? first = all.Length == 0 ? null : all.Min(v => v.Day);

        var days = all
            .Where(v => v.Day <= today && (start is null || v.Day >= start))
            .GroupBy(v => v.Day)
            .Select(g =>
            {
                var values = g.ToArray();
                var sources = values.Select(v => v.Source).Distinct().ToArray();
                SaleDaySource? source = sources.Length == 1 ? sources[0] : null;
                var localDate = LocalDateOf(g.Key, zone);
                return new TrendDay(
                    g.Key,
                    localDate,
                    Label(localDate),
                    SpanText(g.Key, zone),
                    values.Min(v => v.Low),
                    WeightedMedian(values.Select(v => (v.Median, v.Sales))),
                    values.Max(v => v.High),
                    History.HistoryCompactor.SaturatingInt(values.Sum(v => (long)v.Sales)),
                    History.HistoryCompactor.SaturatingInt(values.Sum(v => (long)v.Units)),
                    source,
                    SourceText(source),
                    g.Key == today || values.Any(v => v.IsPartialDay),
                    false,
                    false);
            })
            .OrderByDescending(d => d.Day)
            .ToList();

        var rates = worlds.Select((w, i) => SalesPerDay(w, period, now, coveredFrom is not null && i < coveredFrom.Count ? coveredFrom[i] : null)).Where(r => r is not null).Select(r => r!.Value).ToArray();
        double? salesPerDay = rates.Length == 0 ? null : rates.Sum();
        var note = combined ? CombinedMedianLabel : null;

        if (days.Count == 0)
        {
            return new TrendResult(period, combined, days, null, null, null, note, salesPerDay, first, "No sales stored for this period.", true);
        }

        var lowestDay = days.OrderBy(d => d.Median).ThenByDescending(d => d.Day).First().Day;
        var highestDay = days.OrderByDescending(d => d.Median).ThenByDescending(d => d.Day).First().Day;
        for (var i = 0; i < days.Count; i++)
        {
            days[i] = days[i] with { IsLowest = days[i].Day == lowestDay, IsHighest = days[i].Day == highestDay };
        }

        var lowest = days.First(d => d.IsLowest);
        var highest = days.First(d => d.IsHighest);
        return new TrendResult(
            period,
            combined,
            days,
            lowest,
            highest,
            Median.Of(days.Select(d => d.Median)),
            note,
            salesPerDay,
            first,
            $"{Mark("Lowest", lowest)} {Mark("Highest", highest)}",
            false);
    }
}
