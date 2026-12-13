namespace LunaGilTracker.Core.Ledger.Evidence;

/// <summary>One message row's evidence as a settings page shows it. Immutable.</summary>
/// <param name="LogMessageId">The log message row id.</param>
/// <param name="ExactCount">Every exact match ever counted.</param>
/// <param name="TotalCount">Every comparison ever counted: exact matches plus mismatches.</param>
/// <param name="Verified">True while the row counts as verified.</param>
/// <param name="StatusText">The status word, from <see cref="RowEvidenceBook.StatusText"/>: "verified", "doubtful" or "checking (n of 10 so far)".</param>
/// <param name="SummaryText">The counters, from <see cref="RowEvidenceBook.SummaryText"/>, such as "1605: 56 of 58 exact".</param>
public sealed record RowEvidenceSummary(
    uint LogMessageId, int ExactCount, long TotalCount, bool Verified, string StatusText, string SummaryText)
{
    /// <summary>One summary per row of a book, ordered by id.</summary>
    /// <param name="book">The book.</param>
    /// <returns>The summaries; a new list the book no longer touches.</returns>
    public static IReadOnlyList<RowEvidenceSummary> Of(RowEvidenceBook book) =>
        Array.AsReadOnly(book.Rows
            .Select(r => new RowEvidenceSummary(
                r.LogMessageId, r.TotalExact, (long)r.TotalExact + r.TotalMismatch, r.Verified,
                book.StatusText(r.LogMessageId), book.SummaryText(r.LogMessageId)))
            .ToArray());
}
