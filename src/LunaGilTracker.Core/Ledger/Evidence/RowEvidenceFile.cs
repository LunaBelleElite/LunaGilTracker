namespace LunaGilTracker.Core.Ledger.Evidence;

/// <summary>What reading the row evidence file gave.</summary>
/// <param name="Book">The book; empty when the file is missing, newer-format or has no readable header.</param>
/// <param name="NewerFormat">True when a newer build wrote the file; it must not be rewritten.</param>
/// <param name="CopyToBad">True when the file has text but no readable header, so a copy should be set aside as a .bad file.</param>
public sealed record RowEvidenceFileRead(RowEvidenceBook Book, bool NewerFormat, bool CopyToBad);

/// <summary>What saving the row evidence file should do.</summary>
/// <param name="Refused">True when the file on disk is newer-format: nothing is written.</param>
/// <param name="CopyToBadFirst">True when the file on disk would lose something (no readable header, or unreadable lines), so a .bad copy is kept first.</param>
/// <param name="Text">The new file text, or null when refused.</param>
public sealed record RowEvidenceFileSave(bool Refused, bool CopyToBadFirst, string? Text);

/// <summary>
/// The decisions behind the row evidence file, so the file store only moves bytes: a newer-format file is never rewritten,
/// and a file that would lose something on rewrite is copied aside first, as the other small stores do. Never throws.
/// </summary>
public static class RowEvidenceFile
{
    /// <summary>Reads the file's text.</summary>
    /// <param name="text">The file text, or null when there is no file.</param>
    /// <returns>The book and what to do about the file.</returns>
    public static RowEvidenceFileRead Read(string? text)
    {
        if (text is null)
        {
            return new RowEvidenceFileRead(new RowEvidenceBook(), false, false);
        }

        var d = RowEvidenceCodec.Decode(text);
        return new RowEvidenceFileRead(new RowEvidenceBook(d.Rows), d.NewerFormat, d.HeaderUnreadable);
    }

    /// <summary>Decides how to save a book over what the file holds now.</summary>
    /// <param name="existing">The file text now, or null when there is no file.</param>
    /// <param name="book">The book to save.</param>
    /// <returns>What to write, or that nothing may be written.</returns>
    public static RowEvidenceFileSave PlanSave(string? existing, RowEvidenceBook book)
    {
        var copy = false;
        if (existing is not null)
        {
            var d = RowEvidenceCodec.Decode(existing);
            if (d.NewerFormat)
            {
                return new RowEvidenceFileSave(true, false, null);
            }

            copy = d.HeaderUnreadable || d.SkippedLines > 0;
        }

        return new RowEvidenceFileSave(false, copy, RowEvidenceCodec.Encode(book.Rows));
    }
}
