namespace LunaGilTracker.Core.Ipc;

/// <summary>The outcome of a guarded subscriber call.</summary>
/// <param name="Ok">True when the gate answered.</param>
/// <param name="Json">The gate's answer when Ok.</param>
/// <param name="Message">A readable sentence when not Ok.</param>
public sealed record IpcClientResult(bool Ok, string Json, string Message);

/// <summary>
/// Subscriber-side wrapper: checks the contract version before every call, turns "no provider" into
/// a readable message and refuses any version other than <see cref="IpcContract.ApiVersion"/>.
/// </summary>
public sealed class IpcClientGuard
{
    /// <summary>Message when the provider is absent.</summary>
    public const string NotLoadedMessage = "LunaGilTracker not loaded";

    private readonly Func<int> _apiVersion;
    private readonly Func<Exception, bool> _isNotReady;

    /// <summary>Create the guard.</summary>
    /// <param name="apiVersion">Calls the ApiVersion gate.</param>
    /// <param name="isNotReady">True for the exception the IPC layer throws when no provider exists.</param>
    public IpcClientGuard(Func<int> apiVersion, Func<Exception, bool> isNotReady)
    {
        _apiVersion = apiVersion;
        _isNotReady = isNotReady;
    }

    /// <summary>Run a gate call after checking the version.</summary>
    /// <param name="invoke">The call.</param>
    /// <returns>The outcome; never throws.</returns>
    public IpcClientResult Call(Func<string> invoke)
    {
        try
        {
            var version = _apiVersion();
            if (version != IpcContract.ApiVersion)
            {
                return Fail($"LunaGilTracker speaks IPC version {version}; this plugin needs version {IpcContract.ApiVersion}.");
            }

            return new IpcClientResult(true, invoke(), string.Empty);
        }
        catch (Exception ex)
        {
            return Fail(_isNotReady(ex) ? NotLoadedMessage : "LunaGilTracker could not answer that request.");
        }
    }

    private static IpcClientResult Fail(string message) => new(false, string.Empty, message);
}
