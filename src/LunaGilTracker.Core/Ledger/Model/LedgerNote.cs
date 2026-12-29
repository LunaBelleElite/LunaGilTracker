namespace LunaGilTracker.Core.Ledger.Model;

/// <summary>A machine-readable caveat on a ledger entry. Persisted as text, so new members may be added later.</summary>
public enum LedgerNote : byte
{
    /// <summary>The observed gil change differs from the computed or stated amount.</summary>
    GilMismatch,

    /// <summary>No gil change was seen to confirm the entry.</summary>
    NoGilSeen,

    /// <summary>A purchase request without a confirmation, recorded from an exact gil match.</summary>
    NoConfirmation,

    /// <summary>A confirmation without a request: the total was taken from the gil change.</summary>
    PriceFromGilOnly,

    /// <summary>The price is not known.</summary>
    PriceUnknown,

    /// <summary>The gil change equalled price times quantity, not plus tax.</summary>
    TaxIncludedInPrice,

    /// <summary>The tax is not known.</summary>
    TaxUnknown,

    /// <summary>The tax derived from a sale message differs from the stored rate.</summary>
    TaxMismatch,

    /// <summary>The request and confirmation quantities differed.</summary>
    QuantityMismatch,

    /// <summary>The quantity is not known.</summary>
    QuantityUnknown,

    /// <summary>Materials were consumed and nothing was gained.</summary>
    CraftFailed,

    /// <summary>The crafting session produced more than one item.</summary>
    MultiProduct,

    /// <summary>Several listings were sold for one gil total.</summary>
    SoldTogether,

    /// <summary>Built from a game log message.</summary>
    FromGameMessage,

    /// <summary>The game message row is not yet confirmed in game, so the entry is inferred.</summary>
    UnverifiedMessage,

    /// <summary>A message sale later seen gone from the retainer.</summary>
    InventoryConfirmed,

    /// <summary>A message sale whose listing was still on the retainer, or whose numbers disagree.</summary>
    InventoryMismatch,

    /// <summary>An NPC shop buy-back.</summary>
    BuyBack,

    /// <summary>The label comes from a context flag, not a message: a guess.</summary>
    ProbableCause,

    /// <summary>Copied from another character's ledger.</summary>
    MergedFrom,

    /// <summary>A gil change nothing claimed or labelled.</summary>
    Unexplained,

    /// <summary>Written by the ledger for an entry nothing explained fully. Kept in ledger files and never shown (user decision 2026-12-13).</summary>
    NeedsReview,

    /// <summary>The game message row was verified before, and this entry's message disagreed with the gil change, so the row was demoted.</summary>
    MessageDemoted,

    /// <summary>
    /// A retainer's gil had risen since this computer last looked and nothing recorded here explains it, so it is counted as a
    /// sale with no item: sales made while playing on another computer, or for a price too far from the listed one (2026-12-28).
    /// </summary>
    UnseenPlay,

    /// <summary>
    /// A message sale whose gil was found in a retainer's unexplained rise and taken off it, without its listing being seen to
    /// go (2026-12-28). It accounts for one rise only and is not matched again.
    /// </summary>
    RetainerGilCounted,
}
