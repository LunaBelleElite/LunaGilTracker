using System.Globalization;
using System.Text.Json;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Storage;

/// <summary>The result of decoding one gil snapshot file.</summary>
/// <param name="Outcome">The header-level verdict (the same meanings as for the ledger files).</param>
/// <param name="Snapshots">The snapshots that could be read, in file order; empty unless Ok.</param>
/// <param name="SkippedLines">Lines after a good header that were unreadable and left out.</param>
/// <param name="FoundFormat">The header's format number when it could be read.</param>
public sealed record GilSnapshotDecode(
    LedgerDecodeOutcome Outcome,
    IReadOnlyList<GilSnapshot> Snapshots,
    int SkippedLines,
    int? FoundFormat);

/// <summary>
/// Turns gil snapshots into the text of a <c>gil-snapshots.jsonl</c> file and back. The file is JSON lines: a header
/// <c>{"format":1}</c>, then one <c>{"at":"2026-12-11T12:00:00Z","gil":1234567}</c> per snapshot, times in UTC.
/// </summary>
/// <remarks>
/// The rules mirror the ledger's: a header that is unreadable, or has no format number, makes the file Corrupt (an empty or
/// blank file has no header, so it is Corrupt too); a format number above <see cref="CurrentFormat"/> makes it NewerFormat
/// and the file must not be rewritten; after a good header, a line that is not an object or lacks a numeric <c>gil</c> or a
/// readable <c>at</c> is skipped and counted, blank lines are ignored and not counted, unknown fields are ignored. Decoding never throws.
/// The character is not stored in the file: the file's folder names it.
/// </remarks>
public static class GilSnapshotCodec
{
    /// <summary>The format number this build writes and reads.</summary>
    public const int CurrentFormat = 1;

    /// <summary>The file name inside a character's ledger folder.</summary>
    public const string FileName = "gil-snapshots.jsonl";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The header line, ending in a newline.</summary>
    /// <returns>The header text.</returns>
    public static string EncodeHeader() => "{\"format\":" + CurrentFormat.ToString(Inv) + "}\n";

    /// <summary>One snapshot as a line ending in a newline.</summary>
    /// <param name="snapshot">The snapshot; its character is not written.</param>
    /// <returns>The line text.</returns>
    public static string EncodeLine(GilSnapshot snapshot) =>
        "{\"at\":\"" + snapshot.At.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", Inv) + "\",\"gil\":" + snapshot.Gil.ToString(Inv) + "}\n";

    /// <summary>A whole file: the header, then every snapshot.</summary>
    /// <param name="snapshots">The snapshots, in the order to write them.</param>
    /// <returns>The file text.</returns>
    public static string Encode(IEnumerable<GilSnapshot> snapshots)
    {
        var sb = new System.Text.StringBuilder(EncodeHeader());
        foreach (var s in snapshots)
        {
            sb.Append(EncodeLine(s));
        }

        return sb.ToString();
    }

    /// <summary>Reads a snapshot file's text without throwing.</summary>
    /// <param name="text">The file text.</param>
    /// <param name="character">Whose file it is; stamped onto every snapshot read.</param>
    /// <returns>The snapshots that could be read and the header verdict.</returns>
    public static GilSnapshotDecode Decode(string text, CharacterKey character)
    {
        var none = Array.Empty<GilSnapshot>();
        var rows = text.Split('\n');
        var (outcome, format) = ReadHeader(rows[0].TrimEnd('\r'));
        if (outcome != LedgerDecodeOutcome.Ok)
        {
            return new GilSnapshotDecode(outcome, none, 0, format);
        }

        var list = new List<GilSnapshot>();
        var skipped = 0;
        for (var i = 1; i < rows.Length; i++)
        {
            var row = rows[i].TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(row))
            {
                continue;
            }

            if (ReadLine(row, character) is { } snapshot)
            {
                list.Add(snapshot);
            }
            else
            {
                skipped++;
            }
        }

        return new GilSnapshotDecode(LedgerDecodeOutcome.Ok, list, skipped, format);
    }

    private static (LedgerDecodeOutcome Outcome, int? Format) ReadHeader(string row)
    {
        try
        {
            using var doc = JsonDocument.Parse(row);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("format", out var f)
                || f.ValueKind != JsonValueKind.Number
                || !f.TryGetInt32(out var format)
                || format < 1)
            {
                return (LedgerDecodeOutcome.Corrupt, null);
            }

            return (format > CurrentFormat ? LedgerDecodeOutcome.NewerFormat : LedgerDecodeOutcome.Ok, format);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return (LedgerDecodeOutcome.Corrupt, null);
        }
    }

    private static GilSnapshot? ReadLine(string row, CharacterKey character)
    {
        try
        {
            using var doc = JsonDocument.Parse(row);
            var o = doc.RootElement;
            if (o.ValueKind != JsonValueKind.Object
                || !o.TryGetProperty("gil", out var g)
                || g.ValueKind != JsonValueKind.Number
                || !g.TryGetInt64(out var gil)
                || !o.TryGetProperty("at", out var a)
                || a.ValueKind != JsonValueKind.String
                || !DateTimeOffset.TryParse(a.GetString(), Inv, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at))
            {
                return null;
            }

            return new GilSnapshot(character, at, gil);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}
