using System.Text;
using LunaGilTracker.Core.Diagnostics;

namespace LunaGilTracker.Adapters;

/// <summary>
/// The plugin's own log file, <c>&lt;config&gt;/logs/plugin.log</c>, with one previous file (<c>plugin.previous.log</c>). It keeps
/// every line the plugin logs, Debug ones included, so a diagnostic report can quote them. When a line would take the file past
/// <see cref="PluginLogFormat.CapBytes"/> the file is moved over the previous one first. Thread-safe (one lock), and it never
/// throws: the first failure is reported once through the callback given at construction (which must not log back into this
/// file), and after three write failures in a row the file stops trying for the rest of the session.
/// OI-135 (2026-12-12; was: a failed move counted as a write failure and was retried on every write, and the count never
/// reset, so three failures in a whole session stopped the file). A failed move is not counted: the line is still appended,
/// the move is tried again after another <see cref="RotateRetryWrites"/> lines (written or skipped, so the retry never stalls),
/// and past twice the cap new lines are skipped (not counted) until a move works. A successful write resets the count.
/// Checked by a one-off probe (2026-12-12), not by the test suite.
/// </summary>
internal sealed class PluginLogFile : IDisposable
{
    private const int MaxFailures = 3;

    /// <summary>How many more lines are offered after a failed move before the move is tried again (counted whether written or skipped).</summary>
    private const int RotateRetryWrites = 50;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly object _gate = new();
    private readonly string _path;
    private readonly string _previousPath;
    private readonly Action<Exception>? _onFirstFailure;
    private FileStream? _stream;
    private long _size;
    private int _failures;
    private bool _reported;
    private int _writesUntilRotate;
    private bool _disposed;

    /// <summary>Prepares the file in <paramref name="directory"/>, creating the folder. Opens nothing yet.</summary>
    /// <param name="directory">The folder for the two files.</param>
    /// <param name="onFirstFailure">Told about the first failure only; must write somewhere other than this file.</param>
    public PluginLogFile(string directory, Action<Exception>? onFirstFailure)
    {
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "plugin.log");
        _previousPath = Path.Combine(directory, "plugin.previous.log");
        _onFirstFailure = onFirstFailure;
    }

    /// <summary>Adds one record (it may span several lines) and a newline, flushing at once so nothing is lost if the game closes.</summary>
    /// <param name="record">The formatted record.</param>
    public void Write(string record)
    {
        Exception? first = null;
        lock (_gate)
        {
            if (_disposed || _failures >= MaxFailures)
            {
                return;
            }

            try
            {
                var bytes = Utf8.GetBytes(record + "\n");
                if (PluginLogFormat.ShouldRotate(CurrentSize(), bytes.Length, PluginLogFormat.CapBytes) && --_writesUntilRotate <= 0)
                {
                    var failed = TryRotate();
                    if (failed is not null)
                    {
                        _writesUntilRotate = RotateRetryWrites;
                        first = Report(failed);
                    }
                }

                // When the move keeps failing (another program holds the file) the line is skipped rather than grow without end.
                if (CurrentSize() + bytes.Length <= 2L * PluginLogFormat.CapBytes)
                {
                    var stream = Open();
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush();
                    _size += bytes.Length;
                    _failures = 0;
                }
            }
            catch (Exception ex)
            {
                CloseStream();
                _failures++;
                first ??= Report(ex);
            }
        }

        if (first is not null)
        {
            try
            {
                _onFirstFailure?.Invoke(first);
            }
            catch (Exception)
            {
                // Reporting the failure must never throw into the game or loop back here.
            }
        }
    }

    /// <summary>The newest lines of the previous and current files together, oldest first.</summary>
    /// <param name="max">How many lines at most.</param>
    /// <returns>The lines, or null with the reason when nothing could be read.</returns>
    public (IReadOnlyList<string>? Lines, string? Error) ReadRecent(int max)
    {
        lock (_gate)
        {
            try
            {
                _stream?.Flush();
                var previous = ReadLines(_previousPath);
                var current = ReadLines(_path);
                if (previous is null && current is null)
                {
                    return (null, "The plugin log file does not exist yet.");
                }

                return (PluginLogFormat.Tail(previous, current, max), null);
            }
            catch (Exception ex)
            {
                return (null, "The plugin log file could not be read (" + ex.GetType().Name + ").");
            }
        }
    }

    /// <summary>Closes the file. Later writes are ignored.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            CloseStream();
        }
    }

    private long CurrentSize()
    {
        if (_stream is not null)
        {
            return _size;
        }

        var info = new FileInfo(_path);
        return info.Exists ? info.Length : 0;
    }

    private FileStream Open()
    {
        if (_stream is null)
        {
            _stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            _size = _stream.Length;
        }

        return _stream;
    }

    // Moves the full file over the previous one. Null when it worked, else what failed (the stream is reopened by the next write).
    private Exception? TryRotate()
    {
        CloseStream();
        try
        {
            File.Move(_path, _previousPath, overwrite: true);
            _size = 0;
            _writesUntilRotate = 0;
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    // The first failure of the session, handed to the callback once (outside the lock); null for every later one.
    private Exception? Report(Exception ex)
    {
        if (_reported)
        {
            return null;
        }

        _reported = true;
        return ex;
    }

    private void CloseStream()
    {
        try
        {
            _stream?.Dispose();
        }
        catch (Exception)
        {
            // Closing is best effort.
        }

        _stream = null;
    }

    private static List<string>? ReadLines(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Utf8, detectEncodingFromByteOrderMarks: true);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }

        return lines;
    }
}
