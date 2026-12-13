using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ui.Windows;

/// <summary>
/// Wraps a price query for the length of one table rebuild so that asking the same question twice reads the stored file
/// once. Make a new one per rebuild and throw it away: it never expires anything.
/// </summary>
public sealed class MemoizingPriceQuery : IPriceQuery
{
    private readonly IPriceQuery _inner;
    private readonly Dictionary<(MarketScope Scope, uint ItemId), LatestPrice?> _latest = new();
    private readonly Dictionary<(MarketScope Scope, uint ItemId, int Days), IReadOnlyList<DayValue>> _days = new();
    private readonly Dictionary<(MarketScope Scope, uint ItemId), IReadOnlyList<SaleFlag>> _flags = new();

    /// <summary>Creates the wrapper.</summary>
    /// <param name="inner">The query to read through.</param>
    public MemoizingPriceQuery(IPriceQuery inner) => _inner = inner;

    /// <inheritdoc />
    public LatestPrice? GetLatest(MarketScope scope, uint itemId)
    {
        if (!_latest.TryGetValue((scope, itemId), out var value))
        {
            value = _inner.GetLatest(scope, itemId);
            _latest[(scope, itemId)] = value;
        }

        return value;
    }

    /// <inheritdoc />
    public IReadOnlyList<DayValue> GetDays(MarketScope scope, uint itemId, int days)
    {
        if (!_days.TryGetValue((scope, itemId, days), out var value))
        {
            value = _inner.GetDays(scope, itemId, days);
            _days[(scope, itemId, days)] = value;
        }

        return value;
    }

    /// <inheritdoc />
    public IReadOnlyList<SaleFlag> GetFlags(MarketScope scope, uint itemId)
    {
        if (!_flags.TryGetValue((scope, itemId), out var value))
        {
            value = _inner.GetFlags(scope, itemId);
            _flags[(scope, itemId)] = value;
        }

        return value;
    }

    /// <inheritdoc />
    public IReadOnlyList<WatchEntry> GetWatchList() => _inner.GetWatchList();
}
