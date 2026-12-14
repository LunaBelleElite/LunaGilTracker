namespace LunaGilTracker.Core.Ui.Tips;

/// <summary>Plain-language tooltip texts for the buttons of the check prompts on the price window, one constant per button.</summary>
public static class PromptTips
{
    /// <summary>The Send button of the over-the-limit question.</summary>
    public const string Send = "Sends every request this check needs, even though that is more than your limit. Nothing is sent until you press it.";

    /// <summary>The Cancel button of the over-the-limit question.</summary>
    public const string CancelSend = "Sends nothing and ends this check. You can change the limit in settings, then press Check prices again.";

    /// <summary>The muted line shown when the price list could not be refreshed.</summary>
    public const string RefreshFailed = "The list could not be refreshed and may be out of date. The plugin will try again soon. Details of the first failure are in the plugin log.";
}
