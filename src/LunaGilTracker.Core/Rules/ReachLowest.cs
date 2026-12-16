using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Rules;

/// <summary>The cheapest price in a reach and the world holding it.</summary>
/// <param name="Price">The lowest unit price. A missing figure is no <see cref="ReachFigure"/> at all (null), never a price of 0.</param>
/// <param name="WorldId">The id of the world holding it; null when the service did not say.</param>
public readonly record struct ReachFigure(long Price, uint? WorldId);

/// <summary>A <see cref="ReachFigure"/> with the data time of the world holding it.</summary>
/// <param name="Price">The lowest unit price.</param>
/// <param name="WorldId">The id of the world holding it; null when unknown.</param>
/// <param name="DataTime">When that world last uploaded; null when unknown (readers fall back to the snapshot's own time).</param>
public readonly record struct TimedReachFigure(long Price, uint? WorldId, DateTimeOffset? DataTime);

/// <summary>One reach world's own listings figure for the quality being worked out.</summary>
/// <param name="WorldId">The world's id.</param>
/// <param name="Listings">That world's newest <see cref="SnapshotSource.UniversalisListings"/> snapshot, or null when none is stored.</param>
public sealed record ReachListing(uint WorldId, PriceSnapshot? Listings);

/// <summary>
/// The lowest price across the travel reach the user chose (since 1.11.0.0). Pure: it reads the snapshots it is given and
/// nothing else. The aggregated request already answers for the whole home region (its region figure, with the world holding
/// it), so for "My region" that figure is the floor; for "All data centers" the listings of the worlds in the other regions
/// extend it. A listings figure never overrides a cheaper candidate and a tie keeps the aggregated one.
/// </summary>
public static class ReachLowest
{
    /// <summary>
    /// Works out the reach lowest of one item and quality at check time.
    /// </summary>
    /// <param name="aggregated">
    /// The newest aggregated snapshot of the quality (its region figure, and its data-center figure when there is no region
    /// one, are candidates), or null when there is none.
    /// </param>
    /// <param name="listings">
    /// Each reach world's newest listings snapshot, in the order a tie keeps. A snapshot of another quality, with no price, or
    /// that is null is "no data" and ignored.
    /// </param>
    /// <param name="aggregatedInReach">
    /// False when the aggregated snapshot is of a world outside the reach (an older entry on another world): its figures say
    /// nothing about the reach and are not candidates.
    /// </param>
    /// <param name="quality">
    /// The quality asked for, needed only when <paramref name="aggregated"/> is null (review fix 2026-12-15: without it a null
    /// aggregated snapshot took NQ and HQ listings alike, so with neither the answer is null). Ignored when there is an aggregated snapshot,
    /// whose own quality decides.
    /// </param>
    /// <returns>The cheapest price and its holder, or null when nothing has a price.</returns>
    /// <param name="ownWorldId">
    /// The id of the world the aggregated snapshot belongs to, or null when unknown. Since 2026-12-15 (OI-201) that world's own price
    /// (<see cref="PriceSnapshot.MinListing"/>) is a candidate held by this world, so the figure is never dearer than the world itself.
    /// </param>
    public static ReachFigure? Compute(PriceSnapshot? aggregated, IEnumerable<ReachListing> listings, bool aggregatedInReach = true, Quality? quality = null, uint? ownWorldId = null) =>
        ComputeTimed(aggregated, listings, aggregatedInReach, quality, ownWorldId) is { } f ? new ReachFigure(f.Price, f.WorldId) : null;

    /// <summary>
    /// <see cref="Compute"/> with the data time of the world holding the answer (review fix 2026-12-15): an aggregated candidate carries its
    /// holder's upload time (<see cref="PriceSnapshot.MinListingRegionDataTime"/> or <see cref="PriceSnapshot.MinListingDataCenterDataTime"/>), a
    /// listings candidate the listings snapshot's own data time, else when it was captured. A time the reply did not give stays null.
    /// </summary>
    /// <param name="aggregated">See <see cref="Compute"/>.</param>
    /// <param name="listings">See <see cref="Compute"/>.</param>
    /// <param name="aggregatedInReach">See <see cref="Compute"/>.</param>
    /// <param name="quality">See <see cref="Compute"/>.</param>
    /// <param name="ownWorldId">See <see cref="Compute"/>. The own price carries the snapshot's own data time.</param>
    /// <returns>The figure with its holder and time, or null when nothing has a price.</returns>
    public static TimedReachFigure? ComputeTimed(PriceSnapshot? aggregated, IEnumerable<ReachListing> listings, bool aggregatedInReach = true, Quality? quality = null, uint? ownWorldId = null)
    {
        TimedReachFigure? best = null;

        void Consider(long? price, uint? world, DateTimeOffset? at)
        {
            if (price is { } p && (best is null || p < best.Value.Price))
            {
                best = new TimedReachFigure(p, world, at);
            }
        }

        // Aggregated candidates first, so a tie keeps them.
        if (aggregated is not null && aggregatedInReach)
        {
            Consider(aggregated.MinListingRegion, aggregated.MinListingRegionWorldId, aggregated.MinListingRegionDataTime);
            Consider(aggregated.MinListingDataCenter, aggregated.MinListingDataCenterWorldId, aggregated.MinListingDataCenterDataTime);
            // OI-201 (2026-12-15): the world's own price is in the reach too, so the figure is never dearer than the world itself.
            Consider(aggregated.MinListing, ownWorldId, aggregated.DataTime);
        }

        var wanted = aggregated is not null ? aggregated.Key.Quality : quality;
        if (wanted is null)
        {
            return best;
        }

        foreach (var listing in listings)
        {
            if (listing.Listings is { } snap
                && snap.Source == SnapshotSource.UniversalisListings
                && snap.Key.Quality == wanted)
            {
                Consider(snap.MinListing, listing.WorldId, snap.DataTime ?? snap.CapturedAt);
            }
        }

        return best;
    }

    /// <summary>
    /// When the world holding the figure <see cref="Stored"/> returns last uploaded: the reach figure's time, or, where the reach figure is
    /// absent, the region figure's. Null when the snapshot does not know it, when the figure is the scope's own price, or for a scope other
    /// than a world; the caller then uses the snapshot's own <see cref="PriceSnapshot.DataTime"/>, then <see cref="PriceSnapshot.CapturedAt"/>.
    /// </summary>
    /// <param name="snapshot">A stored snapshot.</param>
    /// <param name="scope">The scope of the series it belongs to.</param>
    /// <returns>The holder's data time, or null.</returns>
    public static DateTimeOffset? StoredDataTime(PriceSnapshot snapshot, MarketScope scope)
    {
        if (scope.Kind != ScopeKind.World)
        {
            return null;
        }

        if (snapshot.MinListingReach is not null)
        {
            return snapshot.MinListingReachDataTime;
        }

        return snapshot.MinListingRegion is not null ? snapshot.MinListingRegionDataTime : null;
    }

    /// <summary>
    /// The figure a stored snapshot is judged and shown by. A world scope reads the reach lowest, falling back to the region
    /// figure for a snapshot that has none, then to its own price; any other scope reads its own price (it is already that
    /// scope's own figure) and names no holder.
    /// </summary>
    /// <param name="snapshot">A stored snapshot.</param>
    /// <param name="scope">The scope of the series it belongs to.</param>
    /// <returns>The figure, or null when the snapshot has none.</returns>
    public static ReachFigure? Stored(PriceSnapshot snapshot, MarketScope scope)
    {
        if (scope.Kind == ScopeKind.World)
        {
            if (snapshot.MinListingReach is { } reach)
            {
                return new ReachFigure(reach, snapshot.MinListingReachWorldId);
            }

            if (snapshot.MinListingRegion is { } region)
            {
                return new ReachFigure(region, snapshot.MinListingRegionWorldId);
            }
        }

        return snapshot.MinListing is { } own ? new ReachFigure(own, null) : null;
    }

    /// <summary>The price of a snapshot for a day series: <see cref="Stored"/> by the snapshot's own scope.</summary>
    /// <param name="snapshot">A stored snapshot.</param>
    /// <returns>The price, or null.</returns>
    internal static long? DayPrice(PriceSnapshot snapshot) => Stored(snapshot, snapshot.Key.Scope)?.Price;
}
