namespace LunaGilTracker.Core.Ledger.Balance;

/// <summary>Which bucket widths suit which range.</summary>
public static class BucketPicker
{
    /// <summary>The bucket widths offered for a range.</summary>
    /// <param name="range">The range.</param>
    /// <returns>The allowed widths, narrowest first.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is not a defined value.</exception>
    public static IReadOnlyList<GilBucket> Allowed(GilRange range) => range switch
    {
        GilRange.Day => new[] { GilBucket.Hour },
        GilRange.Week => new[] { GilBucket.Hour, GilBucket.Day },
        GilRange.Month => new[] { GilBucket.Day, GilBucket.Week },
        GilRange.ThreeMonths => new[] { GilBucket.Day, GilBucket.Week },
        GilRange.Year => new[] { GilBucket.Week, GilBucket.Month },
        GilRange.AllTime => new[] { GilBucket.Week, GilBucket.Month },
        _ => throw new ArgumentOutOfRangeException(nameof(range), range, "Not a defined range."),
    };

    /// <summary>The width used when none is chosen.</summary>
    /// <param name="range">The range.</param>
    /// <returns>The default width.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is not a defined value.</exception>
    public static GilBucket Default(GilRange range) => range switch
    {
        GilRange.Day => GilBucket.Hour,
        GilRange.Week => GilBucket.Day,
        GilRange.Month => GilBucket.Day,
        GilRange.ThreeMonths => GilBucket.Week,
        GilRange.Year => GilBucket.Week,
        GilRange.AllTime => GilBucket.Month,
        _ => throw new ArgumentOutOfRangeException(nameof(range), range, "Not a defined range."),
    };

    /// <summary>The bucket if the range allows it, otherwise the range's default.</summary>
    /// <param name="range">The range.</param>
    /// <param name="bucket">The wanted width.</param>
    /// <returns>A width the range allows.</returns>
    public static GilBucket Coerce(GilRange range, GilBucket bucket) =>
        Allowed(range).Contains(bucket) ? bucket : Default(range);
}
