namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>
/// Amount arithmetic for the ledger views that stops at <see cref="long.MaxValue"/> or <see cref="long.MinValue"/> instead of
/// throwing or wrapping. A hand-edited or merged file can carry any amount, and a view must still draw. The balance series, the labeler
/// and the amount matching use it too.
/// </summary>
internal static class Saturating
{
    /// <summary>Adds two amounts, stopping at the limits.</summary>
    /// <param name="a">The first amount.</param>
    /// <param name="b">The second amount.</param>
    /// <returns>The sum, or the limit it passed.</returns>
    public static long Add(long a, long b)
    {
        var sum = unchecked(a + b);
        return ((a ^ sum) & (b ^ sum)) < 0 ? (a < 0 ? long.MinValue : long.MaxValue) : sum;
    }

    /// <summary>Negates an amount; <see cref="long.MinValue"/> becomes <see cref="long.MaxValue"/> rather than itself.</summary>
    /// <param name="a">The amount.</param>
    /// <returns>The negated amount.</returns>
    public static long Neg(long a) => a == long.MinValue ? long.MaxValue : -a;

    /// <summary>The absolute value; <see cref="long.MinValue"/> becomes <see cref="long.MaxValue"/> rather than throwing.</summary>
    /// <param name="a">The amount.</param>
    /// <returns>The absolute amount.</returns>
    public static long Abs(long a) => a < 0 ? Neg(a) : a;

    /// <summary>Subtracts one amount from another, stopping at the limits.</summary>
    /// <param name="a">The amount to subtract from.</param>
    /// <param name="b">The amount to subtract.</param>
    /// <returns>The difference, or the limit it passed. A subtrahend of <see cref="long.MinValue"/> is handled apart, because its exact negation does not fit.</returns>
    public static long Sub(long a, long b) =>
        b == long.MinValue ? (a < 0 ? a + long.MaxValue + 1 : long.MaxValue) : Add(a, -b);

    /// <summary>Multiplies two amounts, stopping at the limits.</summary>
    /// <param name="a">The first factor.</param>
    /// <param name="b">The second factor.</param>
    /// <returns>The product, or the limit it passed (the sign follows the signs of the factors).</returns>
    public static long Mul(long a, long b)
    {
        var high = Math.BigMul(a, b, out var low);
        if ((high == 0 && low >= 0) || (high == -1 && low < 0))
        {
            return low;
        }

        return (a < 0) != (b < 0) ? long.MinValue : long.MaxValue;
    }

    /// <summary>
    /// The share <c>total * numerator / denominator</c>, rounded half away from zero, computed exactly (the product is held in a
    /// decimal, not a 64-bit number, so a share of a huge total is not clipped first). A share above 1 that passes the limits stops there.
    /// </summary>
    /// <param name="total">The amount to share.</param>
    /// <param name="numerator">The part of the whole.</param>
    /// <param name="denominator">The whole; must be above 0.</param>
    /// <returns>The share.</returns>
    public static long ScaledDiv(long total, int numerator, int denominator)
    {
        var share = Math.Round((decimal)total * numerator / denominator, MidpointRounding.AwayFromZero);
        return share >= long.MaxValue ? long.MaxValue : share <= long.MinValue ? long.MinValue : (long)share;
    }

    /// <summary>Adds two whole-number quantities, stopping at <see cref="int.MaxValue"/> or <see cref="int.MinValue"/>.</summary>
    /// <param name="a">The first quantity.</param>
    /// <param name="b">The second quantity.</param>
    /// <returns>The sum, or the limit it passed.</returns>
    public static int AddInt(int a, int b) => (int)Math.Clamp((long)a + b, int.MinValue, int.MaxValue);

    /// <summary>Sums whole-number quantities, stopping at <see cref="int.MaxValue"/> or <see cref="int.MinValue"/>.</summary>
    /// <param name="quantities">The quantities.</param>
    /// <returns>The sum.</returns>
    public static int SumInt(IEnumerable<int> quantities) => (int)Math.Clamp(quantities.Sum(q => (long)q), int.MinValue, int.MaxValue);

    /// <summary>Sums amounts, stopping at the limits at every step.</summary>
    /// <param name="amounts">The amounts.</param>
    /// <returns>The sum.</returns>
    public static long Sum(IEnumerable<long> amounts) => amounts.Aggregate(0L, Add);
}
