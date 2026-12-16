using LunaGilTracker.Core.Backfill;

namespace LunaGilTracker.Core.Settings;

/// <summary>
/// The pure part of the "Past sales and request limit" group of the settings window (design v0.3 D6):
/// wording and the allowed range of each number with clamping. (The revoke list of approved request kinds was removed 2026-12-12 with the first-use approval.)
/// The window only draws what this describes and calls these methods.
/// </summary>
public static class BackfillSettingsUi
{
    /// <summary>The group heading.</summary>
    // Superseded 2026-12-15 (1.11.0.0): was "Past sales and other worlds" (the group no longer holds anything about other worlds: the Track-across-worlds checkbox went).
    public const string GroupTitle = "Past sales and request limit";

    // Removed 2026-12-15 (1.11.0.0, with the "Track prices across worlds" checkbox): TrackAcrossWorldsLabel "Track prices across worlds" and
    // TrackAcrossWorldsTip "Also gets the lowest listing, recent sales and a price trend for the other worlds your character can travel to. Pressing Check then sends more requests."

    /// <summary>The past-sales checkbox label.</summary>
    public const string FetchPastSalesLabel = "Fetch past sales";

    /// <summary>The past-sales checkbox tooltip.</summary>
    // Superseded 2026-12-15 (1.11.0.0): was "Also downloads past sales from the market data service for each item a check looks up. This is one more request per item." (a check no longer fetches past sales; this only turns the automatic background fetch on or off)
    // Superseded 2026-12-15 (1.11.0.0, final polish): ended "...from all worlds in your reach, one item at a time. The history button always works." (untrue while that button is disabled)
    // Superseded 2026-12-16 (1.12.0.0): ended "...from your reach, one item at a time. Each item's history has a button too." (the history window now shows all worlds of your reach)
    public const string FetchPastSalesTip =
        "After a check, slowly downloads up to 30 days of past sales per watched item from your reach. An item's history shows all those worlds and has a button too.";

    /// <summary>The history-days input label.</summary>
    // 2026-12-15 (1.11.0.0): was "Days of past sales on first fetch" (at most 30 days are fetched per item, whatever is set).
    public const string HistoryDaysLabel = "Days of past sales on first fetch (30 at most)";

    /// <summary>The request-ceiling input label.</summary>
    public const string RequestCeilingLabel = "Ask before a check sends more than this many requests";

    /// <summary>The smallest history span.</summary>
    public const int MinHistoryDays = 1;

    /// <summary>The largest history span.</summary>
    public const int MaxHistoryDays = BackfillSettings.MaxHistoryDays;

    /// <summary>The smallest request ceiling.</summary>
    public const int MinRequestCeiling = 1;

    /// <summary>The largest request ceiling.</summary>
    public const int MaxRequestCeiling = BackfillSettings.MaxRequestCeiling;

    /// <summary>Clamps a history span into range.</summary>
    /// <param name="value">The wanted days.</param>
    /// <returns>The value within <see cref="MinHistoryDays"/> to <see cref="MaxHistoryDays"/>.</returns>
    public static int ClampHistoryDays(int value) => Math.Clamp(value, MinHistoryDays, MaxHistoryDays);

    /// <summary>Clamps a request ceiling into range.</summary>
    /// <param name="value">The wanted ceiling.</param>
    /// <returns>The value within <see cref="MinRequestCeiling"/> to <see cref="MaxRequestCeiling"/>.</returns>
    public static int ClampRequestCeiling(int value) => Math.Clamp(value, MinRequestCeiling, MaxRequestCeiling);

    /// <summary>Sets <see cref="TrackerSettings.HistoryDays"/>, clamped.</summary>
    /// <param name="settings">The settings to edit in place.</param>
    /// <param name="days">The wanted days.</param>
    public static void SetHistoryDays(TrackerSettings settings, int days) => settings.HistoryDays = ClampHistoryDays(days);

    /// <summary>Sets <see cref="TrackerSettings.RequestCeiling"/>, clamped.</summary>
    /// <param name="settings">The settings to edit in place.</param>
    /// <param name="ceiling">The wanted ceiling.</param>
    public static void SetRequestCeiling(TrackerSettings settings, int ceiling) => settings.RequestCeiling = ClampRequestCeiling(ceiling);

    /// <summary>Repairs the settings in place; out-of-range numbers return to their defaults.</summary>
    /// <param name="settings">The settings, or null for a fresh default object.</param>
    /// <returns>The repaired settings.</returns>
    public static TrackerSettings Repair(TrackerSettings? settings) => SettingsRepair.Repair(settings);
}
