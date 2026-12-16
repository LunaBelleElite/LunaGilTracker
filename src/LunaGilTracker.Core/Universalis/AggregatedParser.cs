using System.Text.Json;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Universalis;

/// <summary>What one aggregated response yielded.</summary>
/// <param name="Snapshots">One snapshot per item and quality that carried any figure.</param>
/// <param name="FailedItemIds">Requested items Universalis gave no entry for, or an entry with no figure at all, in first-seen order.</param>
public sealed record ParsedAggregated(IReadOnlyList<PriceSnapshot> Snapshots, IReadOnlyList<uint> FailedItemIds)
{
    /// <summary>
    /// OI-160 (2026-12-12): one price-less "empty look" per item and quality the reply left out, or gave no figure for, while
    /// the item's other quality has a snapshot. Kept apart from <see cref="Snapshots"/>: not market data in itself, only
    /// evidence that the quality was looked at and had no listing. Empty unless the aggregated parser filled it.
    /// </summary>
    public IReadOnlyList<PriceSnapshot> EmptyLooks { get; init; } = Array.Empty<PriceSnapshot>();
}

/// <summary>
/// Parses a Universalis <c>/api/v2/aggregated</c> body into <see cref="PriceSnapshot"/>s. Fresh code:
/// the response shape is taken from sibling-project documentation and has been synthesised in test
/// fixtures only, so it is UNVERIFIED against the live API until the first approved live call.
/// A missing key, empty object or wrong type is "no data" (null), never 0; a real 0 stays 0.
/// </summary>
public static class AggregatedParser
{
    /// <summary>Parses a body.</summary>
    /// <param name="body">The response text.</param>
    /// <param name="scope">The scope that was asked; decides which figure is <see cref="PriceSnapshot.MinListing"/>.</param>
    /// <param name="requestedIds">The ids that were requested; results for other ids are ignored.</param>
    /// <param name="capturedAt">When the response was received.</param>
    /// <param name="worldId">
    /// For a world scope, the id of THAT world (the response carries ids, not names); ignored for a data-center or region
    /// scope. DataTime (review3 R1, 2026-12-11), from the item's <c>worldUploadTimes</c>, skipping any time that is not a
    /// usable date: a world scope takes its own world's upload time; when its world is not in the list it takes the OLDEST
    /// upload time listed (conservative: data can only look older, never fresher); when <paramref name="worldId"/> is null
    /// (the world could not be resolved) it is null. The oldest time taken for an unlisted world is marked
    /// <see cref="PriceSnapshot.DataTimeIsStandIn"/>. A data-center or region scope takes, per quality, the upload time of
    /// the world holding that scope's lowest listing (<c>minListing.dc.worldId</c> or <c>minListing.region.worldId</c>,
    /// OI-155, 2026-12-12; before: the oldest time listed). The list holds only the queried world and the worlds with those
    /// listings, so another world's time is never used: a quality with a price but no usable world id or time has a null
    /// DataTime, and the rules fall back to CapturedAt. A quality with no listing in the scope takes the time of the world
    /// holding the other quality's listing at the same level; when that quality offers none it takes the oldest time listed,
    /// not marked as a stand-in (2026-12-12; before: null, so an older stored price was never retired), and is null only when
    /// the reply lists no usable time.
    /// </param>
    /// <returns>The parsed result.</returns>
    /// <exception cref="FormatException">Blank, not JSON, root not an object, or neither <c>results</c> nor <c>failedItems</c> is an array.</exception>
    public static ParsedAggregated Parse(
        string body,
        MarketScope scope,
        IReadOnlyCollection<uint> requestedIds,
        DateTimeOffset capturedAt,
        uint? worldId = null)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new FormatException("Empty aggregated body.");
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new FormatException("Aggregated body is not JSON.", ex);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("Aggregated root is not an object.");
            }

            var hasResults = root.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Array;
            var hasFailed = root.TryGetProperty("failedItems", out var failedItems) && failedItems.ValueKind == JsonValueKind.Array;
            if (!hasResults && !hasFailed)
            {
                throw new FormatException("Aggregated body has neither results nor failedItems.");
            }

            var requested = new HashSet<uint>(requestedIds);
            var seen = new HashSet<uint>();
            var snapshots = new List<PriceSnapshot>();
            var emptyLooks = new List<PriceSnapshot>();
            if (hasResults)
            {
                foreach (var item in results.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object || !TryGetUInt(item, "itemId", out var id) || !requested.Contains(id))
                    {
                        continue;
                    }

                    // A data-center or region scope has no world of its own: each quality reads its listing's world below.
                    var standIn = false;
                    var dataTime = scope.Kind == ScopeKind.World ? ReadDataTime(item, worldId, true, out standIn) : null;
                    var before = snapshots.Count;
                    AddQuality(snapshots, item, "nq", Quality.Nq, scope, id, capturedAt, dataTime, standIn);
                    AddQuality(snapshots, item, "hq", Quality.Hq, scope, id, capturedAt, dataTime, standIn);

                    // Review3 R2: an entry with no figure at all is no market data, reported as a failed id like an
                    // item Universalis gave no entry for, never silently dropped.
                    if (snapshots.Count > before)
                    {
                        seen.Add(id);
                    }

                    // OI-160: one quality came back and the other did not: an empty look records that the other was
                    // looked at too, so an older price of it can be retired. With neither, the item stays a failed id.
                    if (snapshots.Count == before + 1)
                    {
                        var missing = snapshots[before].Key.Quality == Quality.Nq ? Quality.Hq : Quality.Nq;
                        emptyLooks.Add(EmptyLook(item, missing, scope, id, capturedAt, dataTime, standIn));
                    }
                }
            }

            var failed = new List<uint>();
            var failedSet = new HashSet<uint>();
            if (hasFailed)
            {
                foreach (var f in failedItems.EnumerateArray())
                {
                    if (f.ValueKind == JsonValueKind.Number && f.TryGetUInt32(out var fid) && !seen.Contains(fid) && failedSet.Add(fid))
                    {
                        failed.Add(fid);
                    }
                }
            }

            foreach (var id in requestedIds)
            {
                if (!seen.Contains(id) && failedSet.Add(id))
                {
                    failed.Add(id);
                }
            }

            return new ParsedAggregated(snapshots, failed) { EmptyLooks = emptyLooks };
        }
    }

    // OI-160: a price-less snapshot for a quality the reply left out. Its data time follows the rule a price-less quality
    // already follows: a world scope takes the item's own (or stand-in) time; a data-center or region scope borrows the look
    // at the world holding the other quality's listing at the same level, else the oldest time listed.
    private static PriceSnapshot EmptyLook(
        JsonElement item,
        Quality quality,
        MarketScope scope,
        uint id,
        DateTimeOffset capturedAt,
        DateTimeOffset? dataTime,
        bool standIn)
    {
        if (scope.Kind != ScopeKind.World)
        {
            var figure = scope.Kind == ScopeKind.DataCenter ? "dc" : "region";
            dataTime = PricelessDataTime(item, quality == Quality.Nq ? "hq" : "nq", figure);
        }

        return new PriceSnapshot(
            new PriceKey(scope, id, quality),
            SnapshotSource.UniversalisAggregated,
            capturedAt,
            dataTime,
            null,
            null,
            null,
            null,
            null,
            null)
        {
            DataTimeIsStandIn = standIn,
        };
    }

    private static void AddQuality(
        List<PriceSnapshot> into,
        JsonElement item,
        string property,
        Quality quality,
        MarketScope scope,
        uint id,
        DateTimeOffset capturedAt,
        DateTimeOffset? dataTime,
        bool standIn)
    {
        if (!item.TryGetProperty(property, out var q) || q.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var worldMin = Gil(q, "minListing", "world", "price");
        var dcMin = Gil(q, "minListing", "dc", "price");
        var regionMin = Gil(q, "minListing", "region", "price");
        var scopeFigure = scope.Kind switch
        {
            ScopeKind.World => "world",
            ScopeKind.DataCenter => "dc",
            _ => "region",
        };

        var min = scope.Kind switch
        {
            ScopeKind.World => worldMin,
            ScopeKind.DataCenter => dcMin,
            _ => regionMin,
        };

        var average = Num(q, "averageSalePrice", scopeFigure, "price");
        var velocity = Num(q, "dailySaleVelocity", scopeFigure, "quantity");
        if (min is null && dcMin is null && regionMin is null && average is null && velocity is null)
        {
            return;
        }

        // OI-156: which world holds each wider lowest listing. A world id beside no usable price says nothing.
        var dcWorld = dcMin is null ? null : ListingWorld(q, "dc");
        var regionWorld = regionMin is null ? null : ListingWorld(q, "region");
        if (scope.Kind != ScopeKind.World)
        {
            // A price is as old as its own world's upload. With no listing of its own in the scope, a quality borrows a look,
            // so a sold-out quality can still be seen as such.
            dataTime = min is null
                ? PricelessDataTime(item, property == "nq" ? "hq" : "nq", scopeFigure)
                : ReadDataTime(item, scope.Kind == ScopeKind.DataCenter ? dcWorld : regionWorld, false, out _);
        }

        into.Add(new PriceSnapshot(
            new PriceKey(scope, id, quality),
            SnapshotSource.UniversalisAggregated,
            capturedAt,
            dataTime,
            min,
            dcMin,
            regionMin,
            average,
            velocity,
            null)
        {
            DataTimeIsStandIn = standIn,
            MinListingDataCenterWorldId = dcWorld,
            MinListingRegionWorldId = regionWorld,
            // 2026-12-15 review fix: when each holder last uploaded, so a figure on another world is judged by that world's age.
            MinListingDataCenterDataTime = ReadDataTime(item, dcWorld, false, out _),
            MinListingRegionDataTime = ReadDataTime(item, regionWorld, false, out _),
        });
    }

    // The world holding the lowest listing of a scope figure; null when the service does not say.
    private static uint? ListingWorld(JsonElement q, string figure) =>
        q.TryGetProperty("minListing", out var group) && group.ValueKind == JsonValueKind.Object
        && group.TryGetProperty(figure, out var f) && f.ValueKind == JsonValueKind.Object
        && TryGetUInt(f, "worldId", out var id)
            ? id
            : null;

    // The look behind a quality with no price on a data-center or region scope: the world holding the other quality's listing
    // at the same level (a world inside the scope), else the oldest time listed.
    private static DateTimeOffset? PricelessDataTime(JsonElement item, string sibling, string figure)
    {
        var holder = item.TryGetProperty(sibling, out var q) && q.ValueKind == JsonValueKind.Object
            && Gil(q, "minListing", figure, "price") is not null
                ? ListingWorld(q, figure)
                : null;
        return ReadDataTime(item, holder, false, out _) ?? OldestDataTime(item);
    }

    private static DateTimeOffset? OldestDataTime(JsonElement item) =>
        UploadTimes(item).Select(t => (DateTimeOffset?)t.At).Min();

    private static DateTimeOffset? ReadDataTime(JsonElement item, uint? worldId, bool oldestStandsIn, out bool standIn)
    {
        standIn = false;
        if (worldId is null)
        {
            return null;
        }

        foreach (var (wid, at) in UploadTimes(item))
        {
            if (wid == worldId)
            {
                return at;
            }
        }

        if (!oldestStandsIn)
        {
            return null;
        }

        var oldest = OldestDataTime(item);
        standIn = oldest is not null;
        return oldest;
    }

    // The usable entries of the item's worldUploadTimes.
    private static IEnumerable<(uint World, DateTimeOffset At)> UploadTimes(JsonElement item)
    {
        if (!item.TryGetProperty("worldUploadTimes", out var times) || times.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var t in times.EnumerateArray())
        {
            if (t.ValueKind == JsonValueKind.Object && TryGetUInt(t, "worldId", out var wid)
                && t.TryGetProperty("timestamp", out var ts) && ts.ValueKind == JsonValueKind.Number && ts.TryGetInt64(out var ms)
                && TryFromUnixMilliseconds(ms, out var at))
            {
                yield return (wid, at);
            }
        }
    }

    // Review3 R3: as the v0.3 parsers do, an out-of-range time is skipped rather than thrown out of the check.
    private static bool TryFromUnixMilliseconds(long ms, out DateTimeOffset at)
    {
        try
        {
            at = DateTimeOffset.FromUnixTimeMilliseconds(ms);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            at = default;
            return false;
        }
    }

    private static bool TryGetUInt(JsonElement obj, string name, out uint value)
    {
        value = 0;
        return obj.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetUInt32(out value);
    }

    private static double? Num(JsonElement q, string group, string figure, string field)
    {
        if (q.TryGetProperty(group, out var g) && g.ValueKind == JsonValueKind.Object
            && g.TryGetProperty(figure, out var f) && f.ValueKind == JsonValueKind.Object
            && f.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d))
        {
            return d;
        }

        return null;
    }

    // OI-46: a negative price is no data. Checked before rounding, so -0.4 does not become a real 0.
    private static long? Gil(JsonElement q, string group, string figure, string field) =>
        Num(q, group, figure, field) is { } d && d >= 0 ? (long)Math.Round(d, MidpointRounding.AwayFromZero) : null;
}
