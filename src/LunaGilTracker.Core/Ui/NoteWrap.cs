using System.Text;

namespace LunaGilTracker.Core.Ui;

/// <summary>A wrapped note and where the cursor and selection are in it (character positions).</summary>
/// <param name="Text">The text as the box shows it.</param>
/// <param name="Cursor">The cursor.</param>
/// <param name="SelectionStart">One end of the selection.</param>
/// <param name="SelectionEnd">The other end of the selection.</param>
public readonly record struct WrappedNote(string Text, int Cursor, int SelectionStart, int SelectionEnd);

/// <summary>
/// Word wrap for a multiline text box that has none of its own. A line break added by the wrap is <see cref="SoftBreak"/>: the
/// box draws nothing for <c>\r</c> and lets no one type or paste one, so every <c>\r</c> in its text is the wrap's and
/// <see cref="Unwrap"/> takes out exactly what was added. A break the player typed is a lone <c>\n</c> and stays.
/// </summary>
public static class NoteWrap
{
    /// <summary>A line break added by the wrap.</summary>
    public const string SoftBreak = "\r\n";

    /// <summary>The text without the wrap's line breaks.</summary>
    /// <param name="text">The text as the box holds it.</param>
    /// <returns>The plain note.</returns>
    public static string Unwrap(string? text) =>
        (text ?? string.Empty).Replace(SoftBreak, string.Empty, StringComparison.Ordinal).Replace("\r", string.Empty, StringComparison.Ordinal);

    /// <summary>Whether a position is between the two characters of a soft break.</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The position.</param>
    /// <returns>True when it is.</returns>
    public static bool IsInsideBreak(string text, int index) =>
        text is not null && index > 0 && index < text.Length && text[index - 1] == '\r' && text[index] == '\n';

    /// <summary>
    /// Wraps the text again after an edit. A Backspace or Delete that removed half of a soft break removes the character the
    /// player meant instead; a position inside a soft break is moved out of it; text over the limit loses what is just before
    /// the cursor.
    /// </summary>
    /// <param name="previous">The text before the edit.</param>
    /// <param name="current">The text after it.</param>
    /// <param name="cursor">The cursor.</param>
    /// <param name="selectionStart">One end of the selection.</param>
    /// <param name="selectionEnd">The other end.</param>
    /// <param name="maxChars">The longest plain note.</param>
    /// <param name="width">The widest line; zero or less means no wrapping.</param>
    /// <param name="measure">The width of a piece of text.</param>
    /// <param name="movingRight">Whether the right arrow is held.</param>
    /// <returns>The wrapped text and positions.</returns>
    public static WrappedNote Rewrap(
        string previous,
        string current,
        int cursor,
        int selectionStart,
        int selectionEnd,
        int maxChars,
        float width,
        Func<string, float> measure,
        bool movingRight)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(measure);

        if (RepairHalfBreak(previous, ref current, ref cursor))
        {
            selectionStart = selectionEnd = cursor;
        }

        int Out(int i) => IsInsideBreak(current, i) ? (movingRight ? i + 1 : i - 1) : i;
        cursor = Out(cursor);
        selectionStart = Out(selectionStart);
        selectionEnd = Out(selectionEnd);

        // Each position as a place in the plain note, and whether it was on the lower side of a soft break.
        (int At, bool Lower) Plain(int i) =>
            (Unwrap(current[..i]).Length, i >= 2 && current[i - 2] == '\r' && current[i - 1] == '\n');
        var c = Plain(cursor);
        var s = Plain(selectionStart);
        var e = Plain(selectionEnd);
        var plain = Unwrap(current);

        var excess = plain.Length - maxChars;
        if (excess > 0)
        {
            var from = Math.Max(0, c.At - excess);
            var to = from + excess;
            if (from > 0 && char.IsLowSurrogate(plain[from]))
            {
                from--;
            }

            if (to < plain.Length && char.IsLowSurrogate(plain[to]))
            {
                to++;
            }

            plain = plain.Remove(from, to - from);
            int Moved(int at) => at <= from ? at : Math.Max(from, at - (to - from));
            c.At = Moved(c.At);
            s.At = Moved(s.At);
            e.At = Moved(e.At);
        }

        var breaks = Breaks(plain, width, measure);
        var text = new StringBuilder(plain);
        for (var i = breaks.Count - 1; i >= 0; i--)
        {
            text.Insert(breaks[i], SoftBreak);
        }

        int Place((int At, bool Lower) p)
        {
            var before = 0;
            while (before < breaks.Count && (breaks[before] < p.At || (p.Lower && breaks[before] == p.At)))
            {
                before++;
            }

            return p.At + (before * SoftBreak.Length);
        }

        return new WrappedNote(text.ToString(), Place(c), Place(s), Place(e));
    }

    // Backspace at the start of a wrapped line takes only the '\n' of the break above, and Delete at the end of one only its
    // '\r'. Both show as "previous with one character of a break gone, at the cursor".
    private static bool RepairHalfBreak(string previous, ref string current, ref int cursor)
    {
        if (previous.Length != current.Length + 1)
        {
            return false;
        }

        if (cursor >= 1 && cursor <= current.Length && current[cursor - 1] == '\r'
            && previous == current.Insert(cursor, "\n"))
        {
            // Backspace: the character before the break goes with what is left of it.
            var start = cursor - 1;
            if (start > 0)
            {
                start -= start >= 2 && char.IsLowSurrogate(current[start - 1]) ? 2 : 1;
            }

            current = current.Remove(start, cursor - start);
            cursor = start;
            return true;
        }

        if (cursor >= 0 && cursor < current.Length && current[cursor] == '\n'
            && previous == current.Insert(cursor, "\r"))
        {
            // Delete: the character after the break goes with what is left of it.
            var end = cursor + 1;
            if (end < current.Length)
            {
                end += char.IsHighSurrogate(current[end]) && end + 1 < current.Length ? 2 : 1;
            }

            current = current.Remove(cursor, end - cursor);
            return true;
        }

        return false;
    }

    // Where the soft breaks go, as places in the plain note. A line breaks after its last space that fits, or inside a word
    // that is longer than the line. One space may hang past the end.
    private static List<int> Breaks(string plain, float width, Func<string, float> measure)
    {
        var breaks = new List<int>();
        if (width <= 0)
        {
            return breaks;
        }

        var start = 0;
        var i = 0;
        while (i < plain.Length)
        {
            if (plain[i] == '\n')
            {
                start = ++i;
                continue;
            }

            var next = i + (char.IsSurrogatePair(plain, i) ? 2 : 1);
            var hangs = plain[i] == ' ' && i > start && plain[i - 1] != ' ';
            if (i > start && !hangs && measure(plain[start..next]) > width)
            {
                var space = plain.LastIndexOf(' ', i - 1, i - start);
                start = space >= 0 ? space + 1 : i;
                breaks.Add(start);

                // The same character is judged again on the new line.
                continue;
            }

            i = next;
        }

        return breaks;
    }
}
