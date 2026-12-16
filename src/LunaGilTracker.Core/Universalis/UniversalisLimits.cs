namespace LunaGilTracker.Core.Universalis;

/// <summary>
/// The market-data service's request limit as this plugin assumes it, and the much lower figures the plugin keeps to.
/// The assumed limit (25 requests per second, burst 50) is THIRD-PARTY and UNVERIFIED: it is quoted from the sibling
/// Luna Shopping List's notes (design v0.1 section 6), not from the service's own documentation. To change the
/// assumption edit the three <c>Assumed</c> and <c>LimitWindowSeconds</c> constants; every other figure is derived from them.
/// The rule: the plugin sends at most HALF as many requests, spread over TWICE the time, so its sustained rate is a
/// quarter of the limit. In the user's words: a limit of 10 requests per 5 seconds means 5 requests per 10 seconds.
/// </summary>
public static class UniversalisLimits
{
    /// <summary>Assumed sustained limit in requests per second. THIRD-PARTY, UNVERIFIED.</summary>
    public const int AssumedRatePerSecond = 25;

    /// <summary>Assumed burst allowance in requests. THIRD-PARTY, UNVERIFIED.</summary>
    public const int AssumedBurst = 50;

    /// <summary>The window, in seconds, over which the limit is counted. An assumption, UNVERIFIED.</summary>
    public const int LimitWindowSeconds = 5;

    private static readonly LimitFigures Current = Derive(AssumedRatePerSecond, AssumedBurst, LimitWindowSeconds);

    /// <summary>Requests the assumed limit allows in one <see cref="LimitWindowSeconds"/> window (125).</summary>
    public const int RequestsPerLimitWindow = AssumedRatePerSecond * LimitWindowSeconds;

    /// <summary>Requests the plugin allows itself per <see cref="SafeWindowSeconds"/>: half the limit's count, rounded down (62).</summary>
    public const int SafeRequestsPerSafeWindow = RequestsPerLimitWindow / 2;

    /// <summary>The plugin's window in seconds: double the limit's window (10).</summary>
    public const int SafeWindowSeconds = LimitWindowSeconds * 2;

    /// <summary>
    /// The shortest wait between two requests: <see cref="SafeWindowSeconds"/> spread over <see cref="SafeRequestsPerSafeWindow"/>
    /// requests, rounded up (162 ms). That is at most 6.17 requests a second, a quarter of the assumed limit.
    /// </summary>
    public static TimeSpan MinRequestGap => Current.MinRequestGap;

    /// <summary>
    /// The wait before every past-sales (history) request after the client's first request: 2 seconds, deliberately far above
    /// <see cref="MinRequestGap"/> (162 ms) so the many per-world history requests stay a small fraction of the service's
    /// limit (0.5 requests a second against the assumed 25, about 2 percent, well inside the "quarter of the limit" policy). Never below
    /// <see cref="MinRequestGap"/>; the client raises a shorter value to it.
    /// </summary>
    public static readonly TimeSpan HistoryRequestGap = TimeSpan.FromSeconds(2);

    /// <summary>The largest value the "ask before a check sends more than this many requests" setting may hold: half the burst (25).</summary>
    public const int MaxConfirmThreshold = AssumedBurst / 2;

    /// <summary>Works out the plugin's figures from an assumed limit.</summary>
    /// <param name="ratePerSecond">The limit in requests per second.</param>
    /// <param name="burst">The burst allowance in requests.</param>
    /// <param name="windowSeconds">The window the limit is counted over, in seconds.</param>
    /// <returns>The derived figures.</returns>
    public static LimitFigures Derive(int ratePerSecond, int burst, int windowSeconds)
    {
        var perWindow = ratePerSecond * windowSeconds;
        var safeCount = perWindow / 2;
        var safeSeconds = windowSeconds * 2;
        var gapMs = (long)Math.Ceiling(safeSeconds * 1000.0 / safeCount);
        return new LimitFigures(perWindow, safeCount, safeSeconds, TimeSpan.FromMilliseconds(gapMs), burst / 2);
    }
}

/// <summary>The figures <see cref="UniversalisLimits.Derive"/> works out from an assumed limit.</summary>
/// <param name="RequestsPerLimitWindow">Requests the limit allows in one of its windows.</param>
/// <param name="SafeRequests">Requests the plugin allows itself per safe window.</param>
/// <param name="SafeWindowSeconds">The plugin's window in seconds.</param>
/// <param name="MinRequestGap">The shortest wait between two requests.</param>
/// <param name="MaxConfirmThreshold">The largest allowed confirm threshold.</param>
public sealed record LimitFigures(int RequestsPerLimitWindow, int SafeRequests, int SafeWindowSeconds, TimeSpan MinRequestGap, int MaxConfirmThreshold);
