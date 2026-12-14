using System.Globalization;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Evidence;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Scope;
using LunaGilTracker.Core.Settings;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui;
using LunaGilTracker.Core.Ui.Tips;
using TipHelper = LunaGilTracker.Windows.Theme.Tip;
using LunaGilTracker.Windows.Theme;

namespace LunaGilTracker.Windows;

/// <summary>
/// Edits the <see cref="TrackerSettings"/> values. Every change is repaired with
/// <see cref="SettingsRepair"/> and then saved through the supplied action. Changes apply on the
/// next evaluation and never trigger a fetch.
/// </summary>
public sealed class SettingsWindow : Window
{
    private static readonly string[] JudgeByNames = { SettingsLabels.JudgeByOwnScope, SettingsLabels.JudgeByDataCenter };

    private readonly TrackerSettings _settings;
    private readonly TrackerSettings _defaults = new();
    private readonly Action _save;
    private readonly Func<LedgerSettings> _getLedger;
    private readonly Action<LedgerSettings> _setLedger;
    private readonly IPluginLog _log;
    private readonly Func<ThemeSettings>? _getTheme;
    private readonly Action<ThemeSettings>? _setTheme;
    private readonly Func<IReadOnlyList<WorldChoice>>? _getWorldChoices;
    private readonly Func<IReadOnlyList<RowEvidenceSummary>>? _getEvidence;
    private readonly Func<int>? _getDiscoveryCount;
    private IReadOnlyList<RowEvidenceSummary>? _evidenceShown;
    private string[] _evidenceLines = Array.Empty<string>();
    private string _evidenceVerified = string.Empty;
    private ThemeSettings _fallbackTheme = new();
    private IDisposable? _styleScope;
    private bool _themeDirty;
    private bool _pasteFailed;
    private readonly ThemeLibrary? _themes;
    private IReadOnlyList<string> _themeNames = Array.Empty<string>();
    private long _themeNamesAt = long.MinValue;
    private string _themeName = string.Empty;
    private string _themeChosen = string.Empty;
    private string _themeDeleteArmed = string.Empty;
    private string _themeNote = string.Empty;
    private readonly PendingEdit<int> _pendingInts = new();
    private readonly PendingEdit<double> _pendingDoubles = new();
    private readonly PendingEdit<string> _pendingTexts = new();
    private bool _drawFailureLogged;
    private readonly Func<string?, bool>? _startReport;
    private readonly Func<bool>? _reportRunning;
    private readonly Func<DiagnosticWriteResult?>? _lastReport;
    private readonly Action? _testAlert;
    private string _reportNote = string.Empty;
    private DiagnosticWriteResult? _reportResult;
    private string? _reportStatus;

    /// <summary>Creates the window, closed.</summary>
    /// <param name="settings">The live settings object to edit in place.</param>
    /// <param name="save">Persists the settings; called after each change.</param>
    /// <param name="getLedger">Reads the current ledger settings (read afresh each frame, never cached).</param>
    /// <param name="setLedger">Stores new ledger settings in the configuration; the window then calls <paramref name="save"/>.</param>
    /// <param name="log">The plugin log.</param>
    /// <param name="getTheme">Reads the stored theme settings, read afresh each frame; when null the window uses a default theme held in the window itself.</param>
    /// <param name="setTheme">Stores new theme settings in the configuration; the window then calls <paramref name="save"/> once the change settles.</param>
    /// <param name="getWorldChoices">Reads the worlds the default-world combo offers (the same list the add box uses). It must make no request and should return the same list reference until something changes; when null or empty the combo is disabled and reads "Log in to pick a world".</param>
    /// <param name="getEvidence">Reads the row evidence summaries for the read-only "Gil message rows" section; it must be cheap (the service hands back a copy it already holds) and should return the same list reference until something changes. When null the section shows no rows.</param>
    /// <param name="getDiscoveryCount">Reads how many discovery log lines the logged-in character has; only the count, never the lines. When null the count reads 0.</param>
    /// <param name="startReport">Starts a diagnostic report with the player's note (made off the draw thread); false when one is already running. When null the Diagnostic report section is not drawn.</param>
    /// <param name="reportRunning">True while a report is being made; the button is disabled and the working text shown meanwhile.</param>
    /// <param name="lastReport">The newest finished report's result (where it went, or why it failed), or null.</param>
    /// <param name="testAlert">Sends a sample price alert through the switches that are on; when null the button is not drawn.</param>
    public SettingsWindow(TrackerSettings settings, Action save, Func<LedgerSettings> getLedger, Action<LedgerSettings> setLedger, IPluginLog log,
        Func<ThemeSettings>? getTheme = null, Action<ThemeSettings>? setTheme = null,
        Func<IReadOnlyList<WorldChoice>>? getWorldChoices = null,
        Func<IReadOnlyList<RowEvidenceSummary>>? getEvidence = null, Func<int>? getDiscoveryCount = null,
        Func<string?, bool>? startReport = null, Func<bool>? reportRunning = null, Func<DiagnosticWriteResult?>? lastReport = null,
        Action? testAlert = null, string? themesFolder = null)
        : base("Luna Gil Tracker: settings###LGTSettings")
    {
        _settings = settings;
        _save = save;
        _getLedger = getLedger;
        _setLedger = setLedger;
        _log = log;
        _getTheme = getTheme;
        _setTheme = setTheme;
        _getWorldChoices = getWorldChoices;
        _getEvidence = getEvidence;
        _getDiscoveryCount = getDiscoveryCount;
        _startReport = startReport;
        _reportRunning = reportRunning;
        _lastReport = lastReport;
        _testAlert = testAlert;
        _themes = themesFolder is null ? null : new ThemeLibrary(themesFolder);
        Size = new System.Numerics.Vector2(520, 560);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new System.Numerics.Vector2(360, 300), MaximumSize = new System.Numerics.Vector2(4000, 4000) };
    }

    /// <summary>Forgets a pending "Confirm delete", so reopening the window needs both clicks again.</summary>
    public override void OnClose() => _themeDeleteArmed = string.Empty;

    /// <summary>Pushes the ledger style before the window begins, so the title bar is themed too.</summary>
    public override void PreDraw()
    {
        _styleScope?.Dispose();
        _styleScope = null;
        try
        {
            _styleScope = LedgerStyle.Push(ThemeResolver.Resolve(CurrentTheme()));
        }
        catch (Exception ex)
        {
            if (!_drawFailureLogged)
            {
                _drawFailureLogged = true;
                _log.Error("[LGT] Settings window theme push failed: {Error}", LogScrub.Error(ex));
            }
        }
    }

    /// <summary>Pops the ledger style pushed in <see cref="PreDraw"/>.</summary>
    public override void PostDraw()
    {
        _styleScope?.Dispose();
        _styleScope = null;
    }

    /// <summary>Draws the window. Never throws; a failure is logged once.</summary>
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
                _log.Error("[LGT] Settings window draw failed: {Error}", LogScrub.Error(ex));
            }
        }
    }

    private void DrawInner()
    {
        var muted = ThemeResolver.Resolve(CurrentTheme()).TextMuted;
        ImGui.PushStyleColor(ImGuiCol.Text, muted);
        try
        {
            ImGui.TextWrapped(SettingsLabels.Intro);
        }
        finally
        {
            ImGui.PopStyleColor();
        }

        DrawAppearance();

        ImGui.Separator(); ImGui.TextUnformatted(SettingsLabels.OnSaleHeading);
        IntRow(SettingsLabels.MedianWindowDays, SettingsLabels.MedianWindowDaysId, _settings.MedianWindowDays, _defaults.MedianWindowDays, v => _settings.MedianWindowDays = v, SettingsTips.MedianWindowDays);
        IntRow(SettingsLabels.MinDays, SettingsLabels.MinDaysId, _settings.MinDays, _defaults.MinDays, v => _settings.MinDays = v, SettingsTips.MinDays);
        DrawMinDaysWarning();
        DoubleRow(SettingsLabels.PercentBelow, SettingsLabels.PercentBelowId, _settings.PercentBelow * 100, _defaults.PercentBelow * 100, "%", v => _settings.PercentBelow = v / 100, SettingsTips.PercentBelow);
        DoubleRow(SettingsLabels.ThinSalesPerDay, SettingsLabels.ThinSalesPerDayId, _settings.ThinSalesPerDay, _defaults.ThinSalesPerDay, "", v => _settings.ThinSalesPerDay = v, SettingsTips.ThinSalesPerDay);
        DoubleRow(SettingsLabels.StaleAfterHours, SettingsLabels.StaleAfterHoursId, _settings.StaleAfterHours, _defaults.StaleAfterHours, "", v => _settings.StaleAfterHours = v, SettingsTips.StaleAfterHours);
        BoolRow(SettingsLabels.SuppressOnThinSales, SettingsLabels.SuppressOnThinSalesId, _settings.SuppressOnThinSales, _defaults.SuppressOnThinSales, v => _settings.SuppressOnThinSales = v, SettingsTips.SuppressOnThinSales);
        ComboRow(SettingsLabels.JudgeBy, SettingsLabels.JudgeById, JudgeByNames, (int)_settings.JudgeBy, (int)_defaults.JudgeBy, v => _settings.JudgeBy = (JudgeBy)v, SettingsTips.JudgeBy);

        ImGui.Separator(); ImGui.TextUnformatted(SettingsLabels.AlertsHeading);
        Tip(SettingsTips.AlertsHeading);
        BoolRow(SettingsLabels.AlertChatLine, nameof(TrackerSettings.AlertChatLine), _settings.AlertChatLine, _defaults.AlertChatLine, v => _settings.AlertChatLine = v, SettingsTips.AlertChatLine);
        BoolRow(SettingsLabels.AlertToast, nameof(TrackerSettings.AlertToast), _settings.AlertToast, _defaults.AlertToast, v => _settings.AlertToast = v, SettingsTips.AlertToast);
        BoolRow(SettingsLabels.AlertSound, nameof(TrackerSettings.AlertSound), _settings.AlertSound, _defaults.AlertSound, v => _settings.AlertSound = v, SettingsTips.AlertSound);
        if (_testAlert is not null)
        {
            if (ImGui.Button(SettingsLabels.TestAlert + "##alerts"))
            {
                _testAlert();
            }

            Tip(SettingsTips.TestAlert);
        }

        ImGui.Separator(); ImGui.TextUnformatted(SettingsLabels.HistoryHeading);
        IntRow(SettingsLabels.FullResolutionDays, SettingsLabels.FullResolutionDaysId, _settings.FullResolutionDays, _defaults.FullResolutionDays, v => _settings.FullResolutionDays = v, SettingsTips.FullResolutionDays);
        IntRow(SettingsLabels.RollupKeepDays, SettingsLabels.RollupKeepDaysId, _settings.RollupKeepDays, _defaults.RollupKeepDays, v => _settings.RollupKeepDays = v, SettingsTips.RollupKeepDays);
        BoolRow(SettingsLabels.OnlyRecordWatched, SettingsLabels.OnlyRecordWatchedId, _settings.OnlyRecordWatched, _defaults.OnlyRecordWatched, v => _settings.OnlyRecordWatched = v, SettingsTips.OnlyRecordWatched);

        ImGui.Separator(); ImGui.TextUnformatted("New entries");
        DefaultWorldRow();

        DrawBackfill();
        DrawLedger();
        DrawDiagnostics();
    }

    private void DrawMinDaysWarning()
    {
        var warning = SettingsLabels.MinDaysWarning(_settings.MinDays, _settings.MedianWindowDays);
        if (warning is null)
        {
            return;
        }

        ImGui.PushStyleColor(ImGuiCol.Text, ThemeResolver.Resolve(CurrentTheme()).Loss);
        try
        {
            ImGui.TextWrapped(warning);
        }
        finally
        {
            ImGui.PopStyleColor();
        }

        Tip(SettingsTips.MinDaysWarning);
    }

    private const string DefaultWorldLabel = "Default world";
    private const string NoWorldsText = "Log in to pick a world";

    // One combo that mirrors the add box: the same world list, home first. The stored value is only rewritten when the
    // player picks; a stale name or an old data-center kind just shows the resolved choice (home).
    private void DefaultWorldRow()
    {
        var choices = _getWorldChoices?.Invoke() ?? Array.Empty<WorldChoice>();
        var id = "##" + DefaultWorldLabel;
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (choices.Count == 0)
        {
            ImGui.BeginDisabled();
            bool open;
            try
            {
                open = ImGui.BeginCombo(id, NoWorldsText);
            }
            finally
            {
                ImGui.EndDisabled();
            }

            if (open)
            {
                ImGui.EndCombo();
            }

            TipHelper.Last(SettingsTips.DefaultWorld);
        }
        else
        {
            var home = choices.FirstOrDefault(c => c.IsHome)?.Id;
            var shown = DefaultWorld.Shown(_settings, choices, home);
            if (ImGui.BeginCombo(id, shown?.Label ?? "Pick a world"))
            {
                try
                {
                    foreach (var choice in choices)
                    {
                        var isSelected = shown is not null && shown.Id == choice.Id;
                        if (ImGui.Selectable(choice.Label + "###dw" + choice.Id.ToString(CultureInfo.InvariantCulture), isSelected))
                        {
                            var picked = choice;
                            Apply(() => DefaultWorld.Pick(_settings, picked));
                        }
                    }
                }
                finally
                {
                    ImGui.EndCombo();
                }
            }

            Tip(SettingsTips.DefaultWorld);
        }

        RowTail(DefaultWorldLabel, "your home world", DefaultWorld.IsChanged(_settings), () => Apply(() => DefaultWorld.Reset(_settings)), DefaultWorldLabel);
    }

    private static readonly ThemeSlot[] PreviewSlots =
        { ThemeSlot.Page, ThemeSlot.Panel, ThemeSlot.Accent, ThemeSlot.Text, ThemeSlot.Gain, ThemeSlot.Loss };

    private ThemeSettings CurrentTheme() => _getTheme?.Invoke() ?? _fallbackTheme;

    private void ApplyTheme(ThemeSettings next)
    {
        if (_setTheme is null)
        {
            _fallbackTheme = next;
        }
        else
        {
            _setTheme(next);
        }

        _themeDirty = true;
    }

    private static System.Numerics.Vector4 ToVector(uint abgr) => new(
        (abgr & 0xFF) / 255f, ((abgr >> 8) & 0xFF) / 255f, ((abgr >> 16) & 0xFF) / 255f, 1f);

    private static uint ToPacked(System.Numerics.Vector4 v) => ThemeColour.FromRgb(Channel(v.X), Channel(v.Y), Channel(v.Z));

    private static byte Channel(float f) => (byte)Math.Clamp((int)MathF.Round(f * 255f), 0, 255);

    private static string GroupTitle(ThemeSlotGroup group) => group switch
    {
        ThemeSlotGroup.Surfaces => "Surfaces",
        ThemeSlotGroup.Text => "Text",
        ThemeSlotGroup.Accents => "Accents",
        _ => "Gain and loss",
    };

    private void DrawAppearance()
    {
        if (!ImGui.CollapsingHeader("Appearance##appearance"))
        {
            return;
        }

        var stored = CurrentTheme();
        var effective = ThemeResolver.Resolve(stored);

        // Preset.
        var presets = ThemePresets.All;
        var names = new string[presets.Count];
        var index = 0;
        for (var i = 0; i < presets.Count; i++)
        {
            names[i] = presets[i].DisplayName;
            if (string.Equals(presets[i].Id, stored.PresetId, StringComparison.Ordinal))
            {
                index = i;
            }
        }

        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.Combo("Preset##appearance", ref index, names, names.Length))
        {
            _pasteFailed = false;
            ApplyTheme(new ThemeSettings
            {
                PresetId = presets[index].Id,
                Overrides = new Dictionary<string, uint>(stored.Overrides ?? new Dictionary<string, uint>()),
            });
        }

        Tip(SettingsTips.Preset);

        // Live preview strip.
        foreach (var slot in PreviewSlots)
        {
            ImGui.ColorButton("##preview" + slot, ToVector(effective[slot]),
                ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.NoPicker | ImGuiColorEditFlags.NoTooltip, new System.Numerics.Vector2(26 * ImGuiHelpers.GlobalScale, 26 * ImGuiHelpers.GlobalScale));
            Tip(ThemeSlots.DisplayName(slot));
            ImGui.SameLine();
        }

        ImGui.TextDisabled("Preview");

        // Editors by group.
        foreach (var group in ThemeSlots.Groups)
        {
            ImGui.TextUnformatted(GroupTitle(group));
            foreach (var slot in ThemeSlots.InGroup(group))
            {
                var colour = ToVector(effective[slot]);
                if (ImGui.ColorEdit4("##theme" + slot, ref colour,
                    ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.Uint8 | ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoTooltip))
                {
                    _pasteFailed = false;
                    ApplyTheme(ThemeResolver.SetOverride(stored, slot, ToPacked(colour)));
                }

                Tip(OptionTips.Slot(slot) ?? string.Empty);
                ImGui.SameLine();
                ImGui.TextUnformatted(ThemeSlots.DisplayName(slot));
                Tip(OptionTips.Slot(slot) ?? string.Empty);
                if (stored.Overrides is not null && stored.Overrides.ContainsKey(slot.ToString()))
                {
                    ImGui.SameLine();
                    if (ImGui.SmallButton("Reset##theme" + slot))
                    {
                        ApplyTheme(ThemeResolver.ResetSlot(stored, slot));
                    }

                    Tip(SettingsTips.SlotReset);
                }
            }
        }

        if (ImGui.Button("Reset to preset##appearance"))
        {
            _pasteFailed = false;
            ApplyTheme(ThemeResolver.ResetAll(stored));
        }

        Tip(SettingsTips.ResetToPreset);

        ImGui.SameLine();
        if (ImGui.Button("Copy theme as text##appearance"))
        {
            ImGui.SetClipboardText(ThemeText.Serialize(stored));
            _pasteFailed = false;
        }

        Tip(SettingsTips.CopyTheme);

        ImGui.SameLine();
        if (ImGui.Button("Paste theme##appearance"))
        {
            if (ThemeText.TryParse(ImGui.GetClipboardText(), out var parsed))
            {
                _pasteFailed = false;
                ApplyTheme(parsed);
            }
            else
            {
                _pasteFailed = true;
            }
        }

        Tip(SettingsTips.PasteTheme);

        if (_pasteFailed)
        {
            ImGui.TextColored(ToVector(effective[ThemeSlot.Loss]), "That isn't a theme. Copy one from this window.");
        }

        DrawMyThemes(stored, effective);

        // Save once the change settles (not on every frame of a colour drag).
        if (_themeDirty && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            _themeDirty = false;
            _save();
        }
    }

    // Saved themes. The folder is read every two seconds at most, and again after a change made here.
    private void DrawMyThemes(ThemeSettings stored, LedgerTheme effective)
    {
        if (_themes is null)
        {
            return;
        }

        if (Environment.TickCount64 >= _themeNamesAt)
        {
            _themeNames = _themes.Names();
            _themeNamesAt = Environment.TickCount64 + 2000;
        }

        var scale = ImGuiHelpers.GlobalScale;
        ImGui.TextUnformatted(ThemeLibraryText.Heading);
        Tip(SettingsTips.MyThemes);

        ImGui.SetNextItemWidth(200 * scale);
        ImGui.InputText("##themeName", ref _themeName, ThemeLibrary.MaxNameLength);
        Tip(SettingsTips.ThemeName);

        var named = ThemeLibrary.TryCleanName(_themeName, out var name);
        var existing = named && _themeNames.Contains(name, StringComparer.OrdinalIgnoreCase);
        ImGui.SameLine();
        ImGui.BeginDisabled(!named);
        if (ImGui.Button((existing ? "Replace" : "Save") + "##theme"))
        {
            var saved = _themes.Save(name, stored);
            _themeNote = saved ? ThemeLibraryText.Saved : ThemeLibraryText.SaveFailed;
            _themeChosen = saved ? name : _themeChosen;
            _themeDeleteArmed = string.Empty;
            // Read again now: the list below is drawn this frame, and without the new name it would move the choice off it.
            _themeNames = _themes.Names();
        }

        ImGui.EndDisabled();
        Tip(SettingsTips.ThemeSave);
        if (!named && _themeName.Trim().Length > 0)
        {
            ImGui.TextColored(ToVector(effective[ThemeSlot.Loss]), ThemeLibraryText.BadName);
        }

        if (_themeNames.Count == 0)
        {
            ImGui.TextDisabled(ThemeLibraryText.NoneSaved);
        }
        else
        {
            DrawSavedThemes(scale);
        }

        if (ImGui.Button("Open themes folder##theme"))
        {
            _themeNote = OpenDirectory(_themes.Folder, create: true) ? string.Empty : ThemeLibraryText.FolderFailed;
        }

        Tip(SettingsTips.ThemeFolder);
        if (_themeNote.Length > 0)
        {
            ImGui.TextDisabled(_themeNote);
        }
    }

    private void DrawSavedThemes(float scale)
    {
        var names = _themeNames.ToArray();
        var chosen = Math.Max(0, Array.FindIndex(names, n => string.Equals(n, _themeChosen, StringComparison.OrdinalIgnoreCase)));
        ImGui.SetNextItemWidth(200 * scale);
        if (ImGui.Combo("##themeList", ref chosen, names, names.Length))
        {
            _themeName = names[chosen];
            _themeDeleteArmed = string.Empty;
        }

        _themeChosen = names[chosen];
        Tip(SettingsTips.ThemeList);

        ImGui.SameLine();
        if (ImGui.Button("Load##theme"))
        {
            if (_themes!.TryLoad(_themeChosen, out var loaded))
            {
                _pasteFailed = false;
                _themeNote = ThemeLibraryText.Loaded;
                ApplyTheme(loaded);
            }
            else
            {
                _themeNote = ThemeLibraryText.LoadFailed;
            }
        }

        Tip(SettingsTips.ThemeLoad);

        ImGui.SameLine();
        var armed = string.Equals(_themeDeleteArmed, _themeChosen, StringComparison.Ordinal);
        if (ImGui.Button((armed ? "Confirm delete" : "Delete") + "##theme"))
        {
            if (armed)
            {
                _themeNote = _themes!.Delete(_themeChosen) ? ThemeLibraryText.Deleted : ThemeLibraryText.DeleteFailed;
                _themeNamesAt = long.MinValue;
            }

            _themeDeleteArmed = armed ? string.Empty : _themeChosen;
        }

        Tip(SettingsTips.ThemeDelete);
    }

    private void DrawBackfill()
    {
        ImGui.Separator(); ImGui.TextUnformatted(BackfillSettingsUi.GroupTitle);

        var track = _settings.TrackAcrossWorlds;
        if (ImGui.Checkbox(BackfillSettingsUi.TrackAcrossWorldsLabel + "##backfill", ref track))
        {
            Apply(() => _settings.TrackAcrossWorlds = track);
        }

        Tip(BackfillSettingsUi.TrackAcrossWorldsTip);

        var past = _settings.FetchPastSales;
        if (ImGui.Checkbox(BackfillSettingsUi.FetchPastSalesLabel + "##backfill", ref past))
        {
            Apply(() => _settings.FetchPastSales = past);
        }

        Tip(BackfillSettingsUi.FetchPastSalesTip);

        BackfillInt(BackfillSettingsUi.HistoryDaysLabel, BackfillSettingsUi.HistoryDaysLabel, _settings.HistoryDays, _defaults.HistoryDays,
            BackfillSettingsUi.MinHistoryDays, BackfillSettingsUi.MaxHistoryDays, v => BackfillSettingsUi.SetHistoryDays(_settings, v), SettingsTips.HistoryDays);
        BackfillInt(BackfillSettingsUi.RequestCeilingLabel, BackfillSettingsUi.RequestCeilingLabel, _settings.RequestCeiling, _defaults.RequestCeiling,
            BackfillSettingsUi.MinRequestCeiling, BackfillSettingsUi.MaxRequestCeiling, v => BackfillSettingsUi.SetRequestCeiling(_settings, v), SettingsTips.RequestCeiling);

        if (ImGui.CollapsingHeader(BackfillSettingsUi.AdvancedTitle + "##backfill"))
        {
            BackfillInt(BackfillSettingsUi.MaxEntriesLabel, BackfillSettingsUi.MaxEntriesIdKey, _settings.MaxEntriesToReturn, _defaults.MaxEntriesToReturn,
                BackfillSettingsUi.MinMaxEntries, BackfillSettingsUi.MaxMaxEntries, v => BackfillSettingsUi.SetMaxEntries(_settings, v), SettingsTips.MaxEntries);
        }
    }

    private void BackfillInt(string label, string idKey, int value, int def, int min, int max, Action<int> set, string tip)
    {
        var id = "##backfill" + idKey;
        var v = _pendingInts.Read(id, value);
        ImGui.SetNextItemWidth(140 * ImGuiHelpers.GlobalScale);
        var changed = ImGui.InputInt(id, ref v, 1, 10);
        if (_pendingInts.Update(id, value, v, changed, ImGui.IsItemActive(), ImGui.IsItemDeactivatedAfterEdit(), EscapePressed(), out var commit))
        {
            Apply(() => set(commit));
        }

        Tip(tip);

        ImGui.SameLine();
        ImGui.TextUnformatted(label);
        ImGui.SameLine();
        ImGui.TextDisabled("(default " + def.ToString(CultureInfo.InvariantCulture) + ", " + min.ToString(CultureInfo.InvariantCulture) + " to " + max.ToString(CultureInfo.InvariantCulture) + ")");
    }

    private static bool EscapePressed() => ImGui.IsKeyPressed(ImGuiKey.Escape);

    private static void Tip(string text)
    {
        if (ImGui.IsItemHovered())
        {
            TipHelper.Last(text);
        }
    }

    private static string LedgerSwitchTip(string label, string fallback) => label switch
    {
        "Capture automatically" => SettingsTips.CaptureAutomatically,
        "Record unexplained gil changes" => SettingsTips.RecordUnexplainedGilChanges,
        "Label changes from game messages" => SettingsTips.LabelFromGameMessages,
        "Label changes from context" => SettingsTips.LabelFromContext,
        "Record vendor trades" => SettingsTips.RecordVendorTrades,
        "Detect retainer sales from messages" => SettingsTips.DetectRetainerSalesFromMessages,
        "Infer retainer sales from inventory" => SettingsTips.InferRetainerSalesFromInventory,
        _ => fallback,
    };

    private static string LedgerWindowTip(LedgerWindowSetting window) => window switch
    {
        LedgerWindowSetting.PairWindow => SettingsTips.PairWindow,
        LedgerWindowSetting.ExplainWindow => SettingsTips.ExplainWindow,
        LedgerWindowSetting.DuplicateWindow => SettingsTips.DuplicateWindow,
        LedgerWindowSetting.TransferWindow => SettingsTips.TransferWindow,
        _ => SettingsTips.RetainerVisitGap,
    };

    private void DrawLedger()
    {
        ImGui.Separator(); ImGui.TextUnformatted("Ledger");
        ImGui.TextDisabled("Changes apply straight away, no restart. Nothing here deletes recorded entries.");
        var defaults = LedgerSettings.Default;

        foreach (var sw in LedgerSettingsUi.Switches)
        {
            var v = sw.Get(_getLedger());
            if (ImGui.Checkbox(sw.Label + "##ledger", ref v))
            {
                ApplyLedger(sw.With(_getLedger(), v));
            }

            Tip(LedgerSwitchTip(sw.Label, sw.Explanation));

            ImGui.TextDisabled("    " + sw.Explanation);
        }

        foreach (var window in Enum.GetValues<LedgerWindowSetting>())
        {
            var (label, explanation, min, max) = LedgerSettingsUi.Describe(window);
            var seconds = LedgerSettingsUi.SecondsOf(_getLedger(), window);
            var def = LedgerSettingsUi.SecondsOf(defaults, window);
            var id = "##ledger" + LedgerSettingsUi.IdKey(window);
            var shown = _pendingInts.Read(id, seconds);
            ImGui.SetNextItemWidth(140 * ImGuiHelpers.GlobalScale);
            var changed = ImGui.InputInt(id, ref shown, 1, 10);
            if (_pendingInts.Update(id, seconds, shown, changed, ImGui.IsItemActive(), ImGui.IsItemDeactivatedAfterEdit(), EscapePressed(), out var commit))
            {
                ApplyLedger(LedgerSettingsUi.WithSeconds(_getLedger(), window, commit));
            }

            Tip(LedgerWindowTip(window));

            ImGui.SameLine();
            ImGui.TextUnformatted(label);
            ImGui.SameLine();
            ImGui.TextDisabled("(default " + def.ToString(CultureInfo.InvariantCulture) + ", " + min.ToString(CultureInfo.InvariantCulture) + " to " + max.ToString(CultureInfo.InvariantCulture) + ")");
            ImGui.TextDisabled("    " + explanation);
        }

        var storedDays = _getLedger().RetainerSnapshotKeepDays;
        var days = _pendingInts.Read("##ledgerKeepDays", storedDays);
        ImGui.SetNextItemWidth(140 * ImGuiHelpers.GlobalScale);
        var daysChanged = ImGui.InputInt("##ledgerKeepDays", ref days, 1, 10);
        if (_pendingInts.Update("##ledgerKeepDays", storedDays, days, daysChanged, ImGui.IsItemActive(), ImGui.IsItemDeactivatedAfterEdit(), EscapePressed(), out var keepDays))
        {
            ApplyLedger(LedgerSettingsUi.WithKeepDays(_getLedger(), keepDays));
        }

        Tip(SettingsTips.RetainerSnapshotKeepDays);

        ImGui.SameLine();
        ImGui.TextUnformatted(SettingsLabels.RetainerSnapshotKeepDays);
        ImGui.SameLine();
        ImGui.TextDisabled("(default " + defaults.RetainerSnapshotKeepDays.ToString(CultureInfo.InvariantCulture) + ", " + LedgerSettingsUi.MinKeepDays.ToString(CultureInfo.InvariantCulture) + " to " + LedgerSettingsUi.MaxKeepDays.ToString(CultureInfo.InvariantCulture) + ")");
        ImGui.TextDisabled("    Retainers with an unread name, unseen for this many days, are forgotten.");

        if (ImGui.Button("Reset ledger settings to defaults##ledger"))
        {
            ApplyLedger(LedgerSettings.Default);
        }

        Tip(SettingsTips.ResetLedger);

        DrawMessageRows();
    }

    // The read-only "Gil message rows" section. The lines are rebuilt only when the service hands back a new list, never per frame;
    // reading the counts is one lock and a field read each, and nothing here fetches or writes anything.
    private void DrawMessageRows()
    {
        ImGui.Separator(); ImGui.TextUnformatted(EvidenceSectionText.Heading);
        ImGui.TextDisabled(EvidenceSectionText.Explanation);

        var rows = _getEvidence?.Invoke() ?? Array.Empty<RowEvidenceSummary>();
        if (!ReferenceEquals(rows, _evidenceShown))
        {
            _evidenceShown = rows;
            _evidenceLines = rows.Select(EvidenceSectionText.RowLine).ToArray();
            _evidenceVerified = EvidenceSectionText.VerifiedLine(rows);
        }

        ImGui.TextUnformatted(_evidenceVerified);
        Tip(SettingsTips.MessageChecks);
        foreach (var line in _evidenceLines)
        {
            ImGui.TextDisabled("    " + line);
            Tip(SettingsTips.MessageCheckRow);
        }

        ImGui.TextUnformatted(EvidenceSectionText.DiscoveryLine(_getDiscoveryCount?.Invoke() ?? 0));
        Tip(SettingsTips.DiscoveryCount);
    }

    private void ApplyLedger(LedgerSettings next)
    {
        _setLedger(LedgerSettingsUi.Repair(next));
        _save();
    }

    private void Apply(Action set)
    {
        set();
        SettingsRepair.Repair(_settings);
        _save();
    }

    private void IntRow(string label, string idKey, int value, int def, Action<int> set, string tip)
    {
        var id = "##" + idKey;
        var v = _pendingInts.Read(id, value);
        ImGui.SetNextItemWidth(140 * ImGuiHelpers.GlobalScale);
        var changed = ImGui.InputInt(id, ref v, 1, 10);
        if (_pendingInts.Update(id, value, v, changed, ImGui.IsItemActive(), ImGui.IsItemDeactivatedAfterEdit(), EscapePressed(), out var commit))
        {
            Apply(() => set(commit));
        }

        Tip(tip);

        RowTail(label, def.ToString(CultureInfo.InvariantCulture), value != def, () => Apply(() => set(def)), idKey);
    }

    private void DoubleRow(string label, string idKey, double value, double def, string suffix, Action<double> set, string tip)
    {
        var id = "##" + idKey;
        var v = _pendingDoubles.Read(id, value);
        ImGui.SetNextItemWidth(140 * ImGuiHelpers.GlobalScale);
        var changed = ImGui.InputDouble(id, ref v, 0, 0, "%.2f");
        if (_pendingDoubles.Update(id, value, v, changed, ImGui.IsItemActive(), ImGui.IsItemDeactivatedAfterEdit(), EscapePressed(), out var commit))
        {
            Apply(() => set(commit));
        }

        Tip(tip);

        RowTail(label, def.ToString("0.##", CultureInfo.InvariantCulture) + suffix, Math.Abs(value - def) > 1e-9, () => Apply(() => set(def)), idKey);
    }

    private void BoolRow(string label, string idKey, bool value, bool def, Action<bool> set, string tip)
    {
        var v = value;
        if (ImGui.Checkbox("##" + idKey, ref v))
        {
            Apply(() => set(v));
        }

        Tip(tip);

        RowTail(label, def ? "on" : "off", value != def, () => Apply(() => set(def)), idKey);
    }

    private void ComboRow(string label, string idKey, string[] names, int value, int def, Action<int> set, string tip)
    {
        var v = value;
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.Combo("##" + idKey, ref v, names, names.Length))
        {
            Apply(() => set(v));
        }

        var defName = def >= 0 && def < names.Length ? names[def] : def.ToString(CultureInfo.InvariantCulture);
        Tip(tip);

        RowTail(label, defName, value != def, () => Apply(() => set(def)), idKey);
    }

    private void TextRow(string label, string idKey, string value, string def, Action<string> set, string tip)
    {
        var id = "##" + idKey;
        var stored = value ?? string.Empty;
        var v = _pendingTexts.Read(id, stored);
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        var changed = ImGui.InputText(id, ref v, 64);
        if (_pendingTexts.Update(id, stored, v, changed, ImGui.IsItemActive(), ImGui.IsItemDeactivatedAfterEdit(), EscapePressed(), out var commit))
        {
            Apply(() => set(commit.Trim()));
        }

        Tip(tip);

        RowTail(label, def.Length == 0 ? "(empty)" : def, value != def, () => Apply(() => set(def)), idKey);
    }

    private static void RowTail(string label, string defText, bool changed, Action reset, string id)
    {
        ImGui.SameLine();
        ImGui.TextUnformatted(label);
        ImGui.SameLine();
        ImGui.TextDisabled("(default " + defText + ")");
        if (changed)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Reset##" + id))
            {
                reset();
            }

            Tip(SettingsTips.RowReset);
        }
    }

    // Note box: start.
    // ImGui's text box has no word wrap, so NoteWrap adds line breaks to the text in the box and _reportNote is that text
    // without them. While the box is active only its edit callback changes the text. Undo is off: ImGui's undo would not
    // know about the added breaks and could garble the note.
    private readonly byte[] _noteBytes = new byte[32 * 1024];
    private string _noteShown = string.Empty;
    private float _noteWidth;
    private float _noteWrappedWidth;
    private bool _noteActive;
    private bool _noteFailureLogged;

    private void DrawNoteBox()
    {
        var style = ImGui.GetStyle();

        // The room inside the box, less the scrollbar and one space, so a space typed at the end of a line stays in view.
        _noteWidth = ImGui.GetContentRegionAvail().X - 1 - (2 * style.FramePadding.X) - style.ScrollbarSize - ImGui.CalcTextSize(" ").X;
        if (!_noteActive && _noteWidth != _noteWrappedWidth)
        {
            WriteNote(RewrapNote(_noteShown, 0, 0, 0).Text);
        }

        ImGui.InputTextMultiline(
            "##lgtReportNote",
            _noteBytes.AsSpan(),
            new System.Numerics.Vector2(-1, 80 * ImGuiHelpers.GlobalScale),
            ImGuiInputTextFlags.CallbackAlways | ImGuiInputTextFlags.NoHorizontalScroll | ImGuiInputTextFlags.NoUndoRedo,
            OnNoteEdit);
        _noteActive = ImGui.IsItemActive();
        TipHelper.Last(DiagnosticTips.NoteBox);
        var end = Array.IndexOf(_noteBytes, (byte)0);
        _noteShown = Encoding.UTF8.GetString(_noteBytes, 0, end < 0 ? _noteBytes.Length : end);
        _reportNote = NoteWrap.Unwrap(_noteShown);
    }

    private WrappedNote RewrapNote(string current, int cursor, int selectionStart, int selectionEnd)
    {
        _noteWrappedWidth = _noteWidth;
        return NoteWrap.Rewrap(
            _noteShown, current, cursor, selectionStart, selectionEnd, DiagnosticReport.MaxNoteChars, _noteWidth,
            static line => ImGui.CalcTextSize(line).X, ImGui.IsKeyDown(ImGuiKey.RightArrow));
    }

    private void WriteNote(string text)
    {
        var length = Encoding.UTF8.GetBytes(text, _noteBytes.AsSpan(0, _noteBytes.Length - 1));
        _noteBytes[length] = 0;
        _noteShown = text;
    }

    // Runs inside InputTextMultiline every frame the box is active. Nothing may be thrown back into ImGui.
    private int OnNoteEdit(ref ImGuiInputTextCallbackData data)
    {
        try
        {
            ReadOnlySpan<byte> bytes = data.BufTextSpan;
            var current = Encoding.UTF8.GetString(bytes);
            var cursor = CharIndex(bytes, data.CursorPos);
            var start = CharIndex(bytes, data.SelectionStart);
            var end = CharIndex(bytes, data.SelectionEnd);
            UnwrapCopiedText();
            if (current == _noteShown && _noteWidth == _noteWrappedWidth && !NoteWrap.IsInsideBreak(current, cursor)
                && !NoteWrap.IsInsideBreak(current, start) && !NoteWrap.IsInsideBreak(current, end))
            {
                return 0;
            }

            var wrapped = RewrapNote(current, cursor, start, end);
            _noteShown = wrapped.Text;
            if (wrapped == new WrappedNote(current, cursor, start, end))
            {
                return 0;
            }

            var buffer = data.BufSpan;
            var length = Encoding.UTF8.GetBytes(wrapped.Text, buffer[..^1]);
            buffer[length] = 0;
            data.BufTextLen = length;
            data.BufDirty = 1;
            data.CursorPos = Encoding.UTF8.GetByteCount(wrapped.Text.AsSpan(0, wrapped.Cursor));
            data.SelectionStart = Encoding.UTF8.GetByteCount(wrapped.Text.AsSpan(0, wrapped.SelectionStart));
            data.SelectionEnd = Encoding.UTF8.GetByteCount(wrapped.Text.AsSpan(0, wrapped.SelectionEnd));
        }
        catch (Exception ex)
        {
            if (!_noteFailureLogged)
            {
                _noteFailureLogged = true;
                _log.Error("[LGT] Settings window note box failed: {Error}", LogScrub.Error(ex));
            }
        }

        return 0;
    }

    private static int CharIndex(ReadOnlySpan<byte> utf8, int byteIndex) =>
        Encoding.UTF8.GetCharCount(utf8[..Math.Clamp(byteIndex, 0, utf8.Length)]);

    // ImGui has just copied or cut part of the box's text, added breaks and all: take them out of the clipboard.
    private void UnwrapCopiedText()
    {
        var io = ImGui.GetIO();
        var copying = (io.KeyCtrl && (ImGui.IsKeyDown(ImGuiKey.C) || ImGui.IsKeyDown(ImGuiKey.X) || ImGui.IsKeyDown(ImGuiKey.Insert)))
            || (io.KeyShift && ImGui.IsKeyDown(ImGuiKey.Delete));
        if (!copying)
        {
            return;
        }

        var copied = ImGui.GetClipboardText();
        if (copied is not null && copied.Contains('\r', StringComparison.Ordinal) && _noteShown.Contains(copied, StringComparison.Ordinal))
        {
            ImGui.SetClipboardText(NoteWrap.Unwrap(copied));
        }
    }

    // Note box: end.

    // The diagnostic report: a note box, the button, then the saved path with Open folder and Copy path, or the failure line.
    // OI-134 (2026-12-12; was: the report was gathered, built and written on this thread when the button was pressed): the
    // button starts it, the work runs in a task, and until it ends the button is disabled and the working text is shown.
    // Nothing is sent anywhere.
    private void DrawDiagnostics()
    {
        if (_startReport is null)
        {
            return;
        }

        var running = _reportRunning?.Invoke() ?? false;
        var last = _lastReport?.Invoke();
        if (!ReferenceEquals(last, _reportResult))
        {
            _reportResult = last;
            _reportStatus = null;
        }

        var theme = ThemeResolver.Resolve(CurrentTheme());
        ImGui.Separator();
        ImGui.TextUnformatted(DiagnosticText.Heading);
        ImGui.PushStyleColor(ImGuiCol.Text, theme.TextMuted);
        try
        {
            ImGui.TextWrapped(DiagnosticText.Intro);
        }
        finally
        {
            ImGui.PopStyleColor();
        }

        ImGui.TextUnformatted(DiagnosticText.NoteLabel);
        DrawNoteBox();

        bool pressed;
        ImGui.BeginDisabled(running);
        try
        {
            pressed = ImGui.Button(DiagnosticText.CreateButton + "##diagnostics");
        }
        finally
        {
            ImGui.EndDisabled();
        }

        TipHelper.Last(DiagnosticTips.CreateReport);
        if (pressed && !running && _startReport(_reportNote))
        {
            running = true;
        }

        if (running)
        {
            ImGui.TextDisabled(DiagnosticText.Creating);
        }
        else if (_reportResult is { Ok: true, Path: { } path })
        {
            // The label and the path are one link: a click copies the folder, ready for File Explorer's address bar.
            ImGui.BeginGroup();
            ImGui.TextUnformatted(DiagnosticText.SavedLabel);
            ImGui.TextWrapped(path);
            ImGui.EndGroup();
            if (ImGui.IsItemHovered())
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            }

            if (ImGui.IsItemClicked())
            {
                ImGui.SetClipboardText(Path.GetDirectoryName(path) ?? path);
                _reportStatus = DiagnosticText.FolderCopied;
            }

            TipHelper.Last(DiagnosticTips.ReportPath);
            if (ImGui.Button(DiagnosticText.OpenFolderButton + "##diagnostics"))
            {
                _reportStatus = OpenFolder(path) ? null : DiagnosticText.OpenFolderFailed;
            }

            TipHelper.Last(DiagnosticTips.OpenFolder);
            ImGui.SameLine();
            if (ImGui.Button(DiagnosticText.CopyPathButton + "##diagnostics"))
            {
                ImGui.SetClipboardText(path);
                _reportStatus = DiagnosticText.Copied;
            }

            TipHelper.Last(DiagnosticTips.CopyPath);
            if (_reportStatus is not null)
            {
                ImGui.TextDisabled(_reportStatus);
            }
        }
        else if (_reportResult is { Ok: false } failed)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, theme[ThemeSlot.Loss]);
            try
            {
                ImGui.TextWrapped(DiagnosticText.Failed(failed.Error));
            }
            finally
            {
                ImGui.PopStyleColor();
            }
        }
    }

    // Opens the folder holding the report in the system file browser. False when that failed (the player can copy the path).
    private bool OpenFolder(string file) => OpenDirectory(Path.GetDirectoryName(file), create: false);

    private bool OpenDirectory(string? folder, bool create)
    {
        try
        {
            if (string.IsNullOrEmpty(folder))
            {
                return false;
            }

            if (create)
            {
                Directory.CreateDirectory(folder);
            }

            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = folder, UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            _log.Warning("[LGT] could not open a folder ({Kind})", ex.GetType().Name);
            return false;
        }
    }
}
