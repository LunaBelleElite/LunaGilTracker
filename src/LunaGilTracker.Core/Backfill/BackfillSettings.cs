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

    /// <summary>
    /// The most days of past sales the planner ever asks for per item in a reach data-center request (1.11.0.0), whatever <see cref="HistoryDays"/> holds:
    /// the planner uses the smaller of the two, silently, so a saved 90 still loads and simply fetches 30. Own-scope requests (entries not
    /// tracked across worlds) keep <see cref="HistoryDays"/> until a later stage decides otherwise.
    /// </summary>
    public const int MaxPastSalesDays = 30;

    /// <summary>
    /// A per-data-center past-sales pair fetched less than this long ago (24 hours) is not planned again (1.11.0.0). A pair fetched
    /// exactly this long ago, or longer, is planned; a fetch stamp in the future counts as recent only up to
    /// <see cref="FutureStampTolerance"/> ahead.
    /// </summary>
    public static readonly TimeSpan HistoryRepeatAfter = TimeSpan.FromHours(24);

    /// <summary>
    /// How far in the future a pair's fetch stamp may be and still count as recent (one day, 1.11.0.0, OI-208). A stamp exactly this far
    /// ahead is still recent; one more second and it is not (a clock that ran ahead must not freeze a pair until that time arrives).
    /// </summary>
    public static readonly TimeSpan FutureStampTolerance = TimeSpan.FromDays(1);

    /// <summary>
    /// How long the background past-sales run waits between one item and the next (10 seconds, 1.11.0.0), on top of the 2-second gap
    /// the client keeps between every two past-sales requests. Not waited after the last item, nor for an item with nothing due.
    /// </summary>
    public static readonly TimeSpan PastSalesItemPause = TimeSpan.FromSeconds(10);

    /// <summary>Default for <see cref="RequestCeiling"/>.</summary>
    public const int DefaultRequestCeiling = Universalis.UniversalisLimits.MaxConfirmThreshold;

    /// <summary>Largest accepted <see cref="RequestCeiling"/>.</summary>
    public const int MaxRequestCeiling = Universalis.UniversalisLimits.MaxConfirmThreshold;

    /// <summary>Default for <see cref="MaxEntriesToReturn"/>.</summary>
    public const int DefaultMaxEntriesToReturn = 10000;

    /// <summary>IGNORED by planning since 1.11.0.0 (cross-world listings are always planned); kept so the settings still map across.</summary>
    public bool TrackAcrossWorlds { get; init; }

    /// <summary>
    /// Whether past sales download slowly in the background after a check (a check itself sends no past-sales request). The history
    /// window's Fetch past sales button works whatever this says.
    /// </summary>
    public bool FetchPastSales { get; init; } = true;

    /// <summary>Full UTC days of past sales asked for on a first fetch.</summary>
    public int HistoryDays { get; init; } = DefaultHistoryDays;

    /// <summary>Requests one Check may plan before it asks the user to confirm.</summary>
    public int RequestCeiling { get; init; } = DefaultRequestCeiling;

    /// <summary>How far the cross-world reach goes; the default keeps the data-center travel reach.</summary>
    public TravelReachKind ReachKind { get; init; } = TravelReachKind.CrossDataCenter;

    /// <summary>Largest <c>entriesToReturn</c> any history request may use. Not a user setting: the plugin always uses the default.</summary>
    public int MaxEntriesToReturn { get; init; } = DefaultMaxEntriesToReturn;
}
