namespace LunaGilTracker.Core.Ui.Windows;

/// <summary>
/// Holds a value that is costly to read, and reads it again only when it is older than a set age, was invalidated, or
/// the clock moved back. Lets a window that draws every frame show a list from disk without listing the disk every frame.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
public sealed class TimedValue<T>
{
    private readonly TimeSpan _maxAge;
    private readonly Func<T> _load;
    private T _value = default!;
    private DateTimeOffset _loadedAt;
    private bool _has;

    /// <summary>Creates an empty holder; the first <see cref="Get"/> reads.</summary>
    /// <param name="maxAge">How long a read stays current.</param>
    /// <param name="load">Reads the value.</param>
    public TimedValue(TimeSpan maxAge, Func<T> load)
    {
        _maxAge = maxAge;
        _load = load;
    }

    /// <summary>Returns the held value, reading it first when there is none, it is too old, or the clock moved back.</summary>
    /// <param name="now">The current time.</param>
    /// <returns>The value.</returns>
    public T Get(DateTimeOffset now)
    {
        if (!_has || now < _loadedAt || now - _loadedAt >= _maxAge)
        {
            _value = _load();
            _loadedAt = now;
            _has = true;
        }

        return _value;
    }

    /// <summary>Makes the next <see cref="Get"/> read again.</summary>
    public void Invalidate() => _has = false;
}
