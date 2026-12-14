namespace LunaGilTracker.Core.Ui.Tips;

/// <summary>
/// Plain-language explanations for the ledger window's controls, tabs, buttons and table column headers. Pure text:
/// the window shows each one in a tooltip. Tooltips that already live next to the ledger window's own formatters are
/// reused from there and not repeated here.
/// </summary>
public static class LedgerTips
{
    // ----- Controls above the tabs -----

    /// <summary>The ledger (character) picker.</summary>
    public const string LedgerPicker = "Pick whose ledger to look at. Each character has its own ledger.";

    /// <summary>The venue filter.</summary>
    public const string VenueFilter = "Only show entries from one place, such as the market board or a retainer. All venues shows everything.";

    /// <summary>The newest-first checkbox.</summary>
    public const string NewestFirst = "Puts the newest entries at the top; off puts the oldest first. On the Entries tab, a sort by column heading takes over.";

    /// <summary>The show-deleted checkbox.</summary>
    public const string ShowDeleted = "Also lists deleted entries on the Entries tab, marked as deleted, so you can restore them.";

    /// <summary>The hide-the-mark-on-totals checkbox.</summary>
    public const string HideTotalMark = "Hides the ~ on By item and By day totals that include inferred entries. Single entries keep it, and hovering a total still shows the count.";

    /// <summary>The add-entry button.</summary>
    public const string AddEntry = "Add an entry by hand, for gil or items the plugin did not catch.";

    /// <summary>The export button.</summary>
    public const string ExportCsv = "Saves this character's ledger as a CSV file you can open in a spreadsheet. It goes in the plugin's export folder.";

    /// <summary>The merge button.</summary>
    public const string MergeLedgers = "Opens a window to copy the entries of an old ledger into another ledger.";

    // ----- Tabs -----

    /// <summary>
    /// The Entries tab. Merged 2026-12-12 (v0.6.1): the old Entries tab text ("The purchases, sales and crafts in the days shown, one
    /// row each, with the gil it moved.") and the All entries tab text were one tab's worth of wording twice; this is the All entries
    /// wording, renamed, with the deleted-entries sentence added.
    /// </summary>
    public const string TabEntries = "Every entry in the days shown, one row each: sales, purchases, crafts, gil changes, transfers, manual entries and adjustments. Show deleted adds deleted ones.";

    /// <summary>The By item tab.</summary>
    public const string TabByItem = "Totals for each item: how much you bought and sold, what you spent and made, and the profit.";

    /// <summary>The By craft tab.</summary>
    public const string TabByCraft = "Each crafting session: what it made, what it used up and what the materials cost.";

    /// <summary>The Crafted profit tab.</summary>
    public const string TabCraftedProfit = "Profit on items you crafted and then sold, after taking off the cost of their materials.";

    /// <summary>The By day tab.</summary>
    public const string TabByDay = "What you spent, made and kept (made minus spent) on each calendar day.";

    /// <summary>The Other gil tab.</summary>
    public const string TabOtherGil = "Gil that moved with no item, such as rewards and repairs. Untracked changes and transfers to or from a retainer are listed too, but not counted in the totals.";

    /// <summary>The Rewards tab.</summary>
    public const string TabRewards = "Gil rewards, grouped by the game message that reported them. Leves and Duties are probable, not verified in game. Anything else is Other rewards.";

    // ----- Crafted profit tab controls -----

    /// <summary>The period radio buttons of the crafted-profit tab.</summary>
    public const string CraftedPeriod = "Only sales in this period count. All time uses every sale in the ledger, and Custom lets you type a number of days.";

    /// <summary>The units-sold line of the crafted-profit totals when it has no other explanation.</summary>
    public const string CraftedUnitsLine = "How many of the items you crafted were sold in this period.";

    /// <summary>The revenue line of the crafted-profit totals.</summary>
    public const string CraftedRevenueLine = "The gil those crafted units fetched, after market tax.";

    /// <summary>The material-cost line of the crafted-profit totals when it is a full figure.</summary>
    public const string CraftedMaterialCostLine = "What the materials of those crafted units cost you in gil, from your own purchases. Gathered materials count as free.";

    /// <summary>The value material cost line of the crafted-profit totals when it is a full figure.</summary>
    public const string CraftedValueMaterialCostLine = "The materials' cost, counting gathered or unbought ones at the market price on the day you crafted.";

    // ----- Row buttons and headings -----

    /// <summary>The History button on an entry row.</summary>
    public const string RowHistory = "Shows every change made to this entry, oldest to newest.";

    /// <summary>The Edit button on an entry row.</summary>
    public const string RowEdit = "Change this entry. The old version is kept in its history.";

    /// <summary>The Delete button on an entry row.</summary>
    public const string RowDelete = "Takes this entry out of the totals. Turn on Show deleted to restore it later.";

    /// <summary>The Restore button on a deleted entry row.</summary>
    public const string RowRestore = "Brings this deleted entry back into the ledger.";

    /// <summary>The hint added to an Entries row's tooltip, after the entry's number and short id.</summary>
    public const string RowMenuHint = "Click to select the row. Right-click it for Edit transaction, Delete or Restore, History and Copy ID.";

    /// <summary>Copy ID in an Entries row's right-click menu.</summary>
    public const string RowCopyId = "Copies this entry's full id to the clipboard, for example to quote it in a report. The row tooltip and the history window show only its first 8 characters.";

    /// <summary>The unnamed buttons column of the Other gil and Rewards tables (added 2026-12-12, v0.6.1 tooltip pass).</summary>
    public const string ColActions = "The buttons for each entry: History, Edit and Delete, or Restore for a deleted entry.";

    /// <summary>The # column of the Entries tab.</summary>
    public const string ColEntryNumber = "The entry's number, counted from the first entry recorded. It stays the same when edited, deleted or restored; a new entry gets a higher number.";

    /// <summary>Added to the end of each Entries column heading tip.</summary>
    public const string HeaderSortHint = "Click to sort.";

    /// <summary>The Columns button above the Entries table.</summary>
    public const string ColumnsButton = "Choose which columns this table shows. # always stays. Right-clicking a column heading offers the same choice.";

    /// <summary>The Show all button in the Columns popup.</summary>
    public const string ColumnsShowAll = "Shows every column again.";

    /// <summary>The heading above the per-product table.</summary>
    public const string PerProductHeading = "How much each product cost to make, from crafts that made only that one product.";

    /// <summary>The heading above the sold-together list.</summary>
    public const string TogetherHeading = "Sales or purchases of several items at once. The game gives one gil total, so it cannot be split between the items.";

    // ----- Entries and Other gil table columns -----

    /// <summary>Entries column: Time.</summary>
    public const string ColEntryTime = "When the entry happened, in your own time zone.";

    /// <summary>Entries column: inferred marker.</summary>
    public const string ColEntryInferred = "A mark here means the plugin worked this entry out indirectly instead of seeing the game confirm it.";

    /// <summary>Entries column: What.</summary>
    public const string ColEntryWhat = "The type of entry, such as bought, sold, crafted or a gil change. Deleted entries say so.";

    /// <summary>Entries column: Item.</summary>
    public const string ColEntryItem = "The item involved, marked HQ when it is high quality. Entries with several items list them all.";

    /// <summary>Entries column: Qty.</summary>
    public const string ColEntryQty = "How many units were bought, sold or made.";

    /// <summary>Entries column: Unit price.</summary>
    public const string ColEntryUnitPrice = "The price of one unit, in gil. For a sale it is the listed price, before market tax.";

    /// <summary>Entries column: Tax.</summary>
    public const string ColEntryTax = "The market tax, in gil, when known: taken from a sale, or added to the price of a purchase.";

    /// <summary>Entries column: Gil.</summary>
    public const string ColEntryGil = "How much your gil changed. A plus means you gained gil and a minus means you spent it.";

    /// <summary>Entries column: Venue.</summary>
    public const string ColEntryVenue = "Where it happened: the market board, a retainer, a mannequin or a vendor.";

    /// <summary>Entries column: Market that day.</summary>
    public const string ColEntryMarket = "The market's usual lowest price for the item on that day, from stored market data. Not a sale price. Shown for purchases and sales only.";

    /// <summary>Entries column: Notes.</summary>
    public const string ColEntryNotes = "Remarks the plugin recorded about the entry, for example when the gil change did not match the price.";

    // ----- By item table columns -----

    /// <summary>By item column: Item.</summary>
    public const string ColItemItem = "The item you bought, sold or crafted.";

    /// <summary>By item column: Q.</summary>
    public const string ColItemQuality = "Quality: NQ is normal and HQ is high quality. Each quality gets its own row.";

    /// <summary>By item column: Bought.</summary>
    public const string ColItemBought = "How many units you bought in this range.";

    /// <summary>By item column: Spent.</summary>
    public const string ColItemSpent = "The gil you spent buying this item. A ~ in front means some entries were worked out indirectly; Hide ~ on totals removes it.";

    /// <summary>By item column: Sold.</summary>
    public const string ColItemSold = "How many units you sold in this range.";

    /// <summary>By item column: Made.</summary>
    public const string ColItemMade = "The gil you received from selling this item, after market tax.";

    /// <summary>By item column: Crafted.</summary>
    public const string ColItemCrafted = "How many units you crafted in this range.";

    /// <summary>By item column: Avg buy.</summary>
    public const string ColItemAvgBuy = "The average gil you paid for one unit.";

    /// <summary>By item column: Avg sale.</summary>
    public const string ColItemAvgSale = "The average gil you received for one unit sold, after market tax.";

    /// <summary>By item column: Profit.</summary>
    public const string ColItemProfit = "Made minus Spent. It is negative when you spent more than you made, and it ignores what is still unsold.";

    /// <summary>By item column: Vs market.</summary>
    public const string ColItemVsMarket = "How your prices compare with the market's usual price on the day of each entry. Plus means you did better. Brackets show how many entries had market data.";

    /// <summary>By item column: No gil.</summary>
    public const string ColItemNoGil = "How many entries have no gil amount recorded, so they are missing from the gil figures.";

    // ----- By craft table columns -----

    /// <summary>By craft column: Time.</summary>
    public const string ColCraftTime = "When the crafting session happened, in your own time zone.";

    /// <summary>By craft column: Made.</summary>
    public const string ColCraftMade = "What the session produced. A failed craft says so.";

    /// <summary>By craft column: Materials.</summary>
    public const string ColCraftMaterials = "What the session used up.";

    /// <summary>By craft column: Material cost.</summary>
    public const string ColCraftMaterialCost = "What the materials cost you, from your own purchases. At least means some materials had no purchase history.";

    /// <summary>By craft column: Cost per unit.</summary>
    public const string ColCraftCostPerUnit = "The material cost divided by the units made. Blank when the session made several products.";

    /// <summary>By craft column: Avg sale.</summary>
    public const string ColCraftAvgSale = "The average gil you have received for one unit of this product, after market tax.";

    /// <summary>By craft column: Margin per unit (estimate).</summary>
    public const string ColCraftMargin = "Average sale price minus cost per unit. It is only an estimate of what each unit earned you.";

    /// <summary>By craft column: Market margin (estimate).</summary>
    public const string ColCraftMarketMargin = "What the products were worth on the market that day, minus the material cost. It is only an estimate.";

    // ----- Per product table columns -----

    /// <summary>Per product column: Product.</summary>
    public const string ColProductProduct = "The item you crafted.";

    /// <summary>Per product column: Q.</summary>
    public const string ColProductQuality = "Quality: NQ is normal and HQ is high quality.";

    /// <summary>Per product column: Units.</summary>
    public const string ColProductUnits = "How many units you crafted in total, from every session.";

    /// <summary>Per product column: Total cost.</summary>
    public const string ColProductTotalCost = "The material cost of the sessions that made only this product. Sessions with several products are left out.";

    /// <summary>Per product column: Cost per unit.</summary>
    public const string ColProductCostPerUnit = "The total cost divided by the units from those sessions.";

    // ----- Crafted profit table columns -----

    /// <summary>Crafted profit column: Item.</summary>
    public const string ColCraftedItem = "An item you crafted and then sold in this period.";

    /// <summary>Crafted profit column: Q.</summary>
    public const string ColCraftedQuality = "Quality: NQ is normal and HQ is high quality.";

    /// <summary>Crafted profit column: Units sold.</summary>
    public const string ColCraftedUnits = "How many crafted units were sold. Oldest units are counted as sold first.";

    /// <summary>Crafted profit column: Revenue.</summary>
    public const string ColCraftedRevenue = "The gil those units fetched, after market tax.";

    /// <summary>Crafted profit column: Material cost.</summary>
    public const string ColCraftedMaterialCost = "The gil you paid for the materials of those units. Gathered materials count as free.";

    /// <summary>Crafted profit column: Gil profit.</summary>
    public const string ColCraftedGilProfit = "Revenue minus material cost, using only the gil you actually spent.";

    /// <summary>Crafted profit column: Gil margin.</summary>
    public const string ColCraftedGilMargin = "Gil profit as a percentage of revenue.";

    /// <summary>Crafted profit column: Value material cost.</summary>
    public const string ColCraftedValueMaterialCost = "The material cost with gathered or unbought materials valued at the market price on the day you crafted.";

    /// <summary>Crafted profit column: Value profit.</summary>
    public const string ColCraftedValueProfit = "Revenue minus the value material cost, so gathered materials are not treated as free.";

    /// <summary>Crafted profit column: Value margin.</summary>
    public const string ColCraftedValueMargin = "Value profit as a percentage of revenue.";

    /// <summary>Crafted profit column: Profit per unit.</summary>
    public const string ColCraftedProfitPerUnit = "Gil profit divided by the units sold.";

    // ----- By day table columns -----

    /// <summary>By day column: Day.</summary>
    public const string ColDayDay = "The calendar day, in your own time zone.";

    /// <summary>By day column: Spent.</summary>
    public const string ColDaySpent = "The gil that went out that day, as a positive number: purchases, repairs and fees. Untracked changes and transfers to a retainer are not counted.";

    /// <summary>By day column: Made.</summary>
    public const string ColDayMade = "The gil that came in that day: sales after market tax and other gains. Untracked changes and transfers from a retainer are not counted.";

    /// <summary>By day column: Net.</summary>
    public const string ColDayNet = "Made minus Spent for the day. Gil changes with no item are included.";

    /// <summary>By day column: Other gil (net).</summary>
    public const string ColDayOtherGil = "The part of the net that came from gil changes with no item. Hover a figure to see where it came from.";

    /// <summary>By day column: Entries.</summary>
    public const string ColDayEntries = "How many entries were recorded that day.";

    /// <summary>By day column: Inferred.</summary>
    public const string ColDayInferred = "How many of that day's entries were inferred: worked out indirectly, not confirmed by the game.";

    /// <summary>By day column: No gil value.</summary>
    public const string ColDayNoGil = "How many entries that day have no gil amount recorded, so they are missing from the totals.";

    // ----- All entries tab -----

    /// <summary>All entries column: Type.</summary>
    public const string ColAllType = "The type of entry: bought, sold, crafted, a gil change, a transfer to or from a retainer, a manual entry or an adjustment.";

    /// <summary>All entries column: What.</summary>
    public const string ColAllWhat = "The item involved, or the label a gil change was given. An adjustment says it is gil the plugin could not explain.";

    /// <summary>All entries column: Status.</summary>
    public const string ColAllStatus = "Who made the entry, if not captured automatically, and whether it was worked out indirectly.";

    /// <summary>All entries totals: entry count.</summary>
    public const string AllTotalsCount = "How many entries are counted, adjustments and transfers included. A deleted entry is listed only with Show deleted on, and is never counted.";

    /// <summary>All entries totals: made.</summary>
    public const string AllTotalsMade = "The gil that came in across these entries. Adjustments and transfers are left out.";

    /// <summary>All entries totals: spent.</summary>
    public const string AllTotalsSpent = "The gil that went out across these entries, as a positive number. Adjustments and transfers are left out.";

    /// <summary>All entries totals: net.</summary>
    public const string AllTotalsNet = "Made minus spent. Adjustments and transfers are left out, so it can differ from how your gil really changed.";

    /// <summary>All entries totals: adjustments.</summary>
    public const string AllTotalsAdjusted = "The net gil of untracked changes the plugin could not explain. It corrects your balance but is never counted as made or spent.";

    /// <summary>The one audit line under the ledger banner (added 2026-12-12).</summary>
    public const string AuditLine = "Gaps between gil readings since your first entry that your entries explain exactly. Capture off leaves a gap. Transfers count; retainer gil does not.";

    // ----- Rewards tab -----

    /// <summary>Rewards column: Group.</summary>
    public const string ColRewardGroup = "The group the reward belongs to, from the game message that reported it. Leves and Duties are probable, not verified in game.";

    /// <summary>Rewards column: Message.</summary>
    public const string ColRewardMessage = "The number of the game message that reported the reward. A reward with no message, or an unknown one, is Other rewards.";

    /// <summary>The subtotal row that starts each reward group.</summary>
    public const string RewardGroupRow = "How many rewards this group has and the gil they gave, together.";

    /// <summary>The line with every reward group added together.</summary>
    public const string RewardGrandTotal = "All rewards in the days shown, every group together.";

    // ---- Venue picker options (2026-12-12, v0.6.1 tips pass; shown on each option row of the venue filter and the editor's Where picker) ----

    /// <summary>The "All venues" option of the venue filter.</summary>
    public const string VenueOptionAll = "Shows every entry, whatever place it came from.";

    /// <summary>The Market board option.</summary>
    public const string VenueOptionMarketBoard = "Entries from buying or selling on the market board.";

    /// <summary>The Retainer option.</summary>
    public const string VenueOptionRetainer = "Entries from a retainer's market listings, such as its sales. This gil is the retainer's, not yours.";

    /// <summary>The Mannequin option.</summary>
    public const string VenueOptionMannequin = "Entries tied to a mannequin. Where a mannequin sale's gil goes is not confirmed.";

    /// <summary>The Vendor option.</summary>
    public const string VenueOptionVendor = "Entries from buying or selling at an NPC shop.";
}
