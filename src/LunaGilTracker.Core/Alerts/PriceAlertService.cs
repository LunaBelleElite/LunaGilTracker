using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.CheckIn;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Scope;
using LunaGilTracker.Core.Settings;

namespace LunaGilTracker.Core.Alerts;

/// <summary>Where a price alert comes out.</summary>
public interface IPriceAlertOutput
{
    /// <summary>Runs an action on the game's main thread.</summary>
    /// <param name="action">What to run.</param>
    /// <returns>A task that ends when it has run.</returns>
    Task OnGameThread(Action action);

    /// <summary>Writes a chat line.</summary>
    /// <param name="line">The line.</param>
    void Chat(string line);

    /// <summary>Shows a banner.</summary>
    /// <param name="text">The text.</param>
    void Banner(string text);

    /// <summary>Plays the sound.</summary>
    void Sound();
}

/// <summary>
/// What happens after a check the user started: judges the pairs that check asked for, says what is new through the
/// channels switched on, and remembers it. Also sends the sample alert. Neither call ever throws.
/// </summary>
public sealed class PriceAlertService
{
    private readonly IHistoryStore _store;
    private readonly IClock _clock;
    private readonly Func<TrackerSettings> _settings;
    private readonly IWorldInfo _world;
    private readonly Func<uint, string> _itemName;
    private readonly IPriceAlertOutput _output;
    private readonly Action<string, Exception> _log;
    private readonly PriceAlertMemory _memory = new();

    /// <summary>Creates the service. Nothing is read until a check ends.</summary>
    /// <param name="store">The history store.</param>
    /// <param name="clock">The clock that stamped the check's prices.</param>
    /// <param name="settings">Supplies the current settings.</param>
    /// <param name="world">The game's worlds; only read on the game thread.</param>
    /// <param name="itemName">An item's name; only asked on the game thread.</param>
    /// <param name="output">Where alerts come out.</param>
    /// <param name="log">Records a failure: what failed, and why.</param>
    public PriceAlertService(IHistoryStore store, IClock clock, Func<TrackerSettings> settings, IWorldInfo world, Func<uint, string> itemName, IPriceAlertOutput output, Action<string, Exception> log)
    {
        _store = store;
        _clock = clock;
        _settings = settings;
        _world = world;
        _itemName = itemName;
        _output = output;
        _log = log;
    }

    /// <summary>
    /// Alerts on what a finished check found. Every pair the check asked for is judged, including one whose price request
    /// failed: its listings are asked for separately and may have been stored. Only prices stored since the check started
    /// count, so a pair that got nothing says nothing. A cancelled or unsent check, or all switches off, does nothing.
    /// </summary>
    /// <param name="watch">The watch list as it was when the check started.</param>
    /// <param name="summary">What the check did.</param>
    /// <param name="checkStartedAt">When it started, by the same clock that stamped its prices.</param>
    /// <returns>A task that never faults.</returns>
    public async Task AfterCheckAsync(IReadOnlyList<WatchEntry> watch, CheckInSummary summary, DateTimeOffset checkStartedAt)
    {
        try
        {
            var settings = _settings();
            if (!(settings.AlertChatLine || settings.AlertToast || settings.AlertSound) || summary.Cancelled || summary.NotSentOverCeiling)
            {
                return;
            }

            var asked = summary.Plan.ToFetch.SelectMany(f => f.ItemIds.Select(id => (f.Scope, ItemId: id))).ToArray();
            if (asked.Length == 0)
            {
                return;
            }

            PriceAlertWorlds? worlds = null;
            await _output.OnGameThread(() => worlds = new PriceAlertWorlds(
                TravelReachResolver.Resolve(settings.ReachKind, _world).Worlds.ToArray(), _world.Worlds.ToArray(), _world.HomeWorldId))
                .ConfigureAwait(false);
            if (worlds is not { } read)
            {
                return;
            }

            // Off the game thread on purpose: this reads stored history, one file per item and world.
            var found = await Task.Run(() => PriceAlertFinder.Find(
                watch, asked, Sight(summary, asked, settings.ReachKind == TravelReachKind.CrossWorld), _store, settings.ToRuleSettings(), read, _clock.UtcNow, checkStartedAt))
                .ConfigureAwait(false);
            var alerts = _memory.Filter(found);
            if (alerts.Count > 0)
            {
                await _output.OnGameThread(() => Send(alerts, _itemName, _clock.UtcNow)).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _log("price alerts after a check", ex);
        }
    }

    /// <summary>Sends a made-up sample through the channels switched on. The alert memory is not touched.</summary>
    /// <returns>A task that never faults.</returns>
    public async Task TestAsync()
    {
        try
        {
            await _output.OnGameThread(() =>
            {
                var now = _clock.UtcNow;
                var age = TimeSpan.FromMinutes(5);
                var sample = new PriceAlert(
                    0, Quality.Nq, new MarketScope(ScopeKind.World, "Example World"), 1000, 1200, "Example World", "Example Data Center", now - age, age);
                Send(new[] { sample }, _ => "Example item", now, test: true);
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log("price alert test", ex);
        }
    }

    // Anything not positively seen counts as unseen: a failed, unsent or unstored request must not re-arm an alert.
    private static PriceAlertSight Sight(CheckInSummary summary, IReadOnlyList<(MarketScope Scope, uint ItemId)> asked, bool regionCoversReach)
    {
        var unstored = summary.WriteProblems.Select(p => p.ItemId).ToHashSet();
        var missed = summary.FailedItems.Concat(asked.Where(a => unstored.Contains(a.ItemId))).ToHashSet();
        // The plan the run followed: the re-made one when the data-center list only arrived during the check.
        var reach = (summary.ReplannedWithReach ?? summary.FullPlan)?.ReachDataCenters ?? Array.Empty<string>();
        var seen = summary.ListingsSeen.Select(s => (s.DataCenter.ToUpperInvariant(), s.ItemId)).ToHashSet();
        var complete = asked.Select(a => a.ItemId)
            .Where(id => reach.Count > 0 && !unstored.Contains(id) && reach.All(dc => seen.Contains((dc.ToUpperInvariant(), id))))
            .ToHashSet();
        return new PriceAlertSight(missed, complete) { RegionCoversReach = regionCoversReach };
    }

    // Game thread only. Each channel and each line is tried on its own.
    private void Send(IReadOnlyList<PriceAlert> alerts, Func<uint, string> name, DateTimeOffset now, bool test = false)
    {
        var settings = _settings();
        if (settings.AlertChatLine)
        {
            foreach (var alert in alerts)
            {
                Try("price alert chat line", () =>
                {
                    var line = PriceAlertText.ChatLine(alert, name(alert.ItemId), now);
                    _output.Chat(test ? PriceAlertText.TestPrefix + " " + line : line);
                });
            }
        }

        if (settings.AlertToast)
        {
            Try("price alert banner", () =>
            {
                if (alerts.Count > 1)
                {
                    _output.Banner(PriceAlertText.ToastSummary(alerts.Select(a => a.ItemId).Distinct().Count(), settings.AlertChatLine));
                    return;
                }

                var text = PriceAlertText.ToastText(alerts[0], name(alerts[0].ItemId));
                _output.Banner(test ? PriceAlertText.TestBannerPrefix + " " + text : text);
            });
        }

        if (settings.AlertSound)
        {
            Try("price alert sound", _output.Sound);
        }
    }

    private void Try(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _log(what, ex);
        }
    }
}
