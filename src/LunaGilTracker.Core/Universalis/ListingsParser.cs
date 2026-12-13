using System.Text.Json;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Universalis;

/// <summary>
/// Parses a Universalis listings body into one <c>UniversalisListings</c> snapshot per item, world and quality:
/// the lowest unit price among that world's listings of that quality. Mannequin listings are excluded; a world
/// or quality with no listing is absent, never 0. Accepts the multi-item shape (<c>items.&lt;id&gt;.listings</c>,
/// <c>unresolvedItems</c>) and the single-item shape (<c>itemID</c> with <c>listings</c> at the root). The shape
/// comes from sibling documentation and is UNVERIFIED against the live API.
/// </summary>
public static class ListingsParser
{
    private const SnapshotSource ListingsSource = SnapshotSource.UniversalisListings;

    /// <summary>Parses a body.</summary>
    /// <param name="body">The response text.</param>
    /// <param name="dataCenter">The data center that was asked (informational; each snapshot is scoped to its own world).</param>
    /// <param name="requestedIds">The ids that were requested; results for other ids are ignored.</param>
    /// <param name="capturedAt">When the response was received.</param>
    /// <returns>Snapshots ordered by requested item, then world name (ordinal), then NQ before HQ; plus the requested ids with no entry.</returns>
    /// <exception cref="FormatException">Blank, not JSON, root not an object, or neither an <c>items</c> object nor a <c>listings</c> array.</exception>
    public static ParsedAggregated Parse(
        string body,
        MarketScope dataCenter,
        IReadOnlyCollection<uint> requestedIds,
        DateTimeOffset capturedAt)
    {
        _ = dataCenter;
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new FormatException("Empty listings body.");
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new FormatException("Listings body is not JSON.", ex);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("Listings root is not an object.");
            }

            var byItem = new Dictionary<uint, JsonElement>();
            if (root.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in items.EnumerateObject())
                {
                    if (p.Value.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    if (ReadId(p.Value, "itemID") is { } id || uint.TryParse(p.Name, out id))
                    {
                        byItem[id] = p.Value;
                    }
                }
            }
            else if (root.TryGetProperty("listings", out var single) && single.ValueKind == JsonValueKind.Array)
            {
                if (ReadId(root, "itemID") is { } id)
                {
                    byItem[id] = root;
                }
            }
            else
            {
                throw new FormatException("Listings body has neither items nor listings.");
            }

            var snapshots = new List<PriceSnapshot>();
            var failed = new List<uint>();
            var seen = new HashSet<uint>();
            foreach (var id in requestedIds)
            {
                if (!seen.Add(id))
                {
                    continue;
                }

                if (!byItem.TryGetValue(id, out var item))
                {
                    failed.Add(id);
                    continue;
                }

                AddItem(snapshots, item, id, capturedAt);
            }

            return new ParsedAggregated(snapshots, failed);
        }
    }

    private static void AddItem(List<PriceSnapshot> into, JsonElement item, uint id, DateTimeOffset capturedAt)
    {
        if (!item.TryGetProperty("listings", out var listings) || listings.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var best = new Dictionary<(string World, Quality Quality), (long Price, DateTimeOffset? Reviewed, int Count)>();
        foreach (var l in listings.EnumerateArray())
        {
            if (l.ValueKind != JsonValueKind.Object
                || (l.TryGetProperty("onMannequin", out var man) && man.ValueKind == JsonValueKind.True)
                || !l.TryGetProperty("pricePerUnit", out var pe) || pe.ValueKind != JsonValueKind.Number || !pe.TryGetInt64(out var price) || price < 0
                || !l.TryGetProperty("worldName", out var wn) || wn.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(wn.GetString()))
            {
                continue;
            }

            var quality = l.TryGetProperty("hq", out var hq) && hq.ValueKind == JsonValueKind.True ? Quality.Hq : Quality.Nq;
            DateTimeOffset? reviewed = null;
            if (l.TryGetProperty("lastReviewTime", out var rv) && rv.ValueKind == JsonValueKind.Number && rv.TryGetInt64(out var secs) && secs > 0)
            {
                try
                {
                    reviewed = DateTimeOffset.FromUnixTimeSeconds(secs);
                }
                catch (ArgumentOutOfRangeException)
                {
                    reviewed = null;
                }
            }

            var key = (wn.GetString()!, quality);
            if (best.TryGetValue(key, out var cur))
            {
                best[key] = price < cur.Price ? (price, reviewed, cur.Count + 1) : (cur.Price, cur.Reviewed, cur.Count + 1);
            }
            else
            {
                best[key] = (price, reviewed, 1);
            }
        }

        foreach (var kv in best.OrderBy(k => k.Key.World, StringComparer.Ordinal).ThenBy(k => k.Key.Quality))
        {
            into.Add(new PriceSnapshot(
                new PriceKey(new MarketScope(ScopeKind.World, kv.Key.World), id, kv.Key.Quality),
                ListingsSource,
                capturedAt,
                kv.Value.Reviewed,
                kv.Value.Price,
                null,
                null,
                null,
                null,
                kv.Value.Count));
        }
    }

    private static uint? ReadId(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetUInt32(out var v) ? v : null;
}
