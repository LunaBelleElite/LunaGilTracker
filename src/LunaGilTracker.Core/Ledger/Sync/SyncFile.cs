using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Storage;

namespace LunaGilTracker.Core.Ledger.Sync;

/// <summary>One character's part of a sync file.</summary>
/// <param name="Character">Whose ledger and readings these are.</param>
/// <param name="Revisions">Every revision of every entry, deleted ones and history included.</param>
/// <param name="Snapshots">The character's gil readings.</param>
public sealed record SyncCharacter(CharacterKey Character, IReadOnlyList<LedgerEntry> Revisions, IReadOnlyList<GilSnapshot> Snapshots);

/// <summary>A whole sync file.</summary>
/// <param name="ExportedAt">When it was made (UTC).</param>
/// <param name="Machine">The label of the computer that made it; may be empty.</param>
/// <param name="Characters">One part per character.</param>
public sealed record SyncFile(DateTimeOffset ExportedAt, string Machine, IReadOnlyList<SyncCharacter> Characters);

/// <summary>The result of reading a sync file's text.</summary>
/// <param name="Outcome">The header-level verdict: Ok, Corrupt (unreadable header, or the end marker is missing, so the file is cut short), or NewerFormat.</param>
/// <param name="File">The file's content when the outcome is Ok; null otherwise.</param>
/// <param name="SkippedLines">Lines after a good header that were unreadable and left out.</param>
/// <param name="FoundFormat">The header's format number when it could be read.</param>
public sealed record SyncDecode(LedgerDecodeOutcome Outcome, SyncFile? File, int SkippedLines, int? FoundFormat);
