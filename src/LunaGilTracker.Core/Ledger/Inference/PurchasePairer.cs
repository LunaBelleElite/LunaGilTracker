using System.Globalization;
using LunaGilTracker.Core.Ledger.Accounting;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Views;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ledger.Inference;

/// <summary>
/// Pairs market-board purchase requests (which carry the price) with confirmations (which prove the purchase
/// happened but carry none), then cross-checks each purchase against the character's gil change through
/// <see cref="GilDeltaTracker.Claim"/>. Time is always passed in. Not thread-safe: the ledger service calls it
/// from one place, and resolves purchases before it asks the tracker to expire gil changes.
/// </summary>
public sealed class PurchasePairer
{
    private const uint HqOffset = 1_000_000;

    // Late gil: when a drop is given-up purchases plus a remainder, at most this many of the nearest given-up purchases are
    // searched, in sets of at most this many. Internal: the shop trade builder's late settlement uses the same bounds.
    internal const int MaxWithRemainderPool = 8;
    internal const int MaxWithRemainderSet = 4;

    // Late gil guards (2026-12-13, OI-183): a given-up entry can be settled only by a change seen at most this long after it.
    // The field run saw readings move 12 to 28 s after a purchase, and the watcher now also reads the gil once a second, so
    // two minutes is comfortably above any real delay; a same-sized change later than that is something else (a teleport,
    // a repair). Internal: the shop trade builder uses the same limit.
    internal static readonly TimeSpan LateGilLimit = TimeSpan.FromMinutes(2);

    private readonly Func<Guid> _newId;
    private readonly Func<LedgerSettings> _settings;
    private readonly GilDeltaTracker _tracker;
    private readonly Action<string>? _debug;
    private readonly Func<LedgerEntry, bool>? _mayRevise;
    private readonly Func<long, DateTimeOffset, bool>? _namedElsewhere;
    private readonly Func<int, bool>? _givenUpElsewhere;
    private readonly Func<long>? _elsewhereVersion;

    private readonly List<PendingRequest> _requests = new();
    private readonly List<PendingPurchase> _purchases = new();
    private readonly List<RecentConfirmation> _recent = new();

    // Late gil (2026-12-13): purchases booked with NoGilSeen this session, still waiting for the drop that will carry their gil.
    private readonly List<GivenUp> _givenUp = new();

    // Late gil guards (2026-12-13): the drops the late search found nothing for, with what it saw then, so a drain every frame
    // does not repeat the search until something it asked has changed.
    private readonly Dictionary<Guid, SearchStamp> _searched = new();

    private CharacterKey? _character;
    private long _sequence;

    // The sums waiting purchases and requests can make near one time, kept until the waiting lists or the settings change.
    private (DateTimeOffset At, long Version, LedgerSettings Settings, HashSet<long> Sums)? _waitingSums;

    /// <summary>Creates a pairer.</summary>
    /// <param name="newId">Supplies entry ids (called once per entry produced).</param>
    /// <param name="settings">Supplies the current settings.</param>
    /// <param name="tracker">The gil tracker whose changes purchases claim.</param>
    /// <param name="debug">Receives a debug line when a request is dropped or a duplicate is ignored, or null.</param>
    /// <param name="mayRevise">Told an entry this pairer handed out earlier; true when it may still be given a new revision
    /// (its latest stored revision is that same automatic, live one). Null when there is no store to ask: every entry may.</param>
    /// <param name="namedElsewhere">Told a signed gil amount and the time of a gil change; true when something outside the
    /// pairer will account for exactly that amount (a held game message, a waiting shop trade). Null for nothing.</param>
    /// <param name="givenUpElsewhere">Told a sign; true when another list holds given-up entries a change of that sign could
    /// settle (the shop trade builder's), so a waiting purchase whose window ran out waits for a young drop to be settled first.
    /// Null for none.</param>
    /// <param name="elsewhereVersion">A number that grows whenever anything <paramref name="namedElsewhere"/> reads changes,
    /// so a drop the late search found nothing for is searched again only then. Null: it is treated as never changing.</param>
    public PurchasePairer(
        Func<Guid> newId, Func<LedgerSettings> settings, GilDeltaTracker tracker, Action<string>? debug = null,
        Func<LedgerEntry, bool>? mayRevise = null, Func<long, DateTimeOffset, bool>? namedElsewhere = null,
        Func<int, bool>? givenUpElsewhere = null, Func<long>? elsewhereVersion = null)
    {
        _newId = newId;
        _settings = settings;
        _tracker = tracker;
        _debug = debug;
        _mayRevise = mayRevise;
        _namedElsewhere = namedElsewhere;
        _givenUpElsewhere = givenUpElsewhere;
        _elsewhereVersion = elsewhereVersion;
    }

    /// <summary>Purchases booked with no gil change seen this session, still able to be settled by a late drop.</summary>
    public int GivenUpCount => _givenUp.Count;

    /// <summary>
    /// Grows whenever the waiting requests, waiting purchases or given-up purchases change (late gil, 2026-12-13), so another
    /// list that asks <see cref="WaitsForExactly"/> knows when an answer it had may have changed. Only ever grows.
    /// </summary>
    public long Version { get; private set; }

    /// <summary>Requests still waiting for a confirmation.</summary>
    public int PendingRequestCount => _requests.Count;

    /// <summary>Purchases still waiting for their gil change.</summary>
    public int PendingPurchaseCount => _purchases.Count;

    /// <summary>Starts a session for a character. Anything held from before is forgotten, so log out first.</summary>
    /// <param name="character">Who logged in.</param>
    public void CharacterLoggedIn(CharacterKey character)
    {
        Forget();
        _character = character;
    }

    /// <summary>
    /// Holds a request until its confirmation. A second request for the same listing id replaces the first (a
    /// repeated click). Ignored when no character is logged in.
    /// </summary>
    /// <param name="request">The copied request.</param>
    public void RequestReceived(CapturedPurchaseRequest request)
    {
        if (_character is null)
        {
            return;
        }

        _requests.RemoveAll(r => r.Request.ListingId == request.ListingId);
        var itemId = Normalise(request.CatalogId, out var offsetHq);
        _requests.Add(new PendingRequest(request, itemId, request.IsHq || offsetHq, ++_sequence));
        Version++;
    }

    /// <summary>
    /// Pairs a confirmation with the oldest waiting request for the same item and quantity within the pair window
    /// before it (else, failing an exact quantity, the oldest for the item, noting the mismatch). A paired purchase
    /// that finds its gil change at once is returned; otherwise it waits for <see cref="Resolve"/>. A confirmation
    /// with no request is a duplicate when the same item and quantity was confirmed within the duplicate window,
    /// else it is held with no price.
    /// </summary>
    /// <param name="purchase">The copied confirmation.</param>
    /// <returns>The entries finished by this event.</returns>
    public IReadOnlyList<LedgerEntry> PurchaseConfirmed(CapturedPurchase purchase)
    {
        if (_character is null)
        {
            return Array.Empty<LedgerEntry>();
        }

        var settings = _settings();
        var itemId = Normalise(purchase.CatalogId, out var offsetHq);
        var candidates = _requests
            .Where(r => r.ItemId == itemId && r.Request.At <= purchase.At && purchase.At - r.Request.At <= settings.PairWindow)
            .OrderBy(r => r.Request.At).ThenBy(r => r.Sequence)
            .ToList();

        var notes = new List<LedgerNote>();
        PendingRequest? paired = candidates.FirstOrDefault(r => r.Request.Quantity == purchase.Quantity);
        if (paired is null && candidates.Count > 0)
        {
            paired = candidates[0];
            notes.Add(LedgerNote.QuantityMismatch);
        }

        if (paired is null)
        {
            if (_recent.Any(c => c.ItemId == itemId && c.Quantity == purchase.Quantity
                && Distance(c.At, purchase.At) <= settings.DuplicateWindow.Ticks))
            {
                _debug?.Invoke($"[LGT] dropped a duplicate purchase confirmation for item {itemId} x{purchase.Quantity}");
                return Array.Empty<LedgerEntry>();
            }

            _recent.Add(new RecentConfirmation(itemId, purchase.Quantity, purchase.At));
            _purchases.Add(new PendingPurchase(purchase.At, itemId, offsetHq ? Quality.Hq : Quality.Nq, (int)purchase.Quantity, null, null, notes));
            Version++;
            return Array.Empty<LedgerEntry>();
        }

        _requests.Remove(paired);
        Version++;
        _recent.Add(new RecentConfirmation(itemId, purchase.Quantity, purchase.At));
        var hq = paired.Hq || offsetHq;
        var pending = new PendingPurchase(
            purchase.At, itemId, hq ? Quality.Hq : Quality.Nq, (int)purchase.Quantity,
            paired.Request.PricePerUnit, paired.Request.TotalTax, notes);

        var entry = TryExact(pending, purchase.At);
        if (entry is not null)
        {
            return new[] { entry };
        }

        _purchases.Add(pending);
        Version++;
        return Array.Empty<LedgerEntry>();
    }

    /// <summary>
    /// Retries each waiting purchase's exact gil match, finishes those whose explain window has passed, then
    /// expires requests older than the pair window.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <returns>The entries produced.</returns>
    public IReadOnlyList<LedgerEntry> Resolve(DateTimeOffset now)
    {
        var entries = new List<LedgerEntry>();
        if (_character is null)
        {
            return entries;
        }

        var settings = _settings();

        // Late gil (2026-12-13): a drop that carries a given-up purchase's gil settles it first, so that gil can never also
        // be claimed by a waiting purchase (as a mismatch) or filed as a gil change; the remainder is left for those.
        entries.AddRange(SettleLate(now, wait: true));
        foreach (var purchase in _purchases.OrderBy(p => p.At).ToList())
        {
            if (!_purchases.Contains(purchase))
            {
                continue; // finished with an earlier purchase that shared its gil change
            }

            var entry = TryExact(purchase, now);
            if (entry is not null)
            {
                _purchases.Remove(purchase);
                Version++;
                entries.Add(entry);
            }
            else if (now - purchase.At > settings.ExplainWindow && !YoungDropNear(purchase.At, now, settings))
            {
                _purchases.Remove(purchase);
                Version++;
                entries.AddRange(Finalise(purchase, now));
            }
        }

        foreach (var request in _requests.Where(r => now - r.Request.At > settings.PairWindow)
            .OrderBy(r => r.Request.At).ThenBy(r => r.Sequence).ToList())
        {
            _requests.Remove(request);
            Version++;
            AddIfAny(entries, ExpireRequest(request, now));
        }

        // A purchase given up just now may already have its drop pending, read after its window had passed.
        entries.AddRange(SettleLate(now, wait: true));
        EndCall();
        _recent.RemoveAll(c => now - c.At > settings.DuplicateWindow);
        return entries;
    }

    /// <summary>
    /// Settles purchases given up earlier from drops that carry their gil (late gil, 2026-12-13), without finishing anything
    /// else. The ledger service calls it, and the shop trade builder's twin, before either finishes a waiting entry whose
    /// window ran out, so neither takes as a mismatch a drop the other list would settle. <see cref="Resolve"/> does the
    /// same first. A drop is settled only once it is older than the transfer window.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <returns>The new revisions of the settled entries.</returns>
    public IReadOnlyList<LedgerEntry> SettleLateGil(DateTimeOffset now) =>
        _character is null ? Array.Empty<LedgerEntry>() : SettleLate(now, wait: true);

    /// <summary>
    /// Whether a gil change at <paramref name="at"/> must still be held so a given-up purchase can be settled from it (late
    /// gil, 2026-12-13): a purchase it could settle is given up and the change is not yet older than the transfer window.
    /// Only matters when the transfer window is set longer than the explain window. Pass it to
    /// <see cref="GilDeltaTracker.Resolve"/> with <see cref="HasUnresolvedNear"/>.
    /// </summary>
    /// <param name="at">The time of the gil change.</param>
    /// <param name="now">The current time.</param>
    /// <returns>True when the change should wait.</returns>
    public bool HoldsForLateGil(DateTimeOffset at, DateTimeOffset now) =>
        now - at <= _settings().TransferWindow && _givenUp.Any(g => Eligible(g, at));

    /// <summary>
    /// Whether a purchase or request near a time is unresolved. Pass this to
    /// <see cref="GilDeltaTracker.Resolve"/> so a purchase whose gil arrived early is not filed as unexplained.
    /// </summary>
    /// <param name="at">The time of the gil change.</param>
    /// <returns>True when unresolved work lies within the explain window of it.</returns>
    public bool HasUnresolvedNear(DateTimeOffset at)
    {
        var window = _settings().ExplainWindow.Ticks;
        return _purchases.Any(p => Distance(p.At, at) <= window) || _requests.Any(r => Distance(r.Request.At, at) <= window);
    }

    /// <summary>
    /// Finishes every waiting purchase at once, whatever its age, drops the waiting requests (after the exact-match
    /// check), and forgets the session. Call it before <see cref="GilDeltaTracker.CharacterLoggedOut"/>.
    /// </summary>
    /// <param name="at">When.</param>
    /// <returns>The entries produced.</returns>
    public IReadOnlyList<LedgerEntry> CharacterLoggedOut(DateTimeOffset at)
    {
        var entries = new List<LedgerEntry>();
        if (_character is not null)
        {
            // Late gil (2026-12-13): the plugin reads the gil once more just before the logout notice, and that reading can be
            // the late drop of a purchase given up earlier, or of one given up below. Nothing can follow a logout, so the transfer
            // window is not waited out.
            entries.AddRange(SettleLate(at, wait: false));
            foreach (var purchase in _purchases.OrderBy(p => p.At).ToList())
            {
                if (!_purchases.Remove(purchase))
                {
                    continue; // finished with an earlier purchase that shared its gil change
                }

                Version++;

                if (TryExact(purchase, at) is { } exact)
                {
                    entries.Add(exact);
                }
                else
                {
                    entries.AddRange(Finalise(purchase, at));
                }
            }

            foreach (var request in _requests.OrderBy(r => r.Request.At).ThenBy(r => r.Sequence).ToList())
            {
                AddIfAny(entries, ExpireRequest(request, at));
            }

            _requests.Clear();
            Version++;
            entries.AddRange(SettleLate(at, wait: false));
        }

        Forget();
        return entries;
    }

    // A new session's baseline already holds any gil that left meanwhile, so a purchase given up in an earlier session is never
    // settled by a later drop: the given-up list is forgotten with everything else.
    private void Forget()
    {
        _requests.Clear();
        _purchases.Clear();
        _recent.Clear();
        _givenUp.Clear();
        _searched.Clear();
        _waitingSums = null;
        _character = null;
        Version++;
    }

    private void EndCall()
    {
        foreach (var g in _givenUp)
        {
            g.Fresh = false;
        }
    }

    // Late gil (2026-12-13, the field run where the gil reading moved 12 to 28 s after a market purchase): a gil drop that comes
    // after a purchase was given up must carry that purchase's gil, because the purchase was confirmed and no reading moved in
    // its window. So a drop that is exactly one or more given-up purchases, plus a remainder that something else accounts for
    // exactly (nothing, waiting purchases or requests, a held game message, a waiting shop trade), settles those purchases: each
    // gets a new revision with the reading's time, Solid, without NoGilSeen and NeedsReview, its gil unchanged, and only the
    // remainder stays pending for anything else. A drop that is not such an exact accounting is never touched. An entry the
    // user has edited or deleted since (or one that was never written) is never revised and leaves the list.
    //
    // Guards (2026-12-13, label late-guards; OI-183 to OI-186): a given-up purchase is settled only by a drop seen at most
    // LateGilLimit after it, and leaves the list once no pending drop can be that; a drop is settled only once it is older than
    // the transfer window (wait), so an entrust message or retainer move that arrives just after the reading still pairs with
    // it (at logout nothing can follow, so it is not waited out); and a drop that a waiting purchase or request, a held game
    // message or a waiting shop trade names whole is left to that (PickSettlement). A drop the search found nothing for is not
    // searched again until something the search read has changed.
    private IReadOnlyList<LedgerEntry> SettleLate(DateTimeOffset now, bool wait)
    {
        var entries = new List<LedgerEntry>();
        if (_givenUp.Count == 0)
        {
            return entries;
        }

        var settings = _settings();
        var drops = _tracker.Pending.Where(d => d.Delta < 0).ToList(); // oldest first
        Expire(drops, now);
        if (_searched.Count > 0)
        {
            foreach (var id in _searched.Keys.Where(id => drops.All(d => d.Id != id)).ToList())
            {
                _searched.Remove(id);
            }
        }

        foreach (var drop in drops)
        {
            if (wait && now - drop.At <= settings.TransferWindow)
            {
                continue;
            }

            if (_searched.TryGetValue(drop.Id, out var seen) && seen.Equals(Stamp(settings)))
            {
                continue; // nothing the search reads has changed since it found nothing for this drop
            }

            while (_givenUp.Count > 0)
            {
                var pick = PickSettlement(drop);
                if (pick is null)
                {
                    _searched[drop.Id] = Stamp(settings);
                    break;
                }

                var refused = pick.Where(g => !g.Fresh && _mayRevise is not null && !_mayRevise(g.Entry)).ToList();
                if (refused.Count > 0)
                {
                    foreach (var g in refused)
                    {
                        _givenUp.Remove(g);
                        Version++;
                        _debug?.Invoke($"[LGT] purchase {g.Entry.Id} was edited, deleted or not written since it was booked with no gil seen; a later drop does not settle it");
                    }

                    continue; // try again without them
                }

                var sum = Saturating.Sum(pick.Select(g => g.Amount));
                if (_tracker.ClaimPart(drop.Id, sum) is not { } claim)
                {
                    break;
                }

                var whole = Saturating.Abs(drop.Delta);
                var reason = sum == whole
                    ? "The gil was seen late, after the purchase was booked without it"
                    : "The gil was seen late, after the purchase was booked without it, as part of "
                        + whole.ToString("N0", CultureInfo.InvariantCulture) + " gil taken in one change";
                foreach (var g in pick.OrderBy(g => g.Entry.At))
                {
                    _givenUp.Remove(g);
                    Version++;
                    entries.Add(g.Entry with
                    {
                        Revision = g.Entry.Revision + 1,
                        Confidence = Confidence.Solid,
                        Notes = g.Entry.Notes.Where(n => n is not LedgerNote.NoGilSeen and not LedgerNote.NeedsReview).ToList(),
                        Reason = reason,
                        RecordedAt = now,
                        GilAt = claim.At,
                    });
                }

                break; // the drop is spent, or only its accounted remainder is left (under a new id)
            }
        }

        return entries;
    }

    // A given-up purchase leaves the list once no pending drop can still settle it: the oldest is more than LateGilLimit after it.
    private void Expire(IReadOnlyList<PendingGilChange> drops, DateTimeOffset now)
    {
        var oldest = drops.Count > 0 && drops[0].At < now ? drops[0].At : now;
        if (_givenUp.RemoveAll(g => oldest - g.Entry.At > LateGilLimit) > 0)
        {
            Version++;
        }
    }

    // A given-up purchase a drop at this time could settle: seen before it, and at most LateGilLimit before it.
    private static bool Eligible(GivenUp g, DateTimeOffset dropAt) =>
        g.Amount > 0 && g.Entry.At < dropAt && dropAt - g.Entry.At <= LateGilLimit;

    private SearchStamp Stamp(LedgerSettings settings) => new(Version, _elsewhereVersion?.Invoke() ?? 0, settings);

    // A waiting purchase whose window ran out is not finished while a drop near it is younger than the transfer window and some
    // list holds a given-up entry: that drop may yet settle the given-up entry, and finishing first would take it as a mismatch.
    private bool YoungDropNear(DateTimeOffset at, DateTimeOffset now, LedgerSettings settings) =>
        (_givenUp.Count > 0 || _givenUpElsewhere?.Invoke(-1) == true)
        && _tracker.Pending.Any(d => d.Delta < 0 && now - d.At <= settings.TransferWindow && Distance(d.At, at) <= settings.ExplainWindow.Ticks);

    // The given-up purchases (seen before the drop and at most LateGilLimit before it, nearest first, at most GilSums.MaxPool)
    // whose gil this drop carries, with a remainder that is zero or accounted for exactly. Fewest purchases first; a set that
    // leaves no remainder wins. None when the whole drop is accounted for by something else (waiting purchases or requests, a
    // held message, a waiting or given-up shop trade): what names the drop as it stands keeps it.
    private IReadOnlyList<GivenUp>? PickSettlement(PendingGilChange drop)
    {
        var whole = Saturating.Abs(drop.Delta);
        var pool = _givenUp.Where(g => Eligible(g, drop.At))
            .OrderBy(g => Distance(g.Entry.At, drop.At)).ThenBy(g => g.Entry.At)
            .Take(GilSums.MaxPool)
            .ToList();
        if (pool.Count == 0 || Accounted(whole, drop.At))
        {
            return null;
        }

        // 2026-12-13 (late-guards): every sum the pool can make is worked out first (at most 4,095), and the search that picks
        // the members runs only when one of them is the drop; a pool whose sums all fall short no longer costs a full search per
        // set size on every attempt.
        var amounts = pool.Select(g => g.Amount).ToList();
        var exact = AllSums(amounts).Contains(whole) ? GilSums.Find(amounts, whole, 1, GilSums.MaxPool) : null;
        if (exact is not null)
        {
            return exact.Select(i => pool[i]).ToList();
        }

        // With a remainder the search is bounded tighter (each set asks Accounted, itself a bounded subset search).
        var near = Math.Min(pool.Count, MaxWithRemainderPool);
        for (var size = 1; size <= Math.Min(near, MaxWithRemainderSet); size++)
        {
            foreach (var set in Subsets(near, size))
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

                if (fits && sum < whole && Accounted(whole - sum, drop.At))
                {
                    return set.Select(i => pool[i]).ToList();
                }
            }
        }

        return null;
    }

    // Every set of `size` indexes below n, in order. Internal: the shop trade builder's late settlement shares it.
    internal static IEnumerable<int[]> Subsets(int n, int size)
    {
        var pick = new int[size];
        for (var i = 0; i < size; i++)
        {
            pick[i] = i;
        }

        while (true)
        {
            yield return (int[])pick.Clone();
            var k = size - 1;
            while (k >= 0 && pick[k] == n - size + k)
            {
                k--;
            }

            if (k < 0)
            {
                yield break;
            }

            pick[k]++;
            for (var j = k + 1; j < size; j++)
            {
                pick[j] = pick[j - 1] + 1;
            }
        }
    }

    // A remainder is accounted for when waiting purchases or requests near the drop add up to it exactly (each with tax, or
    // each with tax included in the price, as their own claims would), or something outside the pairer names exactly it.
    private bool Accounted(long remainder, DateTimeOffset at) =>
        Waiting(remainder, at) || _namedElsewhere?.Invoke(-remainder, at) == true;

    /// <summary>
    /// Whether purchases or requests still waiting near this time add up to exactly this signed amount (late gil, 2026-12-13),
    /// each with tax or each with tax included in the price, as their own claims would; only a drop can be one. Reads only.
    /// </summary>
    /// <param name="signedAmount">The signed amount of the change (or of the part of it left over).</param>
    /// <param name="at">When the change was seen.</param>
    /// <returns>True when such purchases or requests are waiting.</returns>
    public bool WaitsForExactly(long signedAmount, DateTimeOffset at) => signedAmount < 0 && Waiting(Saturating.Abs(signedAmount), at);

    // 2026-12-13 (late-guards; was a GilSums.Find per question, two subset searches each time, which the late search asked up to
    // 162 times per drop and QA measured at up to 127 ms a drain): every sum the pool can make is worked out once per time and
    // kept until the waiting lists or the settings change, so each question is a lookup. The same answers as before: the
    // nearest GilSums.MaxPool, each with tax or each with tax included in the price, never mixed, a sum past the 64-bit limit
    // never counted.
    private bool Waiting(long remainder, DateTimeOffset at) => WaitingSums(at).Contains(remainder);

    private HashSet<long> WaitingSums(DateTimeOffset at)
    {
        var settings = _settings();
        if (_waitingSums is { } kept && kept.At == at && kept.Version == Version && kept.Settings.Equals(settings))
        {
            return kept.Sums;
        }

        var window = settings.ExplainWindow.Ticks;
        var sums = new HashSet<long>();
        foreach (var taxIncluded in new[] { false, true })
        {
            var pool = _purchases.Where(p => p.UnitPrice is not null).Select(p => (p.At, Amount: Total(p, taxIncluded)))
                .Concat(_requests.Select(r => (r.Request.At, Amount: RequestTotal(r.Request, taxIncluded))))
                .Where(x => Distance(x.At, at) <= window)
                .OrderBy(x => Distance(x.At, at))
                .Take(GilSums.MaxPool)
                .Select(x => x.Amount);
            sums.UnionWith(AllSums(pool));
        }

        _waitingSums = (at, Version, settings, sums);
        return sums;
    }

    // Every sum of one or more of the amounts (positive ones only; a sum past the 64-bit limit is no sum, as in GilSums).
    // Internal: the shop trade builder shares it. At most 2^GilSums.MaxPool sums, as the caller passes at most that many.
    internal static List<long> AllSums(IEnumerable<long> amounts)
    {
        var sums = new List<long>();
        foreach (var a in amounts)
        {
            if (a <= 0)
            {
                continue;
            }

            var count = sums.Count;
            for (var i = 0; i < count; i++)
            {
                if (sums[i] <= long.MaxValue - a)
                {
                    sums.Add(sums[i] + a);
                }
            }

            sums.Add(a);
        }

        return sums;
    }

    private static long RequestTotal(CapturedPurchaseRequest r, bool taxIncluded)
    {
        var gross = Saturating.Mul(r.PricePerUnit, r.Quantity);
        return taxIncluded ? gross : Saturating.Add(gross, r.TotalTax);
    }

    private static void AddIfAny(List<LedgerEntry> entries, LedgerEntry? entry)
    {
        if (entry is not null)
        {
            entries.Add(entry);
        }
    }

    // A priced purchase asks for an exact amount only: price x quantity + tax first, then price x quantity.
    private LedgerEntry? TryExact(PendingPurchase p, DateTimeOffset now)
    {
        if (p.UnitPrice is not { } unit)
        {
            return null;
        }

        var window = _settings().ExplainWindow;
        var gross = unit * p.Quantity;
        var computed = gross + (p.Tax ?? 0);

        if (_tracker.Claim(-1, computed, p.At, window, exactOnly: true) is { } claim)
        {
            return Build(p, claim.Delta, p.Notes, Confidence.Solid, now, gilAt: claim.At);
        }

        if (_tracker.Claim(-1, gross, p.At, window, exactOnly: true) is { } included)
        {
            return Build(p, included.Delta, With(p.Notes, LedgerNote.TaxIncludedInPrice), Confidence.Solid, now, gilAt: included.At);
        }

        return null;
    }

    // The explain window has passed (the purchase is already off the waiting list): first a gil change that is exactly this
    // purchase plus other waiting ones, shared out between them; else the nearest same-sign change; else record that none was seen.
    private IReadOnlyList<LedgerEntry> Finalise(PendingPurchase p, DateTimeOffset now)
    {
        if (Share(p, now) is { } shared)
        {
            return shared;
        }

        var claim = _tracker.Claim(-1, null, p.At, _settings().ExplainWindow);
        if (p.UnitPrice is { } unit)
        {
            if (claim is not null)
            {
                return new[] { Build(p, claim.Delta, With(p.Notes, LedgerNote.GilMismatch), Confidence.Solid, now, gilAt: claim.At) };
            }

            // 2026-12-12 (was: Solid, notes NoGilSeen only): gil booked from the request's numbers with no change seen is a
            // guess, and the field case showed it can count gil twice, so it is Inferred and goes on the review list.
            var unseen = Build(p, -(unit * p.Quantity + (p.Tax ?? 0)), With(With(p.Notes, LedgerNote.NoGilSeen), LedgerNote.NeedsReview), Confidence.Inferred, now);

            // Late gil (2026-12-13): kept so the drop that carries this gil later settles this entry (SettleLate).
            _givenUp.Add(new GivenUp(unseen, Saturating.Abs(unseen.GilDelta!.Value)));
            Version++;
            return new[] { unseen };
        }

        return new[]
        {
            claim is not null
                ? Build(p, claim.Delta, With(p.Notes, LedgerNote.PriceFromGilOnly), Confidence.Inferred, now, gilAt: claim.At)
                : Build(p, null, With(p.Notes, LedgerNote.PriceUnknown), Confidence.Inferred, now),
        };
    }

    // 2026-12-12 (the merged -51 of the field case): one drop that is exactly this purchase plus other waiting priced ones
    // (each with tax first, then each with tax included in the price) is shared out, each keeping its own total, so no part
    // of it is mislabelled and none is booked a second time.
    private IReadOnlyList<LedgerEntry>? Share(PendingPurchase p, DateTimeOffset now)
    {
        if (p.UnitPrice is null)
        {
            return null;
        }

        var window = _settings().ExplainWindow;
        foreach (var taxIncluded in new[] { false, true })
        {
            var own = Total(p, taxIncluded);
            var drops = _tracker.Pending
                .Where(c => c.Delta < 0 && Distance(c.At, p.At) <= window.Ticks)
                .OrderBy(c => Distance(c.At, p.At)).ThenBy(c => c.At)
                .ToList();
            foreach (var drop in drops)
            {
                var need = Saturating.Sub(Saturating.Abs(drop.Delta), own);
                if (need <= 0)
                {
                    continue;
                }

                var pool = _purchases
                    .Where(q => q.UnitPrice is not null && Distance(q.At, drop.At) <= window.Ticks)
                    .OrderBy(q => Distance(q.At, drop.At)).ThenBy(q => q.At)
                    .Take(GilSums.MaxPool)
                    .ToList();
                var pick = GilSums.Find(pool.Select(q => Total(q, taxIncluded)).ToList(), need, 1, GilSums.MaxPool);
                if (pick is null || _tracker.Claim(-1, Saturating.Abs(drop.Delta), drop.At, TimeSpan.Zero, exactOnly: true) is not { } claim)
                {
                    continue;
                }

                var members = pick.Select(i => pool[i]).ToList();
                foreach (var m in members)
                {
                    _purchases.Remove(m);
                }

                Version++;

                var group = _newId();
                var reason = "Part of " + claim.Delta.ToString("N0", CultureInfo.InvariantCulture) + " gil taken in one change ("
                    + (members.Count + 1).ToString(CultureInfo.InvariantCulture) + " purchases)";
                return new[] { p }.Concat(members).OrderBy(q => q.At)
                    .Select(q => Build(q, -Total(q, taxIncluded), taxIncluded ? With(q.Notes, LedgerNote.TaxIncludedInPrice) : q.Notes,
                        Confidence.Solid, now, reason, group, claim.At))
                    .ToList();
            }
        }

        return null;
    }

    private static long Total(PendingPurchase p, bool taxIncluded)
    {
        var gross = Saturating.Mul(p.UnitPrice ?? 0, p.Quantity);
        return taxIncluded ? gross : Saturating.Add(gross, p.Tax ?? 0);
    }

    // A request nobody confirmed: recorded only when an exact gil drop shows the purchase happened (decision O8).
    private LedgerEntry? ExpireRequest(PendingRequest r, DateTimeOffset now)
    {
        var window = _settings().ExplainWindow;
        var request = r.Request;
        var gross = (long)request.PricePerUnit * request.Quantity;
        var computed = gross + request.TotalTax;

        var notes = new List<LedgerNote> { LedgerNote.NoConfirmation };
        var claim = _tracker.Claim(-1, computed, request.At, window, exactOnly: true);
        if (claim is null)
        {
            claim = _tracker.Claim(-1, gross, request.At, window, exactOnly: true);
            if (claim is not null)
            {
                notes.Add(LedgerNote.TaxIncludedInPrice);
            }
        }

        if (claim is null)
        {
            _debug?.Invoke($"[LGT] dropped purchase request for listing {request.ListingId}: never confirmed and no matching gil change");
            return null;
        }

        var pending = new PendingPurchase(request.At, r.ItemId, r.Hq ? Quality.Hq : Quality.Nq, (int)request.Quantity,
            request.PricePerUnit, request.TotalTax, new List<LedgerNote>());
        return Build(pending, claim.Delta, notes, Confidence.Inferred, now, gilAt: claim.At);
    }

    // OI-74 (2026-12-12): gilAt is the time of the gil reading the entry claimed, and null when it claimed none (NoGilSeen,
    // PriceUnknown), so login reconciliation and the accounting check place the entry beside the reading that saw its gil.
    private LedgerEntry Build(
        PendingPurchase p, long? gilDelta, IReadOnlyList<LedgerNote> notes, Confidence confidence, DateTimeOffset now,
        string? reason = null, Guid? group = null, DateTimeOffset? gilAt = null) =>
        new(
            _newId(), 1, _character!.Value, p.At, LedgerKind.Purchase,
            p.ItemId, p.Quality, p.Quantity, p.UnitPrice, p.Tax, gilDelta,
            LedgerSource.Auto, confidence, LedgerVenue.MarketBoard, Label: null, LabelBasis: null, LogMessageId: null,
            Reason: reason, notes, Array.Empty<ItemLine>(), GroupId: group, Array.Empty<LedgerLink>(),
            Deleted: false, RecordedAt: now, GilAt: gilAt);

    private static IReadOnlyList<LedgerNote> With(IReadOnlyList<LedgerNote> notes, LedgerNote extra) =>
        notes.Append(extra).ToList();

    // The game's HQ offset: ids of 1,000,000 or more are the HQ form of the id below.
    private static uint Normalise(uint catalogId, out bool hq)
    {
        hq = catalogId >= HqOffset;
        return hq ? catalogId - HqOffset : catalogId;
    }

    private static long Distance(DateTimeOffset a, DateTimeOffset b) => Math.Abs((a - b).Ticks);

    private sealed record PendingRequest(CapturedPurchaseRequest Request, uint ItemId, bool Hq, long Sequence);

    private sealed record RecentConfirmation(uint ItemId, uint Quantity, DateTimeOffset At);

    // What a late search read: this pairer's lists, everything outside it, and the settings. Equal stamps, equal answers.
    private readonly record struct SearchStamp(long Own, long Elsewhere, LedgerSettings Settings);

    // Fresh: handed out by the call still running, so not yet stored and not editable by the user; the store is not asked.
    private sealed class GivenUp
    {
        public GivenUp(LedgerEntry entry, long amount)
        {
            Entry = entry;
            Amount = amount;
        }

        public LedgerEntry Entry { get; }

        public long Amount { get; }

        public bool Fresh { get; set; } = true;
    }

    private sealed class PendingPurchase
    {
        public PendingPurchase(DateTimeOffset at, uint itemId, Quality quality, int quantity, long? unitPrice, long? tax, List<LedgerNote> notes)
        {
            At = at;
            ItemId = itemId;
            Quality = quality;
            Quantity = quantity;
            UnitPrice = unitPrice;
            Tax = tax;
            Notes = notes;
        }

        public DateTimeOffset At { get; }

        public uint ItemId { get; }

        public Quality Quality { get; }

        public int Quantity { get; }

        public long? UnitPrice { get; }

        public long? Tax { get; }

        public List<LedgerNote> Notes { get; }
    }
}
