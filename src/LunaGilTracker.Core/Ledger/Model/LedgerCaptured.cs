namespace LunaGilTracker.Core.Ledger.Model;

/// <summary>A market-board purchase request, copied out of the game event.</summary>
/// <param name="ListingId">The listing id.</param>
/// <param name="RetainerId">The selling retainer's id.</param>
/// <param name="CatalogId">The catalog item id (HQ may be offset).</param>
/// <param name="Quantity">Units requested.</param>
/// <param name="PricePerUnit">The listed price per unit.</param>
/// <param name="TotalTax">The tax the game reports.</param>
/// <param name="IsHq">Whether the listing is high quality.</param>
/// <param name="RetainerCityId">The retainer's city id.</param>
/// <param name="At">When the event arrived.</param>
public sealed record CapturedPurchaseRequest(
    ulong ListingId, ulong RetainerId, uint CatalogId, uint Quantity, uint PricePerUnit, uint TotalTax, bool IsHq, int RetainerCityId, DateTimeOffset At);

/// <summary>A market-board purchase confirmation, which carries no price.</summary>
/// <param name="CatalogId">The catalog item id.</param>
/// <param name="Quantity">Units bought.</param>
/// <param name="At">When the event arrived.</param>
public sealed record CapturedPurchase(uint CatalogId, uint Quantity, DateTimeOffset At);

/// <summary>The cities that have a market tax rate.</summary>
public enum MarketCity : byte
{
    /// <summary>Limsa Lominsa.</summary>
    LimsaLominsa,

    /// <summary>Gridania.</summary>
    Gridania,

    /// <summary>Ul'dah.</summary>
    Uldah,

    /// <summary>Ishgard.</summary>
    Ishgard,

    /// <summary>Kugane.</summary>
    Kugane,

    /// <summary>Crystarium.</summary>
    Crystarium,

    /// <summary>Old Sharlayan.</summary>
    Sharlayan,

    /// <summary>Tuliyollal.</summary>
    Tuliyollal,
}

/// <summary>Market tax rates, copied out of the game event.</summary>
/// <param name="Category">The payload's category number (meaning unverified).</param>
/// <param name="Rates">One rate per city.</param>
/// <param name="ValidUntil">When the rates stop being valid (UTC).</param>
/// <param name="At">When the event arrived.</param>
public sealed record CapturedTaxRates(uint Category, IReadOnlyDictionary<MarketCity, uint> Rates, DateTimeOffset ValidUntil, DateTimeOffset At);

/// <summary>One stack in the bags.</summary>
/// <param name="ItemId">The base item id.</param>
/// <param name="IsHq">Whether the stack is high quality.</param>
/// <param name="Quantity">How many.</param>
public sealed record BagItem(uint ItemId, bool IsHq, int Quantity);

/// <summary>One occupied slot of a retainer's market listings.</summary>
/// <param name="Slot">The slot number.</param>
/// <param name="ItemId">The base item id.</param>
/// <param name="IsHq">Whether the stack is high quality.</param>
/// <param name="Quantity">How many.</param>
public sealed record MarketSlot(uint Slot, uint ItemId, bool IsHq, int Quantity);

/// <summary>What was seen of a summoned retainer at one moment.</summary>
/// <param name="Gil">The retainer's gil, or null when not seen.</param>
/// <param name="Listings">The non-empty market slots.</param>
/// <param name="At">When it was seen.</param>
/// <param name="RetainerName">The summoned retainer's name read from the game, or null when it could not be read.</param>
/// <param name="RetainerId">The summoned retainer's game id, or null when it could not be read.</param>
/// <param name="Prices">The listed unit price per market slot, for the listed slots whose price was read (above zero); null when
/// none was read. A missing slot means its price is unknown.</param>
public sealed record RetainerObservation(
    long? Gil, IReadOnlyList<MarketSlot> Listings, DateTimeOffset At, string? RetainerName = null, ulong? RetainerId = null,
    IReadOnlyDictionary<uint, long>? Prices = null);

/// <summary>
/// One game log message, copied inside the callback. <see cref="IntParams"/>[i] is the value of parameter i when it
/// could be read as an integer, else null. String parameters are not copied.
/// </summary>
/// <param name="LogMessageId">The log message row id.</param>
/// <param name="IntParams">The integer parameters by index.</param>
/// <param name="At">When the message arrived.</param>
public sealed record CapturedLogMessage(uint LogMessageId, IReadOnlyList<int?> IntParams, DateTimeOffset At);

/// <summary>Context flags that help explain a gil change.</summary>
[Flags]
public enum GilContext : byte
{
    /// <summary>No flag.</summary>
    None = 0,

    /// <summary>Between areas (a teleport or zone change).</summary>
    BetweenAreas = 1,

    /// <summary>Using a chocobo taxi.</summary>
    ChocoboTaxi = 2,

    /// <summary>Melding materia.</summary>
    MeldingMateria = 4,

    /// <summary>Using housing functions.</summary>
    HousingFunctions = 8,

    /// <summary>At a summoning bell.</summary>
    SummoningBell = 16,
}
