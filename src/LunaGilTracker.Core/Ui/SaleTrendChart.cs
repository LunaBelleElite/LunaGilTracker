using System.Globalization;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Numerics;
using LunaGilTracker.Core.Rules;

namespace LunaGilTracker.Core.Ui;

/// <summary>Whether a dot is drawn at the graph's edge because its price is far off the rest.</summary>
public enum SaleTrendClip
{
    /// <summary>Drawn at its own price.</summary>
    None,

    /// <summary>Priced above the scale; drawn at the top edge.</summary>
    Above,

    /// <summary>Priced below the scale; drawn at the bottom edge.</summary>
    Below,
}

/// <summary>One dot of the graph.</summary>
/// <param name="Day">The day it stands for.</param>
/// <param name="X">Plot-local x.</param>
/// <param name="Y">Plot-local y, 0 at the top.</param>
public sealed record SaleTrendPoint(SaleDayValue Day, float X, float Y)
{
    /// <summary>Set when Y is the plot's edge, not the day's price.</summary>
    public SaleTrendClip Clip { get; init; }
}

/// <summary>One axis label.</summary>
/// <param name="Position">The centre y of a price label, or the left x of a date label, in plot pixels.</param>
/// <param name="Text">The text.</param>
public sealed record SaleTrendLabel(float Position, string Text);

/// <summary>A laid-out graph.</summary>
/// <param name="Points">The dots, oldest first.</param>
/// <param name="YLabels">The price labels.</param>
/// <param name="XLabels">The date labels.</param>
public sealed record SaleTrendLayout(
    IReadOnlyList<SaleTrendPoint> Points, IReadOnlyList<SaleTrendLabel> YLabels, IReadOnlyList<SaleTrendLabel> XLabels)
{
    /// <summary>The dot closest to an x.</summary>
    /// <param name="x">Plot-local x.</param>
    /// <returns>Its index, or -1 with no dots.</returns>
    public int NearestPoint(float x)
    {
        var best = -1;
        for (var i = 0; i < Points.Count; i++)
        {
            if (best < 0 || Math.Abs(Points[i].X - x) < Math.Abs(Points[best].X - x))
            {
                best = i;
            }
        }

        return best;
    }
}

/// <summary>Geometry and texts of the past-sales price graph.</summary>
public static class SaleTrendChart
{
    /// <summary>One series per quality that has a day.</summary>
    /// <param name="rows">Sale days of any qualities, in any order.</param>
    /// <returns>NQ before HQ, each oldest first.</returns>
    public static IReadOnlyList<(Quality Quality, IReadOnlyList<SaleDayValue> Days)> Series(IReadOnlyList<SaleDayValue> rows) =>
        rows.GroupBy(d => d.Quality)
            .OrderBy(g => g.Key)
            .Select(g => (g.Key, (IReadOnlyList<SaleDayValue>)g.OrderBy(d => d.Day).ToList()))
            .ToList();

    /// <summary>The heading over a graph.</summary>
    /// <param name="quality">The quality.</param>
    /// <param name="metric">Which price of the day the graph plots; the median when not given (the graph before 1.12.0.0).</param>
    /// <returns>The text.</returns>
    public static string Title(Quality quality, PastSalesMetric metric = PastSalesMetric.Median) =>
        (quality == Quality.Hq ? "HQ" : "NQ") + " daily " + PastSalesMetrics.Label(metric).ToLowerInvariant() + " price (gil)";

    private const string SoFarToday = ", so far today";

    /// <summary>A day as the table writes it.</summary>
    /// <param name="day">The day.</param>
    /// <param name="today">Today (UTC), whose figures are not complete yet.</param>
    /// <returns>The text.</returns>
    public static string DateText(DateOnly day, DateOnly today) =>
        day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + (day == today ? SoFarToday : string.Empty);

    /// <summary>The hover lines of one day.</summary>
    /// <param name="day">The day.</param>
    /// <param name="today">Today (UTC).</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<string> HoverLines(SaleDayValue day, DateOnly today) => new[]
    {
        day.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " (UTC)" + (day.Day == today ? SoFarToday : string.Empty),
        "Median: " + UiText.GilText(day.Median) + " gil",
        "Low: " + UiText.GilText(day.Low) + " gil",
        "High: " + UiText.GilText(day.High) + " gil",
        "Sales: " + day.Sales.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>The hover lines of one dot.</summary>
    /// <param name="point">The dot.</param>
    /// <param name="today">Today (UTC).</param>
    /// <returns>The day's real figures, and why a clipped dot sits at the edge.</returns>
    public static IReadOnlyList<string> HoverLines(SaleTrendPoint point, DateOnly today) => point.Clip switch
    {
        SaleTrendClip.Above => HoverLines(point.Day, today)
            .Append("Triangle: over 10 times the typical day shown, so drawn at the top edge.").ToArray(),
        SaleTrendClip.Below => HoverLines(point.Day, today)
            .Append("Triangle: under a tenth of the typical day shown, so drawn at the bottom edge.").ToArray(),
        _ => HoverLines(point.Day, today),
    };

    /// <summary>Lays one quality's series out.</summary>
    /// <param name="series">The days, oldest first.</param>
    /// <param name="days">How many full days the time axis covers before today, which is on it too.</param>
    /// <param name="today">Today (UTC).</param>
    /// <param name="width">Plot width in pixels.</param>
    /// <param name="height">Plot height in pixels.</param>
    /// <param name="lineHeight">Text line height.</param>
    /// <param name="measure">Text width.</param>
    /// <param name="dateLabels">False to skip the date labels, for a pass that only needs the price labels.</param>
    /// <param name="metric">Which price of the day is plotted; the median when not given (the graph before 1.12.0.0).</param>
    /// <returns>The layout.</returns>
    public static SaleTrendLayout Layout(
        IReadOnlyList<SaleDayValue> series, int days, DateOnly today, float width, float height, float lineHeight,
        Func<string, float> measure, bool dateLabels = true, PastSalesMetric metric = PastSalesMetric.Median)
    {
        var first = today.AddDays(-days);
        var shown = series.Where(d => d.Day >= first && d.Day <= today).ToList();
        if (shown.Count == 0)
        {
            return new(Array.Empty<SaleTrendPoint>(), Array.Empty<SaleTrendLabel>(), Array.Empty<SaleTrendLabel>());
        }

        // A day priced far off the rest would flatten every other dot (OI-152), so the price scale is fitted to the other
        // days, and that day is pinned to the plot's edge and marked. With under three days none can be called the odd one.
        // 1.12.0.0: the figure is the chosen price of each day (lowest, median or highest), the median before.
        long? typical = shown.Count >= SaleDaySeries.OutlierMinLines ? Median.Of(shown.Select(d => PastSalesMetrics.ValueOf(d, metric))) : null;

        // The gil graph's own scale and tick maths, one axis slot per day, fed the chosen price as the only value.
        var values = shown.Where(d => ClipOf(PastSalesMetrics.ValueOf(d, metric), typical) == SaleTrendClip.None)
            .Select(d =>
            {
                var v = PastSalesMetrics.ValueOf(d, metric);
                return new BalancePoint(default, default, v, v, v, 0, 0, 0, 0);
            }).ToList();
        var scale = ChartLayout.Create(values, GilViewKind.Balance, width, height, slots: days + 1);
        var points = shown
            .Select(d =>
            {
                var value = PastSalesMetrics.ValueOf(d, metric);
                var clip = ClipOf(value, typical);
                var y = clip switch { SaleTrendClip.Above => 0f, SaleTrendClip.Below => height, _ => scale.ValueToY(value) };
                return new SaleTrendPoint(d, scale.IndexToX(d.Day.DayNumber - first.DayNumber), y) { Clip = clip };
            })
            .ToList();
        var dates = dateLabels
            ? DateLabels(scale, days, first, width, lineHeight / 2f, measure)
            : new List<SaleTrendLabel>();
        return new(points, PriceLabels(scale, lineHeight), dates);
    }

    // The outlier rule's factor and arithmetic, applied to the day figures of the chosen price instead of single sales.
    private static SaleTrendClip ClipOf(long value, long? typical) =>
        typical is not { } m ? SaleTrendClip.None
        : value > (Int128)m * SaleDaySeries.OutlierFactor ? SaleTrendClip.Above
        : value < m / SaleDaySeries.OutlierFactor ? SaleTrendClip.Below
        : SaleTrendClip.None;

    // Ticks are ascending, so their y falls; one too close to the one below it is dropped.
    private static List<SaleTrendLabel> PriceLabels(ChartLayout scale, float lineHeight)
    {
        var labels = new List<SaleTrendLabel>();
        var texts = scale.TickLabels;
        for (var i = 0; i < texts.Count; i++)
        {
            var y = scale.ValueToY(scale.Ticks[i]);
            if (labels.Count == 0 || labels[^1].Position - y >= lineHeight)
            {
                labels.Add(new SaleTrendLabel(y, texts[i]));
            }
        }

        return labels;
    }

    // Left to right, a date is labelled wherever it clears the label before it. Past a year the year is added, so no two read alike.
    private static List<SaleTrendLabel> DateLabels(ChartLayout scale, int days, DateOnly first, float width, float gap, Func<string, float> measure)
    {
        var labels = new List<SaleTrendLabel>();
        var format = days >= 365 ? "MMM d yyyy" : "MMM d";
        var free = 0f;
        var slot = width / (days + 1);
        for (var i = 0; i <= days; i++)
        {
            var centre = scale.IndexToX(i);
            if (centre < free)
            {
                // Straight to the first day that could fit, so a long range is not formatted and measured day by day.
                i += Math.Max(1, (int)((free - centre) / slot)) - 1;
                continue;
            }

            var text = first.AddDays(i).ToString(format, CultureInfo.InvariantCulture);
            var w = measure(text);
            var left = Math.Max(0f, Math.Min(centre - (w / 2f), width - w));
            if (left >= free && left + w <= width)
            {
                labels.Add(new SaleTrendLabel(left, text));
                free = left + w + gap;
            }
            else
            {
                i += Math.Max(1, (int)((free - left) / slot)) - 1;
            }
        }

        return labels;
    }
}
