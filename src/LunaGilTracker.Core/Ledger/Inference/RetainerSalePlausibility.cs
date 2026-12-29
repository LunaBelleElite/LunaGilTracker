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
    /// True when <paramref name="received"/> is what the gone listings would pay out after market tax at their listed prices:
    /// between 95 and 97 percent of the gross, with one gil of slack per unit, and never more than the gross.
    /// </summary>
    /// <param name="gross">The gone listings' gross.</param>
    /// <param name="quantity">The total quantity gone (the rounding slack).</param>
    /// <param name="received">The retainer's gil rise.</param>
    /// <returns>Whether the rise is exactly those listings' payment, as far as it can be told.</returns>
    public static bool FitsAfterTax(long gross, int quantity, long received)
    {
        Int128 slack = Math.Max(0, quantity);
        var lowest = ((Int128)gross * 95 / 100) - slack;
        var highest = (((Int128)gross * 97) + 99) / 100 + slack;
        return received > 0 && received >= lowest && received <= highest && received <= gross;
    }

    /// <summary>
    /// Which announced sales of other items are inside a payment that is not what the gone listings pay out: the one, or else all
    /// of them together, without which it is (<see cref="FitsAfterTax"/>). None when the payment fits as it is, or when that does
    /// not settle it: then nothing says whose the gil is (OI-225, 2026-12-28).
    /// </summary>
    /// <param name="gross">The gone listings' gross.</param>
    /// <param name="quantity">The total quantity gone (the rounding slack).</param>
    /// <param name="received">The retainer's gil rise.</param>
    /// <param name="announced">What each announced sale paid, each above zero.</param>
    /// <returns>The indexes of the sales inside it; empty when there are none.</returns>
    public static IReadOnlyList<int> Inside(long gross, int quantity, long received, IReadOnlyList<long> announced)
    {
        if (announced.Count == 0 || FitsAfterTax(gross, quantity, received))
        {
            return Array.Empty<int>();
        }

        var all = Enumerable.Range(0, announced.Count).ToList();
        foreach (var i in all)
        {
            if (FitsAfterTax(gross, quantity, Views.Saturating.Sub(received, announced[i])))
            {
                return new[] { i };
            }
        }

        return FitsAfterTax(gross, quantity, Views.Saturating.Sub(received, Views.Saturating.Sum(announced))) ? all : Array.Empty<int>();
    }

    /// <summary>
    /// Shares a payment out in proportion to each part's gross. The shares add up to the payment exactly, and no share is above
    /// its own gross when the payment is not above the total.
    /// </summary>
    /// <param name="grosses">Each part's gross, above zero.</param>
    /// <param name="received">The payment, zero or above.</param>
    /// <returns>One share per part, in the same order.</returns>
    public static IReadOnlyList<long> Shares(IReadOnlyList<long> grosses, long received)
    {
        // Each share is rounded down; the few gil left over go to the parts that lost the most by the rounding.
        var total = grosses.Aggregate((Int128)0, (sum, g) => sum + g);
        var shares = grosses.Select(g => (long)((Int128)g * received / total)).ToArray();
        var left = (int)(received - shares.Aggregate((Int128)0, (sum, s) => sum + s));
        foreach (var i in Enumerable.Range(0, shares.Length).OrderByDescending(i => (Int128)grosses[i] * received % total).ThenBy(i => i).Take(left))
        {
            shares[i]++;
        }

        return shares;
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
