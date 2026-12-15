using System.Globalization;
using LunaGilTracker.Core.Ledger.Views;

namespace LunaGilTracker.Core.Ledger.Balance;

/// <summary>One corner of a chart line or shaded area.</summary>
/// <param name="X">The x in plot pixels.</param>
/// <param name="Y">The y in plot pixels.</param>
public readonly record struct ChartVertex(float X, float Y);

/// <summary>Which colour a line or legend entry takes; the drawing code maps it to the theme.</summary>
public enum ChartTone
{
    /// <summary>The balance line.</summary>
    Accent,

    /// <summary>Gil coming in, or a profit.</summary>
    Gain,

    /// <summary>Gil going out, or a loss.</summary>
    Loss,

    /// <summary>A figure with nothing drawn for it (net).</summary>
    Plain,
}

/// <summary>One running-total line of the made-vs-spent or crafted-profit view.</summary>
/// <param name="Tone">The line's colour.</param>
/// <param name="Total">The running total at the last bucket.</param>
/// <param name="Corners">Zero at the left edge, then the running total at each bucket's slot centre; empty with no buckets.</param>
/// <param name="Shading">
/// The polygons filling the area between the line and zero, of three or four corners, convex and clockwise on screen. A
/// segment that crosses zero is split there, so no polygon crosses itself.
/// </param>
public sealed record ChartLine(ChartTone Tone, long Total, IReadOnlyList<ChartVertex> Corners, IReadOnlyList<IReadOnlyList<ChartVertex>> Shading);

/// <summary>One entry of the chart's legend.</summary>
/// <param name="Tone">The swatch colour; <see cref="ChartTone.Plain"/> has no swatch.</param>
/// <param name="Label">The text.</param>
public sealed record ChartLegendEntry(ChartTone Tone, string Label);

/// <summary>
/// Pure chart geometry in plain floats and doubles, in plot-local pixels (origin top-left, y down). It knows nothing
/// about drawing: it turns a series' points into an axis range, round tick values, line and shading corners, label positions
/// and the texts the chart shows.
/// </summary>
public sealed class ChartLayout
{
    /// <summary>The least distance between two x labels, in pixels.</summary>
    public const float LabelSpacing = 60f;

    private readonly int _count;
    private readonly int _points;
    private readonly float _width;
    private readonly float _height;
    private readonly IReadOnlyList<ChartLine> _lines;
    private readonly float _room;

    private ChartLayout(int count, int points, float width, float height, double min, double max, IReadOnlyList<double> ticks, IReadOnlyList<ChartLine> lines, float room = 0f)
    {
        _room = room;
        _count = count;
        _points = points;
        _width = width;
        _height = height;
        Min = min;
        Max = max;
        Ticks = ticks;
        _lines = lines;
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

    /// <summary>
    /// The running-total lines: made then spent for that view, one for crafted profit, none for the balance view.
    /// </summary>
    public IReadOnlyList<ChartLine> Lines => _lines;

    /// <summary>Lays a series out.</summary>
    /// <remarks>
    /// Balance: the range is tight to the lowest and highest balance plus 8 percent padding each side (at least 1 gil), so a
    /// flat series still has height; ticks sit inside the range, and when the chosen step would leave fewer than three
    /// ticks the range is widened to the nearer extra ticks until three fit. Running-total views: the range covers zero and
    /// every running total and is widened to whole tick steps, so zero is a tick. Ticks use 1, 2 or 5 times a power of ten,
    /// the smallest step that gives at most five of them. Every bucket owns an equal slot; its x is the slot centre. Slots
    /// past the last point (time still to come) stay empty.
    /// </remarks>
    /// <param name="points">The series points, oldest first.</param>
    /// <param name="view">Which series is drawn.</param>
    /// <param name="plotWidth">The plot's width in pixels.</param>
    /// <param name="plotHeight">The plot's height in pixels.</param>
    /// <param name="slots">How many equal slots the x axis has; 0, or fewer than the points, means one per point.</param>
    /// <param name="labelRoom">
    /// The pixels the balance view keeps free above <see cref="Max"/> and below <see cref="Min"/>, so a label above the highest
    /// point or below the lowest does not sit on the line. Ignored when it is over a quarter of the plot height.
    /// </param>
    /// <returns>The layout.</returns>
    public static ChartLayout Create(IReadOnlyList<BalancePoint> points, GilViewKind view, float plotWidth, float plotHeight, int slots = 0, float labelRoom = 0f)
    {
        var n = points.Count;
        double lo, hi;
        var totals = view != GilViewKind.Balance;
        var lines = totals ? RunningLines(points, view) : new List<(ChartTone Tone, long[] Totals)>();
        if (!totals)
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
            foreach (var v in lines.SelectMany(l => l.Totals))
            {
                lo = Math.Min(lo, v);
                hi = Math.Max(hi, v);
            }

            if (hi - lo < 2)
            {
                hi = lo + 2;
            }
        }

        var step = PickStep(lo, hi, totals);
        if (totals)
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
        var room = !totals && labelRoom > 0f && labelRoom * 4f <= plotHeight ? labelRoom : 0f;
        var layout = new ChartLayout(count, n, plotWidth, plotHeight, lo, hi, ticks, Array.Empty<ChartLine>(), room);
        return totals ? new ChartLayout(count, n, plotWidth, plotHeight, lo, hi, ticks, layout.BuildLines(lines)) : layout;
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

    /// <summary>
    /// The x labels and the slots they sit under. An hourly axis longer than two days is labelled by day, at each local
    /// midnight; every other axis labels evenly spaced slots with <see cref="AxisText(BucketSpan, TimeZoneInfo)"/>.
    /// </summary>
    /// <param name="axis">The series axis this layout was made for.</param>
    /// <param name="zone">The zone to show times in.</param>
    /// <returns>Slot index and text, left to right.</returns>
    public IReadOnlyList<(int Index, string Text)> XLabels(IReadOnlyList<BucketSpan> axis, TimeZoneInfo zone)
    {
        var byDay = axis.Count > 0 && axis[0].End - axis[0].Start <= TimeSpan.FromMinutes(90)
            && axis[^1].End - axis[0].Start > TimeSpan.FromHours(48);
        if (!byDay)
        {
            // Month labels over more than one year name the year, or two different months would read alike.
            var years = axis.Count > 0 && axis[0].End - axis[0].Start > TimeSpan.FromDays(8)
                && TimeZoneInfo.ConvertTime(axis[0].Start, zone).Year != TimeZoneInfo.ConvertTime(axis[^1].Start, zone).Year;
            return LabelIndices().Where(i => i < axis.Count)
                .Select(i => (i, years
                    ? TimeZoneInfo.ConvertTime(axis[i].Start, zone).ToString("MMM \\'yy", CultureInfo.InvariantCulture)
                    : AxisText(axis[i], zone)))
                .ToArray();
        }

        var result = new List<(int Index, string Text)>();
        for (var i = 0; i < axis.Count; i++)
        {
            var local = TimeZoneInfo.ConvertTime(axis[i].Start, zone);
            var newDay = i == 0 ? local.Hour == 0 : local.Date != TimeZoneInfo.ConvertTime(axis[i - 1].Start, zone).Date;
            if (newDay && (result.Count == 0 || IndexToX(i) - IndexToX(result[^1].Index) >= LabelSpacing - 0.001f))
            {
                result.Add((i, local.ToString("MMM d", CultureInfo.InvariantCulture)));
            }
        }

        return result;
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
    /// "Net since tracking began" when relative; empty for the balance view with retainers (the window's "Total wealth" line already says it); otherwise "Gil balance".
    /// </returns>
    public static string Title(bool isRelative, GilViewKind view = GilViewKind.Balance, bool includesRetainers = false) =>
        isRelative ? "Net since tracking began"
        : includesRetainers && view == GilViewKind.Balance ? string.Empty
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
            lines.Add((includesRetainers ? "Total at end: " : "Gil at end: ") + (point.HasBalance ? Gil(point.Closing) : "not recorded yet"));
        }

        lines.Add("Made: " + Gil(point.Made));
        lines.Add("Spent: " + Gil(point.Spent));
        lines.Add("Net: " + Gil(point.Net));
        return lines;
    }

    /// <summary>The tooltip's lines for the bucket at an index, with the running totals up to it for the running-total views.</summary>
    /// <param name="points">The series points.</param>
    /// <param name="index">The hovered bucket.</param>
    /// <param name="view">The shown series.</param>
    /// <param name="zone">The zone for the heading.</param>
    /// <param name="includesRetainers">True when the balances include the retainers' gil.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<string> TooltipLines(IReadOnlyList<BalancePoint> points, int index, GilViewKind view, TimeZoneInfo zone, bool includesRetainers = false)
    {
        var lines = new List<string>(TooltipLines(points[index], view, zone, includesRetainers));
        if (view == GilViewKind.MadeVsSpent)
        {
            var totals = RunningLines(points, view);
            lines.Add("Made so far: " + Gil(totals[0].Totals[index]));
            lines.Add("Spent so far: " + Gil(totals[1].Totals[index]));
            lines.Add("Net so far: " + Gil(Running(points, p => p.Net)[index]));
        }
        else if (view == GilViewKind.CraftedProfit)
        {
            lines.Add("Crafted profit so far: " + Gil(RunningLines(points, view)[0].Totals[index]));
        }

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
    /// <param name="points">The series points; the made-vs-spent view shows their totals.</param>
    /// <param name="includesRetainers">True when the balances include the retainers' gil.</param>
    /// <returns>The entries, in drawing order.</returns>
    public static IReadOnlyList<ChartLegendEntry> Legend(GilViewKind view, IReadOnlyList<BalancePoint> points, bool includesRetainers = false)
    {
        switch (view)
        {
            case GilViewKind.Balance:
                // One line, so there is nothing to tell apart.
                return Array.Empty<ChartLegendEntry>();
            case GilViewKind.MadeVsSpent:
                var lines = RunningLines(points, view);
                var net = Last(Running(points, p => p.Net));
                return new[]
                {
                    new ChartLegendEntry(ChartTone.Gain, "Made " + Compact(Last(lines[0].Totals))),
                    new ChartLegendEntry(ChartTone.Loss, "Spent " + Compact(Last(lines[1].Totals))),
                    new ChartLegendEntry(ChartTone.Plain, "Net " + (net > 0 ? "+" : string.Empty) + Compact(net)),
                };
            case GilViewKind.CraftedProfit:
                return new[] { new ChartLegendEntry(RunningLines(points, view)[0].Tone, "Crafted profit") };
            default:
                return Array.Empty<ChartLegendEntry>();
        }
    }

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

    // The made and spent running totals, or the crafted-profit one, each with its colour. The sums saturate like BalanceSeries'.
    private static List<(ChartTone Tone, long[] Totals)> RunningLines(IReadOnlyList<BalancePoint> points, GilViewKind view)
    {
        if (view == GilViewKind.MadeVsSpent)
        {
            return new() { (ChartTone.Gain, Running(points, p => p.Made)), (ChartTone.Loss, Running(points, p => p.Spent)) };
        }

        var profit = Running(points, p => p.CraftedProfit);
        return new() { (Last(profit) < 0 ? ChartTone.Loss : ChartTone.Gain, profit) };
    }

    private static long[] Running(IReadOnlyList<BalancePoint> points, Func<BalancePoint, long> figure)
    {
        var totals = new long[points.Count];
        var sum = 0L;
        for (var i = 0; i < points.Count; i++)
        {
            sum = Saturating.Add(sum, figure(points[i]));
            totals[i] = sum;
        }

        return totals;
    }

    private static long Last(long[] totals) => totals.Length == 0 ? 0 : totals[^1];

    private List<ChartLine> BuildLines(List<(ChartTone Tone, long[] Totals)> lines) =>
        lines.Select(l => BuildLine(l.Tone, l.Totals)).ToList();

    // Zero at the left edge, then one corner per bucket at its slot centre; the shading is built segment by segment.
    private ChartLine BuildLine(ChartTone tone, long[] totals)
    {
        var corners = new List<ChartVertex>(totals.Length + 1);
        var shading = new List<IReadOnlyList<ChartVertex>>(totals.Length);
        var zero = ValueToY(0);
        var previous = 0L;
        for (var i = 0; i < totals.Length; i++)
        {
            if (i == 0)
            {
                corners.Add(new ChartVertex(0f, zero));
            }

            var a = corners[^1];
            var b = new ChartVertex(IndexToX(i), ValueToY(totals[i]));
            corners.Add(b);
            Shade(shading, a, b, previous, totals[i], zero);
            previous = totals[i];
        }

        return new ChartLine(tone, Last(totals), corners, shading);
    }

    // A segment from one side of zero to the other is cut where it meets zero, so no polygon crosses itself.
    private static void Shade(List<IReadOnlyList<ChartVertex>> shading, ChartVertex a, ChartVertex b, long from, long to, float zero)
    {
        if ((from > 0 && to < 0) || (from < 0 && to > 0))
        {
            var t = from / ((double)from - to);
            var cross = new ChartVertex((float)(a.X + (t * (b.X - a.X))), zero);
            Shade(shading, a, cross, from, 0, zero);
            Shade(shading, cross, b, 0, to, zero);
            return;
        }

        if (from == 0 && to == 0)
        {
            return;
        }

        var aZero = new ChartVertex(a.X, zero);
        var bZero = new ChartVertex(b.X, zero);

        // Clockwise on screen: the line is the top edge above zero and the bottom edge below it. An end that is on zero
        // gives the same corner twice, which leaves a triangle.
        var corners = from > 0 || to > 0 ? new[] { a, b, bZero, aZero } : new[] { aZero, bZero, b, a };
        shading.Add(corners.Distinct().ToArray());
    }
}
