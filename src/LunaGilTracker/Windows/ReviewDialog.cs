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
using LunaGilTracker.Core.Ledger.Review;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui.Tips;
using LunaGilTracker.Windows.Theme;

namespace LunaGilTracker.Windows;

/// <summary>
/// The short "needs a look" list the front page's notice opens. It shows each entry that was flagged for review (date,
/// amount, a plain description) and lets the player tag it: acknowledge it, label it as a gil change, or mark it manual.
/// Each tag needs a short reason, prefilled with a default. It opens only when the player asks for it, never by itself,
/// and writes through <see cref="ManualEditService.ResolveAdjustment"/> only. Compile-checked only: how it looks and
/// behaves in game is unverified.
/// </summary>
public sealed class ReviewDialog : Window
{
    /// <summary>The reason each row starts with, so a tag needs no typing.</summary>
    public const string DefaultReason = "Reviewed by me";

    private readonly ManualEditService _edit;
    private readonly ILedgerStore _store;
    private readonly Func<CharacterKey?> _currentCharacter;
    private readonly TimeZoneInfo _zone;
    private readonly IPluginLog _log;
    private readonly Func<ThemeSettings>? _getTheme;
    private readonly Dictionary<Guid, string> _reasons = new();
    private readonly Dictionary<Guid, int> _labelChoice = new();

    private IDisposable? _style;
    private LedgerTheme _theme = ThemeResolver.Resolve(null);
    private ReviewQueueResult? _queue;
    private CharacterKey? _queueFor;
    private bool _dirty = true;
    private string _message = string.Empty;
    private bool _messageIsError;
    private bool _drawFailureLogged;

    /// <summary>Creates the dialog, closed.</summary>
    /// <param name="edit">Writes the tagged revision.</param>
    /// <param name="store">The ledger store, read to build the list.</param>
    /// <param name="currentCharacter">The logged-in character's key, or null when none is known.</param>
    /// <param name="zone">The time zone the dates are shown in.</param>
    /// <param name="log">The plugin log.</param>
    /// <param name="getTheme">Reads the colour theme settings, or null for the default theme.</param>
    public ReviewDialog(
        ManualEditService edit,
        ILedgerStore store,
        Func<CharacterKey?> currentCharacter,
        TimeZoneInfo zone,
        IPluginLog log,
        Func<ThemeSettings>? getTheme = null)
        : base("Luna Gil Tracker: needs a look###LGTReview")
    {
        _edit = edit;
        _store = store;
        _currentCharacter = currentCharacter;
        _zone = zone;
        _log = log;
        _getTheme = getTheme;
        Size = new Vector2(720, 340);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(520, 220), MaximumSize = new Vector2(4000, 4000) };
    }

    /// <summary>Raised after an entry was tagged, so the window showing the balance and the notice can reload.</summary>
    public event Action? Changed;

    /// <summary>Opens the list with a fresh read of the ledger.</summary>
    public void Open()
    {
        _dirty = true;
        _message = string.Empty;
        IsOpen = true;
    }

    /// <inheritdoc />
    public override void PreDraw()
    {
        _style?.Dispose();
        _theme = ThemeResolver.Resolve(_getTheme?.Invoke());
        _style = LedgerStyle.Push(_theme);
    }

    /// <inheritdoc />
    public override void PostDraw()
    {
        _style?.Dispose();
        _style = null;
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
                _log.Error("[LGT] Review dialog draw failed: {Error}", LogScrub.Error(ex));
            }
        }
    }

    private void DrawInner()
    {
        if (_currentCharacter() is not { } character)
        {
            ImGui.TextDisabled("Log in to a character to see what needs a look.");
            return;
        }

        if (_dirty || _queue is null || _queueFor is null || !_queueFor.Value.Equals(character))
        {
            _dirty = false;
            _queueFor = character;
            _queue = ReviewQueue.Build(_store.Load(character).Revisions, character, _zone);
        }

        var queue = _queue;
        if (queue.Count == 0)
        {
            ImGui.TextDisabled("Nothing needs a look.");
            DrawMessage();
            DrawClose();
            return;
        }

        ImGui.TextUnformatted(queue.Summary);
        DrawTable(character, queue);
        DrawMessage();
        DrawClose();
    }

    private void DrawTable(CharacterKey character, ReviewQueueResult queue)
    {
        var s = ImGuiHelpers.GlobalScale;
        var footer = ImGui.GetFrameHeightWithSpacing() * 2f;
        var height = Math.Max(ImGui.GetContentRegionAvail().Y - footer, 80f * s);
        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.Resizable
            | ImGuiTableFlags.ScrollY | ImGuiTableFlags.ScrollX | ImGuiTableFlags.SizingFixedFit;
        if (!ImGui.BeginTable("##reviewList", 4, flags, new Vector2(0f, height)))
        {
            return;
        }

        try
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Date", ImGuiTableColumnFlags.WidthFixed, 120f * s);
            ImGui.TableSetupColumn("Amount", ImGuiTableColumnFlags.WidthFixed, 100f * s);
            ImGui.TableSetupColumn("What", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Tag it", ImGuiTableColumnFlags.WidthFixed, 440f * s);
            ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
            string[] heads = { "Date", "Amount", "What", "Tag it" };
            string[] tips = { RetainerTips.ReviewColDate, RetainerTips.ReviewColAmount, RetainerTips.ReviewColWhat, RetainerTips.ReviewColTag };
            for (var c = 0; c < heads.Length; c++)
            {
                ImGui.TableSetColumnIndex(c);
                ImGui.TableHeader(heads[c]);
                Tip.Last(tips[c]);
            }

            foreach (var item in queue.Items)
            {
                ImGui.PushID(item.Id.ToString());
                try
                {
                    DrawRow(character, item);
                }
                finally
                {
                    ImGui.PopID();
                }
            }
        }
        finally
        {
            ImGui.EndTable();
        }
    }

    private void DrawRow(CharacterKey character, ReviewItem item)
    {
        var s = ImGuiHelpers.GlobalScale;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(TimeZoneInfo.ConvertTime(item.At, _zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        ImGui.TableNextColumn();
        if (item.GilDelta is { } gil)
        {
            LedgerDraw.MoneyRight(gil, _theme);
        }
        else
        {
            ImGui.TextDisabled("-");
        }

        ImGui.TableNextColumn();
        ImGui.TextUnformatted(ReviewText.What(item.Kind, item.Detail));
        ImGui.TableNextColumn();

        if (!_reasons.TryGetValue(item.Id, out var reason))
        {
            reason = DefaultReason;
        }

        if (!_labelChoice.TryGetValue(item.Id, out var labelIndex))
        {
            labelIndex = 0;
        }

        var taggable = item.Kind == LedgerKind.Adjustment;
        var blank = string.IsNullOrWhiteSpace(reason);
        var picks = GilLabels.ManualPickList;

        ImGui.SetNextItemWidth(130f * s);
        if (ImGui.InputTextWithHint("##reason", "reason (required)", ref reason, 200))
        {
            _reasons[item.Id] = reason;
        }

        Tip.Last(RetainerTips.ReviewReason);

        ImGui.SameLine();
        ImGui.SetNextItemWidth(80f * s);
        var comboOpen = ImGui.BeginCombo("##label", LedgerWindowText.Label(picks[Math.Clamp(labelIndex, 0, picks.Count - 1)]));
        Tip.Last(RetainerTips.ReviewLabelPicker);
        if (comboOpen)
        {
            try
            {
                for (var i = 0; i < picks.Count; i++)
                {
                    if (ImGui.Selectable(LedgerWindowText.Label(picks[i]) + "##pick" + i.ToString(CultureInfo.InvariantCulture), i == labelIndex))
                    {
                        _labelChoice[item.Id] = i;
                        labelIndex = i;
                    }
                }
            }
            finally
            {
                ImGui.EndCombo();
            }
        }

        var disabledTip = !taggable ? RetainerTips.ReviewNotTaggable : blank ? RetainerTips.ReviewNeedsReason : null;
        var off = disabledTip is not null;
        if (off)
        {
            ImGui.BeginDisabled();
        }

        try
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Acknowledge"))
            {
                Resolve(character, item, AdjustmentResolution.Acknowledge, null, reason);
            }

            Tip.Last(disabledTip ?? RetainerTips.ReviewAcknowledge);

            // A retainer's untracked change is gil in the retainer, never yours: only Acknowledge is allowed (the service refuses the rest).
            var retainerOnly = item.Venue == LedgerVenue.Retainer;
            var tagTip = disabledTip ?? (retainerOnly ? RetainerTips.ReviewRetainerOnlyAcknowledge : null);
            var innerOff = retainerOnly && !off;
            if (innerOff)
            {
                ImGui.BeginDisabled();
            }

            try
            {
                ImGui.SameLine();
                if (ImGui.SmallButton("Label"))
                {
                    Resolve(character, item, AdjustmentResolution.AsGilChange, picks[Math.Clamp(labelIndex, 0, picks.Count - 1)], reason);
                }

                Tip.Last(tagTip ?? RetainerTips.ReviewLabel);

                ImGui.SameLine();
                if (ImGui.SmallButton("Manual"))
                {
                    Resolve(character, item, AdjustmentResolution.AsManual, null, reason);
                }

                Tip.Last(tagTip ?? RetainerTips.ReviewManual);
            }
            finally
            {
                if (innerOff)
                {
                    ImGui.EndDisabled();
                }
            }
        }
        finally
        {
            if (off)
            {
                ImGui.EndDisabled();
            }
        }
    }

    private void Resolve(CharacterKey character, ReviewItem item, AdjustmentResolution how, GilLabel? label, string reason)
    {
        try
        {
            var result = _edit.ResolveAdjustment(character, item.Id, how, label, reason);
            _messageIsError = !result.Succeeded;
            _message = result.Succeeded ? "Saved." : result.Message ?? "That could not be saved.";
            if (result.Succeeded)
            {
                _reasons.Remove(item.Id);
                _labelChoice.Remove(item.Id);
                _dirty = true;
                Changed?.Invoke();
            }
        }
        catch (Exception ex)
        {
            _messageIsError = true;
            _message = "That could not be saved. See the log.";
            _log.Error("[LGT] Tagging an entry failed: {Error}", LogScrub.Error(ex));
        }
    }

    private void DrawMessage()
    {
        if (_message.Length == 0)
        {
            return;
        }

        if (_messageIsError)
        {
            ImGui.TextWrapped(_message);
        }
        else
        {
            ImGui.TextDisabled(_message);
        }
    }

    private void DrawClose()
    {
        if (ImGui.Button("Close##reviewClose"))
        {
            IsOpen = false;
        }

        Tip.Last(RetainerTips.ReviewClose);
    }
}
