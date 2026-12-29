using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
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
using LunaGilTracker.Core.Ledger.Storage;
using LunaGilTracker.Core.Ledger.Views;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Settings;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui;
using LunaGilTracker.Core.Ui.Tips;
using LunaGilTracker.Core.Ui.Windows;
using LunaGilTracker.Windows.Theme;
using LunaPluginsLibrary.Tables;
using LunaPluginsLibrary.Ui;

namespace LunaGilTracker.Windows;

/// <summary>
/// The fixed labels and small formatters the ledger windows use. The game-facing wording of the ledger lives in Core
/// where Core has any; Core has no wording for these labels, so they are kept here in one place and nowhere else in
/// the window files.
/// </summary>
internal static class LedgerWindowText
{
    /// <summary>The mark shown next to inferred entries and, unless hidden, in front of totals that include inferred entries.</summary>
    public const string InferredMarker = InferredMark.Text;

    /// <summary>Banner shown for a ledger written by a newer version.</summary>
    public const string ReadOnlyBanner = "This ledger was written by a newer LunaGilTracker. It is shown but cannot be changed.";

    /// <summary>Shown when no ledger can be chosen.</summary>
    public const string NoCharacter = "No character is logged in and no ledger is selected.";

    /// <summary>Shown in place of the ledger when building it failed; the build is tried again after a few seconds.</summary>
    public const string BuildFailed = "Could not build this ledger. Try again shortly.";

    /// <summary>Shown when the market has no figure for an entry.</summary>
    public const string NoMarketData = "no market data";

    /// <summary>Shown above the per-day table.</summary>
    public const string DayZoneNote = "Days are calendar days in your own time zone: ";

    /// <summary>Prefix for a cost that leaves out unpriced materials.</summary>
    public const string AtLeast = "at least ";

    /// <summary>Prefix for a margin worked out from a cost that leaves out unpriced materials.</summary>
    public const string AtMost = "at most ";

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

    /// <summary>The one-line note stating how sales are matched to crafts.</summary>
    public const string CraftedRuleNote = "Oldest units are sold first; units without a recorded craft or purchase count as unknown origin.";

    /// <summary>Shown when the period has no crafted sales.</summary>
    public const string CraftedNone = "No sales of items you crafted in this period.";

    /// <summary>Label of the unknown-origin count.</summary>
    public const string CraftedUnknownLabel = "Unknown origin";

    /// <summary>Label of the unattributable-sales count.</summary>
    public const string CraftedUnattributableLabel = "Sold together";

    /// <summary>Label of the sales-without-gil count.</summary>
    public const string CraftedUnusableLabel = "No gil or amount";

    /// <summary>The By-item column for the material cost of crafted units sold.</summary>
    public const string ItemCraftedCostHeader = "Material cost of crafted units sold";

    /// <summary>The By-item column for the profit after materials.</summary>
    public const string ItemProfitAfterMaterialsHeader = "Profit after materials";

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
    /// <returns>The nine lines; <c>LedgerTips.CraftedTotalsTooltips</c> holds the tooltip of each.</returns>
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

    /// <summary>The other-trading line.</summary>
    /// <param name="c">The result.</param>
    /// <returns>The text.</returns>
    public static string CraftedGeneralLine(CraftedProfitResult c) =>
        "Other trading: sold " + UiText.GilText(c.GeneralRevenue) + ", spent " + UiText.GilText(c.GeneralSpend);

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
        GilLabel.UntrackedChange => EntryKindRules.UntrackedLabel,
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
        LedgerNote.MessageDemoted => "message row no longer trusted",
        _ => EntryKindRules.NoteText(note) ?? note.ToString(),
    };

    /// <summary>The notes of an entry as one line.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The text; empty when there are no notes.</returns>
    public static string Notes(LedgerEntry entry) => string.Join("; ", LedgerNotes.Shown(entry).Select(Note));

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

    // The Entries tab's columns are the EntryColumn values, in order.
    private static readonly EntryColumn[] EntryColumnOrder = Enum.GetValues<EntryColumn>();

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
    private readonly LedgerSyncDialog? _syncDialog;
    private readonly IPluginLog _log;

    private CharacterKey? _chosen;
    private int _days = DefaultDays;
    private int _venueIndex;
    private int _craftedPeriod = 1;
    private int _craftedCustomDays = 14;
    private readonly PendingEdit<int> _pendingInts = new();
    private bool _newestFirst = true;
    private bool _showDeleted;
    private bool _hideTotalMark;
    private readonly TrackerSettings? _settings;
    private readonly Action? _saveSettings;
    private HashSet<EntryColumn> _hiddenColumns;
    // The Entries sort as saved: an EntryColumn name, or empty for the normal order.
    private string _entrySortName = string.Empty;
    private bool _entrySortDescending;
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
    private IDisposable? _style;

    // The sortable tables, each made once (1.13.0.0). The rows come from the snapshot, whose lists stay the same objects until the next rebuild.
    private readonly SortableTable<EntryRow> _otherTable;
    private readonly SortableTable<ItemRow> _itemsTable;
    private readonly SortableTable<CraftedItemRow> _craftedTable;
    private readonly SortableTable<CraftSessionRow> _craftsTable;
    private readonly SortableTable<CraftProductRow> _productsTable;
    private readonly SortableTable<DayRow> _daysTable;
    private readonly SortableTable<RetainerLine> _retainersTable;
    private readonly SortableTable<AllLine> _entriesTable;
    // 2026-12-16 (1.13.0.0): ImGui keeps its own copy of the sort, which the table can adopt on its first frame. _entriesDrew is set by the
    // table's footer callback (it runs only when the table really began); _entriesSortChecked makes the saved-sort re-push happen once.
    private bool _entriesDrew;
    private bool _entriesSortChecked;
    private readonly SortableTable<RewardItem> _rewardsTable;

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
    /// <param name="forgetRetainer">Forgets a stored retainer of the logged-in character once the player has confirmed it, or null to offer no such menu.</param>
    /// <param name="settings">Holds the Entries table's sort and hidden columns and the Hide ~ on totals choice, or null to remember none.</param>
    /// <param name="saveSettings">Saves the settings after one of those choices changes, or null.</param>
    /// <param name="syncDialog">The two-computer sync dialog, or null to offer no sync button.</param>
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
        Action<Guid>? forgetRetainer = null,
        TrackerSettings? settings = null,
        Action? saveSettings = null,
        LedgerSyncDialog? syncDialog = null)
        : base("Luna Gil Tracker: Ledger###LGTLedger")
    {
        _settings = settings;
        _saveSettings = saveSettings;
        _hideTotalMark = settings?.HideInferredMarkOnTotals ?? false;
        _hiddenColumns = EntriesColumns.Hidden(settings?.EntriesHiddenColumns);
        (_entrySortName, _entrySortDescending) = EntriesColumns.SavedFromLevels(
            EntriesColumns.SavedLevels(settings?.EntriesSortColumn, settings?.EntriesSortDescending ?? false, _hiddenColumns));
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
        _forgetRetainer = forgetRetainer;
        _editor.Changed += MarkDirty;
        _mergeDialog.Changed += MarkDirty;
        _syncDialog = syncDialog;
        if (_syncDialog is not null)
        {
            _syncDialog.Changed += MarkDirty;
        }

        _otherTable = BuildOtherTable();
        _itemsTable = BuildItemsTable();
        _craftedTable = BuildCraftedTable();
        _craftsTable = BuildCraftsTable();
        _productsTable = BuildProductsTable();
        _daysTable = BuildDaysTable();
        _retainersTable = BuildRetainersTable();
        _entriesTable = BuildEntriesTable();
        _rewardsTable = BuildRewardsTable();

        Size = new Vector2(980, 560);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(640, 320), MaximumSize = new Vector2(4000, 4000) };
    }

    /// <inheritdoc />
    public override void PreDraw()
    {
        _style?.Dispose();
        _style = LedgerStyle.Push(LedgerThemes.Resolve(_getTheme?.Invoke()));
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
                    Tip.Show(LedgerTips.BuildFailed);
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

    private void DrawTab(string title, string tip, Action body)
    {
        var open = TabLabel.Begin("ledgerTabs", title, LedgerThemes.Resolve(_getTheme?.Invoke()));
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
            Tip.Show(LedgerTips.DaysShown);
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

        ImGui.SameLine();
        var hideMark = _hideTotalMark;
        if (ImGui.Checkbox("Hide ~ on totals", ref hideMark))
        {
            _hideTotalMark = hideMark;
            if (_settings is not null)
            {
                _settings.HideInferredMarkOnTotals = hideMark;
                _saveSettings?.Invoke();
            }
        }

        Tip.Last(LedgerTips.HideTotalMark);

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

        if (_syncDialog is not null)
        {
            ImGui.SameLine();
            if (snap.ReadOnly)
            {
                ImGui.BeginDisabled();
            }

            try
            {
                if (ImGui.Button(SyncDialogText.OpenButton))
                {
                    _syncDialog.Open();
                }

                Tip.Last(LedgerTips.SyncLedgers);
            }
            finally
            {
                if (snap.ReadOnly)
                {
                    ImGui.EndDisabled();
                }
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
            OtherGilViews.Build(load.Revisions, query));
    }

    // Built once per rebuild with the rest of the snapshot, never per frame.
    private AllList AllEntriesOf(IReadOnlyList<LedgerEntry> revisions, LedgerViewQuery query, MarketScope scope, MarketLookup market)
    {
        var view = AllEntriesViews.Build(revisions, query, _showDeleted);
        var numbers = EntryNumbers.Of(revisions, query.Character);
        var lines = view.Rows.Select(r =>
        {
            var e = r.Entry;
            var suffix = EntryKindRules.WhatSuffix(e, LedgerWindowText.Label);
            var what = suffix ?? LedgerWindowText.ItemText(_names, e);
            var time = LedgerWindowText.LocalTime(e.At);
            var status = new List<string>();
            if (e.Source != LedgerSource.Auto)
            {
                status.Add(LedgerWindowText.Source(e.Source));
            }

            if (e.Confidence == Confidence.Inferred)
            {
                status.Add("worked out");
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
                time,
                type,
                what,
                e.Label is not null ? LedgerTips.LabelBasisNote(e.LabelBasis) : suffix is not null && e.Kind == LedgerKind.Sale ? LedgerTips.UnseenPlaySale : string.Empty,
                LedgerWindowText.SignedGil(e.GilDelta),
                venue,
                statusText,
                e.Quantity.ToString(CultureInfo.InvariantCulture),
                UiText.GilText(e.UnitPrice),
                UiText.GilText(e.Tax),
                marketText,
                notes,
                e.Id.ToString(),
                // Sorting is by value: no number, "-", no gil, no venue and no units all count as no value.
                new EntrySortKeys(
                    number > 0 ? number : null, e.At, type, what == "-" ? null : what, e.GilDelta, e.Venue is null ? null : venue,
                    statusText, e.Quantity > 0 ? e.Quantity : null, e.UnitPrice, e.Tax, median, notes),
                suffix is null ? ItemListPopup.Build(time, e, c => LedgerWindowText.ItemLineText(_names, c)) : null);
        }).ToArray();
        return new AllList(lines, view);
    }

    private static RewardList RewardsOf(IReadOnlyList<LedgerEntry> revisions, LedgerViewQuery query)
    {
        var view = RewardsViews.Build(revisions, query);
        var lines = view.Rows.Select(r => new RewardLine(
            r, LedgerWindowText.LocalTime(r.Entry.At), RewardGroups.Name(r.Group),
            LedgerWindowText.SignedGil(r.Entry.GilDelta), LedgerWindowText.MessageText(r.Entry.LogMessageId))).ToArray();
        // The table's rows: the lines only, in their natural order, each carrying its group's subtotal. The subtotal rows are added when it sorts.
        var items = lines.Select(l => new RewardItem(l.Row.Group, l, view.Groups.First(g => g.Group == l.Row.Group))).ToArray();
        return new RewardList(lines, view, items);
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

    private EntryRow RowOf(LedgerEntry e, MarketScope scope, MarketLookup lookup)
    {
        var market = MarketTextOf(e, scope, lookup, out var median);
        return new EntryRow(e, LedgerWindowText.ItemText(_names, e), market, LedgerWindowText.Notes(e), EntryWhat(e), median);
    }

    // The What column's text: the kind, "(deleted)" when it is, and the label when there is one.
    private static string EntryWhat(LedgerEntry e)
    {
        var what = LedgerWindowText.Kind(e.Kind) + (e.Deleted ? " (deleted)" : string.Empty);
        return EntryKindRules.WhatSuffix(e, LedgerWindowText.Label) is { } suffix ? what + ": " + suffix : what;
    }

    // A column key for text: an empty text is no value, so it sorts last (the library does not treat "" as missing).
    private static IComparable? TextKey(string? text) => string.IsNullOrEmpty(text) ? null : text;

    // The header tip of a column that sorts: its own tip, then the one-line hint on how to sort.
    private static string? SortTip(string? tip) => tip is null ? null : tip + " " + LedgerTips.HeaderSortHint;

    // The options every Ledger table shares: the flags and a header that stays put, no sort until the player clicks, and the
    // third click back to the natural order. size is read every frame, so it follows the room left in the tab.
    private static SortableTableOptions<T> LedgerTable<T>(Func<Vector2> size, IReadOnlyList<int>? notSortable = null, int rowLimit = 0, Action? footer = null) => new()
    {
        TableFlags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.Resizable
            | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY,
        FreezeRows = 1,
        AllowUnsorted = true,
        OuterSizeProvider = size,
        NotSortableColumns = notSortable,
        RowLimit = rowLimit,
        DrawFooter = footer,
    };

    // Outer size of a vertically scrolling table: the height left in the tab, never less than the floor (in unscaled pixels). The share
    // below 1 leaves room for a second section under the table. Without ScrollY and a height the header cannot stay put.
    private static Vector2 TableSize(float floor, float share = 1f) =>
        new(0f, Math.Max(ImGui.GetContentRegionAvail().Y * share, floor * ImGuiHelpers.GlobalScale));

    private SortableTable<EntryRow> BuildOtherTable() => new(
        "lgt-ledger-other",
        new[]
        {
            new TableColumn<EntryRow>("Time", r => r.Entry.At, SortTip(LedgerTips.ColEntryTime), preferDescending: true),
            new TableColumn<EntryRow>(LedgerWindowText.InferredMarker, r => r.Entry.Confidence == Confidence.Inferred ? 1 : 0, SortTip(LedgerTips.ColEntryInferred), preferDescending: true),
            new TableColumn<EntryRow>("What", r => r.What, SortTip(LedgerTips.ColEntryWhat)),
            new TableColumn<EntryRow>("Item", r => TextKey(r.ItemText == "-" ? null : r.ItemText), SortTip(LedgerTips.ColEntryItem)),
            new TableColumn<EntryRow>("Qty", r => r.Entry.Quantity, SortTip(LedgerTips.ColEntryQty), preferDescending: true),
            new TableColumn<EntryRow>("Unit price", r => r.Entry.UnitPrice, SortTip(LedgerTips.ColEntryUnitPrice), preferDescending: true),
            new TableColumn<EntryRow>("Tax", r => r.Entry.Tax, SortTip(LedgerTips.ColEntryTax), preferDescending: true),
            new TableColumn<EntryRow>("Gil", r => r.Entry.GilDelta, SortTip(LedgerTips.ColEntryGil), preferDescending: true),
            new TableColumn<EntryRow>("Venue", r => TextKey(r.Entry.Venue is null ? null : LedgerWindowText.Venue(r.Entry.Venue)), SortTip(LedgerTips.ColEntryVenue)),
            new TableColumn<EntryRow>("Market that day", r => r.Median, SortTip(LedgerTips.ColEntryMarket), preferDescending: true),
            new TableColumn<EntryRow>("Notes", r => TextKey(r.Notes), SortTip(LedgerTips.ColEntryNotes)),
            new TableColumn<EntryRow>("##actions", r => r.Entry.Id.ToString(), LedgerTips.ColActions),
        },
        options: LedgerTable<EntryRow>(() => TableSize(80f), new[] { 11 }, MaxRows));

    private void DrawEntries(Snapshot snap, IReadOnlyList<EntryRow> rows)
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

        _otherTable.Draw(rows, row =>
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
        });
    }

    // True for the text just drawn when it did not fit its column, or ran past the window's edge.
    private static bool CutOff(float available) =>
        ImGui.GetItemRectSize().X > available + 0.5f || ImGui.GetItemRectMax().X > ImGui.GetWindowPos().X + ImGui.GetWindowSize().X;

    // Text that can be cut off; hovering it then shows all of it, wrapped. whole replaces the text there, one item a line.
    private static void FullText(string text, string? whole = null)
    {
        var available = ImGui.GetContentRegionAvail().X;
        ImGui.TextUnformatted(text);
        if (ImGui.IsItemHovered() && CutOff(available))
        {
            Tip.Show(whole ?? text);
        }
    }

    private void DrawEntryRow(Snapshot snap, EntryRow row)
    {
        var e = row.Entry;
        ImGui.TableSetColumnIndex(0);
        ImGui.TextUnformatted(LedgerWindowText.LocalTime(e.At));
        ImGui.TableNextColumn();
        if (e.Confidence == Confidence.Inferred)
        {
            ImGui.TextColored(InferredColor, LedgerWindowText.InferredMarker);
            if (ImGui.IsItemHovered())
            {
                Tip.Show(LedgerTips.InferredEntry);
            }
        }

        ImGui.TableNextColumn();
        var what = row.What;
        var whatSpace = ImGui.GetContentRegionAvail().X;
        ImGui.TextUnformatted(what);
        if (ImGui.IsItemHovered())
        {
            var note = e.Label is null ? string.Empty : LedgerTips.LabelBasisNote(e.LabelBasis);
            var whole = CutOff(whatSpace) ? what : string.Empty;
            Tip.Show(whole.Length > 0 && note.Length > 0 ? whole + "\n" + note : whole + note);
        }

        ImGui.TableNextColumn();
        FullText(row.ItemText);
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
            Tip.Show(LedgerTips.Market);
        }

        ImGui.TableNextColumn();
        FullText(row.Notes);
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

        DrawEntries(snap, snap.Others);
    }

    private SortableTable<ItemRow> BuildItemsTable() => new(
        "lgt-ledger-items",
        new[]
        {
            new TableColumn<ItemRow>("Item", r => _names.NameOf(r.ItemId), SortTip(LedgerTips.ColItemItem)),
            new TableColumn<ItemRow>("Q", r => (int)r.Quality, SortTip(LedgerTips.ColItemQuality)),
            new TableColumn<ItemRow>("Bought", r => r.BoughtUnits, SortTip(LedgerTips.ColItemBought), preferDescending: true),
            new TableColumn<ItemRow>("Spent", r => r.Spent, SortTip(LedgerTips.ColItemSpent), preferDescending: true),
            new TableColumn<ItemRow>("Sold", r => r.SoldUnits, SortTip(LedgerTips.ColItemSold), preferDescending: true),
            new TableColumn<ItemRow>("Made", r => r.Made, SortTip(LedgerTips.ColItemMade), preferDescending: true),
            new TableColumn<ItemRow>("Crafted", r => r.CraftedUnits, SortTip(LedgerTips.ColItemCrafted), preferDescending: true),
            new TableColumn<ItemRow>("Avg buy", r => r.AvgBuyPrice, SortTip(LedgerTips.ColItemAvgBuy), preferDescending: true),
            new TableColumn<ItemRow>("Avg sale", r => r.AvgSalePrice, SortTip(LedgerTips.ColItemAvgSale), preferDescending: true),
            new TableColumn<ItemRow>("Profit", r => r.Profit, SortTip(LedgerTips.ColItemProfit), preferDescending: true),
            new TableColumn<ItemRow>("Vs market", r => r.VsMarket, SortTip(LedgerTips.ColItemVsMarket), preferDescending: true),
            new TableColumn<ItemRow>("No gil", r => r.MissingGilCount > 0 ? r.MissingGilCount : null, SortTip(LedgerTips.ColItemNoGil), preferDescending: true),
            new TableColumn<ItemRow>(LedgerWindowText.ItemCraftedCostHeader, r => r.CraftedUnitsSold > 0 ? r.CraftedMaterialCost : null, SortTip(LedgerTips.ItemCrafted), preferDescending: true),
            new TableColumn<ItemRow>(LedgerWindowText.ItemProfitAfterMaterialsHeader, r => r.CraftedUnitsSold > 0 ? r.ProfitAfterMaterials : null, SortTip(LedgerTips.ItemCrafted), preferDescending: true),
        },
        options: LedgerTable<ItemRow>(() => _snap?.Items.Together.Count > 0 ? TableSize(120f, 0.55f) : TableSize(80f)));

    private void DrawPerItem(Snapshot snap)
    {
        var view = snap.Items;
        if (view.Rows.Count == 0 && view.Together.Count == 0)
        {
            ImGui.TextDisabled("No purchases or sales in this range.");
            return;
        }

        if (view.Rows.Count > 0)
        {
            _itemsTable.Draw(view.Rows, DrawItemRow);
        }

        if (view.Together.Count > 0)
        {
            ImGui.Spacing();
            ImGui.TextUnformatted("Bought or sold together, or with no item known (the gil cannot be split per item)");
            Tip.Last(LedgerTips.TogetherHeading);
            foreach (var t in view.Together)
            {
                var items = string.Join(", ", t.Items.Select(i => LedgerWindowText.ItemLineText(_names, i)));
                var space = ImGui.GetContentRegionAvail().X;
                ImGui.TextUnformatted(LedgerWindowText.LocalTime(t.At) + "  " + LedgerWindowText.Kind(t.Kind) + "  "
                    + (t.Inferred ? LedgerWindowText.InferredMarker : string.Empty) + LedgerWindowText.SignedGil(t.GilDelta)
                    + "  " + (items.Length > 0 ? items : t.Unseen ? EntryKindRules.NoteText(LedgerNote.UnseenPlay) : "-"));
                if (ImGui.IsItemHovered())
                {
                    var whole = CutOff(space) ? string.Join("\n", t.Items.Select(i => LedgerWindowText.ItemLineText(_names, i))) : string.Empty;
                    var note = t.Unseen ? LedgerTips.UnseenPlaySale : t.Inferred ? LedgerTips.InferredEntry : string.Empty;
                    Tip.Show(whole.Length > 0 && note.Length > 0 ? whole + "\n" + note : whole + note);
                }
            }
        }
    }

    private void DrawItemRow(ItemRow r)
    {
        ImGui.TableSetColumnIndex(0);
        FullText(_names.NameOf(r.ItemId));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.QualityText(r.Quality));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(r.BoughtUnits.ToString(CultureInfo.InvariantCulture));
        ImGui.TableNextColumn();
        InferredCell(r.Spent, r.InferredCount, r.InferredGil);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(r.SoldUnits.ToString(CultureInfo.InvariantCulture));
        ImGui.TableNextColumn();
        InferredCell(r.Made, r.InferredCount, r.InferredGil);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(r.CraftedUnits.ToString(CultureInfo.InvariantCulture));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(r.AvgBuyPrice));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(r.AvgSalePrice));
        ImGui.TableNextColumn();
        InferredCell(r.Profit, r.InferredCount, r.InferredGil);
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
            Tip.Show(LedgerTips.ItemCraftedCell(r.CraftedCostIsAtLeast));
        }
    }

    private int? CraftedDaysNow() =>
        _craftedPeriod == LedgerWindowText.CraftedCustomIndex
            ? LedgerWindowText.ClampCraftedDays(_craftedCustomDays)
            : LedgerWindowText.CraftedPeriodDays[_craftedPeriod];

    // The keys are the numbers, not the "at least" or "at most" text in front of them.
    private SortableTable<CraftedItemRow> BuildCraftedTable() => new(
        "lgt-ledger-crafted",
        new[]
        {
            new TableColumn<CraftedItemRow>(LedgerWindowText.CraftedTableHeaders[0], r => _names.NameOf(r.ItemId), SortTip(LedgerTips.ColCraftedItem)),
            new TableColumn<CraftedItemRow>(LedgerWindowText.CraftedTableHeaders[1], r => (int)r.Quality, SortTip(LedgerTips.ColCraftedQuality)),
            new TableColumn<CraftedItemRow>(LedgerWindowText.CraftedTableHeaders[2], r => r.Units, SortTip(LedgerTips.ColCraftedUnits), preferDescending: true),
            new TableColumn<CraftedItemRow>(LedgerWindowText.CraftedTableHeaders[3], r => r.Revenue, SortTip(LedgerTips.ColCraftedRevenue), preferDescending: true),
            new TableColumn<CraftedItemRow>(LedgerWindowText.CraftedTableHeaders[4], r => r.MaterialCost, SortTip(LedgerTips.ColCraftedMaterialCost), preferDescending: true),
            new TableColumn<CraftedItemRow>(LedgerWindowText.CraftedTableHeaders[5], r => r.Profit, SortTip(LedgerTips.ColCraftedGilProfit), preferDescending: true),
            new TableColumn<CraftedItemRow>(LedgerWindowText.CraftedTableHeaders[6], r => r.Margin, SortTip(LedgerTips.ColCraftedGilMargin), preferDescending: true),
            new TableColumn<CraftedItemRow>(LedgerWindowText.CraftedTableHeaders[7], r => r.ValueMaterialCost, SortTip(LedgerTips.ColCraftedValueMaterialCost), preferDescending: true),
            new TableColumn<CraftedItemRow>(LedgerWindowText.CraftedTableHeaders[8], r => r.ValueProfit, SortTip(LedgerTips.ColCraftedValueProfit), preferDescending: true),
            new TableColumn<CraftedItemRow>(LedgerWindowText.CraftedTableHeaders[9], r => r.ValueMargin, SortTip(LedgerTips.ColCraftedValueMargin), preferDescending: true),
            new TableColumn<CraftedItemRow>(LedgerWindowText.CraftedTableHeaders[10], r => r.AvgUnitProfit, SortTip(LedgerTips.ColCraftedProfitPerUnit), preferDescending: true),
        },
        options: LedgerTable<CraftedItemRow>(() => TableSize(80f)));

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
                Tip.Show(LedgerTips.CraftedCustom);
            }
        }

        var c = snap.Crafted;
        ImGui.TextDisabled(LedgerWindowText.CraftedRuleNote);
        ImGui.TextDisabled(LedgerWindowText.CraftedFromLine(c.PeriodStart));
        ImGui.Spacing();

        var totals = LedgerWindowText.CraftedTotals(c);
        var tips = LedgerTips.CraftedTotalsTooltips(c);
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
            Tip.Show(LedgerTips.CraftedGeneral);
        }

        CountLine(LedgerWindowText.CraftedUnknownLabel, LedgerWindowText.CraftedUnknownValue(c), LedgerTips.CraftedUnknown);
        CountLine(LedgerWindowText.CraftedUnattributableLabel, LedgerWindowText.CraftedUnattributableValue(c), LedgerTips.CraftedUnattributable);
        if (c.UnusableSales > 0)
        {
            CountLine(LedgerWindowText.CraftedUnusableLabel, LedgerWindowText.CraftedUnusableValue(c), LedgerTips.CraftedUnusable);
        }

        ImGui.Spacing();
        if (c.Items.Count == 0)
        {
            ImGui.TextDisabled(LedgerWindowText.CraftedNone);
            return;
        }

        _craftedTable.Draw(c.Items, DrawCraftedRow);
    }

    private void DrawCraftedRow(CraftedItemRow r)
    {
        ImGui.TableSetColumnIndex(0);
        FullText(_names.NameOf(r.ItemId));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.QualityText(r.Quality));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(r.Units.ToString(CultureInfo.InvariantCulture));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(r.Revenue));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.BoundGil(r.MaterialCost, r.CostIsAtLeast, LedgerWindowText.AtLeast));
        BoundTip(r.CostIsAtLeast, LedgerTips.CraftedAtLeast);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.BoundGil(r.Profit, r.CostIsAtLeast, LedgerWindowText.AtMost));
        if (ImGui.IsItemHovered())
        {
            Tip.Show(LedgerTips.CraftedRowGil(r));
        }

        ImGui.TableNextColumn();
        ImGui.TextUnformatted((r.CostIsAtLeast && r.Margin is not null ? LedgerWindowText.AtMost : string.Empty) + LedgerWindowText.MarginText(r.Margin));
        BoundTip(r.CostIsAtLeast && r.Margin is not null, LedgerTips.CraftedAtLeast);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.BoundGil(r.ValueMaterialCost, r.ValueCostIsAtLeast, LedgerWindowText.AtLeast));
        BoundTip(r.ValueCostIsAtLeast, LedgerTips.CraftedValueBound);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.BoundGil(r.ValueProfit, r.ValueCostIsAtLeast, LedgerWindowText.AtMost));
        if (ImGui.IsItemHovered())
        {
            Tip.Show(LedgerTips.CraftedRowValue(r));
        }

        ImGui.TableNextColumn();
        ImGui.TextUnformatted((r.ValueCostIsAtLeast && r.ValueMargin is not null ? LedgerWindowText.AtMost : string.Empty) + LedgerWindowText.MarginText(r.ValueMargin));
        BoundTip(r.ValueCostIsAtLeast && r.ValueMargin is not null, LedgerTips.CraftedValueBound);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.BoundGil(r.AvgUnitProfit, r.CostIsAtLeast, LedgerWindowText.AtMost));
        BoundTip(r.CostIsAtLeast && r.AvgUnitProfit is not null, LedgerTips.CraftedAtLeast);
    }

    // The reason on a figure marked "at least" or "at most".
    private static void BoundTip(bool isBound, string tip)
    {
        if (isBound && ImGui.IsItemHovered())
        {
            Tip.Show(tip);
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
            + " at " + UiText.GilText(l.UnitPrice) + "; market low "
            + (l.Market is null ? LedgerWindowText.NoMarketData : UiText.GilText(l.Market.Median)));
        Tip.Show(
            LedgerTips.VsMarket + "\n" + string.Join("\n", lines.Take(20)));
    }

    // A By item or By day total: it can sum several entries, so the mark on it can be hidden.
    private void InferredCell(long? value, int inferredCount, long inferredGil)
    {
        ImGui.TextUnformatted(InferredMark.Total(value, inferredCount, _hideTotalMark));
        if (inferredCount > 0 && ImGui.IsItemHovered())
        {
            Tip.Show(LedgerTips.InferredTotal(inferredCount, inferredGil));
        }
    }

    private SortableTable<CraftSessionRow> BuildCraftsTable() => new(
        "lgt-ledger-crafts",
        new[]
        {
            new TableColumn<CraftSessionRow>("Time", s => s.At, SortTip(LedgerTips.ColCraftTime), preferDescending: true),
            new TableColumn<CraftSessionRow>("Made", s => TextKey(s.Failed ? "(failed, nothing made)" : string.Join(", ", s.Products.Select(p => LedgerWindowText.ItemLineText(_names, p)))), SortTip(LedgerTips.ColCraftMade)),
            new TableColumn<CraftSessionRow>("Materials", s => TextKey(string.Join(", ", s.Materials.Select(m => LedgerWindowText.ItemLineText(_names, m)))), SortTip(LedgerTips.ColCraftMaterials)),
            new TableColumn<CraftSessionRow>("Material cost", s => s.MaterialCost, SortTip(LedgerTips.ColCraftMaterialCost), preferDescending: true),
            new TableColumn<CraftSessionRow>("Cost per unit", s => s.MultiProduct ? null : s.CostPerUnit, SortTip(LedgerTips.ColCraftCostPerUnit), preferDescending: true),
            new TableColumn<CraftSessionRow>("Avg sale", s => s.AvgSalePrice, SortTip(LedgerTips.ColCraftAvgSale), preferDescending: true),
            new TableColumn<CraftSessionRow>("Margin per unit (estimate)", s => s.EstimatedMarginPerUnit, SortTip(LedgerTips.ColCraftMargin), preferDescending: true),
            new TableColumn<CraftSessionRow>("Market margin (estimate)", s => s.MarketValueMargin, SortTip(LedgerTips.ColCraftMarketMargin), preferDescending: true),
        },
        options: LedgerTable<CraftSessionRow>(() => _snap?.Crafts.Products.Count > 0 ? TableSize(120f, 0.55f) : TableSize(80f)));

    private SortableTable<CraftProductRow> BuildProductsTable() => new(
        "lgt-ledger-products",
        new[]
        {
            new TableColumn<CraftProductRow>("Product", p => _names.NameOf(p.ItemId), SortTip(LedgerTips.ColProductProduct)),
            new TableColumn<CraftProductRow>("Q", p => (int)p.Quality, SortTip(LedgerTips.ColProductQuality)),
            new TableColumn<CraftProductRow>("Units", p => p.Units, SortTip(LedgerTips.ColProductUnits), preferDescending: true),
            new TableColumn<CraftProductRow>("Total cost (single-product crafts)", p => p.TotalCost, SortTip(LedgerTips.ColProductTotalCost), preferDescending: true),
            new TableColumn<CraftProductRow>("Cost per unit", p => p.CostPerUnit, SortTip(LedgerTips.ColProductCostPerUnit), preferDescending: true),
        },
        options: LedgerTable<CraftProductRow>(() => TableSize(120f)));

    private void DrawPerCraft(Snapshot snap)
    {
        var view = snap.Crafts;
        if (view.Sessions.Count == 0)
        {
            ImGui.TextDisabled("No crafts recorded in this range.");
            return;
        }

        _craftsTable.Draw(view.Sessions, DrawSessionRow);

        if (view.Products.Count == 0)
        {
            return;
        }

        ImGui.Spacing();
        ImGui.TextUnformatted("Per product");
        Tip.Last(LedgerTips.PerProductHeading);
        _productsTable.Draw(view.Products, DrawProductRow);
    }

    private void DrawProductRow(CraftProductRow p)
    {
        ImGui.TableSetColumnIndex(0);
        FullText(_names.NameOf(p.ItemId));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.QualityText(p.Quality));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(p.Units.ToString(CultureInfo.InvariantCulture));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted((p.CostIsAtLeast ? LedgerWindowText.AtLeast : string.Empty) + UiText.GilText(p.TotalCost));
        BoundTip(p.CostIsAtLeast, LedgerTips.CraftCostAtLeast);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted((p.CostIsAtLeast && p.CostPerUnit is not null ? LedgerWindowText.AtLeast : string.Empty) + UiText.GilText(p.CostPerUnit));
        BoundTip(p.CostIsAtLeast && p.CostPerUnit is not null, LedgerTips.CraftCostAtLeast);
    }

    private void DrawSessionRow(CraftSessionRow s)
    {
        ImGui.TableSetColumnIndex(0);
        ImGui.TextUnformatted(LedgerWindowText.LocalTime(s.At));
        ImGui.TableNextColumn();
        var products = s.Products.Select(p => LedgerWindowText.ItemLineText(_names, p)).ToArray();
        FullText(s.Failed ? "(failed, nothing made)" : string.Join(", ", products), s.Failed ? null : string.Join("\n", products));
        ImGui.TableNextColumn();
        var materials = s.Materials.Select(m => LedgerWindowText.ItemLineText(_names, m)).ToArray();
        FullText(string.Join(", ", materials), string.Join("\n", materials));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted((s.CostIsAtLeast ? LedgerWindowText.AtLeast : string.Empty) + UiText.GilText(s.MaterialCost));
        if (s.Unpriced.Count > 0 && ImGui.IsItemHovered())
        {
            Tip.Show("No recorded purchase for: "
                + string.Join(", ", s.Unpriced.Select(m => LedgerWindowText.ItemLineText(_names, m))));
        }

        ImGui.TableNextColumn();
        var partial = s.CostIsAtLeast || s.Unpriced.Count > 0;
        ImGui.TextUnformatted(s.MultiProduct ? "several products" : (partial && s.CostPerUnit is not null ? LedgerWindowText.AtLeast : string.Empty) + UiText.GilText(s.CostPerUnit));
        BoundTip(!s.MultiProduct && partial && s.CostPerUnit is not null, LedgerTips.CraftCostAtLeast);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(UiText.GilText(s.AvgSalePrice));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted((partial && s.EstimatedMarginPerUnit is not null ? LedgerWindowText.AtMost : string.Empty) + LedgerWindowText.SignedGil(s.EstimatedMarginPerUnit));
        if (partial && s.EstimatedMarginPerUnit is not null && ImGui.IsItemHovered())
        {
            Tip.Show(LedgerTips.MarginAtMost);
        }

        ImGui.TableNextColumn();
        ImGui.TextUnformatted((partial && s.MarketValueMargin is not null ? LedgerWindowText.AtMost : string.Empty)
            + (s.MarketValueMargin is null ? LedgerWindowText.NoMarketData : LedgerWindowText.SignedGil(s.MarketValueMargin)));
        if (ImGui.IsItemHovered())
        {
            Tip.Show(partial && s.MarketValueMargin is not null
                ? LedgerTips.Market + "\n" + LedgerTips.MarginAtMost
                : LedgerTips.Market);
        }
    }

    private SortableTable<DayRow> BuildDaysTable() => new(
        "lgt-ledger-days",
        new[]
        {
            new TableColumn<DayRow>("Day", d => d.Day, SortTip(LedgerTips.ColDayDay), preferDescending: true),
            new TableColumn<DayRow>("Spent", d => d.Spent, SortTip(LedgerTips.ColDaySpent), preferDescending: true),
            new TableColumn<DayRow>("Made", d => d.Made, SortTip(LedgerTips.ColDayMade), preferDescending: true),
            new TableColumn<DayRow>("Net", d => d.Net, SortTip(LedgerTips.ColDayNet), preferDescending: true),
            new TableColumn<DayRow>("Other gil (net)", d => d.OtherNet, SortTip(LedgerTips.ColDayOtherGil), preferDescending: true),
            new TableColumn<DayRow>("Entries", d => d.EntryCount, SortTip(LedgerTips.ColDayEntries), preferDescending: true),
            new TableColumn<DayRow>("Inferred", d => d.InferredCount > 0 ? d.InferredCount : null, SortTip(LedgerTips.ColDayInferred), preferDescending: true),
            new TableColumn<DayRow>("No gil value", d => d.MissingGilCount > 0 ? d.MissingGilCount : null, SortTip(LedgerTips.ColDayNoGil), preferDescending: true),
        },
        options: LedgerTable<DayRow>(() => TableSize(80f)));

    private void DrawPerDay(Snapshot snap)
    {
        ImGui.TextDisabled(LedgerWindowText.DayZoneNote + TimeZoneInfo.Local.DisplayName);
        if (snap.Days.Count == 0)
        {
            ImGui.TextDisabled("Nothing recorded in this range.");
            return;
        }

        _daysTable.Draw(snap.Days, DrawDayRow);
    }

    private void DrawDayRow(DayRow d)
    {
        ImGui.TableSetColumnIndex(0);
        ImGui.TextUnformatted(d.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        ImGui.TableNextColumn();
        InferredCell(d.Spent, d.InferredCount, d.InferredGil);
        ImGui.TableNextColumn();
        InferredCell(d.Made, d.InferredCount, d.InferredGil);
        ImGui.TableNextColumn();
        InferredCell(d.Net, d.InferredCount, d.InferredGil);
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

        // The table sorts on a header click (and again to reverse, a third time for the normal order) and has the column checkboxes in
        // its own right-click header menu, which the Columns popup stays in step with through SetColumnHidden and HiddenChanged.
        _entriesDrew = false;
        _entriesTable.Draw(all.Lines, line => DrawEntryLine(snap, line));
        RepushSavedEntriesSort();
        ReconcileHiddenColumns();
    }

    private void DrawColumnsButton()
    {
        if (ColumnsListButton())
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
            ImGui.TextDisabled(EntriesColumns.ListHeading);
            ImGui.Separator();
            foreach (var column in EntriesColumns.Hideable)
            {
                var shown = !_hiddenColumns.Contains(column);
                // The last shown column cannot be unticked.
                if (ImGui.Checkbox(EntriesColumns.Label(column), ref shown)
                    && (shown || _hiddenColumns.Count + 1 < EntryColumnOrder.Length))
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

    // A columns icon, how many are shown and a down arrow, outlined in the accent colour while any column is hidden. The icons
    // come from another font than the words, so all three are drawn over an unlabelled button.
    private bool ColumnsListButton()
    {
        var text = EntriesColumns.ButtonText(_hiddenColumns.Count);
        var icon = FontAwesomeIcon.Columns.ToIconString();
        var caret = FontAwesomeIcon.CaretDown.ToIconString();
        ImGui.PushFont(UiBuilder.IconFont);
        var iconWidth = ImGui.CalcTextSize(icon).X;
        var caretWidth = ImGui.CalcTextSize(caret).X;
        ImGui.PopFont();

        var padding = ImGui.GetStyle().FramePadding;
        var gap = ImGui.GetStyle().ItemInnerSpacing.X;
        var width = (padding.X * 2f) + iconWidth + gap + ImGui.CalcTextSize(text).X + gap + caretWidth;
        var start = ImGui.GetCursorScreenPos();

        var outlined = _hiddenColumns.Count > 0;
        if (outlined)
        {
            ImGui.PushStyleColor(ImGuiCol.Border, ImGui.GetColorU32(ImGuiCol.CheckMark));
            ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1.5f * ImGuiHelpers.GlobalScale);
        }

        var pressed = ImGui.Button("##columnsButton", new Vector2(width, ImGui.GetFrameHeight()));
        if (outlined)
        {
            ImGui.PopStyleVar();
            ImGui.PopStyleColor();
        }

        var draw = ImGui.GetWindowDrawList();
        var colour = ImGui.GetColorU32(ImGuiCol.Text);
        var at = start + padding;
        ImGui.PushFont(UiBuilder.IconFont);
        draw.AddText(at, colour, icon);
        draw.AddText(at with { X = start.X + width - padding.X - caretWidth }, colour, caret);
        ImGui.PopFont();
        draw.AddText(at with { X = at.X + iconWidth + gap }, colour, text);
        return pressed;
    }

    // The Entries table (1.13.0.0): a library table. The columns are the EntryColumn values in order, so a column's index is its enum value
    // and the saved sort name maps both ways through EntriesColumns. The sort key of a column is the value, never the shown text.
    private SortableTable<AllLine> BuildEntriesTable()
    {
        static TableColumn<AllLine> Col(EntryColumn column, Func<EntrySortKeys, IComparable?> key, bool descendingFirst = false) => new(
            EntriesColumns.Label(column), line => key(line.Keys), EntriesColumns.HeaderTip(column),
            // A bounded default width, still resizable; longer text is clipped and shown in full in the row tooltip.
            columnWidth: column == EntryColumn.What ? WhatColumnWidth : 0f,
            fixedWidth: column == EntryColumn.What,
            preferDescending: descendingFirst);

        // In EntryColumn order. A missing value (no number, no gil, no venue, no units, empty text) sorts last in both directions.
        var columns = new[]
        {
            Col(EntryColumn.Number, k => k.Number),
            Col(EntryColumn.Time, k => k.Time, descendingFirst: true),
            Col(EntryColumn.Type, k => TextKey(k.Type)),
            Col(EntryColumn.What, k => TextKey(k.What)),
            Col(EntryColumn.Gil, k => k.Gil, descendingFirst: true),
            Col(EntryColumn.Venue, k => TextKey(k.Venue)),
            Col(EntryColumn.Status, k => TextKey(k.Status)),
            Col(EntryColumn.Qty, k => k.Qty, descendingFirst: true),
            Col(EntryColumn.UnitPrice, k => k.UnitPrice, descendingFirst: true),
            Col(EntryColumn.Tax, k => k.Tax, descendingFirst: true),
            Col(EntryColumn.Market, k => k.Market, descendingFirst: true),
            Col(EntryColumn.Notes, k => TextKey(k.Notes)),
        };

        var table = new SortableTable<AllLine>(
            "lgt-ledger-entries",
            columns,
            options: new SortableTableOptions<AllLine>
            {
                // Hideable adds the column checkboxes to the header's right-click menu; AllowUnsorted adds the third click.
                TableFlags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.Resizable
                    | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Hideable,
                FreezeRows = 1,
                FreezeColumns = 2,
                AllowUnsorted = true,
                OuterSizeProvider = () => TableSize(80f),
                WidthScale = () => ImGuiHelpers.GlobalScale,
                // The cap is applied after the sort, so the rows listed are the first of the whole range in the chosen order.
                RowLimit = MaxRows,
                DrawFooter = () => _entriesDrew = true,
                RowId = line => line.Row.Entry.Id.GetHashCode(),
                StartLevels = EntriesColumns.SavedLevels(_entrySortName, _entrySortDescending, _hiddenColumns),
                ChangedLevels = levels =>
                {
                    (_entrySortName, _entrySortDescending) = EntriesColumns.SavedFromLevels(levels);
                    SaveEntriesTable();
                },
                HiddenChanged = flags =>
                {
                    _hiddenColumns = EntriesColumns.FromFlags(flags);
                    SaveEntriesTable();
                },
            });

        // The saved choices are pushed into ImGui's own table state once, as it may hold older ones.
        table.SetLevels(EntriesColumns.SavedLevels(_entrySortName, _entrySortDescending, _hiddenColumns));
        foreach (var column in _hiddenColumns)
        {
            table.SetColumnHidden((int)column, true);
        }

        return table;
    }

    // A choice made in the Columns popup. Hiding the sorted column ends the sort (the table does the same), so no hidden column orders the rows.
    private void ChooseColumns(HashSet<EntryColumn> hidden)
    {
        _hiddenColumns = hidden;
        foreach (var column in EntryColumnOrder)
        {
            _entriesTable.SetColumnHidden((int)column, hidden.Contains(column));
        }

        if (EntriesColumns.SortIndex(_entrySortName, new HashSet<EntryColumn>()) is var sorted and >= 0 && hidden.Contains((EntryColumn)sorted))
        {
            (_entrySortName, _entrySortDescending) = (string.Empty, false);
        }

        SaveEntriesTable();
    }

    // Once, after the first frame in which the table really drew: if the table shows a different sort from the saved one (ImGui's own copy won
    // on frame 1, or the library cleared the sort because ImGui had the sorted column hidden), push the saved one back. SetLevels calls no
    // callback, so nothing is saved here and the settings keep naming the saved sort.
    private void RepushSavedEntriesSort()
    {
        if (_entriesSortChecked || !_entriesDrew)
        {
            return;
        }

        var saved = EntriesColumns.SavedLevels(_entrySortName, _entrySortDescending, _hiddenColumns);
        if (SavedSortRepush.ShouldRepush(false, true, _entriesTable.Levels, saved))
        {
            _entriesTable.SetLevels(saved);
        }

        _entriesSortChecked = true;
    }

    // After the table is drawn: a column the table shows or hides differently from our choice (ImGui's own older state on the first frame)
    // is set to our choice. A change the player makes in the header menu reaches _hiddenColumns first, so it is never undone here.
    private void ReconcileHiddenColumns()
    {
        foreach (var column in EntryColumnOrder)
        {
            if (_entriesTable.Hidden[(int)column] != _hiddenColumns.Contains(column))
            {
                _entriesTable.SetColumnHidden((int)column, _hiddenColumns.Contains(column));
            }
        }
    }

    private void SaveEntriesTable()
    {
        if (_settings is null)
        {
            return;
        }

        _settings.EntriesHiddenColumns = EntriesColumns.Names(_hiddenColumns);
        _settings.EntriesSortColumn = _entrySortName;
        _settings.EntriesSortDescending = _entrySortDescending;
        _saveSettings?.Invoke();
    }

    private void DrawEntryLine(Snapshot snap, AllLine line)
    {
        var e = line.Row.Entry;
        // The first shown column carries the row's selection, hover and menu (the table knows which that is).
        var rowColumn = (EntryColumn)Math.Max(0, _entriesTable.FirstVisibleColumn);
        var rowHovered = false;

        // Moves to the next column. In the first shown one, a full-width selectable takes the row's hover and clicks.
        bool NextCell(EntryColumn column)
        {
            var shown = ImGui.TableNextColumn();
            if (column != rowColumn)
            {
                return shown;
            }

            var selected = _selectedEntry == e.Id;
            if (ImGui.Selectable("##row", selected, ImGuiSelectableFlags.SpanAllColumns))
            {
                _selectedEntry = selected ? null : e.Id;
            }

            rowHovered = ImGui.IsItemHovered();
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            {
                _selectedEntry = e.Id;
            }

            DrawRowMenu(snap, e);
            ImGui.SameLine(0f, 0f);
            return shown;
        }

        // The text of the hovered cell, when it is cut off.
        string? cut = null;
        void Cell(EntryColumn column, string text)
        {
            var shown = NextCell(column);
            var available = ImGui.GetContentRegionAvail().X;
            ImGui.TextUnformatted(text);
            if (shown && ImGui.IsItemHovered() && CutOff(available))
            {
                cut = text;
            }
        }

        NextCell(EntryColumn.Number);
        ImGui.TextUnformatted(line.Number);
        NextCell(EntryColumn.Time);
        ImGui.TextUnformatted(line.Time);
        Cell(EntryColumn.Type, line.Type);
        // False for a hidden column, where nothing is drawn and a hover test would answer for the cell before it.
        var whatShown = NextCell(EntryColumn.What);
        var whatSpace = ImGui.GetContentRegionAvail().X;
        ImGui.TextUnformatted(line.What);
        var clipped = CutOff(whatSpace);
        var whatHovered = whatShown && ImGui.IsItemHovered();
        NextCell(EntryColumn.Gil);
        ImGui.TextUnformatted(line.Gil);
        Cell(EntryColumn.Venue, line.Venue);
        Cell(EntryColumn.Status, line.Status);

        NextCell(EntryColumn.Qty);
        ImGui.TextUnformatted(line.Qty);
        NextCell(EntryColumn.UnitPrice);
        ImGui.TextUnformatted(line.UnitPrice);
        NextCell(EntryColumn.Tax);
        ImGui.TextUnformatted(line.Tax);
        var marketShown = NextCell(EntryColumn.Market);
        ImGui.TextUnformatted(line.Market);
        var marketHovered = marketShown && line.Market.Length > 0 && ImGui.IsItemHovered();
        Cell(EntryColumn.Notes, line.Notes);

        // One tooltip per row: the clipped What text in full, the label basis and the market note when those cells are hovered, then the
        // entry's number and short id with a hint about the menu, the only way to edit, delete or restore from this table.
        if (rowHovered)
        {
            var parts = new List<string>();
            var items = whatHovered ? line.Items : null;
            if (items is null && whatHovered && clipped)
            {
                parts.Add(line.What);
            }

            if (whatHovered && line.LabelNote.Length > 0)
            {
                parts.Add(line.LabelNote);
            }

            if (cut is not null)
            {
                parts.Add(cut);
            }

            if (marketHovered)
            {
                parts.Add(LedgerTips.Market);
            }

            parts.Add(line.IdLine + ". " + LedgerTips.RowMenuHint);
            var text = string.Join("\n", parts);
            if (items is null)
            {
                Tip.Show(text);
            }
            else
            {
                ItemListTooltip.Show(items, text);
            }
        }
    }

    // The Rewards table (1.13.0.0): a library table that keeps a subtotal row above each group. The table's rows are the reward lines;
    // OrderLevels puts the subtotals in (and applies the row cap after the sort), so the order is RewardGroupedOrder's.
    private SortableTable<RewardItem> BuildRewardsTable()
    {
        var columns = new[]
        {
            new TableColumn<RewardItem>("Group", i => RewardGroups.Name(i.Group), SortTip(LedgerTips.ColRewardGroup)),
            new TableColumn<RewardItem>("Time", i => i.Line?.Row.Entry.At, SortTip(LedgerTips.ColEntryTime), preferDescending: true),
            new TableColumn<RewardItem>("Gil", i => i.Line?.Row.Entry.GilDelta, SortTip(LedgerTips.ColEntryGil), preferDescending: true),
            new TableColumn<RewardItem>("Message", i => TextKey(i.Line?.Message), SortTip(LedgerTips.ColRewardMessage)),
            new TableColumn<RewardItem>("##actions", i => i.Line?.Row.Entry.Id.ToString(), LedgerTips.ColActions),
        };

        return new(
            "lgt-ledger-rewards",
            columns,
            options: new SortableTableOptions<RewardItem>
            {
                TableFlags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.Resizable
                    | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY,
                FreezeRows = 1,
                AllowUnsorted = true,
                OuterSizeProvider = () => TableSize(80f),
                NotSortableColumns = new[] { 4 },
                RowId = i => i.Line is { } line ? line.Row.Entry.Id.GetHashCode() : HashCode.Combine("subtotal", i.Group),
                OrderLevels = (lines, levels) => RewardGroupedOrder.Arrange(
                    lines, levels, i => i.Group, group => lines.First(l => l.Group == group).SubtotalRow(), group => levels.Order(group, columns), MaxRows),
            });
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

        _rewardsTable.Draw(rewards.Items, item =>
        {
            if (item.Line is not { } line)
            {
                DrawRewardSubtotal(item.Total);
                return;
            }

            ImGui.TableSetColumnIndex(0);
            FullText(line.Group);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(line.Time);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(line.Gil);
            ImGui.TableNextColumn();
            FullText(line.Message);
            ImGui.TableNextColumn();
            DrawActions(snap, line.Row.Entry);
        });
    }

    // The row that starts a reward group: its name, its entry count and its gil.
    private static void DrawRewardSubtotal(RewardGroupTotal total)
    {
        ImGui.TableSetColumnIndex(0);
        ImGui.TextColored(InferredColor, RewardGroups.Name(total.Group));
        Tip.Last(LedgerTips.RewardGroupRow);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.CountText(total.Count) + " entries");
        Tip.Last(LedgerTips.RewardGroupRow);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.SignedGil(total.Gil));
        Tip.Last(LedgerTips.RewardGroupRow);
    }

    private static string RetainerName(RetainerLine line) =>
        line.Row.Unsure ? line.Row.DisplayName + RetainerGilView.UnsureSuffix : line.Row.DisplayName;

    // The Total row is the table's footer: it sits after the last row, never sorts and never counts as a row.
    private SortableTable<RetainerLine> BuildRetainersTable() => new(
        "lgt-ledger-retainers",
        new[]
        {
            new TableColumn<RetainerLine>("Retainer", l => TextKey(RetainerName(l)), SortTip(RetainerTips.ColRetainer)),
            new TableColumn<RetainerLine>("Gil", l => l.Row.Gil, SortTip(RetainerTips.ColGil), preferDescending: true),
            new TableColumn<RetainerLine>("Listings", l => l.Row.ListingCount, SortTip(RetainerTips.ColListings + "\n" + RetainerTips.SalesPriceCheck), preferDescending: true),
            new TableColumn<RetainerLine>("Last seen", l => l.Row.LastSeen, SortTip(RetainerTips.ColLastSeen), preferDescending: true),
        },
        options: LedgerTable<RetainerLine>(() => TableSize(80f), footer: DrawRetainerTotal));

    private void DrawRetainerTotal()
    {
        if (_snap?.Retainers is not { } list)
        {
            return;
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
        Tip.Last(RetainerTips.TotalListings);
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
        // The rows are the logged-in character's, whichever ledger is picked, so forgetting is offered only while the two are
        // the same and that ledger can be written.
        var canForget = _forgetRetainer is not null && !snap.ReadOnly && snap.Character.Equals(_currentCharacter());
        _retainersTable.Draw(list.Lines, line => DrawRetainerRow(line, canForget));
        DrawForgetQuestion(canForget);
    }

    private void DrawRetainerRow(RetainerLine line, bool canForget)
    {
        ImGui.TableSetColumnIndex(0);
        var name = RetainerName(line);
        ImGui.PushID(line.Row.RetainerKey.ToString());
        try
        {
            ImGui.Selectable(name);
            Tip.Last(line.Row.Unsure ? RetainerTips.UnsureRow + "\n" + RetainerTips.RetainerRowHint : RetainerTips.RetainerRowHint);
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

    private sealed record EntryRow(LedgerEntry Entry, string ItemText, string Market, string Notes, string What, long? Median);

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
        OtherGilView OtherTotals);

    private sealed record AllLine(
        AllEntriesRow Row, string Number, string IdLine, string Time, string Type, string What, string LabelNote, string Gil, string Venue,
        string Status, string Qty, string UnitPrice, string Tax, string Market, string Notes, string PushKey,
        EntrySortKeys Keys, ItemPopup? Items);

    private sealed record AllList(IReadOnlyList<AllLine> Lines, AllEntriesView Totals);

    private sealed record RewardLine(RewardRow Row, string Time, string Group, string Gil, string Message);

    // One row of the Rewards table: a reward line, or (Line null) the subtotal row of its group. Total is the group's subtotal either way.
    private sealed record RewardItem(RewardGroup Group, RewardLine? Line, RewardGroupTotal Total)
    {
        public RewardItem SubtotalRow() => this with { Line = null };
    }

    private sealed record RewardList(IReadOnlyList<RewardLine> Lines, RewardsView View, IReadOnlyList<RewardItem> Items);
}
