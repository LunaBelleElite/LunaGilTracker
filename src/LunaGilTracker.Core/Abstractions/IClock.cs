namespace LunaGilTracker.Core.Abstractions;

/// <summary>The current time, injectable so rules are testable.</summary>
public interface IClock
{
    /// <summary>The current UTC time.</summary>
    DateTimeOffset UtcNow { get; }

    /// <summary>
    /// Time passed since a fixed but arbitrary start, for timing waits. A clock that can be changed by hand or by a time sync
    /// overrides this with a source those do not move; the default follows <see cref="UtcNow"/>.
    /// </summary>
    TimeSpan Elapsed => UtcNow - DateTimeOffset.UnixEpoch;
}
