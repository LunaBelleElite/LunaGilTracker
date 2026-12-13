namespace LunaGilTracker.Core.Abstractions;

/// <summary>Stores the watch list as one JSON document.</summary>
public interface IWatchListStore
{
    /// <summary>Reads the stored JSON.</summary>
    /// <returns>The JSON, or null when nothing is stored.</returns>
    string? Read();

    /// <summary>Replaces the stored JSON.</summary>
    /// <param name="json">The new content.</param>
    void Write(string json);
}
