using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Abstractions;

/// <summary>Read-only price questions, the basis of the IPC surface.</summary>
public interface IPriceQuery
{
    /// <summary>The newest known price for an item at a scope.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The price, or null when none is known.</returns>
    LatestPrice? GetLatest(MarketScope scope, uint itemId);

    /// <summary>Per-day price figures for the last <paramref name="days"/> days.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="days">How many days back.</param>
    /// <returns>The day values.</returns>
    IReadOnlyList<DayValue> GetDays(MarketScope scope, uint itemId, int days);

    /// <summary>The current sale flags for an item at a scope.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The flags.</returns>
    IReadOnlyList<SaleFlag> GetFlags(MarketScope scope, uint itemId);

    /// <summary>The watch list.</summary>
    /// <returns>The entries.</returns>
    IReadOnlyList<WatchEntry> GetWatchList();
}
