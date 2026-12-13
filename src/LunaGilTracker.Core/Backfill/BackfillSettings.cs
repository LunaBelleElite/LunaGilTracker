using LunaGilTracker.Core.Scope;

namespace LunaGilTracker.Core.Backfill;

/// <summary>
/// The past-sales and cross-world settings as one immutable value the backfill services consume
/// (design v0.3 D2 and D6). Build it from a repaired <c>TrackerSettings</c> with
/// <c>TrackerSettings.ToBackfillSettings()</c>; the defaults here are the approved ones.
/// </summary>
public sealed record BackfillSettings
{
    /// <summary>Default for <see cref="HistoryDays"/>.</summary>
    public const int DefaultHistoryDays = 90;

    /// <summary>Largest accepted <see cref="HistoryDays"/>.</summary>
    public const int MaxHistoryDays = 365;

    /// <summary>Default for <see cref="RequestCeiling"/>.</summary>
    public const int DefaultRequestCeiling = Universalis.UniversalisLimits.MaxConfirmThreshold;

    /// <summary>Largest accepted <see cref="RequestCeiling"/>.</summary>
    public const int MaxRequestCeiling = Universalis.UniversalisLimits.MaxConfirmThreshold;

    /// <summary>Default for <see cref="MaxEntriesToReturn"/>.</summary>
    public const int DefaultMaxEntriesToReturn = 10000;

    /// <summary>Smallest accepted <see cref="MaxEntriesToReturn"/>.</summary>
    public const int MinMaxEntriesToReturn = 500;

    /// <summary>Largest accepted <see cref="MaxEntriesToReturn"/>.</summary>
    public const int MaxMaxEntriesToReturn = 100000;

    /// <summary>Whether every watch entry tracks every world the character can reach unless it says otherwise.</summary>
    public bool TrackAcrossWorlds { get; init; }

    /// <summary>Whether Check also fetches past sales.</summary>
    public bool FetchPastSales { get; init; } = true;

    /// <summary>Full UTC days of past sales asked for on a first fetch.</summary>
    public int HistoryDays { get; init; } = DefaultHistoryDays;

    /// <summary>Requests one Check may plan before it asks the user to confirm.</summary>
    public int RequestCeiling { get; init; } = DefaultRequestCeiling;

    /// <summary>How far the cross-world reach goes; the default keeps the data-center travel reach.</summary>
    public TravelReachKind ReachKind { get; init; } = TravelReachKind.CrossDataCenter;

    /// <summary>Largest <c>entriesToReturn</c> any history request may use.</summary>
    public int MaxEntriesToReturn { get; init; } = DefaultMaxEntriesToReturn;
}
