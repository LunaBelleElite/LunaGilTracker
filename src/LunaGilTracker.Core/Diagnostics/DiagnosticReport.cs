using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Accounting;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Evidence;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Retainers;
using LunaGilTracker.Core.Ledger.Storage;
using LunaGilTracker.Core.Ledger.Views;
using LunaGilTracker.Core.Settings;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui;

namespace LunaGilTracker.Core.Diagnostics;

/// <summary>What the plugin could read for one character. A null part could not be read; say why in <see cref="LoadErrors"/>.</summary>
/// <param name="Character">The character.</param>
/// <param name="LoggedIn">True for the character logged in now.</param>
/// <param name="Ledger">The ledger as loaded, or null.</param>
/// <param name="Retainers">The saved retainer records, or null.</param>
/// <param name="Readings">The gil readings, oldest first, or null.</param>
/// <param name="LoadErrors">Plain lines saying what could not be read; they are scrubbed like every other text.</param>
public sealed record DiagnosticCharacterData(
    CharacterKey Character,
    bool LoggedIn,
    LedgerLoad? Ledger,
    IReadOnlyList<RetainerSnapshot>? Retainers,
    IReadOnlyList<GilSnapshot>? Readings,
    IReadOnlyList<string>? LoadErrors);

/// <summary>Everything the report is built from. The plugin gathers it; nothing here touches a file.</summary>
public sealed record DiagnosticReportInput
{
    /// <summary>The plugin's version.</summary>
    public required string PluginVersion { get; init; }

    /// <summary>When the report was made, in local time with its offset.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>More header lines (label and value), such as the host's version and the operating system. Both are scrubbed.</summary>
    public IReadOnlyList<KeyValuePair<string, string?>> Environment { get; init; } = Array.Empty<KeyValuePair<string, string?>>();

    /// <summary>The player's own note, or null.</summary>
    public string? Note { get; init; }

    /// <summary>The tracker settings, or null when they could not be read.</summary>
    public TrackerSettings? Tracker { get; init; }

    /// <summary>The ledger settings, or null.</summary>
    public LedgerSettings? Ledger { get; init; }

    /// <summary>The theme settings, or null.</summary>
    public ThemeSettings? Theme { get; init; }

    /// <summary>How many characters have remembered graph choices (only the count; the keys hold names), or null.</summary>
    public int? GilViewPrefsCount { get; init; }

    /// <summary>The watch list's item ids, or null.</summary>
    public IReadOnlyList<uint>? WatchItemIds { get; init; }

    /// <summary>The characters, in the order the plugin found them; the logged-in one is put first in the report.</summary>
    public IReadOnlyList<DiagnosticCharacterData> Characters { get; init; } = Array.Empty<DiagnosticCharacterData>();

    /// <summary>The plugin's recent log lines, oldest first, or null.</summary>
    public IReadOnlyList<string>? LogLines { get; init; }

    /// <summary>Why the log lines could not be read, or null.</summary>
    public string? LogError { get; init; }

    /// <summary>The computer's user name, replaced wherever it appears.</summary>
    public string? UserName { get; init; }

    /// <summary>Folders replaced by a label wherever they appear.</summary>
    public IReadOnlyList<DiagnosticPath> Paths { get; init; } = Array.Empty<DiagnosticPath>();

    /// <summary>
    /// More character names to replace, numbered after the report's characters: the unescaped name of every ledger folder and the
    /// known-names file. A name already among the report's characters is skipped. Never printed.
    /// </summary>
    public IReadOnlyList<string>? KnownCharacterNames { get; init; }

    /// <summary>
    /// More retainer names to replace, numbered after the records and the names in Adjustment reasons: the game's retainer roster
    /// and the known-names file. A name already known is skipped. Never printed.
    /// </summary>
    public IReadOnlyList<string>? KnownRetainerNames { get; init; }

    /// <summary>The message rows' evidence counters, or null when not available.</summary>
    public IReadOnlyList<RowEvidenceSummary>? Evidence { get; init; }

    /// <summary>How many lines the discovery log holds, or null when not available.</summary>
    public int? DiscoveryCount { get; init; }

    /// <summary>
    /// The settings as label and raw value, copied by <see cref="DiagnosticReport.CaptureSettings"/> (values are scrubbed when the
    /// report is built). When set, it is used instead of <see cref="Tracker"/>, <see cref="Ledger"/> and <see cref="Theme"/>.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, string?>>? SettingLines { get; init; }
}

/// <summary>
/// Builds the diagnostic report: one plain text file in readable sections. Pure. Every piece of text that came from outside
/// (log lines, the note, load problems, setting values, header values) goes through <see cref="DiagnosticScrubber"/>; entry
/// rows carry only numbers and fixed words, never an entry's free text, a retainer's name or the game's retainer id. A section
/// that fails to build says so and the rest is still written. Every section has its own byte cap and ends with an
/// "N more line(s) left out" line when it is cut; the log section takes the bytes left, trimmed from its oldest line, so the
/// whole report stays within <see cref="MaxBytes"/> (OI-132, 2026-12-12; was: only the log was trimmed).
/// </summary>
public static class DiagnosticReport
{
    /// <summary>The longest player note kept, in characters.</summary>
    public const int MaxNoteChars = 2000;

    /// <summary>How many recent ledger entries are listed.</summary>
    public const int MaxEntries = 300;

    /// <summary>How many recent gil readings are listed.</summary>
    public const int MaxReadings = 100;

    // OI-131 (2026-12-12): the log section no longer stops at a fixed 2000 lines (MaxLogLines = 2000 was removed); it takes as
    // many of the newest lines as the bytes left allow.

    /// <summary>The longest log line kept, in characters; a longer one is cut.</summary>
    public const int MaxLogLineChars = 2000;

    /// <summary>The report's size limit in UTF-8 bytes.</summary>
    public const int MaxBytes = 1_000_000;

    private const int MaxWatchIds = 500;
    private const string Footer = "## End of report\n";

    // Each section's byte cap. Together about 600 KB, so the log section always keeps about 390 KB of MaxBytes.
    private const int SmallCap = 16 * 1024;
    private const int MediumCap = 32 * 1024;
    private const int SummaryCap = 64 * 1024;
    private const int ListCap = 192 * 1024;

    // The most retainer records of one character whose repeat marks and total are worked out (the check is quadratic).
    private const int MaxRepeatCheck = 2000;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Builds the report text.</summary>
    /// <param name="input">What to report.</param>
    /// <returns>The text, lines ending in <c>\n</c>.</returns>
    public static string Build(DiagnosticReportInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var chars = (input.Characters ?? Array.Empty<DiagnosticCharacterData>())
            .Where(c => c is not null)
            .Select((c, i) => (c, i))
            .OrderBy(x => x.c.LoggedIn ? 0 : 1)
            .ThenBy(x => x.i)
            .Select(x => x.c)
            .ToArray();
        var retainers = NumberRetainers(chars);
        var scrubber = new DiagnosticScrubber(new DiagnosticPrivacy(
            CharacterNames(chars, input.KnownCharacterNames),
            RetainerNames(chars, retainers, input.KnownRetainerNames),
            input.UserName,
            input.Paths ?? Array.Empty<DiagnosticPath>()));

        var sb = new StringBuilder(64 * 1024);
        sb.Append("LunaGilTracker diagnostic report\n");
        sb.Append("Made by the plugin on this computer. Nothing was sent anywhere.\n");
        // OI-137 (2026-12-12): was "Character, retainer and computer user names are replaced. Read it before you share it."
        sb.Append("Names the plugin knows are replaced; check for any other names before you share it.\n");
        sb.Append('\n');

        Section(sb, "Header", s => Header(s, input, scrubber), SmallCap);
        Section(sb, "Player note", s => Note(s, input, scrubber), SmallCap);
        Section(sb, "Settings", s => SettingsSection(s, input, scrubber), MediumCap);
        Section(sb, "Data summary", s => Summary(s, chars, scrubber), SummaryCap);
        Section(sb, "Gil audit", s => Audit(s, chars), MediumCap);
        Section(sb, "Row evidence", s => Evidence(s, input, scrubber), MediumCap);
        Section(sb, "Recent ledger entries", s => Entries(s, chars), ListCap, EntriesHeading(chars));
        Section(sb, "Retainers", s => Retainers(s, chars, retainers, input.CreatedAt), ListCap);
        Section(sb, "Recent gil readings", s => Readings(s, chars), SmallCap, ReadingsHeading(chars));
        LogSection(sb, input, scrubber);
        sb.Append(Footer);
        return sb.ToString();
    }

    /// <summary>
    /// The input with the settings copied into plain label and value lines (<see cref="DiagnosticReportInput.SettingLines"/>) and
    /// the live settings objects dropped, so the report can be built on another thread while the settings window changes them
    /// (OI-134, 2026-12-12). Values are copied as written; they are scrubbed when the report is built.
    /// </summary>
    /// <param name="input">The input, read on the thread that owns the settings.</param>
    /// <returns>A copy safe to hand to another thread.</returns>
    public static DiagnosticReportInput CaptureSettings(DiagnosticReportInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input with
        {
            SettingLines = RawSettingLines(input),
            Tracker = null,
            Ledger = null,
            Theme = null,
            WatchItemIds = input.WatchItemIds?.ToArray(),
            Evidence = input.Evidence?.ToArray(),
        };
    }

    // The report's characters, then every other known character name not already among them (any case), without a world.
    private static IReadOnlyList<CharacterKey> CharacterNames(IReadOnlyList<DiagnosticCharacterData> chars, IReadOnlyList<string>? known)
    {
        var list = chars.Select(c => c.Character).ToList();
        var names = new HashSet<string>(list.Select(k => (k.Name ?? string.Empty).Trim()), StringComparer.OrdinalIgnoreCase);
        foreach (var raw in known ?? Array.Empty<string>())
        {
            var name = raw?.Trim();
            if (!string.IsNullOrEmpty(name) && names.Add(name))
            {
                list.Add(new CharacterKey(name, string.Empty));
            }
        }

        return list;
    }

    // The records' names in report order (a nameless record keeps its number), then the names in each character's Adjustment
    // reasons and on its entries, then the other known names; each name only once (any case).
    private static IReadOnlyList<string?> RetainerNames(
        IReadOnlyList<DiagnosticCharacterData> chars, IReadOnlyList<NumberedRetainer> records, IReadOnlyList<string>? known)
    {
        var list = records.Select(r => r.Snapshot.RetainerName).ToList();
        var names = new HashSet<string>(list.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim()), StringComparer.OrdinalIgnoreCase);
        void Add(string? raw)
        {
            var name = raw?.Trim();
            if (!string.IsNullOrEmpty(name) && names.Add(name))
            {
                list.Add(name);
            }
        }

        foreach (var c in chars)
        {
            try
            {
                foreach (var e in c.Ledger?.Revisions ?? Array.Empty<LedgerEntry>())
                {
                    if (e is not null && e.Kind == LedgerKind.Adjustment)
                    {
                        Add(DiagnosticNames.RetainerFromReason(e.Reason));
                    }

                    Add(e?.Retainer?.Name); // 2026-12-28 (ledger format 5)
                }
            }
            catch (Exception)
            {
                // A ledger that cannot be walked gives no names; its own section reports the failure.
            }
        }

        foreach (var name in known ?? Array.Empty<string>())
        {
            Add(name);
        }

        return list;
    }

    /// <summary>The player's note as kept: line ends made <c>\n</c>, outer spaces trimmed, cut to <see cref="MaxNoteChars"/> without splitting a character pair.</summary>
    /// <param name="note">The note; null reads as empty.</param>
    /// <returns>The kept note.</returns>
    public static string TrimNote(string? note)
    {
        if (string.IsNullOrEmpty(note))
        {
            return string.Empty;
        }

        var s = note.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
        if (s.Length <= MaxNoteChars)
        {
            return s;
        }

        var cut = MaxNoteChars;
        if (char.IsHighSurrogate(s[cut - 1]))
        {
            cut--;
        }

        return s[..cut];
    }

    /// <summary>The report's file name: <c>lgt-report-yyyyMMdd-HHmmss.txt</c> from the local time, with <c>-N</c> added for attempt N above 1 so an earlier report is never overwritten.</summary>
    /// <param name="createdAt">When the report was made (local time).</param>
    /// <param name="attempt">1 for the first name tried, 2 and up when that name is taken.</param>
    /// <returns>The file name.</returns>
    public static string FileName(DateTimeOffset createdAt, int attempt)
    {
        var stem = "lgt-report-" + createdAt.ToString("yyyyMMdd-HHmmss", Inv);
        return attempt > 1 ? stem + "-" + attempt.ToString(Inv) + ".txt" : stem + ".txt";
    }

    private sealed record NumberedRetainer(int Number, int CharacterIndex, RetainerSnapshot Snapshot);

    private static List<NumberedRetainer> NumberRetainers(IReadOnlyList<DiagnosticCharacterData> chars)
    {
        var list = new List<NumberedRetainer>();
        for (var c = 0; c < chars.Count; c++)
        {
            try
            {
                var snaps = (chars[c].Retainers ?? Array.Empty<RetainerSnapshot>())
                    .Where(r => r is not null)
                    .OrderBy(r => r.LastSeen)
                    .ThenBy(r => r.RetainerKey)
                    .ToArray();
                foreach (var r in snaps)
                {
                    list.Add(new NumberedRetainer(list.Count + 1, c, r));
                }
            }
            catch (Exception)
            {
                // The Retainers section reports the failure for this character; its names could not be read either.
            }
        }

        return list;
    }

    private static void Section(StringBuilder sb, string name, Action<StringBuilder> body, int cap, string? heading = null)
    {
        sb.Append("## ").Append(heading ?? name).Append('\n');
        var part = new StringBuilder();
        try
        {
            body(part);
            AppendCapped(sb, part.ToString(), cap);
        }
        catch (Exception ex)
        {
            sb.Append(Failed(ex)).Append('\n');
        }

        sb.Append('\n');
    }

    // The section's lines while they fit in its cap; the rest are counted in one closing line.
    private static void AppendCapped(StringBuilder sb, string part, int cap)
    {
        if (Encoding.UTF8.GetByteCount(part) <= cap)
        {
            sb.Append(part);
            return;
        }

        var lines = part.Split('\n');
        var total = lines.Length - (lines[^1].Length == 0 ? 1 : 0);
        var budget = cap - 100; // room for the closing line
        var kept = 0;
        while (kept < total)
        {
            var bytes = Encoding.UTF8.GetByteCount(lines[kept]) + 1;
            if (bytes > budget)
            {
                break;
            }

            sb.Append(lines[kept]).Append('\n');
            budget -= bytes;
            kept++;
        }

        sb.Append('(').Append((total - kept).ToString(Inv)).Append(" more line(s) left out to keep the report small)\n");
    }

    private static string Failed(Exception ex) =>
        "This section could not be built (" + ex.GetType().Name + "). The rest of the report is still written.";

    private static string Label(int index, DiagnosticCharacterData c) =>
        "Character " + (index + 1).ToString(Inv) + " (" + (c.Character.HomeWorld ?? string.Empty).Trim() + ")";

    private static string Short(int index) => "C" + (index + 1).ToString(Inv);

    private static string Time(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Inv);

    private static string Opt<T>(T? value)
        where T : struct => value is null ? "-" : Convert.ToString(value.Value, Inv) ?? "-";

    private static void Header(StringBuilder s, DiagnosticReportInput input, DiagnosticScrubber scrub)
    {
        s.Append("Plugin version: ").Append(scrub.Scrub(input.PluginVersion)).Append('\n');
        s.Append("Created (UTC): ").Append(Time(input.CreatedAt)).Append('\n');
        var offset = input.CreatedAt.Offset;
        s.Append("Local offset: ").Append(offset < TimeSpan.Zero ? "-" : "+").Append(offset.Duration().ToString(@"hh\:mm", Inv)).Append('\n');
        foreach (var pair in input.Environment ?? Array.Empty<KeyValuePair<string, string?>>())
        {
            s.Append(scrub.Scrub(pair.Key)).Append(": ").Append(string.IsNullOrWhiteSpace(pair.Value) ? "(not available)" : scrub.Scrub(pair.Value)).Append('\n');
        }
    }

    private static void Note(StringBuilder s, DiagnosticReportInput input, DiagnosticScrubber scrub)
    {
        // OI-130 (2026-12-12; was: cut first, then scrubbed, so a name across the cut left a fragment): scrubbed, then cut.
        var note = TrimNote(scrub.Scrub(input.Note));
        s.Append(note.Length == 0 ? "(none)" : note).Append('\n');
    }

    private static void SettingsSection(StringBuilder s, DiagnosticReportInput input, DiagnosticScrubber scrub)
    {
        foreach (var line in input.SettingLines ?? RawSettingLines(input))
        {
            s.Append(line.Key).Append(" = ").Append(scrub.Scrub(line.Value)).Append('\n');
        }

        s.Append("gil graph choices = ")
            .Append(input.GilViewPrefsCount is { } n ? n.ToString(Inv) + " character(s)" : "(not available)").Append('\n');
        if (input.WatchItemIds is null)
        {
            s.Append("watch list = (not available)\n");
        }
        else
        {
            var ids = input.WatchItemIds;
            s.Append("watch list = ").Append(ids.Count.ToString(Inv)).Append(" item(s)");
            if (ids.Count > 0)
            {
                s.Append(": ").Append(string.Join(", ", ids.Take(MaxWatchIds).Select(i => i.ToString(Inv))));
                if (ids.Count > MaxWatchIds)
                {
                    s.Append(", ...");
                }
            }

            s.Append('\n');
        }
    }

    // Every public property of the three settings objects as "prefix.Name" and its value as text, not yet scrubbed.
    private static List<KeyValuePair<string, string?>> RawSettingLines(DiagnosticReportInput input)
    {
        var lines = new List<KeyValuePair<string, string?>>();
        Properties(lines, "tracker", input.Tracker);
        Properties(lines, "ledger", input.Ledger);
        Properties(lines, "theme", input.Theme);
        return lines;
    }

    private static void Properties(List<KeyValuePair<string, string?>> lines, string prefix, object? settings)
    {
        if (settings is null)
        {
            lines.Add(new KeyValuePair<string, string?>(prefix, "(not available)"));
            return;
        }

        foreach (var p in settings.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0 || !p.CanRead)
            {
                continue;
            }

            string? text;
            try
            {
                text = Value(p.GetValue(settings));
            }
            catch (Exception ex)
            {
                text = "(could not be read: " + ex.GetType().Name + ")";
            }

            lines.Add(new KeyValuePair<string, string?>(prefix + "." + p.Name, text));
        }
    }

    private static string? Value(object? value) => value switch
    {
        null => "-",
        string str => str.Length == 0 ? "(empty)" : str,
        TimeSpan t => t.ToString("c", Inv),
        ICollection c => c.Count.ToString(Inv) + " item(s)",
        IEnumerable => "(a list)",
        IFormattable f => f.ToString(null, Inv),
        _ => value.ToString(),
    };

    private static void Evidence(StringBuilder s, DiagnosticReportInput input, DiagnosticScrubber scrub)
    {
        var rows = input.Evidence;
        if (rows is null)
        {
            s.Append("row evidence: (not available)\n");
        }
        else if (rows.Count == 0)
        {
            s.Append("row evidence: (none)\n");
        }
        else
        {
            foreach (var r in rows.Where(r => r is not null).OrderBy(r => r.LogMessageId))
            {
                s.Append("msg=").Append(r.LogMessageId.ToString(Inv))
                    .Append(" exact=").Append(r.ExactCount.ToString(Inv))
                    .Append(" of=").Append(r.TotalCount.ToString(Inv))
                    .Append(" verified=").Append(r.Verified ? "True" : "False")
                    .Append(" status=").Append(scrub.Scrub(r.StatusText)).Append('\n');
            }
        }

        s.Append("discovery candidates: ").Append(input.DiscoveryCount is { } n ? n.ToString(Inv) : "(not available)").Append('\n');
    }

    private static void Summary(StringBuilder s, IReadOnlyList<DiagnosticCharacterData> chars, DiagnosticScrubber scrub)
    {
        if (chars.Count == 0)
        {
            s.Append("(no characters found)\n");
            return;
        }

        for (var i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            s.Append(Label(i, c)).Append(c.LoggedIn ? ", logged in" : string.Empty).Append('\n');
            try
            {
                SummaryOf(s, c, scrub);
            }
            catch (Exception ex)
            {
                s.Append("  ").Append(Failed(ex)).Append('\n');
            }

            foreach (var error in c.LoadErrors ?? Array.Empty<string>())
            {
                s.Append("  could not gather: ").Append(scrub.Scrub(error)).Append('\n');
            }
        }
    }

    private static void SummaryOf(StringBuilder s, DiagnosticCharacterData c, DiagnosticScrubber scrub)
    {
        if (c.Ledger is null)
        {
            s.Append("  ledger: not loaded\n");
        }
        else
        {
            var revisions = c.Ledger.Revisions.Where(r => r.Character.Equals(c.Character)).ToArray();
            var current = revisions.GroupBy(r => r.Id).Select(LedgerCurrentRevision.Of).ToArray();
            var live = current.Where(e => !e.Deleted).ToArray();
            s.Append("  ledger state: ").Append(c.Ledger.State.ToString()).Append('\n');
            s.Append("  revisions: ").Append(revisions.Length.ToString(Inv))
                .Append(", entries: ").Append(current.Length.ToString(Inv))
                .Append(" (live ").Append(live.Length.ToString(Inv))
                .Append(", deleted ").Append((current.Length - live.Length).ToString(Inv)).Append(")\n");
            var kinds = Enum.GetValues<LedgerKind>()
                .Select(k => (k, n: live.Count(e => e.Kind == k)))
                .Where(x => x.n > 0)
                .Select(x => x.k + " " + x.n.ToString(Inv))
                .ToArray();
            s.Append("  by kind (live): ").Append(kinds.Length == 0 ? "(none)" : string.Join(", ", kinds)).Append('\n');
            var months = LedgerCodec.EntryMonths(revisions).Values.Distinct(StringComparer.Ordinal).OrderBy(m => m, StringComparer.Ordinal).ToArray();
            s.Append("  months: ").Append(months.Length == 0 ? "(none)" : string.Join(", ", months)).Append('\n');
            var counted = live.Where(e => LedgerKinds.CountsAsMadeOrSpent(e.Kind) && e.GilDelta is not null).Select(e => e.GilDelta!.Value).ToArray();
            var made = Saturating.Sum(counted.Where(g => g > 0));
            var spent = Saturating.Sum(counted.Where(g => g < 0).Select(Saturating.Neg));
            s.Append("  gil (made and spent kinds): made ").Append(made.ToString(Inv))
                .Append(", spent ").Append(spent.ToString(Inv))
                .Append(", net ").Append(Saturating.Sub(made, spent).ToString(Inv)).Append('\n');
            var problems = c.Ledger.Problems ?? Array.Empty<string>();
            if (problems.Count == 0)
            {
                s.Append("  load problems: none\n");
            }
            else
            {
                s.Append("  load problems:\n");
                foreach (var p in problems)
                {
                    s.Append("    - ").Append(scrub.Scrub(p)).Append('\n');
                }
            }
        }

        s.Append("  retainer records: ").Append(c.Retainers is null ? "not loaded" : c.Retainers.Count.ToString(Inv))
            .Append(", gil readings: ").Append(c.Readings is null ? "not loaded" : c.Readings.Count.ToString(Inv)).Append('\n');
    }

    private static void Audit(StringBuilder s, IReadOnlyList<DiagnosticCharacterData> chars)
    {
        if (chars.Count == 0)
        {
            s.Append("(no characters found)\n");
            return;
        }

        for (var i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            s.Append(Label(i, c)).Append(": ");
            try
            {
                if (c.Ledger is null)
                {
                    s.Append("not worked out: the ledger was not loaded\n");
                    continue;
                }

                var result = GilAudit.Compute(c.Ledger.Revisions, c.Readings ?? Array.Empty<GilSnapshot>(), c.Character);
                s.Append(result.LineText).Append('\n');
                s.Append("  findings: ")
                    .Append(string.Join(", ", result.Findings.OrderBy(f => f.Key).Select(f => f.Key + " " + f.Value.ToString(Inv))))
                    .Append('\n');
            }
            catch (Exception ex)
            {
                s.Append(Failed(ex)).Append('\n');
            }
        }
    }

    private sealed record Row(int CharacterIndex, int Number, LedgerEntry Entry);

    private static (List<Row> Rows, List<string> Failures) CollectRows(IReadOnlyList<DiagnosticCharacterData> chars)
    {
        var rows = new List<Row>();
        var failures = new List<string>();
        for (var i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c.Ledger is null)
            {
                continue;
            }

            try
            {
                var revisions = c.Ledger.Revisions.Where(r => r.Character.Equals(c.Character)).ToArray();
                var numbers = EntryNumbers.Of(revisions, c.Character);
                rows.AddRange(revisions.GroupBy(r => r.Id).Select(LedgerCurrentRevision.Of)
                    .Select(e => new Row(i, numbers.TryGetValue(e.Id, out var n) ? n : 0, e)));
            }
            catch (Exception ex)
            {
                failures.Add(Failed(ex) + " (" + Label(i, c) + ")");
            }
        }

        return (rows, failures);
    }

    private static string EntriesHeading(IReadOnlyList<DiagnosticCharacterData> chars)
    {
        try
        {
            var total = CollectRows(chars).Rows.Count;
            return "Recent ledger entries (newest " + Math.Min(total, MaxEntries).ToString(Inv) + " of " + total.ToString(Inv) + ")";
        }
        catch (Exception)
        {
            return "Recent ledger entries";
        }
    }

    private static void Entries(StringBuilder s, IReadOnlyList<DiagnosticCharacterData> chars)
    {
        var (rows, failures) = CollectRows(chars);
        foreach (var f in failures)
        {
            s.Append(f).Append('\n');
        }

        if (rows.Count == 0)
        {
            s.Append("(none)\n");
            return;
        }

        s.Append("Columns: number, character, time (UTC), kind, label, gil (signed), venue, status, quantity, unit price, tax, item id, quality, source, game message id, confidence, gil reading time, notes, the retainer an entry came from (record key; ? when no record matches), links (kind:short id), item lines (item:quality:quantity), short id, revision. Free text is never included.\n");
        foreach (var r in rows.OrderByDescending(r => r.Entry.At).ThenByDescending(r => r.Number).Take(MaxEntries))
        {
            var e = r.Entry;
            var status = e.Deleted ? "deleted" : "ok";
            s.Append('#').Append(r.Number.ToString(Inv)).Append(' ').Append(Short(r.CharacterIndex))
                .Append(" at=").Append(Time(e.At))
                .Append(" kind=").Append(e.Kind.ToString())
                .Append(" label=").Append(Opt(e.Label))
                .Append(" gil=").Append(Opt(e.GilDelta))
                .Append(" venue=").Append(Opt(e.Venue))
                .Append(" status=").Append(status)
                .Append(" qty=").Append(e.Quantity.ToString(Inv))
                .Append(" unit=").Append(Opt(e.UnitPrice))
                .Append(" tax=").Append(Opt(e.Tax))
                .Append(" item=").Append(Opt(e.ItemId))
                .Append(" q=").Append(Opt(e.Quality))
                .Append(" source=").Append(e.Source.ToString())
                .Append(" msg=").Append(Opt(e.LogMessageId))
                .Append(" conf=").Append(e.Confidence.ToString())
                .Append(" gilAt=").Append(e.GilAt is { } g ? Time(g) : "-")
                .Append(" notes=").Append(e.Notes is { Count: > 0 } ? string.Join(",", e.Notes) : "-")
                .Append(" from=").Append(AdjustmentSource(e, chars[r.CharacterIndex].Retainers))
                .Append(" links=").Append(e.Links is { Count: > 0 } ? string.Join(",", e.Links.Where(l => l is not null).Select(l => l.Kind + ":" + EntryNumbers.ShortId(l.TargetId))) : "-")
                .Append(" items=").Append(e.Components is { Count: > 0 } ? string.Join(",", e.Components.Where(c => c is not null).Select(c => c.ItemId.ToString(Inv) + ":" + c.Quality + ":" + c.Quantity.ToString(Inv))) : "-")
                .Append(" id=").Append(EntryNumbers.ShortId(e.Id))
                .Append(" rev=").Append(e.Revision.ToString(Inv))
                .Append('\n');
        }
    }

    // The record an Adjustment came from, by its short key: the reason names the retainer ("Retainer: Name") or its game id
    // ("Retainer: #id"). "-" for any other entry or reason, "?" when no record matches. Never the name itself.
    // 2026-12-28 (ledger format 5): any entry that carries its retainer is traced by that first.
    private static string AdjustmentSource(LedgerEntry e, IReadOnlyList<RetainerSnapshot>? records)
    {
        if (e.Retainer is { } from)
        {
            var own = (records ?? Array.Empty<RetainerSnapshot>())
                .Where(r => r is not null && RetainerIdentity.Same(r.RetainerName, r.RetainerId, from.Name, from.Id))
                .OrderByDescending(r => r.LastSeen).FirstOrDefault();
            return own is null ? "?" : EntryNumbers.ShortId(own.RetainerKey);
        }

        if (e.Kind != LedgerKind.Adjustment || e.Reason is null || !e.Reason.StartsWith("Retainer: ", StringComparison.Ordinal))
        {
            return "-";
        }

        var snaps = (records ?? Array.Empty<RetainerSnapshot>()).Where(r => r is not null);
        var rest = e.Reason["Retainer: ".Length..].Trim();
        RetainerSnapshot? match;
        if (rest.StartsWith('#'))
        {
            match = ulong.TryParse(rest[1..], NumberStyles.None, Inv, out var id) && id > 0
                ? snaps.Where(r => r.RetainerId == id).OrderByDescending(r => r.LastSeen).FirstOrDefault()
                : null;
        }
        else
        {
            match = snaps.Where(r => string.Equals(r.RetainerName?.Trim(), rest, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.LastSeen).FirstOrDefault();
        }

        return match is null ? "?" : EntryNumbers.ShortId(match.RetainerKey);
    }

    // OI-131 (2026-12-12): first each character's retainer total and total wealth exactly as the front page works them out
    // (RetainerGilView.Total, which leaves repeats out, and WealthText.Line with the newest gil reading from BalanceSeries), then
    // every record with its short key (the form log lines use), whether its name and game id were read, and whether the view
    // hides it as a repeat. There is no separate "orphan" rule in the view; a repeat is the only record it hides. The repeat
    // check compares every record with every other, so past MaxRepeatCheck records (only a damaged or merged file has that
    // many) the totals and the hidden marks are not worked out and the section says so.
    private static void Retainers(StringBuilder s, IReadOnlyList<DiagnosticCharacterData> chars, IReadOnlyList<NumberedRetainer> retainers, DateTimeOffset now)
    {
        var repeatsOf = new Dictionary<int, HashSet<RetainerSnapshot>>();
        for (var i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c.Retainers is null)
            {
                continue;
            }

            try
            {
                var snaps = c.Retainers.Where(r => r is not null).ToArray();
                if (snaps.Length > MaxRepeatCheck)
                {
                    s.Append(Label(i, c)).Append(": retainer total not worked out: ").Append(snaps.Length.ToString(Inv))
                        .Append(" records is more than ").Append(MaxRepeatCheck.ToString(Inv)).Append('\n');
                    continue;
                }

                var repeats = new HashSet<RetainerSnapshot>(snaps.Where(r => RetainerGilView.IsRepeat(r, snaps)), ReferenceEqualityComparer.Instance);
                repeatsOf[i] = repeats;
                var hidden = repeats.Count;
                var total = RetainerGilView.Total(snaps);
                s.Append(Label(i, c)).Append(": retainer total=").Append(total.ToString(Inv))
                    .Append(" records=").Append(snaps.Length.ToString(Inv))
                    .Append(" shown=").Append((snaps.Length - hidden).ToString(Inv))
                    .Append(" hidden=").Append(hidden.ToString(Inv)).Append('\n');
                var own = BalanceSeries.Build(
                    c.Character, c.Readings ?? Array.Empty<GilSnapshot>(), c.Ledger?.Revisions ?? Array.Empty<LedgerEntry>(),
                    GilRange.Month, BucketPicker.Default(GilRange.Month), TimeZoneInfo.Utc, now).CurrentGil;
                s.Append(Label(i, c)).Append(": ")
                    .Append(own is { } gil ? WealthText.Line(gil, total, snaps.Length, snaps.Any(r => r.Gil is not null)) : "total wealth not shown (no gil reading yet)")
                    .Append('\n');
            }
            catch (Exception ex)
            {
                s.Append(Failed(ex)).Append(" (").Append(Label(i, c)).Append(" totals)\n");
            }
        }

        var any = false;
        for (var i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c.Retainers is null)
            {
                s.Append(Label(i, c)).Append(": retainer records not loaded\n");
                continue;
            }

            try
            {
                _ = c.Retainers.Count;
            }
            catch (Exception ex)
            {
                s.Append(Failed(ex)).Append(" (").Append(Label(i, c)).Append(")\n");
                continue;
            }

            var repeats = repeatsOf.GetValueOrDefault(i);
            foreach (var r in retainers.Where(r => r.CharacterIndex == i))
            {
                any = true;
                var snap = r.Snapshot;
                var listings = snap.Listings ?? Array.Empty<MarketSlot>();
                var hidden = repeats is null ? "not-checked" : repeats.Contains(snap) ? "repeat" : "no";

                s.Append("Retainer ").Append(r.Number.ToString(Inv)).Append(" (Character ").Append((i + 1).ToString(Inv)).Append("): gil=")
                    .Append(Opt(snap.Gil))
                    .Append(" lastSeen=").Append(Time(snap.LastSeen))
                    .Append(" unsure=").Append(snap.Unsure ? "True" : "False")
                    .Append(" key=").Append(EntryNumbers.ShortId(snap.RetainerKey))
                    .Append(" named=").Append(string.IsNullOrWhiteSpace(snap.RetainerName) ? "False" : "True")
                    .Append(" idRead=").Append(snap.RetainerId is > 0 ? "True" : "False")
                    .Append(" hidden=").Append(hidden)
                    .Append(" listings=").Append(listings.Count.ToString(Inv)).Append('\n');
                foreach (var slot in listings.Where(l => l is not null).OrderBy(l => l.Slot))
                {
                    long? price = snap.Prices is not null && snap.Prices.TryGetValue(slot.Slot, out var p) ? p : null;
                    s.Append("  slot ").Append(slot.Slot.ToString(Inv))
                        .Append(": item=").Append(slot.ItemId.ToString(Inv))
                        .Append(" q=").Append(slot.IsHq ? "Hq" : "Nq")
                        .Append(" qty=").Append(slot.Quantity.ToString(Inv))
                        .Append(" price=").Append(Opt(price)).Append('\n');
                }
            }
        }

        if (!any)
        {
            s.Append("(none)\n");
        }
    }

    private static IEnumerable<(int CharacterIndex, GilSnapshot Reading)> AllReadings(IReadOnlyList<DiagnosticCharacterData> chars)
    {
        for (var i = 0; i < chars.Count; i++)
        {
            foreach (var r in chars[i].Readings ?? Array.Empty<GilSnapshot>())
            {
                if (r is not null)
                {
                    yield return (i, r);
                }
            }
        }
    }

    private static string ReadingsHeading(IReadOnlyList<DiagnosticCharacterData> chars)
    {
        try
        {
            var total = AllReadings(chars).Count();
            return "Recent gil readings (newest " + Math.Min(total, MaxReadings).ToString(Inv) + " of " + total.ToString(Inv) + ")";
        }
        catch (Exception)
        {
            return "Recent gil readings";
        }
    }

    private static void Readings(StringBuilder s, IReadOnlyList<DiagnosticCharacterData> chars)
    {
        var all = AllReadings(chars).OrderByDescending(r => r.Reading.At).Take(MaxReadings).ToArray();
        if (all.Length == 0)
        {
            s.Append("(none)\n");
            return;
        }

        foreach (var (index, reading) in all)
        {
            s.Append(Short(index)).Append(" at=").Append(Time(reading.At)).Append(" gil=").Append(reading.Gil.ToString(Inv)).Append('\n');
        }
    }

    private static void LogSection(StringBuilder sb, DiagnosticReportInput input, DiagnosticScrubber scrub)
    {
        List<string> kept;
        int left;
        try
        {
            if (input.LogLines is null)
            {
                sb.Append("## Recent plugin log\n")
                    .Append(string.IsNullOrWhiteSpace(input.LogError) ? "(no log lines)" : scrub.Scrub(input.LogError)).Append("\n\n");
                return;
            }

            var lines = input.LogLines;
            var used = Encoding.UTF8.GetByteCount(sb.ToString()) + Encoding.UTF8.GetByteCount(Footer) + 256;
            var budget = MaxBytes - used;
            kept = new List<string>();
            for (var i = lines.Count - 1; i >= 0; i--)
            {
                var line = scrub.Scrub(lines[i]);
                if (line.Length > MaxLogLineChars)
                {
                    line = line[..MaxLogLineChars] + "...(cut)";
                }

                var bytes = Encoding.UTF8.GetByteCount(line) + 1;
                if (bytes > budget)
                {
                    break;
                }

                budget -= bytes;
                kept.Add(line);
            }

            left = lines.Count - kept.Count;
            kept.Reverse();
        }
        catch (Exception ex)
        {
            sb.Append("## Recent plugin log\n").Append(Failed(ex)).Append("\n\n");
            return;
        }

        sb.Append("## Recent plugin log (last ").Append(kept.Count.ToString(Inv)).Append(" lines)\n");
        if (left > 0)
        {
            sb.Append('(').Append(left.ToString(Inv)).Append(" older line(s) left out to keep the report small)\n");
        }

        foreach (var line in kept)
        {
            sb.Append(line).Append('\n');
        }

        if (kept.Count == 0 && left == 0)
        {
            sb.Append("(no log lines)\n");
        }

        sb.Append('\n');
    }
}
