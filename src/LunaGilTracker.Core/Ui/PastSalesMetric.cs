using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ui;

/// <summary>
/// Which of a day's three prices the past-sales graphs plot (1.12.0.0). The window's "Show" box picks one; it is not saved, and each
/// window opens on <see cref="Lowest"/>.
/// </summary>
public enum PastSalesMetric
{
    /// <summary>The cheapest sale of the day.</summary>
    Lowest,

    /// <summary>The middle sale price of the day.</summary>
    Median,

    /// <summary>The dearest sale of the day.</summary>
    Highest,
}

/// <summary>The words and the value behind each <see cref="PastSalesMetric"/>.</summary>
public static class PastSalesMetrics
{
    /// <summary>Every choice, in the order the box lists them.</summary>
    public static readonly IReadOnlyList<PastSalesMetric> All = new[] { PastSalesMetric.Lowest, PastSalesMetric.Median, PastSalesMetric.Highest };

    /// <summary>The price a day contributes to a graph.</summary>
    /// <param name="day">The day.</param>
    /// <param name="metric">The choice.</param>
    /// <returns>Its low, median or high.</returns>
    public static long ValueOf(SaleDayValue day, PastSalesMetric metric) => metric switch
    {
        PastSalesMetric.Lowest => day.Low,
        PastSalesMetric.Highest => day.High,
        _ => day.Median,
    };

    /// <summary>The word for a choice, as the box and the graph title write it.</summary>
    /// <param name="metric">The choice.</param>
    /// <returns>"Lowest", "Median" or "Highest".</returns>
    public static string Label(PastSalesMetric metric) => metric switch
    {
        PastSalesMetric.Lowest => "Lowest",
        PastSalesMetric.Highest => "Highest",
        _ => "Median",
    };
}
