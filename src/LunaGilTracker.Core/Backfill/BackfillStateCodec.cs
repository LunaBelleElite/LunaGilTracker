using System.Globalization;
using System.Text.Json;
using LunaGilTracker.Core.Abstractions;

namespace LunaGilTracker.Core.Backfill;

/// <summary>What was fetched for one (data center, item) pair.</summary>
/// <param name="DataCenter">The data-center name.</param>
/// <param name="ItemId">The item.</param>
/// <param name="LastFetchedAt">When the last complete fetch finished (UTC).</param>
/// <param name="CoveredFrom">The first UTC day that fetch covered.</param>
public sealed record BackfillPairRecord(string DataCenter, uint ItemId, DateTimeOffset LastFetchedAt, DateOnly CoveredFrom);

/// <summary>How far back downloaded past sales reach for one world and item.</summary>
/// <param name="World">The world name.</param>
/// <param name="ItemId">The item.</param>
/// <param name="Since">The first UTC day the last full download covered.</param>
public sealed record WorldCoverage(string World, uint ItemId, DateOnly Since);

/// <summary>
/// The whole backfill state: what was fetched when, per (data center, item), so a later fetch can be incremental.
/// It is losable: with no record the full window is fetched again, which costs bandwidth and never data.
/// </summary>
/// <param name="Pairs">One record per pair.</param>
public sealed record BackfillState(IReadOnlyList<BackfillPairRecord> Pairs)
{
    /// <summary>No record of anything.</summary>
    public static BackfillState Empty { get; } = new(Array.Empty<BackfillPairRecord>());

    /// <summary>One entry per (world, item) a full download has covered; empty in a document written before this was kept.</summary>
    public IReadOnlyList<WorldCoverage> Coverage { get; init; } = Array.Empty<WorldCoverage>();

    /// <summary>Returns a state in which the coverage is added, or replaces the same world and item's. This state is unchanged.</summary>
    /// <param name="coverage">The coverage.</param>
    /// <returns>The new state.</returns>
    public BackfillState WithCoverage(WorldCoverage coverage) =>
        this with
        {
            Coverage = Coverage.Where(c => !(c.ItemId == coverage.ItemId && SameName(c.World, coverage.World))).Append(coverage).ToArray(),
        };

    /// <summary>Finds one world and item's coverage; the world name is compared ignoring case and outer spaces.</summary>
    /// <param name="world">The world.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The first day covered, or null when there is no record.</returns>
    public DateOnly? CoveredSince(string world, uint itemId) =>
        Coverage.FirstOrDefault(c => c.ItemId == itemId && SameName(c.World, world))?.Since;

    /// <summary>Finds a pair's record; the data-center name is compared ignoring case and outer spaces.</summary>
    /// <param name="dataCenter">The data center.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The record, or null when there is none.</returns>
    public BackfillPairRecord? Find(string dataCenter, uint itemId) =>
        Pairs.FirstOrDefault(p => p.ItemId == itemId && SameName(p.DataCenter, dataCenter));

    /// <summary>Returns a state in which the record is added, or replaces the pair's earlier one. This state is unchanged.</summary>
    /// <param name="record">The record.</param>
    /// <returns>The new state.</returns>
    public BackfillState With(BackfillPairRecord record) =>
        this with { Pairs = Pairs.Where(p => !(p.ItemId == record.ItemId && SameName(p.DataCenter, record.DataCenter))).Append(record).ToArray() };

    private static bool SameName(string a, string b) =>
        string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}

/// <summary>What reading the state found.</summary>
public enum BackfillStateStatus
{
    /// <summary>No document: nothing recorded yet.</summary>
    Missing,

    /// <summary>A readable document of a format this build knows.</summary>
    Loaded,

    /// <summary>The document cannot be read; the store should set it aside as a <c>.bad</c> copy.</summary>
    Corrupt,

    /// <summary>The document is a newer format; it is left untouched and counts as no record.</summary>
    NewerFormat,
}

/// <summary>A decoded state.</summary>
/// <param name="Status">What was found.</param>
/// <param name="State">The state; empty unless <see cref="BackfillStateStatus.Loaded"/>.</param>
public sealed record BackfillStateLoad(BackfillStateStatus Status, BackfillState State);

/// <summary>
/// Reads and writes <c>history/backfill-state.json</c> (design v0.3 D4). Format 1 is
/// <c>{"format":1,"pairs":[{"dc":"Aether","itemId":7763,"lastFetchedAt":"2026-12-11T12:30:15.0000000Z","coveredFrom":"2026-09-12"}]}</c>.
/// An optional <c>coverage</c> array of <c>{"world":"Jenova","itemId":5057,"since":"2026-11-10"}</c> is written only when there is
/// something in it; a build that does not know it ignores it, so the format number is unchanged.
/// Missing, corrupt and newer-format documents all mean "no record"; only a corrupt one asks the store for a set-aside.
/// A pair that is unusable is skipped and the rest load. Nothing about buyers or any name beyond the data center is stored.
/// </summary>
public static class BackfillStateCodec
{
    /// <summary>The format this build reads and writes.</summary>
    public const int CurrentFormat = 1;

    /// <summary>Decodes the stored text; never throws.</summary>
    /// <param name="json">The stored text, or null when nothing is stored.</param>
    /// <returns>What was found.</returns>
    public static BackfillStateLoad Decode(string? json)
    {
        if (json is null)
        {
            return new BackfillStateLoad(BackfillStateStatus.Missing, BackfillState.Empty);
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("format", out var f)
                || f.ValueKind != JsonValueKind.Number
                || !f.TryGetInt64(out var format)
                || format < 1)
            {
                return Corrupt();
            }

            if (format > CurrentFormat)
            {
                return new BackfillStateLoad(BackfillStateStatus.NewerFormat, BackfillState.Empty);
            }

            var state = BackfillState.Empty;
            if (root.TryGetProperty("pairs", out var list))
            {
                if (list.ValueKind != JsonValueKind.Array)
                {
                    return Corrupt();
                }

                foreach (var item in list.EnumerateArray())
                {
                    if (ReadPair(item) is { } pair)
                    {
                        state = state.With(pair);
                    }
                }
            }

            // Losable like the rest of the file: anything unusable is skipped and never costs the pairs.
            if (root.TryGetProperty("coverage", out var covered) && covered.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in covered.EnumerateArray())
                {
                    if (ReadCoverage(item) is { } coverage)
                    {
                        state = state.WithCoverage(coverage);
                    }
                }
            }

            return new BackfillStateLoad(BackfillStateStatus.Loaded, state);
        }
        catch (JsonException)
        {
            return Corrupt();
        }
    }

    /// <summary>Encodes a state as a format-1 document.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The document text.</returns>
    public static string Encode(BackfillState state)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("format", CurrentFormat);
            w.WriteStartArray("pairs");
            foreach (var p in state.Pairs)
            {
                w.WriteStartObject();
                w.WriteString("dc", p.DataCenter);
                w.WriteNumber("itemId", p.ItemId);
                w.WriteString("lastFetchedAt", p.LastFetchedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture));
                w.WriteString("coveredFrom", p.CoveredFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                w.WriteEndObject();
            }

            w.WriteEndArray();

            if (state.Coverage.Count > 0)
            {
                w.WriteStartArray("coverage");
                foreach (var c in state.Coverage)
                {
                    w.WriteStartObject();
                    w.WriteString("world", c.World);
                    w.WriteNumber("itemId", c.ItemId);
                    w.WriteString("since", c.Since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                    w.WriteEndObject();
                }

                w.WriteEndArray();
            }

            w.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>Reads the store. A corrupt document is set aside through the store; anything unusable gives an empty state.</summary>
    /// <param name="store">The store.</param>
    /// <returns>The state, empty when there is no usable record.</returns>
    public static BackfillState Load(IBackfillStateStore store)
    {
        var load = Decode(store.Read());
        if (load.Status == BackfillStateStatus.Corrupt)
        {
            store.SetAside();
        }

        return load.State;
    }

    /// <summary>Writes the state through the store.</summary>
    /// <param name="store">The store.</param>
    /// <param name="state">The state.</param>
    /// <returns>True when the store wrote it.</returns>
    public static bool Save(IBackfillStateStore store, BackfillState state) => store.Write(Encode(state));

    private static BackfillStateLoad Corrupt() => new(BackfillStateStatus.Corrupt, BackfillState.Empty);

    private static WorldCoverage? ReadCoverage(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object
            || !e.TryGetProperty("world", out var world) || world.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(world.GetString())
            || !e.TryGetProperty("itemId", out var id) || id.ValueKind != JsonValueKind.Number || !id.TryGetUInt32(out var itemId) || itemId == 0
            || !e.TryGetProperty("since", out var since) || since.ValueKind != JsonValueKind.String
            || !DateOnly.TryParseExact(since.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return null;
        }

        return new WorldCoverage(world.GetString()!.Trim(), itemId, day);
    }

    private static BackfillPairRecord? ReadPair(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object
            || !e.TryGetProperty("dc", out var dc) || dc.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(dc.GetString())
            || !e.TryGetProperty("itemId", out var id) || id.ValueKind != JsonValueKind.Number || !id.TryGetUInt32(out var itemId) || itemId == 0
            || !e.TryGetProperty("lastFetchedAt", out var at) || at.ValueKind != JsonValueKind.String
            || !DateTimeOffset.TryParse(at.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var fetched)
            || !e.TryGetProperty("coveredFrom", out var cf) || cf.ValueKind != JsonValueKind.String
            || !DateOnly.TryParseExact(cf.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
        {
            return null;
        }

        return new BackfillPairRecord(dc.GetString()!.Trim(), itemId, fetched, from);
    }
}
