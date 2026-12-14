using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using LunaGilTracker.Core.Theme;

namespace LunaGilTracker.Windows.Theme;

/// <summary>
/// Pushes a <see cref="LedgerTheme"/> onto ImGui as a scope. Colours are already packed uint in ABGR order, which
/// is exactly what <c>ImGui.PushStyleColor(ImGuiCol, uint)</c> takes, so no conversion helper is needed.
/// </summary>
public static class LedgerStyle
{
    private const uint Transparent = 0x00000000;
    private const float TableLineStrength = 0.45f;

    /// <summary>
    /// Pushes every colour and style variable the ledger look needs. Disposing the returned scope pops all of
    /// them; the pop counts come from the pushed lists, so they cannot drift.
    /// </summary>
    /// <param name="theme">The theme to apply.</param>
    /// <returns>A scope that pops everything it pushed.</returns>
    public static IDisposable Push(LedgerTheme theme)
    {
        var colours = Colours(theme);
        var vars = Vars();
        foreach (var (col, value) in colours)
        {
            ImGui.PushStyleColor(col, value);
        }

        foreach (var (var, value) in vars)
        {
            ImGui.PushStyleVar(var, value);
        }

        return new Scope(colours.Length, vars.Length);
    }

    /// <summary>Blends two packed ABGR colours per channel, alpha included.</summary>
    /// <param name="a">The colour at t = 0.</param>
    /// <param name="b">The colour at t = 1.</param>
    /// <param name="t">The blend amount, clamped to 0..1.</param>
    /// <returns>The blended colour.</returns>
    internal static uint Mix(uint a, uint b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        uint Channel(int shift)
        {
            var x = (a >> shift) & 0xFF;
            var y = (b >> shift) & 0xFF;
            return (uint)Math.Clamp((int)MathF.Round(x + ((y - (float)x) * t)), 0, 255) << shift;
        }

        return Channel(0) | Channel(8) | Channel(16) | Channel(24);
    }

    /// <summary>The same colour with its alpha scaled by a factor.</summary>
    /// <param name="colour">The packed ABGR colour.</param>
    /// <param name="factor">The alpha multiplier.</param>
    /// <returns>The colour with scaled alpha.</returns>
    internal static uint WithAlpha(uint colour, float factor)
    {
        var alpha = (int)MathF.Round(((colour >> 24) & 0xFF) * Math.Clamp(factor, 0f, 1f));
        return (colour & 0x00FFFFFF) | ((uint)alpha << 24);
    }

    // When the body had to fall back to the panel, children use the alternate panel so they stay distinct from it,
    // but only if the text can still be read on that.
    private static uint ChildBg(LedgerTheme t) =>
        ThemeSurfaces.BodyColour(t) == t.Panel && t.Panel != t.Page
        && ThemeSurfaces.Contrast(t.Text, t.PanelAlt) >= ThemeSurfaces.MinTextContrast
            ? t.PanelAlt
            : t.Panel;

    private static (ImGuiCol Col, uint Value)[] Colours(LedgerTheme t)
    {
        var selSoft = Mix(t.Panel, t.Selection, 0.55f);
        var selHover = Mix(t.Panel, t.Selection, 0.75f);
        var selActive = Mix(t.Panel, t.Selection, 0.9f);
        var band = ThemeSurfaces.BandColour(t);
        var tab = ThemeSurfaces.SelectedTabColour(t);
        return new[]
        {
            (ImGuiCol.WindowBg, ThemeSurfaces.BodyColour(t)),
            (ImGuiCol.ChildBg, ChildBg(t)),
            (ImGuiCol.PopupBg, t.Panel),
            (ImGuiCol.Border, t.Border),
            (ImGuiCol.BorderShadow, Transparent),
            (ImGuiCol.TitleBg, band),
            (ImGuiCol.TitleBgActive, band),
            (ImGuiCol.TitleBgCollapsed, band),
            (ImGuiCol.Text, t.Text),
            (ImGuiCol.TextDisabled, t.TextMuted),
            (ImGuiCol.FrameBg, t.PanelAlt),
            (ImGuiCol.FrameBgHovered, t.ButtonHover),
            (ImGuiCol.FrameBgActive, t.ButtonActive),
            (ImGuiCol.Button, t.PanelAlt),
            (ImGuiCol.ButtonHovered, t.ButtonHover),
            (ImGuiCol.ButtonActive, t.ButtonActive),
            (ImGuiCol.Header, selSoft),
            (ImGuiCol.HeaderHovered, selHover),
            (ImGuiCol.HeaderActive, selActive),
            (ImGuiCol.Tab, band),
            (ImGuiCol.TabHovered, ThemeSurfaces.HoveredTabColour(t)),
            (ImGuiCol.TabActive, tab),
            (ImGuiCol.TabUnfocused, band),
            (ImGuiCol.TabUnfocusedActive, Mix(band, tab, 0.6f)),
            (ImGuiCol.TableHeaderBg, band),
            // Pulled towards the text colour so columns stand apart; ImGui's table lines cannot be made thicker.
            (ImGuiCol.TableBorderStrong, Mix(t.Rule, t.Text, TableLineStrength)),
            (ImGuiCol.TableBorderLight, Mix(t.Rule, t.Text, TableLineStrength)),
            (ImGuiCol.TableRowBg, Transparent),
            (ImGuiCol.TableRowBgAlt, WithAlpha(t.PanelAlt, 0.5f)),
            (ImGuiCol.ScrollbarBg, t.Panel),
            (ImGuiCol.ScrollbarGrab, t.ScrollGrab),
            (ImGuiCol.ScrollbarGrabHovered, t.ScrollGrabHover),
            (ImGuiCol.ScrollbarGrabActive, t.Accent),
            (ImGuiCol.Separator, t.Rule),
            (ImGuiCol.CheckMark, t.Accent),
            (ImGuiCol.SliderGrab, t.Accent),
            (ImGuiCol.SliderGrabActive, t.ButtonActive),
            (ImGuiCol.TextSelectedBg, WithAlpha(t.Selection, 0.5f)),
            (ImGuiCol.ResizeGrip, t.Rule),
            (ImGuiCol.ResizeGripHovered, t.Accent),
            (ImGuiCol.ResizeGripActive, t.Accent),
        };
    }

    private static (ImGuiStyleVar Var, float Value)[] Vars()
    {
        var s = ImGuiHelpers.GlobalScale;
        return new[]
        {
            (ImGuiStyleVar.WindowRounding, 4f * s),
            (ImGuiStyleVar.FrameRounding, 2f * s),
            (ImGuiStyleVar.ChildRounding, 2f * s),
            (ImGuiStyleVar.PopupRounding, 2f * s),
            (ImGuiStyleVar.ScrollbarRounding, 2f * s),
            (ImGuiStyleVar.WindowBorderSize, 1f * s),
            (ImGuiStyleVar.FrameBorderSize, 0f),
        };
    }

    private sealed class Scope(int colours, int vars) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done)
            {
                return;
            }

            _done = true;
            ImGui.PopStyleVar(vars);
            ImGui.PopStyleColor(colours);
        }
    }
}
