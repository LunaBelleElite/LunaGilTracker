using System.Text.Json;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Universalis;

/// <summary>
/// Parses a Universalis <c>/api/v2/history</c> body into a <see cref="HistoryFetch"/>. The shape was seen in two
/// user-approved live requests (design-v0.3 D4). Buyer names are never read: the <c>buyerName</c> property is not
/// looked at, so it cannot reach any model. A missing key is null (or a skipped entry), never 0. An entry with no world of its own
/// takes the response's root <c>worldID</c> and <c>worldName</c> (a single-world response may carry them only there); an entry with
/// only half of its own pair, or with none and no root world, is skipped. Whether the
/// response was cut off by the entry cap is decided by the client, not here.
/// </summary>
public static class HistoryParser
{
    /// <summary>Parses a body.</summary>
    /// <param name="body">The response text.</param>
    /// <param name="scopeName">The scope name the request used; when blank the body's <c>dcName</c>, <c>regionName</c> or <c>worldName</c> is used.</param>
    /// <param name="requested">The entry cap the request used.</param>
    /// <param name="expectedItemId">The item id that was asked for; used when the body carries no <c>itemID</c>.</param>
    /// <returns>The parsed response; <see cref="HistoryFetch.Truncated"/> is always false.</returns>
    /// <exception cref="FormatException">Blank, not JSON, root not an object, <c>entries</c> missing or not an array, or no item id anywhere.</exception>
    public static HistoryFetch Parse(string body, string scopeName, int requested, uint? expectedItemId = null) =>
        ParseCounted(body, scopeName, requested, expectedItemId).Fetch;

    /// <summary>Parses a body and also reports how many entries the body held (unreadable ones included).</summary>
    internal static (HistoryFetch Fetch, int RawEntryCount) ParseCounted(string body, string scopeName, int requested, uint? expectedItemId) =>
        ParseCounted(body, scopeName, requested, expectedItemId, out _);

    /// <summary>As above, and also reports how many entries were readable but skipped for a negative price.</summary>
    internal static (HistoryFetch Fetch, int RawEntryCount) ParseCounted(
        string body, string scopeName, int requested, uint? expectedItemId, out int negativeCount)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new FormatException("Empty history body.");
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new FormatException("History body is not JSON.", ex);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("History root is not an object.");
            }

            if (!root.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException("History body has no entries array.");
            }

            uint itemId;
            if (root.TryGetProperty("itemID", out var idEl) && idEl.ValueKind == JsonValueKind.Number && idEl.TryGetUInt32(out var parsedId))
            {
                itemId = parsedId;
            }
            else if (expectedItemId is { } expected)
            {
                itemId = expected;
            }
            else
            {
                throw new FormatException("History body has no item id.");
            }

            var scope = string.IsNullOrWhiteSpace(scopeName)
                ? Text(root, "dcName") ?? Text(root, "regionName") ?? Text(root, "worldName") ?? string.Empty
                : scopeName;

            // Sweep F1 (2026-12-12): a single-world response may carry its world only at the root; an entry with no world of its
            // own takes that one. Both halves (id and name) must be there to count as a world.
            (uint Id, string Name)? rootWorld = TryReadWorld(root, out var rootId, out var rootName) ? (rootId, rootName) : null;

            var sales = new List<HistorySale>();
            var raw = 0;
            negativeCount = 0;
            foreach (var e in entries.EnumerateArray())
            {
                raw++;
                if (!TryReadEntry(e, rootWorld, out var sale))
                {
                    continue;
                }

                if (sale.UnitPrice < 0)
                {
                    negativeCount++;
                }
                else
                {
                    sales.Add(sale);
                }
            }

            DateTimeOffset? lastUpload = null;
            if (root.TryGetProperty("lastUploadTime", out var up) && up.ValueKind == JsonValueKind.Number
                && up.TryGetInt64(out var ms) && ms > 0)
            {
                try
                {
                    lastUpload = DateTimeOffset.FromUnixTimeMilliseconds(ms);
                }
                catch (ArgumentOutOfRangeException)
                {
                    lastUpload = null;
                }
            }

            double? velocity = root.TryGetProperty("regularSaleVelocity", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d)
                ? d
                : null;

            return (new HistoryFetch(itemId, scope, sales, lastUpload, velocity, requested, false), raw);
        }
    }

    private static string? Text(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString())
            ? e.GetString()
            : null;

    /// <summary>Reads a world id and name pair; false unless both are there and usable.</summary>
    private static bool TryReadWorld(JsonElement obj, out uint worldId, out string worldName)
    {
        worldId = 0;
        worldName = string.Empty;
        if (!obj.TryGetProperty("worldID", out var wid) || wid.ValueKind != JsonValueKind.Number || !wid.TryGetUInt32(out worldId)
            || Text(obj, "worldName") is not { } name)
        {
            return false;
        }

        worldName = name;
        return true;
    }

    // An entry's own world wins. An entry with neither half of its own takes the root world; an entry with only one half
    // of its own is skipped rather than mixed with the root's other half.
    private static bool TryReadEntry(JsonElement e, (uint Id, string Name)? rootWorld, out HistorySale sale)
    {
        sale = null!;
        if (e.ValueKind != JsonValueKind.Object
            || !e.TryGetProperty("pricePerUnit", out var price) || price.ValueKind != JsonValueKind.Number || !price.TryGetInt64(out var unitPrice)
            || !e.TryGetProperty("quantity", out var qty) || qty.ValueKind != JsonValueKind.Number || !qty.TryGetInt32(out var quantity)
            || !e.TryGetProperty("timestamp", out var ts) || ts.ValueKind != JsonValueKind.Number || !ts.TryGetInt64(out var seconds))
        {
            return false;
        }

        uint worldId;
        string worldName;
        if (TryReadWorld(e, out var ownId, out var ownName))
        {
            (worldId, worldName) = (ownId, ownName);
        }
        else if (!e.TryGetProperty("worldID", out _) && !e.TryGetProperty("worldName", out _) && rootWorld is { } fallback)
        {
            (worldId, worldName) = fallback;
        }
        else
        {
            return false;
        }

        DateTimeOffset soldAt;
        try
        {
            soldAt = DateTimeOffset.FromUnixTimeSeconds(seconds);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }

        var hq = e.TryGetProperty("hq", out var h) && h.ValueKind == JsonValueKind.True;
        var mannequin = e.TryGetProperty("onMannequin", out var m) && m.ValueKind == JsonValueKind.True;
        sale = new HistorySale(hq ? Quality.Hq : Quality.Nq, unitPrice, quantity, mannequin, soldAt, worldId, worldName);
        return true;
    }
}
