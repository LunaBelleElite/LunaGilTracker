using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Numerics;

namespace LunaGilTracker.Core.Rules;

/// <summary>
/// The pure sale rules: rule A (at or below the user's target) and rule B (well below the item's
/// own typical price). Takes stored data and settings, touches nothing else, and returns structured
/// flags; the wording of reasons and notes belongs to the UI text helpers.
/// </summary>
public static class SaleRules
{
    /// <summary>Evaluates one watch entry against the stored history of its item.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="snapshots">Stored snapshots for the item; other scopes and qualities are ignored.</param>
    /// <param name="rollups">Stored day rollups for the item; sale rollups are ignored.</param>
    /// <param name="settings">Global settings; the entry's overrides take precedence.</param>
    /// <param name="now">The current time (UTC), used for the age of the judged price.</param>
    /// <returns>One flag per quality evaluated: one for NQ or HQ, two for Either (NQ first).</returns>
    public static IReadOnlyList<SaleFlag> Evaluate(
        WatchEntry entry,
        IReadOnlyList<PriceSnapshot> snapshots,
        IReadOnlyList<DayRollup> rollups,
        RuleSettings settings,
        DateTimeOffset now)
    {
        var qualities = entry.Quality switch
        {
            WatchQuality.Nq => new[] { Quality.Nq },
            WatchQuality.Hq => new[] { Quality.Hq },
            _ => new[] { Quality.Nq, Quality.Hq },
        };
        return qualities.Select(q => EvaluateOne(entry, q, snapshots, rollups, settings, now)).ToArray();
    }

    /// <summary>
    /// The snapshot that is the current word on one price series. It is the newest, except that a newer snapshot with no price
    /// (sold out) replaces a price only when Universalis's own look at the world is at least as new as that price: with no
    /// upload time, only a stand-in one, or an older one, the price stands. Listings snapshots never count.
    /// </summary>
    /// <param name="series">Snapshots of one scope, item and quality.</param>
    /// <returns>The snapshot, or null when there is none.</returns>
    internal static PriceSnapshot? Standing(IEnumerable<PriceSnapshot> series)
    {
        var newestFirst = series.Where(s => s.Source != SnapshotSource.UniversalisListings).OrderByDescending(s => s.CapturedAt).ToArray();
        var priced = newestFirst.FirstOrDefault(s => s.MinListing is not null);
        if (priced is null)
        {
            return newestFirst.FirstOrDefault();
        }

        var seenAt = priced.DataTime ?? priced.CapturedAt;
        var soldOut = newestFirst.TakeWhile(s => s.MinListing is null).Any(s => !s.DataTimeIsStandIn && s.DataTime >= seenAt);
        return soldOut ? newestFirst[0] : priced;
    }

    /// <summary>
    /// The snapshot the rules judge: <see cref="Standing"/>, except that when judging by data center the newest snapshot's
    /// data-center figure is used whenever it has one, sold out on the world or not.
    /// </summary>
    /// <param name="series">Snapshots of one scope, item and quality.</param>
    /// <param name="scope">The series' scope.</param>
    /// <param name="settings">The global settings.</param>
    /// <returns>The snapshot, or null when there is none.</returns>
    internal static PriceSnapshot? Judged(IEnumerable<PriceSnapshot> series, MarketScope scope, RuleSettings settings)
    {
        var all = series.Where(s => s.Source != SnapshotSource.UniversalisListings).ToArray();
        var newest = all.OrderByDescending(s => s.CapturedAt).FirstOrDefault();
        return JudgesDataCenter(scope, settings) && newest?.MinListingDataCenter is not null ? newest : Standing(all);
    }

    private static bool HasNoFigure(PriceSnapshot s) =>
        s.MinListing is null && s.MinListingDataCenter is null && s.MinListingRegion is null && s.AverageSale is null && s.SalesPerDay is null;

    private static bool JudgesDataCenter(MarketScope scope, RuleSettings settings) =>
        settings.JudgeBy == Settings.JudgeBy.DataCenter && scope.Kind == ScopeKind.World;

    private static SaleFlag EvaluateOne(
        WatchEntry entry, Quality quality, IReadOnlyList<PriceSnapshot> all,
        IReadOnlyList<DayRollup> rollups, RuleSettings settings, DateTimeOffset now)
    {
        var key = new PriceKey(entry.Scope, entry.ItemId, quality);
        var ov = entry.Overrides;
        var belowTypicalEnabled = ov?.BelowTypicalEnabled ?? true;
        var windowDays = ov?.MedianWindowDays ?? settings.MedianWindowDays;
        var minDays = ov?.MinDays ?? settings.MinDays;
        var percentBelow = ov?.PercentBelow ?? settings.PercentBelow;
        var suppressThin = ov?.SuppressOnThinSales ?? settings.SuppressOnThinSales;

        // Review R12 (2026-12-11): a UniversalisListings snapshot is the lowest listing of one world for the cross-world table
        // (CrossWorldQuery reads it separately). It carries no data-center figure and a different data time, and it is written
        // after the aggregated one in the same check, so taking it as "the newest" silently replaced the price being judged
        // (Judge by = DataCenter fell back to the world price) and the flag's data time. It never judges anything.
        var snaps = all.Where(s => s.Key == key && s.Source != SnapshotSource.UniversalisListings).ToArray();
        var newest = Judged(snaps, entry.Scope, settings);
        // OI-160 (2026-12-12): a quality that has never had any figure, only empty looks (see AggregatedParser), is judged as
        // if nothing were stored, so an NQ-only item's NQ/HQ row reads as it did before empty looks existed.
        if (newest is null || snaps.All(HasNoFigure))
        {
            return new SaleFlag(key, Array.Empty<FlagReason>(), null, entry.TargetPrice, null, null, 0, null, null, Array.Empty<FlagNote>());
        }

        var dataTime = newest.DataTime ?? newest.CapturedAt;
        var age = now - dataTime;
        // Judge-by (design sections 4 and 5): a data-center figure is only carried by Universalis snapshots, so a
        // snapshot without one is judged on its own-scope figure rather than dropped.
        var judgeDc = JudgesDataCenter(entry.Scope, settings);
        var current = judgeDc
            ? newest.MinListingDataCenter ?? newest.MinListing
            : newest.MinListing;
        var reasons = new List<FlagReason>();
        var notes = new List<FlagNote>();
        long? typical = null;
        double? pct = null;
        var daysUsed = 0;

        if (current is not null)
        {
            if (entry.TargetPrice is not null && current.Value <= entry.TargetPrice.Value)
            {
                reasons.Add(FlagReason.AtOrBelowTarget);
            }

            if (belowTypicalEnabled)
            {
                var today = DateOnly.FromDateTime(newest.CapturedAt.UtcDateTime);
                var first = today.AddDays(-windowDays);
                var values = DaySeries.Build(snaps, rollups, quality, judgeDc)
                    .Where(d => d.Day >= first && d.Day < today)
                    .ToArray();
                daysUsed = values.Length;
                if (daysUsed < minDays)
                {
                    notes.Add(new FlagNote(FlagNoteKind.NotEnoughHistory, DaysFound: daysUsed, DaysRequired: minDays));
                }
                else
                {
                    typical = Median.Of(values.Select(d => d.Median));
                    if (typical.Value > 0)
                    {
                        pct = (double)(typical.Value - current.Value) / typical.Value;
                        if (pct.Value >= percentBelow)
                        {
                            reasons.Add(FlagReason.BelowTypical);
                        }
                    }
                }
            }
        }

        var latestSales = snaps
            .Where(s => s.Source == SnapshotSource.UniversalisAggregated && s.SalesPerDay is not null)
            .OrderByDescending(s => s.CapturedAt)
            .FirstOrDefault()?.SalesPerDay;
        if (latestSales is not null && latestSales.Value < settings.ThinSalesPerDay)
        {
            notes.Add(new FlagNote(FlagNoteKind.ThinSales, SalesPerDay: latestSales));
            if (suppressThin)
            {
                reasons.Clear();
            }
        }

        if (age > settings.StaleAfter)
        {
            notes.Add(new FlagNote(FlagNoteKind.Stale, Age: age));
        }

        if (newest.Source == SnapshotSource.InGameOfferings)
        {
            notes.Add(new FlagNote(FlagNoteKind.InGamePriceOnly, WorldName: entry.Scope.Name));
        }

        return new SaleFlag(key, reasons, current, entry.TargetPrice, typical, pct, daysUsed, dataTime, age, notes);
    }
}
