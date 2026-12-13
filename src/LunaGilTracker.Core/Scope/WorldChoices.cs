using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Universalis;

namespace LunaGilTracker.Core.Scope;

/// <summary>One entry in the world dropdown.</summary>
/// <param name="Id">The world id.</param>
/// <param name="Name">The world name.</param>
/// <param name="Label">The text shown: the name, or the name plus a home mark.</param>
/// <param name="IsHome">True for the player's home world.</param>
public sealed record WorldChoice(uint Id, string Name, string Label, bool IsHome);

/// <summary>Builds the flat list of worlds a player can pick as a scope, and maps it to and from saved names.</summary>
public static class WorldChoices
{
    /// <summary>Builds the list.</summary>
    /// <param name="worlds">Every world the game knows.</param>
    /// <param name="knownDataCenters">Universalis's data-center list, or null when not known.</param>
    /// <param name="homeWorldId">The home world id, or null.</param>
    /// <returns>The choices.</returns>
    public static IReadOnlyList<WorldChoice> Build(
        IReadOnlyList<WorldRecord> worlds, IReadOnlyList<DataCenterInfo>? knownDataCenters, uint? homeWorldId)
    {
        var pub = worlds.Where(w => w.IsPublic && !string.IsNullOrWhiteSpace(w.Name)).ToList();
        var kept = pub;
        if (knownDataCenters is { Count: > 0 })
        {
            var listed = new HashSet<int>(knownDataCenters.SelectMany(d => d.WorldIds));
            var filtered = pub.Where(w => w.Id <= int.MaxValue && listed.Contains((int)w.Id)).ToList();
            if (filtered.Count > 0)
            {
                kept = filtered;
            }
        }

        return kept
            .GroupBy(w => w.Id)
            .Select(g => g.First())
            .Select(w =>
            {
                var name = w.Name.Trim();
                var home = homeWorldId == w.Id;
                return new WorldChoice(w.Id, name, home ? name + " (home)" : name, home);
            })
            .OrderBy(c => c.IsHome ? 0 : 1)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Finds the choice for a saved scope name.</summary>
    /// <param name="savedScopeName">The saved name; blank means home.</param>
    /// <param name="choices">The offered choices.</param>
    /// <param name="homeWorldId">The home world id, or null.</param>
    /// <returns>The choice, or null.</returns>
    public static WorldChoice? Resolve(string? savedScopeName, IReadOnlyList<WorldChoice> choices, uint? homeWorldId)
    {
        var name = savedScopeName?.Trim() ?? string.Empty;
        if (name.Length > 0)
        {
            var match = choices.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }
        }

        return homeWorldId is { } id ? choices.FirstOrDefault(c => c.Id == id) : null;
    }

    /// <summary>The scope name to save for a choice: empty for home.</summary>
    /// <param name="choice">The choice.</param>
    /// <returns>The name to save.</returns>
    public static string ScopeNameFor(WorldChoice choice) => choice.IsHome ? string.Empty : choice.Name;
}
