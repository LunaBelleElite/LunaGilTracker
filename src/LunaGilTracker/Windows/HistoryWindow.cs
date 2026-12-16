using System.Globalization;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui;
using LunaGilTracker.Core.Ui.Tips;
using LunaGilTracker.Core.Ui.Windows;
using LunaGilTracker.Windows.Theme;
using LunaPluginsLibrary.Ui;

namespace LunaGilTracker.Windows;

/// <summary>
/// Per-item history view: one watch entry's past sales (graph and table) and stored listing prices (newest first), its typical price,
/// flag reasons and data age. It reads stored data only and never fetches anything.
/// </summary>
public sealed class HistoryWindow : Window
{
    private const int DefaultDays = 30;

    private readonly IPriceQuery _query;
    private readonly ISalesHistoryQuery? _sales;
    private PastSaleDays? _pastDays;
    private bool _salesFailureLogged;
    private readonly IItemNames _names;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private WatchEntry? _entry;
    private int _days = DefaultDays;
    private readonly PendingEdit<int> _pendingDays = new();
    // The stored reads behind the window. Each read opens and decodes the item's history file, so they are made only when the
    // window is shown, the item or day count changes, or this interval has passed (which also picks up a finished check).
    private readonly RefreshGate<(WatchEntry Entry, int Days)> _gate = new(TimeSpan.FromSeconds(5));
    private IReadOnlyList<SaleFlag> _flags = Array.Empty<SaleFlag>();
    private LatestPrice? _latest;
    private IReadOnlyList<DayValue> _dayRows = Array.Empty<DayValue>();
    private bool _drawFailureLogged;
    private readonly Func<ThemeSettings>? _getTheme;
    private IDisposable? _style;

    /// <summary>Creates the window, closed.</summary>
    /// <param name="query">Read-only stored price questions.</param>
    /// <param name="names">Item id to name.</param>
    /// <param name="clock">The clock, used to word the data age.</param>
    /// <param name="log">The plugin log.</param>
    /// <param name="getTheme">Supplies the colour theme, read each frame; null means the default theme.</param>
    /// <param name="sales">Stored past sales; null leaves the Past sales tab unreadable.</param>
    public HistoryWindow(IPriceQuery query, IItemNames names, IClock clock, IPluginLog log, Func<ThemeSettings>? getTheme = null,
        ISalesHistoryQuery? sales = null)
        : base("Luna Gil Tracker: History###LGTHistory")
    {
        _query = query;
        _names = names;
        _clock = clock;
        _log = log;
        _getTheme = getTheme;
        _sales = sales;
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

        ImGui.TextUnformatted(_names.NameOf(entry.ItemId) + "  (" + entry.Scope.Name + ")");
        ImGui.SetNextItemWidth(120 * ImGuiHelpers.GlobalScale);
        // Applied on Enter, Tab, click-away or the +/- buttons; Escape cancels (not on every keystroke).
        var shown = _pendingDays.Read("##historyDays", _days);
        var daysChanged = ImGui.InputInt("days shown##historyDays", ref shown);
        if (_pendingDays.Update("##historyDays", _days, shown, daysChanged, ImGui.IsItemActive(), ImGui.IsItemDeactivatedAfterEdit(), ImGui.IsKeyPressed(ImGuiKey.Escape), out var committed))
        {
            _days = Math.Clamp(committed, 1, 3650);
        }

        Tip.Last(DialogTips.HistoryDaysShown);

        if (_gate.ShouldRefresh((entry, _days), _clock.UtcNow))
        {
            ReadStored(entry);
        }

        DrawFlags(entry);
        ImGui.Separator();
        DrawTabs(entry);
    }

    private void ReadStored(WatchEntry entry)
    {
        ReadPastSales(entry);
        _flags = _query.GetFlags(entry.Scope, entry.ItemId, entry.Quality);
        _latest = _query.GetLatest(entry.Scope, entry.ItemId, entry.Quality);
        _dayRows = _query.GetDays(entry.Scope, entry.ItemId, _days)
            .Where(d => entry.Quality == WatchQuality.Either
                || (entry.Quality == WatchQuality.Hq) == (d.Quality == Quality.Hq))
            .OrderByDescending(d => d.Day)
            .ThenBy(d => d.Quality)
            .ToList();
    }

    // First in ReadStored, and caught: a failure here costs the Past sales tab only, and never leaves another item's lines there.
    private void ReadPastSales(WatchEntry entry)
    {
        _pastDays = null;
        if (_sales is null)
        {
            return;
        }

        try
        {
            _pastDays = PastSales.Days(_sales, entry, _days, _clock.UtcNow);
        }
        catch (Exception ex)
        {
            if (!_salesFailureLogged)
            {
                _salesFailureLogged = true;
                _log.Error("[LGT] History window could not read past sales: {Error} (further failures are not logged)", LogScrub.Error(ex));
            }
        }
    }

    private void DrawTabs(WatchEntry entry)
    {
        if (!ImGui.BeginTabBar("lgt-history-tabs"))
        {
            return;
        }

        try
        {
            var theme = LedgerThemes.Resolve(_getTheme?.Invoke());
            var past = TabLabel.Begin("historyTabs", "Past sales", theme);
            Tip.Last(DialogTips.TabPastSales);
            if (past)
            {
                try
                {
                    DrawPastSales(entry);
                }
                finally
                {
                    ImGui.EndTabItem();
                }
            }

            var listings = TabLabel.Begin("historyTabs", "Listing prices", theme);
            Tip.Last(DialogTips.TabListingPrices);
            if (listings)
            {
                try
                {
                    DrawTable(entry);
                }
                finally
                {
                    ImGui.EndTabItem();
                }
            }
        }
        finally
        {
            ImGui.EndTabBar();
        }
    }

    private void DrawPastSales(WatchEntry entry)
    {
        var read = _pastDays;
        if (PastSales.EmptyText(entry, read) is { } empty)
        {
            ImGui.TextDisabled(empty);
            return;
        }

        var rows = read!.Rows;
        var scale = ImGuiHelpers.GlobalScale;
        var theme = LedgerThemes.Resolve(_getTheme?.Invoke());
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        foreach (var (quality, series) in SaleTrendChart.Series(rows))
        {
            var width = Math.Max(1f, ImGui.GetContentRegionAvail().X);
            SaleTrendGraph.Draw(quality, series, _days, today, new System.Numerics.Vector2(width, 170 * scale), theme);
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY
            | ImGuiTableFlags.Resizable;
        // The table keeps a usable height under the graphs; in a short window the window itself scrolls.
        var height = Math.Max(ImGui.GetContentRegionAvail().Y, 150 * scale);
        if (!ImGui.BeginTable("lgt-past-sales", 7, flags, new System.Numerics.Vector2(0, height)))
        {
            return;
        }

        try
        {
            var names = new[] { LedgerWindowText.HistoryDateHeader, "Quality", "Low", "Median", "High", "Sales", "Units" };
            var tips = new[]
            {
                DialogTips.PastColDate, DialogTips.PastColQuality, DialogTips.PastColLow, DialogTips.PastColMedian,
                DialogTips.PastColHigh, DialogTips.PastColSales, DialogTips.PastColUnits,
            };
            foreach (var name in names)
            {
                ImGui.TableSetupColumn(name);
            }

            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
            for (var i = 0; i < names.Length; i++)
            {
                ImGui.TableSetColumnIndex(i);
                ImGui.TableHeader(names[i]);
                Tip.Last(tips[i]);
            }

            foreach (var d in rows)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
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
        }
        finally
        {
            ImGui.EndTable();
        }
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

    // The same as TableHeadersRow, drawn cell by cell so each header item can carry a tooltip.
    private static void DrawHeaderRow()
    {
        var names = new[] { LedgerWindowText.HistoryDateHeader, "Quality", "Min", "Median", "Max", "Samples", "Kind" };
        var tips = new[]
        {
            DialogTips.HistoryColDate, DialogTips.HistoryColQuality, DialogTips.HistoryColMin, DialogTips.HistoryColMedian,
            DialogTips.HistoryColMax, DialogTips.HistoryColSamples, DialogTips.HistoryColKind,
        };
        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        for (var i = 0; i < names.Length; i++)
        {
            ImGui.TableSetColumnIndex(i);
            ImGui.TableHeader(names[i]);
            Tip.Last(tips[i]);
        }
    }

    private void DrawTable(WatchEntry entry)
    {
        var days = _dayRows;

        if (days.Count == 0)
        {
            ImGui.TextDisabled("No stored days in this range.");
            return;
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY
            | ImGuiTableFlags.Resizable;
        if (!ImGui.BeginTable("lgt-history", 7, flags))
        {
            return;
        }

        try
        {
            ImGui.TableSetupColumn(LedgerWindowText.HistoryDateHeader);
            ImGui.TableSetupColumn("Quality");
            ImGui.TableSetupColumn("Min");
            ImGui.TableSetupColumn("Median");
            ImGui.TableSetupColumn("Max");
            ImGui.TableSetupColumn("Samples");
            ImGui.TableSetupColumn("Kind");
            ImGui.TableSetupScrollFreeze(0, 1);
            DrawHeaderRow();

            foreach (var d in days)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(d.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(d.Quality == Quality.Hq ? "HQ" : "NQ");
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(UiText.GilText(d.Min));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(UiText.GilText(d.Median));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(UiText.GilText(d.Max));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(d.SampleCount.ToString(CultureInfo.InvariantCulture));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(d.IsRollup ? "rollup" : "full");
            }
        }
        finally
        {
            ImGui.EndTable();
        }
    }
}
