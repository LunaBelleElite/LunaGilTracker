using Dalamud.Game.Network.Structures;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Adapters;

/// <summary>Copies market-board events into plain Core records and hands them to the capture sink. No decisions are made here.</summary>
public sealed class MarketBoardCapture : IDisposable
{
    private readonly IMarketBoard _marketBoard;
    private readonly IPlayerState _playerState;
    private readonly ICaptureSink _sink;
    private readonly IPluginLog _log;
    private int _logged;
    private bool _disposed;

    /// <summary>Subscribes to the offerings and history events.</summary>
    /// <param name="marketBoard">The Dalamud market-board service.</param>
    /// <param name="playerState">The player state, used for the current world name at event time.</param>
    /// <param name="sink">Where captures are queued.</param>
    /// <param name="log">The plugin log.</param>
    public MarketBoardCapture(IMarketBoard marketBoard, IPlayerState playerState, ICaptureSink sink, IPluginLog log)
    {
        _marketBoard = marketBoard;
        _playerState = playerState;
        _sink = sink;
        _log = log;
        _marketBoard.OfferingsReceived += OnOfferings;
        _marketBoard.HistoryReceived += OnHistory;
    }

    /// <summary>Unsubscribes from both events.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _marketBoard.OfferingsReceived -= OnOfferings;
        _marketBoard.HistoryReceived -= OnHistory;
    }

    private void OnOfferings(IMarketBoardCurrentOfferings offerings)
    {
        try
        {
            var world = WorldNow();
            if (world.Length == 0)
            {
                return;
            }

            var listings = offerings.ItemListings
                .Select(l => new CapturedListing(l.ItemId, l.IsHq, l.PricePerUnit, checked((int)l.ItemQuantity), l.OnMannequin))
                .ToList();
            _sink.Enqueue(new CapturedOfferings(world, DateTimeOffset.UtcNow, listings));
        }
        catch (Exception ex)
        {
            LogOnce("offerings", ex);
        }
    }

    private void OnHistory(IMarketBoardHistory history)
    {
        try
        {
            var world = WorldNow();
            if (world.Length == 0)
            {
                return;
            }

            var itemId = history.ItemId;
            var sales = history.HistoryListings
                .Select(h => new CapturedSale(itemId, h.IsHq, h.SalePrice, checked((int)h.Quantity), h.OnMannequin, ToUtc(h.PurchaseTime)))
                .ToList();
            _sink.Enqueue(new CapturedHistory(world, DateTimeOffset.UtcNow, sales));
        }
        catch (Exception ex)
        {
            LogOnce("history", ex);
        }
    }

    private string WorldNow() => _playerState.CurrentWorld.Value.Name.ExtractText();

    private static DateTimeOffset ToUtc(DateTime time) =>
        new DateTimeOffset(time.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : time).ToUniversalTime();

    private void LogOnce(string what, Exception ex)
    {
        if (Interlocked.Exchange(ref _logged, 1) == 0)
        {
            _log.Error("[LGT] market capture failed on {What}: {Error} (further failures are not logged)", what, LogScrub.Error(ex));
        }
    }
}
