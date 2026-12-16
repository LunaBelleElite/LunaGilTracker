using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Backfill;
using LunaGilTracker.Core.CrossWorld;
using LunaGilTracker.Core.History;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Settings;

namespace LunaGilTracker.Core.Ui;

/// <summary>A watch entry's past-sale figures; a figure nothing is stored for is null.</summary>
/// <param name="LastPrice">Unit price of the newest stored sale.</param>
/// <param name="LastAt">When that sale happened (UTC), when known.</param>
/// <param name="PerDay">
/// Sales per day over the last 30 full days, or over the days downloaded past sales cover when fewer; null without downloaded
/// past sales.
/// </param>
public sealed record SaleFigures(long? LastPrice, DateTimeOffset? LastAt, double? PerDay);

/// <summary>The lines of the Past sales tab.</summary>
/// <param name="Rows">The days in range, newest first.</param>
/// <param name="HasAny">True when anything is stored, in range or not.</param>
/// <param name="FileStatus">
/// What reading the entry's own world's stored file found (other worlds of the reach are not reported here); a read of it that threw
/// counts as <see cref="HistoryReadStatus.HeaderUnreadable"/>.
/// </param>
/// <param name="OnlyStored">With nothing stored for the watched quality, the other quality when that one has sales.</param>
public sealed record PastSaleDays(
    IReadOnlyList<SaleDayValue> Rows, bool HasAny, HistoryReadStatus FileStatus = HistoryReadStatus.Ok, Quality? OnlyStored = null)
{
    /// <summary>
    /// 1.12.0.0: how many worlds of the reach the rows were combined from (each counted once, by name, the entry's own world included); 0 when no reach was read
    /// (an entry that watches more than one world, or the older single-world read).
    /// </summary>
    public int WorldsInReach { get; init; }

    /// <summary>1.12.0.0: how many of those worlds have any stored sale day for the watched quality, in range or not.</summary>
    public int WorldsWithData { get; init; }

    /// <summary>1.12.0.0: the entry's own world when no reach was given and the rows come from it alone; otherwise null.</summary>
    public string? OwnWorldOnly { get; init; }
}

/// <summary>
/// Past sales of a watch entry, from stored data only: the watch-list figures and <see cref="Days"/> read the entry's own world; the history
/// window's <see cref="AcrossReach"/> (1.12.0.0) combines every world of the chosen reach, the entry's own world always among them. An entry
/// that watches a data center or a region has none: sales are stored per world.
/// </summary>
public static class PastSales
{
    /// <summary>
    /// The watch-list figures. An entry watching either quality takes the newest sale of the two and adds both rates.
    /// </summary>
    /// <param name="sales">Stored sale days.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="now">Now.</param>
    /// <returns>The figures.</returns>
    public static SaleFigures Figures(ISalesHistoryQuery sales, WatchEntry entry, DateTimeOffset now)
    {
        var series = Read(sales, entry);
        var last = series.SelectMany(s => s)
            .Where(d => d.LastSalePrice is not null)
            .OrderByDescending(d => d.LastSaleAt ?? new DateTimeOffset(d.Day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero))
            .FirstOrDefault();
        var since = sales.DownloadedSince(entry.Scope, entry.ItemId);
        var rates = series.Select(s => Rate(s, since, now)).ToArray();
        return new SaleFigures(
            last?.LastSalePrice,
            last?.LastSaleAt,
            // Sales only seen on the market board say nothing about how many there were, so they give no rate.
            rates.Any(r => r is not null) && sales.HasDownloadedSales(entry.Scope, entry.ItemId) ? rates.Sum(r => r ?? 0) : null);
    }

    /// <summary>The Past sales table.</summary>
    /// <param name="sales">Stored sale days.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="days">How many full days to list; today is listed on top of them, so the days counted per day are all there.</param>
    /// <param name="now">Now.</param>
    /// <returns>The lines, newest first, NQ before HQ.</returns>
    public static PastSaleDays Days(ISalesHistoryQuery sales, WatchEntry entry, int days, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var first = today.AddDays(-days);
        var all = Read(sales, entry).SelectMany(s => s).ToList();
        var rows = all
            .Where(d => d.Day >= first && d.Day <= today)
            .OrderByDescending(d => d.Day)
            .ThenBy(d => d.Quality)
            .ToList();
        if (entry.Scope.Kind != ScopeKind.World)
        {
            return new PastSaleDays(rows, false);
        }

        var status = sales.LastReadStatus(entry.Scope, entry.ItemId);
        Quality? other = null;
        if (all.Count == 0 && entry.Quality != WatchQuality.Either)
        {
            var unwatched = entry.Quality == WatchQuality.Hq ? Quality.Nq : Quality.Hq;
            other = sales.GetSaleDays(entry.Scope, entry.ItemId, unwatched).Count > 0 ? unwatched : null;
        }

        return new PastSaleDays(rows, all.Count > 0, status, other);
    }

    /// <summary>
    /// The Past sales table of the history window (1.12.0.0): every world of the reach, combined per day by the cross-world rule
    /// (<see cref="TrendBuilder.BuildCombined"/>: lowest low, highest high, summed sales and units, count-weighted median of the worlds'
    /// medians), for the last <see cref="BackfillSettings.MaxPastSalesDays"/> full days and today. Reads stored data only.
    /// </summary>
    /// <param name="sales">Stored sale days.</param>
    /// <param name="entry">The entry; one that does not watch a single world has no past sales and reads nothing.</param>
    /// <param name="reach">
    /// The worlds of the chosen reach; null or empty falls back to the entry's own world alone. The entry's own world is added when the reach
    /// leaves it out (2026-12-16). A world whose read throws is skipped as a world without data.
    /// </param>
    /// <param name="now">Now.</param>
    /// <returns>
    /// The lines, newest day first and NQ before HQ, with how many worlds were read and how many of them have any stored sale day for the
    /// watched quality. The file status is the one of the entry's own world.
    /// </returns>
    public static PastSaleDays AcrossReach(ISalesHistoryQuery sales, WatchEntry entry, IReadOnlyList<WorldRecord>? reach, DateTimeOffset now)
    {
        if (entry.Scope.Kind != ScopeKind.World)
        {
            return new PastSaleDays(Array.Empty<SaleDayValue>(), false);
        }

        var ownOnly = reach is null || reach.Count == 0;
        var own = entry.Scope.Name.Trim();
        var names = ownOnly ? new List<string> { own } : DistinctNames(reach!);
        // 2026-12-16 (review fix F2): the reach comes from the home world; an entry on a world outside it still has its own days counted.
        if (!names.Contains(own, StringComparer.OrdinalIgnoreCase))
        {
            names.Add(own);
        }

        var qualities = QualitiesOf(entry);
        var rows = new List<SaleDayValue>();
        var anyByQuality = new Dictionary<Quality, bool>();
        var worldsWithData = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ownFailed = false;
        foreach (var quality in qualities)
        {
            var perWorld = new List<IReadOnlyList<SaleDayValue>>();
            foreach (var name in names)
            {
                var days = SaleDaysOrNone(sales, name, entry.ItemId, quality, out var failed);
                ownFailed |= failed && string.Equals(name, own, StringComparison.OrdinalIgnoreCase);
                perWorld.Add(days);
                if (days.Count > 0)
                {
                    worldsWithData.Add(name);
                }
            }

            anyByQuality[quality] = perWorld.Any(d => d.Count > 0);
            var combined = TrendBuilder.BuildCombined(perWorld, TrendPeriod.Last30Days, now, TimeZoneInfo.Utc);
            rows.AddRange(combined.Days.Select(d => new SaleDayValue(
                d.Day, quality, d.Low, d.Median, d.High, d.Sales, d.Units, d.Source ?? SaleDaySource.FullResolution, d.IsPartial, null, null)));
        }

        var ordered = rows.OrderByDescending(d => d.Day).ThenBy(d => d.Quality).ToList();
        var hasAny = anyByQuality.Values.Any(v => v);
        Quality? other = null;
        if (!hasAny && entry.Quality != WatchQuality.Either)
        {
            var unwatched = entry.Quality == WatchQuality.Hq ? Quality.Nq : Quality.Hq;
            other = names.Any(n => SaleDaysOrNone(sales, n, entry.ItemId, unwatched, out _).Count > 0) ? unwatched : null;
        }

        // A read of the own world that threw left no read report; it counts as a file that could not be read.
        var status = ownFailed ? HistoryReadStatus.HeaderUnreadable : sales.LastReadStatus(entry.Scope, entry.ItemId);
        return new PastSaleDays(ordered, hasAny, status, other)
        {
            WorldsInReach = names.Count,
            WorldsWithData = worldsWithData.Count,
            OwnWorldOnly = ownOnly ? names[0] : null,
        };
    }

    // 2026-12-16 (review fix F3, OI-214b): one world whose read throws (a file another program holds open) is skipped as a world without
    // data, so it cannot blank the other worlds.
    private static IReadOnlyList<SaleDayValue> SaleDaysOrNone(ISalesHistoryQuery sales, string world, uint itemId, Quality quality, out bool failed)
    {
        try
        {
            failed = false;
            return sales.GetSaleDays(new MarketScope(ScopeKind.World, world), itemId, quality);
        }
        catch (Exception)
        {
            failed = true;
            return Array.Empty<SaleDayValue>();
        }
    }

    private static List<string> DistinctNames(IReadOnlyList<WorldRecord> reach)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new List<string>();
        foreach (var world in reach)
        {
            if (seen.Add(world.Name.Trim()))
            {
                names.Add(world.Name.Trim());
            }
        }

        return names;
    }

    private static Quality[] QualitiesOf(WatchEntry entry) => entry.Quality switch
    {
        WatchQuality.Hq => new[] { Quality.Hq },
        WatchQuality.Either => new[] { Quality.Nq, Quality.Hq },
        _ => new[] { Quality.Nq },
    };

    /// <summary>What the Past sales tab says instead of a graph and table.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="days">What was read, or null when the read failed.</param>
    /// <returns>
    /// The sentence, or null when there are lines to show. Since 2026-12-16 (1.12.0.0, review fix F3) rows from other worlds are shown even
    /// when the entry's own file could not be read (<see cref="UiText.PastSalesUnreadNote"/> says so above them); the file sentences are
    /// for when there are no rows at all.
    /// </returns>
    public static string? EmptyText(WatchEntry entry, PastSaleDays? days)
    {
        if (entry.Scope.Kind != ScopeKind.World)
        {
            return "Past sales are only shown for an entry that watches one world.";
        }

        if (days is { Rows.Count: > 0 })
        {
            return null;
        }

        if (days is { FileStatus: HistoryReadStatus.NewerFormat })
        {
            return "The stored history for this item was written by a newer version of the plugin, so it cannot be shown.";
        }

        if (days is null || days.FileStatus != HistoryReadStatus.Ok)
        {
            return "Could not read the stored past sales.";
        }

        if (days.HasAny)
        {
            return "No past sales in this range.";
        }

        return days.OnlyStored switch
        {
            Quality.Hq => "Only HQ sales are stored, and this entry watches NQ.",
            Quality.Nq => "Only NQ sales are stored, and this entry watches HQ.",
            // Superseded 2026-12-15 (1.11.0.0): was "No past sales stored yet. Press Check prices with past sales on." (a check no longer fetches past sales)
            _ => "No past sales stored yet. Press " + BackfillSettingsUi.FetchPastSalesLabel + " at the top of this window.",
        };
    }

    // OI-157: a download that covers fewer than the 30 full days is divided by the days it covers. With no record, or no full
    // day covered yet, the 30-day figure stands; a series with no 30-day figure gets none here either.
    private static double? Rate(IReadOnlyList<SaleDayValue> series, DateOnly? since, DateTimeOffset now)
    {
        var rate = TrendBuilder.SalesPerDay(series, TrendPeriod.Last30Days, now);
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (rate is null || since is not { } from || from >= today || from <= today.AddDays(-30))
        {
            return rate;
        }

        return series.Where(d => d.Day >= from && d.Day < today).Sum(d => (long)d.Sales) / (double)(today.DayNumber - from.DayNumber);
    }

    // One series per quality the entry watches.
    private static IReadOnlyList<SaleDayValue>[] Read(ISalesHistoryQuery sales, WatchEntry entry)
    {
        if (entry.Scope.Kind != ScopeKind.World)
        {
            return Array.Empty<IReadOnlyList<SaleDayValue>>();
        }

        var qualities = entry.Quality switch
        {
            WatchQuality.Hq => new[] { Quality.Hq },
            WatchQuality.Either => new[] { Quality.Nq, Quality.Hq },
            _ => new[] { Quality.Nq },
        };
        return qualities.Select(q => sales.GetSaleDays(entry.Scope, entry.ItemId, q)).ToArray();
    }
}
