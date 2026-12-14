namespace LunaGilTracker.Core.Ui.Tips;

/// <summary>Plain-language tooltip texts for the gil tracker front page, one constant per control or figure.</summary>
public static class GilTrackerTips
{
    /// <summary>The Day range button.</summary>
    public const string RangeDay = "Shows the last 24 hours. With less history than that, the chart starts at your first record and fills to the right.";

    /// <summary>The Week range button.</summary>
    public const string RangeWeek = "Shows the last 7 days. With less history than that, the chart starts at your first record and fills to the right.";

    /// <summary>The Month range button.</summary>
    public const string RangeMonth = "Shows the last 30 days. With less history than that, the chart starts at your first record and fills to the right.";

    /// <summary>The 3 months range button.</summary>
    public const string RangeThreeMonths = "Shows the last 90 days. With less history than that, the chart starts at your first record and fills to the right.";

    /// <summary>The Year range button.</summary>
    public const string RangeYear = "Shows the last 365 days. With less history than that, the chart starts at your first record and fills to the right.";

    /// <summary>The All time range button.</summary>
    public const string RangeAllTime = "Shows everything recorded for this character, from its first entry or balance reading until now.";

    /// <summary>The Bucket combo.</summary>
    public const string Bucket =
        "How much time each point on the chart covers. Short ranges offer small steps and long ranges bigger ones.";

    /// <summary>The Hour bucket choice.</summary>
    public const string BucketHour = "Each point covers one hour.";

    /// <summary>The Day bucket choice.</summary>
    public const string BucketDay = "Each point covers one calendar day.";

    /// <summary>The Week bucket choice.</summary>
    public const string BucketWeek = "Each point covers one week, starting on Monday.";

    /// <summary>The Month bucket choice.</summary>
    public const string BucketMonth = "Each point covers one calendar month.";

    /// <summary>The View combo.</summary>
    public const string View =
        "What the chart draws: your gil with your retainers' gil when it is known, gil made against spent, or crafting profit.";

    /// <summary>The Balance view choice.</summary>
    public const string ViewBalance =
        "Your gil, with your retainers' gil when it is known, as it stood at the end of each point's time. The retainers' past comes from your ledger.";

    /// <summary>The Made vs spent view choice.</summary>
    public const string ViewMadeVsSpent = "Running totals of the gil that came in (Made) and went out (Spent), added up from the start of the range. Hover for one point's own figures.";

    /// <summary>The Crafted profit view choice.</summary>
    public const string ViewCraftedProfit = "Running total of profit on crafted items sold in each bucket: sale price after tax, minus material cost. Unsold crafts and unpriced materials are left out.";

    /// <summary>The chart's title and legend when the balance includes the retainers' gil.</summary>
    public const string ChartTotalGil =
        "Your gil plus every retainer's gil, as last seen. The retainers' past is worked out from your ledger, so it can be off.";

    /// <summary>The Refresh button.</summary>
    public const string Refresh = "Reads your ledger again right now. The page also refreshes itself every few seconds while it is open.";

    /// <summary>The balance shown in the header band.</summary>
    public const string HeaderBalance = "The gil this character held when the plugin last recorded it.";

    /// <summary>The Made summary card.</summary>
    public const string CardMade = "Gil that came in over the chosen range, such as sales and other gains. Transfers to or from a retainer are not counted.";

    /// <summary>The Spent summary card.</summary>
    public const string CardSpent = "Gil that went out over the chosen range, such as purchases and fees, shown as a negative number. Transfers are not counted.";

    /// <summary>The Net summary card.</summary>
    public const string CardNet = "Made minus spent over the chosen range, in gil. Above zero means you came out ahead.";

    /// <summary>The Crafted profit summary card.</summary>
    public const string CardCraftedProfit =
        "Profit on crafted items sold in this range: sale price after tax, minus what the materials cost you. Unsold crafts and unpriced materials are left out.";

    /// <summary>The Date column of the recent entries table.</summary>
    public const string ColumnDate = "When the entry happened, in your local time.";

    /// <summary>The Entry column of the recent entries table.</summary>
    public const string ColumnEntry = "What happened, such as an item bought, sold or crafted, or a plain change in your gil.";

    /// <summary>The Made column of the recent entries table.</summary>
    public const string ColumnMade = "The gil this entry brought in. Empty when it brought in none.";

    /// <summary>The Spent column of the recent entries table.</summary>
    public const string ColumnSpent = "The gil this entry took out. Empty when it took out none.";

    /// <summary>The Open ledger footer button.</summary>
    public const string OpenLedger = "Opens the full ledger, where you can look through every entry and fix or add your own.";

    /// <summary>The Check prices footer button.</summary>
    public const string CheckPrices = "Opens the price window, where you can look up market prices for items you watch.";

    /// <summary>The Settings footer button.</summary>
    public const string Settings = "Opens this plugin's settings window.";

    /// <summary>The caption shown under the chart when the series is relative.</summary>
    public const string RelativeCaption =
        "Until your gil is recorded, the chart shows net gain or loss since tracking began. Then it shows your real balance.";

    /// <summary>The Ledger button on the front page; the plugin shows it as the button's hover text.</summary>
    public const string LedgerButton = "Opens the ledger window, or closes it if it is already open.";
}
