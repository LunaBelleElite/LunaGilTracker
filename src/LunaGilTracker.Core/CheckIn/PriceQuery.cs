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
    public LatestPrice? GetLatest(MarketScope scope, uint itemId) => Newest(scope, itemId, null);

    /// <inheritdoc />
    public LatestPrice? GetLatest(MarketScope scope, uint itemId, WatchQuality quality)
    {
        if (quality != WatchQuality.Either)
        {
            return Newest(scope, itemId, quality == WatchQuality.Hq ? Quality.Hq : Quality.Nq);
        }

        // NQ/HQ (user decision, 2026-12-12): the cheaper of the two newest prices. A price past the stale limit does not
        // compete with one that is within it. A quality that has sold out has no price here at all (see Newest).
        var both = new[] { Newest(scope, itemId, Quality.Nq), Newest(scope, itemId, Quality.Hq) }.OfType<LatestPrice>().ToArray();
        var now = _clock.UtcNow;
        var staleAfter = _settings().StaleAfter;
        return both
            .OrderBy(p => now - (p.DataTime ?? p.CapturedAt) > staleAfter)
            .ThenBy(p => p.MinListing)
            .ThenByDescending(p => p.CapturedAt)
            .FirstOrDefault();
    }

    private LatestPrice? Newest(MarketScope scope, uint itemId, Quality? quality)
    {
        var newest = _store.ReadItem(scope, itemId)
            .OfType<SnapLine>()
            .Select(l => l.Snapshot)
            .Where(s => s.Key.Scope == scope && s.Key.ItemId == itemId)
            .Where(s => quality is null || s.Key.Quality == quality)
            // What stands for each quality (see SaleRules.Standing), and only then whether it has a price: none means sold
            // out, so an older price of that quality is gone. With no quality asked, the newest of those that still have one.
            // Review R12 (2026-12-11): Standing never takes a listings snapshot, a cross-world table figure.
            .GroupBy(s => s.Key.Quality)
            .Select(g => SaleRules.Standing(g))
            .OfType<PriceSnapshot>()
            .Where(s => s.MinListing is not null)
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
    /// The flags for the item at this scope, one per watched quality, NQ first. Each quality is judged by the entry for
    /// exactly that quality, or else by the NQ/HQ entry. When the item is not watched at that scope, both qualities are
    /// judged by a stand-in entry (no target, no overrides) so the below-typical rule can still speak.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The flags.</returns>
    public IReadOnlyList<SaleFlag> GetFlags(MarketScope scope, uint itemId)
    {
        var watched = _watchList().Where(e => e.ItemId == itemId && e.Scope == scope).ToArray();
        if (watched.Length == 0)
        {
            return Evaluate(StandIn(scope, itemId, WatchQuality.Either));
        }

        var either = watched.FirstOrDefault(e => e.Quality == WatchQuality.Either);
        return new[] { WatchQuality.Nq, WatchQuality.Hq }
            .Select(q => watched.FirstOrDefault(e => e.Quality == q) ?? (either is null ? null : either with { Quality = q }))
            .OfType<WatchEntry>()
            .SelectMany(Evaluate)
            .ToArray();
    }

    /// <inheritdoc />
    public IReadOnlyList<SaleFlag> GetFlags(MarketScope scope, uint itemId, WatchQuality quality) =>
        Evaluate(_watchList().FirstOrDefault(e => e.ItemId == itemId && e.Scope == scope && e.Quality == quality)
            ?? StandIn(scope, itemId, quality));

    /// <inheritdoc />
    public IReadOnlyList<WatchEntry> GetWatchList() => _watchList();

    private WatchEntry StandIn(MarketScope scope, uint itemId, WatchQuality quality) =>
        new(itemId, quality, scope, null, null, _clock.UtcNow, null);

    private IReadOnlyList<SaleFlag> Evaluate(WatchEntry entry)
    {
        var lines = _store.ReadItem(entry.Scope, entry.ItemId);
        return SaleRules.Evaluate(
            entry,
            lines.OfType<SnapLine>().Select(l => l.Snapshot).ToArray(),
            lines.OfType<DayLine>().Select(l => l.Rollup).ToArray(),
            _settings(),
            _clock.UtcNow);
    }
}
