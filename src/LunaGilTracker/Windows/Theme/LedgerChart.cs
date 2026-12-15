using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui.Tips;

namespace LunaGilTracker.Windows.Theme;

/// <summary>
/// The gil chart, drawn with the window draw list only: a balance line, made and spent running-total lines, or a
/// crafted-profit running-total line. The geometry comes from <see cref="ChartLayout"/>; this class only turns it into
/// draw calls. It reads the series it is given, fetches nothing and never throws.
/// </summary>
public static class LedgerChart
{
    private const string EmptyText = "No gil activity in this range yet.";

    /// <summary>Draws the chart in the next <paramref name="size"/> pixels of the current window and reserves that space.</summary>
    /// <param name="id">A label unique within the window; the hover area is keyed on it.</param>
    /// <param name="size">The whole chart's size in pixels, title and axes included.</param>
    /// <param name="series">The points to show.</param>
    /// <param name="view">Which series to draw.</param>
    /// <param name="theme">The colours.</param>
    public static void Draw(string id, Vector2 size, BalanceSeriesResult series, GilViewKind view, LedgerTheme theme)
    {
        var reserved = false;
        try
        {
            DrawCore(id, size, series, view, theme, ref reserved);
        }
        catch
        {
            // A chart must never take the window down; draw nothing further.
            if (!reserved)
            {
                ImGui.Dummy(size);
            }
        }
    }

    private static void DrawCore(string id, Vector2 size, BalanceSeriesResult series, GilViewKind view, LedgerTheme theme, ref bool reserved)
    {
        var s = ImGuiHelpers.GlobalScale;
        var origin = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        var line = ImGui.GetTextLineHeight();
        var pad = 4f * s;

        // Reserve the space and own the hover area in one call; draw-list calls do not move the cursor.
        ImGui.InvisibleButton("##chart_" + id, size);
        reserved = true;
        var hovered = ImGui.IsItemHovered();

        // The heading and the colour key each take a line only when there is one; without them the plot moves up.
        var headerY = origin.Y;
        var title = ChartLayout.Title(series.IsRelative, view, series.IncludesRetainers);
        if (title.Length > 0)
        {
            dl.AddText(origin, theme.Text, title);
            headerY += line + pad;
        }

        if (ChartLayout.Legend(view, series.Points, series.IncludesRetainers).Count > 0)
        {
            DrawLegend(dl, new Vector2(origin.X, headerY), view, series, theme, s, line);
            headerY += line;
        }

        if (ChartLayout.IsEmpty(series, view))
        {
            var w = ImGui.CalcTextSize(EmptyText);
            dl.AddText(new Vector2(origin.X + ((size.X - w.X) / 2f), origin.Y + ((size.Y - w.Y) / 2f)), theme.TextMuted, EmptyText);
            return;
        }

        // At least half a line, so the top value label is not drawn above the chart.
        var top = headerY + Math.Max(6f * s, (line / 2f) + (2f * s));
        var axisW = 0f;
        var layoutProbe = ChartLayout.Create(series.Points, view, 100f, 100f);
        foreach (var t in layoutProbe.TickLabels)
        {
            axisW = Math.Max(axisW, ImGui.CalcTextSize(t).X);
        }

        var plotMin = new Vector2(origin.X + axisW + (8f * s), top);
        var plotMax = new Vector2(origin.X + size.X - pad, origin.Y + size.Y - line - pad);
        var plotW = plotMax.X - plotMin.X;
        var plotH = plotMax.Y - plotMin.Y;
        if (plotW < 20f * s || plotH < 20f * s)
        {
            return;
        }

        var layout = ChartLayout.Create(series.Points, view, plotW, plotH, series.Axis.Count, line + (2f * s));
        var zone = TimeZoneInfo.Local;

        // Dashed horizontal gridlines with compact value labels.
        var tickLabels = layout.TickLabels;
        for (var t = 0; t < tickLabels.Count; t++)
        {
            var y = plotMin.Y + layout.ValueToY(layout.Ticks[t]);
            Dashed(dl, plotMin.X, plotMax.X, y, theme.Rule, s);
            var text = tickLabels[t];
            var tw = ImGui.CalcTextSize(text).X;
            dl.AddText(new Vector2(plotMin.X - (6f * s) - tw, y - (line / 2f)), theme.TextMuted, text);
        }

        // X labels, thinned so they never touch.
        foreach (var (i, text) in layout.XLabels(series.Axis, zone))
        {
            var tw = ImGui.CalcTextSize(text).X;
            var x = Math.Clamp(plotMin.X + layout.IndexToX(i) - (tw / 2f), origin.X, origin.X + size.X - tw);
            dl.AddText(new Vector2(x, plotMax.Y + (2f * s)), theme.TextMuted, text);
        }

        // 5 px on the left so the balance line's starting dot, which sits on the edge, is not cut in half. A running-total
        // line can end on the top, bottom or right edge, so those views leave room for its end dot there too.
        var totals = view != GilViewKind.Balance;
        dl.PushClipRect(
            plotMin - new Vector2(5f * s, totals ? 6f * s : 0),
            plotMax + new Vector2((totals ? 6f : 2f) * s, (totals ? 6f : 2f) * s),
            true);
        try
        {
            switch (view)
            {
                case GilViewKind.Balance:
                    DrawBalance(dl, plotMin, plotMax, layout, series, theme, s, line);
                    break;
                default:
                    DrawLines(dl, plotMin, layout, theme, s);
                    break;
            }

            if (hovered)
            {
                DrawHover(dl, plotMin, plotMax, layout, series, view, theme, s, zone);
            }
        }
        finally
        {
            dl.PopClipRect();
        }
    }

    private static void DrawLegend(ImDrawListPtr dl, Vector2 at, GilViewKind view, BalanceSeriesResult series, LedgerTheme theme, float s, float line)
    {
        var x = at.X;
        var sw = line * 0.7f;
        foreach (var entry in ChartLayout.Legend(view, series.Points, series.IncludesRetainers))
        {
            // Net has nothing drawn for it on the plot, so it has no swatch.
            if (entry.Tone != ChartTone.Plain)
            {
                var y = at.Y + ((line - sw) / 2f);
                dl.AddRectFilled(new Vector2(x, y), new Vector2(x + sw, y + sw), ToneColour(entry.Tone, theme));
                x += sw + (4f * s);
            }

            dl.AddText(new Vector2(x, at.Y), theme.TextMuted, entry.Label);
            x += ImGui.CalcTextSize(entry.Label).X + (12f * s);
        }
    }

    private static void Dashed(ImDrawListPtr dl, float x0, float x1, float y, uint colour, float s)
    {
        var dash = 6f * s;
        var gap = 4f * s;
        for (var x = x0; x < x1; x += dash + gap)
        {
            dl.AddLine(new Vector2(x, y), new Vector2(Math.Min(x + dash, x1), y), colour, 1f);
        }
    }

    private static uint WithAlpha(uint colour, float fraction)
    {
        var a = (uint)Math.Clamp(((colour >> 24) & 0xFF) * fraction, 0f, 255f);
        return (colour & 0x00FFFFFFu) | (a << 24);
    }

    private static void DrawBalance(
        ImDrawListPtr dl, Vector2 plotMin, Vector2 plotMax, ChartLayout layout, BalanceSeriesResult series,
        LedgerTheme theme, float s, float line)
    {
        // The corners: the opening balance at the left edge, then every bucket whose balance is known.
        var corners = layout.BalanceLine(series.Points, series.Opening);
        if (corners.Count == 0)
        {
            return;
        }

        var fill = WithAlpha(theme.Accent, 0.10f);
        Vector2 P(int i) => new(plotMin.X + corners[i].X, plotMin.Y + corners[i].Y);
        for (var i = 1; i < corners.Count; i++)
        {
            var a = P(i - 1);
            var b = P(i);
            dl.AddQuadFilled(a, b, new Vector2(b.X, plotMax.Y), new Vector2(a.X, plotMax.Y), fill);
        }

        for (var i = 1; i < corners.Count; i++)
        {
            dl.AddLine(P(i - 1), P(i), theme.Accent, 2f * s);
        }

        // High and Low labels at the buckets that hold the period extremes.
        var (hi, lo) = ChartLayout.ExtremeIndices(series.Points);
        var (highText, lowText) = ChartLayout.ExtremeLabels(series.PeriodHigh, series.PeriodLow);
        Label(dl, plotMin, plotMax, layout, hi, series.PeriodHigh, "High " + highText, above: true, theme, s, line);
        if (series.PeriodLow != series.PeriodHigh)
        {
            Label(dl, plotMin, plotMax, layout, lo, series.PeriodLow, "Low " + lowText, above: false, theme, s, line);
        }

        dl.AddCircleFilled(P(0), 4f * s, theme.Accent);
        var end = P(corners.Count - 1);
        dl.AddCircleFilled(end, 6f * s, ThemeSurfaces.CardColour(theme));
        dl.AddCircleFilled(end, 4f * s, theme.Accent);
    }

    private static void Label(
        ImDrawListPtr dl, Vector2 plotMin, Vector2 plotMax, ChartLayout layout, int index, long value, string text,
        bool above, LedgerTheme theme, float s, float line)
    {
        var tw = ImGui.CalcTextSize(text).X;
        var x = Math.Clamp(plotMin.X + layout.IndexToX(index) - (tw / 2f), plotMin.X, Math.Max(plotMin.X, plotMax.X - tw));
        var y = plotMin.Y + layout.ValueToY(value) + (above ? -line - (2f * s) : 2f * s);
        y = Math.Clamp(y, plotMin.Y, Math.Max(plotMin.Y, plotMax.Y - line));
        dl.AddText(new Vector2(x, y), theme.TextMuted, text);
    }

    // The made-vs-spent and crafted-profit views: every shaded area first, then the lines, then their end dots on top.
    private static void DrawLines(ImDrawListPtr dl, Vector2 plotMin, ChartLayout layout, LedgerTheme theme, float s)
    {
        Vector2 P(ChartVertex v) => new(plotMin.X + v.X, plotMin.Y + v.Y);
        foreach (var chart in layout.Lines)
        {
            var fill = WithAlpha(ToneColour(chart.Tone, theme), 0.10f);
            foreach (var p in chart.Shading)
            {
                if (p.Count == 4)
                {
                    dl.AddQuadFilled(P(p[0]), P(p[1]), P(p[2]), P(p[3]), fill);
                }
                else if (p.Count == 3)
                {
                    dl.AddTriangleFilled(P(p[0]), P(p[1]), P(p[2]), fill);
                }
            }
        }

        foreach (var chart in layout.Lines)
        {
            var colour = ToneColour(chart.Tone, theme);
            for (var i = 1; i < chart.Corners.Count; i++)
            {
                dl.AddLine(P(chart.Corners[i - 1]), P(chart.Corners[i]), colour, 2f * s);
            }
        }

        foreach (var chart in layout.Lines)
        {
            if (chart.Corners.Count == 0)
            {
                continue;
            }

            var end = P(chart.Corners[^1]);
            dl.AddCircleFilled(end, 6f * s, ThemeSurfaces.CardColour(theme));
            dl.AddCircleFilled(end, 4f * s, ToneColour(chart.Tone, theme));
        }
    }

    private static uint ToneColour(ChartTone tone, LedgerTheme theme) => tone switch
    {
        ChartTone.Accent => theme.Accent,
        ChartTone.Loss => theme.Loss,
        ChartTone.Plain => theme.Text,
        _ => theme.Gain,
    };

    private static void DrawHover(
        ImDrawListPtr dl, Vector2 plotMin, Vector2 plotMax, ChartLayout layout, BalanceSeriesResult series,
        GilViewKind view, LedgerTheme theme, float s, TimeZoneInfo zone)
    {
        var mouse = ImGui.GetMousePos();
        if (mouse.X < plotMin.X || mouse.X > plotMax.X || mouse.Y < plotMin.Y || mouse.Y > plotMax.Y)
        {
            return;
        }

        var index = layout.NearestIndex(mouse.X - plotMin.X);
        if (index < 0)
        {
            return;
        }

        var x = plotMin.X + layout.IndexToX(index);
        dl.AddLine(new Vector2(x, plotMin.Y), new Vector2(x, plotMax.Y), theme.Rule, 1f);
        ImGui.BeginTooltip();
        // Wrapped at the same width as Tip.Show (24 font heights), so a long line wraps instead of stretching the tooltip.
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24f);
        try
        {
            foreach (var text in ChartLayout.TooltipLines(series.Points, index, view, zone, series.IncludesRetainers))
            {
                ImGui.TextUnformatted(text);
            }
        }
        finally
        {
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }
    }
}
