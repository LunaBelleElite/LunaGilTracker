using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Inference;

/// <summary>A gil change nobody has claimed yet.</summary>
/// <param name="Id">Identifies the change.</param>
/// <param name="Delta">The signed change: gained above 0, spent below 0.</param>
/// <param name="At">When it was seen.</param>
public sealed record PendingGilChange(Guid Id, long Delta, DateTimeOffset At);

/// <summary>A gil change taken by a purchase, sale, trade or transfer. Its amount lives on the claiming entry's GilDelta.</summary>
/// <param name="DeltaId">Identifies the claimed change.</param>
/// <param name="Delta">The signed change.</param>
/// <param name="At">When it was seen.</param>
public sealed record GilClaim(Guid DeltaId, long Delta, DateTimeOffset At);

/// <summary>
/// Keeps the character's last known gil, turns each new reading into a signed change, holds each change for the
/// <see cref="LedgerSettings.ExplainWindow"/> so a purchase, sale, vendor trade or transfer can claim it, and turns
/// every change nobody claimed into a GilChange entry (labelled by <see cref="GilCauseLabeler"/>), except one the labeler
/// put down to the summoning bell, which becomes an <see cref="LedgerKind.Adjustment"/>, an untracked change. A change taken as
/// the player's side of a retainer transfer becomes a <see cref="LedgerKind.Transfer"/> entry, handed out by the next
/// <see cref="Resolve"/> or <see cref="CharacterLoggedOut"/>. Time is always passed in. Not thread-safe: the ledger
/// service calls it from one place.
/// </summary>
public sealed class GilDeltaTracker
{
    // The entrust and withdraw message rows of GilCauseMap (RetainerEntrust, RetainerWithdraw), stamped on a transfer they claimed.
    private const uint EntrustMessageId = 737;
    private const uint WithdrawMessageId = 736;

    private readonly Func<Guid> _newId;
    private readonly Func<LedgerSettings> _settings;
    private readonly GilCauseLabeler _labeler;
    private readonly Action<string>? _debug;

    private readonly List<PendingGilChange> _pending = new();
    private readonly List<RetainerChange> _retainerChanges = new();
    private readonly List<PlayerTransfer> _playerTransfers = new();
    private readonly List<TransferMark> _marks = new();

    // T2 (2026-12-12): transfers waiting to be handed out as entries. Never cleared by ForgetEverything, so a transfer seen just
    // before a login or logout is still booked, for the character it happened to.
    private readonly List<HeldTransfer> _transfers = new();

    private CharacterKey? _character;
    private long? _baseline;

    /// <summary>Creates a tracker.</summary>
    /// <param name="newId">Supplies entry ids (called once per entry produced).</param>
    /// <param name="settings">Supplies the current settings.</param>
    /// <param name="labeler">Labels changes nobody claims.</param>
    /// <param name="debug">Receives a line for each change dropped or resolved as a transfer, or null for none.</param>
    public GilDeltaTracker(Func<Guid> newId, Func<LedgerSettings> settings, GilCauseLabeler labeler, Action<string>? debug = null)
    {
        _newId = newId;
        _settings = settings;
        _labeler = labeler;
        _debug = debug;
    }

    /// <summary>
    /// Says which retainer is open now and when it was last looked at before this visit, or null when that is not known
    /// (2026-12-28); a transfer noted meanwhile is stamped with it. Set by the retainer inference.
    /// </summary>
    internal Func<RetainerStamp?>? RetainerAtHand { get; set; }

    /// <summary>The unclaimed changes, oldest first.</summary>
    public IReadOnlyList<PendingGilChange> Pending => _pending.OrderBy(p => p.At).ToList();

    // 2026-12-12 (T2, was: every transfer since the last login, since transfers made no entry; reset by a login or logout).
    /// <summary>
    /// The sum of the current character's gil changes treated as retainer transfers that are not yet handed out as Transfer
    /// entries, for the gil accounting check: once an entry is handed out its gil is counted with the entries instead, so a
    /// transfer is counted in exactly one of the two. Saturating; zero right after a <see cref="Resolve"/>, a logout, or a
    /// login (a held transfer of the character before keeps that character and is not counted here).
    /// </summary>
    public long TransferredTotal =>
        Views.Saturating.Sum(_transfers.Where(t => _character is { } who && t.Character.Equals(who)).Select(t => t.Delta));

    /// <summary>
    /// Starts tracking a character. A null gil means the baseline is taken from the next reading. A baseline produces
    /// no entry. Anything still pending from before is dropped, so log out first.
    /// </summary>
    /// <param name="character">Who logged in.</param>
    /// <param name="gil">Their gil, or null when unreadable.</param>
    /// <param name="at">When.</param>
    public void CharacterLoggedIn(CharacterKey character, long? gil, DateTimeOffset at)
    {
        ForgetEverything();
        _character = character;
        _baseline = gil;
    }

    /// <summary>
    /// Hands out the held transfers, resolves every pending change at once, whatever its age, then forgets the baseline,
    /// the held messages and the context flags.
    /// </summary>
    /// <param name="at">When.</param>
    /// <returns>The entries produced: the Transfer entries first.</returns>
    public IReadOnlyList<LedgerEntry> CharacterLoggedOut(DateTimeOffset at)
    {
        var entries = new List<LedgerEntry>();
        ReleaseTransfers(entries, at);
        foreach (var delta in _pending.OrderBy(p => p.At).ToList())
        {
            if (!_pending.Remove(delta))
            {
                continue; // already recorded with an earlier change's group
            }

            AddEntry(entries, delta, at, _pending.ToList());
        }

        ForgetEverything();
        return entries;
    }

    /// <summary>
    /// Reads the character's gil. The first reading with no baseline sets it and records nothing; a reading equal
    /// to the last is ignored; any other becomes a pending change unless it is the player side of a transfer.
    /// </summary>
    /// <param name="gil">The gil now.</param>
    /// <param name="at">When.</param>
    public void GilObserved(long gil, DateTimeOffset at)
    {
        if (_character is null)
        {
            return;
        }

        if (_baseline is null)
        {
            _baseline = gil;
            return;
        }

        var delta = gil - _baseline.Value;
        _baseline = gil;
        if (delta == 0)
        {
            return;
        }

        var transferWindow = _settings().TransferWindow;

        var retainer = _retainerChanges
            .Where(r => !r.Matched && !r.TransfersOnly && r.Delta == -delta && Within(r.At, at, transferWindow))
            .OrderBy(r => Distance(r.At, at)).FirstOrDefault();
        if (retainer is not null)
        {
            retainer.Matched = true;
            Transferred(delta, at, fromMessage: false, retainer.Stamp);
            Debug($"[LGT] gil change of {Signed(delta)} at {at:O} treated as a retainer transfer");
            return;
        }

        var sign = Math.Sign(delta);
        var mark = _marks
            .Where(m => m.Sign == sign && Within(m.At, at, transferWindow))
            .OrderBy(m => Distance(m.At, at)).FirstOrDefault();
        if (mark is not null)
        {
            _marks.Remove(mark);
            AddPlayerTransfer(delta, at);
            Transferred(delta, at, fromMessage: true, RetainerAtHand?.Invoke());
            Debug($"[LGT] gil change of {Signed(delta)} at {at:O} treated as a retainer transfer");
            return;
        }

        _pending.Add(new PendingGilChange(Guid.NewGuid(), delta, at));
    }

    /// <summary>
    /// Reads the character's gil for the baseline only: the baseline moves to it and nothing is recorded, held or
    /// reported (a change leaves one debug line).
    /// For readings taken while capture is switched off, so the next real change is measured from here.
    /// </summary>
    /// <param name="gil">The gil now.</param>
    public void BaselineObserved(long gil)
    {
        if (_character is not null)
        {
            if (_baseline is { } before && gil != before)
            {
                Debug($"[LGT] gil change of {Signed(gil - before)} not recorded: the ledger is switched off");
            }

            _baseline = gil;
        }
    }

    /// <summary>
    /// Takes a pending change. An exact amount always wins; otherwise, unless <paramref name="exactOnly"/>, the
    /// nearest in time of the right sign. A claimed change never becomes an entry of its own.
    /// </summary>
    /// <param name="sign">Positive for gil gained, negative for gil spent; 0 claims nothing.</param>
    /// <param name="exactAmount">The amount (never negative; the sign is separate) that wins, or null.</param>
    /// <param name="around">The time to measure from.</param>
    /// <param name="window">How far either side of <paramref name="around"/> counts, inclusive.</param>
    /// <param name="exactOnly">When true a change of another amount is never taken.</param>
    /// <returns>The claim, or null when nothing qualifies.</returns>
    public GilClaim? Claim(int sign, long? exactAmount, DateTimeOffset around, TimeSpan window, bool exactOnly = false)
    {
        sign = Math.Sign(sign);
        if (sign == 0)
        {
            return null;
        }

        var candidates = _pending.Where(p => Math.Sign(p.Delta) == sign && Within(p.At, around, window)).ToList();

        PendingGilChange? chosen = null;
        if (exactAmount is { } amount)
        {
            chosen = Nearest(candidates.Where(p => p.Delta == sign * amount), around);
        }

        if (chosen is null && !exactOnly)
        {
            chosen = Nearest(candidates, around);
        }

        if (chosen is null)
        {
            return null;
        }

        _pending.Remove(chosen);
        return new GilClaim(chosen.Id, chosen.Delta, chosen.At);
    }

    /// <summary>
    /// Takes part of one pending change (late gil, 2026-12-13): the claim is for <paramref name="amount"/> in the change's
    /// own sign and at its time. The whole change when the amount equals it; otherwise the rest stays pending as a new
    /// change (a new id, the same time), so it can still be claimed or labelled on its own.
    /// </summary>
    /// <param name="deltaId">The pending change.</param>
    /// <param name="amount">How much of it to take (positive, at most the change's size).</param>
    /// <returns>The claim, or null when the change is not pending or the amount does not fit in it.</returns>
    public GilClaim? ClaimPart(Guid deltaId, long amount)
    {
        var change = _pending.FirstOrDefault(p => p.Id == deltaId);
        if (change is null || amount <= 0 || amount > Views.Saturating.Abs(change.Delta))
        {
            return null;
        }

        var sign = Math.Sign(change.Delta);
        var index = _pending.IndexOf(change);
        _pending.RemoveAt(index);
        var rest = change.Delta - (sign * amount);
        if (rest != 0)
        {
            _pending.Insert(index, new PendingGilChange(Guid.NewGuid(), rest, change.At));
        }

        return new GilClaim(change.Id, sign * amount, change.At);
    }

    /// <summary>
    /// Notes a change in a retainer's gil. When the player's gil moved by the opposite amount within the
    /// <see cref="LedgerSettings.TransferWindow"/> (before or after), the two are one transfer: the player side is
    /// claimed and booked as a Solid Transfer entry (2026-12-12; it used to record nothing).
    /// </summary>
    /// <param name="delta">The retainer's signed change.</param>
    /// <param name="at">When.</param>
    /// <param name="transfersOnly">True to pair only with a player change an entrust or withdraw message claimed (see
    /// <see cref="NoteTransferMessage"/>), never with an ordinary unclaimed one: for a rise in a visit marked as sale
    /// proceeds, where a same-sized player change is too weak a proof.</param>
    /// <returns>True when it paired with a player change already seen; a player change that arrives later still
    /// pairs, and <see cref="WasRetainerChangeTransfer"/> then says so.</returns>
    public bool NoteRetainerGilChange(long delta, DateTimeOffset at, bool transfersOnly = false)
    {
        if (delta == 0)
        {
            return false;
        }

        var window = _settings().TransferWindow;
        var change = new RetainerChange(delta, at, transfersOnly, RetainerAtHand?.Invoke());
        _retainerChanges.Add(change);

        var pending = transfersOnly ? null : _pending
            .Where(p => p.Delta == -delta && Within(p.At, at, window))
            .OrderBy(p => Distance(p.At, at)).FirstOrDefault();
        if (pending is not null)
        {
            _pending.Remove(pending);
            Transferred(pending.Delta, pending.At, fromMessage: false, change.Stamp);
            change.Matched = true;
            return true;
        }

        var transfer = _playerTransfers
            .Where(t => !t.Paired && t.Delta == -delta && Within(t.At, at, window))
            .OrderBy(t => Distance(t.At, at)).FirstOrDefault();
        if (transfer is not null)
        {
            transfer.Paired = true;
            change.Matched = true;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Looks for the player's side of gil a retainer turned out to hold (2026-12-28), when no earlier look of the visit showed the
    /// retainer's own change: a waiting change of exactly the opposite amount that no held message names becomes the transfer, or
    /// a transfer not handed out yet that only its message proved is that gil. Each explains one rise.
    /// </summary>
    /// <param name="rise">How much the retainer's gil rose, above zero.</param>
    /// <param name="from">When the retainer's gil was last known; only a later player change counts.</param>
    /// <param name="to">The latest time that counts.</param>
    /// <param name="stamp">The retainer.</param>
    /// <param name="messageOnly">True to accept only a transfer its message proved, never a waiting change.</param>
    /// <returns>True when the player's side was found.</returns>
    internal bool TakeEntrusted(long rise, DateTimeOffset from, DateTimeOffset to, RetainerStamp stamp, bool messageOnly)
    {
        var held = _transfers.FindIndex(t => t.FromMessage && t.Delta == -rise && t.At > from && t.At <= to
            && _character is { } who && t.Character.Equals(who)
            && (t.Stamp is null || RetainerIdentity.Same(t.Stamp.Name, t.Stamp.Id, stamp.Name, stamp.Id))
            && _playerTransfers.Any(p => !p.Paired && p.Delta == t.Delta && p.At == t.At));
        if (held >= 0)
        {
            var transfer = _transfers[held];
            _playerTransfers.First(p => !p.Paired && p.Delta == transfer.Delta && p.At == transfer.At).Paired = true;
            _transfers[held] = transfer with { Stamp = transfer.Stamp ?? stamp };
            return true;
        }

        var waiting = messageOnly ? null : _pending
            .Where(p => p.Delta == -rise && p.At > from && p.At <= to && !_labeler.NamesExactly(p.Delta, p.At))
            .OrderByDescending(p => p.At).FirstOrDefault();
        if (waiting is null)
        {
            return false;
        }

        _pending.Remove(waiting);
        Transferred(waiting.Delta, waiting.At, fromMessage: false, stamp);
        return true;
    }

    /// <summary>Asks whether a retainer change noted earlier turned out to be one side of a transfer.</summary>
    /// <param name="delta">The retainer's signed change, as it was noted.</param>
    /// <param name="at">When it was noted.</param>
    /// <returns>True when it was paired with a player change. Records are kept for the explain window plus the
    /// transfer window after they were noted.</returns>
    public bool WasRetainerChangeTransfer(long delta, DateTimeOffset at) =>
        _retainerChanges.Any(r => r.Matched && r.Delta == delta && r.At == at);

    /// <summary>
    /// Notes an entrust or withdraw message (neither carries an amount). A player change of the right sign within the
    /// <see cref="LedgerSettings.TransferWindow"/>, before or after, is claimed as a transfer even when the retainer
    /// side was not seen, and booked as an Inferred Transfer entry carrying the message's id. Any other cause is ignored.
    /// </summary>
    /// <param name="cause">The message's cause.</param>
    /// <param name="at">When.</param>
    public void NoteTransferMessage(GilCause cause, DateTimeOffset at)
    {
        var sign = cause switch
        {
            GilCause.RetainerEntrust => -1,
            GilCause.RetainerWithdraw => 1,
            _ => 0,
        };
        if (sign == 0 || _character is null)
        {
            return;
        }

        var window = _settings().TransferWindow;
        var pending = _pending
            .Where(p => Math.Sign(p.Delta) == sign && Within(p.At, at, window))
            .OrderBy(p => Distance(p.At, at)).FirstOrDefault();
        if (pending is not null)
        {
            _pending.Remove(pending);
            AddPlayerTransfer(pending.Delta, pending.At);
            Transferred(pending.Delta, pending.At, fromMessage: true, RetainerAtHand?.Invoke());
            return;
        }

        _marks.Add(new TransferMark(sign, at));
    }

    // Sweep M1 (2026-12-12): a player change a message claimed as a transfer also pairs with a transfers-only retainer
    // change seen before it (a rise in a proceeds visit), which waits for exactly this proof.
    private void AddPlayerTransfer(long delta, DateTimeOffset at)
    {
        var transfer = new PlayerTransfer(delta, at);
        _playerTransfers.Add(transfer);
        var window = _settings().TransferWindow;
        var waiting = _retainerChanges
            .Where(r => !r.Matched && r.TransfersOnly && r.Delta == -delta && Within(r.At, at, window))
            .OrderBy(r => Distance(r.At, at)).FirstOrDefault();
        if (waiting is not null)
        {
            waiting.Matched = true;
            transfer.Paired = true;
        }
    }

    /// <summary>
    /// Hands out every held transfer as a Transfer entry (at once, whatever its age), then turns every change older than
    /// the explain window into an entry, oldest first, unless other work near it is still unresolved (a pending purchase,
    /// vendor trade or retainer visit), in which case it waits and can still be claimed. Also forgets old bookkeeping.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <param name="unresolvedNear">Told a change's time; true when work near that time is unresolved.</param>
    /// <returns>The entries produced: the Transfer entries first.</returns>
    public IReadOnlyList<LedgerEntry> Resolve(DateTimeOffset now, Func<DateTimeOffset, bool>? unresolvedNear = null)
    {
        var settings = _settings();
        var entries = new List<LedgerEntry>();
        ReleaseTransfers(entries, now);

        foreach (var delta in _pending.Where(p => now - p.At > settings.ExplainWindow).OrderBy(p => p.At).ToList())
        {
            if (unresolvedNear?.Invoke(delta.At) == true)
            {
                continue;
            }

            if (!_pending.Remove(delta))
            {
                continue; // already recorded with an earlier change's group
            }

            // A change still held for other work may yet be claimed by it, so it is never gathered into a group early.
            var groupable = _pending.Where(p => unresolvedNear?.Invoke(p.At) != true).ToList();
            AddEntry(entries, delta, now, groupable);
        }

        var keep = settings.ExplainWindow + settings.TransferWindow;
        _retainerChanges.RemoveAll(r => now - r.At > keep);
        _playerTransfers.RemoveAll(t => now - t.At > keep);
        _marks.RemoveAll(m => now - m.At > settings.TransferWindow);

        var oldest = _pending.Count > 0 ? _pending.Min(p => p.At) : now;
        _labeler.Prune((oldest < now ? oldest : now) - settings.ExplainWindow);

        return entries;
    }

    // 2026-12-12: a message that names several changes labels them all here, together (each keeps its own amount), and a
    // change several messages name is recorded as one entry per message; either way the entries share a GroupId and a reason.
    private void AddEntry(List<LedgerEntry> entries, PendingGilChange delta, DateTimeOffset now, IReadOnlyList<PendingGilChange> groupable)
    {
        var label = _labeler.Label(delta, _pending, groupable);
        if (label is null)
        {
            Debug($"[LGT] gil change of {Signed(delta.Delta)} at {delta.At:O} dropped: unexplained changes are not being recorded");
            return;
        }

        foreach (var member in label.Group)
        {
            _pending.Remove(member);
        }

        if (_character is not { } character)
        {
            return;
        }

        if (label.Group.Count == 0 && label.Splits.Count == 0)
        {
            // OI-76 (2026-12-12, user ruling; was: a GilChange labelled Retainer from the bell context, counted as made or
            // spent): a change at the summoning bell that no retainer move, transfer message or claimer paired is most likely a
            // transfer, so it is an Untracked change, counted nowhere. The labeler
            // still says Retainer; only what is booked here differs.
            if (label.Basis == LabelBasis.Context && label.Label == GilLabel.Retainer)
            {
                entries.Add(BellAdjustment(character, _newId(), delta, now));
                return;
            }

            entries.Add(Entry(character, _newId(), delta.At, delta.Delta, label.Label, label.Basis, label.LogMessageId,
                label.Confidence, label.Notes, null, null, now));
            return;
        }

        var group = _newId();
        if (label.Splits.Count > 0)
        {
            foreach (var part in label.Splits)
            {
                entries.Add(Entry(character, _newId(), delta.At, part.Delta, part.Label, LabelBasis.GameMessage, part.LogMessageId,
                    part.Confidence, part.Notes, label.Reason, group, now));
            }

            return;
        }

        foreach (var change in new[] { delta }.Concat(label.Group).OrderBy(c => c.At))
        {
            entries.Add(Entry(character, _newId(), change.At, change.Delta, label.Label, label.Basis, label.LogMessageId,
                label.Confidence, label.Notes, label.Reason, group, now));
        }
    }

    private static LedgerEntry Entry(
        CharacterKey character, Guid id, DateTimeOffset at, long gil, GilLabel label, LabelBasis? basis, uint? message,
        Confidence confidence, IReadOnlyList<LedgerNote> notes, string? reason, Guid? group, DateTimeOffset now) =>
        new(
            id, 1, character, at, LedgerKind.GilChange,
            ItemId: null, Quality: null, Quantity: 0, UnitPrice: null, Tax: null, GilDelta: gil,
            LedgerSource.Auto, confidence, Venue: null, label, basis, message,
            reason, notes, Array.Empty<ItemLine>(), group, Array.Empty<LedgerLink>(),
            Deleted: false, RecordedAt: now, GilAt: at); // OI-74 (2026-12-12): the change is its own reading

    // OI-76 (2026-12-12): the Untracked change booked for an unpaired change at the summoning bell. No venue (it is the
    // player's own gil); ProbableCause keeps the bell as the hint, and the discovery log still looks near it.
    private static LedgerEntry BellAdjustment(CharacterKey character, Guid id, PendingGilChange delta, DateTimeOffset now) =>
        new(
            id, 1, character, delta.At, LedgerKind.Adjustment,
            ItemId: null, Quality: null, Quantity: 0, UnitPrice: null, Tax: null, GilDelta: delta.Delta,
            LedgerSource.Auto, Confidence.Inferred, Venue: null, GilLabel.UntrackedChange, LabelBasis: null, LogMessageId: null,
            Reason: "Gil changed at a summoning bell and no retainer move matched it",
            new[] { LedgerNote.NeedsReview, LedgerNote.ProbableCause }, Array.Empty<ItemLine>(), GroupId: null,
            Array.Empty<LedgerLink>(), Deleted: false, RecordedAt: now, GilAt: delta.At);

    private void Debug(string line) => _debug?.Invoke(line);

    // T2 (2026-12-12, was: only added the delta to TransferredTotal, and no entry was ever made): holds the player's side of a
    // transfer, for the character tracked at this moment, until the next Resolve or logout hands it out as an entry.
    private void Transferred(long delta, DateTimeOffset at, bool fromMessage, RetainerStamp? stamp)
    {
        if (_character is { } character)
        {
            _transfers.Add(new HeldTransfer(character, delta, at, fromMessage, stamp));
        }
    }

    // Every id is drawn before any transfer is let go, so an id source that throws leaves them all held for the next call.
    private void ReleaseTransfers(List<LedgerEntry> entries, DateTimeOffset now)
    {
        if (_transfers.Count == 0)
        {
            return;
        }

        var made = _transfers.Select(t => TransferEntry(t, _newId(), now)).ToList();
        _transfers.Clear();
        entries.AddRange(made);
    }

    // An amount-paired transfer (the retainer's own gil moved by the opposite amount) is Solid; one claimed by an entrust or
    // withdraw message alone (no amount, no retainer side seen) is Inferred from that message.
    private static LedgerEntry TransferEntry(HeldTransfer t, Guid id, DateTimeOffset now) =>
        new(
            id, 1, t.Character, t.At, LedgerKind.Transfer,
            ItemId: null, Quality: null, Quantity: 0, UnitPrice: null, Tax: null, GilDelta: t.Delta,
            LedgerSource.Auto, t.FromMessage ? Confidence.Inferred : Confidence.Solid, Venue: null, Label: null, LabelBasis: null,
            LogMessageId: t.FromMessage ? (t.Delta < 0 ? EntrustMessageId : WithdrawMessageId) : null,
            Reason: t.Delta < 0 ? "Entrusted to a retainer" : "Withdrawn from a retainer",
            t.FromMessage ? new[] { LedgerNote.FromGameMessage, LedgerNote.UnverifiedMessage } : Array.Empty<LedgerNote>(),
            Array.Empty<ItemLine>(), GroupId: null, Array.Empty<LedgerLink>(), Deleted: false, RecordedAt: now,
            GilAt: t.At, // OI-74 (2026-12-12): the player's gil reading the transfer took
            Retainer: t.Stamp);

    private static string Signed(long delta) => delta > 0 ? $"+{delta}" : delta.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void ForgetEverything()
    {
        _pending.Clear();
        _retainerChanges.Clear();
        _playerTransfers.Clear();
        _marks.Clear();
        _labeler.Reset();
        _character = null;
        _baseline = null;
    }

    private static bool Within(DateTimeOffset a, DateTimeOffset b, TimeSpan window) => Distance(a, b) <= window.Ticks;

    private static long Distance(DateTimeOffset a, DateTimeOffset b) => Math.Abs((a - b).Ticks);

    private static PendingGilChange? Nearest(IEnumerable<PendingGilChange> deltas, DateTimeOffset around) =>
        deltas.OrderBy(d => Distance(d.At, around)).ThenBy(d => d.At).FirstOrDefault();

    private sealed class RetainerChange
    {
        public RetainerChange(long delta, DateTimeOffset at, bool transfersOnly, RetainerStamp? stamp)
        {
            Stamp = stamp;
            Delta = delta;
            At = at;
            TransfersOnly = transfersOnly;
        }

        public long Delta { get; }

        public DateTimeOffset At { get; }

        public bool TransfersOnly { get; }

        public RetainerStamp? Stamp { get; }

        public bool Matched { get; set; }
    }

    private sealed class PlayerTransfer
    {
        public PlayerTransfer(long delta, DateTimeOffset at)
        {
            Delta = delta;
            At = at;
        }

        public long Delta { get; }

        public DateTimeOffset At { get; }

        public bool Paired { get; set; }
    }

    private sealed record TransferMark(int Sign, DateTimeOffset At);

    private sealed record HeldTransfer(CharacterKey Character, long Delta, DateTimeOffset At, bool FromMessage, RetainerStamp? Stamp);
}
