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

    /// <summary>Creates a builder.</summary>
    /// <param name="newId">Supplies entry ids (called once per entry produced).</param>
    /// <param name="settings">Supplies the current settings.</param>
    /// <param name="tracker">The tracker whose gil changes are claimed.</param>
    public VendorTradeBuilder(Func<Guid> newId, Func<LedgerSettings> settings, GilDeltaTracker tracker)
    {
        _newId = newId;
        _settings = settings;
        _tracker = tracker;
    }

    /// <summary>How many trades are waiting for their gil change.</summary>
    public int PendingCount => _pending.Count;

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
    /// Claims every exact match first, then finishes each trade older than the explain window (nearest same-sign
    /// change with a mismatch note, else the stated total with a no-gil note).
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <returns>The entries produced, oldest message first.</returns>
    public IReadOnlyList<LedgerEntry> Resolve(DateTimeOffset now) => Run(now, finishAll: false);

    /// <summary>Finishes every trade at once, whatever its age (logout), still preferring an exact match.</summary>
    /// <param name="now">The current time.</param>
    /// <returns>The entries produced, oldest message first.</returns>
    public IReadOnlyList<LedgerEntry> Flush(DateTimeOffset now) => Run(now, finishAll: true);

    private IReadOnlyList<LedgerEntry> Run(DateTimeOffset now, bool finishAll)
    {
        var window = _settings().ExplainWindow;
        var entries = new List<LedgerEntry>();
        var ordered = _pending.OrderBy(p => p.Cause.At).ToList();

        foreach (var trade in ordered)
        {
            var claim = _tracker.Claim(trade.Cause.Row.Sign, trade.Total, trade.Cause.At, window, exactOnly: true);
            if (claim is not null)
            {
                _pending.Remove(trade);
                entries.Add(Build(trade, now, claim.Delta, LedgerNote.NoGilSeen, exact: true, claim.At));
            }
        }

        foreach (var trade in ordered.Where(t => _pending.Contains(t)))
        {
            if (!finishAll && now - trade.Cause.At <= window)
            {
                continue;
            }

            if (!_pending.Remove(trade))
            {
                continue; // finished with an earlier trade that shared its gil change
            }

            if (Share(trade, now, window) is { } shared)
            {
                entries.AddRange(shared);
                continue;
            }

            var claim = _tracker.Claim(trade.Cause.Row.Sign, trade.Total, trade.Cause.At, window);
            entries.Add(claim is null
                ? Build(trade, now, trade.Cause.Row.Sign * trade.Total, LedgerNote.NoGilSeen, exact: false, gilAt: null)
                : Build(trade, now, claim.Delta, LedgerNote.GilMismatch, exact: false, claim.At));
        }

        return entries.OrderBy(e => e.At).ToList();
    }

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
}
