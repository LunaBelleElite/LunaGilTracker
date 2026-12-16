using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ui;

/// <summary>The columns of the history table, in the order they are drawn (1.12.1.0).</summary>
public enum PastSalesColumn
{
    /// <summary>The day.</summary>
    Date,

    /// <summary>NQ or HQ.</summary>
    Quality,

    /// <summary>The day's lowest price.</summary>
    Low,

    /// <summary>The day's median price.</summary>
    Median,

    /// <summary>The day's highest price.</summary>
    High,

    /// <summary>How many sales.</summary>
    Sales,

    /// <summary>How many items those sales moved.</summary>
    Units,
}

/// <summary>
/// The sort of the history table (1.12.1.0): click a header to sort by it, click again to flip, click a third time to return to the
/// default order (newest day first, NQ before HQ). Not saved; it only reorders the table rows, never the graphs.
/// </summary>
/// <param name="Column">The sorted column, or null for the default order.</param>
/// <param name="Descending">True when the largest (or latest) value comes first; ignored when <paramref name="Column"/> is null.</param>
public readonly record struct PastSalesSort(PastSalesColumn? Column, bool Descending)
{
    /// <summary>The default order: no column picked, newest day first.</summary>
    public static readonly PastSalesSort Default = new(null, true);

    /// <summary>The sort after a click on a header.</summary>
    /// <param name="column">The clicked column.</param>
    /// <returns>First click: that column, with the biggest first (the latest day, the dearest price). Second: reversed. Third: the default order.</returns>
    public PastSalesSort Click(PastSalesColumn column)
    {
        if (Column != column)
        {
            return new PastSalesSort(column, true);
        }

        return Descending ? new PastSalesSort(column, false) : Default;
    }

    /// <summary>The rows in this sort's order. Ties keep the default order (newest day first, NQ before HQ).</summary>
    /// <param name="rows">The rows as the read produced them, already in the default order.</param>
    /// <returns>The same rows, ordered; the input is not changed.</returns>
    public IReadOnlyList<SaleDayValue> Apply(IReadOnlyList<SaleDayValue> rows)
    {
        if (Column is not { } column)
        {
            return rows;
        }

        // OrderBy is stable, so equal values stay in the order they came in, which is the default order.
        return Descending
            ? rows.OrderByDescending(r => KeyOf(r, column)).ToList()
            : rows.OrderBy(r => KeyOf(r, column)).ToList();
    }

    /// <summary>The number a row is compared on for a column.</summary>
    /// <param name="row">The row.</param>
    /// <param name="column">The column.</param>
    /// <returns>The day number, the quality (NQ before HQ), or the figure.</returns>
    public static long KeyOf(SaleDayValue row, PastSalesColumn column) => column switch
    {
        PastSalesColumn.Date => row.Day.DayNumber,
        PastSalesColumn.Quality => row.Quality == Quality.Hq ? 1 : 0,
        PastSalesColumn.Low => row.Low,
        PastSalesColumn.Median => row.Median,
        PastSalesColumn.High => row.High,
        PastSalesColumn.Sales => row.Sales,
        _ => row.Units,
    };
}
