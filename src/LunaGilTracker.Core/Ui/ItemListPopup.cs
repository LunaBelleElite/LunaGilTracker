using System.Globalization;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ui;

/// <summary>The popup that lists every item of a grouped entry.</summary>
/// <param name="Heading">The date as the row shows it, then the signed gil when the entry has any.</param>
/// <param name="Count">The "6 items:" line.</param>
/// <param name="Left">The item lines of the first column, in recorded order.</param>
/// <param name="Right">The item lines of the second column; empty when one column is enough.</param>
public sealed record ItemPopup(string Heading, string Count, IReadOnlyList<string> Left, IReadOnlyList<string> Right);

/// <summary>Builds the item list popup. Pure text; the windows only draw it.</summary>
public static class ItemListPopup
{
    /// <summary>The most item lines one column holds before the list splits in two.</summary>
    public const int OneColumnMax = 30;

    /// <summary>Builds the popup.</summary>
    /// <param name="date">The date text the row shows.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="lineText">Words one item line.</param>
    /// <returns>The popup, or null when the row shows the entry as a single item: it has its own item, or fewer than two components.</returns>
    public static ItemPopup? Build(string date, LedgerEntry entry, Func<ItemLine, string> lineText)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(lineText);
        if (entry.ItemId is not null || entry.Components.Count < 2)
        {
            return null;
        }

        var lines = entry.Components.Select(lineText).ToArray();
        var left = lines.Length > OneColumnMax ? (lines.Length + 1) / 2 : lines.Length;
        var gil = entry.GilDelta is { } g
            ? "   " + (g > 0 ? "+" : string.Empty) + UiText.GilText(g) + " gil"
            : string.Empty;
        return new ItemPopup(
            date + gil, lines.Length.ToString(CultureInfo.InvariantCulture) + " items:", lines[..left], lines[left..]);
    }
}
