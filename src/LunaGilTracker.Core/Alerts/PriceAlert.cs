using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Alerts;

/// <summary>One watched item and quality whose price is at or below the user's target.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Quality">NQ or HQ.</param>
/// <param name="EntryScope">The market the watch entry watches.</param>
/// <param name="Price">The lowest unit price found.</param>
/// <param name="Target">The user's target.</param>
/// <param name="WorldName">The world the price is on; null when not known.</param>
/// <param name="DataCenterName">The data center the price is on; null when not known.</param>
/// <param name="DataTime">When the price was observed; null when the only time known is not this price's.</param>
/// <param name="Age">How old the price was when it was found; null together with <paramref name="DataTime"/>.</param>
public sealed record PriceAlert(
    uint ItemId,
    Quality Quality,
    MarketScope EntryScope,
    long Price,
    long Target,
    string? WorldName,
    string? DataCenterName,
    DateTimeOffset? DataTime,
    TimeSpan? Age)
{
    /// <summary>What the alert memory remembers this alert under.</summary>
    public PriceAlertKey Key => new(ItemId, Quality, EntryScope);
}

/// <summary>One watched series, as the alert memory knows it.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Quality">NQ or HQ.</param>
/// <param name="Scope">The market the watch entry watches.</param>
public readonly record struct PriceAlertKey(uint ItemId, Quality Quality, MarketScope Scope);

/// <summary>What one check found.</summary>
/// <param name="Hits">Series at or below target, one per key, whether or not they were alerted before.</param>
/// <param name="Rearm">Series this check saw above target (or without a target): the next hit is news again.</param>
public sealed record PriceAlertFindings(IReadOnlyList<PriceAlert> Hits, IReadOnlyList<PriceAlertKey> Rearm);

/// <summary>The game's worlds as the finder needs them; read them on the thread that may read game data.</summary>
/// <param name="Reach">The worlds the character can travel to.</param>
/// <param name="All">Every world the game knows, for data-center names.</param>
/// <param name="HomeWorldId">The home world id, or null when unknown.</param>
public sealed record PriceAlertWorlds(IReadOnlyList<WorldRecord> Reach, IReadOnlyList<WorldRecord> All, uint? HomeWorldId);

/// <summary>How much of what one check asked for was really seen. A series only re-arms on a complete look.</summary>
/// <param name="PriceMissed">(Scope, item) pairs whose own price was not fetched and stored.</param>
/// <param name="ListingsComplete">Items whose listings were fetched and stored for every data center in reach.</param>
public sealed record PriceAlertSight(
    IReadOnlyCollection<(MarketScope Scope, uint ItemId)> PriceMissed, IReadOnlyCollection<uint> ListingsComplete)
{
    /// <summary>
    /// Review fix 2026-12-15: true when the reach has no world outside the home region (the "My region" reach), so the aggregated region figure
    /// already covers all of it and a world entry's "above target" does not wait for every data center's listings. False for "All data centers",
    /// where only a check that saw every data center's listings can say the whole reach is above target.
    /// </summary>
    public bool RegionCoversReach { get; init; }
}
