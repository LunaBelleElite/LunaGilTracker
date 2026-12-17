using LunaPluginsLibrary.Tables;

namespace LunaGilTracker.Core.Ui;

/// <summary>
/// ImGui keeps its own copy of a table's sort. On the table's first frame the library can adopt that copy over the sort the plugin
/// asked for from its saved settings (or clear it, when ImGui had the sorted column hidden), without telling the plugin. This holds
/// the one decision a window makes once, after the first frame that really drew the table: put the saved sort back or leave it.
/// </summary>
public static class SavedSortRepush
{
    /// <summary>
    /// True when the saved sort should be pushed into the table again: the table has drawn at least once, this has not been done
    /// before, and the sort the table shows is not the sort the settings name.
    /// </summary>
    /// <param name="alreadyDone">True once the window has taken its one look (whether or not it pushed).</param>
    /// <param name="tableDrawn">True when the table's last Draw really ran (the table began), so the library has read ImGui's sort.</param>
    /// <param name="current">The levels the table shows now.</param>
    /// <param name="saved">The levels the saved settings name (empty when unsorted, or when the saved column is hidden).</param>
    /// <returns>True to call SetLevels with the saved levels.</returns>
    public static bool ShouldRepush(bool alreadyDone, bool tableDrawn, TableSortLevels current, TableSortLevels saved)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(saved);
        return !alreadyDone && tableDrawn && !current.Equals(saved);
    }
}
