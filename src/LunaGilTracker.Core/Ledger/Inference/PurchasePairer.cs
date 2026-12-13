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

    private readonly Func<Guid> _newId;
    private readonly Func<LedgerSettings> _settings;
    private readonly GilDeltaTracker _tracker;
    private readonly Action<string>? _debug;

    private readonly List<PendingRequest> _requests = new();
    private readonly List<PendingPurchase> _purchases = new();
    private readonly List<RecentConfirmation> _recent = new();

    private CharacterKey? _character;
    private long _sequence;

    /// <summary>Creates a pairer.</summary>
    /// <param name="newId">Supplies entry ids (called once per entry produced).</param>
    /// <param name="settings">Supplies the current settings.</param>
    /// <param name="tracker">The gil tracker whose changes purchases claim.</param>
    /// <param name="debug">Receives a debug line when a request is dropped or a duplicate is ignored, or null.</param>
    public PurchasePairer(Func<Guid> newId, Func<LedgerSettings> settings, GilDeltaTracker tracker, Action<string>? debug = null)
    {
        _newId = newId;
        _settings = settings;
        _tracker = tracker;
        _debug = debug;
    }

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
            return Array.Empty<LedgerEntry>();
        }

        _requests.Remove(paired);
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
                entries.Add(entry);
            }
            else if (now - purchase.At > settings.ExplainWindow)
            {
                _purchases.Remove(purchase);
                entries.AddRange(Finalise(purchase, now));
            }
        }

        foreach (var request in _requests.Where(r => now - r.Request.At > settings.PairWindow)
            .OrderBy(r => r.Request.At).ThenBy(r => r.Sequence).ToList())
        {
            _requests.Remove(request);
            AddIfAny(entries, ExpireRequest(request, now));
        }

        _recent.RemoveAll(c => now - c.At > settings.DuplicateWindow);
        return entries;
    }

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
            foreach (var purchase in _purchases.OrderBy(p => p.At).ToList())
            {
                if (!_purchases.Remove(purchase))
                {
                    continue; // finished with an earlier purchase that shared its gil change
                }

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
        }

        Forget();
        return entries;
    }

    private void Forget()
    {
        _requests.Clear();
        _purchases.Clear();
        _recent.Clear();
        _character = null;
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
            return new[]
            {
                Build(p, -(unit * p.Quantity + (p.Tax ?? 0)), With(With(p.Notes, LedgerNote.NoGilSeen), LedgerNote.NeedsReview), Confidence.Inferred, now),
            };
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
