using LunaGilTracker.Core.Ledger.Balance;

namespace LunaGilTracker.Core.Ledger.Sync;

/// <summary>The union of two sets of gil readings: by time and balance together, equal readings dropped, kept in time order.</summary>
public static class SnapshotUnion
{
    /// <summary>The incoming readings that are not in the existing ones (same instant and same balance count as equal), each only once, oldest first.</summary>
    /// <param name="existing">The readings already stored.</param>
    /// <param name="incoming">The readings to add.</param>
    /// <returns>The readings that are new.</returns>
    public static IReadOnlyList<GilSnapshot> Missing(IEnumerable<GilSnapshot> existing, IEnumerable<GilSnapshot> incoming)
    {
        var seen = existing.Select(s => (s.At.UtcTicks, s.Gil)).ToHashSet();
        var result = new List<GilSnapshot>();
        foreach (var s in incoming)
        {
            if (seen.Add((s.At.UtcTicks, s.Gil)))
            {
                result.Add(s);
            }
        }

        return result.OrderBy(s => s.At).ToList();
    }

    /// <summary>Every existing reading plus the missing incoming ones, in time order. Readings with the same instant keep the existing one first.</summary>
    /// <param name="existing">The readings already stored.</param>
    /// <param name="incoming">The readings to add.</param>
    /// <returns>The union, oldest first.</returns>
    public static IReadOnlyList<GilSnapshot> Merge(IEnumerable<GilSnapshot> existing, IEnumerable<GilSnapshot> incoming)
    {
        var have = existing.ToList();
        return have.Concat(Missing(have, incoming)).OrderBy(s => s.At).ToList();
    }
}
