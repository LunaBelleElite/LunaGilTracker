using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Backfill;

/// <summary>Plain inputs for <see cref="BackfillPlanner.Plan"/>.</summary>
public sealed record BackfillPlanInput
{
    /// <summary>Every watched entry in watch-list order, fresh ones included (they are counted, not fetched).</summary>
    public required IReadOnlyList<BackfillItem> Items { get; init; }

    /// <summary>Aggregated requests the existing cache plan needs.</summary>
    public int AggregatedRequests { get; init; }

    /// <summary>The Universalis data-center names of the travel reach, already resolved and sorted.</summary>
    public required IReadOnlyList<string> ReachDataCenters { get; init; }

    /// <summary>The home world's Universalis data-center name, for the aggregated-velocity fallback.</summary>
    public string HomeDataCenter { get; init; } = string.Empty;

    /// <summary>The backfill settings.</summary>
    public required BackfillSettings Settings { get; init; }

    /// <summary>True when the data-center list is in the 6-hour cache.</summary>
    public bool DataCenterListCached { get; init; }

    /// <summary>The moment of the check.</summary>
    public DateTimeOffset Now { get; init; }

    /// <summary>When each pair was last fetched successfully; a missing pair means a full window.</summary>
    public IReadOnlyDictionary<HistoryPairKey, DateTimeOffset>? LastFetchedAt { get; init; }

    /// <summary>Expected sales per day from the store, per pair.</summary>
    public IReadOnlyDictionary<HistoryPairKey, double>? StoreSalesPerDay { get; init; }

    /// <summary>The aggregated response's daily sale velocity per item, used for the home data center only.</summary>
    public IReadOnlyDictionary<uint, double>? HomeAggregatedVelocity { get; init; }
}

/// <summary>Builds the backfill request plan (design v0.3 D2). Pure: no clock, no network, no state.</summary>
public static class BackfillPlanner
{
    private const int ListingChunkSize = 100;
    private const int MinCap = 500;
    private const int DefaultCapAt90Days = 5000;
    private const int SecondsPerDay = 86400;

    /// <summary>
    /// Seconds added to every <c>entriesWithin</c> actually sent, because Universalis counts the window back from when the
    /// request ARRIVES, which can be later than when it was sent (429 and 5xx back-off, a slow connection). Sales the margin
    /// lets in from before the window's start are dropped again by the summarizer, whose window start does not move.
    /// </summary>
    public const int ArrivalMarginSeconds = 300;

    /// <summary>
    /// The <c>entriesWithin</c> to send for a planned request at <paramref name="sendAt"/> (design v0.3 D2, review R10): the
    /// window keeps the start the plan gave it (UTC midnight of the oldest day, or of the last fetch day for an incremental
    /// window), so the planned value grows by the whole seconds since <paramref name="plannedAt"/> (rounded up, never
    /// negative), plus <see cref="ArrivalMarginSeconds"/>. <see cref="HistoryRequest.EntriesWithin"/> stays the plan's estimate.
    /// </summary>
    /// <param name="request">The planned request.</param>
    /// <param name="plannedAt">The moment the plan was made (its <see cref="BackfillPlanInput.Now"/>).</param>
    /// <param name="sendAt">The moment the request goes out.</param>
    /// <returns>The value in seconds.</returns>
    public static long EntriesWithinAt(HistoryRequest request, DateTimeOffset plannedAt, DateTimeOffset sendAt)
    {
        var late = sendAt > plannedAt ? (long)Math.Ceiling((sendAt - plannedAt).TotalSeconds) : 0;
        return request.EntriesWithin + late + ArrivalMarginSeconds;
    }

    /// <summary>
    /// Plans the data-center list, listings and past-sales requests. Plan: items are grouped by id; an item is fetched when any of its entries is not fresh;
    /// since 1.11.0.0 EVERY fetched item gets a listings chunk list for every reach data center, whatever its cross-world flag says (the reach is
    /// always searched), and past sales keep the per-entry rule below;
    /// items flagged cross-world (no caller sets the flag since 1.11.0.0) get one history request per reach data center, own-scope
    /// items one history request in their own scope (a world or data center; a region-scoped entry that is not
    /// tracked across worlds gets none); the same (scope, item) is never requested twice.
    /// </summary>
    /// <param name="input">The plain inputs.</param>
    /// <returns>The plan.</returns>
    public static BackfillPlan Plan(BackfillPlanInput input)
    {
        var settings = input.Settings;
        var reach = input.ReachDataCenters
            .Select(n => (n ?? string.Empty).Trim())
            .Where(n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var fetched = new List<(uint ItemId, List<BackfillItem> Stale)>();
        var freshCount = 0;
        foreach (var group in input.Items.GroupBy(i => i.ItemId))
        {
            var stale = group.Where(i => !i.IsFresh).ToList();
            if (stale.Count == 0)
            {
                freshCount++;
            }
            else
            {
                fetched.Add((group.Key, stale));
            }
        }

        var crossItems = fetched.Where(f => f.Stale.Any(e => e.CrossWorld)).Select(f => f.ItemId).ToList();
        // 1.11.0.0: listings (and so the data-center list) are needed for every fetched item, not only the cross-world ones.
        var listItems = fetched.Select(f => f.ItemId).ToList();
        var listNeeded = listItems.Count > 0;
        var crossActive = crossItems.Count > 0 && reach.Count > 0;
        var listActive = listItems.Count > 0 && reach.Count > 0;

        var listings = new List<ListingChunk>();
        if (listActive)
        {
            foreach (var dc in reach)
            {
                for (var i = 0; i < listItems.Count; i += ListingChunkSize)
                {
                    listings.Add(new ListingChunk(dc, listItems.Skip(i).Take(ListingChunkSize).ToArray()));
                }
            }
        }

        var history = new List<HistoryRequest>();
        if (settings.FetchPastSales)
        {
            var crossSet = new HashSet<uint>(crossItems);
            foreach (var (itemId, stale) in fetched)
            {
                var seen = new HashSet<MarketScope>();
                var targets = new List<(MarketScope Scope, bool CrossWorld)>();
                if (crossActive && crossSet.Contains(itemId))
                {
                    foreach (var dc in reach)
                    {
                        var scope = new MarketScope(ScopeKind.DataCenter, dc);
                        if (seen.Add(scope) && !FetchedRecently(input, new HistoryPairKey(scope, itemId)))
                        {
                            targets.Add((scope, true));
                        }
                    }
                }

                // History is always asked per data center or world, never per region (D1, D2; review R3): a region entry
                // that is not tracked across worlds gets no own-scope request.
                foreach (var entry in stale.Where(e => !e.CrossWorld && e.Scope.Kind != ScopeKind.Region))
                {
                    if (seen.Add(entry.Scope))
                    {
                        targets.Add((entry.Scope, false));
                    }
                }

                foreach (var target in targets)
                {
                    history.Add(BuildRequest(input, itemId, target.Scope, target.CrossWorld));
                }
            }
        }

        var plan = new BackfillPlan
        {
            ItemsToCheck = fetched.Count,
            FreshItems = freshCount,
            AggregatedRequests = input.AggregatedRequests,
            DataCenterListRequests = listNeeded && !input.DataCenterListCached ? 1 : 0,
            ListingChunks = listings,
            HistoryRequests = history,
            CrossWorldSkippedNoReach = listItems.Count > 0 && reach.Count == 0,
        };

        return plan;
    }

    /// <summary>
    /// Plans the past-sales requests of the background runner (1.11.0.0): for each item in the order given, one request per reach data
    /// center in reach order, each a window of at most <see cref="BackfillSettings.MaxPastSalesDays"/> days (the whole window when
    /// the pair has no record, else incremental from the record). Pairs fetched less than <see cref="BackfillSettings.HistoryRepeatAfter"/>
    /// ago are left out unless <paramref name="force"/> is set. Uses the input's reach, settings, moment, last-fetched lookup and cap
    /// inputs only; its items and aggregated count are ignored, and <see cref="BackfillSettings.FetchPastSales"/> is not consulted
    /// (whether to run at all is the caller's decision).
    /// </summary>
    /// <param name="input">The plain inputs.</param>
    /// <param name="itemIds">The items, in watch-list order, each once.</param>
    /// <param name="force">True to ask for every pair whatever its age (a fetch the user asked for).</param>
    /// <returns>The requests, item by item.</returns>
    public static IReadOnlyList<HistoryRequest> PlanPastSales(BackfillPlanInput input, IReadOnlyList<uint> itemIds, bool force)
    {
        var reach = input.ReachDataCenters
            .Select(n => (n ?? string.Empty).Trim())
            .Where(n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var requests = new List<HistoryRequest>();
        foreach (var itemId in itemIds.Distinct())
        {
            foreach (var dc in reach)
            {
                var scope = new MarketScope(ScopeKind.DataCenter, dc);
                if (force || !FetchedRecently(input, new HistoryPairKey(scope, itemId)))
                {
                    requests.Add(BuildRequest(input, itemId, scope, true));
                }
            }
        }

        return requests;
    }

    /// <summary>
    /// True when the pair was fetched less than <see cref="BackfillSettings.HistoryRepeatAfter"/> before the plan's moment, or is stamped
    /// at most <see cref="BackfillSettings.FutureStampTolerance"/> ahead of it. A stamp further ahead (a clock that ran fast) is not recent.
    /// </summary>
    private static bool FetchedRecently(BackfillPlanInput input, HistoryPairKey key) =>
        input.LastFetchedAt is not null
        && input.LastFetchedAt.TryGetValue(key, out var last)
        && input.Now - last < BackfillSettings.HistoryRepeatAfter
        && last - input.Now <= BackfillSettings.FutureStampTolerance;

    /// <param name="input">The plain inputs.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="scope">The data center or world asked.</param>
    /// <param name="crossWorld">True for a reach data-center request: only those are capped at <see cref="BackfillSettings.MaxPastSalesDays"/> (the own-scope window is unchanged).</param>
    private static HistoryRequest BuildRequest(BackfillPlanInput input, uint itemId, MarketScope scope, bool crossWorld)
    {
        var settings = input.Settings;
        var now = input.Now.ToUniversalTime();
        var todayStart = new DateTimeOffset(now.Date, TimeSpan.Zero);
        var elapsed = (int)Math.Ceiling((now - todayStart).TotalSeconds);
        var days = crossWorld ? Math.Min(settings.HistoryDays, BackfillSettings.MaxPastSalesDays) : settings.HistoryDays;
        var fullSeconds = days * SecondsPerDay + elapsed;

        var key = new HistoryPairKey(scope, itemId);
        var within = fullSeconds;
        var windowDays = days;
        var incremental = false;
        if (input.LastFetchedAt is not null && input.LastFetchedAt.TryGetValue(key, out var last))
        {
            var lastStart = new DateTimeOffset(last.ToUniversalTime().Date, TimeSpan.Zero);
            if (lastStart <= todayStart)
            {
                var span = (int)Math.Ceiling((now - lastStart).TotalSeconds);
                if (span < fullSeconds)
                {
                    within = span;
                    windowDays = (int)(todayStart - lastStart).TotalDays + 1;
                    incremental = true;
                }
            }
        }

        return new HistoryRequest(itemId, scope, within, Cap(input, key, windowDays), incremental);
    }

    private static int Cap(BackfillPlanInput input, HistoryPairKey key, int windowDays)
    {
        var max = input.Settings.MaxEntriesToReturn;
        double? rate = null;
        if (input.StoreSalesPerDay is not null
            && input.StoreSalesPerDay.TryGetValue(key, out var stored)
            && IsUsable(stored))
        {
            rate = stored;
        }
        else if (input.HomeAggregatedVelocity is not null
            && key.Scope.Kind == ScopeKind.DataCenter
            && string.Equals(key.Scope.Name.Trim(), input.HomeDataCenter.Trim(), StringComparison.OrdinalIgnoreCase)
            && input.HomeAggregatedVelocity.TryGetValue(key.ItemId, out var velocity)
            && IsUsable(velocity))
        {
            rate = velocity;
        }

        var raw = rate is { } r
            ? Math.Ceiling(r * windowDays * 1.5) + 100
            : Math.Ceiling(DefaultCapAt90Days * windowDays / 90.0);
        return (int)Math.Min(Math.Max(raw, MinCap), max);
    }

    private static bool IsUsable(double rate) => !double.IsNaN(rate) && !double.IsInfinity(rate) && rate >= 0;
}
