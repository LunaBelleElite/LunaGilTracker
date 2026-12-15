using LunaPluginsLibrary.Theme;

namespace LunaGilTracker.Core.Theme;

/// <summary>Gil Tracker's use of the shared theme library: which colours it shows and how they become a <see cref="LedgerTheme"/>.</summary>
public static class LedgerThemes
{
    // Names this plugin's themes when one of them has the same name as a different theme in the shared folder.
    private static readonly string ImportLabel = "Gil Tracker";

    /// <summary>The slots Gil Tracker shows (every one but the library's warning colour) and its preview swatches.</summary>
    public static ThemeProfile Profile { get; } = new(
        new[]
        {
            ThemeSlot.Page, ThemeSlot.Panel, ThemeSlot.PanelAlt, ThemeSlot.Rule, ThemeSlot.Border, ThemeSlot.HeaderBg,
            ThemeSlot.Text, ThemeSlot.TextMuted, ThemeSlot.HeaderText, ThemeSlot.Accent, ThemeSlot.ButtonHover,
            ThemeSlot.ButtonActive, ThemeSlot.ScrollGrab, ThemeSlot.ScrollGrabHover, ThemeSlot.Selection, ThemeSlot.Gain,
            ThemeSlot.Loss,
        },
        new[] { ThemeSlot.Page, ThemeSlot.Panel, ThemeSlot.Accent, ThemeSlot.Text, ThemeSlot.Gain, ThemeSlot.Loss });

    /// <summary>The effective ledger theme of the stored choice.</summary>
    /// <param name="settings">The settings; null means the default.</param>
    /// <returns>The theme.</returns>
    public static LedgerTheme Resolve(LunaPluginsLibrary.Theme.ThemeSettings? settings)
    {
        var c = ThemeResolver.Resolve(settings, Profile);
        return new LedgerTheme(
            Page: c[ThemeSlot.Page], Panel: c[ThemeSlot.Panel], PanelAlt: c[ThemeSlot.PanelAlt], Rule: c[ThemeSlot.Rule],
            Accent: c[ThemeSlot.Accent], Text: c[ThemeSlot.Text], TextMuted: c[ThemeSlot.TextMuted], HeaderBg: c[ThemeSlot.HeaderBg],
            HeaderText: c[ThemeSlot.HeaderText], Gain: c[ThemeSlot.Gain], Loss: c[ThemeSlot.Loss], Border: c[ThemeSlot.Border],
            ButtonHover: c[ThemeSlot.ButtonHover], ButtonActive: c[ThemeSlot.ButtonActive], ScrollGrab: c[ThemeSlot.ScrollGrab],
            ScrollGrabHover: c[ThemeSlot.ScrollGrabHover], Selection: c[ThemeSlot.Selection]);
    }

    /// <summary>Gil Tracker's own heading for a group of colours; null gives the library's.</summary>
    /// <param name="group">The group.</param>
    /// <returns>The heading, or null.</returns>
    public static string? GroupTitle(ThemeSlotGroup group) => group == ThemeSlotGroup.GainLoss ? "Gain and loss" : null;

    /// <summary>Copies the themes Gil Tracker saved itself into the folder all the plugins share. The library copies each old
    /// file once and leaves the old folder alone.</summary>
    /// <param name="pluginConfigDirectory">The plugin's config folder.</param>
    /// <param name="failed">Told of a disk problem.</param>
    /// <returns>What was done.</returns>
    public static ThemeImportResult ImportOldThemes(string pluginConfigDirectory, Action<string, Exception>? failed = null) =>
        new ThemeLibrary(ThemeLibrary.SharedFolder(pluginConfigDirectory), failed)
            .ImportFrom(Path.Combine(pluginConfigDirectory, "themes"), ImportLabel);
}
