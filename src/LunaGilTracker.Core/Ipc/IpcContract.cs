namespace LunaGilTracker.Core.Ipc;

/// <summary>One IPC gate: its name and the type arguments both sides must use.</summary>
/// <param name="Name">The registered gate name.</param>
/// <param name="TypeArguments">The type-argument list as text, result type last.</param>
/// <param name="Summary">What the gate answers.</param>
public sealed record IpcGate(string Name, string TypeArguments, string Summary);

/// <summary>
/// The one table that holds the v1 IPC contract. Scope arguments are a scope kind
/// (World, DataCenter or Region) and a scope name; empty for both means the home world.
/// </summary>
public static class IpcContract
{
    /// <summary>The contract version.</summary>
    public const int ApiVersion = 1;

    /// <summary>Name of the version gate.</summary>
    public const string ApiVersionGate = "LunaGilTracker.ApiVersion";

    /// <summary>Name of the latest-price gate.</summary>
    public const string GetLatestPriceGate = "LunaGilTracker.GetLatestPrice";

    /// <summary>Name of the history gate.</summary>
    public const string GetHistoryGate = "LunaGilTracker.GetHistory";

    /// <summary>Name of the flag-state gate.</summary>
    public const string GetFlagStateGate = "LunaGilTracker.GetFlagState";

    /// <summary>Name of the watch-list gate.</summary>
    public const string GetWatchListGate = "LunaGilTracker.GetWatchList";

    /// <summary>Every gate, in registration order.</summary>
    public static IReadOnlyList<IpcGate> Gates { get; } = new[]
    {
        new IpcGate(ApiVersionGate, "int", "The contract version."),
        new IpcGate(GetLatestPriceGate, "uint, string, string, string", "Latest price JSON for (itemId, scopeKind, scopeName)."),
        new IpcGate(GetHistoryGate, "uint, string, string, int, string", "Per-day history JSON for (itemId, scopeKind, scopeName, days)."),
        new IpcGate(GetFlagStateGate, "uint, string, string, string", "Sale-flag JSON for (itemId, scopeKind, scopeName)."),
        new IpcGate(GetWatchListGate, "string", "The watch list as a JSON array."),
    };
}
