using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Sync;

/// <summary>Says whether two revisions that carry the same revision number are the same edit.</summary>
internal static class RevisionContent
{
    /// <summary>The text that separates a sync revision's fixed reason from the reason the user typed at import.</summary>
    public const string UserReasonMarker = ". Reason: ";

    /// <summary>
    /// True when two revisions hold the same content. The owner and the time the revision was written are not compared (the same
    /// edit reaches two computers at different times, and each re-owns it); a reason written by a sync is compared without the
    /// reason typed at import, so two computers that sync the same overlap each write the same revision.
    /// </summary>
    /// <param name="a">One revision.</param>
    /// <param name="b">Another revision.</param>
    /// <returns>True when they hold the same content.</returns>
    public static bool Same(LedgerEntry a, LedgerEntry b) =>
        a.Id == b.Id && a.Revision == b.Revision && a.At == b.At && a.Kind == b.Kind && a.ItemId == b.ItemId
        && a.Quality == b.Quality && a.Quantity == b.Quantity && a.UnitPrice == b.UnitPrice && a.Tax == b.Tax
        && a.GilDelta == b.GilDelta && a.Source == b.Source && a.Confidence == b.Confidence && a.Venue == b.Venue
        && a.Label == b.Label && a.LabelBasis == b.LabelBasis && a.LogMessageId == b.LogMessageId
        && ReasonKey(a.Reason) == ReasonKey(b.Reason) && a.Notes.SequenceEqual(b.Notes) && a.Components.SequenceEqual(b.Components)
        && a.GroupId == b.GroupId && a.Links.SequenceEqual(b.Links) && a.Deleted == b.Deleted && a.GilAt == b.GilAt
        && a.Retainer == b.Retainer;

    private static string? ReasonKey(string? reason)
    {
        if (reason is null || !reason.StartsWith(AdjustmentOverlap.SyncPrefix, StringComparison.Ordinal))
        {
            return reason;
        }

        var cut = reason.IndexOf(UserReasonMarker, StringComparison.Ordinal);
        return cut < 0 ? reason : reason[..cut];
    }
}
