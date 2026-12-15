using System.Globalization;
using System.Text.Json;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Storage;

namespace LunaGilTracker.Core.Ledger.Sync;

/// <summary>
/// Turns a <see cref="SyncFile"/> into the text of a <c>.lgtsync</c> file and back. The file is JSON lines.
/// </summary>
/// <remarks>
/// <para>Line 1 is the header <c>{"format":1,"kind":"lgtsync","ledgerFormat":4,"exportedAt":"2026-12-14T08:30:15Z","machine":"Desktop"}</c>.
/// Then, per character, a character line <c>{"character":{"name":"Luna Belle","homeWorld":"Jenova"}}</c>, every revision of every entry
/// as the very same line a ledger month file holds (<see cref="LedgerCodec"/>), and every gil reading as the very same line a
/// <c>gil-snapshots.jsonl</c> holds (<see cref="GilSnapshotCodec"/>). The last line is an end marker
/// <c>{"end":true,"characters":2,"revisions":4,"snapshots":2}</c>: a file without it was cut short and is Corrupt, so a half-copied file can
/// never be taken for a complete one. The marker's three counts must equal the character, revision and reading lines read; a missing line, or a marker without the counts, is Corrupt
/// (when some line was already skipped as unreadable the counts are not compared, because the importer refuses such a file as unreadable anyway). A negative <c>rev</c> is an unreadable line.</para>
/// <para>A <c>format</c> above <see cref="CurrentFormat"/>, or a <c>ledgerFormat</c> above <see cref="LedgerCodec.CurrentFormat"/> (the revision
/// lines would not be fully understood), is NewerFormat and nothing is read. A header that is unreadable, lacks a number
/// <c>format</c>, is not a sync file (<c>kind</c>) or has no readable <c>exportedAt</c> is Corrupt. After a good header, a line that is not
/// an object, is of no known shape, sits before any character line or cannot be read as a revision or reading is skipped and counted;
/// blank lines are ignored; unknown fields are ignored. Decoding never throws.</para>
/// </remarks>
public static class SyncFileCodec
{
    /// <summary>The format number written and read.</summary>
    public const int CurrentFormat = 1;

    /// <summary>The file extension, with its dot.</summary>
    public const string Extension = ".lgtsync";

    private const string Kind = "lgtsync";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Builds the file's text: the header, each character with its revisions and readings, then the end marker; every line ends in a newline.</summary>
    /// <param name="file">The content to write.</param>
    /// <returns>The file text.</returns>
    public static string Encode(SyncFile file)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(Write(w =>
        {
            w.WriteStartObject();
            w.WriteNumber("format", CurrentFormat);
            w.WriteString("kind", Kind);
            w.WriteNumber("ledgerFormat", LedgerCodec.CurrentFormat);
            w.WriteString("exportedAt", file.ExportedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", Inv));
            w.WriteString("machine", file.Machine);
            w.WriteEndObject();
        })).Append('\n');

        var revisions = 0;
        var snapshots = 0;
        foreach (var character in file.Characters)
        {
            sb.Append(Write(w =>
            {
                w.WriteStartObject();
                w.WriteStartObject("character");
                w.WriteString("name", character.Character.Name);
                w.WriteString("homeWorld", character.Character.HomeWorld);
                w.WriteEndObject();
                w.WriteEndObject();
            })).Append('\n');
            foreach (var revision in character.Revisions)
            {
                sb.Append(LedgerCodec.EncodeRevisionLine(revision)).Append('\n');
                revisions++;
            }

            foreach (var snapshot in character.Snapshots)
            {
                sb.Append(GilSnapshotCodec.EncodeLine(snapshot));
                snapshots++;
            }
        }

        var characters = file.Characters.Count;
        sb.Append(Write(w =>
        {
            w.WriteStartObject();
            w.WriteBoolean("end", true);
            w.WriteNumber("characters", characters);
            w.WriteNumber("revisions", revisions);
            w.WriteNumber("snapshots", snapshots);
            w.WriteEndObject();
        })).Append('\n');
        return sb.ToString();
    }

    /// <summary>Reads a sync file's text without throwing.</summary>
    /// <param name="text">The file text.</param>
    /// <returns>The content that could be read and the header verdict.</returns>
    public static SyncDecode Decode(string text)
    {
        var rows = text.Split('\n');
        var (outcome, format, exportedAt, machine) = ReadHeader(rows[0].TrimEnd('\r'));
        if (outcome != LedgerDecodeOutcome.Ok)
        {
            return new SyncDecode(outcome, null, 0, format);
        }

        var sections = new List<(CharacterKey Character, List<LedgerEntry> Revisions, List<GilSnapshot> Snapshots)>();
        var skipped = 0;
        var ended = false;
        var counted = (Characters: 0, Revisions: 0, Snapshots: 0);
        for (var i = 1; i < rows.Length && !ended; i++)
        {
            var row = rows[i].TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(row))
            {
                continue;
            }

            var kind = Classify(row, out var character);
            switch (kind)
            {
                case LineKind.End:
                    ended = true;
                    if (skipped == 0 && !EndCountsMatch(row, counted))
                    {
                        return new SyncDecode(LedgerDecodeOutcome.Corrupt, null, 0, format);
                    }

                    break;
                case LineKind.Character:
                    counted.Characters++;
                    sections.Add((character, new List<LedgerEntry>(), new List<GilSnapshot>()));
                    break;
                case LineKind.Revision when Count(ref counted.Revisions) && sections.Count > 0
                    && LedgerCodec.DecodeRevisionLine(row, sections[^1].Character) is { Revision: >= 0 } revision:
                    sections[^1].Revisions.Add(revision);
                    break;
                case LineKind.Snapshot when Count(ref counted.Snapshots) && sections.Count > 0 && ReadSnapshot(row, sections[^1].Character) is { } snapshot:
                    sections[^1].Snapshots.Add(snapshot);
                    break;
                default:
                    skipped++;
                    break;
            }
        }

        if (!ended)
        {
            return new SyncDecode(LedgerDecodeOutcome.Corrupt, null, 0, format);
        }

        var file = new SyncFile(exportedAt, machine, sections.Select(s => new SyncCharacter(s.Character, s.Revisions, s.Snapshots)).ToList());
        return new SyncDecode(LedgerDecodeOutcome.Ok, file, skipped, format);
    }

    // Every revision or reading line seen is counted, readable or not, so an unreadable (but recognisable) line is not also taken for a missing one.
    private static bool Count(ref int counter)
    {
        counter++;
        return true;
    }

    private static bool EndCountsMatch(string row, (int Characters, int Revisions, int Snapshots) counted)
    {
        try
        {
            using var doc = JsonDocument.Parse(row);
            var o = doc.RootElement;
            return Number(o, "characters") == counted.Characters
                && Number(o, "revisions") == counted.Revisions
                && Number(o, "snapshots") == counted.Snapshots;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }

    private static int? Number(JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var n) ? n : null;

    private enum LineKind : byte
    {
        Unknown,
        End,
        Character,
        Revision,
        Snapshot,
    }

    private static LineKind Classify(string row, out CharacterKey character)
    {
        character = default;
        try
        {
            using var doc = JsonDocument.Parse(row);
            var o = doc.RootElement;
            if (o.ValueKind != JsonValueKind.Object)
            {
                return LineKind.Unknown;
            }

            if (o.TryGetProperty("end", out var end) && end.ValueKind == JsonValueKind.True)
            {
                return LineKind.End;
            }

            if (o.TryGetProperty("character", out var c))
            {
                if (c.ValueKind == JsonValueKind.Object
                    && Str(c, "name") is { } name && !string.IsNullOrWhiteSpace(name)
                    && Str(c, "homeWorld") is { } world && !string.IsNullOrWhiteSpace(world))
                {
                    character = new CharacterKey(name, world);
                    return LineKind.Character;
                }

                return LineKind.Unknown;
            }

            if (o.TryGetProperty("id", out _))
            {
                return LineKind.Revision;
            }

            return o.TryGetProperty("at", out _) && o.TryGetProperty("gil", out _) ? LineKind.Snapshot : LineKind.Unknown;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return LineKind.Unknown;
        }
    }

    // A reading line is the very line gil-snapshots.jsonl holds, so it is read by that codec: a one-line file with its header.
    private static GilSnapshot? ReadSnapshot(string row, CharacterKey character)
    {
        var decoded = GilSnapshotCodec.Decode(GilSnapshotCodec.EncodeHeader() + row, character);
        return decoded.Outcome == LedgerDecodeOutcome.Ok && decoded.Snapshots.Count == 1 ? decoded.Snapshots[0] : null;
    }

    private static (LedgerDecodeOutcome Outcome, int? Format, DateTimeOffset ExportedAt, string Machine) ReadHeader(string row)
    {
        try
        {
            using var doc = JsonDocument.Parse(row);
            var o = doc.RootElement;
            if (o.ValueKind != JsonValueKind.Object
                || !o.TryGetProperty("format", out var f)
                || f.ValueKind != JsonValueKind.Number
                || !f.TryGetInt32(out var format)
                || format < 1)
            {
                return (LedgerDecodeOutcome.Corrupt, null, default, string.Empty);
            }

            if (format > CurrentFormat)
            {
                return (LedgerDecodeOutcome.NewerFormat, format, default, string.Empty);
            }

            if (Str(o, "kind") != Kind
                || !o.TryGetProperty("ledgerFormat", out var lf)
                || lf.ValueKind != JsonValueKind.Number
                || !lf.TryGetInt32(out var ledgerFormat))
            {
                return (LedgerDecodeOutcome.Corrupt, format, default, string.Empty);
            }

            if (ledgerFormat > LedgerCodec.CurrentFormat)
            {
                return (LedgerDecodeOutcome.NewerFormat, format, default, string.Empty);
            }

            if (Str(o, "exportedAt") is not { } stamp
                || !DateTimeOffset.TryParse(stamp, Inv, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var exportedAt))
            {
                return (LedgerDecodeOutcome.Corrupt, format, default, string.Empty);
            }

            return (LedgerDecodeOutcome.Ok, format, exportedAt, Str(o, "machine") ?? string.Empty);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return (LedgerDecodeOutcome.Corrupt, null, default, string.Empty);
        }
    }

    private static string? Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    private static string Write(Action<Utf8JsonWriter> body)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer, WriterOptions))
        {
            body(w);
        }

        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
