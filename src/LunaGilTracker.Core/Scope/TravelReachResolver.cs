using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Scope;

/// <summary>How far a character can reach.</summary>
public enum TravelReachKind
{
    /// <summary>Every public world in the origin's region (a main-city aetheryte reaches the whole region).</summary>
    CrossWorld = 0,

    /// <summary>The cross-world set plus the groups Data Center Travel reaches from the origin's group.</summary>
    CrossDataCenter = 1,
}

/// <summary>The worlds a character can reach and the reasons for anything that could not be resolved.</summary>
/// <param name="Worlds">The reachable worlds, distinct by id, ordered by group, name and id.</param>
/// <param name="Notes">Plain-language reasons for anything unresolved or narrowed; empty when all was resolved.</param>
public sealed record TravelReach(IReadOnlyList<WorldRecord> Worlds, IReadOnlyList<string> Notes);

/// <summary>
/// Works out the travel reach from the HOME world (not the world the player is visiting). Written fresh
/// after the sibling shopping-list project's rules; the route table is the only place the game's travel
/// routes are written down, so a change is one edit.
/// </summary>
public static class TravelReachResolver
{
    private const string NorthAmericaGroup = "Aether";
    private const string EuropeGroup = "Chaos";
    private const string JapanGroup = "Elemental";
    private const string OceaniaGroup = "Materia";

    // Route table as of 2026-12-01 (sibling project's travel-scope notes): origin group -> groups added.
    // The North America and Europe route is called temporary; Oceania's real reach is unconfirmed.
    private static readonly Dictionary<string, string[]> Routes = new(StringComparer.OrdinalIgnoreCase)
    {
        [NorthAmericaGroup] = new[] { EuropeGroup, OceaniaGroup },
        [EuropeGroup] = new[] { NorthAmericaGroup, OceaniaGroup },
        [JapanGroup] = new[] { OceaniaGroup },
        [OceaniaGroup] = Array.Empty<string>(),
    };

    // Any other or blank origin group reaches Materia only, never anything wider.
    private static readonly string[] UnknownGroupRoute = { OceaniaGroup };

    /// <summary>Resolves the reach.</summary>
    /// <param name="kind">The reach kind.</param>
    /// <param name="homeWorldId">The home world id, or null when unknown.</param>
    /// <param name="worlds">Every world the game knows.</param>
    /// <returns>The reach; empty with a reason when the home world is unknown or not in the list.</returns>
    public static TravelReach Resolve(TravelReachKind kind, uint? homeWorldId, IReadOnlyList<WorldRecord> worlds)
    {
        var notes = new List<string>();
        if (homeWorldId is null)
        {
            notes.Add("Your home world isn't known yet, so no other worlds were added.");
            return new TravelReach(Array.Empty<WorldRecord>(), notes);
        }

        WorldRecord? origin = null;
        foreach (var w in worlds)
        {
            if (w is not null && w.Id == homeWorldId.Value)
            {
                origin = w;
                break;
            }
        }

        if (origin is null)
        {
            notes.Add("Your home world isn't in the game's world list, so no other worlds were added.");
            return new TravelReach(Array.Empty<WorldRecord>(), notes);
        }

        var region = (origin.Region ?? string.Empty).Trim();
        var group = (origin.PhysicalDataCenter ?? string.Empty).Trim();
        var picked = new Dictionary<uint, WorldRecord> { [origin.Id] = origin };

        if (region.Length == 0)
        {
            // Fail safe: never everything. The smallest safe set is the home world's own group.
            notes.Add("Your home world's region isn't known, so only its own data center was used.");
            if (group.Length == 0)
            {
                notes.Add("Your home world's data center isn't known either, so only the home world was used.");
            }
            else
            {
                AddGroups(picked, worlds, new[] { group });
            }

            return Finish(picked, notes);
        }

        foreach (var w in worlds)
        {
            if (w is not null && w.IsPublic && string.Equals((w.Region ?? string.Empty).Trim(), region, StringComparison.OrdinalIgnoreCase))
            {
                picked.TryAdd(w.Id, w);
            }
        }

        if (kind == TravelReachKind.CrossDataCenter)
        {
            if (!Routes.TryGetValue(group, out var added))
            {
                added = UnknownGroupRoute;
                notes.Add(group.Length == 0
                    ? "Your home world's data center isn't known, so only Materia was added to your region."
                    : $"No travel route is listed for {group}, so only Materia was added to your region.");
            }

            AddGroups(picked, worlds, added);
        }

        return Finish(picked, notes);
    }

    /// <summary>Resolves the reach from the home world of <paramref name="info"/>.</summary>
    /// <param name="kind">The reach kind.</param>
    /// <param name="info">The world data.</param>
    /// <returns>The reach.</returns>
    public static TravelReach Resolve(TravelReachKind kind, IWorldInfo info)
        => Resolve(kind, info.HomeWorldId, info.Worlds);

    private static void AddGroups(Dictionary<uint, WorldRecord> picked, IReadOnlyList<WorldRecord> worlds, IReadOnlyList<string> groups)
    {
        foreach (var w in worlds)
        {
            if (w is null || !w.IsPublic)
            {
                continue;
            }

            var g = (w.PhysicalDataCenter ?? string.Empty).Trim();
            foreach (var wanted in groups)
            {
                if (string.Equals(g, wanted, StringComparison.OrdinalIgnoreCase))
                {
                    picked.TryAdd(w.Id, w);
                    break;
                }
            }
        }
    }

    private static TravelReach Finish(Dictionary<uint, WorldRecord> picked, List<string> notes)
    {
        var ordered = picked.Values
            .OrderBy(w => w.PhysicalDataCenter ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(w => w.Name ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(w => w.Id)
            .ToList();
        return new TravelReach(ordered, notes);
    }
}
