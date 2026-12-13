using LunaGilTracker.Core.Ledger.Accounting;

namespace LunaGilTracker.Core.Ui;

/// <summary>
/// How the ledger window's one audit line is shown: its words and whether it is drawn quietly. Built once per rebuild with the
/// rest of the window's snapshot, never per frame.
/// </summary>
/// <param name="Text">The words, exactly as <see cref="GilAuditResult.LineText"/> gives them.</param>
/// <param name="Quiet">True for the muted colour (nothing to look at); false for the warning colour.</param>
public sealed record AuditLineView(string Text, bool Quiet)
{
    /// <summary>Builds the view of an audit result.</summary>
    /// <param name="result">The audit result.</param>
    /// <returns>The line to draw.</returns>
    public static AuditLineView Of(GilAuditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new AuditLineView(result.LineText, result.Level == GilAuditLevel.Clean);
    }
}
