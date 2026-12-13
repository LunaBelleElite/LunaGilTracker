using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Inference;

/// <summary>The tax worked out for one sale, with the caveats that go with it.</summary>
/// <param name="Tax">The tax in gil, or null when it cannot be known (never assumed).</param>
/// <param name="Notes">The notes the entry should carry.</param>
public sealed record SaleTaxResult(long? Tax, IReadOnlyList<LedgerNote> Notes);

/// <summary>
/// Caches the game's market tax rates per city and cross-checks a sale's tax against them. Tax itself always
/// comes from the game's own numbers; a rate here is only ever a cross-check and is never assumed. Time is always
/// passed in. Not thread-safe: the ledger service calls it from one place.
/// </summary>
public sealed class TaxBook
{
    // Both id tables are unverified (design L5, in-game check 7): the values are from memory.
    private static readonly IReadOnlyDictionary<int, MarketCity> CityIds = new Dictionary<int, MarketCity>
    {
        [1] = MarketCity.LimsaLominsa,
        [2] = MarketCity.Gridania,
        [3] = MarketCity.Uldah,
        [4] = MarketCity.Ishgard,
        [7] = MarketCity.Kugane,
        [10] = MarketCity.Crystarium,
        [12] = MarketCity.Sharlayan,
        [14] = MarketCity.Tuliyollal,
    };

    private static readonly IReadOnlyDictionary<uint, MarketCity> TownIds = new Dictionary<uint, MarketCity>
    {
        [1] = MarketCity.LimsaLominsa,
        [2] = MarketCity.Gridania,
        [3] = MarketCity.Uldah,
        [4] = MarketCity.Ishgard,
        [7] = MarketCity.Kugane,
        [10] = MarketCity.Crystarium,
        [12] = MarketCity.Sharlayan,
        [14] = MarketCity.Tuliyollal,
    };

    private CapturedTaxRates? _latest;

    /// <summary>
    /// Stores a payload. A payload received later replaces the one held; one received earlier than the one held
    /// (arriving late) is ignored.
    /// </summary>
    /// <param name="rates">The payload.</param>
    public void Update(CapturedTaxRates rates)
    {
        if (_latest is null || rates.At >= _latest.At)
        {
            _latest = rates;
        }
    }

    /// <summary>Reads a city's rate while the payload is still valid.</summary>
    /// <param name="city">The city.</param>
    /// <param name="at">When the rate is wanted; a payload is valid only before its ValidUntil.</param>
    /// <returns>The rate in whole percent, or null when there is no payload, it has expired, or it lacks the city.</returns>
    public uint? RateFor(MarketCity city, DateTimeOffset at)
    {
        if (_latest is null || at >= _latest.ValidUntil)
        {
            return null;
        }

        return _latest.Rates.TryGetValue(city, out var rate) ? rate : null;
    }

    /// <summary>Maps the retainer city id carried by a purchase or listing to a city.</summary>
    /// <param name="retainerCityId">The id.</param>
    /// <returns>The city, or null for an id not in the table.</returns>
    public static MarketCity? CityFromRetainerCityId(int retainerCityId) =>
        CityIds.TryGetValue(retainerCityId, out var city) ? city : null;

    /// <summary>Maps the town id carried by a retainer sale message to a city.</summary>
    /// <param name="townId">The id.</param>
    /// <returns>The city, or null for an id not in the table.</returns>
    public static MarketCity? CityFromTownId(uint townId) =>
        TownIds.TryGetValue(townId, out var city) ? city : null;

    /// <summary>The tax a valid rate predicts: the floor of gross times rate over 100.</summary>
    /// <param name="city">The city, or null when unknown.</param>
    /// <param name="gross">The gross amount in gil.</param>
    /// <param name="at">When.</param>
    /// <returns>The expected tax, or null when the city is unknown or no valid rate is held.</returns>
    public long? ExpectedTax(MarketCity? city, long gross, DateTimeOffset at)
    {
        if (city is not { } known || RateFor(known, at) is not { } rate)
        {
            return null;
        }

        return gross * rate / 100;
    }

    /// <summary>
    /// Works out a sale's tax from the message's own numbers (listed price times quantity minus gil received),
    /// then cross-checks it against the city's rate when one is valid. A missing input, or a received amount above
    /// the listed total, gives no tax and <see cref="LedgerNote.TaxUnknown"/>; a rate is never used to fill it in.
    /// A derived tax differing from the rate's by more than the quantity (1 gil of rounding slack per unit) adds
    /// <see cref="LedgerNote.TaxMismatch"/>; both numbers stay visible.
    /// </summary>
    /// <param name="city">The sale's city, or null when unknown (skips the cross-check).</param>
    /// <param name="listedUnitPrice">Listed price per unit, or null.</param>
    /// <param name="quantity">Units sold, or null.</param>
    /// <param name="received">Gil received, or null.</param>
    /// <param name="at">When.</param>
    /// <returns>The tax and its notes.</returns>
    public SaleTaxResult CheckSale(MarketCity? city, long? listedUnitPrice, int? quantity, long? received, DateTimeOffset at)
    {
        if (listedUnitPrice is not { } unit || quantity is not { } qty || received is not { } got || qty <= 0)
        {
            return Unknown();
        }

        var gross = unit * qty;
        var tax = gross - got;
        if (tax < 0)
        {
            return Unknown();
        }

        var notes = new List<LedgerNote>();
        if (ExpectedTax(city, gross, at) is { } expected && Math.Abs(tax - expected) > qty)
        {
            notes.Add(LedgerNote.TaxMismatch);
        }

        return new SaleTaxResult(tax, notes);
    }

    private static SaleTaxResult Unknown() => new(null, new[] { LedgerNote.TaxUnknown });
}
