using System.Globalization;
using LunaGilTracker.Core.Ledger.Accounting;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Views;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ledger.Inference;

/// <summary>
/// Turns mapped NPC shop and mannequin purchase messages (design L3) into Purchase and Sale entries and claims the
/// matching gil change from the <see cref="GilDeltaTracker"/>, so no gil is counted twice. Each message is held for
/// the <see cref="LedgerSettings.ExplainWindow"/>: an exact-amount change of the right sign claims it with no note;
/// at the window's end the nearest same-sign change is claimed with <see cref="LedgerNote.GilMismatch"/>, and when
/// there is none the entry carries the message's own total with <see cref="LedgerNote.NoGilSeen"/>. Time is always
/// passed in. Not thread-safe: the ledger service calls it from one place.
/// </summary>
public sealed class VendorTradeBuilder
{
    private readonly Func<Guid> _newId;
    private readonly Func<LedgerSettings> _settings;
    private readonly GilDeltaTracker _tracker;
    private readonly List<PendingTrade> _pending = new();
    private readonly Func<LedgerEntry, LedgerEntry?>? _latest;
    private readonly Func<long, DateTimeOffset, bool>? _namedElsewhere;
    private readonly Func<int, bool>? _givenUpElsewhere;
    private readonly Func<long>? _elsewhereVersion;

    // Late gil (2026-12-13): trades booked with NoGilSeen this session, still waiting for the change that will carry their gil.
    private readonly List<GivenUp> _givenUp = new();

    // Late gil guards (2026-12-13): the changes the late search found nothing for, with what it saw then (see PurchasePairer).
    private readonly Dictionary<Guid, SearchStamp> _searched = new();

    // The sums kept for one question (waiting trades, or given-up trades, of one sign near one time) until this builder's
    // lists or the settings change.
    private SumsKey? _waitingKey;
    private HashSet<long> _waitingSums = new();
    private SumsKey? _givenUpKey;
    private HashSet<long> _givenUpSums = new();

    /// <summary>Creates a builder.</summary>
    /// <param name="newId">Supplies entry ids (called once per entry produced).</param>
    /// <param name="settings">Supplies the current settings.</param>
    /// <param name="tracker">The tracker whose gil changes are claimed.</param>
    /// <param name="latest">Told an entry this builder handed out earlier; returns its latest revision when it may still be
    /// given a new one (that latest revision is still the automatic, live one), else null. Null when there is no store to
    /// ask: the builder's own copy is revised.</param>
    /// <param name="namedElsewhere">Told a signed gil amount and the time of a gil change; true when something outside the
    /// builder will account for exactly that amount (a held game message, a waiting market purchase). Null for nothing.</param>
    /// <param name="givenUpElsewhere">Told a sign; true when another list holds given-up entries a change of that sign could
    /// settle (the market purchase pairer's), so a waiting trade whose window ran out waits for a young change to be settled
    /// first. Null for none.</param>
    /// <param name="elsewhereVersion">A number that grows whenever anything <paramref name="namedElsewhere"/> reads changes,
    /// so a change the late search found nothing for is searched again only then. Null: it is treated as never changing.</param>
    public VendorTradeBuilder(
        Func<Guid> newId, Func<LedgerSettings> settings, GilDeltaTracker tracker,
        Func<LedgerEntry, LedgerEntry?>? latest = null, Func<long, DateTimeOffset, bool>? namedElsewhere = null,
        Func<int, bool>? givenUpElsewhere = null, Func<long>? elsewhereVersion = null)
    {
        _newId = newId;
        _settings = settings;
        _tracker = tracker;
        _latest = latest;
        _namedElsewhere = namedElsewhere;
        _givenUpElsewhere = givenUpElsewhere;
        _elsewhereVersion = elsewhereVersion;
    }

    /// <summary>How many trades are waiting for their gil change.</summary>
    public int PendingCount => _pending.Count;

    /// <summary>Trades booked with no gil change seen this session, still able to be settled by a late change.</summary>
    public int GivenUpCount => _givenUp.Count;

    /// <summary>
    /// Grows whenever the waiting or given-up trades change (late gil, 2026-12-13), so another list that asks
    /// <see cref="WaitsForExactly"/> or <see cref="GivenUpExactly"/> knows when an answer it had may have changed. Only ever grows.
    /// </summary>
    public long Version { get; private set; }

    /// <summary>Whether a trade of this sign is given up (late gil, 2026-12-13), so a change of that sign might still settle it.</summary>
    /// <param name="sign">Positive for a sale, negative for a purchase.</param>
    /// <returns>True when one is.</returns>
    public bool HasGivenUp(int sign) => _givenUp.Any(g => g.Sign == Math.Sign(sign));

    /// <summary>
    /// Whether a gil change at <paramref name="at"/> must still be held so a given-up trade can be settled from it (late gil,
    /// 2026-12-13): a trade it could settle is given up and the change is not yet older than the transfer window. Only matters
    /// when the transfer window is set longer than the explain window.
    /// </summary>
    /// <param name="at">The time of the gil change.</param>
    /// <param name="now">The current time.</param>
    /// <returns>True when the change should wait.</returns>
    public bool HoldsForLateGil(DateTimeOffset at, DateTimeOffset now) =>
        now - at <= _settings().TransferWindow && _givenUp.Any(g => Eligible(g, at));

    /// <summary>
    /// Settles trades given up earlier from changes that carry their gil (late gil, 2026-12-13), without finishing anything
    /// else; see <see cref="PurchasePairer.SettleLateGil"/>. A change is settled only once it is older than the transfer window.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <returns>The new revisions of the settled entries.</returns>
    public IReadOnlyList<LedgerEntry> SettleLateGil(DateTimeOffset now) => SettleLate(now, wait: true);

    /// <summary>
    /// Holds a shop or mannequin purchase message until its gil change is found. Any other cause, a message with no
    /// amount, or <see cref="LedgerSettings.RecordVendorTrades"/> off, is refused and records nothing.
    /// </summary>
    /// <param name="character">Whose ledger the entry will belong to.</param>
    /// <param name="cause">The mapped message.</param>
    /// <returns>True when the message was taken.</returns>
    public bool Add(CharacterKey character, MappedGilCause cause)
    {
        if (!_settings().RecordVendorTrades || cause.Amount is null || ShopKind(cause.Row.Cause) is null)
        {
            return false;
        }

        _pending.Add(new PendingTrade(character, cause, cause.Amount.Value));
        Version++;
        return true;
    }

    /// <summary>
    /// Whether a trade is still waiting within the explain window of <paramref name="at"/>, so the tracker should hold
    /// a gil change at that time instead of turning it into a gil change entry.
    /// </summary>
    /// <param name="at">The time of the gil change.</param>
    /// <returns>True when work near that time is unresolved.</returns>
    public bool HasUnresolvedNear(DateTimeOffset at)
    {
        var window = _settings().ExplainWindow;
        return _pending.Any(p => Math.Abs((p.Cause.At - at).Ticks) <= window.Ticks);
    }

    /// <summary>
    /// Whether a waiting trade would claim a change of exactly this signed amount at this time (late gil, 2026-12-13): its
    /// sign and total match and it lies within the explain window. Reads only.
    /// </summary>
    /// <param name="signedAmount">The signed amount of the change.</param>
    /// <param name="at">When the change was seen.</param>
    /// <returns>True when such a trade is waiting.</returns>
    public bool WaitsForExactly(long signedAmount, DateTimeOffset at)
    {
        var window = _settings().ExplainWindow;
        return signedAmount != 0 && _pending.Any(p => p.Cause.Row.Sign == Math.Sign(signedAmount)
            && p.Total == Saturating.Abs(signedAmount) && Math.Abs((p.Cause.At - at).Ticks) <= window.Ticks);
    }

    /// <summary>
    /// Whether trades given up earlier (booked with no gil seen, seen before <paramref name="at"/>, of the same sign and still
    /// open to a new revision) add up to exactly this signed amount (late gil, 2026-12-13), so a later call would settle them
    /// from a change of that amount. Reads only.
    /// </summary>
    /// <param name="signedAmount">The signed amount of the change (or of the part of it left over).</param>
    /// <param name="at">When the change was seen.</param>
    /// <returns>True when such trades are given up.</returns>
    public bool GivenUpExactly(long signedAmount, DateTimeOffset at)
    {
        var sign = Math.Sign(signedAmount);
        if (sign == 0)
        {
            return false;
        }

        // 2026-12-13 (late-guards; was: the store asked for every candidate on every question, and the market pairer's late search
        // asks up to 162 questions per drop): the sums of the candidates are worked out once and kept, and the store is asked only
        // when one of them matches. The answer is the same: the search over the revisable candidates only.
        var amount = Saturating.Abs(signedAmount);
        var key = new SumsKey(sign, at, Version, _settings());
        if (!key.Equals(_givenUpKey))
        {
            _givenUpSums = new HashSet<long>(PurchasePairer.AllSums(Candidates(sign, at).Take(GilSums.MaxPool).Select(g => g.Amount)));
            _givenUpKey = key;
        }

        if (!_givenUpSums.Contains(amount))
        {
            return false;
        }

        var pool = Candidates(sign, at).Where(g => Revisable(g) is not null).Take(GilSums.MaxPool).Select(g => g.Amount).ToList();
        return pool.Count > 0 && GilSums.Find(pool, amount, 1, GilSums.MaxPool) is not null;
    }

    /// <summary>
    /// Claims every exact match first, then settles trades given up earlier from a later change that carries their gil
    /// exactly, then finishes each trade older than the explain window (nearest same-sign change with a mismatch note, else
    /// the stated total with a no-gil note). A settled trade is handed out again as a new revision of its entry.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <returns>The entries produced, oldest message first.</returns>
    public IReadOnlyList<LedgerEntry> Resolve(DateTimeOffset now) => Run(now, finishAll: false);

    /// <summary>
    /// Finishes every trade at once, whatever its age (logout), still preferring an exact match, and still settling given-up
    /// trades from the gil read just before the logout. The given-up trades are then forgotten: none is settled across a logout.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <returns>The entries produced, oldest message first.</returns>
    public IReadOnlyList<LedgerEntry> Flush(DateTimeOffset now)
    {
        var entries = Run(now, finishAll: true);

        // A new session's baseline already holds any gil that moved meanwhile, so a trade given up in this session is never
        // settled by a change in a later one.
        _givenUp.Clear();
        _searched.Clear();
        Version++;
        return entries;
    }

    private IReadOnlyList<LedgerEntry> Run(DateTimeOffset now, bool finishAll)
    {
        var settings = _settings();
        var window = settings.ExplainWindow;
        var entries = new List<LedgerEntry>();
        var ordered = _pending.OrderBy(p => p.Cause.At).ToList();

        // Late gil (2026-12-13): a waiting trade's own exact change in its window stays its own, so exact claims come first;
        // then given-up trades are settled, before any waiting trade can take their gil as a mismatch; then exact claims
        // again, for a remainder a settlement left that is exactly a waiting trade. At logout (finishAll) nothing can follow,
        // so the transfer window is not waited out.
        ClaimExact(ordered, entries, now, window);
        entries.AddRange(SettleLate(now, wait: !finishAll));
        ClaimExact(ordered, entries, now, window);

        foreach (var trade in ordered.Where(t => _pending.Contains(t)))
        {
            if (!finishAll && (now - trade.Cause.At <= window || YoungChangeNear(trade, now, settings)))
            {
                continue;
            }

            if (!_pending.Remove(trade))
            {
                continue; // finished with an earlier trade that shared its gil change
            }

            Version++;

            if (Share(trade, now, window) is { } shared)
            {
                entries.AddRange(shared);
                continue;
            }

            var claim = _tracker.Claim(trade.Cause.Row.Sign, trade.Total, trade.Cause.At, window);
            if (claim is null)
            {
                var unseen = Build(trade, now, trade.Cause.Row.Sign * trade.Total, LedgerNote.NoGilSeen, exact: false, gilAt: null);

                // Late gil (2026-12-13): kept so the change that carries this gil later settles this entry (SettleLate).
                _givenUp.Add(new GivenUp(unseen, trade.Cause.Row.Sign, trade.Total));
                Version++;
                entries.Add(unseen);
            }
            else
            {
                entries.Add(Build(trade, now, claim.Delta, LedgerNote.GilMismatch, exact: false, claim.At));
            }
        }

        // A trade given up just now may already have its change pending, read after its window had passed (or at logout).
        entries.AddRange(SettleLate(now, wait: !finishAll));
        foreach (var g in _givenUp)
        {
            g.Fresh = false;
        }

        // Stable: a settled entry's new revision stays after its first one when both were handed out in this call.
        return entries.OrderBy(e => e.At).ToList();
    }

    private void ClaimExact(List<PendingTrade> ordered, List<LedgerEntry> entries, DateTimeOffset now, TimeSpan window)
    {
        foreach (var trade in ordered.Where(t => _pending.Contains(t)))
        {
            var claim = _tracker.Claim(trade.Cause.Row.Sign, trade.Total, trade.Cause.At, window, exactOnly: true);
            if (claim is not null)
            {
                _pending.Remove(trade);
                Version++;
                entries.Add(Build(trade, now, claim.Delta, LedgerNote.NoGilSeen, exact: true, claim.At));
            }
        }
    }

    // Late gil (2026-12-13, the market purchase fix carried over to shop trades): a gil change that comes after a trade was
    // given up, of the trade's sign, carries that trade's gil when no reading moved in its window. So a change that is exactly
    // one or more given-up trades, plus a remainder that something else accounts for exactly (nothing, waiting trades, a held
    // game message, a waiting market purchase), settles those trades: each gets a new revision with the reading's time,
    // without NoGilSeen and NeedsReview, its gil unchanged, and only the remainder stays pending. A change that is not such an
    // exact accounting is never touched. An entry the user has edited or deleted since, or one never written, is never revised
    // and leaves the list.
    //
    // Guards (2026-12-13, label late-guards; the twins of PurchasePairer's OI-183 to OI-186 fixes): a given-up trade is settled
    // only by a change seen at most PurchasePairer.LateGilLimit after it, and leaves the list once no pending change can be
    // that; a change is settled only once it is older than the transfer window (wait), so a retainer transfer that pairs with it
    // just after the reading still can; a change that waiting trades, a held game message or a waiting market purchase or
    // request names whole is left to that; and a change the search found nothing for is not searched again until something the
    // search read has changed.
    private IReadOnlyList<LedgerEntry> SettleLate(DateTimeOffset now, bool wait)
    {
        var entries = new List<LedgerEntry>();
        if (_givenUp.Count == 0)
        {
            return entries;
        }

        var settings = _settings();
        var changes = _tracker.Pending.Where(d => d.Delta != 0).ToList(); // oldest first
        var oldest = changes.Count > 0 && changes[0].At < now ? changes[0].At : now;
        if (_givenUp.RemoveAll(g => oldest - g.Entry.At > PurchasePairer.LateGilLimit) > 0)
        {
            Version++;
        }

        if (_searched.Count > 0)
        {
            foreach (var id in _searched.Keys.Where(id => changes.All(c => c.Id != id)).ToList())
            {
                _searched.Remove(id);
            }
        }

        foreach (var change in changes)
        {
            if (wait && now - change.At <= settings.TransferWindow)
            {
                continue;
            }

            if (_searched.TryGetValue(change.Id, out var seen) && seen.Equals(Stamp(settings)))
            {
                continue; // nothing the search reads has changed since it found nothing for this change
            }

            while (_givenUp.Count > 0)
            {
                var pick = PickSettlement(change);
                if (pick is null)
                {
                    _searched[change.Id] = Stamp(settings);
                    break;
                }

                var bases = pick.Select(g => (Given: g, Latest: Revisable(g))).ToList();
                var refused = bases.Where(b => b.Latest is null).Select(b => b.Given).ToList();
                if (refused.Count > 0)
                {
                    foreach (var g in refused)
                    {
                        _givenUp.Remove(g);
                    }

                    Version++;
                    continue; // try again without them
                }

                var sum = Saturating.Sum(pick.Select(g => g.Amount));
                if (_tracker.ClaimPart(change.Id, sum) is not { } claim)
                {
                    break;
                }

                var whole = Saturating.Abs(change.Delta);
                var reason = sum == whole
                    ? "The gil was seen late, after the shop trade was booked without it"
                    : "The gil was seen late, after the shop trade was booked without it, as part of "
                        + whole.ToString("N0", CultureInfo.InvariantCulture) + " gil taken in one change";
                foreach (var (g, latest) in bases.OrderBy(b => b.Given.Entry.At))
                {
                    _givenUp.Remove(g);
                    Version++;
                    var e = latest!;
                    var unverified = e.Notes.Contains(LedgerNote.UnverifiedMessage) || e.Notes.Contains(LedgerNote.MessageDemoted);
                    entries.Add(e with
                    {
                        Revision = e.Revision + 1,
                        Confidence = unverified ? Confidence.Inferred : Confidence.Solid,
                        Notes = e.Notes.Where(n => n is not LedgerNote.NoGilSeen and not LedgerNote.NeedsReview).ToList(),
                        Reason = reason,
                        RecordedAt = now,
                        GilAt = claim.At,
                    });
                }

                break; // the change is spent, or only its accounted remainder is left (under a new id)
            }
        }

        return entries;
    }

    // The given-up trades whose gil this change carries, with a remainder that is zero or accounted for exactly. Fewest trades
    // first; a set that leaves no remainder wins. None when the whole change is accounted for by something else.
    private IReadOnlyList<GivenUp>? PickSettlement(PendingGilChange change)
    {
        var sign = Math.Sign(change.Delta);
        var whole = Saturating.Abs(change.Delta);
        var pool = Candidates(sign, change.At).Take(GilSums.MaxPool).ToList();
        if (pool.Count == 0 || Accounted(sign * whole, change.At))
        {
            return null;
        }

        // 2026-12-13 (late-guards): the full search runs only when one of the pool's sums is the change (see PurchasePairer).
        var amounts = pool.Select(g => g.Amount).ToList();
        var exact = PurchasePairer.AllSums(amounts).Contains(whole) ? GilSums.Find(amounts, whole, 1, GilSums.MaxPool) : null;
        if (exact is not null)
        {
            return exact.Select(i => pool[i]).ToList();
        }

        var near = Math.Min(pool.Count, PurchasePairer.MaxWithRemainderPool);
        for (var size = 1; size <= Math.Min(near, PurchasePairer.MaxWithRemainderSet); size++)
        {
            foreach (var set in PurchasePairer.Subsets(near, size))
            {
                var sum = 0L;
                var fits = true;
                foreach (var i in set)
                {
                    if (sum > whole - pool[i].Amount)
                    {
                        fits = false;
                        break;
                    }

                    sum += pool[i].Amount;
                }

                if (fits && sum < whole && Accounted(sign * (whole - sum), change.At))
                {
                    return set.Select(i => pool[i]).ToList();
                }
            }
        }

        return null;
    }

    // Given-up trades of this sign seen strictly before the change (a change seen earlier cannot be their gil) and at most
    // PurchasePairer.LateGilLimit before it (2026-12-13, late-guards), nearest first.
    private IEnumerable<GivenUp> Candidates(int sign, DateTimeOffset at) =>
        _givenUp.Where(g => g.Sign == sign && Eligible(g, at))
            .OrderBy(g => Math.Abs((g.Entry.At - at).Ticks)).ThenBy(g => g.Entry.At);

    private static bool Eligible(GivenUp g, DateTimeOffset at) =>
        g.Amount > 0 && g.Entry.At < at && at - g.Entry.At <= PurchasePairer.LateGilLimit;

    private SearchStamp Stamp(LedgerSettings settings) => new(Version, _elsewhereVersion?.Invoke() ?? 0, settings);

    // A waiting trade whose window ran out is not finished while a change of its sign near it is younger than the transfer
    // window and some list holds a given-up entry of that sign (see PurchasePairer.YoungDropNear).
    private bool YoungChangeNear(PendingTrade trade, DateTimeOffset now, LedgerSettings settings)
    {
        var sign = trade.Cause.Row.Sign;
        return (HasGivenUp(sign) || _givenUpElsewhere?.Invoke(sign) == true)
            && _tracker.Pending.Any(c => Math.Sign(c.Delta) == sign && now - c.At <= settings.TransferWindow
                && Math.Abs((c.At - trade.Cause.At).Ticks) <= settings.ExplainWindow.Ticks);
    }

    // A remainder is accounted for when waiting trades of its sign near the change add up to it exactly, or something outside
    // the builder names exactly it. 2026-12-13 (late-guards; was a GilSums.Find per question): the sums the waiting trades can
    // make are worked out once per sign and time and kept until this builder's lists or the settings change.
    private bool Accounted(long signedRemainder, DateTimeOffset at)
    {
        var settings = _settings();
        var sign = Math.Sign(signedRemainder);
        var key = new SumsKey(sign, at, Version, settings);
        if (!key.Equals(_waitingKey))
        {
            var window = settings.ExplainWindow.Ticks;
            _waitingSums = new HashSet<long>(PurchasePairer.AllSums(
                _pending.Where(t => t.Cause.Row.Sign == sign && Math.Abs((t.Cause.At - at).Ticks) <= window)
                    .OrderBy(t => Math.Abs((t.Cause.At - at).Ticks))
                    .Take(GilSums.MaxPool)
                    .Select(t => t.Total)));
            _waitingKey = key;
        }

        return _waitingSums.Contains(Saturating.Abs(signedRemainder))
            || _namedElsewhere?.Invoke(signedRemainder, at) == true;
    }

    // The entry to revise: the builder's own copy while it is fresh (handed out by the call still running, so not yet stored
    // or editable) or when there is no store to ask; otherwise the store's latest revision, or null when it may not be revised.
    private LedgerEntry? Revisable(GivenUp g) => g.Fresh || _latest is null ? g.Entry : _latest(g.Entry);

    // 2026-12-12 (the merged-drop field case): one gil change that is exactly this trade plus other waiting trades of the same
    // sign is shared out between them, each keeping its own total, instead of one claiming it all with GilMismatch and another
    // booking its total a second time with NoGilSeen.
    private IReadOnlyList<LedgerEntry>? Share(PendingTrade trade, DateTimeOffset now, TimeSpan window)
    {
        var sign = trade.Cause.Row.Sign;
        var changes = _tracker.Pending
            .Where(c => Math.Sign(c.Delta) == sign && Math.Abs((c.At - trade.Cause.At).Ticks) <= window.Ticks)
            .OrderBy(c => Math.Abs((c.At - trade.Cause.At).Ticks)).ThenBy(c => c.At)
            .ToList();
        foreach (var change in changes)
        {
            var need = Saturating.Sub(Saturating.Abs(change.Delta), trade.Total);
            if (need <= 0)
            {
                continue;
            }

            var pool = _pending
                .Where(t => t.Cause.Row.Sign == sign && Math.Abs((t.Cause.At - change.At).Ticks) <= window.Ticks)
                .OrderBy(t => Math.Abs((t.Cause.At - change.At).Ticks)).ThenBy(t => t.Cause.At)
                .Take(GilSums.MaxPool)
                .ToList();
            var pick = GilSums.Find(pool.Select(t => t.Total).ToList(), need, 1, GilSums.MaxPool);
            if (pick is null || _tracker.Claim(sign, Saturating.Abs(change.Delta), change.At, TimeSpan.Zero, exactOnly: true) is not { } claim)
            {
                continue;
            }

            var members = pick.Select(i => pool[i]).ToList();
            foreach (var m in members)
            {
                _pending.Remove(m);
            }

            Version++;

            var group = _newId();
            var reason = "Part of " + (claim.Delta > 0 ? "+" : string.Empty) + claim.Delta.ToString("N0", CultureInfo.InvariantCulture)
                + " gil taken in one change (" + (members.Count + 1).ToString(CultureInfo.InvariantCulture) + " shop trades)";
            return new[] { trade }.Concat(members).OrderBy(t => t.Cause.At)
                .Select(t => Build(t, now, sign * t.Total, LedgerNote.NoGilSeen, exact: true, claim.At) with { Reason = reason, GroupId = group })
                .ToList();
        }

        return null;
    }

    // OI-74 (2026-12-12): gilAt is the time of the gil reading the trade claimed, and null when it booked its total with no
    // change seen (NoGilSeen), so login reconciliation and the accounting check place it beside the reading that saw its gil.
    private LedgerEntry Build(PendingTrade trade, DateTimeOffset now, long gilDelta, LedgerNote outcome, bool exact, DateTimeOffset? gilAt)
    {
        var cause = trade.Cause;
        var kind = ShopKind(cause.Row.Cause)!.Value;
        var mannequin = cause.Row.Cause == GilCause.MannequinPurchase;

        var notes = new List<LedgerNote> { LedgerNote.FromGameMessage };
        if (!cause.Row.Verified)
        {
            notes.Add(LedgerNote.UnverifiedMessage);
        }

        if (cause.Row.Cause == GilCause.VendorBuyBack)
        {
            notes.Add(LedgerNote.BuyBack);
        }

        var quantity = cause.Quantity is > 0 ? cause.Quantity.Value : 0;
        if (!mannequin && quantity == 0)
        {
            notes.Add(LedgerNote.QuantityUnknown);
        }

        long? tax = 0;
        if (mannequin)
        {
            tax = null;
            notes.Add(LedgerNote.TaxUnknown);
        }

        if (!exact)
        {
            notes.Add(outcome);
        }

        // 2026-12-12 (was: Solid for a verified row, NoGilSeen only): a total booked with no gil change seen is a guess that
        // can count gil twice, so it is Inferred and goes on the review list.
        var unseen = !exact && outcome == LedgerNote.NoGilSeen;
        if (unseen)
        {
            notes.Add(LedgerNote.NeedsReview);
        }

        var quality = cause.ItemId is null ? (Quality?)null : cause.IsHq ? Quality.Hq : Quality.Nq;
        return new LedgerEntry(
            _newId(), 1, trade.Character, cause.At, kind,
            cause.ItemId, quality, quantity,
            quantity > 0 ? trade.Total / quantity : null, tax, gilDelta,
            LedgerSource.Auto, cause.Row.Verified && !unseen ? Confidence.Solid : Confidence.Inferred,
            mannequin ? LedgerVenue.Mannequin : LedgerVenue.Vendor, null, null, cause.Row.LogMessageId,
            null, notes, Array.Empty<ItemLine>(), null, Array.Empty<LedgerLink>(), false, now, gilAt);
    }

    private static LedgerKind? ShopKind(GilCause cause) => cause switch
    {
        GilCause.VendorBuy or GilCause.VendorBuyBack or GilCause.MannequinPurchase => LedgerKind.Purchase,
        GilCause.VendorSell or GilCause.Donation => LedgerKind.Sale,
        _ => null,
    };

    private sealed record PendingTrade(CharacterKey Character, MappedGilCause Cause, long Total);

    // What a late search read: this builder's lists, everything outside it, and the settings. Equal stamps, equal answers.
    private readonly record struct SearchStamp(long Own, long Elsewhere, LedgerSettings Settings);

    // One question whose sums are kept: the sign, the time, this builder's lists, the settings.
    private readonly record struct SumsKey(int Sign, DateTimeOffset At, long Version, LedgerSettings Settings);

    // Fresh: handed out by the call still running, so not yet stored and not editable by the user; the store is not asked.
    private sealed class GivenUp
    {
        public GivenUp(LedgerEntry entry, int sign, long amount)
        {
            Entry = entry;
            Sign = sign;
            Amount = amount;
        }

        public LedgerEntry Entry { get; }

        public int Sign { get; }

        public long Amount { get; }

        public bool Fresh { get; set; } = true;
    }
}
