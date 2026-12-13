namespace LunaGilTracker.Core.Ledger.Accounting;

/// <summary>
/// Finds which of several amounts add up to a target exactly, so one gil change can be shared out across several messages
/// or trades (or several changes gathered under one message) without leaving any part unaccounted. Pure and bounded.
/// </summary>
internal static class GilSums
{
    /// <summary>The most amounts ever searched; the caller passes the nearest ones first.</summary>
    internal const int MaxPool = 12;

    /// <summary>
    /// The smallest set of amounts whose sum is exactly <paramref name="target"/>: fewest members first, then the earliest
    /// in the given order (so the caller's nearest-first order wins a tie). A sum that would pass the 64-bit limit is never a match, so absurd amounts cannot wrap or fake one.
    /// </summary>
    /// <param name="amounts">The candidate amounts (positive), nearest first. Only the first <see cref="MaxPool"/> are used.</param>
    /// <param name="target">The amount to reach (positive).</param>
    /// <param name="minSize">The fewest members allowed (at least 1).</param>
    /// <param name="maxSize">The most members allowed.</param>
    /// <returns>The chosen indexes in ascending order, or null when no such set exists.</returns>
    internal static IReadOnlyList<int>? Find(IReadOnlyList<long> amounts, long target, int minSize, int maxSize)
    {
        var n = Math.Min(amounts.Count, MaxPool);
        if (target <= 0 || n == 0)
        {
            return null;
        }

        minSize = Math.Max(1, minSize);
        maxSize = Math.Min(maxSize, n);
        for (var size = minSize; size <= maxSize; size++)
        {
            var pick = new int[size];
            if (Search(amounts, target, pick, 0, 0, 0L, n))
            {
                return pick;
            }
        }

        return null;
    }

    private static bool Search(IReadOnlyList<long> amounts, long target, int[] pick, int depth, int from, long sum, int n)
    {
        if (depth == pick.Length)
        {
            return sum == target;
        }

        for (var i = from; i <= n - (pick.Length - depth); i++)
        {
            if (amounts[i] <= 0)
            {
                continue;
            }

            if (sum > long.MaxValue - amounts[i])
            {
                continue; // a sum past the 64-bit limit is no sum: saturating it could fake a match (OI-93)
            }

            var next = sum + amounts[i];
            if (next > target)
            {
                continue;
            }

            pick[depth] = i;
            if (Search(amounts, target, pick, depth + 1, i + 1, next, n))
            {
                return true;
            }
        }

        return false;
    }
}
