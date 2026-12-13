using System.Globalization;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Storage;

namespace LunaGilTracker.Adapters;

/// <summary>
/// The ledger on disk under <c>&lt;base directory&gt;/ledger/&lt;character folder&gt;/&lt;yyyy-MM&gt;.jsonl</c> plus
/// <c>retainers.json</c>. File handling only: every decision about what a file's text means is made by <see cref="LedgerCodec"/>.
/// A character's month files are all read once and cached; the files stay the source of truth and every write goes to them.
/// One lock guards the cache and the file writes.
/// </summary>
public sealed class LedgerFileStore : ILedgerStore
{
    private const string NewerFormatProblem = "This ledger was written by a newer LunaGilTracker.";

    private readonly string _root;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private readonly object _lock = new();
    private readonly Dictionary<CharacterKey, CharacterState> _cache = new();
    private readonly HashSet<string> _logged = new();

    /// <summary>Creates the store.</summary>
    /// <param name="baseDirectory">The plugin config folder that holds <c>ledger/</c>.</param>
    /// <param name="clock">The clock, used to stamp a .bad name when the plain one is taken.</param>
    /// <param name="log">The plugin log.</param>
    public LedgerFileStore(string baseDirectory, IClock clock, IPluginLog log)
    {
        _root = Path.Combine(baseDirectory, "ledger");
        _clock = clock;
        _log = log;
    }

    /// <inheritdoc />
    public string ExportDirectory => Path.Combine(_root, "export");

    /// <inheritdoc />
    public IReadOnlyList<CharacterKey> Characters()
    {
        lock (_lock)
        {
            var found = new List<CharacterKey>();
            try
            {
                if (!Directory.Exists(_root))
                {
                    return found;
                }

                foreach (var dir in Directory.EnumerateDirectories(_root))
                {
                    if (HeaderCharacter(dir) is { } key && !found.Contains(key))
                    {
                        found.Add(key);
                    }
                }
            }
            catch (Exception ex)
            {
                LogOnce("characters", ex, "could not list the ledger folders");
            }

            return found;
        }
    }

    /// <inheritdoc />
    public LedgerLoad Load(CharacterKey character)
    {
        lock (_lock)
        {
            var state = StateOf(character);
            var revisions = state.Months.OrderBy(m => m.Key, StringComparer.Ordinal).SelectMany(m => m.Value).ToList();
            return new LedgerLoad(revisions, state.ReadOnly ? LedgerLoadState.ReadOnlyNewerFormat : LedgerLoadState.Ok, state.Problems.ToList());
        }
    }

    /// <inheritdoc />
    public bool Append(CharacterKey character, IReadOnlyList<LedgerEntry> revisions)
    {
        try
        {
            lock (_lock)
            {
                var state = StateOf(character);
                if (state.ReadOnly)
                {
                    return false;
                }

                if (revisions.Count == 0)
                {
                    return true;
                }

                var ids = revisions.Select(r => r.Id).ToHashSet();
                var known = state.Months.Values.SelectMany(m => m).Where(r => ids.Contains(r.Id));
                var monthOf = LedgerCodec.EntryMonths(known.Concat(revisions));
                var byMonth = revisions.GroupBy(r => monthOf[r.Id]).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
                // A blocked month fails on its own: the other months are still written, and false is returned so the caller
                // retries. On the retry, revisions already stored are skipped, so only the failed months' entries are written.
                var ok = true;
                foreach (var group in byMonth)
                {
                    if (state.Blocked.Contains(group.Key))
                    {
                        LogOnce("blocked-" + group.Key, null, "ledger month " + group.Key + " could not be read earlier, so new entries for it are not written");
                        ok = false;
                        continue;
                    }

                    var stored = state.Months.TryGetValue(group.Key, out var have) ? have : null;
                    var fresh = group.Where(r => stored is null || !stored.Contains(r)).ToList();
                    if (fresh.Count > 0)
                    {
                        ok &= WriteMonth(character, state, group.Key, fresh);
                    }
                }

                return ok;
            }
        }
        catch (Exception ex)
        {
            LogOnce("append", ex, "could not write the ledger");
            return false;
        }
    }

    /// <inheritdoc />
    public bool BackupMonths(CharacterKey character, IReadOnlyList<string> months, string tag)
    {
        try
        {
            lock (_lock)
            {
                var folder = FolderOf(character);
                foreach (var month in months)
                {
                    if (!IsMonth(month))
                    {
                        return false;
                    }

                    var file = Path.Combine(folder, month + ".jsonl");
                    if (!File.Exists(file))
                    {
                        continue;
                    }

                    File.Copy(file, FreeName(file + "." + tag));
                }

                return true;
            }
        }
        catch (Exception ex)
        {
            LogOnce("backup", ex, "could not copy the ledger months before a merge");
            return false;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<RetainerSnapshot> LoadRetainers(CharacterKey character)
    {
        try
        {
            lock (_lock)
            {
                var path = RetainerPath(character);
                var text = AtomicFile.ReadOrNull(path);
                if (text is null)
                {
                    return Array.Empty<RetainerSnapshot>();
                }

                var decoded = LedgerCodec.DecodeRetainers(text);
                if (decoded.Outcome == LedgerDecodeOutcome.Corrupt)
                {
                    AtomicFile.MoveToBad(path, _clock.UtcNow);
                    LogOnce("retainers-bad", null, "retainers.json was unreadable and was set aside");
                }

                return decoded.Snapshots;
            }
        }
        catch (Exception ex)
        {
            LogOnce("retainers-load", ex, "could not read the retainer snapshots");
            return Array.Empty<RetainerSnapshot>();
        }
    }

    /// <inheritdoc />
    public bool SaveRetainers(CharacterKey character, IReadOnlyList<RetainerSnapshot> snapshots)
    {
        try
        {
            lock (_lock)
            {
                if (StateOf(character).ReadOnly)
                {
                    return false;
                }

                var path = RetainerPath(character);
                var existing = AtomicFile.ReadOrNull(path);
                var decoded = existing is null ? null : LedgerCodec.DecodeRetainers(existing);
                if (decoded?.Outcome == LedgerDecodeOutcome.NewerFormat)
                {
                    return false;
                }

                if (decoded is { Outcome: LedgerDecodeOutcome.Ok, SkippedEntries: > 0 })
                {
                    // Skipped snapshots would be lost by the overwrite below: keep the original as a .bad copy first
                    // (the namer never overwrites an earlier .bad).
                    AtomicFile.CopyToBad(path, _clock.UtcNow);
                    LogOnce("retainers-skipped-copy", null, "retainers.json had unreadable snapshots; the original was copied to a .bad file before saving");
                }

                AtomicFile.Write(path, LedgerCodec.EncodeRetainers(snapshots));
                return true;
            }
        }
        catch (Exception ex)
        {
            LogOnce("retainers-save", ex, "could not write the retainer snapshots");
            return false;
        }
    }

    private bool WriteMonth(CharacterKey character, CharacterState state, string month, List<LedgerEntry> incoming)
    {
        var path = Path.Combine(FolderOf(character), month + ".jsonl");
        try
        {
            if (state.NeedsCopyFirst.Contains(month))
            {
                AtomicFile.CopyToBad(path, _clock.UtcNow);
            }

            var all = state.Months.TryGetValue(month, out var existing) ? existing.Concat(incoming).ToList() : incoming;
            AtomicFile.Write(path, LedgerCodec.EncodeMonth(new LedgerMonthHeader(character, month), all));
            state.Months[month] = all;
            state.NeedsCopyFirst.Remove(month);
            return true;
        }
        catch (Exception ex)
        {
            LogOnce("write-" + month, ex, "could not write the ledger month " + month);
            return false;
        }
    }

    private CharacterState StateOf(CharacterKey character)
    {
        if (_cache.TryGetValue(character, out var cached))
        {
            return cached;
        }

        var state = new CharacterState();
        var folder = FolderOf(character);
        try
        {
            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*.jsonl").OrderBy(f => f, StringComparer.Ordinal))
                {
                    var month = Path.GetFileNameWithoutExtension(file);
                    if (file.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) && IsMonth(month))
                    {
                        LoadMonth(character, state, file, month);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LogOnce("load", ex, "could not read the ledger folder");
            state.Problems.Add("The ledger folder could not be read.");
            state.ReadOnly = true;
        }

        _cache[character] = state;
        return state;
    }

    private void LoadMonth(CharacterKey character, CharacterState state, string file, string month)
    {
        try
        {
            var text = AtomicFile.ReadOrNull(file);
            if (text is null)
            {
                return;
            }

            var decoded = LedgerCodec.DecodeMonth(text, character);
            switch (decoded.Outcome)
            {
                case LedgerDecodeOutcome.NewerFormat:
                    state.ReadOnly = true;
                    if (!state.Problems.Contains(NewerFormatProblem))
                    {
                        state.Problems.Add(NewerFormatProblem);
                    }

                    LogOnce("newer-" + month, null, "ledger month " + month + " is a newer format; the ledger is read-only");
                    break;
                case LedgerDecodeOutcome.Corrupt:
                    SetAside(state, file, month);
                    break;
                default:
                    state.Months[month] = decoded.Revisions.ToList();
                    if (decoded.SkippedLines > 0)
                    {
                        state.NeedsCopyFirst.Add(month);
                        state.Problems.Add(string.Create(CultureInfo.InvariantCulture, $"{decoded.SkippedLines} unreadable line(s) in {month} were skipped."));
                    }

                    break;
            }
        }
        catch (Exception ex)
        {
            LogOnce("read-" + month, ex, "could not read the ledger month " + month);
            state.Blocked.Add(month);
            state.Problems.Add("Ledger entries for " + month + " could not be read.");
        }
    }

    private void SetAside(CharacterState state, string file, string month)
    {
        try
        {
            AtomicFile.MoveToBad(file, _clock.UtcNow);
            state.Problems.Add("Ledger entries for " + month + " were unreadable and were set aside.");
            LogOnce("bad-" + month, null, "ledger month " + month + " was unreadable and was set aside");
        }
        catch (Exception ex)
        {
            LogOnce("setaside-" + month, ex, "could not set aside the unreadable ledger month " + month);
            state.Blocked.Add(month);
            state.Problems.Add("Ledger entries for " + month + " were unreadable and could not be set aside.");
        }
    }

    private CharacterKey? HeaderCharacter(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*.jsonl").OrderBy(f => f, StringComparer.Ordinal))
        {
            if (!file.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                using var reader = new StreamReader(file);
                var line = reader.ReadLine();
                if (line is not null && LedgerCodec.DecodeMonth(line).Header is { } header)
                {
                    return header.Character;
                }
            }
            catch (IOException)
            {
                // an unreadable file cannot name a character; try the next one
            }
        }

        return null;
    }

    private static string FreeName(string wanted)
    {
        if (!File.Exists(wanted))
        {
            return wanted;
        }

        for (var n = 2; ; n++)
        {
            var candidate = wanted + "-" + n.ToString(CultureInfo.InvariantCulture);
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }
    }

    private static bool IsMonth(string s) =>
        s.Length == 7 && DateTime.TryParseExact(s, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private string FolderOf(CharacterKey character) => Path.Combine(_root, LedgerCodec.CharacterFolder(character));

    private string RetainerPath(CharacterKey character) => Path.Combine(FolderOf(character), "retainers.json");

    private void LogOnce(string key, Exception? ex, string what)
    {
        bool first;
        lock (_lock)
        {
            first = _logged.Add(key);
        }

        if (first)
        {
            if (ex is null)
            {
                _log.Warning("[LGT] {What}", what);
            }
            else
            {
                _log.Error("[LGT] {What}: {Error} (further failures of this kind are not logged)", what, LogScrub.Error(ex));
            }
        }
    }

    private sealed class CharacterState
    {
        public Dictionary<string, List<LedgerEntry>> Months { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Blocked { get; } = new(StringComparer.Ordinal);

        public HashSet<string> NeedsCopyFirst { get; } = new(StringComparer.Ordinal);

        public List<string> Problems { get; } = new();

        public bool ReadOnly { get; set; }
    }
}
