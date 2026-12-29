using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ui;

/// <summary>How the ledger window words an entry's kind and decides which entries are "other gil". Pure.</summary>
public static class EntryKindRules
{
    /// <summary>The label shown for gil the plugin could not explain.</summary>
    public const string UntrackedLabel = "Untracked change";

    /// <summary>What an untracked change means.</summary>
    public const string UntrackedMeaning = "Gil changed in a way the plugin could not explain.";

    /// <summary>What a transfer shows when it carries no reason.</summary>
    public const string TransferFallback = "Gil moved to or from a retainer";

    /// <summary>Text for an entry kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The text; a kind with no text of its own reads "Manual".</returns>
    public static string KindText(LedgerKind kind) => kind switch
    {
        LedgerKind.Purchase => "Bought",
        LedgerKind.Sale => "Sold",
        LedgerKind.Craft => "Crafted",
        LedgerKind.GilChange => "Gil change",
        LedgerKind.Adjustment => "Adjustment",
        LedgerKind.Transfer => "Transfer",
        _ => "Manual",
    };

    /// <summary>The words for an untracked change.</summary>
    /// <param name="detail">The entry's reason, or null.</param>
    /// <returns>What it means, then the reason in brackets when there is one, such as which retainer.</returns>
    public static string UntrackedText(string? detail) =>
        UntrackedMeaning + (string.IsNullOrWhiteSpace(detail) ? string.Empty : " (" + detail.Trim() + ")");

    /// <summary>
    /// Whether an entry is other gil rather than a trade: a gil change, a transfer, or a manual entry with no item. The same
    /// set as the Other gil tab minus adjustments, which the window lists apart.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>True for other gil.</returns>
    public static bool IsOtherGil(LedgerEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Kind is LedgerKind.GilChange or LedgerKind.Transfer || (entry.Kind == LedgerKind.Manual && entry.ItemId is null);
    }

    /// <summary>The words for a note that the Core owns; the window words the older ones itself.</summary>
    /// <param name="note">The note.</param>
    /// <returns>The words, or null when this note's words are not kept here.</returns>
    public static string? NoteText(LedgerNote note) => note switch
    {
        LedgerNote.UnseenPlay => "from play this computer did not see",
        LedgerNote.RetainerGilCounted => "counted in the retainer's gil",
        _ => null,
    };

    /// <summary>
    /// The words after the kind in the Entries table: the label of a gil change or item-less manual entry, the meaning of an
    /// adjustment, the reason of a transfer, where a sale with no item that this computer did not see came from. A transfer
    /// never shows a label.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="labelText">Words for a gil label.</param>
    /// <returns>The words, or null when the kind shows nothing after it.</returns>
    public static string? WhatSuffix(LedgerEntry entry, Func<GilLabel?, string> labelText)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(labelText);
        return entry.Kind switch
        {
            LedgerKind.Adjustment => UntrackedText(entry.Reason),
            LedgerKind.Transfer => string.IsNullOrWhiteSpace(entry.Reason) ? TransferFallback : entry.Reason.Trim(),
            LedgerKind.GilChange => labelText(entry.Label),
            LedgerKind.Sale when entry.ItemId is null && entry.Notes.Contains(LedgerNote.UnseenPlay) =>
                NoteText(LedgerNote.UnseenPlay) + (string.IsNullOrWhiteSpace(entry.Reason) ? string.Empty : " (" + entry.Reason.Trim() + ")"),
            LedgerKind.Manual when entry.ItemId is null => labelText(entry.Label),
            _ => null,
        };
    }
}
