using System.Globalization;
using LunaGilTracker.Core.Ledger.Sync;

namespace LunaGilTracker.Core.Ui;

/// <summary>
/// The words and figures of the sync dialog that are worked out from data, kept here so a test can read them. The dialog only draws them.
/// Times are shown in the zone the caller passes (the player's own clock), never in UTC.
/// </summary>
public static class SyncDialogText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The most untracked changes listed by name under one heading before "and N more".</summary>
    public const int MaxListed = 10;

    /// <summary>The window's title.</summary>
    public const string Title = "Luna Gil Tracker: Sync Ledgers";

    /// <summary>The ledger window's button.</summary>
    public const string OpenButton = "Sync with another computer";

    /// <summary>Introduction to the export half.</summary>
    public const string ExportIntro =
        "Step 1, on the computer that has the gil you want to copy: save one sync file. It holds every character's ledger and gil readings.";

    /// <summary>The export button.</summary>
    public const string ExportButton = "Export sync file";

    /// <summary>The button that opens the folder holding the exported file.</summary>
    public const string OpenFolderButton = "Open folder";

    /// <summary>Shown when the folder could not be opened.</summary>
    public const string OpenFolderFailed = "The folder could not be opened. Copy the path above and open it yourself.";

    /// <summary>Introduction to the import half.</summary>
    public const string ImportIntro =
        "Step 2, on the other computer: copy the sync file into the export folder named below, pick it, read what would change, then import. "
        + "Do the same the other way round so both ledgers match. "
        + "Export a fresh file on the computer that has the gil just before importing, and import only the newest file; importing an older file first can leave an untracked change too small.";

    /// <summary>Shown when the export folder holds no sync file.</summary>
    public const string NoFiles = "No sync file found in the export folder yet.";

    /// <summary>The refresh button.</summary>
    public const string RefreshButton = "Refresh";

    /// <summary>The import button.</summary>
    public const string ImportButton = "Import";

    /// <summary>The close button.</summary>
    public const string CloseButton = "Close";

    /// <summary>The line telling the player about the safety copy.</summary>
    public const string SafetyCopyLine =
        "A safety copy of the affected months and of the gil readings is made first. If it cannot be made, nothing is imported. "
        + "Importing the same file again changes nothing.";

    /// <summary>Shown when there is no export folder.</summary>
    public const string NoExportFolder = "There is no export folder, so nothing can be written or listed.";

    /// <summary>Shown when a character in the file cannot be synced; one refusal stops the whole import.</summary>
    public const string CharacterRefusedNote = "At least one character cannot be synced, so nothing will be imported from this file.";

    /// <summary>Shown when the plan has nothing to write.</summary>
    public const string NothingToImport = "Nothing to import: this ledger already has everything in the file.";

    /// <summary>One line for a file in the list: its name, size and when it was written.</summary>
    /// <param name="file">The file.</param>
    /// <param name="zone">The zone to show the time in.</param>
    /// <returns>The text.</returns>
    public static string FileLabel(SyncFileInfo file, TimeZoneInfo zone) =>
        file.Name + "  (" + SizeText(file.Bytes) + ", " + TimeText(file.ModifiedUtc, zone) + ")";

    /// <summary>A size in plain units.</summary>
    /// <param name="bytes">The size in bytes.</param>
    /// <returns>For example "512 bytes", "1.5 KB" or "2.0 MB".</returns>
    public static string SizeText(long bytes) => bytes switch
    {
        < 1024 => bytes.ToString(Inv) + " bytes",
        < 1024 * 1024 => (bytes / 1024.0).ToString("0.0", Inv) + " KB",
        _ => (bytes / (1024.0 * 1024.0)).ToString("0.0", Inv) + " MB",
    };

    /// <summary>A date and time to the minute in the given zone.</summary>
    /// <param name="at">The moment.</param>
    /// <param name="zone">The zone to show it in.</param>
    /// <returns>For example "2026-12-15 17:41".</returns>
    public static string TimeText(DateTimeOffset at, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(at, zone).ToString("yyyy-MM-dd HH:mm", Inv);

    /// <summary>The line naming the file a plan was made from, or null when it could not be read.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="zone">The zone to show the time in.</param>
    /// <returns>For example "Made on DESKTOP at 2026-12-15 17:41: 2 character(s)", or null.</returns>
    public static string? SourceLine(SyncPlan plan, TimeZoneInfo zone)
    {
        if (plan.File is not { } file)
        {
            return null;
        }

        var who = string.IsNullOrWhiteSpace(file.Machine) ? "another computer" : file.Machine;
        return "Made on " + who + " at " + TimeText(file.ExportedAt, zone) + ": " + file.Characters.Count.ToString(Inv) + " character(s).";
    }

    /// <summary>The one-line outcome of an export.</summary>
    /// <param name="result">What the export produced.</param>
    /// <param name="path">Where the file was written.</param>
    /// <param name="replaced">True when a file of the same name was already there and was replaced.</param>
    /// <returns>The text.</returns>
    public static string ExportLine(SyncExportResult result, string path, bool replaced) =>
        "Exported " + result.Characters.ToString(Inv) + " character(s), " + result.Entries.ToString(Inv) + " entries and "
        + result.Snapshots.ToString(Inv) + " gil readings to " + path + (replaced ? " (replaced the earlier file of that name)." : ".");

    /// <summary>The line naming characters an export left out because their ledger is read-only, or null when none was.</summary>
    /// <param name="result">What the export produced.</param>
    /// <returns>The text, or null.</returns>
    public static string? SkippedLine(SyncExportResult result) =>
        result.Skipped.Count == 0
            ? null
            : "Left out because their ledger was written by a newer version and is read-only: "
              + string.Join(", ", result.Skipped.Select(c => c.ToDisplayString())) + ". Update LunaGilTracker on this computer, then export again.";

    /// <summary>The plan's totals over every character.</summary>
    /// <param name="plan">The plan.</param>
    /// <returns>The text.</returns>
    public static string TotalsLine(SyncPlan plan) =>
        "In all: " + plan.EntriesToAdd.ToString(Inv) + " entries to add, " + plan.Duplicates.ToString(Inv) + " duplicates skipped, "
        + plan.Conflicts.ToString(Inv) + " edit conflicts, " + plan.AdjustmentsToDelete.ToString(Inv) + " untracked changes removed, "
        + plan.AdjustmentsToShrink.ToString(Inv) + " reduced, " + plan.SnapshotsToAdd.ToString(Inv) + " gil readings to add."
        + RetainerText(plan.RetainerEntriesToCorrect);

    /// <summary>The kinds of line the preview shows, so the dialog can give each its own hover text.</summary>
    public enum PreviewLineKind
    {
        /// <summary>The character cannot be synced.</summary>
        Refusal,

        /// <summary>Entries to add.</summary>
        EntriesToAdd,

        /// <summary>Duplicates skipped.</summary>
        Duplicates,

        /// <summary>Entries here that gain an edit or delete from the file.</summary>
        Extended,

        /// <summary>Entries edited on both computers.</summary>
        Conflicts,

        /// <summary>Untracked changes removed, heading or one of them.</summary>
        Removed,

        /// <summary>Untracked changes reduced, heading or one of them.</summary>
        Reduced,

        /// <summary>Untracked changes left as they are.</summary>
        Left,

        /// <summary>Retainer untracked changes left as they are.</summary>
        RetainerLeft,

        /// <summary>Retainer entries removed, heading or one of them.</summary>
        RetainerRemoved,

        /// <summary>Retainer entries reduced, heading or one of them.</summary>
        RetainerReduced,

        /// <summary>Transfers to a retainer that turned out to be something else, heading or one of them.</summary>
        RetainerChanged,

        /// <summary>Gil readings to add.</summary>
        Readings,

        /// <summary>The months that gain lines.</summary>
        Months,
    }

    /// <summary>One line of the preview.</summary>
    /// <param name="Kind">What the line is about.</param>
    /// <param name="Text">The text.</param>
    /// <param name="Indented">True for a detail line under a heading.</param>
    public sealed record PreviewLine(PreviewLineKind Kind, string Text, bool Indented = false);

    /// <summary>The preview lines for one character. Lines that would read zero are left out, except entries to add and duplicates.</summary>
    /// <param name="plan">One character's plan.</param>
    /// <param name="zone">The zone to show times in.</param>
    /// <returns>The lines, in the order they are shown.</returns>
    public static IReadOnlyList<PreviewLine> CharacterLines(CharacterSyncPlan plan, TimeZoneInfo zone)
    {
        var lines = new List<PreviewLine>();
        if (plan.Refusal is not null)
        {
            lines.Add(new PreviewLine(PreviewLineKind.Refusal, plan.Refusal));
            return lines;
        }

        lines.Add(new PreviewLine(PreviewLineKind.EntriesToAdd, "Entries to add: " + plan.EntriesToAdd.ToString(Inv)));
        lines.Add(new PreviewLine(PreviewLineKind.Duplicates, "Duplicates skipped (already here): " + plan.Duplicates.ToString(Inv)));
        if (plan.EntriesExtended > 0)
        {
            lines.Add(new PreviewLine(
                PreviewLineKind.Extended,
                "Entries here that gain an edit or delete from the other computer, including corrections its sync made: " + plan.EntriesExtended.ToString(Inv)));
        }

        if (plan.ConflictIds.Count > 0)
        {
            lines.Add(new PreviewLine(
                PreviewLineKind.Conflicts,
                "Edited on both computers (the newer edit is kept): " + plan.ConflictIds.Count.ToString(Inv)));
        }

        if (plan.AdjustmentsToDelete.Count > 0)
        {
            lines.Add(new PreviewLine(
                PreviewLineKind.Removed,
                "Untracked changes removed (the other computer's entries explain them): " + plan.AdjustmentsToDelete.Count.ToString(Inv)));
            AddChanges(lines, PreviewLineKind.Removed, plan.AdjustmentsToDelete, zone, c => GilText(c.GilBefore) + " gil, removed");
        }

        if (plan.AdjustmentsToShrink.Count > 0)
        {
            lines.Add(new PreviewLine(
                PreviewLineKind.Reduced,
                "Untracked changes reduced (the other computer's entries explain part): " + plan.AdjustmentsToShrink.Count.ToString(Inv)));
            AddChanges(lines, PreviewLineKind.Reduced, plan.AdjustmentsToShrink, zone, c => GilText(c.GilBefore) + " gil -> " + GilText(c.GilAfter) + " gil");
        }

        if (plan.AdjustmentsLeft > 0)
        {
            lines.Add(new PreviewLine(PreviewLineKind.Left, "Untracked changes looked at and not touched: " + plan.AdjustmentsLeft.ToString(Inv)));
        }

        if (plan.RetainerAdjustmentsLeft > 0)
        {
            lines.Add(new PreviewLine(
                PreviewLineKind.RetainerLeft,
                "Retainer untracked changes left as they are: " + plan.RetainerAdjustmentsLeft.ToString(Inv)));
        }

        AddRetainerChanges(
            lines, PreviewLineKind.RetainerRemoved, "Retainer entries removed (this gil is already counted)", plan, zone,
            c => c.What == RetainerCorrection.Removed, c => GilText(c.GilBefore) + " gil, removed");
        AddRetainerChanges(
            lines, PreviewLineKind.RetainerReduced, "Retainer entries reduced (part of this gil is already counted)", plan, zone,
            c => c.What == RetainerCorrection.Reduced, c => GilText(c.GilBefore) + " gil -> " + GilText(c.GilAfter) + " gil");
        AddRetainerChanges(
            lines, PreviewLineKind.RetainerChanged, "Transfers to a retainer that were something else", plan, zone,
            c => c.What is RetainerCorrection.NowSale or RetainerCorrection.NowUntracked,
            c => GilText(c.GilBefore) + " gil transfer -> " + GilText(c.GilAfter) + " gil "
                + (c.What == RetainerCorrection.NowSale ? "retainer sale" : "untracked change"));

        lines.Add(new PreviewLine(PreviewLineKind.Readings, "Gil readings to add: " + plan.SnapshotsToAdd.ToString(Inv)));
        lines.Add(new PreviewLine(
            PreviewLineKind.Months,
            "Months that gain lines: " + (plan.Months.Count == 0 ? "none" : string.Join(", ", plan.Months))));
        return lines;
    }

    /// <summary>The line shown after an import ran or failed.</summary>
    /// <param name="result">The import's result.</param>
    /// <returns>The text.</returns>
    public static string ResultLine(SyncResult result) =>
        !result.Succeeded
            ? result.Message ?? "The import did not run."
            : result.CharactersWritten == 0
                ? "Nothing needed writing. " + result.Duplicates.ToString(Inv) + " duplicates skipped."
                : "Imported. Added " + result.EntriesAdded.ToString(Inv) + " entries, skipped " + result.Duplicates.ToString(Inv)
                  + " duplicates, settled " + result.Conflicts.ToString(Inv) + " edit conflicts, removed "
                  + result.AdjustmentsDeleted.ToString(Inv) + " and reduced " + result.AdjustmentsShrunk.ToString(Inv)
                  + " untracked changes, added " + result.SnapshotsAdded.ToString(Inv) + " gil readings, in "
                  + result.CharactersWritten.ToString(Inv) + " character(s)." + RetainerText(result.RetainerEntriesCorrected);

    private static string GilText(long value) => UiText.GilText(value);

    private static string RetainerText(int corrected) => corrected == 0 ? string.Empty : " Retainer entries corrected: " + corrected.ToString(Inv) + ".";

    private static void AddChanges(
        List<PreviewLine> lines, PreviewLineKind kind, IReadOnlyList<AdjustmentChange> changes, TimeZoneInfo zone, Func<AdjustmentChange, string> describe) =>
        AddDetails(lines, kind, changes.OrderBy(c => c.At).ThenBy(c => c.Id).Select(c => TimeText(c.At, zone) + ": " + describe(c)).ToList());

    private static void AddRetainerChanges(
        List<PreviewLine> lines, PreviewLineKind kind, string heading, CharacterSyncPlan plan, TimeZoneInfo zone,
        Func<RetainerChange, bool> which, Func<RetainerChange, string> describe)
    {
        var changes = plan.RetainerChanges.Where(which).OrderBy(c => c.At).ThenBy(c => c.Id).ToList();
        if (changes.Count > 0)
        {
            lines.Add(new PreviewLine(kind, heading + ": " + changes.Count.ToString(Inv)));
            AddDetails(lines, kind, changes.Select(c => TimeText(c.At, zone) + ": " + (c.Retainer ?? "unknown retainer") + ", " + describe(c)).ToList());
        }
    }

    private static void AddDetails(List<PreviewLine> lines, PreviewLineKind kind, IReadOnlyList<string> changes)
    {
        lines.AddRange(changes.Take(MaxListed).Select(text => new PreviewLine(kind, text, true)));
        if (changes.Count > MaxListed)
        {
            lines.Add(new PreviewLine(kind, "and " + (changes.Count - MaxListed).ToString(Inv) + " more", true));
        }
    }
}
