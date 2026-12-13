using LunaGilTracker.Core.History;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Numerics;

namespace LunaGilTracker.Core.Backfill;

/// <summary>What to summarize and when; every time is passed in, nothing reads a clock.</summary>
/// <param name="Now">The current time (UTC); also the fetched-at stamp and the capture stamp of fetched sales.</param>
/// <param name="WindowStart">Entries older than this are dropped.</param>
/// <param name="OwnWorld">The home world name, or null; its recent sales are kept one by one.</param>
/// <param name="FullResolutionDays">Days of own-world sales kept at full resolution.</param>
/// <param name="OnlyWorlds">The only worlds to keep, or null to keep every world in the response.</param>
public sealed record SummarizerOptions(
    DateTimeOffset Now,
    DateTimeOffset WindowStart,
    string? OwnWorld = null,
    int FullResolutionDays = 30,
    IReadOnlyCollection<string>? OnlyWorlds = null);

/// <summary>What one world gets from a response.</summary>
/// <param name="WorldName">The world.</param>
/// <param name="Days">Its daily summaries, oldest first.</param>
/// <param name="Sales">Its full-resolution sales (own world only), oldest first.</param>
public sealed record WorldSummary(string WorldName, IReadOnlyList<DayRollup> Days, IReadOnlyList<SaleRecord> Sales);

/// <summary>What one response turned into.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Worlds">One entry per world that has anything to write.</param>
/// <param name="CoveredFrom">The first UTC day the response fully covers.</param>
/// <param name="DroppedOldestDay">The oldest day dropped because the response was truncated, or null.</param>
/// <param name="OutliersExcluded">Outlier sales dropped across the response.</param>
public sealed record DaySummary(
    uint ItemId,
    IReadOnlyList<WorldSummary> Worlds,
    DateOnly CoveredFrom,
    DateOnly? DroppedOldestDay,
    int OutliersExcluded)
{
    /// <summary>True when the response was cut short inside the window, so its oldest day was dropped.</summary>
    public bool CutShort { get; init; }
}

/// <summary>
/// Turns one history response into per-(world, quality, UTC day) summaries and, for the own world, full-resolution sales
/// (design v0.3 D4). Pure: every time is passed in. A buyer is never read because <see cref="HistorySale"/> has no field for one.
/// </summary>
/// <remarks>
/// <para>Steps, in order: entries outside the window (before its start, or after now) are dropped; a truncated response
/// that holds nothing older than the window start drops its oldest UTC day (across every world, because the cap cut the whole response by time); mannequin sales are
/// dropped; the outlier rule runs; only the wanted worlds are kept; the own world's recent sales become
/// <see cref="SaleRecord"/>s and everything else becomes daily summaries.</para>
/// <para>Outlier rule: for each (quality, UTC day) over the whole response, the median of that group is <c>m</c> when it has at
/// least <see cref="ResponseGroupMin"/> entries; otherwise the (world, quality, day) group's own median is <c>m</c> when it has at
/// least <see cref="WorldGroupMin"/>; otherwise nothing is filtered. A price below <c>m / 10</c> (integer division) or above
/// <c>m * 10</c> is an outlier; the floor and the ceiling themselves are kept. This is the same arithmetic as
/// <see cref="Rules.SaleDaySeries"/>, so the edges agree.</para>
/// <para>An own-world sale is kept at full resolution when its UTC day is not before the UTC day of now minus <see cref="SummarizerOptions.FullResolutionDays"/> days (the day holding the edge is whole, never split; see <see cref="History.HistoryCompactor.IsFullResolutionSaleDay"/>)
/// and the compactor treats it the same way, so a fetched sale is not rolled up on the next write.</para>
/// </remarks>
public static class DaySummarizer
{
    /// <summary>The fewest entries in a (quality, day) group over the whole response for its median to judge outliers.</summary>
    public const int ResponseGroupMin = 5;

    /// <summary>The fewest entries in a (world, quality, day) group for its own median to judge outliers.</summary>
    public const int WorldGroupMin = 3;

    /// <summary>An entry is an outlier below the median divided by this, or above the median times it.</summary>
    public const int OutlierFactor = 10;

    /// <summary>Summarizes a response.</summary>
    /// <param name="fetch">The response.</param>
    /// <param name="options">The window, the own world and the worlds to keep.</param>
    /// <returns>One entry per world that has anything to write, ordered by name.</returns>
    public static DaySummary Summarize(HistoryFetch fetch, SummarizerOptions options)
    {
        var today = DayOf(options.Now);
        var inWindow = fetch.Sales.Where(s => s.SoldAt >= options.WindowStart && s.SoldAt <= options.Now).ToList();

        var coveredFrom = DayOf(options.WindowStart);
        DateOnly? dropped = null;
        // OI-37: the client judges "cut short" against the start it sent, which is earlier than the planned one. A reply holding a
        // sale older than the planned start has every sale of the window (sales arrive newest first).
        var cutShort = fetch.Truncated && !fetch.Sales.Any(s => s.SoldAt < options.WindowStart);
        if (cutShort && inWindow.Count > 0)
        {
            var oldest = inWindow.Min(s => DayOf(s.SoldAt));
            dropped = oldest;
            coveredFrom = oldest.AddDays(1);
            inWindow = inWindow.Where(s => DayOf(s.SoldAt) != oldest).ToList();
        }

        var pool = inWindow.Where(s => !s.OnMannequin).ToList();
        var responseGroups = pool.GroupBy(s => (s.Quality, Day: DayOf(s.SoldAt))).ToDictionary(g => g.Key, g => g.ToList());

        var kept = new List<HistorySale>();
        var outlierCounts = new Dictionary<(string World, Quality Quality, DateOnly Day), int>();
        var outliers = 0;
        foreach (var g in pool.GroupBy(s => (World: WorldKey(s.WorldName).ToUpperInvariant(), s.Quality, Day: DayOf(s.SoldAt))))
        {
            var response = responseGroups[(g.Key.Quality, g.Key.Day)];
            var group = g.ToList();
            long? m = response.Count >= ResponseGroupMin
                ? Median.Of(response.Select(s => s.UnitPrice))
                : group.Count >= WorldGroupMin ? Median.Of(group.Select(s => s.UnitPrice)) : null;
            foreach (var s in group)
            {
                if (m is { } median && IsOutlier(s.UnitPrice, median))
                {
                    outliers++;
                    outlierCounts[g.Key] = outlierCounts.GetValueOrDefault(g.Key) + 1;
                }
                else
                {
                    kept.Add(s);
                }
            }
        }

        var only = options.OnlyWorlds?.Select(WorldKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var own = options.OwnWorld is null ? null : WorldKey(options.OwnWorld);
        var worlds = new List<WorldSummary>();
        foreach (var w in kept.Where(s => only is null || only.Contains(WorldKey(s.WorldName)))
                     .GroupBy(s => WorldKey(s.WorldName), StringComparer.OrdinalIgnoreCase)
                     .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var name = w.First().WorldName;
            var isOwn = own is not null && string.Equals(w.Key, own, StringComparison.OrdinalIgnoreCase);
            // Review R8 (2026-12-11): recent is decided per UTC day, by the compactor's own rule, so the day that holds the edge
            // of the window is whole (before: by exact age, which split that day between lines and a summary and undercounted it).
            bool IsRecent(HistorySale s) => HistoryCompactor.IsFullResolutionSaleDay(DayOf(s.SoldAt), options.Now, options.FullResolutionDays);
            var recent = isOwn ? w.Where(IsRecent).ToList() : new List<HistorySale>();
            var older = isOwn ? w.Where(s => !IsRecent(s)).ToList() : w.ToList();

            var sales = recent
                .OrderBy(s => s.SoldAt)
                .Select(s => new SaleRecord(fetch.ItemId, s.Quality, new MarketScope(ScopeKind.World, name), s.SoldAt, s.UnitPrice, s.Quantity, options.Now)
                {
                    Source = SaleSource.Universalis,
                })
                .ToList();
            var days = older
                .GroupBy(s => (s.Quality, Day: DayOf(s.SoldAt)))
                .OrderBy(g => g.Key.Day).ThenBy(g => g.Key.Quality)
                .Select(g => Summary(g.Key.Quality, g.Key.Day, g.ToList(), today, options.Now,
                    outlierCounts.GetValueOrDefault((w.Key.ToUpperInvariant(), g.Key.Quality, g.Key.Day))))
                .ToList();
            if (days.Count > 0 || sales.Count > 0)
            {
                worlds.Add(new WorldSummary(name, days, sales));
            }
        }

        return new DaySummary(fetch.ItemId, worlds, coveredFrom, dropped, outliers) { CutShort = cutShort };
    }

    /// <summary>
    /// Turns own-world sales that the file's effective now has already aged out into daily summaries, the same lines
    /// <see cref="Summarize"/> would have made had it been given that now (review R7: the writer and the compactor must agree on
    /// what is recent). Outliers were already removed from the sales, so none is counted here.
    /// </summary>
    internal static IReadOnlyList<DayRollup> SummarizeAged(IEnumerable<SaleRecord> sales, DateTimeOffset now) =>
        sales
            .GroupBy(s => (s.Quality, Day: DayOf(s.SoldAt)))
            .OrderBy(g => g.Key.Day).ThenBy(g => g.Key.Quality)
            .Select(g => Summary(
                g.Key.Quality, g.Key.Day,
                g.Select(s => new HistorySale(s.Quality, s.UnitPrice, s.Quantity, false, s.SoldAt, 0, s.Scope.Name)).ToList(),
                DayOf(now), now, 0))
            .ToList();

    private static DayRollup Summary(Quality quality, DateOnly day, List<HistorySale> group, DateOnly today, DateTimeOffset now, int outliers)
    {
        var prices = group.Select(s => s.UnitPrice).ToList();
        var last = group.OrderBy(s => s.SoldAt).Last();
        return new DayRollup(
            // Units come from the outside and an int sum throws on overflow (review R6): add as long and clamp.
            RollupKind.MarketSales, quality, day, group.Count, HistoryCompactor.SaturatingInt(group.Sum(s => (long)s.Quantity)),
            prices.Min(), Median.Of(prices), prices.Max(), null, Array.Empty<SnapshotSource>())
        {
            FetchedAt = now,
            IsPartialDay = day == today,
            OutliersExcluded = outliers,
            LastSalePrice = last.UnitPrice,
            LastSaleAt = last.SoldAt,
        };
    }

    // Integer arithmetic exactly as SaleDaySeries: below m / 10 (truncated) or above m * 10 is an outlier.
    private static bool IsOutlier(long price, long median)
    {
        var m = (Int128)median;
        return price < m / OutlierFactor || price > m * OutlierFactor;
    }

    private static string WorldKey(string name) => name.Trim();

    private static DateOnly DayOf(DateTimeOffset t) => DateOnly.FromDateTime(t.UtcDateTime);
}
