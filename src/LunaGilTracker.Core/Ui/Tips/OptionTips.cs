using LunaGilTracker.Core.Ledger.Model;
using LunaPluginsLibrary.Theme;

namespace LunaGilTracker.Core.Ui.Tips;

/// <summary>
/// Which hover tip belongs to each row of the ledger's pickers (venue, entry kind, label), so the choice can be tested without a window.
/// A null result means the option is self-explanatory and gets no tip.
/// </summary>
public static class OptionTips
{
    /// <summary>The tip for a venue option.</summary>
    /// <param name="venue">The venue.</param>
    /// <returns>The tip text, or null for a venue with no tip.</returns>
    public static string? Venue(LedgerVenue venue) => venue switch
    {
        LedgerVenue.MarketBoard => LedgerTips.VenueOptionMarketBoard,
        LedgerVenue.Retainer => LedgerTips.VenueOptionRetainer,
        LedgerVenue.Mannequin => LedgerTips.VenueOptionMannequin,
        LedgerVenue.Vendor => LedgerTips.VenueOptionVendor,
        _ => null,
    };

    /// <summary>The tip for a line of the sync dialog's preview.</summary>
    /// <param name="kind">The kind of line.</param>
    /// <returns>The tip text, or null for a refusal, which already explains itself.</returns>
    public static string? SyncLine(SyncDialogText.PreviewLineKind kind) => kind switch
    {
        SyncDialogText.PreviewLineKind.EntriesToAdd => DialogTips.SyncEntriesToAdd,
        SyncDialogText.PreviewLineKind.Duplicates => DialogTips.SyncDuplicates,
        SyncDialogText.PreviewLineKind.Extended => DialogTips.SyncExtended,
        SyncDialogText.PreviewLineKind.Conflicts => DialogTips.SyncConflicts,
        SyncDialogText.PreviewLineKind.Removed => DialogTips.SyncRemoved,
        SyncDialogText.PreviewLineKind.Reduced => DialogTips.SyncReduced,
        SyncDialogText.PreviewLineKind.Left => DialogTips.SyncLeft,
        SyncDialogText.PreviewLineKind.RetainerLeft => DialogTips.SyncRetainerLeft,
        SyncDialogText.PreviewLineKind.RetainerRemoved => DialogTips.SyncRetainerRemoved,
        SyncDialogText.PreviewLineKind.RetainerReduced => DialogTips.SyncRetainerReduced,
        SyncDialogText.PreviewLineKind.RetainerChanged => DialogTips.SyncRetainerChanged,
        SyncDialogText.PreviewLineKind.Readings => DialogTips.SyncReadings,
        SyncDialogText.PreviewLineKind.Months => DialogTips.SyncMonths,
        _ => null,
    };

    /// <summary>The tip for an entry kind the editor offers when adding an entry.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The tip text, or null for a kind the editor does not offer.</returns>
    public static string? Kind(LedgerKind kind) => kind switch
    {
        LedgerKind.Purchase => DialogTips.EditorKindBought,
        LedgerKind.Sale => DialogTips.EditorKindSold,
        LedgerKind.GilChange => DialogTips.EditorKindGilChange,
        LedgerKind.Manual => DialogTips.EditorKindManual,
        _ => null,
    };

    /// <summary>The tip for a label on the editor's pick-list. A label that is not on the list is the Keep option.</summary>
    /// <param name="label">The label of the option.</param>
    /// <returns>The tip text.</returns>
    public static string Label(GilLabel label) => label switch
    {
        GilLabel.Teleport => DialogTips.EditorLabelTeleport,
        GilLabel.Repair => DialogTips.EditorLabelRepair,
        GilLabel.Vendor => DialogTips.EditorLabelVendor,
        GilLabel.Reward => DialogTips.EditorLabelReward,
        GilLabel.Mail => DialogTips.EditorLabelMail,
        GilLabel.Other => DialogTips.EditorLabelOther,
        _ => DialogTips.EditorLabelKeep,
    };

    /// <summary>What a theme colour paints.</summary>
    /// <param name="slot">The colour slot.</param>
    /// <returns>The tip, or null for a slot with none.</returns>
    public static string? Slot(ThemeSlot slot) => slot switch
    {
        ThemeSlot.Page => SettingsTips.ColourPage,
        ThemeSlot.Panel => SettingsTips.ColourPanel,
        ThemeSlot.PanelAlt => SettingsTips.ColourPanelAlt,
        ThemeSlot.Rule => SettingsTips.ColourRule,
        ThemeSlot.Border => SettingsTips.ColourBorder,
        ThemeSlot.HeaderBg => SettingsTips.ColourHeaderBg,
        ThemeSlot.Text => SettingsTips.ColourText,
        ThemeSlot.TextMuted => SettingsTips.ColourTextMuted,
        ThemeSlot.HeaderText => SettingsTips.ColourHeaderText,
        ThemeSlot.Accent => SettingsTips.ColourAccent,
        ThemeSlot.ButtonHover => SettingsTips.ColourButtonHover,
        ThemeSlot.ButtonActive => SettingsTips.ColourButtonActive,
        ThemeSlot.ScrollGrab => SettingsTips.ColourScrollGrab,
        ThemeSlot.ScrollGrabHover => SettingsTips.ColourScrollGrabHover,
        ThemeSlot.Selection => SettingsTips.ColourSelection,
        ThemeSlot.Gain => SettingsTips.ColourGain,
        ThemeSlot.Loss => SettingsTips.ColourLoss,
        _ => null,
    };
}
