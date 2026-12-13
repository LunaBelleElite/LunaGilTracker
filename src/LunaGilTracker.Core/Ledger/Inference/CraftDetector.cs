using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ledger.Inference;

/// <summary>
/// Turns two bag snapshots taken around a crafting session into craft ledger entries (design L6). The diff is net:
/// a positive difference is a product, a negative one is a material consumed. Every entry is
/// <see cref="Confidence.Inferred"/>, because there is no craft event, only "the bags changed while crafting".
/// Times and ids are passed in, so the detector reads no clock.
/// </summary>
public sealed class CraftDetector
{
    private readonly Func<Guid> _newId;
    private Dictionary<(uint ItemId, bool IsHq), long>? _start;

    /// <summary>Creates a detector.</summary>
    /// <param name="newId">Id source: the session group id is drawn first, then one id per entry.</param>
    public CraftDetector(Func<Guid> newId) => _newId = newId;

    /// <summary>Whether a start snapshot is held.</summary>
    public bool HasStart => _start is not null;

    /// <summary>Records the bag contents when crafting began, replacing any earlier start.</summary>
    /// <param name="bag">The bag contents; ItemId is the base item id.</param>
    /// <param name="at">When.</param>
    public void Start(IReadOnlyList<BagItem> bag, DateTimeOffset at) => _start = Sum(bag);

    /// <summary>Drops the start snapshot (logout while crafting).</summary>
    public void Discard() => _start = null;

    /// <summary>Diffs the end snapshot against the start and clears the start.</summary>
    /// <param name="character">Whose ledger the entries belong to.</param>
    /// <param name="bag">The bag contents when crafting ended.</param>
    /// <param name="at">When; used for both <see cref="LedgerEntry.At"/> and <see cref="LedgerEntry.RecordedAt"/>.</param>
    /// <returns>The craft entries, empty when nothing changed or there was no start snapshot.</returns>
    public IReadOnlyList<LedgerEntry> End(CharacterKey character, IReadOnlyList<BagItem> bag, DateTimeOffset at)
    {
        var start = _start;
        _start = null;
        if (start is null)
        {
            return Array.Empty<LedgerEntry>();
        }

        var end = Sum(bag);
        var keys = new SortedSet<(uint ItemId, bool IsHq)>(start.Keys);
        keys.UnionWith(end.Keys);

        var products = new List<ItemLine>();
        var consumed = new List<ItemLine>();
        foreach (var key in keys)
        {
            start.TryGetValue(key, out var before);
            end.TryGetValue(key, out var after);
            var diff = after - before;
            var quality = key.IsHq ? Quality.Hq : Quality.Nq;
            if (diff > 0)
            {
                products.Add(new ItemLine(key.ItemId, quality, (int)diff));
            }
            else if (diff < 0)
            {
                consumed.Add(new ItemLine(key.ItemId, quality, (int)-diff));
            }
        }

        if (products.Count == 0 && consumed.Count == 0)
        {
            return Array.Empty<LedgerEntry>();
        }

        var group = _newId();
        if (products.Count == 0)
        {
            return new[] { Entry(character, at, group, null, consumed, new[] { LedgerNote.CraftFailed }) };
        }

        var notes = products.Count > 1 ? new[] { LedgerNote.MultiProduct } : Array.Empty<LedgerNote>();
        var entries = new List<LedgerEntry>(products.Count);
        for (var i = 0; i < products.Count; i++)
        {
            entries.Add(Entry(character, at, group, products[i], i == 0 ? consumed : new List<ItemLine>(), notes));
        }

        return entries;
    }

    private LedgerEntry Entry(
        CharacterKey character, DateTimeOffset at, Guid group, ItemLine? product,
        IReadOnlyList<ItemLine> components, IReadOnlyList<LedgerNote> notes) =>
        new(_newId(), 1, character, at, LedgerKind.Craft,
            product?.ItemId, product?.Quality, product?.Quantity ?? 0,
            null, null, null, LedgerSource.Auto, Confidence.Inferred,
            null, null, null, null, null, notes, components, group,
            Array.Empty<LedgerLink>(), false, at);

    private static Dictionary<(uint ItemId, bool IsHq), long> Sum(IReadOnlyList<BagItem> bag)
    {
        var totals = new Dictionary<(uint ItemId, bool IsHq), long>();
        foreach (var item in bag)
        {
            var key = (item.ItemId, item.IsHq);
            totals[key] = totals.GetValueOrDefault(key) + item.Quantity;
        }

        return totals;
    }
}
