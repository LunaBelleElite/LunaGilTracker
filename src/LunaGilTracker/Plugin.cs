using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using LunaGilTracker.Adapters;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Alerts;
using LunaGilTracker.Core.Cache;
using LunaGilTracker.Core.CheckIn;
using LunaGilTracker.Core.CrossWorld;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.History;
using LunaGilTracker.Core.Ledger;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Editing;
using LunaGilTracker.Core.Ledger.Evidence;
using LunaGilTracker.Core.Ledger.Inference;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Sync;
using LunaGilTracker.Core.Ledger.Views;
using LunaGilTracker.Core.Ipc;
using LunaGilTracker.Core.Scope;
using LunaGilTracker.Core.Settings;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui.Tips;
using LunaGilTracker.Core.Universalis;
using LunaGilTracker.Core.WatchList;
using LunaGilTracker.Windows;
using LunaGilTracker.Windows.Theme;
using LunaPluginsLibrary.Theme;
using LunaPluginsLibrary.Ui;

namespace LunaGilTracker;

/// <summary>
/// Plugin entry point. It only constructs the adapters and Core services in dependency order and connects them;
/// it makes no decisions. A step that throws is logged with the <c>[LGT]</c> prefix and everything that needs it is
/// skipped, so one failing adapter does not stop the plugin from loading. Compile-checked only.
/// </summary>
public sealed class Plugin : IDalamudPlugin
{
    private readonly Configuration _config;
    private readonly ConfigLoadOutcome _configOutcome;
    private bool _configBackedUp;
    private bool _preLibraryBackedUp;
    private readonly IClock _clock = new SystemClock();
    private readonly WindowSystem _windows = new("LunaGilTracker");
    private readonly List<(string Name, Action Undo)> _undo = new();
    private CaptureIngest? _ingest;
    private LedgerService? _ledger;
    private LedgerWindow? _ledgerWindow;
    private bool _ledgerDrainLogged;
    private int _lastLedgerFailures;
    private GilTrackerWindow? _gilWindow;
    private MainWindow? _main;
    private LunaSettingsWindow? _settingsWindow;
    private bool _drainLogged;
    private bool _disposed;
    private readonly PluginLogFile? _logFile;
    private ILedgerStore? _ledgerStore;
    private IGilSnapshotStore? _snapshotStore;
    private KnownNamesFile? _knownNames;
    private DateTimeOffset _namesNoted = DateTimeOffset.MinValue;
    private bool _namesFailureLogged;
    private static readonly string PluginVersion = typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "unknown";

    /// <summary>Builds everything. Never throws: a failed step is logged and skipped.</summary>
    public Plugin()
    {
        // First of all: every later log call (Debug included) is also kept in the plugin's own log file, for diagnostic reports.
        _logFile = OpenLogFile();
        if (Log is not CapturingPluginLog)
        {
            Log = new CapturingPluginLog(Log, _logFile, _clock);
        }

        Configuration? loadedConfig = null;
        var stepResult = Step("load configuration", () =>
        {
            loadedConfig = PluginInterface.GetPluginConfig() as Configuration;
            var loaded = loadedConfig ?? new Configuration();
            loaded.RepairSettings();
            return loaded;
        });
        var configThrew = stepResult is null; // any failed step (the read or the repair) means the defaults below are not the user's settings
        _config = stepResult ?? new Configuration();
        // A config file that exists but did not load must not be silently replaced by defaults on the next save.
        _configOutcome = ConfigLoadPolicy.Classify(
            configThrew,
            loadedConfig is not null,
            Step("config file check", () => PluginInterface.ConfigFile.Exists) ?? true,
            loadedConfig?.Version ?? 0,
            Configuration.CurrentVersion);
        if (_configOutcome is ConfigLoadOutcome.FailedLoad or ConfigLoadOutcome.NewerVersion)
        {
            Log.Warning("[LGT] configuration load outcome {Outcome}: the existing file will be copied to a .bad name before the first save", _configOutcome);
        }

        _config.RepairSettings();

        var http = Step("http getter", () => new HttpClientGetter());
        if (http is not null)
        {
            _undo.Add(("http getter", http.Dispose));
        }

        var dir = Step("config directory", () => PluginInterface.GetPluginConfigDirectory());
        var world = Step("world data", () => new DalamudWorldData(PlayerState, DataManager, Log));
        var names = Step("item names", () => new LuminaItemNames(DataManager, Log));
        var store = dir is null ? null : Step("history store", () => new JsonLinesHistoryStore(dir, _clock));
        var watchStore = dir is null ? null : Step("watch list store", () => new FileWatchListStore(dir, _clock));
        var watch = watchStore is null || world is null ? null : Step("watch list", () => new WatchListService(watchStore, world, _clock));
        var index = store is null ? null : Step("newest-stamp index", () => BuildIndex(store));
        var writer = store is null ? null : Step("history writer", () => new HistoryWriter(store, _clock));

        Func<Core.Models.RuleSettings> rules = () => _config.Settings.ToRuleSettings();
        Func<IReadOnlySet<uint>?> watched = () => watch is null ? null : watch.Entries.Select(e => e.ItemId).ToHashSet();

        var query = store is null || watch is null ? null : Step("price query", () => new PriceQuery(store, () => watch.Entries, rules, _clock));
        // One delay for the client and the past-sales runner, so every wait comes from the same place.
        var delay = new TaskDelay();
        var client = http is null ? null : Step("universalis client", () => new UniversalisClient(http, delay, _clock));
        var backfillState = dir is null ? null : Step("backfill state store", () => new BackfillStateFileStore(dir, _clock, Log));
        var backfill = store is null || world is null || backfillState is null
            ? null
            : Step("backfill options", () => new CheckInBackfillOptions
            {
                Store = store,
                Settings = () => _config.Settings.ToBackfillSettings(),
                World = world,
                StateStore = backfillState,
            });
        var asks = dir is null ? null : Step("recent requests store", () => new AskFileStore(dir, Log));
        var check = client is null || writer is null || index is null
            ? null
            : Step("check-in service", () => new CheckInService(client, writer, store, index, _clock, rules, HomeWorldId, backfill, asks));
        var pastSales = check is null ? null : Step("past-sales runner", () => new PastSalesRunner(check, delay));
        var crossWorld = store is null ? null : Step("cross-world query", () => new CrossWorldQuery(store, (world, item) => check?.CoveredSince(world, item)));
        var crossWorldWindow = crossWorld is null || world is null
            ? null
            : Step("cross-world window", () => new CrossWorldWindow(
                crossWorld,
                () => TravelReachResolver.Resolve(_config.Settings.ReachKind, world).Worlds,
                () => UnlistedWorldIds(check, world, _config.Settings.ReachKind),
                () => world.HomeWorldId,
                () => _clock.UtcNow,
                TimeZoneInfo.Local,
                Log,
                () => _config.Theme));
        _ingest = store is null || writer is null
            ? null
            : Step("capture ingest", () => new CaptureIngest(store, writer, store, rules, watched));

        if (_ingest is not null)
        {
            var sink = _ingest;

            // Registered before the capture unhook so that, undone in reverse, it runs right after capture is unhooked and
            // before the http getter is released: one last drain so captured data is not lost at unload.
            _undo.Add(("final capture drain", () =>
            {
                try
                {
                    sink.Drain(_clock.UtcNow);
                }
                catch (Exception ex)
                {
                    Log.Error("[LGT] final capture drain failed: {Error}", LogScrub.Error(ex));
                }
            }));
            var capture = Step("market capture", () => new MarketBoardCapture(MarketBoard, PlayerState, sink, Log));
            if (capture is not null)
            {
                _undo.Add(("market capture", capture.Dispose));
            }
        }

        BuildLedger(dir, names, query);

        HistoryWindow? history = null;
        if (query is not null && names is not null)
        {
            history = Step("history window", () => new HistoryWindow(
                query, names, _clock, Log, () => _config.Theme, crossWorld, pastSales,
                () => check?.SnapshotWorld(),
                () => _main?.CheckInProgress ?? false,
                () => world?.HomeWorldId is not null,
                w => _main?.ResumePastSales(w),
                () => world is null ? Array.Empty<Core.Models.WorldRecord>() : TravelReachResolver.Resolve(_config.Settings.ReachKind, world).Worlds));
        }

        // OI-128 (2026-12-12): every character and retainer name the plugin sees is remembered, so the report can still replace it later.
        _knownNames = dir is null ? null : Step("known names file", () => new KnownNamesFile(dir));
        var report = dir is null ? null : Step("diagnostic report writer", () => new DiagnosticReportWriter(
            dir,
            () => _ledgerStore,
            () => _snapshotStore,
            LoggedInCharacters,
            RetainerRosterNames.Read,
            () => new DiagnosticReportInput
            {
                PluginVersion = PluginVersion,
                CreatedAt = _clock.UtcNow,
                Tracker = _config.Settings,
                Ledger = _config.Ledger,
                Theme = _config.Theme,
                GilViewPrefsCount = _config.GilViewPrefs.Count,
                WatchItemIds = watch?.Entries.Select(e => e.ItemId).ToArray(),
                Evidence = _ledger?.EvidenceSummaries(),
                DiscoveryCount = _ledger?.DiscoveryLineCount(),
            },
            DiagnosticEnvironment,
            DiagnosticPaths(),
            _logFile,
            _knownNames,
            _clock,
            Log));
        // Undone before the log file closes (it is closed last in Dispose): a running report is cancelled and waited for briefly.
        AddUndo("diagnostic report writer", report);
        var alerts = store is null || world is null || names is null ? null : BuildPriceAlerts(store, world, names);
        var themesFolder = dir is null ? null : Step("shared themes folder", () => ThemeLibrary.SharedFolder(dir));
        if (dir is not null)
        {
            Step("saved theme import", () => ImportOldThemes(dir));
        }

        _settingsWindow = Step("settings window", () => BuildSettingsWindow(
            new SettingsTabs(_config.Settings, SaveConfig, () => _config.Ledger, v => _config.Ledger = v, Log, () => _config.Theme,
                () => _ledger?.EvidenceSummaries() ?? Array.Empty<RowEvidenceSummary>(), () => _ledger?.DiscoveryLineCount() ?? 0,
                report is null ? null : report.Start, report is null ? null : () => report.Running, report is null ? null : () => report.Last,
                alerts is null ? null : () => _ = alerts.TestAsync()),
            report, themesFolder));
        if (_settingsWindow is not null)
        {
            _undo.Add(("settings theme save", _settingsWindow.Dispose));
        }

        if (check is not null && watch is not null && query is not null && names is not null && world is not null)
        {
            _main = Step(
                "main window",
                () => new MainWindow(
                    check,
                    watch,
                    query,
                    names,
                    world,
                    _config.Settings,
                    _clock,
                    Log,
                    entry => history?.Show(entry),
                    OpenSettings,
                    () => null,
                    SaveConfig,
                    ToggleLedger,
                    crossWorldWindow is null ? null : (itemId, quality, title) => ShowCrossWorld(crossWorldWindow, itemId, quality, title),
                    () => _config.Theme,
                    crossWorld,
                    alerts is null ? null : (entries, summary, startedAt) => _ = alerts.AfterCheckAsync(entries, summary, startedAt),
                    pastSales));
        }

        AddWindow("gil tracker window", _gilWindow);
        AddWindow("main window", _main);
        AddWindow("cross-world window", crossWorldWindow);
        AddWindow("history window", history);
        AddWindow("settings window", _settingsWindow);
        AddWindow("ledger window", _ledgerWindow);
        SettingsGear.AddTo(_main, OpenSettings, PriceTips.Settings);
        SettingsGear.AddTo(_gilWindow, OpenSettings, PriceTips.Settings);
        SettingsGear.AddTo(_ledgerWindow, OpenSettings, PriceTips.Settings);
        if (_main is not null)
        {
            _undo.Add(("main window", _main.Dispose));
        }

        if (_main is not null || _settingsWindow is not null || _gilWindow is not null)
        {
            var commands = Step("command handler", () => new CommandHandler(CommandManager, ChatGui, Log, ToggleMain, OpenSettings, RunCheck, ToggleLedger, TogglePrices));
            if (commands is not null)
            {
                _undo.Add(("command handler", commands.Dispose));
            }

            Action draw = _windows.Draw;
            Action openMain = ToggleMain;
            Action openConfig = OpenSettings;
            Step("ui events", () =>
            {
                PluginInterface.UiBuilder.Draw += draw;
                PluginInterface.UiBuilder.OpenMainUi += openMain;
                PluginInterface.UiBuilder.OpenConfigUi += openConfig;
                return true;
            });
            _undo.Add((
                "ui events",
                () =>
                {
                    PluginInterface.UiBuilder.Draw -= draw;
                    PluginInterface.UiBuilder.OpenMainUi -= openMain;
                    PluginInterface.UiBuilder.OpenConfigUi -= openConfig;
                }));
        }

        if (_ingest is not null || _ledger is not null)
        {
            Step("framework update", () =>
            {
                Framework.Update += OnUpdate;
                return true;
            });
            _undo.Add(("framework update", () => Framework.Update -= OnUpdate));
        }

        if (query is not null && world is not null)
        {
            var host = Step("ipc host", () => new LunaGilTrackerIpc(PluginInterface, Log));
            if (host is not null)
            {
                var registrar = Step("ipc registrar", () =>
                {
                    var r = new IpcRegistrar(host, new IpcApi(query, world, watch, () => _main?.WatchListChanged()));
                    r.Register();
                    return r;
                });

                // Undone first on Dispose: gates leave before anything they read from is torn down.
                _undo.Add(("ipc host", host.Dispose));
                if (registrar is not null)
                {
                    _undo.Add(("ipc registrar", registrar.Dispose));
                }
            }
        }

        Log.Information("[LGT] loaded, version {Version}", PluginVersion);
    }

    [PluginService]
    private static IDalamudPluginInterface PluginInterface { get; set; } = null!;

    [PluginService]
    private static IPluginLog Log { get; set; } = null!;

    [PluginService]
    private static ICommandManager CommandManager { get; set; } = null!;

    [PluginService]
    private static IChatGui ChatGui { get; set; } = null!;

    [PluginService]
    private static IFramework Framework { get; set; } = null!;

    [PluginService]
    private static IDataManager DataManager { get; set; } = null!;

    [PluginService]
    private static IPlayerState PlayerState { get; set; } = null!;

    [PluginService]
    private static IMarketBoard MarketBoard { get; set; } = null!;

    [PluginService]
    private static IClientState ClientState { get; set; } = null!;

    [PluginService]
    private static IGameInventory GameInventory { get; set; } = null!;

    [PluginService]
    private static ICondition Condition { get; set; } = null!;

    [PluginService]
    private static IToastGui ToastGui { get; set; } = null!;

    /// <summary>Releases everything in reverse order of construction; each step is isolated.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        for (var i = _undo.Count - 1; i >= 0; i--)
        {
            var (name, undo) = _undo[i];
            try
            {
                undo();
            }
            catch (Exception ex)
            {
                Log.Error("[LGT] dispose step failed: {Step}: {Error}", name, LogScrub.Error(ex));
            }
        }

        try
        {
            _windows.RemoveAllWindows();
        }
        catch (Exception ex)
        {
            Log.Error("[LGT] dispose step failed: remove windows: {Error}", LogScrub.Error(ex));
        }

        // Last, so every dispose line above is still in the file.
        _logFile?.Dispose();
    }

    // The shared library's tabbed window: General, its Appearance tab, then the report tab (after Appearance). The report tab is there only when reports can be made.
    private LunaSettingsWindow BuildSettingsWindow(SettingsTabs tabs, DiagnosticReportWriter? report, string? themesFolder)
    {
        var extra = new List<SettingsTab> { new(SettingsLabels.GeneralTab, tabs.DrawGeneral, SettingsTips.GeneralTab) };
        if (report is not null)
        {
            extra.Add(new SettingsTab(DiagnosticText.Heading, tabs.DrawDiagnostics, SettingsTips.DiagnosticReportTab, AfterAppearance: true));
        }

        return new LunaSettingsWindow(new PluginLook
        {
            PluginName = "Luna Gil Tracker",
            WindowId = "LGTSettings",
            Profile = LedgerThemes.Profile,
            GetTheme = () => _config.Theme,
            Save = SaveConfig,
            PushStyle = theme => LedgerStyle.Push(LedgerThemes.Resolve(theme)),
            ThemesFolder = themesFolder ?? string.Empty,
            SlotTip = OptionTips.Slot,
            GroupTitle = LedgerThemes.GroupTitle,
            ExtraTabs = extra,
            LogPrefix = "[LGT]",
        }, Log);
    }

    // Price alerts follow a check the user started, and the settings window's test button. Nothing else reaches them.
    private PriceAlertService? BuildPriceAlerts(IHistoryStore store, IWorldInfo world, IItemNames names)
    {
        var notifier = Step("price alert notifier", () => new PriceAlertNotifier(Framework, ChatGui, ToastGui));
        if (notifier is null)
        {
            return null;
        }

        AddUndo("price alert notifier", notifier);
        return Step("price alerts", () => new PriceAlertService(
            store, _clock, () => _config.Settings, world, names.NameOf, notifier,
            (what, ex) => Log.Error("[LGT] {What} failed: {Error}", what, LogScrub.Error(ex))));
    }

    // Builds the ledger (design L11): store, service, edit and merge services, the three windows and the five adapters.
    // Each piece is its own guarded step, so a failure costs only that piece. Nothing here touches the v0.1 objects
    // except reading the price query (for the window's market column) and the item names. Compile-checked only.
    private void BuildLedger(string? dir, IItemNames? names, IPriceQuery? query)
    {
        if (dir is null)
        {
            return;
        }

        var store = Step("ledger store", () => new LedgerFileStore(dir, _clock, Log));
        if (store is null)
        {
            return;
        }

        _ledgerStore = store;

        // The gil snapshot store is made first so the service can compare the gil read at login with the last known gil.
        var snapshots = Step("gil snapshot store", () => new GilSnapshotFileStore(dir, _clock, Log));
        _snapshotStore = snapshots;
        // Row evidence (one global file) and the per-character discovery log. Each is its own guarded step: when one fails to
        // build, the service runs with that feature off and everything else works as before.
        var evidence = Step("row evidence store", () => new EvidenceFileStore(dir, _clock, Log));
        var discovery = Step("message candidate store", () => new MessageCandidateFileStore(dir, _clock, Log));
        var service = Step(
            "ledger service",
            () => new LedgerService(
                store, () => _config.Ledger, Guid.NewGuid, line => Log.Debug("{Line}", line), line => Log.Warning("{Line}", line), snapshots,
                evidence: evidence, discovery: discovery, info: line => Log.Information("{Line}", line)));
        if (service is null)
        {
            return;
        }

        _ledger = service;
        var edit = Step("ledger edit service", () => new ManualEditService(store, _clock, Guid.NewGuid));
        var merge = Step("ledger merge service", () => new LedgerMergeService(store, _clock));
        // A fresh lookup per ledger-window rebuild, so a check-in's new figures show without reloading the plugin.
        Func<MarketLookup>? market = query is null ? null : () => new MarketLookup(query, _clock);
        Func<CharacterKey?> current = () => service.CurrentCharacter;

        if (edit is not null && merge is not null && market is not null && names is not null)
        {
            var editor = Step("ledger entry editor", () => new LedgerEntryEditor(edit, store, names, _clock, Log, () => _config.Theme));
            var mergeDialog = Step("ledger merge dialog", () => new LedgerMergeDialog(store, merge, current, Log, () => _config.Theme));
            // The sync dialog needs the gil snapshot store; without it the ledger window simply has no sync button.
            var syncDialog = snapshots is null
                ? null
                : Step("ledger sync dialog", () => new LedgerSyncDialog(
                    store, new SyncExportService(store, snapshots, _clock), new SyncImportService(store, snapshots, _clock), _clock, Log, () => _config.Theme));
            if (editor is not null && mergeDialog is not null)
            {
                _ledgerWindow = Step("ledger window", () => new LedgerWindow(store, market, names, _clock, current, editor, mergeDialog, Log, () => _config.Theme, service.RetainerSnapshots, service.ForgetRetainer, _config.Settings, SaveConfig, syncDialog));
                AddWindow("ledger entry editor", editor);
                AddWindow("ledger merge dialog", mergeDialog);
                AddWindow("ledger sync dialog", syncDialog);
            }
        }

        // Gil snapshots: the store, a recorder, and the tee the watchers receive instead of the bare service. If any piece
        // fails the watchers get the bare service and the ledger works as before.
        ILedgerSink sink = service;
        var recorder = snapshots is null ? null : Step("gil snapshot recorder", () => new GilSnapshotRecorder(snapshots, _clock));
        if (recorder is not null)
        {
            var tee = Step("gil snapshot tee", () => new GilSnapshotTee(service, recorder, Log));
            if (tee is not null)
            {
                sink = tee;
                // A transfer too small to be recorded at once still has to show in the player's gil.
                service.TransferBooked += recorder.RecordReading;
            }
        }

        if (snapshots is not null && names is not null)
        {
            _gilWindow = Step(
                "gil tracker window",
                () => new GilTrackerWindow(
                    store,
                    snapshots,
                    names,
                    _clock,
                    current,
                    GetGilPrefs,
                    SetGilPrefs,
                    () => _config.Theme,
                    TimeZoneInfo.Local,
                    Log,
                    ToggleLedger,
                    TogglePrices,
                    OpenSettings,
                    service.RetainerSnapshots,
                    () => _config.Ledger));
        }

        // Registered before the adapters so that, undone in reverse, it runs after they are unhooked: a logout (so gil
        // changes still inside their explain window, waiting purchases and trades, and an open retainer visit are
        // resolved or flushed rather than lost) and then one last drain.
        _undo.Add(("final ledger drain", () =>
        {
            try
            {
                sink.CharacterLoggedOut(_clock.UtcNow);
            }
            catch (Exception ex)
            {
                Log.Error("[LGT] final ledger logout failed: {Error}", LogScrub.Error(ex));
            }

            try
            {
                service.Drain(_clock.UtcNow);
            }
            catch (Exception ex)
            {
                Log.Error("[LGT] final ledger drain failed: {Error}", LogScrub.Error(ex));
            }
        }));

        var marketCapture = Step("ledger market capture", () => new LedgerMarketCapture(MarketBoard, sink, _clock, Log));
        AddUndo("ledger market capture", marketCapture);
        var messages = Step("ledger log messages", () => new LogMessageWatcher(ChatGui, sink, _clock, Log, id => GilCauseMap.KnownIds.Contains(id), forwardUnknown: true));
        AddUndo("ledger log messages", messages);
        var gil = Step("ledger gil watcher", () => new GilWatcher(ClientState, PlayerState, GameInventory, Condition, Framework, sink, _clock, Log));
        AddUndo("ledger gil watcher", gil);
        var craft = Step("ledger craft watcher", () => new CraftWatcher(Condition, GameInventory, Framework, sink, _clock, Log));
        AddUndo("ledger craft watcher", craft);
        // OI-122 (2026-12-12): leaving the summoning bell closes the retainer visit at once (the visit gap stays as the fallback).
        var retainers = Step("ledger retainer sales", () => new RetainerSaleWatcher(GameInventory, Condition, Framework, sink, service.CloseRetainerVisit, _clock, Log));
        AddUndo("ledger retainer sales", retainers);
    }

    // The plugin's own log file under <config>/logs. Built before anything logs; a failure leaves the plugin logging only to Dalamud.
    // Its first write failure is reported straight to Dalamud's log (never through the capturing wrapper, so it cannot recurse).
    private static PluginLogFile? OpenLogFile()
    {
        var raw = Log;
        try
        {
            return new PluginLogFile(Path.Combine(PluginInterface.GetPluginConfigDirectory(), "logs"), ex => raw.Warning("[LGT] the plugin log file had a problem ({Kind}); some lines may be missing from diagnostic reports", ex.GetType().Name));
        }
        catch (Exception ex)
        {
            raw.Warning("[LGT] the plugin log file could not be set up ({Kind}); diagnostic reports will have no log lines", ex.GetType().Name);
            return null;
        }
    }

    // Who is logged in now, for the report and its name replacement: the ledger's current character, and the game's own reading.
    private IReadOnlyList<CharacterKey> LoggedInCharacters()
    {
        var list = new List<CharacterKey>();
        if (_ledger?.CurrentCharacter is { } current)
        {
            list.Add(current);
        }

        try
        {
            if (PlayerState.IsLoaded)
            {
                var key = new CharacterKey(PlayerState.CharacterName, PlayerState.HomeWorld.Value.Name.ExtractText());
                if (!string.IsNullOrWhiteSpace(key.Name) && !list.Contains(key))
                {
                    list.Add(key);
                }
            }
        }
        catch (Exception)
        {
            // Not logged in, or the game's data is not readable now: the ledger's character (if any) is all there is.
        }

        return list;
    }

    // OI-128 (2026-12-12): about every 10 seconds, the names the plugin can see now (the logged-in character, the game's retainer
    // list and the ledger's retainer records) go into the known-names file. The file is written only when a name is new.
    private void NoteNames()
    {
        if (_knownNames is null)
        {
            return;
        }

        var now = _clock.UtcNow;
        if (now - _namesNoted < TimeSpan.FromSeconds(10))
        {
            return;
        }

        _namesNoted = now;
        try
        {
            var retainers = RetainerRosterNames.Read().Concat((_ledger?.RetainerSnapshots() ?? Array.Empty<RetainerSnapshot>()).Select(r => r.RetainerName));
            var failed = _knownNames.Add(LoggedInCharacters().Select(k => k.Name), retainers);
            if (failed is not null)
            {
                Log.Warning("[LGT] the known-names file could not be written ({Kind}); diagnostic reports still replace the names on record", failed);
            }
        }
        catch (Exception ex)
        {
            if (!_namesFailureLogged)
            {
                _namesFailureLogged = true;
                Log.Warning("[LGT] noting names for diagnostic reports failed ({Kind}; further failures are not logged)", ex.GetType().Name);
            }
        }
    }

    // The report header's host lines. Each is read on its own; one that throws says so instead of stopping the report.
    private static IReadOnlyList<KeyValuePair<string, string?>> DiagnosticEnvironment()
    {
        var list = new List<KeyValuePair<string, string?>>();
        void Add(string label, Func<string?> read)
        {
            string? value;
            try
            {
                value = read();
            }
            catch (Exception ex)
            {
                value = "(could not be read: " + ex.GetType().Name + ")";
            }

            list.Add(new KeyValuePair<string, string?>(label, value));
        }

        Add("Dalamud version", () => PluginInterface.GetDalamudVersion().Version.ToString());
        Add("Dalamud API level (plugin)", () => PluginInterface.Manifest.DalamudApiLevel.ToString(CultureInfo.InvariantCulture));
        Add("Dev plugin", () => PluginInterface.IsDev.ToString(CultureInfo.InvariantCulture));
        Add("Game version", () => DataManager.GameData.Repositories.TryGetValue("ffxiv", out var repo) ? repo.Version : null);
        Add("Game language", () => ClientState.ClientLanguage.ToString());
        Add("Logged in", () => ClientState.IsLoggedIn.ToString(CultureInfo.InvariantCulture));
        Add("Operating system", () => RuntimeInformation.OSDescription);
        Add(".NET runtime", () => Environment.Version.ToString());
        return list;
    }

    // Folders that hold the user name in their path and are named by a label instead: the plugin's own install folder.
    private static IReadOnlyList<DiagnosticPath> DiagnosticPaths()
    {
        try
        {
            var folder = PluginInterface.AssemblyLocation.DirectoryName;
            return string.IsNullOrWhiteSpace(folder) ? Array.Empty<DiagnosticPath>() : new[] { new DiagnosticPath(folder, "<plugin-folder>") };
        }
        catch (Exception)
        {
            return Array.Empty<DiagnosticPath>();
        }
    }

    private void AddUndo(string what, IDisposable? item)
    {
        if (item is not null)
        {
            _undo.Add((what, item.Dispose));
        }
    }

    // Reads every stored history once so the cache check knows each item's newest Universalis stamp. No network.
    /// <summary>Ids of reach worlds no data center in the last list a check saw contains; null while no list is known (nothing is greyed, nothing is fetched).</summary>
    private static IReadOnlySet<uint>? UnlistedWorldIds(CheckInService? check, IWorldInfo world, TravelReachKind reachKind)
    {
        var list = check?.LastKnownDataCenters;
        if (list is null)
        {
            return null;
        }

        var reach = TravelReachResolver.Resolve(reachKind, world).Worlds;
        return DataCenterMap.Map(reach, list).Unlisted.Select(w => w.Id).ToHashSet();
    }

    private static NewestStampIndex BuildIndex(IHistoryStore store)
    {
        var timer = Stopwatch.StartNew();
        var index = new NewestStampIndex();
        var items = 0;
        foreach (var (scope, itemId) in store.ListItems())
        {
            index.AddRange(store.ReadItem(scope, itemId));
            items++;
        }

        Log.Information("[LGT] indexed {Items} stored items in {Ms} ms", items, timer.ElapsedMilliseconds);
        return index;
    }

    private static uint? HomeWorldId() => PlayerState.IsLoaded ? PlayerState.HomeWorld.RowId : null;

    private static T? Step<T>(string what, Func<T> make)
        where T : class
    {
        try
        {
            return make();
        }
        catch (Exception ex)
        {
            Log.Error("[LGT] startup step failed, continuing without it: {Step}: {Error}", what, LogScrub.Error(ex));
            return null;
        }
    }

    private static bool? Step(string what, Func<bool> make)
    {
        try
        {
            return make();
        }
        catch (Exception ex)
        {
            Log.Error("[LGT] startup step failed, continuing without it: {Step}: {Error}", what, LogScrub.Error(ex));
            return null;
        }
    }

    private void AddWindow(string what, Window? window)
    {
        if (window is null)
        {
            return;
        }

        Step(what + " registration", () =>
        {
            _windows.AddWindow(window);
            return true;
        });
    }

    private void SaveConfig()
    {
        try
        {
            if (ConfigLoadPolicy.ShouldBackUpBeforeSave(_configOutcome, _configBackedUp))
            {
                var file = PluginInterface.ConfigFile.FullName;
                AtomicFile.CopyToBad(file, _clock.UtcNow);
                _configBackedUp = true;
                Log.Warning("[LGT] the configuration did not load cleanly; the existing file was copied to a .bad name before saving");
            }

            // Before the first save under the shared theme library, which older versions cannot read back. A failed copy
            // skips this save, so the old file stays as it was, and the next save tries again.
            if (!_preLibraryBackedUp)
            {
                if (PreLibraryBackup.Ensure(PluginInterface.ConfigFile.FullName))
                {
                    Log.Information("[LGT] the configuration was copied aside before the first save that older versions cannot read");
                }

                _preLibraryBackedUp = true;
            }

            PluginInterface.SavePluginConfig(_config);
        }
        catch (Exception ex)
        {
            Log.Error("[LGT] could not save the configuration: {Error}", LogScrub.Error(ex));
        }
    }

    // The front page is the gil tracker; the price watch list (MainWindow) has its own toggle. If the gil tracker could
    // not be built, the front page falls back to the watch list so there is still something to open.
    private void ToggleMain()
    {
        if (_gilWindow is not null)
        {
            _gilWindow.IsOpen = !_gilWindow.IsOpen;
            return;
        }

        TogglePrices();
    }

    private void TogglePrices()
    {
        if (_main is not null)
        {
            _main.IsOpen = !_main.IsOpen;
        }
    }

    private Core.Ledger.Balance.GilViewPrefs GetGilPrefs(CharacterKey character) =>
        _config.GilViewPrefs.TryGetValue(Core.Ledger.Balance.GilViewPrefs.KeyFor(character), out var prefs) && prefs is not null
            ? prefs
            : Core.Ledger.Balance.GilViewPrefs.Default;

    private void SetGilPrefs(CharacterKey character, Core.Ledger.Balance.GilViewPrefs prefs)
    {
        _config.GilViewPrefs[Core.Ledger.Balance.GilViewPrefs.KeyFor(character)] = prefs;
        SaveConfig();
    }

    // Open toggles the window; when it was already open (now closed) it is reopened on the newly chosen item.
    private static void ShowCrossWorld(CrossWorldWindow window, uint itemId, Core.Models.Quality quality, string title)
    {
        window.Open(itemId, quality, title);
        if (!window.IsOpen)
        {
            window.IsOpen = true;
        }
    }

    private void ToggleLedger()
    {
        if (_ledgerWindow is not null)
        {
            _ledgerWindow.IsOpen = !_ledgerWindow.IsOpen;
        }
    }

    // The themes saved before the folder was shared are copied into it, each once. The old folder is left alone.
    private static bool ImportOldThemes(string dir)
    {
        var result = LedgerThemes.ImportOldThemes(
            dir,
            (step, ex) => Log.Warning("[LGT] saved themes: the {Step} step failed ({Kind})", step, ex.GetType().Name));
        if (!result.AlreadyDone)
        {
            Log.Information(
                "[LGT] saved themes imported: {Copied} copied, {Renamed} renamed, {Same} already there, {Skipped} skipped",
                result.Copied, result.Renamed, result.Same, result.Skipped);
        }

        return true;
    }

    private void OpenSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.IsOpen = true;
        }
    }

    private void RunCheck()
    {
        if (_main is not null)
        {
            _main.IsOpen = true;
            _main.RunCheck();
        }
    }

    private void OnUpdate(IFramework framework)
    {
        try
        {
            var failed = _ingest?.Drain(_clock.UtcNow) ?? 0;
            if (failed > 0 && !_drainLogged)
            {
                _drainLogged = true;
                Log.Warning("[LGT] {Count} captured items could not be written (further counts are not logged)", failed);
            }
        }
        catch (Exception ex)
        {
            if (!_drainLogged)
            {
                _drainLogged = true;
                Log.Error("[LGT] capture drain failed: {Error} (further failures are not logged)", LogScrub.Error(ex));
            }
        }

        NoteNames();
        if (_ledger is null)
        {
            return;
        }

        try
        {
            var failed = _ledger.Drain(_clock.UtcNow);
            if (failed != _lastLedgerFailures)
            {
                _lastLedgerFailures = failed;
                if (failed > 0)
                {
                    Log.Warning("[LGT] {Count} ledger events or writes failed in the last drain (logged again only when the count changes)", failed);
                }
            }
        }
        catch (Exception ex)
        {
            if (!_ledgerDrainLogged)
            {
                _ledgerDrainLogged = true;
                Log.Error("[LGT] ledger drain failed: {Error} (further failures are not logged)", LogScrub.Error(ex));
            }
        }
    }
}
