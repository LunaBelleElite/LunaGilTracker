using System.Globalization;
using LunaGilTracker.Core.Ledger.Inference;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Retainers;
using LunaGilTracker.Core.Ledger.Views;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ledger.Sync;

/// <summary>What a sync did to one entry of a retainer's gil.</summary>
public enum RetainerCorrection : byte
{
    /// <summary>The gil is already in the ledger under another entry, so this one is marked deleted.</summary>
    Removed,

    /// <summary>Part of the gil is already in the ledger, so this one is lowered.</summary>
    Reduced,

    /// <summary>Gil taken for a handover to the retainer turned out to be a sale this computer did not see.</summary>
    NowSale,

    /// <summary>Gil taken for a handover to the retainer turned out not to be, and is an untracked change of the player's again.</summary>
    NowUntracked,
}

/// <summary>One entry of a retainer's gil an import would correct.</summary>
/// <param name="Id">The entry's id.</param>
/// <param name="At">When it was recorded.</param>
/// <param name="Retainer">The retainer's name, or null when it is not known.</param>
/// <param name="What">What happens to it.</param>
/// <param name="GilBefore">Its gil now.</param>
/// <param name="GilAfter">Its gil after the import: 0 for a removed one.</param>
public sealed record RetainerChange(Guid Id, DateTimeOffset At, string? Retainer, RetainerCorrection What, long GilBefore, long GilAfter);

/// <summary>
/// The retainer half of a sync (2026-12-28): two computers that each visited a retainer have each counted the gil it gained since
/// their own last look, so the same gil is in the joined ledger twice wherever those times overlap.
/// </summary>
/// <remarks>
/// <para>Every entry a visit books carries the retainer's gil at the two looks it lies between (<see cref="RetainerLooks"/>), and
/// everything one visit booked adds up to that difference. Taking all visits of one retainer in time order, whichever computer made them,
/// each should have booked only what the retainer gained in the time no visit before it accounts for (<see cref="RetainerCoverage"/>). What
/// it booked beyond that is counted twice, to the gil. That excess is taken away: first a worked-out sale of an item the other computer
/// booked too, then sales with no item and untracked changes, last other worked-out sales. A sale the game announced and a transfer it
/// paired are facts and stay.</para>
/// <para>A sale the game announced on a computer that never visited the retainer afterwards names no retainer. It is taken off one matching
/// entry from the right time, once, and marked: the same item's sale, else gil without an item, else a worked-out sale of another
/// item that is just what that item was listed for without it (<see cref="RetainerStamp.Listed"/>). One counted for a retainer whose
/// gil does not need it names none again.</para>
/// <para>An entry the user edited, deleted or brought back is never changed. An entry is never raised. The result depends only on the joined
/// entries, so both computers come to the same one, and importing again finds nothing left to take away.</para>
/// </remarks>
internal sealed class RetainerOverlap
{
    /// <summary>The reason of a revision that turns a guessed handover into a sale.</summary>
    public const string NowSaleReason = "Sync: a retainer sale, not gil handed over";

    // Two events this close belong to one visit: how far apart the player's and the retainer's side of one transfer may be read.
    private static readonly TimeSpan Near = LedgerSettings.Default.TransferWindow;
    private static readonly TimeSpan Late = LedgerSettings.Default.RetainerVisitGap;

    private readonly List<Item> _items;
    private readonly List<Visit> _visits = new();

    private RetainerOverlap(List<Item> items) => _items = items;

    /// <summary>
    /// The untracked change a transfer was made from, when the transfer is only a guess: a login change of exactly the amount a
    /// retainer had gained. Null for every other entry, and for one the user has touched.
    /// </summary>
    /// <param name="history">Every revision of the entry.</param>
    /// <returns>The untracked change as it was, or null.</returns>
    public static LedgerEntry? GuessedFrom(IReadOnlyList<LedgerEntry> history)
    {
        var now = LedgerRevisions.Latest(history);
        return !now.Deleted && now.Kind == LedgerKind.Transfer && now.LogMessageId is null && now.Retainer?.Looks is not null && !IsUsers(history)
            ? history.Where(r => r.Kind == LedgerKind.Adjustment && r.Venue is null && r.Label == GilLabel.UntrackedChange && r.GilDelta is not null && !r.Deleted)
                .MaxBy(r => r.Revision)
            : null;
    }

    /// <summary>Whether the user edited the entry, or brought it back after it was deleted.</summary>
    /// <param name="history">Every revision of the entry.</param>
    /// <returns>True when a sync must leave it alone.</returns>
    public static bool IsUsers(IReadOnlyList<LedgerEntry> history)
    {
        return LedgerRevisions.Latest(history).Source != LedgerSource.Auto
            || history.Any(r => !r.Deleted && !AdjustmentOverlap.IsBySync(r) && history.Any(d => d.Deleted && d.Revision < r.Revision));
    }

    /// <summary>
    /// Whether the user has the last word on the entry: edited it, deleted it or brought it back. A copy of the user's deletion that a
    /// sync kept still is the user's.
    /// </summary>
    /// <param name="history">Every revision of the entry one computer holds.</param>
    /// <returns>True when nothing automatic may undo it.</returns>
    public static bool IsUsersChoice(IReadOnlyList<LedgerEntry> history)
    {
        var now = LedgerRevisions.Latest(history);
        return now.Deleted
            ? !AdjustmentOverlap.IsBySync(now)
                || (now.Reason!.StartsWith(SyncImportService.KeptNewerReason, StringComparison.Ordinal) && history.Any(r => r.Deleted && !AdjustmentOverlap.IsBySync(r)))
            : IsUsers(history);
    }

    /// <summary>Works out the corrections for one character.</summary>
    /// <param name="union">Every entry of the joined ledger, with all its revisions.</param>
    /// <param name="fromFile">The entries only the file has.</param>
    /// <param name="onlyHere">The entries only this computer has.</param>
    /// <param name="guesses">The guessed handovers (<see cref="GuessedFrom"/>), each with the untracked change it was and what the
    /// other computer's entries say about that.</param>
    /// <returns>Each corrected entry in its new state (its revision number and time are for the caller to set), and the changes to show.</returns>
    public static (IReadOnlyList<LedgerEntry> Corrected, IReadOnlyList<RetainerChange> Changes) Run(
        IReadOnlyDictionary<Guid, List<LedgerEntry>> union, IReadOnlySet<Guid> fromFile, IReadOnlySet<Guid> onlyHere,
        IReadOnlyDictionary<Guid, (LedgerEntry Was, AdjustmentVerdict Verdict)> guesses)
    {
        var items = new List<Item>();
        foreach (var (id, history) in union)
        {
            var now = LedgerRevisions.Latest(history);
            if (now.Retainer is not null || IsLoose(now))
            {
                var guess = guesses.TryGetValue(id, out var g) ? g : default;
                items.Add(new Item(now, IsUsers(history), BookedGil(history), fromFile.Contains(id), onlyHere.Contains(id), guess.Was, guess.Verdict));
            }
        }

        var overlap = new RetainerOverlap(items.OrderBy(i => i.Now.At).ThenBy(i => i.Now.Id).ToList());

        // One correction can make another possible (a wrong guess taken back leaves room elsewhere), so until nothing changes: a second
        // import then finds nothing to do. Every pass only lowers entries, so it ends; the bound is only a guard.
        for (var pass = 0; pass < 10; pass++)
        {
            var before = overlap._items.Select(i => i.Now).ToList();
            overlap._visits.Clear();
            overlap.SettleVisits();
            overlap.SettleGuesses();
            overlap.SettleLoose();
            if (overlap._items.Select(i => i.Now).SequenceEqual(before, ReferenceEqualityComparer.Instance))
            {
                break;
            }
        }

        var changed = overlap._items.Where(i => !ReferenceEquals(i.Now, i.Start)).ToList();
        return (changed.Select(i => i.Now).ToList(), changed.Where(i => i.What is not null).Select(Change).ToList());
    }

    private static RetainerChange Change(Item i) => new(
        i.Now.Id, i.Now.At, i.Start.Retainer?.Name, i.Now.Deleted ? RetainerCorrection.Removed : i.What!.Value,
        i.Start.GilDelta ?? 0, i.Now.Deleted ? 0 : i.Now.GilDelta ?? 0);

    // An automatic entry of a retainer's gil that does not say which retainer: a sale message no visit has confirmed, or a transfer.
    private static bool IsLoose(LedgerEntry e) =>
        !e.Deleted && e.Retainer is null && e.Source == LedgerSource.Auto
        && ((e.Kind == LedgerKind.Sale && e.Venue == LedgerVenue.Retainer && e.GilDelta is > 0 && IsHeard(e)
                && !e.Notes.Contains(LedgerNote.InventoryConfirmed) && !e.Notes.Contains(LedgerNote.RetainerGilCounted))
            || (e.Kind == LedgerKind.Transfer && e.GilDelta is not (null or 0)));

    private static bool IsHeard(LedgerEntry e) => e.Notes.Contains(LedgerNote.FromGameMessage);

    private static bool IsNamed(LedgerEntry e) => !e.Deleted && e.Kind == LedgerKind.Sale && (e.ItemId is not null || e.Components.Count > 0) && Gil(e) > 0;

    // What an entry says the retainer gained; a transfer's amount is the player's side.
    private static long Gil(LedgerEntry e) => e.Deleted || e.GilDelta is not { } gil
        ? 0
        : e.Kind == LedgerKind.Transfer ? Saturating.Neg(gil)
        : e.Venue is LedgerVenue.Retainer or LedgerVenue.Mannequin ? gil : 0;

    private static long BookedGil(List<LedgerEntry> history) =>
        history.Where(r => r.Source == LedgerSource.Auto && !r.Deleted).MaxBy(r => r.Revision) is { } booked ? Gil(booked) : 0;

    // The items of a sale, so that a bundle equals the same bundle.
    private static string ItemsOf(LedgerEntry e) => string.Join(";", Lines(e).Select(Key).Order(StringComparer.Ordinal));

    private static string Key(ItemLine line) => string.Create(CultureInfo.InvariantCulture, $"{line.ItemId}/{line.Quality}/{line.Quantity}");

    // ---- visits ----

    private void SettleVisits()
    {
        // An id names a retainer for good; a stamp with only a name belongs to the retainer whose stamps carry both.
        var ids = _items.Select(i => i.Now.Retainer).Where(r => r?.Id is > 0 && !string.IsNullOrWhiteSpace(r.Name))
            .GroupBy(r => r!.Name!.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Min(r => r!.Id!.Value), StringComparer.OrdinalIgnoreCase);
        var retainers = _items.Where(i => i.Now.Retainer is not null).GroupBy(i => i.Now.Retainer switch
        {
            { Id: > 0 and var id } => "#" + id.ToString(CultureInfo.InvariantCulture),
            { Name: { } name } when ids.TryGetValue(name.Trim(), out var id) => "#" + id.ToString(CultureInfo.InvariantCulture),
            { Name: var name } => (name ?? string.Empty).Trim().ToUpperInvariant(),
            _ => string.Empty,
        });
        var all = new List<(List<Visit> Visits, List<Item> Moves)>();
        foreach (var retainer in retainers.OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var visits = retainer
                .Where(i => i.Now.Retainer is { Looks: not null, Since: not null })
                .GroupBy(i => (i.Now.Retainer!.Since!.Value, i.Now.Retainer.Looks!))
                .Select(g => new Visit(g.Key.Value, g.Key.Item2, g.ToList()))
                .OrderBy(v => v.Looks.Seen).ThenBy(v => v.Since).ThenBy(v => v.Looks.SeenGil).ToList();
            visits.ForEach(v => v.All = visits);
            all.Add((visits, retainer.Where(i => i.Now.Retainer!.Looks is null).ToList()));
            _visits.AddRange(visits);
        }

        foreach (var (visits, moves) in all)
        {
            var coverage = new RetainerCoverage(Near);
            for (var i = 0; i < visits.Count; i++)
            {
                var visit = visits[i];
                visit.Open = coverage.Open(new RetainerGap(visit.Since, visit.Looks.SinceGil, visit.Looks.Seen, visit.Looks.SeenGil));
                coverage.Add(visit.Since, visit.Looks);
                visit.Moves.AddRange(moves.Where(m => visit.Holds(LedgerKinds.BalanceTime(m.Now), Near)));
                moves.RemoveAll(visit.Moves.Contains);
                Settle(visits, i);
            }
        }
    }

    private void Settle(List<Visit> visits, int index)
    {
        var visit = visits[index];
        var overlapping = visits.Take(index).Where(v => v.Looks.Seen > visit.Since + Near).Reverse().ToList();
        var booked = Saturating.Sum(visit.Booked.Concat(visit.Moves).Select(i => i.Counted));
        var excess = Saturating.Sub(booked, Saturating.Sum(visit.Open.Select(gap => gap.Change)));

        // An earlier import may have taken this visit's excess off an earlier visit instead, which then holds as much too little.
        // The other visit need not touch this one: a third that overlaps both can have carried it over.
        visit.Chain = visits.Take(index).Where(v => v.Looks.Seen > visit.Since + Near).Select(v => v.Chain).Append(index).Min();
        foreach (var linked in visits.Take(index).Where(v => v.Chain >= visit.Chain))
        {
            linked.Chain = visit.Chain;
        }

        var chain = visits.Take(index).Reverse().Where(v => v.Chain == visit.Chain).ToList();
        foreach (var earlier in chain.Where(v => v.Excess != 0))
        {
            if (excess != 0 && (excess < 0) != (earlier.Excess < 0))
            {
                var both = Math.Sign(excess) * Math.Min(Saturating.Abs(excess), Saturating.Abs(earlier.Excess));
                excess -= both;
                earlier.Excess += both;
            }
        }

        // Only another computer's visit or a newly arrived transfer makes anything counted twice.
        var arrived = visit.Moves.Any(m => m.FromFile) && visit.Booked.Any(b => !b.FromFile)
            || visit.Moves.Any(m => m.OnlyHere) && visit.Booked.Any(b => b.FromFile);
        if (excess != 0 && (overlapping.Count > 0 || arrived))
        {
            var left = excess > 0
                ? TakeGains(visit, overlapping, chain, excess)
                : -TakeDrops(visit, chain, Saturating.Neg(excess));
            excess = left;
        }

        visit.Excess = excess;
    }

    // Takes an excess of gil off the visit and the earlier visits it overlaps; returns what could not be taken.
    private long TakeGains(Visit visit, List<Visit> overlapping, List<Visit> chain, long excess)
    {
        var earlier = overlapping.SelectMany(v => v.Booked).Where(i => !i.Released).ToList();
        SameSale(visit.Booked, earlier, ref excess);
        SameSaleInAPart(visit.Booked, earlier, ref excess);
        SameSaleInAPart(earlier, visit.Booked, ref excess);
        Release(visit.Booked, ref excess);
        Take(visit.Booked.Where(IsUnnamed), ref excess);
        Guesses(visit.Booked, ref excess);

        // What the user made of an entry stays, and is not made up for elsewhere.
        var users = Saturating.Sum(visit.Booked.Where(i => i.IsUsers && i.Counted > 0).Select(i => i.Counted));
        var rest = Math.Max(0, excess - users);
        var kept = excess - rest;
        earlier = chain.SelectMany(v => v.Booked).Where(i => !i.Released).ToList();
        Release(earlier, ref rest);
        Take(earlier.Where(IsUnnamed), ref rest);
        Guesses(earlier, ref rest);
        Guesses(visit.Booked.Concat(earlier), ref rest, mostly: true);

        // The gil is certain and nothing without an item holds it, so a worked-out sale took it for its own: the one that is exactly it
        // first, then this visit's before an earlier one's.
        var amount = rest;
        var named = visit.Booked.Select(i => (Item: i, Own: true)).Concat(earlier.Select(i => (Item: i, Own: false)))
            .Where(i => IsNamed(i.Item.Now) && i.Item.CanChange && !IsHeard(i.Item.Now))
            .OrderByDescending(i => Gil(i.Item.Now) == amount).ThenByDescending(i => i.Own).ThenByDescending(i => Gil(i.Item.Now)).ThenBy(i => i.Item.Now.Id)
            .Select(i => i.Item).ToList();
        Take(named, ref rest);
        return rest + kept;
    }

    private static long TakeDrops(Visit visit, List<Visit> chain, long excess)
    {
        var users = Saturating.Sum(visit.Booked.Where(i => i.IsUsers && i.Counted < 0).Select(i => Saturating.Neg(i.Counted)));
        Take(visit.Booked.Where(IsDrop), ref excess);
        var rest = Math.Max(0, excess - users);
        var kept = excess - rest;
        Take(chain.SelectMany(v => v.Booked).Where(IsDrop), ref rest);
        return rest + kept;
    }

    private static bool IsUnnamed(Item i) => i.CanChange && Gil(i.Now) > 0 && !IsHeard(i.Now)
        && (i.Now.Kind == LedgerKind.Adjustment || (i.Now.Kind == LedgerKind.Sale && i.Now.ItemId is null && i.Now.Components.Count == 0));

    private static bool IsDrop(Item i) => i.CanChange && i.Now.Kind == LedgerKind.Adjustment && Gil(i.Now) < 0;

    // One sale both computers booked: the user's wins, then the one the game announced, then the earlier one.
    private static void SameSale(IReadOnlyList<Item> own, IReadOnlyList<Item> earlier, ref long excess)
    {
        var free = earlier.Where(i => IsNamed(i.Now)).ToList();
        foreach (var sale in own.Where(i => IsNamed(i.Now)).ToList())
        {
            var other = free.Where(o => ItemsOf(o.Now) == ItemsOf(sale.Now) && !(o.Rank == sale.Rank && o.Rank > 0))
                .OrderBy(o => Saturating.Abs(Saturating.Sub(Gil(o.Now), Gil(sale.Now)))).ThenByDescending(o => o.Now.At).ThenBy(o => o.Now.Id)
                .FirstOrDefault();
            if (other is null || excess < Math.Min(Gil(other.Now), Gil(sale.Now)))
            {
                continue;
            }

            free.Remove(other);
            other.Matched = sale.Matched = true;
            var goes = other.Rank < sale.Rank ? other : sale;
            var by = Math.Min(excess, Gil(goes.Now));
            Lower(goes, by, keepItem: false);
            excess -= by;
        }
    }

    // A sale of several pieces or items the other computer booked apart: those pieces and their gil leave the larger sale.
    private static void SameSaleInAPart(IReadOnlyList<Item> larger, IReadOnlyList<Item> parts, ref long excess)
    {
        var free = parts.Where(i => IsNamed(i.Now) && i.Now.ItemId is not null && i.Now.Quantity > 0).ToList();
        foreach (var sale in larger.Where(i => i.CanChange && !IsHeard(i.Now)))
        {
            var room = excess;
            foreach (var part in free.OrderByDescending(p => p.Rank).ThenByDescending(p => p.Now.At).ThenBy(p => p.Now.Id).ToList())
            {
                if (Gil(part.Now) <= room && IsPart(part.Now, sale.Now))
                {
                    free.Remove(part);
                    part.Matched = true;
                    room -= Gil(part.Now);
                    Lower(sale, Gil(part.Now), keepItem: true, without: part.Now);
                }
            }

            excess = room;
        }
    }

    private static IReadOnlyList<ItemLine> Lines(LedgerEntry e) =>
        e.ItemId is { } id ? new[] { new ItemLine(id, e.Quality ?? Quality.Nq, e.Quantity) } : e.Components;

    // Whether the pieces of one sale are some, but not all, of another's, for less gil.
    private static bool IsPart(LedgerEntry part, LedgerEntry sale) =>
        IsNamed(sale) && Gil(part) < Gil(sale) && Lines(part)[0] is var piece
        && Lines(sale).Any(l => l.ItemId == piece.ItemId && l.Quality == piece.Quality && l.Quantity >= piece.Quantity)
        && (sale.ItemId is null || sale.Quantity > piece.Quantity);

    private static void Take(IEnumerable<Item> from, ref long excess)
    {
        foreach (var item in from.ToList())
        {
            if (excess <= 0)
            {
                return;
            }

            var by = Math.Min(excess, Saturating.Abs(Gil(item.Now)));
            Lower(item, by, keepItem: true);
            excess -= by;
        }
    }

    // A guessed handover the retainer's gil does not need. Where the other computer's entries tell where the player's gil went, the guess
    // was wrong and what is left of it is a sale; otherwise it goes back to the untracked change it was, but only as a whole. When most of
    // it is not needed (and no gil without an item is left to take instead) it goes back too: that is nearer the truth than keeping it, and
    // what the retainer's gil then lacks is made up by a later visit that counted it again, if there is one.
    private static void Guesses(IEnumerable<Item> from, ref long excess, bool mostly = false)
    {
        foreach (var item in from.Where(i => i.IsGuess).ToList())
        {
            var gil = Gil(item.Now);
            if (excess > 0 && item.PlayerExplained)
            {
                var by = Math.Min(excess, gil);
                TurnIntoSale(item, gil - by);
                excess -= by;
            }
            else if (excess >= (mostly ? gil - excess : gil))
            {
                var after = item.Verdict!.GilAfter;
                item.Now = item.Was! with
                {
                    GilDelta = after,
                    Reason = after == item.Was.GilDelta ? item.Was.Reason : Reduced(item.Was.GilDelta!.Value, after),
                };
                item.What = RetainerCorrection.NowUntracked;
                excess -= gil;
            }
        }
    }

    // A sale the game announced names no retainer; a visit that saw a rise and no listing go took it for its own. When the retainer's gil
    // does not need it, it was another's sale: it stands, and names no retainer again. That is so when a listing of just that item went at
    // another retainer then, or when the gil without an item (movable) cannot make up the excess.
    private void Release(IReadOnlyList<Item> from, ref long excess)
    {
        var movable = Saturating.Sum(from.Where(i => IsUnnamed(i) || i.IsGuess).Select(i => Gil(i.Now)));
        foreach (var item in from.Where(i => i.CanChange && !i.Matched && i.Now.Notes.Contains(LedgerNote.RetainerGilCounted) && Gil(i.Now) > 0).ToList())
        {
            if (Gil(item.Now) <= excess && (excess > movable || WentElsewhere(item.Now)))
            {
                excess -= Gil(item.Now);
                item.Now = item.Now with { Notes = item.Now.Notes.Where(n => n != LedgerNote.RetainerGilCounted).ToList(), Retainer = null };
                item.Released = true;
            }
        }
    }

    private bool WentElsewhere(LedgerEntry heard) => heard.ItemId is not null && heard.Quantity > 0 && _visits.Any(v =>
        heard.At > v.Since && heard.At <= v.Looks.Seen + Late
        && v.Booked.Any(b => !b.IsUsers && !IsHeard(b.Now) && b.Now.Retainer is { } r && !RetainerIdentity.Same(r.Name, r.Id, heard.Retainer!.Name, heard.Retainer.Id)
            && (ItemsOf(b.Now) == ItemsOf(heard) ? IsNamed(b.Now) : IsPart(heard, b.Now))));

    // A guessed handover whose player's side the other computer's entries explain, and which the retainer's gil does need: the retainer
    // earned it somewhere unseen.
    private void SettleGuesses()
    {
        foreach (var item in _items.Where(i => i.IsGuess && i.PlayerExplained))
        {
            TurnIntoSale(item, Gil(item.Now));
        }
    }

    private static void TurnIntoSale(Item item, long gil)
    {
        item.What = RetainerCorrection.NowSale;
        item.Now = gil == 0
            ? item.Now with { Deleted = true, Reason = SyncImportService.ExplainedReason }
            : item.Now with
            {
                Kind = LedgerKind.Sale, Venue = LedgerVenue.Retainer, GilDelta = gil, GilAt = null, Confidence = Confidence.Inferred,
                Notes = new[] { LedgerNote.UnseenPlay }, Reason = NowSaleReason,
            };
    }

    // ---- entries that name no retainer ----

    private void SettleLoose()
    {
        foreach (var loose in _items.Where(i => IsLoose(i.Now)).ToList())
        {
            var gil = Gil(loose.Now);
            var size = Saturating.Abs(gil);
            var at = loose.Now.At;
            var visits = _visits.Where(v => at > v.Since && at <= v.Looks.Seen + Late).OrderBy(v => v.Looks.Seen).ThenBy(v => v.Since).ToList();
            // Whichever computer's visit it is: a visit takes off the announced sales its own computer knows before it books anything.
            static IEnumerable<Item> Booked(IEnumerable<Visit> by) => by.SelectMany(v => v.Booked).Where(b => b.CanChange && !IsHeard(b.Now));
            var there = Booked(visits).ToList();

            if (loose.Now.Kind == LedgerKind.Sale && loose.Now.ItemId is not null)
            {
                var items = ItemsOf(loose.Now);
                if (there.Where(b => IsNamed(b.Now) && ItemsOf(b.Now) == items).MinBy(b => Saturating.Abs(Saturating.Sub(Gil(b.Now), gil))) is { } same)
                {
                    // Worked out as less than the game announced: the announced sale stands, without a place among the visit's gil.
                    var whole = Gil(same.Now) >= gil;
                    Mark(loose, LedgerNote.InventoryConfirmed, whole ? same.Start.Retainer : null);
                    Lower(same, whole ? gil : Gil(same.Now), keepItem: false);
                    continue;
                }

                if (loose.Now.Quantity > 0 && there.FirstOrDefault(b => IsPart(loose.Now, b.Now)) is { } larger)
                {
                    Mark(loose, LedgerNote.InventoryConfirmed, larger.Start.Retainer);
                    Lower(larger, gil, keepItem: true, without: loose.Now);
                    continue;
                }

                // OI-224: a stack that sold and was put up again smaller was worked out as fewer pieces for all of its gil.
                if (there.FirstOrDefault(b => b.Now.ItemId == loose.Now.ItemId && b.Now.Quality == loose.Now.Quality
                    && b.Now.Quantity < loose.Now.Quantity && Gil(b.Now) == gil) is { } relisted)
                {
                    Mark(loose, LedgerNote.InventoryConfirmed, relisted.Start.Retainer);
                    Lower(relisted, gil, keepItem: false);
                    continue;
                }
            }

            // Gil without an item can only be this sale's when no other visit accounts for its time. What that visit counted twice may
            // have been taken off it rather than off a visit it overlaps, whichever computer's; then the sale's gil is there.
            var holding = visits.Where(v => v.Holds(at, Late)).ToList();
            var linked = holding.SelectMany(v => v.All.Where(o => o != v && o.Chain == v.Chain));
            var unnamed = Booked(holding).Concat(Booked(linked)).Where(b => gil > 0 ? IsUnnamed(b) : IsDrop(b)).Where(b => Saturating.Abs(Gil(b.Now)) >= size).ToList();
            if ((unnamed.FirstOrDefault(b => Gil(b.Now) == gil) ?? unnamed.FirstOrDefault()) is { } unseen)
            {
                Mark(loose, loose.Now.Kind == LedgerKind.Sale ? LedgerNote.RetainerGilCounted : null, unseen.Start.Retainer);
                Lower(unseen, size, keepItem: true);
            }
        }

        SettleInside();
    }

    // OI-225 (2026-12-28, was: such a sale stayed counted twice): a visit that saw one item gone and did not know of another booked the
    // gil of both as the first one's. Only when it is just what its listings were listed for without the announced sales is that known.
    private void SettleInside()
    {
        foreach (var visit in _visits)
        {
            foreach (var sale in visit.Booked.Where(b => b.CanChange && !IsHeard(b.Now) && IsNamed(b.Now) && b.Now.Retainer?.Listed is not null).ToList())
            {
                var loose = _items.Where(i => IsLoose(i.Now) && i.Now.Kind == LedgerKind.Sale && visit.Holds(i.Now.At, Late)).ToList();
                var inside = RetainerSalePlausibility.Inside(
                    sale.Now.Retainer!.Listed!.Value, Saturating.SumInt(Lines(sale.Now).Select(l => l.Quantity)), Gil(sale.Now), loose.Select(i => Gil(i.Now)).ToList());
                foreach (var announced in inside.Select(i => loose[i]))
                {
                    Mark(announced, LedgerNote.RetainerGilCounted, sale.Start.Retainer);
                    Lower(sale, Gil(announced.Now), keepItem: true);
                }
            }
        }
    }

    private static void Mark(Item item, LedgerNote? note, RetainerStamp? stamp) => item.Now = item.Now with
    {
        Notes = note is { } n ? item.Now.Notes.Append(n).ToList() : item.Now.Notes, Retainer = stamp is null ? null : stamp with { Listed = null },
    };

    // ---- lowering ----

    // Takes gil off an entry; nothing left marks it deleted. A sale that keeps its item gets its unit price from what is left; one that
    // does not (the item's sale is another entry) becomes a sale with no item.
    private static void Lower(Item item, long by, bool keepItem, LedgerEntry? without = null)
    {
        var now = item.Now;
        var gil = Gil(now);
        var after = gil < 0 ? gil + by : gil - by;
        item.What ??= RetainerCorrection.Reduced;
        if (after == 0)
        {
            item.Now = now with { Deleted = true, Reason = SyncImportService.ExplainedReason };
            return;
        }

        now = now with { GilDelta = after, Reason = item.What == RetainerCorrection.NowSale ? now.Reason : Reduced(item.Start.GilDelta!.Value, after) };
        if (without is not null)
        {
            var lines = Lines(now).ToList();
            var piece = Lines(without)[0];
            var line = lines.First(l => l.ItemId == piece.ItemId && l.Quality == piece.Quality && l.Quantity >= piece.Quantity);
            lines.Remove(line);
            if (line.Quantity > piece.Quantity)
            {
                lines.Add(line with { Quantity = line.Quantity - piece.Quantity });
            }

            now = lines.Count == 1
                ? now with
                {
                    ItemId = lines[0].ItemId, Quality = lines[0].Quality, Quantity = lines[0].Quantity, Components = Array.Empty<ItemLine>(),
                    Notes = now.Notes.Where(n => n != LedgerNote.SoldTogether).ToList(),
                }
                : now with { Components = lines };
            // What the rest was listed for: known when the piece's own listed price is, which is its gil and its tax.
            if (now.Retainer is { Listed: { } listed } stamp)
            {
                var rest = without.Tax is { } tax ? Saturating.Sub(listed, Saturating.Add(Gil(without), tax)) : 0;
                now = now with { Retainer = stamp with { Listed = rest > 0 ? rest : null } };
            }

            keepItem = lines.Count > 0;
        }

        if (now.Kind == LedgerKind.Sale && IsNamed(now) && keepItem)
        {
            now = now with { UnitPrice = now.ItemId is not null && now.Quantity > 0 ? after / now.Quantity : null, Tax = null };
        }
        else if (now.Kind == LedgerKind.Sale)
        {
            now = now with
            {
                ItemId = null, Quality = null, Quantity = 0, UnitPrice = null, Tax = null, Components = Array.Empty<ItemLine>(),
                Notes = new[] { LedgerNote.UnseenPlay },
            };
        }

        item.Now = now;
    }

    private static string Reduced(long before, long after) =>
        SyncImportService.ReducedReasonPrefix + before.ToString(CultureInfo.InvariantCulture) + " to " + after.ToString(CultureInfo.InvariantCulture);

    private sealed class Item
    {
        private readonly long _booked;

        public Item(LedgerEntry start, bool isUsers, long booked, bool fromFile, bool onlyHere, LedgerEntry? was, AdjustmentVerdict? verdict)
        {
            (Start, Now, IsUsers, _booked, FromFile, OnlyHere, Was, Verdict) = (start, start, isUsers, booked, fromFile, onlyHere, was, verdict);
        }

        public LedgerEntry Start { get; }

        public LedgerEntry Now { get; set; }

        public bool IsUsers { get; }

        public bool FromFile { get; }

        public bool OnlyHere { get; }

        // For a guessed handover: the untracked change it was, and what the other computer's entries say about it.
        public LedgerEntry? Was { get; }

        public AdjustmentVerdict? Verdict { get; }

        public bool PlayerExplained => Verdict?.Outcome == AdjustmentOutcome.Deleted;

        public bool IsGuess => Was is not null && Now.Kind == LedgerKind.Transfer && !Now.Deleted && Gil(Now) > 0;

        public RetainerCorrection? What { get; set; }

        // Whether the other computer booked the same item's sale at this retainer.
        public bool Matched { get; set; }

        // An announced sale taken from the retainer it was wrongly counted for, so it is no part of that visit any more.
        public bool Released { get; set; }

        public bool CanChange => !IsUsers && !Now.Deleted;

        public int Rank => IsUsers ? 2 : IsHeard(Now) ? 1 : 0;

        // The retainer's gil the entry accounts for. A user's edit counts for at most what was booked, so raising an amount by hand never
        // takes gil off other entries.
        public long Counted
        {
            get
            {
                var gil = Gil(Now);
                return !IsUsers || gil == 0
                    ? gil
                    : (gil < 0) != (_booked < 0) ? 0 : Saturating.Abs(gil) < Saturating.Abs(_booked) ? gil : _booked;
            }
        }
    }

    private sealed class Visit
    {
        public Visit(DateTimeOffset since, RetainerLooks looks, List<Item> booked)
        {
            (Since, Looks, Booked) = (since, looks, booked);
        }

        public DateTimeOffset Since { get; }

        public RetainerLooks Looks { get; }

        // What the visit itself booked, and the transfers of either computer that lie in its time.
        public List<Item> Booked { get; }

        public List<Item> Moves { get; } = new();

        // The part of its time no earlier visit accounts for: what it had to book is what the gil changed by there.
        public IReadOnlyList<RetainerGap> Open { get; set; } = Array.Empty<RetainerGap>();

        // Whether an event lies in that part; one just after the visit's last look still does.
        public bool Holds(DateTimeOffset at, TimeSpan late) => Open.Any(gap => gap.Holds(at, Near, gap.To == Looks.Seen ? late : Near));

        // Every visit to the same retainer.
        public IReadOnlyList<Visit> All { get; set; } = Array.Empty<Visit>();

        // The number of the first visit it is linked to by visits that overlap.
        public int Chain { get; set; }

        // Gil booked beyond (or short of) what the retainer gained, where it could not be set right.
        public long Excess { get; set; }
    }
}
