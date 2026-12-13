using Dalamud.Game.Gui.Toast;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using LunaGilTracker.Core.Alerts;

namespace LunaGilTracker.Adapters;

/// <summary>
/// The game side of a price alert: a chat line, a centre-screen banner and a chat sound, each run on the framework thread
/// through <see cref="OnGameThread"/>. It decides nothing (<see cref="PriceAlertService"/> does). Once disposed it runs
/// nothing more, so an alert still being worked out at unload is dropped. Compile-checked only.
/// </summary>
public sealed class PriceAlertNotifier : IPriceAlertOutput, IDisposable
{
    // The sound chat plays for <se.1>.
    private const uint ChatSound = 1;

    private readonly IFramework _framework;
    private readonly IChatGui _chat;
    private readonly IToastGui _toasts;
    private volatile bool _closed;

    /// <summary>Creates the notifier. Nothing is shown until it is asked.</summary>
    /// <param name="framework">Runs work on the framework thread.</param>
    /// <param name="chat">The chat log.</param>
    /// <param name="toasts">The game's banners.</param>
    public PriceAlertNotifier(IFramework framework, IChatGui chat, IToastGui toasts)
    {
        _framework = framework;
        _chat = chat;
        _toasts = toasts;
    }

    /// <inheritdoc />
    public Task OnGameThread(Action action) => _framework.RunOnFrameworkThread(() =>
    {
        if (!_closed)
        {
            action();
        }
    });

    /// <inheritdoc />
    public void Chat(string line) => _chat.Print(line, "LGT", null);

    /// <inheritdoc />
    public void Banner(string text) =>
        _toasts.ShowQuest(text, new QuestToastOptions { Position = QuestToastPosition.Centre, PlaySound = false });

    /// <inheritdoc />
    public void Sound() => UIGlobals.PlayChatSoundEffect(ChatSound);

    /// <summary>Stops anything more being shown.</summary>
    public void Dispose() => _closed = true;
}
