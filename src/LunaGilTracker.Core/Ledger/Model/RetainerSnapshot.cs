namespace LunaGilTracker.Core.Ledger.Model;

/// <summary>What the plugin last saw of one retainer's gil and market listings.</summary>
/// <param name="RetainerKey">A key the plugin gave the retainer; it stays the same when the retainer is renamed.</param>
/// <param name="Gil">The retainer's gil, or null when not seen.</param>
/// <param name="Listings">The non-empty market slots.</param>
/// <param name="LastSeen">When the snapshot was last updated.</param>
/// <param name="RetainerName">The retainer's name as last read from the game, or null when it was never read (older files).</param>
/// <param name="RetainerId">The game's id for the retainer as last read, or null when it was never read.</param>
/// <param name="Unsure">True when this may be an earlier look of a retainer that another snapshot now describes: a nameless
/// visit was cut where every listing changed and the gil could not be compared. Such a snapshot is never compared against,
/// only refreshed; the next refresh clears the mark.</param>
/// <param name="Prices">The listed unit price per market slot, as last read from the game, for the slots whose price was read
/// (above zero); null when none was read (older files, or a read that returned nothing). Kept apart from
/// <see cref="Listings"/> on purpose, so listing equality (which matching relies on) never depends on a price.</param>
public sealed record RetainerSnapshot(
    Guid RetainerKey, long? Gil, IReadOnlyList<MarketSlot> Listings, DateTimeOffset LastSeen,
    string? RetainerName = null, ulong? RetainerId = null, bool Unsure = false, IReadOnlyDictionary<uint, long>? Prices = null);

/// <summary>Rules for telling whether two looks at a retainer are the same retainer.</summary>
public static class RetainerIdentity
{
    /// <summary>True when a name or id was read, so the look can be matched by who the retainer is.</summary>
    /// <param name="name">The name read, if any.</param>
    /// <param name="id">The id read, if any.</param>
    /// <returns>Whether either is usable.</returns>
    public static bool Has(string? name, ulong? id) => !string.IsNullOrWhiteSpace(name) || id is > 0;

    /// <summary>
    /// True when both sides carry an identity and it is the same retainer: the ids when both have one, otherwise the names
    /// (ignoring case). Two looks with nothing in common to compare are never the same.
    /// </summary>
    /// <param name="nameA">The first name.</param>
    /// <param name="idA">The first id.</param>
    /// <param name="nameB">The second name.</param>
    /// <param name="idB">The second id.</param>
    /// <returns>Whether they are the same retainer.</returns>
    public static bool Same(string? nameA, ulong? idA, string? nameB, ulong? idB)
    {
        if (idA is > 0 && idB is > 0)
        {
            return idA == idB;
        }

        return !string.IsNullOrWhiteSpace(nameA) && !string.IsNullOrWhiteSpace(nameB)
            && string.Equals(nameA.Trim(), nameB.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
