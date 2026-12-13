using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Inventory;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Adapters;

/// <summary>
/// Reports crafting edges with a bag snapshot at each: at once when the Crafting flag rises, and one framework tick after
/// it drops (so the game has updated the bags). No decisions are made here.
/// </summary>
public sealed class CraftWatcher : IDisposable
{
    private static readonly GameInventoryType[] Containers =
    [
        GameInventoryType.Inventory1, GameInventoryType.Inventory2, GameInventoryType.Inventory3, GameInventoryType.Inventory4, GameInventoryType.Crystals,
    ];

    private readonly ICondition _condition;
    private readonly IGameInventory _inventory;
    private readonly IFramework _framework;
    private readonly ILedgerSink _sink;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private bool _endPending;
    private int _logged;
    private bool _disposed;

    /// <summary>Subscribes to condition changes and framework ticks.</summary>
    /// <param name="condition">The condition flags service.</param>
    /// <param name="inventory">The game inventory service.</param>
    /// <param name="framework">The framework, used to delay the end snapshot by one tick.</param>
    /// <param name="sink">Where crafting edges go.</param>
    /// <param name="clock">The time source for event stamps.</param>
    /// <param name="log">The plugin log.</param>
    public CraftWatcher(ICondition condition, IGameInventory inventory, IFramework framework, ILedgerSink sink, IClock clock, IPluginLog log)
    {
        _condition = condition;
        _inventory = inventory;
        _framework = framework;
        _sink = sink;
        _clock = clock;
        _log = log;
        _condition.ConditionChange += OnConditionChange;
        _framework.Update += OnUpdate;
    }

    /// <summary>Unsubscribes from both events.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _condition.ConditionChange -= OnConditionChange;
        _framework.Update -= OnUpdate;
    }

    private void OnConditionChange(ConditionFlag flag, bool value)
    {
        if (flag != ConditionFlag.Crafting)
        {
            return;
        }

        try
        {
            if (value)
            {
                _endPending = false;
                _sink.CraftingStarted(Snapshot(), _clock.UtcNow);
            }
            else
            {
                _endPending = true;
            }
        }
        catch (Exception ex)
        {
            LogOnce("start", ex);
        }
    }

    private void OnUpdate(IFramework framework)
    {
        if (!_endPending)
        {
            return;
        }

        _endPending = false;
        try
        {
            _sink.CraftingEnded(Snapshot(), _clock.UtcNow);
        }
        catch (Exception ex)
        {
            LogOnce("end", ex);
        }
    }

    private List<BagItem> Snapshot()
    {
        var bag = new List<BagItem>();
        foreach (var container in Containers)
        {
            foreach (var item in _inventory.GetInventoryItems(container))
            {
                if (!item.IsEmpty)
                {
                    bag.Add(new BagItem(item.BaseItemId, item.IsHq, item.Quantity));
                }
            }
        }

        return bag;
    }

    private void LogOnce(string what, Exception ex)
    {
        if (Interlocked.Exchange(ref _logged, 1) == 0)
        {
            _log.Error("[LGT] craft watcher failed on {What}: {Error} (further failures are not logged)", what, LogScrub.Error(ex));
        }
    }
}
