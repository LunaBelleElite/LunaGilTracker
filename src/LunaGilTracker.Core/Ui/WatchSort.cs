namespace LunaGilTracker.Core.Ui;

/// <summary>A sortable table column.</summary>
public enum WatchColumn
{
    /// <summary>Item name.</summary>
    Item,

    /// <summary>Target price.</summary>
    Target,

    /// <summary>Current lowest price.</summary>
    Current,

    /// <summary>Typical price.</summary>
    Typical,

    /// <summary>On-sale flag; ascending puts flagged rows first.</summary>
    Flag,

    /// <summary>Age of the price data; ascending puts the freshest first.</summary>
    DataAge,

    /// <summary>Our own last fetch; ascending puts the oldest check first.</summary>
    LastChecked,

    /// <summary>Price of the newest stored sale.</summary>
    LastSale,

    /// <summary>Sales per day over the last 30 full days.</summary>
    SalesPerDay,
}

/// <summary>Row ordering for the watch table.</summary>
public static class WatchSort
{
    /// <summary>The default order (user decision N2): flagged rows first, then by item name, then quality label, then item id, then scope kind, then scope name.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>A new list; the input is not changed.</returns>
    public static IReadOnlyList<WatchRow> Default(IEnumerable<WatchRow> rows)
    {
        var list = rows.ToList();
        list.Sort(CompareDefault);
        return list;
    }

    /// <summary>Sorts by a column. Rows with no value in that column go last in either direction; ties fall back to the default order.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="column">The column.</param>
    /// <param name="descending">True for descending.</param>
    /// <returns>A new list; the input is not changed.</returns>
    public static IReadOnlyList<WatchRow> Sort(IEnumerable<WatchRow> rows, WatchColumn column, bool descending)
    {
        var list = rows.ToList();
        list.Sort((a, b) =>
        {
            var c = CompareColumn(a, b, column, descending);
            return c != 0 ? c : CompareDefault(a, b);
        });
        return list;
    }

    private static int CompareDefault(WatchRow a, WatchRow b)
    {
        var c = b.IsFlagged.CompareTo(a.IsFlagged);
        if (c != 0)
        {
            return c;
        }

        c = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
        if (c != 0)
        {
            return c;
        }

        c = StringComparer.OrdinalIgnoreCase.Compare(a.QualityLabel, b.QualityLabel);
        if (c != 0)
        {
            return c;
        }

        c = a.Entry.ItemId.CompareTo(b.Entry.ItemId);
        if (c != 0)
        {
            return c;
        }

        // Sweep F9 (2026-12-12): the same item and quality in several scopes must not be left to the unstable sort.
        c = a.Entry.Scope.Kind.CompareTo(b.Entry.Scope.Kind);
        return c != 0 ? c : StringComparer.OrdinalIgnoreCase.Compare((a.Entry.Scope.Name ?? string.Empty).Trim(), (b.Entry.Scope.Name ?? string.Empty).Trim());
    }

    private static int CompareColumn(WatchRow a, WatchRow b, WatchColumn column, bool descending) => column switch
    {
        WatchColumn.Item => Directed(StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name), descending),
        WatchColumn.Target => Nullable(a.Target, b.Target, descending),
        WatchColumn.Current => Nullable(a.Current, b.Current, descending),
        WatchColumn.Typical => Nullable(a.Typical, b.Typical, descending),
        WatchColumn.DataAge => Nullable(a.DataAge, b.DataAge, descending),
        WatchColumn.LastChecked => Nullable(a.LastChecked, b.LastChecked, descending),
        WatchColumn.LastSale => Nullable(a.LastSale, b.LastSale, descending),
        WatchColumn.SalesPerDay => Nullable(a.SalesPerDay, b.SalesPerDay, descending),
        WatchColumn.Flag => Directed(b.IsFlagged.CompareTo(a.IsFlagged), descending),
        _ => 0,
    };

    private static int Directed(int c, bool descending) => descending ? -c : c;

    private static int Nullable<T>(T? a, T? b, bool descending)
        where T : struct, IComparable<T>
    {
        if (a is null || b is null)
        {
            return a is null ? (b is null ? 0 : 1) : -1;
        }

        return Directed(a.Value.CompareTo(b.Value), descending);
    }
}
