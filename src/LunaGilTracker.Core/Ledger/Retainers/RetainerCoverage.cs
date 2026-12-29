using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Views;

namespace LunaGilTracker.Core.Ledger.Retainers;

/// <summary>A stretch of time no booked visit accounts for, with the retainer's gil at both ends.</summary>
/// <param name="From">Its start: a look at the retainer.</param>
/// <param name="FromGil">The gil at that look.</param>
/// <param name="To">Its end: a later look.</param>
/// <param name="ToGil">The gil at that look.</param>
internal sealed record RetainerGap(DateTimeOffset From, long FromGil, DateTimeOffset To, long ToGil)
{
    /// <summary>What the retainer's gil changed by.</summary>
    public long Change => Saturating.Sub(ToGil, FromGil);

    /// <summary>Whether an event lies in it. One just after a look still belongs to that look's visit, on either end.</summary>
    /// <param name="at">When it happened.</param>
    /// <param name="near">How close to a look counts as part of that visit.</param>
    /// <param name="late">How long after the end still counts.</param>
    /// <returns>True when it does.</returns>
    public bool Holds(DateTimeOffset at, TimeSpan near, TimeSpan late) => at > From + near && at <= To + late;
}

/// <summary>
/// Which stretches of one retainer's time the visits in a ledger account for (2026-12-28). Two computers that each visit a retainer
/// book overlapping stretches; what a visit has to book is only what lies outside the others'. A visit that booked nothing leaves no
/// trace, so its time counts as open until another visit covers it.
/// </summary>
internal sealed class RetainerCoverage
{
    private readonly TimeSpan _near;
    private readonly List<RetainerGap> _covered = new();

    /// <summary>Creates an empty one.</summary>
    /// <param name="near">Stretches shorter than this are the same look.</param>
    public RetainerCoverage(TimeSpan near) => _near = near;

    /// <summary>Notes that a visit accounts for a stretch.</summary>
    /// <param name="since">The look the visit measured from.</param>
    /// <param name="looks">The gil then, and the visit's last look.</param>
    public void Add(DateTimeOffset since, RetainerLooks looks) => _covered.Add(new RetainerGap(since, looks.SinceGil, looks.Seen, looks.SeenGil));

    /// <summary>The parts of a stretch no noted visit accounts for, oldest first.</summary>
    /// <param name="stretch">The stretch.</param>
    /// <returns>The open parts; empty when all of it is covered.</returns>
    public IReadOnlyList<RetainerGap> Open(RetainerGap stretch)
    {
        var open = new List<RetainerGap>();
        var (at, gil) = (stretch.From, stretch.FromGil);
        foreach (var visit in _covered.Where(c => c.To > stretch.From && c.From < stretch.To).OrderBy(c => c.From).ThenBy(c => c.To))
        {
            if (visit.From > at + _near)
            {
                open.Add(new RetainerGap(at, gil, visit.From, visit.FromGil));
            }

            if (visit.To > at)
            {
                (at, gil) = (visit.To, visit.ToGil);
            }
        }

        if (stretch.To > at + _near)
        {
            open.Add(new RetainerGap(at, gil, stretch.To, stretch.ToGil));
        }

        return open;
    }
}
