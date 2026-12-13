using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;

namespace LunaGilTracker.Adapters;

/// <summary>
/// The backfill state as <c>history/backfill-state.json</c> under the plugin config folder (design v0.3 D4). File handling
/// only: the document's shape belongs to Core. Never throws; a failure is logged once and reported as no record or false.
/// </summary>
public sealed class BackfillStateFileStore : IBackfillStateStore
{
    private readonly string _path;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private bool _warned;

    /// <summary>Creates the store.</summary>
    /// <param name="baseDirectory">The plugin config folder that holds <c>history/</c>.</param>
    /// <param name="clock">The clock, used to stamp a .bad name when the plain one is taken.</param>
    /// <param name="log">The plugin log.</param>
    public BackfillStateFileStore(string baseDirectory, IClock clock, IPluginLog log)
    {
        _path = Path.Combine(baseDirectory, "history", "backfill-state.json");
        _clock = clock;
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
            WarnOnce(ex, "could not read the backfill state");
            return null;
        }
    }

    /// <inheritdoc />
    public bool Write(string document)
    {
        try
        {
            AtomicFile.Write(_path, document);
            return true;
        }
        catch (Exception ex)
        {
            WarnOnce(ex, "could not write the backfill state");
            return false;
        }
    }

    /// <inheritdoc />
    public void SetAside()
    {
        try
        {
            AtomicFile.MoveToBad(_path, _clock.UtcNow);
        }
        catch (Exception ex)
        {
            WarnOnce(ex, "could not set the backfill state aside");
        }
    }

    private void WarnOnce(Exception ex, string what)
    {
        if (_warned)
        {
            return;
        }

        _warned = true;
        // Review3 R4 and OI-44: no full path, neither here nor from the exception; it holds the Windows user name.
        _log.Warning("[LGT] " + what + ": " + Path.GetFileName(_path) + ": {Error}", LogScrub.Error(ex));
    }
}
