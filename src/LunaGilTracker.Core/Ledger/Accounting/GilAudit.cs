using System.Globalization;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Views;

namespace LunaGilTracker.Core.Ledger.Accounting;

/// <summary>How the audit line should be shown.</summary>
public enum GilAuditLevel
{
    /// <summary>Every interval balanced (or there is nothing to check yet).</summary>
    Clean,

    /// <summary>At least one interval did not balance.</summary>
    Unbalanced,
}

/// <summary>What the audit found.</summary>
/// <param name="Intervals">How many gaps between consecutive gil readings were checked.</param>
/// <param name="Balanced">How many of them the entries accounted for exactly.</param>
/// <param name="Findings">How many problems of each kind the accounting check found (every kind is present).</param>
public sealed record GilAuditResult(int Intervals, int Balanced, IReadOnlyDictionary<GilAccountingProblemKind, int> Findings)
{
    /// <summary>How to colour the line.</summary>
    public GilAuditLevel Level => GilAudit.LevelOf(this);

    /// <summary>The line to show.</summary>
    public string LineText => GilAudit.Text(this);
}

/// <summary>Turns gil readings and ledger entries into one quiet audit line. Pure.</summary>
public static class GilAudit
{
    /// <summary>Works out the audit.</summary>
    /// <param name="revisions">Every ledger revision.</param>
    /// <param name="readings">Every gil reading.</param>
    /// <param name="character">Whose audit; other characters' entries and readings are ignored.</param>
    /// <returns>The result.</returns>
    public static GilAuditResult Compute(IEnumerable<LedgerEntry> revisions, IReadOnlyList<GilSnapshot> readings, CharacterKey character)
    {
        ArgumentNullException.ThrowIfNull(revisions);
        ArgumentNullException.ThrowIfNull(readings);

        var mine = revisions.Where(e => e.Character.Equals(character)).ToList();
        var live = LedgerViews.Current(mine);
        var findings = Enum.GetValues<GilAccountingProblemKind>().ToDictionary(k => k, _ => 0);
        if (live.Count == 0)
        {
            return new GilAuditResult(0, 0, findings);
        }

        // Readings are also written while capture is off, so any interval that starts before the first entry can never balance.
        // OI-74 (2026-12-12, was: e.At): the earliest balance time, the same rule the interval check uses.
        var first = live.Min(LedgerKinds.BalanceTime);
        var scoped = readings.Where(r => r.Character.Equals(character) && r.At >= first).ToList();
        var report = GilAccounting.Check(mine, scoped);
        foreach (var p in report.Problems)
        {
            findings[p.Kind]++;
        }

        var intervals = Math.Max(0, scoped.Count - 1);
        var unbalanced = Math.Min(intervals, findings[GilAccountingProblemKind.Gap] + findings[GilAccountingProblemKind.Excess]);
        return new GilAuditResult(intervals, intervals - unbalanced, findings);
    }

    /// <summary>The line for a result, for example "Audit: 3 of 3 intervals balanced".</summary>
    /// <param name="result">The result.</param>
    /// <returns>The sentence.</returns>
    public static string Text(GilAuditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Intervals <= 0)
        {
            return "Audit: no gil readings to check yet";
        }

        var inv = CultureInfo.InvariantCulture;
        return "Audit: " + result.Balanced.ToString("N0", inv) + " of " + result.Intervals.ToString("N0", inv)
            + (result.Intervals == 1 ? " interval" : " intervals") + " balanced";
    }

    internal static GilAuditLevel LevelOf(GilAuditResult result) =>
        result.Balanced < result.Intervals ? GilAuditLevel.Unbalanced : GilAuditLevel.Clean;
}
