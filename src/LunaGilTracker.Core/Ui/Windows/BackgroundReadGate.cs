namespace LunaGilTracker.Core.Ui.Windows;

/// <summary>
/// Runs a slow read off the draw thread (1.12.0.0): one read at a time, started from the draw thread on the first look, after
/// <see cref="MarkDirty"/>, when the key changes, or once the interval has passed since the last read started; finished from any thread
/// with <see cref="Complete"/>. A result is kept with the key it was read for, so a read that lands after the key changed is never
/// shown for the new key. Pure state; the caller supplies the time and runs the read.
/// </summary>
/// <typeparam name="TKey">What the result was read for, such as the watch entry.</typeparam>
/// <typeparam name="TResult">What the read produces; null may stand for a failed read.</typeparam>
public sealed class BackgroundReadGate<TKey, TResult>
    where TKey : notnull
{
    private readonly TimeSpan _interval;
    private volatile Published? _published;
    private volatile bool _reading;

    // Draw thread only.
    private bool _has;
    private bool _dirty;
    private TKey? _key;
    private DateTimeOffset _started;

    /// <summary>Creates a gate that has never read.</summary>
    /// <param name="interval">How long a result may stand while nothing else asks for a new read.</param>
    public BackgroundReadGate(TimeSpan interval) => _interval = interval;

    /// <summary>True from a start until its <see cref="Complete"/>.</summary>
    public bool IsReading => _reading;

    /// <summary>
    /// Asks for a new read at the next <see cref="TryStart"/> that is not refused, such as when the window is shown or new data was
    /// fetched. Kept while a read is in flight, because that read may have started before the new data was there. Draw thread only.
    /// </summary>
    public void MarkDirty() => _dirty = true;

    /// <summary>
    /// Says whether a read should start now, and if so records it as started. Never while one is in flight. Draw thread only; the caller
    /// that gets true must call <see cref="Complete"/> exactly once, whatever happens.
    /// </summary>
    /// <param name="key">What the read would be for.</param>
    /// <param name="now">The current time.</param>
    /// <returns>True when the caller should start the read.</returns>
    public bool TryStart(TKey key, DateTimeOffset now)
    {
        if (_reading)
        {
            return false;
        }

        if (_has && !_dirty && EqualityComparer<TKey>.Default.Equals(_key, key) && now >= _started && now - _started < _interval)
        {
            return false;
        }

        _has = true;
        _dirty = false;
        _key = key;
        _started = now;
        _reading = true;
        return true;
    }

    /// <summary>Publishes a read's result for its key and lets the next read start. Any thread.</summary>
    /// <param name="key">What the read was for (the key given to <see cref="TryStart"/>).</param>
    /// <param name="result">What it produced.</param>
    public void Complete(TKey key, TResult result)
    {
        _published = new Published(key, result);
        _reading = false;
    }

    /// <summary>The newest published result, only when it was read for this key.</summary>
    /// <param name="key">The key being shown.</param>
    /// <param name="result">The result, when there is one for the key.</param>
    /// <returns>False while nothing has been published for the key.</returns>
    public bool TryGet(TKey key, out TResult result)
    {
        var published = _published;
        if (published is not null && EqualityComparer<TKey>.Default.Equals(published.Key, key))
        {
            result = published.Result;
            return true;
        }

        result = default!;
        return false;
    }

    private sealed record Published(TKey Key, TResult Result);
}
