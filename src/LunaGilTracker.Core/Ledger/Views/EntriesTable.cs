using System.Globalization;
using LunaGilTracker.Core.Ui.Tips;
using LunaPluginsLibrary.Tables;

namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>The columns of the Entries table, in table order (the value is the column's index). The names are what is saved.</summary>
public enum EntryColumn
{
    /// <summary>The entry's number.</summary>
    Number,

    /// <summary>When it happened.</summary>
    Time,

    /// <summary>The kind of entry.</summary>
    Type,

    /// <summary>The item or label.</summary>
    What,

    /// <summary>The change in gil.</summary>
    Gil,

    /// <summary>Where it happened.</summary>
    Venue,

    /// <summary>Who made it and whether it was inferred.</summary>
    Status,

    /// <summary>How many units.</summary>
    Qty,

    /// <summary>Gil per unit.</summary>
    UnitPrice,

    /// <summary>Market tax.</summary>
    Tax,

    /// <summary>The market median that day.</summary>
    Market,

    /// <summary>The entry's notes.</summary>
    Notes,
}

/// <summary>What one row of the Entries table is sorted by: values, not the displayed text. Null or empty means no value.</summary>
/// <param name="Number">The ledger number.</param>
/// <param name="Time">When it happened.</param>
/// <param name="Type">The kind text.</param>
/// <param name="What">The item or label text.</param>
/// <param name="Gil">The change in gil.</param>
/// <param name="Venue">The venue text.</param>
/// <param name="Status">The status text.</param>
/// <param name="Qty">How many units.</param>
/// <param name="UnitPrice">Gil per unit.</param>
/// <param name="Tax">Market tax.</param>
/// <param name="Market">The market median that day.</param>
/// <param name="Notes">The notes text.</param>
public sealed record EntrySortKeys(
    int? Number, DateTimeOffset Time, string? Type, string? What, long? Gil, string? Venue, string? Status, int? Qty, long? UnitPrice,
    long? Tax, long? Market, string? Notes);

/// <summary>Row ordering for the Entries table when a column header is sorted by.</summary>
public static class EntriesSort
{
    /// <summary>
    /// Sorts by a column. With no column the rows are returned as they are. Text ignores case. Rows with no value in the column go
    /// last in both directions, and rows that tie keep the order they arrived in.
    /// </summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="rows">The rows, in the order shown when no header is sorted by.</param>
    /// <param name="keys">The sort values of a row.</param>
    /// <param name="column">The sorted column, or null for none.</param>
    /// <param name="descending">True for descending.</param>
    /// <returns>The rows in their new order; the input is not changed.</returns>
    public static IReadOnlyList<T> Sort<T>(IReadOnlyList<T> rows, Func<T, EntrySortKeys> keys, EntryColumn? column, bool descending)
    {
        if (column is not { } by)
        {
            return rows;
        }

        var sorted = rows.Select((row, index) => (Row: row, Keys: keys(row), Index: index)).ToList();
        sorted.Sort((a, b) =>
        {
            var c = Compare(a.Keys, b.Keys, by, descending);
            return c != 0 ? c : a.Index.CompareTo(b.Index);
        });
        return sorted.Select(s => s.Row).ToArray();
    }

    private static int Compare(EntrySortKeys a, EntrySortKeys b, EntryColumn column, bool descending) => column switch
    {
        EntryColumn.Number => Value(a.Number, b.Number, descending),
        EntryColumn.Time => Directed(a.Time.CompareTo(b.Time), descending),
        EntryColumn.Type => Text(a.Type, b.Type, descending),
        EntryColumn.What => Text(a.What, b.What, descending),
        EntryColumn.Gil => Value(a.Gil, b.Gil, descending),
        EntryColumn.Venue => Text(a.Venue, b.Venue, descending),
        EntryColumn.Status => Text(a.Status, b.Status, descending),
        EntryColumn.Qty => Value(a.Qty, b.Qty, descending),
        EntryColumn.UnitPrice => Value(a.UnitPrice, b.UnitPrice, descending),
        EntryColumn.Tax => Value(a.Tax, b.Tax, descending),
        EntryColumn.Market => Value(a.Market, b.Market, descending),
        EntryColumn.Notes => Text(a.Notes, b.Notes, descending),
        _ => 0,
    };

    private static int Directed(int c, bool descending) => descending ? -c : c;

    // A missing value goes last in both directions, so it is never turned round by the direction.
    private static int Value<T>(T? a, T? b, bool descending)
        where T : struct, IComparable<T>
    {
        if (a is null || b is null)
        {
            return a is null ? (b is null ? 0 : 1) : -1;
        }

        return Directed(a.Value.CompareTo(b.Value), descending);
    }

    private static int Text(string? a, string? b, bool descending)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
        {
            return string.IsNullOrEmpty(a) ? (string.IsNullOrEmpty(b) ? 0 : 1) : -1;
        }

        return Directed(StringComparer.OrdinalIgnoreCase.Compare(a, b), descending);
    }
}

/// <summary>Which columns the Entries table has, which can be hidden, and how the choice and the sort are saved.</summary>
public static class EntriesColumns
{
    /// <summary>Every column that can be hidden, in table order: all of them, as long as one stays shown.</summary>
    public static IReadOnlyList<EntryColumn> Hideable { get; } = Enum.GetValues<EntryColumn>();

    /// <summary>The first shown column. It carries each row's selection, hover and right-click menu.</summary>
    /// <param name="hidden">The hidden columns.</param>
    /// <returns>The column; the number when none would be shown.</returns>
    public static EntryColumn RowColumn(IReadOnlySet<EntryColumn> hidden) => Hideable.FirstOrDefault(c => !hidden.Contains(c));

    /// <summary>The line above the ticks in the column list.</summary>
    public const string ListHeading = "Tick the columns to show";

    /// <summary>The text of the button that opens the column list, saying how many columns are shown.</summary>
    /// <param name="hidden">How many columns are hidden.</param>
    /// <returns>The text.</returns>
    public static string ButtonText(int hidden) => hidden <= 0
        ? "Show columns (all)"
        : "Show columns (" + (Hideable.Count - hidden).ToString(CultureInfo.InvariantCulture) + " of "
            + Hideable.Count.ToString(CultureInfo.InvariantCulture) + ")";

    /// <summary>The column's heading.</summary>
    /// <param name="column">The column.</param>
    /// <returns>The heading.</returns>
    public static string Label(EntryColumn column) => column switch
    {
        EntryColumn.Number => "#",
        EntryColumn.UnitPrice => "Unit price",
        EntryColumn.Market => "Market that day",
        _ => column.ToString(),
    };

    /// <summary>What the column holds, for its checkbox in the Columns popup.</summary>
    /// <param name="column">The column.</param>
    /// <returns>The tooltip.</returns>
    public static string Tip(EntryColumn column) => column switch
    {
        EntryColumn.Number => LedgerTips.ColEntryNumber,
        EntryColumn.Time => LedgerTips.ColEntryTime,
        EntryColumn.Type => LedgerTips.ColAllType,
        EntryColumn.What => LedgerTips.ColAllWhat,
        EntryColumn.Gil => LedgerTips.ColEntryGil,
        EntryColumn.Venue => LedgerTips.ColEntryVenue,
        EntryColumn.Status => LedgerTips.ColAllStatus,
        EntryColumn.Qty => LedgerTips.ColEntryQty,
        EntryColumn.UnitPrice => LedgerTips.ColEntryUnitPrice,
        EntryColumn.Tax => LedgerTips.ColEntryTax,
        EntryColumn.Market => LedgerTips.ColEntryMarket,
        EntryColumn.Notes => LedgerTips.ColEntryNotes,
        _ => string.Empty,
    };

    /// <summary>The column heading's tooltip: what it holds, and that clicking sorts.</summary>
    /// <param name="column">The column.</param>
    /// <returns>The tooltip.</returns>
    public static string HeaderTip(EntryColumn column) => Tip(column) + " " + LedgerTips.HeaderSortHint;

    /// <summary>The hidden columns named in a saved list. Unknown names are ignored, and a list naming every column shows the number.</summary>
    /// <param name="names">The saved names, or null.</param>
    /// <returns>The hidden columns.</returns>
    public static HashSet<EntryColumn> Hidden(IEnumerable<string?>? names)
    {
        var saved = new HashSet<string?>(names ?? Array.Empty<string?>(), StringComparer.Ordinal);
        var hidden = Hideable.Where(c => saved.Contains(c.ToString())).ToHashSet();
        if (hidden.Count == Hideable.Count)
        {
            hidden.Remove(EntryColumn.Number);
        }

        return hidden;
    }

    /// <summary>The names to save for a set of hidden columns, in table order.</summary>
    /// <param name="hidden">The hidden columns.</param>
    /// <returns>A new list of names.</returns>
    public static List<string> Names(IEnumerable<EntryColumn> hidden) =>
        hidden.Distinct().Order().Select(c => c.ToString()).ToList();

    /// <summary>The saved sort. An unknown or hidden column means no sort.</summary>
    /// <param name="name">The saved column name.</param>
    /// <param name="descending">The saved direction.</param>
    /// <param name="hidden">The hidden columns.</param>
    /// <returns>The column, or null for none, and the direction.</returns>
    public static (EntryColumn? Column, bool Descending) SavedSort(string? name, bool descending, IReadOnlySet<EntryColumn> hidden)
    {
        foreach (var column in Enum.GetValues<EntryColumn>())
        {
            if (string.Equals(column.ToString(), name, StringComparison.Ordinal) && !hidden.Contains(column))
            {
                return (column, descending);
            }
        }

        return (null, false);
    }

    /// <summary>
    /// The table index of a saved sort column name (the EntryColumn value), or -1 for none: an empty, unknown or differently
    /// cased name, or a hidden column. Old settings files keep their meaning because the names are the enum names.
    /// </summary>
    /// <param name="name">The saved column name.</param>
    /// <param name="hidden">The hidden columns.</param>
    /// <returns>The column index, or -1.</returns>
    public static int SortIndex(string? name, IReadOnlySet<EntryColumn> hidden)
    {
        var (column, _) = SavedSort(name, false, hidden);
        return column is { } found ? (int)found : -1;
    }

    /// <summary>The name to save for a column index; empty for an index that is not a column.</summary>
    /// <param name="index">The table column index.</param>
    /// <returns>The enum name, or an empty string.</returns>
    public static string SortName(int index) =>
        Enum.IsDefined(typeof(EntryColumn), index) ? ((EntryColumn)index).ToString() : string.Empty;

    /// <summary>The sort levels a saved choice starts the table with: one level, or none (the natural order).</summary>
    /// <param name="name">The saved column name.</param>
    /// <param name="descending">The saved direction.</param>
    /// <param name="hidden">The hidden columns.</param>
    /// <returns>The levels.</returns>
    public static TableSortLevels SavedLevels(string? name, bool descending, IReadOnlySet<EntryColumn> hidden) =>
        SortIndex(name, hidden) is var index and >= 0 ? TableSortLevels.FromLegacy(new TableSortChoice(index, descending)) : TableSortLevels.Empty;

    /// <summary>The column name and direction to save for the table's sort; an empty name and false for the natural order.</summary>
    /// <param name="levels">The table's sort levels.</param>
    /// <returns>The name and direction.</returns>
    public static (string Name, bool Descending) SavedFromLevels(TableSortLevels levels) =>
        levels.Primary is { } first && SortName(first.Column).Length > 0 ? (SortName(first.Column), first.Descending) : (string.Empty, false);

    /// <summary>The hidden columns the table's hidden flags mean (one flag per column). A set that would hide every column shows the number.</summary>
    /// <param name="flags">One flag per column, true when hidden.</param>
    /// <returns>The hidden columns.</returns>
    public static HashSet<EntryColumn> FromFlags(IReadOnlyList<bool> flags)
    {
        var hidden = Hideable.Where(c => (int)c < flags.Count && flags[(int)c]).ToHashSet();
        if (hidden.Count == Hideable.Count)
        {
            hidden.Remove(EntryColumn.Number);
        }

        return hidden;
    }
}
