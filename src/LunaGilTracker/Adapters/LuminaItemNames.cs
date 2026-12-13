using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using Lumina.Excel.Sheets;
using LunaGilTracker.Core.Diagnostics;

namespace LunaGilTracker.Adapters;

/// <summary>Item names from the Item sheet. The search index (marketable items only) is built on a background task; until it is ready, Find returns nothing.</summary>
public sealed class LuminaItemNames : IItemNames
{
    private readonly IDataManager _data;
    private readonly IPluginLog _log;
    private volatile IReadOnlyList<(uint Id, string Name)>? _index;

    /// <summary>Creates the adapter and starts building the index in the background.</summary>
    /// <param name="data">The game data service.</param>
    /// <param name="log">The plugin log.</param>
    public LuminaItemNames(IDataManager data, IPluginLog log)
    {
        _data = data;
        _log = log;
        Task.Run(Build);
    }

    /// <inheritdoc />
    public string NameOf(uint itemId)
    {
        try
        {
            var row = _data.GetExcelSheet<Item>().GetRowOrDefault(itemId);
            return row?.Name.ExtractText() ?? string.Empty;
        }
        catch (Exception ex)
        {
            _log.Warning("[LGT] item name lookup failed for {ItemId}: {Error}", itemId, LogScrub.Error(ex));
            return string.Empty;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<(uint Id, string Name)> Find(string text, int max)
    {
        var index = _index;
        if (index is null || max <= 0 || string.IsNullOrWhiteSpace(text))
        {
            return Array.Empty<(uint, string)>();
        }

        return index
            .Where(i => i.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Take(max)
            .ToList();
    }

    private void Build()
    {
        try
        {
            _index = _data.GetExcelSheet<Item>()
                .Where(i => i.ItemSearchCategory.RowId != 0)
                .Select(i => (i.RowId, Name: i.Name.ExtractText()))
                .Where(i => i.Name.Length > 0)
                .ToList();
        }
        catch (Exception ex)
        {
            _log.Error("[LGT] could not build the item name index: {Error}", LogScrub.Error(ex));
            _index = Array.Empty<(uint, string)>();
        }
    }
}
