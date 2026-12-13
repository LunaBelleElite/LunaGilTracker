using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Inventory;
using Dalamud.Game.Inventory.InventoryEventArgTypes;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Inference;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Adapters;

/// <summary>
/// Reads the player's gil and the context condition flags and reports them to the ledger sink: a baseline on login,
/// a reading on every currency change and territory change, a poll on the framework tick for changes no event announces,
/// and at logout a last reading and a logout notice. Which readings are passed on is decided by <see cref="GilReadingGate"/>.
/// </summary>
public sealed class GilWatcher : IDisposable
{
    private static readonly GilContext[] AllContexts =
    [
        GilContext.BetweenAreas, GilContext.ChocoboTaxi, GilContext.MeldingMateria, GilContext.HousingFunctions, GilContext.SummoningBell,
    ];

    private readonly IClientState _clientState;
    private readonly IPlayerState _playerState;
    private readonly IGameInventory _inventory;
    private readonly ICondition _condition;
    private readonly IFramework _framework;
    private readonly ILedgerSink _sink;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private readonly Dictionary<GilContext, bool> _lastContext = new();
    private readonly GilReadingGate _gate = new();
    private bool _needBaseline = true;
    private int _logged;
    private bool _disposed;

    /// <summary>Subscribes to login, logout, territory, inventory, condition and framework events.</summary>
    /// <param name="clientState">The client state (login, logout, territory change).</param>
    /// <param name="playerState">The player state, read only while loaded.</param>
    /// <param name="inventory">The game inventory service.</param>
    /// <param name="condition">The condition flags service.</param>
    /// <param name="framework">The framework, used to find the first tick with a loaded player and to poll gil.</param>
    /// <param name="sink">Where observations go.</param>
    /// <param name="clock">The time source for event stamps.</param>
    /// <param name="log">The plugin log.</param>
    public GilWatcher(
        IClientState clientState,
        IPlayerState playerState,
        IGameInventory inventory,
        ICondition condition,
        IFramework framework,
        ILedgerSink sink,
        IClock clock,
        IPluginLog log)
    {
        _clientState = clientState;
        _playerState = playerState;
        _inventory = inventory;
        _condition = condition;
        _framework = framework;
        _sink = sink;
        _clock = clock;
        _log = log;
        _clientState.Login += OnLogin;
        _clientState.Logout += OnLogout;
        _clientState.TerritoryChanged += OnTerritoryChanged;
        _inventory.InventoryChanged += OnInventoryChanged;
        _condition.ConditionChange += OnConditionChange;
        _framework.Update += OnUpdate;
    }

    /// <summary>Unsubscribes from every event.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _clientState.Login -= OnLogin;
        _clientState.Logout -= OnLogout;
        _clientState.TerritoryChanged -= OnTerritoryChanged;
        _inventory.InventoryChanged -= OnInventoryChanged;
        _condition.ConditionChange -= OnConditionChange;
        _framework.Update -= OnUpdate;
    }

    private void OnLogin()
    {
        // The player is usually not loaded yet at this moment, so the baseline waits for the first loaded tick.
        _needBaseline = true;
        _gate.Stop();
    }

    private void OnLogout(int type, int code)
    {
        try
        {
            var at = _clock.UtcNow;

            // OI-113: the logout snapshot repeats the last reading, so a change nobody has read yet is sent first.
            if (!_needBaseline)
            {
                SendGilAtLogout(at);
            }

            _needBaseline = false;
            _lastContext.Clear();
            _gate.Stop();
            _sink.CharacterLoggedOut(at);
        }
        catch (Exception ex)
        {
            LogOnce("logout", ex);
        }
    }

    // Its own try: a read that fails here must not stop the logout notice. A 0 is not sent either, because the currency
    // container may already be emptied at logout.
    private void SendGilAtLogout(DateTimeOffset at)
    {
        try
        {
            if (ReadGil() is { } gil && gil > 0)
            {
                _sink.GilObserved(gil, at);
            }
        }
        catch (Exception ex)
        {
            LogOnce("logout gil", ex);
        }
    }

    private void OnUpdate(IFramework framework)
    {
        if (!_needBaseline)
        {
            // Gil can change with no inventory event (seen after market purchases), so it is also polled.
            if (_gate.PollDue(_clock.UtcNow))
            {
                Observe("poll", polled: true);
            }

            return;
        }

        try
        {
            if (!_playerState.IsLoaded)
            {
                return;
            }

            var name = _playerState.CharacterName;
            var world = _playerState.HomeWorld.Value.Name.ExtractText();
            if (name.Length == 0 || world.Length == 0)
            {
                return;
            }

            var at = _clock.UtcNow;
            var gil = ReadGil();
            if (!_gate.TryBegin(_playerState.ContentId, gil, at, Zoning))
            {
                return;
            }

            _needBaseline = false;
            _sink.CharacterLoggedIn(new CharacterKey(name, world), gil, at);
            foreach (var context in AllContexts)
            {
                SendContext(context, at, force: true);
            }
        }
        catch (Exception ex)
        {
            LogOnce("baseline", ex);
        }
    }

    private void OnTerritoryChanged(uint territory) => Observe("territory", polled: false);

    private void OnInventoryChanged(IReadOnlyCollection<InventoryEventArgs> events)
    {
        try
        {
            if (!events.Any(e => e.Item.ContainerType == GameInventoryType.Currency))
            {
                return;
            }
        }
        catch (Exception ex)
        {
            LogOnce("inventory", ex);
            return;
        }

        Observe("inventory", polled: false);
    }

    private void Observe(string what, bool polled)
    {
        try
        {
            if (_needBaseline)
            {
                return;
            }

            var loaded = _playerState.IsLoaded;
            var report = _gate.Read(loaded ? _playerState.ContentId : 0, loaded ? ReadGil() : null, _clock.UtcNow, Zoning, polled);
            if (report is not null)
            {
                _sink.GilObserved(report.Gil, report.At);
            }
        }
        catch (Exception ex)
        {
            LogOnce(what, ex);
        }
    }

    private void OnConditionChange(ConditionFlag flag, bool value)
    {
        try
        {
            var context = flag switch
            {
                ConditionFlag.BetweenAreas or ConditionFlag.BetweenAreas51 => GilContext.BetweenAreas,
                ConditionFlag.UsingChocoboTaxi => GilContext.ChocoboTaxi,
                ConditionFlag.MeldingMateria => GilContext.MeldingMateria,
                ConditionFlag.UsingHousingFunctions => GilContext.HousingFunctions,
                ConditionFlag.OccupiedSummoningBell => GilContext.SummoningBell,
                _ => GilContext.None,
            };
            if (context != GilContext.None)
            {
                SendContext(context, _clock.UtcNow, force: false);
            }
        }
        catch (Exception ex)
        {
            LogOnce("condition", ex);
        }
    }

    // BetweenAreas is true when either BetweenAreas or BetweenAreas51 is up (which one the game uses is unverified).
    private bool Zoning => _condition[ConditionFlag.BetweenAreas] || _condition[ConditionFlag.BetweenAreas51];

    private void SendContext(GilContext context, DateTimeOffset at, bool force)
    {
        var value = context switch
        {
            GilContext.BetweenAreas => Zoning,
            GilContext.ChocoboTaxi => _condition[ConditionFlag.UsingChocoboTaxi],
            GilContext.MeldingMateria => _condition[ConditionFlag.MeldingMateria],
            GilContext.HousingFunctions => _condition[ConditionFlag.UsingHousingFunctions],
            GilContext.SummoningBell => _condition[ConditionFlag.OccupiedSummoningBell],
            _ => false,
        };
        if (!force && _lastContext.TryGetValue(context, out var last) && last == value)
        {
            return;
        }

        _lastContext[context] = value;
        _sink.ContextChanged(context, value, at);
    }

    private long? ReadGil()
    {
        foreach (var item in _inventory.GetInventoryItems(GameInventoryType.Currency))
        {
            if (item.BaseItemId == 1)
            {
                return item.Quantity;
            }
        }

        return null;
    }

    private void LogOnce(string what, Exception ex)
    {
        if (Interlocked.Exchange(ref _logged, 1) == 0)
        {
            _log.Error("[LGT] gil watcher failed on {What}: {Error} (further failures are not logged)", what, LogScrub.Error(ex));
        }
    }
}
