using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Storage;

/// <summary>What decoding a month file or the retainer file found at the header level.</summary>
public enum LedgerDecodeOutcome : byte
{
    /// <summary>Readable; individual lines may still have been skipped.</summary>
    Ok,

    /// <summary>The header is unreadable, lacks a format, or names a different character.</summary>
    Corrupt,

    /// <summary>The format is newer than this build knows; the file must not be touched.</summary>
    NewerFormat,
}

/// <summary>The header line of a month file.</summary>
/// <param name="Character">The ledger's owner.</param>
/// <param name="Month">The UTC month as <c>yyyy-MM</c>.</param>
public sealed record LedgerMonthHeader(CharacterKey Character, string Month);

/// <summary>The result of decoding one month file.</summary>
/// <param name="Outcome">The header-level verdict.</param>
/// <param name="Header">The header, when the outcome is Ok.</param>
/// <param name="Revisions">The revisions that could be read; empty unless Ok.</param>
/// <param name="SkippedLines">Lines after a good header that were unreadable and left out.</param>
/// <param name="FoundFormat">The header's format number when it could be read.</param>
public sealed record MonthDecode(
    LedgerDecodeOutcome Outcome,
    LedgerMonthHeader? Header,
    IReadOnlyList<LedgerEntry> Revisions,
    int SkippedLines,
    int? FoundFormat);

/// <summary>The result of decoding the retainer snapshot file.</summary>
/// <param name="Outcome">The verdict.</param>
/// <param name="Snapshots">The snapshots that could be read; empty unless Ok.</param>
/// <param name="SkippedEntries">Snapshots that were unreadable and left out.</param>
public sealed record RetainersDecode(LedgerDecodeOutcome Outcome, IReadOnlyList<RetainerSnapshot> Snapshots, int SkippedEntries);

/// <summary>Reads and writes the ledger's file text. This class defines the file format.</summary>
/// <remarks>
/// <para>A month file is JSON lines. Line 1 is the header:
/// <c>{"format":4,"character":{"name":"Luna Belle","homeWorld":"Jenova"},"month":"2026-12"}</c>. Formats 1 to 4 are read; a <c>format</c> above 4 is
/// reported as newer and nothing else is read; a missing or non-numeric <c>format</c>, a missing character or month, or a
/// character that differs from the expected one is corrupt.</para>
/// <para>Every later line is one revision: required <c>id</c> (GUID), <c>rev</c>, <c>at</c> (ISO 8601 UTC), <c>kind</c>,
/// <c>qty</c>, <c>source</c>, <c>confidence</c>, <c>recordedAt</c>; optional <c>itemId</c>, <c>q</c>, <c>unitPrice</c>,
/// <c>tax</c>, <c>gil</c>, <c>venue</c>, <c>label</c>, <c>labelBasis</c>, <c>msg</c>, <c>reason</c>, <c>group</c>, <c>gilAt</c> (ISO 8601 UTC, format 4),
/// <c>retainer</c> (an object with any of <c>name</c>, <c>id</c>, <c>since</c> and <c>listed</c>, and all or none of <c>sinceGil</c>, <c>seen</c> and <c>seenGil</c>, format 5; one with no name and no id reads as none), and
/// <c>deleted</c> (default false), <c>notes</c> (names), <c>components</c> (<c>itemId</c>, <c>q</c>, <c>qty</c>) and
/// <c>links</c> (<c>target</c>, <c>kind</c>), each defaulting to empty. The character comes from the header, not the line.
/// Enums are written as their names and read case-insensitively; a numeric value is never accepted. A null field is left
/// out when written; an absent or null optional field reads as null. A line that is not an object, lacks a required field,
/// has a field of the wrong type or names an unknown enum value is skipped and counted. Blank lines are ignored and not
/// counted. Unknown extra fields are ignored. Decoding never throws.</para>
/// <para>The retainer file is one JSON object: <c>{"format":2,"retainers":[{"key":"...","gil":123,"listings":[{"slot":0,
/// "itemId":5057,"q":"Nq","qty":10}],"lastSeen":"..."}]}</c>, with optional <c>name</c>, <c>retainerId</c> and <c>unsure</c> (written only when true) per retainer (absent in older files),
/// and an optional <c>price</c> per listing (the listed unit price, written only when one was read; fix stack 2b, 2026-12-12).</para>
/// </remarks>
public static class LedgerCodec
{
    /// <summary>
    /// The format number a month file is written with; month files are read at every format from 1 up to this one. Sweep L1
    /// (2026-12-12, was 1): format 2 adds the Adjustment kind, the UntrackedChange label, the NeedsReview note and the retainer
    /// name and retainerId fields, which a format-1 reader would skip or drop on its next save, so such a reader now sees the
    /// file as newer and leaves it alone. Transfer kind (2026-12-12, was 2): format 3 adds the Transfer kind and the
    /// MessageDemoted note; a format-2 reader would skip Transfer lines as unknown and then drop them on its next append, so
    /// it now sees the file as newer and leaves it alone. Gil reading time (2026-12-12, was 3): format 4 adds the optional
    /// <c>gilAt</c> field (<see cref="LedgerEntry.GilAt"/>); a format-3 reader would drop it on its next append and the
    /// balance checks would then judge those entries by their event time again, so it now sees the file as newer and leaves it
    /// alone. Retainer on an entry (2026-12-28, was 4): format 5 adds the optional <c>retainer</c> field
    /// (<see cref="LedgerEntry.Retainer"/>) and the UnseenPlay and RetainerGilCounted notes; a format-4 reader would skip lines
    /// with those notes and drop the field, so it now sees the file as newer and leaves it alone. This number belongs to the month files only; the retainer file has
    /// <see cref="CurrentRetainerFormat"/>.
    /// </summary>
    public const int CurrentFormat = 5;

    /// <summary>
    /// The format number the retainer file (<c>retainers.json</c>) is written with; it is read at every format from 1 up to
    /// this one. It is 2 (sweep L1) and did not move with <see cref="CurrentFormat"/> (Transfer kind, 2026-12-12), because the
    /// retainer file's shape did not change: a build that writes month format 3 still writes retainers at 2, so an older build
    /// keeps reading and saving it.
    /// </summary>
    public const int CurrentRetainerFormat = 2;

    private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

    private static readonly System.Text.Json.JsonWriterOptions WriterOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Builds a month file's text: the header line, then one line per revision, each ending in a newline.</summary>
    /// <param name="header">The header.</param>
    /// <param name="revisions">The revisions to write; each line's own character is not written, the header's applies.</param>
    /// <returns>The file text.</returns>
    public static string EncodeMonth(LedgerMonthHeader header, IReadOnlyList<LedgerEntry> revisions)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(Write(w =>
        {
            w.WriteStartObject();
            w.WriteNumber("format", CurrentFormat);
            w.WriteStartObject("character");
            w.WriteString("name", header.Character.Name);
            w.WriteString("homeWorld", header.Character.HomeWorld);
            w.WriteEndObject();
            w.WriteString("month", header.Month);
            w.WriteEndObject();
        })).Append('\n');
        foreach (var revision in revisions)
        {
            sb.Append(Write(w => WriteEntry(w, revision))).Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>Reads a month file's text without throwing.</summary>
    /// <param name="text">The file text.</param>
    /// <param name="expected">When given, a header naming a different character is Corrupt.</param>
    /// <returns>The revisions that could be read and a report of the header outcome and skipped-line count.</returns>
    public static MonthDecode DecodeMonth(string text, CharacterKey? expected = null)
    {
        var rows = text.Split('\n');
        var (outcome, header, format) = ReadHeader(rows[0].TrimEnd('\r'), expected);
        if (outcome != LedgerDecodeOutcome.Ok)
        {
            return new MonthDecode(outcome, null, Array.Empty<LedgerEntry>(), 0, format);
        }

        var entries = new List<LedgerEntry>();
        var skipped = 0;
        for (var i = 1; i < rows.Length; i++)
        {
            var row = rows[i].TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(row))
            {
                continue;
            }

            var entry = ReadEntry(row, header!.Character);
            if (entry is null)
            {
                skipped++;
            }
            else
            {
                entries.Add(entry);
            }
        }

        return new MonthDecode(LedgerDecodeOutcome.Ok, header, entries, skipped, format);
    }

    /// <summary>One revision as a single line without a newline, the same line a month file holds.</summary>
    /// <param name="revision">The revision; its own character is not written.</param>
    /// <returns>The line text.</returns>
    internal static string EncodeRevisionLine(LedgerEntry revision) => Write(w => WriteEntry(w, revision));

    /// <summary>Reads one revision line without throwing.</summary>
    /// <param name="row">The line text.</param>
    /// <param name="character">The owner stamped onto the revision.</param>
    /// <returns>The revision, or null when the line is unreadable.</returns>
    internal static LedgerEntry? DecodeRevisionLine(string row, CharacterKey character) => ReadEntry(row, character);

    /// <summary>Builds the retainer file's text.</summary>
    /// <param name="snapshots">The snapshots.</param>
    /// <returns>The file text.</returns>
    public static string EncodeRetainers(IReadOnlyList<RetainerSnapshot> snapshots) =>
        Write(w =>
        {
            w.WriteStartObject();
            w.WriteNumber("format", CurrentRetainerFormat);
            w.WriteStartArray("retainers");
            foreach (var s in snapshots)
            {
                w.WriteStartObject();
                w.WriteString("key", s.RetainerKey);
                if (s.RetainerName is { } name) { w.WriteString("name", name); }
                if (s.RetainerId is { } retainerId) { w.WriteNumber("retainerId", retainerId); }
                if (s.Unsure) { w.WriteBoolean("unsure", true); }
                if (s.Gil is { } gil) { w.WriteNumber("gil", gil); }
                // OI-116 (2026-12-12): the gil of sales inferred while the record had no identity, only when above zero (format
                // unchanged: a reader that does not know the field ignores it).
                if (s.InferredGil is { } inferred && inferred > 0) { w.WriteNumber("inferredGil", inferred); }
                w.WriteStartArray("listings");
                foreach (var l in s.Listings)
                {
                    w.WriteStartObject();
                    w.WriteNumber("slot", l.Slot);
                    w.WriteNumber("itemId", l.ItemId);
                    w.WriteString("q", (l.IsHq ? Quality.Hq : Quality.Nq).ToString());
                    w.WriteNumber("qty", l.Quantity);
                    // Fix stack 2b (2026-12-12): the listed unit price, only when one was read (format unchanged: a reader
                    // that does not know the field ignores it).
                    if (s.Prices is { } prices && prices.TryGetValue(l.Slot, out var price) && price > 0) { w.WriteNumber("price", price); }
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                w.WriteString("lastSeen", T(s.LastSeen));
                // OI-148 (2026-12-12): when a dropped visit moved the gil, only when set (format unchanged: a reader that does
                // not know the field ignores it).
                if (s.GilAsOf is { } gilAsOf) { w.WriteString("gilAsOf", T(gilAsOf)); }
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        });

    /// <summary>Reads the retainer file's text without throwing.</summary>
    /// <param name="text">The file text.</param>
    /// <returns>The snapshots that could be read and the verdict.</returns>
    public static RetainersDecode DecodeRetainers(string text)
    {
        var none = Array.Empty<RetainerSnapshot>();
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Object || Int(root, "format") is not { } format || format < 1)
            {
                return new RetainersDecode(LedgerDecodeOutcome.Corrupt, none, 0);
            }

            if (format > CurrentRetainerFormat)
            {
                return new RetainersDecode(LedgerDecodeOutcome.NewerFormat, none, 0);
            }

            if (!root.TryGetProperty("retainers", out var arr) || arr.ValueKind != System.Text.Json.JsonValueKind.Array)
            {
                return new RetainersDecode(LedgerDecodeOutcome.Corrupt, none, 0);
            }

            var list = new List<RetainerSnapshot>();
            var skipped = 0;
            foreach (var e in arr.EnumerateArray())
            {
                if (ReadRetainer(e) is { } snapshot)
                {
                    list.Add(snapshot);
                }
                else
                {
                    skipped++;
                }
            }

            return new RetainersDecode(LedgerDecodeOutcome.Ok, list, skipped);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            return new RetainersDecode(LedgerDecodeOutcome.Corrupt, none, 0);
        }
    }

    /// <summary>The folder name for a character: <c>Name@HomeWorld</c> (trimmed), every character outside A-Z a-z 0-9 - ' written as %XX.</summary>
    /// <param name="character">The character.</param>
    /// <returns>The escaped folder name.</returns>
    public static string CharacterFolder(CharacterKey character) =>
        Escape(character.Name.Trim()) + "@" + Escape(character.HomeWorld.Trim());

    /// <summary>The UTC month a time falls in.</summary>
    /// <param name="at">The time.</param>
    /// <returns>The month as <c>yyyy-MM</c>.</returns>
    public static string MonthOf(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM", Inv);

    /// <summary>
    /// The month file each entry's revisions belong to: the month of its first revision's time, so a later edit that moves
    /// the date never moves the entry. When the first revision is not among those given, the lowest revision present is used.
    /// </summary>
    /// <param name="revisions">Known and incoming revisions together.</param>
    /// <returns>Entry id to month.</returns>
    public static IReadOnlyDictionary<Guid, string> EntryMonths(IEnumerable<LedgerEntry> revisions) =>
        revisions
            .GroupBy(r => r.Id)
            .ToDictionary(g => g.Key, g => MonthOf(g.MinBy(r => r.Revision)!.At));

    private static string Escape(string part)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(part))
        {
            var c = (char)b;
            if (b < 0x80 && (char.IsAsciiLetterOrDigit(c) || c == '-' || c == '\''))
            {
                sb.Append(c);
            }
            else
            {
                sb.Append('%').Append(b.ToString("X2", Inv));
            }
        }

        return sb.ToString();
    }

    private static (LedgerDecodeOutcome Outcome, LedgerMonthHeader? Header, int? Format) ReadHeader(string row, CharacterKey? expected)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(row);
            var root = doc.RootElement;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Object || Int(root, "format") is not { } format || format < 1)
            {
                return (LedgerDecodeOutcome.Corrupt, null, null);
            }

            if (format > CurrentFormat)
            {
                return (LedgerDecodeOutcome.NewerFormat, null, format);
            }

            if (!root.TryGetProperty("character", out var ch)
                || ch.ValueKind != System.Text.Json.JsonValueKind.Object
                || Str(ch, "name") is not { } name
                || Str(ch, "homeWorld") is not { } world
                || Str(root, "month") is not { } month
                || !IsMonth(month))
            {
                return (LedgerDecodeOutcome.Corrupt, null, format);
            }

            var character = new CharacterKey(name, world);
            if (expected is { } want && want != character)
            {
                return (LedgerDecodeOutcome.Corrupt, null, format);
            }

            return (LedgerDecodeOutcome.Ok, new LedgerMonthHeader(character, month), format);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            return (LedgerDecodeOutcome.Corrupt, null, null);
        }
    }

    private static bool IsMonth(string s) =>
        DateTime.TryParseExact(s, "yyyy-MM", Inv, System.Globalization.DateTimeStyles.None, out _);

    private static LedgerEntry? ReadEntry(string row, CharacterKey character)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(row);
            var o = doc.RootElement;
            if (o.ValueKind != System.Text.Json.JsonValueKind.Object
                || !Guid.TryParse(Str(o, "id"), out var id)
                || Int(o, "rev") is not { } rev
                || Time(o, "at") is not { } at
                || !TryEnum(Str(o, "kind"), out LedgerKind kind)
                || Int(o, "qty") is not { } qty
                || !TryEnum(Str(o, "source"), out LedgerSource source)
                || !TryEnum(Str(o, "confidence"), out Confidence confidence)
                || Time(o, "recordedAt") is not { } recordedAt
                || !Opt(o, "itemId", UInt, out var itemId)
                || !OptEnum(o, "q", out Quality? quality)
                || !Opt(o, "unitPrice", Lng, out var unitPrice)
                || !Opt(o, "tax", Lng, out var tax)
                || !Opt(o, "gil", Lng, out var gil)
                || !OptEnum(o, "venue", out LedgerVenue? venue)
                || !OptEnum(o, "label", out GilLabel? label)
                || !OptEnum(o, "labelBasis", out LabelBasis? labelBasis)
                || !Opt(o, "msg", UInt, out var msg)
                || !OptString(o, "reason", out var reason)
                || !OptGuid(o, "group", out var group)
                || !Opt(o, "gilAt", Time, out var gilAt)
                || !ReadStamp(o, out var retainer)
                || !OptBool(o, "deleted", out var deleted)
                || !ReadNotes(o, out var notes)
                || !ReadComponents(o, out var components)
                || !ReadLinks(o, out var links))
            {
                return null;
            }

            return new LedgerEntry(
                id, rev, character, at, kind, itemId, quality, qty, unitPrice, tax, gil, source, confidence,
                venue, label, labelBasis, msg, reason, notes, components, group, links, deleted, recordedAt, gilAt, retainer);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    // 2026-12-28 (format 5): absent, null, or naming nobody (no name and no id above zero) reads as no stamp; a wrong type fails the line.
    private static bool ReadStamp(System.Text.Json.JsonElement o, out RetainerStamp? stamp)
    {
        stamp = null;
        if (!o.TryGetProperty("retainer", out var r) || r.ValueKind == System.Text.Json.JsonValueKind.Null)
        {
            return true;
        }

        if (r.ValueKind != System.Text.Json.JsonValueKind.Object
            || !OptString(r, "name", out var name)
            || !Opt(r, "id", ULng, out var id)
            || !Opt(r, "since", Time, out var since)
            || !Opt(r, "sinceGil", Lng, out var sinceGil)
            || !Opt(r, "seen", Time, out var seen)
            || !Opt(r, "seenGil", Lng, out var seenGil)
            || !Opt(r, "listed", Lng, out var listed))
        {
            return false;
        }

        if (RetainerIdentity.Has(name, id))
        {
            var looks = sinceGil is { } before && seen is { } at && seenGil is { } after ? new RetainerLooks(before, at, after) : null;
            stamp = new RetainerStamp(name, id, since, looks, listed);
        }

        return true;
    }

    private static RetainerSnapshot? ReadRetainer(System.Text.Json.JsonElement o)
    {
        if (o.ValueKind != System.Text.Json.JsonValueKind.Object
            || !Guid.TryParse(Str(o, "key"), out var key)
            || Time(o, "lastSeen") is not { } lastSeen
            || !Opt(o, "gil", Lng, out var gil)
            || !OptString(o, "name", out var name)
            || !Opt(o, "retainerId", ULng, out var retainerId))
        {
            return null;
        }

        var listings = new List<MarketSlot>();
        Dictionary<uint, long>? prices = null;
        if (o.TryGetProperty("listings", out var arr) && arr.ValueKind != System.Text.Json.JsonValueKind.Null)
        {
            if (arr.ValueKind != System.Text.Json.JsonValueKind.Array)
            {
                return null;
            }

            foreach (var l in arr.EnumerateArray())
            {
                if (l.ValueKind != System.Text.Json.JsonValueKind.Object
                    || UInt(l, "slot") is not { } slot
                    || UInt(l, "itemId") is not { } itemId
                    || !TryEnum(Str(l, "q"), out Quality q)
                    || Int(l, "qty") is not { } qty)
                {
                    return null;
                }

                listings.Add(new MarketSlot(slot, itemId, q == Quality.Hq, qty));
                // Fix stack 2b (2026-12-12): an optional listed unit price; an unreadable or non-positive one is no price and
                // never drops the snapshot.
                if (Lng(l, "price") is { } price && price > 0)
                {
                    (prices ??= new Dictionary<uint, long>())[slot] = price;
                }
            }
        }

        // An unreadable "unsure" value reads as false and never drops the rest of the snapshot (OI-103).
        var unsure = OptBool(o, "unsure", out var mark) && mark;
        // OI-116 (2026-12-12): an unreadable or non-positive "inferredGil" reads as null and never drops the snapshot.
        var inferredGil = Lng(o, "inferredGil") is { } inferred && inferred > 0 ? inferred : (long?)null;
        // OI-148 (2026-12-12): an unreadable "gilAsOf" reads as null and never drops the snapshot.
        var gilAsOf = Time(o, "gilAsOf");
        return new RetainerSnapshot(key, gil, listings, lastSeen, name, retainerId, unsure, prices, inferredGil, gilAsOf);
    }

    private static bool ReadNotes(System.Text.Json.JsonElement o, out List<LedgerNote> notes)
    {
        notes = new List<LedgerNote>();
        if (!o.TryGetProperty("notes", out var arr) || arr.ValueKind == System.Text.Json.JsonValueKind.Null)
        {
            return true;
        }

        if (arr.ValueKind != System.Text.Json.JsonValueKind.Array)
        {
            return false;
        }

        foreach (var e in arr.EnumerateArray())
        {
            if (e.ValueKind != System.Text.Json.JsonValueKind.String || !TryEnum(e.GetString(), out LedgerNote n))
            {
                return false;
            }

            notes.Add(n);
        }

        return true;
    }

    private static bool ReadComponents(System.Text.Json.JsonElement o, out List<ItemLine> lines)
    {
        lines = new List<ItemLine>();
        if (!o.TryGetProperty("components", out var arr) || arr.ValueKind == System.Text.Json.JsonValueKind.Null)
        {
            return true;
        }

        if (arr.ValueKind != System.Text.Json.JsonValueKind.Array)
        {
            return false;
        }

        foreach (var e in arr.EnumerateArray())
        {
            if (e.ValueKind != System.Text.Json.JsonValueKind.Object
                || UInt(e, "itemId") is not { } itemId
                || !TryEnum(Str(e, "q"), out Quality q)
                || Int(e, "qty") is not { } qty)
            {
                return false;
            }

            lines.Add(new ItemLine(itemId, q, qty));
        }

        return true;
    }

    private static bool ReadLinks(System.Text.Json.JsonElement o, out List<LedgerLink> links)
    {
        links = new List<LedgerLink>();
        if (!o.TryGetProperty("links", out var arr) || arr.ValueKind == System.Text.Json.JsonValueKind.Null)
        {
            return true;
        }

        if (arr.ValueKind != System.Text.Json.JsonValueKind.Array)
        {
            return false;
        }

        foreach (var e in arr.EnumerateArray())
        {
            if (e.ValueKind != System.Text.Json.JsonValueKind.Object
                || !Guid.TryParse(Str(e, "target"), out var target)
                || !TryEnum(Str(e, "kind"), out LinkKind kind))
            {
                return false;
            }

            links.Add(new LedgerLink(target, kind));
        }

        return true;
    }

    private static bool TryEnum<T>(string? s, out T value)
        where T : struct, Enum
    {
        value = default;
        return !string.IsNullOrEmpty(s) && char.IsLetter(s[0]) && Enum.TryParse(s, true, out value) && Enum.IsDefined(value);
    }

    private static bool OptEnum<T>(System.Text.Json.JsonElement o, string name, out T? value)
        where T : struct, Enum
    {
        value = null;
        if (!o.TryGetProperty(name, out var p) || p.ValueKind == System.Text.Json.JsonValueKind.Null)
        {
            return true;
        }

        if (p.ValueKind != System.Text.Json.JsonValueKind.String || !TryEnum(p.GetString(), out T parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool OptString(System.Text.Json.JsonElement o, string name, out string? value)
    {
        value = null;
        if (!o.TryGetProperty(name, out var p) || p.ValueKind == System.Text.Json.JsonValueKind.Null)
        {
            return true;
        }

        value = p.ValueKind == System.Text.Json.JsonValueKind.String ? p.GetString() : null;
        return value is not null;
    }

    private static bool OptGuid(System.Text.Json.JsonElement o, string name, out Guid? value)
    {
        value = null;
        if (!o.TryGetProperty(name, out var p) || p.ValueKind == System.Text.Json.JsonValueKind.Null)
        {
            return true;
        }

        if (p.ValueKind != System.Text.Json.JsonValueKind.String || !Guid.TryParse(p.GetString(), out var g))
        {
            return false;
        }

        value = g;
        return true;
    }

    private static bool OptBool(System.Text.Json.JsonElement o, string name, out bool value)
    {
        value = false;
        if (!o.TryGetProperty(name, out var p) || p.ValueKind == System.Text.Json.JsonValueKind.Null)
        {
            return true;
        }

        if (p.ValueKind is not (System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False))
        {
            return false;
        }

        value = p.GetBoolean();
        return true;
    }

    /// <summary>Reads an optional number: absent or null gives null and true; present with the wrong type gives false.</summary>
    private static bool Opt<T>(System.Text.Json.JsonElement o, string name, Func<System.Text.Json.JsonElement, string, T?> read, out T? value)
        where T : struct
    {
        value = null;
        if (!o.TryGetProperty(name, out var p) || p.ValueKind == System.Text.Json.JsonValueKind.Null)
        {
            return true;
        }

        value = read(o, name);
        return value is not null;
    }

    private static string? Str(System.Text.Json.JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.String ? p.GetString() : null;

    private static long? Lng(System.Text.Json.JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Number && p.TryGetInt64(out var v) ? v : null;

    private static int? Int(System.Text.Json.JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Number && p.TryGetInt32(out var v) ? v : null;

    private static ulong? ULng(System.Text.Json.JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Number && p.TryGetUInt64(out var v) ? v : null;

    private static uint? UInt(System.Text.Json.JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Number && p.TryGetUInt32(out var v) ? v : null;

    private static DateTimeOffset? Time(System.Text.Json.JsonElement o, string name) =>
        Str(o, name) is { } s
        && DateTimeOffset.TryParse(s, Inv, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var v)
            ? v
            : null;

    private static string Write(Action<System.Text.Json.Utf8JsonWriter> body)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new System.Text.Json.Utf8JsonWriter(buffer, WriterOptions))
        {
            body(w);
        }

        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static string T(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", Inv);

    private static void WriteEntry(System.Text.Json.Utf8JsonWriter w, LedgerEntry e)
    {
        w.WriteStartObject();
        w.WriteString("id", e.Id);
        w.WriteNumber("rev", e.Revision);
        w.WriteString("at", T(e.At));
        w.WriteString("kind", e.Kind.ToString());
        if (e.ItemId is { } itemId) { w.WriteNumber("itemId", itemId); }
        if (e.Quality is { } q) { w.WriteString("q", q.ToString()); }
        w.WriteNumber("qty", e.Quantity);
        if (e.UnitPrice is { } price) { w.WriteNumber("unitPrice", price); }
        if (e.Tax is { } tax) { w.WriteNumber("tax", tax); }
        if (e.GilDelta is { } gil) { w.WriteNumber("gil", gil); }
        w.WriteString("source", e.Source.ToString());
        w.WriteString("confidence", e.Confidence.ToString());
        if (e.Venue is { } venue) { w.WriteString("venue", venue.ToString()); }
        if (e.Label is { } label) { w.WriteString("label", label.ToString()); }
        if (e.LabelBasis is { } basis) { w.WriteString("labelBasis", basis.ToString()); }
        if (e.LogMessageId is { } msg) { w.WriteNumber("msg", msg); }
        if (e.Reason is { } reason) { w.WriteString("reason", reason); }
        w.WriteStartArray("notes");
        foreach (var n in e.Notes)
        {
            w.WriteStringValue(n.ToString());
        }

        w.WriteEndArray();
        if (e.Components.Count > 0)
        {
            w.WriteStartArray("components");
            foreach (var c in e.Components)
            {
                w.WriteStartObject();
                w.WriteNumber("itemId", c.ItemId);
                w.WriteString("q", c.Quality.ToString());
                w.WriteNumber("qty", c.Quantity);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        if (e.GroupId is { } group) { w.WriteString("group", group); }
        if (e.Links.Count > 0)
        {
            w.WriteStartArray("links");
            foreach (var l in e.Links)
            {
                w.WriteStartObject();
                w.WriteString("target", l.TargetId);
                w.WriteString("kind", l.Kind.ToString());
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        w.WriteBoolean("deleted", e.Deleted);
        w.WriteString("recordedAt", T(e.RecordedAt));
        if (e.GilAt is { } gilAt) { w.WriteString("gilAt", T(gilAt)); }
        if (e.Retainer is { } retainer)
        {
            w.WriteStartObject("retainer");
            if (retainer.Name is { } name) { w.WriteString("name", name); }
            if (retainer.Id is { } retainerId) { w.WriteNumber("id", retainerId); }
            if (retainer.Since is { } since) { w.WriteString("since", T(since)); }
            if (retainer.Looks is { } looks)
            {
                w.WriteNumber("sinceGil", looks.SinceGil);
                w.WriteString("seen", T(looks.Seen));
                w.WriteNumber("seenGil", looks.SeenGil);
            }

            if (retainer.Listed is { } listed) { w.WriteNumber("listed", listed); }

            w.WriteEndObject();
        }

        w.WriteEndObject();
    }
}
