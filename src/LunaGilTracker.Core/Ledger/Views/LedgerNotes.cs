using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>Which of an entry's stored notes are shown to the player. Pure.</summary>
public static class LedgerNotes
{
    /// <summary>
    /// The entry's notes as the window and the CSV show them, in their stored order. <see cref="LedgerNote.NeedsReview"/> is
    /// left out: it stays in ledger files but is not shown (user decision 2026-12-13).
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The notes to show.</returns>
    public static IEnumerable<LedgerNote> Shown(LedgerEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Notes.Where(n => n != LedgerNote.NeedsReview);
    }
}
