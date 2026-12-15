using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Editing;

/// <summary>The wording of the reason box, and when a reason can be left out.</summary>
public static class ReasonText
{
    /// <summary>The hint inside a box that must be filled.</summary>
    public const string Required = "Reason (Required)";

    /// <summary>The hint inside a box that may be left empty.</summary>
    public const string Optional = "Reason (Optional)";

    /// <summary>The line under an empty required box.</summary>
    public const string Prompt = "* Type a reason to enable the button.";

    /// <summary>
    /// True when an edit is giving an unexplained entry its label: the entry is labelled Unexplained and a different
    /// label is picked, with no amount changed. Such an edit needs no typed reason.
    /// </summary>
    public static bool ExplainsUnexplained(GilLabel? current, GilLabel? picked, bool amountsChanged) =>
        !amountsChanged && current == GilLabel.Unexplained && picked is { } label && label != GilLabel.Unexplained;

    /// <summary>The reason recorded when such an edit leaves the box empty.</summary>
    public static string ForExplained(string pickedName) => "Set label to " + pickedName + " (was Unexplained)";
}
