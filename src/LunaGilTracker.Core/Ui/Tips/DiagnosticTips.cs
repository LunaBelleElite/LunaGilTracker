namespace LunaGilTracker.Core.Ui.Tips;

/// <summary>Plain-language explanations of the settings window's diagnostic report controls; the window only shows these.</summary>
public static class DiagnosticTips
{
    /// <summary>The "What went wrong?" note box.</summary>
    // OI-137 (2026-12-12): was "Optional. Say in your own words what went wrong; it is added to the report. Your character, retainer
    // and computer user names are replaced.", which promised more than the scrubber can know.
    // 2026-12-13: adds that undo is off, since the box now wraps (Core/Ui/NoteWrap).
    public const string NoteBox = "Optional. Say what went wrong. Undo does not work here. Names the plugin knows are replaced; check for any others before you send it.";

    /// <summary>The "Create diagnostic report" button.</summary>
    public const string CreateReport = "Saves a text file on this computer with recent plugin log lines and ledger details. Nothing is sent anywhere; you can open and read it first.";

    /// <summary>The saved report's path, which is also a link that copies its folder.</summary>
    public const string ReportPath = "Click to copy the folder, then paste it into File Explorer's address bar. Read the report before you share it.";

    /// <summary>The "Open folder" button.</summary>
    public const string OpenFolder = "Opens the folder that holds the report in your file browser.";

    /// <summary>The "Copy path" button.</summary>
    public const string CopyPath = "Copies the report's full file path, so you can paste it where you need it.";
}
