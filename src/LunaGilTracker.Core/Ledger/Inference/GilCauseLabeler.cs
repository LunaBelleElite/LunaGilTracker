using System.Globalization;
using LunaGilTracker.Core.Ledger.Accounting;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Views;

namespace LunaGilTracker.Core.Ledger.Inference;

/// <summary>How a gil change was labelled.</summary>
/// <param name="Label">What the change was for.</param>
/// <param name="Basis">Why; null when the label is Unexplained.</param>
/// <param name="LogMessageId">The message that named the cause, or null.</param>
/// <param name="Confidence">Solid, or Inferred for a guess or an unverified row.</param>
/// <param name="Notes">Caveats for the entry.</param>
public sealed record GilLabelDecision(
    GilLabel Label, LabelBasis? Basis, uint? LogMessageId, Confidence Confidence, IReadOnlyList<LedgerNote> Notes)
{
    /// <summary>
    /// Other pending changes the same message also names (its amount is the sum of this change and these), so each is
    /// recorded with this decision and its own amount. Empty for a change labelled on its own.
    /// </summary>
    public IReadOnlyList<PendingGilChange> Group { get; init; } = Array.Empty<PendingGilChange>();

    /// <summary>
    /// When this change is the sum of several messages, one part per message (amounts adding up to the change), each
    /// recorded as its own entry; the decision's own label and id are then those of the first part. Empty otherwise.
    /// </summary>
    public IReadOnlyList<GilLabelSplit> Splits { get; init; } = Array.Empty<GilLabelSplit>();

    /// <summary>A plain-language reason for the entries (how a change and its messages were matched), or null.</summary>
    public string? Reason { get; init; }
}

/// <summary>One message's share of a gil change that several messages named together.</summary>
/// <param name="Delta">The signed share: the message's own amount.</param>
/// <param name="Label">What the share was for.</param>
/// <param name="LogMessageId">The message.</param>
/// <param name="Confidence">Solid only for a verified row.</param>
/// <param name="Notes">Caveats for the share's entry.</param>
public sealed record GilLabelSplit(long Delta, GilLabel Label, uint LogMessageId, Confidence Confidence, IReadOnlyList<LedgerNote> Notes);

/// <summary>
/// Labels a gil change nothing claimed, from held game messages and context flags: a message that names the cause,
/// else a single context flag as a guess, else Unexplained. Amounts always come from the gil change itself, so a
/// message that matches no change records nothing.
/// </summary>
public sealed class GilCauseLabeler
{
    private static readonly GilContext[] Flags =
    {
        GilContext.BetweenAreas, GilContext.ChocoboTaxi, GilContext.MeldingMateria,
        GilContext.HousingFunctions, GilContext.SummoningBell,
    };

    private readonly Func<LedgerSettings> _settings;
    private readonly List<MappedGilCause> _messages = new();
    private readonly Dictionary<GilContext, List<Span>> _spans = new();

    /// <summary>Creates a labeler.</summary>
    /// <param name="settings">Supplies the current settings.</param>
    public GilCauseLabeler(Func<LedgerSettings> settings)
    {
        _settings = settings;
        foreach (var flag in Flags)
        {
            _spans[flag] = new List<Span>();
        }
    }

    /// <summary>Holds a mapped message so a gil change can be labelled from it.</summary>
    /// <param name="cause">The mapped message.</param>
    /// <returns>True when the message can label a gil change and is now held.</returns>
    public bool AddMessage(MappedGilCause cause)
    {
        if (cause.Amount is null || !LabelsGilChanges(cause.Row.Cause))
        {
            return false;
        }

        _messages.Add(cause);
        Version++;
        return true;
    }

    /// <summary>Records a context flag changing. Setting a flag already set, or clearing one not set, changes nothing.</summary>
    /// <param name="flag">Which flag (each set bit counts separately).</param>
    /// <param name="value">Its new value.</param>
    /// <param name="at">When.</param>
    public void ContextChanged(GilContext flag, bool value, DateTimeOffset at)
    {
        foreach (var f in Flags)
        {
            if ((flag & f) == 0)
            {
                continue;
            }

            var list = _spans[f];
            var open = list.Count > 0 && list[^1].End is null;
            if (value && !open)
            {
                list.Add(new Span(at, null));
            }
            else if (!value && open)
            {
                list[^1] = list[^1] with { End = at };
            }
        }
    }

    /// <summary>
    /// Labels one gil change that nothing claimed. A message that names the change is consumed; one that matches
    /// nothing records nothing.
    /// </summary>
    /// <param name="delta">The change.</param>
    /// <param name="others">The other unclaimed changes still pending, so an inexact message match never takes
    /// the message from a change that equals its amount.</param>
    /// <returns>The label, or null when nothing should be recorded (an unexplained or probable change with
    /// <see cref="LedgerSettings.RecordUnexplainedGilChanges"/> off).</returns>
    public GilLabelDecision? Label(PendingGilChange delta, IReadOnlyList<PendingGilChange> others) => Label(delta, others, others);

    /// <summary>
    /// Labels one gil change that nothing claimed, as <see cref="Label(PendingGilChange, IReadOnlyList{PendingGilChange})"/>,
    /// and also matches amounts that only add up together (2026-12-12): a message whose amount is the sum of this change and
    /// other pending ones labels them all (<see cref="GilLabelDecision.Group"/>), and a change that is the sum of two to four
    /// held messages is shared out across them (<see cref="GilLabelDecision.Splits"/>). Each message is consumed once.
    /// </summary>
    /// <param name="delta">The change.</param>
    /// <param name="others">Every other unclaimed change still pending.</param>
    /// <param name="groupable">The pending changes that may be labelled now together with this one (those not held for
    /// other unresolved work).</param>
    /// <returns>The label, or null when nothing should be recorded.</returns>
    public GilLabelDecision? Label(PendingGilChange delta, IReadOnlyList<PendingGilChange> others, IReadOnlyList<PendingGilChange> groupable)
    {
        var settings = _settings();

        if (settings.LabelFromGameMessages)
        {
            var fromMessage = LabelFromMessage(delta, others, groupable, settings.ExplainWindow);
            if (fromMessage is not null)
            {
                return fromMessage;
            }
        }

        if (settings.LabelFromContext)
        {
            var active = Flags.Where(f => ActiveWithin(f, delta.At, settings.ExplainWindow)).ToList();
            if (active.Count == 1)
            {
                return settings.RecordUnexplainedGilChanges
                    ? new GilLabelDecision(
                        LabelOf(active[0]), LabelBasis.Context, null, Confidence.Inferred,
                        new[] { LedgerNote.ProbableCause })
                    : null;
            }
        }

        return settings.RecordUnexplainedGilChanges
            ? new GilLabelDecision(
                GilLabel.Unexplained, null, null, Confidence.Solid, new[] { LedgerNote.Unexplained })
            : null;
    }

    /// <summary>
    /// Whether a held message would label a change of exactly this amount at this time (late gil, 2026-12-13): labelling from
    /// messages is on, and a held message of the same sign and exactly that amount, or the two messages of a trade that gave and
    /// received gil whose difference is that amount (2026-12-28), lie within the explain window. Reads only.
    /// </summary>
    /// <param name="signedAmount">The signed amount of the change.</param>
    /// <param name="at">When the change was seen.</param>
    /// <returns>True when such a message is held.</returns>
    public bool NamesExactly(long signedAmount, DateTimeOffset at)
    {
        var settings = _settings();
        var sign = Math.Sign(signedAmount);
        var amount = Saturating.Abs(signedAmount);
        if (!settings.LabelFromGameMessages || sign == 0)
        {
            return false;
        }

        var near = _messages.Where(m => Math.Abs((m.At - at).Ticks) <= settings.ExplainWindow.Ticks).ToList();
        return near.Any(m => m.Row.Sign == sign && m.Amount == amount)
            || near.Where(g => g.Row.Cause == GilCause.HandOver)
                .Any(g => near.Any(r => r.Row.Cause == GilCause.Receive && r.Amount!.Value - g.Amount!.Value == signedAmount));
    }

    /// <summary>
    /// Counts every change to the held messages (late gil, 2026-12-13): a late settlement that found nothing for a gil change
    /// searches it again only once this, or anything else it asked, has moved on. Only ever grows.
    /// </summary>
    public long Version { get; private set; }

    /// <summary>Forgets messages and context that ended before a time (a flag still raised is kept).</summary>
    /// <param name="keepFrom">Anything entirely before this is dropped.</param>
    public void Prune(DateTimeOffset keepFrom)
    {
        if (_messages.RemoveAll(m => m.At < keepFrom) > 0)
        {
            Version++;
        }

        foreach (var list in _spans.Values)
        {
            list.RemoveAll(s => s.End is { } end && end < keepFrom);
        }
    }

    /// <summary>Forgets everything.</summary>
    public void Reset()
    {
        _messages.Clear();
        Version++;
        foreach (var list in _spans.Values)
        {
            list.Clear();
        }
    }

    private GilLabelDecision? LabelFromMessage(
        PendingGilChange delta, IReadOnlyList<PendingGilChange> others, IReadOnlyList<PendingGilChange> groupable, TimeSpan window)
    {
        var sign = Math.Sign(delta.Delta);
        var candidates = _messages
            .Where(m => m.Row.Sign == sign && Math.Abs((m.At - delta.At).Ticks) <= window.Ticks)
            .ToList();

        var exact = Nearest(candidates.Where(m => m.Amount == Saturating.Abs(delta.Delta)), delta.At);
        if (exact is not null)
        {
            return Consume(exact, delta, mismatch: false);
        }

        var trade = TwoWayTrade(delta, others, window);
        if (trade is not null)
        {
            return trade;
        }

        // 2026-12-12 (the split leve payout): amounts that only add up together. Before this, one message for two readings
        // labelled the first with GilMismatch and left the second Unexplained, and two messages for one reading kept one.
        var reserved = Reserve(others, sign, window);
        var together = Gather(delta, others, groupable, candidates, reserved, sign, window)
            ?? Share(delta, candidates, reserved);
        if (together is not null)
        {
            return together;
        }

        // Medium rows may fire without gil moving, so they claim only an exact amount.
        var near = Nearest(
            candidates.Where(m => m.Row.Strength == CauseStrength.High
                && !others.Any(o => Math.Sign(o.Delta) == sign
                    && Saturating.Abs(o.Delta) == m.Amount
                    && Math.Abs((o.At - m.At).Ticks) <= window.Ticks)),
            delta.At);
        return near is null ? null : Consume(near, delta, mismatch: true);
    }

    private GilLabelDecision Consume(MappedGilCause message, PendingGilChange delta, bool mismatch)
    {
        _messages.Remove(message);
        Version++;

        var label = LabelOf(message.Row.Cause, () => ActiveWithin(GilContext.BetweenAreas, delta.At, _settings().ExplainWindow));
        return new GilLabelDecision(
            label, LabelBasis.GameMessage, message.Row.LogMessageId,
            message.Row.Verified ? Confidence.Solid : Confidence.Inferred, NotesFor(message, mismatch));
    }

    private static List<LedgerNote> NotesFor(MappedGilCause message, bool mismatch)
    {
        var notes = new List<LedgerNote> { LedgerNote.FromGameMessage };
        if (mismatch)
        {
            notes.Add(LedgerNote.GilMismatch);
        }

        if (!message.Row.Verified)
        {
            notes.Add(LedgerNote.UnverifiedMessage);
        }

        return notes;
    }

    // Messages that exactly match another pending change belong to it: one message per such change, nearest first. The
    // changes that got one are left out of any group too, so a sum never takes a change from its own exact message.
    private (HashSet<MappedGilCause> Messages, HashSet<Guid> Changes) Reserve(IReadOnlyList<PendingGilChange> others, int sign, TimeSpan window)
    {
        var messages = new HashSet<MappedGilCause>(ReferenceEqualityComparer.Instance);
        var changes = new HashSet<Guid>();
        foreach (var o in others.Where(o => Math.Sign(o.Delta) == sign).OrderBy(o => o.At))
        {
            var own = Nearest(
                _messages.Where(m => m.Row.Sign == sign && m.Amount == Saturating.Abs(o.Delta) && !messages.Contains(m)
                    && Math.Abs((m.At - o.At).Ticks) <= window.Ticks),
                o.At);
            if (own is not null)
            {
                messages.Add(own);
                changes.Add(o.Id);
            }
        }

        return (messages, changes);
    }

    // 2026-12-28: a trade that gives and receives gil prints both messages but moves the purse once, by received minus given
    // (either sign). The pair is shared out as two Trade parts.
    private GilLabelDecision? TwoWayTrade(PendingGilChange delta, IReadOnlyList<PendingGilChange> others, TimeSpan window)
    {
        var taken = Reserve(others, -1, window).Messages;
        taken.UnionWith(Reserve(others, 1, window).Messages);
        var near = _messages
            .Where(m => !taken.Contains(m) && Math.Abs((m.At - delta.At).Ticks) <= window.Ticks)
            .OrderBy(m => Math.Abs((m.At - delta.At).Ticks)).ThenBy(m => m.At)
            .ToList();
        var (gave, got) = (
            from g in near
            where g.Row.Cause == GilCause.HandOver
            from r in near
            where r.Row.Cause == GilCause.Receive && r.Amount!.Value - g.Amount!.Value == delta.Delta
            select (g, r)).FirstOrDefault();
        if (gave is null)
        {
            return null;
        }

        var splits = new List<GilLabelSplit>();
        foreach (var m in new[] { gave, got })
        {
            var part = Consume(m, delta, mismatch: false);
            splits.Add(new GilLabelSplit(m.Row.Sign * m.Amount!.Value, part.Label, m.Row.LogMessageId, part.Confidence, part.Notes));
        }

        var first = splits[0];
        return new GilLabelDecision(first.Label, LabelBasis.GameMessage, first.LogMessageId, first.Confidence, first.Notes)
        {
            Splits = splits,
            Reason = string.Create(CultureInfo.InvariantCulture,
                $"Trade that gave {gave.Amount!.Value:N0} and received {got.Amount!.Value:N0} gil, seen as one change of {Signed(delta.Delta)}"),
        };
    }

    // One message for several changes: its amount is this change plus some other pending ones of the same sign within its
    // window. All of them take the message's label, each keeping its own amount.
    private GilLabelDecision? Gather(
        PendingGilChange delta, IReadOnlyList<PendingGilChange> others, IReadOnlyList<PendingGilChange> groupable,
        List<MappedGilCause> candidates, (HashSet<MappedGilCause> Messages, HashSet<Guid> Changes) reserved, int sign, TimeSpan window)
    {
        var own = Saturating.Abs(delta.Delta);
        foreach (var m in candidates.Where(m => m.Amount > own && !reserved.Messages.Contains(m))
            .OrderBy(m => Math.Abs((m.At - delta.At).Ticks)).ThenBy(m => m.At))
        {
            var pool = groupable
                .Where(o => o.Id != delta.Id && Math.Sign(o.Delta) == sign && !reserved.Changes.Contains(o.Id)
                    && others.Any(x => x.Id == o.Id) && Math.Abs((o.At - m.At).Ticks) <= window.Ticks)
                .OrderBy(o => Math.Abs((o.At - m.At).Ticks)).ThenBy(o => o.At)
                .Take(GilSums.MaxPool)
                .ToList();
            var pick = GilSums.Find(pool.Select(o => Saturating.Abs(o.Delta)).ToList(), m.Amount!.Value - own, 1, GilSums.MaxPool);
            if (pick is null)
            {
                continue;
            }

            var members = pick.Select(i => pool[i]).ToList();
            return Consume(m, delta, mismatch: false) with
            {
                Group = members,
                Reason = "Part of " + Signed(sign * m.Amount.Value) + " gil named by one game message ("
                    + (members.Count + 1).ToString(CultureInfo.InvariantCulture) + " gil changes)",
            };
        }

        return null;
    }

    // Several messages for one change: two to four held messages whose amounts add up to it exactly. The change is shared
    // out, one part per message, each with that message's own amount, label and id.
    private GilLabelDecision? Share(PendingGilChange delta, List<MappedGilCause> candidates, (HashSet<MappedGilCause> Messages, HashSet<Guid> Changes) reserved)
    {
        var pool = candidates.Where(m => !reserved.Messages.Contains(m))
            .OrderBy(m => Math.Abs((m.At - delta.At).Ticks)).ThenBy(m => m.At)
            .Take(GilSums.MaxPool)
            .ToList();
        var pick = GilSums.Find(pool.Select(m => m.Amount!.Value).ToList(), Saturating.Abs(delta.Delta), 2, 4);
        if (pick is null)
        {
            return null;
        }

        var sign = Math.Sign(delta.Delta);
        var splits = new List<GilLabelSplit>();
        foreach (var m in pick.Select(i => pool[i]))
        {
            var part = Consume(m, delta, mismatch: false);
            splits.Add(new GilLabelSplit(sign * m.Amount!.Value, part.Label, m.Row.LogMessageId, part.Confidence, part.Notes));
        }

        var first = splits[0];
        return new GilLabelDecision(first.Label, LabelBasis.GameMessage, first.LogMessageId, first.Confidence, first.Notes)
        {
            Splits = splits,
            Reason = "Part of " + Signed(delta.Delta) + " gil seen as one change, named by "
                + splits.Count.ToString(CultureInfo.InvariantCulture) + " game messages",
        };
    }

    private static string Signed(long amount) =>
        (amount > 0 ? "+" : string.Empty) + amount.ToString("N0", CultureInfo.InvariantCulture);

    private static MappedGilCause? Nearest(IEnumerable<MappedGilCause> messages, DateTimeOffset at) =>
        messages.OrderBy(m => Math.Abs((m.At - at).Ticks)).ThenBy(m => m.At).FirstOrDefault();

    private bool ActiveWithin(GilContext flag, DateTimeOffset at, TimeSpan window)
    {
        var from = at - window;
        var to = at + window;
        return _spans[flag].Any(s => s.Start <= to && (s.End is null || s.End >= from));
    }

    private static bool LabelsGilChanges(GilCause cause) => cause is
        GilCause.SpentGeneric or GilCause.Repair or GilCause.RepairIncome or GilCause.Reward or GilCause.DutyReward
        or GilCause.Mail or GilCause.MailAttach or GilCause.MailRecover or GilCause.CompanyChestIn
        or GilCause.CompanyChestOut or GilCause.HandOver or GilCause.Receive;

    private static GilLabel LabelOf(GilCause cause, Func<bool> betweenAreas) => cause switch
    {
        GilCause.SpentGeneric => betweenAreas() ? GilLabel.Teleport : GilLabel.Other,
        GilCause.Repair or GilCause.RepairIncome => GilLabel.Repair,
        GilCause.Reward or GilCause.DutyReward => GilLabel.Reward,
        GilCause.Mail or GilCause.MailAttach or GilCause.MailRecover => GilLabel.Mail,
        GilCause.CompanyChestIn or GilCause.CompanyChestOut => GilLabel.CompanyChest,
        GilCause.HandOver or GilCause.Receive => GilLabel.Trade,
        _ => GilLabel.Other,
    };

    private static GilLabel LabelOf(GilContext flag) => flag switch
    {
        GilContext.BetweenAreas => GilLabel.Teleport,
        GilContext.ChocoboTaxi => GilLabel.ChocoboTaxi,
        GilContext.MeldingMateria => GilLabel.Materia,
        GilContext.HousingFunctions => GilLabel.Housing,
        _ => GilLabel.Retainer,
    };

    private readonly record struct Span(DateTimeOffset Start, DateTimeOffset? End);
}
