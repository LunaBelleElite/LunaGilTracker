using System.Globalization;
using System.Text;
using System.Text.Json;
using LunaGilTracker.Core.Ledger.Evidence;

namespace LunaGilTracker.Core.Ledger.Discovery;

/// <summary>The result of decoding a candidate log file.</summary>
/// <param name="Lines">The candidates that could be read, oldest first, at most the newest <see cref="MessageCandidateLog.MaxLines"/>; empty when newer-format or the header is unreadable.</param>
/// <param name="SkippedLines">Lines after a good header that were unreadable.</param>
/// <param name="NewerFormat">True when the file's format is newer than this build; the file must not be rewritten.</param>
/// <param name="HeaderUnreadable">True when the file has text but no readable header.</param>
public sealed record MessageCandidateDecode(IReadOnlyList<MessageCandidate> Lines, int SkippedLines, bool NewerFormat, bool HeaderUnreadable);

/// <summary>
/// Turns candidates into jsonl text and back. A header <c>{"format":1}</c>, then one line per candidate:
/// <c>{"at":1765533600000,"id":1605,"p":[250,null,7],"delta":-250,"off":-1.5}</c> (time in Unix milliseconds). The written text holds
/// numbers, null and field names only, never a string value, so no name or chat text can reach the file. Unknown fields are
/// ignored; a bad line is skipped and counted; only the newest 200 lines are returned. Decoding never throws.
/// </summary>
public static class MessageCandidateCodec
{
    /// <summary>The format number this build writes and reads.</summary>
    public const int CurrentFormat = 1;

    /// <summary>The file name inside a character's ledger folder.</summary>
    public const string FileName = "message-candidates.jsonl";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>A whole file: the header, then one line per candidate.</summary>
    /// <param name="lines">The candidates, oldest first.</param>
    /// <returns>The file text.</returns>
    public static string Encode(IEnumerable<MessageCandidate> lines)
    {
        var sb = new StringBuilder("{\"format\":").Append(CurrentFormat.ToString(Inv)).Append("}\n");
        foreach (var c in lines)
        {
            sb.Append("{\"at\":").Append(c.At.ToUnixTimeMilliseconds().ToString(Inv))
                .Append(",\"id\":").Append(c.LogMessageId.ToString(Inv))
                .Append(",\"p\":[")
                .Append(string.Join(',', c.IntParams.Take(MessageCandidate.MaxParams).Select(p => p?.ToString(Inv) ?? "null")))
                .Append("],\"delta\":").Append(c.GilDelta.ToString(Inv))
                .Append(",\"off\":").Append((double.IsFinite(c.SecondsOffset) ? c.SecondsOffset : 0).ToString("R", Inv))
                .Append("}\n");
        }

        return sb.ToString();
    }

    /// <summary>Reads a file's text without throwing.</summary>
    /// <param name="text">The file text.</param>
    /// <returns>What could be read.</returns>
    public static MessageCandidateDecode Decode(string text)
    {
        var none = Array.Empty<MessageCandidate>();
        switch (JsonlHeader.Read(text, CurrentFormat, out var rows))
        {
            case HeaderVerdict.Empty:
                return new MessageCandidateDecode(none, 0, false, false);
            case HeaderVerdict.Newer:
                return new MessageCandidateDecode(none, 0, true, false);
            case HeaderVerdict.Unreadable:
                return new MessageCandidateDecode(none, 0, false, true);
        }

        var kept = new MessageCandidateLog();
        var skipped = 0;
        foreach (var raw in rows)
        {
            var line = raw.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (ReadLine(line) is { } c)
            {
                kept = Push(kept, c);
            }
            else
            {
                skipped++;
            }
        }

        return new MessageCandidateDecode(kept.Lines.ToArray(), skipped, false, false);
    }

    // The log's constructor drops all but the newest MaxLines, which is what bounds a huge file.
    private static MessageCandidateLog Push(MessageCandidateLog log, MessageCandidate c) =>
        log.Lines.Count < MessageCandidateLog.MaxLines
            ? new MessageCandidateLog(log.Lines.Append(c))
            : new MessageCandidateLog(log.Lines.Skip(1).Append(c));

    private static MessageCandidate? ReadLine(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var o = doc.RootElement;
            if (o.ValueKind != JsonValueKind.Object
                || !Number(o, "at", out var at)
                || !Number(o, "id", out var id) || id < 0 || id > uint.MaxValue
                || !Number(o, "delta", out var delta)
                || !o.TryGetProperty("off", out var off) || off.ValueKind != JsonValueKind.Number || !off.TryGetDouble(out var offset) || !double.IsFinite(offset)
                || !o.TryGetProperty("p", out var p) || p.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var ps = new List<int?>();
            foreach (var e in p.EnumerateArray())
            {
                if (e.ValueKind == JsonValueKind.Null)
                {
                    ps.Add(null);
                }
                else if (e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var v))
                {
                    ps.Add(v);
                }
                else
                {
                    return null;
                }
            }

            return MessageCandidate.Create(DateTimeOffset.FromUnixTimeMilliseconds(at), (uint)id, ps, delta, offset);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static bool Number(JsonElement o, string name, out long value)
    {
        value = 0;
        return o.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt64(out value);
    }
}
