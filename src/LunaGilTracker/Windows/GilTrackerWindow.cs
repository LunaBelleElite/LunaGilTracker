using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Retainers;
using LunaGilTracker.Core.Ledger.Review;
using LunaGilTracker.Core.Theme;
using LunaGilTracker.Core.Ui;
using LunaGilTracker.Core.Ui.Tips;
using LunaGilTracker.Windows.Theme;

namespace LunaGilTracker.Windows;

/// <summary>
/// The plugin's front page: the character's gil balance chart, the period's made, spent, net and crafted-profit
/// figures, the latest entries and the doorways to the ledger, the price check and the settings. It reads stored data
/// only, and only when it opens, when the user changes something, when the character changes and at most every 10
/// seconds while open. Compile-checked only: how it looks and behaves in game is unverified.
/// </summary>
public sealed class GilTrackerWindow : Window
{
    // Each reload reads the whole ledger, the gil snapshot file and the review queue. A change the user makes marks the page dirty
    // (which reloads at once), so this is only the slow catch-up for entries the game records while the page is open.
    private const double RefreshSeconds = 10.0;

    private static readonly GilRange[] Ranges =
        { GilRange.Day, GilRange.Week, GilRange.Month, GilRange.ThreeMonths, GilRange.Year, GilRange.AllTime };

    private static readonly string[] RangeLabels = { "Day", "Week", "Month", "3 months", "Year", "All time" };

    private static readonly string[] RangeTips =
    {
        GilTrackerTips.RangeDay, GilTrackerTips.RangeWeek, GilTrackerTips.RangeMonth,
        GilTrackerTips.RangeThreeMonths, GilTrackerTips.RangeYear, GilTrackerTips.RangeAllTime,
    };

    private static readonly string[] ViewTips =
        { GilTrackerTips.ViewBalance, GilTrackerTips.ViewMadeVsSpent, GilTrackerTips.ViewCraftedProfit };

    private static readonly GilViewKind[] Views = { GilViewKind.Balance, GilViewKind.MadeVsSpent, GilViewKind.CraftedProfit };

    private static readonly string[] ViewLabels = { "Balance", "Made vs spent", "Crafted profit" };

    private readonly ILedgerStore _store;
    private readonly IGilSnapshotStore _snapshots;
    private readonly IItemNames _names;
    private readonly IClock _clock;
    private readonly Func<CharacterKey?> _currentCharacter;
    private readonly Func<CharacterKey, GilViewPrefs> _getPrefs;
    private readonly Action<CharacterKey, GilViewPrefs> _setPrefs;
    private readonly Func<ThemeSettings>? _getTheme;
    private readonly TimeZoneInfo _zone;
    private readonly IPluginLog _log;
    private readonly Action _openLedger;
    private readonly Action _openPrices;
    private readonly Action _openSettings;
    private readonly Func<IReadOnlyList<RetainerSnapshot>>? _getRetainers;
    private readonly ReviewDialog? _review;
    private readonly Func<LedgerSettings>? _getSettings;

    private IDisposable? _style;
    private LedgerTheme _theme = ThemeResolver.Resolve(null);
    private CharacterKey? _active;
    private GilViewPrefs _prefs = GilViewPrefs.Default;
    private bool _dirty = true;
    private DateTimeOffset _lastRefresh = DateTimeOffset.MinValue;
    private Loaded? _data;
    private bool _loadFailed;
    private bool _failureLogged;

    /// <summary>Creates the window, closed.</summary>
    /// <param name="store">The ledger store, read only here, as the ledger window reads it.</param>
    /// <param name="snapshots">The gil snapshot store, read only here.</param>
    /// <param name="names">Item id to name, for the recent entries.</param>
    /// <param name="clock">The clock; used for the refresh timing and the period end.</param>
    /// <param name="currentCharacter">The logged-in character's key, or null when none is known.</param>
    /// <param name="getPrefs">Reads a character's remembered chart choices; never called per frame.</param>
    /// <param name="setPrefs">Persists a character's chart choices; called only when the user changes one.</param>
    /// <param name="getTheme">Reads the colour theme settings, or null for the default theme.</param>
    /// <param name="zone">The zone the dates and buckets follow.</param>
    /// <param name="log">The plugin log.</param>
    /// <param name="openLedger">Opens the ledger window.</param>
    /// <param name="openPrices">Opens the price window.</param>
    /// <param name="openSettings">Opens the settings window.</param>
    /// <param name="getRetainers">Reads the stored retainer snapshots for the total wealth line, or null for none. Called on each refresh, never per frame.</param>
    /// <param name="reviewDialog">The "needs a look" list the notice opens, or null for no notice.</param>
    /// <param name="getSettings">Reads the ledger settings, for the retainer visit gap; null uses the defaults.</param>
    public GilTrackerWindow(
        ILedgerStore store,
        IGilSnapshotStore snapshots,
        IItemNames names,
        IClock clock,
        Func<CharacterKey?> currentCharacter,
        Func<CharacterKey, GilViewPrefs> getPrefs,
        Action<CharacterKey, GilViewPrefs> setPrefs,
        Func<ThemeSettings>? getTheme,
        TimeZoneInfo zone,
        IPluginLog log,
        Action openLedger,
        Action openPrices,
        Action openSettings,
        Func<IReadOnlyList<RetainerSnapshot>>? getRetainers = null,
        ReviewDialog? reviewDialog = null,
        Func<LedgerSettings>? getSettings = null)
        : base("Luna Gil Tracker###LunaGilTrackerGil")
    {
        _store = store;
        _snapshots = snapshots;
        _names = names;
        _clock = clock;
        _currentCharacter = currentCharacter;
        _getPrefs = getPrefs;
        _setPrefs = setPrefs;
        _getTheme = getTheme;
        _zone = zone;
        _log = log;
        _openLedger = openLedger;
        _openPrices = openPrices;
        _openSettings = openSettings;
        _getRetainers = getRetainers;
        _review = reviewDialog;
        _getSettings = getSettings;
        if (_review is not null)
        {
            _review.Changed += () => _dirty = true;
        }

        Size = new Vector2(760, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(560, 380), MaximumSize = new Vector2(4000, 4000) };
    }

    /// <inheritdoc />
    public override void OnOpen() => _dirty = true;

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

    /// <summary>Draws the window. Never throws; a failure is logged once.</summary>
    public override void Draw()
    {
        try
        {
            DrawInner();
        }
        catch (Exception ex)
        {
            Fail(ex);
            try
            {
                ImGui.TextDisabled("Couldn't load the gil tracker. See the log.");
            }
            catch
            {
                // Nothing more can be done from here.
            }
        }
    }

    private void Fail(Exception ex)
    {
        if (_failureLogged)
        {
            return;
        }

        _failureLogged = true;
        _log.Error("[LGT] Gil tracker window failed: {Error}", LogScrub.Error(ex));
    }

    private void DrawInner()
    {
        var me = _currentCharacter();
        if (me is null)
        {
            _active = null;
            _data = null;
            LedgerDraw.Header("Gil ledger", "No balance recorded yet", _theme);
            ImGui.TextDisabled("Log in to a character to see your gil.");
            DrawFooter();
            return;
        }

        var character = me.Value;
        if (_active is null || !_active.Value.Equals(character))
        {
            _active = character;
            _prefs = Normalised(_getPrefs(character));
            _dirty = true;
        }

        Refresh(character);
        var data = _data;
        var header = data?.Series is { CurrentGil: { } gil }
            ? character.Name + " · Current gil " + gil.ToString("N0", CultureInfo.InvariantCulture) + " gil"
            : "No balance recorded yet";
        LedgerDraw.Header("Gil ledger", header, _theme);
        if (data?.Series.CurrentGil is not null)
        {
            Tip.Last(GilTrackerTips.HeaderBalance);
        }

        if (data is not null)
        {
            DrawWealth(data);
            DrawReviewNotice(data);
        }

        DrawControls(character);

        if (_loadFailed || data is null)
        {
            ImGui.TextDisabled("Couldn't load the gil tracker. See the log.");
            DrawFooter();
            return;
        }

        DrawChart(data);
        DrawSummary(data.Series);
        DrawRecent(data);
        DrawFooter();
    }

    private static GilViewPrefs Normalised(GilViewPrefs? stored)
    {
        var range = stored is not null && Enum.IsDefined(stored.Range) ? stored.Range : GilRange.Month;
        var view = stored is not null && Enum.IsDefined(stored.View) ? stored.View : GilViewKind.Balance;
        var bucket = stored is not null && Enum.IsDefined(stored.Bucket)
            ? BucketPicker.Coerce(range, stored.Bucket)
            : BucketPicker.Default(range);
        return new GilViewPrefs { View = view, Range = range, Bucket = bucket };
    }

    private void Refresh(CharacterKey character)
    {
        var now = _clock.UtcNow;
        if (!_dirty && (_data is not null || _loadFailed) && (now - _lastRefresh).TotalSeconds < RefreshSeconds)
        {
            return;
        }

        _dirty = false;
        _lastRefresh = now;
        try
        {
            var load = _store.Load(character);
            var snaps = _snapshots.Read(character);
            var retainers = ReadRetainers();
            var series = BalanceSeries.Build(
                character, snaps, load.Revisions, _prefs.Range, _prefs.Bucket, _zone, now, RetainerGil.From(retainers, (_getSettings?.Invoke() ?? LedgerSettings.Default).RetainerVisitGap));
            var recent = GilFrontPage.Recent(load.Revisions, character, series.WindowStart, now, GilFrontPage.RecentCount)
                .Select(e => RowOf(e, now))
                .ToArray();
            var review = ReviewQueue.Build(load.Revisions, character, _zone);
            _data = new Loaded(
                series, recent, RetainerGilView.Total(retainers), retainers.Any(r => r.Gil is not null), retainers.Count, review);
            _loadFailed = false;
        }
        catch (Exception ex)
        {
            _data = null;
            _loadFailed = true;
            Fail(ex);
        }
    }

    // A failing retainer source must not take the whole front page down: it reads as "no retainer known".
    private IReadOnlyList<RetainerSnapshot> ReadRetainers()
    {
        try
        {
            return _getRetainers?.Invoke() ?? Array.Empty<RetainerSnapshot>();
        }
        catch (Exception ex)
        {
            _log.Error("[LGT] Could not read the retainer gil: {Error}", LogScrub.Error(ex));
            return Array.Empty<RetainerSnapshot>();
        }
    }

    // Your own gil stays the balance in the header. This line adds the retainers' gil as a separate figure; the chart's last
    // point is the same total.
    private void DrawWealth(Loaded data)
    {
        if (data.Series.CurrentGil is not { } own)
        {
            return;
        }

        var known = data.RetainersKnown;
        var text = WealthText.Line(own, data.RetainerTotal, data.RetainerCount, known);
        if (!known)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, _theme.TextMuted);
        }

        ImGui.TextUnformatted(text);
        if (!known)
        {
            ImGui.PopStyleColor();
        }

        Tip.Last(known ? RetainerTips.TotalWealth : data.RetainerCount > 0 ? RetainerTips.TotalWealthGilNotRead : RetainerTips.TotalWealthNoRetainer);
    }

    // A quiet, one-line notice. Muted text, no popup, no sound; it only opens the list when clicked.
    private void DrawReviewNotice(Loaded data)
    {
        if (_review is null || data.Review.Count <= 0)
        {
            return;
        }

        var text = data.Review.Summary;
        ImGui.PushStyleColor(ImGuiCol.Text, _theme.TextMuted);
        var clicked = ImGui.Selectable(text + "##gilReviewNotice", false, ImGuiSelectableFlags.None, new Vector2(ImGui.CalcTextSize(text).X, 0f));
        ImGui.PopStyleColor();
        Tip.Last(RetainerTips.ReviewNotice);
        if (clicked)
        {
            _review.Open();
        }
    }

    private RecentRow RowOf(LedgerEntry e, DateTimeOffset now)
    {
        var text = e.ItemId is not null || e.Components.Count > 0
            ? LedgerWindowText.ItemText(_names, e)
            : e.Kind == LedgerKind.GilChange
                ? LedgerWindowText.Label(e.Label)
                : LedgerWindowText.Kind(e.Kind);
        return new RecentRow(GilFrontPage.DateText(e.At, now, _zone), text, e.GilDelta);
    }

    private void Change(CharacterKey character, GilRange range, GilBucket bucket, GilViewKind view)
    {
        _prefs = new GilViewPrefs { View = view, Range = range, Bucket = BucketPicker.Coerce(range, bucket) };
        _dirty = true;
        _setPrefs(character, new GilViewPrefs { View = _prefs.View, Range = _prefs.Range, Bucket = _prefs.Bucket });
    }

    private void DrawControls(CharacterKey character)
    {
        var s = ImGuiHelpers.GlobalScale;
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var rightEdge = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        var range = _prefs.Range;
        var bucket = _prefs.Bucket;
        var view = _prefs.View;
        var first = true;

        for (var i = 0; i < Ranges.Length; i++)
        {
            var width = ImGui.CalcTextSize(RangeLabels[i]).X + (ImGui.GetStyle().FramePadding.X * 2f);
            SameLineOrWrap(ref first, width, spacing, rightEdge);
            var active = Ranges[i] == range;
            if (active)
            {
                ImGui.PushStyleColor(ImGuiCol.Button, _theme.Accent);
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, _theme.Accent);
                ImGui.PushStyleColor(ImGuiCol.ButtonActive, _theme.Accent);
                ImGui.PushStyleColor(ImGuiCol.Text, _theme.Page);
            }

            var clicked = ImGui.Button(RangeLabels[i] + "##gilRange" + i.ToString(CultureInfo.InvariantCulture));
            Tip.Last(RangeTips[i]);
            if (active)
            {
                ImGui.PopStyleColor(4);
            }

            if (clicked && Ranges[i] != range)
            {
                range = Ranges[i];
                bucket = BucketPicker.Coerce(range, bucket);
            }
        }

        var comboWidth = 100f * s;
        SameLineOrWrap(ref first, comboWidth + (70f * s), spacing, rightEdge);
        ImGui.SetNextItemWidth(comboWidth);
        if (ImGui.BeginCombo("Bucket##gilBucket", BucketText(bucket)))
        {
            try
            {
                foreach (var allowed in BucketPicker.Allowed(range))
                {
                    if (ImGui.Selectable(BucketText(allowed) + "##gilBucketOpt" + (int)allowed, allowed == bucket))
                    {
                        bucket = allowed;
                    }

                    Tip.Last(BucketTip(allowed));
                }
            }
            finally
            {
                ImGui.EndCombo();
            }
        }

        Tip.Last(GilTrackerTips.Bucket);

        SameLineOrWrap(ref first, (comboWidth * 1.3f) + (50f * s), spacing, rightEdge);
        ImGui.SetNextItemWidth(comboWidth * 1.3f);
        if (ImGui.BeginCombo("View##gilView", ViewLabels[Array.IndexOf(Views, view)]))
        {
            try
            {
                for (var i = 0; i < Views.Length; i++)
                {
                    if (ImGui.Selectable(ViewLabels[i] + "##gilViewOpt" + i.ToString(CultureInfo.InvariantCulture), Views[i] == view))
                    {
                        view = Views[i];
                    }

                    Tip.Last(ViewTips[i]);
                }
            }
            finally
            {
                ImGui.EndCombo();
            }
        }

        Tip.Last(GilTrackerTips.View);

        SameLineOrWrap(ref first, ImGui.CalcTextSize("Refresh").X + (ImGui.GetStyle().FramePadding.X * 2f), spacing, rightEdge);
        if (ImGui.SmallButton("Refresh##gilRefresh"))
        {
            _dirty = true;
        }

        Tip.Last(GilTrackerTips.Refresh);

        if (range != _prefs.Range || bucket != _prefs.Bucket || view != _prefs.View)
        {
            Change(character, range, bucket, view);
        }
    }

    private static string BucketText(GilBucket bucket) => bucket switch
    {
        GilBucket.Hour => "Hour",
        GilBucket.Day => "Day",
        GilBucket.Week => "Week",
        _ => "Month",
    };

    private static string BucketTip(GilBucket bucket) => bucket switch
    {
        GilBucket.Hour => GilTrackerTips.BucketHour,
        GilBucket.Day => GilTrackerTips.BucketDay,
        GilBucket.Week => GilTrackerTips.BucketWeek,
        _ => GilTrackerTips.BucketMonth,
    };

    private static void SameLineOrWrap(ref bool first, float width, float spacing, float rightEdge)
    {
        if (!first && ImGui.GetItemRectMax().X + spacing + width <= rightEdge)
        {
            ImGui.SameLine();
        }

        first = false;
    }

    private void DrawChart(Loaded data)
    {
        var s = ImGuiHelpers.GlobalScale;
        LedgerChart.Draw("gil", new Vector2(ImGui.GetContentRegionAvail().X, 220f * s), data.Series, _prefs.View, _theme);
        if (data.Series.IsRelative)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, _theme.TextMuted);
            ImGui.TextWrapped("Showing net since tracking began. The real balance appears once the plugin has recorded your gil.");
            ImGui.PopStyleColor();
            Tip.Last(GilTrackerTips.RelativeCaption);
        }
    }

    private void DrawSummary(BalanceSeriesResult series)
    {
        var s = ImGuiHelpers.GlobalScale;
        var gap = 8f * s;
        var x0 = ImGui.GetCursorPosX();
        var y0 = ImGui.GetCursorPosY();
        var cardW = (ImGui.GetContentRegionAvail().X - (gap * 3f)) / 4f;
        var crafted = series.Points.Sum(p => p.CraftedProfit);
        var cards = new (string Label, long Value, string Text)[]
        {
            ("Made", series.TotalMade, GilTrackerTips.CardMade),
            ("Spent", -series.TotalSpent, GilTrackerTips.CardSpent),
            ("Net", series.TotalNet, GilTrackerTips.CardNet),
            ("Crafted profit", crafted, GilTrackerTips.CardCraftedProfit),
        };

        var bottom = y0;
        for (var i = 0; i < cards.Length; i++)
        {
            ImGui.SetCursorPos(new Vector2(x0 + (i * (cardW + gap)), y0));
            using (LedgerDraw.Card("gilCard" + i.ToString(CultureInfo.InvariantCulture), _theme))
            {
                ImGui.TextDisabled(cards[i].Label);
                Tip.Last(cards[i].Text);
                LedgerDraw.MoneyText(cards[i].Value, _theme, showPlus: true);
                Tip.Last(cards[i].Text);
                ImGui.SameLine(0f, 0f);
                ImGui.Dummy(new Vector2(Math.Max(cardW - (16f * s), 1f), 0f));
            }

            bottom = Math.Max(bottom, ImGui.GetCursorPosY());
        }

        ImGui.SetCursorPos(new Vector2(x0, bottom));
    }

    private void DrawRecent(Loaded data)
    {
        var s = ImGuiHelpers.GlobalScale;
        ImGui.TextUnformatted("Recent entries");
        if (data.Recent.Count == 0)
        {
            ImGui.TextDisabled("No entries in this range yet.");
            return;
        }

        var footer = ImGui.GetFrameHeightWithSpacing() + (6f * s);
        var height = Math.Max(ImGui.GetContentRegionAvail().Y - footer, 80f * s);
        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.Resizable
            | ImGuiTableFlags.ScrollY;
        if (!ImGui.BeginTable("##gilRecent", 4, flags, new Vector2(0f, height)))
        {
            return;
        }

        try
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Date", ImGuiTableColumnFlags.WidthFixed, 120f * s);
            ImGui.TableSetupColumn("Entry", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Made", ImGuiTableColumnFlags.WidthFixed, 110f * s);
            ImGui.TableSetupColumn("Spent", ImGuiTableColumnFlags.WidthFixed, 110f * s);
            ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
            string[] heads = { "Date", "Entry", "Made", "Spent" };
            string[] headTips = { GilTrackerTips.ColumnDate, GilTrackerTips.ColumnEntry, GilTrackerTips.ColumnMade, GilTrackerTips.ColumnSpent };
            for (var c = 0; c < heads.Length; c++)
            {
                ImGui.TableSetColumnIndex(c);
                ImGui.TableHeader(heads[c]);
                Tip.Last(headTips[c]);
            }

            foreach (var row in data.Recent)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(row.Date);
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(row.Entry);
                ImGui.TableNextColumn();
                if (row.GilDelta is > 0)
                {
                    LedgerDraw.MoneyRight(row.GilDelta.Value, _theme);
                }

                ImGui.TableNextColumn();
                if (row.GilDelta is < 0)
                {
                    LedgerDraw.MoneyRight(row.GilDelta.Value, _theme);
                }
            }
        }
        finally
        {
            ImGui.EndTable();
        }
    }

    private void DrawFooter()
    {
        if (ImGui.Button("Open ledger##gilOpenLedger"))
        {
            _openLedger();
        }

        Tip.Last(GilTrackerTips.OpenLedger);
        ImGui.SameLine();
        if (ImGui.Button("Check prices##gilOpenPrices"))
        {
            _openPrices();
        }

        Tip.Last(GilTrackerTips.CheckPrices);
        ImGui.SameLine();
        if (ImGui.Button("Settings##gilOpenSettings"))
        {
            _openSettings();
        }

        Tip.Last(GilTrackerTips.Settings);
    }

    private sealed record Loaded(
        BalanceSeriesResult Series,
        IReadOnlyList<RecentRow> Recent,
        long RetainerTotal,
        bool RetainersKnown,
        int RetainerCount,
        ReviewQueueResult Review);

    private sealed record RecentRow(string Date, string Entry, long? GilDelta);
}
