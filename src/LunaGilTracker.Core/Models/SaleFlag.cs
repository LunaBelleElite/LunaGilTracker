namespace LunaGilTracker.Core.Models;

/// <summary>Why an item is flagged as on sale.</summary>
public enum FlagReason
{
    /// <summary>The current price is at or below the user's target.</summary>
    AtOrBelowTarget,

    /// <summary>The current price is well below the item's own typical price.</summary>
    BelowTypical,
}

/// <summary>A caveat attached to a flag.</summary>
public enum FlagNoteKind
{
    /// <summary>The item sells less than the thin-sales threshold per day.</summary>
    ThinSales,

    /// <summary>The price data is older than the stale threshold.</summary>
    Stale,

    /// <summary>Too few days of history for the below-typical rule.</summary>
    NotEnoughHistory,

    /// <summary>The current price came from an in-game capture only.</summary>
    InGamePriceOnly,
}

/// <summary>A caveat with its payload; only the members that belong to <paramref name="Kind"/> are set.</summary>
/// <param name="Kind">Which caveat.</param>
/// <param name="SalesPerDay">ThinSales: the observed sales per day.</param>
/// <param name="Age">Stale: the age of the data.</param>
/// <param name="DaysFound">NotEnoughHistory: days that had a value.</param>
/// <param name="DaysRequired">NotEnoughHistory: days needed.</param>
/// <param name="WorldName">InGamePriceOnly: the world the price was seen on.</param>
public sealed record FlagNote(
    FlagNoteKind Kind,
    double? SalesPerDay = null,
    TimeSpan? Age = null,
    int? DaysFound = null,
    int? DaysRequired = null,
    string? WorldName = null);

/// <summary>The verdict for one key. No reasons means "not on sale".</summary>
/// <param name="Key">The series judged.</param>
/// <param name="Reasons">Why it is on sale; empty means not on sale.</param>
/// <param name="CurrentLowest">The price judged.</param>
/// <param name="TargetPrice">The user's target, if any.</param>
/// <param name="TypicalPrice">The median of day values, if the rule could run.</param>
/// <param name="PercentBelowTypical">Fraction below typical, if computed.</param>
/// <param name="TypicalDaysUsed">How many days fed the median.</param>
/// <param name="DataTime">When the judged price was observed.</param>
/// <param name="DataAge">How old the judged price was.</param>
/// <param name="Notes">Caveats, including why a rule could not run.</param>
public sealed record SaleFlag(
    PriceKey Key,
    IReadOnlyList<FlagReason> Reasons,
    long? CurrentLowest,
    long? TargetPrice,
    long? TypicalPrice,
    double? PercentBelowTypical,
    int TypicalDaysUsed,
    DateTimeOffset? DataTime,
    TimeSpan? DataAge,
    IReadOnlyList<FlagNote> Notes);
