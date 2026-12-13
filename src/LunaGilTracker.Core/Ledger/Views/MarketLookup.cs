using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>
/// Read-only lookup of past market day figures for a ledger entry's item and quality. Nothing it reads is copied
/// anywhere: the price history stays the single source. One instance serves one view build; it asks the price
/// history once per scope and item (again only if a day older than any asked so far is wanted).
/// </summary>
public sealed class MarketLookup
{
    private readonly IPriceQuery _query;
    private readonly IClock _clock;
    private readonly Dictionary<(MarketScope Scope, uint Item), (int Days, IReadOnlyList<DayValue> Values)> _cache = new();

    /// <summary>Creates a lookup for one view build.</summary>
    /// <param name="query">The price history, read only.</param>
    /// <param name="clock">The clock; today (UTC) comes from it.</param>
    public MarketLookup(IPriceQuery query, IClock clock)
    {
        _query = query;
        _clock = clock;
    }

    /// <summary>The market figures for an item and quality on a UTC day.</summary>
    /// <param name="scope">The market scope.</param>
    /// <param name="itemId">The base item id.</param>
    /// <param name="quality">NQ or HQ.</param>
    /// <param name="utcDay">The UTC day.</param>
    /// <returns>The day's figures, or null when there is no market data that day. Never a neighbouring day's figures.</returns>
    public DayValue? DayFor(MarketScope scope, uint itemId, Quality quality, DateOnly utcDay)
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var days = today.DayNumber - utcDay.DayNumber + 1;
        if (days < 1)
        {
            return null;
        }

        var key = (scope, itemId);
        if (!_cache.TryGetValue(key, out var cached) || cached.Days < days)
        {
            cached = (days, _query.GetDays(scope, itemId, days));
            _cache[key] = cached;
        }

        return cached.Values.FirstOrDefault(v => v.Day == utcDay && v.Quality == quality);
    }
}
