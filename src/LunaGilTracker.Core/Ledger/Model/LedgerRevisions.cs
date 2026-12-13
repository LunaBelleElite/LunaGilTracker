namespace LunaGilTracker.Core.Ledger.Model;

/// <summary>
/// The one rule for which revision of an entry is its current state (sweep L7, 2026-12-12): the highest revision number;
/// between two revisions with the same number, the one recorded later; between full ties, the one met last. Every place
/// that resolves an entry's current revision uses this, so they never disagree.
/// </summary>
internal static class LedgerRevisions
{
    /// <summary>True when <paramref name="candidate"/> replaces <paramref name="current"/> as the entry's current revision.</summary>
    /// <param name="candidate">A revision met after <paramref name="current"/>.</param>
    /// <param name="current">The revision chosen so far.</param>
    /// <returns>True when the candidate wins.</returns>
    public static bool Supersedes(LedgerEntry candidate, LedgerEntry current) =>
        candidate.Revision > current.Revision
        || (candidate.Revision == current.Revision && candidate.RecordedAt >= current.RecordedAt);

    /// <summary>The current revision among some revisions of one entry.</summary>
    /// <param name="revisions">The revisions; must not be empty.</param>
    /// <returns>The winning revision.</returns>
    public static LedgerEntry Latest(IEnumerable<LedgerEntry> revisions)
    {
        LedgerEntry? best = null;
        foreach (var revision in revisions)
        {
            if (best is null || Supersedes(revision, best))
            {
                best = revision;
            }
        }

        return best ?? throw new ArgumentException("No revisions given.", nameof(revisions));
    }
}

/// <summary>
/// The public face of the current-revision rule, for code outside this assembly: the same rule as every other place that
/// resolves an entry's current revision (the highest revision number; between equal numbers, the one recorded later;
/// between full ties, the one met last).
/// </summary>
public static class LedgerCurrentRevision
{
    /// <summary>The current revision among some revisions of one entry.</summary>
    /// <param name="revisions">The revisions; must not be empty.</param>
    /// <returns>The winning revision.</returns>
    public static LedgerEntry Of(IEnumerable<LedgerEntry> revisions) => LedgerRevisions.Latest(revisions);
}
