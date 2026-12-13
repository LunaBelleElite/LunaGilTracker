using System.Globalization;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Review;
using LunaGilTracker.Core.Ledger.Views;

namespace LunaGilTracker.Core.Ledger.Accounting;

/// <summary>What kind of accounting problem was found.</summary>
public enum GilAccountingProblemKind
{
    /// <summary>Gil moved between two readings and the entries in between account for less of it (I1, conservation).</summary>
    Gap,

    /// <summary>The entries between two readings account for more gil than moved: something was counted twice or invented.</summary>
    Excess,

    /// <summary>A gil change entry with gil but no label at all.</summary>
    Unlabelled,

    /// <summary>An automatic entry whose gil could not be reconciled (unexplained, mismatched or never seen) that is not on the review list.</summary>
    NotListed,

    /// <summary>A gil change says it was labelled from a game message, but no unused message of that id was seen near it.</summary>
    MessageReused,

    /// <summary>Gil changes labelled from one message add up to another amount than the message's, with no mismatch note.</summary>
    MessageOverused,

    /// <summary>An entry books gil although no gil change was seen for it (I2): its amount came from the game's numbers only.</summary>
    UnobservedGil,
}

/// <summary>
/// A gil movement of the player's that is accounted for without an entry. Since 2026-12-12 (T2) the player's side of a
/// retainer transfer is a <see cref="LedgerKind.Transfer"/> entry and must not be passed here as well, or it counts twice;
/// a move is only for gil known to have moved with no entry at all (for example a ledger from before Transfer entries).
/// </summary>
/// <param name="At">When the player's gil moved.</param>
/// <param name="Delta">The signed change in the player's gil.</param>
public sealed record GilMove(DateTimeOffset At, long Delta);

/// <summary>A gil-naming game message as it was seen, for the message checks.</summary>
/// <param name="At">When it was logged.</param>
/// <param name="LogMessageId">The message id.</param>
/// <param name="Amount">The signed amount it named (gained above 0, spent below 0).</param>
public sealed record GilMessageSeen(DateTimeOffset At, uint LogMessageId, long Amount);

/// <summary>One accounting problem.</summary>
/// <param name="Kind">What is wrong.</param>
/// <param name="At">When (an entry's time, or the later reading of an interval).</param>
/// <param name="Amount">The gil involved: the unaccounted residual for a gap or excess, else the entry's or unit's gil.</param>
/// <param name="EntryId">The entry concerned, or null for an interval problem.</param>
/// <param name="LogMessageId">The message concerned, or null.</param>
/// <param name="Detail">A plain-language line for a log.</param>
public sealed record GilAccountingProblem(
    GilAccountingProblemKind Kind, DateTimeOffset At, long Amount, Guid? EntryId, uint? LogMessageId, string Detail);

/// <summary>What the accounting check found.</summary>
/// <param name="Problems">Every problem, intervals first, then entries in time order, then messages.</param>
public sealed record GilAccountingReport(IReadOnlyList<GilAccountingProblem> Problems)
{
    /// <summary>True when nothing is wrong.</summary>
    public bool Clean => Problems.Count == 0;
}

/// <summary>
/// The gil accounting invariants, checked over one character's ledger and the gil readings around it. Pure. The guarantee it
/// states: every gil the character's purse gained or lost between two readings is accounted for by exactly one entry (a
/// retainer transfer included, as a Transfer entry), every recorded change is labelled or listed for review, and no game
/// message explains more than once or more than it said.
/// </summary>
public static class GilAccounting
{
    /// <summary>
    /// Whether an entry moved the player's own gil. Not: anything on a retainer (a retainer's sale, untracked change), and a
    /// mannequin sale (its gil goes to the retainer and no player gil change is claimed for it; where it lands is unverified).
    /// Entries with no gil count for nothing either way. A Transfer entry (no venue) counts: its gil is the player's side of an
    /// entrust or withdrawal, while the retainer's sale it may carry away stays on the retainer, so nothing counts twice.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>True when its gil is the player's.</returns>
    public static bool IsPlayerSide(LedgerEntry entry) =>
        entry.GilDelta is not null
        && entry.Venue != LedgerVenue.Retainer
        && !(entry.Kind == LedgerKind.Sale && entry.Venue == LedgerVenue.Mannequin);

    /// <summary>
    /// Checks the invariants. Entries are judged by their current revision; deleted ones count for nothing. Readings are
    /// compared pairwise in time order, and an entry or move belongs to the interval that ends at or after it (after the
    /// earlier reading, up to and including the later one). An entry is placed by its balance time
    /// (<see cref="LedgerKinds.BalanceTime"/>): the time of the gil reading it claimed when it has one, so it lands in the
    /// interval of the reading that saw its gil; an entry with no reading time (no gil change seen, manual, or stored before
    /// the field) is placed by its own time, and one stamped a little before or after the gil really moved can land in the
    /// neighbouring interval.
    /// </summary>
    /// <param name="revisions">The character's ledger revisions.</param>
    /// <param name="readings">The character's gil readings (a login baseline counts as one); at least two to check balance.</param>
    /// <param name="moves">Player gil moves accounted for without an entry, or null for none. Never the Transfer entries' moves.</param>
    /// <param name="messages">The gil-naming messages seen, or null to skip the message checks.</param>
    /// <param name="window">How far a message may be from the changes it names; null for the default explain window.</param>
    /// <returns>The report.</returns>
    public static GilAccountingReport Check(
        IEnumerable<LedgerEntry> revisions, IReadOnlyList<GilSnapshot> readings, IEnumerable<GilMove>? moves = null,
        IEnumerable<GilMessageSeen>? messages = null, TimeSpan? window = null)
    {
        var entries = LedgerViews.Current(revisions).OrderBy(e => e.At).ThenBy(e => e.Id).ToList();
        var playerSide = entries.Where(IsPlayerSide).ToList();
        var moveList = (moves ?? Array.Empty<GilMove>()).ToList();
        var problems = new List<GilAccountingProblem>();

        CheckBalance(playerSide, readings, moveList, problems);
        CheckEntries(entries, problems);
        if (messages is not null)
        {
            CheckMessages(playerSide, messages.ToList(), window ?? LedgerSettings.Default.ExplainWindow, problems);
        }

        return new GilAccountingReport(problems);
    }

    // I1: between two readings, observed = entries + moves.
    private static void CheckBalance(List<LedgerEntry> entries, IReadOnlyList<GilSnapshot> readings, List<GilMove> moves, List<GilAccountingProblem> problems)
    {
        var ordered = readings.OrderBy(r => r.At).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            var from = ordered[i - 1];
            var to = ordered[i];
            var observed = Saturating.Sub(to.Gil, from.Gil);
            var accounted = Saturating.Add(
                // OI-74 (2026-12-12, was: e.At): judged by the reading time when the entry has one.
                Saturating.Sum(entries.Where(e => LedgerKinds.BalanceTime(e) > from.At && LedgerKinds.BalanceTime(e) <= to.At).Select(e => e.GilDelta!.Value)),
                Saturating.Sum(moves.Where(m => m.At > from.At && m.At <= to.At).Select(m => m.Delta)));
            var residual = Saturating.Sub(observed, accounted);
            if (residual == 0)
            {
                continue;
            }

            var excess = accounted != 0 && Math.Sign(accounted) != -Math.Sign(observed) && Saturating.Abs(accounted) > Saturating.Abs(observed);
            problems.Add(new GilAccountingProblem(
                excess ? GilAccountingProblemKind.Excess : GilAccountingProblemKind.Gap, to.At, residual, null, null,
                (excess ? "entries account for more gil than moved" : "gil moved that no entry accounts for")
                + " between " + from.At.ToString("O", CultureInfo.InvariantCulture) + " and " + to.At.ToString("O", CultureInfo.InvariantCulture)
                + ": seen " + observed.ToString(CultureInfo.InvariantCulture) + ", accounted " + accounted.ToString(CultureInfo.InvariantCulture)));
        }
    }

    private static void CheckEntries(List<LedgerEntry> entries, List<GilAccountingProblem> problems)
    {
        foreach (var e in entries.Where(e => e.GilDelta is { } g && g != 0))
        {
            var gil = e.GilDelta!.Value;
            if (e.Kind == LedgerKind.GilChange && e.Label is null)
            {
                problems.Add(new GilAccountingProblem(GilAccountingProblemKind.Unlabelled, e.At, gil, e.Id, e.LogMessageId, "a gil change with no label"));
            }

            if (!IsPlayerSide(e) || e.Source != LedgerSource.Auto)
            {
                continue;
            }

            var unseen = e.Notes.Contains(LedgerNote.NoGilSeen);
            if (unseen)
            {
                problems.Add(new GilAccountingProblem(GilAccountingProblemKind.UnobservedGil, e.At, gil, e.Id, e.LogMessageId,
                    "gil booked with no gil change seen for it"));
            }

            var unreconciled = unseen || e.Notes.Contains(LedgerNote.GilMismatch)
                || ((e.Label == GilLabel.Unexplained || e.Notes.Contains(LedgerNote.Unexplained)) && Saturating.Abs(gil) >= ReviewQueue.UnexplainedFloor);
            if (unreconciled && !ReviewQueue.NeedsLook(e))
            {
                problems.Add(new GilAccountingProblem(GilAccountingProblemKind.NotListed, e.At, gil, e.Id, e.LogMessageId,
                    "an unreconciled entry that is not on the review list"));
            }
        }
    }

    // Each message explains at most one unit (a gil change, or the changes grouped under it), and an unflagged unit says exactly
    // what its message said. Units that add up exactly are matched first, so two messages of one id do not get crossed.
    private static void CheckMessages(List<LedgerEntry> entries, List<GilMessageSeen> messages, TimeSpan window, List<GilAccountingProblem> problems)
    {
        var units = entries
            .Where(e => e.Kind == LedgerKind.GilChange && e.LabelBasis == LabelBasis.GameMessage && e.LogMessageId is not null)
            .GroupBy(e => (Key: e.GroupId ?? e.Id, Message: e.LogMessageId!.Value))
            .Select(g => new Unit(g.Key.Message, g.ToList()))
            .OrderBy(u => u.Members.Min(m => m.At))
            .ThenBy(u => u.Members[0].Id)
            .ToList();
        var free = messages.OrderBy(m => m.At).ToList();

        bool Near(Unit u, GilMessageSeen m) => m.LogMessageId == u.Message && u.Members.All(e => Math.Abs((e.At - m.At).Ticks) <= window.Ticks);

        var unmatched = new List<Unit>();
        foreach (var u in units)
        {
            var exact = free.FirstOrDefault(m => Near(u, m) && m.Amount == u.Gil);
            if (exact is not null)
            {
                free.Remove(exact);
                continue;
            }

            // A group can also be one change shared out across several messages of the same id: each member then has its own.
            var own = new List<GilMessageSeen>();
            foreach (var member in u.Members)
            {
                var single = new Unit(u.Message, new List<LedgerEntry> { member });
                var mine = free.FirstOrDefault(m => !own.Contains(m) && Near(single, m) && m.Amount == member.GilDelta);
                if (mine is not null)
                {
                    own.Add(mine);
                }
            }

            if (u.Members.Count > 1 && own.Count == u.Members.Count)
            {
                own.ForEach(m => free.Remove(m));
            }
            else
            {
                unmatched.Add(u);
            }
        }

        foreach (var u in unmatched)
        {
            var any = free.FirstOrDefault(m => Near(u, m));
            if (any is null)
            {
                problems.Add(new GilAccountingProblem(GilAccountingProblemKind.MessageReused, u.Members[0].At, u.Gil, u.Members[0].Id, u.Message,
                    "labelled from message " + u.Message.ToString(CultureInfo.InvariantCulture) + " but no unused message of that id was seen near it"));
                continue;
            }

            free.Remove(any);
            if (!u.Members.All(e => e.Notes.Contains(LedgerNote.GilMismatch)))
            {
                problems.Add(new GilAccountingProblem(GilAccountingProblemKind.MessageOverused, u.Members[0].At, u.Gil, u.Members[0].Id, u.Message,
                    "labelled from message " + u.Message.ToString(CultureInfo.InvariantCulture) + " for " + u.Gil.ToString(CultureInfo.InvariantCulture)
                    + " gil, but the message said " + any.Amount.ToString(CultureInfo.InvariantCulture) + ", with no mismatch note"));
            }
        }
    }

    private sealed record Unit(uint Message, List<LedgerEntry> Members)
    {
        public long Gil => Saturating.Sum(Members.Select(m => m.GilDelta!.Value));
    }
}
