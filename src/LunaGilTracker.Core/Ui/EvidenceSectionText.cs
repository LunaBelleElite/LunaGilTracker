using System.Globalization;
using LunaGilTracker.Core.Ledger.Evidence;

namespace LunaGilTracker.Core.Ui;

/// <summary>The words of the settings window's read-only "Gil message rows" section. Pure; the window only draws these.</summary>
public static class EvidenceSectionText
{
    /// <summary>The section heading.</summary>
    public const string Heading = "Gil message rows";

    /// <summary>The short explanation under the heading.</summary>
    public const string Explanation = "A message row verifies itself after 10 exact matches in a row. One mismatch withdraws it.";

    /// <summary>The line shown when no message row has been checked yet.</summary>
    public const string NoRowsYet = "No message rows checked yet.";

    /// <summary>One row's line, such as "1605: 56 of 58 exact, verified".</summary>
    /// <param name="row">The row's summary.</param>
    /// <returns>The counters, then the status.</returns>
    public static string RowLine(RowEvidenceSummary row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.SummaryText + ", " + row.StatusText;
    }

    /// <summary>How many rows are verified, such as "1 of 3 rows verified".</summary>
    /// <param name="rows">Every row's summary.</param>
    /// <returns>The sentence; the no-rows line when there are none.</returns>
    public static string VerifiedLine(IReadOnlyList<RowEvidenceSummary> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
        {
            return NoRowsYet;
        }

        var inv = CultureInfo.InvariantCulture;
        return rows.Count(r => r.Verified).ToString("N0", inv) + " of " + rows.Count.ToString("N0", inv)
            + (rows.Count == 1 ? " row" : " rows") + " verified";
    }

    /// <summary>The discovery log line, such as "Discovery log: 12 lines kept for this character".</summary>
    /// <param name="count">How many lines the log holds; below zero reads as zero.</param>
    /// <returns>The sentence.</returns>
    public static string DiscoveryLine(int count)
    {
        var n = Math.Max(0, count);
        return "Discovery log: " + n.ToString("N0", CultureInfo.InvariantCulture) + (n == 1 ? " line" : " lines") + " kept for this character";
    }
}
