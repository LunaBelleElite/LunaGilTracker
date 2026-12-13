using System.Globalization;

namespace LunaGilTracker.Core.Ledger.Evidence;

/// <summary>The evidence for every message row seen, one book shared by every character (how a row behaves belongs to the game, not to a character). Rows verify themselves; nothing is verified by hand.</summary>
public sealed class RowEvidenceBook
{
    private readonly Dictionary<uint, RowEvidence> _rows = new();

    /// <summary>An empty book.</summary>
    public RowEvidenceBook()
    {
    }

    /// <summary>A book holding rows read from a file. Verified is recomputed from the counts, never trusted.</summary>
    /// <param name="rows">The rows; a repeated id keeps the last one.</param>
    public RowEvidenceBook(IEnumerable<RowEvidence> rows)
    {
        foreach (var r in rows)
        {
            var run = Math.Max(0, r.ExactInARow);
            _rows[r.LogMessageId] = r with
            {
                ExactInARow = run,
                TotalExact = Math.Max(0, r.TotalExact),
                TotalMismatch = Math.Max(0, r.TotalMismatch),
                Verified = run >= RowEvidenceRules.ExactMatchesToVerify,
            };
        }
    }

    /// <summary>Every row with evidence, ordered by id.</summary>
    public IReadOnlyList<RowEvidence> Rows => _rows.Values.OrderBy(r => r.LogMessageId).ToList();

    /// <summary>Counts one observation of a row. Any row id is counted, listed in the cause map or not.</summary>
    /// <param name="messageId">The log message row id.</param>
    /// <param name="exact">True when the message named a gil change exactly; false for any disagreement.</param>
    /// <param name="at">When it happened.</param>
    public void Record(uint messageId, bool exact, DateTimeOffset at)
    {
        var e = Of(messageId);
        _rows[messageId] = exact
            ? e with
            {
                ExactInARow = Bump(e.ExactInARow),
                TotalExact = Bump(e.TotalExact),
                Verified = Bump(e.ExactInARow) >= RowEvidenceRules.ExactMatchesToVerify,
            }
            : e with
            {
                ExactInARow = 0,
                TotalMismatch = Bump(e.TotalMismatch),
                LastMismatchAt = at,
                Verified = false,
            };
    }

    /// <summary>The evidence for a row, or an empty one when it has none.</summary>
    /// <param name="messageId">The log message row id.</param>
    /// <returns>The evidence.</returns>
    public RowEvidence Of(uint messageId) => _rows.TryGetValue(messageId, out var e) ? e : RowEvidence.Empty(messageId);

    /// <summary>Whether a row has verified itself and not been demoted since.</summary>
    /// <param name="messageId">The log message row id.</param>
    /// <returns>True when verified.</returns>
    public bool IsVerified(uint messageId) => Of(messageId).Verified;

    /// <summary>The status word for a row: "verified", "doubtful" (a mismatch seen and not yet re-verified) or "checking (n of 10 so far)".</summary>
    /// <param name="messageId">The log message row id.</param>
    /// <returns>The status text.</returns>
    public string StatusText(uint messageId)
    {
        var e = Of(messageId);
        if (e.Verified)
        {
            return "verified";
        }

        return e.TotalMismatch > 0
            ? "doubtful"
            : string.Create(CultureInfo.InvariantCulture, $"checking ({e.ExactInARow} of {RowEvidenceRules.ExactMatchesToVerify} so far)");
    }

    /// <summary>The counters for a row, such as "1605: 56 of 58 exact".</summary>
    /// <param name="messageId">The log message row id.</param>
    /// <returns>The summary text.</returns>
    public string SummaryText(uint messageId)
    {
        var e = Of(messageId);
        var total = (long)e.TotalExact + e.TotalMismatch;
        return string.Create(CultureInfo.InvariantCulture, $"{messageId}: {e.TotalExact} of {total} exact");
    }

    private static int Bump(int n) => n == int.MaxValue ? n : n + 1;
}
