namespace LunaGilTracker.Core.Ui.Tips;

/// <summary>
/// The plain-language hover explanations for the history window, the ledger entry editor, the across-worlds window's Refresh button and the ledger merge dialog.
/// Pure text so the exact wording can be tested; each window shows one next to the control it explains.
/// </summary>
public static class DialogTips
{
    // ---- History window ----

    /// <summary>A current / typical / data age line.</summary>
    public const string HistoryFlagLine = "Current: lowest price at the last check. Typical: the middle of recent days' prices, not today. Data age: how old the price data is.";

    /// <summary>The "newest stored price captured" line.</summary>
    public const string HistoryCaptured = "When the price the list shows for this entry was stored. Opening this window fetches nothing.";

    // 2026-12-15 (1.11.0.0): the four tips of the history window's Fetch past sales button (new).
    /// <summary>The Fetch past sales button at the top of the history window.</summary>
    public const string HistoryFetchPastSales =
        "Fetches up to 30 days of past sales for this item from every world in your chosen reach, even if Fetch past sales is off. Takes a few seconds per data center.";

    /// <summary>The Fetch past sales button when no home world is known.</summary>
    public const string HistoryFetchPastSalesNoHome =
        "Past sales need your home world to be known. Log in to a character first.";

    /// <summary>The Fetch past sales button while a price check is running.</summary>
    public const string HistoryFetchPastSalesChecking =
        "A price check is running. Fetch past sales again when it ends.";

    /// <summary>The Cancel button shown while the history window fetches past sales.</summary>
    public const string HistoryFetchPastSalesCancel =
        "Stops fetching past sales for this item. What was already saved is kept.";

    // 2026-12-16 (1.12.0.0): removed with the days shown box and the Listing prices tab: HistoryDaysShown, TabListingPrices, TabPastSales (the tab is gone; its words moved to PastReachLine)
    // and the seven HistoryCol tips (HistoryColDate, ...Quality, ...Min, ...Median, ...Max, ...Samples, ...Kind) of that tab's table. Added: PastReachLine, PastMetric and its three choices.

    /// <summary>The line under the item name: which worlds the past sales cover.</summary>
    public const string PastReachLine = "Sales stored for this item on each world in your reach, combined by day. From Fetch past sales, slowly after a check if on, or seen on the market board.";

    /// <summary>The Show box above the graphs.</summary>
    public const string PastMetric = "Which price of each day the graphs plot: the cheapest sale, the middle sale or the most expensive sale. The table lists all three.";

    /// <summary>The Lowest choice of the Show box.</summary>
    public const string PastMetricLowest = "The cheapest sale of each day, per unit, in gil. Prices wildly off that day's middle may be left out.";

    /// <summary>The Median choice of the Show box.</summary>
    public const string PastMetricMedian = "The middle sale price of each day, per unit, in gil. Across several worlds it is worked out from each world's middle price.";

    /// <summary>The Highest choice of the Show box.</summary>
    public const string PastMetricHighest = "The most expensive sale of each day, per unit, in gil. Prices wildly off that day's middle may be left out.";

    /// <summary>The past-sales price graph.</summary>
    // Superseded 2026-12-16 (1.12.0.0): was "Each dot is a day's middle sale price per unit, in gil. A triangle is far off the rest. The line runs on across days with no stored sales. Hover for that day." (the graphs now plot the price picked in Show)
    public const string PastGraph = "Each dot is a day's price per unit, in gil, picked in Show. A triangle is far off the rest. The line runs on across days with no stored sales. Hover for a day.";

    /// <summary>Past sales Date column.</summary>
    // Superseded 2026-12-16 (1.13.0.0): was "The day of the sales. Days follow UTC (world clock time), not your local time. Today's row can still change." (shortened so the tip plus the sort hint fits 160)
    public const string PastColDate = "The day of the sales, in UTC (world clock) not your local time. Today's row can still change.";

    /// <summary>Past sales Quality column.</summary>
    public const string PastColQuality = "HQ or NQ. High quality and normal quality sales are kept apart.";

    /// <summary>Past sales Low column.</summary>
    // Superseded 2026-12-16 (1.13.0.0): was "... Prices wildly off that day's middle may be left out." (shortened so the tip plus the sort hint fits 160)
    public const string PastColLow = "The cheapest sale that day, per unit, in gil. Prices far off the middle may be left out.";

    /// <summary>Past sales Median column.</summary>
    // Superseded 2026-12-16 (1.12.0.0): was "The middle sale price that day, per unit, in gil." (the table now combines the worlds of your reach)
    // Superseded 2026-12-16 (1.13.0.0): was "The middle sale price that day, per unit, in gil. Across several worlds it is worked out from each world's middle price." (shortened so the tip plus the sort hint fits 160)
    public const string PastColMedian = "The middle sale price that day, per unit in gil. Across worlds: from each world's middle price.";

    /// <summary>Past sales High column.</summary>
    // Superseded 2026-12-16 (1.13.0.0): was "... Prices wildly off that day's middle may be left out." (shortened so the tip plus the sort hint fits 160)
    public const string PastColHigh = "The most expensive sale that day, per unit, in gil. Prices far off the middle may be left out.";

    /// <summary>Past sales Sales column.</summary>
    public const string PastColSales = "How many separate sales that day's figures cover.";

    /// <summary>Added under every past sales column tip (1.12.1.0): the headers sort the table.</summary>
    // Superseded 2026-12-16 (1.13.0.0): was "Click to sort by this column. Click again to reverse, a third time for newest first." (shortened so the History tips fit 160 as shown)
    public const string PastColSortHint = "Click to sort, again to reverse, a third time for newest first.";

    /// <summary>Past sales Units column.</summary>
    public const string PastColUnits = "How many items those sales moved, counting every item in a stack.";

    // ---- Ledger entry editor ----

    /// <summary>The "Type" combo when adding.</summary>
    public const string EditorKind = "What sort of entry this is. Bought and Sold are for items, Gil change is gil with no item, and Manual is any other gil movement.";

    /// <summary>The type line when editing.</summary>
    public const string EditorKindFixed = "The type is fixed once an entry exists. To change it, delete the entry and add a new one.";

    /// <summary>The time line when editing.</summary>
    public const string EditorTimeFixed = "The time is fixed once an entry exists. For another time, delete the entry and add a new one.";

    /// <summary>The time box.</summary>
    public const string EditorTime = "When it happened, in your computer's local time, as year-month-day hour:minute. Seconds are optional.";

    /// <summary>The item search box.</summary>
    public const string EditorItemSearch = "Type part of an item name, or an item ID number, then click a match that appears below.";

    /// <summary>The clear item button.</summary>
    public const string EditorClearItem = "Forget the chosen item so you can pick a different one.";

    /// <summary>The HQ checkbox.</summary>
    public const string EditorHq = "Tick this if the item was high quality.";

    /// <summary>The quantity box.</summary>
    public const string EditorQuantity = "How many of the item. It must be at least 1 when an item is chosen.";

    /// <summary>The where combo.</summary>
    public const string EditorVenue = "Where it happened, such as the market board. You can leave it as (not set).";

    /// <summary>The price per unit box.</summary>
    public const string EditorUnitPrice = "Gil for one item. Whole numbers only, not negative. Leave it empty if you do not know.";

    /// <summary>The tax box.</summary>
    public const string EditorTax = "Tax paid in gil, if any. Whole numbers only, not negative. Leave it empty if you do not know.";

    /// <summary>The gil box for a purchase.</summary>
    public const string EditorGilPurchase = "The total gil you spent. Type a positive number; it is recorded as gil going out. Leave it empty if unknown.";

    /// <summary>The gil box for a sale.</summary>
    public const string EditorGilSale = "The total gil you made. Type a positive number; it is recorded as gil coming in. Leave it empty if unknown.";

    /// <summary>The gil box for a gil change or manual entry.</summary>
    public const string EditorGilChange = "How much your gil changed. A positive number is gil in, a negative number is gil out. Leave it empty if unknown.";

    /// <summary>The label combo.</summary>
    public const string EditorLabel = "Why your gil changed. When editing, Keep leaves the label the game or the plugin already worked out.";

    /// <summary>The reason box when a reason is required.</summary>
    public const string EditorReasonRequired = "Why you are making this change. It is saved in the entry's history, and the button stays off until you write one.";

    /// <summary>The reason box when an edit is naming an unexplained change.</summary>
    public const string EditorReasonExplaining = "Why you are labelling this entry. Leave it empty and the history records the label you picked.";

    /// <summary>The reason box when a reason is optional.</summary>

    public const string EditorReasonOptional = "Why you are adding this entry. It is saved in the entry's history, and you can leave it empty.";

    /// <summary>The confirm button when adding.</summary>
    public const string EditorConfirmAdd = "Saves the new entry to this character's ledger.";

    /// <summary>The confirm button when editing.</summary>
    public const string EditorConfirmEdit = "Saves your changes. The earlier version stays in the history.";

    /// <summary>The confirm button when deleting.</summary>
    public const string EditorConfirmDelete = "Marks the entry as deleted. It stays in the history and can be restored.";

    /// <summary>The confirm button when restoring.</summary>
    public const string EditorConfirmRestore = "Brings a deleted entry back as it was before it was deleted.";

    /// <summary>The cancel button.</summary>
    public const string EditorCancel = "Closes this window without saving anything.";

    /// <summary>The history heading.</summary>
    public const string EditorHistoryHeading = "Every change is saved as a new version and nothing is overwritten, so you can see how the entry changed.";

    /// <summary>The entry number and short id in the history heading.</summary>
    public const string EditorHistoryEntryId = "The entry's number in the ledger and the first 8 characters of its id. Copy ID in the ledger's right-click menu copies the whole id.";

    /// <summary>Rev column.</summary>
    public const string EditorColRev = "The version number. 1 is the original, and each change adds one.";

    /// <summary>Written column.</summary>
    public const string EditorColWritten = "When this version was saved, in your local time.";

    /// <summary>State column.</summary>
    public const string EditorColState = "What the entry looked like in this version: its item and quantity, or deleted.";

    /// <summary>Gil column.</summary>
    public const string EditorColGil = "The gil change in this version. Positive is gil in, negative is gil out.";

    /// <summary>Written by column.</summary>
    public const string EditorColWrittenBy = "Who saved this version: the plugin automatically, or you by hand. A ~ means the amount was worked out, not confirmed by the game.";

    /// <summary>Reason column.</summary>
    public const string EditorColReason = "The reason given for this version, if there was one.";

    // ---- Across-worlds window ----

    /// <summary>The Refresh button of the across-worlds window (added 2026-12-12, v0.6.1 tooltip pass: its text was inline).</summary>
    public const string CrossWorldRefresh = "Reads the stored prices again. Nothing is requested from the market data service.";

    // ---- Ledger merge dialog ----

    /// <summary>The source picker.</summary>
    public const string MergeSource = "The old ledger to copy entries from. It is never changed or deleted.";

    /// <summary>The target picker.</summary>
    public const string MergeTarget = "The ledger that receives the copied entries. It starts as the character you are logged in as.";

    /// <summary>The entries to copy line.</summary>
    public const string MergeEntriesToCopy = "Entries from the old ledger that the target does not have yet. These are the ones that will be added.";

    /// <summary>The duplicates line.</summary>
    public const string MergeDuplicates = "Entries the target already has, so they are left out to avoid doubles.";

    /// <summary>The conflicts line.</summary>
    public const string MergeConflicts = "Entries the target already holds in a different version. They are skipped and nothing is overwritten.";

    /// <summary>The months line.</summary>
    public const string MergeMonths = "Which months of the receiving ledger will get entries. Months are counted by world clock time (UTC).";

    /// <summary>The gil made line.</summary>
    public const string MergeGilMade = "Total gil coming in from the entries that will be copied.";

    /// <summary>The gil spent line.</summary>
    public const string MergeGilSpent = "Total gil going out from the entries that will be copied.";

    /// <summary>The no gil value line.</summary>
    public const string MergeWithoutGil = "Entries to copy that have no gil amount recorded, so they are left out of the totals above.";

    /// <summary>The reason box.</summary>
    public const string MergeReason = "Why you are merging. It is saved with the copied entries, and the Merge button stays off until you write one.";

    /// <summary>The merge button.</summary>
    public const string MergeButton = "Copies the listed entries into the target after making a safety copy. The old ledger is not changed, and there is no undo button.";

    /// <summary>The close button.</summary>
    public const string MergeClose = "Closes this window without merging anything further.";

    // ---- Sync dialog (ver-1.10.0.0-dev; shown on the sync dialog's controls and preview lines) ----

    /// <summary>The export button.</summary>
    public const string SyncExport = "Saves the ledgers it can read, with full history and gil readings, as one sync file in the export folder. A read-only (newer-version) ledger is left out.";

    /// <summary>The open-folder buttons (after an export, and beside Refresh).</summary>
    public const string SyncOpenFolder = "Opens the export folder in your file browser. Copy a sync file out of it to move it to the other computer, or into it to import it here.";

    /// <summary>The list of sync files.</summary>
    public const string SyncFileList = "Sync files in the export folder, newest first. Copy the other computer's file into that folder, then pick it here.";

    /// <summary>The refresh button.</summary>
    public const string SyncRefresh = "Looks in the export folder again for sync files.";

    /// <summary>The entries-to-add line.</summary>
    public const string SyncEntriesToAdd = "Entries in the file that this ledger does not have yet. They are added, with their history.";

    /// <summary>The duplicates line.</summary>
    public const string SyncDuplicates = "Entries this ledger already holds, including look-alikes with the same time, item and gil. They are skipped.";

    /// <summary>The entries-that-gain-an-edit line.</summary>
    public const string SyncExtended = "Entries this ledger already has that gain an edit or a delete made on the other computer, including corrections its own sync made.";

    /// <summary>The months line.</summary>
    public const string SyncMonths = "Which months of the ledger get new lines. Months are counted by world clock time (UTC).";

    /// <summary>The edited-on-both-computers line.</summary>
    public const string SyncConflicts = "Entries edited on both computers. The newer edit is kept in the entry's history, but your own edit is kept over any automatic change.";

    /// <summary>The untracked-changes-removed line.</summary>
    public const string SyncRemoved = "Untracked changes that the other computer's entries explain in full. They are marked deleted, not erased, so you can restore them.";

    /// <summary>The untracked-changes-reduced line.</summary>
    public const string SyncReduced = "Untracked changes that the other computer's entries explain in part. Each is lowered to the gil that is still unexplained.";

    /// <summary>The untracked-changes-left line.</summary>
    public const string SyncLeft = "Untracked changes that were looked at and not touched. They are not an error.";

    /// <summary>The retainer untracked-changes line.</summary>
    public const string SyncRetainerLeft = "Retainer untracked changes on one computer only that are still unexplained after this import. They stay as they are.";

    /// <summary>The retainer-entries-removed line.</summary>
    public const string SyncRetainerRemoved = "Retainer gil both computers counted. One entry stays; the other is marked deleted, not erased, so you can restore it.";

    /// <summary>The retainer-entries-reduced line.</summary>
    public const string SyncRetainerReduced = "Retainer gil both computers counted in part. Each entry is lowered to the gil only it counts; an entry is never raised.";

    /// <summary>The transfers-that-were-something-else line.</summary>
    public const string SyncRetainerChanged = "Gil that left you between logins and was only guessed to have gone to this retainer. The other computer's entries show it did not.";

    /// <summary>The gil-readings line.</summary>
    public const string SyncReadings = "Gil readings in the file that this computer does not have. They are added in time order.";

    /// <summary>The reason box.</summary>
    public const string SyncReason = "Why you are syncing. It is added to each entry the sync itself changes, and the Import button stays off until you write one.";

    /// <summary>The import button.</summary>
    public const string SyncImport = "Adds what the file holds, and removes or lowers untracked changes and retainer gil it explains, after a safety copy. Importing again changes nothing; no undo.";

    /// <summary>The close button.</summary>
    public const string SyncClose = "Closes this window without importing anything further.";

    // ---- Editor picker options (2026-12-12, v0.6.1 tips pass; shown on each option row of the What happened, Where and Label pickers) ----

    /// <summary>The Bought option of the What happened picker.</summary>
    public const string EditorKindBought = "Gil you spent buying an item.";

    /// <summary>The Sold option of the What happened picker.</summary>
    public const string EditorKindSold = "Gil you made from selling an item.";

    /// <summary>The Gil change option of the What happened picker.</summary>
    public const string EditorKindGilChange = "Gil that moved with no item, such as a reward, a repair or a teleport.";

    /// <summary>The Manual option of the What happened picker.</summary>
    public const string EditorKindManual = "Any other gil movement that you want to record by hand.";

    /// <summary>The (not set) option of the Where picker.</summary>
    public const string EditorVenueNotSet = "No place is recorded for this entry.";

    /// <summary>The Keep option of the Label picker.</summary>
    public const string EditorLabelKeep = "Keeps the label the game or the plugin already worked out for this entry.";

    /// <summary>The Teleport option of the Label picker.</summary>
    public const string EditorLabelTeleport = "Gil spent on a teleport.";

    /// <summary>The Repair option of the Label picker.</summary>
    public const string EditorLabelRepair = "Gil spent on repairs.";

    /// <summary>The Vendor option of the Label picker.</summary>
    public const string EditorLabelVendor = "Gil spent at, or made from, an NPC shop.";

    /// <summary>The Reward option of the Label picker.</summary>
    public const string EditorLabelReward = "Gil given to you as a reward.";

    /// <summary>The Mail option of the Label picker.</summary>
    public const string EditorLabelMail = "Gil sent or received by mail.";

    /// <summary>The Other option of the Label picker.</summary>
    public const string EditorLabelOther = "Any other reason your gil changed.";
}
