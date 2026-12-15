using Dalamud.Bindings.ImGui;
using LunaGilTracker.Core.Ui;

namespace LunaGilTracker.Windows.Theme;

/// <summary>Shows the item list of a grouped entry in one tooltip. A tooltip of plain text is the shared library's.</summary>
internal static class ItemListTooltip
{
    private const float WrapEms = 24f;

    /// <summary>
    /// Shows the list now, for a caller that has already checked the hover. Each column wraps at the same width as a
    /// plain tooltip.
    /// </summary>
    /// <param name="popup">The heading, count and item lines.</param>
    /// <param name="after">Text below the list, or null for none.</param>
    public static void Show(ItemPopup popup, string? after)
    {
        var width = ImGui.GetFontSize() * WrapEms;
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(width);
        ImGui.TextUnformatted(popup.Heading);
        ImGui.TextUnformatted(popup.Count);
        ImGui.PopTextWrapPos();
        Column(popup.Left, width);
        if (popup.Right.Count > 0)
        {
            ImGui.SameLine(0f, ImGui.GetFontSize() * 2f);
            Column(popup.Right, width);
        }

        if (!string.IsNullOrWhiteSpace(after))
        {
            ImGui.PushTextWrapPos(width);
            ImGui.TextUnformatted(after);
            ImGui.PopTextWrapPos();
        }

        ImGui.EndTooltip();
    }

    private static void Column(IReadOnlyList<string> lines, float width)
    {
        ImGui.BeginGroup();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        foreach (var line in lines)
        {
            ImGui.TextUnformatted(line);
        }

        ImGui.PopTextWrapPos();
        ImGui.EndGroup();
    }
}
