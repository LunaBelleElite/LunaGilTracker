using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Sync;

/// <summary>One untracked change an import would remove or shrink.</summary>
/// <param name="Id">The entry's id.</param>
/// <param name="At">When it was recorded.</param>
/// <param name="GilBefore">Its gil now.</param>
/// <param name="GilAfter">Its gil after the import: 0 for a removed one.</param>
public sealed record AdjustmentChange(Guid Id, DateTimeOffset At, long GilBefore, long GilAfter);

/// <summary>What an import would do to one character, worked out without writing anything.</summary>
/// <param name="Character">The character, as the ledger on this computer names it.</param>
/// <param name="Refusal">Why this character cannot be synced; null when it can.</param>
/// <param name="EntriesToAdd">Entries in the file that this ledger does not have.</param>
/// <param name="Duplicates">Entries skipped: already here with every revision, or the same facts under another id.</param>
/// <param name="EntriesExtended">Entries already here that gain revisions from the file (an edit or a delete made on the other computer).</param>
/// <param name="ConflictIds">Entries edited on both computers; the newer edit is kept as a new revision.</param>
/// <param name="AdjustmentsToDelete">Untracked changes the other computer's entries explain completely.</param>
/// <param name="AdjustmentsToShrink">Untracked changes they explain in part, with the gil before and after.</param>
/// <param name="AdjustmentsLeft">Untracked changes looked at and left as they are.</param>
/// <param name="RetainerAdjustmentsLeft">Retainer untracked changes on one computer only that stay, in whole or in part.</param>
/// <param name="SnapshotsToAdd">Gil readings in the file that this computer does not have.</param>
/// <param name="Months">The months (<c>yyyy-MM</c>, ascending) that gain lines.</param>
/// <param name="Revisions">Every revision that would be appended.</param>
/// <param name="Snapshots">Every gil reading that would be added.</param>
public sealed record CharacterSyncPlan(
    CharacterKey Character,
    string? Refusal,
    int EntriesToAdd,
    int Duplicates,
    int EntriesExtended,
    IReadOnlyList<Guid> ConflictIds,
    IReadOnlyList<AdjustmentChange> AdjustmentsToDelete,
    IReadOnlyList<AdjustmentChange> AdjustmentsToShrink,
    int AdjustmentsLeft,
    int RetainerAdjustmentsLeft,
    int SnapshotsToAdd,
    IReadOnlyList<string> Months,
    IReadOnlyList<LedgerEntry> Revisions,
    IReadOnlyList<GilSnapshot> Snapshots)
{
    /// <summary>Entries of the retainers' gil that both computers counted, removed or lowered (2026-12-28).</summary>
    public IReadOnlyList<RetainerChange> RetainerChanges { get; init; } = Array.Empty<RetainerChange>();

    /// <summary>True when applying would write anything for this character.</summary>
    public bool HasWrites => Refusal is null && (Revisions.Count > 0 || Snapshots.Count > 0);
}

/// <summary>What an import would do, character by character.</summary>
/// <param name="File">The file the plan was made from; null when the file could not be read.</param>
/// <param name="Refusal">Why nothing can be imported; null when the plan can run (a single character may still be refused).</param>
/// <param name="Characters">One plan per character in the file.</param>
public sealed record SyncPlan(SyncFile? File, string? Refusal, IReadOnlyList<CharacterSyncPlan> Characters)
{
    /// <summary>True when the file could be read and no character is refused, so the plan may be applied (a refusal anywhere stops the whole import).</summary>
    public bool CanApply => Refusal is null && File is not null && Characters.All(c => c.Refusal is null);

    /// <summary>True when applying would write anything.</summary>
    public bool HasChanges => Characters.Any(c => c.HasWrites);

    /// <summary>Entries to add, over every character.</summary>
    public int EntriesToAdd => Characters.Sum(c => c.EntriesToAdd);

    /// <summary>Duplicates skipped, over every character.</summary>
    public int Duplicates => Characters.Sum(c => c.Duplicates);

    /// <summary>Edit conflicts, over every character.</summary>
    public int Conflicts => Characters.Sum(c => c.ConflictIds.Count);

    /// <summary>Untracked changes to remove, over every character.</summary>
    public int AdjustmentsToDelete => Characters.Sum(c => c.AdjustmentsToDelete.Count);

    /// <summary>Untracked changes to shrink, over every character.</summary>
    public int AdjustmentsToShrink => Characters.Sum(c => c.AdjustmentsToShrink.Count);

    /// <summary>Entries of the retainers' gil to correct, over every character.</summary>
    public int RetainerEntriesToCorrect => Characters.Sum(c => c.RetainerChanges.Count);

    /// <summary>Gil readings to add, over every character.</summary>
    public int SnapshotsToAdd => Characters.Sum(c => c.SnapshotsToAdd);
}

/// <summary>The outcome of an import.</summary>
/// <param name="Succeeded">True when it ran, including an import that found nothing to write.</param>
/// <param name="Message">A player-readable reason when it did not run or did not finish; null on success.</param>
/// <param name="EntriesAdded">Entries added.</param>
/// <param name="Duplicates">Duplicates skipped.</param>
/// <param name="Conflicts">Edit conflicts resolved.</param>
/// <param name="AdjustmentsDeleted">Untracked changes removed.</param>
/// <param name="AdjustmentsShrunk">Untracked changes shrunk.</param>
/// <param name="SnapshotsAdded">Gil readings added.</param>
/// <param name="CharactersWritten">Characters whose files were written.</param>
public sealed record SyncResult(
    bool Succeeded,
    string? Message,
    int EntriesAdded,
    int Duplicates,
    int Conflicts,
    int AdjustmentsDeleted,
    int AdjustmentsShrunk,
    int SnapshotsAdded,
    int CharactersWritten)
{
    /// <summary>Entries of the retainers' gil removed or lowered.</summary>
    public int RetainerEntriesCorrected { get; init; }
}
