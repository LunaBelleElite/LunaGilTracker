namespace LunaGilTracker.Core.Abstractions;

/// <summary>Maps item ids to names and back, without a game-data library in Core.</summary>
public interface IItemNames
{
    /// <summary>The display name of an item.</summary>
    /// <param name="itemId">The item.</param>
    /// <returns>The name.</returns>
    string NameOf(uint itemId);

    /// <summary>Finds items whose name contains <paramref name="text"/>.</summary>
    /// <param name="text">The search text.</param>
    /// <param name="max">The most results to return.</param>
    /// <returns>Matching items.</returns>
    IReadOnlyList<(uint Id, string Name)> Find(string text, int max);
}
