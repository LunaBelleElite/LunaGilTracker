using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using LunaGilTracker.Core.Theme;

namespace LunaGilTracker.Windows.Theme;

/// <summary>Small ledger-look drawing helpers: header bands, double rules, money figures, pills and cards.</summary>
public static class LedgerDraw
{
    /// <summary>Draws a full-width header band with a double rule under it.</summary>
    /// <param name="title">The left-hand title.</param>
    /// <param name="rightText">Optional text right-aligned in the band.</param>
    /// <param name="theme">The theme to draw with.</param>
    public static void Header(string title, string? rightText, LedgerTheme theme)
    {
        var s = ImGuiHelpers.GlobalScale;
        var pad = 6f * s;
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var bandH = ImGui.GetTextLineHeight() + (pad * 2f);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(pos, new Vector2(pos.X + width, pos.Y + bandH), theme.HeaderBg);
        var textY = pos.Y + pad;
        dl.AddText(new Vector2(pos.X + pad, textY), theme.HeaderText, title);
        if (!string.IsNullOrEmpty(rightText))
        {
            var w = ImGui.CalcTextSize(rightText).X;
            dl.AddText(new Vector2(pos.X + width - pad - w, textY), theme.HeaderText, rightText);
        }

        var ruleY = pos.Y + bandH;
        dl.AddLine(new Vector2(pos.X, ruleY + (0.5f * s)), new Vector2(pos.X + width, ruleY + (0.5f * s)), theme.Accent, s);
        dl.AddLine(new Vector2(pos.X, ruleY + (2.5f * s)), new Vector2(pos.X + width, ruleY + (2.5f * s)), theme.Accent, s);
        ImGui.Dummy(new Vector2(width, bandH + (3f * s)));
    }

    /// <summary>Draws a double rule (two 1px lines 2px apart in the accent colour) across the content width.</summary>
    /// <param name="theme">The theme to draw with.</param>
    public static void DoubleRule(LedgerTheme theme)
    {
        var s = ImGuiHelpers.GlobalScale;
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var dl = ImGui.GetWindowDrawList();
        dl.AddLine(new Vector2(pos.X, pos.Y + (0.5f * s)), new Vector2(pos.X + width, pos.Y + (0.5f * s)), theme.Accent, s);
        dl.AddLine(new Vector2(pos.X, pos.Y + (2.5f * s)), new Vector2(pos.X + width, pos.Y + (2.5f * s)), theme.Accent, s);
        ImGui.Dummy(new Vector2(width, 3f * s));
    }

    /// <summary>Draws a thousands-separated signed figure, green for gains, red for losses.</summary>
    /// <param name="amount">The amount in gil.</param>
    /// <param name="theme">The theme supplying Gain, Loss and Text.</param>
    /// <param name="showPlus">Whether a positive amount gets a leading plus.</param>
    public static void MoneyText(long amount, LedgerTheme theme, bool showPlus = true)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, MoneyColour(amount, theme));
        ImGui.TextUnformatted(FormatMoney(amount, showPlus));
        ImGui.PopStyleColor();
    }

    /// <summary>As <see cref="MoneyText"/>, right-aligned within the current table cell or content width.</summary>
    /// <param name="amount">The amount in gil.</param>
    /// <param name="theme">The theme supplying Gain, Loss and Text.</param>
    /// <param name="showPlus">Whether a positive amount gets a leading plus.</param>
    public static void MoneyRight(long amount, LedgerTheme theme, bool showPlus = true)
    {
        var text = FormatMoney(amount, showPlus);
        var offset = ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X;
        if (offset > 0f)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + offset);
        }

        ImGui.PushStyleColor(ImGuiCol.Text, MoneyColour(amount, theme));
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }

    /// <summary>Draws a capsule label that advances the layout and reports clicks.</summary>
    /// <param name="text">The label.</param>
    /// <param name="bg">Packed ABGR background.</param>
    /// <param name="fg">Packed ABGR text colour.</param>
    /// <returns>True when the pill was clicked this frame.</returns>
    public static bool Pill(string text, uint bg, uint fg)
    {
        var s = ImGuiHelpers.GlobalScale;
        var size = ImGui.CalcTextSize(text);
        var padX = 8f * s;
        var padY = 2f * s;
        var total = new Vector2(size.X + (padX * 2f), size.Y + (padY * 2f));
        var pos = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(pos, pos + total, bg, total.Y / 2f);
        dl.AddText(new Vector2(pos.X + padX, pos.Y + padY), fg, text);
        ImGui.Dummy(total);
        return ImGui.IsItemClicked();
    }

    /// <summary>
    /// Starts an auto-height panel. Draw the content, then dispose the returned scope to close the card.
    /// </summary>
    /// <param name="id">An ID unique among the cards in the window.</param>
    /// <param name="theme">The theme supplying the card surface and Rule.</param>
    /// <returns>The scope that closes the card.</returns>
    public static IDisposable Card(string id, LedgerTheme theme)
    {
        return new CardScope(id, theme);
    }

    /// <summary>Formats an amount with thousands separators and an ASCII sign.</summary>
    /// <param name="amount">The amount.</param>
    /// <param name="showPlus">Whether positive amounts get a plus.</param>
    /// <returns>The text, such as "+1,234" or "-50".</returns>
    internal static string FormatMoney(long amount, bool showPlus)
    {
        // Widen first so long.MinValue does not overflow on negation.
        var magnitude = amount < 0 ? -(decimal)amount : amount;
        var digits = magnitude.ToString("N0", CultureInfo.InvariantCulture);
        if (amount < 0)
        {
            return "-" + digits;
        }

        return amount > 0 && showPlus ? "+" + digits : digits;
    }

    /// <summary>The colour for an amount: Gain above zero, Loss below, Text at zero.</summary>
    /// <param name="amount">The amount.</param>
    /// <param name="theme">The theme.</param>
    /// <returns>The packed colour.</returns>
    internal static uint MoneyColour(long amount, LedgerTheme theme) =>
        amount > 0 ? theme.Gain : amount < 0 ? theme.Loss : theme.Text;

    private sealed class CardScope : IDisposable
    {
        private readonly LedgerTheme _theme;
        private readonly Vector2 _start;
        private readonly float _pad;
        private readonly ImDrawListPtr _dl;
        private bool _done;

        public CardScope(string id, LedgerTheme theme)
        {
            _theme = theme;
            _pad = 8f * ImGuiHelpers.GlobalScale;
            _start = ImGui.GetCursorScreenPos();
            _dl = ImGui.GetWindowDrawList();
            ImGui.PushID(id);
            _dl.ChannelsSplit(2);
            _dl.ChannelsSetCurrent(1);
            ImGui.SetCursorScreenPos(_start + new Vector2(_pad, _pad));
            ImGui.BeginGroup();
        }

        public void Dispose()
        {
            if (_done)
            {
                return;
            }

            _done = true;
            ImGui.EndGroup();
            var max = ImGui.GetItemRectMax() + new Vector2(_pad, _pad);
            _dl.ChannelsSetCurrent(0);
            _dl.AddRectFilled(_start, max, ThemeSurfaces.CardColour(_theme), 2f * ImGuiHelpers.GlobalScale);
            _dl.AddRect(_start, max, _theme.Rule, 2f * ImGuiHelpers.GlobalScale);
            _dl.ChannelsMerge();
            ImGui.SetCursorScreenPos(new Vector2(_start.X, max.Y));
            ImGui.Dummy(new Vector2(max.X - _start.X, 0f));
            ImGui.PopID();
        }
    }
}
