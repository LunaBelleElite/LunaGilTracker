using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Abstractions;

/// <summary>World names the game knows, without the game framework in Core.</summary>
public interface IWorldInfo
{
    /// <summary>The player's home world name, or null when not logged in.</summary>
    string? HomeWorldName { get; }

    /// <summary>The player's home world id, or null when not logged in.</summary>
    uint? HomeWorldId { get; }

    /// <summary>The world the player is currently on, or null when unknown.</summary>
    string? CurrentWorldName { get; }

    /// <summary>Every world name the game knows.</summary>
    IReadOnlyList<string> WorldNames { get; }

    /// <summary>Every world the game knows as plain values (id, name, physical group, region, public).</summary>
    IReadOnlyList<WorldRecord> Worlds { get; }
}
