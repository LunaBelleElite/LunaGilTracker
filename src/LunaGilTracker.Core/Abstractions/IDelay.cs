namespace LunaGilTracker.Core.Abstractions;

/// <summary>Waits, injectable so pacing is testable without sleeping.</summary>
public interface IDelay
{
    /// <summary>Waits for <paramref name="delay"/>.</summary>
    /// <param name="delay">How long to wait.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes after the wait.</returns>
    Task Delay(TimeSpan delay, CancellationToken ct);
}
