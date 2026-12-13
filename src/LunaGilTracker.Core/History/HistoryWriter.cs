using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.History;

/// <summary>What a write attempt did.</summary>
public enum HistoryWriteOutcome
{
    /// <summary>The item was written.</summary>
    Written,

    /// <summary>Not written: the read skipped lines, so the original must be copied to a bad file first.</summary>
    NeedsBadCopy,

    /// <summary>Not written: the header was unreadable, so the file must be set aside.</summary>
    SetAside,

    /// <summary>Not written: the file is a newer format and stays untouched.</summary>
    ReadOnlyNewerFormat,
}

/// <summary>Adds lines to one item's history through the store.</summary>
public sealed class HistoryWriter
{
    private readonly IHistoryStore _store;
    private readonly IClock _clock;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(MarketScope Scope, uint ItemId), object> _locks = new();

    /// <summary>Creates a writer.</summary>
    /// <param name="store">The store.</param>
    /// <param name="clock">The clock.</param>
    public HistoryWriter(IHistoryStore store, IClock clock)
    {
        _store = store;
        _clock = clock;
    }

    /// <summary>
    /// The "now" the compaction of a write would age lines by, given the lines it will see: the later of this writer's clock and
    /// the newest stamp among them (see <see cref="HistoryCompactor.EffectiveNow"/>).
    /// </summary>
    /// <param name="lines">The lines the write will compact.</param>
    /// <returns>The effective now.</returns>
    public DateTimeOffset EffectiveNow(IEnumerable<HistoryLine> lines) => HistoryCompactor.EffectiveNow(lines, _clock.UtcNow);

    /// <summary>
    /// Adds lines to an item: reads its lines through the store, appends, compacts, and writes the whole item once.
    /// Safe to call from several threads: writes for one item are serialised, so two overlapping adds both keep their lines.
    /// Nothing is written unless the outcome is <see cref="HistoryWriteOutcome.Written"/>. The report is what the file-backed
    /// store learned when it decoded the file; a store with nothing to report passes none.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="additions">The lines to add.</param>
    /// <param name="settings">The retention settings.</param>
    /// <param name="readReport">What the file read found, if the store reports it.</param>
    /// <param name="badCopyMade">True once the caller has copied the original aside.</param>
    /// <param name="removals">Stored lines to take out before adding (the first equal line for each); used to replace an earlier in-game snapshot.</param>
    /// <param name="fromStored">
    /// Further lines to add, worked out from the stored lines (after removals) under the same lock as the write, or null for
    /// none. Used for OI-160's empty looks, which are written only where a stored figure of that quality exists.
    /// </param>
    /// <returns>The outcome.</returns>
    public HistoryWriteOutcome Add(
        MarketScope scope,
        uint itemId,
        IReadOnlyList<HistoryLine> additions,
        RuleSettings settings,
        HistoryReadReport? readReport = null,
        bool badCopyMade = false,
        IReadOnlyCollection<HistoryLine>? removals = null,
        Func<IReadOnlyList<HistoryLine>, IEnumerable<HistoryLine>>? fromStored = null)
    {
        switch (readReport)
        {
            case { Status: HistoryReadStatus.NewerFormat }:
                return HistoryWriteOutcome.ReadOnlyNewerFormat;
            case { Status: HistoryReadStatus.HeaderUnreadable }:
                return HistoryWriteOutcome.SetAside;
            case { SkippedLines: > 0 } when !badCopyMade:
                return HistoryWriteOutcome.NeedsBadCopy;
        }

        // One lock per item: the check-in (thread pool) and the capture ingest (framework tick) share this writer, and the
        // read-modify-write below would otherwise lose a line when they overlap. The lock covers only the store read and write.
        lock (_locks.GetOrAdd((scope, itemId), static _ => new object()))
        {
            var stored = _store.ReadItem(scope, itemId).ToList();
            if (removals is not null)
            {
                foreach (var gone in removals)
                {
                    var at = stored.IndexOf(gone);
                    if (at >= 0)
                    {
                        stored.RemoveAt(at);
                    }
                }
            }

            var combined = stored.Concat(additions).Concat(fromStored?.Invoke(stored) ?? Array.Empty<HistoryLine>()).ToList();
            _store.WriteItem(scope, itemId, HistoryCompactor.Compact(combined, _clock.UtcNow, settings));
            return HistoryWriteOutcome.Written;
        }
    }

    /// <summary>
    /// The file-safety flow in one call: reads the item through the store so the guard has a report, takes
    /// <see cref="IHistoryFileGuard.LastReadReport"/>, and calls <see cref="Add"/>. On <see cref="HistoryWriteOutcome.NeedsBadCopy"/>
    /// it has the guard make the bad copy and adds again with the copy flagged made; on <see cref="HistoryWriteOutcome.SetAside"/> it
    /// has the guard set the file aside and adds again with no report. A newer-format file is returned as
    /// <see cref="HistoryWriteOutcome.ReadOnlyNewerFormat"/> and nothing is written or copied.
    /// </summary>
    /// <param name="guard">The file guard of the store.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="additions">The lines to add.</param>
    /// <param name="settings">The retention settings.</param>
    /// <param name="removals">Stored lines to take out before adding.</param>
    /// <param name="fromStored">Further lines worked out from the stored lines, as for <see cref="Add"/>; null for none.</param>
    /// <returns>The final outcome.</returns>
    public HistoryWriteOutcome AddGuarded(
        IHistoryFileGuard guard,
        MarketScope scope,
        uint itemId,
        IReadOnlyList<HistoryLine> additions,
        RuleSettings settings,
        IReadOnlyCollection<HistoryLine>? removals = null,
        Func<IReadOnlyList<HistoryLine>, IEnumerable<HistoryLine>>? fromStored = null)
    {
        _ = _store.ReadItem(scope, itemId);
        var report = guard.LastReadReport(scope, itemId);
        var outcome = Add(scope, itemId, additions, settings, report, false, removals, fromStored);
        switch (outcome)
        {
            case HistoryWriteOutcome.NeedsBadCopy:
                guard.MakeBadCopy(scope, itemId);
                return Add(scope, itemId, additions, settings, report, true, removals, fromStored);
            case HistoryWriteOutcome.SetAside:
                guard.SetAside(scope, itemId);
                return Add(scope, itemId, additions, settings, null, false, removals, fromStored);
            default:
                return outcome;
        }
    }
}
