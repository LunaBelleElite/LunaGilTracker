using System.Globalization;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Sync;

/// <summary>What an export produced.</summary>
/// <param name="Text">The file's text.</param>
/// <param name="Characters">Characters written.</param>
/// <param name="Entries">Entries written (each counted once, however many revisions).</param>
/// <param name="Revisions">Revisions written.</param>
/// <param name="Snapshots">Gil readings written.</param>
/// <param name="Skipped">Characters left out because their ledger is read-only (written by a newer build).</param>
public sealed record SyncExportResult(string Text, int Characters, int Entries, int Revisions, int Snapshots, IReadOnlyList<CharacterKey> Skipped);

/// <summary>
/// Collects every character's ledger (every revision, deleted entries and history included) and gil readings into the text of a
/// sync file. It only reads: the plugin writes the file, and nothing in either store changes.
/// </summary>
public sealed class SyncExportService
{
    private readonly ILedgerStore _ledger;
    private readonly IGilSnapshotStore _snapshots;
    private readonly IClock _clock;

    /// <summary>Creates the service.</summary>
    /// <param name="ledger">The ledger store.</param>
    /// <param name="snapshots">The gil snapshot store.</param>
    /// <param name="clock">Supplies the export time.</param>
    public SyncExportService(ILedgerStore ledger, IGilSnapshotStore snapshots, IClock clock)
    {
        _ledger = ledger;
        _snapshots = snapshots;
        _clock = clock;
    }

    /// <summary>Builds the export. A ledger written by a newer build is left out and listed in the result.</summary>
    /// <param name="machine">A label for this computer, written into the file (shown when the file is imported).</param>
    /// <returns>The file text and what it holds.</returns>
    public SyncExportResult Export(string machine)
    {
        var characters = new List<SyncCharacter>();
        var skipped = new List<CharacterKey>();
        var seen = new HashSet<CharacterKey>();
        foreach (var key in _ledger.Characters())
        {
            if (!seen.Add(key))
            {
                continue;
            }

            var load = _ledger.Load(key);
            if (load.State != LedgerLoadState.Ok)
            {
                skipped.Add(key);
                continue;
            }

            var snapshots = _snapshots.Read(key);
            if (load.Revisions.Count > 0 || snapshots.Count > 0)
            {
                characters.Add(new SyncCharacter(key, load.Revisions.ToList(), snapshots.ToList()));
            }
        }

        var text = SyncFileCodec.Encode(new SyncFile(_clock.UtcNow, machine ?? string.Empty, characters));
        return new SyncExportResult(
            text,
            characters.Count,
            characters.Sum(c => c.Revisions.Select(r => r.Id).Distinct().Count()),
            characters.Sum(c => c.Revisions.Count),
            characters.Sum(c => c.Snapshots.Count),
            skipped);
    }

    /// <summary>A file name for an export: the computer's label and the UTC date, with the <c>.lgtsync</c> extension. Characters a file name cannot hold become <c>_</c>, spaces <c>-</c>.</summary>
    /// <param name="machine">The computer's label; blank gives <c>computer</c>.</param>
    /// <param name="at">The export time.</param>
    /// <returns>The file name, without a folder.</returns>
    public static string FileName(string machine, DateTimeOffset at)
    {
        var label = new System.Text.StringBuilder();
        foreach (var c in (machine ?? string.Empty).Trim())
        {
            label.Append(char.IsWhiteSpace(c) ? '-' : char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_');
        }

        var text = label.Length == 0 ? "computer" : label.ToString();
        return text + "-" + at.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + SyncFileCodec.Extension;
    }
}
