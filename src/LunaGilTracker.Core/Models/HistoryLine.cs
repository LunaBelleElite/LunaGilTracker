namespace LunaGilTracker.Core.Models;

/// <summary>One line of an item's history file. A closed hierarchy: <see cref="SnapLine"/>, <see cref="SaleLine"/>, <see cref="DayLine"/>.</summary>
public abstract record HistoryLine
{
    private protected HistoryLine()
    {
    }
}

/// <summary>A price snapshot line.</summary>
/// <param name="Snapshot">The snapshot.</param>
public sealed record SnapLine(PriceSnapshot Snapshot) : HistoryLine;

/// <summary>A sale record line.</summary>
/// <param name="Sale">The sale.</param>
public sealed record SaleLine(SaleRecord Sale) : HistoryLine;

/// <summary>A daily rollup line.</summary>
/// <param name="Rollup">The rollup.</param>
public sealed record DayLine(DayRollup Rollup) : HistoryLine;
