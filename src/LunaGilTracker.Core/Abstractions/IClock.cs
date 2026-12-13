namespace LunaGilTracker.Core.Abstractions;

/// <summary>The current time, injectable so rules are testable.</summary>
public interface IClock
{
    /// <summary>The current UTC time.</summary>
    DateTimeOffset UtcNow { get; }
}
