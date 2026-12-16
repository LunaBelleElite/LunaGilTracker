using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui;
using LunaGilTracker.Core.Ui.Tips;
using LunaPluginsLibrary.Ui;

namespace LunaGilTracker.Windows.Theme;

/// <summary>
/// One quality's past-sales price line, drawn with the window draw list in the gil graph's style. The geometry comes from
/// <see cref="SaleTrendChart"/>. Compile-checked only: how it looks in game is unverified.
/// </summary>
public static class SaleTrendGraph
{
    /// <summary>Draws the graph in the next <paramref name="size"/> pixels and reserves that space.</summary>
    /// <param name="quality">The quality shown.</param>
    /// <param name="series">Its days, oldest first.</param>
    /// <param name="days">How many days the time axis covers.</param>
    /// <param name="today">Today (UTC).</param>
    /// <param name="size">The whole graph's size in pixels, title and axes included.</param>
    /// <param name="theme">The colours.</param>
    /// <param name="metric">Which price of each day is plotted, and named in the title.</param>
    public static void Draw(Quality quality, IReadOnlyList<SaleDayValue> series, int days, DateOnly today, Vector2 size, LedgerTheme theme, PastSalesMetric metric)
    {
        var s = ImGuiHelpers.GlobalScale;
        var origin = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        var line = ImGui.GetTextLineHeight();

        ImGui.InvisibleButton("##saleTrend" + (quality == Quality.Hq ? "Hq" : "Nq"), size);
        var hovered = ImGui.IsItemHovered();
        var mouse = ImGui.GetMousePos();

        dl.AddText(origin, theme.Text, SaleTrendChart.Title(quality, metric));
        if (hovered && mouse.Y < origin.Y + line)
        {
            Tip.Show(DialogTips.PastGraph);
        }

        // The price labels do not depend on the size, so a first layout tells how wide the axis must be.
        static float Measure(string text) => ImGui.CalcTextSize(text).X;
        var probe = SaleTrendChart.Layout(series, days, today, 100f, 1000f, line, Measure, dateLabels: false, metric: metric);
        var axisW = 0f;
        foreach (var label in probe.YLabels)
        {
            axisW = Math.Max(axisW, Measure(label.Text));
        }

        var plotMin = new Vector2(origin.X + axisW + (8f * s), origin.Y + line + (8f * s));
        var plotMax = new Vector2(origin.X + size.X - (6f * s), origin.Y + size.Y - line - (4f * s));
        if (plotMax.X - plotMin.X < 20f * s || plotMax.Y - plotMin.Y < 20f * s)
        {
            return;
        }

        var layout = SaleTrendChart.Layout(series, days, today, plotMax.X - plotMin.X, plotMax.Y - plotMin.Y, line, Measure, metric: metric);

        foreach (var label in layout.YLabels)
        {
            var y = plotMin.Y + label.Position;
            for (var x = plotMin.X; x < plotMax.X; x += 10f * s)
            {
                dl.AddLine(new Vector2(x, y), new Vector2(Math.Min(x + (6f * s), plotMax.X), y), theme.Rule, 1f);
            }

            dl.AddText(new Vector2(plotMin.X - (6f * s) - Measure(label.Text), y - (line / 2f)), theme.TextMuted, label.Text);
        }

        foreach (var label in layout.XLabels)
        {
            dl.AddText(new Vector2(plotMin.X + label.Position, plotMax.Y + (2f * s)), theme.TextMuted, label.Text);
        }

        Vector2 At(SaleTrendPoint p) => new(plotMin.X + p.X, plotMin.Y + p.Y);
        for (var i = 1; i < layout.Points.Count; i++)
        {
            dl.AddLine(At(layout.Points[i - 1]), At(layout.Points[i]), theme.Accent, 2f * s);
        }

        foreach (var point in layout.Points)
        {
            DrawDot(dl, At(point), point.Clip, 3f * s, theme.Accent);
        }

        if (!hovered || mouse.X < plotMin.X || mouse.X > plotMax.X || mouse.Y < plotMin.Y || mouse.Y > plotMax.Y)
        {
            return;
        }

        var index = layout.NearestPoint(mouse.X - plotMin.X);
        if (index < 0)
        {
            return;
        }

        var nearest = At(layout.Points[index]);
        dl.AddLine(new Vector2(nearest.X, plotMin.Y), new Vector2(nearest.X, plotMax.Y), theme.Rule, 1f);
        DrawDot(dl, nearest, layout.Points[index].Clip, 5f * s, theme.Accent);
        ImGui.BeginTooltip();
        try
        {
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24f);
            foreach (var text in SaleTrendChart.HoverLines(layout.Points[index], today))
            {
                ImGui.TextUnformatted(text);
            }

            ImGui.PopTextWrapPos();
        }
        finally
        {
            ImGui.EndTooltip();
        }
    }

    // A dot at its own price is round. One pinned to an edge is a triangle pointing off the graph, so it cannot be read as
    // the price at that height. The corners go clockwise on screen, which the filled shape needs to draw cleanly.
    private static void DrawDot(ImDrawListPtr dl, Vector2 at, SaleTrendClip clip, float radius, uint colour)
    {
        if (clip == SaleTrendClip.None)
        {
            dl.AddCircleFilled(at, radius, colour);
            return;
        }

        var inward = clip == SaleTrendClip.Above ? 1f : -1f;
        var height = new Vector2(0f, inward * 2.5f * radius);
        var half = new Vector2(inward * 1.5f * radius, 0f);
        dl.AddTriangleFilled(at, at + height + half, at + height - half, colour);
    }
}
