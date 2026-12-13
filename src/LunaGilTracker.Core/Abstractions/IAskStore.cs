namespace LunaGilTracker.Core.Abstractions;

/// <summary>The small document that remembers, across a restart, what was recently asked for. Core owns its shape.</summary>
public interface IAskStore
{
    /// <summary>Reads the document.</summary>
    /// <returns>The raw text, or null when there is none.</returns>
    string? Read();

    /// <summary>Replaces the document.</summary>
    /// <param name="document">The full document text.</param>
    void Write(string document);
}
