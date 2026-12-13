namespace LunaGilTracker.Core.Ui.Tips;

/// <summary>Plain-language tooltip texts for the retainer gil list, the total wealth line and the "needs a look" list, one constant per control or figure.</summary>
public static class RetainerTips
{
    /// <summary>The Retainers tab of the ledger window.</summary>
    public const string TabRetainers = "This character's retainers at the last look. An unnamed one unseen for the days kept in settings is removed the next time retainers are updated.";

    /// <summary>The Retainer column.</summary>
    public const string ColRetainer = "The retainer's name, or Unknown retainer if never read. An older row with no name is hidden and not counted when a newer row looks like the same retainer.";

    /// <summary>The Gil column of the retainer list.</summary>
    public const string ColGil = "The retainer's gil at the last look that could read it. A dash means no gil has been read for this retainer yet.";

    /// <summary>The Listings column.</summary>
    public const string ColListings = "How many listings (market slots in use) the retainer had at the last look.";

    /// <summary>The Last seen column.</summary>
    public const string ColLastSeen = "How long ago the plugin last updated this retainer's gil and listings.";

    /// <summary>The total row of the retainer list.</summary>
    public const string TotalRow = "The gil of the retainers in the list added up. A retainer whose gil was never seen counts as zero. An unsure row may repeat another, so its gil may count twice.";

    /// <summary>The note line above the retainer list: sales worked out from a retainer's listings are checked against the listed prices.</summary>
    // 2026-12-12 (ruling: only a rise far above the listed prices is refused), was: "... A gil rise that does not fit, after
    // market tax, is not recorded."
    public const string SalesPriceCheck = "Sales worked out from a retainer's listings are checked against the listed prices. A gil rise far above them is not recorded as a sale.";

    /// <summary>The "(unsure)" mark on a retainer row.</summary>
    public const string UnsureRow = "The plugin could not tell if this is the same retainer as another row, so it keeps both. Nothing is worked out from this row until the retainer is seen again.";

    /// <summary>A retainer's name cell in the retainer list: what a right-click offers (OI-151).</summary>
    public const string RetainerRowHint = "Right-click for the option to forget this retainer.";

    /// <summary>The "Forget this retainer" item of a retainer row's right-click menu.</summary>
    public const string ForgetRetainer = "Takes it out of the list and Total wealth, after a yes. Ledger entries stay. It comes back if seen again. Needs the logged-in character's ledger shown.";

    /// <summary>The Forget button that confirms forgetting a retainer.</summary>
    public const string ForgetRetainerConfirm = "Removes the stored record now. This cannot be undone, but opening the retainer again adds it back.";

    /// <summary>The Cancel button of the forget question.</summary>
    public const string ForgetRetainerCancel = "Closes this question. Nothing is removed.";

    /// <summary>The total wealth line on the front page, when at least one retainer's gil is known.</summary>
    public const string TotalWealth = "Your gil plus each retainer's gil when last closed. Approximate: gil moved to or from a retainer can be counted twice or missed until the visit gap passes.";

    /// <summary>The total wealth line on the front page, when no retainer's gil is known yet.</summary>
    public const string TotalWealthNoRetainer = "No retainer's gil has been seen yet, so this is only your own gil. Once the plugin has looked at a retainer, its gil is added here.";

    /// <summary>The total wealth line on the front page, when retainers have been seen but none has a readable gil yet.</summary>
    public const string TotalWealthGilNotRead = "The plugin has seen a retainer but could not read its gil yet, so this is only your own gil. Gil is read while a retainer is open.";

    /// <summary>The gentle notice on the front page.</summary>
    public const string ReviewNotice = "Entries the plugin could not explain, such as gil changed while it was not watching. Click to look and tag untracked changes; edit others in the ledger window.";

    /// <summary>The Date column of the needs-a-look list.</summary>
    public const string ReviewColDate = "When the plugin noticed the change, in your time zone.";

    /// <summary>The Amount column of the needs-a-look list.</summary>
    public const string ReviewColAmount = "How much the gil changed, yours or a retainer's. A dash means the amount is not known.";

    /// <summary>The What column of the needs-a-look list.</summary>
    public const string ReviewColWhat = "Why this entry is on the list, with the reason in brackets, such as which retainer it was.";

    /// <summary>The Tag it column of the needs-a-look list.</summary>
    public const string ReviewColTag = "Choose what this change was. The entry leaves the list once you tag it.";

    /// <summary>The reason field of a row in the needs-a-look list.</summary>
    public const string ReviewReason = "A short note saved with the change so you can see later why you tagged it. It is required.";

    /// <summary>The label picker of a row in the needs-a-look list.</summary>
    public const string ReviewLabelPicker = "What the gil was for. Only the Label button uses this choice.";

    /// <summary>The Acknowledge button.</summary>
    public const string ReviewAcknowledge = "Keeps this as an untracked change and takes it off the list. The amount stays as it is.";

    /// <summary>The Label button.</summary>
    public const string ReviewLabel = "Turns this into a gil change with the label picked beside it and takes it off the list. The amount then counts as made or spent.";

    /// <summary>The Manual button.</summary>
    public const string ReviewManual = "Turns this into a manual entry with no label and takes it off the list. The amount then counts as made or spent.";

    /// <summary>The Label and Manual buttons of an untracked change in a retainer.</summary>
    public const string ReviewRetainerOnlyAcknowledge = "This is gil in a retainer, not your own, so it can only be acknowledged. It never counts as made or spent.";

    /// <summary>The tag buttons of an entry that is not an untracked change.</summary>
    public const string ReviewNotTaggable = "Only an untracked change can be tagged here. Other entries can be edited in the ledger window.";

    /// <summary>The tag buttons while the reason is blank.</summary>
    public const string ReviewNeedsReason = "Type a short reason first. Every tag needs one.";

    /// <summary>The Close button of the needs-a-look list.</summary>
    public const string ReviewClose = "Closes this list. Closing it changes nothing.";
}
