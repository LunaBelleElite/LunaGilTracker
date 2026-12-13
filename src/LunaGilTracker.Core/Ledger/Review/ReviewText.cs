using System.Globalization;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Review;

/// <summary>The wording of the review notice and queue lines. Plain text only; no window code.</summary>
public static class ReviewText
{
    /// <summary>The label shown for gil the plugin could not explain.</summary>
    public const string UntrackedLabel = "Untracked change";

    /// <summary>What an untracked change means.</summary>
    public const string UntrackedMeaning = "Gil changed in a way the plugin could not explain.";

    /// <summary>What any other entry flagged for review means.</summary>
    public const string GenericMeaning = "Worth a look.";

    /// <summary>Why a gil change whose amount differs from the game's own number is listed.</summary>
    public const string MismatchDetail = "the gil seen differs from the amount the game gave";

    /// <summary>Why a gil change nothing explained is listed.</summary>
    public const string UnexplainedDetail = "nothing explained this gil change";

    /// <summary>Why an entry whose gil change was never seen is listed.</summary>
    public const string NoGilSeenDetail = "no gil change was seen for it, so the amount is the game's own number";

    /// <summary>The What column text of a review row.</summary>
    /// <param name="kind">What the entry records.</param>
    /// <param name="detail">The entry's reason, or null.</param>
    /// <returns>The meaning of the entry kind, then the reason in brackets when there is one, such as which retainer.</returns>
    public static string What(LedgerKind kind, string? detail) =>
        (kind == LedgerKind.Adjustment ? UntrackedMeaning : GenericMeaning)
        + (string.IsNullOrWhiteSpace(detail) ? string.Empty : " (" + detail.Trim() + ")");

    /// <summary>A one-line summary of how many changes need a look.</summary>
    /// <param name="count">How many; zero or below gives an empty string, so a caller can hide the notice.</param>
    /// <returns>For example "1 change needs a look" or "3 changes need a look"; empty for none.</returns>
    public static string Summary(int count) => count switch
    {
        <= 0 => string.Empty,
        1 => "1 change needs a look",
        _ => count.ToString("N0", CultureInfo.InvariantCulture) + " changes need a look",
    };
}
