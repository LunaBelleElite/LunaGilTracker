using System.Globalization;

namespace LunaGilTracker.Core.Ledger.Balance;

/// <summary>A rectangle in plot-local pixels (origin top-left, y down).</summary>
/// <param name="X">Left edge.</param>
/// <param name="Y">Top edge.</param>
/// <param name="Width">Width, never negative.</param>
/// <param name="Height">Height, never negative.</param>
public readonly record struct ChartRect(float X, float Y, float Width, float Height)
{
    /// <summary>The right edge.</summary>
    public float Right => X + Width;

    /// <summary>The bottom edge.</summary>
    public float Bottom => Y + Height;
}

/// <summary>The bars of one bucket.</summary>
/// <param name="Index">The bucket's index in the series.</param>
/// <param name="Made">The made bar (or the single crafted-profit bar).</param>
/// <param name="Spent">The spent bar; zero width for the single-bar view.</param>
/// <param name="NetY">The y of the net marker.</param>
/// <param name="MarkerLeft">The net marker's left x.</param>
/// <param name="MarkerRight">The net marker's right x.</param>
public sealed record ChartBar(int Index, ChartRect Made, ChartRect Spent, float NetY, float MarkerLeft, float MarkerRight);

/// <summary>One corner of the balance line.</summary>
/// <param name="X">The x in plot pixels.</param>
/// <param name="Y">The y in plot pixels.</param>
public readonly record struct ChartVertex(float X, float Y);

/// <summary>
/// Pure chart geometry in plain floats and doubles, in plot-local pixels (origin top-left, y down). It knows nothing
/// about drawing: it turns a series' points into an axis range, round tick values, bar rectangles, label positions
/// and the texts the chart shows.
/// </summary>
public sealed class ChartLayout
{
    /// <summary>The widest one bar may be, in unscaled pixels.</summary>
    public const float MaxBarThickness = 24f;

    /// <summary>The gap between the made and spent bar of one bucket, in unscaled pixels.</summary>
    public const float BarGap = 2f;

    /// <summary>The least distance between two x labels, in pixels.</summary>
    public const float LabelSpacing = 60f;

    private readonly int _count;
    private readonly int _points;
    private readonly float _width;
    private readonly float _height;
    private readonly IReadOnlyList<ChartBar> _bars;
    private readonly float _room;

    private ChartLayout(int count, int points, float width, float height, double min, double max, IReadOnlyList<double> ticks, IReadOnlyList<ChartBar> bars, float room = 0f)
    {
        _room = room;
        _count = count;
        _points = points;
        _width = width;
        _height = height;
        Min = min;
        Max = max;
        Ticks = ticks;
        _bars = bars;
    }

    /// <summary>The value at the bottom of the plot.</summary>
    public double Min { get; }

    /// <summary>The value at the top of the plot. Always above <see cref="Min"/> by at least 2.</summary>
    public double Max { get; }

    /// <summary>Round y-axis values, ascending, three to five of them, all inside [Min, Max].</summary>
    public IReadOnlyList<double> Ticks { get; }

    /// <summary>The y-axis texts, one per tick: compact, with more decimals when two ticks would otherwise read alike.</summary>
    public IReadOnlyList<string> TickLabels => Distinct(Ticks.Select(t => (long)t).ToArray());

    /// <summary>The texts of the High and Low figures: compact, with more decimals when they differ but would read alike.</summary>
    /// <param name="high">The highest balance.</param>
    /// <param name="low">The lowest balance.</param>
    /// <returns>Both texts.</returns>
    public static (string High, string Low) ExtremeLabels(long high, long low)
    {
        var texts = Distinct(new[] { high, low });
        return (texts[0], texts[1]);
    }

    /// <summary>The bars, one per bucket; empty for the balance view.</summary>
    public IReadOnlyList<ChartBar> Bars => _bars;

    /// <summary>Lays a series out.</summary>
    /// <remarks>
    /// Balance: the range is tight to the lowest and highest balance plus 8 percent padding each side (at least 1 gil), so a
    /// flat series still has height; ticks sit inside the range, and when the chosen step would leave fewer than three
    /// ticks the range is widened to the nearer extra ticks until three fit. Bar views: the range always includes zero and is
    /// widened to whole tick steps, so zero is a tick. Ticks use 1, 2 or 5 times a power of ten, the smallest step
    /// that gives at most five of them. Every bucket owns an equal slot; its x is the slot centre. Slots past the last point
    /// (time still to come) stay empty. A scale that is negative,
    /// zero or NaN counts as 0, so no rectangle ever has a negative width.
    /// </remarks>
    /// <param name="points">The series points, oldest first.</param>
    /// <param name="view">Which series is drawn.</param>
    /// <param name="plotWidth">The plot's width in pixels.</param>
    /// <param name="plotHeight">The plot's height in pixels.</param>
    /// <param name="scale">The UI scale applied to bar thickness and gap.</param>
    /// <param name="slots">How many equal slots the x axis has; 0, or fewer than the points, means one per point.</param>
    /// <param name="labelRoom">
    /// The pixels the balance view keeps free above <see cref="Max"/> and below <see cref="Min"/>, so a label above the highest
    /// point or below the lowest does not sit on the line. Ignored when it is over a quarter of the plot height.
    /// </param>
    /// <returns>The layout.</returns>
    public static ChartLayout Create(IReadOnlyList<BalancePoint> points, GilViewKind view, float plotWidth, float plotHeight, float scale = 1f, int slots = 0, float labelRoom = 0f)
    {
        var n = points.Count;
        double lo, hi;
        var bars = view != GilViewKind.Balance;
        if (!bars)
        {
            lo = n == 0 ? 0 : points.Min(p => Math.Min(p.Low, p.Closing));
            hi = n == 0 ? 0 : points.Max(p => Math.Max(p.High, p.Closing));
            var pad = hi > lo ? (hi - lo) * 0.08 : Math.Max(1.0, Math.Abs(lo) * 0.05);
            lo = Math.Floor(lo - pad);
            hi = Math.Ceiling(hi + pad);
        }
        else
        {
            lo = 0;
            hi = 0;
            foreach (var p in points)
            {
                foreach (var v in view == GilViewKind.MadeVsSpent ? new[] { p.Made, p.Spent, p.Net } : new[] { p.CraftedProfit })
                {
                    lo = Math.Min(lo, v);
                    hi = Math.Max(hi, v);
                }
            }

            if (hi - lo < 2)
            {
                hi = lo + 2;
            }
        }

        scale = scale > 0f ? scale : 0f; // a negative, NaN or zero scale draws zero-width bars, never negative ones
        var step = PickStep(lo, hi, bars);
        if (bars)
        {
            lo = Math.Floor(lo / step) * step;
            hi = Math.Ceiling(hi / step) * step;
        }
        else
        {
            (lo, hi) = WidenToThreeTicks(lo, hi, step);
        }

        var ticks = TicksIn(lo, hi, step);
        var count = Math.Max(slots, n);
        var room = !bars && labelRoom > 0f && labelRoom * 4f <= plotHeight ? labelRoom : 0f;
        var layout = new ChartLayout(count, n, plotWidth, plotHeight, lo, hi, ticks, Array.Empty<ChartBar>(), room);
        return bars ? new ChartLayout(count, n, plotWidth, plotHeight, lo, hi, ticks, layout.BuildBars(points, view, scale)) : layout;
    }

    /// <summary>Maps a value to a plot y (0 at the top, the plot height at <see cref="Min"/>).</summary>
    /// <param name="value">The value.</param>
    /// <returns>The y in pixels.</returns>
    public float ValueToY(double value) => (float)(_height - _room - ((value - Min) / (Max - Min) * (_height - (2f * _room))));

    /// <summary>The x of a bucket's centre.</summary>
    /// <param name="index">The bucket index.</param>
    /// <returns>The x in pixels.</returns>
    public float IndexToX(int index) => (index + 0.5f) * _width / Math.Max(1, _count);

    /// <summary>The balance line's corners.</summary>
    /// <param name="points">The series points this layout was made from.</param>
    /// <param name="opening">The balance the window opened with.</param>
    /// <returns>The corners.</returns>
    public IReadOnlyList<ChartVertex> BalanceLine(IReadOnlyList<BalancePoint> points, long opening)
    {
        var result = new List<ChartVertex>(points.Count + 1);
        for (var i = 0; i < points.Count; i++)
        {
            if (!points[i].HasBalance)
            {
                continue;
            }

            if (result.Count == 0)
            {
                result.Add(new ChartVertex(i * _width / Math.Max(1, _count), ValueToY(opening)));
            }

            result.Add(new ChartVertex(IndexToX(i), ValueToY(points[i].Closing)));
        }

        return result;
    }

    /// <summary>The first buckets holding the highest and the lowest balance, among those whose balance is known.</summary>
    /// <param name="points">The series points.</param>
    /// <returns>Both indices; 0 when no balance is known.</returns>
    public static (int High, int Low) ExtremeIndices(IReadOnlyList<BalancePoint> points)
    {
        var hi = -1;
        var lo = -1;
        for (var i = 0; i < points.Count; i++)
        {
            if (!points[i].HasBalance)
            {
                continue;
            }

            hi = hi < 0 || points[i].High > points[hi].High ? i : hi;
            lo = lo < 0 || points[i].Low < points[lo].Low ? i : lo;
        }

        return (Math.Max(hi, 0), Math.Max(lo, 0));
    }

    /// <summary>The short x-axis label of an axis slot, in the same style as a bucket's.</summary>
    /// <param name="slot">The slot.</param>
    /// <param name="zone">The zone to show it in.</param>
    /// <returns>The label.</returns>
    public static string AxisText(BucketSpan slot, TimeZoneInfo zone) => AxisText(slot.Start, slot.End, zone);

    /// <summary>True when the chart has nothing to draw. The balance view of a series with a gil reading always has something.</summary>
    /// <param name="series">The series.</param>
    /// <param name="view">The shown series.</param>
    /// <returns>True for the "no gil activity" state.</returns>
    public static bool IsEmpty(BalanceSeriesResult series, GilViewKind view) =>
        !(view == GilViewKind.Balance && !series.IsRelative) && IsEmpty(series.Points, view);

    /// <summary>The bucket whose slot contains an x, the x clamped to the axis.</summary>
    /// <param name="x">The x in plot pixels.</param>
    /// <returns>The bucket index, or -1 over a slot that has no bucket yet, or when there are no buckets.</returns>
    public int NearestIndex(float x)
    {
        if (_points == 0)
        {
            return -1;
        }

        var slot = _width / _count;
        var index = Math.Clamp((int)Math.Floor(x / slot), 0, _count - 1);
        return index < _points ? index : -1;
    }

    /// <summary>The slots that get an x label: the first, then every few so labels stay at least 60 pixels apart.</summary>
    /// <returns>Ascending slot indices; empty when there are no slots.</returns>
    public IReadOnlyList<int> LabelIndices()
    {
        var result = new List<int>();
        if (_count == 0)
        {
            return result;
        }

        var slot = _width / _count;
        var stride = Math.Max(1, (int)Math.Ceiling((LabelSpacing - 0.001f) / Math.Max(slot, 0.0001f)));
        for (var i = 0; i < _count; i += stride)
        {
            result.Add(i);
        }

        return result;
    }

    /// <summary>
    /// Compact money: whole numbers below 10,000 with thousands separators (999, 1,234, 9,999); from 10,000 three
    /// significant digits with a suffix (12.3k, 123k, 1.23M, 45.6M, 1.23B, 1.23T), trailing zeros dropped, and a value
    /// that rounds up to 1000 of its unit moves to the next unit (999,999 is 1M). The top unit, T, has nowhere to move to, so
    /// from 1000T up it is a whole number with thousands separators (1,000T, 9,223,372T) and never reads as a bare 1000.
    /// A negative value has a leading minus.
    /// </summary>
    /// <param name="value">Gil.</param>
    /// <returns>The short text.</returns>
    public static string Compact(long value) => Compact(value, 0);

    // The compact texts, all with the fewest extra decimals that keep different values apart. 12 extra decimals write a T value
    // out in full, so the last round always tells them apart.
    private static string[] Distinct(IReadOnlyList<long> values)
    {
        var wanted = values.Distinct().Count();
        for (var extra = 0; ; extra++)
        {
            var texts = values.Select(v => Compact(v, extra)).ToArray();
            if (extra >= 12 || texts.Distinct().Count() == wanted)
            {
                return texts;
            }
        }
    }

    private static string Compact(long value, int extra)
    {
        var abs = Math.Abs((decimal)value);
        var sign = value < 0 ? "-" : string.Empty;
        if (abs < 10000)
        {
            return sign + abs.ToString("N0", CultureInfo.InvariantCulture);
        }

        var units = new (decimal Size, string Suffix)[] { (1e3m, "k"), (1e6m, "M"), (1e9m, "B"), (1e12m, "T") };
        var u = 0;
        while (u + 1 < units.Length && abs >= units[u + 1].Size)
        {
            u++;
        }

        var scaled = Round3(abs / units[u].Size, extra);
        if (scaled >= 1000 && u + 1 < units.Length)
        {
            u++;
            scaled = Round3(abs / units[u].Size, extra);
        }

        return sign + scaled.ToString("#,##0." + new string('#', 2 + extra), CultureInfo.InvariantCulture) + units[u].Suffix;
    }

    /// <summary>The chart's title line.</summary>
    /// <param name="isRelative">True when the series has no snapshot anchor and starts at 0.</param>
    /// <param name="view">The shown series.</param>
    /// <param name="includesRetainers">True when the balances include the retainers' gil.</param>
    /// <returns>
    /// "Net since tracking began" when relative; "Total gil (with retainers)" for the balance view with retainers; otherwise "Gil balance".
    /// </returns>
    public static string Title(bool isRelative, GilViewKind view = GilViewKind.Balance, bool includesRetainers = false) =>
        isRelative ? "Net since tracking began"
        : includesRetainers && view == GilViewKind.Balance ? "Total gil (with retainers)"
        : "Gil balance";

    /// <summary>
    /// The local-time heading of a bucket, in the style of its width (inferred from its span): hour "MMM d HH:mm", day "MMM d",
    /// week "Week of MMM d", month "MMM yyyy".
    /// </summary>
    /// <param name="point">The bucket.</param>
    /// <param name="zone">The zone to show it in.</param>
    /// <returns>The heading.</returns>
    public static string BucketText(BalancePoint point, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(point.BucketStart, zone).DateTime;
        var span = point.BucketEnd - point.BucketStart;
        var c = CultureInfo.InvariantCulture;
        if (span <= TimeSpan.FromMinutes(90))
        {
            return local.ToString("MMM d HH:mm", c);
        }

        if (span <= TimeSpan.FromHours(26))
        {
            return local.ToString("MMM d", c);
        }

        return span <= TimeSpan.FromDays(8) ? "Week of " + local.ToString("MMM d", c) : local.ToString("MMM yyyy", c);
    }

    /// <summary>The tooltip's lines for one bucket: the heading, then each relevant figure named in words with full thousands separators.</summary>
    /// <param name="point">The bucket.</param>
    /// <param name="view">The shown series.</param>
    /// <param name="zone">The zone for the heading.</param>
    /// <param name="includesRetainers">True when the balances include the retainers' gil.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<string> TooltipLines(BalancePoint point, GilViewKind view, TimeZoneInfo zone, bool includesRetainers = false)
    {
        var lines = new List<string> { BucketText(point, zone) };
        if (view == GilViewKind.CraftedProfit)
        {
            lines.Add("Crafted profit: " + Gil(point.CraftedProfit));
            return lines;
        }

        if (view == GilViewKind.Balance)
        {
            lines.Add((includesRetainers ? "Closing total: " : "Closing balance: ") + (point.HasBalance ? Gil(point.Closing) : "not recorded yet"));
        }

        lines.Add("Made: " + Gil(point.Made));
        lines.Add("Spent: " + Gil(point.Spent));
        lines.Add("Net: " + Gil(point.Net));
        return lines;
    }

    /// <summary>The short x-axis label of a bucket, local time: hour "HH:mm", day and week "MMM d", month "MMM".</summary>
    /// <param name="point">The bucket.</param>
    /// <param name="zone">The zone to show it in.</param>
    /// <returns>The label.</returns>
    public static string AxisText(BalancePoint point, TimeZoneInfo zone) => AxisText(point.BucketStart, point.BucketEnd, zone);

    private static string AxisText(DateTimeOffset start, DateTimeOffset end, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(start, zone).DateTime;
        var span = end - start;
        var c = CultureInfo.InvariantCulture;
        if (span <= TimeSpan.FromMinutes(90))
        {
            return local.ToString("HH:mm", c);
        }

        return local.ToString(span <= TimeSpan.FromDays(8) ? "MMM d" : "MMM", c);
    }

    /// <summary>True when a view has nothing to draw: no buckets, or every figure the view shows is zero.</summary>
    /// <param name="points">The series points.</param>
    /// <param name="view">The shown series.</param>
    /// <returns>True for the "no gil activity" state.</returns>
    public static bool IsEmpty(IReadOnlyList<BalancePoint> points, GilViewKind view) => view switch
    {
        GilViewKind.MadeVsSpent => points.All(p => p.Made == 0 && p.Spent == 0),
        GilViewKind.CraftedProfit => points.All(p => p.CraftedProfit == 0),
        _ => points.All(p => p.Closing == 0 && p.Low == 0 && p.High == 0 && p.Made == 0 && p.Spent == 0),
    };

    /// <summary>The legend entries of a view, so colour is never the only cue.</summary>
    /// <param name="view">The shown series.</param>
    /// <param name="includesRetainers">True when the balances include the retainers' gil.</param>
    /// <returns>The labels, in drawing order.</returns>
    public static IReadOnlyList<string> LegendLabels(GilViewKind view, bool includesRetainers = false) => view switch
    {
        GilViewKind.Balance => new[] { includesRetainers ? "Total gil" : "Balance" },
        GilViewKind.MadeVsSpent => new[] { "Made", "Spent", "Net" },
        GilViewKind.CraftedProfit => new[] { "Crafted profit" },
        _ => Array.Empty<string>(),
    };

    private static string Gil(long v) => v.ToString("N0", CultureInfo.InvariantCulture) + " gil";

    private static decimal Round3(decimal scaled, int extra) =>
        Math.Round(scaled, (scaled < 10 ? 2 : scaled < 100 ? 1 : 0) + extra, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The smallest 1, 2 or 5 times a power of ten that gives at most five ticks. The search runs to 5 x 10^20, past any
    /// range a long can span, so five ticks always hold.
    /// </summary>
    private static double PickStep(double lo, double hi, bool widened)
    {
        double step = 1;
        for (var e = 0; e <= 20; e++)
        {
            foreach (var m in new[] { 1d, 2d, 5d })
            {
                step = m * Math.Pow(10, e);
                if (TickCount(lo, hi, step, widened) <= 5)
                {
                    return step;
                }
            }
        }

        return step;
    }

    private static double TickCount(double lo, double hi, double step, bool widened) => widened
        ? Math.Ceiling(hi / step) - Math.Floor(lo / step) + 1
        : Math.Floor(hi / step) - Math.Ceiling(lo / step) + 1;

    /// <summary>
    /// A tight range can hold fewer than three ticks of the chosen step (81,173 to 92,101 holds two at 5,000 and six at
    /// 2,000). Rather than break the 1/2/5 steps, the range is widened to the nearer extra ticks until three fit.
    /// </summary>
    private static (double Lo, double Hi) WidenToThreeTicks(double lo, double hi, double step)
    {
        var first = Math.Ceiling(lo / step);
        var last = Math.Floor(hi / step);
        while (last - first + 1 < 3)
        {
            var below = lo - ((first - 1) * step);
            var above = ((last + 1) * step) - hi;
            if (below <= above)
            {
                first--;
                lo = Math.Min(lo, first * step);
            }
            else
            {
                last++;
                hi = Math.Max(hi, last * step);
            }
        }

        return (lo, hi);
    }

    private static List<double> TicksIn(double lo, double hi, double step)
    {
        var ticks = new List<double>();
        for (var k = Math.Ceiling(lo / step); k * step <= hi; k++)
        {
            ticks.Add(k * step);
        }

        return ticks;
    }

    private List<ChartBar> BuildBars(IReadOnlyList<BalancePoint> points, GilViewKind view, float scale)
    {
        var result = new List<ChartBar>(points.Count);
        var slot = _width / Math.Max(1, _count);
        var thick = MaxBarThickness * scale;
        var gap = BarGap * scale;
        var zero = ValueToY(0);
        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var cx = IndexToX(i);
            if (view == GilViewKind.CraftedProfit)
            {
                var w = Math.Min(thick, slot * 0.8f);
                result.Add(new ChartBar(i, Bar(cx - w / 2, w, zero, ValueToY(p.CraftedProfit)), new ChartRect(cx, zero, 0, 0), zero, cx - w / 2, cx + w / 2));
                continue;
            }

            var pair = Math.Min(slot * 0.8f, (2 * thick) + gap);
            var g = Math.Min(gap, pair / 3);
            var each = (pair - g) / 2;
            var left = cx - (each + g / 2);
            var rightX = cx + g / 2;
            var netY = ValueToY(p.Net);
            result.Add(new ChartBar(i, Bar(left, each, zero, ValueToY(p.Made)), Bar(rightX, each, zero, ValueToY(p.Spent)), netY, left, rightX + each));
        }

        return result;
    }

    private static ChartRect Bar(float x, float width, float zeroY, float valueY) =>
        new(x, Math.Min(zeroY, valueY), width, Math.Abs(zeroY - valueY));
}
