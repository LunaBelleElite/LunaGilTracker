namespace LunaGilTracker.Core.Theme;

/// <summary>
/// Chooses which surface the window body and the cards are drawn on, so the theme's body text is always readable
/// on the body. Pure and colour-only: colours are packed uint in 0xAABBGGRR order.
/// </summary>
public static class ThemeSurfaces
{
    /// <summary>The minimum contrast ratio body text needs against the surface it is drawn on.</summary>
    public const double MinTextContrast = 4.5;

    /// <summary>
    /// The colour of the window body: the page colour when the theme's text can be read on it, otherwise the panel.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The packed body colour.</returns>
    public static uint BodyColour(LedgerTheme theme) =>
        Contrast(theme.Text, theme.Page) >= MinTextContrast ? theme.Page : theme.Panel;

    /// <summary>
    /// The colour of cards drawn on the body: the panel normally, the alternate panel when the panel is already the
    /// body, so cards stay visible against it. When the theme's text cannot be read on that colour, the card takes the
    /// body colour instead: readable text matters more than a visible card edge.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The packed card colour.</returns>
    public static uint CardColour(LedgerTheme theme)
    {
        var body = BodyColour(theme);
        var raised = body == theme.Page ? theme.Panel : theme.PanelAlt;
        return Contrast(theme.Text, raised) >= MinTextContrast ? raised : body;
    }

    /// <summary>True when the theme is dark text on a light panel.</summary>
    /// <param name="theme">The theme.</param>
    /// <returns>Whether it is a light theme.</returns>
    public static bool IsLight(LedgerTheme theme) => Luminance(theme.Text) < Luminance(theme.Panel);

    /// <summary>Behind table headings, unselected tabs and the title bar.</summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The packed colour.</returns>
    public static uint BandColour(LedgerTheme theme) => ReadableFill(theme, theme.HeaderBg, 0.3);

    /// <summary>Behind the selected tab.</summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The packed colour.</returns>
    public static uint SelectedTabColour(LedgerTheme theme) => ReadableFill(theme, theme.Selection, 0.5);

    /// <summary>Behind a hovered tab.</summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The packed colour.</returns>
    public static uint HoveredTabColour(LedgerTheme theme) => ReadableFill(theme, theme.Accent, 0.4);

    /// <summary>
    /// The colour to draw a label in on a fill: the theme's text colour when that reads on the fill, otherwise whichever of
    /// the page colour, black and white reads best. Used where a fill is picked by state (a selected tab, a switched-on button)
    /// and so can be light on a theme whose text is light.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <param name="fill">The packed colour behind the label.</param>
    /// <returns>The packed label colour.</returns>
    public static uint LabelOn(LedgerTheme theme, uint fill)
    {
        if (Contrast(theme.Text, fill) >= MinTextContrast)
        {
            return theme.Text;
        }

        var best = theme.Page;
        foreach (var candidate in new[] { 0xFF000000u, 0xFFFFFFFFu })
        {
            if (Contrast(candidate, fill) > Contrast(best, fill))
            {
                best = candidate;
            }
        }

        return best;
    }

    /// <summary>The WCAG contrast ratio between two colours.</summary>
    /// <param name="a">The first packed colour.</param>
    /// <param name="b">The second packed colour.</param>
    /// <returns>The ratio, from 1 to 21.</returns>
    public static double Contrast(uint a, uint b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    // Labels on these fills are drawn in the body text colour. On a light theme a fill too dark for that is paled towards the
    // panel until it can be read; a dark theme keeps its own colours.
    private static uint ReadableFill(LedgerTheme theme, uint colour, double strength)
    {
        if (!IsLight(theme) || Contrast(theme.Text, colour) >= MinTextContrast)
        {
            return colour;
        }

        for (var share = strength; share > 0; share -= 0.05)
        {
            var pale = Blend(theme.Panel, colour, share);
            if (Contrast(theme.Text, pale) >= MinTextContrast)
            {
                return pale;
            }
        }

        return theme.Panel;
    }

    private static uint Blend(uint from, uint to, double share)
    {
        uint Part(int shift)
        {
            var a = (int)((from >> shift) & 0xFF);
            var b = (int)((to >> shift) & 0xFF);
            return (uint)Math.Round(a + ((b - a) * share), MidpointRounding.AwayFromZero) << shift;
        }

        return Part(0) | Part(8) | Part(16) | 0xFF000000u;
    }

    private static double Luminance(uint abgr) =>
        (0.2126 * Channel(abgr & 0xFF)) + (0.7152 * Channel((abgr >> 8) & 0xFF)) + (0.0722 * Channel((abgr >> 16) & 0xFF));

    private static double Channel(uint c)
    {
        var s = c / 255.0;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }
}
