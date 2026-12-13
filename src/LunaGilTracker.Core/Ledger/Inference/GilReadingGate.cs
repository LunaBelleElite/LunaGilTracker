namespace LunaGilTracker.Core.Ledger.Inference;

/// <summary>A gil reading to pass on to the ledger.</summary>
/// <param name="Gil">The gil.</param>
/// <param name="At">When the reading was taken; for a held 0, when it was first seen.</param>
public sealed record GilReport(long Gil, DateTimeOffset At);

/// <summary>
/// Decides which of the gil readings the watcher takes are passed on. A session belongs to one character. Readings come
/// from game events (passed on even when unchanged, as before) and from a poll on the framework tick (passed on only when
/// the gil differs from the last reading passed on). A 0 is believed only once it has held for <see cref="ZeroConfirm"/>,
/// because the currency container can be empty while the game loads. Time is always passed in. Not thread-safe.
/// </summary>
public sealed class GilReadingGate
{
    /// <summary>The least time between two polled reads.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    /// <summary>How long gil must keep reading 0 before a 0 is believed.</summary>
    public static readonly TimeSpan ZeroConfirm = TimeSpan.FromSeconds(2);

    private bool _active;
    private ulong _character;
    private long? _last;
    private DateTimeOffset? _lastPoll;

    // The 0 being held: since when, and for whom.
    private (ulong Character, DateTimeOffset Since)? _zero;

    /// <summary>
    /// Starts a session with the gil read at login. A 0 does not start one until it has held, so call this again on a later
    /// tick while it returns false. An unreadable gil starts one, and the first reading then counts as a change.
    /// </summary>
    /// <param name="character">The content id of the character logging in.</param>
    /// <param name="gil">Their gil, or null when unreadable.</param>
    /// <param name="at">When.</param>
    /// <param name="zoning">True while between areas.</param>
    /// <returns>True when the session has started and the login may be reported with <paramref name="gil"/>.</returns>
    public bool TryBegin(ulong character, long? gil, DateTimeOffset at, bool zoning)
    {
        _active = false;
        if (gil == 0)
        {
            if (HeldSince(character, at, zoning) is null)
            {
                return false;
            }
        }

        _zero = null;
        _active = true;
        _character = character;
        _last = gil;
        _lastPoll = null;
        return true;
    }

    /// <summary>Ends the session: nothing is passed on until the next <see cref="TryBegin"/> succeeds.</summary>
    public void Stop()
    {
        _active = false;
        _zero = null;
    }

    /// <summary>Asks whether the tick should read now, and if so counts this as the read.</summary>
    /// <param name="now">The time.</param>
    /// <returns>True at most once per <see cref="PollInterval"/> while a session is on.</returns>
    public bool PollDue(DateTimeOffset now)
    {
        // A clock that stepped back counts as due, so polling does not stop until it catches up.
        if (!_active || (_lastPoll is { } last && now >= last && now - last < PollInterval))
        {
            return false;
        }

        _lastPoll = now;
        return true;
    }

    /// <summary>Offers one reading taken during the session.</summary>
    /// <param name="character">The content id of the character the reading was taken from.</param>
    /// <param name="gil">The gil, or null when unreadable.</param>
    /// <param name="at">When.</param>
    /// <param name="zoning">True while between areas.</param>
    /// <param name="polled">True for the tick's read, false for a game event's.</param>
    /// <returns>The reading to pass on, or null for none.</returns>
    public GilReport? Read(ulong character, long? gil, DateTimeOffset at, bool zoning, bool polled)
    {
        // Outside a session there is nothing to do, and a 0 that TryBegin is holding must stay held.
        if (!_active)
        {
            return null;
        }

        if (character != _character || gil is not { } value || (polled && zoning))
        {
            _zero = null;
            return null;
        }

        var seen = at;
        if (value == 0 && _last != 0)
        {
            if (HeldSince(character, at, zoning) is not { } since)
            {
                return null;
            }

            seen = since;
        }

        _zero = null;
        if (polled && value == _last)
        {
            return null;
        }

        _last = value;
        return new GilReport(value, seen);
    }

    // Notes a 0 and returns when it was first seen once it has held long enough. While zoning it is neither noted nor kept.
    private DateTimeOffset? HeldSince(ulong character, DateTimeOffset at, bool zoning)
    {
        if (zoning)
        {
            _zero = null;
            return null;
        }

        if (_zero is not { } zero || zero.Character != character || at < zero.Since)
        {
            _zero = (character, at);
            return null;
        }

        return at - zero.Since >= ZeroConfirm ? zero.Since : null;
    }
}
