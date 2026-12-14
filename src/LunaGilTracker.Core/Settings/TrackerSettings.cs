using LunaGilTracker.Core.Backfill;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Scope;

namespace LunaGilTracker.Core.Settings;

/// <summary>Which price figure a flag is judged against (design section 5).</summary>
public enum JudgeBy
{
    /// <summary>The entry's own scope figure: world for a world entry, data center for a data-center entry.</summary>
    OwnScope = 0,

    /// <summary>The data-center figure, for a world entry.</summary>
    DataCenter = 1,
}

/// <summary>
/// The user's settings as a plain mutable object: public get/set, a parameterless constructor and
/// primitive-typed members, so a JSON serialiser (such as the one behind the plugin configuration)
/// can fill it. Every member has a default, so a file missing a field loads the default.
/// Call <see cref="SettingsRepair.Repair(TrackerSettings?)"/> after loading to replace null and out-of-range values.
/// </summary>
public sealed class TrackerSettings
{
    /// <summary>UTC days before the current day that feed the median.</summary>
    public int MedianWindowDays { get; set; } = 14;

    /// <summary>Minimum days with a value before the below-typical rule runs.</summary>
    public int MinDays { get; set; } = 5;

    /// <summary>Fraction below typical that fires the rule (0.10 is ten percent).</summary>
    public double PercentBelow { get; set; } = 0.10;

    /// <summary>Sales per day under which the thin-sales note appears.</summary>
    public double ThinSalesPerDay { get; set; } = 1.0;

    /// <summary>Hours after which data carries the stale note.</summary>
    public double StaleAfterHours { get; set; } = 24;

    /// <summary>Whether thin sales suppress the flag rather than only add a note.</summary>
    public bool SuppressOnThinSales { get; set; }

    /// <summary>Days of history kept at full resolution before rolling up.</summary>
    public int FullResolutionDays { get; set; } = 30;

    /// <summary>Days of daily rollups kept; 0 means forever.</summary>
    public int RollupKeepDays { get; set; }

    /// <summary>Seconds within which in-game capture events for the same key are merged.</summary>
    public int CaptureCoalesceSeconds { get; set; } = 10;

    /// <summary>Minutes within which a new in-game snapshot replaces the previous one.</summary>
    public int CaptureReplaceMinutes { get; set; } = 5;

    /// <summary>Whether passive capture records only watched items.</summary>
    public bool OnlyRecordWatched { get; set; }

    /// <summary>Which figure flags are judged against.</summary>
    public JudgeBy JudgeBy { get; set; } = JudgeBy.OwnScope;

    /// <summary>Scope kind the add box starts with for new entries.</summary>
    public ScopeKind DefaultScopeKind { get; set; } = ScopeKind.World;

    /// <summary>Scope name the add box starts with; empty means the home world, read at run time.</summary>
    public string DefaultScopeName { get; set; } = string.Empty;

    /// <summary>UI state: the watch table column last sorted by; empty means the default order.</summary>
    public string SortColumn { get; set; } = string.Empty;

    /// <summary>UI state: whether the last sort was descending.</summary>
    public bool SortDescending { get; set; }

    /// <summary>UI state: the ledger's Entries table column last sorted by; empty means the normal order.</summary>
    public string EntriesSortColumn { get; set; } = string.Empty;

    /// <summary>UI state: whether that sort was descending.</summary>
    public bool EntriesSortDescending { get; set; }

    /// <summary>UI state: the names of the Entries table columns that are hidden. Names that match no column are ignored.</summary>
    public List<string> EntriesHiddenColumns { get; set; } = new();

    /// <summary>UI state: whether the ledger window leaves the "~" off figures that sum several entries.</summary>
    public bool HideInferredMarkOnTotals { get; set; }

    /// <summary>Whether every watch entry also tracks every world the character can reach (an entry's own choice wins).</summary>
    public bool TrackAcrossWorlds { get; set; }

    /// <summary>Whether Check also fetches past sales from Universalis (still behind the first-use approval).</summary>
    public bool FetchPastSales { get; set; } = true;

    /// <summary>Full UTC days of past sales asked for on a first fetch (1 to 365).</summary>
    public int HistoryDays { get; set; } = BackfillSettings.DefaultHistoryDays;

    /// <summary>Requests one Check may send before it asks to confirm (1 to 25).</summary>
    public int RequestCeiling { get; set; } = BackfillSettings.DefaultRequestCeiling;

    /// <summary>Largest number of entries one history request may ask for (500 to 100000); not shown in the window.</summary>
    public int MaxEntriesToReturn { get; set; } = BackfillSettings.DefaultMaxEntriesToReturn;

    /// <summary>How far a check looks for other worlds: the home region, or every data center Data Center Travel reaches.</summary>
    public TravelReachKind ReachKind { get; set; } = TravelReachKind.CrossDataCenter;

    /// <summary>Whether a price alert writes a line in chat.</summary>
    public bool AlertChatLine { get; set; } = true;

    /// <summary>Whether a price alert shows a banner in the middle of the screen.</summary>
    public bool AlertToast { get; set; } = true;

    /// <summary>Whether a price alert plays a game chat sound.</summary>
    public bool AlertSound { get; set; } = true;

    /// <summary>Builds the immutable past-sales and cross-world settings the backfill services consume.</summary>
    /// <returns>The settings. Call after <see cref="SettingsRepair.Repair(TrackerSettings?)"/>.</returns>
    public BackfillSettings ToBackfillSettings() => new()
    {
        TrackAcrossWorlds = TrackAcrossWorlds,
        FetchPastSales = FetchPastSales,
        HistoryDays = HistoryDays,
        RequestCeiling = RequestCeiling,
        MaxEntriesToReturn = MaxEntriesToReturn,
        ReachKind = ReachKind,
    };

    /// <summary>Builds the immutable rule settings the Core services consume.</summary>
    /// <returns>The rule settings. Call after <see cref="SettingsRepair.Repair(TrackerSettings?)"/>.</returns>
    public RuleSettings ToRuleSettings() => new()
    {
        MedianWindowDays = MedianWindowDays,
        MinDays = MinDays,
        PercentBelow = PercentBelow,
        ThinSalesPerDay = ThinSalesPerDay,
        StaleAfter = TimeSpan.FromHours(StaleAfterHours),
        SuppressOnThinSales = SuppressOnThinSales,
        FullResolutionDays = FullResolutionDays,
        RollupKeepDays = RollupKeepDays,
        CaptureCoalesce = TimeSpan.FromSeconds(CaptureCoalesceSeconds),
        CaptureReplace = TimeSpan.FromMinutes(CaptureReplaceMinutes),
        OnlyRecordWatched = OnlyRecordWatched,
        JudgeBy = JudgeBy,
    };
}
