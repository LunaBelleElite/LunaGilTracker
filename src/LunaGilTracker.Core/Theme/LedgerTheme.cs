namespace LunaGilTracker.Core.Theme;

/// <summary>
/// The colours the ledger windows draw with, each a packed uint in 0xAABBGGRR order. Immutable; two themes
/// with the same colours are equal.
/// </summary>
/// <param name="Page">The page backdrop.</param>
/// <param name="Panel">The main surface.</param>
/// <param name="PanelAlt">The alternate surface.</param>
/// <param name="Rule">Separator lines.</param>
/// <param name="Accent">The highlight colour.</param>
/// <param name="Text">Body text.</param>
/// <param name="TextMuted">Dimmed text.</param>
/// <param name="HeaderBg">Header background.</param>
/// <param name="HeaderText">Header text.</param>
/// <param name="Gain">Gain colour.</param>
/// <param name="Loss">Loss colour.</param>
/// <param name="Border">Outlines.</param>
/// <param name="ButtonHover">Hovered button.</param>
/// <param name="ButtonActive">Pressed button.</param>
/// <param name="ScrollGrab">Scrollbar grab.</param>
/// <param name="ScrollGrabHover">Hovered scrollbar grab.</param>
/// <param name="Selection">Selected row.</param>
public sealed record LedgerTheme(
    uint Page, uint Panel, uint PanelAlt, uint Rule, uint Accent, uint Text, uint TextMuted, uint HeaderBg,
    uint HeaderText, uint Gain, uint Loss, uint Border, uint ButtonHover, uint ButtonActive, uint ScrollGrab,
    uint ScrollGrabHover, uint Selection);
