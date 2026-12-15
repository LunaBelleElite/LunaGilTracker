using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Abstractions;

/// <summary>Where a character's gil snapshots are kept. Implementations never throw.</summary>
public interface IGilSnapshotStore
{
    /// <summary>Every readable snapshot of a character, oldest first. Unreadable lines are left out; a failure gives an empty list.</summary>
    /// <param name="character">Whose snapshots.</param>
    /// <returns>The snapshots, oldest first.</returns>
    IReadOnlyList<GilSnapshot> Read(CharacterKey character);

    /// <summary>Adds one snapshot after the existing ones.</summary>
    /// <param name="snapshot">The snapshot to keep.</param>
    /// <returns>True when it was stored; false when it was not (read-only newer-format file, or an I/O failure that the implementation logged).</returns>
    bool Append(GilSnapshot snapshot);

    /// <summary>
    /// Adds snapshots that are not stored yet (judged by time and balance together), keeping the file in time order, even when some
    /// of them are older than the ones already stored. Snapshots already stored are not added again.
    /// </summary>
    /// <remarks>The default does nothing and returns false: a store must override it to take part in a sync.</remarks>
    /// <param name="character">Whose snapshots.</param>
    /// <param name="snapshots">The snapshots to add; any already stored are ignored.</param>
    /// <returns>True when the file now holds every one of them; false for a newer-format file or an I/O failure (nothing is changed then). Never throws.</returns>
    bool MergeIn(CharacterKey character, IReadOnlyList<GilSnapshot> snapshots) => false;

    /// <summary>Copies a character's snapshot file to <c>gil-snapshots.jsonl.&lt;tag&gt;</c>, choosing a new name when that exists.</summary>
    /// <remarks>The default returns true, meaning there is nothing to copy; a store that keeps a file must override it.</remarks>
    /// <param name="character">Whose snapshots.</param>
    /// <param name="tag">The suffix for the safety copy.</param>
    /// <returns>True when the copy was made or there was no file; false when a copy failed (the caller must not write). Never throws.</returns>
    bool BackupSnapshots(CharacterKey character, string tag) => true;
}
