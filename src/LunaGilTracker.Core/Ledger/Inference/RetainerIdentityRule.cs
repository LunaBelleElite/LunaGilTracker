using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Inference;

/// <summary>One retainer as the game's retainer list reports it, copied into plain values.</summary>
/// <param name="Id">The retainer's game id (0 for an empty slot).</param>
/// <param name="Name">The retainer's name, or null when blank.</param>
/// <param name="Gil">The gil the list says the retainer holds.</param>
/// <param name="MarketItemCount">How many market listings the list says the retainer has.</param>
public sealed record RetainerRosterRow(ulong Id, string? Name, uint Gil, byte MarketItemCount);

/// <summary>Everything one identity read returned: the selected retainer, the whole list, and whether the read threw.</summary>
/// <param name="Active">The retainer the game reports as selected, or null when there is none (or its id is 0).</param>
/// <param name="Roster">Every retainer in the list (empty slots included or not; a zero id is never chosen).</param>
/// <param name="Failed">True when the read threw; <paramref name="Active"/> is then null.</param>
/// <param name="Prices">The retainer market's listed unit prices by slot, read in the same moment (fix stack 2b, 2026-12-12), or
/// null when they were not read. A zero price means not read.</param>
public sealed record RetainerIdentityRead(
    RetainerRosterRow? Active, IReadOnlyList<RetainerRosterRow> Roster, bool Failed, IReadOnlyDictionary<uint, long>? Prices = null);

/// <summary>Where a look's identity came from.</summary>
public enum RetainerIdentityVia
{
    /// <summary>No identity: the look is nameless.</summary>
    None,

    /// <summary>The selected retainer, checked against what the look saw.</summary>
    Active,

    /// <summary>The one retainer in the list whose gil and listing count equal what the look saw.</summary>
    Roster,
}

/// <summary>Whether the selected retainer was checked against what the look saw.</summary>
public enum RetainerIdentityCheck
{
    /// <summary>There was no selected retainer to check, or the look's gil was not read.</summary>
    NotApplicable,

    /// <summary>The selected retainer's gil and listing count equal what the look saw.</summary>
    Validated,

    /// <summary>They differ: the list may lag the look, or the selection may be the previous retainer. Diagnostic only.</summary>
    Stale,
}

/// <summary>The identity chosen for one look, or a request to read again on a later frame.</summary>
/// <param name="Name">The retainer's name, or null.</param>
/// <param name="Id">The retainer's id, or null.</param>
/// <param name="Via">Where the identity came from.</param>
/// <param name="Check">Whether the selected retainer was checked, and how it came out.</param>
/// <param name="Wait">True when nothing is decided yet: read again on a later frame.</param>
public sealed record RetainerIdentityChoice(string? Name, ulong? Id, RetainerIdentityVia Via, RetainerIdentityCheck Check, bool Wait);

/// <summary>
/// Decides which retainer a look belongs to: the selected retainer when there is one (its gil and listing count are compared
/// with the look for the diagnostic flag only), otherwise, after waiting, the one listed retainer that fits, otherwise none.
/// Pure: plain values in, a choice out.
/// </summary>
public static class RetainerIdentityRule
{
    /// <summary>How long a look waits for a selected retainer before the list fallback is tried.</summary>
    public static readonly TimeSpan RetryFor = TimeSpan.FromSeconds(1);

    /// <summary>Chooses the identity for one look.</summary>
    /// <param name="active">The selected retainer, or null.</param>
    /// <param name="roster">The retainer list (may be null or empty).</param>
    /// <param name="observedGil">The retainer gil the look saw, or null when not read.</param>
    /// <param name="observedListings">How many market listings the look saw.</param>
    /// <param name="mayWait">True while the look may still wait for a selected retainer to appear.</param>
    /// <returns>The choice.</returns>
    public static RetainerIdentityChoice Choose(
        RetainerRosterRow? active, IReadOnlyList<RetainerRosterRow>? roster, long? observedGil, int observedListings, bool mayWait)
    {
        if (active is not null && active.Id != 0)
        {
            // Dispatcher ruling (2026-12-12, was: a mismatch or an unread gil gave a nameless look): the selection is always
            // the identity, because names read correctly in the field and the list's gil and listing count may lag the
            // containers. The comparison only sets the diagnostic flag; an unread gil cannot be compared (not applicable).
            var check = observedGil is not { } gil
                ? RetainerIdentityCheck.NotApplicable
                : gil == active.Gil && active.MarketItemCount == observedListings ? RetainerIdentityCheck.Validated : RetainerIdentityCheck.Stale;
            return new RetainerIdentityChoice(NameOf(active), active.Id, RetainerIdentityVia.Active, check, false);
        }

        if (mayWait)
        {
            return new RetainerIdentityChoice(null, null, RetainerIdentityVia.None, RetainerIdentityCheck.NotApplicable, true);
        }

        // Nothing selected after waiting: the one listed retainer whose gil (above zero, which many retainers share) and
        // listing count equal the look's. None or several means no identity.
        RetainerRosterRow? only = null;
        var found = 0;
        if (observedGil is { } seen && seen > 0)
        {
            foreach (var row in roster ?? Array.Empty<RetainerRosterRow>())
            {
                if (row is not null && row.Id != 0 && row.Gil == seen && row.MarketItemCount == observedListings)
                {
                    only = row;
                    found++;
                }
            }
        }

        return found == 1 && only is not null
            ? new RetainerIdentityChoice(NameOf(only), only.Id, RetainerIdentityVia.Roster, RetainerIdentityCheck.NotApplicable, false)
            : new RetainerIdentityChoice(null, null, RetainerIdentityVia.None, RetainerIdentityCheck.NotApplicable, false);
    }

    private static string? NameOf(RetainerRosterRow row) => string.IsNullOrWhiteSpace(row.Name) ? null : row.Name;
}

/// <summary>One look whose identity has been decided, ready to be passed on, with what the diagnostic line reports.</summary>
/// <param name="Observation">The look, carrying the chosen identity and its original time.</param>
/// <param name="Choice">The identity choice.</param>
/// <param name="Retried">How many extra reads it took before the choice was made.</param>
/// <param name="ReadFailed">True when the deciding read threw.</param>
public sealed record RetainerLookDecision(RetainerObservation Observation, RetainerIdentityChoice Choice, int Retried, bool ReadFailed);

/// <summary>
/// Holds looks whose retainer is not known yet and decides them in arrival order: a look waits (at most
/// <see cref="RetainerIdentityRule.RetryFor"/> after it was seen) only while no retainer is selected, and a later look never
/// overtakes an earlier one, so a visit never loses or reorders a look. Not thread-safe: the caller uses one thread.
/// </summary>
public sealed class RetainerLookQueue
{
    private static readonly RetainerIdentityRead FailedRead = new(null, Array.Empty<RetainerRosterRow>(), true);

    private readonly Func<RetainerIdentityRead> _read;
    private readonly Queue<Waiting> _waiting = new();

    /// <summary>Creates the queue.</summary>
    /// <param name="read">Reads the selected retainer and the list; may throw (treated as a failed read).</param>
    public RetainerLookQueue(Func<RetainerIdentityRead> read) => _read = read;

    /// <summary>How many looks are waiting.</summary>
    public int Pending => _waiting.Count;

    /// <summary>Adds a look and decides every look that can be decided now (this look's own wait starts at <paramref name="at"/>).</summary>
    /// <param name="gil">The retainer gil seen, or null.</param>
    /// <param name="listings">The listings seen.</param>
    /// <param name="at">When the look was seen (also the start of its wait).</param>
    /// <returns>The looks decided, oldest first.</returns>
    public IReadOnlyList<RetainerLookDecision> Add(long? gil, IReadOnlyList<MarketSlot> listings, DateTimeOffset at)
    {
        _waiting.Enqueue(new Waiting(gil, listings, at));
        return Decide(at, final: false);
    }

    /// <summary>Decides every waiting look that can be decided at <paramref name="now"/>.</summary>
    /// <param name="now">The current time.</param>
    /// <returns>The looks decided, oldest first.</returns>
    public IReadOnlyList<RetainerLookDecision> Tick(DateTimeOffset now) => Decide(now, final: false);

    /// <summary>Decides every waiting look now, without waiting any longer (the visit is closing).</summary>
    /// <param name="now">The current time.</param>
    /// <returns>The looks decided, oldest first.</returns>
    public IReadOnlyList<RetainerLookDecision> Flush(DateTimeOffset now) => Decide(now, final: true);

    // Oldest first; stops at the first look that must keep waiting, so a later look never overtakes it.
    private IReadOnlyList<RetainerLookDecision> Decide(DateTimeOffset now, bool final)
    {
        if (_waiting.Count == 0)
        {
            return Array.Empty<RetainerLookDecision>();
        }

        var decided = new List<RetainerLookDecision>();
        while (_waiting.Count > 0)
        {
            var look = _waiting.Peek();
            RetainerIdentityRead read;
            try
            {
                read = _read() ?? FailedRead;
            }
            catch
            {
                read = FailedRead;
            }

            look.Reads++;
            var mayWait = !final && now - look.At < RetainerIdentityRule.RetryFor;
            var choice = RetainerIdentityRule.Choose(read.Active, read.Roster, look.Gil, look.Listings.Count, mayWait);
            if (choice.Wait)
            {
                break;
            }

            _waiting.Dequeue();
            // Fix stack 2b (2026-12-12): the listing prices come from the same read that decided the look, so they are read
            // once the retainer is known, not when the inventory event fired; only listed slots with a price above zero are kept.
            var prices = RetainerSalePlausibility.ForListings(read.Prices, look.Listings);
            decided.Add(new RetainerLookDecision(
                new RetainerObservation(look.Gil, look.Listings, look.At, choice.Name, choice.Id, prices), choice, look.Reads - 1, read.Failed));
        }

        return decided;
    }

    private sealed class Waiting(long? gil, IReadOnlyList<MarketSlot> listings, DateTimeOffset at)
    {
        public long? Gil { get; } = gil;

        public IReadOnlyList<MarketSlot> Listings { get; } = listings;

        public DateTimeOffset At { get; } = at;

        public int Reads { get; set; }
    }
}
