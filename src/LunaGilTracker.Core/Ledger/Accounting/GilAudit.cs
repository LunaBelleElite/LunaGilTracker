using System.Globalization;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Review;
using LunaGilTracker.Core.Ledger.Views;

namespace LunaGilTracker.Core.Ledger.Accounting;

/// <summary>How the audit line should be shown.</summary>
public enum GilAuditLevel
{
    /// <summary>Nothing to look at: every interval balanced and no entry needs a look (or there is nothing to check yet).</summary>
    Clean,

    /// <summary>At least one interval did not balance or at least one entry needs a look.</summary>
    NeedsLook,
}

/// <summary>What the audit found.</summary>
/// <param name="Intervals">How many gaps between consecutive gil readings were checked.</param>
/// <param name="Balanced">How many of them the entries accounted for exactly.</param>
/// <param name="NeedLook">How many of the character's entries are on the review list.</param>
/// <param name="Findings">How many problems of each kind the accounting check found (every kind is present).</param>
public sealed record GilAuditResult(int Intervals, int Balanced, int NeedLook, IReadOnlyDictionary<GilAccountingProblemKind, int> Findings)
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
        var needLook = live.Count(ReviewQueue.NeedsLook);
        if (live.Count == 0)
        {
            return new GilAuditResult(0, 0, needLook, findings);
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
        return new GilAuditResult(intervals, intervals - unbalanced, needLook, findings);
    }

    /// <summary>The line for a result, for example "Audit: 3 of 3 intervals balanced, 0 entries need a look".</summary>
    /// <param name="result">The result.</param>
    /// <returns>The sentence.</returns>
    public static string Text(GilAuditResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var inv = CultureInfo.InvariantCulture;
        var look = result.NeedLook == 1
            ? "1 entry needs a look"
            : result.NeedLook.ToString("N0", inv) + " entries need a look";
        if (result.Intervals <= 0)
        {
            return result.NeedLook > 0 ? NothingYet + ", " + look : NothingYet;
        }

        return "Audit: " + result.Balanced.ToString("N0", inv) + " of " + result.Intervals.ToString("N0", inv)
            + (result.Intervals == 1 ? " interval" : " intervals") + " balanced, " + look;
    }

    internal static GilAuditLevel LevelOf(GilAuditResult result) =>
        result.NeedLook > 0 || result.Balanced < result.Intervals ? GilAuditLevel.NeedsLook : GilAuditLevel.Clean;

    private const string NothingYet = "Audit: no gil readings to check yet";
}
