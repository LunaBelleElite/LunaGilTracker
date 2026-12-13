namespace LunaGilTracker.Core.Ledger.Model;

/// <summary>
/// The two shared rules about which entries count where. Every view, the merge preview and the balance graph ask these, so
/// a new kind is decided in one place.
/// </summary>
public static class LedgerKinds
{
    /// <summary>
    /// Whether gil of this kind is made or spent: false for <see cref="LedgerKind.Adjustment"/> (gil the plugin could not
    /// explain) and <see cref="LedgerKind.Transfer"/> (gil moved between the player and a retainer), true for every other kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>True when its gil belongs in made, spent, net and crafted profit.</returns>
    public static bool CountsAsMadeOrSpent(LedgerKind kind) => kind is not (LedgerKind.Adjustment or LedgerKind.Transfer);

    /// <summary>
    /// Whether an entry changed the player's own gil: it is live, has a gil value and did not happen at a retainer
    /// (<see cref="LedgerVenue.Retainer"/> gil is the retainer's, not the player's). A transfer counts, since its amount is the
    /// player's side of the move; an adjustment counts too.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>True when its gil delta is part of the player's balance.</returns>
    public static bool MovesPlayerBalance(LedgerEntry entry) =>
        !entry.Deleted && entry.GilDelta is not null && entry.Venue != LedgerVenue.Retainer;

    /// <summary>
    /// The moment an entry's gil is placed on the balance timeline: the time of the gil reading it was taken from
    /// (<see cref="LedgerEntry.GilAt"/>) when it has one, otherwise the time the entry says it happened (<see cref="LedgerEntry.At"/>).
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The reading time, or the event time when there is none.</returns>
    public static DateTimeOffset BalanceTime(LedgerEntry entry) => entry.GilAt ?? entry.At;
}
