using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ui;

/// <summary>What the plugin knows about its own last fetch of an item.</summary>
/// <param name="LastChecked">When we last fetched it.</param>
/// <param name="LastFailure">Why the last check failed, or null.</param>
/// <param name="HttpStatus">The HTTP status for a refusal, if known.</param>
public sealed record RowCheckStatus(DateTimeOffset? LastChecked, FetchFailureKind? LastFailure = null, int? HttpStatus = null);

/// <summary>One table row.</summary>
/// <param name="Entry">The entry.</param>
/// <param name="Name">Item name.</param>
/// <param name="QualityLabel">NQ, HQ or NQ/HQ.</param>
/// <param name="ScopeText">Scope text, null for the home world.</param>
/// <param name="TargetText">Target column.</param>
/// <param name="Target">Target value.</param>
/// <param name="CurrentText">Current column.</param>
/// <param name="Current">Current value.</param>
/// <param name="TypicalText">Typical column.</param>
/// <param name="Typical">Typical value.</param>
/// <param name="TypicalTooltip">Tooltip when typical is missing.</param>
/// <param name="IsFlagged">On sale.</param>
/// <param name="FlagText">Flag column.</param>
/// <param name="FlagTooltip">Flag tooltip.</param>
/// <param name="DataAge">Age of the data.</param>
/// <param name="DataAgeText">Age column.</param>
/// <param name="IsStale">Dim the age.</param>
/// <param name="LastCheckedText">Last checked column.</param>
/// <param name="LastChecked">Last checked time.</param>
/// <param name="LastCheckFailed">Show the failure marker.</param>
/// <param name="FailureTooltip">Failure reason.</param>
/// <param name="PastSalesNote">The past-sales note, or null.</param>
/// <param name="PastSalesTooltip">The past-sales note's tooltip, or null.</param>
/// <param name="LastSaleText">Last sale column.</param>
/// <param name="LastSale">Unit price of the newest stored sale.</param>
/// <param name="SalesPerDayText">Sales/day column.</param>
/// <param name="SalesPerDay">Sales per day over the last 30 full days.</param>
/// <param name="ReachWorldName">Since 1.11.0.0: the name of the world holding the Current lowest, or null when it is not known or the price is the scope's own.</param>
public sealed record WatchRow(
    WatchEntry Entry, string Name, string QualityLabel, string? ScopeText,
    string TargetText, long? Target, string CurrentText, long? Current,
    string TypicalText, long? Typical, string? TypicalTooltip,
    bool IsFlagged, string FlagText, string FlagTooltip,
    TimeSpan? DataAge, string DataAgeText, bool IsStale,
    string LastCheckedText, DateTimeOffset? LastChecked, bool LastCheckFailed, string? FailureTooltip,
    string? PastSalesNote = null, string? PastSalesTooltip = null,
    string LastSaleText = "-", long? LastSale = null, string SalesPerDayText = "-", double? SalesPerDay = null,
    string? ReachWorldName = null);

/// <summary>A past-sales note for one row.</summary>
/// <param name="Note">The short note.</param>
/// <param name="Tooltip">The tooltip, or null.</param>
public sealed record RowPastSales(string Note, string? Tooltip = null);

/// <summary>Builds table rows.</summary>
public static class WatchRows
{
    /// <summary>Builds the rows.</summary>
    /// <param name="query">Price source.</param>
    /// <param name="names">Item names.</param>
    /// <param name="now">Now.</param>
    /// <param name="homeWorld">The home world, if known.</param>
    /// <param name="status">Our fetch status per entry.</param>
    /// <param name="staleAfter">Stale threshold; default 24 h.</param>
    /// <param name="pastSalesNote">The past-sales note for an entry, or null for none; null means no notes.</param>
    /// <param name="sales">Stored past sales, or null to show no past-sale figures.</param>
    /// <param name="salesReadFailed">Told when reading an entry.s past sales throws; the row then shows dashes.</param>
    /// <param name="worldName">Names a world by id (the holder of the reach lowest), or null for no names; an id it does not know shows no name.</param>
    /// <returns>The rows, in watch-list order.</returns>
    public static IReadOnlyList<WatchRow> Build(IPriceQuery query, IItemNames names, DateTimeOffset now,
        MarketScope? homeWorld, Func<WatchEntry, RowCheckStatus?> status, TimeSpan? staleAfter = null,
        Func<WatchEntry, RowPastSales?>? pastSalesNote = null,
        ISalesHistoryQuery? sales = null, Action<Exception>? salesReadFailed = null, Func<uint, string?>? worldName = null)
    {
        var stale = staleAfter ?? TimeSpan.FromHours(24);
        var rows = new List<WatchRow>();
        foreach (var entry in query.GetWatchList())
        {
            rows.Add(BuildRow(query, names, now, homeWorld, status, stale, entry,
                pastSalesNote?.Invoke(entry),
                sales is null ? null : SaleFiguresOf(sales, entry, now, salesReadFailed), worldName));
        }

        return rows;
    }

    private static WatchRow BuildRow(IPriceQuery query, IItemNames names, DateTimeOffset now, MarketScope? homeWorld,
        Func<WatchEntry, RowCheckStatus?> status, TimeSpan staleAfter, WatchEntry entry,
        RowPastSales? pastSales, SaleFigures? figures, Func<uint, string?>? worldName)
    {
        var latest = query.GetLatest(entry.Scope, entry.ItemId, entry.Quality);
        var flags = query.GetFlags(entry.Scope, entry.ItemId, entry.Quality)
            .Where(f => entry.Quality == WatchQuality.Either
                || (entry.Quality == WatchQuality.Hq) == (f.Key.Quality == Quality.Hq))
            .ToList();
        var notes = flags.SelectMany(f => f.Notes).ToList();
        var either = entry.Quality == WatchQuality.Either;

        // A stale price does not flag an NQ/HQ row while the other quality has a price that is not stale, as for Current.
        var fresh = flags.Any(f => f.CurrentLowest is not null && !IsStaleFlag(f));
        var flagging = fresh ? flags.Where(f => !IsStaleFlag(f)).ToList() : flags;

        var reasons = flagging.SelectMany(f => f.Reasons).Distinct().ToList();
        var tooltip = new List<string>();
        foreach (var f in flagging)
        {
            tooltip.AddRange(f.Reasons.Select(r => UiText.ReasonText(f, r, either)));
        }

        tooltip.AddRange(notes.Select(UiText.NoteText));

        // Typical belongs to the quality whose price is shown. An NQ/HQ row with no price keeps the first typical found, NQ first.
        var shown = either && latest is not null ? flags.Where(f => f.Key.Quality == latest.Key.Quality).ToList() : flags;
        var typicalFlag = shown.FirstOrDefault(f => f.TypicalPrice is not null);
        var missing = shown.SelectMany(f => f.Notes).FirstOrDefault(n => n.Kind == FlagNoteKind.NotEnoughHistory);
        var typicalTip = typicalFlag is null && missing is not null
            ? UiText.TypicalTooltip(missing.DaysFound ?? 0, missing.DaysRequired ?? 0)
            : null;

        var inGame = latest?.Source == SnapshotSource.InGameOfferings;
        var world = notes.FirstOrDefault(n => n.Kind == FlagNoteKind.InGamePriceOnly)?.WorldName ?? entry.Scope.Name;

        TimeSpan? age = null;
        if (latest is not null)
        {
            age = now - (latest.DataTime ?? latest.CapturedAt);
            if (age < TimeSpan.Zero)
            {
                age = TimeSpan.Zero;
            }
        }

        // The reach lowest's holder; an in-game price names its own world instead, and an id nobody can name shows no name.
        var holder = !inGame && latest?.ReachWorldId is { } holderId ? worldName?.Invoke(holderId) : null;
        holder = string.IsNullOrWhiteSpace(holder) ? null : holder;

        var st = status(entry);
        TimeSpan? since = st?.LastChecked is null ? null : now - st.LastChecked.Value;
        var failed = st?.LastFailure is not null;

        return new WatchRow(
            entry,
            names.NameOf(entry.ItemId),
            entry.Quality switch { WatchQuality.Hq => "HQ", WatchQuality.Either => "NQ/HQ", _ => "NQ" },
            ScopeText(entry.Scope, homeWorld),
            UiText.GilText(entry.TargetPrice),
            entry.TargetPrice,
            UiText.CurrentText(latest?.MinListing, inGame, world, either ? latest?.Key.Quality : null, holder),
            latest?.MinListing,
            UiText.GilText(typicalFlag?.TypicalPrice),
            typicalFlag?.TypicalPrice,
            typicalTip,
            reasons.Count > 0,
            UiText.FlagText(reasons),
            string.Join("\n", tooltip),
            age,
            UiText.AgeText(age),
            age > staleAfter,
            UiText.AgoText(since),
            st?.LastChecked,
            failed,
            failed ? UiText.FailureReason(st!.LastFailure!.Value, st.HttpStatus) + "." : null,
            pastSales?.Note,
            pastSales?.Tooltip,
            UiText.LastSaleText(figures?.LastPrice, figures?.LastAt, now),
            figures?.LastPrice,
            UiText.SalesPerDayText(figures?.PerDay),
            figures?.PerDay,
            holder);
    }

    private static bool IsStaleFlag(SaleFlag flag) => flag.Notes.Any(n => n.Kind == FlagNoteKind.Stale);

    // A sales read that fails costs the row its two past-sale figures, not the whole table.
    private static SaleFigures? SaleFiguresOf(ISalesHistoryQuery sales, WatchEntry entry, DateTimeOffset now, Action<Exception>? failed)
    {
        try
        {
            return PastSales.Figures(sales, entry, now);
        }
        catch (Exception ex)
        {
            failed?.Invoke(ex);
            return null;
        }
    }

    // 2026-12-15 (1.11.0.0): the " + all worlds" suffix is gone; every entry is priced across the chosen reach, so it said nothing.
    private static string? ScopeText(MarketScope scope, MarketScope? homeWorld)
    {
        if (homeWorld is { } home && scope.Equals(home))
        {
            return null;
        }

        return scope.Kind switch
        {
            ScopeKind.DataCenter => scope.Name + " (data center)",
            ScopeKind.Region => scope.Name + " (region)",
            _ => scope.Name,
        };
    }
}
