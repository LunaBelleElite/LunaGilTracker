using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Editing;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui;
using LunaGilTracker.Core.Ui.Tips;
using LunaGilTracker.Windows.Theme;
using LunaPluginsLibrary.Ui;

namespace LunaGilTracker.Windows;

/// <summary>
/// The dialog that merges one character's ledger into another's, for a renamed or world-transferred character. It
/// shows the preview from <see cref="LedgerMergeService.Plan"/> before anything is written, asks for a reason, says
/// plainly that a safety copy is made first and that the source is never changed, then runs the merge and shows the
/// result. The preview is worked out once per choice of source and target, not every frame. Compile-checked only:
/// how it looks and behaves in game is unverified.
/// </summary>
public sealed class LedgerMergeDialog : Window
{
    /// <summary>The line telling the player about the safety copy.</summary>
    private const string SafetyCopyLine =
        "A safety copy of the affected months of the target ledger is made first. If it cannot be made, nothing is merged. "
        + "The source ledger is never changed or deleted.";

    private static readonly Vector4 WarnColor = new(1f, 0.75f, 0.3f, 1f);

    private readonly ILedgerStore _store;
    private readonly LedgerMergeService _merge;
    private readonly Func<CharacterKey?> _currentCharacter;
    private readonly IPluginLog _log;

    private IReadOnlyList<CharacterKey> _characters = Array.Empty<CharacterKey>();
    private CharacterKey? _source;
    private CharacterKey? _target;
    private MergePlan? _plan;
    private (CharacterKey Source, CharacterKey Target)? _planFor;
    private string _reason = string.Empty;
    private MergeResult? _result;
    private bool _drawFailureLogged;
    private readonly Func<ThemeSettings>? _getTheme;
    private IDisposable? _style;

    /// <summary>Creates the dialog, closed.</summary>
    /// <param name="store">Lists the characters that have ledgers.</param>
    /// <param name="merge">Previews and runs the merge.</param>
    /// <param name="currentCharacter">The logged-in character's key, or null; the default target.</param>
    /// <param name="log">The plugin log.</param>
    public LedgerMergeDialog(ILedgerStore store, LedgerMergeService merge, Func<CharacterKey?> currentCharacter, IPluginLog log, Func<ThemeSettings>? getTheme = null)
        : base("Luna Gil Tracker: Merge Ledgers###LGTLedgerMerge")
    {
        _store = store;
        _merge = merge;
        _currentCharacter = currentCharacter;
        _log = log;
        _getTheme = getTheme;
        Size = new Vector2(560, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(400, 300), MaximumSize = new Vector2(4000, 4000) };
    }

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

    /// <summary>Raised after a merge ran, so the window showing the ledger can reload.</summary>
    public event Action? Changed;

    /// <summary>Opens the dialog with a fresh list of ledgers and the logged-in character as the target.</summary>
    public void Open()
    {
        var list = _store.Characters().ToList();
        if (_currentCharacter() is { } me && !list.Contains(me))
        {
            list.Add(me);
        }

        _characters = list;
        _source = null;
        _target = _currentCharacter();
        _plan = null;
        _planFor = null;
        _reason = string.Empty;
        _result = null;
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
                _log.Error("[LGT] Merge dialog draw failed: {Error}", LogScrub.Error(ex));
            }
        }
    }

    private void DrawInner()
    {
        ImGui.TextWrapped("Copy the entries of an old ledger (for example before a rename or a world transfer) into another ledger.");
        DrawPicker("From (the old ledger)", ref _source, "mergeSource", DialogTips.MergeSource);
        DrawPicker("Into (the target)", ref _target, "mergeTarget", DialogTips.MergeTarget);

        if (_source is not { } source || _target is not { } target)
        {
            ImGui.TextDisabled("Pick both ledgers to see what a merge would do.");
            return;
        }

        if (_plan is null || _planFor is null || !_planFor.Value.Source.Equals(source) || !_planFor.Value.Target.Equals(target))
        {
            _plan = _merge.Plan(source, target);
            _planFor = (source, target);
            _result = null;
        }

        var plan = _plan;
        ImGui.Separator();
        DrawPlan(plan);
        ImGui.Separator();
        DrawRun(plan);
    }

    private void DrawPicker(string label, ref CharacterKey? choice, string id, string tip)
    {
        ImGui.SetNextItemWidth(280f * ImGuiHelpers.GlobalScale);
        var open = ImGui.BeginCombo(label + "##" + id, choice?.ToDisplayString() ?? "(choose)");
        Tip.Last(tip);
        if (!open)
        {
            return;
        }

        try
        {
            foreach (var c in _characters)
            {
                if (ImGui.Selectable(c.ToDisplayString() + "##" + id + "pick"))
                {
                    choice = c;
                }
            }
        }
        finally
        {
            ImGui.EndCombo();
        }
    }

    private static void DrawPlan(MergePlan plan)
    {
        if (plan.Refusal is not null)
        {
            ImGui.TextColored(WarnColor, plan.Refusal);
            return;
        }

        ImGui.TextUnformatted("Entries to copy: " + plan.EntriesToCopy.ToString(CultureInfo.InvariantCulture));
        Tip.Last(DialogTips.MergeEntriesToCopy);
        ImGui.TextUnformatted("Duplicates skipped (already in the target): " + plan.Duplicates.ToString(CultureInfo.InvariantCulture));
        Tip.Last(DialogTips.MergeDuplicates);
        ImGui.TextUnformatted("Conflicts skipped (the target holds a different version): " + plan.ConflictIds.Count.ToString(CultureInfo.InvariantCulture));
        Tip.Last(DialogTips.MergeConflicts);
        foreach (var id in plan.ConflictIds.Take(10))
        {
            ImGui.TextDisabled("    " + id.ToString());
        }

        if (plan.ConflictIds.Count > 10)
        {
            ImGui.TextDisabled("    and " + (plan.ConflictIds.Count - 10).ToString(CultureInfo.InvariantCulture) + " more");
        }

        ImGui.TextUnformatted("Months that gain entries: " + (plan.Months.Count == 0 ? "none" : string.Join(", ", plan.Months)));
        Tip.Last(DialogTips.MergeMonths);
        ImGui.TextUnformatted("Gil made by the entries to copy: " + UiText.GilText(plan.GilMade));
        Tip.Last(DialogTips.MergeGilMade);
        ImGui.TextUnformatted("Gil spent by the entries to copy: " + UiText.GilText(-plan.GilSpent));
        Tip.Last(DialogTips.MergeGilSpent);
        if (plan.WithoutGil > 0)
        {
            ImGui.TextUnformatted("Entries to copy with no gil value: " + plan.WithoutGil.ToString(CultureInfo.InvariantCulture));
            Tip.Last(DialogTips.MergeWithoutGil);
        }
    }

    private void DrawRun(MergePlan plan)
    {
        ImGui.TextWrapped(SafetyCopyLine);
        ImGui.SetNextItemWidth(380f * ImGuiHelpers.GlobalScale);
        var blank = string.IsNullOrWhiteSpace(_reason);
        var theme = LedgerThemes.Resolve(_getTheme?.Invoke());
        Widgets.ReasonBox("##mergeReason", ReasonText.Required, ref _reason, blank, theme.Accent);
        Tip.Last(DialogTips.MergeReason);
        if (blank)
        {
            Widgets.ReasonPrompt(ReasonText.Prompt, theme.Accent);
        }

        var allowed = plan.CanMerge && !blank && plan.EntriesToCopy > 0 && _result is not { Succeeded: true };
        if (!allowed)
        {
            ImGui.BeginDisabled();
        }

        try
        {
            if (ImGui.Button("Merge"))
            {
                RunMerge(plan);
            }

            Tip.Last(DialogTips.MergeButton);
        }
        finally
        {
            if (!allowed)
            {
                ImGui.EndDisabled();
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Close"))
        {
            IsOpen = false;
        }

        Tip.Last(DialogTips.MergeClose);

        if (plan.CanMerge && plan.EntriesToCopy == 0)
        {
            ImGui.TextDisabled("Nothing to copy.");
        }

        if (_result is { } result)
        {
            DrawResult(result);
        }
    }

    private void RunMerge(MergePlan plan)
    {
        try
        {
            _result = _merge.Merge(plan, _reason);
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            _result = new MergeResult(false, "The merge failed: " + ex.Message, 0, 0, 0, Array.Empty<string>());
            _log.Error("[LGT] Ledger merge failed: {Error}", LogScrub.Error(ex));
        }
    }

    private static void DrawResult(MergeResult result)
    {
        if (!result.Succeeded)
        {
            ImGui.TextColored(WarnColor, result.Message ?? "The merge did not run.");
            return;
        }

        ImGui.TextWrapped("Merged. Copied " + result.Copied.ToString(CultureInfo.InvariantCulture)
            + " entries, skipped " + result.Duplicates.ToString(CultureInfo.InvariantCulture) + " duplicates and "
            + result.Conflicts.ToString(CultureInfo.InvariantCulture) + " conflicts. " + LedgerWindowText.MonthsWritten
            + (result.Months.Count == 0 ? "none" : string.Join(", ", result.Months)) + ".");
    }
}
