using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Cache;

/// <summary>
/// In-memory index of the newest Universalis <c>CapturedAt</c> per (scope, item), either quality.
/// Built from history lines at load and updated on every write; the files stay the source of truth.
/// Safe to use from several threads (sweep M5, 2026-12-12): the check writes from the thread pool while the window plans.
/// </summary>
public sealed class NewestStampIndex
{
    private readonly object _gate = new();
    private readonly Dictionary<(MarketScope Scope, uint ItemId), DateTimeOffset> _newest = new();

    /// <summary>
    /// The newest stamps, keyed by (scope, item id): a copy taken now, so later writes never change it under a reader.
    /// </summary>
    public IReadOnlyDictionary<(MarketScope Scope, uint ItemId), DateTimeOffset> Newest
    {
        get
        {
            lock (_gate)
            {
                return new Dictionary<(MarketScope Scope, uint ItemId), DateTimeOffset>(_newest);
            }
        }
    }

    /// <summary>The newest stamp of one scope and item.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The stamp, or null.</returns>
    public DateTimeOffset? Find(MarketScope scope, uint itemId)
    {
        lock (_gate)
        {
            return _newest.TryGetValue((scope, itemId), out var at) ? at : null;
        }
    }

    /// <summary>Considers one history line; only Universalis snapshots count.</summary>
    /// <param name="line">The line just read or written.</param>
    public void Add(HistoryLine line)
    {
        if (line is not SnapLine { Snapshot: { Source: SnapshotSource.UniversalisAggregated } snap })
        {
            return;
        }

        var key = (snap.Key.Scope, snap.Key.ItemId);
        lock (_gate)
        {
            if (!_newest.TryGetValue(key, out var current) || snap.CapturedAt > current)
            {
                _newest[key] = snap.CapturedAt;
            }
        }
    }

    /// <summary>Considers every line in turn.</summary>
    /// <param name="lines">The lines just read or written.</param>
    public void AddRange(IEnumerable<HistoryLine> lines)
    {
        foreach (var line in lines)
        {
            Add(line);
        }
    }
}
