using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Models;
using Lumina.Excel.Sheets;

namespace LunaGilTracker.Adapters;

/// <summary>World names from the player state and the World sheet. Names are null when the player is not loaded.</summary>
public sealed class DalamudWorldData : IWorldInfo
{
    private readonly IPlayerState _playerState;
    private readonly IDataManager _data;
    private readonly IPluginLog _log;
    private IReadOnlyList<string>? _worldNames;
    private IReadOnlyList<WorldRecord>? _worlds;

    /// <summary>Creates the adapter.</summary>
    /// <param name="playerState">The player state.</param>
    /// <param name="data">The game data service.</param>
    /// <param name="log">The plugin log.</param>
    public DalamudWorldData(IPlayerState playerState, IDataManager data, IPluginLog log)
    {
        _playerState = playerState;
        _data = data;
        _log = log;
    }

    /// <inheritdoc />
    public string? HomeWorldName => Read(() => _playerState.HomeWorld.Value.Name.ExtractText());

    /// <inheritdoc />
    public string? CurrentWorldName => Read(() => _playerState.CurrentWorld.Value.Name.ExtractText());

    /// <inheritdoc />
    public uint? HomeWorldId
    {
        get
        {
            try
            {
                return _playerState.IsLoaded && _playerState.HomeWorld.RowId != 0 ? _playerState.HomeWorld.RowId : null;
            }
            catch (Exception ex)
            {
                _log.Warning("[LGT] could not read the player's home world id: {Error}", LogScrub.Error(ex));
                return null;
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> WorldNames => _worldNames ??= Load();

    /// <inheritdoc />
    public IReadOnlyList<WorldRecord> Worlds
    {
        get
        {
            var worlds = _worlds ??= LoadRecords();
            LogHomeOnce(worlds);
            return worlds;
        }
    }

    private string? Read(Func<string> get)
    {
        try
        {
            if (!_playerState.IsLoaded)
            {
                return null;
            }

            var name = get();
            return name.Length == 0 ? null : name;
        }
        catch (Exception ex)
        {
            _log.Warning("[LGT] could not read the player's world: {Error}", LogScrub.Error(ex));
            return null;
        }
    }

    // Region row ids of the WorldRegionGroup sheet (the row id World.DataCenter -> WorldDCGroupType.Region points at),
    // mapped to the Universalis region names. VERIFIED 2026-12-11 by reading the installed game's sheets offline
    // (1 Japan, 2 North America, 3 Europe, 4 Oceania; 5 China, 6 Korea, 7 NA Cloud, 8 Traditional Chinese regions).
    // Rows 5 to 8 are deliberately absent: they are not regions the travel reach covers, so they stay blank.
    // Anything not in this table yields a blank Region, never a guessed one.
    private static readonly IReadOnlyDictionary<uint, string> RegionNames = new Dictionary<uint, string>
    {
        [1] = "Japan",
        [2] = "North-America",
        [3] = "Europe",
        [4] = "Oceania",
    };

    private static string RegionName(uint region) => RegionNames.TryGetValue(region, out var name) ? name : string.Empty;

    private bool _homeLogged;

    // Writes the home world's group name and region id once, so the table above can be checked against the live game.
    private void LogHomeOnce(IReadOnlyList<WorldRecord> worlds)
    {
        if (_homeLogged)
        {
            return;
        }

        var id = HomeWorldId;
        if (id is null)
        {
            return;
        }

        _homeLogged = true;
        try
        {
            var home = _data.GetExcelSheet<World>().GetRow(id.Value);
            var group = home.DataCenter.IsValid ? home.DataCenter.Value : default;
            var record = worlds.FirstOrDefault(w => w.Id == id.Value);
            _log.Information(
                "[LGT] home world {0}: group \"{1}\", region id {2}, region \"{3}\"",
                record?.Name ?? home.Name.ExtractText(),
                home.DataCenter.IsValid ? group.Name.ExtractText() : string.Empty,
                home.DataCenter.IsValid ? group.Region.RowId : 0u,
                record?.Region ?? string.Empty);
        }
        catch (Exception ex)
        {
            _log.Warning("[LGT] could not describe the home world's region: {Error}", LogScrub.Error(ex));
        }
    }

    private IReadOnlyList<WorldRecord> LoadRecords()
    {
        try
        {
            var list = new List<WorldRecord>();
            foreach (var w in _data.GetExcelSheet<World>())
            {
                var name = w.Name.ExtractText();
                if (name.Length == 0)
                {
                    continue;
                }

                var group = w.DataCenter.IsValid ? w.DataCenter.Value : default;
                list.Add(new WorldRecord(
                    w.RowId,
                    name,
                    w.DataCenter.IsValid ? group.Name.ExtractText() : string.Empty,
                    w.DataCenter.IsValid ? RegionName(group.Region.RowId) : string.Empty,
                    w.IsPublic));
            }

            return list;
        }
        catch (Exception ex)
        {
            _log.Warning("[LGT] could not read the World sheet records: {Error}", LogScrub.Error(ex));
            return Array.Empty<WorldRecord>();
        }
    }

    private IReadOnlyList<string> Load()
    {
        try
        {
            var names = _data.GetExcelSheet<World>()
                .Where(w => w.IsPublic)
                .Select(w => w.Name.ExtractText())
                .Where(n => n.Length > 0)
                .ToList();
            return names.Count == 0 ? Array.Empty<string>() : names;
        }
        catch (Exception ex)
        {
            _log.Warning("[LGT] could not read the World sheet: {Error}", LogScrub.Error(ex));
            return Array.Empty<string>();
        }
    }
}
