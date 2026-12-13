using System.Globalization;
using System.Text;
using System.Text.Json;

namespace LunaGilTracker.Core.Ledger.Evidence;

/// <summary>The result of decoding a row evidence file.</summary>
/// <param name="Rows">The rows that could be read; empty when the file is newer-format or its header is unreadable.</param>
/// <param name="SkippedLines">Lines after a good header that were unreadable or beyond the row limit.</param>
/// <param name="NewerFormat">True when the file's format is newer than this build; the file must not be rewritten.</param>
/// <param name="HeaderUnreadable">True when the file has text but no readable header.</param>
public sealed record RowEvidenceDecode(IReadOnlyList<RowEvidence> Rows, int SkippedLines, bool NewerFormat, bool HeaderUnreadable);

/// <summary>
/// Turns row evidence into the text of a jsonl file and back. A header <c>{"format":1}</c>, then one line per row:
/// <c>{"id":1605,"exactRun":12,"exact":56,"mismatch":2,"lastMismatch":1765533600000}</c> (times are Unix milliseconds; the last
/// field is left out when there was no mismatch). Verified is not stored: it is worked out from <c>exactRun</c>, so a
/// hand-edited file cannot verify a row. Unknown fields are ignored; a bad line is skipped and counted; counts are clamped
/// to zero or more and to the int limit. Decoding never throws; the caller writes the file.
/// </summary>
public static class RowEvidenceCodec
{
    /// <summary>The format number this build writes and reads.</summary>
    public const int CurrentFormat = 1;

    /// <summary>The file name inside a character's ledger folder.</summary>
    public const string FileName = "row-evidence.jsonl";

    /// <summary>The most rows one file may yield; further lines are skipped.</summary>
    public const int MaxRows = 2000;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>A whole file: the header, then one line per row.</summary>
    /// <param name="rows">The rows to write.</param>
    /// <returns>The file text.</returns>
    public static string Encode(IEnumerable<RowEvidence> rows)
    {
        var sb = new StringBuilder("{\"format\":").Append(CurrentFormat.ToString(Inv)).Append("}\n");
        foreach (var r in rows)
        {
            sb.Append("{\"id\":").Append(r.LogMessageId.ToString(Inv))
                .Append(",\"exactRun\":").Append(r.ExactInARow.ToString(Inv))
                .Append(",\"exact\":").Append(r.TotalExact.ToString(Inv))
                .Append(",\"mismatch\":").Append(r.TotalMismatch.ToString(Inv));
            if (r.LastMismatchAt is { } at)
            {
                sb.Append(",\"lastMismatch\":").Append(at.ToUnixTimeMilliseconds().ToString(Inv));
            }

            sb.Append("}\n");
        }

        return sb.ToString();
    }

    /// <summary>Reads a file's text.</summary>
    /// <param name="text">The file text.</param>
    /// <returns>What could be read.</returns>
    public static RowEvidenceDecode Decode(string text)
    {
        var none = Array.Empty<RowEvidence>();
        var verdict = JsonlHeader.Read(text, CurrentFormat, out var lines);
        switch (verdict)
        {
            case HeaderVerdict.Empty:
                return new RowEvidenceDecode(none, 0, false, false);
            case HeaderVerdict.Newer:
                return new RowEvidenceDecode(none, 0, true, false);
            case HeaderVerdict.Unreadable:
                return new RowEvidenceDecode(none, 0, false, true);
        }

        var byId = new Dictionary<uint, RowEvidence>();
        var accepted = 0;
        var skipped = 0;
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var row = ReadLine(line);
            if (row is null || accepted >= MaxRows)
            {
                skipped++;
                continue;
            }

            accepted++;
            byId[row.LogMessageId] = row;
        }

        var book = new RowEvidenceBook(byId.Values);
        return new RowEvidenceDecode(book.Rows, skipped, false, false);
    }

    private static RowEvidence? ReadLine(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var o = doc.RootElement;
            if (o.ValueKind != JsonValueKind.Object
                || !TryNumber(o, "id", out var id) || id < 0 || id > uint.MaxValue
                || !TryNumber(o, "exactRun", out var run)
                || !TryNumber(o, "exact", out var exact)
                || !TryNumber(o, "mismatch", out var mismatch))
            {
                return null;
            }

            DateTimeOffset? last = null;
            if (o.TryGetProperty("lastMismatch", out _))
            {
                if (!TryNumber(o, "lastMismatch", out var ms))
                {
                    return null;
                }

                last = DateTimeOffset.FromUnixTimeMilliseconds(ms);
            }

            return new RowEvidence((uint)id, Clamp(run), Clamp(exact), Clamp(mismatch), last, false);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static bool TryNumber(JsonElement o, string name, out long value)
    {
        value = 0;
        return o.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt64(out value);
    }

    private static int Clamp(long n) => (int)Math.Clamp(n, 0, int.MaxValue);
}
