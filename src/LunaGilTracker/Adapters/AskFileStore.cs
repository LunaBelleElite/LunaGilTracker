using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;

namespace LunaGilTracker.Adapters;

/// <summary>
/// Recent requests as <c>recent-requests.json</c> under the plugin config folder. File handling only: the document's shape
/// belongs to Core. Never throws; a failure is logged once.
/// </summary>
public sealed class AskFileStore : IAskStore
{
    private readonly string _path;
    private readonly IPluginLog _log;
    private bool _warned;

    /// <summary>Creates the store.</summary>
    /// <param name="baseDirectory">The plugin config folder.</param>
    /// <param name="log">The plugin log.</param>
    public AskFileStore(string baseDirectory, IPluginLog log)
    {
        _path = Path.Combine(baseDirectory, "recent-requests.json");
        _log = log;
    }

    /// <inheritdoc />
    public string? Read()
    {
        try
        {
            return AtomicFile.ReadOrNull(_path);
        }
        catch (Exception ex)
        {
            WarnOnce(ex, "could not read the recent requests");
            return null;
        }
    }

    /// <inheritdoc />
    public void Write(string document)
    {
        try
        {
            AtomicFile.Write(_path, document);
        }
        catch (Exception ex)
        {
            WarnOnce(ex, "could not write the recent requests");
        }
    }

    private void WarnOnce(Exception ex, string what)
    {
        if (_warned)
        {
            return;
        }

        _warned = true;
        // The file name only; the full path holds the Windows user name.
        _log.Warning("[LGT] " + what + ": " + Path.GetFileName(_path) + ": {Error}", LogScrub.Error(ex));
    }
}
