using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>What every view is asked: whose ledger, which range, which zone, which venue.</summary>
/// <param name="Character">The ledger's owner; other characters' entries are ignored.</param>
/// <param name="Zone">The zone that decides which day an entry belongs to.</param>
/// <param name="From">First instant included (UTC), or null for no lower bound.</param>
/// <param name="To">First instant excluded (UTC), or null for no upper bound.</param>
/// <param name="Venue">Keep only this venue, or null for all.</param>
/// <param name="NewestFirst">Newest first when true.</param>
/// <param name="Market">The market lookup, or null for no market columns.</param>
/// <param name="MarketScope">The scope to look prices up in; null means the character's home world.</param>
public sealed record LedgerViewQuery(
    CharacterKey Character,
    TimeZoneInfo Zone,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    LedgerVenue? Venue = null,
    bool NewestFirst = true,
    MarketLookup? Market = null,
    MarketScope? MarketScope = null);

/// <summary>One local day of the per-day view.</summary>
/// <param name="Day">The local calendar day.</param>
/// <param name="Spent">Gil spent, as a positive amount.</param>
/// <param name="Made">Gil made.</param>
/// <param name="Net">Made minus spent.</param>
/// <param name="OtherNet">Net of the other gil changes (no item attached), already inside the totals.</param>
/// <param name="OtherByLabel">Signed gil of the other changes, per label.</param>
/// <param name="EntryCount">Entries that day.</param>
/// <param name="InferredCount">Inferred entries that day.</param>
/// <param name="InferredGil">Gil moved by inferred entries (absolute values).</param>
/// <param name="MissingGilCount">Entries that should have a gil value and have none.</param>
/// <param name="Adjusted">Net of the untracked-change adjustments that day; never part of the totals.</param>
public sealed record DayRow(
    DateOnly Day,
    long Spent,
    long Made,
    long Net,
    long OtherNet,
    IReadOnlyDictionary<GilLabel, long> OtherByLabel,
    int EntryCount,
    int InferredCount,
    long InferredGil,
    int MissingGilCount,
    long Adjusted = 0);

/// <summary>Pure views over ledger entries.</summary>
public static class LedgerViews
{
    /// <summary>Each entry's current state: its highest revision, tombstones dropped.</summary>
    /// <param name="revisions">Every revision.</param>
    /// <returns>The current, live entries.</returns>
    public static IReadOnlyList<LedgerEntry> Current(IEnumerable<LedgerEntry> revisions) =>
        revisions
            .GroupBy(r => r.Id)
            .Select(LedgerRevisions.Latest)
            .Where(r => !r.Deleted)
            .ToArray();

    /// <summary>One row per local day.</summary>
    /// <param name="revisions">Every revision.</param>
    /// <param name="query">What to show.</param>
    /// <returns>The day rows.</returns>
    public static IReadOnlyList<DayRow> PerDay(IEnumerable<LedgerEntry> revisions, LedgerViewQuery query)
    {
        var rows = Selected(revisions, query)
            .GroupBy(e => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(e.At, query.Zone).DateTime))
            .Select(g => DayOf(g.Key, g.ToArray()));
        return (query.NewestFirst ? rows.OrderByDescending(r => r.Day) : rows.OrderBy(r => r.Day)).ToArray();
    }

    /// <summary>The current entries of the query's character, inside its range and venue.</summary>
    private static IEnumerable<LedgerEntry> Selected(IEnumerable<LedgerEntry> revisions, LedgerViewQuery query, bool craftsIgnoreVenue = false) =>
        Current(revisions).Where(e =>
            e.Character.Equals(query.Character)
            && (query.From is null || e.At >= query.From)
            && (query.To is null || e.At < query.To)
            && (query.Venue is null || e.Venue == query.Venue || (craftsIgnoreVenue && e.Kind == LedgerKind.Craft)));

    private static DayRow DayOf(DateOnly day, IReadOnlyList<LedgerEntry> entries)
    {
        // An adjustment is gil the plugin could not explain: it corrects balances but is never made, spent, net or other. A transfer
        // is gil moved between the player and a retainer: it is listed and counted, but is not made, spent, net, other, inferred or missing.
        var listed = entries.Count;
        var adjustments = entries.Where(e => e.Kind == LedgerKind.Adjustment).ToArray();
        entries = entries.Where(e => LedgerKinds.CountsAsMadeOrSpent(e.Kind)).ToArray();
        var known = entries.Where(e => e.GilDelta is not null).ToArray();
        var spent = Saturating.Sum(known.Where(e => e.GilDelta < 0).Select(e => Saturating.Neg(e.GilDelta!.Value)));
        var made = Saturating.Sum(known.Where(e => e.GilDelta > 0).Select(e => e.GilDelta!.Value));
        var other = known
            .Where(IsOther)
            .GroupBy(e => e.Label ?? GilLabel.Other)
            .ToDictionary(g => g.Key, g => Saturating.Sum(g.Select(e => e.GilDelta!.Value)));
        var inferred = entries.Where(e => e.Confidence == Confidence.Inferred).ToArray();
        return new DayRow(
            day,
            spent,
            made,
            Saturating.Add(made, Saturating.Neg(spent)),
            Saturating.Sum(other.Values),
            other,
            listed,
            inferred.Length,
            Saturating.Sum(inferred.Where(e => e.GilDelta is not null).Select(e => Saturating.Abs(e.GilDelta!.Value))),
            entries.Count(e => e.GilDelta is null && e.Kind != LedgerKind.Craft),
            Saturating.Sum(adjustments.Where(e => e.GilDelta is not null).Select(e => e.GilDelta!.Value)));
    }

    /// <summary>The per-item view. A venue filter does not apply to crafts, which have no venue, so the crafted column survives it.</summary>
    /// <param name="revisions">Every revision.</param>
    /// <param name="query">What to show.</param>
    /// <returns>The rows.</returns>
    public static ItemsView PerItem(IEnumerable<LedgerEntry> revisions, LedgerViewQuery query)
    {
        var entries = Selected(revisions, query, craftsIgnoreVenue: true).OrderBy(e => e.At).ThenBy(e => e.Id).ToArray();
        var scope = query.MarketScope ?? new MarketScope(ScopeKind.World, query.Character.HomeWorld);
        var crafted = CraftedProfit.Compute(revisions, query.Character, query.From, query.To, query.Venue).Items
            .ToDictionary(c => (c.ItemId, c.Quality));
        var rows = entries
            .Where(e => e.ItemId is not null && e.Kind is LedgerKind.Purchase or LedgerKind.Sale or LedgerKind.Craft)
            .GroupBy(e => (Item: e.ItemId!.Value, Quality: e.Quality ?? Quality.Nq))
            .OrderBy(g => g.Key.Item)
            .ThenBy(g => g.Key.Quality)
            .Select(g => ItemRowOf(g.Key.Item, g.Key.Quality, g.ToArray(), query.Market, scope, crafted.GetValueOrDefault((g.Key.Item, g.Key.Quality))))
            .ToArray();
        var together = entries
            .Where(e => e.ItemId is null && e.Kind is LedgerKind.Purchase or LedgerKind.Sale)
            .Select(e => new TogetherRow(e.Id, e.Kind, e.At, e.GilDelta, e.Components, e.Confidence == Confidence.Inferred, e.Notes.Contains(LedgerNote.UnseenPlay)))
            .ToArray();
        return new ItemsView(rows, together);
    }

    /// <summary>
    /// The per-craft view. Material cost values each consumed line at the character's quantity-weighted average
    /// purchase price (every venue, whatever the venue filter) up to the craft's time. The venue filter does not
    /// apply: a craft has no venue.
    /// </summary>
    /// <param name="revisions">Every revision.</param>
    /// <param name="query">What to show.</param>
    /// <returns>The sessions and product aggregates.</returns>
    public static CraftsView PerCraft(IEnumerable<LedgerEntry> revisions, LedgerViewQuery query)
    {
        var mine = Current(revisions).Where(e => e.Character.Equals(query.Character)).ToArray();
        var purchases = mine
            .Where(e => e.Kind == LedgerKind.Purchase && e.ItemId is not null && e.Quantity > 0 && e.GilDelta is not null)
            .ToArray();
        var sales = mine.Where(e => e.Kind == LedgerKind.Sale && e.ItemId is not null).ToArray();
        var scope = query.MarketScope ?? new MarketScope(ScopeKind.World, query.Character.HomeWorld);
        var sessions = mine
            .Where(e => e.Kind == LedgerKind.Craft
                && (query.From is null || e.At >= query.From)
                && (query.To is null || e.At < query.To))
            .GroupBy(e => e.GroupId ?? e.Id)
            .Select(g => SessionOf(g.Key, g.OrderBy(e => e.At).ToArray(), purchases, sales, query.Market, scope, query.From, query.To))
            .ToArray();
        var ordered = (query.NewestFirst ? sessions.OrderByDescending(s => s.At) : sessions.OrderBy(s => s.At)).ToArray();
        var products = sessions
            .SelectMany(s => s.Products.Select(p => (Product: p, Session: s)))
            .GroupBy(x => (x.Product.ItemId, x.Product.Quality))
            .OrderBy(g => g.Key.ItemId)
            .ThenBy(g => g.Key.Quality)
            .Select(g =>
            {
                var single = g.Where(x => !x.Session.MultiProduct).ToArray();
                var cost = Saturating.Sum(single.Select(x => x.Session.MaterialCost));
                var units = Saturating.SumInt(single.Select(x => x.Product.Quantity));
                return new CraftProductRow(
                    g.Key.ItemId,
                    g.Key.Quality,
                    Saturating.SumInt(g.Select(x => x.Product.Quantity)),
                    units,
                    cost,
                    single.Any(x => x.Session.CostIsAtLeast),
                    units > 0 ? RoundDiv(cost, units) : null);
            })
            .ToArray();
        return new CraftsView(ordered, products);
    }

    private static CraftSessionRow SessionOf(
        Guid key,
        IReadOnlyList<LedgerEntry> crafts,
        IReadOnlyList<LedgerEntry> purchases,
        IReadOnlyList<LedgerEntry> sales,
        MarketLookup? market,
        MarketScope scope,
        DateTimeOffset? from,
        DateTimeOffset? to)
    {
        var at = crafts[0].At;
        var products = crafts
            .Where(c => c.ItemId is not null)
            .Select(c => new ItemLine(c.ItemId!.Value, c.Quality ?? Quality.Nq, c.Quantity))
            .ToArray();
        var materials = crafts
            .SelectMany(c => c.Components)
            .GroupBy(c => (c.ItemId, c.Quality))
            .Select(g => new ItemLine(g.Key.ItemId, g.Key.Quality, Saturating.SumInt(g.Select(c => c.Quantity))))
            .ToArray();
        long cost = 0;
        var unpriced = new List<ItemLine>();
        foreach (var m in materials)
        {
            var pool = purchases
                .Where(p => p.ItemId == m.ItemId && (p.Quality ?? Quality.Nq) == m.Quality && p.At <= at)
                .ToArray();
            var units = pool.Sum(p => (long)p.Quantity);
            if (units == 0)
            {
                unpriced.Add(m);
                continue;
            }

            cost = Saturating.Add(cost, RoundDiv(Saturating.Mul(Saturating.Sum(pool.Select(p => Saturating.Neg(p.GilDelta!.Value))), m.Quantity), units));
        }

        var single = products.Length == 1 && products[0].Quantity > 0 ? products[0] : null;
        long? perUnit = single is null ? null : RoundDiv(cost, single.Quantity);
        long? avgSale = single is null ? null : AverageNet(sales, single.ItemId, single.Quality, from, to);
        return new CraftSessionRow(
            key,
            at,
            crafts.Select(c => c.Id).ToArray(),
            products,
            materials,
            cost,
            unpriced,
            unpriced.Count > 0,
            products.Length == 0,
            products.Length > 1,
            perUnit,
            avgSale,
            perUnit is not null && avgSale is not null ? Saturating.Sub(avgSale.Value, perUnit.Value) : null,
            MarketValueMargin(products, at, cost, market, scope));
    }

    private static long? MarketValueMargin(
        IReadOnlyList<ItemLine> products, DateTimeOffset at, long cost, MarketLookup? market, MarketScope scope)
    {
        if (market is null || products.Count == 0)
        {
            return null;
        }

        long value = 0;
        var day = DateOnly.FromDateTime(at.UtcDateTime);
        foreach (var p in products)
        {
            var figures = market.DayFor(scope, p.ItemId, p.Quality, day);
            if (figures is null)
            {
                return null;
            }

            value = Saturating.Add(value, Saturating.Mul(figures.Median, p.Quantity));
        }

        return Saturating.Sub(value, cost);
    }

    /// <remarks>
    /// Only sales inside the view's range count. The average is per unit of the item and quality over every sale in that range,
    /// so units the character bought and resold are mixed in with crafted ones; bought and crafted units are not separated.
    /// </remarks>
    private static long? AverageNet(
        IEnumerable<LedgerEntry> sales, uint item, Quality quality, DateTimeOffset? from, DateTimeOffset? to)
    {
        var sold = sales
            .Where(s => (from is null || s.At >= from) && (to is null || s.At < to))
            .Where(s => s.ItemId == item && (s.Quality ?? Quality.Nq) == quality && s.Quantity > 0 && s.GilDelta is not null)
            .ToArray();
        var units = sold.Sum(s => (long)s.Quantity);
        return units > 0 ? RoundDiv(Saturating.Sum(sold.Select(s => s.GilDelta!.Value)), units) : null;
    }

    private static ItemRow ItemRowOf(
        uint item, Quality quality, IReadOnlyList<LedgerEntry> entries, MarketLookup? market, MarketScope scope, CraftedItemRow? crafted)
    {
        var bought = entries.Where(e => e.Kind == LedgerKind.Purchase).ToArray();
        var sold = entries.Where(e => e.Kind == LedgerKind.Sale).ToArray();
        var boughtKnown = bought.Where(e => e.GilDelta is not null && e.Quantity > 0).ToArray();
        var soldKnown = sold.Where(e => e.GilDelta is not null && e.Quantity > 0).ToArray();
        var spent = Saturating.Sum(bought.Where(e => e.GilDelta is not null).Select(e => Saturating.Neg(e.GilDelta!.Value)));
        var made = Saturating.Sum(sold.Where(e => e.GilDelta is not null).Select(e => e.GilDelta!.Value));
        var trades = bought.Concat(sold).ToArray();
        var lines = trades.OrderBy(e => e.At).ThenBy(e => e.Id).Select(e => LineOf(e, item, quality, market, scope)).ToArray();
        var withData = lines.Where(l => l.VsMarket is not null).ToArray();
        var inferred = entries.Where(e => e.Confidence == Confidence.Inferred).ToArray();
        var boughtUnits = boughtKnown.Sum(e => (long)e.Quantity);
        var soldUnits = soldKnown.Sum(e => (long)e.Quantity);
        return new ItemRow(
            item,
            quality,
            Saturating.SumInt(bought.Select(e => e.Quantity)),
            spent,
            Saturating.SumInt(sold.Select(e => e.Quantity)),
            made,
            Saturating.SumInt(entries.Where(e => e.Kind == LedgerKind.Craft).Select(e => e.Quantity)),
            boughtUnits > 0 ? RoundDiv(Saturating.Sum(boughtKnown.Select(e => Saturating.Neg(e.GilDelta!.Value))), boughtUnits) : null,
            soldUnits > 0 ? RoundDiv(Saturating.Sum(soldKnown.Select(e => e.GilDelta!.Value)), soldUnits) : null,
            Saturating.Add(made, Saturating.Neg(spent)),
            trades.Count(e => e.GilDelta is null),
            inferred.Length,
            Saturating.Sum(inferred.Where(e => e.GilDelta is not null).Select(e => Saturating.Abs(e.GilDelta!.Value))),
            withData.Length > 0 ? Saturating.Sum(withData.Select(l => l.VsMarket!.Value)) : null,
            withData.Length,
            market is null ? 0 : lines.Count(l => l.UnitPrice is not null),
            crafted?.Units ?? 0,
            crafted?.MaterialCost ?? 0,
            crafted?.CostIsAtLeast ?? false,
            crafted?.Profit ?? 0,
            lines);
    }

    private static ItemEntryLine LineOf(LedgerEntry e, uint item, Quality quality, MarketLookup? market, MarketScope scope)
    {
        long? price = e.UnitPrice
            ?? (e.Kind == LedgerKind.Sale && e.Quantity > 0 && e.GilDelta is not null ? RoundDiv(e.GilDelta.Value, e.Quantity) : null);
        DayValue? figures = null;
        long? vs = null;
        if (market is not null && price is not null)
        {
            figures = market.DayFor(scope, item, quality, DateOnly.FromDateTime(e.At.UtcDateTime));
            if (figures is not null)
            {
                vs = e.Kind == LedgerKind.Purchase
                    ? Saturating.Mul(Saturating.Add(figures.Median, Saturating.Neg(price.Value)), e.Quantity)
                    : Saturating.Mul(Saturating.Add(price.Value, Saturating.Neg(figures.Median)), e.Quantity);
            }
        }

        return new ItemEntryLine(e.Id, e.At, e.Kind, e.Quantity, price, figures, vs);
    }

    private static long RoundDiv(long total, long units) =>
        (long)Math.Round((decimal)total / units, MidpointRounding.AwayFromZero);

    private static bool IsOther(LedgerEntry e) =>
        e.Kind == LedgerKind.GilChange || (e.Kind == LedgerKind.Manual && e.ItemId is null);
}

/// <summary>One dated purchase or sale inside a per-item row.</summary>
/// <param name="Id">The entry.</param>
/// <param name="At">When it happened (UTC).</param>
/// <param name="Kind">Purchase or Sale.</param>
/// <param name="Quantity">How many.</param>
/// <param name="UnitPrice">The unit price used for the comparison, or null when there is none.</param>
/// <param name="Market">The market figures for that UTC day, or null for no market data.</param>
/// <param name="VsMarket">Gil better than the market median that day (positive: good for the player), or null.</param>
public sealed record ItemEntryLine(
    Guid Id,
    DateTimeOffset At,
    LedgerKind Kind,
    int Quantity,
    long? UnitPrice,
    DayValue? Market,
    long? VsMarket);

/// <summary>One item and quality of the per-item view.</summary>
/// <param name="ItemId">The base item id.</param>
/// <param name="Quality">NQ or HQ.</param>
/// <param name="BoughtUnits">Units bought, every venue.</param>
/// <param name="Spent">Gil spent on purchases with a known gil value.</param>
/// <param name="SoldUnits">Units sold.</param>
/// <param name="Made">Gil made by sales with a known gil value.</param>
/// <param name="CraftedUnits">Units crafted.</param>
/// <param name="AvgBuyPrice">Spent per unit over the purchases with a known gil value, or null.</param>
/// <param name="AvgSalePrice">Net gil per unit over the sales with a known gil value, or null.</param>
/// <param name="Profit">Made minus spent.</param>
/// <param name="MissingGilCount">Purchases and sales with no gil value.</param>
/// <param name="InferredCount">Inferred entries in the row.</param>
/// <param name="InferredGil">Gil moved by inferred entries (absolute values).</param>
/// <param name="VsMarket">Sum of the entries' versus-market gil, or null when no entry has market data.</param>
/// <param name="MarketDataEntries">Entries with both a price and market data.</param>
/// <param name="MarketPricedEntries">Entries with a price (only counted when a market lookup was given).</param>
/// <param name="CraftedUnitsSold">Units sold in the range that came from the player's own crafts (first-in first-out lots over the whole ledger).</param>
/// <param name="CraftedMaterialCost">Material cost of those units.</param>
/// <param name="CraftedCostIsAtLeast">True when a lot behind them has an unpriced material: the cost is at least that, the profit at most.</param>
/// <param name="ProfitAfterMaterials">What those units fetched minus their material cost.</param>
/// <param name="Entries">The purchases and sales, oldest first.</param>
public sealed record ItemRow(
    uint ItemId,
    Quality Quality,
    int BoughtUnits,
    long Spent,
    int SoldUnits,
    long Made,
    int CraftedUnits,
    long? AvgBuyPrice,
    long? AvgSalePrice,
    long Profit,
    int MissingGilCount,
    int InferredCount,
    long InferredGil,
    long? VsMarket,
    int MarketDataEntries,
    int MarketPricedEntries,
    int CraftedUnitsSold,
    long CraftedMaterialCost,
    bool CraftedCostIsAtLeast,
    long ProfitAfterMaterials,
    IReadOnlyList<ItemEntryLine> Entries);

/// <summary>A purchase or sale of several items at once, whose gil cannot be split per item.</summary>
/// <param name="EntryId">The entry.</param>
/// <param name="Kind">Purchase or Sale.</param>
/// <param name="At">When it happened (UTC).</param>
/// <param name="GilDelta">The one gil total, or null.</param>
/// <param name="Items">The items together.</param>
/// <param name="Inferred">True when the entry is inferred.</param>
/// <param name="Unseen">True for a sale counted from play this computer did not see: it has no items to list (2026-12-28).</param>
public sealed record TogetherRow(
    Guid EntryId,
    LedgerKind Kind,
    DateTimeOffset At,
    long? GilDelta,
    IReadOnlyList<ItemLine> Items,
    bool Inferred,
    bool Unseen = false);

/// <summary>The per-item view.</summary>
/// <param name="Rows">One row per item and quality.</param>
/// <param name="Together">The multi-item purchases and sales.</param>
public sealed record ItemsView(IReadOnlyList<ItemRow> Rows, IReadOnlyList<TogetherRow> Together);

/// <summary>One crafting session.</summary>
/// <param name="Key">The session's group id, or the entry's id when it has no group.</param>
/// <param name="At">When the session started (UTC).</param>
/// <param name="EntryIds">The craft entries of the session.</param>
/// <param name="Products">What came out.</param>
/// <param name="Materials">What went in.</param>
/// <param name="MaterialCost">Gil value of the priced materials.</param>
/// <param name="Unpriced">Materials with no purchase history; not in the cost.</param>
/// <param name="CostIsAtLeast">True when some material is unpriced, so the cost is a lower bound.</param>
/// <param name="Failed">True when nothing came out.</param>
/// <param name="MultiProduct">True when more than one product came out.</param>
/// <param name="CostPerUnit">Cost per product unit (single-product sessions only).</param>
/// <param name="AvgSalePrice">The product's average net sale price in this ledger (single product only).</param>
/// <param name="EstimatedMarginPerUnit">Average sale price minus cost per unit: an estimate.</param>
/// <param name="MarketValueMargin">Product market median that day times quantity, minus the material cost: an estimate; null without market data.</param>
public sealed record CraftSessionRow(
    Guid Key,
    DateTimeOffset At,
    IReadOnlyList<Guid> EntryIds,
    IReadOnlyList<ItemLine> Products,
    IReadOnlyList<ItemLine> Materials,
    long MaterialCost,
    IReadOnlyList<ItemLine> Unpriced,
    bool CostIsAtLeast,
    bool Failed,
    bool MultiProduct,
    long? CostPerUnit,
    long? AvgSalePrice,
    long? EstimatedMarginPerUnit,
    long? MarketValueMargin);

/// <summary>The crafts of one product, summed over the single-product sessions.</summary>
/// <param name="ItemId">The product.</param>
/// <param name="Quality">NQ or HQ.</param>
/// <param name="Units">Units crafted, every session.</param>
/// <param name="CostedUnits">Units from single-product sessions, whose cost is known.</param>
/// <param name="TotalCost">Material cost of those sessions.</param>
/// <param name="CostIsAtLeast">True when any of those sessions has an unpriced material.</param>
/// <param name="CostPerUnit">Total cost per costed unit, or null.</param>
public sealed record CraftProductRow(
    uint ItemId,
    Quality Quality,
    int Units,
    int CostedUnits,
    long TotalCost,
    bool CostIsAtLeast,
    long? CostPerUnit);

/// <summary>The per-craft view.</summary>
/// <param name="Sessions">One row per crafting session.</param>
/// <param name="Products">One aggregate per product.</param>
public sealed record CraftsView(IReadOnlyList<CraftSessionRow> Sessions, IReadOnlyList<CraftProductRow> Products);

/// <summary>The Other gil tab's data.</summary>
/// <param name="Rows">Every live entry that belongs on the tab, in range, ordered by time.</param>
/// <param name="Made">Gil made by the non-adjustment rows.</param>
/// <param name="Spent">Gil spent by the non-adjustment rows, as a positive amount.</param>
/// <param name="Net">Made minus spent.</param>
/// <param name="AdjustmentCount">How many rows are untracked-change adjustments.</param>
/// <param name="Adjusted">Net gil of the adjustments; never part of made, spent or net.</param>
public sealed record OtherGilView(IReadOnlyList<AllEntriesRow> Rows, long Made, long Spent, long Net, int AdjustmentCount, long Adjusted);

/// <summary>Builds the Other gil tab's view.</summary>
public static class OtherGilViews
{
    /// <summary>True when an entry belongs on the Other gil tab: gil changes, manual entries with no item, adjustments, and transfers.</summary>
    /// <param name="e">The entry.</param>
    /// <returns>Whether the tab lists it.</returns>
    public static bool Includes(LedgerEntry e) =>
        e.Kind is LedgerKind.GilChange or LedgerKind.Adjustment or LedgerKind.Transfer || (e.Kind == LedgerKind.Manual && e.ItemId is null);

    /// <summary>
    /// The live entries of the Other gil tab. The venue filter is ignored, as the tab always has. Adjustments and transfers are
    /// listed but left out of made, spent and net (adjustments are summed apart).
    /// </summary>
    /// <param name="revisions">Every revision.</param>
    /// <param name="query">Whose ledger, which range and which direction.</param>
    /// <returns>The view.</returns>
    public static OtherGilView Build(IEnumerable<LedgerEntry> revisions, LedgerViewQuery query)
    {
        var kept = LedgerViews.Current(revisions)
            .Where(e => e.Character.Equals(query.Character)
                && (query.From is null || e.At >= query.From)
                && (query.To is null || e.At < query.To)
                && Includes(e))
            .ToArray();
        var ordered = query.NewestFirst
            ? kept.OrderByDescending(e => e.At).ThenByDescending(e => e.Id)
            : kept.OrderBy(e => e.At).ThenBy(e => e.Id);
        var rows = ordered.Select(e => new AllEntriesRow(e)).ToArray();
        var adjustments = kept.Where(e => e.Kind == LedgerKind.Adjustment).ToArray();
        var known = kept.Where(e => LedgerKinds.CountsAsMadeOrSpent(e.Kind) && e.GilDelta is not null).ToArray();
        var spent = Saturating.Sum(known.Where(e => e.GilDelta < 0).Select(e => Saturating.Neg(e.GilDelta!.Value)));
        var made = Saturating.Sum(known.Where(e => e.GilDelta > 0).Select(e => e.GilDelta!.Value));
        return new OtherGilView(
            rows,
            made,
            spent,
            Saturating.Add(made, Saturating.Neg(spent)),
            adjustments.Length,
            Saturating.Sum(adjustments.Where(e => e.GilDelta is not null).Select(e => e.GilDelta!.Value)));
    }
}
