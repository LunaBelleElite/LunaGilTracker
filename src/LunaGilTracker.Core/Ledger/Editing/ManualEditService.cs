using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ledger.Editing;

/// <summary>A new entry as the editor form supplies it.</summary>
/// <param name="Character">The ledger to add to.</param>
/// <param name="At">When it happened (UTC).</param>
/// <param name="Kind">What it records.</param>
/// <param name="ItemId">Base item id, when there is one.</param>
/// <param name="Quality">NQ or HQ, when there is an item.</param>
/// <param name="Quantity">How many; 0 when there is no item.</param>
/// <param name="UnitPrice">Gil per unit, or null.</param>
/// <param name="Tax">Gil, or null.</param>
/// <param name="GilDelta">Signed effect on the character's gil, or null.</param>
/// <param name="Venue">Where a purchase or sale happened, or null.</param>
/// <param name="Label">What a gil change was for; only from the manual pick-list.</param>
/// <param name="Reason">Optional free text.</param>
/// <param name="Components">Items bought, sold or consumed together, or null for none.</param>
public sealed record LedgerDraft(
    CharacterKey Character,
    DateTimeOffset At,
    LedgerKind Kind,
    uint? ItemId,
    Quality? Quality,
    int Quantity,
    long? UnitPrice,
    long? Tax,
    long? GilDelta,
    LedgerVenue? Venue,
    GilLabel? Label,
    string? Reason,
    IReadOnlyList<ItemLine>? Components = null);

/// <summary>
/// The editable fields of an entry, as the whole state the form wants it to have. Start from <see cref="From"/> and
/// change what the user changed. The kind and the time never change in an edit.
/// </summary>
/// <param name="At">When it happened (UTC): the stored value, sent back unchanged.</param>
/// <param name="ItemId">Base item id, when there is one.</param>
/// <param name="Quality">NQ or HQ, when there is an item.</param>
/// <param name="Quantity">How many.</param>
/// <param name="UnitPrice">Gil per unit, or null.</param>
/// <param name="Tax">Gil, or null.</param>
/// <param name="GilDelta">Signed effect on the character's gil, or null.</param>
/// <param name="Venue">Where a purchase or sale happened, or null.</param>
/// <param name="Label">What a gil change was for. A label different from the current one must be on the manual pick-list.</param>
public sealed record LedgerEdit(
    DateTimeOffset At,
    uint? ItemId,
    Quality? Quality,
    int Quantity,
    long? UnitPrice,
    long? Tax,
    long? GilDelta,
    LedgerVenue? Venue,
    GilLabel? Label)
{
    /// <summary>The editable fields of an entry as they stand now.</summary>
    /// <param name="entry">The entry's current state.</param>
    /// <returns>An edit that changes nothing.</returns>
    public static LedgerEdit From(LedgerEntry entry) =>
        new(entry.At, entry.ItemId, entry.Quality, entry.Quantity, entry.UnitPrice, entry.Tax, entry.GilDelta, entry.Venue, entry.Label);
}

/// <summary>How an untracked change is resolved.</summary>
public enum AdjustmentResolution
{
    /// <summary>Keep it an adjustment, drop the needs-review note: the user has seen it.</summary>
    Acknowledge,

    /// <summary>Make it a gil change with a label from the manual pick-list.</summary>
    AsGilChange,

    /// <summary>Make it a manual entry with no label.</summary>
    AsManual,
}

/// <summary>The outcome of a manual ledger operation.</summary>
/// <param name="Succeeded">True when the revision was written.</param>
/// <param name="Message">A player-readable reason when it was refused; null on success.</param>
/// <param name="Entry">The revision written; null when refused.</param>
public sealed record EditResult(bool Succeeded, string? Message, LedgerEntry? Entry)
{
    internal static EditResult Ok(LedgerEntry entry) => new(true, null, entry);

    internal static EditResult Fail(string message) => new(false, message, null);
}

/// <summary>
/// Manual add, edit, delete and restore. Writes revisions straight to the store and depends on nothing that infers,
/// queues or can be switched off, so no automatic-capture failure can block a manual entry.
/// </summary>
public sealed class ManualEditService
{
    /// <summary>The message shown when a ledger is read-only.</summary>
    public const string ReadOnlyMessage = "This ledger was written by a newer LunaGilTracker and cannot be changed.";

    /// <summary>The refusal when a retainer's untracked change is tagged as a gil change or a manual entry.</summary>
    public const string RetainerOnlyAcknowledgeMessage = "A retainer's untracked change can only be acknowledged: that gil is in the retainer, not yours.";

    /// <summary>The refusal when an edit would change where an untracked change happened (on a retainer or not).</summary>
    public const string AdjustmentVenueMessage = "Where an untracked change happened cannot be changed: acknowledge it, tag it or delete it instead.";

    /// <summary>The refusal when an edit would give a transfer an item, a price, a tax or another venue.</summary>
    public const string TransferFieldsMessage = "A transfer only moves gil: its item, price, tax and where it happened cannot be changed.";

    /// <summary>The refusal when an edit would move an entry to another time (user decision 2026-12-13).</summary>
    public const string TimeFixedMessage = "An entry's time cannot be changed. Delete it and add a new one instead.";

    /// <summary>The refusal when the entry gained a revision after the editor's form was filled from it.</summary>
    public const string StaleEditMessage = "This entry changed since you opened it. Close the editor and open it again.";

    private readonly ILedgerStore _store;
    private readonly IClock _clock;
    private readonly Func<Guid> _newId;

    /// <summary>Creates the service.</summary>
    /// <param name="store">Where revisions are written.</param>
    /// <param name="clock">Supplies the time stamped on each revision.</param>
    /// <param name="newId">Supplies ids for new entries.</param>
    public ManualEditService(ILedgerStore store, IClock clock, Func<Guid> newId)
    {
        _store = store;
        _clock = clock;
        _newId = newId;
    }

    /// <summary>Adds a new manual entry. The reason is optional.</summary>
    /// <param name="draft">The entry to add.</param>
    /// <returns>The written revision, or why it was refused.</returns>
    public EditResult Add(LedgerDraft draft)
    {
        if (IsReadOnly(draft.Character))
        {
            return EditResult.Fail(ReadOnlyMessage);
        }

        var problem = ValidateLabel(draft.Kind, draft.Label) ?? ValidateFields(draft.Kind, draft.ItemId, draft.Quantity, draft.UnitPrice, draft.Tax, draft.GilDelta);
        if (problem is not null)
        {
            return EditResult.Fail(problem);
        }

        var reason = string.IsNullOrWhiteSpace(draft.Reason) ? null : draft.Reason.Trim();
        var entry = new LedgerEntry(
            _newId(), 1, draft.Character, draft.At, draft.Kind, draft.ItemId, draft.Quality, draft.Quantity, draft.UnitPrice, draft.Tax,
            draft.GilDelta, LedgerSource.Manual, Confidence.Solid, draft.Venue, draft.Label,
            draft.Label is null ? null : LabelBasis.User, null, reason, Array.Empty<LedgerNote>(),
            draft.Components ?? Array.Empty<ItemLine>(), null, Array.Empty<LedgerLink>(), false, _clock.UtcNow);
        return Write(draft.Character, entry);
    }

    /// <summary>Writes a new revision with the changes. The reason is required.</summary>
    /// <param name="character">The ledger the entry is in.</param>
    /// <param name="id">The entry.</param>
    /// <param name="changes">The new editable state.</param>
    /// <param name="reason">Why; must not be blank.</param>
    /// <param name="expectedRevision">The revision number the edit form was filled from, or null to skip the check. When
    /// given and the entry's newest stored revision has another number, the edit is refused with
    /// <see cref="StaleEditMessage"/>, so a revision written meanwhile is not silently reverted.</param>
    /// <returns>The written revision, or why it was refused.</returns>
    public EditResult Edit(CharacterKey character, Guid id, LedgerEdit changes, string? reason, int? expectedRevision = null)
    {
        var (current, refusal) = Find(character, id, reason);
        if (current is null)
        {
            return EditResult.Fail(refusal!);
        }

        // Sweep2 (2026-12-12): a revision written after the form was filled (an automatic inference, say) is not reverted.
        if (expectedRevision is { } expected && current.Revision != expected)
        {
            return EditResult.Fail(StaleEditMessage);
        }

        if (current.Deleted)
        {
            return EditResult.Fail("This entry is deleted. Restore it before editing it.");
        }

        // 2026-12-13 (user decision): the time is fixed. It is never taken from the edit below, so the stored value stays.
        if (changes.At != current.At)
        {
            return EditResult.Fail(TimeFixedMessage);
        }

        // Sweep L6 (2026-12-12): moving an untracked change on or off a retainer would sidestep the retainer-only
        // Acknowledge rule (and move it in or out of the player's balance), so its venue is fixed.
        if (current.Kind == LedgerKind.Adjustment && changes.Venue != current.Venue)
        {
            return EditResult.Fail(AdjustmentVenueMessage);
        }

        // v0.5.1 (OI-92): a Transfer only moves gil; an item, price, tax or another venue would clutter it or take it off the
        // player's accounts. Only the amount (and the reason) can change; an unchanged field is accepted.
        if (current.Kind == LedgerKind.Transfer
            && (changes.ItemId != current.ItemId || changes.Quality != current.Quality || changes.Quantity != current.Quantity
                || changes.UnitPrice != current.UnitPrice || changes.Tax != current.Tax || changes.Venue != current.Venue))
        {
            return EditResult.Fail(TransferFieldsMessage);
        }

        var labelChanged = changes.Label != current.Label;
        var problem = (labelChanged ? ValidateLabel(current.Kind, changes.Label) : null)
            ?? ValidateFields(current.Kind, changes.ItemId, changes.Quantity, changes.UnitPrice, changes.Tax, changes.GilDelta);
        if (problem is not null)
        {
            return EditResult.Fail(problem);
        }

        var next = current with
        {
            Revision = current.Revision + 1,
            ItemId = changes.ItemId,
            Quality = changes.Quality,
            Quantity = changes.Quantity,
            UnitPrice = changes.UnitPrice,
            Tax = changes.Tax,
            GilDelta = changes.GilDelta,
            Venue = changes.Venue,
            Label = changes.Label,
            LabelBasis = labelChanged ? (changes.Label is null ? null : LabelBasis.User) : current.LabelBasis,
            Source = current.Source == LedgerSource.Auto ? LedgerSource.AutoEdited : current.Source,
            Confidence = Confidence.Solid,
            Reason = reason!.Trim(),
            RecordedAt = _clock.UtcNow,
        };
        return Write(character, next);
    }

    /// <summary>Writes a tombstone revision. The reason is required.</summary>
    /// <param name="character">The ledger the entry is in.</param>
    /// <param name="id">The entry.</param>
    /// <param name="reason">Why; must not be blank.</param>
    /// <returns>The written revision, or why it was refused.</returns>
    public EditResult Delete(CharacterKey character, Guid id, string? reason)
    {
        var (current, refusal) = Find(character, id, reason);
        if (current is null)
        {
            return EditResult.Fail(refusal!);
        }

        if (current.Deleted)
        {
            return EditResult.Fail("This entry is already deleted.");
        }

        return Write(character, current with
        {
            Revision = current.Revision + 1,
            Deleted = true,
            Reason = reason!.Trim(),
            RecordedAt = _clock.UtcNow,
        });
    }

    /// <summary>Reverses a delete with a copy of the last live revision. The reason is required.</summary>
    /// <param name="character">The ledger the entry is in.</param>
    /// <param name="id">The entry.</param>
    /// <param name="reason">Why; must not be blank.</param>
    /// <returns>The written revision, or why it was refused.</returns>
    public EditResult Restore(CharacterKey character, Guid id, string? reason)
    {
        var (current, refusal) = Find(character, id, reason);
        if (current is null)
        {
            return EditResult.Fail(refusal!);
        }

        if (!current.Deleted)
        {
            return EditResult.Fail("This entry is not deleted.");
        }

        var live = _store.Load(character).Revisions.Where(r => r.Id == id && !r.Deleted).ToList();
        if (live.Count == 0)
        {
            return EditResult.Fail("This entry has no earlier version to restore.");
        }

        var lastLive = LedgerRevisions.Latest(live);

        return Write(character, lastLive with
        {
            Revision = current.Revision + 1,
            Deleted = false,
            Reason = reason!.Trim(),
            RecordedAt = _clock.UtcNow,
        });
    }

    /// <summary>
    /// Tags an untracked change (an <see cref="LedgerKind.Adjustment"/> entry) by writing a new revision that drops its
    /// needs-review note. The amount, time and item fields are not touched. The revision is user-owned like any edit. The
    /// reason is required.
    /// </summary>
    /// <param name="character">The ledger the entry is in.</param>
    /// <param name="id">The entry.</param>
    /// <param name="resolution">What it becomes: still an adjustment (acknowledged), a gil change with a label, or a manual entry.</param>
    /// <param name="label">For <see cref="AdjustmentResolution.AsGilChange"/> only: a label from the manual pick-list. Ignored otherwise.</param>
    /// <param name="reason">Why; must not be blank.</param>
    /// <returns>The written revision, or why it was refused.</returns>
    public EditResult ResolveAdjustment(CharacterKey character, Guid id, AdjustmentResolution resolution, GilLabel? label, string? reason)
    {
        var (current, refusal) = Find(character, id, reason);
        if (current is null)
        {
            return EditResult.Fail(refusal!);
        }

        if (current.Deleted)
        {
            return EditResult.Fail("This entry is deleted. Restore it before tagging it.");
        }

        if (current.Kind != LedgerKind.Adjustment)
        {
            return EditResult.Fail("Only an untracked change can be tagged this way.");
        }

        // 2026-12-12 (OI-64, ruling): gil sitting in a retainer is never the player's income, so a retainer's untracked
        // change can only be acknowledged; tagging it would put the retainer's gil into the player's made or spent.
        if (current.Venue == LedgerVenue.Retainer && resolution != AdjustmentResolution.Acknowledge)
        {
            return EditResult.Fail(RetainerOnlyAcknowledgeMessage);
        }

        if (resolution == AdjustmentResolution.AsGilChange && (label is null || !GilLabels.IsManual(label.Value)))
        {
            return EditResult.Fail("Pick a label from the list: Teleport, Repair, Vendor, Reward, Mail or Other.");
        }

        var next = current with
        {
            Revision = current.Revision + 1,
            Notes = current.Notes.Where(n => n != LedgerNote.NeedsReview).ToList(),
            Source = current.Source == LedgerSource.Auto ? LedgerSource.AutoEdited : current.Source,
            Confidence = Confidence.Solid,
            Reason = reason!.Trim(),
            RecordedAt = _clock.UtcNow,
        };
        next = resolution switch
        {
            AdjustmentResolution.Acknowledge => next with { LabelBasis = LabelBasis.User },
            AdjustmentResolution.AsGilChange => next with { Kind = LedgerKind.GilChange, Label = label, LabelBasis = LabelBasis.User },
            AdjustmentResolution.AsManual => next with { Kind = LedgerKind.Manual, Label = null, LabelBasis = null },
            _ => throw new ArgumentOutOfRangeException(nameof(resolution), resolution, "Not a defined resolution."),
        };
        return Write(character, next);
    }

    /// <summary>Every revision of an entry, oldest first.</summary>
    /// <param name="character">The ledger the entry is in.</param>
    /// <param name="id">The entry.</param>
    /// <returns>The revisions; empty when the entry is unknown.</returns>
    public IReadOnlyList<LedgerEntry> History(CharacterKey character, Guid id) =>
        _store.Load(character).Revisions.Where(r => r.Id == id).OrderBy(r => r.Revision).ToList();

    private bool IsReadOnly(CharacterKey character) => _store.Load(character).State != LedgerLoadState.Ok;

    // Reason, read-only state and existence, in that order. Returns the current revision or the refusal text.
    private (LedgerEntry? Current, string? Refusal) Find(CharacterKey character, Guid id, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return (null, "A reason is required.");
        }

        var load = _store.Load(character);
        if (load.State != LedgerLoadState.Ok)
        {
            return (null, ReadOnlyMessage);
        }

        var revisions = load.Revisions.Where(r => r.Id == id).ToList();
        return revisions.Count == 0 ? (null, "That entry was not found.") : (LedgerRevisions.Latest(revisions), null);
    }

    private EditResult Write(CharacterKey character, LedgerEntry revision) =>
        _store.Append(character, new[] { revision })
            ? EditResult.Ok(revision)
            : EditResult.Fail("The ledger could not be written.");

    private static string? ValidateLabel(LedgerKind kind, GilLabel? label)
    {
        if (label is null)
        {
            return null;
        }

        if (kind != LedgerKind.GilChange)
        {
            return "Only a gil change can have a label.";
        }

        return GilLabels.IsManual(label.Value) ? null : "Pick a label from the list: Teleport, Repair, Vendor, Reward, Mail or Other.";
    }

    private static string? ValidateFields(LedgerKind kind, uint? itemId, int quantity, long? unitPrice, long? tax, long? gilDelta)
    {
        if (quantity < 0)
        {
            return "The quantity cannot be negative.";
        }

        if (itemId is not null && quantity < 1 && kind is LedgerKind.Purchase or LedgerKind.Sale or LedgerKind.Craft)
        {
            return "The quantity must be at least 1 when an item is set.";
        }

        if (unitPrice < 0)
        {
            return "The unit price cannot be negative.";
        }

        if (tax < 0)
        {
            return "The tax cannot be negative.";
        }

        if (kind == LedgerKind.Purchase && gilDelta > 0)
        {
            return "A purchase cannot add gil.";
        }

        if (kind == LedgerKind.Sale && gilDelta < 0)
        {
            return "A sale cannot take gil.";
        }

        return null;
    }
}
