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
public sealed record WatchRow(
    WatchEntry Entry, string Name, string QualityLabel, string? ScopeText,
    string TargetText, long? Target, string CurrentText, long? Current,
    string TypicalText, long? Typical, string? TypicalTooltip,
    bool IsFlagged, string FlagText, string FlagTooltip,
    TimeSpan? DataAge, string DataAgeText, bool IsStale,
    string LastCheckedText, DateTimeOffset? LastChecked, bool LastCheckFailed, string? FailureTooltip,
    string? PastSalesNote = null, string? PastSalesTooltip = null);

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
    /// <param name="crossWorldEffective">Whether the entry tracks across worlds (its effective setting); null means never.</param>
    /// <param name="pastSalesNote">The past-sales note for an entry, or null for none; null means no notes.</param>
    /// <returns>The rows, in watch-list order.</returns>
    public static IReadOnlyList<WatchRow> Build(IPriceQuery query, IItemNames names, DateTimeOffset now,
        MarketScope? homeWorld, Func<WatchEntry, RowCheckStatus?> status, TimeSpan? staleAfter = null,
        Func<WatchEntry, bool>? crossWorldEffective = null, Func<WatchEntry, RowPastSales?>? pastSalesNote = null)
    {
        var stale = staleAfter ?? TimeSpan.FromHours(24);
        var rows = new List<WatchRow>();
        foreach (var entry in query.GetWatchList())
        {
            rows.Add(BuildRow(query, names, now, homeWorld, status, stale, entry,
                crossWorldEffective?.Invoke(entry) ?? false, pastSalesNote?.Invoke(entry)));
        }

        return rows;
    }

    private static WatchRow BuildRow(IPriceQuery query, IItemNames names, DateTimeOffset now, MarketScope? homeWorld,
        Func<WatchEntry, RowCheckStatus?> status, TimeSpan staleAfter, WatchEntry entry,
        bool allWorlds, RowPastSales? pastSales)
    {
        var latest = query.GetLatest(entry.Scope, entry.ItemId);
        var flags = query.GetFlags(entry.Scope, entry.ItemId)
            .Where(f => entry.Quality == WatchQuality.Either
                || (entry.Quality == WatchQuality.Hq) == (f.Key.Quality == Quality.Hq))
            .ToList();
        var notes = flags.SelectMany(f => f.Notes).ToList();
        var either = entry.Quality == WatchQuality.Either;

        var reasons = flags.SelectMany(f => f.Reasons).Distinct().ToList();
        var tooltip = new List<string>();
        foreach (var f in flags)
        {
            tooltip.AddRange(f.Reasons.Select(r => UiText.ReasonText(f, r, either)));
        }

        tooltip.AddRange(notes.Select(UiText.NoteText));

        var typicalFlag = flags.FirstOrDefault(f => f.TypicalPrice is not null);
        var missing = notes.FirstOrDefault(n => n.Kind == FlagNoteKind.NotEnoughHistory);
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

        var st = status(entry);
        TimeSpan? since = st?.LastChecked is null ? null : now - st.LastChecked.Value;
        var failed = st?.LastFailure is not null;

        return new WatchRow(
            entry,
            names.NameOf(entry.ItemId),
            entry.Quality switch { WatchQuality.Hq => "HQ", WatchQuality.Either => "NQ/HQ", _ => "NQ" },
            ScopeText(entry.Scope, homeWorld, allWorlds),
            UiText.GilText(entry.TargetPrice),
            entry.TargetPrice,
            UiText.CurrentText(latest?.MinListing, inGame, world),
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
            failed ? UiText.FailureReason(st!.LastFailure!.Value, st.HttpStatus) : null,
            pastSales?.Note,
            pastSales?.Tooltip);
    }

    private static string? ScopeText(MarketScope scope, MarketScope? homeWorld, bool allWorlds)
    {
        const string AllWorlds = " + all worlds";
        if (homeWorld is { } home && scope.Equals(home))
        {
            return allWorlds ? scope.Name + AllWorlds : null;
        }

        var text = scope.Kind switch
        {
            ScopeKind.DataCenter => scope.Name + " (data center)",
            ScopeKind.Region => scope.Name + " (region)",
            _ => scope.Name,
        };
        return allWorlds ? text + AllWorlds : text;
    }
}
