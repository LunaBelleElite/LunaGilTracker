using System.Globalization;
using System.Text.Json;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Cache;

/// <summary>
/// What was asked for in the last <see cref="CacheEvaluator.CacheWindow"/>, answered or not. Waits are timed with
/// <see cref="IClock.Elapsed"/>, so changing the computer's clock does not end or stretch them, and are written to the
/// store as they are marked, so a restart does not forget them. A store that fails or holds nonsense costs only that memory.
/// </summary>
public sealed class AskBook
{
    /// <summary>The key the data-center list request is remembered under; no item has id 0.</summary>
    public const uint DataCenterListKey = 0;

    private readonly IClock _clock;
    private readonly IAskStore? _store;
    private readonly object _gate = new();
    private readonly Dictionary<uint, TimeSpan> _asked = new();
    // The stored text this book last read or wrote for each key, so only another writer's stamps count as news.
    private readonly Dictionary<uint, string> _seen = new();
    // Stored stamps that lie in the future, and when each was first seen.
    private readonly Dictionary<(uint ItemId, DateTimeOffset Stamp), TimeSpan> _ahead = new();

    /// <summary>Creates the book and reads what the store remembers.</summary>
    /// <param name="clock">The clock.</param>
    /// <param name="store">The store, or null to remember for this session only.</param>
    public AskBook(IClock clock, IAskStore? store)
    {
        _clock = clock;
        _store = store;
        Merge();
    }

    /// <summary>Records that these keys are being asked for now, and saves.</summary>
    /// <param name="keys">Item ids, or <see cref="DataCenterListKey"/>.</param>
    public void Mark(IEnumerable<uint> keys)
    {
        lock (_gate)
        {
            foreach (var key in keys)
            {
                _asked[key] = _clock.Elapsed;
            }

            Save();
        }
    }

    /// <summary>True while a key must not be asked for again.</summary>
    /// <param name="key">An item id, or <see cref="DataCenterListKey"/>.</param>
    /// <returns>Whether the wait is running.</returns>
    public bool Waiting(uint key)
    {
        lock (_gate)
        {
            return _asked.TryGetValue(key, out var at) && _clock.Elapsed - at < CacheEvaluator.CacheWindow;
        }
    }

    /// <summary>The running waits as times on the current clock.</summary>
    /// <param name="now">The current UTC time.</param>
    /// <returns>When each key was asked for.</returns>
    public IReadOnlyDictionary<uint, DateTimeOffset> Times(DateTimeOffset now)
    {
        lock (_gate)
        {
            return _asked
                .Where(k => _clock.Elapsed - k.Value < CacheEvaluator.CacheWindow)
                .ToDictionary(k => k.Key, k => now - (_clock.Elapsed - k.Value));
        }
    }

    /// <summary>
    /// The stored look-ups with any stamp from the future (a clock since set back) read as asked when it was first seen,
    /// and left out once that is a whole wait ago, so it can never hold an item for longer.
    /// </summary>
    /// <param name="newest">The newest stored stamp per scope and item.</param>
    /// <param name="now">The current UTC time.</param>
    /// <returns>The stamps to plan with.</returns>
    public IReadOnlyDictionary<(MarketScope Scope, uint ItemId), DateTimeOffset> Stored(
        IReadOnlyDictionary<(MarketScope Scope, uint ItemId), DateTimeOffset> newest, DateTimeOffset now)
    {
        var result = new Dictionary<(MarketScope Scope, uint ItemId), DateTimeOffset>();
        lock (_gate)
        {
            foreach (var (key, stamp) in newest)
            {
                if (stamp <= now)
                {
                    result[key] = stamp;
                    continue;
                }

                if (!_ahead.TryGetValue((key.ItemId, stamp), out var seen))
                {
                    _ahead[(key.ItemId, stamp)] = seen = _clock.Elapsed;
                }

                var age = _clock.Elapsed - seen;
                if (age < CacheEvaluator.CacheWindow)
                {
                    result[key] = now - age;
                }
            }
        }

        return result;
    }

    // Adds the stored waits that are newer than ours: everything at load, and at a save what another book has written.
    private void Merge()
    {
        try
        {
            if (_store?.Read() is not { } text)
            {
                return;
            }

            using var document = JsonDocument.Parse(text);
            var now = _clock.UtcNow;
            foreach (var entry in document.RootElement.EnumerateObject())
            {
                if (!uint.TryParse(entry.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var key)
                    || entry.Value.ValueKind != JsonValueKind.String
                    || entry.Value.GetString() is not { } stamp
                    || (_seen.TryGetValue(key, out var seen) && seen == stamp)
                    || !DateTimeOffset.TryParse(
                        stamp, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at))
                {
                    continue;
                }

                _seen[key] = stamp;
                var age = now > at ? now - at : TimeSpan.Zero;
                if (age < CacheEvaluator.CacheWindow
                    && (!_asked.TryGetValue(key, out var held) || _clock.Elapsed - age > held))
                {
                    _asked[key] = _clock.Elapsed - age;
                }
            }
        }
        catch (Exception)
        {
            // Unreadable or not the expected shape: nothing is added, and the next save writes a good document.
        }
    }

    private void Save()
    {
        if (_store is null)
        {
            return;
        }

        Merge();
        foreach (var old in _asked.Where(k => _clock.Elapsed - k.Value >= CacheEvaluator.CacheWindow).Select(k => k.Key).ToList())
        {
            _asked.Remove(old);
        }

        try
        {
            var now = _clock.UtcNow;
            var stamps = _asked.ToDictionary(
                k => k.Key,
                k => (now - (_clock.Elapsed - k.Value)).UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
            _store.Write(JsonSerializer.Serialize(stamps.ToDictionary(
                k => k.Key.ToString(CultureInfo.InvariantCulture), k => k.Value)));
            foreach (var (key, stamp) in stamps)
            {
                _seen[key] = stamp;
            }
        }
        catch (Exception)
        {
            // The store reports its own failures; a check never stops for one.
        }
    }
}
