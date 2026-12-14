namespace LunaGilTracker.Core.Ui.Tips;

/// <summary>Plain-language tooltip texts for the price watch list and the across-worlds window. Pure text; the windows show it.</summary>
public static class PriceTips
{
    /// <summary>The Check prices button.</summary>
    public const string CheckPrices =
        "Looks up current prices for your list. Items checked in the last 15 minutes are skipped. You are asked first if it needs more requests than your limit.";

    /// <summary>The Cancel button shown during a check.</summary>
    public const string Cancel =
        "Stops the check that is running. Items already checked keep their new prices.";

    /// <summary>The Settings button.</summary>
    public const string Settings =
        "Opens the settings window.";

    /// <summary>The item search box.</summary>
    public const string Search =
        "Type part of an item name, or an item ID number. Then click a match below to choose it.";

    /// <summary>The quality combo in the add area.</summary>
    public const string Quality =
        "Which quality to watch: normal (NQ), high (HQ), or either.";

    /// <summary>The target price box in the add area.</summary>
    public const string Target =
        "Optional. A price per unit, in gil. The item is flagged when its lowest price drops to this or below.";

    /// <summary>The world combo in the add area.</summary>
    public const string World =
        "The world whose prices you want to watch for this item.";

    /// <summary>The Add button.</summary>
    public const string Add =
        "Adds the chosen item to your watch list with the quality, target and world shown.";

    /// <summary>The selected-item line.</summary>
    public const string Selected =
        "The item Add will watch. Change the search text to pick a different one.";

    /// <summary>A search match in the add area.</summary>
    public const string Match =
        "Click to choose this item.";

    /// <summary>The Item column header.</summary>
    public const string HeaderItem =
        "The item, its quality and where it is watched. Right-click a row for more actions.";

    /// <summary>The Target column header.</summary>
    public const string HeaderTarget =
        "The price per unit, in gil, you want it to drop to. A dash means no target is set.";

    /// <summary>The Current lowest column header.</summary>
    public const string HeaderCurrent =
        "Cheapest price per item at the last check, or a dash. Says if seen in game. NQ/HQ rows show the cheaper one, skipping an old price if the other is recent.";

    /// <summary>The Typical column header.</summary>
    public const string HeaderTypical =
        "The typical price for the quality shown: the middle of daily prices over the days set in settings, not today. Dash: too few days, or no price to compare.";

    /// <summary>The Flag column header.</summary>
    public const string HeaderFlag =
        "Says On sale when the lowest price is at or below your target, or far enough below the typical price (set in settings). Hover a flag for the reasons.";

    /// <summary>The Data age column header.</summary>
    public const string HeaderDataAge =
        "How old the price data is. Dimmed text means it is older than the stale limit in settings, so check again.";

    /// <summary>The Last checked column header.</summary>
    public const string HeaderLastChecked =
        "How long ago this item's prices were last looked up.";

    /// <summary>The Last sale column header of the watch list.</summary>
    public const string HeaderLastSale = 
        "The newest stored sale on the item's world: gil each and how long ago. A dash: no sale stored, or the item is not watched on just one world.";

    /// <summary>The Sales/day column header of the watch list.</summary>
    public const string HeaderSalesPerDay = 
        "Sales a day (not items), over the last 30 full days or the days downloaded. NQ/HQ adds both. A dash: no data, or not one world. Can read low if cut short.";

    /// <summary>The Check now row menu entry.</summary>
    public const string MenuCheckNow =
        "Checks only this item. Nothing is sent if it was checked in the last 15 minutes.";

    /// <summary>The Edit target row menu entry.</summary>
    public const string MenuEditTarget =
        "Change the target price for this item.";

    /// <summary>The Remove row menu entry.</summary>
    public const string MenuRemove =
        "Takes this item off your watch list.";

    /// <summary>The Open history row menu entry.</summary>
    public const string MenuOpenHistory =
        "Opens the stored price history for this item.";

    /// <summary>The Across worlds submenu of the row menu (added 2026-12-12; it used to show the settings checkbox's tip).</summary>
    public const string MenuAcrossWorlds =
        "Choose whether this item also gets prices for other worlds, or follows the setting.";

    /// <summary>The follow-the-global-setting entry in the across-worlds menu.</summary>
    public const string MenuInherit =
        "This item follows the across-worlds setting in the settings window.";

    /// <summary>The across-worlds On entry.</summary>
    public const string MenuOn =
        "Always include other worlds for this item, whatever the setting says.";

    /// <summary>The across-worlds Off entry.</summary>
    public const string MenuOff =
        "Never include other worlds for this item, whatever the setting says.";

    /// <summary>The Show across worlds row menu entry.</summary>
    public const string MenuShowAcross =
        "Opens a table comparing this item on every world you can travel to.";

    /// <summary>The target box in the Edit target popup.</summary>
    public const string EditTargetInput =
        "A price per unit in whole gil. Leave it blank to remove the target.";

    /// <summary>The Save button in the Edit target popup.</summary>
    public const string EditSave =
        "Saves the target for this item.";

    /// <summary>The Cancel button in the Edit target popup.</summary>
    public const string EditCancel =
        "Closes this box without changing the target.";

    /// <summary>The NQ radio in the across-worlds window.</summary>
    public const string QualityNq =
        "Show prices for the normal-quality version of this item.";

    /// <summary>The HQ radio in the across-worlds window.</summary>
    public const string QualityHq =
        "Show prices for the high-quality version of this item.";

    /// <summary>The 7 days trend period.</summary>
    public const string Period7 =
        "Shows the last 7 days of sales, plus today so far.";

    /// <summary>The 30 days trend period.</summary>
    public const string Period30 =
        "Shows the last 30 days of sales, plus today so far.";

    /// <summary>The 90 days trend period.</summary>
    public const string Period90 =
        "Shows the last 90 days of sales, plus today so far.";

    /// <summary>The All time trend period.</summary>
    public const string PeriodAll =
        "Shows every day of sales stored for this item.";

    /// <summary>The world combo above the trend.</summary>
    public const string WorldSelector =
        "Choose which world the trend and the daily table cover, or all worlds combined.";

    /// <summary>The trend line.</summary>
    public const string Plot =
        "Each point is one day's middle sale price, in gil, oldest on the left.";

    /// <summary>The All worlds row name.</summary>
    public const string AllWorldsRow =
        "The best figures across all the worlds in the table. Its middle price is only an estimate.";

    /// <summary>The World column header of the across-worlds table.</summary>
    public const string CwHeaderWorld =
        "A world you can travel to. Hover a name to see its data center. Dimmed rows have no usable data.";

    /// <summary>The Lowest listing column header.</summary>
    public const string Lowest =
        "The cheapest price per unit listed for sale on that world at your last check, in gil, and how long ago.";

    /// <summary>The Last sale column header.</summary>
    public const string LastSale =
        "The price per unit of the newest sale stored for that world, in gil, and when it happened in your time.";

    /// <summary>The Median column header.</summary>
    public const string Median =
        "The middle sale price over the chosen period, in gil, taken from each day's middle price.";

    /// <summary>The Sales/day column header.</summary>
    public const string SalesPerDay =
        "The average number of sales each day over the chosen period, not counting today.";

    /// <summary>The Coverage and data age column header.</summary>
    public const string Coverage =
        "How far back that world's stored sales reach, and how old the data is.";

    /// <summary>The Date column header of the days table.</summary>
    public const string DayDate =
        "The day, shown as your local date. Green marks the lowest day and orange the highest. Hover a date for its exact hours.";

    /// <summary>The Low column header of the days table.</summary>
    public const string DayLow =
        "The cheapest sale that day, per unit, in gil.";

    /// <summary>The Median column header of the days table.</summary>
    public const string DayMedian =
        "The middle sale price that day, per unit, in gil.";

    /// <summary>The High column header of the days table.</summary>
    public const string DayHigh =
        "The most expensive sale that day, per unit, in gil.";

    /// <summary>The Sales column header of the days table.</summary>
    public const string DaySales =
        "How many separate sales happened that day.";

    /// <summary>The Units column header of the days table.</summary>
    public const string DayUnits =
        "How many items were sold that day, counting every item in a stack.";

    /// <summary>The Source column header of the days table.</summary>
    public const string DaySource =
        "Source: full (each sale), summary (daily totals), rollup (old day, shortened) or mixed. Partial: figures were taken before the day ended.";

    /// <summary>The lowest and highest day line of the across-worlds trend.</summary>
    public const string TrendSummary = "The days with the lowest and highest middle sale price in the chosen period.";

    /// <summary>The median line of the across-worlds trend.</summary>
    public const string PeriodMedian = "The middle of the daily middle prices over the chosen period. For all worlds combined it is only approximate.";

    /// <summary>Added to the date of a green row.</summary>
    public const string LowestRow = "Green row: the day with the lowest middle price in this period.";

    /// <summary>Added to the date of an orange row.</summary>
    public const string HighestRow = "Orange row: the day with the highest middle price in this period.";

    /// <summary>The greyed status of a world with nothing to show.</summary>
    public const string NoDataStatus = "This world has no prices to show yet, or the market data service does not list it.";

    /// <summary>A dimmed data age cell.</summary>
    public const string StaleCell = "This price data is older than the stale limit in settings, so check prices again.";
}
