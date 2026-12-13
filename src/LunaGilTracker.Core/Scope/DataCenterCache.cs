using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Scope;

/// <summary>
/// An in-memory cache of Universalis's data-center list with a 6 hour life on the injected clock.
/// A failure and an empty list are never cached. Not thread-safe: callers ask one at a time.
/// </summary>
public sealed class DataCenterCache
{
    /// <summary>How long a successful, non-empty list is reused.</summary>
    public static readonly TimeSpan Life = TimeSpan.FromHours(6);

    private readonly IClock _clock;
    private readonly Func<CancellationToken, Task<DataCentersResult>> _fetch;
    private DataCentersResult? _cached;
    private DataCentersResult? _lastGood;
    private DateTimeOffset _cachedAt;

    /// <summary>Creates the cache.</summary>
    /// <param name="clock">The clock.</param>
    /// <param name="fetch">Asks Universalis for the list.</param>
    public DataCenterCache(IClock clock, Func<CancellationToken, Task<DataCentersResult>> fetch)
    {
        _clock = clock;
        _fetch = fetch;
    }

    /// <summary>Returns the cached list while fresh, otherwise asks again.</summary>
    /// <param name="ct">Cancellation; <see cref="OperationCanceledException"/> propagates and caches nothing.</param>
    /// <returns>The result; a failure or empty list is returned as is and not kept.</returns>
    public async Task<DataCentersResult> GetAsync(CancellationToken ct)
    {
        if (_cached is not null)
        {
            var age = _clock.UtcNow - _cachedAt;
            if (age >= TimeSpan.Zero && age < Life)
            {
                return _cached;
            }

            _cached = null;
        }

        var result = await _fetch(ct).ConfigureAwait(false);
        if (result.Failure is null && result.DataCenters.Count > 0)
        {
            _cached = result;
            _lastGood = result;
            _cachedAt = _clock.UtcNow;
        }

        return result;
    }

    /// <summary>
    /// Reads the last good list without asking Universalis and without judging its age: it is returned after
    /// <see cref="Life"/> has passed and after a later failed or empty refresh, until <see cref="Clear"/>.
    /// </summary>
    /// <returns>The last successful, non-empty result, or null when there has been none.</returns>
    public DataCentersResult? Peek() => _lastGood;

    /// <summary>Forgets the cached list, including the one <see cref="Peek"/> reads.</summary>
    public void Clear()
    {
        _cached = null;
        _lastGood = null;
    }
}
