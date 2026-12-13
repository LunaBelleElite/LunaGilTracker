using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Discovery;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Storage;

namespace LunaGilTracker.Adapters;

/// <summary>
/// Each character's discovery log as one file beside that character's ledger,
/// <c>ledger/&lt;character folder&gt;/message-candidates.jsonl</c> under the plugin config folder (task T4). File handling only:
/// what the text means and whether it may be rewritten is decided by <see cref="MessageCandidateFile"/>. A newer-format file
/// is never rewritten; a file with an unreadable header or unreadable lines is copied to a .bad file before it is replaced.
/// Never throws; each kind of failure is logged once, and the log line never names the character or the full path.
/// </summary>
public sealed class MessageCandidateFileStore : IMessageCandidateStore
{
    private readonly string _root;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private readonly object _lock = new();
    private readonly HashSet<string> _logged = new();
    private readonly Dictionary<string, string> _copied = new();

    /// <summary>Creates the store.</summary>
    /// <param name="baseDirectory">The plugin config folder that holds <c>ledger/</c>.</param>
    /// <param name="clock">The clock, used to stamp a .bad name when the plain one is taken.</param>
    /// <param name="log">The plugin log.</param>
    public MessageCandidateFileStore(string baseDirectory, IClock clock, IPluginLog log)
    {
        _root = Path.Combine(baseDirectory, "ledger");
        _clock = clock;
        _log = log;
    }

    /// <inheritdoc />
    public MessageCandidateLog Load(CharacterKey character)
    {
        try
        {
            lock (_lock)
            {
                var path = PathOf(character);
                var text = AtomicFile.ReadOrNull(path);
                var read = MessageCandidateFile.Read(text);
                if (read.NewerFormat)
                {
                    LogOnce("newer", null, "was written by a newer LunaGilTracker; it is read as empty and never rewritten");
                }

                if (read.CopyToBad && text is not null)
                {
                    CopyAside(path, text);
                }

                return read.Log;
            }
        }
        catch (Exception ex)
        {
            LogOnce("load", ex, "could not be read");
            return new MessageCandidateLog();
        }
    }

    /// <inheritdoc />
    public bool Save(CharacterKey character, MessageCandidateLog log)
    {
        try
        {
            lock (_lock)
            {
                var path = PathOf(character);
                var existing = AtomicFile.ReadOrNull(path);
                var plan = MessageCandidateFile.PlanSave(existing, log);
                if (plan.Refused || plan.Text is null)
                {
                    LogOnce("newer", null, "was written by a newer LunaGilTracker; it is read as empty and never rewritten");
                    return false;
                }

                if (plan.CopyToBadFirst && existing is not null)
                {
                    CopyAside(path, existing);
                }

                AtomicFile.Write(path, plan.Text);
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
    private void CopyAside(string path, string text)
    {
        if (_copied.TryGetValue(path, out var done) && string.Equals(done, text, StringComparison.Ordinal))
        {
            return;
        }

        AtomicFile.CopyToBad(path, _clock.UtcNow);
        _copied[path] = text;
        LogOnce("bad", null, "had unreadable content; the original was copied to a .bad file");
    }

    private string PathOf(CharacterKey character) =>
        Path.Combine(_root, LedgerCodec.CharacterFolder(character), MessageCandidateCodec.FileName);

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

        // The file name only: the full path holds the Windows user name, and the folder name is the character's.
        var line = MessageCandidateCodec.FileName + " " + what;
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
