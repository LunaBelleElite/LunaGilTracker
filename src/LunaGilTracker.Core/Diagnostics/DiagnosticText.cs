namespace LunaGilTracker.Core.Diagnostics;

/// <summary>The words of the settings window's diagnostic report section (its tooltips are in <c>DiagnosticTips</c>).</summary>
public static class DiagnosticText
{
    /// <summary>The section heading.</summary>
    public const string Heading = "Diagnostic report";

    /// <summary>The muted line under the heading.</summary>
    public const string Intro = "If something looks wrong, make a report and give the file to the plugin's author. It stays on this computer until you share it.";

    /// <summary>The label above the note box.</summary>
    public const string NoteLabel = "What went wrong? (optional)";

    /// <summary>The button that writes the report.</summary>
    public const string CreateButton = "Create diagnostic report";

    /// <summary>Shown in place of the result while the report is being made off the draw thread; the button is disabled meanwhile.</summary>
    public const string Creating = "Creating the report...";

    /// <summary>The line before the saved file's path.</summary>
    public const string SavedLabel = "Report saved to (click to copy the folder):";

    /// <summary>The button that opens the report's folder.</summary>
    public const string OpenFolderButton = "Open folder";

    /// <summary>The button that copies the report's path.</summary>
    public const string CopyPathButton = "Copy path";

    /// <summary>Shown after the path was copied.</summary>
    public const string Copied = "Path copied.";

    /// <summary>Shown after a click on the saved path copied the folder that holds the report.</summary>
    public const string FolderCopied = "Folder path copied.";

    /// <summary>Shown when the folder could not be opened.</summary>
    public const string OpenFolderFailed = "The folder could not be opened. Copy the path and open it yourself.";

    /// <summary>The failure line shown when the report could not be written.</summary>
    /// <param name="reason">Why, in a few words; blank reads as "unknown error".</param>
    /// <returns>The line.</returns>
    public static string Failed(string? reason) =>
        "The report could not be written: " + (string.IsNullOrWhiteSpace(reason) ? "unknown error" : reason.Trim());
}
