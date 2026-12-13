using System.Globalization;

namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>The note above the Entries table when it lists fewer rows than there are (added 2026-12-12, v0.6.0).</summary>
public static class EntriesRowCapNote
{
    /// <summary>
    /// The note, or null when every row is listed. It counts rows, not entries: with deleted rows shown, the table lists them too,
    /// while the "Entries" total above it never counts them, so the note says "rows" and says when deleted ones are among them.
    /// </summary>
    /// <param name="cap">How many rows the table lists at most.</param>
    /// <param name="rows">How many rows the view holds, deleted ones included when they are shown.</param>
    /// <param name="deletedShown">True when deleted rows are among the rows.</param>
    /// <returns>The note text, or null.</returns>
    public static string? Text(int cap, int rows, bool deletedShown)
    {
        if (rows <= cap)
        {
            return null;
        }

        return "Showing the first " + cap.ToString(CultureInfo.InvariantCulture) + " of " + rows.ToString(CultureInfo.InvariantCulture)
            + (deletedShown ? " rows (deleted ones included)." : " rows.") + " Narrow the days shown to see others.";
    }
}
