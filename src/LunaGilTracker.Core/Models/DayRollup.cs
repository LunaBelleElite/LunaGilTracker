namespace LunaGilTracker.Core.Models;

/// <summary>What a daily rollup summarizes.</summary>
public enum RollupKind : byte
{
    /// <summary>Price snapshots; the figures are listing prices.</summary>
    Snapshots = 0,

    /// <summary>Sale records; the figures are sale unit prices.</summary>
    Sales = 1,

    /// <summary>
    /// A per-world daily summary of sales fetched from Universalis; the figures are sale unit prices. Written only by
    /// the past-sales backfill, never created or merged by compaction. Needs history file format 2.
    /// </summary>
    MarketSales = 2,
}

/// <summary>Older lines for one quality on one UTC day, collapsed into one line.</summary>
/// <param name="Kind">Snapshots, sales or fetched market sales.</param>
/// <param name="Quality">NQ or HQ.</param>
/// <param name="Day">The UTC day.</param>
/// <param name="Count">How many lines were collapsed (for market sales: sales kept).</param>
/// <param name="Units">Sales only: total units sold.</param>
/// <param name="Min">Lowest price.</param>
/// <param name="Median">Median price (even count: mean of the middle two, truncated).</param>
/// <param name="Max">Highest price.</param>
/// <param name="LatestSalesPerDay">Snapshots only: the latest sales-per-day figure seen that day.</param>
/// <param name="Sources">Snapshots only: the sources seen that day.</param>
/// <remarks>
/// <para>The five optional properties are outside the positional list so every existing constructor call compiles
/// unchanged. They take part in value equality; their defaults are null, false, 0, null and null. Any value other than the
/// default (and the <see cref="RollupKind.MarketSales"/> kind) needs history file format 2; an older build that meets a
/// format-2 file leaves it read-only.</para>
/// <para>For <see cref="RollupKind.MarketSales"/>: Count is the sales kept, Units the units kept, Min, Median and Max
/// are unit prices, LatestSalesPerDay is null and Sources is empty.</para>
/// </remarks>
public sealed record DayRollup(
    RollupKind Kind,
    Quality Quality,
    DateOnly Day,
    int Count,
    int? Units,
    long Min,
    long Median,
    long Max,
    double? LatestSalesPerDay,
    IReadOnlyList<SnapshotSource> Sources)
{
    /// <summary>Market sales only: when this summary was fetched (UTC). Null when not recorded.</summary>
    public DateTimeOffset? FetchedAt { get; init; }

    /// <summary>Market sales only: true when the day was not over when it was fetched, so the figures may grow.</summary>
    public bool IsPartialDay { get; init; }

    /// <summary>Market sales only: how many outlier sales were left out of the figures. Zero when none.</summary>
    public int OutliersExcluded { get; init; }

    /// <summary>Market sales only: the unit price of the newest kept sale that day. Null when not recorded.</summary>
    public long? LastSalePrice { get; init; }

    /// <summary>Market sales only: when the newest kept sale that day happened (UTC). Null when not recorded.</summary>
    public DateTimeOffset? LastSaleAt { get; init; }

    /// <summary>
    /// Value equality over every property, comparing <see cref="Sources"/> element by element. The generated record
    /// equality compared the list by reference, so a rollup read back from a file never equalled the one that was written,
    /// which would defeat "remove the stored line equal to this one" when a summary is replaced.
    /// </summary>
    /// <param name="other">The other rollup.</param>
    /// <returns>True when every property is equal and the sources hold the same values in the same order.</returns>
    public bool Equals(DayRollup? other) =>
        other is not null
        && Kind == other.Kind
        && Quality == other.Quality
        && Day == other.Day
        && Count == other.Count
        && Units == other.Units
        && Min == other.Min
        && Median == other.Median
        && Max == other.Max
        && LatestSalesPerDay == other.LatestSalesPerDay
        && Sources.SequenceEqual(other.Sources)
        && FetchedAt == other.FetchedAt
        && IsPartialDay == other.IsPartialDay
        && OutliersExcluded == other.OutliersExcluded
        && LastSalePrice == other.LastSalePrice
        && LastSaleAt == other.LastSaleAt;

    /// <summary>A hash consistent with <see cref="Equals(DayRollup?)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var h = new HashCode();
        h.Add(Kind);
        h.Add(Quality);
        h.Add(Day);
        h.Add(Count);
        h.Add(Units);
        h.Add(Min);
        h.Add(Median);
        h.Add(Max);
        h.Add(LatestSalesPerDay);
        foreach (var s in Sources)
        {
            h.Add(s);
        }

        h.Add(FetchedAt);
        h.Add(IsPartialDay);
        h.Add(OutliersExcluded);
        h.Add(LastSalePrice);
        h.Add(LastSaleAt);
        return h.ToHashCode();
    }
}
