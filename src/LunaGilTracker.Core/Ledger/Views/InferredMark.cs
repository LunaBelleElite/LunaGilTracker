using LunaGilTracker.Core.Ui;

namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>The mark for figures worked out indirectly.</summary>
public static class InferredMark
{
    /// <summary>The mark itself.</summary>
    public const string Text = "~";

    /// <summary>The text of a figure that sums several entries.</summary>
    /// <param name="value">The amount, or null.</param>
    /// <param name="inferredCount">How many inferred entries it includes.</param>
    /// <param name="hide">True when the player chose to hide the mark on totals.</param>
    /// <returns>The text.</returns>
    public static string Total(long? value, int inferredCount, bool hide) =>
        (inferredCount > 0 && !hide ? Text : string.Empty) + UiText.GilText(value);
}
