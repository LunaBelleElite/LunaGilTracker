using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Storage;
using LunaGilTracker.Core.Ledger.Views;

namespace LunaGilTracker.Core.Ledger.Editing;

/// <summary>What a merge would do, worked out without writing anything.</summary>
/// <param name="Source">The old ledger, which is only read.</param>
/// <param name="Target">The ledger that gains the entries.</param>
/// <param name="Refusal">Why the merge cannot run; null when it can.</param>
/// <param name="CopyRevisions">Every source revision of every entry that would be copied, as stored in the source.</param>
/// <param name="EntriesToCopy">How many entries would be copied.</param>
/// <param name="Duplicates">Entries skipped because the target already has them.</param>
/// <param name="ConflictIds">Entries skipped because the target holds a different version of the same id.</param>
/// <param name="Months">The target months that would gain lines (<c>yyyy-MM</c>), ascending.</param>
/// <param name="GilMade">Sum of positive gil on the live entries to copy.</param>
/// <param name="GilSpent">Sum of negative gil on the live entries to copy (zero or below).</param>
/// <param name="WithoutGil">Live entries to copy that have no gil value.</param>
public sealed record MergePlan(
    CharacterKey Source,
    CharacterKey Target,
    string? Refusal,
    IReadOnlyList<LedgerEntry> CopyRevisions,
    int EntriesToCopy,
    int Duplicates,
    IReadOnlyList<Guid> ConflictIds,
    IReadOnlyList<string> Months,
    long GilMade,
    long GilSpent,
    int WithoutGil)
{
    /// <summary>True when the merge may run.</summary>
    public bool CanMerge => Refusal is null;
}

/// <summary>The outcome of a merge.</summary>
/// <param name="Succeeded">True when the merge ran, including a merge that found nothing to copy.</param>
/// <param name="Message">A player-readable reason when it did not run; null on success.</param>
/// <param name="Copied">Entries copied.</param>
/// <param name="Duplicates">Entries skipped as duplicates.</param>
/// <param name="Conflicts">Entries skipped as conflicts.</param>
/// <param name="Months">The target months written.</param>
public sealed record MergeResult(bool Succeeded, string? Message, int Copied, int Duplicates, int Conflicts, IReadOnlyList<string> Months);

/// <summary>Merges one character's ledger into another's, for a renamed or world-transferred character.</summary>
public sealed class LedgerMergeService
{
    private readonly ILedgerStore _store;
    private readonly IClock _clock;

    /// <summary>Creates the service.</summary>
    /// <param name="store">The ledger store.</param>
    /// <param name="clock">Supplies the time of the merge.</param>
    public LedgerMergeService(ILedgerStore store, IClock clock)
    {
        _store = store;
        _clock = clock;
    }

    /// <summary>Works out what merging would do. Writes nothing.</summary>
    /// <param name="source">The old ledger.</param>
    /// <param name="target">The ledger to merge into.</param>
    /// <returns>The preview.</returns>
    public MergePlan Plan(CharacterKey source, CharacterKey target)
    {
        if (source == target)
        {
            return Refused(source, target, "The source and target must be different ledgers.");
        }

        var src = _store.Load(source);
        var tgt = _store.Load(target);
        if (src.State != LedgerLoadState.Ok || tgt.State != LedgerLoadState.Ok)
        {
            return Refused(source, target, ManualEditService.ReadOnlyMessage);
        }

        var targetById = tgt.Revisions.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.ToList());
        var targetFacts = targetById.Values.Select(g => Facts(Current(g))).ToHashSet();

        var toCopy = new List<LedgerEntry>();
        var copyCurrent = new List<LedgerEntry>();
        var conflicts = new List<Guid>();
        var duplicates = 0;
        foreach (var group in src.Revisions.GroupBy(r => r.Id).OrderBy(g => g.Min(r => r.At)).ThenBy(g => g.Key))
        {
            var revisions = group.OrderBy(r => r.Revision).ToList();
            if (targetById.TryGetValue(group.Key, out var inTarget))
            {
                var have = inTarget.Select(r => r.Revision).ToHashSet();
                if (revisions.All(r => have.Contains(r.Revision)))
                {
                    duplicates++;
                }
                else
                {
                    conflicts.Add(group.Key);
                }
            }
            else if (targetFacts.Contains(Facts(Current(revisions))))
            {
                duplicates++;
            }
            else
            {
                toCopy.AddRange(revisions);
                copyCurrent.Add(Current(revisions));
            }
        }

        var live = copyCurrent.Where(e => !e.Deleted).ToList();
        var months = LedgerCodec.EntryMonths(toCopy).Values.Distinct().OrderBy(m => m, StringComparer.Ordinal).ToList();
        return new MergePlan(
            source, target, null, toCopy, copyCurrent.Count, duplicates, conflicts, months,
            Saturating.Sum(live.Where(e => LedgerKinds.CountsAsMadeOrSpent(e.Kind) && e.GilDelta > 0).Select(e => e.GilDelta!.Value)),
            Saturating.Sum(live.Where(e => LedgerKinds.CountsAsMadeOrSpent(e.Kind) && e.GilDelta < 0).Select(e => e.GilDelta!.Value)),
            live.Count(e => e.GilDelta is null));
    }

    /// <summary>Runs the merge. Looks both ledgers up again, so a stale plan cannot copy twice.</summary>
    /// <param name="plan">The plan the user saw; only its source and target are used.</param>
    /// <param name="reason">Why; must not be blank.</param>
    /// <returns>What happened.</returns>
    public MergeResult Merge(MergePlan plan, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Failed("A reason is required.");
        }

        var fresh = Plan(plan.Source, plan.Target);
        if (!fresh.CanMerge)
        {
            return Failed(fresh.Refusal!);
        }

        if (fresh.EntriesToCopy == 0)
        {
            return new MergeResult(true, null, 0, fresh.Duplicates, fresh.ConflictIds.Count, Array.Empty<string>());
        }

        var now = _clock.UtcNow;
        var tag = "premerge-" + now.UtcDateTime.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        if (!_store.BackupMonths(fresh.Target, fresh.Months, tag))
        {
            return Failed("The safety copy of the target ledger could not be made, so nothing was merged.");
        }

        var text = $"Merged from {fresh.Source.ToDisplayString()}: {reason.Trim()}";
        var written = new List<LedgerEntry>();
        foreach (var group in fresh.CopyRevisions.GroupBy(r => r.Id))
        {
            var revisions = group.OrderBy(r => r.Revision).Select(r => r with { Character = fresh.Target }).ToList();
            written.AddRange(revisions);
            var last = revisions[^1];
            written.Add(last with
            {
                Revision = last.Revision + 1,
                Notes = last.Notes.Contains(LedgerNote.MergedFrom) ? last.Notes : last.Notes.Append(LedgerNote.MergedFrom).ToList(),
                Reason = text,
                RecordedAt = now,
            });
        }

        return _store.Append(fresh.Target, written)
            ? new MergeResult(true, null, fresh.EntriesToCopy, fresh.Duplicates, fresh.ConflictIds.Count, fresh.Months)
            : Failed("The merge could not be fully written. Run it again to finish; nothing is duplicated.");
    }

    private static LedgerEntry Current(IEnumerable<LedgerEntry> revisions) => LedgerRevisions.Latest(revisions);

    internal static (long At, LedgerKind Kind, uint? ItemId, LunaGilTracker.Core.Models.Quality? Quality, int Quantity, long? Gil) Facts(LedgerEntry e) =>
        (e.At.UtcTicks / TimeSpan.TicksPerSecond, e.Kind, e.ItemId, e.Quality, e.Quantity, e.GilDelta);

    private static MergePlan Refused(CharacterKey source, CharacterKey target, string why) =>
        new(source, target, why, Array.Empty<LedgerEntry>(), 0, 0, Array.Empty<Guid>(), Array.Empty<string>(), 0, 0, 0);

    private static MergeResult Failed(string message) => new(false, message, 0, 0, 0, Array.Empty<string>());
}
