namespace LunaGilTracker.Core.Numerics;

/// <summary>Median helper. The namespace is not <c>Math</c> so <c>System.Math</c> stays reachable.</summary>
public static class Median
{
    /// <summary>
    /// Median of whole-gil values. An even count gives the mean of the middle two, truncated toward zero.
    /// </summary>
    /// <param name="values">The values, in any order.</param>
    /// <returns>The median.</returns>
    /// <exception cref="ArgumentException">When <paramref name="values"/> is empty.</exception>
    public static long Of(IEnumerable<long> values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        if (sorted.Length == 0)
        {
            throw new ArgumentException("Median of an empty sequence is undefined.", nameof(values));
        }

        var mid = sorted.Length / 2;
        if (sorted.Length % 2 == 1)
        {
            return sorted[mid];
        }

        // Int128 so the sum cannot overflow; integer division truncates toward zero.
        return (long)(((Int128)sorted[mid - 1] + sorted[mid]) / 2);
    }
}
