using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Inventory;
using Dalamud.Game.Inventory.InventoryEventArgTypes;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Inference;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Adapters;

/// <summary>
/// Reports what is seen of a summoned retainer: whenever an inventory event touches the retainer market or retainer gil
/// container (which only happens while a retainer is open), reads both containers and hands an observation to the sink.
/// The retainer item pages are not read: <see cref="RetainerObservation"/> has no field for them. Which retainer a look
/// belongs to is decided by <see cref="RetainerIdentityRule"/> (the game's selection is checked against the containers, a
/// null selection is read again for up to a second); leaving the summoning bell closes the visit at once.
/// </summary>
public sealed class RetainerSaleWatcher : IDisposable
{
    private readonly IGameInventory _inventory;
    private readonly ICondition _condition;
    private readonly IFramework _framework;
    private readonly ILedgerSink _sink;
    private readonly Action<DateTimeOffset>? _closeVisit;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private readonly RetainerLookQueue _looks;
    private readonly object _gate = new();
    private int _logged;
    private int _identityLogged;
    private bool _disposed;

    /// <summary>Subscribes to inventory changes, condition changes and framework ticks.</summary>
    /// <param name="inventory">The game inventory service.</param>
    /// <param name="condition">The condition flags service (the summoning bell flag going down closes the visit).</param>
    /// <param name="framework">The framework, used to read a missing retainer again on later ticks.</param>
    /// <param name="sink">Where observations go.</param>
    /// <param name="closeVisit">Called when the summoning bell is left, after every waiting look was passed on; may be null.</param>
    /// <param name="clock">The time source for event stamps.</param>
    /// <param name="log">The plugin log.</param>
    public RetainerSaleWatcher(
        IGameInventory inventory, ICondition condition, IFramework framework, ILedgerSink sink, Action<DateTimeOffset>? closeVisit, IClock clock, IPluginLog log)
    {
        _inventory = inventory;
        _condition = condition;
        _framework = framework;
        _sink = sink;
        _closeVisit = closeVisit;
        _clock = clock;
        _log = log;
        _looks = new RetainerLookQueue(ReadRetainers);
        _inventory.InventoryChanged += OnInventoryChanged;
        _condition.ConditionChange += OnConditionChange;
        _framework.Update += OnUpdate;
    }

    /// <summary>Unsubscribes from the events and passes on any look still waiting for its retainer.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _inventory.InventoryChanged -= OnInventoryChanged;
        _condition.ConditionChange -= OnConditionChange;
        _framework.Update -= OnUpdate;
        Guarded(() => Send(_looks.Flush(_clock.UtcNow)));
    }

    // The game's selected retainer (FFXIVClientStructs documents GetActiveRetainer as the retainer referenced by
    // LastSelectedRetainerId, so it can still be the previous one) and the whole retainer list, copied into plain values on
    // the framework thread. A throw is reported once and read as a failed read; the rule then decides.
    private RetainerIdentityRead ReadRetainers()
    {
        try
        {
            unsafe
            {
                var manager = RetainerManager.Instance();
                if (manager is null)
                {
                    return new RetainerIdentityRead(null, Array.Empty<RetainerRosterRow>(), false);
                }

                var active = manager->GetActiveRetainer();
                var activeRow = active is null || active->RetainerId == 0 ? null : Row(active);
                var roster = new List<RetainerRosterRow>();
                foreach (ref var retainer in manager->Retainers)
                {
                    if (retainer.RetainerId != 0)
                    {
                        roster.Add(new RetainerRosterRow(retainer.RetainerId, retainer.NameString, retainer.Gil, retainer.MarketItemCount));
                    }
                }

                return new RetainerIdentityRead(activeRow, roster, false, ReadPrices());
            }
        }
        catch (Exception ex)
        {
            if (Interlocked.Exchange(ref _identityLogged, 1) == 0)
            {
                _log.Error("[LGT] reading the active retainer failed: {Error} (further failures are not logged)", LogScrub.Error(ex));
            }

            return new RetainerIdentityRead(null, Array.Empty<RetainerRosterRow>(), true);
        }
    }

    // Fix stack 2b (2026-12-12): the retainer market's listed unit prices, read with the identity (so when the look is decided,
    // not when the inventory event fired). UNVERIFIED in game: that index i of InventoryManager.RetainerMarketPrices is market
    // slot i, and that the prices are filled by the time the look is decided. A zero is "not read" and is left out, so a
    // missing price only turns the sale check off. A plain memory read; no game function is called. A failure gives no
    // prices and never fails the identity read.
    private static unsafe IReadOnlyDictionary<uint, long>? ReadPrices()
    {
        try
        {
            var manager = InventoryManager.Instance();
            if (manager is null)
            {
                return null;
            }

            var read = manager->RetainerMarketPrices;
            Dictionary<uint, long>? prices = null;
            for (var i = 0; i < read.Length; i++)
            {
                ulong value = read[i];
                if (value > 0)
                {
                    (prices ??= new Dictionary<uint, long>())[(uint)i] = value > long.MaxValue ? long.MaxValue : (long)value;
                }
            }

            return prices;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static unsafe RetainerRosterRow Row(RetainerManager.Retainer* retainer) =>
        new(retainer->RetainerId, retainer->NameString, retainer->Gil, retainer->MarketItemCount);

    private void OnInventoryChanged(IReadOnlyCollection<InventoryEventArgs> events)
    {
        try
        {
            if (!events.Any(e => e.Item.ContainerType is GameInventoryType.RetainerMarket or GameInventoryType.RetainerGil))
            {
                return;
            }

            long? gil = null;
            foreach (var item in _inventory.GetInventoryItems(GameInventoryType.RetainerGil))
            {
                if (item.BaseItemId == 1)
                {
                    gil = item.Quantity;
                    break;
                }
            }

            var listings = new List<MarketSlot>();
            foreach (var item in _inventory.GetInventoryItems(GameInventoryType.RetainerMarket))
            {
                if (!item.IsEmpty)
                {
                    listings.Add(new MarketSlot(item.InventorySlot, item.BaseItemId, item.IsHq, item.Quantity));
                }
            }

            // Both containers empty means the retainer is closing (or was never loaded): not an observation of a retainer.
            if (gil is null && listings.Count == 0)
            {
                // Diagnostic (2026-12-12): one information line per look, flags and counts only (see RetainerDiagnostics).
                _log.Information(
                    "{Line}",
                    RetainerDiagnostics.LookLine(
                        RetainerLookIdentity.None, false, 0, RetainerLookNote.Empty, RetainerIdentityCheck.NotApplicable, RetainerIdentityVia.None, 0));
                return;
            }

            // OI-114/115 (2026-12-12, was: the selected retainer was read once here and trusted as is): the look waits in
            // order with any earlier one until its retainer is decided.
            lock (_gate)
            {
                Send(_looks.Add(gil, listings, _clock.UtcNow));
            }
        }
        catch (Exception ex)
        {
            LogOnce(ex);
        }
    }

    private void OnUpdate(IFramework framework)
    {
        lock (_gate)
        {
            if (_looks.Pending == 0)
            {
                return;
            }
        }

        Guarded(() =>
        {
            lock (_gate)
            {
                Send(_looks.Tick(_clock.UtcNow));
            }
        });
    }

    // OI-122 (2026-12-12, was: a visit closed only after the visit gap): leaving the summoning bell passes on every waiting
    // look first, then closes the visit, so the close never overtakes a look of the visit it closes.
    private void OnConditionChange(ConditionFlag flag, bool value)
    {
        if (flag != ConditionFlag.OccupiedSummoningBell || value)
        {
            return;
        }

        Guarded(() =>
        {
            var at = _clock.UtcNow;
            lock (_gate)
            {
                Send(_looks.Flush(at));
            }

            _closeVisit?.Invoke(at);
        });
    }

    private void Send(IReadOnlyList<RetainerLookDecision> decided)
    {
        foreach (var d in decided)
        {
            var o = d.Observation;
            var identity = (o.RetainerName is null, o.RetainerId is null) switch
            {
                (false, false) => RetainerLookIdentity.NameAndId,
                (false, true) => RetainerLookIdentity.Name,
                (true, false) => RetainerLookIdentity.Id,
                _ => RetainerLookIdentity.None,
            };
            _log.Information(
                "{Line}",
                RetainerDiagnostics.LookLine(
                    identity, o.Gil is not null, o.Listings.Count, d.ReadFailed ? RetainerLookNote.IdentityReadFailed : RetainerLookNote.None,
                    d.Choice.Check, d.Choice.Via, d.Retried));
            _sink.RetainerObserved(o);
        }
    }

    private void Guarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            LogOnce(ex);
        }
    }

    private void LogOnce(Exception ex)
    {
        if (Interlocked.Exchange(ref _logged, 1) == 0)
        {
            _log.Error("[LGT] retainer watcher failed: {Error} (further failures are not logged)", LogScrub.Error(ex));
        }
    }
}
