namespace LunaGilTracker.Core.Diagnostics;

/// <summary>
/// Names the report learns from places other than the character list, so the scrubber can replace them too (OI-128,
/// 2026-12-12). Pure; never throws.
/// </summary>
public static class DiagnosticNames
{
    private const string RetainerReasonPrefix = "Retainer: ";

    /// <summary>
    /// The character name in a ledger folder name (<c>Name@HomeWorld</c>, every character outside A-Z a-z 0-9 - ' written as
    /// %XX), unescaped. Works for any folder, whether or not its header can be read. A malformed escape is kept as written.
    /// </summary>
    /// <param name="folder">The folder's own name, not its path.</param>
    /// <returns>The name, or null when the folder is not a character folder (no <c>@</c>, or nothing before it).</returns>
    public static string? FromLedgerFolder(string? folder)
    {
        if (string.IsNullOrEmpty(folder))
        {
            return null;
        }

        var at = folder.LastIndexOf('@');
        if (at <= 0)
        {
            return null;
        }

        string name;
        try
        {
            name = Uri.UnescapeDataString(folder[..at]);
        }
        catch (Exception ex) when (ex is UriFormatException or ArgumentException)
        {
            name = folder[..at];
        }

        name = name.Trim();
        return name.Length == 0 ? null : name;
    }

    /// <summary>
    /// The retainer name in an Adjustment's reason as the retainer sale inference writes it (<c>Retainer: Name</c>). A reason
    /// that carries only the game's id (<c>Retainer: #123</c>) or any other text holds no name.
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The name, or null.</returns>
    public static string? RetainerFromReason(string? reason)
    {
        if (reason is null || !reason.StartsWith(RetainerReasonPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var name = reason[RetainerReasonPrefix.Length..].Trim();
        return name.Length == 0 || name.StartsWith('#') ? null : name;
    }
}
