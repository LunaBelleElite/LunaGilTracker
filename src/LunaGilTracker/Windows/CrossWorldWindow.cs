using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.CrossWorld;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui;
using LunaGilTracker.Core.Ui.Tips;
using LunaGilTracker.Windows.Theme;
using LunaPluginsLibrary.Tables;
using LunaPluginsLibrary.Ui;

namespace LunaGilTracker.Windows;

/// <summary>
/// The cross-world view for one item and quality: a table with one row per world in the travel reach, and a
/// price trend over a chosen period. It reads the store through <see cref="CrossWorldQuery"/> and never sends
/// a request. Results are cached and rebuilt only when the item, quality, period, world choice or the
/// refresh button changes them, never every frame.
/// </summary>
public sealed class CrossWorldWindow : Window
{
    // Superseded 2026-12-15 (1.11.0.0): was "No past sales stored yet. Press Check with past sales on." (a check no longer fetches past sales)
    private const string EmptyTrendText = "No past sales stored yet. They download slowly after a check when Fetch past sales is on.";
    private const string DateFormat = "yyyy-MM-dd HH:mm";

    private static readonly Vector4 GreyColor = new(0.6f, 0.6f, 0.6f, 1f);
    private static readonly Vector4 LowColor = new(0.25f, 0.55f, 0.30f, 0.45f);
    private static readonly Vector4 HighColor = new(0.65f, 0.35f, 0.20f, 0.45f);

    private static readonly (TrendPeriod Period, string Label)[] Periods =
    {
        (TrendPeriod.Last7Days, "7 days"),
        (TrendPeriod.Last30Days, "30 days"),
        (TrendPeriod.Last90Days, "90 days"),
        (TrendPeriod.AllTime, "All time"),
    };

    private readonly CrossWorldQuery _query;
    private readonly Func<IReadOnlyList<WorldRecord>> _reach;
    private readonly Func<IReadOnlySet<uint>?> _unlisted;
    private readonly Func<uint?> _homeWorldId;
    private readonly Func<DateTimeOffset> _now;
    private readonly TimeZoneInfo _zone;
    private readonly IPluginLog _log;

    private uint _itemId;
    private Quality _quality = Quality.Nq;
    private string _title = string.Empty;
    private TrendPeriod _period = TrendPeriod.Last30Days;
    private int _worldChoice; // 0 = all worlds combined, n = reach world n-1
    private bool _dirty = true;
    private bool _drawFailureLogged;
    private readonly Func<ThemeSettings>? _getTheme;
    private IDisposable? _style;
    private CrossWorldTable? _table;
    private readonly SortableTable<CrossWorldRow> _worldTable;
    private readonly SortableTable<TrendDay> _dayTable;
    private TrendResult? _trend;
    private IReadOnlyList<WorldRecord> _worlds = Array.Empty<WorldRecord>();
    private float[] _plot = Array.Empty<float>();

    /// <summary>Creates the window, closed.</summary>
    /// <param name="query">The read-only cross-world query over the history store.</param>
    /// <param name="reach">Supplies the worlds in the travel reach.</param>
    /// <param name="unlistedWorldIds">Supplies the ids of worlds Universalis does not list, or null.</param>
    /// <param name="homeWorldId">Supplies the home world id, or null when unknown.</param>
    /// <param name="now">Supplies the current time.</param>
    /// <param name="zone">The zone for local times and dates.</param>
    /// <param name="log">The plugin log.</param>
    public CrossWorldWindow(
        CrossWorldQuery query,
        Func<IReadOnlyList<WorldRecord>> reach,
        Func<IReadOnlySet<uint>?> unlistedWorldIds,
        Func<uint?> homeWorldId,
        Func<DateTimeOffset> now,
        TimeZoneInfo zone,
        IPluginLog log,
        Func<ThemeSettings>? getTheme = null)
        : base("Luna Gil Tracker: Prices Across Worlds###LGTCrossWorld")
    {
        _query = query;
        _reach = reach;
        _unlisted = unlistedWorldIds;
        _homeWorldId = homeWorldId;
        _now = now;
        _zone = zone;
        _log = log;
        _getTheme = getTheme;

        // Sortable: click a header to sort, click again to reverse. The sort lasts while the plugin runs and is not saved.
        // Starts on Lowest listing, low to high, as before; no column asks for high to low, so every first click is low to high.
        // The rows list is the query's own (a new one per recompute), so the table sorts once per recompute and not per frame.
        _worldTable = new SortableTable<CrossWorldRow>("lgt-crossworld",
            new[]
            {
                new TableColumn<CrossWorldRow>("World", r => r.World.Name, PriceTips.CwHeaderWorld),
                new TableColumn<CrossWorldRow>("Lowest listing", r => r.LowestListing, PriceTips.Lowest),
                new TableColumn<CrossWorldRow>("Last sale", r => r.LastSalePrice, PriceTips.LastSale),
                new TableColumn<CrossWorldRow>("Median", r => r.Median, PriceTips.Median),
                new TableColumn<CrossWorldRow>("Sales/day", r => r.SalesPerDay, PriceTips.SalesPerDay),
                new TableColumn<CrossWorldRow>("Coverage / data age", r => r.DataAge, PriceTips.Coverage),
            },
            new TableSortChoice(1, false),
            options: new SortableTableOptions<CrossWorldRow> { DrawFooter = DrawAllRowFooter });

        static string SortTip(string columnTip) => columnTip + " " + LedgerTips.HeaderSortHint;

        // The days come newest first, which is the order shown until a header is clicked; a third click goes back to it.
        _dayTable = new SortableTable<TrendDay>("lgt-crossworld-days",
            new[]
            {
                new TableColumn<TrendDay>("Date", d => d.Day, SortTip(PriceTips.DayDate)),
                new TableColumn<TrendDay>("Low", d => d.Low, SortTip(PriceTips.DayLow)),
                new TableColumn<TrendDay>("Median", d => d.Median, SortTip(PriceTips.DayMedian)),
                new TableColumn<TrendDay>("High", d => d.High, SortTip(PriceTips.DayHigh)),
                new TableColumn<TrendDay>("Sales", d => d.Sales, SortTip(PriceTips.DaySales)),
                new TableColumn<TrendDay>("Units", d => d.Units, SortTip(PriceTips.DayUnits)),
                new TableColumn<TrendDay>("Source", d => d.SourceText, SortTip(PriceTips.DaySource)),
            },
            options: new SortableTableOptions<TrendDay>
            {
                TableFlags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable,
                FreezeRows = 1,
                AllowUnsorted = true,
            });

        Size = new Vector2(760, 620);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(480, 300), MaximumSize = new Vector2(4000, 4000) };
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

    /// <summary>Sets the item and toggles the window open or closed.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="quality">NQ or HQ.</param>
    /// <param name="title">The item name shown at the top.</param>
    public void Open(uint itemId, Quality quality, string title)
    {
        _itemId = itemId;
        _quality = quality;
        _title = title;
        _worldChoice = 0;
        _dirty = true;
        IsOpen = !IsOpen;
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
                _log.Error("[LGT] Cross-world window draw failed: {Error}", LogScrub.Error(ex));
            }
        }
    }

    private void Recompute()
    {
        _dirty = false;
        // Cleared first, so a failing read leaves a blank view and not the previous item's figures under this item's title.
        _table = null;
        _trend = null;
        _plot = Array.Empty<float>();
        var now = _now();
        _worlds = _reach();
        var home = _homeWorldId();
        _table = _query.GetTable(_worlds, home, _itemId, _quality, _period, now, _zone, _unlisted());
        if (_worldChoice < 0 || _worldChoice > _worlds.Count)
        {
            _worldChoice = 0;
        }

        _trend = _worldChoice == 0
            ? _query.GetCombinedTrend(_worlds, _itemId, _quality, _period, now, _zone)
            : _query.GetWorldTrend(_worlds[_worldChoice - 1], _itemId, _quality, _period, now, _zone);
        _plot = _trend.Days.Reverse().Select(d => (float)d.Median).ToArray();
    }

    private void DrawInner()
    {
        if (_itemId == 0)
        {
            ImGui.TextUnformatted("No item selected.");
            return;
        }

        ImGui.TextUnformatted(_title + "  (" + (_quality == Quality.Hq ? "HQ" : "NQ") + ")");
        DrawControls();
        if (_dirty)
        {
            Recompute();
        }

        if (_table is null || _trend is null)
        {
            return;
        }

        ImGui.Separator();
        DrawTable(_table);
        ImGui.Separator();
        DrawTrend(_trend);
    }

    private void DrawControls()
    {
        if (ImGui.RadioButton("NQ", _quality == Quality.Nq))
        {
            _quality = Quality.Nq;
            _dirty = true;
        }

        Tip.Last(PriceTips.QualityNq);

        ImGui.SameLine();
        if (ImGui.RadioButton("HQ", _quality == Quality.Hq))
        {
            _quality = Quality.Hq;
            _dirty = true;
        }

        Tip.Last(PriceTips.QualityHq);

        ImGui.SameLine();
        if (ImGui.Button("Refresh"))
        {
            _dirty = true;
        }

        Tip.Last(DialogTips.CrossWorldRefresh);
    }

    private void DrawTable(CrossWorldTable table)
    {
        _worldTable.Draw(table.Rows, DrawRow);
        ImGui.TextDisabled("The median in the All worlds row is " + TrendBuilder.CombinedMedianLabel + ".");
    }

    // The pinned "All worlds" row: drawn after the sorted rows by the table, never sorted. _table is the table being drawn.
    private void DrawAllRowFooter()
    {
        if (_table is not null)
        {
            DrawAllRow(_table.All);
        }
    }

    private void DrawRow(CrossWorldRow r)
    {
        ImGui.TableSetColumnIndex(0);
        var name = r.IsHome ? r.World.Name + " (home)" : r.World.Name;
        if (r.Status != WorldRowStatus.HasData)
        {
            ImGui.TextColored(GreyColor, name);
        }
        else
        {
            ImGui.TextUnformatted(name);
        }

        if (ImGui.IsItemHovered() && r.World.PhysicalDataCenter.Length > 0)
        {
            Tip.Show("Data center: " + r.World.PhysicalDataCenter);
        }

        if (r.Status != WorldRowStatus.HasData)
        {
            ImGui.TableNextColumn();
            ImGui.TextColored(GreyColor, r.StatusText);
            Tip.Last(PriceTips.NoDataStatus);
            return;
        }

        ImGui.TableNextColumn();
        CellText(r.NoListings ? "no listings" : UiText.GilText(r.LowestListing) + AgeSuffix(r.ListingAge));
        ImGui.TableNextColumn();
        CellText(LastSaleText(r.LastSalePrice, r.LastSaleLocal));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(r.Median));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(PerDay(r.SalesPerDay));
        ImGui.TableNextColumn();
        var cover = r.CoverageText.Length == 0 ? "no sales stored" : r.CoverageText;
        CellText(cover + ", data " + UiText.AgoText(r.DataAge));
    }

    private void DrawAllRow(CrossWorldAllRow a)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted("All worlds");
        Tip.Last(PriceTips.AllWorldsRow);
        ImGui.TableNextColumn();
        CellText(a.LowestListing is null
            ? "-"
            : UiText.GilText(a.LowestListing) + " on " + a.LowestListingWorld);
        ImGui.TableNextColumn();
        CellText(a.NewestSalePrice is null
            ? "-"
            : LastSaleText(a.NewestSalePrice, a.NewestSaleLocal) + " on " + a.NewestSaleWorld);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(a.CombinedMedian));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(PerDay(a.CombinedSalesPerDay));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(string.Empty);
    }

    // A cell that says in full, on hover, a text too wide for its column.
    private static void CellText(string text)
    {
        var cut = ImGui.CalcTextSize(text).X > ImGui.GetContentRegionAvail().X;
        ImGui.TextUnformatted(text);
        if (cut && ImGui.IsItemHovered())
        {
            Tip.Show(text);
        }
    }

    private void DrawTrend(TrendResult trend)
    {
        ImGui.TextUnformatted("Trend");
        foreach (var (period, label) in Periods)
        {
            ImGui.SameLine();
            if (ImGui.RadioButton(label, _period == period))
            {
                _period = period;
                _dirty = true;
            }

            Tip.Last(PeriodTip(period));
        }

        DrawWorldSelector();

        if (trend.IsEmpty)
        {
            ImGui.TextDisabled(EmptyTrendText);
            return;
        }

        ImGui.TextUnformatted(trend.SummaryText);
        Tip.Last(PriceTips.TrendSummary);
        var medianText = "Median over the period: " + UiText.GilText(trend.PeriodMedian);
        ImGui.TextUnformatted(trend.MedianNote is null ? medianText : medianText + " " + trend.MedianNote);
        Tip.Last(PriceTips.PeriodMedian);

        if (_plot.Length >= 2)
        {
            ImGui.PlotLines("##lgt-cw-plot", _plot, 0, string.Empty, float.MaxValue, float.MaxValue, new Vector2(0, 90 * ImGuiHelpers.GlobalScale));
            ImGui.TextDisabled("Daily medians, oldest on the left.");
            Tip.Last(PriceTips.Plot);
        }

        DrawDays(trend);
    }

    private void DrawWorldSelector()
    {
        var current = _worldChoice == 0 || _worldChoice > _worlds.Count ? "All worlds combined" : _worlds[_worldChoice - 1].Name;
        ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
        var open = ImGui.BeginCombo("##lgt-cw-world", current);
        Tip.Last(PriceTips.WorldSelector);
        if (!open)
        {
            return;
        }

        try
        {
            if (ImGui.Selectable("All worlds combined", _worldChoice == 0))
            {
                _worldChoice = 0;
                _dirty = true;
            }

            for (var i = 0; i < _worlds.Count; i++)
            {
                if (ImGui.Selectable(_worlds[i].Name, _worldChoice == i + 1))
                {
                    _worldChoice = i + 1;
                    _dirty = true;
                }
            }
        }
        finally
        {
            ImGui.EndCombo();
        }
    }

    private void DrawDays(TrendResult trend)
    {
        _dayTable.Draw(trend.Days, DrawDay);
    }

    private static void DrawDay(TrendDay d)
    {
        ImGui.TableSetColumnIndex(0);
        if (d.IsLowest)
        {
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.GetColorU32(LowColor));
        }
        else if (d.IsHighest)
        {
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.GetColorU32(HighColor));
        }

        var date = d.LocalLabel + (d.IsLowest ? " (lowest)" : d.IsHighest ? " (highest)" : string.Empty);
        ImGui.TextUnformatted(date);
        if (ImGui.IsItemHovered())
        {
            Tip.Show(d.SpanText + (d.IsLowest ? "\n" + PriceTips.LowestRow : d.IsHighest ? "\n" + PriceTips.HighestRow : string.Empty));
        }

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
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(d.IsPartial ? d.SourceText + ", partial" : d.SourceText);
    }

    private static string PeriodTip(TrendPeriod period) => period switch
    {
        TrendPeriod.Last7Days => PriceTips.Period7,
        TrendPeriod.Last30Days => PriceTips.Period30,
        TrendPeriod.Last90Days => PriceTips.Period90,
        _ => PriceTips.PeriodAll,
    };

    private static string AgeSuffix(TimeSpan? age) => age is null ? string.Empty : " (" + UiText.AgoText(age) + ")";

    private static string PerDay(double? value) =>
        value is null ? "-" : value.Value.ToString("0.0", CultureInfo.InvariantCulture);

    private static string LastSaleText(long? price, DateTimeOffset? local) =>
        price is null ? "-" : UiText.GilText(price) + (local is { } t ? " (" + t.ToString(DateFormat, CultureInfo.InvariantCulture) + ")" : string.Empty);
}
