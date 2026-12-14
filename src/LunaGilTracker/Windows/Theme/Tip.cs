using Dalamud.Bindings.ImGui;
using LunaGilTracker.Core.Ui;

namespace LunaGilTracker.Windows.Theme;

/// <summary>Shows a wrapped tooltip for the control drawn just before the call.</summary>
internal static class Tip
{
    private const float WrapEms = 24f;

    /// <summary>
    /// Shows <paramref name="text"/> in a tooltip while the previous item is hovered, wrapped to about 24 characters of
    /// font height so long explanations stay readable. Does nothing for empty text or when nothing is hovered.
    /// </summary>
    /// <param name="text">The plain-language explanation to show.</param>
    public static void Last(string? text)
    {
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            return;
        }

        Show(text);
    }

    /// <summary>
    /// Shows <paramref name="text"/> in a wrapped tooltip right now, for callers that have already checked the hover
    /// themselves. A drop-in for a plain tooltip call that does not wrap. Does nothing for empty text.
    /// </summary>
    /// <param name="text">The text to show.</param>
    public static void Show(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * WrapEms);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    /// <summary>
    /// Shows the item list of a grouped entry in one tooltip. Each column wraps at the same width as <see cref="Show"/>.
    /// </summary>
    /// <param name="popup">The heading, count and item lines.</param>
    /// <param name="after">Text below the list, or null for none.</param>
    public static void Items(ItemPopup popup, string? after)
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
