using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Retainers;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ledger.Inference;

/// <summary>A retainer gil rise that no message and no sale explained.</summary>
/// <param name="RetainerKey">The matched retainer snapshot's key.</param>
/// <param name="Rise">The unexplained rise in gil.</param>
/// <param name="At">When the visit opened.</param>
/// <param name="ProceedsHinted">True when message 4578 had marked the visit's rise as proceeds.</param>
public sealed record RetainerRiseReport(Guid RetainerKey, long Rise, DateTimeOffset At, bool ProceedsHinted);

/// <summary>What closing retainer visits produced.</summary>
/// <param name="Entries">New entries and new revisions of existing entries, in the order produced.</param>
/// <param name="SnapshotsChanged">True when the stored snapshots changed and should be saved.</param>
/// <param name="UnexplainedRises">Gil rises that no message or sale explained (for the debug log).</param>
/// <param name="SkippedUserEdited">Matches whose revision was skipped because the user had edited the entry.</param>
/// <param name="UnsureParts">Visit parts whose gil and listings were stored but from which nothing was inferred, because
/// they could not be tied to one retainer (a later part of a cut visit, or a match on a snapshot marked unsure).</param>
/// <param name="Parts">One report per processed visit part (a cut visit has several), oldest first; for the diagnostic log
/// only. Null when a caller built the result without them.</param>
/// <param name="Refused">Inferred sales that were not recorded because the gil did not fit the gone listings' stored prices (fix
/// stack 2b, 2026-12-12), oldest first; for the debug log. Null when a caller built the result without them.</param>
public sealed record RetainerVisitResult(
    IReadOnlyList<LedgerEntry> Entries,
    bool SnapshotsChanged,
    IReadOnlyList<RetainerRiseReport> UnexplainedRises,
    int SkippedUserEdited,
    int UnsureParts = 0,
    IReadOnlyList<RetainerPartReport>? Parts = null,
    IReadOnlyList<RetainerSaleRefusal>? Refused = null);

/// <summary>
/// The second retainer-sale signal (design L7). Groups retainer observations into visits, matches each visit to the
/// snapshot of the retainer it was last seen as, and compares listings and retainer gil. A sale is inferred only when
/// two signals agree: a listing is gone and the retainer's gil rose by an amount no player transfer explains. Sales
/// already recorded from a game message are matched first, so one sale never becomes two entries. A visit with no
/// matching earlier snapshot only stores a baseline. Time is passed in, never read. Not thread-safe.
/// </summary>
public sealed class RetainerSaleInventoryInference
{
    private readonly Func<Guid> _newId;
    private readonly Func<LedgerSettings> _settings;
    private readonly GilDeltaTracker _tracker;
    private readonly List<RetainerSnapshot> _snapshots = new();
    private readonly List<Visit> _closed = new();
    private Visit? _open;
    private bool _hintPending;

    /// <summary>Creates the inference.</summary>
    /// <param name="newId">Supplies ids: a snapshot key for each new retainer, then one per new entry.</param>
    /// <param name="settings">Supplies the current settings.</param>
    /// <param name="tracker">Pairs retainer gil changes with player gil changes, so transfers are not proceeds.</param>
    public RetainerSaleInventoryInference(Func<Guid> newId, Func<LedgerSettings> settings, GilDeltaTracker tracker)
    {
        _newId = newId;
        _settings = settings;
        _tracker = tracker;
    }

    /// <summary>The stored retainer snapshots.</summary>
    public IReadOnlyList<RetainerSnapshot> Snapshots => _snapshots.ToList();

    /// <summary>Replaces the stored snapshots (loaded from disk).</summary>
    /// <param name="snapshots">The snapshots to hold.</param>
    public void Load(IReadOnlyList<RetainerSnapshot> snapshots)
    {
        _snapshots.Clear();
        _snapshots.AddRange(snapshots);
    }

    /// <summary>
    /// Takes one observation of a summoned retainer. Every change in the retainer's gil within a visit is passed to the
    /// gil tracker, so the player's side of an entrust or withdrawal is claimed as a transfer; increases the player
    /// side did not match are proceeds.
    /// </summary>
    /// <param name="observation">The copied observation.</param>
    public void Observe(RetainerObservation observation)
    {
        var gap = _settings().RetainerVisitGap;
        if (_open is not null && observation.At - _open.Last.At > gap)
        {
            _closed.Add(_open);
            _open = null;
        }

        if (_open is not null && (IsAnotherIdentity(_open.Last, observation) || IsAnotherRetainer(_open, observation)))
        {
            _closed.Add(_open);
            _open = null;
        }

        if (_open is null)
        {
            _open = new Visit { Proceeds = _hintPending };
            _hintPending = false;
        }

        var visit = _open;
        // Sweep2 (2026-12-12, was: the immediately previous look only): a move is measured from the most recent earlier look
        // whose gil could be read, so a look with unreadable gil in between does not hide it. Every move still comes after
        // the first readable look, which the rise is measured from, so no change is counted twice.
        var fromLook = visit.Observations.FindLastIndex(o => o.Gil is not null);
        var previous = fromLook >= 0 ? visit.Observations[fromLook] : null;
        var toLook = visit.Observations.Count;
        // OI-103 (2026-12-12): where the looks cannot tell one retainer from two, the position is recorded; the visit is cut
        // there when it is processed, unless a move across it was paired with the player's gil (then it is one retainer).
        if (toLook > 0 && IsUnsureCut(visit, observation))
        {
            visit.Cuts.Add(toLook);
        }

        visit.Observations.Add(observation);
        if (previous?.Gil is { } before && observation.Gil is { } after && after != before)
        {
            var delta = after - before;
            // Sweep M1 (2026-12-12, was: a rise in a proceeds visit was never offered): such a rise is offered only against
            // player changes an entrust message claimed, never against an ordinary unclaimed change, so an entrust inside a
            // proceeds visit is not counted as sale gil.
            var transfersOnly = delta > 0 && visit.Proceeds;
            // A move across a recorded cut is still offered: its pairing is the one piece of evidence that it is one retainer.
            var move = new GilMove(delta, observation.At, transfersOnly, fromLook, toLook);
            visit.Moves.Add(move);
            move.Paired = _tracker.NoteRetainerGilChange(delta, observation.At, transfersOnly);
            move.Transfer = move.Paired && delta > 0;
        }
    }

    private static bool IsNameless(RetainerSnapshot s) => !RetainerIdentity.Has(s.RetainerName, s.RetainerId);

    // What the visit's moves did to the retainer's gil, counting only those already booked against the player's gil.
    private static long PairedMoves(Visit visit) =>
        visit.Moves.Where(m => m.Paired).Aggregate(0L, (sum, m) => Views.Saturating.Add(sum, m.Delta));

    // 2026-12-12 (user approved): a dropped visit stores nothing, but its paired moves are already Transfer entries, so the
    // record it would have matched takes those moves, or the next visit books the same gil again. Only the gil changes: no
    // listings, last-seen time or sale. A result below zero means the record is not that retainer, so it is left alone. An
    // older copy that was hidden only by holding the same gil takes the new gil too, so it stays hidden.
    private void MoveGil(RetainerSnapshot record, long moved)
    {
        if (moved == 0 || record.Gil is not { } held || Views.Saturating.Add(held, moved) is not (>= 0 and var after))
        {
            return;
        }

        var hidden = _snapshots
            .Where(s => !ReferenceEquals(s, record) && s.Gil == held && RetainerGilView.IsRepeat(s, _snapshots))
            .OrderByDescending(s => s.LastSeen)
            .ToList();
        _snapshots[_snapshots.IndexOf(record)] = record with { Gil = after };
        foreach (var copy in hidden.Where(s => !RetainerGilView.IsRepeat(s, _snapshots)))
        {
            _snapshots[_snapshots.IndexOf(copy)] = copy with { Gil = after };
        }
    }

    // Two looks that both carry an identity and name different retainers are never one visit. A rename keeps the id, so it
    // does not split. When only the names can be compared, a differing name splits.
    private static bool IsAnotherIdentity(RetainerObservation previous, RetainerObservation next) =>
        RetainerIdentity.Has(previous.RetainerName, previous.RetainerId)
        && RetainerIdentity.Has(next.RetainerName, next.RetainerId)
        && !RetainerIdentity.Same(previous.RetainerName, previous.RetainerId, next.RetainerName, next.RetainerId);

    // Looks without a retainer identity (the reader was unavailable) cannot be told apart by name, so a second retainer summoned inside the visit gap would otherwise join the
    // first one's visit. It is told apart by what a single retainer cannot do between two looks: replace every listing it
    // had AND change its own gil at once (its gil moves in a visit only by an entrust or a withdrawal, which leaves its
    // listings alone). Unknown gil or an unchanged gil never splits, and neither does an empty listing set.
    // OI-80 (2026-12-12, was: both tests against the immediately previous look only, so a look with unreadable gil in
    // between never split): the gil is compared with the last look whose gil was read, the same look the move maths uses.
    // The listings must share nothing with that look AND with the immediately previous one, so a relist seen on the
    // unreadable look (one retainer) does not split. With no unreadable look in between both are the same look.
    private static bool IsAnotherRetainer(Visit visit, RetainerObservation next)
    {
        var readable = visit.Observations.LastOrDefault(o => o.Gil is not null);
        var last = visit.Last;
        return readable?.Gil is { } before && next.Gil is { } after && before != after
            && readable.Listings.Count > 0 && last.Listings.Count > 0 && next.Listings.Count > 0
            && NoneKept(readable, next) && NoneKept(last, next);
    }

    // OI-103 (2026-12-12): two consecutive nameless looks that both have listings, share none, and where the gil is not known
    // to be unchanged (the existing split did not fire, because a gil was unreadable). One retainer that relisted everything
    // and had gil entrusted, and a second retainer summoned inside the gap, give exactly these looks. Known equal gil stays
    // one retainer, and an empty listing set never cuts.
    private static bool IsUnsureCut(Visit visit, RetainerObservation next)
    {
        var last = visit.Last;
        if (RetainerIdentity.Has(last.RetainerName, last.RetainerId) || RetainerIdentity.Has(next.RetainerName, next.RetainerId))
        {
            return false;
        }

        if (last.Listings.Count == 0 || next.Listings.Count == 0 || !NoneKept(last, next))
        {
            return false;
        }

        var readable = visit.Observations.LastOrDefault(o => o.Gil is not null);
        return !(next.Gil is { } after && readable?.Gil is { } before && after == before);
    }

    // True when not one listing of the earlier look (same slot, item and quality) is still in the later one.
    private static bool NoneKept(RetainerObservation earlier, RetainerObservation later) =>
        !earlier.Listings.Any(p => later.Listings.Any(n => n.Slot == p.Slot && n.ItemId == p.ItemId && n.IsHq == p.IsHq));

    /// <summary>
    /// Notes message 4578 (market gil entrusted to the retainer): the open visit, or the next one, has its gil rises
    /// treated as proceeds, unless an entrust message claimed the player's matching change (then the rise is a transfer).
    /// An ordinary unclaimed player change of the same size never makes such a rise a transfer.
    /// </summary>
    /// <param name="at">When the message arrived.</param>
    public void NoteSalesEntrusted(DateTimeOffset at)
    {
        if (_open is not null && at - _open.Last.At <= _settings().RetainerVisitGap)
        {
            _open.Proceeds = true;
        }
        else
        {
            _hintPending = true;
        }
    }

    /// <summary>
    /// True when <see cref="Resolve"/> at <paramref name="now"/> would process at least one visit, so a caller can skip
    /// reading the character's entries (which only visits use) on every other call.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <param name="closeOpenVisit">True when the open visit is to be closed now (logout).</param>
    /// <returns>True when a visit is due.</returns>
    public bool HasDueVisit(DateTimeOffset now, bool closeOpenVisit = false) =>
        _closed.Count > 0 || (_open is not null && (closeOpenVisit || now - _open.Last.At > _settings().RetainerVisitGap));

    /// <summary>
    /// Processes every visit that has closed (a gap of more than <see cref="LedgerSettings.RetainerVisitGap"/> with no
    /// observation), oldest first, and prunes old snapshots that carry no name or id. The keep limit is judged at each visit's own opening look, so
    /// a visit resolved after the limit still matches a snapshot that was inside it when the retainer was looked at.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <param name="character">Whose ledger the entries belong to.</param>
    /// <param name="currentEntries">The character's entries at their latest revision, to dedupe message sales against.</param>
    /// <param name="closeOpenVisit">True to close the open visit now (logout).</param>
    /// <returns>The entries and revisions to write, and what to report.</returns>
    public RetainerVisitResult Resolve(
        DateTimeOffset now, CharacterKey character, IReadOnlyList<LedgerEntry> currentEntries, bool closeOpenVisit = false)
    {
        var settings = _settings();
        PollTransfers();

        var due = new List<Visit>(_closed);
        _closed.Clear();
        if (_open is not null && (closeOpenVisit || now - _open.Last.At > settings.RetainerVisitGap))
        {
            due.Add(_open);
            _open = null;
        }

        // 2026-12-12 (user ruling, was: any snapshot past the limit): only a record with no name and no id is ever pruned, so a
        // known retainer's gil never leaves the total unseen.
        // OI-65 (2026-12-12, was: every snapshot pruned against `now` before any visit was processed, so a visit whose look was
        // inside the keep limit but resolved a moment after it lost its snapshot and read as a first look): before each
        // visit, a snapshot is dropped only when it is past the limit both now and at that visit's opening look. Snapshots
        // no visit stored or updated in this call are then pruned against `now` as before; one written here is not.
        var keep = TimeSpan.FromDays(settings.RetainerSnapshotKeepDays);
        var untouched = new HashSet<RetainerSnapshot>(_snapshots, ReferenceEqualityComparer.Instance);
        var changed = false;

        var working = new Dictionary<Guid, LedgerEntry>();
        foreach (var entry in currentEntries)
        {
            if (!working.TryGetValue(entry.Id, out var seen) || LedgerRevisions.Supersedes(entry, seen))
            {
                working[entry.Id] = entry;
            }
        }

        var output = new List<LedgerEntry>();
        var reports = new List<RetainerRiseReport>();
        var skipped = 0;
        var unsure = 0;
        var parts = new List<RetainerPartReport>();
        var refusals = new List<RetainerSaleRefusal>();
        foreach (var visit in due)
        {
            var lookAt = visit.Observations[0].At;
            _snapshots.RemoveAll(s => IsNameless(s) && now - s.LastSeen > keep && lookAt - s.LastSeen > keep);
            ProcessVisit(visit, character, now, settings, working, output, reports, parts, refusals, ref skipped, ref unsure);
            changed = true;
        }

        if (_snapshots.RemoveAll(s => IsNameless(s) && untouched.Contains(s) && now - s.LastSeen > keep) > 0)
        {
            changed = true;
        }

        return new RetainerVisitResult(output, changed, reports, skipped, unsure, parts, refusals);
    }

    // A retainer change can be paired with a player change after it was noted, but the tracker forgets it soon, so
    // every resolve asks again and the answer sticks.
    private void PollTransfers()
    {
        foreach (var visit in _closed.Concat(_open is null ? Array.Empty<Visit>() : new[] { _open }))
        {
            foreach (var move in visit.Moves)
            {
                // A rise noted as an ordinary change before the visit was marked as proceeds keeps today's rule (never a
                // transfer once marked); a rise noted transfers-only can only have paired with a message-claimed change.
                var offered = move.Delta < 0 || !visit.Proceeds || move.TransfersOnly;
                if (!move.Transfer && move.Delta > 0 && offered && _tracker.WasRetainerChangeTransfer(move.Delta, move.At))
                {
                    move.Transfer = true;
                }

                // A drop (a withdrawal) is offered even in a proceeds visit; it pairs with the player's rise or stays unexplained.
                if (!move.Paired && offered && _tracker.WasRetainerChangeTransfer(move.Delta, move.At))
                {
                    move.Paired = true;
                }
            }
        }
    }

    // OI-103 (2026-12-12, was: a nameless visit was always processed whole, so a second retainer whose first look had
    // unreadable gil joined the first one's visit, the difference between the two retainers' gil was counted as sale gil or
    // an unexplained rise, and one snapshot was overwritten with the other retainer's listings): the visit is cut at each
    // recorded position that no paired move crosses. Each part is stored on its own; only the first part may infer, every
    // later part only refreshes or stores, and every part but the last is marked unsure. A move across a cut belongs to no
    // part. A visit with an identity is never cut.
    private void ProcessVisit(
        Visit visit, CharacterKey character, DateTimeOffset now, LedgerSettings settings,
        Dictionary<Guid, LedgerEntry> working, List<LedgerEntry> output, List<RetainerRiseReport> reports, List<RetainerPartReport> parts,
        List<RetainerSaleRefusal> refusals,
        ref int skipped, ref int unsure)
    {
        var (name, id) = VisitIdentity(visit);
        var cuts = RetainerIdentity.Has(name, id)
            ? new List<int>()
            : visit.Cuts.Where(c => !visit.Moves.Any(m => m.Paired && m.FromLook < c && c <= m.ToLook)).ToList();
        if (cuts.Count == 0)
        {
            var before = refusals.Count;
            ProcessPart(visit, false, character, now, settings, working, output, reports, refusals, ref skipped, ref unsure, out _, out var whole);
            parts.Add(new RetainerPartReport(visit.Observations.Count, whole, _snapshots.Count, refusals.Count - before));
            return;
        }

        var bounds = new List<int> { 0 };
        bounds.AddRange(cuts);
        bounds.Add(visit.Observations.Count);
        var written = new List<Guid?>();
        for (var i = 0; i + 1 < bounds.Count; i++)
        {
            int start = bounds[i], end = bounds[i + 1];
            var part = new Visit { Proceeds = visit.Proceeds };
            part.Observations.AddRange(visit.Observations.Skip(start).Take(end - start));
            part.Moves.AddRange(visit.Moves.Where(m => m.FromLook >= start && m.ToLook < end));
            var refreshOnly = i > 0;
            if (refreshOnly)
            {
                unsure++;
            }

            var refusedBefore = refusals.Count;
            ProcessPart(part, refreshOnly, character, now, settings, working, output, reports, refusals, ref skipped, ref unsure, out var key, out var partOutcome);
            parts.Add(new RetainerPartReport(part.Observations.Count, partOutcome, _snapshots.Count, refusals.Count - refusedBefore));
            written.Add(key);
        }

        var lastKey = written[^1];
        foreach (var key in written.Take(written.Count - 1))
        {
            var index = key is { } k ? _snapshots.FindIndex(s => s.RetainerKey == k) : -1;
            if (index >= 0 && key != lastKey)
            {
                _snapshots[index] = _snapshots[index] with { Unsure = true };
            }
        }
    }

    // One visit, or one part of a cut visit. Refresh-only stores or replaces the snapshot and infers nothing; so does a match
    // on a snapshot marked unsure (the replacement clears the mark). The key of the snapshot written is passed out.
    private void ProcessPart(
        Visit visit, bool refreshOnly, CharacterKey character, DateTimeOffset now, LedgerSettings settings,
        Dictionary<Guid, LedgerEntry> working, List<LedgerEntry> output, List<RetainerRiseReport> reports, List<RetainerSaleRefusal> refusals,
        ref int skipped, ref int unsure, out Guid? written, out RetainerVisitOutcome outcome)
    {
        written = null;
        var open = visit.Observations[0];
        var close = visit.Observations[^1];

        // B (2026-12-12): the market list can be read before it has loaded, so a first look with no listings proves nothing
        // when a later look of the same visit shows some. Listings are judged from the first look that has any; only when
        // every look is empty is the opening (empty) look used.
        var listed = visit.Observations.FirstOrDefault(o => o.Listings.Count > 0) ?? open;
        var allEmpty = listed.Listings.Count == 0;
        var (name, id) = VisitIdentity(visit);
        var identified = RetainerIdentity.Has(name, id);
        var inferNothing = false;
        RetainerSnapshot? previous;
        if (identified)
        {
            // Matched by who the retainer is. No snapshot of this retainer means a first look: store it, infer nothing.
            // A snapshot stored before identities were read may be adopted, but only on proof of shared listings.
            previous = _snapshots.FirstOrDefault(s => RetainerIdentity.Same(s.RetainerName, s.RetainerId, name, id))
                ?? (allEmpty ? null : FindMatch(listed.Listings, legacyOnly: true));
        }
        else
        {
            // A first look that really was empty (every listing sold) followed by fresh listings shares nothing with the
            // old snapshot, so the emptied-retainer rule still applies to it.
            var byListings = allEmpty ? null : FindMatch(listed.Listings, legacyOnly: false);
            previous = byListings ?? (open.Listings.Count == 0 ? FindEmptiedRetainer(open) : null);

            // Field defect (2026-12-12, was: a tie or no shared listing stored a new record, and a listing overlap with
            // another retainer's record booked the gil difference between the two as a sale): a look whose gil equals a
            // stored record's gil is that record seen again, when it also shares a listing with the look. It replaces a
            // missing match, an emptied-retainer guess, and a listing match holding another gil, and is only refreshed.
            // Review follow-up (2026-12-12, dispatcher rulings): C3, same-gil records tied on shared listings are ambiguous,
            // so the look stores nothing, writes into no record and infers nothing. C2, a same-gil record sharing no listing
            // is never overwritten: a listing match is then kept but infers nothing (known gap C1: a real sale is missed
            // when another record happens to hold the new gil), and with no listing match the look stores nothing.
            var sameGil = FindSameGil(visit, listed.Listings);
            if (sameGil.Count > 0 && previous?.Gil != sameGil.Gil)
            {
                if (sameGil.Count > 1)
                {
                    // Which record it was cannot be told. Each tied one is marked unsure, so whichever it was is only
                    // refreshed next time and the move already booked as a transfer is not booked again.
                    if (PairedMoves(visit) != 0)
                    {
                        foreach (var tied in sameGil.Top)
                        {
                            _snapshots[_snapshots.IndexOf(tied)] = tied with { Unsure = true };
                        }
                    }

                    outcome = RetainerVisitOutcome.DroppedTie;
                    return;
                }

                if (sameGil.Shared > 0)
                {
                    previous = sameGil.Best;
                }
                else if (byListings is null)
                {
                    MoveGil(sameGil.Best!, PairedMoves(visit));
                    outcome = RetainerVisitOutcome.DroppedSameGilNoOverlap;
                    return;
                }

                inferNothing = true;
            }

            // Sweep M3 (2026-12-12, was: matched, sale inferred and the snapshot overwritten): a visit with no identity whose
            // best listing overlap is an identified snapshot cannot prove it is that retainer (the class of mis-match behind
            // the false 30.5M sale). It infers nothing, stores nothing and leaves the identified snapshot as it was.
            if (previous is not null && RetainerIdentity.Has(previous.RetainerName, previous.RetainerId))
            {
                MoveGil(previous, PairedMoves(visit));
                outcome = RetainerVisitOutcome.DroppedNamelessMatchedNamed;
                return;
            }
        }

        // 2026-12-12: an unreadable (null) closing gil must not erase a known one. The stored gil is the last known gil of
        // this visit, else the previous snapshot's; a retainer never read stays null.
        var storedGil = visit.Observations.LastOrDefault(o => o.Gil is not null)?.Gil ?? previous?.Gil;
        var storedPrices = StoredPrices(visit, close.Listings);

        if (previous is null)
        {
            var added = new RetainerSnapshot(_newId(), storedGil, close.Listings, close.At, name, id, Prices: storedPrices);
            _snapshots.Add(added);
            written = added.RetainerKey;
            outcome = RetainerVisitOutcome.New;
            return;
        }

        outcome = RetainerVisitOutcome.Refreshed;
        var index = _snapshots.IndexOf(previous);
        _snapshots[index] = new RetainerSnapshot(
            previous.RetainerKey, storedGil, close.Listings, close.At,
            identified ? name : previous.RetainerName, identified ? id : previous.RetainerId, Prices: storedPrices);
        written = previous.RetainerKey;
        // OI-103 (2026-12-12): a snapshot marked unsure may describe another retainer, so it is only refreshed (user ruling
        // Q1: refresh only), and so is any later part of a cut visit (Q3).
        if (previous.Unsure && !refreshOnly)
        {
            unsure++;
        }

        if (refreshOnly || inferNothing || previous.Unsure || !settings.InferRetainerSalesFromInventory)
        {
            return;
        }

        // Sweep M4 (2026-12-12, was: the first look's gil only): the rise is measured from the first look whose gil could be
        // read, the same way listings come from the first look that has any. Moves only exist between two readable looks,
        // so every one of them comes after that look.
        var firstRead = visit.Observations.FirstOrDefault(o => o.Gil is not null);
        long? rise = firstRead?.Gil is { } openGil && previous.Gil is { } previousGil
            ? openGil - previousGil + visit.Moves.Where(m => m.Delta > 0 && !m.Transfer).Sum(m => m.Delta)
            : null;

        // With every look empty, the listings count as gone only when the gil rose (and the retainer had listings before).
        var gone = allEmpty && rise is not > 0 ? new List<Gone>() : GoneListings(previous, listed);
        var originalRise = rise;
        var singleGone = gone.Count == 1;

        if (settings.DetectRetainerSalesFromMessages)
        {
            // R-2 (2026-12-11, was: e.At <= open.At): a message is stamped when the game logs it, which can be after the
            // visit opened; messages up to the last look plus the visit gap belong to this visit. Mismatch is judged only
            // for messages stamped before the visit opened, since a later sale of a still-listed item proves nothing.
            var candidates = working.Values
                .Where(e => e.Kind == LedgerKind.Sale && !e.Deleted
                    && e.Venue is LedgerVenue.Retainer or LedgerVenue.Mannequin
                    && e.ItemId is not null
                    && e.Notes.Contains(LedgerNote.FromGameMessage)
                    && !e.Notes.Contains(LedgerNote.InventoryConfirmed)
                    && e.At >= previous.LastSeen && e.At <= close.At + settings.RetainerVisitGap)
                .OrderBy(e => e.At).ThenBy(e => e.Id).ToList();
            foreach (var message in candidates)
            {
                var hq = message.Quality == Quality.Hq;
                var match = gone.FirstOrDefault(g =>
                    g.ItemId == message.ItemId && g.IsHq == hq && (message.Quantity <= 0 || message.Quantity == g.Quantity));
                if (match is not null)
                {
                    gone.Remove(match);
                    if (rise is { } left && message.GilDelta is { } amount)
                    {
                        rise = left - amount;
                    }

                    var notes = message.Notes.Append(LedgerNote.InventoryConfirmed).ToList();
                    if (singleGone && originalRise is { } total && message.GilDelta != total)
                    {
                        notes.Add(LedgerNote.GilMismatch);
                    }

                    var quantity = message.Quantity;
                    if (quantity <= 0)
                    {
                        quantity = match.Quantity;
                        notes.Remove(LedgerNote.QuantityUnknown);
                    }

                    Revise(message, message with { Quantity = quantity, Notes = notes }, now, working, output, ref skipped);
                }
                else if (message.Venue == LedgerVenue.Retainer && message.At <= open.At && StillThere(previous, listed, message) && !message.Notes.Contains(LedgerNote.InventoryMismatch))
                {
                    Revise(message, message with { Notes = message.Notes.Append(LedgerNote.InventoryMismatch).ToList() }, now, working, output, ref skipped);
                }
            }
        }

        // What is left of the change once matched messages are taken off; a new inferred sale explains all of it.
        var residual = rise;
        // Fix stack 2b (2026-12-12, was: any positive rise with a listing gone was booked as its sale): when every gone listing
        // has a stored price, the rise must not be far above their gross (ruling 2026-12-12, was: within the gross less 5% tax
        // and the gross; now at most half again the gross, with no lower bound). A rise above that (the gil difference of two retainers whose records were mixed up, the field's 30M and 191M "sales") books no sale and is
        // counted; the record is still refreshed, and on an identified retainer the rise is left to the reconciliation below.
        // A gone listing without a price means no check.
        var gross = gone.Count > 0 && rise is > 0 ? RetainerSalePlausibility.Gross(gone.Select(g => (g.Slot, g.Quantity)), previous.Prices) : null;
        // QA D2 (2026-12-12, was: a checked LINQ Sum, which threw on huge stored quantities even with no rise): saturating.
        var quantityGone = Views.Saturating.SumInt(gone.Select(g => g.Quantity));
        var refused = false;
        if (gross is { } listedFor && rise is { } received && !RetainerSalePlausibility.Fits(listedFor, quantityGone, received))
        {
            refusals.Add(new RetainerSaleRefusal(previous.RetainerKey, received, listedFor, quantityGone, open.At));
            refused = true;
        }
        else if (gone.Count > 0 && rise is > 0)
        {
            output.Add(NewSale(character, gone, rise.Value, open.At, now));
            residual = 0;
        }
        else if (rise is > 0)
        {
            reports.Add(new RetainerRiseReport(previous.RetainerKey, rise.Value, open.At, visit.Proceeds));
        }

        // A (2026-12-12): reconcile only a retainer known by who it is, against its own earlier snapshot, with both gils read.
        // A drop within the visit that no player gil paired (not a withdrawal) is unexplained too.
        if (residual is { } leftover && identified && RetainerIdentity.Has(previous.RetainerName, previous.RetainerId))
        {
            var unexplained = leftover + visit.Moves.Where(m => m.Delta < 0 && !m.Paired).Sum(m => m.Delta);
            if (unexplained != 0)
            {
                // Follow-up 3 (2026-12-12, was: always "Retainer: <name>"): the adjustment a refusal leaves says why.
                output.Add(NewAdjustment(character, unexplained, refused ? RefusedReason : RetainerReason(name ?? previous.RetainerName, id), open.At, now));
            }
        }
    }

    /// <summary>The reason an Adjustment carries when the retainer's gil rose and the sale was refused by the price check.</summary>
    public const string RefusedReason = "Gil rose at a retainer but did not match the listed prices";

    private static string RetainerReason(string? name, ulong? id) => "Retainer: " + (string.IsNullOrWhiteSpace(name) ? "#" + id : name);

    private LedgerEntry NewAdjustment(CharacterKey character, long gil, string reason, DateTimeOffset at, DateTimeOffset now) =>
        new(
            _newId(), 1, character, at, LedgerKind.Adjustment,
            ItemId: null, Quality: null, Quantity: 0, UnitPrice: null, Tax: null, GilDelta: gil,
            LedgerSource.Auto, Confidence.Inferred, LedgerVenue.Retainer,
            GilLabel.UntrackedChange, LabelBasis: null, LogMessageId: null,
            Reason: reason,
            new[] { LedgerNote.NeedsReview }, Array.Empty<ItemLine>(),
            GroupId: null, Array.Empty<LedgerLink>(), Deleted: false, RecordedAt: now);

    private LedgerEntry NewSale(CharacterKey character, List<Gone> gone, long rise, DateTimeOffset at, DateTimeOffset now)
    {
        // Several listings of one item and quality are one sale of the summed quantity, not a "sold together" bundle.
        var first = gone[0];
        var single = gone.All(g => g.ItemId == first.ItemId && g.IsHq == first.IsHq);
        var quantity = Views.Saturating.SumInt(gone.Select(g => g.Quantity));
        return new LedgerEntry(
            _newId(), 1, character, at, LedgerKind.Sale,
            single ? first.ItemId : null,
            single ? first.IsHq ? Quality.Hq : Quality.Nq : null,
            single ? quantity : 0,
            single ? rise / quantity : null,
            Tax: null, GilDelta: rise,
            LedgerSource.Auto, Confidence.Inferred, LedgerVenue.Retainer,
            Label: null, LabelBasis: null, LogMessageId: null, Reason: null,
            single ? Array.Empty<LedgerNote>() : new[] { LedgerNote.SoldTogether },
            single ? Array.Empty<ItemLine>() : gone.Select(g => new ItemLine(g.ItemId, g.IsHq ? Quality.Hq : Quality.Nq, g.Quantity)).ToList(),
            GroupId: null, Array.Empty<LedgerLink>(), Deleted: false, RecordedAt: now);
    }

    // An automatic revision is never applied to an entry whose latest revision is user-made.
    private static void Revise(
        LedgerEntry current, LedgerEntry changed, DateTimeOffset now,
        Dictionary<Guid, LedgerEntry> working, List<LedgerEntry> output, ref int skipped)
    {
        if (current.Source != LedgerSource.Auto)
        {
            skipped++;
            return;
        }

        var revision = changed with { Revision = current.Revision + 1, RecordedAt = now };
        working[revision.Id] = revision;
        output.Add(revision);
    }

    private static bool StillThere(RetainerSnapshot previous, RetainerObservation open, LedgerEntry message)
    {
        var hq = message.Quality == Quality.Hq;
        return previous.Listings.Any(l => l.ItemId == message.ItemId && l.IsHq == hq)
            && open.Listings.Any(l => l.ItemId == message.ItemId && l.IsHq == hq);
    }

    private static List<Gone> GoneListings(RetainerSnapshot previous, RetainerObservation open)
    {
        var gone = new List<Gone>();
        foreach (var listing in previous.Listings.OrderBy(l => l.Slot))
        {
            var now = open.Listings.FirstOrDefault(o => o.Slot == listing.Slot && o.ItemId == listing.ItemId && o.IsHq == listing.IsHq);
            var sold = now is null ? listing.Quantity : listing.Quantity - now.Quantity;
            if (sold > 0)
            {
                gone.Add(new Gone(listing.Slot, listing.ItemId, listing.IsHq, sold));
            }
        }

        return gone;
    }

    // Fix stack 2b (2026-12-12): the unit price to store for each listing the record keeps, taken from the latest look of the
    // visit that read a price for it, walking back from the closing look only while the very same listing (slot, item, quality
    // and quantity) is present in every look: QA D1 (2026-12-12, was: item and quality only, and the walk skipped looks where the
    // slot was empty or held another stack, so a take-down and relist, or a restack, kept the old listing's price). A price is
    // never carried over from the earlier record, since a reprice between visits is unseen. Null when no listing has a price.
    private static IReadOnlyDictionary<uint, long>? StoredPrices(Visit visit, IReadOnlyList<MarketSlot> listings)
    {
        Dictionary<uint, long>? prices = null;
        foreach (var listing in listings)
        {
            for (var i = visit.Observations.Count - 1; i >= 0; i--)
            {
                var look = visit.Observations[i];
                if (!look.Listings.Contains(listing))
                {
                    break;
                }

                if (look.Prices is { } read && read.TryGetValue(listing.Slot, out var price) && price > 0)
                {
                    (prices ??= new Dictionary<uint, long>())[listing.Slot] = price;
                    break;
                }
            }
        }

        return prices;
    }

    // The snapshot sharing the most identical listings, if it shares at least one and the maximum is unique.
    private RetainerSnapshot? FindMatch(IReadOnlyList<MarketSlot> listings, bool legacyOnly)
    {
        RetainerSnapshot? best = null;
        var bestCount = 0;
        var tied = false;
        foreach (var snapshot in _snapshots)
        {
            if (legacyOnly && RetainerIdentity.Has(snapshot.RetainerName, snapshot.RetainerId))
            {
                continue;
            }

            var count = snapshot.Listings.Count(listings.Contains);
            if (count > bestCount)
            {
                best = snapshot;
                bestCount = count;
                tied = false;
            }
            else if (count == bestCount && count > 0)
            {
                tied = true;
            }
        }

        return bestCount > 0 && !tied ? best : null;
    }

    // The stored record holding exactly the gil of the visit's first readable look (the gil a sale would be measured from),
    // sharing the most listings with it. Zero gil is common to many retainers, so a zero-gil record must also share a listing.
    // Count is how many records tie on that most-shared number (more than one is ambiguous; zero means no candidate). An
    // identified record can be returned: the caller then stores nothing (it cannot prove the identity).
    private SameGil FindSameGil(Visit visit, IReadOnlyList<MarketSlot> listings)
    {
        if (visit.Observations.FirstOrDefault(o => o.Gil is not null)?.Gil is not { } gil)
        {
            return new SameGil(Array.Empty<RetainerSnapshot>(), null, 0);
        }

        var candidates = _snapshots
            .Where(s => s.Gil == gil)
            .Select(s => (Snapshot: s, Shared: s.Listings.Count(listings.Contains)))
            .Where(c => gil > 0 || c.Shared > 0)
            .ToList();
        if (candidates.Count == 0)
        {
            return new SameGil(Array.Empty<RetainerSnapshot>(), gil, 0);
        }

        var most = candidates.Max(c => c.Shared);
        var top = candidates.Where(c => c.Shared == most).ToList();
        return new SameGil(top.Select(c => c.Snapshot).ToList(), gil, most);
    }

    private sealed record SameGil(IReadOnlyList<RetainerSnapshot> Top, long? Gil, int Shared)
    {
        public RetainerSnapshot? Best => Top.Count > 0 ? Top[0] : null;

        public int Count => Top.Count;
    }

    // A retainer whose last listing sold shows no listings, so there is nothing to overlap. Every listing a snapshot
    // holds is gone, so the match is the one snapshot that had listings, was taken before this look and did not hold
    // more gil than the retainer shows now. Zero or several such snapshots mean it cannot be told: no match.
    private RetainerSnapshot? FindEmptiedRetainer(RetainerObservation open)
    {
        var plausible = _snapshots
            .Where(s => s.Listings.Count > 0 && s.LastSeen <= open.At
                && !RetainerIdentity.Has(s.RetainerName, s.RetainerId)
                && !(s.Gil is { } held && open.Gil is { } shown && shown < held))
            .Take(2).ToList();
        return plausible.Count == 1 ? plausible[0] : null;
    }

    // The newest name and the newest id the visit's looks carried (a look can lack either).
    private static (string? Name, ulong? Id) VisitIdentity(Visit visit)
    {
        string? name = null;
        ulong? id = null;
        foreach (var o in visit.Observations)
        {
            name = string.IsNullOrWhiteSpace(o.RetainerName) ? name : o.RetainerName.Trim();
            id = o.RetainerId is > 0 ? o.RetainerId : id;
        }

        return (name, id);
    }

    private sealed record Gone(uint Slot, uint ItemId, bool IsHq, int Quantity);

    private sealed class GilMove
    {
        public GilMove(long delta, DateTimeOffset at, bool transfersOnly, int fromLook, int toLook)
        {
            Delta = delta;
            At = at;
            TransfersOnly = transfersOnly;
            FromLook = fromLook;
            ToLook = toLook;
        }

        public long Delta { get; }

        // The indexes, within the visit, of the readable look the move is measured from and of the look that showed it.
        public int FromLook { get; }

        public int ToLook { get; }

        public DateTimeOffset At { get; }

        // True when the move was offered only against message-claimed player changes (a rise in a proceeds visit).
        public bool TransfersOnly { get; }

        public bool Transfer { get; set; }

        // True when the move, of either sign, was paired with a player gil change (an entrust or a withdrawal).
        public bool Paired { get; set; }
    }

    private sealed class Visit
    {
        public List<RetainerObservation> Observations { get; } = new();

        public List<GilMove> Moves { get; } = new();

        // Look indexes where the visit may change retainer (see IsUnsureCut); a cut lies just before that look.
        public List<int> Cuts { get; } = new();

        public bool Proceeds { get; set; }

        public RetainerObservation Last => Observations[^1];
    }
}
