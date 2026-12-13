using LunaGilTracker.Core.Diagnostics;

namespace LunaGilTracker.Adapters;

/// <summary>
/// The plugin's local known-names file, <c>&lt;config&gt;/known-names.json</c> (OI-128, 2026-12-12): every character and retainer
/// name the plugin has seen, so a name renamed or removed since is still replaced in a later diagnostic report. Read only to
/// feed the report's scrubber; its contents and its path are never written into a report. The format and the merge are Core's
/// (<see cref="KnownNamesBook"/>). Thread-safe (one lock); never throws; the file is written only when a new name is added. A
/// damaged file is copied to a .bad name before it is written over (OI-139); if that copy fails it is not written this session.
/// Compile-checked only.
/// </summary>
internal sealed class KnownNamesFile
{
    private readonly object _gate = new();
    private readonly string _path;
    private KnownNames? _book;
    private bool _failedOnce;
    private bool _unsaved;
    private string? _copyFailure;

    /// <summary>Prepares the file in the config folder. Reads nothing yet.</summary>
    /// <param name="configDirectory">The plugin's config folder.</param>
    public KnownNamesFile(string configDirectory)
    {
        _path = Path.Combine(configDirectory, "known-names.json");
    }

    /// <summary>Adds the names not yet known and writes the file when anything was added.</summary>
    /// <param name="characters">Character names seen.</param>
    /// <param name="retainers">Retainer names seen.</param>
    /// <returns>A short reason when the file could not be read or written the first time, otherwise null (the caller logs it once).</returns>
    public string? Add(IEnumerable<string?> characters, IEnumerable<string?> retainers)
    {
        lock (_gate)
        {
            try
            {
                var (book, changed) = KnownNamesBook.Add(Load(), characters, retainers);
                _book = book;
                _unsaved |= changed;
                if (_copyFailure is not null)
                {
                    // The damaged original was not copied, so it must not be written over.
                    return FirstFailure(_copyFailure);
                }

                if (_unsaved)
                {
                    // A failed write stays pending, so the next call tries again even with no new name.
                    AtomicFile.Write(_path, KnownNamesBook.Serialize(book));
                    _unsaved = false;
                }

                return null;
            }
            catch (Exception ex)
            {
                return FirstFailure(ex.GetType().Name);
            }
        }
    }

    /// <summary>The names known so far; none when the file cannot be read.</summary>
    /// <returns>The names.</returns>
    public KnownNames Read()
    {
        lock (_gate)
        {
            try
            {
                return Load();
            }
            catch (Exception)
            {
                return KnownNamesBook.Empty;
            }
        }
    }

    private string? FirstFailure(string reason)
    {
        if (_failedOnce)
        {
            return null;
        }

        _failedOnce = true;
        return reason;
    }

    private KnownNames Load()
    {
        if (_book is not null)
        {
            return _book;
        }

        var text = AtomicFile.ReadOrNull(_path);
        if (KnownNamesBook.IsDamaged(text))
        {
            try
            {
                AtomicFile.CopyToBad(_path, DateTimeOffset.UtcNow);
            }
            catch (Exception ex)
            {
                _copyFailure = ex.GetType().Name;
            }
        }

        return _book = KnownNamesBook.Parse(text);
    }
}
