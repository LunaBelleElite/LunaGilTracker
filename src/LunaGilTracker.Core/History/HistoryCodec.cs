using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.History;

/// <summary>How reading a history file went at the header level.</summary>
public enum HistoryReadStatus
{
    /// <summary>The header was readable and the format is one this build knows.</summary>
    Ok,

    /// <summary>The header line is missing, is not JSON, or lacks a usable format, item or scope.</summary>
    HeaderUnreadable,

    /// <summary>The header names a format newer than this build knows; the file must not be touched.</summary>
    NewerFormat,
}

/// <summary>What a read found, beyond the lines themselves.</summary>
/// <param name="Status">The header-level verdict.</param>
/// <param name="SkippedLines">Lines after a good header that could not be read and were left out.</param>
/// <param name="FoundFormat">The header's format number when it was readable as one.</param>
public sealed record HistoryReadReport(HistoryReadStatus Status, int SkippedLines, int? FoundFormat);

/// <summary>The result of decoding one history file's text.</summary>
/// <param name="Lines">The lines that could be read; empty unless the status is Ok.</param>
/// <param name="Report">The status and the skipped-line count.</param>
/// <param name="Scope">The scope named by the header, when the status is Ok.</param>
/// <param name="ItemId">The item named by the header, when the status is Ok.</param>
public sealed record HistoryReadResult(
    IReadOnlyList<HistoryLine> Lines,
    HistoryReadReport Report,
    MarketScope? Scope,
    uint? ItemId);

/// <summary>
/// Reads and writes the JSON-lines text of one item's history file. This class defines the file format.
/// </summary>
/// <remarks>
/// <para>Line 1 is the header: <c>{"format":1,"itemId":5057,"scope":{"kind":"World","name":"Jenova"}}</c>.
/// <c>kind</c> is the <see cref="ScopeKind"/> name. A <c>format</c> above <see cref="CurrentFormat"/> is reported as newer
/// and nothing else is read.</para>
/// <para>Formats. The encoder writes the LOWEST format that can hold the file's lines: format 1 when no line uses a
/// format-2 feature, format 2 otherwise, so a user who never fetches past sales keeps format-1 files. Format 2 adds:
/// <c>rk</c> value <c>MarketSales</c>; day-line keys <c>fat</c> (FetchedAt), <c>part</c> (IsPartialDay, written only when
/// true), <c>out</c> (OutliersExcluded, written only above 0), <c>lp</c> (LastSalePrice), <c>lt</c> (LastSaleAt); sale-line
/// key <c>src</c> (<see cref="SaleSource"/>, written only when not InGame); snapshot <c>src</c> value
/// <c>UniversalisListings</c>; a day line's <c>src</c> array naming it. An older build that meets a format-2 file reports
/// <see cref="HistoryReadStatus.NewerFormat"/> and leaves the file read-only: it never reads, rewrites or renames it, so
/// nothing is lost, but that build cannot add captures to those items until it is upgraded. The decoder reads the
/// format-2 keys whatever the header says.</para>
/// <para>Buyer names are never read and never written: no key here names a buyer, and an unknown key (such as a stray
/// buyer name) is ignored on read and so can never be written back.</para>
/// <para>Every later line is one object with a <c>kind</c>. Enums are written as their names and read case-insensitively;
/// a numeric string such as "1" is never accepted as an enum. Times are ISO 8601 in UTC, written as <c>yyyy-MM-ddTHH:mm:ss.fffffffZ</c>
/// (seven fraction digits); any ISO form with or without an offset is read, and a form with no offset is taken as UTC.
/// A field that is null is left out; an absent optional field reads as null.</para>
/// <para><c>snap</c> (<see cref="SnapLine"/>): required <c>q</c> (quality), <c>src</c> (<see cref="SnapshotSource"/>),
/// <c>at</c> (CapturedAt); optional <c>dt</c> (DataTime), <c>min</c>, <c>minDc</c>, <c>minRg</c> (whole gil), <c>avg</c>,
/// <c>spd</c> (numbers), <c>n</c> (listing count), <c>dtStandIn</c> (<see cref="PriceSnapshot.DataTimeIsStandIn"/>,
/// written only when true; an older build ignores it), <c>minDcW</c>, <c>minRgW</c>
/// (<see cref="PriceSnapshot.MinListingDataCenterWorldId"/>, <see cref="PriceSnapshot.MinListingRegionWorldId"/>; an older
/// build ignores them and drops them when it rewrites the file), and since 1.11.0.0 <c>minReach</c>, <c>minReachW</c>
/// (<see cref="PriceSnapshot.MinListingReach"/>, <see cref="PriceSnapshot.MinListingReachWorldId"/>; same rule, and the format
/// number is unchanged: a line without them reads exactly as before), and since the 2026-12-15 review fix <c>minDcT</c>, <c>minRgT</c>,
/// <c>minReachT</c> (<see cref="PriceSnapshot.MinListingDataCenterDataTime"/>, <see cref="PriceSnapshot.MinListingRegionDataTime"/>,
/// <see cref="PriceSnapshot.MinListingReachDataTime"/>: when the world holding that figure last uploaded; same additive rule). The scope and item come from the header, not from the line.</para>
/// <para><c>sale</c> (<see cref="SaleLine"/>): required <c>q</c>, <c>at</c> (SoldAt), <c>price</c>, <c>qty</c>, <c>cap</c> (CapturedAt);
/// optional <c>src</c> (a <see cref="SaleSource"/> name; absent means InGame).</para>
/// <para><c>day</c> (<see cref="DayLine"/>): required <c>q</c>, <c>rk</c> (<see cref="RollupKind"/>), <c>day</c>
/// (<c>yyyy-MM-dd</c>), <c>n</c> (count), <c>min</c>, <c>med</c>, <c>max</c>; optional <c>units</c>, <c>spd</c>,
/// <c>src</c> (an array of source names), and the format-2 keys <c>fat</c>, <c>part</c>, <c>out</c>, <c>lp</c>, <c>lt</c>.
/// Example: <c>{"kind":"day","q":"Hq","rk":"MarketSales","day":"2026-12-10","n":6,"units":9,"min":1500,"med":1600,"max":1900,"fat":"2026-12-11T12:00:00.0000000Z","part":true,"out":2,"lp":1700,"lt":"2026-12-10T20:00:00.0000000Z"}</c>.</para>
/// <para>A line that is not an object, has an unknown <c>kind</c>, lacks a required field, has a field of the wrong type,
/// or names an unknown quality, source or rollup kind is skipped and counted. Blank lines are ignored and not counted.
/// Unknown extra fields are ignored. Decoding never throws.</para>
/// </remarks>
public static class HistoryCodec
{
    /// <summary>The newest format number this build reads (1 and 2). It writes the lowest format that fits a file's lines.</summary>
    public const int CurrentFormat = 2;

    private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

    /// <summary>Builds the whole file text for one item: the header, then one line per entry, each ending in a newline.</summary>
    /// <param name="scope">The scope written in the header.</param>
    /// <param name="itemId">The item written in the header.</param>
    /// <param name="lines">The lines to write; each line's own scope and item are not written, the header's apply.</param>
    /// <returns>The file text.</returns>
    public static string Encode(MarketScope scope, uint itemId, IReadOnlyList<HistoryLine> lines)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(Write(w =>
        {
            w.WriteStartObject();
            w.WriteNumber("format", RequiredFormat(lines));
            w.WriteNumber("itemId", itemId);
            w.WriteStartObject("scope");
            w.WriteString("kind", scope.Kind.ToString());
            w.WriteString("name", scope.Name);
            w.WriteEndObject();
            w.WriteEndObject();
        })).Append('\n');
        foreach (var line in lines)
        {
            sb.Append(Write(w => WriteLine(w, line))).Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>The lowest format number that can hold these lines: 1 unless a line uses a format-2 feature, then 2.</summary>
    /// <param name="lines">The lines that would be written.</param>
    /// <returns>1 or 2.</returns>
    public static int RequiredFormat(IReadOnlyList<HistoryLine> lines) => lines.Any(NeedsFormat2) ? 2 : 1;

    private static bool NeedsFormat2(HistoryLine line) => line switch
    {
        SnapLine s => s.Snapshot.Source == SnapshotSource.UniversalisListings,
        SaleLine s => s.Sale.Source != SaleSource.InGame,
        DayLine { Rollup: var r } =>
            r.Kind == RollupKind.MarketSales
            || r.FetchedAt is not null
            || r.IsPartialDay
            || r.OutliersExcluded > 0
            || r.LastSalePrice is not null
            || r.LastSaleAt is not null
            || r.Sources.Contains(SnapshotSource.UniversalisListings),
        _ => false,
    };

    /// <summary>Reads a whole file's text without throwing, knowing every format up to <see cref="CurrentFormat"/>.</summary>
    /// <param name="text">The file text.</param>
    /// <returns>The lines that could be read, and a report of the header status and skipped-line count.</returns>
    public static HistoryReadResult Decode(string text) => Decode(text, CurrentFormat);

    /// <summary>
    /// Reads a whole file's text without throwing, as a build that knows formats only up to <paramref name="knownFormat"/>
    /// would. Used to prove the older-build behaviour offline: a header above <paramref name="knownFormat"/> is
    /// <see cref="HistoryReadStatus.NewerFormat"/> and nothing else is read.
    /// </summary>
    /// <param name="text">The file text.</param>
    /// <param name="knownFormat">The newest format the simulated reader knows.</param>
    /// <returns>The lines that could be read, and a report of the header status and skipped-line count.</returns>
    public static HistoryReadResult Decode(string text, int knownFormat)
    {
        var rows = text.Split('\n');
        var header = ReadHeader(rows[0].TrimEnd('\r'), knownFormat);
        if (header.Report.Status != HistoryReadStatus.Ok)
        {
            return header;
        }

        var scope = header.Scope!.Value;
        var itemId = header.ItemId!.Value;
        var lines = new List<HistoryLine>();
        var skipped = 0;
        for (var i = 1; i < rows.Length; i++)
        {
            var row = rows[i].TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(row))
            {
                continue;
            }

            var line = ReadLine(row, scope, itemId);
            if (line is null)
            {
                skipped++;
            }
            else
            {
                lines.Add(line);
            }
        }

        return new HistoryReadResult(lines, new HistoryReadReport(HistoryReadStatus.Ok, skipped, header.Report.FoundFormat), scope, itemId);
    }

    private static HistoryReadResult Unreadable(int? format = null) =>
        new(Array.Empty<HistoryLine>(), new HistoryReadReport(HistoryReadStatus.HeaderUnreadable, 0, format), null, null);

    private static HistoryReadResult ReadHeader(string row, int knownFormat)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(row);
            var root = doc.RootElement;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Object
                || !root.TryGetProperty("format", out var f)
                || f.ValueKind != System.Text.Json.JsonValueKind.Number
                || !f.TryGetInt32(out var format)
                || format < 1)
            {
                return Unreadable();
            }

            if (format > knownFormat)
            {
                return new HistoryReadResult(Array.Empty<HistoryLine>(), new HistoryReadReport(HistoryReadStatus.NewerFormat, 0, format), null, null);
            }

            if (!root.TryGetProperty("itemId", out var id)
                || id.ValueKind != System.Text.Json.JsonValueKind.Number
                || !id.TryGetUInt32(out var itemId)
                || !root.TryGetProperty("scope", out var sc)
                || sc.ValueKind != System.Text.Json.JsonValueKind.Object
                || !TryEnum(Str(sc, "kind"), out ScopeKind kind)
                || Str(sc, "name") is not { } name)
            {
                return Unreadable(format);
            }

            return new HistoryReadResult(Array.Empty<HistoryLine>(), new HistoryReadReport(HistoryReadStatus.Ok, 0, format), new MarketScope(kind, name), itemId);
        }
        catch (System.Text.Json.JsonException)
        {
            return Unreadable();
        }
    }

    private static HistoryLine? ReadLine(string row, MarketScope scope, uint itemId)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(row);
            var o = doc.RootElement;
            if (o.ValueKind != System.Text.Json.JsonValueKind.Object || !TryEnum(Str(o, "q"), out Quality q))
            {
                return null;
            }

            switch (Str(o, "kind"))
            {
                case "snap":
                    return ReadSnap(o, scope, itemId, q);
                case "sale":
                    return ReadSale(o, scope, itemId, q);
                case "day":
                    return ReadDay(o, q);
                default:
                    return null;
            }
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static HistoryLine? ReadSnap(System.Text.Json.JsonElement o, MarketScope scope, uint itemId, Quality q)
    {
        if (!TryEnum(Str(o, "src"), out SnapshotSource src)
            || Time(o, "at") is not { } at
            || !Opt(o, "dt", Time, out var dt)
            || !Opt(o, "min", Lng, out var min)
            || !Opt(o, "minDc", Lng, out var minDc)
            || !Opt(o, "minRg", Lng, out var minRg)
            || !Opt(o, "avg", Dbl, out var avg)
            || !Opt(o, "spd", Dbl, out var spd)
            || !Opt(o, "n", Int, out var n)
            || !Opt(o, "dtStandIn", Bool, out var standIn)
            || !Opt(o, "minDcW", UInt, out var minDcWorld)
            || !Opt(o, "minRgW", UInt, out var minRgWorld)
            || !Opt(o, "minReach", Lng, out var minReach)
            || !Opt(o, "minReachW", UInt, out var minReachWorld)
            || !Opt(o, "minDcT", Time, out var minDcTime)
            || !Opt(o, "minRgT", Time, out var minRgTime)
            || !Opt(o, "minReachT", Time, out var minReachTime))
        {
            return null;
        }

        return new SnapLine(new PriceSnapshot(new PriceKey(scope, itemId, q), src, at, dt, min, minDc, minRg, avg, spd, n)
        {
            DataTimeIsStandIn = standIn ?? false,
            MinListingDataCenterWorldId = minDcWorld,
            MinListingRegionWorldId = minRgWorld,
            MinListingReach = minReach,
            MinListingReachWorldId = minReachWorld,
            MinListingDataCenterDataTime = minDcTime,
            MinListingRegionDataTime = minRgTime,
            MinListingReachDataTime = minReachTime,
        });
    }

    private static HistoryLine? ReadSale(System.Text.Json.JsonElement o, MarketScope scope, uint itemId, Quality q)
    {
        if (Time(o, "at") is not { } at
            || Lng(o, "price") is not { } price
            || Int(o, "qty") is not { } qty
            || Time(o, "cap") is not { } cap)
        {
            return null;
        }

        var source = SaleSource.InGame;
        if (o.TryGetProperty("src", out var sp) && sp.ValueKind != System.Text.Json.JsonValueKind.Null
            && (sp.ValueKind != System.Text.Json.JsonValueKind.String || !TryEnum(sp.GetString(), out source)))
        {
            return null;
        }

        return new SaleLine(new SaleRecord(itemId, q, scope, at, price, qty, cap) { Source = source });
    }

    private static HistoryLine? ReadDay(System.Text.Json.JsonElement o, Quality q)
    {
        if (!TryEnum(Str(o, "rk"), out RollupKind rk)
            || !DateOnly.TryParseExact(Str(o, "day"), "yyyy-MM-dd", Inv, System.Globalization.DateTimeStyles.None, out var day)
            || Int(o, "n") is not { } n
            || Lng(o, "min") is not { } min
            || Lng(o, "med") is not { } med
            || Lng(o, "max") is not { } max
            || !Opt(o, "units", Int, out var units)
            || !Opt(o, "spd", Dbl, out var spd)
            || !Opt(o, "fat", Time, out var fetchedAt)
            || !Opt(o, "part", Bool, out var partial)
            || !Opt(o, "out", Int, out var outliers)
            || !Opt(o, "lp", Lng, out var lastPrice)
            || !Opt(o, "lt", Time, out var lastAt))
        {
            return null;
        }

        var sources = new List<SnapshotSource>();
        if (o.TryGetProperty("src", out var arr) && arr.ValueKind != System.Text.Json.JsonValueKind.Null)
        {
            if (arr.ValueKind != System.Text.Json.JsonValueKind.Array)
            {
                return null;
            }

            foreach (var e in arr.EnumerateArray())
            {
                if (e.ValueKind != System.Text.Json.JsonValueKind.String || !TryEnum(e.GetString(), out SnapshotSource s))
                {
                    return null;
                }

                sources.Add(s);
            }
        }

        return new DayLine(new DayRollup(rk, q, day, n, units, min, med, max, spd, sources)
        {
            FetchedAt = fetchedAt,
            IsPartialDay = partial ?? false,
            OutliersExcluded = outliers ?? 0,
            LastSalePrice = lastPrice,
            LastSaleAt = lastAt,
        });
    }

    private static bool? Bool(System.Text.Json.JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False
            ? p.GetBoolean()
            : null;

    private static bool TryEnum<T>(string? s, out T value)
        where T : struct, Enum
    {
        value = default;
        return !string.IsNullOrEmpty(s) && char.IsLetter(s[0]) && Enum.TryParse(s, true, out value) && Enum.IsDefined(value);
    }

    private static string? Str(System.Text.Json.JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.String ? p.GetString() : null;

    private static long? Lng(System.Text.Json.JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Number && p.TryGetInt64(out var v) ? v : null;

    private static int? Int(System.Text.Json.JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Number && p.TryGetInt32(out var v) ? v : null;

    private static uint? UInt(System.Text.Json.JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Number && p.TryGetUInt32(out var v) ? v : null;

    private static double? Dbl(System.Text.Json.JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Number && p.TryGetDouble(out var v) ? v : null;

    private static DateTimeOffset? Time(System.Text.Json.JsonElement o, string name) =>
        Str(o, name) is { } s
        && DateTimeOffset.TryParse(s, Inv, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var v)
            ? v
            : null;

    /// <summary>Reads an optional field: absent or null gives null and true; present with the wrong type gives false.</summary>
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

    private static string Write(Action<System.Text.Json.Utf8JsonWriter> body)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new System.Text.Json.Utf8JsonWriter(buffer))
        {
            body(w);
        }

        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static string T(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", Inv);

    private static void WriteLine(System.Text.Json.Utf8JsonWriter w, HistoryLine line)
    {
        w.WriteStartObject();
        switch (line)
        {
            case SnapLine { Snapshot: var s }:
                w.WriteString("kind", "snap");
                w.WriteString("q", s.Key.Quality.ToString());
                w.WriteString("src", s.Source.ToString());
                w.WriteString("at", T(s.CapturedAt));
                if (s.DataTime is { } dt) { w.WriteString("dt", T(dt)); }
                if (s.DataTimeIsStandIn) { w.WriteBoolean("dtStandIn", true); }
                if (s.MinListing is { } a) { w.WriteNumber("min", a); }
                if (s.MinListingDataCenter is { } b) { w.WriteNumber("minDc", b); }
                if (s.MinListingRegion is { } c) { w.WriteNumber("minRg", c); }
                if (s.MinListingDataCenterWorldId is { } bw) { w.WriteNumber("minDcW", bw); }
                if (s.MinListingRegionWorldId is { } cw) { w.WriteNumber("minRgW", cw); }
                if (s.MinListingReach is { } rc) { w.WriteNumber("minReach", rc); }
                if (s.MinListingReachWorldId is { } rw) { w.WriteNumber("minReachW", rw); }
                if (s.MinListingDataCenterDataTime is { } dct) { w.WriteString("minDcT", T(dct)); }
                if (s.MinListingRegionDataTime is { } rgt) { w.WriteString("minRgT", T(rgt)); }
                if (s.MinListingReachDataTime is { } rct) { w.WriteString("minReachT", T(rct)); }
                if (s.AverageSale is { } d) { w.WriteNumber("avg", d); }
                if (s.SalesPerDay is { } e) { w.WriteNumber("spd", e); }
                if (s.ListingCount is { } n) { w.WriteNumber("n", n); }
                break;
            case SaleLine { Sale: var s }:
                w.WriteString("kind", "sale");
                w.WriteString("q", s.Quality.ToString());
                w.WriteString("at", T(s.SoldAt));
                w.WriteNumber("price", s.UnitPrice);
                w.WriteNumber("qty", s.Quantity);
                w.WriteString("cap", T(s.CapturedAt));
                if (s.Source != SaleSource.InGame) { w.WriteString("src", s.Source.ToString()); }
                break;
            case DayLine { Rollup: var r }:
                w.WriteString("kind", "day");
                w.WriteString("q", r.Quality.ToString());
                w.WriteString("rk", r.Kind.ToString());
                w.WriteString("day", r.Day.ToString("yyyy-MM-dd", Inv));
                w.WriteNumber("n", r.Count);
                if (r.Units is { } u) { w.WriteNumber("units", u); }
                w.WriteNumber("min", r.Min);
                w.WriteNumber("med", r.Median);
                w.WriteNumber("max", r.Max);
                if (r.LatestSalesPerDay is { } spd) { w.WriteNumber("spd", spd); }
                if (r.Sources.Count > 0)
                {
                    w.WriteStartArray("src");
                    foreach (var src in r.Sources)
                    {
                        w.WriteStringValue(src.ToString());
                    }

                    w.WriteEndArray();
                }

                if (r.FetchedAt is { } fat) { w.WriteString("fat", T(fat)); }
                if (r.IsPartialDay) { w.WriteBoolean("part", true); }
                if (r.OutliersExcluded > 0) { w.WriteNumber("out", r.OutliersExcluded); }
                if (r.LastSalePrice is { } lp) { w.WriteNumber("lp", lp); }
                if (r.LastSaleAt is { } lt) { w.WriteString("lt", T(lt)); }
                break;
        }

        w.WriteEndObject();
    }
}
