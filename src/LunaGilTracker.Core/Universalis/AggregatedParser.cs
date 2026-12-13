using System.Text.Json;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Universalis;

/// <summary>What one aggregated response yielded.</summary>
/// <param name="Snapshots">One snapshot per item and quality that carried any figure.</param>
/// <param name="FailedItemIds">Requested items Universalis gave no entry for, or an entry with no figure at all, in first-seen order.</param>
public sealed record ParsedAggregated(IReadOnlyList<PriceSnapshot> Snapshots, IReadOnlyList<uint> FailedItemIds);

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
    /// (the world could not be resolved) it is null. A data-center or region scope has no single world, so it takes the
    /// oldest upload time listed. With no usable upload time DataTime is null, and the rules fall back to CapturedAt.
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
            if (hasResults)
            {
                foreach (var item in results.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object || !TryGetUInt(item, "itemId", out var id) || !requested.Contains(id))
                    {
                        continue;
                    }

                    var dataTime = ReadDataTime(item, scope.Kind, worldId);
                    var before = snapshots.Count;
                    AddQuality(snapshots, item, "nq", Quality.Nq, scope, id, capturedAt, dataTime);
                    AddQuality(snapshots, item, "hq", Quality.Hq, scope, id, capturedAt, dataTime);

                    // Review3 R2: an entry with no figure at all is no market data, reported as a failed id like an
                    // item Universalis gave no entry for, never silently dropped.
                    if (snapshots.Count > before)
                    {
                        seen.Add(id);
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

            return new ParsedAggregated(snapshots, failed);
        }
    }

    private static void AddQuality(
        List<PriceSnapshot> into,
        JsonElement item,
        string property,
        Quality quality,
        MarketScope scope,
        uint id,
        DateTimeOffset capturedAt,
        DateTimeOffset? dataTime)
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
            null));
    }

    private static DateTimeOffset? ReadDataTime(JsonElement item, ScopeKind kind, uint? worldId)
    {
        if (kind == ScopeKind.World && worldId is null)
        {
            return null;
        }

        if (!item.TryGetProperty("worldUploadTimes", out var times) || times.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        DateTimeOffset? oldest = null;
        foreach (var t in times.EnumerateArray())
        {
            if (t.ValueKind != JsonValueKind.Object || !TryGetUInt(t, "worldId", out var wid)
                || !t.TryGetProperty("timestamp", out var ts) || ts.ValueKind != JsonValueKind.Number || !ts.TryGetInt64(out var ms)
                || !TryFromUnixMilliseconds(ms, out var at))
            {
                continue;
            }

            if (kind == ScopeKind.World && wid == worldId)
            {
                return at;
            }

            if (oldest is null || at < oldest)
            {
                oldest = at;
            }
        }

        return oldest;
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

    private static long? Gil(JsonElement q, string group, string figure, string field) =>
        Num(q, group, figure, field) is { } d ? (long)Math.Round(d, MidpointRounding.AwayFromZero) : null;
}
