using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Abstractions;

/// <summary>Whether a character's ledger may be written.</summary>
public enum LedgerLoadState : byte
{
    /// <summary>Readable and writable.</summary>
    Ok,

    /// <summary>Written by a newer build; the whole character is read-only this session.</summary>
    ReadOnlyNewerFormat,
}

/// <summary>Everything loaded for one character.</summary>
/// <param name="Revisions">Every revision, every month.</param>
/// <param name="State">Whether the ledger may be written.</param>
/// <param name="Problems">Player-readable lines for the window.</param>
public sealed record LedgerLoad(IReadOnlyList<LedgerEntry> Revisions, LedgerLoadState State, IReadOnlyList<string> Problems);

/// <summary>Entry-level storage for the ledger.</summary>
public interface ILedgerStore
{
    /// <summary>The characters that have ledgers, read from file headers, not folder names.</summary>
    /// <returns>The character keys.</returns>
    IReadOnlyList<CharacterKey> Characters();

    /// <summary>Loads every month file of a character.</summary>
    /// <param name="character">The character.</param>
    /// <returns>Every revision found, the write state and any problems.</returns>
    LedgerLoad Load(CharacterKey character);

    /// <summary>Writes revisions to their month files.</summary>
    /// <param name="character">The character.</param>
    /// <param name="revisions">The revisions to add.</param>
    /// <returns>False when the ledger is read-only or the write failed.</returns>
    bool Append(CharacterKey character, IReadOnlyList<LedgerEntry> revisions);

    /// <summary>
    /// Copies each named month file that exists to <c>yyyy-MM.jsonl.&lt;tag&gt;</c>, choosing a new name when that exists.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <param name="months">The months, as <c>yyyy-MM</c>.</param>
    /// <param name="tag">The suffix for the safety copy.</param>
    /// <returns>False when any copy failed; the caller must not write.</returns>
    bool BackupMonths(CharacterKey character, IReadOnlyList<string> months, string tag);

    /// <summary>Loads a character's saved retainer snapshots.</summary>
    /// <param name="character">The character.</param>
    /// <returns>The snapshots; empty when none or unreadable.</returns>
    IReadOnlyList<RetainerSnapshot> LoadRetainers(CharacterKey character);

    /// <summary>Saves a character's retainer snapshots.</summary>
    /// <param name="character">The character.</param>
    /// <param name="snapshots">The snapshots to keep.</param>
    /// <returns>False when the write failed.</returns>
    bool SaveRetainers(CharacterKey character, IReadOnlyList<RetainerSnapshot> snapshots);

    /// <summary>The folder CSV exports are written to.</summary>
    string ExportDirectory { get; }
}
