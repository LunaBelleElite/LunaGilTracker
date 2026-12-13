using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Adapters;

/// <summary>
/// An <see cref="ILedgerSink"/> decorator: every call is forwarded unchanged to the real sink, and gil readings are also
/// offered to the <see cref="GilSnapshotRecorder"/> (forced at login and logout). A failure while recording is logged once
/// per kind with the <c>[LGT]</c> prefix, never with the character, and never stops the forwarding. Compile-checked only.
/// </summary>
public sealed class GilSnapshotTee : ILedgerSink
{
    private readonly ILedgerSink _inner;
    private readonly GilSnapshotRecorder _recorder;
    private readonly IPluginLog _log;
    private readonly object _lock = new();
    private readonly HashSet<string> _logged = new();
    private CharacterKey? _key;
    private long? _lastGil;

    /// <summary>Creates the tee.</summary>
    /// <param name="inner">The real sink every call is forwarded to.</param>
    /// <param name="recorder">Decides which readings become snapshots.</param>
    /// <param name="log">The plugin log.</param>
    public GilSnapshotTee(ILedgerSink inner, GilSnapshotRecorder recorder, IPluginLog log)
    {
        _inner = inner;
        _recorder = recorder;
        _log = log;
    }

    /// <inheritdoc />
    public void CharacterLoggedIn(CharacterKey character, long? gil, DateTimeOffset at)
    {
        Record("login", () =>
        {
            lock (_lock)
            {
                _key = character;
                _lastGil = gil;
            }

            if (gil is { } value)
            {
                _recorder.Observe(character, value, force: true, at: at);
            }
        });
        _inner.CharacterLoggedIn(character, gil, at);
    }

    /// <inheritdoc />
    public void CharacterLoggedOut(DateTimeOffset at)
    {
        Record("logout", () =>
        {
            CharacterKey? key;
            long? gil;
            lock (_lock)
            {
                key = _key;
                gil = _lastGil;
                _key = null;
                _lastGil = null;
            }

            if (key is { } k && gil is { } g)
            {
                _recorder.Observe(k, g, force: true, at: at);
            }
        });
        _inner.CharacterLoggedOut(at);
    }

    /// <inheritdoc />
    public void GilObserved(long gil, DateTimeOffset at)
    {
        Record("observe", () =>
        {
            CharacterKey? key;
            lock (_lock)
            {
                key = _key;
                _lastGil = gil;
            }

            if (key is { } k)
            {
                _recorder.Observe(k, gil, at: at);
            }
        });
        _inner.GilObserved(gil, at);
    }

    /// <inheritdoc />
    public void ContextChanged(GilContext flag, bool value, DateTimeOffset at) => _inner.ContextChanged(flag, value, at);

    /// <inheritdoc />
    public void LogMessageReceived(CapturedLogMessage message) => _inner.LogMessageReceived(message);

    /// <inheritdoc />
    public void PurchaseRequested(CapturedPurchaseRequest request) => _inner.PurchaseRequested(request);

    /// <inheritdoc />
    public void ItemPurchased(CapturedPurchase purchase) => _inner.ItemPurchased(purchase);

    /// <inheritdoc />
    public void TaxRatesReceived(CapturedTaxRates rates) => _inner.TaxRatesReceived(rates);

    /// <inheritdoc />
    public void CraftingStarted(IReadOnlyList<BagItem> bag, DateTimeOffset at) => _inner.CraftingStarted(bag, at);

    /// <inheritdoc />
    public void CraftingEnded(IReadOnlyList<BagItem> bag, DateTimeOffset at) => _inner.CraftingEnded(bag, at);

    /// <inheritdoc />
    public void RetainerObserved(RetainerObservation observation) => _inner.RetainerObserved(observation);

    private void Record(string kind, Action record)
    {
        try
        {
            record();
        }
        catch (Exception ex)
        {
            bool first;
            lock (_lock)
            {
                first = _logged.Add(kind);
            }

            if (first)
            {
                try
                {
                    _log.Error("[LGT] gil snapshot recording failed on {Kind}: {Error} (further failures of this kind are not logged)", kind, LogScrub.Error(ex));
                }
                catch (Exception)
                {
                    // logging must not stop the forwarding either
                }
            }
        }
    }
}
