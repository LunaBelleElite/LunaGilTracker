using Dalamud.Bindings.ImGui;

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
}
