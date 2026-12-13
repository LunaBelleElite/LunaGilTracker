using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Universalis;

/// <summary>A client that says which ids each request holds as it sends it, so only what was sent is remembered as asked.</summary>
public interface IRequestAnnouncingClient
{
    /// <summary>As <c>IUniversalisClient.GetAggregatedAsync</c>, with a notice before each request.</summary>
    /// <param name="itemIds">The item ids.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="homeWorldId">Home world id used for DataTime, or null.</param>
    /// <param name="onSending">
    /// Called with exactly the ids of one request, immediately before that request goes out, after the gap wait and its
    /// cancellation check; never for a request that is not sent. A back-off retry of the same request is not announced again.
    /// </param>
    /// <param name="onChunk">Optional; awaited after each chunk.</param>
    /// <param name="progress">Optional progress sink.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The aggregate of all chunks.</returns>
    Task<FetchResult> GetAggregatedAsync(
        IReadOnlyList<uint> itemIds,
        MarketScope scope,
        uint? homeWorldId,
        Action<IReadOnlyList<uint>> onSending,
        Func<FetchResult, CancellationToken, Task>? onChunk,
        IProgress<FetchProgress>? progress,
        CancellationToken ct);

    /// <summary>As <c>IUniversalisClient.GetListingsAsync</c>, with a notice before each request.</summary>
    /// <param name="itemIds">The item ids.</param>
    /// <param name="dataCenter">The data center.</param>
    /// <param name="onSending">As for <see cref="GetAggregatedAsync"/>.</param>
    /// <param name="onChunk">Optional; awaited after each chunk.</param>
    /// <param name="progress">Optional progress sink.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The aggregate of all chunks.</returns>
    Task<FetchResult> GetListingsAsync(
        IReadOnlyList<uint> itemIds,
        MarketScope dataCenter,
        Action<IReadOnlyList<uint>> onSending,
        Func<FetchResult, CancellationToken, Task>? onChunk,
        IProgress<FetchProgress>? progress,
        CancellationToken ct);
}
