namespace LunaGilTracker.Core.Models;

/// <summary>The newest known price for an item at a scope.</summary>
/// <param name="Key">The series.</param>
/// <param name="MinListing">The lowest unit price.</param>
/// <param name="Source">Where the price came from.</param>
/// <param name="CapturedAt">When the plugin saw it (UTC).</param>
/// <param name="DataTime">When the data itself was observed, if known.</param>
public sealed record LatestPrice(
    PriceKey Key,
    long MinListing,
    SnapshotSource Source,
    DateTimeOffset CapturedAt,
    DateTimeOffset? DataTime);

/// <summary>One UTC day's price figures for an item, for tables and IPC.</summary>
/// <param name="Day">The UTC day.</param>
/// <param name="Quality">NQ or HQ.</param>
/// <param name="Min">Lowest price that day.</param>
/// <param name="Median">Median price that day.</param>
/// <param name="Max">Highest price that day.</param>
/// <param name="SampleCount">Lines (or collapsed lines) behind the figures.</param>
/// <param name="IsRollup">True when the day comes from a stored rollup.</param>
public sealed record DayValue(
    DateOnly Day,
    Quality Quality,
    long Min,
    long Median,
    long Max,
    int SampleCount,
    bool IsRollup);
