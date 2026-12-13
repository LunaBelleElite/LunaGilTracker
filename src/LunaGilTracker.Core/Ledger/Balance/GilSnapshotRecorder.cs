using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Balance;

/// <summary>
/// Decides which observed gil balances become stored snapshots, so the balance graph has absolute values without a
/// line for every currency tick. The last recorded value and time are kept per character in memory, seeded from the
/// last stored snapshot the first time a character is seen. Nothing here throws.
/// </summary>
public sealed class GilSnapshotRecorder
{
    /// <summary>Observations closer together than this (to the last recorded one) are skipped, unless the value jumped.</summary>
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(60);

    /// <summary>A change of at least this much gil since the last recorded value is recorded even inside <see cref="MinInterval"/>.</summary>
    public const long JumpThreshold = 100_000;

    private readonly IGilSnapshotStore _store;
    private readonly IClock _clock;
    private readonly object _lock = new();
    private readonly Dictionary<CharacterKey, GilSnapshot?> _last = new();

    // Readings thinning skipped since the last stored row, each one a change from the reading before it.
    private readonly Dictionary<CharacterKey, List<GilSnapshot>> _skipped = new();
    private const int MaxSkipped = 32;

    /// <summary>Creates the recorder.</summary>
    /// <param name="store">Where snapshots are read and appended.</param>
    /// <param name="clock">The time source for the snapshot's time.</param>
    public GilSnapshotRecorder(IGilSnapshotStore store, IClock clock)
    {
        _store = store;
        _clock = clock;
    }

    /// <summary>
    /// Offers one observed balance. It is recorded when <paramref name="force"/> is set, when the character has no earlier
    /// snapshot (stored or recorded this run), or when it differs from the last recorded value and either at least
    /// <see cref="MinInterval"/> has passed or the value moved by at least <see cref="JumpThreshold"/>. An equal value is
    /// never recorded unless forced. A failed append leaves the last-recorded state unchanged, so the next observation retries.
    /// A row is never stored with a time earlier than the last stored row's: after the clock steps back, a changed value is
    /// recorded at once and stamped with the last row's time.
    /// </summary>
    /// <param name="character">Whose gil it is.</param>
    /// <param name="gil">The observed balance.</param>
    /// <param name="force">True at login and logout, to always record.</param>
    /// <param name="at">When the balance was read; the stored time when given, else the clock's now. The snapshot's time is then the reading's own time, and thinning is judged against it.</param>
    public void Observe(CharacterKey character, long gil, bool force = false, DateTimeOffset? at = null)
    {
        try
        {
            lock (_lock)
            {
                var last = LastOf(character);
                var reading = at ?? _clock.UtcNow;
                if (!force && last is { } prev && !ShouldRecord(prev, reading, gil))
                {
                    Remember(character, prev, new GilSnapshot(character, reading, gil));
                    return;
                }

                // never store a time earlier than the last stored row, so a clock that stepped back cannot unsort the file
                var stored = last is { } before && before.At > reading ? before.At : reading;
                Store(new GilSnapshot(character, stored, gil));
            }
        }
        catch (Exception)
        {
            // the store promises not to throw; a recorder that did would break the watcher that called it
        }
    }

    /// <summary>
    /// Stores the reading observed at <paramref name="at"/> that thinning skipped, for a change the ledger booked as a
    /// transfer. Does nothing for any other time, or when a later row is already stored.
    /// </summary>
    /// <param name="character">Whose gil it is.</param>
    /// <param name="at">The reading's time.</param>
    public void RecordReading(CharacterKey character, DateTimeOffset at)
    {
        try
        {
            lock (_lock)
            {
                if (_skipped.TryGetValue(character, out var list) && list.Find(s => s.At == at) is { } reading)
                {
                    // as in Observe: after a clock step back, never earlier than the last stored row
                    Store(LastOf(character) is { } last && last.At > at ? reading with { At = last.At } : reading);
                }
            }
        }
        catch (Exception)
        {
            // as in Observe: a recorder must never break its caller
        }
    }

    private void Store(GilSnapshot snapshot)
    {
        if (!_store.Append(snapshot))
        {
            return;
        }

        _last[snapshot.Character] = snapshot;
        if (_skipped.TryGetValue(snapshot.Character, out var list))
        {
            list.RemoveAll(s => s.At <= snapshot.At);
        }
    }

    // Only a reading that changed the gil can be a transfer's reading, so a repeat of the one before is not kept.
    private void Remember(CharacterKey character, GilSnapshot last, GilSnapshot reading)
    {
        if (!_skipped.TryGetValue(character, out var list))
        {
            _skipped[character] = list = new List<GilSnapshot>();
        }

        if ((list.Count > 0 ? list[^1].Gil : last.Gil) == reading.Gil)
        {
            return;
        }

        if (list.Count == MaxSkipped)
        {
            list.RemoveAt(0);
        }

        list.Add(reading);
    }

    private static bool ShouldRecord(GilSnapshot last, DateTimeOffset now, long gil)
    {
        if (gil == last.Gil)
        {
            return false;
        }

        // a clock that stepped back (now before the last row) counts as the interval having passed, so a change is not held
        // back until the clock catches up; the row is then stamped with the last row's time, not the earlier one
        var distance = Math.Abs((decimal)gil - last.Gil);
        return now - last.At >= MinInterval || now < last.At || distance >= JumpThreshold;
    }

    private GilSnapshot? LastOf(CharacterKey character)
    {
        if (_last.TryGetValue(character, out var known))
        {
            return known;
        }

        GilSnapshot? seeded = null;
        try
        {
            var stored = _store.Read(character);
            foreach (var s in stored)
            {
                if (seeded is null || s.At >= seeded.At)
                {
                    seeded = s; // the latest time wins whatever the file order; a tie goes to the later row
                }
            }
        }
        catch (Exception)
        {
            // an unreadable store counts as having nothing stored
        }

        _last[character] = seeded;
        return seeded;
    }
}
