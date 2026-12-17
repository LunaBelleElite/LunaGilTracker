using LunaPluginsLibrary.Tables;

namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>
/// The order of the Rewards table, which has a subtotal row above each group: lines sort inside their group, the subtotal
/// stays directly above its group's lines, and sorting by the Group column moves the groups (with their subtotals).
/// </summary>
public static class RewardGroupedOrder
{
    /// <summary>The index of the Group column in the Rewards table.</summary>
    public const int GroupColumn = 0;

    /// <summary>
    /// The order the groups are listed in. Unsorted, or sorted by any column but Group: the order they first appear in.
    /// Sorted by Group: by the group's shown name, ignoring case, ascending or descending.
    /// </summary>
    /// <param name="present">The group of each line, in line order; repeats are fine.</param>
    /// <param name="levels">The table's sort levels.</param>
    /// <returns>Each group once, in the order to list them.</returns>
    public static IReadOnlyList<RewardGroup> GroupOrder(IEnumerable<RewardGroup> present, TableSortLevels levels)
    {
        var groups = present.Distinct().ToList();
        if (levels.Primary is not { Column: GroupColumn } primary)
        {
            return groups;
        }

        groups.Sort((a, b) =>
        {
            var by = string.Compare(RewardGroups.Name(a), RewardGroups.Name(b), StringComparison.OrdinalIgnoreCase);
            return primary.Descending ? -by : by;
        });
        return groups;
    }

    /// <summary>
    /// Arranges the table: for each group, its subtotal row and then its lines in the order <paramref name="sortWithin"/> gives them.
    /// A group with no lines gets no subtotal. At most <paramref name="maxLines"/> lines are kept (0 or less keeps all), counted after
    /// the sort, and subtotal rows do not count toward that.
    /// </summary>
    /// <typeparam name="T">The table row type: a reward line or a subtotal.</typeparam>
    /// <param name="lines">The reward lines only, in their natural order.</param>
    /// <param name="levels">The table's sort levels.</param>
    /// <param name="groupOf">The group of a line.</param>
    /// <param name="subtotal">The subtotal row of a group.</param>
    /// <param name="sortWithin">Sorts the lines of one group by the table's levels; it never sees a subtotal row.</param>
    /// <param name="maxLines">The most lines to keep, or 0 for all.</param>
    /// <returns>The rows to draw.</returns>
    public static List<T> Arrange<T>(
        IReadOnlyList<T> lines, TableSortLevels levels, Func<T, RewardGroup> groupOf, Func<RewardGroup, T> subtotal,
        Func<IReadOnlyList<T>, IReadOnlyList<T>> sortWithin, int maxLines)
    {
        var rows = new List<T>(lines.Count + 3);
        var kept = 0;
        foreach (var group in GroupOrder(lines.Select(groupOf), levels))
        {
            if (maxLines > 0 && kept >= maxLines)
            {
                break;
            }

            var inGroup = sortWithin(lines.Where(l => groupOf(l) == group).ToList());
            rows.Add(subtotal(group));
            foreach (var line in inGroup)
            {
                if (maxLines > 0 && kept >= maxLines)
                {
                    break;
                }

                rows.Add(line);
                kept++;
            }
        }

        return rows;
    }
}
