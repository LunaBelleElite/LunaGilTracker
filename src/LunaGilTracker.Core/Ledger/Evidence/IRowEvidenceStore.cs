namespace LunaGilTracker.Core.Ledger.Evidence;

// T3 (2026-12-12, was: Load(CharacterKey) and Save(CharacterKey, book), one book per character): one book shared by every
// character, as the plan's evidence-storage decision says, because how a message row behaves belongs to the game.

/// <summary>Where the row evidence is kept: one book shared by every character. Implementations never throw.</summary>
public interface IRowEvidenceStore
{
    /// <summary>Reads the book; a missing, unreadable or newer-format file gives an empty book.</summary>
    /// <returns>The book.</returns>
    RowEvidenceBook Load();

    /// <summary>Writes the book.</summary>
    /// <param name="book">The book to keep.</param>
    /// <returns>True when stored; false when not (a newer-format file is never overwritten, or an I/O failure the implementation logged).</returns>
    bool Save(RowEvidenceBook book);
}
