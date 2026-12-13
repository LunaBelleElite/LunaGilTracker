using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Abstractions;

/// <summary>The single entry point every ledger adapter calls. Implementations only enqueue and return.</summary>
public interface ILedgerSink
{
    /// <summary>A character logged in; sets the gil baseline.</summary>
    /// <param name="character">Who logged in.</param>
    /// <param name="gil">Their gil, or null when unreadable.</param>
    /// <param name="at">When.</param>
    void CharacterLoggedIn(CharacterKey character, long? gil, DateTimeOffset at);

    /// <summary>The character logged out; pending work is flushed.</summary>
    /// <param name="at">When.</param>
    void CharacterLoggedOut(DateTimeOffset at);

    /// <summary>The character's gil was read.</summary>
    /// <param name="gil">The gil now.</param>
    /// <param name="at">When.</param>
    void GilObserved(long gil, DateTimeOffset at);

    /// <summary>A context flag changed.</summary>
    /// <param name="flag">Which flag.</param>
    /// <param name="value">Its new value.</param>
    /// <param name="at">When.</param>
    void ContextChanged(GilContext flag, bool value, DateTimeOffset at);

    /// <summary>A game log message of a known id arrived.</summary>
    /// <param name="message">The copied message.</param>
    void LogMessageReceived(CapturedLogMessage message);

    /// <summary>A market-board purchase was requested.</summary>
    /// <param name="request">The copied request.</param>
    void PurchaseRequested(CapturedPurchaseRequest request);

    /// <summary>A market-board purchase was confirmed.</summary>
    /// <param name="purchase">The copied confirmation.</param>
    void ItemPurchased(CapturedPurchase purchase);

    /// <summary>Market tax rates arrived.</summary>
    /// <param name="rates">The copied rates.</param>
    void TaxRatesReceived(CapturedTaxRates rates);

    /// <summary>A crafting session started.</summary>
    /// <param name="bag">The bag contents at the start.</param>
    /// <param name="at">When.</param>
    void CraftingStarted(IReadOnlyList<BagItem> bag, DateTimeOffset at);

    /// <summary>A crafting session ended.</summary>
    /// <param name="bag">The bag contents at the end.</param>
    /// <param name="at">When.</param>
    void CraftingEnded(IReadOnlyList<BagItem> bag, DateTimeOffset at);

    /// <summary>A summoned retainer was observed.</summary>
    /// <param name="observation">The copied observation.</param>
    void RetainerObserved(RetainerObservation observation);
}
