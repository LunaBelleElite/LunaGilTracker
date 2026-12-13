using System.Collections.Concurrent;
using System.Text;

namespace LunaGilTracker.Core.History;

/// <summary>
/// Reads and replaces the plugin's files so that neither gets in the other's way. Windows refuses to move a file over one
/// that is open, whatever the reader allows, so <see cref="ReadOrNull"/> and <see cref="Replace"/> take turns on a file.
/// </summary>
/// <remarks>
/// <para>Each path has its own turn. Reads of one file run beside each other. A replace waits for the reads of that file
/// which are already running, and while it waits or runs, new reads of that file and other replaces of it wait. Calls that
/// name other files do not wait, however long this one takes. A call still blocks its thread for as long as it has to wait
/// for its own file; there is no timeout.</para>
/// <para>The turns live in this process's memory. They cover only callers of this class in this loaded copy of it: another
/// program, a second game client, or code that opens, copies, moves or deletes a file itself does not take a turn, so a
/// replace can then still fail with the exception <see cref="File.Move(string, string, bool)"/> throws. Nothing is retried.</para>
/// <para>Two spellings name the same file when <see cref="Path.GetFullPath(string)"/> makes them equal ignoring case.
/// Links to a file are not followed. A turn is kept for every path ever named, until the plugin unloads.</para>
/// </remarks>
public static class SharedFile
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly ConcurrentDictionary<string, ReaderWriterLockSlim> Turns = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Reads a file as text (UTF-8, or whatever its byte order mark says), or returns null when it does not exist. Waits
    /// while the same file is being replaced, and holds up a replace of it until the whole text has been read.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <returns>The text, or null.</returns>
    public static string? ReadOrNull(string path)
    {
        var turns = TurnsFor(path);
        turns.EnterReadLock();
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Utf8NoBom, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        finally
        {
            turns.ExitReadLock();
        }
    }

    /// <summary>
    /// Moves a finished file over another, creating it if it is not there. Takes the turn of both files, so it waits for
    /// reads of either one that are already running.
    /// </summary>
    /// <param name="from">The new content.</param>
    /// <param name="path">The file to replace.</param>
    public static void Replace(string from, string path)
    {
        // Every caller takes two turns in the same order (by full path), so no two replaces can each hold what the other
        // wants. A read holds only one turn, so it cannot close such a circle either.
        var inOrder = StringComparer.OrdinalIgnoreCase.Compare(KeyOf(from), KeyOf(path)) <= 0;
        var first = TurnsFor(inOrder ? from : path);
        var second = TurnsFor(inOrder ? path : from);

        first.EnterWriteLock();
        try
        {
            if (second != first)
            {
                second.EnterWriteLock();
            }

            try
            {
                File.Move(from, path, true);
            }
            finally
            {
                if (second != first)
                {
                    second.ExitWriteLock();
                }
            }
        }
        finally
        {
            first.ExitWriteLock();
        }
    }

    /// <summary>The turn a path takes. Internal so that tests can hold one.</summary>
    internal static ReaderWriterLockSlim TurnsFor(string path) => Turns.GetOrAdd(KeyOf(path), _ => new ReaderWriterLockSlim());

    private static string KeyOf(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (ArgumentException)
        {
            return path; // no file has such a name; the call itself reports that the way it did before
        }
    }
}
