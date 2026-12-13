namespace LunaGilTracker.Core.Models;

/// <summary>Where a stored sale record came from.</summary>
public enum SaleSource : byte
{
    /// <summary>Captured from the in-game market-board history.</summary>
    InGame = 0,

    /// <summary>Fetched from Universalis (the own world's full-resolution past sales). Needs history file format 2.</summary>
    Universalis = 1,
}

/// <summary>One sale from the market-board history. The buyer's name is deliberately not kept, anywhere.</summary>
/// <param name="ItemId">The base item id.</param>
/// <param name="Quality">NQ or HQ.</param>
/// <param name="Scope">The market the sale happened in.</param>
/// <param name="SoldAt">When the sale happened (UTC).</param>
/// <param name="UnitPrice">Gil per unit.</param>
/// <param name="Quantity">Units sold.</param>
/// <param name="CapturedAt">When this plugin saw the record (UTC).</param>
/// <remarks>
/// <see cref="Source"/> is an optional property outside the positional list, so existing constructor calls compile
/// unchanged. Any value other than <see cref="SaleSource.InGame"/> needs history file format 2; an older build that
/// meets a format-2 file leaves it read-only.
/// </remarks>
public sealed record SaleRecord(
    uint ItemId,
    Quality Quality,
    MarketScope Scope,
    DateTimeOffset SoldAt,
    long UnitPrice,
    int Quantity,
    DateTimeOffset CapturedAt)
{
    /// <summary>Where this record came from. Defaults to <see cref="SaleSource.InGame"/>.</summary>
    public SaleSource Source { get; init; } = SaleSource.InGame;
}
