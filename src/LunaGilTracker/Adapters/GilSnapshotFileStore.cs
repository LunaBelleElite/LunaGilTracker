using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Storage;
using LunaGilTracker.Core.Ledger.Sync;

namespace LunaGilTracker.Adapters;

/// <summary>
/// Gil snapshots on disk at <c>&lt;base directory&gt;/ledger/&lt;character folder&gt;/gil-snapshots.jsonl</c>, the same folder the
/// ledger uses for that character (<see cref="LedgerCodec.CharacterFolder"/>). File handling only: what the text means is
/// decided by <see cref="GilSnapshotCodec"/>. A snapshot is added by appending one flushed line to a healthy file; a missing
/// file is created whole through <see cref="AtomicFile"/>. A file with no readable header is set aside as a .bad file and
/// started again; a file with a newer format number is never written. Nothing here throws, and the log carries only the file
/// name, never the character or a full path. One lock guards the state and the file writes.
/// </summary>
public sealed class GilSnapshotFileStore : IGilSnapshotStore
{
    private readonly string _root;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private readonly object _lock = new();
    private readonly Dictionary<CharacterKey, FileState> _states = new();
    private readonly HashSet<string> _logged = new();

    /// <summary>Creates the store.</summary>
    /// <param name="baseDirectory">The plugin config folder that holds <c>ledger/</c>.</param>
    /// <param name="clock">The clock, used to stamp a .bad name when the plain one is taken.</param>
    /// <param name="log">The plugin log.</param>
    public GilSnapshotFileStore(string baseDirectory, IClock clock, IPluginLog log)
    {
        _root = Path.Combine(baseDirectory, "ledger");
        _clock = clock;
        _log = log;
    }

    /// <inheritdoc />
    public IReadOnlyList<GilSnapshot> Read(CharacterKey character)
    {
        try
        {
            lock (_lock)
            {
                var path = PathOf(character);
                var text = AtomicFile.ReadOrNull(path);
                if (text is null)
                {
                    return Array.Empty<GilSnapshot>();
                }

                var decoded = GilSnapshotCodec.Decode(text, character);
                if (decoded.Outcome == LedgerDecodeOutcome.Corrupt)
                {
                    SetAside(character, path);
                    return Array.Empty<GilSnapshot>();
                }

                if (decoded.Outcome == LedgerDecodeOutcome.NewerFormat)
                {
                    StateOf(character).ReadOnly = true;
                    LogOnce("newer", null, GilSnapshotCodec.FileName + " is a newer format; it is read-only");
                }
                else if (decoded.SkippedLines > 0)
                {
                    LogOnce("skipped", null, GilSnapshotCodec.FileName + " has unreadable lines that were skipped");
                }

                return decoded.Snapshots.OrderBy(s => s.At).ToList();
            }
        }
        catch (Exception ex)
        {
            LogOnce("read", ex, "could not read " + GilSnapshotCodec.FileName);
            return Array.Empty<GilSnapshot>();
        }
    }

    /// <inheritdoc />
    public bool Append(GilSnapshot snapshot)
    {
        try
        {
            lock (_lock)
            {
                var character = snapshot.Character;
                var state = StateOf(character);
                var path = PathOf(character);
                if (!state.Checked)
                {
                    Inspect(character, state, path);
                }

                if (state.ReadOnly)
                {
                    return false;
                }

                if (!state.HasHealthyFile || !File.Exists(path))
                {
                    AtomicFile.Write(path, GilSnapshotCodec.Encode(new[] { snapshot }));
                    state.HasHealthyFile = true;
                    return true;
                }

                AppendLine(path, GilSnapshotCodec.EncodeLine(snapshot));
                return true;
            }
        }
        catch (Exception ex)
        {
            LogOnce("append", ex, "could not write " + GilSnapshotCodec.FileName);
            lock (_lock)
            {
                // Forget what was learned about the file so the next attempt looks at it again.
                _states.Remove(snapshot.Character);
            }

            return false;
        }
    }

    /// <inheritdoc />
    public bool MergeIn(CharacterKey character, IReadOnlyList<GilSnapshot> snapshots)
    {
        try
        {
            lock (_lock)
            {
                var path = PathOf(character);
                var text = AtomicFile.ReadOrNull(path);
                var existing = new List<GilSnapshot>();
                if (text is not null)
                {
                    var decoded = GilSnapshotCodec.Decode(text, character);
                    if (decoded.Outcome == LedgerDecodeOutcome.NewerFormat)
                    {
                        StateOf(character).ReadOnly = true;
                        LogOnce("newer", null, GilSnapshotCodec.FileName + " is a newer format; it is read-only");
                        return false;
                    }

                    if (decoded.Outcome == LedgerDecodeOutcome.Corrupt)
                    {
                        // Nothing in it can be kept, so it is set aside as Append does, and the merged readings start the file again.
                        SetAside(character, path);
                    }
                    else
                    {
                        if (decoded.SkippedLines > 0)
                        {
                            // The rewrite below would drop the unreadable lines; keep them in a .bad copy first.
                            AtomicFile.CopyToBad(path, _clock.UtcNow);
                        }

                        existing.AddRange(decoded.Snapshots);
                    }
                }

                var wanted = snapshots.Select(s => s with { Character = character }).ToList();
                if (SnapshotUnion.Missing(existing, wanted).Count == 0)
                {
                    return true;
                }

                AtomicFile.Write(path, GilSnapshotCodec.Encode(SnapshotUnion.Merge(existing, wanted)));
                var state = StateOf(character);
                state.Checked = true;
                state.HasHealthyFile = true;
                return true;
            }
        }
        catch (Exception ex)
        {
            LogOnce("merge", ex, "could not merge into " + GilSnapshotCodec.FileName);
            lock (_lock)
            {
                _states.Remove(character);
            }

            return false;
        }
    }

    /// <inheritdoc />
    public bool BackupSnapshots(CharacterKey character, string tag)
    {
        try
        {
            lock (_lock)
            {
                var path = PathOf(character);
                if (!File.Exists(path))
                {
                    return true;
                }

                var wanted = path + "." + tag;
                for (var n = 2; File.Exists(wanted); n++)
                {
                    wanted = path + "." + tag + "-" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                File.Copy(path, wanted);
                return true;
            }
        }
        catch (Exception ex)
        {
            LogOnce("backup", ex, "could not copy " + GilSnapshotCodec.FileName + " before a sync");
            return false;
        }
    }

    // Looks at the file once per character: missing and corrupt files are written whole on the first append, a newer
    // format is read-only, and a readable file is appended to.
    private void Inspect(CharacterKey character, FileState state, string path)
    {
        state.Checked = true;
        var text = AtomicFile.ReadOrNull(path);
        if (text is null)
        {
            return;
        }

        switch (GilSnapshotCodec.Decode(text, character).Outcome)
        {
            case LedgerDecodeOutcome.NewerFormat:
                state.ReadOnly = true;
                LogOnce("newer", null, GilSnapshotCodec.FileName + " is a newer format; it is read-only");
                break;
            case LedgerDecodeOutcome.Corrupt:
                SetAside(character, path);
                break;
            default:
                state.HasHealthyFile = true;
                break;
        }
    }

    private void SetAside(CharacterKey character, string path)
    {
        AtomicFile.MoveToBad(path, _clock.UtcNow);
        var state = StateOf(character);
        state.Checked = true;
        state.HasHealthyFile = false;
        LogOnce("bad", null, GilSnapshotCodec.FileName + " was unreadable and was set aside");
    }

    // One line, flushed to disk. A file that ends mid-line (a torn earlier write) gets a newline first so the new line
    // does not join the torn one.
    private static void AppendLine(string path, string line)
    {
        var bytes = new System.Text.UTF8Encoding(false).GetBytes(line);
        if (!EndsWithNewline(path))
        {
            bytes = [(byte)'\n', .. bytes];
        }

        using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush(true);
    }

    private static bool EndsWithNewline(string path)
    {
        using var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (reader.Length == 0)
        {
            return true;
        }

        reader.Seek(-1, SeekOrigin.End);
        return reader.ReadByte() == '\n';
    }

    private FileState StateOf(CharacterKey character)
    {
        if (!_states.TryGetValue(character, out var state))
        {
            state = new FileState();
            _states[character] = state;
        }

        return state;
    }

    private string PathOf(CharacterKey character) =>
        Path.Combine(_root, LedgerCodec.CharacterFolder(character), GilSnapshotCodec.FileName);

    private void LogOnce(string key, Exception? ex, string what)
    {
        bool first;
        lock (_lock)
        {
            first = _logged.Add(key);
        }

        if (!first)
        {
            return;
        }

        if (ex is null)
        {
            _log.Warning("[LGT] {What}", what);
        }
        else
        {
            _log.Error("[LGT] {What}: {Error} (further failures of this kind are not logged)", what, LogScrub.Error(ex));
        }
    }

    private sealed class FileState
    {
        public bool Checked { get; set; }

        public bool HasHealthyFile { get; set; }

        public bool ReadOnly { get; set; }
    }
}
