namespace LunaGilTracker.Core.Ledger.Evidence;

/// <summary>The fixed numbers that decide when a message row counts as verified.</summary>
public static class RowEvidenceRules
{
    /// <summary>How many exact matches in a row, with no mismatch between them, verify a row.</summary>
    public const int ExactMatchesToVerify = 10;
}

/// <summary>What has been seen so far about one game message row: how often it named a gil change exactly.</summary>
/// <param name="LogMessageId">The log message row id.</param>
/// <param name="ExactInARow">Exact matches since the last mismatch (or ever, when there has been none); stops at the int limit.</param>
/// <param name="TotalExact">Every exact match ever counted; stops at the int limit.</param>
/// <param name="TotalMismatch">Every mismatch ever counted; stops at the int limit.</param>
/// <param name="LastMismatchAt">When the latest mismatch happened, or null when there has been none.</param>
/// <param name="Verified">True while <paramref name="ExactInARow"/> has reached <see cref="RowEvidenceRules.ExactMatchesToVerify"/>; a mismatch makes it false again.</param>
public sealed record RowEvidence(
    uint LogMessageId,
    int ExactInARow,
    int TotalExact,
    int TotalMismatch,
    DateTimeOffset? LastMismatchAt,
    bool Verified)
{
    /// <summary>A row nothing has been seen about yet.</summary>
    /// <param name="logMessageId">The row id.</param>
    /// <returns>Evidence with every count at zero.</returns>
    public static RowEvidence Empty(uint logMessageId) => new(logMessageId, 0, 0, 0, null, false);
}
