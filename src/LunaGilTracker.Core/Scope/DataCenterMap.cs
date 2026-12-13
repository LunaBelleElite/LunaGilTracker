using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Universalis;

namespace LunaGilTracker.Core.Scope;

/// <summary>One Universalis data center to query and the reach worlds it holds.</summary>
/// <param name="Name">Universalis's own data-center name.</param>
/// <param name="WorldIds">The reach world ids it lists, ascending.</param>
public sealed record DataCenterScope(string Name, IReadOnlyList<uint> WorldIds);

/// <summary>The outcome of mapping worlds onto Universalis data centers.</summary>
/// <param name="DataCenters">The data centers to query, sorted by name (ordinal, ignoring case).</param>
/// <param name="Unlisted">Reach worlds no Universalis data center lists.</param>
/// <param name="Notes">Plain-language reasons.</param>
public sealed record DataCenterMapResult(
    IReadOnlyList<DataCenterScope> DataCenters,
    IReadOnlyList<WorldRecord> Unlisted,
    IReadOnlyList<string> Notes)
{
    /// <summary>True when no world matched any data center.</summary>
    public bool NoMatch => DataCenters.Count == 0;
}

/// <summary>
/// Maps world ids onto Universalis's own data-center list, by id only and never by name. The game's own
/// physical group name is never returned: it is a different grouping from Universalis's.
/// </summary>
public static class DataCenterMap
{
    /// <summary>The sentence reported when no world matched.</summary>
    public const string NoMatchNote = "Couldn't match your worlds to the market data service's data centers.";

    /// <summary>Maps the reach.</summary>
    /// <param name="reach">The reach worlds.</param>
    /// <param name="dataCenters">Universalis's data-center list.</param>
    /// <returns>The map.</returns>
    public static DataCenterMapResult Map(IReadOnlyList<WorldRecord> reach, IReadOnlyList<DataCenterInfo> dataCenters)
    {
        var notes = new List<string>();
        var owner = new Dictionary<uint, string>();
        foreach (var dc in dataCenters)
        {
            foreach (var id in dc.WorldIds)
            {
                if (id >= 0)
                {
                    owner.TryAdd((uint)id, dc.Name);
                }
            }
        }

        var byDc = new Dictionary<string, SortedSet<uint>>(StringComparer.OrdinalIgnoreCase);
        var unlisted = new List<WorldRecord>();
        var seen = new HashSet<uint>();
        foreach (var w in reach)
        {
            if (!seen.Add(w.Id))
            {
                continue;
            }

            if (owner.TryGetValue(w.Id, out var name))
            {
                if (!byDc.TryGetValue(name, out var set))
                {
                    byDc[name] = set = new SortedSet<uint>();
                }

                set.Add(w.Id);
            }
            else
            {
                unlisted.Add(w);
            }
        }

        var result = byDc
            .OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
            .Select(p => new DataCenterScope(p.Key, p.Value.ToList()))
            .ToList();

        if (result.Count == 0)
        {
            notes.Add(NoMatchNote);
        }
        else
        {
            foreach (var w in unlisted)
            {
                notes.Add($"The market data service doesn't list {w.Name}.");
            }
        }

        return new DataCenterMapResult(result, unlisted, notes);
    }
}
