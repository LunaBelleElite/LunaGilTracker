using LunaGilTracker.Core.Abstractions;

namespace LunaGilTracker.Adapters;

/// <summary>The real clock.</summary>
public sealed class SystemClock : IClock
{
    /// <inheritdoc />
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    /// <inheritdoc />
    public TimeSpan Elapsed => TimeSpan.FromMilliseconds(Environment.TickCount64);
}
