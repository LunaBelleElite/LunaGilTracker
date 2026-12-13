namespace LunaGilTracker.Core.Models;

/// <summary>
/// One game world as plain values, so Core can reason about travel reach without the game framework.
/// <see cref="PhysicalDataCenter"/> is the game's own grouping, which is NOT a Universalis data-center
/// name and must never be sent to Universalis.
/// </summary>
/// <param name="Id">The world id.</param>
/// <param name="Name">The world name.</param>
/// <param name="PhysicalDataCenter">The game's physical data-center group name; blank when unknown.</param>
/// <param name="Region">The region name; blank when unknown (a blank region reaches nothing wider than its own group).</param>
/// <param name="IsPublic">True for a world a player can normally be on.</param>
public sealed record WorldRecord(
    uint Id,
    string Name,
    string PhysicalDataCenter,
    string Region,
    bool IsPublic);
