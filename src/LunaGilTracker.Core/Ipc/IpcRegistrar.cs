namespace LunaGilTracker.Core.Ipc;

/// <summary>Registers every gate once and removes them on dispose.</summary>
public sealed class IpcRegistrar : IDisposable
{
    private readonly IIpcHost _host;
    private readonly IpcApi _api;
    private readonly List<string> _registered = new();
    private bool _registeredOnce;
    private bool _disposed;

    /// <summary>Create the registrar.</summary>
    /// <param name="host">Where to register.</param>
    /// <param name="api">The handlers.</param>
    public IpcRegistrar(IIpcHost host, IpcApi api)
    {
        _host = host;
        _api = api;
    }

    /// <summary>Register all gates; a second call, or a call after dispose, does nothing.</summary>
    public void Register()
    {
        if (_registeredOnce || _disposed)
        {
            return;
        }

        _registeredOnce = true;
        Try(IpcContract.ApiVersionGate, () => _host.RegisterFunc(IpcContract.ApiVersionGate, _api.ApiVersion));
        Try(
            IpcContract.GetLatestPriceGate,
            () => _host.RegisterFunc<uint, string, string, string>(IpcContract.GetLatestPriceGate, _api.GetLatestPrice));
        Try(
            IpcContract.GetHistoryGate,
            () => _host.RegisterFunc<uint, string, string, int, string>(IpcContract.GetHistoryGate, _api.GetHistory));
        Try(
            IpcContract.GetFlagStateGate,
            () => _host.RegisterFunc<uint, string, string, string>(IpcContract.GetFlagStateGate, _api.GetFlagState));
        Try(IpcContract.GetWatchListGate, () => _host.RegisterFunc(IpcContract.GetWatchListGate, _api.GetWatchList));
        Try(
            IpcContract.AddToWatchListGate,
            () => _host.RegisterFunc<uint, string, string>(IpcContract.AddToWatchListGate, _api.AddToWatchList));
    }

    /// <summary>Unregister every gate this registered; a second call does nothing.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var name in _registered)
        {
            try
            {
                _host.Unregister(name);
            }
            catch (Exception)
            {
                // Shutting down: one gate failing to unregister must not stop the rest.
            }
        }

        _registered.Clear();
    }

    private void Try(string name, Action register)
    {
        try
        {
            register();
            _registered.Add(name);
        }
        catch (Exception)
        {
            // A gate the host refused is simply absent; the others still work.
        }
    }
}
