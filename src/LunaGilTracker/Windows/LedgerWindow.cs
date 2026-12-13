using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Accounting;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Retainers;
using LunaGilTracker.Core.Ledger.Review;
using LunaGilTracker.Core.Ledger.Storage;
using LunaGilTracker.Core.Ledger.Views;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Settings;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui;
using LunaGilTracker.Core.Ui.Tips;
using LunaGilTracker.Core.Ui.Windows;
using LunaGilTracker.Windows.Theme;

namespace LunaGilTracker.Windows;

/// <summary>
/// The fixed labels and small formatters the ledger windows use. The game-facing wording of the ledger lives in Core
/// where Core has any; Core has no wording for these labels, so they are kept here in one place and nowhere else in
/// the window files.
/// </summary>
internal static class LedgerWindowText
{
    /// <summary>The mark shown next to inferred entries and in front of numbers that include inferred entries.</summary>
    public const string InferredMarker = "~";

    /// <summary>Tooltip for the mark on one inferred entry.</summary>
    public const string InferredEntryTooltip = "Inferred: worked out from indirect signals, not confirmed by the game. The amount may be approximate.";

    /// <summary>Banner shown for a ledger written by a newer version.</summary>
    public const string ReadOnlyBanner = "This ledger was written by a newer LunaGilTracker. It is shown but cannot be changed.";

    /// <summary>Shown when no ledger can be chosen.</summary>
    public const string NoCharacter = "No character is logged in and no ledger is selected.";

    /// <summary>Shown in place of the ledger when building it failed; the build is tried again after a few seconds.</summary>
    public const string BuildFailed = "Could not build this ledger. Try again shortly.";

    /// <summary>Tooltip for <see cref="BuildFailed"/>.</summary>
    public const string BuildFailedTooltip = "Reading or working out this ledger failed. The window tries again every few seconds by itself, and the reason is in the plugin log.";

    /// <summary>Shown when the market has no figure for an entry.</summary>
    public const string NoMarketData = "no market data";

    /// <summary>Tooltip explaining what the market figures are.</summary>
    public const string MarketTooltip = "Market low (median) that day: the lowest listing seen in each stored snapshot, grouped by UTC day. Not a sale price.";

    /// <summary>Shown above the per-day table.</summary>
    public const string DayZoneNote = "Days are calendar days in your own time zone: ";

    /// <summary>Prefix for a cost that leaves out unpriced materials.</summary>
    public const string AtLeast = "at least ";

    /// <summary>Prefix for a margin worked out from a cost that leaves out unpriced materials.</summary>
    public const string AtMost = "at most ";

    /// <summary>Tooltip for a margin that is only an upper bound.</summary>
    public const string MarginAtMostTooltip = "At most: this craft has materials with no purchase history, so the cost is only a lower bound and the real margin may be smaller.";

    /// <summary>The crafted-profit tab's title.</summary>
    public const string CraftedTab = "Crafted profit";

    /// <summary>The period choices of the crafted-profit tab, in order: 7, 30, 90 and 365 days, all time, then a custom number of days.</summary>
    public static readonly string[] CraftedPeriodLabels = { "7 days", "30 days", "90 days", "365 days", "All time", "Custom" };

    /// <summary>The number of days each preset period covers; null is all time and the last one is the custom choice (0 here, never used).</summary>
    public static readonly int?[] CraftedPeriodDays = { 7, 30, 90, 365, null, 0 };

    /// <summary>Index of the all-time choice.</summary>
    public const int CraftedAllTimeIndex = 4;

    /// <summary>Index of the custom choice.</summary>
    public const int CraftedCustomIndex = 5;

    /// <summary>Label of the custom number-of-days input.</summary>
    public const string CraftedCustomLabel = "last N days";

    /// <summary>Tooltip for the custom number-of-days input.</summary>
    public const string CraftedCustomTooltip = "Whole local calendar days, today included, from 1 to 36500. It is applied when you press Enter, press Tab or click elsewhere.";

    /// <summary>The one-line note stating how sales are matched to crafts.</summary>
    public const string CraftedRuleNote = "Oldest units are sold first; units without a recorded craft or purchase count as unknown origin.";

    /// <summary>Shown when the period has no crafted sales.</summary>
    public const string CraftedNone = "No sales of items you crafted in this period.";

    /// <summary>Label of the unknown-origin count.</summary>
    public const string CraftedUnknownLabel = "Unknown origin";

    /// <summary>Tooltip for the unknown-origin count.</summary>
    public const string CraftedUnknownTooltip = "Units sold with no craft or purchase left in the ledger to account for them (for example sold before tracking started). They count in the general pot and are never treated as crafted.";

    /// <summary>Label of the unattributable-sales count.</summary>
    public const string CraftedUnattributableLabel = "Sold together";

    /// <summary>Tooltip for the unattributable-sales count.</summary>
    public const string CraftedUnattributableTooltip = "Sales of several items at once, whose gil cannot be split per item. They cannot be traced to a craft, so they are left out of crafted profit and count in the general pot.";

    /// <summary>Label of the sales-without-gil count.</summary>
    public const string CraftedUnusableLabel = "No gil or amount";

    /// <summary>Tooltip for the sales-without-gil count.</summary>
    public const string CraftedUnusableTooltip = "Sales recorded without a gil value or a quantity. They use up the oldest units but add no revenue anywhere.";

    /// <summary>Tooltip for the general-pot figures.</summary>
    public const string CraftedGeneralTooltip = "Everything that is not a sale of a crafted unit: bought and resold units, unknown-origin units and sales of several items. Spend is every purchase in the period, materials included (the crafted cost counts them as cost basis).";

    /// <summary>Tooltip for a crafted figure that is only a bound.</summary>
    public const string CraftedAtLeastTooltip = "Some materials have no purchase history, so the cost is at least this and the profit at most this.";

    /// <summary>The By-item column for the material cost of crafted units sold.</summary>
    public const string ItemCraftedCostHeader = "Material cost of crafted units sold";

    /// <summary>The By-item column for the profit after materials.</summary>
    public const string ItemProfitAfterMaterialsHeader = "Profit after materials";

    /// <summary>Tooltip for the two crafted By-item columns.</summary>
    public const string ItemCraftedTooltip = "Only units that came from your own crafts, oldest units sold first. Profit after materials is what those units fetched minus their material cost. It is the gil figure: gathered materials count as free (see Crafted profit for the value figure).";

    /// <summary>Tooltip for the gil crafted-profit figures.</summary>
    public const string CraftedGilProfitTooltip = "What you spent in gil; gathered materials count as free.";

    /// <summary>Tooltip for the value crafted-profit figures.</summary>
    public const string CraftedValueProfitTooltip = "Gathered materials valued at the market price on the day you crafted; materials without market data are left out and the figure is a maximum.";

    /// <summary>Tooltip for the count of materials that could not be valued.</summary>
    public const string CraftedUnvaluedTooltip = "Gathered or unbought materials with no market data on the day of the craft. They are left out of the value cost, so the value profit is at most what is shown.";

    /// <summary>Shown on the Retainers tab when no retainer has been seen.</summary>
    public const string RetainersNone = "No retainer seen yet. Open a retainer once; it appears here shortly after you close it.";

    /// <summary>Shown under the Retainers tab's table: why the gil may be out of date.</summary>
    public const string RetainersStaleNote = "A retainer's gil is read while a retainer is open, so it may be out of date.";

    /// <summary>The right-click menu item of a retainer row.</summary>
    public const string ForgetRetainerItem = "Forget this retainer";

    /// <summary>The button that confirms forgetting a retainer.</summary>
    public const string ForgetRetainerYes = "Forget";

    /// <summary>The question asked before a retainer is forgotten.</summary>
    /// <param name="name">The retainer's name as the list shows it.</param>
    /// <param name="gil">The retainer's gil as the list shows it.</param>
    /// <returns>The text.</returns>
    public static string ForgetQuestion(string name, string gil) => $"Forget {name} (gil: {gil})?";

    /// <summary>Added to the question when older, hidden records of the retainer go with it.</summary>
    /// <param name="count">How many.</param>
    /// <returns>The text.</returns>
    public static string ForgetOlderRecords(int count) =>
        $"Also removes {CountText(count)} older hidden record(s) that look like this retainer.";

    /// <summary>The label of the Retainers tab's total row.</summary>
    public const string RetainersTotalLabel = "Total";

    /// <summary>The Entries tab's title. Was "All entries" until 2026-12-12 (v0.6.1), when the old Entries tab and the All entries tab became this one tab.</summary>
    public const string EntriesTab = "Entries";

    /// <summary>The Rewards tab's title.</summary>
    public const string RewardsTab = "Rewards";

    /// <summary>Shown above the Rewards table: the grouping is the game's message type and only probable.</summary>
    public const string RewardsNote = "Grouped by the game message that reported each reward. Leves and Duties are probable, not verified in game.";

    /// <summary>Shown when the Rewards tab has nothing in range.</summary>
    public const string RewardsNone = "No rewards recorded in this range.";

    /// <summary>The game message number of a reward, or a dash when it has none.</summary>
    /// <param name="messageId">The message, or null.</param>
    /// <returns>The text.</returns>
    public static string MessageText(uint? messageId) =>
        messageId is null ? "-" : messageId.Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>A whole number with thousands separators.</summary>
    /// <param name="count">The number.</param>
    /// <returns>The text.</returns>
    public static string CountText(int count) => count.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>The number of days a custom period asks for, kept to a sensible range.</summary>
    /// <param name="value">What was typed.</param>
    /// <returns>1 to 36500.</returns>
    public static int ClampCraftedDays(int value) => Math.Clamp(value, 1, 36500);

    /// <summary>Gil text with the at-least or at-most prefix when the figure is only a bound.</summary>
    /// <param name="value">The amount.</param>
    /// <param name="isBound">True when the figure is only a bound.</param>
    /// <param name="prefix">The prefix to use then.</param>
    /// <returns>The text.</returns>
    public static string BoundGil(long? value, bool isBound, string prefix) =>
        (isBound && value is not null ? prefix : string.Empty) + UiText.GilText(value);

    /// <summary>The column headers of the crafted-profit item table.</summary>
    public static readonly string[] CraftedTableHeaders =
        { "Item", "Q", "Units sold", "Revenue", "Material cost", "Gil profit", "Gil margin", "Value material cost", "Value profit", "Value margin", "Profit per unit" };

    /// <summary>The line saying where the period starts.</summary>
    /// <param name="start">The period start.</param>
    /// <returns>The text.</returns>
    public static string CraftedFromLine(DateTimeOffset start) =>
        "From " + LocalTime(start) + " (your time zone), by when each sale happened.";

    /// <summary>The totals block lines: units, revenue, then the gil figures and the value figures, at-least and at-most marked.</summary>
    /// <param name="c">The result.</param>
    /// <returns>The nine lines; <see cref="CraftedTotalsTooltips"/> holds the tooltip of each.</returns>
    public static string[] CraftedTotals(CraftedProfitResult c) => new[]
    {
        "Crafted units sold: " + c.UnitsSold.ToString(CultureInfo.InvariantCulture),
        "Revenue: " + UiText.GilText(c.Revenue),
        "Material cost: " + BoundGil(c.MaterialCost, c.CostIsAtLeast, AtLeast),
        "Gil profit: " + BoundGil(c.Profit, c.ProfitIsAtMost, AtMost),
        "Gil margin: " + (c.ProfitIsAtMost && c.Margin is not null ? AtMost : string.Empty) + MarginText(c.Margin),
        "Value material cost: " + BoundGil(c.ValueMaterialCost, c.ValueCostIsAtLeast, AtLeast),
        "Value profit: " + BoundGil(c.ValueProfit, c.ValueProfitIsAtMost, AtMost),
        "Value margin: " + (c.ValueProfitIsAtMost && c.ValueMargin is not null ? AtMost : string.Empty) + MarginText(c.ValueMargin),
        "Materials with no market value: " + c.UnvaluedMaterialCount.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>The tooltip of each line of <see cref="CraftedTotals"/>, in the same order; empty when a line has none.</summary>
    /// <param name="c">The result.</param>
    /// <returns>The nine tooltips.</returns>
    public static string[] CraftedTotalsTooltips(CraftedProfitResult c) => new[]
    {
        string.Empty,
        string.Empty,
        c.CostIsAtLeast ? CraftedAtLeastTooltip : string.Empty,
        CraftedGilProfitTooltip + (c.CostIsAtLeast ? "\n" + CraftedAtLeastTooltip : string.Empty),
        CraftedGilProfitTooltip,
        c.ValueCostIsAtLeast ? CraftedValueProfitTooltip + "\n" + CraftedUnvaluedTooltip : string.Empty,
        CraftedValueProfitTooltip + (c.ValueCostIsAtLeast ? "\n" + CraftedUnvaluedTooltip : string.Empty),
        CraftedValueProfitTooltip,
        CraftedUnvaluedTooltip,
    };

    /// <summary>The tooltip of the gil profit cell of a crafted-profit row.</summary>
    /// <param name="r">The row.</param>
    /// <returns>The text.</returns>
    public static string CraftedRowGilTooltip(CraftedItemRow r) =>
        CraftedGilProfitTooltip + (r.CostIsAtLeast ? "\n" + CraftedAtLeastTooltip : string.Empty);

    /// <summary>The tooltip of the value profit cell of a crafted-profit row.</summary>
    /// <param name="r">The row.</param>
    /// <returns>The text.</returns>
    public static string CraftedRowValueTooltip(CraftedItemRow r) =>
        CraftedValueProfitTooltip + (r.ValueCostIsAtLeast
            ? "\n" + CraftedUnvaluedTooltip + " (" + r.UnvaluedMaterialCount.ToString(CultureInfo.InvariantCulture) + " here)"
            : string.Empty);

    /// <summary>The general-pot line.</summary>
    /// <param name="c">The result.</param>
    /// <returns>The text.</returns>
    public static string CraftedGeneralLine(CraftedProfitResult c) =>
        "General pot: sold " + UiText.GilText(c.GeneralRevenue) + ", spent " + UiText.GilText(c.GeneralSpend);

    /// <summary>The value shown for the unknown-origin count.</summary>
    /// <param name="c">The result.</param>
    /// <returns>The text.</returns>
    public static string CraftedUnknownValue(CraftedProfitResult c) =>
        c.UnknownOriginUnits.ToString(CultureInfo.InvariantCulture) + " units in "
        + c.UnknownOriginSales.ToString(CultureInfo.InvariantCulture) + " sales, " + UiText.GilText(c.UnknownOriginRevenue) + " gil";

    /// <summary>The value shown for the sold-together count.</summary>
    /// <param name="c">The result.</param>
    /// <returns>The text.</returns>
    public static string CraftedUnattributableValue(CraftedProfitResult c) =>
        c.UnattributableSales.ToString(CultureInfo.InvariantCulture) + " sales, " + UiText.GilText(c.UnattributableRevenue) + " gil";

    /// <summary>The value shown for the sales-without-gil count.</summary>
    /// <param name="c">The result.</param>
    /// <returns>The text.</returns>
    public static string CraftedUnusableValue(CraftedProfitResult c) =>
        c.UnusableSales.ToString(CultureInfo.InvariantCulture) + " sales";

    /// <summary>A margin as a percentage with one decimal; a dash when there is none.</summary>
    /// <param name="margin">Profit over revenue, or null.</param>
    /// <returns>The text.</returns>
    public static string MarginText(decimal? margin) =>
        margin is null ? "-" : (margin.Value * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";

    /// <summary>The start of a "last N days" range: local midnight at the start of the day N-1 days before today.</summary>
    /// <param name="now">The current instant.</param>
    /// <param name="days">How many calendar days to show, today included; at least 1.</param>
    /// <param name="zone">The time zone whose calendar days are meant.</param>
    /// <returns>The range start, as an instant.</returns>
    public static DateTimeOffset DaysRangeStart(DateTimeOffset now, int days, TimeZoneInfo zone)
    {
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        var start = DateTime.SpecifyKind(today.AddDays(-(Math.Max(days, 1) - 1)), DateTimeKind.Unspecified);
        return new DateTimeOffset(start, zone.GetUtcOffset(start));
    }

    /// <summary>Tooltip for the days-shown control.</summary>
    public const string DaysShownTooltip = "Counts whole local calendar days, today included: 1 shows today only, 7 shows today and the six days before it, starting at local midnight. 0 shows everything.";

    /// <summary>Header of the history window's date column; the days are UTC days.</summary>
    public const string HistoryDateHeader = "Date (UTC)";

    /// <summary>Lead-in for the merge result's month list; month files are named by UTC month.</summary>
    public const string MonthsWritten = "Months written (UTC months): ";

    /// <summary>The main window's button that opens or closes the ledger window.</summary>
    public const string LedgerButton = "Ledger";

    /// <summary>Tooltip for the ledger button (the wording lives in the pure tip class so a test can read it).</summary>
    public const string LedgerButtonTooltip = GilTrackerTips.LedgerButton;

    /// <summary>The label of a venue filter that keeps everything.</summary>
    public const string AllVenues = "All venues";

    /// <summary>Venue names in filter order after "All venues".</summary>
    public static readonly LedgerVenue[] Venues =
    {
        LedgerVenue.MarketBoard, LedgerVenue.Retainer, LedgerVenue.Mannequin, LedgerVenue.Vendor,
    };

    /// <summary>Text for a venue.</summary>
    /// <param name="venue">The venue, or null.</param>
    /// <returns>The text.</returns>
    public static string Venue(LedgerVenue? venue) => venue switch
    {
        LedgerVenue.MarketBoard => "Market board",
        LedgerVenue.Retainer => "Retainer",
        LedgerVenue.Mannequin => "Mannequin",
        LedgerVenue.Vendor => "Vendor",
        _ => "-",
    };

    /// <summary>Text for an entry kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The text.</returns>
    public static string Kind(LedgerKind kind) => EntryKindRules.KindText(kind);

    /// <summary>Text for who wrote an entry.</summary>
    /// <param name="source">The source.</param>
    /// <returns>The text.</returns>
    public static string Source(LedgerSource source) => source switch
    {
        LedgerSource.Auto => "automatic",
        LedgerSource.AutoEdited => "automatic, edited",
        _ => "by hand",
    };

    /// <summary>Text for a quality.</summary>
    /// <param name="quality">The quality, or null.</param>
    /// <returns>The text.</returns>
    public static string QualityText(Quality? quality) => quality switch
    {
        Quality.Hq => "HQ",
        Quality.Nq => "NQ",
        _ => string.Empty,
    };

    /// <summary>Text for a gil label.</summary>
    /// <param name="label">The label, or null.</param>
    /// <returns>The text.</returns>
    public static string Label(GilLabel? label) => label switch
    {
        null => "Other",
        GilLabel.CompanyChest => "Company chest",
        GilLabel.ChocoboTaxi => "Chocobo taxi",
        GilLabel.UntrackedChange => ReviewText.UntrackedLabel,
        GilLabel l => l.ToString(),
    };

    /// <summary>Text for why a label is what it is.</summary>
    /// <param name="basis">The basis, or null.</param>
    /// <returns>The text; empty when there is none.</returns>
    public static string Basis(LabelBasis? basis) => basis switch
    {
        LabelBasis.GameMessage => "from a game message",
        LabelBasis.Context => "probable, from what you were doing",
        LabelBasis.User => "set by you",
        _ => string.Empty,
    };

    /// <summary>Short text for a machine-readable note.</summary>
    /// <param name="note">The note.</param>
    /// <returns>The text.</returns>
    public static string Note(LedgerNote note) => note switch
    {
        LedgerNote.GilMismatch => "gil change differs from the amount",
        LedgerNote.NoGilSeen => "no gil change seen",
        LedgerNote.NoConfirmation => "not confirmed by the game",
        LedgerNote.PriceFromGilOnly => "price taken from the gil change",
        LedgerNote.PriceUnknown => "price unknown",
        LedgerNote.TaxIncludedInPrice => "tax included in price",
        LedgerNote.TaxUnknown => "tax unknown",
        LedgerNote.TaxMismatch => "tax differs from the usual rate",
        LedgerNote.QuantityMismatch => "quantities differed",
        LedgerNote.QuantityUnknown => "quantity unknown",
        LedgerNote.CraftFailed => "craft failed",
        LedgerNote.MultiProduct => "several products",
        LedgerNote.SoldTogether => "sold together",
        LedgerNote.FromGameMessage => "from a game message",
        LedgerNote.UnverifiedMessage => "message not yet verified",
        LedgerNote.InventoryConfirmed => "confirmed by the retainer's items",
        LedgerNote.InventoryMismatch => "the retainer's items disagree",
        LedgerNote.BuyBack => "buy-back",
        LedgerNote.ProbableCause => "probable cause",
        LedgerNote.MergedFrom => "merged from another ledger",
        LedgerNote.Unexplained => "unexplained",
        LedgerNote.NeedsReview => "Needs a look",
        LedgerNote.MessageDemoted => "message row no longer trusted",
        _ => note.ToString(),
    };

    /// <summary>The notes of an entry as one line.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The text; empty when there are no notes.</returns>
    public static string Notes(LedgerEntry entry) => string.Join("; ", entry.Notes.Select(Note));

    /// <summary>A time in the player's local time zone.</summary>
    /// <param name="at">The instant.</param>
    /// <returns>The text.</returns>
    public static string LocalTime(DateTimeOffset at) =>
        TimeZoneInfo.ConvertTime(at, TimeZoneInfo.Local).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>Signed gil with thousands separators; null is a dash.</summary>
    /// <param name="value">The amount, or null.</param>
    /// <returns>The text.</returns>
    public static string SignedGil(long? value) =>
        value is null ? UiText.GilText(null) : (value.Value > 0 ? "+" : string.Empty) + UiText.GilText(value);

    /// <summary>Gil text with the inferred mark in front when any inferred entry is included.</summary>
    /// <param name="value">The amount.</param>
    /// <param name="inferredCount">How many inferred entries it includes.</param>
    /// <returns>The text.</returns>
    public static string WithMark(long? value, int inferredCount) =>
        (inferredCount > 0 ? InferredMarker : string.Empty) + UiText.GilText(value);

    /// <summary>The tooltip for a number that includes inferred entries.</summary>
    /// <param name="inferredCount">How many inferred entries.</param>
    /// <param name="inferredGil">The gil they moved.</param>
    /// <returns>The text.</returns>
    public static string InferredTotalTooltip(int inferredCount, long inferredGil) =>
        "Includes " + inferredCount.ToString(CultureInfo.InvariantCulture) + " inferred entries ("
        + UiText.GilText(inferredGil) + " gil).";

    /// <summary>An item line as text, for example <c>3x Iron Ore (HQ)</c>.</summary>
    /// <param name="names">Item names.</param>
    /// <param name="line">The line.</param>
    /// <returns>The text.</returns>
    public static string ItemLineText(IItemNames names, ItemLine line) =>
        line.Quantity.ToString(CultureInfo.InvariantCulture) + "x " + names.NameOf(line.ItemId)
        + (line.Quality == Quality.Hq ? " (HQ)" : string.Empty);

    /// <summary>An entry's item as text: its name and quality, or its components, or a dash.</summary>
    /// <param name="names">Item names.</param>
    /// <param name="entry">The entry.</param>
    /// <returns>The text.</returns>
    public static string ItemText(IItemNames names, LedgerEntry entry)
    {
        if (entry.ItemId is { } id)
        {
            return names.NameOf(id) + (entry.Quality == Quality.Hq ? " (HQ)" : string.Empty);
        }

        return entry.Components.Count > 0
            ? string.Join(", ", entry.Components.Select(c => ItemLineText(names, c)))
            : "-";
    }
}

/// <summary>
/// The ledger window: the entries list, the three views (per item, per craft, per day) with their market
/// comparison, the gil changes with no item in their own section, the venue filter, the CSV export and the doorway to
/// the entry editor and the merge dialog. It reads stored ledger data only and never fetches anything. Compile-checked
/// only: how it looks and behaves in game is unverified.
/// </summary>
public sealed class LedgerWindow : Window
{
    private const int DefaultDays = 30;
    private const int MaxRows = 1000;
    private const float WhatColumnWidth = 220f;
    private const double RefreshSeconds = 5.0;
    private const double BuildRetrySeconds = 5.0;
    private const double CharacterListSeconds = 5.0;
    private static readonly Vector4 WarnColor = new(1f, 0.75f, 0.3f, 1f);
    private static readonly Vector4 InferredColor = new(0.55f, 0.75f, 1f, 1f);

    // Column header tooltips, one per column in column order; null for a column with no visible header.
    private static readonly string?[] EntryHeaderTips =
    {
        LedgerTips.ColEntryTime, LedgerTips.ColEntryInferred, LedgerTips.ColEntryWhat, LedgerTips.ColEntryItem,
        LedgerTips.ColEntryQty, LedgerTips.ColEntryUnitPrice, LedgerTips.ColEntryTax, LedgerTips.ColEntryGil,
        LedgerTips.ColEntryVenue, LedgerTips.ColEntryMarket, LedgerTips.ColEntryNotes, LedgerTips.ColActions,
    };

    private static readonly string?[] ItemHeaderTips =
    {
        LedgerTips.ColItemItem, LedgerTips.ColItemQuality, LedgerTips.ColItemBought, LedgerTips.ColItemSpent,
        LedgerTips.ColItemSold, LedgerTips.ColItemMade, LedgerTips.ColItemCrafted, LedgerTips.ColItemAvgBuy,
        LedgerTips.ColItemAvgSale, LedgerTips.ColItemProfit, LedgerTips.ColItemVsMarket, LedgerTips.ColItemNoGil,
        LedgerWindowText.ItemCraftedTooltip, LedgerWindowText.ItemCraftedTooltip,
    };

    private static readonly string?[] CraftedHeaderTips =
    {
        LedgerTips.ColCraftedItem, LedgerTips.ColCraftedQuality, LedgerTips.ColCraftedUnits, LedgerTips.ColCraftedRevenue,
        LedgerTips.ColCraftedMaterialCost, LedgerTips.ColCraftedGilProfit, LedgerTips.ColCraftedGilMargin,
        LedgerTips.ColCraftedValueMaterialCost, LedgerTips.ColCraftedValueProfit, LedgerTips.ColCraftedValueMargin,
        LedgerTips.ColCraftedProfitPerUnit,
    };

    private static readonly string?[] CraftHeaderTips =
    {
        LedgerTips.ColCraftTime, LedgerTips.ColCraftMade, LedgerTips.ColCraftMaterials, LedgerTips.ColCraftMaterialCost,
        LedgerTips.ColCraftCostPerUnit, LedgerTips.ColCraftAvgSale, LedgerTips.ColCraftMargin, LedgerTips.ColCraftMarketMargin,
    };

    private static readonly string?[] ProductHeaderTips =
    {
        LedgerTips.ColProductProduct, LedgerTips.ColProductQuality, LedgerTips.ColProductUnits,
        LedgerTips.ColProductTotalCost, LedgerTips.ColProductCostPerUnit,
    };

    private static readonly string?[] DayHeaderTips =
    {
        LedgerTips.ColDayDay, LedgerTips.ColDaySpent, LedgerTips.ColDayMade, LedgerTips.ColDayNet,
        LedgerTips.ColDayOtherGil, LedgerTips.ColDayEntries, LedgerTips.ColDayInferred, LedgerTips.ColDayNoGil,
    };

    private static readonly string?[] RetainerHeaderTips =
    {
        RetainerTips.ColRetainer, RetainerTips.ColGil, RetainerTips.ColListings, RetainerTips.ColLastSeen,
    };

    // The Entries tab's columns are the EntryColumn values, in order.
    private static readonly EntryColumn[] EntryColumnOrder = Enum.GetValues<EntryColumn>();
    private static readonly string?[] AllHeaderTips = EntryColumnOrder.Select(c => (string?)EntriesColumns.HeaderTip(c)).ToArray();

    private static readonly string?[] RewardHeaderTips =
    {
        LedgerTips.ColRewardGroup, LedgerTips.ColEntryTime, LedgerTips.ColEntryGil, LedgerTips.ColRewardMessage, LedgerTips.ColActions,
    };

    // Shown for a crafted-profit totals line only when LedgerWindowText gives that line no tooltip of its own.
    private static readonly string?[] TotalsFallbackTips =
    {
        LedgerTips.CraftedUnitsLine, LedgerTips.CraftedRevenueLine, LedgerTips.CraftedMaterialCostLine, null, null,
        LedgerTips.CraftedValueMaterialCostLine, null, null, null,
    };

    private readonly ILedgerStore _store;
    private readonly Func<MarketLookup> _marketFactory;
    private readonly IItemNames _names;
    private readonly IClock _clock;
    private readonly Func<CharacterKey?> _currentCharacter;
    private readonly LedgerEntryEditor _editor;
    private readonly LedgerMergeDialog _mergeDialog;
    private readonly IPluginLog _log;

    private CharacterKey? _chosen;
    private int _days = DefaultDays;
    private int _venueIndex;
    private int _craftedPeriod = 1;
    private int _craftedCustomDays = 14;
    private readonly PendingEdit<int> _pendingInts = new();
    private bool _newestFirst = true;
    private bool _showDeleted;
    private readonly TrackerSettings? _settings;
    private readonly Action? _saveSettings;
    private HashSet<EntryColumn> _hiddenColumns;
    private EntryColumn? _entrySort;
    private bool _entrySortDescending;
    // The saved choices are pushed into ImGui's own table state before it is read back.
    private bool _pushColumns = true;
    private bool _pushSort = true;
    private IReadOnlyList<AllLine>? _sortedFrom;
    private IReadOnlyList<AllLine> _sortedLines = Array.Empty<AllLine>();
    private (EntryColumn? Column, bool Descending) _sortedBy;
    private Guid? _selectedEntry;
    private bool _dirty = true;
    private DateTimeOffset _lastRefresh = DateTimeOffset.MinValue;
    private Snapshot? _snap;
    private string _exportLine = string.Empty;
    private bool _exportFailed;
    private bool _drawFailureLogged;
    private bool _buildFailureLogged;
    private readonly TimedValue<IReadOnlyList<CharacterKey>> _characters;
    private readonly RetryGate _buildRetry = new(TimeSpan.FromSeconds(BuildRetrySeconds));
    private readonly Func<ThemeSettings>? _getTheme;
    private readonly Func<IReadOnlyList<RetainerSnapshot>>? _getRetainers;
    private readonly Action<Guid>? _forgetRetainer;
    private ForgetRequest? _forget;
    private bool _openForget;
    private readonly Func<CharacterKey, IReadOnlyList<GilSnapshot>>? _getReadings;
    private bool _auditFailureLogged;
    private IDisposable? _style;

    /// <summary>Creates the window, closed.</summary>
    /// <param name="store">The ledger store, read only here.</param>
    /// <param name="market">Makes a fresh market lookup; called once per rebuild so cached figures never go stale.</param>
    /// <param name="names">Item id to name.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="currentCharacter">The logged-in character's key, or null when none is known.</param>
    /// <param name="editor">The add, edit, delete and restore form.</param>
    /// <param name="mergeDialog">The merge dialog.</param>
    /// <param name="log">The plugin log.</param>
    /// <param name="getTheme">Reads the colour theme settings, or null for the default theme.</param>
    /// <param name="getRetainers">Reads the stored retainer snapshots for the Retainers tab, or null for none. Called once per rebuild, never per frame.</param>
    /// <param name="getReadings">Reads one character's stored gil readings for the audit line, or null for none (then no audit line is drawn). Called once per rebuild, never per frame.</param>
    /// <param name="forgetRetainer">Forgets a stored retainer of the logged-in character once the player has confirmed it, or null to offer no such menu.</param>
    /// <param name="settings">Holds the Entries table's sort and hidden columns, or null to remember neither.</param>
    /// <param name="saveSettings">Saves the settings after the sort or the columns change, or null.</param>
    public LedgerWindow(
        ILedgerStore store,
        Func<MarketLookup> market,
        IItemNames names,
        IClock clock,
        Func<CharacterKey?> currentCharacter,
        LedgerEntryEditor editor,
        LedgerMergeDialog mergeDialog,
        IPluginLog log,
        Func<ThemeSettings>? getTheme = null,
        Func<IReadOnlyList<RetainerSnapshot>>? getRetainers = null,
        Func<CharacterKey, IReadOnlyList<GilSnapshot>>? getReadings = null,
        Action<Guid>? forgetRetainer = null,
        TrackerSettings? settings = null,
        Action? saveSettings = null)
        : base("Luna Gil Tracker: ledger###LGTLedger")
    {
        _settings = settings;
        _saveSettings = saveSettings;
        _hiddenColumns = EntriesColumns.Hidden(settings?.EntriesHiddenColumns);
        (_entrySort, _entrySortDescending) =
            EntriesColumns.SavedSort(settings?.EntriesSortColumn, settings?.EntriesSortDescending ?? false, _hiddenColumns);
        _store = store;
        _characters = new TimedValue<IReadOnlyList<CharacterKey>>(TimeSpan.FromSeconds(CharacterListSeconds), () => _store.Characters());
        _marketFactory = market;
        _names = names;
        _clock = clock;
        _currentCharacter = currentCharacter;
        _editor = editor;
        _mergeDialog = mergeDialog;
        _log = log;
        _getTheme = getTheme;
        _getRetainers = getRetainers;
        _getReadings = getReadings;
        _forgetRetainer = forgetRetainer;
        _editor.Changed += MarkDirty;
        _mergeDialog.Changed += MarkDirty;
        Size = new Vector2(980, 560);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(640, 320), MaximumSize = new Vector2(4000, 4000) };
    }

    /// <inheritdoc />
    public override void PreDraw()
    {
        _style?.Dispose();
        _style = LedgerStyle.Push(ThemeResolver.Resolve(_getTheme?.Invoke()));
    }

    /// <inheritdoc />
    public override void PostDraw()
    {
        _style?.Dispose();
        _style = null;
    }

    /// <summary>Draws the window. Never throws; a failure is logged once.</summary>
    public override void Draw()
    {
        try
        {
            DrawInner();
        }
        catch (Exception ex)
        {
            if (!_drawFailureLogged)
            {
                _drawFailureLogged = true;
                _log.Error("[LGT] Ledger window draw failed: {Error}", LogScrub.Error(ex));
            }
        }
    }

    private void MarkDirty()
    {
        _dirty = true;
        _characters.Invalidate();
    }

    private CharacterKey? Selected => _chosen ?? _currentCharacter();

    private void DrawInner()
    {
        var character = Selected;
        if (character is null)
        {
            ImGui.TextUnformatted(LedgerWindowText.NoCharacter);
            DrawLedgerPicker(null);
            return;
        }

        // The picker is drawn first so a failing build can never take it away.
        DrawLedgerPicker(character);
        RefreshIfNeeded(character.Value);
        var snap = _snap;
        if (snap is null)
        {
            if (_buildRetry.Failed)
            {
                ImGui.TextDisabled(LedgerWindowText.BuildFailed);
                if (ImGui.IsItemHovered())
                {
                    Tip.Show(LedgerWindowText.BuildFailedTooltip);
                }
            }

            return;
        }

        DrawBanner(snap);
        DrawControls(snap);
        if (!ImGui.BeginTabBar("##ledgerTabs"))
        {
            return;
        }

        try
        {
            DrawTab(LedgerWindowText.EntriesTab, LedgerTips.TabEntries, () => DrawEntriesTab(snap));
            DrawTab("By item", LedgerTips.TabByItem, () => DrawPerItem(snap));
            DrawTab("By craft", LedgerTips.TabByCraft, () => DrawPerCraft(snap));
            DrawTab(LedgerWindowText.CraftedTab, LedgerTips.TabCraftedProfit, () => DrawCrafted(snap));
            DrawTab("By day", LedgerTips.TabByDay, () => DrawPerDay(snap));
            DrawTab("Other gil", LedgerTips.TabOtherGil, () => DrawOther(snap));
            DrawTab("Retainers", RetainerTips.TabRetainers, () => DrawRetainers(snap));
            DrawTab(LedgerWindowText.RewardsTab, LedgerTips.TabRewards, () => DrawRewards(snap));
        }
        finally
        {
            ImGui.EndTabBar();
        }
    }

    /// <summary>
    /// Draws the table's header row the way TableHeadersRow does, one header cell per column, and gives each cell its
    /// tooltip. Works with resizable tables because each header cell is a real item that can be hovered.
    /// </summary>
    private static void DrawHeaders(string?[] tips)
    {
        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        for (var i = 0; i < tips.Length; i++)
        {
            // False for a hidden or scrolled-out column: its header would not be drawn, and its tip would land on the one before.
            if (!ImGui.TableSetColumnIndex(i))
            {
                continue;
            }

            ImGui.TableHeader(ImGui.TableGetColumnName(i));
            Tip.Last(tips[i]);
        }
    }

    private static void DrawTab(string title, string tip, Action body)
    {
        var open = ImGui.BeginTabItem(title);
        Tip.Last(tip);
        if (!open)
        {
            return;
        }

        try
        {
            var visible = ImGui.BeginChild("##body" + title, Vector2.Zero, false);
            try
            {
                if (visible)
                {
                    body();
                }
            }
            finally
            {
                // EndChild is required even when BeginChild returned false.
                ImGui.EndChild();
            }
        }
        finally
        {
            ImGui.EndTabItem();
        }
    }

    private void DrawLedgerPicker(CharacterKey? current)
    {
        // Listed from disk at most every few seconds (and after an edit or merge), not every frame.
        var characters = _characters.Get(_clock.UtcNow);
        if (characters.Count == 0 && current is null)
        {
            return;
        }

        ImGui.SetNextItemWidth(260f * ImGuiHelpers.GlobalScale);
        var pickerOpen = ImGui.BeginCombo("Ledger##ledgerPick", current?.ToDisplayString() ?? "(none)");
        Tip.Last(LedgerTips.LedgerPicker);
        if (!pickerOpen)
        {
            return;
        }

        try
        {
            if (_currentCharacter() is { } me && ImGui.Selectable(me.ToDisplayString() + "  (logged in)"))
            {
                _chosen = null;
                _dirty = true;
            }

            foreach (var c in characters)
            {
                if (ImGui.Selectable(c.ToDisplayString() + "##pick"))
                {
                    _chosen = c;
                    _dirty = true;
                }
            }
        }
        finally
        {
            ImGui.EndCombo();
        }
    }

    private static void DrawBanner(Snapshot snap)
    {
        if (snap.ReadOnly)
        {
            ImGui.TextColored(WarnColor, LedgerWindowText.ReadOnlyBanner);
        }

        foreach (var problem in snap.Problems)
        {
            ImGui.TextColored(WarnColor, problem);
        }

        // One quiet audit line, from the cached snapshot. Muted when there is nothing to look at, the warning colour otherwise.
        if (snap.Audit is { } audit)
        {
            if (audit.Quiet)
            {
                ImGui.TextDisabled(audit.Text);
            }
            else
            {
                ImGui.TextColored(WarnColor, audit.Text);
            }

            Tip.Last(LedgerTips.AuditLine);
        }
    }

    private void DrawControls(Snapshot snap)
    {
        var venueNames = new[] { LedgerWindowText.AllVenues }
            .Concat(LedgerWindowText.Venues.Select(v => LedgerWindowText.Venue(v)))
            .ToArray();
        ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
        var venueOpen = ImGui.BeginCombo("##venue", venueNames[_venueIndex]);
        Tip.Last(LedgerTips.VenueFilter);
        if (venueOpen)
        {
            try
            {
                for (var i = 0; i < venueNames.Length; i++)
                {
                    if (ImGui.Selectable(venueNames[i] + "##v" + i.ToString(CultureInfo.InvariantCulture)))
                    {
                        _venueIndex = i;
                        _dirty = true;
                    }

                    Tip.Last(i == 0 ? LedgerTips.VenueOptionAll : OptionTips.Venue(LedgerWindowText.Venues[i - 1]));
                }
            }
            finally
            {
                ImGui.EndCombo();
            }
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(110f * ImGuiHelpers.GlobalScale);
        var days = _pendingInts.Read("##daysShown", _days);
        var daysChanged = ImGui.InputInt("days shown (0 = all)##daysShown", ref days, 1, 10);
        if (_pendingInts.Update("##daysShown", _days, days, daysChanged, ImGui.IsItemActive(), ImGui.IsItemDeactivatedAfterEdit(), ImGui.IsKeyPressed(ImGuiKey.Escape), out var daysCommit))
        {
            _days = Math.Clamp(daysCommit, 0, 36500);
            _dirty = true;
        }

        if (ImGui.IsItemHovered())
        {
            Tip.Show(LedgerWindowText.DaysShownTooltip);
        }

        ImGui.SameLine();
        var newest = _newestFirst;
        if (ImGui.Checkbox("Newest first", ref newest))
        {
            _newestFirst = newest;
            _dirty = true;
        }

        Tip.Last(LedgerTips.NewestFirst);

        ImGui.SameLine();
        var deleted = _showDeleted;
        if (ImGui.Checkbox("Show deleted", ref deleted))
        {
            _showDeleted = deleted;
            _dirty = true;
        }

        Tip.Last(LedgerTips.ShowDeleted);

        if (snap.ReadOnly)
        {
            ImGui.BeginDisabled();
        }

        try
        {
            if (ImGui.Button("Add entry"))
            {
                _editor.ShowAdd(snap.Character);
            }

            Tip.Last(LedgerTips.AddEntry);
        }
        finally
        {
            if (snap.ReadOnly)
            {
                ImGui.EndDisabled();
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Export CSV"))
        {
            ExportCsv(snap);
        }

        Tip.Last(LedgerTips.ExportCsv);

        ImGui.SameLine();
        if (snap.ReadOnly)
        {
            ImGui.BeginDisabled();
        }

        try
        {
            if (ImGui.Button("Merge ledgers"))
            {
                _mergeDialog.Open();
            }

            Tip.Last(LedgerTips.MergeLedgers);
        }
        finally
        {
            if (snap.ReadOnly)
            {
                ImGui.EndDisabled();
            }
        }

        if (_exportLine.Length > 0)
        {
            if (_exportFailed)
            {
                ImGui.TextColored(WarnColor, _exportLine);
            }
            else
            {
                ImGui.TextWrapped(_exportLine);
            }
        }
    }

    private void ExportCsv(Snapshot snap)
    {
        try
        {
            var directory = _store.ExportDirectory;
            if (string.IsNullOrWhiteSpace(directory))
            {
                _exportFailed = true;
                _exportLine = "There is no export folder, so nothing was written.";
                return;
            }

            Directory.CreateDirectory(directory);
            var stamp = TimeZoneInfo.ConvertTime(_clock.UtcNow, TimeZoneInfo.Local)
                .ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var stem = "ledger-" + LedgerCodec.CharacterFolder(snap.Character) + "-" + stamp;
            var path = Path.Combine(directory, stem + ".csv");
            for (var n = 2; File.Exists(path); n++)
            {
                path = Path.Combine(directory, stem + "-" + n.ToString(CultureInfo.InvariantCulture) + ".csv");
            }

            var csv = LedgerCsv.Write(snap.Revisions, _names, TimeZoneInfo.Local);
            File.WriteAllBytes(path, LedgerCsv.ToBytes(csv));
            _exportFailed = false;
            _exportLine = "Exported to " + path;
        }
        catch (Exception ex)
        {
            _exportFailed = true;
            _exportLine = "The export failed: " + ex.Message;
            _log.Error("[LGT] Ledger CSV export failed: {Error}", LogScrub.Error(ex));
        }
    }

    private void RefreshIfNeeded(CharacterKey character)
    {
        var now = _clock.UtcNow;
        if (!_dirty && _snap is not null && _snap.Character.Equals(character)
            && (now - _lastRefresh).TotalSeconds < RefreshSeconds)
        {
            return;
        }

        if (!_buildRetry.CanTry(now))
        {
            return;
        }

        _dirty = false;
        _lastRefresh = now;
        try
        {
            var built = Build(character, now);
            // The selected entry belongs to one ledger; a rebuild for another character must not carry it across.
            if (_snap is null || !_snap.Character.Equals(built.Character))
            {
                _selectedEntry = null;
            }

            _snap = built;
            _buildRetry.Reset();
            _buildFailureLogged = false;
        }
        catch (Exception ex)
        {
            // Clear the old snapshot so one character's figures are never shown under another; try again after a pause.
            _snap = null;
            _dirty = true;
            _buildRetry.RecordFailure(now);
            if (!_buildFailureLogged)
            {
                _buildFailureLogged = true;
                _log.Error("[LGT] Could not build the ledger: {Error}", LogScrub.Error(ex));
            }
        }
    }

    private Snapshot Build(CharacterKey character, DateTimeOffset now)
    {
        var load = _store.Load(character);
        var from = _days > 0 ? LedgerWindowText.DaysRangeStart(now, _days, TimeZoneInfo.Local) : (DateTimeOffset?)null;
        LedgerVenue? venue = _venueIndex == 0 ? null : LedgerWindowText.Venues[_venueIndex - 1];
        var market = _marketFactory();
        var query = new LedgerViewQuery(character, TimeZoneInfo.Local, from, null, venue, _newestFirst, market);
        var scope = new MarketScope(ScopeKind.World, character.HomeWorld);

        var current = load.Revisions
            .GroupBy(r => r.Id)
            .Select(LedgerCurrentRevision.Of)
            .Where(e => e.Character.Equals(character)
                && (from is null || e.At >= from)
                && (_showDeleted || !e.Deleted))
            .ToArray();
        var ordered = _newestFirst ? current.OrderByDescending(e => e.At) : current.OrderBy(e => e.At);
        var rows = ordered.Select(e => RowOf(e, scope, market)).ToArray();
        var others = rows.Where(r => OtherGilViews.Includes(r.Entry)).ToArray();

        return new Snapshot(
            character,
            load.Revisions,
            load.State != LedgerLoadState.Ok,
            load.Problems,
            others,
            LedgerViews.PerItem(load.Revisions, query),
            LedgerViews.PerCraft(load.Revisions, query),
            LedgerViews.PerDay(load.Revisions, query),
            CraftedProfit.ForDays(load.Revisions, character, TimeZoneInfo.Local, now, CraftedDaysNow(), market, scope),
            ReadRetainers(now),
            AllEntriesOf(load.Revisions, query, scope, market),
            RewardsOf(load.Revisions, query),
            OtherGilViews.Build(load.Revisions, query),
            AuditOf(character, load.Revisions));
    }

    // The audit is worked out once per rebuild with the rest of the snapshot (every 5 seconds at most), never per frame. A failing
    // read or computation hides the line instead of taking the window down, and is logged once.
    private AuditLineView? AuditOf(CharacterKey character, IReadOnlyList<LedgerEntry> revisions)
    {
        if (_getReadings is null)
        {
            return null;
        }

        try
        {
            return AuditLineView.Of(GilAudit.Compute(revisions, _getReadings(character), character));
        }
        catch (Exception ex)
        {
            if (!_auditFailureLogged)
            {
                _auditFailureLogged = true;
                _log.Error("[LGT] Could not work out the ledger audit line: {Error}", LogScrub.Error(ex));
            }

            return null;
        }
    }

    // Built once per rebuild with the rest of the snapshot, never per frame.
    private AllList AllEntriesOf(IReadOnlyList<LedgerEntry> revisions, LedgerViewQuery query, MarketScope scope, MarketLookup market)
    {
        var view = AllEntriesViews.Build(revisions, query, _showDeleted);
        var numbers = EntryNumbers.Of(revisions, query.Character);
        var lines = view.Rows.Select(r =>
        {
            var e = r.Entry;
            var what = EntryKindRules.WhatSuffix(e, LedgerWindowText.Label) ?? LedgerWindowText.ItemText(_names, e);
            var status = new List<string>();
            if (e.Source != LedgerSource.Auto)
            {
                status.Add(LedgerWindowText.Source(e.Source));
            }

            if (e.Confidence == Confidence.Inferred)
            {
                status.Add("inferred");
            }

            if (r.NeedsReview)
            {
                status.Add(LedgerWindowText.Note(LedgerNote.NeedsReview));
            }

            var number = numbers.TryGetValue(e.Id, out var n) ? n : 0;
            var marketText = MarketTextOf(e, scope, market, out var median);
            var statusText = string.Join("; ", status);
            var notes = LedgerWindowText.Notes(e);
            var type = LedgerWindowText.Kind(e.Kind) + (e.Deleted ? " (deleted)" : string.Empty);
            var venue = LedgerWindowText.Venue(e.Venue);
            return new AllLine(
                r,
                number > 0 ? EntryNumbers.Text(number) : "-",
                number > 0 ? EntryNumbers.IdLine(number, e.Id) : "Entry id " + EntryNumbers.ShortId(e.Id),
                LedgerWindowText.LocalTime(e.At),
                type,
                what,
                e.Label is not null && LedgerWindowText.Basis(e.LabelBasis).Length > 0 ? "Label " + LedgerWindowText.Basis(e.LabelBasis) + "." : string.Empty,
                LedgerWindowText.SignedGil(e.GilDelta),
                venue,
                statusText,
                e.Quantity.ToString(CultureInfo.InvariantCulture),
                UiText.GilText(e.UnitPrice),
                UiText.GilText(e.Tax),
                marketText,
                notes,
                e.Id.ToString(),
                (number > 0 ? EntryNumbers.Text(number) : "-") + "##row",
                // Sorting is by value: no number, "-", no gil, no venue and no units all count as no value.
                new EntrySortKeys(
                    number > 0 ? number : null, e.At, type, what == "-" ? null : what, e.GilDelta, e.Venue is null ? null : venue,
                    statusText, e.Quantity > 0 ? e.Quantity : null, e.UnitPrice, e.Tax, median, notes));
        }).ToArray();
        return new AllList(lines, view);
    }

    private static RewardList RewardsOf(IReadOnlyList<LedgerEntry> revisions, LedgerViewQuery query)
    {
        var view = RewardsViews.Build(revisions, query);
        var lines = view.Rows.Select(r => new RewardLine(
            r, LedgerWindowText.LocalTime(r.Entry.At), RewardGroups.Name(r.Group),
            LedgerWindowText.SignedGil(r.Entry.GilDelta), LedgerWindowText.MessageText(r.Entry.LogMessageId))).ToArray();
        return new RewardList(lines, view);
    }

    // One read per rebuild. A failing source gives an empty list, so the tab never takes the rest of the window down.
    private RetainerList ReadRetainers(DateTimeOffset now)
    {
        try
        {
            var snapshots = _getRetainers?.Invoke() ?? Array.Empty<RetainerSnapshot>();
            var rows = RetainerGilView.Rows(snapshots)
                .Select(r => new RetainerLine(
                    r, UiText.AgoText(now - r.LastSeen), snapshots.Count - RetainerGilView.Without(snapshots, r.RetainerKey).Count - 1))
                .ToArray();
            return new RetainerList(rows, RetainerGilView.Total(snapshots), rows.Sum(r => r.Row.ListingCount));
        }
        catch (Exception ex)
        {
            _log.Error("[LGT] Could not read the retainer list: {Error}", LogScrub.Error(ex));
            return new RetainerList(Array.Empty<RetainerLine>(), 0, 0);
        }
    }

    // The market median that day for a purchase or a sale; empty for every other kind.
    private static string MarketTextOf(LedgerEntry e, MarketScope scope, MarketLookup lookup, out long? median)
    {
        median = null;
        if (e.Kind is LedgerKind.Purchase or LedgerKind.Sale && e.ItemId is { } id)
        {
            var figures = lookup.DayFor(scope, id, e.Quality ?? Quality.Nq, DateOnly.FromDateTime(e.At.UtcDateTime));
            median = figures?.Median;
            return figures is null
                ? LedgerWindowText.NoMarketData
                : "median " + UiText.GilText(figures.Median);
        }

        return string.Empty;
    }

    private EntryRow RowOf(LedgerEntry e, MarketScope scope, MarketLookup lookup) =>
        new(e, LedgerWindowText.ItemText(_names, e), MarketTextOf(e, scope, lookup, out _), LedgerWindowText.Notes(e));

    // Outer size of a vertically scrolling table: the height left in the tab, never less than the floor (in unscaled pixels). The share
    // below 1 leaves room for a second section under the table. Without ScrollY and a height the header cannot stay put.
    private static Vector2 TableSize(float floor, float share = 1f) =>
        new(0f, Math.Max(ImGui.GetContentRegionAvail().Y * share, floor * ImGuiHelpers.GlobalScale));

    private void DrawEntries(Snapshot snap, IReadOnlyList<EntryRow> rows, string tableId)
    {
        if (rows.Count == 0)
        {
            ImGui.TextDisabled("Nothing recorded in this range.");
            return;
        }

        if (rows.Count > MaxRows)
        {
            ImGui.TextDisabled("Showing the first " + MaxRows.ToString(CultureInfo.InvariantCulture) + " of "
                + rows.Count.ToString(CultureInfo.InvariantCulture) + " entries. Narrow the days shown to see others.");
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit
            | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY;
        if (!ImGui.BeginTable(tableId, 12, flags, TableSize(80f)))
        {
            return;
        }

        try
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Time");
            ImGui.TableSetupColumn(LedgerWindowText.InferredMarker);
            ImGui.TableSetupColumn("What");
            ImGui.TableSetupColumn("Item");
            ImGui.TableSetupColumn("Qty");
            ImGui.TableSetupColumn("Unit price");
            ImGui.TableSetupColumn("Tax");
            ImGui.TableSetupColumn("Gil");
            ImGui.TableSetupColumn("Venue");
            ImGui.TableSetupColumn("Market that day");
            ImGui.TableSetupColumn("Notes");
            ImGui.TableSetupColumn("##actions");
            DrawHeaders(EntryHeaderTips);

            foreach (var row in rows.Take(MaxRows))
            {
                // Keyed by the entry's own id, not its position, so a refresh between press and release cannot move a click to another entry.
                ImGui.PushID(row.Entry.Id.ToString());
                try
                {
                    DrawEntryRow(snap, row);
                }
                finally
                {
                    ImGui.PopID();
                }
            }
        }
        finally
        {
            ImGui.EndTable();
        }
    }

    private void DrawEntryRow(Snapshot snap, EntryRow row)
    {
        var e = row.Entry;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.LocalTime(e.At));
        ImGui.TableNextColumn();
        if (e.Confidence == Confidence.Inferred)
        {
            ImGui.TextColored(InferredColor, LedgerWindowText.InferredMarker);
            if (ImGui.IsItemHovered())
            {
                Tip.Show(LedgerWindowText.InferredEntryTooltip);
            }
        }

        ImGui.TableNextColumn();
        var what = LedgerWindowText.Kind(e.Kind) + (e.Deleted ? " (deleted)" : string.Empty);
        if (EntryKindRules.WhatSuffix(e, LedgerWindowText.Label) is { } suffix)
        {
            what += ": " + suffix;
        }

        ImGui.TextUnformatted(what);
        if (e.Label is not null && LedgerWindowText.Basis(e.LabelBasis).Length > 0 && ImGui.IsItemHovered())
        {
            Tip.Show("Label " + LedgerWindowText.Basis(e.LabelBasis) + ".");
        }

        ImGui.TableNextColumn();
        ImGui.TextUnformatted(row.ItemText);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(e.Quantity.ToString(CultureInfo.InvariantCulture));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(e.UnitPrice));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(e.Tax));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.SignedGil(e.GilDelta));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.Venue(e.Venue));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(row.Market);
        if (row.Market.Length > 0 && ImGui.IsItemHovered())
        {
            Tip.Show(LedgerWindowText.MarketTooltip);
        }

        ImGui.TableNextColumn();
        ImGui.TextUnformatted(row.Notes);
        ImGui.TableNextColumn();
        DrawActions(snap, e);
    }

    private void DrawActions(Snapshot snap, LedgerEntry e)
    {
        if (ImGui.SmallButton("History"))
        {
            _editor.ShowHistory(snap.Character, e);
        }

        Tip.Last(LedgerTips.RowHistory);

        if (snap.ReadOnly)
        {
            ImGui.BeginDisabled();
        }

        try
        {
            ImGui.SameLine();
            if (e.Deleted)
            {
                if (ImGui.SmallButton("Restore"))
                {
                    _editor.ShowRestore(snap.Character, e);
                }

                Tip.Last(LedgerTips.RowRestore);
            }
            else
            {
                if (ImGui.SmallButton("Edit"))
                {
                    _editor.ShowEdit(snap.Character, e);
                }

                Tip.Last(LedgerTips.RowEdit);

                ImGui.SameLine();
                if (ImGui.SmallButton("Delete"))
                {
                    _editor.ShowDelete(snap.Character, e);
                }

                Tip.Last(LedgerTips.RowDelete);
            }
        }
        finally
        {
            if (snap.ReadOnly)
            {
                ImGui.EndDisabled();
            }
        }
    }

    // The right-click menu of a row, attached to the row's selectable. It makes the same editor calls as the buttons and is disabled the
    // same way for a read-only ledger. History and Copy ID work on a read-only ledger too, like the History button.
    private void DrawRowMenu(Snapshot snap, LedgerEntry e)
    {
        if (!ImGui.BeginPopupContextItem("##rowMenu"))
        {
            return;
        }

        try
        {
            var editable = !snap.ReadOnly;
            if (e.Deleted)
            {
                if (ImGui.MenuItem("Restore", string.Empty, false, editable))
                {
                    _editor.ShowRestore(snap.Character, e);
                }

                Tip.Last(LedgerTips.RowRestore);
            }
            else
            {
                if (ImGui.MenuItem("Edit transaction", string.Empty, false, editable))
                {
                    _editor.ShowEdit(snap.Character, e);
                }

                Tip.Last(LedgerTips.RowEdit);
                if (ImGui.MenuItem("Delete", string.Empty, false, editable))
                {
                    _editor.ShowDelete(snap.Character, e);
                }

                Tip.Last(LedgerTips.RowDelete);
            }

            if (ImGui.MenuItem("History", string.Empty, false, true))
            {
                _editor.ShowHistory(snap.Character, e);
            }

            Tip.Last(LedgerTips.RowHistory);
            if (ImGui.MenuItem("Copy ID", string.Empty, false, true))
            {
                ImGui.SetClipboardText(e.Id.ToString("D", CultureInfo.InvariantCulture));
            }

            Tip.Last(LedgerTips.RowCopyId);
        }
        finally
        {
            ImGui.EndPopup();
        }
    }

    private void DrawOther(Snapshot snap)
    {
        ImGui.TextDisabled("Gil changes with no item: rewards, repairs, teleports, mail and anything the game did not explain. They are kept apart so they do not blur the per-item numbers.");

        // Totals above the table (OI-72). Untracked-change adjustments are listed below but never counted here.
        var t = snap.OtherTotals;
        ImGui.TextUnformatted("Made: " + UiText.GilText(t.Made));
        Tip.Last(LedgerTips.AllTotalsMade);
        ImGui.SameLine();
        ImGui.TextUnformatted("Spent: " + UiText.GilText(t.Spent));
        Tip.Last(LedgerTips.AllTotalsSpent);
        ImGui.SameLine();
        ImGui.TextUnformatted("Net: " + LedgerWindowText.SignedGil(t.Net));
        Tip.Last(LedgerTips.AllTotalsNet);
        if (t.AdjustmentCount > 0)
        {
            ImGui.TextDisabled("Adjustments, not in the totals: " + LedgerWindowText.CountText(t.AdjustmentCount)
                + " (net " + LedgerWindowText.SignedGil(t.Adjusted) + " gil)");
            Tip.Last(LedgerTips.AllTotalsAdjusted);
        }

        DrawEntries(snap, snap.Others, "lgt-ledger-other");
    }

    private void DrawPerItem(Snapshot snap)
    {
        var view = snap.Items;
        if (view.Rows.Count == 0 && view.Together.Count == 0)
        {
            ImGui.TextDisabled("No purchases or sales in this range.");
            return;
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit
            | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY;
        var size = view.Together.Count > 0 ? TableSize(120f, 0.55f) : TableSize(80f);
        if (view.Rows.Count > 0 && ImGui.BeginTable("lgt-ledger-items", 14, flags, size))
        {
            try
            {
                ImGui.TableSetupScrollFreeze(0, 1);
                foreach (var h in new[] { "Item", "Q", "Bought", "Spent", "Sold", "Made", "Crafted", "Avg buy", "Avg sale", "Profit", "Vs market", "No gil", LedgerWindowText.ItemCraftedCostHeader, LedgerWindowText.ItemProfitAfterMaterialsHeader })
                {
                    ImGui.TableSetupColumn(h);
                }

                DrawHeaders(ItemHeaderTips);
                foreach (var r in view.Rows)
                {
                    DrawItemRow(r);
                }
            }
            finally
            {
                ImGui.EndTable();
            }
        }

        if (view.Together.Count > 0)
        {
            ImGui.Spacing();
            ImGui.TextUnformatted("Bought or sold together (the gil cannot be split per item)");
            Tip.Last(LedgerTips.TogetherHeading);
            foreach (var t in view.Together)
            {
                var items = string.Join(", ", t.Items.Select(i => LedgerWindowText.ItemLineText(_names, i)));
                ImGui.TextUnformatted(LedgerWindowText.LocalTime(t.At) + "  " + LedgerWindowText.Kind(t.Kind) + "  "
                    + (t.Inferred ? LedgerWindowText.InferredMarker : string.Empty) + LedgerWindowText.SignedGil(t.GilDelta)
                    + "  " + (items.Length == 0 ? "-" : items));
            }
        }
    }

    private void DrawItemRow(ItemRow r)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(_names.NameOf(r.ItemId));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.QualityText(r.Quality));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(r.BoughtUnits.ToString(CultureInfo.InvariantCulture));
        ImGui.TableNextColumn();
        InferredCell(LedgerWindowText.WithMark(r.Spent, r.InferredCount), r.InferredCount, r.InferredGil);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(r.SoldUnits.ToString(CultureInfo.InvariantCulture));
        ImGui.TableNextColumn();
        InferredCell(LedgerWindowText.WithMark(r.Made, r.InferredCount), r.InferredCount, r.InferredGil);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(r.CraftedUnits.ToString(CultureInfo.InvariantCulture));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(r.AvgBuyPrice));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(r.AvgSalePrice));
        ImGui.TableNextColumn();
        InferredCell(LedgerWindowText.WithMark(r.Profit, r.InferredCount), r.InferredCount, r.InferredGil);
        ImGui.TableNextColumn();
        DrawVsMarket(r);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(r.MissingGilCount > 0 ? r.MissingGilCount.ToString(CultureInfo.InvariantCulture) : string.Empty);
        ImGui.TableNextColumn();
        CraftedCell(r.CraftedUnitsSold > 0 ? LedgerWindowText.BoundGil(r.CraftedMaterialCost, r.CraftedCostIsAtLeast, LedgerWindowText.AtLeast) : string.Empty, r);
        ImGui.TableNextColumn();
        CraftedCell(r.CraftedUnitsSold > 0 ? LedgerWindowText.BoundGil(r.ProfitAfterMaterials, r.CraftedCostIsAtLeast, LedgerWindowText.AtMost) : string.Empty, r);
    }

    private static void CraftedCell(string text, ItemRow r)
    {
        ImGui.TextUnformatted(text);
        if (r.CraftedUnitsSold > 0 && ImGui.IsItemHovered())
        {
            Tip.Show(LedgerWindowText.ItemCraftedTooltip
                + (r.CraftedCostIsAtLeast ? "\n" + LedgerWindowText.CraftedAtLeastTooltip : string.Empty));
        }
    }

    private int? CraftedDaysNow() =>
        _craftedPeriod == LedgerWindowText.CraftedCustomIndex
            ? LedgerWindowText.ClampCraftedDays(_craftedCustomDays)
            : LedgerWindowText.CraftedPeriodDays[_craftedPeriod];

    private void DrawCrafted(Snapshot snap)
    {
        for (var i = 0; i < LedgerWindowText.CraftedPeriodLabels.Length; i++)
        {
            if (i > 0)
            {
                ImGui.SameLine();
            }

            if (ImGui.RadioButton(LedgerWindowText.CraftedPeriodLabels[i] + "##cp" + i.ToString(CultureInfo.InvariantCulture), _craftedPeriod == i))
            {
                _craftedPeriod = i;
                _dirty = true;
            }

            Tip.Last(LedgerTips.CraftedPeriod);
        }

        if (_craftedPeriod == LedgerWindowText.CraftedCustomIndex)
        {
            ImGui.SameLine();
            ImGui.SetNextItemWidth(110f * ImGuiHelpers.GlobalScale);
            var n =_pendingInts.Read("##cpn", _craftedCustomDays);
            var nChanged = ImGui.InputInt(LedgerWindowText.CraftedCustomLabel + "##cpn", ref n, 1, 10);
            if (_pendingInts.Update("##cpn", _craftedCustomDays, n, nChanged, ImGui.IsItemActive(), ImGui.IsItemDeactivatedAfterEdit(), ImGui.IsKeyPressed(ImGuiKey.Escape), out var nCommit))
            {
                _craftedCustomDays = LedgerWindowText.ClampCraftedDays(nCommit);
                _dirty = true;
            }

            if (ImGui.IsItemHovered())
            {
                Tip.Show(LedgerWindowText.CraftedCustomTooltip);
            }
        }

        var c = snap.Crafted;
        ImGui.TextDisabled(LedgerWindowText.CraftedRuleNote);
        ImGui.TextDisabled(LedgerWindowText.CraftedFromLine(c.PeriodStart));
        ImGui.Spacing();

        var totals = LedgerWindowText.CraftedTotals(c);
        var tips = LedgerWindowText.CraftedTotalsTooltips(c);
        for (var i = 0; i < totals.Length; i++)
        {
            ImGui.TextUnformatted(totals[i]);
            if (tips[i].Length > 0)
            {
                if (ImGui.IsItemHovered())
                {
                    Tip.Show(tips[i]);
                }
            }
            else
            {
                Tip.Last(TotalsFallbackTips[i]);
            }
        }

        ImGui.Spacing();
        ImGui.TextUnformatted(LedgerWindowText.CraftedGeneralLine(c));
        if (ImGui.IsItemHovered())
        {
            Tip.Show(LedgerWindowText.CraftedGeneralTooltip);
        }

        CountLine(LedgerWindowText.CraftedUnknownLabel, LedgerWindowText.CraftedUnknownValue(c), LedgerWindowText.CraftedUnknownTooltip);
        CountLine(LedgerWindowText.CraftedUnattributableLabel, LedgerWindowText.CraftedUnattributableValue(c), LedgerWindowText.CraftedUnattributableTooltip);
        if (c.UnusableSales > 0)
        {
            CountLine(LedgerWindowText.CraftedUnusableLabel, LedgerWindowText.CraftedUnusableValue(c), LedgerWindowText.CraftedUnusableTooltip);
        }

        ImGui.Spacing();
        if (c.Items.Count == 0)
        {
            ImGui.TextDisabled(LedgerWindowText.CraftedNone);
            return;
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit
            | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY;
        if (!ImGui.BeginTable("lgt-ledger-crafted", LedgerWindowText.CraftedTableHeaders.Length, flags, TableSize(80f)))
        {
            return;
        }

        try
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            foreach (var h in LedgerWindowText.CraftedTableHeaders)
            {
                ImGui.TableSetupColumn(h);
            }

            DrawHeaders(CraftedHeaderTips);
            foreach (var r in c.Items)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(_names.NameOf(r.ItemId));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(LedgerWindowText.QualityText(r.Quality));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(r.Units.ToString(CultureInfo.InvariantCulture));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(UiText.GilText(r.Revenue));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(LedgerWindowText.BoundGil(r.MaterialCost, r.CostIsAtLeast, LedgerWindowText.AtLeast));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(LedgerWindowText.BoundGil(r.Profit, r.CostIsAtLeast, LedgerWindowText.AtMost));
                if (ImGui.IsItemHovered())
                {
                    Tip.Show(LedgerWindowText.CraftedRowGilTooltip(r));
                }

                ImGui.TableNextColumn();
                ImGui.TextUnformatted((r.CostIsAtLeast && r.Margin is not null ? LedgerWindowText.AtMost : string.Empty) + LedgerWindowText.MarginText(r.Margin));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(LedgerWindowText.BoundGil(r.ValueMaterialCost, r.ValueCostIsAtLeast, LedgerWindowText.AtLeast));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(LedgerWindowText.BoundGil(r.ValueProfit, r.ValueCostIsAtLeast, LedgerWindowText.AtMost));
                if (ImGui.IsItemHovered())
                {
                    Tip.Show(LedgerWindowText.CraftedRowValueTooltip(r));
                }

                ImGui.TableNextColumn();
                ImGui.TextUnformatted((r.ValueCostIsAtLeast && r.ValueMargin is not null ? LedgerWindowText.AtMost : string.Empty) + LedgerWindowText.MarginText(r.ValueMargin));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(LedgerWindowText.BoundGil(r.AvgUnitProfit, r.CostIsAtLeast, LedgerWindowText.AtMost));
            }
        }
        finally
        {
            ImGui.EndTable();
        }
    }

    private static void CountLine(string label, string value, string tooltip)
    {
        ImGui.TextUnformatted(label + ": " + value);
        if (ImGui.IsItemHovered())
        {
            Tip.Show(tooltip);
        }
    }

    private void DrawVsMarket(ItemRow r)
    {
        var text = r.VsMarket is null
            ? LedgerWindowText.NoMarketData
            : LedgerWindowText.SignedGil(r.VsMarket) + " (" + r.MarketDataEntries.ToString(CultureInfo.InvariantCulture)
                + " of " + r.MarketPricedEntries.ToString(CultureInfo.InvariantCulture) + ")";
        ImGui.TextUnformatted(text);
        if (!ImGui.IsItemHovered())
        {
            return;
        }

        var lines = r.Entries.Select(l =>
            LedgerWindowText.LocalTime(l.At) + "  " + LedgerWindowText.Kind(l.Kind) + " " + l.Quantity.ToString(CultureInfo.InvariantCulture)
            + " at " + UiText.GilText(l.UnitPrice) + "; market median "
            + (l.Market is null ? LedgerWindowText.NoMarketData : UiText.GilText(l.Market.Median)));
        Tip.Show(
            "Positive means better than the market low that day (paid less, or sold for more). Market days are UTC days.\n"
            + LedgerWindowText.MarketTooltip + "\n" + string.Join("\n", lines.Take(20)));
    }

    private static void InferredCell(string text, int inferredCount, long inferredGil)
    {
        ImGui.TextUnformatted(text);
        if (inferredCount > 0 && ImGui.IsItemHovered())
        {
            Tip.Show(LedgerWindowText.InferredTotalTooltip(inferredCount, inferredGil));
        }
    }

    private void DrawPerCraft(Snapshot snap)
    {
        var view = snap.Crafts;
        if (view.Sessions.Count == 0)
        {
            ImGui.TextDisabled("No crafts recorded in this range.");
            return;
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit
            | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY;
        var size = view.Products.Count > 0 ? TableSize(120f, 0.55f) : TableSize(80f);
        if (ImGui.BeginTable("lgt-ledger-crafts", 8, flags, size))
        {
            try
            {
                ImGui.TableSetupScrollFreeze(0, 1);
                foreach (var h in new[] { "Time", "Made", "Materials", "Material cost", "Cost per unit", "Avg sale", "Margin per unit (estimate)", "Market margin (estimate)" })
                {
                    ImGui.TableSetupColumn(h);
                }

                DrawHeaders(CraftHeaderTips);
                foreach (var s in view.Sessions)
                {
                    DrawSessionRow(s);
                }
            }
            finally
            {
                ImGui.EndTable();
            }
        }

        if (view.Products.Count == 0)
        {
            return;
        }

        ImGui.Spacing();
        ImGui.TextUnformatted("Per product");
        Tip.Last(LedgerTips.PerProductHeading);
        if (ImGui.BeginTable("lgt-ledger-products", 5, flags, TableSize(120f)))
        {
            try
            {
                ImGui.TableSetupScrollFreeze(0, 1);
                foreach (var h in new[] { "Product", "Q", "Units", "Total cost (single-product crafts)", "Cost per unit" })
                {
                    ImGui.TableSetupColumn(h);
                }

                DrawHeaders(ProductHeaderTips);
                foreach (var p in view.Products)
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(_names.NameOf(p.ItemId));
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(LedgerWindowText.QualityText(p.Quality));
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(p.Units.ToString(CultureInfo.InvariantCulture));
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted((p.CostIsAtLeast ? LedgerWindowText.AtLeast : string.Empty) + UiText.GilText(p.TotalCost));
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted((p.CostIsAtLeast && p.CostPerUnit is not null ? LedgerWindowText.AtLeast : string.Empty) + UiText.GilText(p.CostPerUnit));
                }
            }
            finally
            {
                ImGui.EndTable();
            }
        }
    }

    private void DrawSessionRow(CraftSessionRow s)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.LocalTime(s.At));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(s.Failed
            ? "(failed, nothing made)"
            : string.Join(", ", s.Products.Select(p => LedgerWindowText.ItemLineText(_names, p))));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(string.Join(", ", s.Materials.Select(m => LedgerWindowText.ItemLineText(_names, m))));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted((s.CostIsAtLeast ? LedgerWindowText.AtLeast : string.Empty) + UiText.GilText(s.MaterialCost));
        if (s.Unpriced.Count > 0 && ImGui.IsItemHovered())
        {
            Tip.Show("No purchase history for: "
                + string.Join(", ", s.Unpriced.Select(m => LedgerWindowText.ItemLineText(_names, m))));
        }

        ImGui.TableNextColumn();
        var partial = s.CostIsAtLeast || s.Unpriced.Count > 0;
        ImGui.TextUnformatted(s.MultiProduct ? "several products" : (partial && s.CostPerUnit is not null ? LedgerWindowText.AtLeast : string.Empty) + UiText.GilText(s.CostPerUnit));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(s.AvgSalePrice));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted((partial && s.EstimatedMarginPerUnit is not null ? LedgerWindowText.AtMost : string.Empty) + LedgerWindowText.SignedGil(s.EstimatedMarginPerUnit));
        if (partial && s.EstimatedMarginPerUnit is not null && ImGui.IsItemHovered())
        {
            Tip.Show(LedgerWindowText.MarginAtMostTooltip);
        }

        ImGui.TableNextColumn();
        ImGui.TextUnformatted((partial && s.MarketValueMargin is not null ? LedgerWindowText.AtMost : string.Empty)
            + (s.MarketValueMargin is null ? LedgerWindowText.NoMarketData : LedgerWindowText.SignedGil(s.MarketValueMargin)));
        if (ImGui.IsItemHovered())
        {
            Tip.Show(partial && s.MarketValueMargin is not null
                ? LedgerWindowText.MarketTooltip + "\n" + LedgerWindowText.MarginAtMostTooltip
                : LedgerWindowText.MarketTooltip);
        }
    }

    private static void DrawPerDay(Snapshot snap)
    {
        ImGui.TextDisabled(LedgerWindowText.DayZoneNote + TimeZoneInfo.Local.DisplayName);
        if (snap.Days.Count == 0)
        {
            ImGui.TextDisabled("Nothing recorded in this range.");
            return;
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit
            | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY;
        if (!ImGui.BeginTable("lgt-ledger-days", 8, flags, TableSize(80f)))
        {
            return;
        }

        try
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            foreach (var h in new[] { "Day", "Spent", "Made", "Net", "Other gil (net)", "Entries", "Inferred", "No gil value" })
            {
                ImGui.TableSetupColumn(h);
            }

            DrawHeaders(DayHeaderTips);
            foreach (var d in snap.Days)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(d.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                ImGui.TableNextColumn();
                InferredCell(LedgerWindowText.WithMark(d.Spent, d.InferredCount), d.InferredCount, d.InferredGil);
                ImGui.TableNextColumn();
                InferredCell(LedgerWindowText.WithMark(d.Made, d.InferredCount), d.InferredCount, d.InferredGil);
                ImGui.TableNextColumn();
                InferredCell(LedgerWindowText.WithMark(d.Net, d.InferredCount), d.InferredCount, d.InferredGil);
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(LedgerWindowText.SignedGil(d.OtherNet));
                if (d.OtherByLabel.Count > 0 && ImGui.IsItemHovered())
                {
                    Tip.Show(string.Join("\n", d.OtherByLabel.Select(p => LedgerWindowText.Label(p.Key) + ": " + LedgerWindowText.SignedGil(p.Value))));
                }

                ImGui.TableNextColumn();
                ImGui.TextUnformatted(d.EntryCount.ToString(CultureInfo.InvariantCulture));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(d.InferredCount > 0 ? d.InferredCount.ToString(CultureInfo.InvariantCulture) : string.Empty);
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(d.MissingGilCount > 0 ? d.MissingGilCount.ToString(CultureInfo.InvariantCulture) : string.Empty);
            }
        }
        finally
        {
            ImGui.EndTable();
        }
    }

    // The Entries tab (v0.6.1): the old All entries tab with the old Entries tab's extra columns to the right of Status. Rows are full-width
    // selectables (left-click selects, right-click opens the row menu); the number and time columns stay put when scrolling sideways.
    private void DrawEntriesTab(Snapshot snap)
    {
        var all = snap.All;
        var t = all.Totals;

        // Totals are drawn above the table, not below it: OI-72 (unverified) says a table may swallow the space under it.
        ImGui.TextUnformatted("Entries: " + LedgerWindowText.CountText(t.EntryCount));
        Tip.Last(LedgerTips.AllTotalsCount);
        ImGui.SameLine();
        ImGui.TextUnformatted("Made: " + UiText.GilText(t.Made));
        Tip.Last(LedgerTips.AllTotalsMade);
        ImGui.SameLine();
        ImGui.TextUnformatted("Spent: " + UiText.GilText(t.Spent));
        Tip.Last(LedgerTips.AllTotalsSpent);
        ImGui.SameLine();
        ImGui.TextUnformatted("Net: " + LedgerWindowText.SignedGil(t.Net));
        Tip.Last(LedgerTips.AllTotalsNet);
        if (t.AdjustmentCount > 0)
        {
            ImGui.TextDisabled("Adjustments, not in the totals: " + LedgerWindowText.CountText(t.AdjustmentCount)
                + " (net " + LedgerWindowText.SignedGil(t.Adjusted) + " gil)");
            Tip.Last(LedgerTips.AllTotalsAdjusted);
        }

        if (all.Lines.Count == 0)
        {
            ImGui.TextDisabled("Nothing recorded in this range.");
            return;
        }

        if (EntriesRowCapNote.Text(MaxRows, all.Lines.Count, _showDeleted) is { } capNote)
        {
            ImGui.TextDisabled(capNote);
        }

        DrawColumnsButton();

        // Sortable and SortTristate: click a header to sort, again to reverse, a third time for the normal order. Hideable adds the
        // column checkboxes to ImGui's own right-click header menu, which SyncEntriesTable keeps in step with the Columns popup.
        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit
            | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY
            | ImGuiTableFlags.Sortable | ImGuiTableFlags.SortTristate | ImGuiTableFlags.Hideable;
        // 2026-12-13: a new id, so widths saved for the old 13-column layout are not applied to the wrong columns.
        if (!ImGui.BeginTable("lgt-ledger-entries", EntryColumnOrder.Length, flags, TableSize(80f)))
        {
            return;
        }

        try
        {
            foreach (var column in EntryColumnOrder)
            {
                var label = EntriesColumns.Label(column);
                if (column == EntryColumn.What)
                {
                    // A bounded default width, still resizable; longer text is clipped and shown in full in the row tooltip.
                    ImGui.TableSetupColumn(label, ImGuiTableColumnFlags.WidthFixed, WhatColumnWidth * ImGuiHelpers.GlobalScale);
                }
                else
                {
                    // The number carries the row selection, so it cannot be hidden.
                    ImGui.TableSetupColumn(label, column == EntryColumn.Number ? ImGuiTableColumnFlags.NoHide : ImGuiTableColumnFlags.None);
                }
            }

            ImGui.TableSetupScrollFreeze(2, 1);
            DrawHeaders(AllHeaderTips);
            SyncEntriesTable();

            // Sorted before the cap, so the rows listed are the first of the whole range in the chosen order.
            foreach (var line in SortedEntries(all.Lines).Take(MaxRows))
            {
                // Keyed by the entry's own id, like every row list here, so a refresh cannot move a click to another entry.
                ImGui.PushID(line.PushKey);
                try
                {
                    DrawEntryLine(snap, line);
                }
                finally
                {
                    ImGui.PopID();
                }
            }
        }
        finally
        {
            ImGui.EndTable();
        }
    }

    private void DrawColumnsButton()
    {
        if (ImGui.Button("Columns"))
        {
            ImGui.OpenPopup("##entryColumns");
        }

        Tip.Last(LedgerTips.ColumnsButton);
        if (!ImGui.BeginPopup("##entryColumns"))
        {
            return;
        }

        try
        {
            foreach (var column in EntriesColumns.Hideable)
            {
                var shown = !_hiddenColumns.Contains(column);
                if (ImGui.Checkbox(EntriesColumns.Label(column), ref shown))
                {
                    var hidden = new HashSet<EntryColumn>(_hiddenColumns);
                    _ = shown ? hidden.Remove(column) : hidden.Add(column);
                    ChooseColumns(hidden);
                }

                Tip.Last(EntriesColumns.Tip(column));
            }

            if (ImGui.Button("Show all"))
            {
                ChooseColumns(new HashSet<EntryColumn>());
            }

            Tip.Last(LedgerTips.ColumnsShowAll);
        }
        finally
        {
            ImGui.EndPopup();
        }
    }

    // A choice made in the Columns popup. Hiding the sorted column ends the sort (ImGui does the same), so no hidden column orders the rows.
    private void ChooseColumns(HashSet<EntryColumn> hidden)
    {
        _hiddenColumns = hidden;
        _pushColumns = true;
        if (_entrySort is { } sorted && hidden.Contains(sorted))
        {
            (_entrySort, _entrySortDescending) = (null, false);
        }

        SaveEntriesTable();
    }

    // Called inside the table, after its header row. A choice of ours is pushed to ImGui and read back from the next frame on;
    // otherwise whatever ImGui holds (a header click, or its right-click column menu) is taken as the choice and saved.
    private void SyncEntriesTable()
    {
        if (_pushColumns)
        {
            foreach (var column in EntryColumnOrder)
            {
                ImGui.TableSetColumnEnabled((int)column, !_hiddenColumns.Contains(column));
            }

            _pushColumns = false;
            return;
        }

        if (_pushSort)
        {
            // Only once: ImGui keeps its own copy of the sort, which may be older than the saved one.
            var direction = _entrySort is null ? ImGuiSortDirection.None
                : _entrySortDescending ? ImGuiSortDirection.Descending : ImGuiSortDirection.Ascending;
            ImGuiP.TableSetColumnSortDirection((int)(_entrySort ?? EntryColumn.Number), direction, false);
            _pushSort = false;
        }

        var changed = false;
        var hidden = EntryColumnOrder
            .Where(c => (ImGui.TableGetColumnFlags((int)c) & ImGuiTableColumnFlags.IsEnabled) == 0)
            .ToHashSet();
        if (!hidden.SetEquals(_hiddenColumns))
        {
            _hiddenColumns = hidden;
            changed = true;
        }

        var specs = ImGui.TableGetSortSpecs();
        if (!specs.IsNull && specs.SpecsDirty)
        {
            specs.SpecsDirty = false;
            (EntryColumn? Column, bool Descending) sort = (null, false);
            if (specs.SpecsCount > 0)
            {
                var first = specs.Specs;
                sort = ((EntryColumn)first.ColumnIndex, first.SortDirection == ImGuiSortDirection.Descending);
            }

            if (sort != (_entrySort, _entrySortDescending))
            {
                (_entrySort, _entrySortDescending) = sort;
                changed = true;
            }
        }

        if (changed)
        {
            SaveEntriesTable();
        }
    }

    private void SaveEntriesTable()
    {
        if (_settings is null)
        {
            return;
        }

        _settings.EntriesHiddenColumns = EntriesColumns.Names(_hiddenColumns);
        _settings.EntriesSortColumn = _entrySort?.ToString() ?? string.Empty;
        _settings.EntriesSortDescending = _entrySortDescending;
        _saveSettings?.Invoke();
    }

    // Re-sorted only when a rebuild brought new rows or the sort changed, never every frame.
    private IReadOnlyList<AllLine> SortedEntries(IReadOnlyList<AllLine> lines)
    {
        if (!ReferenceEquals(lines, _sortedFrom) || _sortedBy != (_entrySort, _entrySortDescending))
        {
            _sortedFrom = lines;
            _sortedBy = (_entrySort, _entrySortDescending);
            _sortedLines = EntriesSort.Sort(lines, l => l.Keys, _entrySort, _entrySortDescending);
        }

        return _sortedLines;
    }

    private void DrawEntryLine(Snapshot snap, AllLine line)
    {
        var e = line.Row.Entry;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();

        // The full-width selectable draws the number and takes the row's hover and clicks, whichever columns are shown.
        var selected = _selectedEntry == e.Id;
        if (ImGui.Selectable(line.RowLabel, selected, ImGuiSelectableFlags.SpanAllColumns))
        {
            _selectedEntry = selected ? null : e.Id;
        }

        var rowHovered = ImGui.IsItemHovered();
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
        {
            _selectedEntry = e.Id;
        }

        DrawRowMenu(snap, e);

        ImGui.TableNextColumn();
        ImGui.TextUnformatted(line.Time);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(line.Type);
        // False for a hidden column, where nothing is drawn and a hover test would answer for the cell before it.
        var whatShown = ImGui.TableNextColumn();
        var clipped = ImGui.CalcTextSize(line.What).X > ImGui.GetContentRegionAvail().X;
        ImGui.TextUnformatted(line.What);
        var whatHovered = whatShown && ImGui.IsItemHovered();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(line.Gil);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(line.Venue);
        ImGui.TableNextColumn();
        if (line.Row.NeedsReview)
        {
            ImGui.TextColored(WarnColor, line.Status);
        }
        else
        {
            ImGui.TextUnformatted(line.Status);
        }

        ImGui.TableNextColumn();
        ImGui.TextUnformatted(line.Qty);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(line.UnitPrice);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(line.Tax);
        var marketShown = ImGui.TableNextColumn();
        ImGui.TextUnformatted(line.Market);
        var marketHovered = marketShown && line.Market.Length > 0 && ImGui.IsItemHovered();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(line.Notes);

        // One tooltip per row: the clipped What text in full, the label basis and the market note when those cells are hovered, then the
        // entry's number and short id with a hint about the menu, the only way to edit, delete or restore from this table.
        if (rowHovered)
        {
            var parts = new List<string>();
            if (whatHovered && clipped)
            {
                parts.Add(line.What);
            }

            if (whatHovered && line.LabelNote.Length > 0)
            {
                parts.Add(line.LabelNote);
            }

            if (marketHovered)
            {
                parts.Add(LedgerWindowText.MarketTooltip);
            }

            parts.Add(line.IdLine + ". " + LedgerTips.RowMenuHint);
            Tip.Show(string.Join("\n", parts));
        }
    }

    private void DrawRewards(Snapshot snap)
    {
        var rewards = snap.Rewards;
        ImGui.TextDisabled(LedgerWindowText.RewardsNote);
        if (rewards.Lines.Count == 0)
        {
            ImGui.TextDisabled(LedgerWindowText.RewardsNone);
            return;
        }

        ImGui.TextUnformatted("All rewards: " + LedgerWindowText.CountText(rewards.View.Count) + " entries, "
            + LedgerWindowText.SignedGil(rewards.View.Gil) + " gil");
        Tip.Last(LedgerTips.RewardGrandTotal);
        if (rewards.Lines.Count > MaxRows)
        {
            ImGui.TextDisabled("Showing the first " + MaxRows.ToString(CultureInfo.InvariantCulture) + " of "
                + rewards.Lines.Count.ToString(CultureInfo.InvariantCulture) + " entries. Narrow the days shown to see others.");
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit
            | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY;
        if (!ImGui.BeginTable("lgt-ledger-rewards", 5, flags, TableSize(80f)))
        {
            return;
        }

        try
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Group");
            ImGui.TableSetupColumn("Time");
            ImGui.TableSetupColumn("Gil");
            ImGui.TableSetupColumn("Message");
            ImGui.TableSetupColumn("##actions");
            DrawHeaders(RewardHeaderTips);

            RewardGroup? current = null;
            foreach (var line in rewards.Lines.Take(MaxRows))
            {
                if (current != line.Row.Group)
                {
                    current = line.Row.Group;
                    DrawRewardSubtotal(rewards.View.Groups.First(g => g.Group == line.Row.Group));
                }

                ImGui.PushID(line.Row.Entry.Id.ToString());
                try
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(line.Group);
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(line.Time);
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(line.Gil);
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(line.Message);
                    ImGui.TableNextColumn();
                    DrawActions(snap, line.Row.Entry);
                }
                finally
                {
                    ImGui.PopID();
                }
            }
        }
        finally
        {
            ImGui.EndTable();
        }
    }

    // The row that starts a reward group: its name, its entry count and its gil.
    private static void DrawRewardSubtotal(RewardGroupTotal total)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextColored(InferredColor, RewardGroups.Name(total.Group));
        Tip.Last(LedgerTips.RewardGroupRow);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.CountText(total.Count) + " entries");
        Tip.Last(LedgerTips.RewardGroupRow);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.SignedGil(total.Gil));
        Tip.Last(LedgerTips.RewardGroupRow);
    }

    private void DrawRetainers(Snapshot snap)
    {
        var list = snap.Retainers;
        if (list.Lines.Count == 0)
        {
            ImGui.TextDisabled(LedgerWindowText.RetainersNone);
            return;
        }

        ImGui.TextDisabled(LedgerWindowText.RetainersStaleNote);
        Tip.Last(RetainerTips.SalesPriceCheck);
        // The rows are the logged-in character's, whichever ledger is picked, so forgetting is offered only while the two are
        // the same and that ledger can be written.
        var canForget = _forgetRetainer is not null && !snap.ReadOnly && snap.Character.Equals(_currentCharacter());
        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit
            | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY;
        if (!ImGui.BeginTable("lgt-ledger-retainers", 4, flags, TableSize(80f)))
        {
            return;
        }

        try
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            foreach (var h in new[] { "Retainer", "Gil", "Listings", "Last seen" })
            {
                ImGui.TableSetupColumn(h);
            }

            DrawHeaders(RetainerHeaderTips);
            foreach (var line in list.Lines)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                var name = line.Row.Unsure ? line.Row.DisplayName + RetainerGilView.UnsureSuffix : line.Row.DisplayName;
                ImGui.PushID(line.Row.RetainerKey.ToString());
                try
                {
                    ImGui.Selectable(name);
                    Tip.Last(line.Row.Unsure ? RetainerTips.UnsureRow : RetainerTips.RetainerRowHint);
                    DrawRetainerMenu(line, name, canForget);
                }
                finally
                {
                    ImGui.PopID();
                }

                ImGui.TableNextColumn();
                RightText(UiText.GilText(line.Row.Gil));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(line.Row.ListingCount.ToString(CultureInfo.InvariantCulture));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(line.Ago);
            }

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(LedgerWindowText.RetainersTotalLabel);
            Tip.Last(RetainerTips.TotalRow);
            ImGui.TableNextColumn();
            RightText(UiText.GilText(list.TotalGil));
            Tip.Last(RetainerTips.TotalRow);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(list.TotalListings.ToString(CultureInfo.InvariantCulture));
        }
        finally
        {
            ImGui.EndTable();
        }

        DrawForgetQuestion(canForget);
    }

    // OI-151: the right-click menu of a retainer row. It only asks; nothing is removed until the question is answered.
    private void DrawRetainerMenu(RetainerLine line, string name, bool canForget)
    {
        if (_forgetRetainer is null || !ImGui.BeginPopupContextItem("##retainerMenu"))
        {
            return;
        }

        try
        {
            if (ImGui.MenuItem(LedgerWindowText.ForgetRetainerItem, string.Empty, false, canForget))
            {
                _forget = new ForgetRequest(line.Row.RetainerKey, name, UiText.GilText(line.Row.Gil), line.HiddenCopies);
                _openForget = true;
            }

            Tip.Last(RetainerTips.ForgetRetainer);
        }
        finally
        {
            ImGui.EndPopup();
        }
    }

    // Opened and drawn here, outside the table and the row's ID, so both calls name the same popup. Clicking elsewhere closes it
    // and removes nothing.
    private void DrawForgetQuestion(bool canForget)
    {
        if (_openForget)
        {
            _openForget = false;
            ImGui.OpenPopup("##forgetRetainer");
        }

        if (!ImGui.BeginPopup("##forgetRetainer"))
        {
            return;
        }

        try
        {
            if (_forget is not { } request || !canForget)
            {
                ImGui.CloseCurrentPopup();
                return;
            }

            ImGui.TextUnformatted(LedgerWindowText.ForgetQuestion(request.Name, request.Gil));
            if (request.HiddenCopies > 0)
            {
                ImGui.TextUnformatted(LedgerWindowText.ForgetOlderRecords(request.HiddenCopies));
            }

            if (ImGui.Button(LedgerWindowText.ForgetRetainerYes))
            {
                _forgetRetainer?.Invoke(request.Key);
                _forget = null;
                _dirty = true;
                ImGui.CloseCurrentPopup();
            }

            Tip.Last(RetainerTips.ForgetRetainerConfirm);
            ImGui.SameLine();
            if (ImGui.Button("Cancel##forget"))
            {
                _forget = null;
                ImGui.CloseCurrentPopup();
            }

            Tip.Last(RetainerTips.ForgetRetainerCancel);
        }
        finally
        {
            ImGui.EndPopup();
        }
    }

    // Right-aligned plain text in the current table cell, in the normal text colour (retainer gil is not a gain or a loss).
    private static void RightText(string text)
    {
        var offset = ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X;
        if (offset > 0f)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + offset);
        }

        ImGui.TextUnformatted(text);
    }

    private sealed record RetainerLine(RetainerGilRow Row, string Ago, int HiddenCopies);

    private sealed record ForgetRequest(Guid Key, string Name, string Gil, int HiddenCopies);

    private sealed record RetainerList(IReadOnlyList<RetainerLine> Lines, long TotalGil, int TotalListings);

    private sealed record EntryRow(LedgerEntry Entry, string ItemText, string Market, string Notes);

    private sealed record Snapshot(
        CharacterKey Character,
        IReadOnlyList<LedgerEntry> Revisions,
        bool ReadOnly,
        IReadOnlyList<string> Problems,
        IReadOnlyList<EntryRow> Others,
        ItemsView Items,
        CraftsView Crafts,
        IReadOnlyList<DayRow> Days,
        CraftedProfitResult Crafted,
        RetainerList Retainers,
        AllList All,
        RewardList Rewards,
        OtherGilView OtherTotals,
        AuditLineView? Audit);

    private sealed record AllLine(
        AllEntriesRow Row, string Number, string IdLine, string Time, string Type, string What, string LabelNote, string Gil, string Venue,
        string Status, string Qty, string UnitPrice, string Tax, string Market, string Notes, string PushKey, string RowLabel,
        EntrySortKeys Keys);

    private sealed record AllList(IReadOnlyList<AllLine> Lines, AllEntriesView Totals);

    private sealed record RewardLine(RewardRow Row, string Time, string Group, string Gil, string Message);

    private sealed record RewardList(IReadOnlyList<RewardLine> Lines, RewardsView View);
}
