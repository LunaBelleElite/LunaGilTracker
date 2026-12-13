using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Universalis;

namespace LunaGilTracker.Core.Scope;

/// <summary>Builds the world choices once and hands back the same list until the world list, home world or data-center list changes.</summary>
public sealed class WorldChoiceCache
{
    private IReadOnlyList<WorldChoice>? _choices;
    private int _worldCount = -1;
    private uint? _home;
    private IReadOnlyList<DataCenterInfo>? _dcs;

    /// <summary>Gets the choices, rebuilding only on a change.</summary>
    /// <param name="worlds">Every world the game knows.</param>
    /// <param name="knownDataCenters">The last known data-center list, or null.</param>
    /// <param name="homeWorldId">The home world id, or null.</param>
    /// <returns>The choices; the same reference while nothing changed.</returns>
    public IReadOnlyList<WorldChoice> Get(IReadOnlyList<WorldRecord> worlds, IReadOnlyList<DataCenterInfo>? knownDataCenters, uint? homeWorldId)
    {
        if (_choices is not null && worlds.Count == _worldCount && homeWorldId == _home && ReferenceEquals(knownDataCenters, _dcs))
        {
            return _choices;
        }

        _choices = WorldChoices.Build(worlds, knownDataCenters, homeWorldId);
        _worldCount = worlds.Count;
        _home = homeWorldId;
        _dcs = knownDataCenters;
        return _choices;
    }
}
