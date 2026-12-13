using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ledger.Model;

/// <summary>What a ledger line records.</summary>
public enum LedgerKind : byte
{
    /// <summary>Something was bought.</summary>
    Purchase,

    /// <summary>Something was sold.</summary>
    Sale,

    /// <summary>A crafting session.</summary>
    Craft,

    /// <summary>A gil change with no item attached.</summary>
    GilChange,

    /// <summary>A gil movement entered by hand that fits no other kind.</summary>
    Manual,

    /// <summary>
    /// Gil the plugin could not explain, for example a change while it was not running. It corrects balances but is never
    /// profit or loss, so it is left out of made, spent, net and crafted profit. Appended last so stored values do not shift.
    /// </summary>
    Adjustment,

    /// <summary>
    /// Gil that moved between the player and one of their retainers (an entrust or a withdrawal): a move of the same gil from
    /// one pocket to another, never made, spent, net or crafted profit. The amount is the player's side of the move. Appended
    /// last so stored values do not shift (ledger file format 3, 2026-12-12): a build that does not know it skips the line, so
    /// such a build is made to treat the file as newer and read-only.
    /// </summary>
    Transfer,
}

/// <summary>Who wrote the entry's current state.</summary>
public enum LedgerSource : byte
{
    /// <summary>Written by automatic capture.</summary>
    Auto,

    /// <summary>Added by hand.</summary>
    Manual,

    /// <summary>An automatic entry later edited by the user.</summary>
    AutoEdited,
}

/// <summary>How sure the ledger is of an entry.</summary>
public enum Confidence : byte
{
    /// <summary>Confirmed by the game or vouched for by the user.</summary>
    Solid,

    /// <summary>Worked out from indirect signals.</summary>
    Inferred,
}

/// <summary>How one entry points at another.</summary>
public enum LinkKind : byte
{
    /// <summary>This entry corrects the target.</summary>
    Corrects,

    /// <summary>This entry is related to the target.</summary>
    RelatedTo,
}

/// <summary>Where a purchase or sale happened.</summary>
public enum LedgerVenue : byte
{
    /// <summary>The market board.</summary>
    MarketBoard,

    /// <summary>A retainer's market listings.</summary>
    Retainer,

    /// <summary>A mannequin.</summary>
    Mannequin,

    /// <summary>An NPC vendor.</summary>
    Vendor,
}

/// <summary>
/// What a gil change was for. The members after <see cref="Unexplained"/> up to <see cref="Other"/> are the fixed
/// manual pick-list; the rest are only ever set automatically.
/// </summary>
public enum GilLabel : byte
{
    /// <summary>Nothing claimed or labelled the change.</summary>
    Unexplained,

    /// <summary>A teleport fee.</summary>
    Teleport,

    /// <summary>A repair.</summary>
    Repair,

    /// <summary>An NPC vendor.</summary>
    Vendor,

    /// <summary>A reward.</summary>
    Reward,

    /// <summary>Gil sent or received by mail.</summary>
    Mail,

    /// <summary>Some other known cause.</summary>
    Other,

    /// <summary>The company chest.</summary>
    CompanyChest,

    /// <summary>A trade with another player.</summary>
    Trade,

    /// <summary>A chocobo taxi fare.</summary>
    ChocoboTaxi,

    /// <summary>Materia melding.</summary>
    Materia,

    /// <summary>Housing functions.</summary>
    Housing,

    /// <summary>A retainer.</summary>
    Retainer,

    /// <summary>Gil that changed while the plugin was not watching (see <see cref="LedgerKind.Adjustment"/>).</summary>
    UntrackedChange,
}

/// <summary>Why a label is what it is.</summary>
public enum LabelBasis : byte
{
    /// <summary>A game log message named the cause.</summary>
    GameMessage,

    /// <summary>A context flag was active: a guess.</summary>
    Context,

    /// <summary>The user picked it.</summary>
    User,
}

/// <summary>The fixed manual pick-list of gil labels.</summary>
public static class GilLabels
{
    private static readonly GilLabel[] Manual =
    {
        GilLabel.Teleport, GilLabel.Repair, GilLabel.Vendor, GilLabel.Reward, GilLabel.Mail, GilLabel.Other,
    };

    /// <summary>The labels the editor offers: Teleport, Repair, Vendor, Reward, Mail, Other, in that order.</summary>
    public static IReadOnlyList<GilLabel> ManualPickList => Manual;

    /// <summary>Whether a label is on the manual pick-list.</summary>
    /// <param name="label">The label to test.</param>
    /// <returns>True when the editor may offer it.</returns>
    public static bool IsManual(GilLabel label) => Array.IndexOf(Manual, label) >= 0;
}

/// <summary>One item and how many of it.</summary>
/// <param name="ItemId">The base item id.</param>
/// <param name="Quality">NQ or HQ.</param>
/// <param name="Quantity">How many.</param>
public sealed record ItemLine(uint ItemId, Quality Quality, int Quantity);

/// <summary>A pointer from one entry to another.</summary>
/// <param name="TargetId">The id of the entry pointed at.</param>
/// <param name="Kind">How this entry relates to it.</param>
public sealed record LedgerLink(Guid TargetId, LinkKind Kind);

/// <summary>
/// One revision of a ledger entry. An entry is the set of revisions sharing an <see cref="Id"/>; its current state
/// is its highest <see cref="Revision"/>. Lists compare by reference, so tests assert fields rather than whole records.
/// </summary>
/// <param name="Id">Stable across revisions.</param>
/// <param name="Revision">1 as first recorded; +1 per edit, delete, restore or merge mark.</param>
/// <param name="Character">The ledger's owner.</param>
/// <param name="At">When it happened (UTC).</param>
/// <param name="Kind">What the entry records.</param>
/// <param name="ItemId">Base item id; null when there is no single item.</param>
/// <param name="Quality">NQ or HQ of the item, when there is one.</param>
/// <param name="Quantity">0 when there is no item or the quantity is unknown.</param>
/// <param name="UnitPrice">Gil per unit, at least 0; null when unknown.</param>
/// <param name="Tax">Gil, at least 0; null when unknown (never assumed).</param>
/// <param name="GilDelta">Signed effect on the character's gil: spent below 0, made above 0; null when unknown.</param>
/// <param name="Source">Who wrote this state.</param>
/// <param name="Confidence">How sure the ledger is.</param>
/// <param name="Venue">Where a purchase or sale happened; null for other kinds.</param>
/// <param name="Label">What a gil change was for; null elsewhere.</param>
/// <param name="LabelBasis">Why the label is what it is; null when there is no label or it is Unexplained.</param>
/// <param name="LogMessageId">The game message that produced or labelled it.</param>
/// <param name="Reason">Free text; required on edit, delete and restore.</param>
/// <param name="Notes">Machine-readable caveats.</param>
/// <param name="Components">Materials consumed, or the items sold or bought together.</param>
/// <param name="GroupId">Entries from one crafting session share it.</param>
/// <param name="Links">Pointers to other entries.</param>
/// <param name="Deleted">True on a tombstone revision.</param>
/// <param name="RecordedAt">When this revision was written.</param>
/// <param name="GilAt">When the gil reading this entry's gil was taken from was seen; null when no gil change was seen for it or the entry predates the field. Written to the file only when not null (ledger format 4).</param>
public sealed record LedgerEntry(
    Guid Id,
    int Revision,
    CharacterKey Character,
    DateTimeOffset At,
    LedgerKind Kind,
    uint? ItemId,
    Quality? Quality,
    int Quantity,
    long? UnitPrice,
    long? Tax,
    long? GilDelta,
    LedgerSource Source,
    Confidence Confidence,
    LedgerVenue? Venue,
    GilLabel? Label,
    LabelBasis? LabelBasis,
    uint? LogMessageId,
    string? Reason,
    IReadOnlyList<LedgerNote> Notes,
    IReadOnlyList<ItemLine> Components,
    Guid? GroupId,
    IReadOnlyList<LedgerLink> Links,
    bool Deleted,
    DateTimeOffset RecordedAt,
    DateTimeOffset? GilAt = null);
