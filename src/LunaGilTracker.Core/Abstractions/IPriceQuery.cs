using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Abstractions;

/// <summary>Read-only price questions, the basis of the IPC surface.</summary>
public interface IPriceQuery
{
    /// <summary>The newest known price for an item at a scope, of either quality. A sold-out quality (a newer look with no price,
    /// by Universalis data at least as new as the price) has none; its older prices are not used.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The price, or null when none is known.</returns>
    LatestPrice? GetLatest(MarketScope scope, uint itemId);

    /// <summary>The newest known price for one watched quality of an item at a scope. NQ/HQ takes the cheaper of the newest NQ and newest HQ price,
    /// except that one past the stale limit does not compete with one within it; its key says which quality it is.
    /// A sold-out quality (a newer look with no price, by Universalis data at least as new as the price) has none.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="quality">The entry's quality.</param>
    /// <returns>The price, or null when none is known for that quality.</returns>
    LatestPrice? GetLatest(MarketScope scope, uint itemId, WatchQuality quality);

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

    /// <summary>The current sale flags for one watched quality of an item at a scope: an entry's identity is item, quality and scope.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="quality">The entry's quality.</param>
    /// <returns>That entry's flags: one for NQ or HQ, two for NQ/HQ.</returns>
    IReadOnlyList<SaleFlag> GetFlags(MarketScope scope, uint itemId, WatchQuality quality);

    /// <summary>The watch list.</summary>
    /// <returns>The entries.</returns>
    IReadOnlyList<WatchEntry> GetWatchList();
}
