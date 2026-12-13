using System.Globalization;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Review;

/// <summary>One entry that needs a look.</summary>
/// <param name="Id">The entry's id.</param>
/// <param name="At">When it happened (UTC).</param>
/// <param name="GilDelta">The signed gil, or null when unknown.</param>
/// <param name="Label">The entry's label, if any.</param>
/// <param name="Kind">What the entry records.</param>
/// <param name="Line">A short plain-language line: date, amount, label and what it means.</param>
/// <param name="Venue">Where the entry happened (a retainer's untracked change is gil in the retainer), or null.</param>
/// <param name="Detail">The entry's own reason text (for a retainer's change, which retainer), or null.</param>
public sealed record ReviewItem(Guid Id, DateTimeOffset At, long? GilDelta, GilLabel? Label, LedgerKind Kind, string Line, LedgerVenue? Venue = null, string? Detail = null);

/// <summary>The entries that need a look.</summary>
/// <param name="Items">Newest first.</param>
/// <param name="Count">How many items there are.</param>
/// <param name="Summary">A one-line summary; empty when there are none.</param>
public sealed record ReviewQueueResult(IReadOnlyList<ReviewItem> Items, int Count, string Summary);

/// <summary>Works out which entries the user should take a look at. Pure.</summary>
public static class ReviewQueue
{
    /// <summary>
    /// The smallest Unexplained gil change (either sign) that is listed. Smaller ones are still recorded and shown on the
    /// Entries tab. Why 1,000: unexplained changes below it are, in practice, routine fees (a teleport or ferry whose context
    /// flag was missed, an unmapped small purchase), which would bury the list; the class of mistake this list exists for
    /// (half of a reward or duty payout left unexplained, the 2026-12-12 field case was 5,494) sits well above it.
    /// </summary>
    public const long UnexplainedFloor = 1_000;

    /// <summary>Builds the queue.</summary>
    /// <param name="revisions">Every ledger revision.</param>
    /// <param name="character">Whose ledger; other characters' entries are ignored.</param>
    /// <param name="zone">The zone the date is shown in.</param>
    /// <returns>The items.</returns>
    public static ReviewQueueResult Build(IEnumerable<LedgerEntry> revisions, CharacterKey character, TimeZoneInfo zone)
    {
        var items = Views.LedgerViews.Current(revisions)
            .Where(e => e.Character.Equals(character) && NeedsLook(e))
            .OrderByDescending(e => e.At)
            .ThenBy(e => e.Id)
            .Select(e => new ReviewItem(e.Id, e.At, e.GilDelta, e.Label, e.Kind, LineOf(e, zone), e.Venue, DetailOf(e)))
            .ToArray();
        return new ReviewQueueResult(items, items.Length, ReviewText.Summary(items.Length));
    }

    /// <summary>
    /// Whether an entry (its current revision) needs a look. Listed: an entry carrying the needs-a-look note (an untracked
    /// change, or an automatic entry whose gil was never seen); and, since 2026-12-12, any automatic entry the user has not
    /// touched whose gil could not be reconciled: a mismatch between the gil seen and the game's own amount (not on a
    /// retainer or mannequin, where no gil of yours moved), a purchase or trade whose gil change was never seen, or an
    /// Unexplained change of at least <see cref="UnexplainedFloor"/>. Editing the entry in the ledger window (even saving it
    /// unchanged with a reason) makes it the user's and takes it off the list; so does deleting it.
    /// </summary>
    /// <param name="entry">The entry's current revision.</param>
    /// <returns>True when it belongs on the list.</returns>
    public static bool NeedsLook(LedgerEntry entry)
    {
        if (entry.Deleted)
        {
            return false;
        }

        var auto = entry.Source == LedgerSource.Auto;
        if (entry.Notes.Contains(LedgerNote.NeedsReview))
        {
            return entry.Kind == LedgerKind.Adjustment || auto;
        }

        if (!auto)
        {
            return false;
        }

        if (entry.Notes.Contains(LedgerNote.NoGilSeen))
        {
            return true;
        }

        if (entry.Notes.Contains(LedgerNote.GilMismatch))
        {
            return entry.Venue is not (LedgerVenue.Retainer or LedgerVenue.Mannequin);
        }

        return (entry.Label == GilLabel.Unexplained || entry.Notes.Contains(LedgerNote.Unexplained))
            && entry.GilDelta is { } gil && Views.Saturating.Abs(gil) >= UnexplainedFloor;
    }

    // The entry's own reason; failing one, what made a non-adjustment entry need a look.
    private static string? DetailOf(LedgerEntry e)
    {
        if (!string.IsNullOrWhiteSpace(e.Reason) || e.Kind == LedgerKind.Adjustment)
        {
            return e.Reason;
        }

        if (e.Notes.Contains(LedgerNote.NoGilSeen))
        {
            return ReviewText.NoGilSeenDetail;
        }

        if (e.Notes.Contains(LedgerNote.GilMismatch))
        {
            return ReviewText.MismatchDetail;
        }

        return e.Label == GilLabel.Unexplained || e.Notes.Contains(LedgerNote.Unexplained) ? ReviewText.UnexplainedDetail : e.Reason;
    }

    private static string LineOf(LedgerEntry e, TimeZoneInfo zone)
    {
        var inv = CultureInfo.InvariantCulture;
        var when = TimeZoneInfo.ConvertTime(e.At, zone).ToString("yyyy-MM-dd HH:mm", inv);
        var amount = e.GilDelta is { } gil
            ? (gil > 0 ? "+" : string.Empty) + gil.ToString("N0", inv) + " gil"
            : "amount unknown";
        var label = e.Label == GilLabel.UntrackedChange ? ReviewText.UntrackedLabel : e.Label?.ToString() ?? e.Kind.ToString();
        var meaning = e.Kind == LedgerKind.Adjustment ? ReviewText.UntrackedMeaning : ReviewText.GenericMeaning;
        return when + "  " + amount + "  " + label + ": " + meaning;
    }
}
