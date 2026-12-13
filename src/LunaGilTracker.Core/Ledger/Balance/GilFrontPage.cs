using System.Globalization;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Views;

namespace LunaGilTracker.Core.Ledger.Balance;

/// <summary>Pure helpers for the gil tracker's front page: which recent entries to list and how to date them.</summary>
public static class GilFrontPage
{
    /// <summary>How many recent entries the front page lists.</summary>
    public const int RecentCount = 12;

    /// <summary>
    /// The newest current entries of one character inside a window, newest first. Superseded revisions and deleted
    /// entries are left out, as are other characters' entries and entries outside [from, now].
    /// </summary>
    /// <param name="revisions">Every ledger revision.</param>
    /// <param name="character">Whose entries.</param>
    /// <param name="from">The first instant of the window.</param>
    /// <param name="now">The last instant of the window.</param>
    /// <param name="count">The most entries to return.</param>
    /// <returns>At most <paramref name="count"/> entries, newest first.</returns>
    public static IReadOnlyList<LedgerEntry> Recent(
        IEnumerable<LedgerEntry> revisions, CharacterKey character, DateTimeOffset from, DateTimeOffset now, int count)
    {
        if (count <= 0)
        {
            return Array.Empty<LedgerEntry>();
        }

        return LedgerViews.Current(revisions)
            .Where(e => e.Character.Equals(character) && e.At >= from && e.At <= now)
            .OrderByDescending(e => e.At)
            .ThenByDescending(e => e.RecordedAt)
            .ThenBy(e => e.Id)
            .Take(count)
            .ToArray();
    }

    /// <summary>A date for the recent-entries table: month, day and time within the year of <paramref name="now"/>, with the year added otherwise.</summary>
    /// <param name="at">The instant.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="zone">The zone to show it in.</param>
    /// <returns>For example "Dec 9 14:05" or "Dec 9 2025 14:05".</returns>
    public static string DateText(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(at, zone);
        var sameYear = local.Year == TimeZoneInfo.ConvertTime(now, zone).Year;
        return local.ToString(sameYear ? "MMM d HH:mm" : "MMM d yyyy HH:mm", CultureInfo.InvariantCulture);
    }
}
