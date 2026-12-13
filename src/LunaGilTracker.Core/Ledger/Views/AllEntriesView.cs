using LunaGilTracker.Core.Ledger.Review;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>One line of the All entries tab.</summary>
/// <param name="Entry">The entry's current revision.</param>
/// <param name="NeedsReview">True when the entry is on the review list (<see cref="ReviewQueue.NeedsLook"/>), the same rule the audit line counts: the needs-a-look note, a mismatch, a purchase or trade with no gil seen, or a large unexplained change. Changed 2026-12-12 (v0.5.1, OI-97); was the needs-a-look note alone.</param>
public sealed record AllEntriesRow(LedgerEntry Entry, bool NeedsReview);

/// <summary>The All entries tab's data.</summary>
/// <param name="Rows">Every live entry in range, ordered by time; deleted entries too when the view was built to include them.</param>
/// <param name="EntryCount">How many live entries are listed (adjustments included, deleted rows never counted).</param>
/// <param name="Made">Gil made, adjustments left out.</param>
/// <param name="Spent">Gil spent as a positive amount, adjustments left out.</param>
/// <param name="Net">Made minus spent.</param>
/// <param name="AdjustmentCount">How many rows are adjustments.</param>
/// <param name="Adjusted">Net gil of the adjustments; never part of the totals above.</param>
/// <param name="NeedsReviewCount">How many rows need a look.</param>
public sealed record AllEntriesView(
    IReadOnlyList<AllEntriesRow> Rows, int EntryCount, long Made, long Spent, long Net, int AdjustmentCount, long Adjusted, int NeedsReviewCount);

/// <summary>Builds the all-entries view.</summary>
public static class AllEntriesViews
{
    /// <summary>
    /// Everything the character has in range, in one list: the entries of the Entries tab and of the Other gil tab together.
    /// A venue filter keeps that venue's entries and every entry with no item (the Other gil rule) and drops the rest, crafts
    /// included. Deleted entries are never listed. The totals follow <see cref="LedgerViews.PerDay"/>: made, spent and net
    /// leave adjustments and transfers out (see <see cref="LedgerKinds.CountsAsMadeOrSpent"/>), and an entry with no gil value
    /// adds nothing. A transfer has no item, so it survives a venue filter like any other entry with no item.
    /// </summary>
    /// <param name="revisions">Every revision.</param>
    /// <param name="query">Whose ledger, which range, which venue and which direction.</param>
    /// <param name="includeDeleted">True to list deleted entries too, so they can be restored. They stay out of every count and total, and a deleted row is never marked as needing a look (ReviewQueue.NeedsLook is false for a deleted entry). Default false (added 2026-12-12 for the merged Entries tab).</param>
    /// <returns>The view.</returns>
    public static AllEntriesView Build(IEnumerable<LedgerEntry> revisions, LedgerViewQuery query, bool includeDeleted = false)
    {
        var listed = revisions
            .GroupBy(r => r.Id)
            .Select(LedgerCurrentRevision.Of)
            .Where(e => (includeDeleted || !e.Deleted)
                && e.Character.Equals(query.Character)
                && (query.From is null || e.At >= query.From)
                && (query.To is null || e.At < query.To)
                && (query.Venue is null || e.Venue == query.Venue || IsOther(e)))
            .ToArray();
        var kept = listed.Where(e => !e.Deleted).ToArray();
        var ordered = query.NewestFirst
            ? listed.OrderByDescending(e => e.At).ThenByDescending(e => e.Id)
            : listed.OrderBy(e => e.At).ThenBy(e => e.Id);
        var rows = ordered.Select(e => new AllEntriesRow(e, ReviewQueue.NeedsLook(e))).ToArray();

        var adjustments = kept.Where(e => e.Kind == LedgerKind.Adjustment).ToArray();
        var known = kept.Where(e => LedgerKinds.CountsAsMadeOrSpent(e.Kind) && e.GilDelta is not null).ToArray();
        var spent = Saturating.Sum(known.Where(e => e.GilDelta < 0).Select(e => Saturating.Neg(e.GilDelta!.Value)));
        var made = Saturating.Sum(known.Where(e => e.GilDelta > 0).Select(e => e.GilDelta!.Value));
        return new AllEntriesView(
            rows,
            kept.Length,
            made,
            spent,
            Saturating.Add(made, Saturating.Neg(spent)),
            adjustments.Length,
            Saturating.Sum(adjustments.Where(e => e.GilDelta is not null).Select(e => e.GilDelta!.Value)),
            rows.Count(r => r.NeedsReview));
    }

    private static bool IsOther(LedgerEntry e) =>
        e.Kind is LedgerKind.GilChange or LedgerKind.Transfer || (e.Kind == LedgerKind.Manual && e.ItemId is null);
}
