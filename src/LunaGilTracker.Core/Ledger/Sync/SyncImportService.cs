using System.Globalization;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Editing;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Storage;
using FactsKey = (long At, LunaGilTracker.Core.Ledger.Model.LedgerKind Kind, uint? ItemId, LunaGilTracker.Core.Models.Quality? Quality, int Quantity, long? Gil);

namespace LunaGilTracker.Core.Ledger.Sync;

/// <summary>
/// Brings the content of a sync file (another computer's export) into this computer's ledgers and gil readings. Same shape as
/// <see cref="LedgerMergeService"/>: <see cref="Plan(SyncFile)"/> works out the result and writes nothing, <see cref="Apply"/> plans
/// again, makes safety copies and writes.
/// </summary>
/// <remarks>
/// <para>The rules, per character: (1) an entry with the same id and the same revisions is skipped; revisions the file has and this ledger
/// lacks are added (an edit or delete made on the other computer). (2) The same id with the same revision number but different content
/// is an edit made on both computers: both stay as history and the later <c>RecordedAt</c> wins (a user's edit, delete or
/// restore always wins over anything automatic), written as a new revision (the highest
/// number plus one) whose reason starts with <see cref="KeptNewerReason"/>; it is counted. (3) A different id with the same facts as an
/// entry here (the comparison <see cref="LedgerMergeService"/> uses) is skipped as a duplicate; each entry here can stand for only one
/// file entry. (4) An untracked change that the other computer's entries explain is deleted or shrunk (<see cref="AdjustmentOverlap"/>), for the
/// file's own untracked changes and for this computer's alike, and one that an earlier sync already corrected is never calculated again.
/// (5) Gil of a retainer that both computers counted is taken off again, to the gil (<see cref="RetainerOverlap"/>, 2026-12-28; was: retainer
/// untracked changes were only counted). Gil readings are united by time and balance and kept in time order.</para>
/// <para>Nothing is ever deleted: a removed untracked change is a new revision marked deleted. Revisions the sync writes carry the reason typed
/// at import after a fixed text, and two computers that write the same correction independently write the same revision.</para>
/// <para>Limit: if a write is cut short between two month files, running the import again finishes the entries, but an untracked change whose
/// explaining entries were already written is then judged as a change that exists on both computers and is no longer corrected.</para>
/// </remarks>
public sealed class SyncImportService
{
    /// <summary>The start of the reason of a revision that keeps the newer of two edits.</summary>
    public const string KeptNewerReason = "Sync: kept newer edit";

    /// <summary>The reason of the revision that deletes an untracked change the other computer's entries explain.</summary>
    public const string ExplainedReason = "Sync: gil explained by entries from the other computer";

    /// <summary>The start of the reason of the revision that reduces an untracked change; the amounts follow.</summary>
    public const string ReducedReasonPrefix = "Sync: reduced from ";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly ILedgerStore _store;
    private readonly IGilSnapshotStore _snapshots;
    private readonly IClock _clock;

    /// <summary>Creates the service.</summary>
    /// <param name="ledger">The ledger store of this computer.</param>
    /// <param name="snapshots">The gil snapshot store of this computer.</param>
    /// <param name="clock">Supplies the time of the sync.</param>
    public SyncImportService(ILedgerStore ledger, IGilSnapshotStore snapshots, IClock clock)
    {
        _store = ledger;
        _snapshots = snapshots;
        _clock = clock;
    }

    /// <summary>Reads a sync file's text and works out what importing it would do. Writes nothing.</summary>
    /// <param name="fileText">The text of the file.</param>
    /// <returns>The plan; refused (with no file) when the text is corrupt, cut short, in a newer format or has unreadable lines.</returns>
    public SyncPlan Plan(string fileText)
    {
        var decoded = SyncFileCodec.Decode(fileText ?? string.Empty);
        if (decoded.Outcome == LedgerDecodeOutcome.NewerFormat)
        {
            return Refused("This sync file was written by a newer LunaGilTracker and cannot be read. Update LunaGilTracker on this computer, then import again.");
        }

        if (decoded.Outcome != LedgerDecodeOutcome.Ok || decoded.File is null)
        {
            return Refused("This is not a readable sync file, or it was cut short. Export it again.");
        }

        return decoded.SkippedLines > 0
            ? Refused($"This sync file has {decoded.SkippedLines.ToString(Inv)} unreadable line(s), so it may have lost entries. Export it again.")
            : Plan(decoded.File);
    }

    /// <summary>Works out what importing a file would do. Writes nothing.</summary>
    /// <param name="file">The file's content.</param>
    /// <returns>The plan, one entry per character in the file.</returns>
    public SyncPlan Plan(SyncFile file) => Build(file, null);

    /// <summary>Runs the import. Plans again from the plan's file, so a stale plan cannot write twice.</summary>
    /// <param name="plan">The plan the user saw; only its file is used.</param>
    /// <param name="reason">Why; must not be blank. It is written into the reasons of the revisions the sync adds.</param>
    /// <returns>What happened.</returns>
    public SyncResult Apply(SyncPlan plan, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Failed("A reason is required.");
        }

        if (plan.File is null)
        {
            return Failed(plan.Refusal ?? "There is nothing to import.");
        }

        var fresh = Build(plan.File, reason.Trim());
        if (!fresh.CanApply)
        {
            return Failed(fresh.Refusal ?? fresh.Characters.First(c => c.Refusal is not null).Refusal!);
        }

        var writing = fresh.Characters.Where(c => c.HasWrites).ToList();
        if (writing.Count == 0)
        {
            return new SyncResult(true, null, 0, fresh.Duplicates, 0, 0, 0, 0, 0);
        }

        var now = _clock.UtcNow;
        var tag = "presync-" + now.UtcDateTime.ToString("yyyyMMdd-HHmmss", Inv);
        foreach (var c in writing)
        {
            if (c.Revisions.Count > 0 && !_store.BackupMonths(c.Character, c.Months, tag))
            {
                return Failed("The safety copy of the ledger could not be made, so nothing was synced.");
            }

            if (c.Snapshots.Count > 0 && !_snapshots.BackupSnapshots(c.Character, tag))
            {
                return Failed("The safety copy of the gil readings could not be made, so nothing was synced.");
            }
        }

        var written = true;
        foreach (var c in writing)
        {
            if (c.Revisions.Count > 0)
            {
                written &= _store.Append(c.Character, c.Revisions);
            }

            if (c.Snapshots.Count > 0)
            {
                written &= _snapshots.MergeIn(c.Character, c.Snapshots);
            }
        }

        return written
            ? new SyncResult(
                true, null, fresh.EntriesToAdd, fresh.Duplicates, fresh.Conflicts, fresh.AdjustmentsToDelete, fresh.AdjustmentsToShrink,
                fresh.SnapshotsToAdd, writing.Count) { RetainerEntriesCorrected = fresh.RetainerEntriesToCorrect }
            : Failed("The sync could not be fully written. Run it again to finish; nothing is duplicated. An untracked change in a month that was not written may then stay as it was.");
    }

    private static SyncPlan Refused(string why) => new(null, why, Array.Empty<CharacterSyncPlan>());

    private static SyncResult Failed(string message) => new(false, message, 0, 0, 0, 0, 0, 0, 0);

    private static int? NextRevision(IEnumerable<LedgerEntry> revisions)
    {
        var highest = revisions.Max(r => r.Revision);
        return highest == int.MaxValue ? null : highest + 1;
    }

    // 2026-12-28: which side of a conflict wins whichever came later: what the user made of the entry over anything automatic (OI-226,
    // was: over a sync's correction only, so the other computer's next visit undid a deletion); a sync's correction over a
    // transfer the other computer only guessed from the same untracked change; of two such corrections of a retainer's entry the one
    // that leaves less, so no entry goes up; and an announced sale whose listing went over one placed only by its gil.
    private static bool Outranks(List<LedgerEntry> side, List<LedgerEntry> other)
    {
        var (edit, against) = (LedgerRevisions.Latest(side), LedgerRevisions.Latest(other));
        var (users, othersUsers) = (RetainerOverlap.IsUsersChoice(side), RetainerOverlap.IsUsersChoice(other));
        return users || othersUsers
            ? users && !othersUsers
            : (AdjustmentOverlap.IsBySync(edit) && RetainerOverlap.GuessedFrom(other) is not null)
                || (edit.Retainer is not null && AdjustmentOverlap.IsBySync(edit) && AdjustmentOverlap.IsBySync(against) && Left(edit) < Left(against))
                || (edit.Notes.Contains(LedgerNote.InventoryConfirmed) && against.Notes.Contains(LedgerNote.RetainerGilCounted));

        static long Left(LedgerEntry e) => e.Deleted ? 0 : Views.Saturating.Abs(e.GilDelta ?? 0);
    }

    private static Dictionary<Guid, List<LedgerEntry>> Group(IEnumerable<LedgerEntry> revisions) =>
        revisions.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.ToList());

    private static DateTimeOffset FirstTime(List<LedgerEntry> revisions) => revisions.Min(r => r.At);

    private SyncPlan Build(SyncFile file, string? reason)
    {
        if (file.Characters.GroupBy(c => c.Character).Any(g => g.Count() > 1))
        {
            return new SyncPlan(file, "The sync file lists a character twice, so it cannot be read safely. Export it again.", Array.Empty<CharacterSyncPlan>());
        }

        var now = _clock.UtcNow;
        return new SyncPlan(file, null, file.Characters.Select(c => PlanCharacter(c, now, reason)).ToList());
    }

    private CharacterKey TargetKey(CharacterKey fromFile)
    {
        foreach (var known in _store.Characters())
        {
            if (known.Equals(fromFile))
            {
                return known;
            }
        }

        return fromFile;
    }

    private CharacterSyncPlan RefusedCharacter(CharacterKey target, string why) =>
        new(target, why, 0, 0, 0, Array.Empty<Guid>(), Array.Empty<AdjustmentChange>(), Array.Empty<AdjustmentChange>(), 0, 0, 0,
            Array.Empty<string>(), Array.Empty<LedgerEntry>(), Array.Empty<GilSnapshot>());

    private CharacterSyncPlan PlanCharacter(SyncCharacter fromFile, DateTimeOffset now, string? reason)
    {
        var target = TargetKey(fromFile.Character);
        var load = _store.Load(target);
        if (load.State != LedgerLoadState.Ok)
        {
            return RefusedCharacter(target, ManualEditService.ReadOnlyMessage);
        }

        var suffix = reason is null ? string.Empty : RevisionContent.UserReasonMarker + reason;
        var theirs = Group(fromFile.Revisions.Select(r => r with { Character = target }));
        var mine = Group(load.Revisions);

        // Rule 3: the entries here that no file entry shares an id with are the ones a file entry may duplicate, by facts, one for one.
        var availableFacts = new Dictionary<FactsKey, Queue<Guid>>();
        foreach (var id in mine.Keys.Where(id => !theirs.ContainsKey(id)).OrderBy(id => FirstTime(mine[id])).ThenBy(id => id))
        {
            var facts = LedgerMergeService.Facts(LedgerRevisions.Latest(mine[id]));
            if (!availableFacts.TryGetValue(facts, out var queue))
            {
                availableFacts[facts] = queue = new Queue<Guid>();
            }

            queue.Enqueue(id);
        }

        var shared = new List<Guid>();
        var added = new List<Guid>();
        var claimed = new HashSet<Guid>();
        var duplicates = 0;
        foreach (var id in theirs.Keys.OrderBy(id => FirstTime(theirs[id])).ThenBy(id => id))
        {
            if (mine.ContainsKey(id))
            {
                shared.Add(id);
            }
            else if (availableFacts.TryGetValue(LedgerMergeService.Facts(LedgerRevisions.Latest(theirs[id])), out var queue) && queue.Count > 0)
            {
                claimed.Add(queue.Dequeue());
                duplicates++;
            }
            else
            {
                added.Add(id);
            }
        }

        var union = new Dictionary<Guid, List<LedgerEntry>>();
        var written = new List<LedgerEntry>();
        var conflicts = new List<Guid>();
        var extended = 0;

        foreach (var id in added)
        {
            var revisions = new List<LedgerEntry>();
            AddMissing(revisions, theirs[id]);
            union[id] = revisions;
            written.AddRange(revisions);
        }

        foreach (var id in shared)
        {
            var have = mine[id];
            var all = have.ToList();
            var fresh = new List<LedgerEntry>();
            AddMissing(all, theirs[id], fresh);
            if (fresh.Count == 0)
            {
                duplicates++;
                union[id] = all;
                continue;
            }

            extended++;
            written.AddRange(fresh);

            // Rule 2: a revision number both computers hold with different content is an edit made on both, unless a revision that
            // keeps the newer edit already stands above it (this file, or an earlier sync, settled it).
            var settled = fresh.All(f => !have.Any(h => h.Revision == f.Revision)
                || all.Any(x => x.Revision > f.Revision && x.Reason?.StartsWith(KeptNewerReason, StringComparison.Ordinal) == true));
            if (!settled)
            {
                conflicts.Add(id);
                var mineLatest = LedgerRevisions.Latest(have);
                var theirsLatest = LedgerRevisions.Latest(theirs[id]);
                var winner = (Outranks(have, theirs[id]), Outranks(theirs[id], have)) switch
                {
                    (true, _) => mineLatest,
                    (_, true) => theirsLatest,
                    _ => theirsLatest.RecordedAt > mineLatest.RecordedAt ? theirsLatest : mineLatest,
                };

                // OI-226: the visit the user's choice outranks still dealt with the retainer's gil, so the next one must not book it again.
                if (winner.Retainer is null && RetainerOverlap.IsUsersChoice(ReferenceEquals(winner, mineLatest) ? have : theirs[id]))
                {
                    winner = winner with { Retainer = (ReferenceEquals(winner, mineLatest) ? theirsLatest : mineLatest).Retainer };
                }

                if (NextRevision(all) is { } next)
                {
                    var keep = winner with { Revision = next, Character = target, Reason = KeptNewerReason + suffix, RecordedAt = now };
                    all.Add(keep);
                    written.Add(keep);
                }
            }

            union[id] = all;
        }

        var mineOnly = mine.Keys.Where(id => !theirs.ContainsKey(id)).ToList();
        foreach (var id in mineOnly)
        {
            union[id] = mine[id];
        }

        // Rule 4: untracked changes, each on its own side, in time order, an entry of the other side explaining at most one of them.
        // A transfer only guessed from an untracked change is still unexplained gil, so it explains nothing (2026-12-28).
        var foreignToMine = added.Where(id => RetainerOverlap.GuessedFrom(union[id]) is null).Select(id => LedgerRevisions.Latest(union[id])).ToList();
        var foreignToTheirs = mineOnly.Where(id => !claimed.Contains(id) && RetainerOverlap.GuessedFrom(mine[id]) is null).Select(id => LedgerRevisions.Latest(mine[id])).ToList();
        var mySnapshots = _snapshots.Read(target);
        var addedSet = added.ToHashSet();
        var deleted = new List<AdjustmentChange>();
        var shrunk = new List<AdjustmentChange>();
        var left = 0;
        var consumed = new HashSet<Guid>();

        // 2026-12-28: a transfer that was only guessed from an untracked change is judged as that change; what becomes of it is for the
        // retainer rule below, which knows whether the retainer's gil needs it.
        var guesses = new Dictionary<Guid, (LedgerEntry Was, AdjustmentVerdict Verdict)>();
        var candidates = union.Values
            .Select(history => RetainerOverlap.GuessedFrom(history) ?? LedgerRevisions.Latest(history))
            .Where(e => AdjustmentOverlap.IsCandidate(e) && !RetainerOverlap.IsUsers(union[e.Id]))
            .OrderBy(LedgerKinds.BalanceTime)
            .ThenBy(e => e.Id)
            .ToList();
        foreach (var current in candidates)
        {
            var fileSide = addedSet.Contains(current.Id);
            var verdict = AdjustmentOverlap.Evaluate(
                current,
                fileSide ? fromFile.Snapshots : mySnapshots,
                (fileSide ? foreignToTheirs : foreignToMine).Where(e => !consumed.Contains(e.Id)));
            if (LedgerRevisions.Latest(union[current.Id]).Kind == LedgerKind.Transfer)
            {
                guesses[current.Id] = (current, verdict);
                if (verdict.Outcome == AdjustmentOutcome.Deleted)
                {
                    consumed.UnionWith(verdict.ForeignIds);
                }

                continue;
            }

            var change = new AdjustmentChange(current.Id, current.At, verdict.GilBefore, verdict.GilAfter);
            var next = NextRevision(union[current.Id]);
            if (verdict.Outcome == AdjustmentOutcome.Left || next is not { } number)
            {
                left++;
                continue;
            }

            consumed.UnionWith(verdict.ForeignIds);
            var revision = verdict.Outcome == AdjustmentOutcome.Deleted
                ? current with { Revision = number, Deleted = true, Reason = ExplainedReason + suffix, RecordedAt = now }
                : current with
                {
                    Revision = number,
                    GilDelta = verdict.GilAfter,
                    Reason = ReducedReasonPrefix + verdict.GilBefore.ToString(Inv) + " to " + verdict.GilAfter.ToString(Inv) + suffix,
                    RecordedAt = now,
                };
            union[current.Id].Add(revision);
            written.Add(revision);
            (verdict.Outcome == AdjustmentOutcome.Deleted ? deleted : shrunk).Add(change);
        }

        // Rule 5: the retainers' gil. What is then left of their untracked changes that exist on one computer only is counted.
        var onlyHere = mineOnly.Where(id => !claimed.Contains(id)).ToHashSet();
        var (corrected, retainerChanges) = RetainerOverlap.Run(union, addedSet, onlyHere, guesses);
        foreach (var entry in corrected)
        {
            if (NextRevision(union[entry.Id]) is { } number)
            {
                var revision = entry with { Revision = number, Reason = AdjustmentOverlap.IsBySync(entry) ? entry.Reason + suffix : entry.Reason, RecordedAt = now };
                union[entry.Id].Add(revision);
                written.Add(revision);
            }
        }

        var retainerLeft = union.Keys.Count(id =>
            (addedSet.Contains(id) || onlyHere.Contains(id))
            && AdjustmentOverlap.IsRetainerAdjustment(LedgerRevisions.Latest(union[id])));

        var snapshotsToAdd = SnapshotUnion.Missing(mySnapshots, fromFile.Snapshots).Select(s => s with { Character = target }).ToList();

        var touched = written.Select(r => r.Id).ToHashSet();
        var months = LedgerCodec.EntryMonths(load.Revisions.Where(r => touched.Contains(r.Id)).Concat(written))
            .Where(m => touched.Contains(m.Key)).Select(m => m.Value).Distinct().OrderBy(m => m, StringComparer.Ordinal).ToList();

        return new CharacterSyncPlan(
            target, null, added.Count, duplicates, extended, conflicts, deleted, shrunk, left, retainerLeft, snapshotsToAdd.Count,
            months, written, snapshotsToAdd)
        {
            RetainerChanges = retainerChanges,
        };
    }

    // Adds the revisions that are not there yet: the same number with the same content counts as there. Those added are also put in
    // <paramref name="fresh"/> when given.
    private static void AddMissing(List<LedgerEntry> into, IEnumerable<LedgerEntry> incoming, List<LedgerEntry>? fresh = null)
    {
        foreach (var revision in incoming.OrderBy(r => r.Revision))
        {
            if (!into.Any(h => h.Revision == revision.Revision && RevisionContent.Same(h, revision)))
            {
                into.Add(revision);
                fresh?.Add(revision);
            }
        }
    }
}
