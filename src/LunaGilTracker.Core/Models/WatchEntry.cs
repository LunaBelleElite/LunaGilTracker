namespace LunaGilTracker.Core.Models;

/// <summary>One item on the watch list.</summary>
/// <param name="ItemId">The base item id.</param>
/// <param name="Quality">Which quality to watch.</param>
/// <param name="Scope">The market to watch; defaults to the player's home world.</param>
/// <param name="TargetPrice">Per-unit gil target; null means no target rule.</param>
/// <param name="Overrides">Per-entry rule overrides; null means use the global settings.</param>
/// <param name="AddedAt">When the entry was added (UTC).</param>
/// <param name="Note">Free text the user typed, if any.</param>
public sealed record WatchEntry(
    uint ItemId,
    WatchQuality Quality,
    MarketScope Scope,
    long? TargetPrice,
    RuleOverrides? Overrides,
    DateTimeOffset AddedAt,
    string? Note)
{
    /// <summary>
    /// Whether this entry also tracks every world the character can travel to. <see cref="CrossWorldMode.Inherit"/>
    /// follows the global setting. Not part of the entry's identity (item, quality, scope).
    /// </summary>
    public CrossWorldMode CrossWorld { get; init; } = CrossWorldMode.Inherit;
}

/// <summary>A watch entry's own choice about tracking across worlds (design v0.3 D6).</summary>
public enum CrossWorldMode
{
    /// <summary>Use the global "track across worlds" setting.</summary>
    Inherit = 0,

    /// <summary>Track across worlds for this entry whatever the global setting says.</summary>
    On = 1,

    /// <summary>Never track across worlds for this entry whatever the global setting says.</summary>
    Off = 2,
}

/// <summary>Per-entry overrides of the global rule settings; null means "use the global value".</summary>
/// <param name="BelowTypicalEnabled">Turn the below-typical rule on or off.</param>
/// <param name="MedianWindowDays">Days in the median window.</param>
/// <param name="MinDays">Minimum days with a value.</param>
/// <param name="PercentBelow">Fraction below typical that fires the rule.</param>
/// <param name="SuppressOnThinSales">Suppress the flag when sales are thin.</param>
public sealed record RuleOverrides(
    bool? BelowTypicalEnabled,
    int? MedianWindowDays,
    int? MinDays,
    double? PercentBelow,
    bool? SuppressOnThinSales);
