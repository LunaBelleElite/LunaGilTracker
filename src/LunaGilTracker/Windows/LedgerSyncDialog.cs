using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using LunaGilTracker.Adapters;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Editing;
using LunaGilTracker.Core.Ledger.Sync;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui;
using LunaGilTracker.Core.Ui.Tips;
using LunaGilTracker.Windows.Theme;
using LunaPluginsLibrary.Ui;

namespace LunaGilTracker.Windows;

/// <summary>
/// The dialog that moves a ledger between two computers. The export half writes one sync file (every character's full ledger history
/// and gil readings) into the export folder. The import half lists the sync files in that folder, shows what importing the chosen one
/// would do before anything is written, asks for a reason, says plainly that a safety copy is made first, then runs the import and
/// shows the result. The file is read and planned once per choice, not every frame. Compile-checked only: how it looks and behaves in
/// game is unverified.
/// </summary>
public sealed class LedgerSyncDialog : Window
{
    private static readonly Vector4 WarnColor = new(1f, 0.75f, 0.3f, 1f);

    private readonly ILedgerStore _store;
    private readonly SyncExportService _export;
    private readonly SyncImportService _import;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private readonly Func<ThemeSettings>? _getTheme;

    private IReadOnlyList<SyncFileInfo> _files = Array.Empty<SyncFileInfo>();
    private SyncFileInfo? _selected;
    private SyncPlan? _plan;
    private string? _readError;
    private string _reason = string.Empty;
    private SyncResult? _result;
    private string _exportLine = string.Empty;
    private string? _skippedLine;
    private bool _exportFailed;
    private bool _openFolderFailed;
    private bool _drawFailureLogged;
    private IDisposable? _style;

    /// <summary>Creates the dialog, closed.</summary>
    /// <param name="store">Gives the export folder.</param>
    /// <param name="export">Builds the sync file's text.</param>
    /// <param name="import">Previews and runs an import.</param>
    /// <param name="clock">The clock; names the export file.</param>
    /// <param name="log">The plugin log.</param>
    /// <param name="getTheme">Reads the colour theme settings, or null for the default theme.</param>
    public LedgerSyncDialog(
        ILedgerStore store, SyncExportService export, SyncImportService import, IClock clock, IPluginLog log, Func<ThemeSettings>? getTheme = null)
        : base(SyncDialogText.Title + "###LGTLedgerSync")
    {
        _store = store;
        _export = export;
        _import = import;
        _clock = clock;
        _log = log;
        _getTheme = getTheme;
        Size = new Vector2(620, 640);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(420, 320), MaximumSize = new Vector2(4000, 4000) };
    }

    /// <summary>Raised after an import wrote something, so the window showing the ledger can reload.</summary>
    public event Action? Changed;

    /// <inheritdoc />
    public override void PreDraw()
    {
        _style?.Dispose();
        _style = LedgerStyle.Push(LedgerThemes.Resolve(_getTheme?.Invoke()));
    }

    /// <inheritdoc />
    public override void PostDraw()
    {
        _style?.Dispose();
        _style = null;
    }

    /// <summary>Opens the dialog with a fresh list of sync files and nothing chosen.</summary>
    public void Open()
    {
        Clear();
        _exportLine = string.Empty;
        _skippedLine = null;
        _exportFailed = false;
        RefreshFiles();
        IsOpen = true;
    }

    /// <summary>Draws the dialog. Never throws; a failure is logged once.</summary>
    public override void Draw()
    {
        try
        {
            DrawInner();
        }
        catch (Exception ex)
        {
            if (!_drawFailureLogged)
            {
                _drawFailureLogged = true;
                _log.Error("[LGT] Sync dialog draw failed: {Error}", LogScrub.Error(ex));
            }
        }
    }

    private void Clear()
    {
        _selected = null;
        _plan = null;
        _readError = null;
        _reason = string.Empty;
        _result = null;
    }

    private void RefreshFiles()
    {
        _files = SyncFileCatalog.List(_store.ExportDirectory);
        if (_selected is { } chosen && !_files.Any(f => f.Path == chosen.Path))
        {
            Clear();
        }
    }

    private void DrawInner()
    {
        DrawExport();
        ImGui.Separator();
        DrawImport();
    }

    private void DrawExport()
    {
        ImGui.TextWrapped(SyncDialogText.ExportIntro);
        if (ImGui.Button(SyncDialogText.ExportButton + "##syncExport"))
        {
            RunExport();
        }

        Tip.Last(DialogTips.SyncExport);
        if (_exportLine.Length > 0)
        {
            if (_exportFailed)
            {
                ImGui.TextColored(WarnColor, _exportLine);
            }
            else
            {
                ImGui.TextWrapped(_exportLine);
                if (ImGui.Button(SyncDialogText.OpenFolderButton + "##syncOpenFolder"))
                {
                    _openFolderFailed = !OpenExportFolder();
                }

                Tip.Last(DialogTips.SyncOpenFolder);
                if (_openFolderFailed)
                {
                    ImGui.TextColored(WarnColor, SyncDialogText.OpenFolderFailed);
                }
            }
        }

        if (_skippedLine is not null)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(WarnColor, _skippedLine);
            ImGui.PopTextWrapPos();
        }
    }

    // Opens the export folder in the system file browser, creating it if missing. False when that failed (the path is shown, so the player can open it).
    private bool OpenExportFolder()
    {
        try
        {
            var directory = _store.ExportDirectory;
            if (string.IsNullOrWhiteSpace(directory))
            {
                return false;
            }

            // On a computer that has never exported, the folder does not exist yet; make it so there is somewhere to drop the file.
            Directory.CreateDirectory(directory);
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = directory, UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            _log.Warning("[LGT] could not open the export folder ({Kind})", ex.GetType().Name);
            return false;
        }
    }

    private void RunExport()
    {
        _skippedLine = null;
        _openFolderFailed = false;
        try
        {
            var directory = _store.ExportDirectory;
            if (string.IsNullOrWhiteSpace(directory))
            {
                _exportFailed = true;
                _exportLine = SyncDialogText.NoExportFolder;
                return;
            }

            var machine = Environment.MachineName;
            var result = _export.Export(machine);
            _skippedLine = SyncDialogText.SkippedLine(result);
            if (result.Characters == 0)
            {
                _exportFailed = true;
                _exportLine = "There is nothing to export yet: no character has entries or gil readings that can be exported.";
                return;
            }

            var path = Path.Combine(directory, SyncExportService.FileName(machine, _clock.UtcNow));
            var replaced = File.Exists(path);
            AtomicFile.Write(path, result.Text);
            _exportFailed = false;
            _exportLine = SyncDialogText.ExportLine(result, path, replaced);
            RefreshFiles();
        }
        catch (Exception ex)
        {
            _exportFailed = true;
            _exportLine = "The export failed: " + ex.Message;
            _log.Error("[LGT] Sync file export failed: {Error}", LogScrub.Error(ex));
        }
    }

    private void DrawImport()
    {
        ImGui.TextWrapped(SyncDialogText.ImportIntro);
        var directory = _store.ExportDirectory;
        if (string.IsNullOrWhiteSpace(directory))
        {
            ImGui.TextColored(WarnColor, SyncDialogText.NoExportFolder);
            DrawClose();
            return;
        }

        ImGui.TextDisabled("Folder: " + directory);
        if (ImGui.Button(SyncDialogText.RefreshButton + "##syncRefresh"))
        {
            RefreshFiles();
        }

        Tip.Last(DialogTips.SyncRefresh);
        ImGui.SameLine();
        if (ImGui.Button(SyncDialogText.OpenFolderButton + "##syncOpenFolderImport"))
        {
            _openFolderFailed = !OpenExportFolder();
        }

        Tip.Last(DialogTips.SyncOpenFolder);
        if (_openFolderFailed)
        {
            ImGui.TextColored(WarnColor, SyncDialogText.OpenFolderFailed);
        }

        if (_files.Count == 0)
        {
            ImGui.TextDisabled(SyncDialogText.NoFiles);
        }
        else
        {
            DrawFileList();
        }

        if (_readError is not null)
        {
            ImGui.TextColored(WarnColor, _readError);
        }

        if (_plan is { } plan)
        {
            ImGui.Separator();
            DrawPlan(plan);
            ImGui.Separator();
            DrawRun(plan);
        }
        else
        {
            DrawClose();
        }
    }

    private void DrawFileList()
    {
        var zone = TimeZoneInfo.Local;
        if (ImGui.BeginChild("##syncFiles", new Vector2(0f, 110f * ImGuiHelpers.GlobalScale), true, ImGuiWindowFlags.None))
        {
            foreach (var file in _files)
            {
                var chosen = _selected is { } s && s.Path == file.Path;
                if (ImGui.Selectable(SyncDialogText.FileLabel(file, zone) + "##syncFile" + file.Path, chosen))
                {
                    Choose(file);
                }

                Tip.Last(DialogTips.SyncFileList);
            }
        }

        ImGui.EndChild();
    }

    private void Choose(SyncFileInfo file)
    {
        Clear();
        _selected = file;
        var read = SyncFileCatalog.Read(file.Path);
        if (read.Text is null)
        {
            _readError = read.Error;
            return;
        }

        _plan = _import.Plan(read.Text);
    }

    private static void DrawPlan(SyncPlan plan)
    {
        if (SyncDialogText.SourceLine(plan, TimeZoneInfo.Local) is { } source)
        {
            ImGui.TextWrapped(source);
        }

        if (plan.Refusal is not null)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(WarnColor, plan.Refusal);
            ImGui.PopTextWrapPos();
            return;
        }

        foreach (var character in plan.Characters)
        {
            ImGui.TextUnformatted(character.Character.ToDisplayString());
            foreach (var line in SyncDialogText.CharacterLines(character, TimeZoneInfo.Local))
            {
                if (line.Indented)
                {
                    ImGui.Indent();
                }

                if (line.Kind == SyncDialogText.PreviewLineKind.Refusal)
                {
                    ImGui.PushTextWrapPos(0f);
                    ImGui.TextColored(WarnColor, line.Text);
                    ImGui.PopTextWrapPos();
                }
                else
                {
                    ImGui.TextWrapped(line.Text);
                }

                Tip.Last(OptionTips.SyncLine(line.Kind));
                if (line.Indented)
                {
                    ImGui.Unindent();
                }
            }
        }

        if (plan.Characters.Count == 0)
        {
            ImGui.TextDisabled("The file holds no characters.");
            return;
        }

        ImGui.TextWrapped(SyncDialogText.TotalsLine(plan));
        if (!plan.CanApply)
        {
            ImGui.TextColored(WarnColor, SyncDialogText.CharacterRefusedNote);
        }
        else if (!plan.HasChanges)
        {
            ImGui.TextDisabled(SyncDialogText.NothingToImport);
        }
    }

    private void DrawRun(SyncPlan plan)
    {
        ImGui.TextWrapped(SyncDialogText.SafetyCopyLine);
        ImGui.SetNextItemWidth(380f * ImGuiHelpers.GlobalScale);
        var blank = string.IsNullOrWhiteSpace(_reason);
        var theme = LedgerThemes.Resolve(_getTheme?.Invoke());
        Widgets.ReasonBox("##syncReason", ReasonText.Required, ref _reason, blank, theme.Accent);
        Tip.Last(DialogTips.SyncReason);
        if (blank)
        {
            Widgets.ReasonPrompt(ReasonText.Prompt, theme.Accent);
        }

        var allowed = plan.CanApply && plan.HasChanges && !blank && _result is not { Succeeded: true };
        if (!allowed)
        {
            ImGui.BeginDisabled();
        }

        try
        {
            if (ImGui.Button(SyncDialogText.ImportButton + "##syncImport"))
            {
                RunImport(plan);
            }

            Tip.Last(DialogTips.SyncImport);
        }
        finally
        {
            if (!allowed)
            {
                ImGui.EndDisabled();
            }
        }

        ImGui.SameLine();
        DrawClose();

        if (_result is { } result)
        {
            if (result.Succeeded)
            {
                ImGui.TextWrapped(SyncDialogText.ResultLine(result));
            }
            else
            {
                ImGui.TextColored(WarnColor, SyncDialogText.ResultLine(result));
            }
        }
    }

    private void DrawClose()
    {
        if (ImGui.Button(SyncDialogText.CloseButton + "##syncClose"))
        {
            IsOpen = false;
        }

        Tip.Last(DialogTips.SyncClose);
    }

    private void RunImport(SyncPlan plan)
    {
        try
        {
            _result = _import.Apply(plan, _reason);
            if (_result.Succeeded)
            {
                Changed?.Invoke();
                // Plan again from the same file: it now says there is nothing left to do, and a second press cannot write twice.
                if (plan.File is { } file)
                {
                    _plan = _import.Plan(file);
                }
            }
        }
        catch (Exception ex)
        {
            _result = new SyncResult(false, "The import failed: " + ex.Message, 0, 0, 0, 0, 0, 0, 0);
            _log.Error("[LGT] Sync import failed: {Error}", LogScrub.Error(ex));
        }
    }
}
