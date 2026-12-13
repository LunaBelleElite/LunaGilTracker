namespace LunaGilTracker.Core.Models;

/// <summary>Why a fetch did not produce data.</summary>
public enum FetchFailureKind
{
    /// <summary>The service was busy (for example rate limited).</summary>
    Busy,

    /// <summary>The request timed out.</summary>
    Timeout,

    /// <summary>The service refused the request.</summary>
    Refused,

    /// <summary>The service had no data for the request.</summary>
    NoData,

    /// <summary>The response was not in the expected format.</summary>
    Format,

    /// <summary>The user cancelled.</summary>
    Cancelled,
}

/// <summary>Progress of a multi-request fetch.</summary>
/// <param name="CompletedRequests">Requests finished so far.</param>
/// <param name="TotalRequests">Requests planned.</param>
public sealed record FetchProgress(int CompletedRequests, int TotalRequests);

/// <summary>The outcome of a fetch: what came back, what did not, and why.</summary>
/// <param name="Snapshots">Snapshots that came back.</param>
/// <param name="FailedItemIds">Items the service could not give data for.</param>
/// <param name="RequestsSent">Requests sent.</param>
/// <param name="RequestsFailed">Requests that failed.</param>
/// <param name="Failure">The failure kind when a request failed or was cancelled; null on full success.</param>
public sealed record FetchResult(
    IReadOnlyList<PriceSnapshot> Snapshots,
    IReadOnlyList<uint> FailedItemIds,
    int RequestsSent,
    int RequestsFailed,
    FetchFailureKind? Failure)
{
    /// <summary>
    /// OI-160 (2026-12-12): price-less "empty looks" for a quality the aggregated reply left out while the item's other quality
    /// came back. Written beside <see cref="Snapshots"/> so an older price of that quality can be retired, never counted as an
    /// item written. Empty for every other fetch.
    /// </summary>
    public IReadOnlyList<PriceSnapshot> EmptyLooks { get; init; } = Array.Empty<PriceSnapshot>();
}
