using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ledger.Inference;

/// <summary>
/// Turns a mapped retainer or mannequin sale message into a Sale entry (design L7). The gil goes to the retainer, not
/// the player, so the message's own amount is the entry's gil effect and this reader never claims a player gil change
/// (it holds no reference to the gil tracker). The amount is what was received after fees; the listed unit price is
/// the pre-tax price the message states. Times are passed in.
/// </summary>
public sealed class RetainerSaleMessageReader
{
    private readonly Func<Guid> _newId;
    private readonly Func<LedgerSettings> _settings;
    private readonly Func<uint?, long, DateTimeOffset, long?>? _expectedTax;

    /// <summary>Creates a reader.</summary>
    /// <param name="newId">Supplies entry ids (called once per entry produced).</param>
    /// <param name="settings">Supplies the current settings.</param>
    /// <param name="expectedTax">
    /// Optional tax cross-check: given the message's town id, the gross (listed unit price times quantity) and the
    /// time, returns the tax the stored rate predicts, or null when no valid rate or city is known. When null, the
    /// cross-check is skipped.
    /// </param>
    public RetainerSaleMessageReader(
        Func<Guid> newId, Func<LedgerSettings> settings, Func<uint?, long, DateTimeOffset, long?>? expectedTax = null)
    {
        _newId = newId;
        _settings = settings;
        _expectedTax = expectedTax;
    }

    /// <summary>
    /// Builds a Sale entry from a retainer (748, 745) or mannequin (6081, 6082) sale message. Any other cause, and the
    /// entrusted-proceeds hint (4578), produce nothing, as does <see cref="LedgerSettings.DetectRetainerSalesFromMessages"/>
    /// being off.
    /// </summary>
    /// <param name="character">Whose ledger the entry belongs to.</param>
    /// <param name="cause">The mapped message.</param>
    /// <param name="now">When the entry is recorded.</param>
    /// <returns>The entry, or null when nothing is recorded.</returns>
    public LedgerEntry? Read(CharacterKey character, MappedGilCause cause, DateTimeOffset now)
    {
        if (!_settings().DetectRetainerSalesFromMessages)
        {
            return null;
        }

        return cause.Row.Cause switch
        {
            GilCause.RetainerSale => ReadRetainer(character, cause, now),
            GilCause.MannequinSale => ReadMannequin(character, cause, now),
            _ => null,
        };
    }

    private LedgerEntry ReadRetainer(CharacterKey character, MappedGilCause cause, DateTimeOffset now)
    {
        var notes = BaseNotes(cause);
        var received = cause.Amount;
        var single = cause.Row.LogMessageId == 748;

        var quantity = cause.Quantity is > 0 ? cause.Quantity.Value : single ? 1 : 0;
        if (quantity == 0)
        {
            notes.Add(LedgerNote.QuantityUnknown);
        }

        long? tax = null;
        if (cause.ListedUnitPrice is { } listed && quantity > 0 && received is { } got)
        {
            var gross = listed * quantity;
            var derived = gross - got;
            if (derived >= 0)
            {
                tax = derived;
                if (_expectedTax?.Invoke(cause.TownId, gross, cause.At) is { } expected
                    && Math.Abs(derived - expected) > quantity)
                {
                    notes.Add(LedgerNote.TaxMismatch);
                }
            }
        }

        if (tax is null)
        {
            notes.Add(LedgerNote.TaxUnknown);
        }

        long? unitPrice = cause.ListedUnitPrice
            ?? (quantity > 0 && received is { } net ? net / quantity : null);

        return Build(character, cause, now, cause.ItemId, quantity, unitPrice, tax, LedgerVenue.Retainer, notes);
    }

    private LedgerEntry ReadMannequin(CharacterKey character, MappedGilCause cause, DateTimeOffset now)
    {
        var notes = BaseNotes(cause);
        var together = cause.Row.LogMessageId == 6082;
        uint? itemId = together ? null : cause.ItemId;
        var quantity = together ? 0 : 1;
        if (together)
        {
            notes.Add(LedgerNote.SoldTogether);
            notes.Add(LedgerNote.QuantityUnknown);
        }

        notes.Add(LedgerNote.TaxUnknown);
        long? unitPrice = quantity > 0 && cause.Amount is { } amount ? amount / quantity : null;
        return Build(character, cause, now, itemId, quantity, unitPrice, null, LedgerVenue.Mannequin, notes);
    }

    private static List<LedgerNote> BaseNotes(MappedGilCause cause)
    {
        var notes = new List<LedgerNote> { LedgerNote.FromGameMessage };
        if (!cause.Row.Verified)
        {
            notes.Add(LedgerNote.UnverifiedMessage);
        }

        return notes;
    }

    private LedgerEntry Build(
        CharacterKey character, MappedGilCause cause, DateTimeOffset now, uint? itemId, int quantity,
        long? unitPrice, long? tax, LedgerVenue venue, List<LedgerNote> notes) =>
        new(
            _newId(), 1, character, cause.At, LedgerKind.Sale,
            itemId, itemId is null ? null : cause.IsHq ? Quality.Hq : Quality.Nq,
            quantity, unitPrice, tax, GilDelta: cause.Amount,
            LedgerSource.Auto, cause.Row.Verified ? Confidence.Solid : Confidence.Inferred,
            venue, Label: null, LabelBasis: null, cause.Row.LogMessageId,
            Reason: null, notes, Array.Empty<ItemLine>(), GroupId: null, Array.Empty<LedgerLink>(),
            Deleted: false, RecordedAt: now);
}
