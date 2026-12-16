namespace LunaGilTracker.Core.CrossWorld;

/// <summary>A sortable column of the per-world table in the prices-across-worlds window.</summary>
public enum CrossWorldColumn
{
    /// <summary>World name.</summary>
    World,

    /// <summary>The lowest listing.</summary>
    Lowest,

    /// <summary>The price of the newest stored sale.</summary>
    LastSale,

    /// <summary>The median over the period.</summary>
    Median,

    /// <summary>Sales per day over the period.</summary>
    SalesPerDay,

    /// <summary>Age of the newest stored fact; ascending puts the freshest first.</summary>
    DataAge,
}

/// <summary>Row ordering for the per-world table in the prices-across-worlds window.</summary>
public static class CrossWorldSort
{
    /// <summary>The column the window sorts by when it opens.</summary>
    public const CrossWorldColumn DefaultColumn = CrossWorldColumn.Lowest;

    /// <summary>
    /// Sorts rows by a column. A row with no value in that column (no price, no data, NaN) goes last in either direction;
    /// ties are broken by world name, then world id, then the incoming order, so the result never depends on an unstable sort.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="column">The column.</param>
    /// <param name="descending">True for descending.</param>
    /// <returns>A new list; the input is not changed.</returns>
    public static IReadOnlyList<CrossWorldRow> Sort(IEnumerable<CrossWorldRow> rows, CrossWorldColumn column, bool descending)
    {
        var indexed = rows.Select((row, index) => (Row: row, Index: index)).ToList();
        indexed.Sort((a, b) =>
        {
            var c = CompareColumn(a.Row, b.Row, column, descending);
            if (c != 0)
            {
                return c;
            }

            c = StringComparer.OrdinalIgnoreCase.Compare(a.Row.World.Name, b.Row.World.Name);
            if (c != 0)
            {
                return c;
            }

            c = a.Row.World.Id.CompareTo(b.Row.World.Id);
            return c != 0 ? c : a.Index.CompareTo(b.Index);
        });
        return indexed.Select(x => x.Row).ToList();
    }

    private static int CompareColumn(CrossWorldRow a, CrossWorldRow b, CrossWorldColumn column, bool descending) => column switch
    {
        CrossWorldColumn.World => Directed(StringComparer.OrdinalIgnoreCase.Compare(a.World.Name, b.World.Name), descending),
        CrossWorldColumn.Lowest => Nullable(a.LowestListing, b.LowestListing, descending),
        CrossWorldColumn.LastSale => Nullable(a.LastSalePrice, b.LastSalePrice, descending),
        CrossWorldColumn.Median => Nullable(a.Median, b.Median, descending),
        CrossWorldColumn.SalesPerDay => Nullable(Finite(a.SalesPerDay), Finite(b.SalesPerDay), descending),
        CrossWorldColumn.DataAge => Nullable(a.DataAge, b.DataAge, descending),
        _ => 0,
    };

    private static double? Finite(double? value) => value is { } v && double.IsFinite(v) ? v : null;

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
