using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>One item and quality of the crafted-profit result: only units that came from a craft of the player's own.</summary>
/// <param name="ItemId">The base item id.</param>
/// <param name="Quality">NQ or HQ.</param>
/// <param name="Units">Crafted units sold in the period.</param>
/// <param name="Revenue">Net gil those units fetched.</param>
/// <param name="MaterialCost">Material cost of those units.</param>
/// <param name="Profit">Revenue minus material cost.</param>
/// <param name="AvgUnitProfit">Profit per unit, or null when there are no units.</param>
/// <param name="CostIsAtLeast">True when a lot behind these units has an unpriced material: the cost is a lower bound and the profit an upper bound.</param>
/// <param name="Margin">Gil profit divided by revenue (4 decimals), or null when revenue is 0.</param>
/// <param name="ValueMaterialCost">Material cost with every unpriced material valued at the market median of the craft's UTC day; materials with no market data that day stay at 0.</param>
/// <param name="ValueProfit">Revenue minus <paramref name="ValueMaterialCost"/>.</param>
/// <param name="ValueMargin">Value profit divided by revenue (4 decimals), or null when revenue is 0.</param>
/// <param name="ValueCostIsAtLeast">True when a lot behind these units has a material that is neither priced nor valued: the value cost is a lower bound and the value profit an upper bound.</param>
/// <param name="UnvaluedMaterialCount">Unpriced material lines, in the crafts behind these units, that had no market data on the craft's day.</param>
public sealed record CraftedItemRow(
    uint ItemId,
    Quality Quality,
    int Units,
    long Revenue,
    long MaterialCost,
    long Profit,
    long? AvgUnitProfit,
    bool CostIsAtLeast,
    decimal? Margin,
    long ValueMaterialCost,
    long ValueProfit,
    decimal? ValueMargin,
    bool ValueCostIsAtLeast,
    int UnvaluedMaterialCount);

/// <summary>
/// Profit from items the player crafted, separated from everything else, for one period. Sales are matched to lots
/// first-in first-out per item and quality, so a unit sold is crafted only when the oldest unit then held came from a craft.
/// A craft session's materials use up units of those items at the session's time, so a crafted unit a later craft ate is never sold.
/// </summary>
/// <param name="PeriodStart">The first instant of the period (UTC); for all time, the earliest entry.</param>
/// <param name="Days">The number of local days asked for, or null for all time.</param>
/// <param name="UnitsSold">Crafted units sold in the period.</param>
/// <param name="Revenue">Net gil of the crafted sales.</param>
/// <param name="MaterialCost">Material cost of the crafted units sold.</param>
/// <param name="Profit">Revenue minus material cost.</param>
/// <param name="Margin">Profit divided by revenue (4 decimals), or null when revenue is 0.</param>
/// <param name="CostIsAtLeast">True when any crafted unit sold has an unpriced material, so the cost is a lower bound.</param>
/// <param name="ProfitIsAtMost">True when the profit is only an upper bound; always equals <paramref name="CostIsAtLeast"/>.</param>
/// <param name="Items">One row per crafted item and quality, most profitable first.</param>
/// <param name="UnknownOriginUnits">Units sold with no craft or purchase left to account for them; general pot, never crafted.</param>
/// <param name="UnknownOriginRevenue">Net gil of those units (already in <paramref name="GeneralRevenue"/>).</param>
/// <param name="UnknownOriginSales">Sales that contain at least one unknown-origin unit.</param>
/// <param name="UnattributableSales">Sales of several items at once, whose origin cannot be told.</param>
/// <param name="UnattributableRevenue">Gil of those sales (already in <paramref name="GeneralRevenue"/>).</param>
/// <param name="UnusableSales">Sales with no gil value or no quantity: they use up lots but add no revenue anywhere.</param>
/// <param name="GeneralRevenue">Net gil of every other sale in the period: bought units, unknown-origin units and sales of several items.</param>
/// <param name="GeneralSpend">Gil spent on purchases in the period, material purchases included (a craft's cost also counts them as cost basis).</param>
/// <param name="ValueMaterialCost">The material cost with every unpriced (for example gathered) material valued at the market median of the craft's UTC day; the gil figures above are unchanged by it.</param>
/// <param name="ValueProfit">Revenue minus <paramref name="ValueMaterialCost"/>.</param>
/// <param name="ValueMargin">Value profit divided by revenue (4 decimals), or null when revenue is 0.</param>
/// <param name="ValueCostIsAtLeast">True when a crafted unit sold has a material that is neither priced nor valued: the value cost is a lower bound.</param>
/// <param name="ValueProfitIsAtMost">True when the value profit is only an upper bound; always equals <paramref name="ValueCostIsAtLeast"/>.</param>
/// <param name="UnvaluedMaterialCount">Unpriced material lines, in the crafts behind the crafted units sold, that had no market data on the craft's day.</param>
public sealed record CraftedProfitResult(
    DateTimeOffset PeriodStart,
    int? Days,
    int UnitsSold,
    long Revenue,
    long MaterialCost,
    long Profit,
    decimal? Margin,
    bool CostIsAtLeast,
    bool ProfitIsAtMost,
    IReadOnlyList<CraftedItemRow> Items,
    int UnknownOriginUnits,
    long UnknownOriginRevenue,
    int UnknownOriginSales,
    int UnattributableSales,
    long UnattributableRevenue,
    int UnusableSales,
    long GeneralRevenue,
    long GeneralSpend,
    long ValueMaterialCost,
    long ValueProfit,
    decimal? ValueMargin,
    bool ValueCostIsAtLeast,
    bool ValueProfitIsAtMost,
    int UnvaluedMaterialCount);

/// <summary>
/// The lot engine behind the crafted-profit tab and the per-item rows. Lots are built from the whole ledger, so the
/// first-in first-out order is right whatever period is shown; only sales inside the period are counted.
/// </summary>
public static class CraftedProfit
{
    /// <summary>The profit of a "last N days" period, or of all time.</summary>
    /// <param name="revisions">Every revision.</param>
    /// <param name="character">Whose ledger.</param>
    /// <param name="zone">The zone whose local midnight starts a day.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="days">How many local days, today included (at least 1), or null for all time.</param>
    /// <param name="market">Read-only market lookup used to value unpriced materials, or null to leave them unvalued.</param>
    /// <param name="scope">The market scope; defaults to the character's home world.</param>
    /// <returns>The result.</returns>
    public static CraftedProfitResult ForDays(
        IEnumerable<LedgerEntry> revisions, CharacterKey character, TimeZoneInfo zone, DateTimeOffset now, int? days,
        MarketLookup? market = null, MarketScope? scope = null)
    {
        var list = revisions.ToArray();
        DateTimeOffset start;
        if (days is null)
        {
            var mine = LedgerViews.Current(list).Where(e => e.Character.Equals(character)).ToArray();
            start = mine.Length == 0 ? now : mine.Min(e => e.At);
        }
        else
        {
            var today = TimeZoneInfo.ConvertTime(now, zone).Date;
            var local = DateTime.SpecifyKind(today.AddDays(-(Math.Max(days.Value, 1) - 1)), DateTimeKind.Unspecified);
            // Sweep F5 (2026-12-12): where local midnight happens twice, the day starts at the first one (the larger offset).
            start = new DateTimeOffset(local, zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local));
        }

        var result = Compute(list, character, start, null, null, market, scope);
        return result with { Days = days is null ? null : Math.Max(days.Value, 1) };
    }

    /// <summary>The profit of sales inside a range, with lots built from the whole ledger.</summary>
    /// <param name="revisions">Every revision.</param>
    /// <param name="character">Whose ledger.</param>
    /// <param name="from">First sale instant counted (UTC), or null for no lower bound.</param>
    /// <param name="to">First sale instant not counted (UTC), or null for no upper bound.</param>
    /// <param name="venue">Count only sales at this venue, or null for all; lots are never filtered.</param>
    /// <param name="market">
    /// Read-only market lookup used only to value unpriced materials (value figures); nothing is written and no clock is read here.
    /// Null leaves every unpriced material unvalued, so the value figures equal the gil figures.
    /// </param>
    /// <param name="scope">The market scope; defaults to the character's home world, as the per-craft view does.</param>
    /// <returns>The result.</returns>
    public static CraftedProfitResult Compute(
        IEnumerable<LedgerEntry> revisions, CharacterKey character, DateTimeOffset? from, DateTimeOffset? to, LedgerVenue? venue = null,
        MarketLookup? market = null, MarketScope? scope = null)
    {
        var list = revisions.ToArray();
        var mine = LedgerViews.Current(list).Where(e => e.Character.Equals(character)).ToArray();
        var tally = Tally(Match(list, mine, character, market, scope), from, to, venue);

        var together = mine
            .Where(e => e.Kind == LedgerKind.Sale && e.ItemId is null && InPeriod(e, from, to, venue))
            .ToArray();
        var togetherRevenue = Saturating.Sum(together.Where(e => e.GilDelta is not null).Select(e => e.GilDelta!.Value));
        var spend = Saturating.Sum(mine
            .Where(e => e.Kind == LedgerKind.Purchase && e.GilDelta is not null
                && (from is null || e.At >= from) && (to is null || e.At < to)
                && (venue is null || e.Venue == venue))
            .Select(e => Saturating.Neg(e.GilDelta!.Value)));

        var rows = Rows(tally.Acc);
        var totalRevenue = Saturating.Sum(rows.Select(r => r.Revenue));
        var totalCost = Saturating.Sum(rows.Select(r => r.MaterialCost));
        var atLeast = rows.Any(r => r.CostIsAtLeast);
        var totalValueCost = Saturating.Sum(rows.Select(r => r.ValueMaterialCost));
        var valueAtLeast = rows.Any(r => r.ValueCostIsAtLeast);
        return new CraftedProfitResult(
            from ?? (mine.Length == 0 ? DateTimeOffset.MinValue : mine.Min(e => e.At)),
            null,
            Saturating.SumInt(rows.Select(r => r.Units)),
            totalRevenue,
            totalCost,
            Saturating.Add(totalRevenue, Saturating.Neg(totalCost)),
            MarginOf(totalRevenue, Saturating.Sub(totalRevenue, totalCost)),
            atLeast,
            atLeast,
            rows,
            tally.UnknownUnits,
            tally.UnknownRevenue,
            tally.UnknownSales,
            together.Length,
            togetherRevenue,
            tally.Unusable,
            Saturating.Add(tally.GeneralRevenue, togetherRevenue),
            spend,
            totalValueCost,
            Saturating.Add(totalRevenue, Saturating.Neg(totalValueCost)),
            MarginOf(totalRevenue, Saturating.Sub(totalRevenue, totalValueCost)),
            valueAtLeast,
            valueAtLeast,
            rows.Sum(r => r.UnvaluedMaterialCount));
    }

    /// <summary>
    /// The gil crafted profit (<see cref="CraftedProfitResult.Profit"/>) of each of several sale windows, with the lots built
    /// ONCE from the whole ledger (sweep F4, 2026-12-12): equal, window by window, to one <see cref="Compute"/> per window
    /// with no venue and no market lookup, at the cost of one pass over the ledger.
    /// </summary>
    /// <param name="revisions">Every revision.</param>
    /// <param name="character">Whose ledger.</param>
    /// <param name="windows">The windows (first instant counted, first instant not counted), in time order and not overlapping.</param>
    /// <returns>One profit per window, in the same order.</returns>
    internal static long[] ProfitSeries(
        IEnumerable<LedgerEntry> revisions, CharacterKey character, IReadOnlyList<(DateTimeOffset From, DateTimeOffset To)> windows)
    {
        var list = revisions.ToArray();
        var mine = LedgerViews.Current(list).Where(e => e.Character.Equals(character)).ToArray();
        var sales = Match(list, mine, character, null, null);
        var profits = new long[windows.Count];
        var first = 0;
        for (var w = 0; w < windows.Count; w++)
        {
            var (from, to) = windows[w];
            while (first < sales.Count && sales[first].Sale.At < from)
            {
                first++;
            }

            var end = first;
            while (end < sales.Count && sales[end].Sale.At < to)
            {
                end++;
            }

            if (end > first)
            {
                var rows = Rows(Tally(sales.GetRange(first, end - first), from, to, null).Acc);
                profits[w] = Saturating.Add(Saturating.Sum(rows.Select(r => r.Revenue)), Saturating.Neg(Saturating.Sum(rows.Select(r => r.MaterialCost))));
            }

            first = end;
        }

        return profits;
    }

    /// <summary>
    /// Builds every lot from the whole ledger and matches every item sale to them, first in first out per item and quality,
    /// in time order. A craft session's materials use up units at the session's time (after that instant's lots, before
    /// that instant's sales), so a crafted lot a later craft ate cannot be sold again (sweep F3, 2026-12-12).
    /// </summary>
    private static List<MatchedSale> Match(LedgerEntry[] list, LedgerEntry[] mine, CharacterKey character, MarketLookup? market, MarketScope? scope)
    {
        var events = new List<Event>();

        var crafts = LedgerViews.PerCraft(list, new LedgerViewQuery(character, TimeZoneInfo.Utc, NewestFirst: false));
        var marketScope = scope ?? new MarketScope(ScopeKind.World, character.HomeWorld);
        foreach (var s in crafts.Sessions)
        {
            // Every session eats its materials, a failed one included (nothing came out, but they are gone).
            foreach (var m in s.Materials.Where(m => m.Quantity > 0))
            {
                events.Add(new Event(s.At, RankUse, s.Key, null, null, m));
            }

            if (s.Failed)
            {
                continue;
            }

            var costed = s.Products.Count == 1;
            long marketValued = 0;
            var unvalued = 0;
            if (costed)
            {
                var day = DateOnly.FromDateTime(s.At.UtcDateTime);
                foreach (var m in s.Unpriced)
                {
                    var figures = market?.DayFor(marketScope, m.ItemId, m.Quality, day);
                    if (figures is null)
                    {
                        unvalued++;
                    }
                    else
                    {
                        marketValued = Saturating.Add(marketValued, Saturating.Mul(figures.Median, m.Quantity));
                    }
                }
            }

            foreach (var p in s.Products.Where(p => p.Quantity > 0))
            {
                events.Add(new Event(s.At, RankLot, s.Key, new Lot(
                    p.ItemId, p.Quality, true, p.Quantity, costed ? s.MaterialCost : 0, !costed || s.CostIsAtLeast,
                    costed ? Saturating.Add(s.MaterialCost, marketValued) : 0, !costed || unvalued > 0, unvalued), null, null));
            }
        }

        foreach (var e in mine.Where(e => e.Kind == LedgerKind.Purchase && e.ItemId is not null && e.Quantity > 0))
        {
            long? total = e.GilDelta is not null
                ? Saturating.Neg(e.GilDelta.Value)
                : e.UnitPrice is not null ? Saturating.Add(Saturating.Mul(e.UnitPrice.Value, e.Quantity), e.Tax ?? 0) : null;
            events.Add(new Event(e.At, RankLot, e.Id, new Lot(
                e.ItemId!.Value, e.Quality ?? Quality.Nq, false, e.Quantity, total ?? 0, total is null,
                total ?? 0, total is null, 0), null, null));
        }

        foreach (var e in mine.Where(e => e.Kind == LedgerKind.Sale && e.ItemId is not null))
        {
            events.Add(new Event(e.At, RankSale, e.Id, null, e, null));
        }

        var queues = new Dictionary<(uint Item, Quality Quality), List<Lot>>();
        var matched = new List<MatchedSale>();
        foreach (var ev in events.OrderBy(x => x.At).ThenBy(x => x.Rank).ThenBy(x => x.Tie))
        {
            if (ev.Lot is { } lot)
            {
                if (!queues.TryGetValue((lot.Item, lot.Quality), out var q))
                {
                    queues[(lot.Item, lot.Quality)] = q = new List<Lot>();
                }

                q.Add(lot);
                continue;
            }

            if (ev.Use is { } use)
            {
                // Units eaten by a craft: taken from the oldest lots, with no revenue anywhere. Eating more than is held empties
                // the queue and counts nothing more.
                if (queues.TryGetValue((use.ItemId, use.Quality), out var eaten))
                {
                    var left = use.Quantity;
                    while (left > 0 && eaten.Count > 0)
                    {
                        var head = eaten[0];
                        var take = Math.Min(left, head.Remaining);
                        head.Remaining -= take;
                        left -= take;
                        if (head.Remaining == 0)
                        {
                            eaten.RemoveAt(0);
                        }
                    }
                }

                continue;
            }

            var sale = ev.Sale!;
            if (sale.Quantity <= 0)
            {
                matched.Add(new MatchedSale(sale, default, Array.Empty<Piece>()));
                continue;
            }

            var key = (sale.ItemId!.Value, sale.Quality ?? Quality.Nq);
            var pieces = new List<Piece>();
            var need = sale.Quantity;
            if (queues.TryGetValue(key, out var queue))
            {
                while (need > 0 && queue.Count > 0)
                {
                    var head = queue[0];
                    var take = Math.Min(need, head.Remaining);
                    var before = head.Qty - head.Remaining;
                    var cost = Saturating.Sub(Saturating.ScaledDiv(head.Total, before + take, head.Qty), Saturating.ScaledDiv(head.Total, before, head.Qty));
                    var valueCost = Saturating.Sub(Saturating.ScaledDiv(head.ValueTotal, before + take, head.Qty), Saturating.ScaledDiv(head.ValueTotal, before, head.Qty));
                    head.Remaining -= take;
                    need -= take;
                    pieces.Add(new Piece(head.Crafted, take, cost, head.AtLeast, valueCost, head.ValueAtLeast, head));
                    if (head.Remaining == 0)
                    {
                        queue.RemoveAt(0);
                    }
                }
            }

            if (need > 0)
            {
                pieces.Add(new Piece(null, need, 0, false, 0, false, null));
            }

            matched.Add(new MatchedSale(sale, key, pieces));
        }

        return matched;
    }

    /// <summary>Counts the matched sales inside the period (and venue): the crafted pieces per item and the general pot.</summary>
    private static TallyResult Tally(IEnumerable<MatchedSale> sales, DateTimeOffset? from, DateTimeOffset? to, LedgerVenue? venue)
    {
        var acc = new Dictionary<(uint Item, Quality Quality), Acc>();
        var unvaluedCounted = new HashSet<Lot>();
        long generalRevenue = 0;
        long unknownRevenue = 0;
        var unknownUnits = 0;
        var unknownSales = 0;
        var unusable = 0;
        foreach (var (sale, key, pieces) in sales)
        {
            if (!InPeriod(sale, from, to, venue))
            {
                continue;
            }

            if (sale.Quantity <= 0 || sale.GilDelta is null)
            {
                unusable++;
                continue;
            }

            var gil = sale.GilDelta.Value;
            var done = 0;
            var hasUnknown = false;
            foreach (var p in pieces)
            {
                var revenue = Saturating.Sub(Saturating.ScaledDiv(gil, done + p.Units, sale.Quantity), Saturating.ScaledDiv(gil, done, sale.Quantity));
                done += p.Units;
                if (p.Crafted == true)
                {
                    acc.TryGetValue(key, out var a);
                    // A lot's unvalued lines are counted once, by the first of its units counted in the period.
                    var newlyUnvalued = p.Source is { } source && unvaluedCounted.Add(source) ? source.Unvalued : 0;
                    acc[key] = new Acc(
                        Saturating.AddInt(a.Units, p.Units), Saturating.Add(a.Revenue, revenue), Saturating.Add(a.Cost, p.Cost), a.AtLeast || p.AtLeast,
                        Saturating.Add(a.ValueCost, p.ValueCost), a.ValueAtLeast || p.ValueAtLeast, Saturating.AddInt(a.Unvalued, newlyUnvalued));
                    continue;
                }

                generalRevenue = Saturating.Add(generalRevenue, revenue);
                if (p.Crafted is null)
                {
                    hasUnknown = true;
                    unknownUnits = Saturating.AddInt(unknownUnits, p.Units);
                    unknownRevenue = Saturating.Add(unknownRevenue, revenue);
                }
            }

            unknownSales += hasUnknown ? 1 : 0;
        }

        return new TallyResult(acc, generalRevenue, unknownRevenue, unknownUnits, unknownSales, unusable);
    }

    /// <summary>One row per crafted item and quality, most profitable first.</summary>
    private static CraftedItemRow[] Rows(Dictionary<(uint Item, Quality Quality), Acc> acc) =>
        acc
            .OrderByDescending(kv => Saturating.Sub(kv.Value.Revenue, kv.Value.Cost))
            .ThenBy(kv => kv.Key.Item)
            .ThenBy(kv => kv.Key.Quality)
            .Select(kv => new CraftedItemRow(
                kv.Key.Item,
                kv.Key.Quality,
                kv.Value.Units,
                kv.Value.Revenue,
                kv.Value.Cost,
                Saturating.Sub(kv.Value.Revenue, kv.Value.Cost),
                kv.Value.Units > 0 ? RoundDiv(Saturating.Sub(kv.Value.Revenue, kv.Value.Cost), kv.Value.Units) : null,
                kv.Value.AtLeast,
                MarginOf(kv.Value.Revenue, Saturating.Sub(kv.Value.Revenue, kv.Value.Cost)),
                kv.Value.ValueCost,
                Saturating.Sub(kv.Value.Revenue, kv.Value.ValueCost),
                MarginOf(kv.Value.Revenue, Saturating.Sub(kv.Value.Revenue, kv.Value.ValueCost)),
                kv.Value.ValueAtLeast,
                kv.Value.Unvalued))
            .ToArray();

    private static decimal? MarginOf(long revenue, long profit) =>
        revenue != 0 ? Math.Round((decimal)profit / revenue, 4, MidpointRounding.AwayFromZero) : null;

    private static bool InPeriod(LedgerEntry e, DateTimeOffset? from, DateTimeOffset? to, LedgerVenue? venue) =>
        (from is null || e.At >= from) && (to is null || e.At < to) && (venue is null || e.Venue == venue);

    private static long RoundDiv(long total, long units) =>
        (long)Math.Round((decimal)total / units, MidpointRounding.AwayFromZero);

    // At one instant: lots are held first, then craft materials are eaten, then sales are matched.
    private const int RankLot = 0;
    private const int RankUse = 1;
    private const int RankSale = 2;

    private sealed record Event(DateTimeOffset At, int Rank, Guid Tie, Lot? Lot, LedgerEntry? Sale, ItemLine? Use);

    private sealed record MatchedSale(LedgerEntry Sale, (uint Item, Quality Quality) Key, IReadOnlyList<Piece> Pieces);

    private sealed record TallyResult(
        Dictionary<(uint Item, Quality Quality), Acc> Acc, long GeneralRevenue, long UnknownRevenue, int UnknownUnits, int UnknownSales, int Unusable);

    private sealed class Lot
    {
        public Lot(uint item, Quality quality, bool crafted, int qty, long total, bool atLeast, long valueTotal, bool valueAtLeast, int unvalued)
        {
            ValueTotal = valueTotal;
            ValueAtLeast = valueAtLeast;
            Unvalued = unvalued;
            Item = item;
            Quality = quality;
            Crafted = crafted;
            Qty = qty;
            Remaining = qty;
            Total = total;
            AtLeast = atLeast;
        }

        public uint Item { get; }

        public Quality Quality { get; }

        public bool Crafted { get; }

        public int Qty { get; }

        public int Remaining { get; set; }

        public long Total { get; }

        public bool AtLeast { get; }

        public long ValueTotal { get; }

        public bool ValueAtLeast { get; }

        public int Unvalued { get; }
    }

    private readonly record struct Piece(bool? Crafted, int Units, long Cost, bool AtLeast, long ValueCost, bool ValueAtLeast, Lot? Source);

    private readonly record struct Acc(int Units, long Revenue, long Cost, bool AtLeast, long ValueCost, bool ValueAtLeast, int Unvalued);
}
