using Dalamud.Game.Chat;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Discovery;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Adapters;

/// <summary>
/// Copies game log messages into <see cref="CapturedLogMessage"/> inside the callback (the message and its parameters are valid
/// only there) and hands them to the ledger sink. No decisions are made here beyond the optional id filter Core supplies.
/// </summary>
public sealed class LogMessageWatcher : IDisposable
{
    private readonly IChatGui _chat;
    private readonly ILedgerSink _sink;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private readonly Func<uint, bool>? _isKnownId;
    private readonly bool _forwardUnknown;
    private int _logged;
    private bool _disposed;

    /// <summary>Subscribes to <c>IChatGui.LogMessage</c>.</summary>
    /// <param name="chat">The Dalamud chat service.</param>
    /// <param name="sink">Where captured messages go.</param>
    /// <param name="clock">The time source for the arrival stamp.</param>
    /// <param name="log">The plugin log.</param>
    /// <param name="isKnownId">
    /// Core's set lookup of gil-related message ids. When null every message is forwarded and debug-logged with its
    /// int parameters, and the sink ignores ids it does not know.
    /// </param>
    /// <param name="forwardUnknown">
    /// T4 (2026-12-12, was: ids <paramref name="isKnownId"/> rejects were always dropped): when true, an id the filter rejects is still
    /// forwarded for the discovery log, as its id and integer parameters only (never any text), with no debug line, and only when it
    /// has at least one parameter (an amount-less message cannot name a gil change, which keeps the queue short). Known ids behave as before.
    /// </param>
    public LogMessageWatcher(IChatGui chat, ILedgerSink sink, IClock clock, IPluginLog log, Func<uint, bool>? isKnownId = null, bool forwardUnknown = false)
    {
        _chat = chat;
        _sink = sink;
        _clock = clock;
        _log = log;
        _isKnownId = isKnownId;
        _forwardUnknown = forwardUnknown;
        _chat.LogMessage += OnLogMessage;
    }

    /// <summary>Unsubscribes from the event.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _chat.LogMessage -= OnLogMessage;
    }

    private void OnLogMessage(ILogMessage message)
    {
        try
        {
            var id = message.LogMessageId;
            var known = _isKnownId is null || _isKnownId(id);
            if (!known && (!_forwardUnknown || message.ParameterCount <= 0))
            {
                return;
            }

            var count = message.ParameterCount;
            var copy = known ? count : Math.Min(count, MessageCandidate.MaxParams);
            var ints = new List<int?>(Math.Max(copy, 0));
            for (var i = 0; i < copy; i++)
            {
                ints.Add(message.TryGetIntParameter(i, out var value) ? value : null);
            }

            var at = _clock.UtcNow;
            _sink.LogMessageReceived(new CapturedLogMessage(id, ints, at));
            if (!known)
            {
                return;
            }

            _log.Debug("[LGT] log message {Id} with {Count} parameters, ints: [{Ints}]", id, count, string.Join(", ", ints.Select(v => v?.ToString() ?? "-")));
        }
        catch (Exception ex)
        {
            if (Interlocked.Exchange(ref _logged, 1) == 0)
            {
                _log.Error("[LGT] log message capture failed: {Error} (further failures are not logged)", LogScrub.Error(ex));
            }
        }
    }
}
