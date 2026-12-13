using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Backfill;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.CheckIn;

/// <summary>
/// What <see cref="CheckInService"/> needs for the listings and past-sales phases (design v0.3 D8). Without it the
/// service does exactly what v0.1 did: aggregated prices only, no ceiling, no gate.
/// </summary>
public sealed record CheckInBackfillOptions
{
    /// <summary>The history store, read by the past-sales writer for the lines to replace and to dedupe against.</summary>
    public required IHistoryStore Store { get; init; }

    /// <summary>Supplies the past-sales and cross-world settings, read at plan time.</summary>
    public required Func<BackfillSettings> Settings { get; init; }

    /// <summary>The game's world data (home world and every world); null means no travel reach and no own world.</summary>
    public IWorldInfo? World { get; init; }

    /// <summary>The backfill-state document; null means every pair gets the full window and nothing is recorded.</summary>
    public IBackfillStateStore? StateStore { get; init; }
}

/// <summary>A check's whole plan, computed without sending anything: what the window shows before Check sends.</summary>
/// <param name="Check">The aggregated (price) plan, exactly as v0.1 computed it.</param>
/// <param name="Backfill">The data-center list, listings and past-sales requests, as planned.</param>
/// <param name="Verdict">The limiter's verdict over <paramref name="Backfill"/>'s total.</param>
public sealed record CheckInPlan(CheckPlan Check, BackfillPlan Backfill, LimiterVerdict Verdict)
{
    /// <summary>True when the total is over the ceiling, so Check must not send until the user confirms that total.</summary>
    public bool NeedsConfirmation => Verdict.ConfirmationRequired;

    /// <summary>The Universalis data centers of the travel reach used for this plan, in name order; empty when unknown.</summary>
    public IReadOnlyList<string> ReachDataCenters { get; init; } = Array.Empty<string>();

    /// <summary>
    /// True when a cross-world entry is being fetched but no data-center list has been seen yet, so this plan holds no
    /// cross-world request. When the list request succeeds during the check, the run re-plans with the real reach
    /// and sends the cross-world requests in the same check if the new total fits the ceiling or the confirmed total; otherwise
    /// they wait for the next check (<see cref="CheckInSummary.CrossWorldDeferred"/>).
    /// </summary>
    public bool ReachUnknown { get; init; }

    /// <summary>Plain-language notes from resolving the reach (home world unknown, worlds Universalis doesn't list, no match).</summary>
    public IReadOnlyList<string> ReachNotes { get; init; } = Array.Empty<string>();

    /// <summary>
    /// (Scope, item) pairs left out of the plan because their scope has no name (blank or only spaces): nothing is asked
    /// for them, in watch-list order, each pair once. Shown as "scope name missing" (<c>UiText.ScopeNameMissingNote</c>).
    /// </summary>
    public IReadOnlyList<(MarketScope Scope, uint ItemId)> ScopeNameMissing { get; init; } = Array.Empty<(MarketScope Scope, uint ItemId)>();
}

/// <summary>The user's answers to the prompts a plan can raise, passed to <see cref="CheckInService.RunAsync(IReadOnlyList{WatchEntry}, Cache.ForceSet, CheckConfirmation, IProgress{CheckProgress}?, CancellationToken)"/>.</summary>
public sealed record CheckConfirmation
{
    /// <summary>No confirmation.</summary>
    public static CheckConfirmation None { get; } = new();

    /// <summary>
    /// The request total the user agreed to send over the ceiling ("Send 348 requests"), or null when they did not. An
    /// over-ceiling plan is sent only when this is at least the plan's total; otherwise nothing at all is sent.
    /// </summary>
    public int? ConfirmedRequests { get; init; }
}

/// <summary>Which part of a check a progress report belongs to, in the order they run.</summary>
public enum CheckPhase
{
    /// <summary>Universalis's list of data centers.</summary>
    DataCenterList = 0,

    /// <summary>Aggregated prices.</summary>
    Prices = 1,

    /// <summary>Listings on every world.</summary>
    Listings = 2,

    /// <summary>Past sales.</summary>
    PastSales = 3,
}

/// <summary>Progress over a whole check: "Request 45 of 148: past sales, item 3 of 20, data center 5 of 7."</summary>
/// <param name="CompletedRequests">Planned requests finished so far, across every phase.</param>
/// <param name="TotalRequests">Requests in the whole plan.</param>
/// <param name="Phase">The phase the finished request belonged to.</param>
/// <param name="Item">For past sales, the 1-based item being fetched; 0 otherwise.</param>
/// <param name="ItemCount">For past sales, the items with a past-sales request; 0 otherwise.</param>
/// <param name="DataCenter">For listings and past sales, the 1-based data center (or scope) of the request; 0 otherwise.</param>
/// <param name="DataCenterCount">For listings, the data centers with a listings request; for past sales, that item's scopes; 0 otherwise.</param>
public sealed record CheckProgress(
    int CompletedRequests,
    int TotalRequests,
    CheckPhase Phase,
    int Item,
    int ItemCount,
    int DataCenter,
    int DataCenterCount);
