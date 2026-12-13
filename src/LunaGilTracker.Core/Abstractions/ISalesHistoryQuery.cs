using LunaGilTracker.Core.History;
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

    /// <summary>True when past sales for this item on this world were downloaded, not only seen in game.</summary>
    /// <param name="scope">The world.</param>
    /// <param name="itemId">The item id.</param>
    /// <returns>True when a downloaded line is stored.</returns>
    bool HasDownloadedSales(MarketScope scope, uint itemId);

    /// <summary>The first UTC day the downloaded past sales for this item on this world cover.</summary>
    /// <param name="scope">The world.</param>
    /// <param name="itemId">The item id.</param>
    /// <returns>The day, or null when there is no record of it.</returns>
    DateOnly? DownloadedSince(MarketScope scope, uint itemId) => null;

    /// <summary>What the last read of one item's stored file found, so an unreadable file does not pass for an empty one.</summary>
    /// <param name="scope">The world.</param>
    /// <param name="itemId">The item id.</param>
    /// <returns>Ok when the file was read, when there is none, or when the source cannot tell.</returns>
    HistoryReadStatus LastReadStatus(MarketScope scope, uint itemId) => HistoryReadStatus.Ok;
}
