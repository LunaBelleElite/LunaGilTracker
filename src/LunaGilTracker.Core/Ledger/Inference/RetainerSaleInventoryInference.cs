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

    // 2026-12-28: the retainer open now, when its name or id was read; and the ids of message sales and transfers already used to
    // explain a rise (their note says so too, but one the user edited cannot be marked).
    private (string? Name, ulong? Id)? _atHand;
    private readonly HashSet<Guid> _accountedFor = new();

    /// <summary>Creates the inference.</summary>
    /// <param name="newId">Supplies ids: a snapshot key for each new retainer, then one per new entry.</param>
    /// <param name="settings">Supplies the current settings.</param>
    /// <param name="tracker">Pairs retainer gil changes with player gil changes, so transfers are not proceeds.</param>
    public RetainerSaleInventoryInference(Func<Guid> newId, Func<LedgerSettings> settings, GilDeltaTracker tracker)
    {
        _newId = newId;
        _settings = settings;
        _tracker = tracker;
        _tracker.RetainerAtHand = () => _atHand is { } at ? StampFor(at.Name, at.Id) : null;
    }

    /// <summary>The stored retainer snapshots.</summary>
    public IReadOnlyList<RetainerSnapshot> Snapshots => _snapshots.ToList();

    /// <summary>Replaces the stored snapshots (loaded from disk).</summary>
    /// <param name="snapshots">The snapshots to hold.</param>
    public void Load(IReadOnlyList<RetainerSnapshot> snapshots)
    {
        _snapshots.Clear();
        _snapshots.AddRange(snapshots);
        _atHand = null;
        _accountedFor.Clear();
    }

    /// <summary>
    /// Takes one observation of a summoned retainer. Every change in the retainer's gil within a visit is passed to the
    /// gil tracker, so the player's side of an entrust or withdrawal is claimed as a transfer; increases the player
    /// side did not match are proceeds.
    /// </summary>
    /// <param name="observation">The copied observation.</param>
    public void Observe(RetainerObservation observation)
    {
        // 2026-12-28: set before the moves below are noted, so a transfer they pair with says whose gil it was.
        _atHand = (observation.RetainerName, observation.RetainerId);

        var gap = _settings().RetainerVisitGap;
        if (_open is not null && observation.At - _open.Last.At > gap)
        {
            _closed.Add(_open);
            _open = null;
        }

        // OI-105 (2026-12-12, was: the identity compared with the previous look only, so a nameless look between two named
        // retainers joined them): the new look is compared with the whole visit's identity.
        var otherIdentity = _open is not null && IsAnotherIdentity(VisitIdentity(_open), observation);
        Visit? closedWithTrail = null;
        if (_open is not null && (otherIdentity || IsAnotherRetainer(_open, observation)))
        {
            if (otherIdentity)
            {
                var trail = _open.Observations.FindLastIndex(o => RetainerIdentity.Has(o.RetainerName, o.RetainerId)) + 1;
                _open.TrailFrom = trail < _open.Observations.Count ? trail : null;
                closedWithTrail = _open.TrailFrom is null ? null : _open;
            }

            _closed.Add(_open);
            _open = null;
        }

        if (_open is null)
        {
            _open = new Visit { Proceeds = _hintPending };
            _hintPending = false;
            if (closedWithTrail is not null)
            {
                closedWithTrail.Successor = _open;
            }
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

    private RetainerStamp? StampFor(string? name, ulong? id) => !RetainerIdentity.Has(name, id)
        ? null
        : new RetainerStamp(
            string.IsNullOrWhiteSpace(name) ? null : name.Trim(), id is > 0 ? id : null,
            _snapshots.FirstOrDefault(s => RetainerIdentity.Same(s.RetainerName, s.RetainerId, name, id))?.LastSeen);

    private static bool IsNameless(RetainerSnapshot s) => !RetainerIdentity.Has(s.RetainerName, s.RetainerId);

    // What the visit's moves did to the retainer's gil, counting only those already booked against the player's gil.
    private static long PairedMoves(Visit visit) =>
        visit.Moves.Where(m => m.Paired).Aggregate(0L, (sum, m) => Views.Saturating.Add(sum, m.Delta));

    // 2026-12-12 (user approved): a dropped visit stores nothing, but its paired moves are already Transfer entries, so the
    // record it would have matched takes those moves, or the next visit books the same gil again. Only the gil changes: no
    // listings, last-seen time or sale. A result below zero means the record is not that retainer, so it is left alone. An
    // older copy that was hidden only by holding the same gil takes the new gil too, so it stays hidden.
    // OI-148 (2026-12-12, was: only the gil changed, so the retainer figure stayed good only up to the record's last look and
    // a transfer just after the move was counted twice in the graph): each record moved remembers when (the visit's closing
    // look) in GilAsOf; its last-seen time still does not change.
    private void MoveGil(RetainerSnapshot record, long moved, DateTimeOffset at)
    {
        if (moved == 0 || record.Gil is not { } held || Views.Saturating.Add(held, moved) is not (>= 0 and var after))
        {
            return;
        }

        var hidden = _snapshots
            .Where(s => !ReferenceEquals(s, record) && s.Gil == held && RetainerGilView.IsRepeat(s, _snapshots))
            .OrderByDescending(s => s.LastSeen)
            .ToList();
        _snapshots[_snapshots.IndexOf(record)] = record with { Gil = after, GilAsOf = at };
        foreach (var copy in hidden.Where(s => !RetainerGilView.IsRepeat(s, _snapshots)))
        {
            _snapshots[_snapshots.IndexOf(copy)] = copy with { Gil = after, GilAsOf = at };
        }
    }

    // A visit and a look that both carry an identity and name different retainers are never one visit. A rename keeps the
    // id, so it does not split. When only the names can be compared, a differing name splits.
    private static bool IsAnotherIdentity((string? Name, ulong? Id) visit, RetainerObservation next) =>
        RetainerIdentity.Has(visit.Name, visit.Id)
        && RetainerIdentity.Has(next.RetainerName, next.RetainerId)
        && !RetainerIdentity.Same(visit.Name, visit.Id, next.RetainerName, next.RetainerId);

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
        if (closeOpenVisit)
        {
            _atHand = null; // the retainer was left
        }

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
    // part. A position with an identified look before it is never cut.
    // OI-105 (2026-12-12, was: a visit with any identity was never cut, and a visit ended by another identity kept its
    // trailing nameless looks): those trailing looks could be either retainer, so they are dropped, with their moves,
    // unless a paired move reaches them.
    private void ProcessVisit(
        Visit visit, CharacterKey character, DateTimeOffset now, LedgerSettings settings,
        Dictionary<Guid, LedgerEntry> working, List<LedgerEntry> output, List<RetainerRiseReport> reports, List<RetainerPartReport> parts,
        List<RetainerSaleRefusal> refusals,
        ref int skipped, ref int unsure)
    {
        // Review (2026-12-13, was: the visit the other identity opened always inferred, measured from that retainer's stored
        // gil, so an entrust inside or just after the dropped trail became an Adjustment beside its Transfer): when this
        // visit follows a dropped trail that held a move, or whose last read gil is not this visit's first read gil, it
        // only refreshes.
        var (afterTrail, trailMoved, trailGil) = (visit.AfterDroppedTrail, visit.TrailMoved, visit.TrailGil);
        var markClosingUnsure = false;
        if (visit.TrailFrom is { } trail && !visit.Moves.Any(m => m.Paired && m.FromLook < trail && m.ToLook >= trail))
        {
            var dropped = visit.Moves.Where(m => m.ToLook >= trail).ToList();
            if (visit.Successor is { } next)
            {
                next.AfterDroppedTrail = true;
                next.TrailMoved = dropped.Count > 0;
                next.TrailGil = visit.Observations.Skip(trail).LastOrDefault(o => o.Gil is not null)?.Gil;
            }

            // A paired move in the trail is already a Transfer, and which retainer it belonged to cannot be told, so this
            // visit's own record is marked unsure too.
            markClosingUnsure = dropped.Any(m => m.Paired);
            var identifiedLooks = new Visit { Proceeds = visit.Proceeds };
            identifiedLooks.Observations.AddRange(visit.Observations.Take(trail));
            identifiedLooks.Moves.AddRange(visit.Moves.Where(m => m.ToLook < trail));
            identifiedLooks.Cuts.AddRange(visit.Cuts.Where(c => c < trail));
            visit = identifiedLooks;
        }

        var trailRefreshOnly = afterTrail
            && (trailMoved
                || (trailGil is { } lastTrailGil && visit.Observations.FirstOrDefault(o => o.Gil is not null)?.Gil is { } firstGil
                    && firstGil != lastTrailGil));
        var cuts = visit.Cuts
            .Where(c => !visit.Observations.Take(c).Any(o => RetainerIdentity.Has(o.RetainerName, o.RetainerId))
                && !visit.Moves.Any(m => m.Paired && m.FromLook < c && c <= m.ToLook))
            .ToList();
        if (cuts.Count == 0)
        {
            var before = refusals.Count;
            ProcessPart(visit, trailRefreshOnly, character, now, settings, working, output, reports, refusals, ref skipped, ref unsure, out var wholeKey, out var whole, out var wholeGil);
            parts.Add(new RetainerPartReport(visit.Observations.Count, whole, _snapshots.Count, refusals.Count - before, wholeGil.Before, wholeGil.After));
            if (markClosingUnsure)
            {
                MarkUnsure(wholeKey);
            }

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
            var refreshOnly = i > 0 || trailRefreshOnly;
            if (i > 0)
            {
                unsure++;
            }

            var refusedBefore = refusals.Count;
            ProcessPart(part, refreshOnly, character, now, settings, working, output, reports, refusals, ref skipped, ref unsure, out var key, out var partOutcome, out var partGil);
            parts.Add(new RetainerPartReport(
                part.Observations.Count, partOutcome, _snapshots.Count, refusals.Count - refusedBefore, partGil.Before, partGil.After));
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

        if (markClosingUnsure)
        {
            MarkUnsure(lastKey);
        }
    }

    private void MarkUnsure(Guid? key)
    {
        var index = key is { } k ? _snapshots.FindIndex(s => s.RetainerKey == k) : -1;
        if (index >= 0)
        {
            _snapshots[index] = _snapshots[index] with { Unsure = true };
        }
    }

    // One visit, or one part of a cut visit. Refresh-only stores or replaces the snapshot and infers nothing; so does a match
    // on a snapshot marked unsure (the replacement clears the mark). The key of the snapshot written is passed out.
    private void ProcessPart(
        Visit visit, bool refreshOnly, CharacterKey character, DateTimeOffset now, LedgerSettings settings,
        Dictionary<Guid, LedgerEntry> working, List<LedgerEntry> output, List<RetainerRiseReport> reports, List<RetainerSaleRefusal> refusals,
        ref int skipped, ref int unsure, out Guid? written, out RetainerVisitOutcome outcome, out (long? Before, long? After) gil)
    {
        written = null;
        gil = default; // nothing stored (a dropped look) reports unknown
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
            IReadOnlyList<RetainerSnapshot> emptiedTie = Array.Empty<RetainerSnapshot>();
            previous = byListings ?? (open.Listings.Count == 0
                ? FindEmptiedRetainer(open, visit.Observations.FirstOrDefault(o => o.Gil is not null)?.Gil, out emptiedTie)
                : null);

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
                    MoveGil(sameGil.Best!, PairedMoves(visit), close.At);
                    outcome = RetainerVisitOutcome.DroppedSameGilNoOverlap;
                    return;
                }

                inferNothing = true;
            }

            // OI-109 (2026-12-12): the emptied-retainer rule tied with a listing-less nameless record and nothing else chose a
            // record, so which retainer this was cannot be told: store nothing, infer nothing.
            // Review (2026-12-13, was: returned without marking): as with the same-gil tie above, when a move was booked as a
            // transfer each tied record is marked unsure, so whichever it was only refreshes next time.
            if (previous is null && emptiedTie.Count > 0)
            {
                if (PairedMoves(visit) != 0)
                {
                    foreach (var tied in emptiedTie)
                    {
                        _snapshots[_snapshots.IndexOf(tied)] = tied with { Unsure = true };
                    }
                }

                outcome = RetainerVisitOutcome.DroppedTie;
                return;
            }

            // Sweep M3 (2026-12-12, was: matched, sale inferred and the snapshot overwritten): a visit with no identity whose
            // best listing overlap is an identified snapshot cannot prove it is that retainer (the class of mis-match behind
            // the false 30.5M sale). It infers nothing, stores nothing and leaves the identified snapshot as it was.
            // OI-149 (2026-12-12, decision D-3 option a, was: the matched record always took the visit's booked moves): the
            // moves are applied only on exact-gil proof, the record holding the gil of the visit's first readable look. Without
            // it the record is left as it was and, when a move was booked, marked unsure, so its next visit only refreshes and
            // the booked transfer is never counted again as sale gil (a real sale on that visit may then be missed).
            if (previous is not null && RetainerIdentity.Has(previous.RetainerName, previous.RetainerId))
            {
                if (previous.Gil is { } held && visit.Observations.FirstOrDefault(o => o.Gil is not null)?.Gil == held)
                {
                    MoveGil(previous, PairedMoves(visit), close.At);
                }
                else if (PairedMoves(visit) != 0)
                {
                    _snapshots[_snapshots.IndexOf(previous)] = previous with { Unsure = true };
                }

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
            gil = (null, storedGil);
            return;
        }

        outcome = RetainerVisitOutcome.Refreshed;
        gil = (previous.Gil, storedGil);
        var index = _snapshots.IndexOf(previous);
        _snapshots[index] = new RetainerSnapshot(
            previous.RetainerKey, storedGil, close.Listings, close.At,
            identified ? name : previous.RetainerName, identified ? id : previous.RetainerId, Prices: storedPrices,
            InferredGil: identified ? null : previous.InferredGil);
        written = previous.RetainerKey;

        // OI-116 and OI-117 (2026-12-12, decision D-4 option b, was: a nameless record stored for a retainer whose name was
        // not read stayed beside the retainer's named record, and the next named look booked again the sales inferred on it):
        // a named look matched to its own named record folds in the nameless records seen since that record and holding the
        // gil the look's rise is measured from (a zero gil must also share a listing). The gil they booked is taken off the
        // rise, and they are removed.
        var booked = 0L;
        if (!refreshOnly && identified && RetainerIdentity.Has(previous.RetainerName, previous.RetainerId)
            && visit.Observations.FirstOrDefault(o => o.Gil is not null)?.Gil is { } foldGil)
        {
            var orphans = _snapshots
                .Where(s => IsNameless(s) && s.LastSeen > previous.LastSeen && s.Gil == foldGil
                    && (foldGil > 0 || s.Listings.Any(listed.Listings.Contains)))
                .ToList();
            foreach (var orphan in orphans)
            {
                booked = Views.Saturating.Add(booked, orphan.InferredGil ?? 0);
                _snapshots.RemoveAll(s => ReferenceEquals(s, orphan));
            }
        }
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
        // 2026-12-28 (sync): and without what the ledger already holds from another computer that visited this retainer since.
        var firstRead = visit.Observations.FirstOrDefault(o => o.Gil is not null);
        var known = LastKnown(previous);
        var elsewhere = identified && firstRead is { Gil: { } opened } && previous.Gil is { } last
            ? SeenElsewhere(new RetainerGap(known, last, firstRead.At, opened), previous, name, id, visit, settings, working)
            : null;
        long? rise = firstRead?.Gil is { } openGil && previous.Gil is { } previousGil
            ? (elsewhere?.Rise ?? openGil - previousGil) + visit.Moves.Where(m => m.Delta > 0 && !m.Transfer).Sum(m => m.Delta)
            : null;
        if (booked > 0 && rise is { } measured)
        {
            rise = Math.Max(0, measured - booked);
        }

        // With every look empty, the listings count as gone only when the gil rose (and the retainer had listings before).
        var gone = allEmpty && rise is not > 0 ? new List<Gone>() : GoneListings(previous, listed);

        // OI-112 (2026-12-12, decision D-5 option a, was: the relisted look showed nothing gone and the rise was left
        // unexplained): an empty opening look, then the very same listings again, with the gil risen, is a sell-out and an
        // identical relist when every listing the record held is one item and quality. Gone is then judged from the opening
        // look. Several items stay as before, since an empty first look can also be a market list read before it loaded.
        // Review (2026-12-13, was: any rise, so a rise only inside the visit fired it): the rise must lie between the record's
        // gil and the visit's first readable gil, where the sell-out happened.
        if (gone.Count == 0 && rise is > 0 && (elsewhere?.Rise ?? firstRead?.Gil - previous.Gil) > 0 && open.Listings.Count == 0 && !allEmpty && previous.Listings.Count > 0
            && previous.Listings.All(l => l.ItemId == previous.Listings[0].ItemId && l.IsHq == previous.Listings[0].IsHq))
        {
            gone = GoneListings(previous, open);
        }

        if (elsewhere?.Looked == true)
        {
            TakeOffSoldElsewhere(gone, known, open.At, name ?? previous.RetainerName, id ?? previous.RetainerId, working);
        }

        var stamp = identified
            ? new RetainerStamp(
                name ?? previous.RetainerName, id ?? previous.RetainerId, known,
                rise is null || storedGil is not { } closingGil
                    ? null
                    : new RetainerLooks(Views.Saturating.Add(previous.Gil!.Value, booked), close.At, closingGil))
            : null;

        // A sale heard while another computer's visit covers the time is that visit's gil, not this one's.
        bool SinceLastSeen(DateTimeOffset at) => elsewhere?.Looked != true
            ? at >= previous.LastSeen
            : at > elsewhere.Open[^1].From || elsewhere.Open.Any(gap => gap.Holds(at, settings.TransferWindow, TimeSpan.Zero));

        var originalRise = rise;
        var singleGone = gone.Count == 1;
        var confirmed = 0L;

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
                    && !e.Notes.Contains(LedgerNote.RetainerGilCounted) && !_accountedFor.Contains(e.Id)
                    && SinceLastSeen(e.At) && e.At <= close.At + settings.RetainerVisitGap)
                .OrderBy(e => e.At).ThenBy(e => e.Id).ToList();
            foreach (var message in candidates)
            {
                var hq = message.Quality == Quality.Hq;
                var match = gone.FirstOrDefault(g =>
                    g.ItemId == message.ItemId && g.IsHq == hq && (message.Quantity <= 0 || message.Quantity == g.Quantity));
                // OI-224 (2026-12-28, was: the quantity gone only, so the sale was booked again): a listing that sold and was put up
                // again smaller, in the same slot, before this visit's listings were read looks partly gone. The message for all it
                // held is its sale when the retainer gained at least that much.
                match ??= message.GilDelta is > 0 and var paid && rise >= paid
                    ? gone.FirstOrDefault(g => g.ItemId == message.ItemId && g.IsHq == hq && message.Quantity == g.Held)
                    : null;
                if (match is not null)
                {
                    gone.Remove(match);
                    if (rise is { } left && message.GilDelta is { } amount)
                    {
                        rise = left - amount;
                    }

                    if (message.GilDelta is > 0 and var confirmedGil)
                    {
                        confirmed = Views.Saturating.Add(confirmed, confirmedGil);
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

                    Revise(message, message with { Quantity = quantity, Notes = notes, Retainer = stamp ?? message.Retainer }, now, working, output, ref skipped);
                }
                else if (message.Venue == LedgerVenue.Retainer && message.At <= open.At && StillThere(previous, listed, message) && !message.Notes.Contains(LedgerNote.InventoryMismatch))
                {
                    Revise(message, message with { Notes = message.Notes.Append(LedgerNote.InventoryMismatch).ToList() }, now, working, output, ref skipped);
                }
            }
        }

        // Review (2026-12-13, was: only an inferred sale was remembered, so a message sale confirmed on a nameless record was
        // booked again by the named look that folded it): the gil of messages confirmed here is remembered on it too.
        if (!identified && confirmed > 0)
        {
            var at = _snapshots.FindIndex(s => s.RetainerKey == previous.RetainerKey);
            _snapshots[at] = _snapshots[at] with { InferredGil = Views.Saturating.Add(_snapshots[at].InferredGil ?? 0, confirmed) };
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
        // OI-225 (2026-12-28, was: the whole rise was booked as the gone listings' sale): a rise that is just what they were listed
        // for once an announced sale nothing has accounted for is taken off holds that sale's gil too.
        if (gross is { } price && stamp is not null && rise is > 0)
        {
            var announced = Unplaced(SinceLastSeen, close.At, settings, working)
                .Where(e => !ListedElsewhere(previous, e)).OrderBy(e => e.At).ThenBy(e => e.Id).ToList();
            foreach (var i in RetainerSalePlausibility.Inside(price, quantityGone, rise.Value, announced.Select(e => e.GilDelta!.Value).ToList()))
            {
                rise -= announced[i].GilDelta!.Value;
                CountIn(announced[i], stamp, now, working, output, ref skipped);
            }

            residual = rise;
        }

        // 2026-12-28 (sync): what is gone since this computer's own look may have sold before the other computer's, which then
        // counted its gil. The listings are only believed when the rise is just what their prices pay out.
        if (elsewhere?.Looked == true && gone.Count > 0 && rise is > 0
            && !(gross is { } asked && RetainerSalePlausibility.FitsAfterTax(asked, quantityGone, rise.Value)))
        {
            gone.Clear();
            gross = null;
        }

        if (gross is { } listedFor && rise is { } received && !RetainerSalePlausibility.Fits(listedFor, quantityGone, received))
        {
            refusals.Add(new RetainerSaleRefusal(previous.RetainerKey, received, listedFor, quantityGone, open.At));
            refused = true;
        }
        else if (gone.Count > 0 && rise is > 0)
        {
            // 2026-12-28 (was: always one sale, a bundle when several items were gone): a rise that is just what the listed
            // prices pay out after market tax is split into one sale per item. The split adds up to the rise.
            output.AddRange(gross is { } listedGross && RetainerSalePlausibility.FitsAfterTax(listedGross, quantityGone, rise.Value)
                ? SalesPerItem(character, gone, previous.Prices!, rise.Value, open.At, now, stamp)
                : new[] { NewSale(character, gone, rise.Value, open.At, now, stamp is null ? null : stamp with { Listed = gross }) });
            residual = 0;
            if (!identified)
            {
                // OI-116: a sale on a record with no identity is remembered on it, for the fold above.
                var at = _snapshots.FindIndex(s => s.RetainerKey == previous.RetainerKey);
                _snapshots[at] = _snapshots[at] with { InferredGil = Views.Saturating.Add(_snapshots[at].InferredGil ?? 0, rise.Value) };
            }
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
            var left = unexplained;
            var asSale = true;
            if (unexplained > 0)
            {
                (left, asSale) = Explain(unexplained, visit, previous, stamp!, elsewhere?.Looked == true ? elsewhere.Open[^1].From : known, SinceLastSeen, close.At, now, settings, working, output, ref skipped);
            }

            if (left != 0)
            {
                // Follow-up 3 (2026-12-12, was: always "Retainer: <name>"): the entry a refusal leaves says why.
                // 2026-12-28 (user ruling, was: an Adjustment either way): gil a known retainer gained that nothing here explains
                // is counted as a sale with no item; a drop stays an untracked change.
                var reason = refused ? RefusedReason : RetainerReason(name ?? previous.RetainerName, id);
                output.Add(left > 0 && asSale
                    ? NewUnseenSale(character, left, reason, open.At, now, stamp)
                    : NewAdjustment(character, left, reason, open.At, now, stamp));
            }
        }
    }

    /// <summary>The reason an entry carries when the retainer's gil rose and the sale was refused by the price check.</summary>
    public const string RefusedReason = "Gil rose at a retainer but did not match the listed prices";

    // 2026-12-28: what the ledger already holds of a rise nothing in the visit explained, so no gil is counted twice. First the
    // whole rise as gil the player handed over (the exact opposite amount left the player's purse since the last look), then the
    // message sales no visit has accounted for, then the rest as gil handed over. Returns what is left, and false when the
    // player's side was found but cannot be rewritten, so the rest is not to be counted as a sale.
    private (long Left, bool AsSale) Explain(
        long rise, Visit visit, RetainerSnapshot previous, RetainerStamp stamp, DateTimeOffset known, Func<DateTimeOffset, bool> sinceLastSeen, DateTimeOffset closed, DateTimeOffset now,
        LedgerSettings settings, Dictionary<Guid, LedgerEntry> working, List<LedgerEntry> output, ref int skipped)
    {
        if (HandedOver(rise, visit, stamp, known, closed, now, settings, working, output, ref skipped) is { } whole)
        {
            return whole ? (0, true) : (rise, false);
        }

        var left = rise;
        var messages = Unplaced(sinceLastSeen, closed, settings, working)
            .OrderByDescending(e => previous.Listings.Any(l => l.ItemId == e.ItemId && l.IsHq == (e.Quality == Quality.Hq)))
            .ThenBy(e => e.At).ThenBy(e => e.Id).ToList();
        foreach (var message in messages.Where(m => m.GilDelta <= left))
        {
            left -= message.GilDelta!.Value;
            CountIn(message, stamp, now, working, output, ref skipped);
        }

        if (left == 0 || left == rise)
        {
            return (left, true);
        }

        return HandedOver(left, visit, stamp, known, closed, now, settings, working, output, ref skipped) switch
        {
            true => (0, true),
            false => (left, false),
            null => (left, true),
        };
    }

    // The announced sales no visit has accounted for yet that may have been paid out at this one.
    private IEnumerable<LedgerEntry> Unplaced(
        Func<DateTimeOffset, bool> sinceLastSeen, DateTimeOffset closed, LedgerSettings settings, Dictionary<Guid, LedgerEntry> working) =>
        working.Values.Where(e => e.Kind == LedgerKind.Sale && !e.Deleted
            && e.Venue is LedgerVenue.Retainer or LedgerVenue.Mannequin
            && e.GilDelta is > 0
            && e.Notes.Contains(LedgerNote.FromGameMessage)
            && !e.Notes.Contains(LedgerNote.InventoryConfirmed) && !e.Notes.Contains(LedgerNote.RetainerGilCounted)
            && !_accountedFor.Contains(e.Id)
            && sinceLastSeen(e.At) && e.At <= closed + settings.RetainerVisitGap);

    // Marks an announced sale as part of this retainer's rise.
    private void CountIn(LedgerEntry message, RetainerStamp stamp, DateTimeOffset now, Dictionary<Guid, LedgerEntry> working, List<LedgerEntry> output, ref int skipped)
    {
        _accountedFor.Add(message.Id);
        Revise(message, message with { Notes = message.Notes.Append(LedgerNote.RetainerGilCounted).ToList(), Retainer = stamp }, now, working, output, ref skipped);
    }

    // Whether another retainer was last seen with the item an announced sale names up for sale.
    private bool ListedElsewhere(RetainerSnapshot here, LedgerEntry announced) => _snapshots.Any(s =>
        s.RetainerKey != here.RetainerKey && s.Listings.Any(l => l.ItemId == announced.ItemId && l.IsHq == (announced.Quality == Quality.Hq)));

    // Finds where exactly this much gil left the player since the retainer's gil was last known: a change the tracker still
    // holds, a transfer known only from its message, or an untracked change (made at login, when the gil had moved on another
    // computer, or at the bell), which becomes the transfer it was. True when found, null when not, and false when the only one
    // is an untracked change the user edited, which stays as it is.
    private bool? HandedOver(
        long amount, Visit visit, RetainerStamp stamp, DateTimeOffset known, DateTimeOffset closed, DateTimeOffset now,
        LedgerSettings settings, Dictionary<Guid, LedgerEntry> working, List<LedgerEntry> output, ref int skipped)
    {
        var until = closed + settings.TransferWindow;
        if (_tracker.TakeEntrusted(amount, known, until, stamp, messageOnly: visit.Proceeds))
        {
            return true;
        }

        var opposite = working.Values
            .Where(e => !e.Deleted && e.GilDelta == -amount && e.At > known && e.At <= until && !_accountedFor.Contains(e.Id))
            .OrderByDescending(e => e.At).ThenBy(e => e.Id).ToList();
        // One the visit's own look already paired is that look's gil, not this one's.
        var transfer = opposite.FirstOrDefault(e => e.Kind == LedgerKind.Transfer && e.LogMessageId is not null
            && (e.Retainer is null || RetainerIdentity.Same(e.Retainer.Name, e.Retainer.Id, stamp.Name, stamp.Id))
            && !visit.Moves.Any(m => m.Paired && m.Delta == amount && (m.At - e.At).Duration() <= settings.TransferWindow));
        if (transfer is not null)
        {
            _accountedFor.Add(transfer.Id);
            if (transfer.Retainer is null)
            {
                Revise(transfer, transfer with { Retainer = stamp }, now, working, output, ref skipped);
            }

            return true;
        }

        var changes = opposite.Where(e => e.Kind == LedgerKind.Adjustment && e.Venue is null && e.Label == GilLabel.UntrackedChange).ToList();
        if (changes.FirstOrDefault(e => e.Source == LedgerSource.Auto) is not { } change)
        {
            return changes.Count > 0 ? false : null;
        }

        Revise(
            change,
            change with
            {
                Kind = LedgerKind.Transfer, Label = null, LabelBasis = null, Reason = "Entrusted to a retainer", Confidence = Confidence.Inferred,
                Notes = change.Notes.Where(n => n is not (LedgerNote.NeedsReview or LedgerNote.ProbableCause)).ToList(), Retainer = stamp,
            },
            now, working, output, ref skipped);
        return true;
    }

    // When this computer last knew the retainer's gil.
    private static DateTimeOffset LastKnown(RetainerSnapshot record) =>
        record.GilAsOf is { } moved && moved > record.LastSeen ? moved : record.LastSeen;

    // 2026-12-28 (sync): what the ledger holds of this retainer from between this computer's last look and this visit, which only
    // another computer can have written: its visits, and the gil it handed over or took out. Null when there is nothing. A move this
    // visit itself saw is not one of them. A visit whose entries were deleted still counts: the gil was dealt with.
    private Elsewhere? SeenElsewhere(
        RetainerGap stretch, RetainerSnapshot previous, string? name, ulong? id, Visit visit, LedgerSettings settings, Dictionary<Guid, LedgerEntry> working)
    {
        var near = settings.TransferWindow;
        var until = visit.Observations[0].At - near;
        var stamped = working.Values
            .Where(e => e.Retainer is { } r && RetainerIdentity.Same(r.Name, r.Id, name ?? previous.RetainerName, id ?? previous.RetainerId)).ToList();
        var coverage = new RetainerCoverage(near);
        var looked = false;
        foreach (var (since, looks) in stamped.Select(e => (e.Retainer!.Since, e.Retainer.Looks)).Distinct())
        {
            if (since is { } start && looks is not null && looks.Seen > stretch.From + near && looks.Seen < until)
            {
                coverage.Add(start, looks);
                looked = true;
            }
        }

        var open = coverage.Open(stretch);
        var handed = stamped.Where(e => e.Kind == LedgerKind.Transfer && !e.Deleted && e.GilDelta is not null && e.Retainer!.Looks is null
            && e.At < until && open.Any(gap => gap.Holds(e.At, near, near)) && !_accountedFor.Contains(e.Id)
            && !visit.Moves.Any(m => m.Paired && m.Delta == -e.GilDelta && (m.At - e.At).Duration() <= near)).ToList();
        if (!looked && handed.Count == 0)
        {
            return null;
        }

        _accountedFor.UnionWith(handed.Select(e => e.Id));
        var rise = Views.Saturating.Sum(open.Select(gap => gap.Change).Concat(handed.Select(e => e.GilDelta!.Value)));
        return new Elsewhere(open, rise, looked);
    }

    // Listings gone since this computer's look whose sale the other computer already booked are not sold again.
    private static void TakeOffSoldElsewhere(
        List<Gone> gone, DateTimeOffset known, DateTimeOffset opened, string? name, ulong? id, Dictionary<Guid, LedgerEntry> working)
    {
        var sold = working.Values
            .Where(e => e.Kind == LedgerKind.Sale && !e.Deleted && e.Retainer is { Looks: { } l } r && l.Seen > known && l.Seen < opened
                && RetainerIdentity.Same(r.Name, r.Id, name, id))
            .OrderBy(e => e.At).ThenBy(e => e.Id)
            .SelectMany(e => e.ItemId is { } item ? new[] { new ItemLine(item, e.Quality ?? Quality.Nq, e.Quantity) } : e.Components);
        foreach (var line in sold)
        {
            var left = line.Quantity;
            foreach (var listing in gone.Where(g => g.ItemId == line.ItemId && g.IsHq == (line.Quality == Quality.Hq)).ToList())
            {
                if (listing.Quantity <= left)
                {
                    left -= listing.Quantity;
                    gone.Remove(listing);
                }
            }
        }
    }

    private static string RetainerReason(string? name, ulong? id) => "Retainer: " + (string.IsNullOrWhiteSpace(name) ? "#" + id : name);

    private LedgerEntry NewAdjustment(CharacterKey character, long gil, string reason, DateTimeOffset at, DateTimeOffset now, RetainerStamp? stamp) =>
        new(
            _newId(), 1, character, at, LedgerKind.Adjustment,
            ItemId: null, Quality: null, Quantity: 0, UnitPrice: null, Tax: null, GilDelta: gil,
            LedgerSource.Auto, Confidence.Inferred, LedgerVenue.Retainer,
            GilLabel.UntrackedChange, LabelBasis: null, LogMessageId: null,
            Reason: reason,
            new[] { LedgerNote.NeedsReview }, Array.Empty<ItemLine>(),
            GroupId: null, Array.Empty<LedgerLink>(), Deleted: false, RecordedAt: now, Retainer: stamp);

    private LedgerEntry NewUnseenSale(CharacterKey character, long gil, string reason, DateTimeOffset at, DateTimeOffset now, RetainerStamp? stamp) =>
        new(
            _newId(), 1, character, at, LedgerKind.Sale,
            ItemId: null, Quality: null, Quantity: 0, UnitPrice: null, Tax: null, GilDelta: gil,
            LedgerSource.Auto, Confidence.Inferred, LedgerVenue.Retainer,
            Label: null, LabelBasis: null, LogMessageId: null, Reason: reason,
            new[] { LedgerNote.UnseenPlay }, Array.Empty<ItemLine>(),
            GroupId: null, Array.Empty<LedgerLink>(), Deleted: false, RecordedAt: now, Retainer: stamp);

    // One sale per item and quality, each with its share of the gil. The unit price is the listed one, before tax, as on a
    // message sale (for one item listed at several prices their average, rounded down); the tax is what its listings asked for
    // beyond its share.
    private List<LedgerEntry> SalesPerItem(
        CharacterKey character, List<Gone> gone, IReadOnlyDictionary<uint, long> prices, long rise, DateTimeOffset at, DateTimeOffset now, RetainerStamp? stamp)
    {
        var items = gone.GroupBy(g => (g.ItemId, g.IsHq))
            .Select(g => (g.Key, Quantity: Views.Saturating.SumInt(g.Select(x => x.Quantity)), Gross: g.Sum(x => prices[x.Slot] * x.Quantity)))
            .ToList();
        var shares = RetainerSalePlausibility.Shares(items.Select(i => i.Gross).ToList(), rise);
        return items.Select((item, i) => new LedgerEntry(
            _newId(), 1, character, at, LedgerKind.Sale,
            item.Key.ItemId, item.Key.IsHq ? Quality.Hq : Quality.Nq, item.Quantity,
            UnitPrice: item.Gross / item.Quantity, Tax: item.Gross - shares[i], GilDelta: shares[i],
            LedgerSource.Auto, Confidence.Inferred, LedgerVenue.Retainer,
            Label: null, LabelBasis: null, LogMessageId: null, Reason: null, Array.Empty<LedgerNote>(), Array.Empty<ItemLine>(),
            GroupId: null, Array.Empty<LedgerLink>(), Deleted: false, RecordedAt: now, Retainer: stamp)).ToList();
    }

    private LedgerEntry NewSale(CharacterKey character, List<Gone> gone, long rise, DateTimeOffset at, DateTimeOffset now, RetainerStamp? stamp)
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
            GroupId: null, Array.Empty<LedgerLink>(), Deleted: false, RecordedAt: now, Retainer: stamp);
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
                gone.Add(new Gone(listing.Slot, listing.ItemId, listing.IsHq, sold, listing.Quantity));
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
    // OI-109 (2026-12-12, was: records with no listings were never counted): a nameless record that already had no listings,
    // taken before this look and holding no more gil than the visit's first readable gil, could be the retainer seen too. When
    // that gil is above the candidate's (so a rise would be booked as the candidate's listings sold), it is a tie: no match,
    // and tie is set so the caller stores nothing. With no rise the match stands, as before.
    // Review (2026-12-13): on a tie, the records it could not tell apart are passed out, so the caller can mark them unsure.
    private RetainerSnapshot? FindEmptiedRetainer(RetainerObservation open, long? readGil, out IReadOnlyList<RetainerSnapshot> tie)
    {
        tie = Array.Empty<RetainerSnapshot>();
        var plausible = _snapshots
            .Where(s => s.Listings.Count > 0 && s.LastSeen <= open.At
                && !RetainerIdentity.Has(s.RetainerName, s.RetainerId)
                && !(s.Gil is { } held && open.Gil is { } shown && shown < held))
            .Take(2).ToList();
        if (plausible.Count != 1)
        {
            return null;
        }

        var candidate = plausible[0];
        if (readGil is { } read && candidate.Gil is { } candidateGil && read > candidateGil)
        {
            var listingless = _snapshots
                .Where(s => s.Listings.Count == 0 && s.LastSeen <= open.At
                    && !RetainerIdentity.Has(s.RetainerName, s.RetainerId)
                    && !(s.Gil is { } held && held > read))
                .ToList();
            if (listingless.Count > 0)
            {
                tie = listingless.Prepend(candidate).ToList();
                return null;
            }
        }

        return candidate;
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

    // What is left for a visit to account for once another computer's bookings are taken off: the stretches of time nothing covers
    // yet, what the gil rose in them beyond the transfers known there, and whether that computer looked at the retainer at all.
    private sealed record Elsewhere(IReadOnlyList<RetainerGap> Open, long Rise, bool Looked);

    // Held is how many the listing held when it was last seen; Quantity how many of them are gone.
    private sealed record Gone(uint Slot, uint ItemId, bool IsHq, int Quantity, int Held);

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

        // OI-105: where the nameless looks after the last identified one begin, when another identity closed the visit.
        public int? TrailFrom { get; set; }

        // The visit the other identity opened when it closed this one with a trail (see TrailFrom).
        public Visit? Successor { get; set; }

        // Set on a successor when its predecessor's trail was dropped: whether the trail held a move, and its last read gil.
        public bool AfterDroppedTrail { get; set; }

        public bool TrailMoved { get; set; }

        public long? TrailGil { get; set; }

        public RetainerObservation Last => Observations[^1];
    }
}
