using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Review;

namespace LunaGilTracker.Core.Ui;

/// <summary>How the ledger window words an entry's kind and decides which entries are "other gil". Pure.</summary>
public static class EntryKindRules
{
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

    /// <summary>
    /// The words after the kind in the Entries table: the label of a gil change or item-less manual entry, the meaning of an
    /// adjustment, the reason of a transfer. A transfer never shows a label.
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
            LedgerKind.Adjustment => ReviewText.What(entry.Kind, entry.Reason),
            LedgerKind.Transfer => string.IsNullOrWhiteSpace(entry.Reason) ? TransferFallback : entry.Reason.Trim(),
            LedgerKind.GilChange => labelText(entry.Label),
            LedgerKind.Manual when entry.ItemId is null => labelText(entry.Label),
            _ => null,
        };
    }
}
