using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Evidence;

namespace LunaGilTracker.Adapters;

/// <summary>
/// The row evidence as one file shared by every character, <c>ledger/row-evidence.jsonl</c> under the plugin config folder
/// (task T3: how a message row behaves belongs to the game, not to a character). File handling only: what the text means and
/// whether it may be rewritten is decided by <see cref="RowEvidenceFile"/>. A newer-format file is never rewritten; a file
/// with an unreadable header or unreadable lines is copied to a .bad file before it is replaced. Never throws; each kind of
/// failure is logged once.
/// </summary>
public sealed class EvidenceFileStore : IRowEvidenceStore
{
    private readonly string _path;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private readonly object _lock = new();
    private readonly HashSet<string> _logged = new();
    private string? _copied;

    /// <summary>Creates the store.</summary>
    /// <param name="baseDirectory">The plugin config folder that holds <c>ledger/</c>.</param>
    /// <param name="clock">The clock, used to stamp a .bad name when the plain one is taken.</param>
    /// <param name="log">The plugin log.</param>
    public EvidenceFileStore(string baseDirectory, IClock clock, IPluginLog log)
    {
        _path = Path.Combine(baseDirectory, "ledger", RowEvidenceCodec.FileName);
        _clock = clock;
        _log = log;
    }

    /// <inheritdoc />
    public RowEvidenceBook Load()
    {
        try
        {
            lock (_lock)
            {
                var text = AtomicFile.ReadOrNull(_path);
                var read = RowEvidenceFile.Read(text);
                if (read.NewerFormat)
                {
                    LogOnce("newer", null, "was written by a newer LunaGilTracker; it is read as empty and never rewritten");
                }

                if (read.CopyToBad && text is not null)
                {
                    CopyAside(text);
                }

                return read.Book;
            }
        }
        catch (Exception ex)
        {
            LogOnce("load", ex, "could not be read");
            return new RowEvidenceBook();
        }
    }

    /// <inheritdoc />
    public bool Save(RowEvidenceBook book)
    {
        try
        {
            lock (_lock)
            {
                var existing = AtomicFile.ReadOrNull(_path);
                var plan = RowEvidenceFile.PlanSave(existing, book);
                if (plan.Refused || plan.Text is null)
                {
                    LogOnce("newer", null, "was written by a newer LunaGilTracker; it is read as empty and never rewritten");
                    return false;
                }

                if (plan.CopyToBadFirst && existing is not null)
                {
                    CopyAside(existing);
                }

                AtomicFile.Write(_path, plan.Text);
                return true;
            }
        }
        catch (Exception ex)
        {
            LogOnce("save", ex, "could not be written");
            return false;
        }
    }

    // One .bad copy per distinct content: a header read as unreadable at load is not copied a second time at the save.
    private void CopyAside(string text)
    {
        if (string.Equals(_copied, text, StringComparison.Ordinal))
        {
            return;
        }

        AtomicFile.CopyToBad(_path, _clock.UtcNow);
        _copied = text;
        LogOnce("bad", null, "had unreadable content; the original was copied to a .bad file");
    }

    private void LogOnce(string key, Exception? ex, string what)
    {
        bool first;
        lock (_lock)
        {
            first = _logged.Add(key);
        }

        if (!first)
        {
            return;
        }

        // Review3 R4: the file name only; the full path holds the Windows user name.
        var line = Path.GetFileName(_path) + " " + what;
        if (ex is null)
        {
            _log.Warning("[LGT] {What}", line);
        }
        else
        {
            _log.Error("[LGT] {What}: {Error} (further failures of this kind are not logged)", line, LogScrub.Error(ex));
        }
    }
}
