using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Abstractions;

/// <summary>Stores each (scope, item) history as a list of lines.</summary>
public interface IHistoryStore
{
    /// <summary>Reads one item's lines; empty when there are none.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The stored lines.</returns>
    IReadOnlyList<HistoryLine> ReadItem(MarketScope scope, uint itemId);

    /// <summary>Replaces one item's lines.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="lines">The full new content.</param>
    void WriteItem(MarketScope scope, uint itemId, IReadOnlyList<HistoryLine> lines);

    /// <summary>Lists every (scope, item) that has a history.</summary>
    /// <returns>The stored keys.</returns>
    IEnumerable<(MarketScope Scope, uint ItemId)> ListItems();
}
