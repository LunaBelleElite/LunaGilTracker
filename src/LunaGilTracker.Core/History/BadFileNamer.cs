namespace LunaGilTracker.Core.History;

/// <summary>Chooses a name for a set-aside copy that never overwrites an earlier one.</summary>
public static class BadFileNamer
{
    /// <summary>
    /// Picks the first free name: <c>&lt;file&gt;.bad</c>, else <c>&lt;file&gt;.&lt;yyyyMMddHHmmss&gt;.bad</c> (UTC),
    /// else <c>&lt;file&gt;.&lt;yyyyMMddHHmmss&gt;-2.bad</c>, then <c>-3</c> and so on.
    /// </summary>
    /// <param name="file">The file being set aside.</param>
    /// <param name="now">The time stamped into a fallback name.</param>
    /// <param name="exists">Whether a path is already taken.</param>
    /// <returns>The chosen path, which <paramref name="exists"/> reported as free.</returns>
    public static string Choose(string file, DateTimeOffset now, Func<string, bool> exists)
    {
        var plain = file + ".bad";
        if (!exists(plain))
        {
            return plain;
        }

        var stamp = file + "." + now.UtcDateTime.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var stamped = stamp + ".bad";
        if (!exists(stamped))
        {
            return stamped;
        }

        for (var n = 2; ; n++)
        {
            var candidate = stamp + "-" + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".bad";
            if (!exists(candidate))
            {
                return candidate;
            }
        }
    }
}
