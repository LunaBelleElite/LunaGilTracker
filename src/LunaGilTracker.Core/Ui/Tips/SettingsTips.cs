namespace LunaGilTracker.Core.Ui.Tips;

/// <summary>Plain-language explanations of the controls in the settings window; the window only shows these.</summary>
public static class SettingsTips
{
    /// <summary>The median window input.</summary>
    public const string MedianWindowDays = "How many past days are used to work out the typical (middle) price, not counting today. More days is steadier; fewer follows the market faster.";

    /// <summary>The minimum days input.</summary>
    public const string MinDays = "Days with a stored price needed before comparing. Keep it at or below the days used. A price at or below your target is flagged either way.";

    /// <summary>The warning under the minimum days input.</summary>
    public const string MinDaysWarning = "With fewer days used than days needed, prices are never compared with the typical price. Targets still work. Nothing is changed for you.";

    /// <summary>The percent below typical input.</summary>
    public const string PercentBelow = "How far below the typical price, in percent, a price must be to count as on sale. A lower number flags more items.";

    /// <summary>The thin sales input.</summary>
    public const string ThinSalesPerDay = "Items that sell fewer times a day than this are marked as thin sales, because their prices are less reliable.";

    /// <summary>The stale hours input.</summary>
    public const string StaleAfterHours = "How many hours old price data can be before it counts as stale and is shown dimmed.";

    /// <summary>The suppress on thin sales checkbox.</summary>
    public const string SuppressOnThinSales = "When on, an item with thin sales is never flagged as on sale. When off, it is still flagged and just gets a note.";

    /// <summary>The judge by combo.</summary>
    public const string JudgeBy = "Which price is judged: the one for the world you watch, or the lowest price across that world's whole data center.";

    /// <summary>The full-resolution days input.</summary>
    public const string FullResolutionDays = "How many days every recorded price is kept in full detail. Older days are squashed into one entry per day.";

    /// <summary>The rollup keep days input.</summary>
    public const string RollupKeepDays = "How many days of those squashed daily entries are kept. 0 keeps them forever.";

    /// <summary>The only record watched checkbox.</summary>
    public const string OnlyRecordWatched = "When on, prices you see in game are saved only for items on your watch list. When off, every item you look at is saved.";

    /// <summary>The default world combo.</summary>
    public const string DefaultWorld = "The world the add box starts on. Your home world is the default.";

    /// <summary>The history days input.</summary>
    public const string HistoryDays = "How many days of past sales are downloaded the first time an item is checked. More days means more to download.";

    /// <summary>The request ceiling input.</summary>
    public const string RequestCeiling = "A check that needs more requests than this asks you first. The most you can set is 25, to stay inside the market data service's request limit.";

    /// <summary>The largest history request input.</summary>
    public const string MaxEntries = "The most past sales one request may ask for. You rarely need to change this.";

    /// <summary>The reset button beside a changed setting.</summary>
    public const string RowReset = "Puts this setting back to its default value.";

    /// <summary>The theme preset combo.</summary>
    public const string Preset = "Picks the starting colours. Colours you changed yourself are kept.";

    /// <summary>The reset to preset button.</summary>
    public const string ResetToPreset = "Removes every colour you changed and goes back to the chosen preset.";

    /// <summary>The copy theme button.</summary>
    public const string CopyTheme = "Copies this theme to the clipboard as text, so you can share it or keep a backup.";

    /// <summary>The paste theme button.</summary>
    public const string PasteTheme = "Applies a theme you copied from this window. Your current colours are replaced.";

    /// <summary>The My themes heading.</summary>
    public const string MyThemes = "Themes you save are kept as small files of their own, so a settings reset does not remove them.";

    /// <summary>The name box for saving a theme.</summary>
    public const string ThemeName = "Name the theme you are using now, then press Save.";

    /// <summary>The save button.</summary>
    public const string ThemeSave = "Saves the current colours under this name. A theme with the same name is replaced.";

    /// <summary>The list of saved themes.</summary>
    public const string ThemeList = "Your saved themes. Theme files you put in the themes folder show here too.";

    /// <summary>The load button.</summary>
    public const string ThemeLoad = "Applies the chosen theme. Your current colours are replaced, so save them first to keep them.";

    /// <summary>The delete button.</summary>
    public const string ThemeDelete = "Deletes the chosen theme file. You are asked to press it twice.";

    /// <summary>The open folder button.</summary>
    public const string ThemeFolder = "Opens the themes folder, to back up your theme files or send one to someone.";

    /// <summary>The reset button beside a single changed colour.</summary>
    public const string SlotReset = "Puts this colour back to the one the preset uses.";

    /// <summary>The capture automatically checkbox.</summary>
    public const string CaptureAutomatically = "Turns all automatic recording on or off. Adding entries by hand works either way.";

    /// <summary>The record unexplained gil changes checkbox.</summary>
    public const string RecordUnexplainedGilChanges = "Records gil changes with no known cause. When off, these and guessed causes are not recorded. Changes made while the plugin was off still are.";

    /// <summary>The label from game messages checkbox.</summary>
    public const string LabelFromGameMessages = "Names an unexplained gil change using the game's own chat message, when the game sent one.";

    /// <summary>The label from context checkbox.</summary>
    public const string LabelFromContext = "Guesses the cause of a gil change from what you were doing, such as a teleport, a chocobo taxi or melding materia. Guesses are marked as probable.";

    /// <summary>The record vendor trades checkbox.</summary>
    public const string RecordVendorTrades = "Records items you buy from or sell to NPC shops.";

    /// <summary>The detect retainer sales from messages checkbox.</summary>
    public const string DetectRetainerSalesFromMessages = "Records a retainer sale when the game announces it in chat.";

    /// <summary>The infer retainer sales from inventory checkbox.</summary>
    public const string InferRetainerSalesFromInventory = "Finds retainer sales the chat missed, and double-checks caught ones, by comparing what each retainer was selling between visits. When off, it is skipped.";

    /// <summary>The purchase pairing window input.</summary>
    public const string PairWindow = "How many seconds the plugin waits for the game to confirm a purchase. Too few may miss slow confirmations.";

    /// <summary>The explain window input.</summary>
    public const string ExplainWindow = "How many seconds a gil change waits for something to explain it before it counts as unexplained.";

    /// <summary>The duplicate window input.</summary>
    public const string DuplicateWindow = "If the game confirms the same item and quantity twice within this many seconds, with no new purchase waiting, the second is ignored.";

    /// <summary>The transfer window input.</summary>
    public const string TransferWindow = "Your gil going up while a retainer's goes down, or the reverse, within this many seconds counts as one transfer.";

    /// <summary>The retainer visit gap input.</summary>
    public const string RetainerVisitGap = "How many seconds without any sign of a retainer end a visit. Leaving the summoning bell ends it at once. A longer gap treats a short pause as the same visit.";

    /// <summary>The retainer snapshot keep days input.</summary>
    public const string RetainerSnapshotKeepDays = "Days a retainer with an unread name is remembered after you last saw it. Named ones are removed only if you choose to forget them.";

    /// <summary>The reset ledger settings button.</summary>
    public const string ResetLedger = "Puts every ledger setting back to its default. Entries you already recorded are not deleted.";

    /// <summary>The "N of M rows verified" line of the gil message rows section (added 2026-12-12).</summary>
    public const string MessageChecks = "Each game message is compared with the gil that really changed. 10 exact matches in a row verify it; one mismatch withdraws it. Saved entries never change.";

    /// <summary>One line of the gil message rows section (added 2026-12-12).</summary>
    public const string MessageCheckRow = "The message's number, how often it matched your gil change exactly, and whether it is verified, still being checked, or doubtful after a mismatch.";

    /// <summary>The discovery log line (added 2026-12-12).</summary>
    public const string DiscoveryCount = "Notes on gil changes not fully explained, at most 200. Each holds game message numbers and the gil change, never names or text.";

    /// <summary>The heading of the price alerts group: when an alert comes and when the same one comes again.</summary>
    public const string AlertsHeading = "After a check you start. One alert per item, quality and market; again if it drops more, rises then hits again, your target changes, or you reload.";

    /// <summary>The alert chat line checkbox.</summary>
    public const string AlertChatLine = "After a price check you start, each new alert writes a chat line saying which item hit your target and where. The line stays in your chat log.";

    /// <summary>The alert banner checkbox.</summary>
    public const string AlertToast = "After a price check you start, a new alert shows a banner in the middle of the screen that fades by itself. Several at once share one banner.";

    /// <summary>The alert sound checkbox.</summary>
    public const string AlertSound = "After a price check you start, a new alert plays a game chat sound. Several new alerts at once play it only once.";

    /// <summary>The test alert button.</summary>
    public const string TestAlert = "Sends a made-up sample, marked as a test, through whichever of the three switches above are on. It does not count as a real alert.";

    /// <summary>The window background colour.</summary>
    public const string ColourPage = "Colours the background of each window.";

    /// <summary>The panel colour.</summary>
    public const string ColourPanel = "Colours cards, popups and scrollbar tracks.";

    /// <summary>The alternate panel colour.</summary>
    public const string ColourPanelAlt = "Colours input boxes, buttons and every other table row.";

    /// <summary>The rule colour.</summary>
    public const string ColourRule = "Colours thin divider lines.";

    /// <summary>The border colour.</summary>
    public const string ColourBorder = "Colours the outlines of boxes and inputs.";

    /// <summary>The heading background colour.</summary>
    public const string ColourHeaderBg = "Colours the background of table and section headings. Light themes pale it for tabs and table headings so dark text shows.";

    /// <summary>The body text colour.</summary>
    public const string ColourText = "Colours body text.";

    /// <summary>The dimmed text colour.</summary>
    public const string ColourTextMuted = "Colours secondary, dimmed text.";

    /// <summary>The heading text colour.</summary>
    public const string ColourHeaderText = "Colours the text on section heading bands.";

    /// <summary>The accent colour.</summary>
    public const string ColourAccent = "Colours highlights, tick marks and sliders.";

    /// <summary>The hovered button colour.</summary>
    public const string ColourButtonHover = "Colours a button under the pointer.";

    /// <summary>The pressed button colour.</summary>
    public const string ColourButtonActive = "Colours a button while it is pressed.";

    /// <summary>The scrollbar handle colour.</summary>
    public const string ColourScrollGrab = "Colours the part of a scrollbar you drag.";

    /// <summary>The hovered scrollbar handle colour.</summary>
    public const string ColourScrollGrabHover = "Colours the scrollbar handle under the pointer.";

    /// <summary>The selection colour.</summary>
    public const string ColourSelection = "Colours the background of a selected row or tab.";

    /// <summary>The gain colour.</summary>
    public const string ColourGain = "Colours gil coming in, and gains on charts.";

    /// <summary>The loss colour.</summary>
    public const string ColourLoss = "Colours gil going out, losses on charts and settings warnings.";
}
