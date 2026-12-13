using Dalamud.Game.Network.Structures;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Adapters;

/// <summary>
/// Copies the market-board purchase and tax-rate events into plain Core records and hands them to the ledger sink.
/// No decisions are made here. The character is not supplied per event: the sink holds the current character from
/// <see cref="ILedgerSink.CharacterLoggedIn"/>, and drops events that arrive without one.
/// </summary>
public sealed class LedgerMarketCapture : IDisposable
{
    private readonly IMarketBoard _marketBoard;
    private readonly ILedgerSink _sink;
    private readonly IClock _clock;
    private readonly IPluginLog _log;
    private int _logged;
    private bool _disposed;

    /// <summary>Subscribes to the purchase-requested, item-purchased and tax-rates events.</summary>
    /// <param name="marketBoard">The Dalamud market-board service.</param>
    /// <param name="sink">The single entry point of the ledger.</param>
    /// <param name="clock">Supplies the time stamped on each captured record.</param>
    /// <param name="log">The plugin log.</param>
    public LedgerMarketCapture(IMarketBoard marketBoard, ILedgerSink sink, IClock clock, IPluginLog log)
    {
        _marketBoard = marketBoard;
        _sink = sink;
        _clock = clock;
        _log = log;
        _marketBoard.PurchaseRequested += OnPurchaseRequested;
        _marketBoard.ItemPurchased += OnItemPurchased;
        _marketBoard.TaxRatesReceived += OnTaxRates;
    }

    /// <summary>Unsubscribes from all three events.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _marketBoard.PurchaseRequested -= OnPurchaseRequested;
        _marketBoard.ItemPurchased -= OnItemPurchased;
        _marketBoard.TaxRatesReceived -= OnTaxRates;
    }

    private void OnPurchaseRequested(IMarketBoardPurchaseHandler p)
    {
        try
        {
            _sink.PurchaseRequested(new CapturedPurchaseRequest(
                p.ListingId, p.RetainerId, p.CatalogId, p.ItemQuantity, p.PricePerUnit, p.TotalTax, p.IsHq, p.RetainerCityId, _clock.UtcNow));
        }
        catch (Exception ex)
        {
            LogOnce("purchase request", ex);
        }
    }

    private void OnItemPurchased(IMarketBoardPurchase p)
    {
        try
        {
            _sink.ItemPurchased(new CapturedPurchase(p.CatalogId, p.ItemQuantity, _clock.UtcNow));
        }
        catch (Exception ex)
        {
            LogOnce("purchase", ex);
        }
    }

    private void OnTaxRates(IMarketTaxRates t)
    {
        try
        {
            var rates = new Dictionary<MarketCity, uint>
            {
                [MarketCity.LimsaLominsa] = t.LimsaLominsaTax,
                [MarketCity.Gridania] = t.GridaniaTax,
                [MarketCity.Uldah] = t.UldahTax,
                [MarketCity.Ishgard] = t.IshgardTax,
                [MarketCity.Kugane] = t.KuganeTax,
                [MarketCity.Crystarium] = t.CrystariumTax,
                [MarketCity.Sharlayan] = t.SharlayanTax,
                [MarketCity.Tuliyollal] = t.TuliyollalTax,
            };
            _sink.TaxRatesReceived(new CapturedTaxRates(t.Category, rates, ToUtc(t.ValidUntil), _clock.UtcNow));
        }
        catch (Exception ex)
        {
            LogOnce("tax rates", ex);
        }
    }

    private static DateTimeOffset ToUtc(DateTime time) =>
        new DateTimeOffset(time.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : time).ToUniversalTime();

    private void LogOnce(string what, Exception ex)
    {
        if (Interlocked.Exchange(ref _logged, 1) == 0)
        {
            _log.Error("[LGT] ledger market capture failed on {What}: {Error} (further failures are not logged)", what, LogScrub.Error(ex));
        }
    }
}
