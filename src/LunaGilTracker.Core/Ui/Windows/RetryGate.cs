namespace LunaGilTracker.Core.Ui.Windows;

/// <summary>
/// Remembers that an attempt failed and says when the next one may start, so a window whose rebuild throws retries
/// every few seconds instead of every frame.
/// </summary>
public sealed class RetryGate
{
    private readonly TimeSpan _delay;
    private DateTimeOffset _failedAt;

    /// <summary>Creates a gate that is not failed.</summary>
    /// <param name="delay">How long after a failure the next attempt waits.</param>
    public RetryGate(TimeSpan delay) => _delay = delay;

    /// <summary>True from <see cref="RecordFailure"/> until <see cref="Reset"/>.</summary>
    public bool Failed { get; private set; }

    /// <summary>Whether an attempt may start now: always when not failed, otherwise once the delay has passed or the clock moved back.</summary>
    /// <param name="now">The current time.</param>
    /// <returns>True when the attempt may start.</returns>
    public bool CanTry(DateTimeOffset now) => !Failed || now < _failedAt || now - _failedAt >= _delay;

    /// <summary>Records a failed attempt.</summary>
    /// <param name="now">The current time.</param>
    public void RecordFailure(DateTimeOffset now)
    {
        Failed = true;
        _failedAt = now;
    }

    /// <summary>Records a successful attempt.</summary>
    public void Reset() => Failed = false;
}
