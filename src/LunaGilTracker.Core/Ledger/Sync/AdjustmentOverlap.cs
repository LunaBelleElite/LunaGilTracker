using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Views;

namespace LunaGilTracker.Core.Ledger.Sync;

/// <summary>What the overlap rule decided for one untracked change.</summary>
public enum AdjustmentOutcome : byte
{
    /// <summary>The other computer's entries explain all of it.</summary>
    Deleted,

    /// <summary>They explain part of it.</summary>
    Shrunk,

    /// <summary>They explain none of it, or would make it larger or flip it.</summary>
    Left,
}

/// <summary>The verdict for one untracked change.</summary>
/// <param name="Outcome">What to do with it.</param>
/// <param name="GilBefore">Its gil now.</param>
/// <param name="GilAfter">Its gil after: 0 for a deleted one, the remainder for a shrunk one, <paramref name="GilBefore"/> for one left alone.</param>
/// <param name="ForeignGil">The saturating sum of the other computer's entries inside its window.</param>
/// <param name="ForeignIds">The ids of those entries.</param>
public sealed record AdjustmentVerdict(AdjustmentOutcome Outcome, long GilBefore, long GilAfter, long ForeignGil, IReadOnlyList<Guid> ForeignIds);

/// <summary>
/// The overlap rule of a sync. A login "untracked change" is the gil that moved while this computer was not watching; when that gil
/// moved because the player played on the other computer, the other computer's entries explain it, and the change should shrink or go.
/// </summary>
/// <remarks>
/// <para>The window of an untracked change is from the last gil reading strictly before it on its own computer (exclusive: that reading
/// already holds everything before it) to its own time (inclusive: the entries of the login itself are at the login time), the same
/// bounds <c>LedgerService.ReconcileLogin</c> uses, and entries are placed by <see cref="LedgerKinds.BalanceTime"/>. The entries
/// that explain it are the other computer's live entries with a gil value that move the player's balance
/// (<see cref="LedgerKinds.MovesPlayerBalance"/>: Transfer entries count, as they do at login; retainer-venue entries and deleted ones
/// do not). Another computer's untracked changes are never counted: they are themselves unexplained gil, and may be corrected by this very
/// import. The new gil is the old gil minus that sum, with saturating arithmetic.</para>
/// <para>Zero deletes the change. A remainder of the same sign and a smaller size shrinks it. Anything else (no entries in the window, a
/// remainder of the other sign or of a larger size) leaves it alone, so the rule can only ever make an untracked change smaller.</para>
/// </remarks>
public static class AdjustmentOverlap
{
    /// <summary>The reason prefix of every revision a sync writes. A change whose newest revision starts with it is never calculated again.</summary>
    public const string SyncPrefix = "Sync:";

    /// <summary>
    /// Whether an entry's current state is a login untracked change the overlap rule may correct: live, kind Adjustment, no venue,
    /// label UntrackedChange, a gil value, and a newest reason that does not start with <see cref="SyncPrefix"/>.
    /// </summary>
    /// <param name="entry">The entry's current revision.</param>
    /// <returns>True when the rule applies to it.</returns>
    public static bool IsCandidate(LedgerEntry entry) =>
        !entry.Deleted
        && entry.Kind == LedgerKind.Adjustment
        && entry.Venue is null
        && entry.Label == GilLabel.UntrackedChange
        && entry.GilDelta is not null
        && !IsBySync(entry);

    /// <summary>Whether a sync wrote this revision, by its reason.</summary>
    /// <param name="revision">The revision.</param>
    /// <returns>True when its reason starts with <see cref="SyncPrefix"/>.</returns>
    internal static bool IsBySync(LedgerEntry revision) => revision.Reason?.StartsWith(SyncPrefix, StringComparison.Ordinal) == true;

    /// <summary>Whether an entry's current state is a live untracked change at a retainer, which a sync only counts.</summary>
    /// <param name="entry">The entry's current revision.</param>
    /// <returns>True for a live Adjustment with the retainer venue.</returns>
    public static bool IsRetainerAdjustment(LedgerEntry entry) =>
        !entry.Deleted && entry.Kind == LedgerKind.Adjustment && entry.Venue == LedgerVenue.Retainer;

    /// <summary>Whether an entry from the other computer can explain gil: it moves the player's balance and is not itself an untracked change.</summary>
    /// <param name="entry">The entry's current revision.</param>
    /// <returns>True when its gil counts.</returns>
    public static bool CountsAsForeign(LedgerEntry entry) =>
        LedgerKinds.MovesPlayerBalance(entry) && entry.Kind != LedgerKind.Adjustment;

    /// <summary>Works out what the other computer's entries do to one untracked change.</summary>
    /// <param name="adjustment">The untracked change's current revision.</param>
    /// <param name="ownSnapshots">The gil readings of the computer the change was written on.</param>
    /// <param name="otherSide">The current revisions of the entries that exist only on the other computer.</param>
    /// <returns>The verdict.</returns>
    public static AdjustmentVerdict Evaluate(LedgerEntry adjustment, IReadOnlyList<GilSnapshot> ownSnapshots, IEnumerable<LedgerEntry> otherSide)
    {
        if (adjustment.GilDelta is not { } old)
        {
            return new AdjustmentVerdict(AdjustmentOutcome.Left, 0, 0, 0, Array.Empty<Guid>());
        }

        var at = LedgerKinds.BalanceTime(adjustment);
        GilSnapshot? last = null;
        foreach (var s in ownSnapshots)
        {
            if (s.At < at && (last is null || s.At >= last.At))
            {
                last = s;
            }
        }

        if (last is null)
        {
            return new AdjustmentVerdict(AdjustmentOutcome.Left, old, old, 0, Array.Empty<Guid>());
        }

        var inside = otherSide
            .Where(e => CountsAsForeign(e) && LedgerKinds.BalanceTime(e) > last.At && LedgerKinds.BalanceTime(e) <= at)
            .ToList();
        var sum = Saturating.Sum(inside.Select(e => e.GilDelta!.Value));
        var ids = inside.Select(e => e.Id).ToList();
        if (inside.Count == 0)
        {
            return new AdjustmentVerdict(AdjustmentOutcome.Left, old, old, sum, ids);
        }

        var remainder = Saturating.Sub(old, sum);
        if (remainder == 0)
        {
            return new AdjustmentVerdict(AdjustmentOutcome.Deleted, old, 0, sum, ids);
        }

        return (remainder < 0) == (old < 0) && Saturating.Abs(remainder) < Saturating.Abs(old)
            ? new AdjustmentVerdict(AdjustmentOutcome.Shrunk, old, remainder, sum, ids)
            : new AdjustmentVerdict(AdjustmentOutcome.Left, old, old, sum, ids);
    }
}
