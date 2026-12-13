using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Abstractions;

/// <summary>Read-only questions about stored sale days. Asking never sends a request and never writes.</summary>
public interface ISalesHistoryQuery
{
    /// <summary>One value per UTC day of sales for one world, one item and one quality, oldest first.</summary>
    /// <param name="scope">The world.</param>
    /// <param name="itemId">The item id.</param>
    /// <param name="quality">NQ or HQ.</param>
    /// <returns>The days; empty when nothing is stored.</returns>
    IReadOnlyList<SaleDayValue> GetSaleDays(MarketScope scope, uint itemId, Quality quality);
}
