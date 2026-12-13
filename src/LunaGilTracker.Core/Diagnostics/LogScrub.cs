using System.Text.RegularExpressions;

namespace LunaGilTracker.Core.Diagnostics;

/// <summary>
/// Cuts paths out of exception text before it reaches the plugin log (OI-44): a path holds the Windows user name, and a
/// ledger path holds the character name and world. Pure; never throws for any text.
/// </summary>
public static class LogScrub
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    // A character folder keeps an apostrophe unescaped, so a quote only closes the path when nothing that can continue a
    // name follows it, and no backslash follows before the next quote.
    private static readonly Regex QuotedPath = new(
        @"(?<q>['""])(?<path>(?:[A-Za-z]:[\\/]|\\\\|/)[^\r\n]*?)\k<q>(?![\p{L}\p{N}_%@\-'\\/])(?![^'""\\/\r\n]*\\)",
        Options, Timeout);

    // A user name may hold an apostrophe (OI-166), so one does not end the segment.
    private static readonly Regex ProfileSegment = new(
        @"(?<=[\\/])(Users|home|Documents and Settings)([\\/]+)[^\\/\r\n""<>|:*?]+",
        Options, Timeout);

    // A character folder is Name@World with everything but letters, digits, hyphen and apostrophe written as %XX, so it
    // never holds a space and can be cut out of an unquoted path.
    private static readonly Regex CharacterFolderSegment = new(
        @"(?<=[\\/])[A-Za-z0-9%'\-]+@[A-Za-z0-9%'\-]*",
        Options, Timeout);

    /// <summary>
    /// The text with every quoted absolute path cut to its last segment (a character folder becomes
    /// <c>&lt;character folder&gt;</c>, a profile folder <c>&lt;user&gt;</c>), and the user name taken out of any other profile path
    /// and any other character folder that follows a slash replaced.
    /// </summary>
    /// <param name="text">The text; null reads as empty.</param>
    /// <returns>The cleaned text.</returns>
    public static string Paths(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        try
        {
            var s = QuotedPath.Replace(text, m => m.Groups["q"].Value + LastSegment(m.Groups["path"].Value) + m.Groups["q"].Value);
            s = ProfileSegment.Replace(s, m => m.Groups[1].Value + m.Groups[2].Value + "<user>");
            return CharacterFolderSegment.Replace(s, "<character folder>");
        }
        catch (RegexMatchTimeoutException)
        {
            // Never let a slow match leak the original text.
            return "(message left out: it took too long to check for paths)";
        }
    }

    /// <summary>An exception as one log line part: its type name and its cleaned message, without the stack trace.</summary>
    /// <param name="ex">The exception.</param>
    /// <returns>The text.</returns>
    public static string Error(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        return ex.GetType().Name + ": " + Paths(ex.Message);
    }

    private static string LastSegment(string path)
    {
        var parts = path.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return path;
        }

        var last = parts[^1];
        if (parts.Length > 1 && parts[^2].ToUpperInvariant() is "USERS" or "HOME" or "DOCUMENTS AND SETTINGS")
        {
            return "<user>";
        }

        return last.Contains('@') ? "<character folder>" : last;
    }
}
