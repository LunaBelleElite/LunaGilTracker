using LunaGilTracker.Core.Abstractions;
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
/// <param name="FileStatus">What reading the stored file found.</param>
/// <param name="OnlyStored">With nothing stored for the watched quality, the other quality when that one has sales.</param>
public sealed record PastSaleDays(
    IReadOnlyList<SaleDayValue> Rows, bool HasAny, HistoryReadStatus FileStatus = HistoryReadStatus.Ok, Quality? OnlyStored = null);

/// <summary>
/// Past sales of a watch entry's own world, from stored data only. An entry that watches a data center or a region has
/// none: sales are stored per world.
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

    /// <summary>What the Past sales tab says instead of a graph and table.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="days">What was read, or null when the read failed.</param>
    /// <returns>The sentence, or null when there are lines to show.</returns>
    public static string? EmptyText(WatchEntry entry, PastSaleDays? days)
    {
        if (entry.Scope.Kind != ScopeKind.World)
        {
            return "Past sales are only shown for an entry that watches one world.";
        }

        if (days is { FileStatus: HistoryReadStatus.NewerFormat })
        {
            return "The stored history for this item was written by a newer version of the plugin, so it cannot be shown.";
        }

        if (days is null || days.FileStatus != HistoryReadStatus.Ok)
        {
            return "Could not read the stored past sales.";
        }

        if (days.Rows.Count > 0)
        {
            return null;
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
