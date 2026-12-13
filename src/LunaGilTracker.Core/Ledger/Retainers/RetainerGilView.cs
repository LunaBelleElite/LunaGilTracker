using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Retainers;

/// <summary>One retainer's line in the per-retainer gil list.</summary>
/// <param name="RetainerKey">The snapshot's key.</param>
/// <param name="DisplayName">The retainer's name, or <see cref="RetainerGilView.UnknownName"/> for a snapshot stored before names were read.</param>
/// <param name="Gil">The retainer's gil as last seen, or null when it was never seen.</param>
/// <param name="ListingCount">How many market listings it had when last seen.</param>
/// <param name="LastSeen">When it was last seen.</param>
/// <param name="Unsure">True when the snapshot is marked unsure: it may be an earlier look of a retainer another row now describes.</param>
public sealed record RetainerGilRow(Guid RetainerKey, string DisplayName, long? Gil, int ListingCount, DateTimeOffset LastSeen, bool Unsure = false);

/// <summary>Turns stored retainer snapshots into the rows and total the per-retainer gil list shows. Pure.</summary>
public static class RetainerGilView
{
    /// <summary>The label for a snapshot that has no stored name.</summary>
    public const string UnknownName = "Unknown retainer";

    /// <summary>Text the retainer list appends to the name of an unsure row.</summary>
    public const string UnsureSuffix = " (unsure)";

    /// <summary>
    /// One row per snapshot that is not a repeat (see <see cref="IsRepeat"/>), sorted by display name (ignoring case), then
    /// newest first, then key. A repeat is left out of the rows exactly as it is left out of <see cref="Total"/>.
    /// </summary>
    /// <param name="snapshots">The stored snapshots.</param>
    /// <returns>The rows.</returns>
    public static IReadOnlyList<RetainerGilRow> Rows(IReadOnlyList<RetainerSnapshot> snapshots) =>
        snapshots
            .Where(s => !IsRepeat(s, snapshots))
            .Select(s => new RetainerGilRow(
                s.RetainerKey,
                string.IsNullOrWhiteSpace(s.RetainerName) ? UnknownName : s.RetainerName.Trim(),
                s.Gil, s.Listings.Count, s.LastSeen, s.Unsure))
            .OrderBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(r => r.LastSeen)
            .ThenBy(r => r.RetainerKey)
            .ToList();

    /// <summary>
    /// The gil of all retainers together. A retainer whose gil was never seen, or a negative value, counts as zero; the sum
    /// stops at the largest value rather than wrapping. A repeat (see <see cref="IsRepeat"/>) is left out: it is most likely
    /// the same retainer seen again, and counting both would count its gil twice.
    /// </summary>
    /// <param name="snapshots">The stored snapshots.</param>
    /// <returns>The total.</returns>
    public static long Total(IReadOnlyList<RetainerSnapshot> snapshots)
    {
        long total = 0;
        foreach (var s in snapshots)
        {
            if (IsRepeat(s, snapshots))
            {
                continue;
            }

            var gil = Math.Max(0, s.Gil ?? 0);
            total = gil > long.MaxValue - total ? long.MaxValue : total + gil;
        }

        return total;
    }

    /// <summary>
    /// The snapshots left after the player forgets one retainer (OI-151): that record goes, and so does every older copy
    /// that was hidden only because of it (see <see cref="IsRepeat"/>), so forgetting never makes a new row appear. A copy
    /// another remaining record still hides stays. An unknown key keeps everything.
    /// </summary>
    /// <param name="snapshots">The stored snapshots.</param>
    /// <param name="key">The key of the retainer to forget.</param>
    /// <returns>The snapshots to keep.</returns>
    public static IReadOnlyList<RetainerSnapshot> Without(IReadOnlyList<RetainerSnapshot> snapshots, Guid key)
    {
        var left = snapshots.Where(s => s.RetainerKey != key).ToList();
        if (left.Count == snapshots.Count)
        {
            return snapshots;
        }

        // Repeated, because removing one hidden copy can uncover an older one that only that copy hid.
        List<RetainerSnapshot> uncovered;
        do
        {
            uncovered = left.Where(s => IsRepeat(s, snapshots) && !IsRepeat(s, left)).ToList();
            left.RemoveAll(uncovered.Contains);
        }
        while (uncovered.Count > 0);

        return left;
    }

    /// <summary>
    /// True when a snapshot with no name and no id is most likely an older look at a retainer another snapshot describes:
    /// a snapshot with an identity, seen at the same time or later, shares at least two identical listings with it, or all of
    /// this snapshot's listings (at least one), or holds
    /// exactly the same gil above zero; or another snapshot with no identity, seen later (or at the same time with a greater key),
    /// holds exactly the same known gil and shares at least one identical listing with it. A snapshot with an identity is
    /// never a repeat.
    /// </summary>
    /// <param name="snapshot">The snapshot to judge.</param>
    /// <param name="all">Every stored snapshot.</param>
    /// <returns>Whether it is left out of the rows and the total.</returns>
    public static bool IsRepeat(RetainerSnapshot snapshot, IReadOnlyList<RetainerSnapshot> all) =>
        !RetainerIdentity.Has(snapshot.RetainerName, snapshot.RetainerId)
        && all.Any(other => !ReferenceEquals(other, snapshot)
            && (IsNamedLaterLook(snapshot, other) || IsNamelessLaterLook(snapshot, other)));

    // Sweep L2 (2026-12-12): an identity-less snapshot superseded by an identified one sharing a listing or the gil.
    // 2026-12-12 (field defect, was: the rows still showed both and only the total left it out): the rows leave it out too.
    // Review follow-up C4 (2026-12-12, was: any equal gil, zero included): zero gil is common to many retainers, so the
    // gil-only branch needs gil above zero; a zero-gil record needs a shared listing.
    // OI-115 (2026-12-12, was: one shared listing): a common stack two retainers both list hid a whole nameless retainer.
    private static bool IsNamedLaterLook(RetainerSnapshot legacy, RetainerSnapshot named) =>
        RetainerIdentity.Has(named.RetainerName, named.RetainerId)
        && named.LastSeen >= legacy.LastSeen
        && (HoldsEnoughListings(legacy, named) || (named.Gil is { } gil && gil > 0 && gil == legacy.Gil));

    private static bool HoldsEnoughListings(RetainerSnapshot legacy, RetainerSnapshot named)
    {
        var shared = legacy.Listings.Count(named.Listings.Contains);
        return shared >= 2 || (shared > 0 && shared == legacy.Listings.Count);
    }

    // Field defect (2026-12-12): one retainer looked at again and again without a name was stored as many records with the
    // same gil. Among identity-less records holding the same known gil and sharing a listing only the newest counts.
    private static bool IsNamelessLaterLook(RetainerSnapshot older, RetainerSnapshot newer) =>
        !RetainerIdentity.Has(newer.RetainerName, newer.RetainerId)
        && older.Gil is { } gil && newer.Gil == gil
        && (newer.LastSeen > older.LastSeen || (newer.LastSeen == older.LastSeen && newer.RetainerKey.CompareTo(older.RetainerKey) > 0))
        && newer.Listings.Any(older.Listings.Contains);
}
