using System.Text;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Adapters;

/// <summary>
/// Gathers what the diagnostic report needs and writes it to <c>&lt;config&gt;/reports/</c>. What goes into the text, and every
/// privacy rule, is Core's (<see cref="DiagnosticReport"/>). A new file name is chosen for every report, so an earlier one is
/// never overwritten. Never throws.
/// </summary>
/// <remarks>
/// OI-134 (2026-12-12; was: everything ran on the settings window's draw thread). <see cref="Start"/> runs on the draw thread
/// and reads only what lives there: the settings (copied, see <see cref="DiagnosticReport.CaptureSettings"/>), the logged-in
/// character, the game's retainer roster, the row evidence and the header lines. A task then reads the stores (whose public
/// members each take the store's own lock and return copies), the ledger folder names, the known-names file and the plugin
/// log, builds the text and writes the file. One report runs at a time; <see cref="Running"/> and <see cref="Last"/> tell the
/// window what to show. <see cref="Dispose"/> cancels a running report and waits briefly for it.
/// OI-136 (2026-12-12; was: "It only reads data and writes the one file"): reading goes through the normal stores, so making a
/// report can set a corrupt ledger month or retainers.json aside to a .bad name (as any load does) and leaves every character
/// it read in the ledger store's cache. Besides the report it may add names to the known-names file.
/// Compile-checked only.
/// </remarks>
internal sealed class DiagnosticReportWriter : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _configDirectory;
    private readonly Func<ILedgerStore?> _store;
    private readonly Func<IGilSnapshotStore?> _snapshots;
    private readonly Func<IReadOnlyList<CharacterKey>> _loggedIn;
    private readonly Func<IReadOnlyList<string>> _rosterNames;
    private readonly Func<DiagnosticReportInput> _settings;
    private readonly Func<IReadOnlyList<KeyValuePair<string, string?>>> _environment;
    private readonly IReadOnlyList<DiagnosticPath> _extraPaths;
    private readonly PluginLogFile? _logFile;
    private readonly KnownNamesFile? _knownNames;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private readonly object _gate = new();
    private readonly CancellationTokenSource _cancel = new();
    private Task? _task;
    private DiagnosticWriteResult? _last;
    private bool _disposed;

    /// <summary>Creates the writer.</summary>
    /// <param name="configDirectory">The plugin's config folder; reports go in its <c>reports</c> folder.</param>
    /// <param name="store">The ledger store, read at use; null when the ledger was not built.</param>
    /// <param name="snapshots">The gil reading store, read at use; null when it was not built.</param>
    /// <param name="loggedIn">The character(s) logged in now (usually one, or none), read on the draw thread.</param>
    /// <param name="rosterNames">The names in the game's retainer roster, read on the draw thread.</param>
    /// <param name="settings">The version, settings, watch list and evidence part of the input, read on the draw thread.</param>
    /// <param name="environment">The header lines (host versions, operating system), read on the draw thread.</param>
    /// <param name="extraPaths">More folders to hide behind a label, besides the config folder and the user profile.</param>
    /// <param name="logFile">The plugin's own log file, or null.</param>
    /// <param name="knownNames">The known-names file, or null.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="log">The plugin log.</param>
    public DiagnosticReportWriter(
        string configDirectory,
        Func<ILedgerStore?> store,
        Func<IGilSnapshotStore?> snapshots,
        Func<IReadOnlyList<CharacterKey>> loggedIn,
        Func<IReadOnlyList<string>> rosterNames,
        Func<DiagnosticReportInput> settings,
        Func<IReadOnlyList<KeyValuePair<string, string?>>> environment,
        IReadOnlyList<DiagnosticPath> extraPaths,
        PluginLogFile? logFile,
        KnownNamesFile? knownNames,
        IClock clock,
        IPluginLog log)
    {
        _configDirectory = configDirectory;
        _store = store;
        _snapshots = snapshots;
        _loggedIn = loggedIn;
        _rosterNames = rosterNames;
        _settings = settings;
        _environment = environment;
        _extraPaths = extraPaths;
        _logFile = logFile;
        _knownNames = knownNames;
        _clock = clock;
        _log = log;
    }

    /// <summary>True while a report is being made.</summary>
    public bool Running
    {
        get
        {
            lock (_gate)
            {
                return _task is { IsCompleted: false };
            }
        }
    }

    /// <summary>The newest finished report's result, or null before the first one finishes.</summary>
    public DiagnosticWriteResult? Last => Volatile.Read(ref _last);

    /// <summary>
    /// Starts one report with the player's note. Call on the draw thread: the game state is read here, the rest in a task.
    /// </summary>
    /// <param name="note">The note, or null.</param>
    /// <returns>False when a report is already running or the plugin is closing; the reason for a failed start is in <see cref="Last"/>.</returns>
    public bool Start(string? note)
    {
        try
        {
            lock (_gate)
            {
                if (_disposed || _task is { IsCompleted: false })
                {
                    return false;
                }
            }

            var created = TimeZoneInfo.ConvertTime(_clock.UtcNow, TimeZoneInfo.Local);
            var baseInput = DiagnosticReport.CaptureSettings(Safe(_settings, null) ?? new DiagnosticReportInput { PluginVersion = "unknown", CreatedAt = created });
            var snapshot = new Snapshot(
                note,
                created,
                baseInput,
                (Safe(_environment, null) ?? Array.Empty<KeyValuePair<string, string?>>()).ToArray(),
                (Safe(_loggedIn, null) ?? Array.Empty<CharacterKey>()).ToArray(),
                (Safe(_rosterNames, null) ?? Array.Empty<string>()).ToArray());
            var token = _cancel.Token;
            lock (_gate)
            {
                if (_disposed)
                {
                    return false;
                }

                _task = Task.Run(() => Finish(snapshot, token));
            }

            return true;
        }
        catch (Exception ex)
        {
            Fail(ex);
            return false;
        }
    }

    /// <summary>Cancels a running report and waits up to two seconds for it; later starts are refused.</summary>
    public void Dispose()
    {
        Task? task;
        lock (_gate)
        {
            _disposed = true;
            task = _task;
        }

        try
        {
            _cancel.Cancel();
            task?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (Exception)
        {
            // Finish never throws; a wait that times out or a cancel that races the end is fine at unload.
        }
    }

    private sealed record Snapshot(
        string? Note,
        DateTimeOffset Created,
        DiagnosticReportInput BaseInput,
        IReadOnlyList<KeyValuePair<string, string?>> Environment,
        IReadOnlyList<CharacterKey> LoggedIn,
        IReadOnlyList<string> RosterNames);

    // Runs in the task. Every failure ends as a Failed result; nothing escapes.
    private void Finish(Snapshot snapshot, CancellationToken token)
    {
        DiagnosticWriteResult result;
        try
        {
            result = Create(snapshot, token);
        }
        catch (OperationCanceledException)
        {
            result = DiagnosticWriteResult.Failed("the plugin was closed before the report was finished");
        }
        catch (Exception ex)
        {
            result = Fail(ex);
        }

        Volatile.Write(ref _last, result);
    }

    private DiagnosticWriteResult Fail(Exception ex)
    {
        try
        {
            _log.Error("[LGT] the diagnostic report could not be written: {Error}", LogScrub.Error(ex));
        }
        catch (Exception)
        {
            // Logging must not turn a failed report into an escaped exception.
        }

        var result = DiagnosticWriteResult.Failed(ex.Message);
        Volatile.Write(ref _last, result);
        return result;
    }

    private DiagnosticWriteResult Create(Snapshot snapshot, CancellationToken token)
    {
        var text = DiagnosticReport.Build(Gather(snapshot, token));
        token.ThrowIfCancellationRequested();
        var folder = Path.Combine(_configDirectory, "reports");
        Directory.CreateDirectory(folder);
        var bytes = Utf8.GetBytes(text);
        for (var attempt = 1; attempt <= 100; attempt++)
        {
            var path = Path.Combine(folder, DiagnosticReport.FileName(snapshot.Created, attempt));
            if (File.Exists(path))
            {
                continue;
            }

            // OI-133 (2026-12-12; was: one try around the open and the write, whose "file exists" filter was also true for this
            // call's own partial file, so a full disk walked through up to 100 names leaving a partial file at each). Only a
            // failed open of a name taken in between moves on; a failed write deletes this call's own partial file and fails.
            FileStream stream;
            try
            {
                stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            }
            catch (IOException) when (File.Exists(path))
            {
                continue;
            }

            try
            {
                using (stream)
                {
                    stream.Write(bytes, 0, bytes.Length);
                }
            }
            catch (Exception ex)
            {
                TryDelete(path);
                return Fail(ex);
            }

            _log.Information("[LGT] diagnostic report written: {File}", Path.GetFileName(path));
            return DiagnosticWriteResult.Written(path);
        }

        return DiagnosticWriteResult.Failed("every file name for this second is taken; try again in a moment");
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception)
        {
            // Best effort: the failure itself is what the window shows.
        }
    }

    private DiagnosticReportInput Gather(Snapshot snapshot, CancellationToken token)
    {
        var store = Safe(_store, null);
        var snapshots = Safe(_snapshots, null);
        var loggedIn = snapshot.LoggedIn;
        var known = store is null ? Array.Empty<CharacterKey>() : Safe(store.Characters, null) ?? Array.Empty<CharacterKey>();

        var keys = new List<CharacterKey>();
        foreach (var k in loggedIn.Concat(known))
        {
            if (!string.IsNullOrWhiteSpace(k.Name) && !keys.Contains(k))
            {
                keys.Add(k);
            }
        }

        var characters = new List<DiagnosticCharacterData>();
        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            var errors = new List<string>();
            LedgerLoad? ledger = null;
            IReadOnlyList<RetainerSnapshot>? retainers = null;
            IReadOnlyList<GilSnapshot>? readings = null;
            if (store is null)
            {
                errors.Add("the ledger store is not available this session");
            }
            else
            {
                ledger = Try(() => store.Load(key), "the ledger", errors);
                retainers = Try(() => store.LoadRetainers(key), "the retainer records", errors);
            }

            readings = snapshots is null ? null : Try(() => snapshots.Read(key), "the gil readings", errors);
            characters.Add(new DiagnosticCharacterData(key, loggedIn.Contains(key), ledger, retainers, readings, errors));
        }

        token.ThrowIfCancellationRequested();
        IReadOnlyList<string>? lines = null;
        string? logError;
        if (_logFile is null)
        {
            logError = "The plugin log file was not available this session.";
        }
        else
        {
            // OI-131 (2026-12-12; was: the newest 2000 lines): every line of both files; the report keeps what its byte budget allows.
            (lines, logError) = _logFile.ReadRecent(int.MaxValue);
        }

        // Every name this report saw is remembered too, so a later rename or prune does not bring it back into a later report.
        _knownNames?.Add(
            keys.Select(k => k.Name),
            snapshot.RosterNames.Concat(characters.SelectMany(c => c.Retainers ?? Array.Empty<RetainerSnapshot>()).Select(r => r?.RetainerName)));
        var names = _knownNames?.Read() ?? KnownNamesBook.Empty;
        var characterNames = LedgerFolderNames().Concat(names.Characters).ToArray();
        var retainerNames = snapshot.RosterNames.Concat(names.Retainers).ToArray();

        var paths = new List<DiagnosticPath> { new(_configDirectory, "<config>") };
        paths.AddRange(_extraPaths);
        var profile = Safe(() => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), null);
        if (!string.IsNullOrWhiteSpace(profile))
        {
            paths.Add(new DiagnosticPath(profile, "<user-profile>"));
        }

        return snapshot.BaseInput with
        {
            CreatedAt = snapshot.Created,
            Note = snapshot.Note,
            Environment = snapshot.Environment,
            Characters = characters,
            LogLines = lines,
            LogError = logError,
            UserName = Safe(() => Environment.UserName, null),
            Paths = paths,
            KnownCharacterNames = characterNames,
            KnownRetainerNames = retainerNames,
        };
    }

    // OI-128 (2026-12-12): the name in every ledger folder, whether or not its header can be read.
    private IReadOnlyList<string> LedgerFolderNames()
    {
        try
        {
            var root = Path.Combine(_configDirectory, "ledger");
            if (!Directory.Exists(root))
            {
                return Array.Empty<string>();
            }

            return Directory.EnumerateDirectories(root)
                .Select(d => DiagnosticNames.FromLedgerFolder(Path.GetFileName(d)))
                .Where(n => n is not null)
                .Select(n => n!)
                .ToArray();
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    private static T? Try<T>(Func<T> read, string what, List<string> errors)
        where T : class
    {
        try
        {
            return read();
        }
        catch (Exception ex)
        {
            errors.Add(what + " could not be read (" + ex.GetType().Name + ": " + ex.Message + ")");
            return null;
        }
    }

    private static T? Safe<T>(Func<T> read, T? fallback)
    {
        try
        {
            return read();
        }
        catch (Exception)
        {
            return fallback;
        }
    }
}
