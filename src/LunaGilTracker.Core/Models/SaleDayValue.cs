namespace LunaGilTracker.Core.Models;

/// <summary>Which stored candidate a <see cref="SaleDayValue"/> was built from.</summary>
public enum SaleDaySource
{
    /// <summary>Full-resolution sale lines (in-game captures or fetched own-world sales), outliers removed.</summary>
    FullResolution,

    /// <summary>A fetched <see cref="RollupKind.MarketSales"/> day line.</summary>
    MarketSummary,

    /// <summary>A compacted <see cref="RollupKind.Sales"/> rollup.</summary>
    Rollup,
}

/// <summary>One sale value for one quality on one UTC day, from exactly one source (never a sum of sources).</summary>
/// <param name="Day">The UTC day.</param>
/// <param name="Quality">NQ or HQ.</param>
/// <param name="Low">Lowest sale unit price.</param>
/// <param name="Median">Median sale unit price.</param>
/// <param name="High">Highest sale unit price.</param>
/// <param name="Sales">How many sales the figures cover.</param>
/// <param name="Units">How many units those sales cover.</param>
/// <param name="Source">Which candidate won the day.</param>
/// <param name="IsPartialDay">True when the day was still running when the figures were taken or read.</param>
/// <param name="LastSalePrice">The unit price of the newest sale, when known.</param>
/// <param name="LastSaleAt">When the newest sale happened (UTC), when known.</param>
/// <param name="OutliersExcluded">Sales left out as outliers (full-resolution source: the read-time rule; summary: the stored count).</param>
public sealed record SaleDayValue(
    DateOnly Day,
    Quality Quality,
    long Low,
    long Median,
    long High,
    int Sales,
    int Units,
    SaleDaySource Source,
    bool IsPartialDay,
    long? LastSalePrice,
    DateTimeOffset? LastSaleAt,
    int OutliersExcluded = 0);
