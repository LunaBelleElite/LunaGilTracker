using Dalamud.Bindings.ImGui;
using LunaGilTracker.Core.Theme;

namespace LunaGilTracker.Windows.Theme;

/// <summary>
/// Draws a tab so its label can be read on the selected tab's fill. ImGui draws every tab label in the one text colour, so the
/// tab that was selected last frame gets a label colour chosen for the selected fill (see <see cref="ThemeSurfaces.LabelOn"/>).
/// The first frame after a click still shows the old label colour.
/// </summary>
public static class TabLabel
{
    private static readonly Dictionary<string, string> Selected = new(StringComparer.Ordinal);

    /// <summary>Begins a tab item; the caller ends it with <c>EndTabItem</c> when this returns true. It is the last item.</summary>
    /// <param name="bar">A name for the tab bar, so two bars do not share a selection.</param>
    /// <param name="title">The tab's label, with its id.</param>
    /// <param name="theme">The theme in use.</param>
    /// <returns>True when the tab is selected and its body should be drawn.</returns>
    public static bool Begin(string bar, string title, LedgerTheme theme)
    {
        var label = ThemeSurfaces.LabelOn(theme, ThemeSurfaces.SelectedTabColour(theme));
        var swap = label != theme.Text && Selected.TryGetValue(bar, out var chosen) && chosen == title;
        if (swap)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, label);
        }

        bool open;
        try
        {
            open = ImGui.BeginTabItem(title);
        }
        finally
        {
            if (swap)
            {
                ImGui.PopStyleColor();
            }
        }

        if (open)
        {
            Selected[bar] = title;
        }

        return open;
    }
}
