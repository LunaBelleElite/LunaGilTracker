namespace LunaGilTracker.Core.Ui;

/// <summary>The total wealth line on the front page: your gil plus the retainers' gil. Plain text only.</summary>
public static class WealthText
{
    /// <summary>The suffix when no retainer snapshot exists at all.</summary>
    public const string NoRetainerSuffix = "(no retainer seen yet)";

    /// <summary>The suffix when retainers exist but none has a readable gil.</summary>
    public const string GilNotReadSuffix = "(retainer gil not read yet)";

    /// <summary>The whole line.</summary>
    /// <param name="own">Your gil.</param>
    /// <param name="retainerTotal">The retainers' gil added together.</param>
    /// <param name="retainerCount">How many retainer snapshots exist.</param>
    /// <param name="gilKnown">True when at least one retainer's gil is known.</param>
    /// <returns>The line.</returns>
    public static string Line(long own, long retainerTotal, int retainerCount, bool gilKnown)
    {
        if (gilKnown)
        {
            var total = own > long.MaxValue - retainerTotal ? long.MaxValue : own + retainerTotal;
            return "Total wealth " + UiText.GilText(total) + " gil (retainers " + UiText.GilText(retainerTotal) + ")";
        }

        return "Total wealth " + UiText.GilText(own) + " gil " + (retainerCount > 0 ? GilNotReadSuffix : NoRetainerSuffix);
    }
}
