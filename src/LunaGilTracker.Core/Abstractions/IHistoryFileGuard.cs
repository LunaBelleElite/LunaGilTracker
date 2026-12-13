using LunaGilTracker.Core.History;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Abstractions;

/// <summary>
/// The file-safety side of a history store: what the last read found, and the two
/// "keep a copy before touching it" actions. <see cref="IHistoryStore"/> only moves lines,
/// so a file-backed store also implements this to let the writer follow the design's
/// .bad / newer-format rules (design-v0.1 sections 0 and 2).
/// </summary>
public interface IHistoryFileGuard
{
    /// <summary>What the most recent read of this item's file found, or null if it was never read or has no file.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The read report, or null.</returns>
    HistoryReadReport? LastReadReport(MarketScope scope, uint itemId);

    /// <summary>Copies the item's current file to a free .bad name, leaving the original in place.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    void MakeBadCopy(MarketScope scope, uint itemId);

    /// <summary>Renames an unreadable item file to a free .bad name so a fresh file can be started.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    void SetAside(MarketScope scope, uint itemId);
}
