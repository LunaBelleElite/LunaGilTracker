namespace LunaGilTracker.Core.Ledger.Model;

/// <summary>The ledger's settings, with the defaults the user accepted.</summary>
public sealed record LedgerSettings
{
    /// <summary>
    /// The settings a new install starts with: a NEW instance on every read (review3 A1, 2026-12-11). The host's
    /// configuration loader populates an object a property already holds, init-only properties included, so a shared
    /// instance used as a property initialiser would be overwritten with the user's saved values.
    /// </summary>
    public static LedgerSettings Default => new();

    /// <summary>Whether automatic capture runs (manual entry works either way).</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Whether gil changes nothing explains are recorded.</summary>
    public bool RecordUnexplainedGilChanges { get; init; } = true;

    /// <summary>Whether gil changes are labelled from game messages.</summary>
    public bool LabelFromGameMessages { get; init; } = true;

    /// <summary>Whether gil changes are labelled from context flags.</summary>
    public bool LabelFromContext { get; init; } = true;

    /// <summary>Whether NPC vendor trades are recorded.</summary>
    public bool RecordVendorTrades { get; init; } = true;

    /// <summary>How long a purchase request waits for its confirmation.</summary>
    public TimeSpan PairWindow { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How long a gil change waits to be explained.</summary>
    public TimeSpan ExplainWindow { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Two identical confirmations within this window are one event.</summary>
    public TimeSpan DuplicateWindow { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Two opposite gil changes within this window are a transfer.</summary>
    public TimeSpan TransferWindow { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Whether retainer sales are detected from game messages.</summary>
    public bool DetectRetainerSalesFromMessages { get; init; } = true;

    /// <summary>Whether retainer sales are inferred from inventory changes.</summary>
    public bool InferRetainerSalesFromInventory { get; init; } = true;

    /// <summary>A retainer visit ends after this long with no observation.</summary>
    public TimeSpan RetainerVisitGap { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Retainer snapshots with no name and no id, unseen for this many days, are pruned. Others are never pruned.</summary>
    public int RetainerSnapshotKeepDays { get; init; } = 30;
}
