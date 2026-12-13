namespace LunaGilTracker.Core.Models;

/// <summary>One market-board listing copied out of a game event as plain values.</summary>
/// <param name="ItemId">The base item id.</param>
/// <param name="Hq">Whether the listing is high quality.</param>
/// <param name="UnitPrice">Gil per unit.</param>
/// <param name="Quantity">Units in the listing.</param>
/// <param name="OnMannequin">Whether the listing is on a mannequin.</param>
public sealed record CapturedListing(uint ItemId, bool Hq, long UnitPrice, int Quantity, bool OnMannequin);

/// <summary>An offerings event copied as plain values.</summary>
/// <param name="WorldName">The world the player was on when the event arrived.</param>
/// <param name="At">When the event arrived (UTC).</param>
/// <param name="Listings">The listings in the event.</param>
public sealed record CapturedOfferings(string WorldName, DateTimeOffset At, IReadOnlyList<CapturedListing> Listings);

/// <summary>One history entry copied as plain values; the buyer is deliberately not carried.</summary>
/// <param name="ItemId">The base item id.</param>
/// <param name="Hq">Whether the sale was high quality.</param>
/// <param name="UnitPrice">Gil per unit.</param>
/// <param name="Quantity">Units sold.</param>
/// <param name="OnMannequin">Whether the sale was from a mannequin.</param>
/// <param name="SoldAt">When the sale happened (UTC).</param>
public sealed record CapturedSale(uint ItemId, bool Hq, long UnitPrice, int Quantity, bool OnMannequin, DateTimeOffset SoldAt);

/// <summary>A history event copied as plain values.</summary>
/// <param name="WorldName">The world the player was on when the event arrived.</param>
/// <param name="At">When the event arrived (UTC).</param>
/// <param name="Sales">The sales in the event.</param>
public sealed record CapturedHistory(string WorldName, DateTimeOffset At, IReadOnlyList<CapturedSale> Sales);
