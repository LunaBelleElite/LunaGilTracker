using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Rules;

namespace LunaGilTracker.Core.CheckIn;

/// <summary>
/// Answers read-only price questions from the history store, the sale rules and the day series. It reads the
/// store on every call (the files are the source of truth) and never touches the network.
/// </summary>
public sealed class PriceQuery : IPriceQuery
{
    private readonly IHistoryStore _store;
    private readonly Func<IReadOnlyList<WatchEntry>> _watchList;
    private readonly Func<RuleSettings> _settings;
    private readonly IClock _clock;

    /// <summary>Creates the query.</summary>
    /// <param name="store">The history store.</param>
    /// <param name="watchList">Supplies the current watch list.</param>
    /// <param name="settings">Supplies the current settings.</param>
    /// <param name="clock">The clock.</param>
    public PriceQuery(
        IHistoryStore store,
        Func<IReadOnlyList<WatchEntry>> watchList,
        Func<RuleSettings> settings,
        IClock clock)
    {
        _store = store;
        _watchList = watchList;
        _settings = settings;
        _clock = clock;
    }

    /// <inheritdoc />
    public LatestPrice? GetLatest(MarketScope scope, uint itemId)
    {
        var newest = _store.ReadItem(scope, itemId)
            .OfType<SnapLine>()
            .Select(l => l.Snapshot)
            // Review R12 (2026-12-11): a listings snapshot is a cross-world table figure, never the latest price of the scope.
            .Where(s => s.Key.Scope == scope && s.Key.ItemId == itemId && s.MinListing is not null && s.Source != SnapshotSource.UniversalisListings)
            .OrderByDescending(s => s.CapturedAt)
            .FirstOrDefault();
        return newest is null
            ? null
            : new LatestPrice(newest.Key, newest.MinListing!.Value, newest.Source, newest.CapturedAt, newest.DataTime);
    }

    /// <summary>
    /// The UTC days from <c>today - (days - 1)</c> to today, both qualities, oldest day first and NQ before HQ within a day.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="days">How many UTC days back, today included.</param>
    /// <returns>The day values.</returns>
    public IReadOnlyList<DayValue> GetDays(MarketScope scope, uint itemId, int days)
    {
        // Review2 R2 (2026-12-11): a listings snapshot (or a rollup made only of them) is a cross-world table figure, never a price day.
        var lines = _store.ReadItem(scope, itemId)
            .Where(l => l is not SnapLine { Snapshot.Source: SnapshotSource.UniversalisListings }
                && !(l is DayLine { Rollup: { Kind: RollupKind.Snapshots, Sources.Count: > 0 } r } && r.Sources.All(s => s == SnapshotSource.UniversalisListings)))
            .ToArray();
        var first = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime).AddDays(-(days - 1));
        return new[] { Quality.Nq, Quality.Hq }
            .SelectMany(q => DaySeries.FromLines(lines, q))
            .Where(d => d.Day >= first)
            .OrderBy(d => d.Day)
            .ThenBy(d => d.Quality)
            .ToArray();
    }

    /// <summary>
    /// The flags for the watch entry at this scope and item, or, when the item is not watched there, for a stand-in
    /// entry (either quality, no target, no overrides) so the below-typical rule can still speak.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The flags.</returns>
    public IReadOnlyList<SaleFlag> GetFlags(MarketScope scope, uint itemId)
    {
        var entry = _watchList().FirstOrDefault(e => e.ItemId == itemId && e.Scope == scope)
            ?? new WatchEntry(itemId, WatchQuality.Either, scope, null, null, _clock.UtcNow, null);
        var lines = _store.ReadItem(scope, itemId);
        return SaleRules.Evaluate(
            entry,
            lines.OfType<SnapLine>().Select(l => l.Snapshot).ToArray(),
            lines.OfType<DayLine>().Select(l => l.Rollup).ToArray(),
            _settings(),
            _clock.UtcNow);
    }

    /// <inheritdoc />
    public IReadOnlyList<WatchEntry> GetWatchList() => _watchList();
}
