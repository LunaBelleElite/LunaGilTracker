using System.Globalization;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.History;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Rules;

namespace LunaGilTracker.Core.CrossWorld;

/// <summary>Why a table row has the figures it has.</summary>
public enum WorldRowStatus
{
    /// <summary>Something is stored for the world.</summary>
    HasData,

    /// <summary>Nothing is stored for the world yet.</summary>
    NoData,

    /// <summary>Universalis does not list the world.</summary>
    NotListed,
}

/// <summary>One world's row in the cross-world table. Missing figures are null, never zero.</summary>
/// <param name="World">The world.</param>
/// <param name="IsHome">True for the home world.</param>
/// <param name="Status">Has data, no data, or not listed.</param>
/// <param name="LowestListing">The newest stored lowest listing; null with no snapshot or none listed.</param>
/// <param name="NoListings">True when the newest snapshot saw no listings.</param>
/// <param name="ListingCapturedAt">When that listing was captured (UTC).</param>
/// <param name="ListingAge">Age of that listing at the given time.</param>
/// <param name="LastSalePrice">Unit price of the newest stored sale.</param>
/// <param name="LastSaleAt">When it happened (UTC).</param>
/// <param name="LastSaleLocal">When it happened, in the given zone.</param>
/// <param name="Median">The median of the daily medians over the period.</param>
/// <param name="SalesPerDay">Sales per full day over the period.</param>
/// <param name="CoverageDays">Full days from the first stored day to today.</param>
/// <param name="CoverageSinceLocal">The first stored day as a local date.</param>
/// <param name="CoverageText">"30 days" (the default window; "90 days" before 1.11.0.0) or "since 2026-10-02"; empty with no sales.</param>
/// <param name="DataAt">When the newest stored fact for this world was captured or fetched.</param>
/// <param name="DataAge">Age of that fact.</param>
/// <param name="StatusText">A sentence for rows without data; empty otherwise.</param>
public sealed record CrossWorldRow(
    WorldRecord World,
    bool IsHome,
    WorldRowStatus Status,
    long? LowestListing,
    bool NoListings,
    DateTimeOffset? ListingCapturedAt,
    TimeSpan? ListingAge,
    long? LastSalePrice,
    DateTimeOffset? LastSaleAt,
    DateTimeOffset? LastSaleLocal,
    long? Median,
    double? SalesPerDay,
    int CoverageDays,
    DateOnly? CoverageSinceLocal,
    string CoverageText,
    DateTimeOffset? DataAt,
    TimeSpan? DataAge,
    string StatusText);

/// <summary>The "All worlds" row.</summary>
/// <param name="LowestListing">The lowest listing anywhere.</param>
/// <param name="LowestListingWorld">The world it is on.</param>
/// <param name="NewestSalePrice">The newest sale's unit price anywhere.</param>
/// <param name="NewestSaleAt">When it happened (UTC).</param>
/// <param name="NewestSaleLocal">When it happened, in the given zone.</param>
/// <param name="NewestSaleWorld">The world it happened on.</param>
/// <param name="CombinedMedian">The approximate combined median.</param>
/// <param name="MedianLabel">The approximate label.</param>
/// <param name="CombinedSalesPerDay">The sum of the worlds' sales per day.</param>
public sealed record CrossWorldAllRow(
    long? LowestListing,
    string? LowestListingWorld,
    long? NewestSalePrice,
    DateTimeOffset? NewestSaleAt,
    DateTimeOffset? NewestSaleLocal,
    string? NewestSaleWorld,
    long? CombinedMedian,
    string MedianLabel,
    double? CombinedSalesPerDay);

/// <summary>The cross-world table for one item and quality.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Quality">NQ or HQ.</param>
/// <param name="Period">The period the median and sales per day cover.</param>
/// <param name="Rows">The home row first, then the others cheapest listing first, rows without a listing last.</param>
/// <param name="All">The All worlds row.</param>
public sealed record CrossWorldTable(
    uint ItemId,
    Quality Quality,
    TrendPeriod Period,
    IReadOnlyList<CrossWorldRow> Rows,
    CrossWorldAllRow All);

/// <summary>Reads the history store to answer cross-world questions. Never writes, never requests.</summary>
public sealed class CrossWorldQuery : ISalesHistoryQuery
{
    private readonly IHistoryStore _store;
    private readonly Func<string, uint, DateOnly?>? _coveredSince;

    /// <summary>Creates the query over a store.</summary>
    /// <param name="store">The history store.</param>
    /// <param name="coveredSince">The first day downloaded past sales cover for a world and item, or null when not kept.</param>
    public CrossWorldQuery(IHistoryStore store, Func<string, uint, DateOnly?>? coveredSince = null)
    {
        _store = store;
        _coveredSince = coveredSince;
    }

    /// <inheritdoc />
    public DateOnly? DownloadedSince(MarketScope scope, uint itemId) =>
        scope.Kind == ScopeKind.World ? _coveredSince?.Invoke(scope.Name, itemId) : null;

    /// <inheritdoc />
    public IReadOnlyList<SaleDayValue> GetSaleDays(MarketScope scope, uint itemId, Quality quality) =>
        SaleDaySeries.Build(_store.ReadItem(scope, itemId), quality);

    /// <inheritdoc />
    public bool HasDownloadedSales(MarketScope scope, uint itemId) =>
        _store.ReadItem(scope, itemId).Any(l =>
            l is DayLine { Rollup.Kind: RollupKind.MarketSales } or SaleLine { Sale.Source: SaleSource.Universalis });

    /// <inheritdoc />
    public HistoryReadStatus LastReadStatus(MarketScope scope, uint itemId) =>
        (_store as IHistoryFileGuard)?.LastReadReport(scope, itemId)?.Status ?? HistoryReadStatus.Ok;

    /// <summary>Builds the table: one row per world in the reach.</summary>
    /// <param name="reach">The worlds in the travel reach.</param>
    /// <param name="homeWorldId">The home world id, or null.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="quality">NQ or HQ.</param>
    /// <param name="period">The period for median and sales per day.</param>
    /// <param name="now">The current time.</param>
    /// <param name="zone">The zone for local times.</param>
    /// <param name="unlistedWorldIds">Worlds Universalis does not list.</param>
    /// <param name="expectedDays">
    /// Coverage that reads as "N days" rather than "since". Since 2026-12-15 (1.11.0.0) it defaults to <see cref="Backfill.BackfillSettings.MaxPastSalesDays"/> (30), the most a
    /// reach data-center request fetches; it was 90.
    /// </param>
    /// <returns>The table.</returns>
    public CrossWorldTable GetTable(
        IReadOnlyList<WorldRecord> reach, uint? homeWorldId, uint itemId, Quality quality, TrendPeriod period,
        DateTimeOffset now, TimeZoneInfo zone, IReadOnlySet<uint>? unlistedWorldIds = null, int expectedDays = Backfill.BackfillSettings.MaxPastSalesDays)
    {
        var built = DistinctWorlds(reach)
            .Select(w => BuildRow(w, w.Id == homeWorldId, itemId, quality, period, now, zone, unlistedWorldIds?.Contains(w.Id) == true, expectedDays))
            .ToList();
        var rows = built.Select(b => b.Row)
            .OrderByDescending(r => r.IsHome)
            .ThenBy(r => r.LowestListing is null)
            .ThenBy(r => r.LowestListing)
            .ThenBy(r => r.World.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var withData = built.Where(b => b.Row.Status == WorldRowStatus.HasData).ToArray();
        var combined = TrendBuilder.BuildCombined(withData.Select(b => b.Days).ToArray(), period, now, zone, withData.Select(b => b.Covered).ToArray());
        var cheapest = rows.Where(r => r.LowestListing is not null).OrderBy(r => r.LowestListing).FirstOrDefault();
        var newest = rows.Where(r => r.LastSaleAt is not null).OrderByDescending(r => r.LastSaleAt).FirstOrDefault();
        var all = new CrossWorldAllRow(
            cheapest?.LowestListing,
            cheapest?.World.Name,
            newest?.LastSalePrice,
            newest?.LastSaleAt,
            newest?.LastSaleLocal,
            newest?.World.Name,
            combined.PeriodMedian,
            TrendBuilder.CombinedMedianLabel,
            combined.SalesPerDay);
        return new CrossWorldTable(itemId, quality, period, rows, all);
    }

    private (CrossWorldRow Row, IReadOnlyList<SaleDayValue> Days, DateOnly? Covered) BuildRow(
        WorldRecord world, bool isHome, uint itemId, Quality quality, TrendPeriod period, DateTimeOffset now, TimeZoneInfo zone,
        bool unlisted, int expectedDays)
    {
        CrossWorldRow Blank(WorldRowStatus status, string text) => new(
            world, isHome, status, null, false, null, null, null, null, null, null, null, 0, null, string.Empty, null, null, text);

        if (unlisted)
        {
            return (Blank(WorldRowStatus.NotListed, "The market data service does not list this world."), Array.Empty<SaleDayValue>(), null);
        }

        var lines = _store.ReadItem(new MarketScope(ScopeKind.World, world.Name), itemId);
        var days = SaleDaySeries.Build(lines, quality);
        var snaps = lines.OfType<SnapLine>().Select(l => l.Snapshot).Where(s => s.Key.Quality == quality).ToArray();
        var listing = snaps
            .Where(s => s.Source == SnapshotSource.UniversalisListings || (isHome && s.Source == SnapshotSource.UniversalisAggregated))
            .OrderByDescending(s => s.CapturedAt)
            .FirstOrDefault();
        if (days.Count == 0 && listing is null)
        {
            return (Blank(WorldRowStatus.NoData, "No data stored for this world yet."), days, null);
        }

        var lastSale = days
            .Where(d => d.LastSalePrice is not null)
            .OrderByDescending(d => d.LastSaleAt ?? new DateTimeOffset(d.Day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero))
            .FirstOrDefault();
        var covered = _coveredSince?.Invoke(world.Name, itemId);
        var trend = TrendBuilder.Build(days, period, now, zone, covered);
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var coverageDays = trend.FirstStoredDay is { } f ? Math.Max(0, today.DayNumber - f.DayNumber) : 0;
        DateOnly? sinceLocal = trend.FirstStoredDay is { } f2 ? TrendBuilder.LocalDateOf(f2, zone) : null;
        var coverageText = sinceLocal is null
            ? string.Empty
            : coverageDays >= expectedDays
                ? string.Create(CultureInfo.InvariantCulture, $"{expectedDays} days")
                : $"since {sinceLocal.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

        var stamps = snaps.Select(s => (DateTimeOffset?)s.CapturedAt)
            .Concat(lines.OfType<SaleLine>().Where(l => l.Sale.Quality == quality).Select(l => (DateTimeOffset?)l.Sale.CapturedAt))
            .Concat(lines.OfType<DayLine>().Where(l => l.Rollup.Quality == quality && l.Rollup.Kind == RollupKind.MarketSales).Select(l => l.Rollup.FetchedAt))
            .Where(t => t is not null)
            .ToArray();
        DateTimeOffset? dataAt = stamps.Length == 0 ? null : stamps.Max();

        var row = new CrossWorldRow(
            world,
            isHome,
            WorldRowStatus.HasData,
            listing?.MinListing,
            listing is not null && listing.MinListing is null,
            listing?.CapturedAt,
            listing is null ? null : now - listing.CapturedAt,
            lastSale?.LastSalePrice,
            lastSale?.LastSaleAt,
            lastSale?.LastSaleAt is { } at ? TimeZoneInfo.ConvertTime(at, zone) : null,
            trend.PeriodMedian,
            trend.SalesPerDay,
            coverageDays,
            sinceLocal,
            coverageText,
            dataAt,
            dataAt is null ? null : now - dataAt,
            string.Empty);
        return (row, days, covered);
    }

    /// <summary>Builds one world's trend.</summary>
    /// <param name="world">The world.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="quality">NQ or HQ.</param>
    /// <param name="period">The period.</param>
    /// <param name="now">The current time.</param>
    /// <param name="zone">The zone.</param>
    /// <returns>The trend.</returns>
    public TrendResult GetWorldTrend(WorldRecord world, uint itemId, Quality quality, TrendPeriod period, DateTimeOffset now, TimeZoneInfo zone) =>
        TrendBuilder.Build(GetSaleDays(new MarketScope(ScopeKind.World, world.Name), itemId, quality), period, now, zone, _coveredSince?.Invoke(world.Name, itemId));

    /// <summary>Builds the combined trend of the reach.</summary>
    /// <param name="reach">The worlds.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="quality">NQ or HQ.</param>
    /// <param name="period">The period.</param>
    /// <param name="now">The current time.</param>
    /// <param name="zone">The zone.</param>
    /// <returns>The trend.</returns>
    public TrendResult GetCombinedTrend(IReadOnlyList<WorldRecord> reach, uint itemId, Quality quality, TrendPeriod period, DateTimeOffset now, TimeZoneInfo zone) =>
        TrendBuilder.BuildCombined(
            DistinctWorlds(reach).Select(w => GetSaleDays(new MarketScope(ScopeKind.World, w.Name), itemId, quality)).ToArray(),
            period,
            now,
            zone,
            DistinctWorlds(reach).Select(w => _coveredSince?.Invoke(w.Name, itemId)).ToArray());

    private static List<WorldRecord> DistinctWorlds(IReadOnlyList<WorldRecord> reach)
    {
        var worlds = new List<WorldRecord>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in reach)
        {
            if (seen.Add(w.Name.Trim()))
            {
                worlds.Add(w);
            }
        }

        return worlds;
    }
}
