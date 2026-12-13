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
}
