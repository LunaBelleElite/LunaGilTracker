using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Ui;

namespace LunaGilTracker.Core.Alerts;

/// <summary>The exact words of a price alert.</summary>
public static class PriceAlertText
{
    /// <summary>The line that stays in the chat log.</summary>
    /// <param name="alert">The alert.</param>
    /// <param name="itemName">The item's name.</param>
    /// <param name="now">When the line is said, to age the price.</param>
    /// <returns>The line.</returns>
    public static string ChatLine(PriceAlert alert, string itemName, DateTimeOffset now)
        => "Price alert: " + Item(alert, itemName) + " at " + UiText.GilText(alert.Price) + " gil " + Where(alert, withDataCenter: true)
           + ". Your target: " + UiText.GilText(alert.Target) + "."
           + (alert.DataTime is { } seen ? " Price from " + UiText.AgoText(now - seen) + "." : string.Empty);

    /// <summary>The short text for the middle of the screen, for one alert.</summary>
    /// <param name="alert">The alert.</param>
    /// <param name="itemName">The item's name.</param>
    /// <returns>The text.</returns>
    public static string ToastText(PriceAlert alert, string itemName)
        => Item(alert, itemName) + ": " + UiText.GilText(alert.Price) + " gil " + Where(alert, withDataCenter: false);

    /// <summary>What a sample alert's chat line starts with.</summary>
    public const string TestPrefix = "Test alert, not a real price.";

    /// <summary>What a sample alert's banner starts with.</summary>
    public const string TestBannerPrefix = "Test alert:";

    /// <summary>The one text for the middle of the screen when a check has several alerts.</summary>
    /// <param name="count">How many items to announce.</param>
    /// <param name="chatLines">Whether chat lines were written, so the banner may send the reader there.</param>
    /// <returns>The text.</returns>
    public static string ToastSummary(int count, bool chatLines = true)
        => (count == 1 ? "1 item hit its target." : UiText.GilText(count) + " items hit their target.")
            + (chatLines ? " See chat." : string.Empty);

    private static string Item(PriceAlert alert, string itemName)
        => itemName + (alert.Quality == Quality.Hq ? " (HQ)" : " (NQ)");

    private static string Where(PriceAlert alert, bool withDataCenter)
    {
        if (alert.WorldName is { } world)
        {
            return withDataCenter && alert.DataCenterName is { } group ? "on " + world + " (" + group + ")" : "on " + world;
        }

        var somewhere = alert.DataCenterName is { } dataCenter ? "on " + dataCenter
            : alert.EntryScope.Kind == ScopeKind.World ? "on " + alert.EntryScope.Name + "'s data center"
            : "in " + alert.EntryScope.Name;
        return "somewhere " + somewhere + " (world not given)";
    }
}
