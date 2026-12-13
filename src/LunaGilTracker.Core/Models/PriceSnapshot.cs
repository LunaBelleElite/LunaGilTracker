namespace LunaGilTracker.Core.Models;

/// <summary>Where a snapshot came from.</summary>
public enum SnapshotSource : byte
{
    /// <summary>A Universalis aggregated fetch.</summary>
    UniversalisAggregated = 1,

    /// <summary>Market-board offerings seen in game.</summary>
    InGameOfferings = 2,

    /// <summary>
    /// The lowest listing per world and quality from a Universalis listings request. Does not count for the 1-hour cache,
    /// which reads only <see cref="UniversalisAggregated"/>. Needs history file format 2. Appended; never renumber.
    /// </summary>
    UniversalisListings = 3,
}

/// <summary>One observation of one item, one quality, in one scope, at one moment.</summary>
/// <param name="Key">The series this belongs to.</param>
/// <param name="Source">Universalis fetch or in-game capture.</param>
/// <param name="CapturedAt">When this plugin fetched or saw it (UTC).</param>
/// <param name="DataTime">Universalis: home world upload time; in game: equal to CapturedAt.</param>
/// <param name="MinListing">Lowest unit price at the key's scope; null means no data, never 0.</param>
/// <param name="MinListingDataCenter">Universalis only: lowest unit price in the data center.</param>
/// <param name="MinListingRegion">Universalis only: lowest unit price in the region.</param>
/// <param name="AverageSale">Universalis only: average sale price.</param>
/// <param name="SalesPerDay">Universalis only: daily sale velocity.</param>
/// <param name="ListingCount">In game only: number of listings seen.</param>
public sealed record PriceSnapshot(
    PriceKey Key,
    SnapshotSource Source,
    DateTimeOffset CapturedAt,
    DateTimeOffset? DataTime,
    long? MinListing,
    long? MinListingDataCenter,
    long? MinListingRegion,
    double? AverageSale,
    double? SalesPerDay,
    int? ListingCount);
