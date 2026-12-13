using LunaGilTracker.Core.Backfill;

namespace LunaGilTracker.Core.Settings;

/// <summary>
/// The pure part of the "Past sales and other worlds" group of the settings window (design v0.3 D6):
/// wording and the allowed range of each number with clamping. (The revoke list of approved request kinds was removed 2026-12-12 with the first-use approval.)
/// The window only draws what this describes and calls these methods.
/// </summary>
public static class BackfillSettingsUi
{
    /// <summary>The group heading.</summary>
    public const string GroupTitle = "Past sales and other worlds";

    /// <summary>The heading of the collapsing section holding the rarely changed numbers.</summary>
    public const string AdvancedTitle = "Advanced";

    /// <summary>The cross-world checkbox label.</summary>
    public const string TrackAcrossWorldsLabel = "Track prices across worlds";

    /// <summary>The cross-world checkbox tooltip.</summary>
    public const string TrackAcrossWorldsTip =
        "Also gets the lowest listing, recent sales and a price trend for the other worlds your character can travel to. Pressing Check then sends more requests.";

    /// <summary>The past-sales checkbox label.</summary>
    public const string FetchPastSalesLabel = "Fetch past sales";

    /// <summary>The past-sales checkbox tooltip.</summary>
    public const string FetchPastSalesTip =
        "Also downloads past sales from the market data service for each item a check looks up. This is one more request per item, or more when other worlds are tracked.";

    /// <summary>The history-days input label.</summary>
    public const string HistoryDaysLabel = "Days of past sales on first fetch";

    /// <summary>The request-ceiling input label.</summary>
    public const string RequestCeilingLabel = "Ask before a check sends more than this many requests";

    /// <summary>The max-entries input label.</summary>
    public const string MaxEntriesLabel = "Most sales one history request asks for";

    /// <summary>The text the max-entries widget id was built from before its label was reworded; kept so the id does not change. Never shown.</summary>
    public const string MaxEntriesIdKey = "Largest number of sales asked for in one history request";

    /// <summary>The smallest history span.</summary>
    public const int MinHistoryDays = 1;

    /// <summary>The largest history span.</summary>
    public const int MaxHistoryDays = BackfillSettings.MaxHistoryDays;

    /// <summary>The smallest request ceiling.</summary>
    public const int MinRequestCeiling = 1;

    /// <summary>The largest request ceiling.</summary>
    public const int MaxRequestCeiling = BackfillSettings.MaxRequestCeiling;

    /// <summary>The smallest entries-per-request cap.</summary>
    public const int MinMaxEntries = BackfillSettings.MinMaxEntriesToReturn;

    /// <summary>The largest entries-per-request cap.</summary>
    public const int MaxMaxEntries = BackfillSettings.MaxMaxEntriesToReturn;

    /// <summary>Clamps a history span into range.</summary>
    /// <param name="value">The wanted days.</param>
    /// <returns>The value within <see cref="MinHistoryDays"/> to <see cref="MaxHistoryDays"/>.</returns>
    public static int ClampHistoryDays(int value) => Math.Clamp(value, MinHistoryDays, MaxHistoryDays);

    /// <summary>Clamps a request ceiling into range.</summary>
    /// <param name="value">The wanted ceiling.</param>
    /// <returns>The value within <see cref="MinRequestCeiling"/> to <see cref="MaxRequestCeiling"/>.</returns>
    public static int ClampRequestCeiling(int value) => Math.Clamp(value, MinRequestCeiling, MaxRequestCeiling);

    /// <summary>Clamps an entries-per-request cap into range.</summary>
    /// <param name="value">The wanted cap.</param>
    /// <returns>The value within <see cref="MinMaxEntries"/> to <see cref="MaxMaxEntries"/>.</returns>
    public static int ClampMaxEntries(int value) => Math.Clamp(value, MinMaxEntries, MaxMaxEntries);

    /// <summary>Sets <see cref="TrackerSettings.HistoryDays"/>, clamped.</summary>
    /// <param name="settings">The settings to edit in place.</param>
    /// <param name="days">The wanted days.</param>
    public static void SetHistoryDays(TrackerSettings settings, int days) => settings.HistoryDays = ClampHistoryDays(days);

    /// <summary>Sets <see cref="TrackerSettings.RequestCeiling"/>, clamped.</summary>
    /// <param name="settings">The settings to edit in place.</param>
    /// <param name="ceiling">The wanted ceiling.</param>
    public static void SetRequestCeiling(TrackerSettings settings, int ceiling) => settings.RequestCeiling = ClampRequestCeiling(ceiling);

    /// <summary>Sets <see cref="TrackerSettings.MaxEntriesToReturn"/>, clamped.</summary>
    /// <param name="settings">The settings to edit in place.</param>
    /// <param name="entries">The wanted cap.</param>
    public static void SetMaxEntries(TrackerSettings settings, int entries) => settings.MaxEntriesToReturn = ClampMaxEntries(entries);

    /// <summary>Repairs the settings in place; out-of-range numbers return to their defaults.</summary>
    /// <param name="settings">The settings, or null for a fresh default object.</param>
    /// <returns>The repaired settings.</returns>
    public static TrackerSettings Repair(TrackerSettings? settings) => SettingsRepair.Repair(settings);
}
