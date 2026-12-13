using LunaGilTracker.Core.Abstractions;

namespace LunaGilTracker.Adapters;

/// <summary>Production <see cref="IDelay"/> over <see cref="Task.Delay(TimeSpan, CancellationToken)"/>.</summary>
public sealed class TaskDelay : IDelay
{
    /// <summary>Waits for <paramref name="delay"/>; the returned task is cancelled when <paramref name="ct"/> is.</summary>
    /// <param name="delay">How long to wait.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes after the wait.</returns>
    public Task Delay(TimeSpan delay, CancellationToken ct) => Task.Delay(delay, ct);
}
