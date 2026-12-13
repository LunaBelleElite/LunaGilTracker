using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Capture;
using LunaGilTracker.Core.History;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.CheckIn;

/// <summary>
/// The capture sink: game-event handlers call <see cref="Enqueue(CapturedOfferings)"/> (lock-protected queue, no I/O), and
/// the framework tick calls <see cref="Drain"/>, which maps each event through <see cref="CaptureMapper"/> and writes through
/// <see cref="HistoryWriter"/> with the file-safety flow. Neither method throws: a failure is counted and kept in
/// <see cref="LastProblems"/>. One item's failure never stops the rest. Call <see cref="Drain"/> from one thread only.
/// </summary>
public sealed class CaptureIngest : ICaptureSink
{
    private readonly object _gate = new();
    private readonly List<object> _queue = new();
    private readonly IHistoryStore _store;
    private readonly HistoryWriter _writer;
    private readonly IHistoryFileGuard? _guard;
    private readonly Func<RuleSettings> _settings;
    private readonly Func<IReadOnlySet<uint>?> _watched;
    private IReadOnlyList<WriteProblem> _lastProblems = Array.Empty<WriteProblem>();

    /// <summary>Creates the ingest.</summary>
    /// <param name="store">The history store (read to find the previous in-game snapshot and stored sales).</param>
    /// <param name="writer">The history writer.</param>
    /// <param name="guard">The file guard, or null for a store with no file-safety side.</param>
    /// <param name="settings">Supplies the current settings.</param>
    /// <param name="watchedItemIds">Supplies the watched item ids (used when the settings say to record watched items only), or null.</param>
    public CaptureIngest(
        IHistoryStore store,
        HistoryWriter writer,
        IHistoryFileGuard? guard,
        Func<RuleSettings> settings,
        Func<IReadOnlySet<uint>?> watchedItemIds)
    {
        _store = store;
        _writer = writer;
        _guard = guard;
        _settings = settings;
        _watched = watchedItemIds;
    }

    /// <summary>What went wrong in the most recent <see cref="Drain"/>; empty when nothing did.</summary>
    public IReadOnlyList<WriteProblem> LastProblems => _lastProblems;

    /// <inheritdoc />
    public void Enqueue(CapturedOfferings offerings) => Push(offerings);

    /// <inheritdoc />
    public void Enqueue(CapturedHistory history) => Push(history);

    /// <summary>Writes everything queued so far. Never throws.</summary>
    /// <param name="now">The current time (UTC), stamped on the lines written.</param>
    /// <returns>The number of items that could not be written.</returns>
    public int Drain(DateTimeOffset now)
    {
        var problems = new List<WriteProblem>();
        try
        {
            object[] batch;
            lock (_gate)
            {
                batch = _queue.ToArray();
                _queue.Clear();
            }

            var settings = _settings();
            var watched = _watched();
            foreach (var evt in batch)
            {
                try
                {
                    switch (evt)
                    {
                        case CapturedOfferings o:
                            WriteOfferings(o, now, settings, watched, problems);
                            break;
                        case CapturedHistory h:
                            WriteHistory(h, now, settings, watched, problems);
                            break;
                    }
                }
                catch (Exception ex)
                {
                    problems.Add(new WriteProblem(default, 0, null, ex.Message));
                }
            }
        }
        catch (Exception ex)
        {
            problems.Add(new WriteProblem(default, 0, null, ex.Message));
        }

        _lastProblems = problems;
        return problems.Count;
    }

    private void Push(object? evt)
    {
        try
        {
            if (evt is null)
            {
                return;
            }

            lock (_gate)
            {
                _queue.Add(evt);
            }
        }
        catch
        {
            // An event handler must never throw into the game; a lost capture is acceptable.
        }
    }

    private void WriteOfferings(
        CapturedOfferings offerings, DateTimeOffset now, RuleSettings settings, IReadOnlySet<uint>? watched, List<WriteProblem> problems)
    {
        if (string.IsNullOrWhiteSpace(offerings.WorldName))
        {
            return;
        }

        var scope = new MarketScope(ScopeKind.World, offerings.WorldName);
        var previous = new Dictionary<PriceKey, PriceSnapshot>();
        var failed = new HashSet<uint>();
        foreach (var itemId in offerings.Listings.Select(l => l.ItemId).Distinct())
        {
            try
            {
                foreach (var snap in _store.ReadItem(scope, itemId).OfType<SnapLine>()
                             .Select(l => l.Snapshot)
                             .Where(s => s.Source == SnapshotSource.InGameOfferings && s.Key.Scope == scope))
                {
                    if (!previous.TryGetValue(snap.Key, out var best) || snap.CapturedAt > best.CapturedAt)
                    {
                        previous[snap.Key] = snap;
                    }
                }
            }
            catch (Exception ex)
            {
                failed.Add(itemId);
                problems.Add(new WriteProblem(scope, itemId, null, ex.Message));
            }
        }

        var writes = CaptureMapper.MapOfferings(offerings, now, previous, settings, watched);
        foreach (var byItem in writes.Where(w => !failed.Contains(w.Snapshot.Key.ItemId)).GroupBy(w => w.Snapshot.Key.ItemId))
        {
            var additions = byItem.Select(w => (HistoryLine)new SnapLine(w.Snapshot)).ToList();
            var removals = byItem.Where(w => w.Replaces is not null).Select(w => (HistoryLine)new SnapLine(w.Replaces!)).ToList();
            Write(scope, byItem.Key, additions, settings, removals, problems);
        }
    }

    private void WriteHistory(
        CapturedHistory history, DateTimeOffset now, RuleSettings settings, IReadOnlySet<uint>? watched, List<WriteProblem> problems)
    {
        if (string.IsNullOrWhiteSpace(history.WorldName))
        {
            return;
        }

        var scope = new MarketScope(ScopeKind.World, history.WorldName);
        var existing = new List<SaleRecord>();
        var rolled = new HashSet<(uint, Quality, DateOnly)>();
        var failed = new HashSet<uint>();
        foreach (var itemId in history.Sales.Select(s => s.ItemId).Distinct())
        {
            try
            {
                var lines = _store.ReadItem(scope, itemId);
                existing.AddRange(lines.OfType<SaleLine>().Select(l => l.Sale));
                rolled.UnionWith(lines.OfType<DayLine>()
                    .Where(d => d.Rollup.Kind == RollupKind.Sales)
                    .Select(d => (itemId, d.Rollup.Quality, d.Rollup.Day)));
            }
            catch (Exception ex)
            {
                failed.Add(itemId);
                problems.Add(new WriteProblem(scope, itemId, null, ex.Message));
            }
        }

        // A rolled-up day keeps no single sales to match against, so what the board shows for it again would be added to the
        // rollup a second time. Such a day is left as it is (the past-sales writer's rule, review2 R4).
        var sales = CaptureMapper.MapHistory(history, now, existing, settings, watched)
            .Where(s => !rolled.Contains((s.ItemId, s.Quality, DateOnly.FromDateTime(s.SoldAt.UtcDateTime))));
        foreach (var byItem in sales.Where(s => !failed.Contains(s.ItemId)).GroupBy(s => s.ItemId))
        {
            var additions = byItem.Select(s => (HistoryLine)new SaleLine(s)).ToList();
            Write(scope, byItem.Key, additions, settings, null, problems);
        }
    }

    private void Write(
        MarketScope scope, uint itemId, List<HistoryLine> additions, RuleSettings settings,
        IReadOnlyCollection<HistoryLine>? removals, List<WriteProblem> problems)
    {
        try
        {
            var outcome = _guard is null
                ? _writer.Add(scope, itemId, additions, settings, null, false, removals)
                : _writer.AddGuarded(_guard, scope, itemId, additions, settings, removals);
            if (outcome != HistoryWriteOutcome.Written)
            {
                problems.Add(new WriteProblem(scope, itemId, outcome, null));
            }
        }
        catch (Exception ex)
        {
            problems.Add(new WriteProblem(scope, itemId, null, ex.Message));
        }
    }
}
