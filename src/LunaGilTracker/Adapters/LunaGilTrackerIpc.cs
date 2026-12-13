using Dalamud.Plugin;
using Dalamud.Plugin.Ipc.Exceptions;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ipc;

namespace LunaGilTracker.Adapters;

/// <summary>Adapts the Core IPC host onto Dalamud's call-gate providers. No decisions are made here.</summary>
public sealed class LunaGilTrackerIpc : IIpcHost, IDisposable
{
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IPluginLog _log;
    private readonly Dictionary<string, Action> _unregisters = new();
    private bool _disposed;

    /// <summary>Create the host.</summary>
    /// <param name="pluginInterface">The Dalamud plugin interface that owns the providers.</param>
    /// <param name="log">The plugin log.</param>
    public LunaGilTrackerIpc(IDalamudPluginInterface pluginInterface, IPluginLog log)
    {
        _pluginInterface = pluginInterface;
        _log = log;
    }

    /// <summary>Build the subscriber-side guard: an IPC "not ready" error means the provider is absent.</summary>
    /// <param name="apiVersion">Calls the ApiVersion gate.</param>
    /// <returns>A guard that treats <see cref="IpcNotReadyError"/> as "not loaded".</returns>
    public static IpcClientGuard CreateClientGuard(Func<int> apiVersion) =>
        new(apiVersion, e => e is IpcNotReadyError);

    /// <inheritdoc />
    public void RegisterFunc<TResult>(string name, Func<TResult> handler) =>
        Register(name, () =>
        {
            var provider = _pluginInterface.GetIpcProvider<TResult>(name);
            provider.RegisterFunc(handler);
            return provider.UnregisterFunc;
        });

    /// <inheritdoc />
    public void RegisterFunc<T1, T2, TResult>(string name, Func<T1, T2, TResult> handler) =>
        Register(name, () =>
        {
            var provider = _pluginInterface.GetIpcProvider<T1, T2, TResult>(name);
            provider.RegisterFunc(handler);
            return provider.UnregisterFunc;
        });

    /// <inheritdoc />
    public void RegisterFunc<T1, T2, T3, TResult>(string name, Func<T1, T2, T3, TResult> handler) =>
        Register(name, () =>
        {
            var provider = _pluginInterface.GetIpcProvider<T1, T2, T3, TResult>(name);
            provider.RegisterFunc(handler);
            return provider.UnregisterFunc;
        });

    /// <inheritdoc />
    public void RegisterFunc<T1, T2, T3, T4, TResult>(string name, Func<T1, T2, T3, T4, TResult> handler) =>
        Register(name, () =>
        {
            var provider = _pluginInterface.GetIpcProvider<T1, T2, T3, T4, TResult>(name);
            provider.RegisterFunc(handler);
            return provider.UnregisterFunc;
        });

    /// <inheritdoc />
    public void Unregister(string name)
    {
        if (!_unregisters.Remove(name, out var unregister))
        {
            return;
        }

        unregister();
    }

    /// <summary>Unregisters every gate still registered.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var name in _unregisters.Keys.ToList())
        {
            try
            {
                Unregister(name);
            }
            catch (Exception ex)
            {
                _log.Warning("[LGT] Could not unregister IPC gate {Name}: {Error}", name, LogScrub.Error(ex));
            }
        }
    }

    // On failure: log once for this gate, then rethrow so IpcRegistrar treats the gate as absent.
    private void Register(string name, Func<Action> create)
    {
        try
        {
            _unregisters[name] = create();
        }
        catch (Exception ex)
        {
            _log.Warning("[LGT] Could not register IPC gate {Name}; it will be unavailable: {Error}", name, LogScrub.Error(ex));
            throw;
        }
    }
}
