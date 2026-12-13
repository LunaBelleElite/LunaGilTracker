using System.Globalization;
using System.Text;
using System.Text.Json;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.WatchList;

/// <summary>What reading the watch-list file found.</summary>
public enum WatchListLoadStatus
{
    /// <summary>Nothing stored yet; the list starts empty and writable.</summary>
    Missing = 0,

    /// <summary>A readable file of a format this build knows.</summary>
    Loaded,

    /// <summary>The file was written by a newer format; leave it untouched and treat the list as read-only.</summary>
    NewerFormat,

    /// <summary>The file cannot be read; the store should set it aside as a .bad file before anything is written.</summary>
    Corrupt,
}

/// <summary>The result of decoding a watch-list document.</summary>
/// <param name="Status">What was found.</param>
/// <param name="Entries">The entries read; empty unless <see cref="WatchListLoadStatus.Loaded"/>.</param>
/// <param name="SkippedEntries">Entries dropped because they were unusable or duplicated an earlier one.</param>
public sealed record WatchListLoad(WatchListLoadStatus Status, IReadOnlyList<WatchEntry> Entries, int SkippedEntries);

/// <summary>
/// Reads and writes the watch-list document. Format 1 is
/// <c>{"format":1,"entries":[{"itemId":5057,"quality":"Hq","scopeKind":"World","scope":"Jenova",
/// "target":1200,"overrides":{"belowTypicalEnabled":true,"medianWindowDays":14,"minDays":5,
/// "percentBelow":0.1,"suppressOnThinSales":false},"addedAt":"2026-12-11T12:00:00.0000000+00:00",
/// "note":"text","crossWorld":"On"}]}</c>.
/// <c>crossWorld</c> is written only as <c>On</c> or <c>Off</c> (never for <c>Inherit</c>); missing or unknown text
/// reads as <c>Inherit</c>. The field is additive, so the format number stays 1.
/// Every field except <c>itemId</c> is optional and loads its default when missing:
/// quality <c>Either</c>, scope kind <c>World</c>, empty scope name (meaning "the home world", resolved
/// by the service), no target, no overrides, added-at the Unix epoch, no note. Unknown quality or kind text
/// takes the default. An entry without a positive item id is skipped, as is a repeat of an earlier
/// (item, quality, scope). A target of zero or less becomes no target, and an override that is out of
/// range becomes "use the global value". Decoding never throws.
/// </summary>
public static class WatchListCodec
{
    /// <summary>The format number this build reads and writes.</summary>
    public const int CurrentFormat = 1;

    /// <summary>Decodes the stored text.</summary>
    /// <param name="json">The stored text, or null when nothing is stored.</param>
    /// <returns>What was found; never throws.</returns>
    public static WatchListLoad Decode(string? json)
    {
        if (json is null)
        {
            return new WatchListLoad(WatchListLoadStatus.Missing, Array.Empty<WatchEntry>(), 0);
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Corrupt();
            }

            if (root.TryGetProperty("format", out var f))
            {
                if (f.ValueKind != JsonValueKind.Number || !f.TryGetInt64(out var format) || format < 1)
                {
                    return Corrupt();
                }

                if (format > CurrentFormat)
                {
                    return new WatchListLoad(WatchListLoadStatus.NewerFormat, Array.Empty<WatchEntry>(), 0);
                }
            }

            var entries = new List<WatchEntry>();
            var seen = new HashSet<(uint, WatchQuality, MarketScope)>();
            var skipped = 0;
            if (root.TryGetProperty("entries", out var list))
            {
                if (list.ValueKind != JsonValueKind.Array)
                {
                    return Corrupt();
                }

                foreach (var item in list.EnumerateArray())
                {
                    var entry = ReadEntry(item);
                    if (entry is null || !seen.Add((entry.ItemId, entry.Quality, entry.Scope)))
                    {
                        skipped++;
                        continue;
                    }

                    entries.Add(entry);
                }
            }

            return new WatchListLoad(WatchListLoadStatus.Loaded, entries, skipped);
        }
        catch (JsonException)
        {
            return Corrupt();
        }
    }

    /// <summary>Encodes entries as a format-1 document.</summary>
    /// <param name="entries">The entries, in order.</param>
    /// <returns>The document text.</returns>
    public static string Encode(IEnumerable<WatchEntry> entries)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("format", CurrentFormat);
            w.WriteStartArray("entries");
            foreach (var e in entries)
            {
                w.WriteStartObject();
                w.WriteNumber("itemId", e.ItemId);
                w.WriteString("quality", e.Quality.ToString());
                w.WriteString("scopeKind", e.Scope.Kind.ToString());
                w.WriteString("scope", e.Scope.Name ?? string.Empty);
                if (e.TargetPrice is long t)
                {
                    w.WriteNumber("target", t);
                }

                if (e.Overrides is { } o)
                {
                    w.WriteStartObject("overrides");
                    if (o.BelowTypicalEnabled is bool b) { w.WriteBoolean("belowTypicalEnabled", b); }
                    if (o.MedianWindowDays is int m) { w.WriteNumber("medianWindowDays", m); }
                    if (o.MinDays is int n) { w.WriteNumber("minDays", n); }
                    if (o.PercentBelow is double p) { w.WriteNumber("percentBelow", p); }
                    if (o.SuppressOnThinSales is bool s) { w.WriteBoolean("suppressOnThinSales", s); }
                    w.WriteEndObject();
                }

                if (e.CrossWorld is CrossWorldMode.On or CrossWorldMode.Off)
                {
                    w.WriteString("crossWorld", e.CrossWorld.ToString());
                }

                w.WriteString("addedAt", e.AddedAt.ToString("O", CultureInfo.InvariantCulture));
                if (e.Note is { } note)
                {
                    w.WriteString("note", note);
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static WatchListLoad Corrupt() =>
        new(WatchListLoadStatus.Corrupt, Array.Empty<WatchEntry>(), 0);

    private static WatchEntry? ReadEntry(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object
            || !e.TryGetProperty("itemId", out var id)
            || id.ValueKind != JsonValueKind.Number
            || !id.TryGetUInt32(out var itemId)
            || itemId == 0)
        {
            return null;
        }

        var quality = ReadEnum(e, "quality", WatchQuality.Either);
        var kind = ReadEnum(e, "scopeKind", ScopeKind.World);
        var name = ReadString(e, "scope") ?? string.Empty;

        long? target = null;
        if (e.TryGetProperty("target", out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetInt64(out var tv) && tv > 0)
        {
            target = tv;
        }

        var addedAt = DateTimeOffset.UnixEpoch;
        var added = ReadString(e, "addedAt");
        if (added is not null
            && DateTimeOffset.TryParse(added, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
        {
            addedAt = parsed;
        }

        RuleOverrides? overrides = null;
        if (e.TryGetProperty("overrides", out var o) && o.ValueKind == JsonValueKind.Object)
        {
            overrides = new RuleOverrides(
                ReadBool(o, "belowTypicalEnabled"),
                ReadInt(o, "medianWindowDays", 1, 365),
                ReadInt(o, "minDays", 1, 365),
                ReadFraction(o, "percentBelow"),
                ReadBool(o, "suppressOnThinSales"));
        }

        return new WatchEntry(itemId, quality, new MarketScope(kind, name), target, overrides, addedAt, ReadString(e, "note"))
        {
            CrossWorld = ReadEnum(e, "crossWorld", CrossWorldMode.Inherit),
        };
    }

    private static string? ReadString(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool? ReadBool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;

    private static int? ReadInt(JsonElement e, string name, int min, int max) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && n >= min && n <= max
            ? n
            : null;

    private static double? ReadFraction(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && d > 0 && d < 1
            ? d
            : null;

    private static T ReadEnum<T>(JsonElement e, string name, T fallback) where T : struct, Enum
    {
        var text = ReadString(e, name);
        return text is not null && text.Trim().Length > 0 && Enum.TryParse<T>(text, ignoreCase: true, out var v) && Enum.IsDefined(v) && !char.IsDigit(text.Trim()[0])
            ? v
            : fallback;
    }
}
