using System.Globalization;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Backfill;
using LunaGilTracker.Core.CheckIn;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui;
using LunaGilTracker.Core.Ui.Tips;
using LunaGilTracker.Core.Ui.Windows;
using LunaGilTracker.Windows.Theme;
using LunaPluginsLibrary.Tables;
using LunaPluginsLibrary.Ui;

namespace LunaGilTracker.Windows;

/// <summary>
/// Per-item history view: one watch entry's past sales (graphs and table), combined across every world of the chosen reach (1.12.0.0;
/// the Listing prices tab and the "days shown" box are gone), its typical price, flag reasons and data age. Opening it fetches nothing and it reads stored data only; the one thing that goes to the network is the
/// "Fetch past sales" button at the top (1.11.0.0), which asks for this item's past sales through the past-sales runner.
/// Compile-checked only: how it looks and behaves in game is unverified.
/// </summary>
public sealed class HistoryWindow : Window
{
    // Past sales are a fixed 30 days and today (1.12.0.0): the "days shown" box is gone. What the box set also fed the Listing prices table, which is gone too.
    private const int PastDays = BackfillSettings.MaxPastSalesDays;

    private readonly IPriceQuery _query;
    private readonly ISalesHistoryQuery? _sales;
    // 2026-12-16 (1.12.0.0, review fix F1): the past sales of the whole reach (one history file per world, decoded) are read on a pool thread,
    // one read at a time, and published with the entry they were read for. A new read starts when the window is shown, the item changes, a
    // Fetch past sales run finishes, or a minute has passed (which picks up what a background run wrote). Null published = the read failed.
    private readonly BackgroundReadGate<WatchEntry, PastSaleDays?> _pastReads = new(TimeSpan.FromSeconds(60));
    private readonly Func<IReadOnlyList<WorldRecord>>? _reach;
    private PastSalesMetric _metric = PastSalesMetric.Lowest;

    // 1.13.0.0: the history table (library sortable table, made once). Its sort is not saved; each window opens on the natural order.
    private SortableTable<SaleDayValue>? _pastTable;
    private volatile bool _salesFailureLogged;
    private readonly IItemNames _names;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private WatchEntry? _entry;
    // The cheap stored reads behind the window (flags and the latest capture, from the entry's own world's file). They are made only when
    // the window is shown, the item changes, or this interval has passed (which also picks up a finished check).
    private readonly RefreshGate<WatchEntry> _gate = new(TimeSpan.FromSeconds(5));
    private IReadOnlyList<SaleFlag> _flags = Array.Empty<SaleFlag>();
    private LatestPrice? _latest;
    private bool _drawFailureLogged;
    private readonly Func<ThemeSettings>? _getTheme;
    private IDisposable? _style;

    // The Fetch past sales button (1.11.0.0). The run is a task; these fields are written by it and read by Draw only.
    private readonly PastSalesRunner? _past;
    private readonly Func<WorldSnapshot?>? _snapshotWorld;
    private readonly Func<bool>? _checkBusy;
    private readonly Func<bool>? _homeKnown;
    private readonly Action<WorldSnapshot?>? _resumeBackground;
    private volatile CancellationTokenSource? _fetchCts;
    private volatile bool _fetching;
    private volatile bool _fetchFinished;
    private volatile string _fetchLine = string.Empty;
    private volatile string _fetchResult = string.Empty;
    private uint _fetchItem;

    /// <summary>Creates the window, closed.</summary>
    /// <param name="query">Read-only stored price questions.</param>
    /// <param name="names">Item id to name.</param>
    /// <param name="clock">The clock, used to word the data age.</param>
    /// <param name="log">The plugin log.</param>
    /// <param name="getTheme">Supplies the colour theme, read each frame; null means the default theme.</param>
    /// <param name="sales">Stored past sales; null leaves the past sales unreadable.</param>
    /// <param name="pastSales">The past-sales runner behind the Fetch past sales button; null leaves the button out.</param>
    /// <param name="snapshotWorld">Takes world data on the draw thread for a run, or null.</param>
    /// <param name="checkBusy">True while a price check is running or being set up (the button is off then); null means never.</param>
    /// <param name="homeKnown">True when a home world is known (the button is off otherwise); null means known.</param>
    /// <param name="resumeBackground">Starts the slow background run again after a one-item run had paused it.</param>
    /// <param name="reach">Supplies the worlds of the chosen travel reach (the list the Prices Across Worlds window uses); null or empty shows the entry's own world alone.</param>
    public HistoryWindow(IPriceQuery query, IItemNames names, IClock clock, IPluginLog log, Func<ThemeSettings>? getTheme = null,
        ISalesHistoryQuery? sales = null, PastSalesRunner? pastSales = null, Func<WorldSnapshot?>? snapshotWorld = null,
        Func<bool>? checkBusy = null, Func<bool>? homeKnown = null, Action<WorldSnapshot?>? resumeBackground = null,
        Func<IReadOnlyList<WorldRecord>>? reach = null)
        : base("Luna Gil Tracker: History###LGTHistory")
    {
        _past = pastSales;
        _snapshotWorld = snapshotWorld;
        _checkBusy = checkBusy;
        _homeKnown = homeKnown;
        _resumeBackground = resumeBackground;
        _query = query;
        _names = names;
        _clock = clock;
        _log = log;
        _getTheme = getTheme;
        _sales = sales;
        _reach = reach;
        Size = new System.Numerics.Vector2(720, 700);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new System.Numerics.Vector2(420, 260), MaximumSize = new System.Numerics.Vector2(4000, 4000) };
    }

    /// <inheritdoc />
    public override void PreDraw()
    {
        _style?.Dispose();
        _style = LedgerStyle.Push(LedgerThemes.Resolve(_getTheme?.Invoke()));
    }

    /// <inheritdoc />
    public override void PostDraw()
    {
        _style?.Dispose();
        _style = null;
    }

    /// <summary>Opens the window for an entry.</summary>
    /// <param name="entry">The entry whose history to show.</param>
    public void Show(WatchEntry entry)
    {
        _entry = entry;
        _gate.MarkDirty();
        _pastReads.MarkDirty();
        IsOpen = true;
    }

    /// <summary>Draws the window. Never throws; a failure is logged once.</summary>
    public override void Draw()
    {
        try
        {
            DrawInner();
        }
        catch (Exception ex)
        {
            if (!_drawFailureLogged)
            {
                _drawFailureLogged = true;
                _log.Error("[LGT] History window draw failed: {Error}", LogScrub.Error(ex));
            }
        }
    }

    private void DrawInner()
    {
        var entry = _entry;
        if (entry is null)
        {
            ImGui.TextUnformatted("No item selected.");
            return;
        }

        // The world in brackets is the one the entry watches: the flag lines and the captured line below are that world's. The past sales cover
        // the whole reach, and the line under the name says how many worlds (the entry's own world is always one of them).
        ImGui.TextUnformatted(_names.NameOf(entry.ItemId) + "  (" + entry.Scope.Name + ")");
        // Read before the line under the name is drawn; a fetch that just finished marks the gates, and the next frame reads again.
        if (_gate.ShouldRefresh(entry, _clock.UtcNow))
        {
            ReadStored(entry);
        }

        StartPastSalesRead(entry);
        if (_pastReads.TryGet(entry, out var read) && read is not null && UiText.PastSalesReachLine(read) is { } reachLine)
        {
            ImGui.TextDisabled(reachLine);
            Tip.Last(DialogTips.PastReachLine);
        }

        DrawFetchPastSales(entry);
        DrawFlags(entry);
        ImGui.Separator();
        DrawPastSales(entry);
    }

    // The button at the top: fetches this item's past sales now, whatever "Fetch past sales" says and however recently it was fetched. While
    // it runs: where it is, and a Cancel. After it: a short result, and the stored data is read again so the new days show.
    private void DrawFetchPastSales(WatchEntry entry)
    {
        if (_past is null)
        {
            return;
        }

        if (_fetchFinished)
        {
            _fetchFinished = false;
            _gate.MarkDirty();
            _pastReads.MarkDirty();
        }

        if (_fetching)
        {
            ImGui.TextDisabled(_fetchItem == entry.ItemId ? _fetchLine : "Fetching past sales for another item.");
            ImGui.SameLine();
            if (ImGui.SmallButton("Cancel##lgt-fetchpast"))
            {
                try
                {
                    _fetchCts?.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }

            Tip.Last(DialogTips.HistoryFetchPastSalesCancel);
            return;
        }

        var noHome = !(_homeKnown?.Invoke() ?? true);
        var checking = _checkBusy?.Invoke() ?? false;
        var off = noHome || checking;
        if (off)
        {
            ImGui.BeginDisabled();
        }

        try
        {
            if (ImGui.Button("Fetch past sales##lgt-fetchpast"))
            {
                StartFetch(entry);
            }

            Tip.Last(noHome ? DialogTips.HistoryFetchPastSalesNoHome : checking ? DialogTips.HistoryFetchPastSalesChecking : DialogTips.HistoryFetchPastSales);
        }
        finally
        {
            if (off)
            {
                ImGui.EndDisabled();
            }
        }

        var result = _fetchResult;
        if (result.Length > 0 && _fetchItem == entry.ItemId)
        {
            ImGui.SameLine();
            ImGui.TextDisabled(result);
        }
    }

    private void StartFetch(WatchEntry entry)
    {
        var past = _past;
        if (past is null || _fetching)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _fetchCts = cts;
        _fetchItem = entry.ItemId;
        _fetchResult = string.Empty;
        _fetchLine = UiText.PastSalesOneItemProgressLine(new PastSalesProgress(0, 0, 0, 0, 0, PastSalesPhase.Waiting, 0, 0, 0));
        _fetching = true;

        // Taken here on the draw thread: the run continues on a thread-pool thread, where game state must not be read.
        WorldSnapshot? world = null;
        try
        {
            world = _snapshotWorld?.Invoke();
        }
        catch (Exception ex)
        {
            _log.Error("[LGT] world snapshot failed; the fetch reads the world live: {Error}", LogScrub.Error(ex));
        }

        var progress = new InlineProgress(p => _fetchLine = UiText.PastSalesOneItemProgressLine(p));
        // 2026-12-16: started here on the draw thread, no longer inside Task.Run. RunAsync registers the run before it returns (its work then
        // goes on a pool thread), so a Check pressed after this click sees the run and pauses it instead of overlapping it on the one client.
        var run = past.RunAsync(new[] { entry }, PastSalesMode.OneItemNow, progress, cts.Token, world);
        _ = FinishFetchAsync(run, cts, world);
    }

    private async Task FinishFetchAsync(Task<PastSalesResult> run, CancellationTokenSource cts, WorldSnapshot? world)
    {
        try
        {
            var result = await run.ConfigureAwait(false);
            _fetchResult = UiText.PastSalesOneItemResultLine(result, DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime));
            if (result.BackgroundShouldResume)
            {
                // The slow background run was paused to make way for this one; carry on (it skips what it already finished).
                ResumeBackground(world);
            }
        }
        catch (Exception ex)
        {
            // Never thrown into anything: shown as a short line.
            _log.Error("[LGT] fetching past sales failed: {Error}", LogScrub.Error(ex));
            _fetchResult = "Past sales stopped unexpectedly. See the log.";
        }
        finally
        {
            _fetching = false;
            _fetchCts = null;
            cts.Dispose();
            _fetchFinished = true;
        }
    }

    // A resume that fails is logged only: it never replaces the result line of a fetch that worked.
    private void ResumeBackground(WorldSnapshot? world)
    {
        try
        {
            _resumeBackground?.Invoke(world);
        }
        catch (Exception ex)
        {
            _log.Error("[LGT] past sales could not be resumed: {Error}", LogScrub.Error(ex));
        }
    }

    private sealed class InlineProgress : IProgress<PastSalesProgress>
    {
        private readonly Action<PastSalesProgress> _report;

        public InlineProgress(Action<PastSalesProgress> report) => _report = report;

        public void Report(PastSalesProgress value) => _report(value);
    }

    private void ReadStored(WatchEntry entry)
    {
        _flags = _query.GetFlags(entry.Scope, entry.ItemId, entry.Quality);
        _latest = _query.GetLatest(entry.Scope, entry.ItemId, entry.Quality);
    }

    // Draw thread. The reach is taken here (it reads game state); the files are decoded on a pool thread. Every path that got a start
    // completes it, so the next read can start.
    private void StartPastSalesRead(WatchEntry entry)
    {
        var now = _clock.UtcNow;
        if (!_pastReads.TryStart(entry, now))
        {
            return;
        }

        var sales = _sales;
        if (sales is null)
        {
            _pastReads.Complete(entry, null);
            return;
        }

        IReadOnlyList<WorldRecord>? reach;
        try
        {
            // The same reach list the Prices Across Worlds window uses; none (or an empty one) shows the entry's own world alone.
            reach = _reach?.Invoke();
        }
        catch (Exception ex)
        {
            LogSalesFailure(ex);
            _pastReads.Complete(entry, null);
            return;
        }

        _ = Task.Run(() => ReadPastSales(sales, entry, reach, now));
    }

    // Pool thread: uses only its arguments, the gate's Complete and the log; no ImGui, no game state. Never throws.
    private void ReadPastSales(ISalesHistoryQuery sales, WatchEntry entry, IReadOnlyList<WorldRecord>? reach, DateTimeOffset now)
    {
        PastSaleDays? days = null;
        try
        {
            days = PastSales.AcrossReach(sales, entry, reach, now);
        }
        catch (Exception ex)
        {
            LogSalesFailure(ex);
        }
        finally
        {
            _pastReads.Complete(entry, days);
        }
    }

    // Logged once. Called from the draw thread and the pool thread; the log may already be gone after an unload, so nothing escapes.
    private void LogSalesFailure(Exception ex)
    {
        if (!_salesFailureLogged)
        {
            _salesFailureLogged = true;
            try
            {
                _log.Error("[LGT] History window could not read past sales: {Error} (further failures are not logged)", LogScrub.Error(ex));
            }
            catch (Exception)
            {
                // Nothing else to tell it to.
            }
        }
    }

    // 1.12.0.0: the window's one view. The tab bar and the Listing prices tab are gone; the past sales of every world in the reach are shown.
    private void DrawPastSales(WatchEntry entry)
    {
        if (!_pastReads.TryGet(entry, out var read))
        {
            ImGui.TextDisabled(UiText.PastSalesReadingLine);
            return;
        }

        if (PastSales.EmptyText(entry, read) is { } empty)
        {
            ImGui.TextDisabled(empty);
            return;
        }

        if (UiText.PastSalesUnreadNote(entry, read) is { } note)
        {
            ImGui.TextDisabled(note);
        }

        var rows = read!.Rows;
        var scale = ImGuiHelpers.GlobalScale;
        var theme = LedgerThemes.Resolve(_getTheme?.Invoke());
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        DrawMetricBox();
        foreach (var (quality, series) in SaleTrendChart.Series(rows))
        {
            var width = Math.Max(1f, ImGui.GetContentRegionAvail().X);
            SaleTrendGraph.Draw(quality, series, PastDays, today, new System.Numerics.Vector2(width, 170 * scale), theme, _metric);
        }

        // 1.13.0.0: the library's sortable table replaces the hand-drawn arrows. The unsorted order (newest day first, NQ before HQ) is the
        // natural order: the first click on a header sorts biggest/latest first, the second reverses, the third returns to it. Not saved.
        // The table keeps a usable height under the graphs; in a short window the window itself scrolls.
        _pastTable ??= MakePastTable();
        _pastTable.Draw(rows, d => DrawPastRow(d, today));
    }

    private SortableTable<SaleDayValue> MakePastTable()
    {
        static string WithHint(string columnTip) => columnTip + "\n\n" + DialogTips.PastColSortHint;
        return new SortableTable<SaleDayValue>(
            "lgt-past-sales",
            new[]
            {
                new TableColumn<SaleDayValue>(LedgerWindowText.HistoryDateHeader, d => d.Day.DayNumber, WithHint(DialogTips.PastColDate), preferDescending: true),
                new TableColumn<SaleDayValue>("Quality", d => d.Quality == Quality.Hq ? 1 : 0, WithHint(DialogTips.PastColQuality), preferDescending: true),
                new TableColumn<SaleDayValue>("Low", d => d.Low, WithHint(DialogTips.PastColLow), preferDescending: true),
                new TableColumn<SaleDayValue>("Median", d => d.Median, WithHint(DialogTips.PastColMedian), preferDescending: true),
                new TableColumn<SaleDayValue>("High", d => d.High, WithHint(DialogTips.PastColHigh), preferDescending: true),
                new TableColumn<SaleDayValue>("Sales", d => d.Sales, WithHint(DialogTips.PastColSales), preferDescending: true),
                new TableColumn<SaleDayValue>("Units", d => d.Units, WithHint(DialogTips.PastColUnits), preferDescending: true),
            },
            options: new SortableTableOptions<SaleDayValue>
            {
                TableFlags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable,
                OuterSizeProvider = () => new System.Numerics.Vector2(0, Math.Max(ImGui.GetContentRegionAvail().Y, 150 * ImGuiHelpers.GlobalScale)),
                FreezeRows = 1,
                AllowUnsorted = true,
            });
    }

    private static void DrawPastRow(SaleDayValue d, DateOnly today)
    {
        ImGui.TableSetColumnIndex(0);
        ImGui.TextUnformatted(SaleTrendChart.DateText(d.Day, today));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(d.Quality == Quality.Hq ? "HQ" : "NQ");
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(d.Low));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(d.Median));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(d.High));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(d.Sales.ToString(CultureInfo.InvariantCulture));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(d.Units.ToString(CultureInfo.InvariantCulture));
    }

    // The "Show" box above the graphs (1.12.0.0): which price of each day the dots and line plot. Not saved; each window opens on Lowest.
    private void DrawMetricBox()
    {
        ImGui.SetNextItemWidth(120 * ImGuiHelpers.GlobalScale);
        if (ImGui.BeginCombo("Show##historyMetric", PastSalesMetrics.Label(_metric)))
        {
            try
            {
                foreach (var choice in PastSalesMetrics.All)
                {
                    if (ImGui.Selectable(PastSalesMetrics.Label(choice) + "##historyMetric" + (int)choice, choice == _metric))
                    {
                        _metric = choice;
                    }

                    Tip.Last(choice switch
                    {
                        PastSalesMetric.Lowest => DialogTips.PastMetricLowest,
                        PastSalesMetric.Highest => DialogTips.PastMetricHighest,
                        _ => DialogTips.PastMetricMedian,
                    });
                }
            }
            finally
            {
                ImGui.EndCombo();
            }
        }

        Tip.Last(DialogTips.PastMetric);
    }

    private void DrawFlags(WatchEntry entry)
    {
        var flags = _flags;
        var latest = _latest;
        var now = _clock.UtcNow;

        foreach (var flag in flags)
        {
            var name = flag.Key.Quality == Quality.Hq ? "HQ" : "NQ";
            var typical = flag.TypicalPrice is null
                ? "typical -"
                : "typical " + UiText.GilText(flag.TypicalPrice) + " (" + flag.TypicalDaysUsed.ToString(CultureInfo.InvariantCulture) + " days)";
            ImGui.TextUnformatted(name + ": current " + UiText.GilText(flag.CurrentLowest) + ", " + typical
                + ", data age " + UiText.AgeText(flag.DataAge));
            Tip.Last(DialogTips.HistoryFlagLine);
            foreach (var reason in flag.Reasons)
            {
                ImGui.TextUnformatted("    " + UiText.ReasonText(flag, reason));
            }

            foreach (var note in flag.Notes)
            {
                ImGui.TextDisabled("    " + UiText.NoteText(note));
            }
        }

        if (flags.Count == 0)
        {
            ImGui.TextDisabled("No flag information yet.");
        }

        if (latest is not null)
        {
            ImGui.TextDisabled(UiText.CapturedLine(entry.Quality, latest, now));
            Tip.Last(DialogTips.HistoryCaptured);
        }
    }
}

