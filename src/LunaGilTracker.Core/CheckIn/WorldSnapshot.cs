using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.CheckIn;

/// <summary>
/// An immutable copy of the game's world data, taken once on the caller's own thread (the game's framework thread) and
/// handed to <see cref="CheckInService.RunAsync(IReadOnlyList{WatchEntry}, Cache.ForceSet, CheckConfirmation, IProgress{CheckProgress}?, WorldSnapshot?, System.Threading.CancellationToken)"/>.
/// A run given one reads neither the live world source nor the home-world delegate at all, so nothing is read from the
/// thread pool after the run's first wait. Take it with <see cref="CheckInService.SnapshotWorld"/>.
/// </summary>
public sealed class WorldSnapshot : IWorldInfo
{
    private WorldSnapshot(
        bool hasWorldInfo, string? homeWorldName, uint? homeWorldId, string? currentWorldName,
        IReadOnlyList<string> worldNames, IReadOnlyList<WorldRecord> worlds, uint? homeWorldIdFallback)
    {
        HasWorldInfo = hasWorldInfo;
        HomeWorldName = homeWorldName;
        HomeWorldId = homeWorldId;
        CurrentWorldName = currentWorldName;
        WorldNames = worldNames;
        Worlds = worlds;
        HomeWorldIdFallback = homeWorldIdFallback;
    }

    /// <summary>True when a world source was there to copy; false stands for "no world data" (no travel reach, no own world).</summary>
    public bool HasWorldInfo { get; }

    /// <inheritdoc />
    public string? HomeWorldName { get; }

    /// <inheritdoc />
    public uint? HomeWorldId { get; }

    /// <inheritdoc />
    public string? CurrentWorldName { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> WorldNames { get; }

    /// <inheritdoc />
    public IReadOnlyList<WorldRecord> Worlds { get; }

    /// <summary>The value the service's home-world delegate gave when the snapshot was taken (used when the world source has no home world id).</summary>
    public uint? HomeWorldIdFallback { get; }

    /// <summary>Copies every value of a world source now, once.</summary>
    /// <param name="world">The live world source, or null for none.</param>
    /// <param name="homeWorldId">The home world id the caller's delegate gives now, or null.</param>
    /// <returns>The snapshot; later changes to <paramref name="world"/> do not reach it.</returns>
    public static WorldSnapshot Take(IWorldInfo? world, uint? homeWorldId) =>
        world is null
            ? new WorldSnapshot(false, null, null, null, Array.Empty<string>(), Array.Empty<WorldRecord>(), homeWorldId)
            : new WorldSnapshot(
                true,
                world.HomeWorldName,
                world.HomeWorldId,
                world.CurrentWorldName,
                (world.WorldNames ?? Array.Empty<string>()).ToArray(),
                (world.Worlds ?? Array.Empty<WorldRecord>()).ToArray(),
                homeWorldId);
}
