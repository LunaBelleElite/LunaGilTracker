using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Editing;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Views;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui;
using LunaGilTracker.Core.Ui.Tips;
using LunaGilTracker.Windows.Theme;
using LunaPluginsLibrary.Tables;
using LunaPluginsLibrary.Ui;

namespace LunaGilTracker.Windows;

/// <summary>
/// The form for adding, editing, deleting and restoring one ledger entry, and for reading its revision history.
/// It calls <see cref="ManualEditService"/> only, which depends on nothing that infers or can be switched off, so
/// the state of automatic capture can never stop a manual entry. Edit, delete and restore need a typed reason: the
/// confirm button stays disabled until there is one. Compile-checked only: how it looks and behaves in game is
/// unverified.
/// </summary>
public sealed class LedgerEntryEditor : Window
{
    private const int SearchMax = 8;
    private static readonly Vector4 WarnColor = new(1f, 0.75f, 0.3f, 1f);
    private static readonly string[] TimeFormats = { "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm" };
    private static readonly LedgerKind[] AddKinds = { LedgerKind.Purchase, LedgerKind.Sale, LedgerKind.GilChange, LedgerKind.Manual };
    private static readonly LedgerVenue[] VenueChoices =
    {
        LedgerVenue.MarketBoard, LedgerVenue.Retainer, LedgerVenue.Mannequin, LedgerVenue.Vendor,
    };

    private readonly ManualEditService _edit;
    private readonly ILedgerStore _store;
    private readonly IItemNames _names;
    private readonly IClock _clock;
    private readonly IPluginLog _log;

    private Mode _mode;
    private CharacterKey _character;
    private LedgerEntry? _entry;
    private int? _formRevision;
    private IReadOnlyList<LedgerEntry> _history = Array.Empty<LedgerEntry>();
    private SortableTable<LedgerEntry>? _historyTable;
    private bool _readOnly;
    private string _idLine = string.Empty;
    private LedgerKind _kind;
    private int _kindIndex;
    private string _when = string.Empty;
    private string _itemSearch = string.Empty;
    private string _lastSearch = string.Empty;
    private IReadOnlyList<(uint Id, string Name)> _matches = Array.Empty<(uint Id, string Name)>();
    private uint? _itemId;
    private int _quality;
    private int _quantity;
    private string _unitPrice = string.Empty;
    private string _tax = string.Empty;
    private string _gil = string.Empty;
    private int _venueIndex;
    private List<(GilLabel? Label, string Text)> _labelOptions = new();
    private int _labelIndex;
    private string _reason = string.Empty;
    private string _message = string.Empty;
    private bool _drawFailureLogged;
    private readonly Func<ThemeSettings>? _getTheme;
    private IDisposable? _style;

    private enum Mode
    {
        Add,
        Edit,
        Delete,
        Restore,
        History,
    }

    /// <summary>Creates the editor, closed.</summary>
    /// <param name="edit">Writes the revisions.</param>
    /// <param name="store">Read for the read-only state of a ledger.</param>
    /// <param name="names">Item id to name and name search.</param>
    /// <param name="clock">The clock; the default time of a new entry.</param>
    /// <param name="log">The plugin log.</param>
    public LedgerEntryEditor(ManualEditService edit, ILedgerStore store, IItemNames names, IClock clock, IPluginLog log, Func<ThemeSettings>? getTheme = null)
        : base("Luna Gil Tracker: Ledger Entry###LGTLedgerEntry")
    {
        _edit = edit;
        _store = store;
        _names = names;
        _clock = clock;
        _log = log;
        _getTheme = getTheme;
        Size = new Vector2(560, 560);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(360, 300), MaximumSize = new Vector2(4000, 4000) };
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

    /// <summary>Raised after a revision was written, so the window showing the ledger can reload.</summary>
    public event Action? Changed;

    /// <summary>Opens the form for a new entry.</summary>
    /// <param name="character">The ledger to add to.</param>
    public void ShowAdd(CharacterKey character)
    {
        Begin(Mode.Add, character, null);
        _kindIndex = 0;
        _kind = AddKinds[0];
        _when = LocalText(_clock.UtcNow);
        _quantity = 1;
        BuildLabelOptions(null);
    }

    /// <summary>Opens the form to edit an entry.</summary>
    /// <param name="character">The ledger the entry is in.</param>
    /// <param name="entry">The entry's current state.</param>
    public void ShowEdit(CharacterKey character, LedgerEntry entry)
    {
        Begin(Mode.Edit, character, entry);
        _formRevision = entry.Revision;
        _kind = entry.Kind;
        _itemId = entry.ItemId;
        _quality = entry.Quality == Quality.Hq ? 1 : 0;
        _quantity = entry.Quantity;
        _unitPrice = NumberText(entry.UnitPrice);
        _tax = NumberText(entry.Tax);
        _gil = NumberText(entry.Kind is LedgerKind.Purchase or LedgerKind.Sale ? Abs(entry.GilDelta) : entry.GilDelta);
        _venueIndex = entry.Venue is { } v ? Array.IndexOf(VenueChoices, v) + 1 : 0;
        BuildLabelOptions(entry);
    }

    /// <summary>Opens the form to delete an entry; a reason is required.</summary>
    /// <param name="character">The ledger the entry is in.</param>
    /// <param name="entry">The entry's current state.</param>
    public void ShowDelete(CharacterKey character, LedgerEntry entry) => Begin(Mode.Delete, character, entry);

    /// <summary>Opens the form to restore a deleted entry; a reason is required.</summary>
    /// <param name="character">The ledger the entry is in.</param>
    /// <param name="entry">The entry's current (deleted) state.</param>
    public void ShowRestore(CharacterKey character, LedgerEntry entry) => Begin(Mode.Restore, character, entry);

    /// <summary>Opens the revision history of an entry, read only.</summary>
    /// <param name="character">The ledger the entry is in.</param>
    /// <param name="entry">The entry.</param>
    public void ShowHistory(CharacterKey character, LedgerEntry entry) => Begin(Mode.History, character, entry);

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
                _log.Error("[LGT] Ledger entry editor draw failed: {Error}", LogScrub.Error(ex));
            }
        }
    }

    private static long? Abs(long? value) => value is null ? null : Math.Abs(value.Value);

    private static string NumberText(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static string LocalText(DateTimeOffset at) =>
        TimeZoneInfo.ConvertTime(at, TimeZoneInfo.Local).ToString(TimeFormats[0], CultureInfo.InvariantCulture);

    private void Begin(Mode mode, CharacterKey character, LedgerEntry? entry)
    {
        _mode = mode;
        _character = character;
        _entry = entry;
        _history = entry is null ? Array.Empty<LedgerEntry>() : _edit.History(character, entry.Id);
        var load = _store.Load(character);
        _readOnly = load.State != LedgerLoadState.Ok;
        _idLine = entry is null ? string.Empty : IdLineOf(load.Revisions, character, entry.Id);
        _itemId = null;
        _itemSearch = string.Empty;
        _lastSearch = string.Empty;
        _matches = Array.Empty<(uint Id, string Name)>();
        _quality = 0;
        _quantity = 0;
        _unitPrice = string.Empty;
        _tax = string.Empty;
        _gil = string.Empty;
        _venueIndex = 0;
        _reason = string.Empty;
        _message = string.Empty;
        _labelOptions = new List<(GilLabel? Label, string Text)>();
        _labelIndex = 0;
        IsOpen = true;
    }

    // The pick-list is the fixed manual list; a label the game or a context flag set is offered first, as "keep".
    private void BuildLabelOptions(LedgerEntry? entry)
    {
        _labelOptions = new List<(GilLabel? Label, string Text)>();
        if (entry?.Label is { } current && !GilLabels.IsManual(current))
        {
            _labelOptions.Add((current, "Keep: " + LedgerWindowText.Label(current)));
        }

        foreach (var label in GilLabels.ManualPickList)
        {
            _labelOptions.Add((label, LedgerWindowText.Label(label)));
        }

        var start = entry?.Label is { } l ? _labelOptions.FindIndex(o => o.Label == l) : _labelOptions.FindIndex(o => o.Label == GilLabel.Other);
        _labelIndex = Math.Max(start, 0);
    }

    private void DrawInner()
    {
        ImGui.TextUnformatted(Heading());
        if (_mode == Mode.History && _idLine.Length > 0)
        {
            Tip.Last(DialogTips.EditorHistoryEntryId);
        }

        if (_readOnly)
        {
            ImGui.TextColored(WarnColor, LedgerWindowText.ReadOnlyBanner);
        }

        if (_mode is Mode.Add or Mode.Edit)
        {
            DrawFields();
        }
        else if (_entry is not null)
        {
            ImGui.TextUnformatted(Summary(_entry));
        }

        if (_mode != Mode.History)
        {
            DrawReasonAndConfirm();
        }

        if (_message.Length > 0)
        {
            ImGui.TextColored(WarnColor, _message);
        }

        if (_mode != Mode.Add)
        {
            ImGui.Separator();
            DrawHistory();
        }
    }

    // The entry's number and short id, or just its short id when the ledger has no number for it.
    private static string IdLineOf(IReadOnlyList<LedgerEntry> revisions, CharacterKey character, Guid id) =>
        EntryNumbers.Of(revisions, character).TryGetValue(id, out var number)
            ? EntryNumbers.IdLine(number, id)
            : "Entry id " + EntryNumbers.ShortId(id);

    private string Heading() => _mode switch
    {
        Mode.Add => "Add an entry to " + _character.ToDisplayString(),
        Mode.Edit => "Edit an entry",
        Mode.Delete => "Delete an entry (it stays in the history and can be restored)",
        Mode.Restore => "Restore a deleted entry",
        _ => _idLine.Length > 0 ? "History: " + _idLine : "Entry history",
    };

    private string Summary(LedgerEntry e) =>
        LedgerWindowText.LocalTime(e.At) + "  " + LedgerWindowText.Kind(e.Kind) + "  " + LedgerWindowText.ItemText(_names, e)
        + "  " + LedgerWindowText.SignedGil(e.GilDelta) + " gil";

    private void DrawFields()
    {
        if (_mode == Mode.Add)
        {
            var labels = AddKinds.Select(k => LedgerWindowText.Kind(k)).ToArray();
            ImGui.SetNextItemWidth(200f * ImGuiHelpers.GlobalScale);
            var kindOpen = ImGui.BeginCombo("Type", labels[_kindIndex]);
            Tip.Last(DialogTips.EditorKind);
            if (kindOpen)
            {
                try
                {
                    for (var i = 0; i < labels.Length; i++)
                    {
                        if (ImGui.Selectable(labels[i] + "##kind" + i.ToString(CultureInfo.InvariantCulture)))
                        {
                            _kindIndex = i;
                            _kind = AddKinds[i];
                        }

                        Tip.Last(OptionTips.Kind(AddKinds[i]));
                    }
                }
                finally
                {
                    ImGui.EndCombo();
                }
            }
        }
        else
        {
            ImGui.TextUnformatted("Type: " + LedgerWindowText.Kind(_kind));
            Tip.Last(DialogTips.EditorKindFixed);
        }

        // Only a new entry has a time to choose; an existing entry's time is shown and kept as stored.
        if (_mode == Mode.Edit && _entry is not null)
        {
            ImGui.TextUnformatted("Local Time: " + LocalText(_entry.At));
            Tip.Last(DialogTips.EditorTimeFixed);
        }
        else
        {
            ImGui.SetNextItemWidth(200f * ImGuiHelpers.GlobalScale);
            ImGui.InputText("Local Time", ref _when, 32);
            Tip.Last(DialogTips.EditorTime);
            if (!TryParseWhen(out _))
            {
                ImGui.TextColored(WarnColor, "Time must look like 2026-12-11 18:30 or 2026-12-11 18:30:15.");
            }
        }

        // v0.5.1 (OI-92): a Transfer only moves gil, so it offers no item, price or tax box and its venue is not drawn.
        var itemFields = _kind != LedgerKind.Transfer;
        if (_kind is not LedgerKind.GilChange and not LedgerKind.Transfer)
        {
            DrawItemPicker();
        }

        if (_kind is LedgerKind.Purchase or LedgerKind.Sale)
        {
            DrawVenue();
        }

        ImGui.TextDisabled("Leave a gil box empty when the amount is not known.");
        if (itemFields)
        {
            ImGui.SetNextItemWidth(160f * ImGuiHelpers.GlobalScale);
            ImGui.InputText(_kind is LedgerKind.Purchase or LedgerKind.Sale ? "Price per unit" : "Price per unit (optional)", ref _unitPrice, 20);
            Tip.Last(DialogTips.EditorUnitPrice);
            ImGui.SetNextItemWidth(160f * ImGuiHelpers.GlobalScale);
            ImGui.InputText("Tax", ref _tax, 20);
            Tip.Last(DialogTips.EditorTax);
        }

        ImGui.SetNextItemWidth(160f * ImGuiHelpers.GlobalScale);
        ImGui.InputText(GilBoxLabel(), ref _gil, 20);
        Tip.Last(GilBoxTip());
        ShowParseWarnings();

        if (_kind == LedgerKind.GilChange)
        {
            DrawLabel();
        }
    }

    private string GilBoxLabel() => _kind switch
    {
        LedgerKind.Purchase => "Total gil spent (a positive number)",
        LedgerKind.Sale => "Total gil made (a positive number)",
        _ => "Gil change (negative = spent)",
    };

    private string GilBoxTip() => _kind switch
    {
        LedgerKind.Purchase => DialogTips.EditorGilPurchase,
        LedgerKind.Sale => DialogTips.EditorGilSale,
        _ => DialogTips.EditorGilChange,
    };

    private void DrawItemPicker()
    {
        ImGui.SetNextItemWidth(220f * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##itemSearch", "item name or id", ref _itemSearch, 64);
        Tip.Last(DialogTips.EditorItemSearch);
        ImGui.SameLine();
        ImGui.TextUnformatted("Item");
        if (_itemSearch != _lastSearch)
        {
            _lastSearch = _itemSearch;
            _matches = _itemSearch.Trim().Length >= 2 ? _names.Find(_itemSearch.Trim(), SearchMax) : Array.Empty<(uint Id, string Name)>();
            if (uint.TryParse(_itemSearch.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var typed))
            {
                _itemId = typed;
            }
        }

        foreach (var (id, name) in _matches)
        {
            var picked = ImGui.Selectable(name + "##m" + id.ToString(CultureInfo.InvariantCulture));
            Tip.Last(PriceTips.Match);
            if (picked)
            {
                _itemId = id;
                _matches = Array.Empty<(uint Id, string Name)>();
                _itemSearch = string.Empty;
                _lastSearch = string.Empty;
            }
        }

        ImGui.TextUnformatted(_itemId is { } chosen ? "Chosen: " + _names.NameOf(chosen) : "No item chosen.");
        if (_itemId is not null)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Clear item"))
            {
                _itemId = null;
            }

            Tip.Last(DialogTips.EditorClearItem);

            var hq = _quality == 1;
            if (ImGui.Checkbox("HQ", ref hq))
            {
                _quality = hq ? 1 : 0;
            }

            Tip.Last(DialogTips.EditorHq);

            ImGui.SetNextItemWidth(120f * ImGuiHelpers.GlobalScale);
            ImGui.InputInt("Quantity", ref _quantity, 1, 10, flags: ImGuiInputTextFlags.None);
            Tip.Last(DialogTips.EditorQuantity);
        }
    }

    private void DrawVenue()
    {
        var names = new[] { "(not set)" }.Concat(VenueChoices.Select(v => LedgerWindowText.Venue(v))).ToArray();
        ImGui.SetNextItemWidth(200f * ImGuiHelpers.GlobalScale);
        var venueOpen = ImGui.BeginCombo("Where", names[Math.Clamp(_venueIndex, 0, names.Length - 1)]);
        Tip.Last(DialogTips.EditorVenue);
        if (!venueOpen)
        {
            return;
        }

        try
        {
            for (var i = 0; i < names.Length; i++)
            {
                if (ImGui.Selectable(names[i] + "##venue" + i.ToString(CultureInfo.InvariantCulture)))
                {
                    _venueIndex = i;
                }

                Tip.Last(i == 0 ? DialogTips.EditorVenueNotSet : OptionTips.Venue(VenueChoices[i - 1]));
            }
        }
        finally
        {
            ImGui.EndCombo();
        }
    }

    private void DrawLabel()
    {
        if (_entry is { Label: { } current })
        {
            var basis = LedgerWindowText.Basis(_entry.LabelBasis);
            ImGui.TextUnformatted("Current label: " + LedgerWindowText.Label(current) + (basis.Length > 0 ? " (" + basis + ")" : string.Empty));
        }

        ImGui.SetNextItemWidth(200f * ImGuiHelpers.GlobalScale);
        var labelOpen = ImGui.BeginCombo("Label", _labelOptions[_labelIndex].Text);
        Tip.Last(DialogTips.EditorLabel);
        if (!labelOpen)
        {
            return;
        }

        try
        {
            for (var i = 0; i < _labelOptions.Count; i++)
            {
                if (ImGui.Selectable(_labelOptions[i].Text + "##label" + i.ToString(CultureInfo.InvariantCulture)))
                {
                    _labelIndex = i;
                }

                // A label off the manual pick-list is only ever offered as the "Keep: ..." first row.
                Tip.Last(_labelOptions[i].Label is { } optionLabel ? OptionTips.Label(optionLabel) : DialogTips.EditorLabelKeep);
            }
        }
        finally
        {
            ImGui.EndCombo();
        }
    }

    private void ShowParseWarnings()
    {
        if (!TryParseMoney(_unitPrice, out _) || !TryParseMoney(_tax, out _) || !TryParseMoney(_gil, out _))
        {
            ImGui.TextColored(WarnColor, "Gil boxes take whole numbers only.");
        }
    }

    private void DrawReasonAndConfirm()
    {
        var explains = ExplainsUnexplained();
        var required = _mode != Mode.Add && !explains;
        var wanted = required && string.IsNullOrWhiteSpace(_reason);
        var theme = LedgerThemes.Resolve(_getTheme?.Invoke());
        ImGui.SetNextItemWidth(380f * ImGuiHelpers.GlobalScale);
        Widgets.ReasonBox("##reason", required ? ReasonText.Required : ReasonText.Optional, ref _reason, wanted, theme.Accent);
        Tip.Last(required ? DialogTips.EditorReasonRequired : explains ? DialogTips.EditorReasonExplaining : DialogTips.EditorReasonOptional);
        if (wanted)
        {
            Widgets.ReasonPrompt(ReasonText.Prompt, theme.Accent);
        }

        var allowed = !_readOnly && (!required || !string.IsNullOrWhiteSpace(_reason)) && FieldsValid();
        if (!allowed)
        {
            ImGui.BeginDisabled();
        }

        try
        {
            if (ImGui.Button(ConfirmText()))
            {
                Confirm();
            }

            Tip.Last(ConfirmTip());
        }
        finally
        {
            if (!allowed)
            {
                ImGui.EndDisabled();
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
        {
            IsOpen = false;
        }

        Tip.Last(DialogTips.EditorCancel);
    }

    private bool ExplainsUnexplained() =>
        _mode == Mode.Edit && _kind == LedgerKind.GilChange && _labelOptions.Count > 0
        && ReasonText.ExplainsUnexplained(_entry?.Label, _labelOptions[_labelIndex].Label, AmountsChanged());

    // The boxes a gil change offers, against what the form was filled with.
    private bool AmountsChanged() =>
        _unitPrice != NumberText(_entry?.UnitPrice) || _tax != NumberText(_entry?.Tax) || _gil != NumberText(_entry?.GilDelta);

    // An edit that only names an unexplained change may leave the box empty; the history still says what was done.
    private string EditReason() =>
        string.IsNullOrWhiteSpace(_reason) && ExplainsUnexplained() && _labelOptions[_labelIndex].Label is { } picked
            ? ReasonText.ForExplained(LedgerWindowText.Label(picked))
            : _reason;

    private string ConfirmTip() => _mode switch

    {
        Mode.Add => DialogTips.EditorConfirmAdd,
        Mode.Edit => DialogTips.EditorConfirmEdit,
        Mode.Delete => DialogTips.EditorConfirmDelete,
        _ => DialogTips.EditorConfirmRestore,
    };

    private string ConfirmText() => _mode switch
    {
        Mode.Add => "Add entry",
        Mode.Edit => "Save change",
        Mode.Delete => "Delete entry",
        _ => "Restore entry",
    };

    private bool FieldsValid()
    {
        if (_mode is not (Mode.Add or Mode.Edit))
        {
            return true;
        }

        return TryParseWhen(out _)
            && TryParseMoney(_unitPrice, out _)
            && TryParseMoney(_tax, out _)
            && TryParseMoney(_gil, out _);
    }

    private bool TryParseWhen(out DateTimeOffset utc)
    {
        utc = default;
        if (_mode == Mode.Edit && _entry is not null)
        {
            utc = _entry.At;
            return true;
        }

        if (!DateTime.TryParseExact(_when.Trim(), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            || TimeZoneInfo.Local.IsInvalidTime(local))
        {
            return false;
        }

        utc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, TimeZoneInfo.Local), TimeSpan.Zero);
        return true;
    }

    private static bool TryParseMoney(string text, out long? value)
    {
        value = null;
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return true;
        }

        if (!long.TryParse(trimmed, NumberStyles.AllowLeadingSign | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private long? GilValue()
    {
        TryParseMoney(_gil, out var value);
        return _kind switch
        {
            LedgerKind.Purchase => value is null ? null : -Math.Abs(value.Value),
            LedgerKind.Sale => Abs(value),
            _ => value,
        };
    }

    private void Confirm()
    {
        try
        {
            var result = _mode switch
            {
                Mode.Add => _edit.Add(BuildDraft()),
                Mode.Edit => _edit.Edit(_character, _entry!.Id, BuildEdit(), EditReason(), _formRevision),
                Mode.Delete => _edit.Delete(_character, _entry!.Id, _reason),
                _ => _edit.Restore(_character, _entry!.Id, _reason),
            };
            if (result.Succeeded)
            {
                _message = string.Empty;
                IsOpen = false;
                Changed?.Invoke();
            }
            else
            {
                _message = result.Message ?? "The change was refused.";
            }
        }
        catch (Exception ex)
        {
            _message = "The change failed: " + ex.Message;
            _log.Error("[LGT] Ledger entry change failed: {Error}", LogScrub.Error(ex));
        }
    }

    private LedgerDraft BuildDraft()
    {
        TryParseWhen(out var at);
        TryParseMoney(_unitPrice, out var unit);
        TryParseMoney(_tax, out var tax);
        var hasItem = _kind != LedgerKind.GilChange && _itemId is not null;
        return new LedgerDraft(
            _character,
            at,
            _kind,
            hasItem ? _itemId : null,
            hasItem ? (_quality == 1 ? Quality.Hq : Quality.Nq) : null,
            hasItem ? _quantity : 0,
            unit,
            tax,
            GilValue(),
            _kind is LedgerKind.Purchase or LedgerKind.Sale ? VenueOrNull() : null,
            _kind == LedgerKind.GilChange ? _labelOptions[_labelIndex].Label : null,
            string.IsNullOrWhiteSpace(_reason) ? null : _reason.Trim());
    }

    private LedgerEdit BuildEdit()
    {
        TryParseWhen(out var at);
        TryParseMoney(_unitPrice, out var unit);
        TryParseMoney(_tax, out var tax);
        if (_kind == LedgerKind.Transfer && _entry is { } transfer)
        {
            // OI-92: a Transfer's item, price, tax and venue are not editable; send them back as they are stored.
            return new LedgerEdit(at, transfer.ItemId, transfer.Quality, transfer.Quantity, transfer.UnitPrice, transfer.Tax, GilValue(), transfer.Venue, transfer.Label);
        }

        var hasItem = _kind != LedgerKind.GilChange && _itemId is not null;
        return new LedgerEdit(
            at,
            hasItem ? _itemId : null,
            hasItem ? (_quality == 1 ? Quality.Hq : Quality.Nq) : null,
            hasItem ? _quantity : 0,
            unit,
            tax,
            GilValue(),
            _kind is LedgerKind.Purchase or LedgerKind.Sale ? VenueOrNull() : _entry?.Venue,
            _kind == LedgerKind.GilChange ? _labelOptions[_labelIndex].Label : _entry?.Label);
    }

    private LedgerVenue? VenueOrNull() => _venueIndex <= 0 ? null : VenueChoices[_venueIndex - 1];

    private void DrawHistory()
    {
        ImGui.TextUnformatted("History (oldest first, times in your local time)");
        Tip.Last(DialogTips.EditorHistoryHeading);
        if (_history.Count == 0)
        {
            ImGui.TextDisabled("No revisions found.");
            return;
        }

        // 1.13.0.0: the library's sortable table. The history list is a new object each time an entry is opened, so the rows re-sort then.
        _historyTable ??= MakeHistoryTable();
        _historyTable.Draw(_history, DrawHistoryRow);
    }

    private static string SortTip(string columnTip) => columnTip + " " + LedgerTips.HeaderSortHint;

    // Natural order is oldest first (the unsorted order); a third click on a header returns to it.
    private SortableTable<LedgerEntry> MakeHistoryTable() => new(
        "lgt-entry-history",
        new[]
        {
            new TableColumn<LedgerEntry>("Rev", r => r.Revision, SortTip(DialogTips.EditorColRev)),
            new TableColumn<LedgerEntry>("Written", r => r.RecordedAt, SortTip(DialogTips.EditorColWritten)),
            new TableColumn<LedgerEntry>("State", HistoryStateText, SortTip(DialogTips.EditorColState)),
            new TableColumn<LedgerEntry>("Gil", r => r.GilDelta, SortTip(DialogTips.EditorColGil), preferDescending: true),
            new TableColumn<LedgerEntry>("Written by", HistoryWrittenByText, SortTip(DialogTips.EditorColWrittenBy)),
            new TableColumn<LedgerEntry>("Reason", r => string.IsNullOrEmpty(r.Reason) ? null : r.Reason, SortTip(DialogTips.EditorColReason)),
        },
        options: new SortableTableOptions<LedgerEntry>
        {
            TableFlags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit
                | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY,
            // The height left in the window, with a floor so a tall form above cannot squash the table; the window then scrolls.
            OuterSizeProvider = () => new Vector2(0f, Math.Max(ImGui.GetContentRegionAvail().Y, 120f * ImGuiHelpers.GlobalScale)),
            FreezeRows = 1,
            AllowUnsorted = true,
        });

    private string HistoryStateText(LedgerEntry r) =>
        r.Deleted ? "deleted" : LedgerWindowText.ItemText(_names, r) + " x" + r.Quantity.ToString(CultureInfo.InvariantCulture);

    private static string HistoryWrittenByText(LedgerEntry r) =>
        LedgerWindowText.Source(r.Source) + (r.Confidence == Confidence.Inferred ? " " + LedgerWindowText.InferredMarker : string.Empty);

    private void DrawHistoryRow(LedgerEntry r)
    {
        ImGui.TableSetColumnIndex(0);
        ImGui.TextUnformatted(r.Revision.ToString(CultureInfo.InvariantCulture));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.LocalTime(r.RecordedAt));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(HistoryStateText(r));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(LedgerWindowText.SignedGil(r.GilDelta));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(HistoryWrittenByText(r));
        if (r.Confidence == Confidence.Inferred)
        {
            Tip.Last(LedgerTips.InferredEntry);
        }

        ImGui.TableNextColumn();
        ImGui.TextUnformatted(r.Reason ?? string.Empty);
    }
}
