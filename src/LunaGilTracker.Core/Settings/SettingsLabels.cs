namespace LunaGilTracker.Core.Settings;

/// <summary>
/// The words the settings window shows next to each setting, in everyday language. The window only draws these. Each
/// row also has an <c>Id</c> constant: the text its widget id was built from before the labels were reworded, kept so
/// the widget ids do not change when a label does.
/// </summary>
public static class SettingsLabels
{
    /// <summary>The note under the window title.</summary>
    public const string Intro = "Type a value, then press Enter, press Tab or click elsewhere to save it. Changes apply the next time prices are worked out and never fetch anything.";

    /// <summary>The heading of the on-sale group.</summary>
    public const string OnSaleHeading = "When an item counts as on sale";

    /// <summary>The heading of the history group.</summary>
    public const string HistoryHeading = "Price history kept";

    /// <summary>Label of the days used for the usual price.</summary>
    public const string MedianWindowDays = "Days used for the usual price";

    /// <summary>Widget id key of <see cref="MedianWindowDays"/>.</summary>
    public const string MedianWindowDaysId = "Median window (days)";

    /// <summary>Label of the minimum days with a price.</summary>
    public const string MinDays = "Days of prices needed before comparing";

    /// <summary>Widget id key of <see cref="MinDays"/>.</summary>
    public const string MinDaysId = "Minimum days with a value";

    /// <summary>Label of the percent below the usual price.</summary>
    public const string PercentBelow = "On sale when this far below usual (%)";

    /// <summary>Widget id key of <see cref="PercentBelow"/>.</summary>
    public const string PercentBelowId = "Percent below typical";

    /// <summary>Label of the thin-sales threshold.</summary>
    public const string ThinSalesPerDay = "Sales per day that count as thin";

    /// <summary>Widget id key of <see cref="ThinSalesPerDay"/>.</summary>
    public const string ThinSalesPerDayId = "Thin sales per day";

    /// <summary>Label of the stale-data hours.</summary>
    public const string StaleAfterHours = "Price data counts as old after (hours)";

    /// <summary>Widget id key of <see cref="StaleAfterHours"/>.</summary>
    public const string StaleAfterHoursId = "Stale after (hours)";

    /// <summary>Label of the thin-sales switch.</summary>
    public const string SuppressOnThinSales = "Don't flag items that sell thinly";

    /// <summary>Widget id key of <see cref="SuppressOnThinSales"/>.</summary>
    public const string SuppressOnThinSalesId = "Suppress the flag on thin sales";

    /// <summary>Label of the judged-price choice.</summary>
    public const string JudgeBy = "Compare prices using";

    /// <summary>Widget id key of <see cref="JudgeBy"/>.</summary>
    public const string JudgeById = "Judge by";

    /// <summary>First choice of <see cref="JudgeBy"/>: the price where the item is watched.</summary>
    public const string JudgeByOwnScope = "The price where I'm watching";

    /// <summary>Second choice of <see cref="JudgeBy"/>: the data-center figure.</summary>
    public const string JudgeByDataCenter = "The lowest price in the whole data center";

    /// <summary>Label of the days of detailed history.</summary>
    public const string FullResolutionDays = "Days of detailed price history";

    /// <summary>Widget id key of <see cref="FullResolutionDays"/>.</summary>
    public const string FullResolutionDaysId = "Full-resolution days";

    /// <summary>Label of the days of daily summaries.</summary>
    public const string RollupKeepDays = "Days of daily summaries kept (0 = forever)";

    /// <summary>Widget id key of <see cref="RollupKeepDays"/>.</summary>
    public const string RollupKeepDaysId = "Rollup keep days (0 = forever)";

    /// <summary>Label of the only-watched-items switch.</summary>
    public const string OnlyRecordWatched = "Only save prices for watched items";

    /// <summary>Widget id key of <see cref="OnlyRecordWatched"/>.</summary>
    public const string OnlyRecordWatchedId = "Only record watched items";

    /// <summary>Label of the retainer inventory retention days.</summary>
    public const string RetainerSnapshotKeepDays = "Days to remember retainer inventory";

    /// <summary>The heading of the price alerts group.</summary>
    public const string AlertsHeading = "Price alerts";

    /// <summary>Label of the alert chat line switch.</summary>
    public const string AlertChatLine = "Write a line in chat";

    /// <summary>Label of the alert banner switch.</summary>
    public const string AlertToast = "Show a banner on screen";

    /// <summary>Label of the alert sound switch.</summary>
    public const string AlertSound = "Play a sound";

    /// <summary>Label of the button that sends a sample alert.</summary>
    public const string TestAlert = "Test alert";

    /// <summary>
    /// The warning under <see cref="MinDays"/> when it is above <see cref="MedianWindowDays"/>: the window can never
    /// hold that many days, so no price is compared with the usual one. It only warns; no saved value is changed.
    /// </summary>
    /// <param name="minDays">The days of prices needed.</param>
    /// <param name="medianWindowDays">The days used for the usual price.</param>
    /// <returns>The warning, or null when the pair can work.</returns>
    public static string? MinDaysWarning(int minDays, int medianWindowDays) =>
        minDays > medianWindowDays
            ? "This is more than the days used for the usual price, so prices are never compared with it. Lower it, or raise the days used."
            : null;

    /// <summary>The title of the settings tab that holds the plugin's own settings.</summary>
    public const string GeneralTab = "General";

    /// <summary>The price check rules section.</summary>
    public const string PriceChecksSection = "Price checks";

    /// <summary>The stored and past sales section.</summary>
    public const string HistorySection = "Price history";

    /// <summary>The ledger section.</summary>
    public const string LedgerSection = "Ledger";

    /// <summary>The ledger timing sub-section.</summary>
    public const string LedgerTimingSection = "Timing and clean-up";
}
