namespace LunaGilTracker.Core.Abstractions;

/// <summary>
/// Reads and writes the one backfill-state document (<c>history/backfill-state.json</c>) as text. Core owns
/// the document's shape; an adapter owns the file. A missing or unreadable file means "no record", never an
/// exception.
/// </summary>
public interface IBackfillStateStore
{
    /// <summary>Reads the document.</summary>
    /// <returns>The raw text, or null when there is none.</returns>
    string? Read();

    /// <summary>Replaces the document.</summary>
    /// <param name="document">The full document text.</param>
    /// <returns>True when it was written.</returns>
    bool Write(string document);

    /// <summary>Asks for a corrupt document to be set aside as a <c>.bad</c> copy.</summary>
    void SetAside();
}
