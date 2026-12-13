using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Inference;

/// <summary>An inferred retainer sale that was not recorded because the gil did not fit what the gone listings were listed for.</summary>
/// <param name="RetainerKey">The matched retainer record's key.</param>
/// <param name="Received">The retainer's gil rise the sale would have been booked for.</param>
/// <param name="Gross">The gone listings' stored unit prices times the quantities gone.</param>
/// <param name="Quantity">The total quantity gone.</param>
/// <param name="At">When the visit opened.</param>
public sealed record RetainerSaleRefusal(Guid RetainerKey, long Received, long Gross, int Quantity, DateTimeOffset At);

/// <summary>
/// Checks an inferred retainer sale against the prices its gone listings were listed for (fix stack 2b, 2026-12-12). A rise far
/// above the gone listings' gross cannot be their sale (it is most likely the gil difference between two retainers whose records
/// were mixed up: the field cases were millions against listings worth thousands). Dispatcher ruling 2026-12-12 (was: a band
/// from the gross less 5% tax to the gross): there is no lower bound, because an unseen undercut, a partial sale or a listing
/// taken down all explain a smaller rise. Pure.
/// </summary>
public static class RetainerSalePlausibility
{
    /// <summary>
    /// How far above the gone listings' gross, in whole percent, a rise is still accepted. A reprice the plugin did not see can
    /// raise what a listing sold for, so a rise up to half again the listed gross is taken as a real sale; the mixed-up records
    /// this check exists for differ by far more than that.
    /// </summary>
    public const int MaxRiseOverListedPercent = 50;

    /// <summary>
    /// The gross of the gone listings: each one's stored unit price times the quantity gone, summed. Null (no check) when any
    /// gone listing has no stored price above zero, when nothing is gone, or when the sum does not fit in a 64-bit number.
    /// </summary>
    /// <param name="gone">The gone listings: the market slot and the quantity gone from it.</param>
    /// <param name="prices">The stored unit price per slot, or null.</param>
    /// <returns>The gross, or null.</returns>
    public static long? Gross(IEnumerable<(uint Slot, int Quantity)> gone, IReadOnlyDictionary<uint, long>? prices)
    {
        if (prices is null)
        {
            return null;
        }

        Int128 sum = 0;
        var any = false;
        foreach (var (slot, quantity) in gone)
        {
            if (!prices.TryGetValue(slot, out var price) || price <= 0)
            {
                return null;
            }

            sum += (Int128)price * quantity;
            any = true;
        }

        return any && sum <= long.MaxValue && sum >= 0 ? (long)sum : null;
    }

    /// <summary>
    /// True when <paramref name="received"/> is a plausible payment for a gross of <paramref name="gross"/>: above zero and at most
    /// the gross plus <see cref="MaxRiseOverListedPercent"/> percent of it, plus one gil of rounding slack per unit sold.
    /// </summary>
    /// <param name="gross">The gone listings' gross.</param>
    /// <param name="quantity">The total quantity gone (the rounding slack).</param>
    /// <param name="received">The retainer's gil rise.</param>
    /// <returns>Whether the rise fits.</returns>
    public static bool Fits(long gross, int quantity, long received)
    {
        Int128 slack = Math.Max(0, quantity);
        var highest = (Int128)gross + (Int128)gross * MaxRiseOverListedPercent / 100 + slack;
        return received > 0 && received <= highest;
    }

    /// <summary>
    /// Keeps only the prices of slots that are listed and whose price is above zero (zero means not read). Null when none is
    /// left.
    /// </summary>
    /// <param name="prices">The prices read, by slot, or null.</param>
    /// <param name="listings">The listings seen.</param>
    /// <returns>The kept prices, or null.</returns>
    public static IReadOnlyDictionary<uint, long>? ForListings(IReadOnlyDictionary<uint, long>? prices, IReadOnlyList<MarketSlot> listings)
    {
        if (prices is null)
        {
            return null;
        }

        var kept = new Dictionary<uint, long>();
        foreach (var listing in listings)
        {
            if (prices.TryGetValue(listing.Slot, out var price) && price > 0)
            {
                kept[listing.Slot] = price;
            }
        }

        return kept.Count > 0 ? kept : null;
    }
}
