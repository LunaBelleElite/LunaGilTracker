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
    // The add box's world picker: the choice list is cached and rebuilt only when the world data, home or known data-center list changes.
    private IReadOnlyList<WorldChoice> _worldChoices = Array.Empty<WorldChoice>();
    private int _worldChoicesWorldCount = -1;
    private uint? _worldChoicesHome;
    private IReadOnlyList<DataCenterInfo>? _worldChoicesDcList;
    private uint _addWorldId;
    private readonly Func<ThemeSettings> _getTheme;
    private string _message = string.Empty;
    private WatchEntry? _editEntry;
    private string _editTarget = string.Empty;
    private bool _openEditPopup;
    private WatchColumn? _sortColumn;
    private bool _sortDescending;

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
        Action<IReadOnlyList<WatchEntry>, CheckInSummary, DateTimeOffset>? onChecked = null)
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

        if (Enum.TryParse<WatchColumn>(settings.SortColumn, out var col) && Enum.IsDefined(col))
        {
            _sortColumn = col;
            _sortDescending = settings.SortDescending;
        }

        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(640, 320), MaximumSize = new Vector2(4000, 4000) };
    }

    /// <summary>Cancels a running check, if any, and waits up to two seconds for it to stop so it cannot write after the plugin is gone.</summary>
    public void Dispose()
    {
        try
        {
            _cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        try
        {
            _runTask?.Wait(TimeSpan.FromSeconds(2));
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
        // Not while a check runs: the full plan reads the backfill state, which the running check is also using.
        if (!_running)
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
            e => WatchListService.IsCrossWorld(e, _settings.TrackAcrossWorlds), PastNote, _sales, LogSalesFailure);
        _rows = _sortColumn is { } c ? WatchSort.Sort(rows, c, _sortDescending) : WatchSort.Default(rows);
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
        var running = _running;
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
        if (running)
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

        if (running)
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
        if (_running)
        {
            return;
        }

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
            }

            Tip.Last(PromptTips.CancelSend);
        }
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

        RecordPastSalesNotes(summary);

        string line;
        if (summary.Cancelled)
        {
            line = "Cancelled. Checked " + summary.ItemsWritten.ToString(CultureInfo.InvariantCulture)
                + " of " + summary.ItemsRequested.ToString(CultureInfo.InvariantCulture) + ".";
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
                summary.ItemsRequested, summary.TotalRequestsSent, summary.RetryLargerSent, written, failedItems, why, summary.ItemsFresh);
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

    // Turns the failed and truncated past-sales pairs of one run into a note per item (shown on its row). An item the run
    // asked past sales for starts clean, so a note from an earlier check does not outlive a clean one.
    private void RecordPastSalesNotes(CheckInSummary summary)
    {
        // Review2 A2 (2026-12-11): an item whose pairs were all skipped keeps its earlier note; only attempted pairs start clean.
        var asked = summary.HistoryPairsAttempted;
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        lock (_pastLock)
        {
            foreach (var id in asked.Select(p => p.ItemId).Distinct())
            {
                _pastNotes.Remove(id);
                var failures = summary.HistoryFailures.Where(f => f.Pair.ItemId == id).ToList();
                var truncations = summary.Truncations.Where(t => t.Pair.ItemId == id)
                    .Select(t => UiText.PastSalesTruncatedNote(t.Pair.Scope.Name, Math.Max(1, today.DayNumber - t.CoveredFrom.DayNumber + 1)))
                    .ToList();
                if (failures.Count > 0)
                {
                    var total = asked.Count(p => p.ItemId == id);
                    var tooltip = new List<string> { UiText.PastSalesFailedTooltip(failures[0].Kind) };
                    tooltip.AddRange(truncations.Select(t => t + "."));
                    _pastNotes[id] = new RowPastSales(UiText.PastSalesFailedNote(failures.Count, total), string.Join("\n", tooltip));
                }
                else if (truncations.Count > 0)
                {
                    _pastNotes[id] = new RowPastSales(truncations[0], string.Join("\n", truncations.Select(t => t + ".")));
                }
            }
        }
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

        DrawWorldPicker();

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

    // Rebuilds the cached choices only when the world list, home world or known data-center list changed. No request is made:
    // LastKnownDataCenters only reads what an earlier check already fetched.
    private void RefreshWorldChoices()
    {
        var worlds = _world.Worlds;
        var home = _world.HomeWorldId;
        var dcs = _check.LastKnownDataCenters;
        if (worlds.Count == _worldChoicesWorldCount && home == _worldChoicesHome && ReferenceEquals(dcs, _worldChoicesDcList))
        {
            return;
        }

        _worldChoices = WorldChoices.Build(worlds, dcs, home);
        _worldChoicesWorldCount = worlds.Count;
        _worldChoicesHome = home;
        _worldChoicesDcList = dcs;
        if (_addWorldId != 0 && _worldChoices.All(c => c.Id != _addWorldId))
        {
            _addWorldId = 0;
        }
    }

    private WorldChoice? SelectedWorldChoice()
    {
        if (_addWorldId == 0)
        {
            // Default: the stored default scope name, else home. Not latched, so it follows home once the player logs in.
            return WorldChoices.Resolve(_settings.DefaultScopeName, _worldChoices, _world.HomeWorldId);
        }

        return _worldChoices.FirstOrDefault(c => c.Id == _addWorldId);
    }

    private void DrawWorldPicker()
    {
        RefreshWorldChoices();
        var selected = SelectedWorldChoice();
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        var open = ImGui.BeginCombo("##addWorld", selected?.Label ?? "Pick a world");
        Tip.Last(PriceTips.World);
        if (!open)
        {
            return;
        }

        try
        {
            foreach (var choice in _worldChoices)
            {
                var isSelected = selected is not null && selected.Id == choice.Id;
                if (ImGui.Selectable(choice.Label + "###sw" + choice.Id.ToString(CultureInfo.InvariantCulture), isSelected))
                {
                    _addWorldId = choice.Id;
                }
            }
        }
        finally
        {
            ImGui.EndCombo();
        }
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
        // No selectable choice (worlds not loaded yet): a null name lets the watch list reject with its usual home-world message.
        var choice = SelectedWorldChoice();
        // WatchListService.Add takes the kind and name (it builds the MarketScope itself); an empty name means the home world.
        var result = _watch.Add(_addItemId, quality, ScopeKind.World, choice is null ? null : WorldChoices.ScopeNameFor(choice), _dataCenters(), target);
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
        const ImGuiTableFlags flags = ImGuiTableFlags.Sortable | ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders
            | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingStretchProp;
        if (!ImGui.BeginTable("##watch2", 9, flags))
        {
            return;
        }

        try
        {
            ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch, 3f, (uint)WatchColumn.Item);
            ImGui.TableSetupColumn("Target", ImGuiTableColumnFlags.None, 1f, (uint)WatchColumn.Target);
            ImGui.TableSetupColumn("Current lowest", ImGuiTableColumnFlags.None, 1.6f, (uint)WatchColumn.Current);
            ImGui.TableSetupColumn("Last sale", ImGuiTableColumnFlags.None, 1.5f, (uint)WatchColumn.LastSale);
            ImGui.TableSetupColumn("Sales/day", ImGuiTableColumnFlags.None, 0.8f, (uint)WatchColumn.SalesPerDay);
            ImGui.TableSetupColumn("Typical", ImGuiTableColumnFlags.None, 1f, (uint)WatchColumn.Typical);
            ImGui.TableSetupColumn("Flag", ImGuiTableColumnFlags.None, 1.6f, (uint)WatchColumn.Flag);
            ImGui.TableSetupColumn("Data age", ImGuiTableColumnFlags.None, 0.9f, (uint)WatchColumn.DataAge);
            ImGui.TableSetupColumn("Last checked", ImGuiTableColumnFlags.None, 1.1f, (uint)WatchColumn.LastChecked);
            ImGui.TableSetupScrollFreeze(0, 1);
            DrawHeaderRow();
            ApplySortSpecs();

            foreach (var row in _rows)
            {
                ImGui.TableNextRow();
                // A stable id (not the row position), so a re-sort while the right-click menu is open leaves it on its own row.
                ImGui.PushID(HashCode.Combine(row.Entry.ItemId, row.Entry.Quality, row.Entry.Scope));
                try
                {
                    DrawRow(row);
                }
                finally
                {
                    ImGui.PopID();
                }
            }
        }
        finally
        {
            ImGui.EndTable();
        }
    }

    private static readonly string[] HeaderTips =
    {
        PriceTips.HeaderItem,
        PriceTips.HeaderTarget,
        PriceTips.HeaderCurrent,
        PriceTips.HeaderLastSale,
        PriceTips.HeaderSalesPerDay,
        PriceTips.HeaderTypical,
        PriceTips.HeaderFlag,
        PriceTips.HeaderDataAge,
        PriceTips.HeaderLastChecked,
    };

    // Draws the header row cell by cell, exactly as TableHeadersRow does, so each header can carry a tooltip.
    private static void DrawHeaderRow()
    {
        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        for (var i = 0; i < HeaderTips.Length; i++)
        {
            ImGui.TableSetColumnIndex(i);
            ImGui.PushID(i);
            ImGui.TableHeader(ImGui.TableGetColumnName(i));
            Tip.Last(HeaderTips[i]);
            ImGui.PopID();
        }
    }

    private void ApplySortSpecs()
    {
        var specs = ImGui.TableGetSortSpecs();
        if (specs.IsNull || !specs.SpecsDirty)
        {
            return;
        }

        specs.SpecsDirty = false;
        if (specs.SpecsCount <= 0)
        {
            return;
        }

        var first = specs.Specs;
        var column = (WatchColumn)first.ColumnUserID;
        if (!Enum.IsDefined(column))
        {
            return;
        }

        _sortColumn = column;
        _sortDescending = first.SortDirection == ImGuiSortDirection.Descending;
        _settings.SortColumn = column.ToString();
        _settings.SortDescending = _sortDescending;
        _saveSettings?.Invoke();
        _dirty = true;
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

            DrawAcrossWorldsMenu(row);
        }
        finally
        {
            ImGui.EndPopup();
        }
    }

    // The "Across worlds" submenu: the entry's own choice (a tick marks the current one), then the across-worlds window.
    private void DrawAcrossWorldsMenu(WatchRow row)
    {
        var e = row.Entry;
        var menuOpen = ImGui.BeginMenu("Across worlds");
        Tip.Last(PriceTips.MenuAcrossWorlds);
        if (menuOpen)
        {
            try
            {
                var global = "Use the global setting (now " + (_settings.TrackAcrossWorlds ? "on" : "off") + ")";
                SetCrossWorldItem(row, global, CrossWorldMode.Inherit, PriceTips.MenuInherit);
                SetCrossWorldItem(row, "On for this item", CrossWorldMode.On, PriceTips.MenuOn);
                SetCrossWorldItem(row, "Off for this item", CrossWorldMode.Off, PriceTips.MenuOff);
            }
            finally
            {
                ImGui.EndMenu();
            }
        }

        if (_openCrossWorld is not null && ImGui.MenuItem("Show across worlds..."))
        {
            var quality = e.Quality == WatchQuality.Hq ? Quality.Hq : Quality.Nq;
            _openCrossWorld(e.ItemId, quality, row.Name);
        }

        if (_openCrossWorld is not null)
        {
            Tip.Last(PriceTips.MenuShowAcross);
        }
    }

    private void SetCrossWorldItem(WatchRow row, string label, CrossWorldMode mode, string tip)
    {
        var e = row.Entry;
        if (ImGui.MenuItem(label, string.Empty, e.CrossWorld == mode))
        {
            var result = _watch.SetCrossWorld(e.ItemId, e.Quality, e.Scope, mode);
            _message = result.Ok ? string.Empty : ChangeText(result);
            _dirty = true;
        }

        Tip.Last(tip);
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
        _running = true;
        _resultLine = string.Empty;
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
                var summary = await _check.RunAsync(entries, confirmation, progress, world, cts.Token).ConfigureAwait(false);
                RecordOutcome(summary);
                TellChecked(watched, summary, startedAt);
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
