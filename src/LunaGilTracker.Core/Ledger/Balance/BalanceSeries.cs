using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Retainers;
using LunaGilTracker.Core.Ledger.Views;

namespace LunaGilTracker.Core.Ledger.Balance;

/// <summary>One point of the balance graph.</summary>
/// <param name="BucketStart">The aligned local start of the bucket.</param>
/// <param name="BucketEnd">The start of the next bucket (exclusive end).</param>
/// <param name="Closing">The balance at the end of the bucket.</param>
/// <param name="Low">The lowest balance seen in the bucket, opening balance included.</param>
/// <param name="High">The highest balance seen in the bucket, opening balance included.</param>
/// <param name="Made">Gil made in the bucket.</param>
/// <param name="Spent">Gil spent in the bucket, as a positive amount.</param>
/// <param name="Net">Made minus spent.</param>
/// <param name="CraftedProfit">Gil profit of crafted units sold in the bucket.</param>
public sealed record BalancePoint(
    DateTimeOffset BucketStart,
    DateTimeOffset BucketEnd,
    long Closing,
    long Low,
    long High,
    long Made,
    long Spent,
    long Net,
    long CraftedProfit)
{
    /// <summary>
    /// False when the bucket ends at or before the first gil reading, so the balance in it is not known. Its
    /// <see cref="Closing"/>, <see cref="Low"/> and <see cref="High"/> then hold the first reading, and the balance line is not
    /// drawn through it. Made, spent and crafted profit are still real.
    /// </summary>
    public bool HasBalance { get; init; } = true;
}

/// <summary>One slot of the graph's x axis: a bucket's aligned local start and exclusive end.</summary>
/// <param name="Start">The aligned local start.</param>
/// <param name="End">The start of the next bucket.</param>
public sealed record BucketSpan(DateTimeOffset Start, DateTimeOffset End);

/// <summary>The gil the retainers hold now, and the moment that figure is good for.</summary>
/// <param name="Total">The retainers' gil together, as <see cref="RetainerGilView.Total"/> works it out.</param>
/// <param name="AsOf">
/// The newest time a retainer whose gil is known was seen, or had its gil moved by a dropped visit
/// (<see cref="RetainerSnapshot.GilAsOf"/>), plus the visit gap: a transfer is stamped with the player's gil
/// reading, which can follow the retainer's last look. Ledger entries after it are not in the total.
/// </param>
/// <param name="EverySeenSince">
/// The earliest time a retainer counted in <paramref name="Total"/> was seen, or had its gil moved (the oldest of the
/// figures the total is built from), so every counted retainer's gil has been read since then. Null when it is not known:
/// built without it, or a counted retainer's gil was never read. Repeats are not counted.
/// </param>
public sealed record RetainerGil(long Total, DateTimeOffset AsOf, DateTimeOffset? EverySeenSince = null)
{
    /// <summary>The figure for stored retainer snapshots, or null when no retainer's gil is known.</summary>
    /// <param name="snapshots">The stored snapshots of one character.</param>
    /// <param name="visitGap">How long after the newest look a change still belongs to it.</param>
    /// <returns>The total and its time, or null.</returns>
    public static RetainerGil? From(IReadOnlyList<RetainerSnapshot> snapshots, TimeSpan visitGap)
    {
        var seen = snapshots.Where(s => s.Gil is not null).ToArray();
        if (seen.Length == 0)
        {
            return null;
        }

        // OI-148 (2026-12-12, was: the newest last-seen time only): a gil moved by a dropped visit is good from the move.
        var newest = seen.Max(s => s.GilAsOf is { } moved && moved > s.LastSeen ? moved : s.LastSeen);
        var asOf = newest > DateTimeOffset.MaxValue - visitGap ? DateTimeOffset.MaxValue : newest + visitGap;

        // OI-147 (2026-12-12): the oldest figure the total is built from. A counted retainer whose gil was never read holds
        // nothing it may have been paid, so the time is then unknown.
        var counted = snapshots.Where(s => !RetainerGilView.IsRepeat(s, snapshots)).ToArray();
        DateTimeOffset? since = counted.Length == 0 || counted.Any(s => s.Gil is null)
            ? null
            : counted.Min(s => s.GilAsOf is { } moved && moved > s.LastSeen ? moved : s.LastSeen);
        return new RetainerGil(RetainerGilView.Total(snapshots), asOf, since);
    }
}

/// <summary>The graph's points and the figures for the whole period.</summary>
/// <param name="Points">Every bucket of the window, oldest first.</param>
/// <param name="CurrentGil">The latest snapshot at or before now, or null when there is none.</param>
/// <param name="PeriodHigh">The highest balance in the period.</param>
/// <param name="PeriodLow">The lowest balance in the period.</param>
/// <param name="Change">The closing balance minus the balance the window opened with.</param>
/// <param name="TotalMade">Gil made in the window.</param>
/// <param name="TotalSpent">Gil spent in the window, as a positive amount.</param>
/// <param name="TotalNet">Made minus spent.</param>
/// <param name="IsRelative">True when the balances are built from entries alone, starting at 0, because there is no gil reading at or before now.</param>
/// <param name="WindowStart">The first instant of the window.</param>
/// <param name="WindowEnd">The last instant of the window (now).</param>
/// <param name="Opening">The balance the window opened with: the graph's starting point.</param>
/// <param name="Axis">
/// Every slot of the x axis, oldest first. The first ones are the buckets of <paramref name="Points"/>; any after them are
/// still to come, while the data is younger than the range.
/// </param>
public sealed record BalanceSeriesResult(
    IReadOnlyList<BalancePoint> Points,
    long? CurrentGil,
    long PeriodHigh,
    long PeriodLow,
    long Change,
    long TotalMade,
    long TotalSpent,
    long TotalNet,
    bool IsRelative,
    DateTimeOffset WindowStart,
    DateTimeOffset WindowEnd,
    long Opening,
    IReadOnlyList<BucketSpan> Axis)
{
    /// <summary>True when the balances are total gil: the player's plus the retainers'.</summary>
    public bool IncludesRetainers { get; init; }
}

/// <summary>
/// Builds the balance graph's points from snapshots and ledger entries. Sign convention as the per-day view:
/// spent is a positive amount, made is positive, net is made minus spent, and an entry with no gil value adds nothing.
/// </summary>
public static class BalanceSeries
{
    /// <summary>Builds the series.</summary>
    /// <remarks>
    /// The window is [start, now], where start is the later of now minus the range and the character's first data (the
    /// earliest entry or snapshot at or before now); with no data it is now minus the range. All time starts at the first
    /// data (a day before now when there is none). The x axis (<see cref="BalanceSeriesResult.Axis"/>) spans the full range
    /// from the start, so data younger than the range leaves slots ahead of now; once the data is older than the range, and
    /// for all time, the axis ends at now. Buckets are aligned to the zone's local hour, midnight, Monday or first of the
    /// month, and every bucket the window touches appears; the first and last are partial and count only what is inside the
    /// window. With any snapshot at or before now the balance follows the snapshots: it opens at the last snapshot at or
    /// before the start, or else at the first snapshot, and the buckets before that one have no
    /// <see cref="BalancePoint.HasBalance"/>. With no snapshot at all it is relative: the running sum of the entries' gil
    /// values from 0, leaving out an adjustment on a retainer (it moved the retainer's gil,
    /// not the player's). An adjustment is never made or spent. A transfer (gil moved between the player and a retainer) is left
    /// out of the relative balance and is never made or spent. Crafted profit per bucket equals
    /// <see cref="CraftedProfit.Compute"/> over that bucket's part of the window (lots built from the whole ledger), but all the
    /// buckets come from one pass over the ledger. Snapshots are sorted by time here, so the caller's order does not matter. Every sum and difference
    /// of gil saturates at the limits of a long instead of throwing or wrapping.
    /// <para>
    /// With <paramref name="retainers"/> and a gil reading, every balance figure (not <see cref="BalanceSeriesResult.CurrentGil"/>)
    /// is the player's gil plus the retainers'. The retainers' gil at a time is the total now minus the changes after that time,
    /// never below 0. Changes are the entries up to <see cref="RetainerGil.AsOf"/>: a transfer changes it by minus its gil, any
    /// other entry on a retainer by its gil, except a sale read from a game message that no visit has confirmed, unless it is
    /// older than <see cref="RetainerGil.EverySeenSince"/> and no inferred sale or adjustment at a retainer was recorded at or
    /// after its time. Later entries
    /// are not in the total and are ignored. A transfer is placed at the first player row at or after its time. Events at one instant are all
    /// applied before the low and high are judged. Before the first gil reading the total is held at its value at that reading.
    /// </para>
    /// </remarks>
    /// <param name="character">Whose gil; other characters' snapshots and entries are ignored.</param>
    /// <param name="snapshots">Balance observations.</param>
    /// <param name="revisions">Every ledger revision.</param>
    /// <param name="range">How far back.</param>
    /// <param name="bucket">How wide each point is.</param>
    /// <param name="zone">The zone whose local boundaries the buckets follow.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="retainers">The retainers' gil now, or null when none is known (the balances are then the player's alone).</param>
    /// <returns>The points and period figures.</returns>
    public static BalanceSeriesResult Build(
        CharacterKey character, IEnumerable<GilSnapshot> snapshots, IEnumerable<LedgerEntry> revisions,
        GilRange range, GilBucket bucket, TimeZoneInfo zone, DateTimeOffset now, RetainerGil? retainers = null)
    {
        var all = revisions.ToArray();
        var mine = LedgerViews.Current(all).Where(e => e.Character.Equals(character) && e.At <= now).ToArray();
        var snaps = snapshots.Where(s => s.Character.Equals(character)).OrderBy(s => s.At).ToArray();
        // A retainer adjustment changed a retainer's gil, not the player's, so it has no place in the player's balance.
        // A transfer is the player's gil moving to or from a retainer. The relative balance already counts retainer-venue sales, so a
        // withdrawal would count that gil twice: it is left out here, and the relative numbers stay what they were before transfers existed.
        var deltas = mine.Where(e => e.GilDelta is not null && !IsRetainerAdjustment(e) && e.Kind != LedgerKind.Transfer).OrderBy(e => e.At).ThenBy(e => e.Id).ToArray();

        var firstData = mine.Select(e => e.At).Concat(snaps.Where(s => s.At <= now).Select(s => s.At)).Cast<DateTimeOffset?>().Min();
        var (start, axisEnd) = Window(range, now, firstData);
        var absolute = snaps.Length > 0 && snaps[0].At <= now;

        // What each entry did to the retainers' gil. suffix[i] is the sum of the changes from the i-th on, so the retainers' gil
        // once the first i have happened is the total now minus suffix[i].
        // A transfer moves with the player's row that holds it: the first one at or after its time (the same instant, unless the
        // recorder stamped it later or has not stored it yet).
        DateTimeOffset RowTime(DateTimeOffset at) => snaps.FirstOrDefault(s => s.At >= at && s.At <= now)?.At ?? at;
        // OI-147 (2026-12-12): the newest time a visit booked a rise at a retainer itself (an inferred sale or an adjustment).
        var lastBooked = mine
            .Where(e => e.Venue == LedgerVenue.Retainer && e.GilDelta > 0
                && (e.Kind == LedgerKind.Adjustment || (e.Kind == LedgerKind.Sale && e.LogMessageId is null)))
            .Select(e => (DateTimeOffset?)e.RecordedAt)
            .Max();
        var moves = !absolute || retainers is null
            ? Array.Empty<(DateTimeOffset At, long Change)>()
            : mine.Where(e => e.GilDelta is not null && e.At <= retainers.AsOf && IsRetainerChange(e, retainers.EverySeenSince, lastBooked))
                .Select(e => e.Kind == LedgerKind.Transfer
                    ? (At: RowTime(e.At), Change: Saturating.Neg(e.GilDelta!.Value))
                    : (e.At, Change: e.GilDelta!.Value))
                .OrderBy(m => m.At)
                .ToArray();
        var suffix = new long[moves.Length + 1];
        for (var i = moves.Length - 1; i >= 0; i--)
        {
            suffix[i] = Saturating.Add(suffix[i + 1], moves[i].Change);
        }

        var mi = 0;
        long RetainerAt() => !absolute || retainers is null ? 0 : Math.Max(0, Saturating.Sub(retainers.Total, suffix[mi]));

        long balance = 0; // the player's gil when absolute, the running sum when relative
        var si = 0;
        var ei = 0;
        if (absolute)
        {
            // The first reading stands in until it is reached; the buckets before it are marked as having no balance.
            balance = snaps[0].Gil;
            while (si < snaps.Length && snaps[si].At <= start)
            {
                balance = snaps[si++].Gil;
            }

            while (ei < deltas.Length && deltas[ei].At < start)
            {
                ei++;
            }

            var knownFrom = snaps[0].At > start ? snaps[0].At : start;
            while (mi < moves.Length && moves[mi].At <= knownFrom)
            {
                mi++;
            }
        }
        else
        {
            while (ei < deltas.Length && deltas[ei].At < start)
            {
                balance = Saturating.Add(balance, deltas[ei++].GilDelta!.Value);
            }
        }

        // Sweep F4 (2026-12-12): the crafted-profit series is built in ONE pass (lots built once), not one full Compute per bucket.
        var windows = new List<(DateTimeOffset From, DateTimeOffset To)>();
        for (var from = Floor(start, bucket, zone); from <= now; from = Next(from, bucket, zone))
        {
            var end = Next(from, bucket, zone);
            windows.Add((from < start ? start : from, end > now ? now.AddTicks(1) : end));
        }

        var craftedSeries = CraftedProfit.ProfitSeries(all, character, windows);

        var opening = Saturating.Add(balance, RetainerAt());
        var total = opening;
        var points = new List<BalancePoint>();
        var bucketIndex = 0;
        for (var from = Floor(start, bucket, zone); from <= now;)
        {
            var end = Next(from, bucket, zone);
            long low = total, high = total, made = 0, spent = 0;
            void See()
            {
                total = Saturating.Add(balance, RetainerAt());
                low = Math.Min(low, total);
                high = Math.Max(high, total);
            }

            // Readings and retainer changes in time order; everything at one instant happens before it is judged.
            while (absolute)
            {
                DateTimeOffset? reading = si < snaps.Length && snaps[si].At < end && snaps[si].At <= now ? snaps[si].At : null;
                DateTimeOffset? move = mi < moves.Length && moves[mi].At < end ? moves[mi].At : null;
                if (reading is null && move is null)
                {
                    break;
                }

                var instant = move is null || reading <= move ? reading!.Value : move.Value;
                var moved = false;
                while (mi < moves.Length && moves[mi].At == instant)
                {
                    mi++;
                    moved = true;
                }

                while (si < snaps.Length && snaps[si].At == instant)
                {
                    balance = snaps[si++].Gil;
                    if (!moved)
                    {
                        See();
                    }
                }

                if (moved)
                {
                    See();
                }
            }

            while (ei < deltas.Length && deltas[ei].At < end)
            {
                var entry = deltas[ei++];
                var delta = entry.GilDelta!.Value;
                // An adjustment moves the balance below but is never made or spent.
                if (LedgerKinds.CountsAsMadeOrSpent(entry.Kind))
                {
                    if (delta > 0)
                    {
                        made = Saturating.Add(made, delta);
                    }
                    else
                    {
                        spent = Saturating.Add(spent, Saturating.Neg(delta));
                    }
                }

                if (!absolute)
                {
                    balance = Saturating.Add(balance, delta);
                    See();
                }
            }

            var crafted = craftedSeries[bucketIndex++];
            points.Add(new BalancePoint(from, end, total, low, high, made, spent, Saturating.Add(made, Saturating.Neg(spent)), crafted)
            {
                HasBalance = !absolute || snaps[0].At < end,
            });
            from = end;
        }

        var axis = new List<BucketSpan>();
        for (var from = Floor(start, bucket, zone); from <= axisEnd;)
        {
            var end = Next(from, bucket, zone);
            axis.Add(new BucketSpan(from, end));
            from = end;
        }

        var current = snaps.LastOrDefault(s => s.At <= now);
        return new BalanceSeriesResult(
            points,
            current?.Gil,
            points.Max(p => p.High),
            points.Min(p => p.Low),
            Saturating.Add(total, Saturating.Neg(opening)),
            points.Aggregate(0L, (sum, p) => Saturating.Add(sum, p.Made)),
            points.Aggregate(0L, (sum, p) => Saturating.Add(sum, p.Spent)),
            points.Aggregate(0L, (sum, p) => Saturating.Add(sum, p.Net)),
            !absolute,
            start,
            now,
            opening,
            axis)
        {
            IncludesRetainers = absolute && retainers is not null,
        };
    }

    private static bool IsRetainerAdjustment(LedgerEntry e) => e.Kind == LedgerKind.Adjustment && e.Venue == LedgerVenue.Retainer;

    // Whether an entry changed the gil the retainers' stored total holds. A sale read from a game message is in it once a
    // visit has confirmed it. Before that the stored gil can be older than the sale, or the visit booked the rise itself.
    // OI-147 (2026-12-12, was: an unconfirmed message sale was never in it): it is also in it when every counted retainer's
    // gil was read after the sale (everySeenSince) and no visit has booked a rise itself since the sale was stamped.
    // 2026-12-28: and once a visit has taken it off a rise (RetainerGilCounted), whatever else that visit booked.
    private static bool IsRetainerChange(LedgerEntry e, DateTimeOffset? everySeenSince, DateTimeOffset? lastBooked) =>
        e.Kind == LedgerKind.Transfer
        || (e.Venue == LedgerVenue.Retainer
            && !(e.Kind == LedgerKind.Sale && e.LogMessageId is not null && !e.Notes.Contains(LedgerNote.InventoryConfirmed)
                && !e.Notes.Contains(LedgerNote.RetainerGilCounted)
                && !(everySeenSince is { } since && e.At < since && !(lastBooked >= e.At))));

    // The window's first instant and the far end of the x axis. Data younger than the range starts the window at the first
    // data and leaves the rest of the range ahead of now; all time always ends at now.
    private static (DateTimeOffset Start, DateTimeOffset AxisEnd) Window(GilRange range, DateTimeOffset now, DateTimeOffset? firstData)
    {
        int days;
        switch (range)
        {
            case GilRange.Day: days = 1; break;
            case GilRange.Week: days = 7; break;
            case GilRange.Month: days = 30; break;
            case GilRange.ThreeMonths: days = 90; break;
            case GilRange.Year: days = 365; break;
            case GilRange.AllTime: return (firstData ?? now.AddDays(-1), now);
            default: throw new ArgumentOutOfRangeException(nameof(range), range, "Not a defined range.");
        }

        var oldest = now.AddDays(-days);
        return firstData > oldest ? (firstData.Value, firstData.Value.AddDays(days)) : (oldest, now);
    }

    /// <summary>The start of the local bucket containing an instant.</summary>
    private static DateTimeOffset Floor(DateTimeOffset at, GilBucket bucket, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(at, zone);
        if (bucket == GilBucket.Hour)
        {
            return local.AddTicks(-(local.DateTime.Ticks % TimeSpan.TicksPerHour));
        }

        var date = local.DateTime.Date;
        date = bucket switch
        {
            GilBucket.Day => date,
            GilBucket.Week => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)),
            GilBucket.Month => new DateTime(date.Year, date.Month, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(bucket), bucket, "Not a defined bucket."),
        };
        return FromLocal(date, zone);
    }

    /// <summary>The start of the bucket after the one starting at an aligned instant.</summary>
    private static DateTimeOffset Next(DateTimeOffset start, GilBucket bucket, TimeZoneInfo zone)
    {
        if (bucket == GilBucket.Hour)
        {
            return Floor(start.AddHours(1), bucket, zone);
        }

        var date = TimeZoneInfo.ConvertTime(start, zone).DateTime.Date;
        return FromLocal(
            bucket switch
            {
                GilBucket.Day => date.AddDays(1),
                GilBucket.Week => date.AddDays(7),
                _ => date.AddMonths(1),
            },
            zone);
    }

    private static DateTimeOffset FromLocal(DateTime local, TimeZoneInfo zone)
    {
        var clock = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(clock))
        {
            clock = clock.AddHours(1);
        }

        // Sweep F5 (2026-12-12): a local time that happens twice starts at its FIRST occurrence (the larger offset).
        return new DateTimeOffset(clock, zone.IsAmbiguousTime(clock) ? zone.GetAmbiguousTimeOffsets(clock).Max() : zone.GetUtcOffset(clock));
    }
}
