using System.Globalization;
using System.Text;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>
/// CSV text for the ledger's current entries, for backup and portability. Restoring from CSV is not supported.
/// Fields are escaped per RFC 4180, lines end with CRLF, and the text starts with a byte-order mark so Excel on
/// Windows reads it as UTF-8.
/// </summary>
public static class LedgerCsv
{
    private static readonly string[] ColumnNames =
    {
        "#", "id", "revision", "character", "home_world", "time", "kind", "item_id", "item_name", "quality", "quantity",
        "unit_price", "tax", "gil_delta", "venue", "label", "label_basis", "source", "confidence", "notes", "reason",
        "group_id", "components", "log_message_id",
    };

    /// <summary>The column names, in order.</summary>
    public static IReadOnlyList<string> Columns => ColumnNames;

    /// <summary>Writes the current entries as CSV text starting with a byte-order mark.</summary>
    /// <remarks>
    /// The text carries the mark as its first character. Turn it into file bytes with <see cref="ToBytes"/>; writing it
    /// through an encoding that adds its own mark would put two at the front.
    /// The text columns character, home_world, item_name and reason get a leading apostrophe when their first character
    /// that is not a space is <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, a tab or a carriage return, so a spreadsheet does not
    /// run them as a formula (the spaces are kept, after the apostrophe); number columns are never altered. The first column, "#", is the entry's ledger number (<see cref="EntryNumbers"/>), in plain digits; a deleted entry's number is never reused, so the numbers written can have gaps.
    /// </remarks>
    /// <param name="revisions">Every revision; only each entry's current, non-deleted state is written.</param>
    /// <param name="names">Item names.</param>
    /// <param name="timeZone">The zone the time column is written in.</param>
    /// <returns>The CSV text.</returns>
    public static string Write(IEnumerable<LedgerEntry> revisions, IItemNames names, TimeZoneInfo timeZone)
    {
        var sb = new StringBuilder();
        sb.Append('\uFEFF');
        AppendRecord(sb, ColumnNames);
        var all = revisions.ToArray();
        var numbers = new Dictionary<Guid, int>();
        foreach (var pair in all.Select(r => r.Character).Distinct().SelectMany(c => EntryNumbers.Of(all, c)))
        {
            numbers[pair.Key] = pair.Value;
        }

        foreach (var e in LedgerViews.Current(all).OrderBy(x => x.At).ThenBy(x => x.Id))
        {
            AppendRecord(sb, RowOf(e, numbers.GetValueOrDefault(e.Id), names, timeZone));
        }

        return sb.ToString();
    }

    /// <summary>The UTF-8 bytes of CSV text, with exactly one byte-order mark.</summary>
    /// <param name="csv">Text from <see cref="Write"/>.</param>
    /// <returns>The bytes to write to the file.</returns>
    public static byte[] ToBytes(string csv) => new UTF8Encoding(false).GetBytes(csv);

    /// <summary>Reads one CSV record (it may contain line breaks inside quoted fields).</summary>
    /// <param name="record">The record text.</param>
    /// <returns>Its fields.</returns>
    internal static IReadOnlyList<string> ReadRow(string record) => ReadRecords(record)[0];

    /// <summary>Reads every record of CSV text, ignoring a leading byte-order mark.</summary>
    /// <param name="text">The CSV text.</param>
    /// <returns>The records, each a list of fields.</returns>
    internal static IReadOnlyList<IReadOnlyList<string>> ReadRecords(string text)
    {
        var records = new List<IReadOnlyList<string>>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var i = text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0;
        for (; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                fields.Add(field.ToString());
                field.Clear();
                records.Add(fields);
                fields = new List<string>();
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            records.Add(fields);
        }

        return records;
    }

    private static string[] RowOf(LedgerEntry e, int number, IItemNames names, TimeZoneInfo zone)
    {
        var inv = CultureInfo.InvariantCulture;
        return new[]
        {
            number.ToString(inv),
            e.Id.ToString("D", inv),
            e.Revision.ToString(inv),
            Guard(e.Character.Name),
            Guard(e.Character.HomeWorld),
            TimeZoneInfo.ConvertTime(e.At, zone).ToString("yyyy-MM-dd'T'HH:mm:ssK", inv),
            e.Kind.ToString(),
            e.ItemId?.ToString(inv) ?? string.Empty,
            e.ItemId is { } id ? Guard(names.NameOf(id)) : string.Empty,
            e.Quality?.ToString() ?? string.Empty,
            e.Quantity.ToString(inv),
            e.UnitPrice?.ToString(inv) ?? string.Empty,
            e.Tax?.ToString(inv) ?? string.Empty,
            e.GilDelta?.ToString(inv) ?? string.Empty,
            e.Venue?.ToString() ?? string.Empty,
            e.Label?.ToString() ?? string.Empty,
            e.LabelBasis?.ToString() ?? string.Empty,
            e.Source.ToString(),
            e.Confidence.ToString(),
            string.Join(';', LedgerNotes.Shown(e).Select(n => n.ToString())),
            Guard(e.Reason ?? string.Empty),
            e.GroupId?.ToString("D", inv) ?? string.Empty,
            string.Join(';', e.Components.Select(c => $"{c.ItemId.ToString(inv)}:{c.Quality}:{c.Quantity.ToString(inv)}")),
            e.LogMessageId?.ToString(inv) ?? string.Empty,
        };
    }

    private static string Guard(string text)
    {
        var first = text.AsSpan().TrimStart(' ');
        return first.Length > 0 && first[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + text : text;
    }

    private static void AppendRecord(StringBuilder sb, IReadOnlyList<string> fields)
    {
        for (var i = 0; i < fields.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(Escape(fields[i]));
        }

        sb.Append("\r\n");
    }

    private static string Escape(string field)
    {
        var needsQuotes = field.Length > 0
            && (field.AsSpan().IndexOfAny(",\"\r\n") >= 0 || field[0] == ' ' || field[^1] == ' ');
        return needsQuotes ? "\"" + field.Replace("\"", "\"\"") + "\"" : field;
    }
}
