namespace LunaGilTracker.Core.Ui.Tips;

/// <summary>Plain-language tooltip texts for the retainer gil list and the total wealth line, one constant per control or figure.</summary>
public static class RetainerTips
{
    /// <summary>The Retainers tab of the ledger window.</summary>
    public const string TabRetainers = "This character's retainers at the last look. An unnamed one unseen for the days kept in settings is removed the next time retainers are updated.";

    /// <summary>The Retainer column.</summary>
    // Superseded 2026-12-16 (1.13.0.0): was "The retainer's name, or Unknown retainer if never read. An older row with no name is hidden and not counted when a newer row looks like the same retainer." (154; too long with the sort hint)
    public const string ColRetainer = "The retainer's name, or Unknown retainer if unread. An older unnamed row is hidden and not counted if a newer row looks like the same retainer.";

    /// <summary>The Gil column of the retainer list.</summary>
    public const string ColGil = "The retainer's gil at the last look that could read it. A dash means no gil has been read for this retainer yet.";

    /// <summary>The Listings column.</summary>
    // Superseded 2026-12-16 (1.13.0.0): was "How many listings (market slots in use) the retainer had at the last look." (shortened so the header tip, with SalesPriceCheck and the sort hint, fits 160)
    public const string ColListings = "Listings: market slots in use at the last look.";

    /// <summary>The Last seen column.</summary>
    public const string ColLastSeen = "How long ago the plugin last updated this retainer's gil and listings.";

    /// <summary>The total row of the retainer list.</summary>
    public const string TotalRow = "The gil of the retainers in the list added up. A retainer whose gil was never seen counts as zero. An unsure row may repeat another, so its gil may count twice.";

    /// <summary>The note line above the retainer list: sales worked out from a retainer's listings are checked against the listed prices.</summary>
    // 2026-12-12 (ruling: only a rise far above the listed prices is refused), was: "... A gil rise that does not fit, after
    // market tax, is not recorded."
    // Superseded 2026-12-16 (1.13.0.0): was "Sales worked out from a retainer's listings are checked against the listed prices. A gil rise far above them is not recorded as a sale." (the Listings header tip with the sort hint was 225)
    // Superseded 2026-12-28 (unexplained retainer gil is counted): was "... A rise far above them is not a sale."
    public const string SalesPriceCheck = "Sales found from listings are checked against listed prices. A rise far above them gets no item.";

    /// <summary>The "(unsure)" mark on a retainer row.</summary>
    public const string UnsureRow = "The plugin could not tell if this is the same retainer as another row, so it keeps both. Nothing is worked out from this row until the retainer is seen again.";

    /// <summary>A retainer's name cell in the retainer list: what a right-click offers (OI-151).</summary>
    public const string RetainerRowHint = "Right-click for the option to forget this retainer.";

    /// <summary>The "Forget this retainer" item of a retainer row's right-click menu.</summary>
    public const string ForgetRetainer = "Asks first, then removes it from the list and Total wealth. Ledger entries stay. It comes back if seen again. Needs your logged-in character's ledger shown.";

    /// <summary>The Forget button that confirms forgetting a retainer.</summary>
    public const string ForgetRetainerConfirm = "Removes the stored record now. This cannot be undone, but opening the retainer again adds it back.";

    /// <summary>The Cancel button of the forget question.</summary>
    public const string ForgetRetainerCancel = "Closes this question. Nothing is removed.";

    /// <summary>The total wealth line on the front page, when at least one retainer's gil is known.</summary>
    public const string TotalWealth = "Your gil plus each retainer's gil when last closed. Approximate: gil just moved to or from a retainer may be counted twice or missed until the visit ends.";

    /// <summary>The total wealth line on the front page, when no retainer's gil is known yet.</summary>
    public const string TotalWealthNoRetainer = "No retainer's gil has been seen yet, so this is only your own gil. Once the plugin has looked at a retainer, its gil is added here.";

    /// <summary>The total wealth line on the front page, when retainers have been seen but none has a readable gil yet.</summary>
    public const string TotalWealthGilNotRead = "The plugin has seen a retainer but could not read its gil yet, so this is only your own gil. Gil is read while a retainer is open.";

    /// <summary>The Listings cell of the total row.</summary>
    public const string TotalListings = "Market slots in use, added up over the retainers in the list.";
}
