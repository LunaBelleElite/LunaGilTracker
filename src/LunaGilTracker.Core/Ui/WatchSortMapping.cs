using LunaPluginsLibrary.Tables;

namespace LunaGilTracker.Core.Ui;

/// <summary>
/// Maps the watch list's saved sort (a <see cref="WatchColumn"/> NAME in the settings) to the display column index the library
/// table uses, and back. The display order is not the enum order, so the enum number must never be used as the index.
/// </summary>
public static class WatchSortMapping
{
    /// <summary>The saved names in the order the columns are drawn: Item, Target, Current lowest, Last sale, Sales/day, Typical, Flag, Data age, Last checked.</summary>
    public static IReadOnlyList<string> DisplayNames { get; } = new[]
    {
        nameof(WatchColumn.Item), nameof(WatchColumn.Target), nameof(WatchColumn.Current), nameof(WatchColumn.LastSale),
        nameof(WatchColumn.SalesPerDay), nameof(WatchColumn.Typical), nameof(WatchColumn.Flag), nameof(WatchColumn.DataAge),
        nameof(WatchColumn.LastChecked),
    };

    /// <summary>The display index of a saved column name, or -1 for "" (natural order), null or a name that is not a column.</summary>
    /// <param name="name">The saved name.</param>
    /// <returns>The index, or -1.</returns>
    public static int IndexOf(string? name)
    {
        for (var i = 0; i < DisplayNames.Count; i++)
        {
            if (string.Equals(DisplayNames[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The levels to start the table with: one level for a known name, otherwise none (the natural order).</summary>
    /// <param name="name">The saved column name.</param>
    /// <param name="descending">The saved direction.</param>
    /// <returns>One level, or <see cref="TableSortLevels.Empty"/>.</returns>
    public static TableSortLevels StartLevels(string? name, bool descending)
    {
        var at = IndexOf(name);
        return at < 0 ? TableSortLevels.Empty : TableSortLevels.FromLegacy(new TableSortChoice(at, descending));
    }

    /// <summary>The settings values for the table's levels: the primary column's name and direction, or "" and false when unsorted.</summary>
    /// <param name="levels">The levels the table reports.</param>
    /// <returns>The name and direction to save.</returns>
    public static (string Name, bool Descending) ToSettings(TableSortLevels levels)
    {
        if (levels.Primary is { } p && p.Column >= 0 && p.Column < DisplayNames.Count)
        {
            return (DisplayNames[p.Column], p.Descending);
        }

        return (string.Empty, false);
    }
}
