using LunaGilTracker.Core.Abstractions;

namespace LunaGilTracker.Adapters;

/// <summary>The real clock.</summary>
public sealed class SystemClock : IClock
{
    /// <inheritdoc />
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
