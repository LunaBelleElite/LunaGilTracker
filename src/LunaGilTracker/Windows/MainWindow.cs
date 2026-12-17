using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Backfill;
using LunaGilTracker.Core.CheckIn;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Scope;
using LunaGilTracker.Core.Settings;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui;
using LunaGilTracker.Core.Ui.Tips;
using LunaGilTracker.Core.Ui.Windows;
using LunaGilTracker.Core.Universalis;
using LunaGilTracker.Core.WatchList;
using LunaGilTracker.Windows.Theme;
using LunaPluginsLibrary.Tables;
using LunaPluginsLibrary.Ui;

namespace LunaGilTracker.Windows;

/// <summary>
/// The "Luna Gil Tracker" window: the watch-list table, the add box, and the Check prices controls.
/// It reaches the network only through <see cref="CheckInService"/>, and only when the user presses Check
/// (never on open, hover or draw). Compile-checked only: how it looks and behaves in game is unverified.
/// </summary>
public sealed class MainWindow : Window, IDisposable
{
    private const int SearchMax = 8;
    // Each rebuild reads every watched item's history file, so it runs when something changed (_dirty) or, to keep the age columns
    // fresh, at most this often. It was every second.
    private const double RefreshSeconds = 15.0;
    private static readonly Vector4 FlagColor = new(0.45f, 0.9f, 0.45f, 1f);
    private static readonly Vector4 WarnColor = new(1f, 0.75f, 0.3f, 1f);

    private readonly CheckInService _check;
    private readonly WatchListService _watch;
    private readonly IPriceQuery _query;
    private readonly IItemNames _names;
    private readonly IWorldInfo _world;
    private readonly TrackerSettings _settings;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private readonly Action<WatchEntry> _openHistory;
    private readonly Action _openSettings;
    private readonly Func<IReadOnlyList<string>?> _dataCenters;
    private readonly Action? _saveSettings;
    private readonly Action? _toggleLedger;
    private readonly Action<uint, Quality, string>? _openCrossWorld;
    private readonly Action<IReadOnlyList<WatchEntry>, CheckInSummary, DateTimeOffset>? _onChecked;
    private readonly ISalesHistoryQuery? _sales;
    private bool _salesFailureLogged;

    // The question a Check press is waiting on (draw thread only). Nothing is sent until the flow reaches StartRun.
    private enum CheckStage
    {
        None,
        OverCeiling,
    }

    private CheckStage _stage;
    private IReadOnlyList<WatchEntry> _flowEntries = Array.Empty<WatchEntry>();
    private CheckInPlan? _flowPlan;
    private int _confirmTotal;
    private int _confirmCeiling;
    private CheckInPlan? _lastPlan;

    // Past-sales row notes by item id: written by the background task, read by Draw.
    private readonly object _pastLock = new();
    private readonly Dictionary<uint, RowPastSales> _pastNotes = new();

    // 2026-12-15 (1.11.0.0): the slow background past-sales run (PastSalesRunner). Never inside a check: a check pauses it first and
    // starts it again when it ends. The line and the short result are written by the run's tasks and read by Draw only.
    private readonly PastSalesRunner? _past;
    private readonly object _pastGate = new();
    private volatile CancellationTokenSource? _pastCts;
    private volatile bool _pastOurs;
    private volatile bool _disposed;
    private volatile string _pastLine = string.Empty;
    private volatile string _pastDoneLine = string.Empty;
    // Draw thread only: Check was pressed while a past-sales run was going; the check is planned and started once it has stopped.
    private Task? _pausing;
    private IReadOnlyList<WatchEntry>? _pendingEntries;
    // Draw thread only: the check being set up paused a background run of ours, so declining its prompt starts that run again.
    private bool _resumeAfterDecline;
    // The entries the last background run started with: a snapshot taken on the draw thread, so a resume from any thread reads no live list.
    private volatile IReadOnlyList<WatchEntry> _backgroundEntries = Array.Empty<WatchEntry>();

    // Check run state: written by the background task, read by Draw.
    private CancellationTokenSource? _cts;
    private Task? _runTask;
    private volatile bool _running;
    private volatile string _progressText = string.Empty;
    private volatile string _resultLine = string.Empty;
    private readonly object _failureLock = new();
    private readonly Dictionary<(MarketScope Scope, uint ItemId), (FetchFailureKind Kind, int? Http)> _failures = new();

    // Draw-thread state.
    private bool _drewFailureLogged;
    private bool _refreshFailed;
    private bool _refreshFailureLogged;
    private DateTimeOffset _lastRefresh = DateTimeOffset.MinValue;
    private bool _dirty = true;
    private IReadOnlyList<WatchRow> _rows = Array.Empty<WatchRow>();
    private string _summaryLine = string.Empty;
    private string _addSearch = string.Empty;
    private string _lastSearch = string.Empty;
    private IReadOnlyList<(uint Id, string Name)> _matches = Array.Empty<(uint Id, string Name)>();
    private uint _addItemId;
    private string _addItemLabel = string.Empty;
    private int _addQuality;
    private string _addTarget = string.Empty;
    private readonly Func<ThemeSettings> _getTheme;
    private string _message = string.Empty;
    private WatchEntry? _editEntry;
    private string _editTarget = string.Empty;
    private bool _openEditPopup;
    private readonly SortableTable<WatchRow> _table;
    // 2026-12-16 (1.13.0.0): ImGui keeps its own copy of the sort, which the table can adopt on its first frame. _tableDrew is set by the
    // table's footer callback (it runs only when the table really began); _tableSortChecked makes the saved-sort re-push happen once.
    private bool _tableDrew;
    private bool _tableSortChecked;

    /// <summary>Creates the window. Nothing is fetched here.</summary>
    /// <param name="check">The check-in service (the only path to the network).</param>
    /// <param name="watch">The watch list.</param>
    /// <param name="query">Price source for the table.</param>
    /// <param name="names">Item names and search.</param>
    /// <param name="world">Home world and known worlds.</param>
    /// <param name="settings">The user's settings (default scope, sort state).</param>
    /// <param name="clock">The clock.</param>
    /// <param name="log">The plugin log.</param>
    /// <param name="openHistory">Opens the history view for an entry.</param>
    /// <param name="openSettings">Opens the settings window.</param>
    /// <param name="dataCenters">Supplies the known data-center names, or null when no list is available (data-center entries are then refused).</param>
    /// <param name="saveSettings">Called after the table sort changes so it can be persisted; may be null.</param>
    /// <param name="toggleLedger">Opens or closes the ledger window; when null the Ledger button is not drawn.</param>
    /// <param name="openCrossWorld">Opens the across-worlds window for an item and quality; when null the menu item is not drawn.</param>
    /// <param name="getTheme">Supplies the colour theme, read each frame; null means the default theme.</param>
    /// <param name="sales">Stored past sales for the Last sale and Sales/day columns; null leaves them empty.</param>
    /// <param name="onChecked">Told after a check has finished: the watch list as it was at the start, what the check did, and when it started. It must not block.</param>
    /// <param name="pastSales">The background past-sales runner; null leaves past sales out (no line, no automatic fetch).</param>
    public MainWindow(
        CheckInService check,
        WatchListService watch,
        IPriceQuery query,
        IItemNames names,
        IWorldInfo world,
        TrackerSettings settings,
        IClock clock,
        IPluginLog log,
        Action<WatchEntry> openHistory,
        Action openSettings,
        Func<IReadOnlyList<string>?>? dataCenters = null,
        Action? saveSettings = null,
        Action? toggleLedger = null,
        Action<uint, Quality, string>? openCrossWorld = null,
        Func<ThemeSettings>? getTheme = null,
        ISalesHistoryQuery? sales = null,
        Action<IReadOnlyList<WatchEntry>, CheckInSummary, DateTimeOffset>? onChecked = null,
        PastSalesRunner? pastSales = null)
        : base("Luna Gil Tracker: Price Watch List###LunaGilTrackerMain", ImGuiWindowFlags.None, false)
    {
        _getTheme = getTheme ?? (() => new ThemeSettings());
        _check = check;
        _watch = watch;
        _query = query;
        _names = names;
        _world = world;
        _settings = settings;
        _clock = clock;
        _log = log;
        _openHistory = openHistory;
        _openSettings = openSettings;
        _dataCenters = dataCenters ?? (() => null);
        _saveSettings = saveSettings;
        _toggleLedger = toggleLedger;
        _openCrossWorld = openCrossWorld;
        _sales = sales;
        _onChecked = onChecked;
        _past = pastSales;
        if (_past is not null)
        {
            _past.Completed += OnPastSalesCompleted;
        }

        // 2026-12-16 (1.13.0.0): the watch list is a library SortableTable. The saved sort is a WatchColumn NAME; WatchSortMapping turns it
        // into the DISPLAY index (the enum order is not the display order). An empty or unknown name starts in the natural (default) order.
        _table = new SortableTable<WatchRow>("##watch2", WatchColumns(), null, null, new SortableTableOptions<WatchRow>
        {
            TableFlags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingStretchProp,
            FreezeRows = 1,
            AllowUnsorted = true,
            StartLevels = WatchSortMapping.StartLevels(settings.SortColumn, settings.SortDescending),
            ChangedLevels = SaveWatchSort,
            DrawFooter = () => _tableDrew = true,
            // A stable id (not the row position), so a re-sort while the right-click menu is open leaves it on its own row.
            RowId = row => HashCode.Combine(row.Entry.ItemId, row.Entry.Quality, row.Entry.Scope),
        });

        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(640, 320), MaximumSize = new Vector2(4000, 4000) };
    }

    /// <summary>
    /// Cancels a running check and any past-sales run (background or one-item), and waits up to two seconds in all for them to stop so
    /// they cannot write after the plugin is gone. No new past-sales run starts once this has been called.
    /// </summary>
    public void Dispose()
    {
        lock (_pastGate)
        {
            _disposed = true;
        }

        if (_past is not null)
        {
            _past.Completed -= OnPastSalesCompleted;
        }

        try
        {
            _cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        // Cancels whatever past-sales run is going; the delay and the request both take the token, so this is quick.
        var pausing = _past?.PauseAsync();
        try
        {
            var deadline = TimeSpan.FromSeconds(2);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            _runTask?.Wait(deadline);
            if (pausing is not null)
            {
                var left = deadline - watch.Elapsed;
                pausing.Wait(left > TimeSpan.Zero ? left : TimeSpan.Zero);
            }
        }
        catch (Exception)
        {
            // The run catches and logs its own failures; nothing more can be done here.
        }
    }

    private IDisposable? _themeScope;

    /// <summary>Pushes the ledger theme before the window opens; PostDraw pops it.</summary>
    public override void PreDraw()
    {
        _themeScope?.Dispose();
        _themeScope = LedgerStyle.Push(LedgerThemes.Resolve(_getTheme()));
    }

    /// <summary>Pops the theme PreDraw pushed.</summary>
    public override void PostDraw()
    {
        _themeScope?.Dispose();
        _themeScope = null;
    }

    /// <summary>Draws the window. Never throws: a failure is logged once and the frame is abandoned.</summary>
    public override void Draw()
    {
        try
        {
            RefreshSafely();
            DrawControls();
            ImGui.Separator();
            DrawAddBox();
            ImGui.Separator();
            DrawTable();
            DrawEditPopup();
        }
        catch (Exception ex)
        {
            if (!_drewFailureLogged)
            {
                _drewFailureLogged = true;
                _log.Error("[LGT] main window draw failed: {Error} (further draw failures are not logged)", LogScrub.Error(ex));
            }
        }
    }

    // A failing refresh keeps the last good rows, says so once on screen and logs once, instead of blanking the window every frame.
    private void RefreshSafely()
    {
        try
        {
            Refresh();
            _refreshFailed = false;
        }
        catch (Exception ex)
        {
            _refreshFailed = true;
            if (!_refreshFailureLogged)
            {
                _refreshFailureLogged = true;
                _log.Error("[LGT] main window refresh failed: {Error} (further refresh failures are not logged)", LogScrub.Error(ex));
            }
        }

        if (_refreshFailed)
        {
            ImGui.TextDisabled("Could not refresh the list.");
            Tip.Last(PromptTips.RefreshFailed);
        }
    }

    private void Refresh()
    {
        var now = _clock.UtcNow;
        if (!_dirty && (now - _lastRefresh).TotalSeconds < RefreshSeconds)
        {
            return;
        }

        _dirty = false;
        _lastRefresh = now;
        // Not while a check runs: the full plan reads the backfill state, which the running check is also using. Nor while a one-item
        // past-sales run goes (it may be fetching the data-center list). The background run is fine: it only reads the list it already
        // has and writes the state atomically, so the plan after a check is not held back for the hour it can take.
        if (!_running && _pausing is null && (_past is null || !_past.IsRunning || _pastOurs))
        {
            var full = _check.PlanCheck(_watch.Entries);
            _lastPlan = full;
            // The limiter's own line counts the data-center list too, so its parts always sum to the total.
            _summaryLine = string.IsNullOrEmpty(full.Verdict.SummaryLine)
                ? UiText.BackfillSummaryLine(
                    full.Backfill.ItemsToCheck, full.Backfill.TotalRequests, full.Backfill.AggregatedRequests,
                    full.Backfill.ListingRequests, full.Backfill.HistoryRequestCount, full.Backfill.FreshItems,
                    full.Backfill.DataCenterListRequests)
                : full.Verdict.SummaryLine;
            if (full.Check.Fresh.Count > 0)
            {
                _summaryLine += " " + UiText.RecheckWhenText(full.Check.Fresh);
            }
        }

        // One cache per rebuild, so the status and the row builder do not each re-read the same history file.
        var reads = new MemoizingPriceQuery(_query);
        MarketScope? home = string.IsNullOrWhiteSpace(_world.HomeWorldName)
            ? null
            : new MarketScope(ScopeKind.World, _world.HomeWorldName!.Trim());

        RowCheckStatus? Status(WatchEntry e)
        {
            var last = _check.LastStored(e.Scope, e.ItemId);

            FetchFailureKind? kind = null;
            int? http = null;
            lock (_failureLock)
            {
                if (_failures.TryGetValue((e.Scope, e.ItemId), out var f))
                {
                    kind = f.Kind;
                    http = f.Http;
                }
            }

            return last is null && kind is null ? null : new RowCheckStatus(last, kind, http);
        }

        RowPastSales? PastNote(WatchEntry e)
        {
            lock (_pastLock)
            {
                return _pastNotes.TryGetValue(e.ItemId, out var n) ? n : null;
            }
        }

        var rows = WatchRows.Build(
            reads, _names, now, home, Status, TimeSpan.FromHours(_settings.StaleAfterHours),
            PastNote, _sales, LogSalesFailure, WorldNameOf);
        // The natural order; the table sorts a click on top of it (ties keep this order).
        _rows = WatchSort.Default(rows);
    }

    private void LogSalesFailure(Exception ex)
    {
        if (!_salesFailureLogged)
        {
            _salesFailureLogged = true;
            _log.Error("[LGT] reading past sales failed: {Error} (further failures are not logged)", LogScrub.Error(ex));
        }
    }

    private void DrawControls()
    {
        // Check was pressed while past sales were going: the run has stopped now, so plan and start the check.
        if (_pausing is { IsCompleted: true })
        {
            _pausing = null;
            var pending = _pendingEntries;
            _pendingEntries = null;
            if (pending is not null)
            {
                BeginCheckNow(pending);
            }
        }

        var pastPausing = _pausing is not null;
        var running = _running || pastPausing;
        if (running)
        {
            ImGui.BeginDisabled();
        }

        try
        {
            if (ImGui.Button("Check prices"))
            {
                StartCheck();
            }

            Tip.Last(PriceTips.CheckPrices);
        }
        finally
        {
            if (running)
            {
                ImGui.EndDisabled();
            }
        }

        ImGui.SameLine();
        if (_running)
        {
            if (ImGui.Button("Cancel"))
            {
                _cts?.Cancel();
            }

            Tip.Last(PriceTips.Cancel);

            ImGui.SameLine();
        }

        ImGui.SameLine();
        if (ImGui.Button("Settings"))
        {
            _openSettings();
        }

        Tip.Last(PriceTips.Settings);

        if (_toggleLedger is not null)
        {
            ImGui.SameLine();
            if (ImGui.Button(LedgerWindowText.LedgerButton))
            {
                _toggleLedger();
            }

            if (ImGui.IsItemHovered())
            {
                Tip.Show(LedgerWindowText.LedgerButtonTooltip);
            }
        }

        ImGui.TextWrapped(_summaryLine);
        if (!running && _lastPlan is { ReachUnknown: true } unknown)
        {
            ImGui.TextDisabled(UiText.OtherWorldsLaterText);
        }

        if (pastPausing)
        {
            ImGui.TextUnformatted(UiText.PastSalesPausingForCheckText);
        }
        else if (running)
        {
            ImGui.TextUnformatted(_progressText);
        }
        else if (_stage != CheckStage.None)
        {
            DrawStagePrompt();
        }
        else if (_resultLine.Length > 0)
        {
            ImGui.TextWrapped(_resultLine);
        }

        DrawPastSalesLine();

        if (_watch.IsNewerFormat)
        {
            ImGui.TextColored(WarnColor, "The watch list was saved by a newer version. It is shown but cannot be changed.");
        }
        else if (_watch.NeedsSetAside)
        {
            ImGui.TextColored(WarnColor, "The watch list file could not be read, so changes are refused until it is set aside.");
        }
        else if (_watch.SkippedOnLoad > 0)
        {
            ImGui.TextColored(WarnColor, _watch.SkippedOnLoad.ToString(CultureInfo.InvariantCulture) + " watch-list entries could not be loaded.");
        }
    }

    // The muted past-sales line under the check area: where the slow background run is, with a button that stops only that run; after it, its
    // short result until the next check starts. Past sales are never described as part of the check.
    private void DrawPastSalesLine()
    {
        var line = _pastLine;
        if (line.Length > 0)
        {
            ImGui.TextDisabled(line);
            ImGui.SameLine();
            if (ImGui.SmallButton("Stop past sales##lgt-bg"))
            {
                StopPastSales();
            }

            Tip.Last(PriceTips.StopPastSales);
            return;
        }

        var done = _pastDoneLine;
        if (done.Length > 0 && !_running)
        {
            ImGui.PushTextWrapPos(0f);
            try
            {
                ImGui.TextDisabled(done);
            }
            finally
            {
                ImGui.PopTextWrapPos();
            }
        }
    }

    // Cancels the background run only; a check is not touched.
    private void StopPastSales()
    {
        try
        {
            _pastCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    /// <summary>
    /// True while a check is running, being set up (waiting for past sales to make way) or asking a question. The history window's Fetch
    /// past sales button is off during this. Read it on the draw thread only.
    /// </summary>
    public bool CheckInProgress => _running || _pausing is not null || _stage != CheckStage.None;

    /// <summary>
    /// Starts the slow background past-sales run again, after a one-item run had paused it, over the entries that run started with. Does
    /// nothing while a check is running or asking (the check starts it again when it ends), when one is already going, or after the window
    /// was disposed. Safe from any thread: it reads no live list.
    /// </summary>
    /// <param name="world">World data taken on the draw thread, or null.</param>
    public void ResumePastSales(WorldSnapshot? world) => StartBackground(_backgroundEntries, world, afterCheck: false);

    // Starts the background run when items are due. Either from the end of a check (afterCheck, while _running is still true, so no
    // other check can begin) or later (refused while a check runs). Registration happens under _pastGate, as does _running = true in
    // StartRun, so a check either sees this run and pauses it, or this call sees the check and does not start.
    private void StartBackground(IReadOnlyList<WatchEntry> entries, WorldSnapshot? world, bool afterCheck)
    {
        var past = _past;
        if (past is null)
        {
            return;
        }

        try
        {
            lock (_pastGate)
            {
                if (_disposed || past.IsRunning || (!afterCheck && (_running || _stage != CheckStage.None || _pausing is not null)))
                {
                    return;
                }

                if (past.ItemsDue(entries, world).Count == 0)
                {
                    return;
                }

                var cts = new CancellationTokenSource();
                _pastCts = cts;
                _pastOurs = true;
                _backgroundEntries = entries;
                _pastLine = UiText.PastSalesProgressLine(new PastSalesProgress(0, 0, 0, 0, 0, PastSalesPhase.Waiting, 0, 0, 0));
                _pastDoneLine = string.Empty;
                var progress = new InlineProgress<PastSalesProgress>(p => _pastLine = UiText.PastSalesProgressLine(p));
                // RunAsync registers the run before its first await, so by the time this returns a check's PauseAsync can see it.
                _ = RunBackgroundAsync(past, entries, progress, world, cts);
            }
        }
        catch (Exception ex)
        {
            _pastOurs = false;
            _pastLine = string.Empty;
            _log.Error("[LGT] past sales could not be started: {Error}", LogScrub.Error(ex));
            _pastDoneLine = "Past sales could not be started. See the log.";
        }
    }

    private async Task RunBackgroundAsync(
        PastSalesRunner past, IReadOnlyList<WatchEntry> entries, IProgress<PastSalesProgress> progress, WorldSnapshot? world, CancellationTokenSource cts)
    {
        try
        {
            await past.RunAsync(entries, PastSalesMode.Background, progress, cts.Token, world).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Never thrown into anything: shown as a muted line.
            _log.Error("[LGT] past sales failed: {Error}", LogScrub.Error(ex));
            _pastDoneLine = "Past sales stopped unexpectedly. See the log.";
        }
        finally
        {
            _pastOurs = false;
            _pastLine = string.Empty;
            _pastCts = null;
            cts.Dispose();
            _dirty = true;
        }
    }

    // Every run's end, background or one-item: the row notes follow the result, and a background run's short result is kept for the line.
    private void OnPastSalesCompleted(PastSalesResult result)
    {
        try
        {
            var notes = PastSalesRowNotes.Build(result, DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime));
            lock (_pastLock)
            {
                foreach (var (id, note) in notes)
                {
                    if (note is null)
                    {
                        _pastNotes.Remove(id);
                    }
                    else
                    {
                        _pastNotes[id] = note;
                    }
                }
            }

            if (result.Mode == PastSalesMode.Background)
            {
                _pastDoneLine = UiText.PastSalesDoneLine(result);
            }

            foreach (var p in result.WriteProblems)
            {
                _log.Warning("[LGT] history write problem for {0} item {1}: {2}", p.Scope.Name, p.ItemId, p.Error is { } error ? LogScrub.Paths(error) : p.Outcome?.ToString() ?? "unknown");
            }

            _dirty = true;
        }
        catch (Exception ex)
        {
            _log.Error("[LGT] past sales notes failed: {Error}", LogScrub.Error(ex));
        }
    }

    /// <summary>
    /// Starts a check exactly as pressing Check prices does. Does nothing while a check is
    /// already running. Call it only from a user action such as the check command.
    /// </summary>
    public void RunCheck() => StartCheck();

    /// <summary>Rebuilds the rows on the next draw, after something outside this window changed the watch list.</summary>
    public void WatchListChanged() => _dirty = true;

    private void StartCheck() => BeginCheck(_watch.Entries.ToList());

    // Plans the check (no request is sent), then asks the over-ceiling confirmation when the total is
    // past the ceiling (no kind needs approval any more, 2026-12-12). Only StartRun sends anything.
    private void BeginCheck(IReadOnlyList<WatchEntry> entries)
    {
        if (_running || _pausing is not null)
        {
            return;
        }

        // The check has priority: a past-sales run is stopped first (what it finished stays saved, and it starts again after the check).
        // Planning waits for it because the plan reads the same record the run writes; DrawControls carries on once it has stopped.
        if (_past is { IsRunning: true } past)
        {
            _pendingEntries = entries;
            _resultLine = string.Empty;
            // Only a background run of ours is started again after a declined prompt; a one-item run is not restarted.
            _resumeAfterDecline = _pastOurs;
            _pausing = past.PauseAsync();
            return;
        }

        _resumeAfterDecline = false;
        BeginCheckNow(entries);
    }

    private void BeginCheckNow(IReadOnlyList<WatchEntry> entries)
    {
        _flowEntries = entries;
        _resultLine = string.Empty;
        _stage = CheckStage.None;
        _flowPlan = _check.PlanCheck(entries);
        ContinueFlow();
    }

    private void ContinueFlow()
    {
        var plan = _flowPlan;
        if (plan is null)
        {
            _stage = CheckStage.None;
            return;
        }

        if (plan.NeedsConfirmation)
        {
            _confirmTotal = plan.Verdict.Total;
            _confirmCeiling = plan.Verdict.Ceiling;
            _stage = CheckStage.OverCeiling;
            return;
        }

        _stage = CheckStage.None;
        StartRun(_flowEntries, new CheckConfirmation());
    }

    private void DrawStagePrompt()
    {
        if (_stage == CheckStage.OverCeiling)
        {
            ImGui.TextWrapped(UiText.OverCeilingText(_confirmTotal, _confirmCeiling));
            if (ImGui.Button(UiText.OverCeilingSendLabel(_confirmTotal) + "##ceiling"))
            {
                _stage = CheckStage.None;
                StartRun(_flowEntries, new CheckConfirmation
                {
                    ConfirmedRequests = _confirmTotal,
                });
            }

            Tip.Last(PromptTips.Send);

            ImGui.SameLine();
            if (ImGui.Button(UiText.OverCeilingCancelLabel + "##ceiling"))
            {
                _stage = CheckStage.None;
                _resultLine = "Nothing was sent.";
                RestartBackgroundAfterDecline();
            }

            Tip.Last(PromptTips.CancelSend);
        }
    }

    // 2026-12-16: the check that was declined had paused a background run of ours, and only a check's end started it again, so a declined
    // prompt left it stopped. Draw thread: the world is taken here. A cancelled or busy check still does not restart it (that is the design).
    private void RestartBackgroundAfterDecline()
    {
        if (!_resumeAfterDecline)
        {
            return;
        }

        _resumeAfterDecline = false;
        WorldSnapshot? world = null;
        try
        {
            world = _check.SnapshotWorld();
        }
        catch (Exception ex)
        {
            _log.Error("[LGT] world snapshot failed; past sales read the world live: {Error}", LogScrub.Error(ex));
        }

        StartBackground(_backgroundEntries, world, afterCheck: false);
    }

    private void RecordOutcome(CheckInSummary summary)
    {
        var failedIds = summary.FailedItems.Select(f => f.ItemId).Distinct().ToList();
        lock (_failureLock)
        {
            foreach (var f in summary.Plan.ToFetch)
            {
                foreach (var id in f.ItemIds)
                {
                    _failures.Remove((f.Scope, id));
                }
            }

            foreach (var (scope, id) in summary.FailedItems)
            {
                _failures[(scope, id)] = (summary.Failure ?? FetchFailureKind.NoData, null);
            }
        }

        // Removed 2026-12-15 (1.11.0.0): RecordPastSalesNotes(summary), which built the row past-sales notes from the check's summary. A check
        // sends no past sales now (its summary lists are always empty); OnPastSalesCompleted builds them from the runner's result.
        string line;
        if (summary.Cancelled)
        {
            line = UiText.CancelledLine(summary.ItemsWritten, summary.ItemsRequested);
        }
        else if (summary.NotSentOverCeiling)
        {
            line = "Nothing was sent: the check grew past your request limit. Press Check prices to review it.";
        }
        else if (summary.TotalRequestsSent == summary.RequestsSent)
        {
            // No listings, past-sales or data-center-list request went out: the v0.1 line says everything.
            var result = new FetchResult(Array.Empty<PriceSnapshot>(), failedIds, summary.RequestsSent, summary.RequestsFailed, summary.Failure);
            line = UiText.CheckResultLine(result, summary.ItemsRequested);
        }
        else
        {
            var failedItems = summary.HistoryFailures.Select(f => f.Pair.ItemId).Distinct().Count();
            // Review2 A2 (2026-12-11): only pairs the run really sent count (skipped cross-world pairs and no-data items do not).
            var attempted = summary.HistoryPairsAttempted.Select(p => p.ItemId).Distinct().Count();
            var written = summary.Cancelled || summary.StoppedBusy ? summary.HistoryItemsWritten : Math.Max(0, attempted - failedItems);
            FetchFailureKind? why = summary.HistoryFailures.Count > 0 ? summary.HistoryFailures[0].Kind : null;
            line = UiText.BackfillResultLine(
                summary.ItemsRequested, summary.TotalRequestsSent, summary.RetryLargerSent, written, failedItems, why, summary.ItemsFresh,
                summary.RequestsSent, summary.DataCenterListRequestsSent, summary.ListingRequestsSent, summary.HistoryRequestsSent);
            if (failedIds.Count > 0)
            {
                line += " " + failedIds.Count.ToString(CultureInfo.InvariantCulture) + " had no price data ("
                    + UiText.FailureReason(summary.Failure ?? FetchFailureKind.NoData) + ").";
            }
        }

        // Items skipped as checked in the last 15 minutes: say so and when they can be checked again.
        var fresh = summary.Plan.Fresh;
        if (fresh.Count > 0 && !summary.Cancelled && !summary.NotSentOverCeiling)
        {
            line = summary.ItemsRequested == 0
                ? UiText.SkippedText(fresh, nothingSent: true, countAlreadySaid: false)
                : line + " " + UiText.SkippedText(fresh, nothingSent: false, countAlreadySaid: summary.TotalRequestsSent != summary.RequestsSent);
        }

        if (summary.StoppedBusy)
        {
            line += "\n" + UiText.BusyStopText;
        }

        if ((summary.ReplannedWithReach ?? summary.FullPlan) is { } full && full.ReachNotes.Contains(DataCenterMap.NoMatchNote))
        {
            line += "\n" + UiText.UnmatchedWorldsText;
        }

        if (summary.CrossWorldDeferred)
        {
            line += "\n" + UiText.CrossWorldDeferredText;
        }

        if (summary.ScopeNameMissing.Count > 0)
        {
            line += "\n" + UiText.ScopeNameMissingNote(summary.ScopeNameMissing.Count);
        }

        if (summary.WriteProblems.Count > 0)
        {
            line += " " + summary.WriteProblems.Count.ToString(CultureInfo.InvariantCulture) + " could not be saved (see the log).";
            foreach (var p in summary.WriteProblems)
            {
                _log.Warning("[LGT] history write problem for {0} item {1}: {2}", p.Scope.Name, p.ItemId, p.Error is { } error ? LogScrub.Paths(error) : p.Outcome?.ToString() ?? "unknown");
            }
        }

        _resultLine = line;
    }

    private void DrawAddBox()
    {
        var readOnly = _watch.IsReadOnly;
        if (readOnly)
        {
            ImGui.BeginDisabled();
        }

        try
        {
            DrawAddBoxControls();
        }
        finally
        {
            if (readOnly)
            {
                ImGui.EndDisabled();
            }
        }

        if (_message.Length > 0)
        {
            ImGui.TextUnformatted(_message);
        }
    }

    private void DrawAddBoxControls()
    {
        ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##addSearch", "item name or id", ref _addSearch, 64);
        Tip.Last(PriceTips.Search);
        if (_addSearch != _lastSearch)
        {
            _lastSearch = _addSearch;
            UpdateMatches();
        }

        ImGui.SameLine();
        var q = _addQuality;
        ImGui.SetNextItemWidth(90 * ImGuiHelpers.GlobalScale);
        if (ImGui.Combo("##addQuality", ref q, "NQ\0HQ\0NQ/HQ\0"))
        {
            _addQuality = q;
        }

        Tip.Last(PriceTips.Quality);

        ImGui.SameLine();
        ImGui.SetNextItemWidth(110 * ImGuiHelpers.GlobalScale);
        var addEnter = ImGui.InputTextWithHint("##addTarget", "target (opt.)", ref _addTarget, 16, ImGuiInputTextFlags.EnterReturnsTrue);
        Tip.Last(PriceTips.Target);

        ImGui.SameLine();
        if (ImGui.Button("Add") || addEnter)
        {
            AddEntry();
        }

        Tip.Last(PriceTips.Add);

        DrawReachRadios();

        if (_addItemId != 0)
        {
            ImGui.TextUnformatted("Selected: " + _addItemLabel);
            Tip.Last(PriceTips.Selected);
        }
        else
        {
            foreach (var (id, name) in _matches)
            {
                if (ImGui.Selectable(name + "##m" + id.ToString(CultureInfo.InvariantCulture)))
                {
                    _addItemId = id;
                    _addItemLabel = name;
                }

                Tip.Last(PriceTips.Match);
            }
        }
    }

    // Id to name for the reach lowest's holder, rebuilt only when the world count changes (never per frame over the whole list).
    private Dictionary<uint, string> _worldNames = new();
    private int _worldNamesCount = -1;

    private string? WorldNameOf(uint id)
    {
        var worlds = _world.Worlds;
        if (worlds.Count != _worldNamesCount)
        {
            var names = new Dictionary<uint, string>(worlds.Count);
            foreach (var w in worlds)
            {
                names[w.Id] = w.Name;
            }

            _worldNames = names;
            _worldNamesCount = worlds.Count;
        }

        return _worldNames.TryGetValue(id, out var name) ? name : null;
    }

    private void DrawReachRadios()
    {
        var kind = _settings.ReachKind;
        var changed = false;
        if (ImGui.RadioButton(ReachSettingsUi.CrossWorldLabel, kind == TravelReachKind.CrossWorld) && kind != TravelReachKind.CrossWorld)
        {
            _settings.ReachKind = TravelReachKind.CrossWorld;
            changed = true;
        }

        Tip.Last(ReachSettingsUi.CrossWorldTip);

        ImGui.SameLine();
        if (ImGui.RadioButton(ReachSettingsUi.CrossDataCenterLabel, kind == TravelReachKind.CrossDataCenter) && kind != TravelReachKind.CrossDataCenter)
        {
            _settings.ReachKind = TravelReachKind.CrossDataCenter;
            changed = true;
        }

        Tip.Last(ReachSettingsUi.CrossDataCenterTip);

        ImGui.PushStyleColor(ImGuiCol.Text, LedgerThemes.Resolve(_getTheme()).TextMuted);
        try
        {
            ImGui.TextWrapped(ReachSettingsUi.SearchLine);
        }
        finally
        {
            ImGui.PopStyleColor();
        }

        if (changed)
        {
            _saveSettings?.Invoke();
        }
    }

    private void UpdateMatches()
    {
        _addItemId = 0;
        _addItemLabel = string.Empty;
        var text = _addSearch.Trim();
        if (text.Length == 0)
        {
            _matches = Array.Empty<(uint Id, string Name)>();
            return;
        }

        if (uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id != 0)
        {
            _addItemId = id;
            _addItemLabel = _names.NameOf(id);
            _matches = Array.Empty<(uint Id, string Name)>();
            return;
        }

        _matches = text.Length < 2 ? Array.Empty<(uint Id, string Name)>() : _names.Find(text, SearchMax);
    }

    private void AddEntry()
    {
        if (_addItemId == 0)
        {
            _message = "Pick an item first (type a name and click a match, or type an item id).";
            return;
        }

        long? target = null;
        if (_addTarget.Trim().Length > 0)
        {
            if (!TryParseGil(_addTarget, out var t))
            {
                _message = "The target must be a whole number of gil.";
                return;
            }

            target = t;
        }

        var quality = _addQuality switch { 1 => WatchQuality.Hq, 2 => WatchQuality.Either, _ => WatchQuality.Nq };
        // 2026-12-15 (1.11.0.0): there is no world picker; a null name means the home world (storage key only, pricing covers the whole reach).
        // While the home world is not known the watch list rejects it with its usual "Your home world is not known yet. Log in first."
        var result = _watch.Add(_addItemId, quality, ScopeKind.World, null, _dataCenters(), target);
        _message = result.Ok ? "Added " + _addItemLabel + "." : ChangeText(result);
        if (result.Ok)
        {
            _addSearch = string.Empty;
            _lastSearch = string.Empty;
            _addItemId = 0;
            _addItemLabel = string.Empty;
            _addTarget = string.Empty;
            _matches = Array.Empty<(uint Id, string Name)>();
            _dirty = true;
        }
    }

    private void DrawTable()
    {
        _tableDrew = false;
        _table.Draw(_rows, DrawRow);
        RepushSavedSort();
    }

    // Once, after the first frame in which the table really drew: if it shows a different sort from the saved one (ImGui's own copy won on
    // frame 1), push the saved one back. SetLevels calls no callback, so nothing is saved here and the settings keep naming the saved sort.
    private void RepushSavedSort()
    {
        if (_tableSortChecked || !_tableDrew)
        {
            return;
        }

        var saved = WatchSortMapping.StartLevels(_settings.SortColumn, _settings.SortDescending);
        if (SavedSortRepush.ShouldRepush(false, true, _table.Levels, saved))
        {
            _table.SetLevels(saved);
        }

        _tableSortChecked = true;
    }

    // Columns in display order. The saved sort name maps to these indexes through WatchSortMapping.DisplayNames (keep the two in step).
    // Each tip ends with the "Click to sort." hint, except Current lowest, Sales/day, Typical and Flag: their text plus the hint passes 160
    // characters, and the hint is the part left off (the existing text is kept whole).
    private static IReadOnlyList<TableColumn<WatchRow>> WatchColumns() => new[]
    {
        new TableColumn<WatchRow>("Item", r => r.Name, PriceTips.HeaderItem + " " + LedgerTips.HeaderSortHint, 3f),
        new TableColumn<WatchRow>("Target", r => r.Target, PriceTips.HeaderTarget + " " + LedgerTips.HeaderSortHint, 1f),
        new TableColumn<WatchRow>("Current lowest", r => r.Current, PriceTips.HeaderCurrent, 1.6f),
        new TableColumn<WatchRow>("Last sale", r => r.LastSale, PriceTips.HeaderLastSale + " " + LedgerTips.HeaderSortHint, 1.5f),
        new TableColumn<WatchRow>("Sales/day", r => r.SalesPerDay, PriceTips.HeaderSalesPerDay, 0.8f),
        new TableColumn<WatchRow>("Typical", r => r.Typical, PriceTips.HeaderTypical, 1f),
        new TableColumn<WatchRow>("Flag", r => r.IsFlagged ? 0 : 1, PriceTips.HeaderFlag, 1.6f),
        new TableColumn<WatchRow>("Data age", r => r.DataAge, PriceTips.HeaderDataAge + " " + LedgerTips.HeaderSortHint, 0.9f),
        new TableColumn<WatchRow>("Last checked", r => r.LastChecked, PriceTips.HeaderLastChecked + " " + LedgerTips.HeaderSortHint, 1.1f),
    };

    // Called only when the player clicks a header. An empty name is the natural order (third click).
    private void SaveWatchSort(TableSortLevels levels)
    {
        var (name, descending) = WatchSortMapping.ToSettings(levels);
        _settings.SortColumn = name;
        _settings.SortDescending = descending;
        _saveSettings?.Invoke();
    }

    private void DrawRow(WatchRow row)
    {
        ImGui.TableSetColumnIndex(0);
        var label = row.Name + " (" + row.QualityLabel + ")";
        if (row.ScopeText is not null)
        {
            label += " - " + row.ScopeText;
        }

        var nameCut = ImGui.CalcTextSize(label).X > ImGui.GetContentRegionAvail().X;
        // Spans every column so the whole row highlights and a right-click anywhere on it opens the row menu;
        // AllowItemOverlap lets the cells drawn over it (their own hover tips) still be hovered.
        ImGui.Selectable(label + "##item", false, ImGuiSelectableFlags.SpanAllColumns | ImGuiSelectableFlags.AllowItemOverlap);
        if (nameCut && ImGui.IsItemHovered())
        {
            Tip.Show(label);
        }

        DrawItemMenu(row);
        if (row.LastCheckFailed)
        {
            ImGui.SameLine();
            ImGui.TextColored(WarnColor, "[" + UiText.LastCheckFailedMarker + "]");
            if (ImGui.IsItemHovered() && row.FailureTooltip is not null)
            {
                Tip.Show(row.FailureTooltip);
            }
        }

        if (row.PastSalesNote is not null)
        {
            ImGui.SameLine();
            ImGui.TextColored(WarnColor, "[" + row.PastSalesNote + "]");
            if (ImGui.IsItemHovered() && row.PastSalesTooltip is not null)
            {
                Tip.Show(row.PastSalesTooltip);
            }
        }

        ImGui.TableSetColumnIndex(1);
        ImGui.TextUnformatted(row.TargetText);

        ImGui.TableSetColumnIndex(2);
        CellText(row.CurrentText, null);

        ImGui.TableSetColumnIndex(3);
        CellText(row.LastSaleText, null);

        ImGui.TableSetColumnIndex(4);
        ImGui.TextUnformatted(row.SalesPerDayText);

        ImGui.TableSetColumnIndex(5);
        ImGui.TextUnformatted(row.TypicalText);
        if (row.TypicalTooltip is not null && ImGui.IsItemHovered())
        {
            Tip.Show(row.TypicalTooltip);
        }

        ImGui.TableSetColumnIndex(6);
        if (row.IsFlagged)
        {
            ImGui.TextColored(FlagColor, row.FlagText);
        }
        else
        {
            ImGui.TextUnformatted(row.FlagText);
        }

        if (row.FlagTooltip.Length > 0 && ImGui.IsItemHovered())
        {
            Tip.Show(row.FlagTooltip);
        }

        ImGui.TableSetColumnIndex(7);
        CellText(row.DataAgeText, row.IsStale ? PriceTips.StaleCell : null);

        ImGui.TableSetColumnIndex(8);
        ImGui.TextUnformatted(row.LastCheckedText);
    }

    // A cell that says in full, on hover, a text too wide for its column; a note below it for a dimmed cell.
    private static void CellText(string text, string? dimmedNote)
    {
        var cut = ImGui.CalcTextSize(text).X > ImGui.GetContentRegionAvail().X;
        if (dimmedNote is null)
        {
            ImGui.TextUnformatted(text);
        }
        else
        {
            ImGui.TextDisabled(text);
        }

        if (ImGui.IsItemHovered())
        {
            Tip.Show(cut && dimmedNote is not null ? text + "\n" + dimmedNote : cut ? text : dimmedNote);
        }
    }

    private void DrawItemMenu(WatchRow row)
    {
        if (!ImGui.BeginPopupContextItem("##rowMenu"))
        {
            return;
        }

        try
        {
            var e = row.Entry;
            var running = _running;
            if (running)
            {
                ImGui.BeginDisabled();
            }

            try
            {
                if (ImGui.MenuItem("Check now"))
                {
                    StartCheckOne(e);
                }

                Tip.Last(PriceTips.MenuCheckNow);
            }
            finally
            {
                if (running)
                {
                    ImGui.EndDisabled();
                }
            }

            if (ImGui.MenuItem("Edit target"))
            {
                _editEntry = e;
                _editTarget = e.TargetPrice?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                _openEditPopup = true;
            }

            Tip.Last(PriceTips.MenuEditTarget);

            if (ImGui.MenuItem("Remove"))
            {
                var result = _watch.Remove(e.ItemId, e.Quality, e.Scope);
                _message = result.Ok ? "Removed " + row.Name + "." : ChangeText(result);
                _dirty = true;
            }

            Tip.Last(PriceTips.MenuRemove);

            if (ImGui.MenuItem("Open history"))
            {
                _openHistory(e);
            }

            Tip.Last(PriceTips.MenuOpenHistory);

            DrawShowAcrossWorldsItem(row);
        }
        finally
        {
            ImGui.EndPopup();
        }
    }

    // 2026-12-15 (1.11.0.0): the "Across worlds" submenu (global setting / On / Off) is gone: every entry is priced across the chosen reach.
    // What stays is the item that opens the across-worlds window.
    private void DrawShowAcrossWorldsItem(WatchRow row)
    {
        var e = row.Entry;
        if (_openCrossWorld is not null && ImGui.MenuItem("Show prices across worlds..."))
        {
            var quality = e.Quality == WatchQuality.Hq ? Quality.Hq : Quality.Nq;
            _openCrossWorld(e.ItemId, quality, row.Name);
        }

        if (_openCrossWorld is not null)
        {
            Tip.Last(PriceTips.MenuShowAcross);
        }
    }

    private void StartCheckOne(WatchEntry entry) =>
        BeginCheck(new List<WatchEntry> { entry });

    // Sends the check. Reached only from BeginCheck's flow, after every question it raised has been answered.
    private void StartRun(IReadOnlyList<WatchEntry> entries, CheckConfirmation confirmation)
    {
        if (_running)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _cts?.Dispose();
        _cts = cts;
        // Under the same lock a background start takes, so a past-sales run either is registered before the pause below looks for it, or
        // sees the check and does not start.
        lock (_pastGate)
        {
            _running = true;
        }

        _resultLine = string.Empty;
        _pastDoneLine = string.Empty;
        _progressText = "starting";
        var progress = new InlineProgress<CheckProgress>(p => _progressText = UiText.BackfillProgressLine(
            p.Phase switch
            {
                CheckPhase.DataCenterList => RequestPhase.DataCenterList,
                CheckPhase.Listings => RequestPhase.Listings,
                CheckPhase.PastSales => RequestPhase.PastSales,
                _ => RequestPhase.Prices,
            },
            p.CompletedRequests,
            p.TotalRequests,
            p.ItemCount > 0 ? p.Item : null,
            p.ItemCount > 0 ? p.ItemCount : null,
            p.DataCenterCount > 0 ? p.DataCenter : null,
            p.DataCenterCount > 0 ? p.DataCenterCount : null));
        // Taken here on the draw thread: the run itself continues on a thread-pool thread, where game state must not be read.
        WorldSnapshot? world = null;
        try
        {
            world = _check.SnapshotWorld();
        }
        catch (Exception ex)
        {
            _log.Error("[LGT] world snapshot failed; the check reads the world live: {Error}", LogScrub.Error(ex));
        }

        // The whole list, not only the entries being checked: two entries can share a price series and one alert.
        var watched = _watch.Entries.ToArray();
        var startedAt = _clock.UtcNow;
        _runTask = Task.Run(async () =>
        {
            try
            {
                // The check has priority: a past-sales run that is going stops first (also one that began after Check was pressed).
                if (_past is not null)
                {
                    await _past.PauseAsync().ConfigureAwait(false);
                }

                var summary = await _check.RunAsync(entries, confirmation, progress, world, cts.Token).ConfigureAwait(false);
                RecordOutcome(summary);
                TellChecked(watched, summary, startedAt);
                // Past sales follow slowly in the background, only after a check that was neither cancelled nor stopped by a busy service.
                // _running is still true here, so no other check can begin before the run is registered.
                if (!summary.Cancelled && !summary.StoppedBusy && !cts.IsCancellationRequested)
                {
                    StartBackground(watched, world, afterCheck: true);
                }
            }
            catch (Exception ex)
            {
                _log.Error("[LGT] check failed: {Error}", LogScrub.Error(ex));
                _resultLine = "The check failed unexpectedly. See the log.";
            }
            finally
            {
                _running = false;
                _dirty = true;
            }
        });
    }

    // An alert failure must never turn a finished check into a failed one.
    private void TellChecked(IReadOnlyList<WatchEntry> watched, CheckInSummary summary, DateTimeOffset startedAt)
    {
        try
        {
            _onChecked?.Invoke(watched, summary, startedAt);
        }
        catch (Exception ex)
        {
            _log.Error("[LGT] price alerts could not be started: {Error}", LogScrub.Error(ex));
        }
    }

    private void DrawEditPopup()
    {
        if (_openEditPopup)
        {
            _openEditPopup = false;
            ImGui.OpenPopup("Edit target##lgt");
        }

        if (!ImGui.BeginPopup("Edit target##lgt"))
        {
            return;
        }

        try
        {
            ImGui.TextUnformatted("Target price per unit (blank for none)");
            ImGui.SetNextItemWidth(160 * ImGuiHelpers.GlobalScale);
            var saveEnter = ImGui.InputText("##editTarget", ref _editTarget, 16, ImGuiInputTextFlags.EnterReturnsTrue);
            Tip.Last(PriceTips.EditTargetInput);
            if ((ImGui.Button("Save") || saveEnter) && _editEntry is { } e)
            {
                long? target = null;
                if (_editTarget.Trim().Length > 0)
                {
                    if (!TryParseGil(_editTarget, out var t))
                    {
                        _message = "The target must be a whole number of gil.";
                        ImGui.CloseCurrentPopup();
                        return;
                    }

                    target = t;
                }

                var result = _watch.SetTarget(e.ItemId, e.Quality, e.Scope, target);
                _message = result.Ok ? "Target saved." : ChangeText(result);
                _dirty = true;
                ImGui.CloseCurrentPopup();
            }

            Tip.Last(PriceTips.EditSave);

            ImGui.SameLine();
            if (ImGui.Button("Cancel##edit"))
            {
                ImGui.CloseCurrentPopup();
            }

            Tip.Last(PriceTips.EditCancel);
        }
        finally
        {
            ImGui.EndPopup();
        }
    }

    private static bool TryParseGil(string text, out long value)
    {
        var cleaned = text.Replace(",", string.Empty, StringComparison.Ordinal).Trim();
        return long.TryParse(cleaned, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 0;
    }

    private static string ChangeText(WatchListChangeResult r) => r.Change switch
    {
        WatchListChange.Done => string.Empty,
        WatchListChange.ReadOnly => "The watch list is read-only right now.",
        WatchListChange.Duplicate => "That item is already on the list for that quality and scope.",
        WatchListChange.NotFound => "That entry is no longer on the list.",
        WatchListChange.InvalidItem => "That is not a valid item.",
        WatchListChange.ScopeRejected => r.Rejection switch
        {
            ScopeRejection.NoHomeWorld => "Your home world is not known yet. Log in first.",
            ScopeRejection.UnknownWorld => "That world name is not one the game knows.",
            ScopeRejection.UnknownDataCenter => "That data center name was not recognised.",
            ScopeRejection.RegionNotSupported => "Region entries are not supported.",
            _ => "That scope was not accepted.",
        },
        _ => "The change was not made.",
    };

    /// <summary>A synchronous <see cref="IProgress{T}"/> (unlike <see cref="Progress{T}"/>, it does not post to a context).</summary>
    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _report;

        public InlineProgress(Action<T> report) => _report = report;

        public void Report(T value) => _report(value);
    }
}
