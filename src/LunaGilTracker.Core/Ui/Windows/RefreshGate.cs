namespace LunaGilTracker.Core.Ui.Windows;

/// <summary>
/// Decides when a window should re-read its stored data instead of doing it every frame: on the first look, after
/// <see cref="MarkDirty"/>, when the key it was last read for changes, and otherwise only once the interval has passed.
/// Pure state; the caller supplies the time.
/// </summary>
/// <typeparam name="TKey">What the cached data was read for, such as the item and the day count.</typeparam>
public sealed class RefreshGate<TKey>
    where TKey : notnull
{
    private readonly TimeSpan _interval;
    private bool _has;
    private bool _dirty;
    private TKey? _key;
    private DateTimeOffset _last;

    /// <summary>Creates a gate that has never refreshed.</summary>
    /// <param name="interval">The longest the cached data may be kept while nothing else changed.</param>
    public RefreshGate(TimeSpan interval) => _interval = interval;

    /// <summary>Forces the next <see cref="ShouldRefresh"/> to return true, such as when the window is shown for an item.</summary>
    public void MarkDirty() => _dirty = true;

    /// <summary>Says whether the data must be re-read now, and if so records this moment as the read.</summary>
    /// <param name="key">What the data would be read for.</param>
    /// <param name="now">The current time.</param>
    /// <returns>True when the caller should re-read; false when the cached data is still good.</returns>
    public bool ShouldRefresh(TKey key, DateTimeOffset now)
    {
        if (_has && !_dirty && EqualityComparer<TKey>.Default.Equals(_key, key) && now >= _last && now - _last < _interval)
        {
            return false;
        }

        _has = true;
        _dirty = false;
        _key = key;
        _last = now;
        return true;
    }
}
