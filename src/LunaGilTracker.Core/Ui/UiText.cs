using System.Globalization;
using LunaGilTracker.Core.CheckIn;
using LunaGilTracker.Core.History;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Ui;

/// <summary>Every piece of user-facing wording the windows show, as pure functions so the exact strings can be tested.</summary>
public static class UiText
{
    /// <summary>The small marker on a row whose last check failed.</summary>
    public const string LastCheckFailedMarker = "last check failed";

    /// <summary>Shown instead of the progress line while a running past-sales download stops so a check can start (1.11.0.0).</summary>
    public const string PastSalesPausingForCheckText = "Pausing past sales so the check can start.";

    private const string Dash = "-";
    private const string JustNow = "just now";

    /// <summary>Formats a data age: "just now" under a minute, "45 min", "3 h", "2 d". Null is a dash; a negative age counts as zero.</summary>
    /// <param name="age">The age, or null when unknown.</param>
    /// <returns>The text.</returns>
    public static string AgeText(TimeSpan? age)
    {
        if (age is null)
        {
            return Dash;
        }

        var a = age.Value;
        if (a < TimeSpan.FromMinutes(1))
        {
            return JustNow;
        }

        if (a < TimeSpan.FromHours(1))
        {
            return Num((int)a.TotalMinutes) + " min";
        }

        if (a < TimeSpan.FromDays(1))
        {
            return Num((int)a.TotalHours) + " h";
        }

        return Num((int)a.TotalDays) + " d";
    }

    /// <summary>Like <see cref="AgeText"/> but reads "3 h ago"; null reads "never".</summary>
    /// <param name="age">The age, or null when it never happened.</param>
    /// <returns>The text.</returns>
    public static string AgoText(TimeSpan? age)
    {
        if (age is null)
        {
            return "never";
        }

        var t = AgeText(age);
        return t == JustNow ? t : t + " ago";
    }

    /// <summary>Formats gil with thousands separators; null is a dash.</summary>
    /// <param name="value">The amount, or null.</param>
    /// <returns>The text.</returns>
    public static string GilText(long? value)
        => value is null ? Dash : value.Value.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>The Last sale column.</summary>
    /// <param name="price">The unit price, or null.</param>
    /// <param name="at">When it sold, or null when unknown.</param>
    /// <param name="now">Now.</param>
    /// <returns>The text.</returns>
    public static string LastSaleText(long? price, DateTimeOffset? at, DateTimeOffset now)
        => price is null || at is null ? GilText(price) : GilText(price) + " (" + AgoText(now - at.Value) + ")";

    /// <summary>The Sales/day column.</summary>
    /// <param name="rate">Sales per day, or null.</param>
    /// <returns>The text.</returns>
    public static string SalesPerDayText(double? rate)
        => rate is null ? Dash : rate.Value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string AgeWords(TimeSpan? age)
    {
        var a = age ?? TimeSpan.Zero;
        var (count, unit) = a < TimeSpan.FromHours(1) ? ((int)a.TotalMinutes, "minute")
            : a < TimeSpan.FromDays(2) ? ((int)a.TotalHours, "hour")
            : ((int)a.TotalDays, "day");
        return Num(count) + " " + unit + (count == 1 ? string.Empty : "s");
    }

    /// <summary>The full sentence for one reason a flag fired.</summary>
    /// <param name="flag">The flag.</param>
    /// <param name="reason">Which of its reasons to word.</param>
    /// <param name="nameQuality">Append ", NQ" or ", HQ" (for an entry watching either quality).</param>
    /// <returns>The text.</returns>
    public static string ReasonText(SaleFlag flag, FlagReason reason, bool nameQuality = false)
    {
        var text = reason switch
        {
            FlagReason.AtOrBelowTarget =>
                "At or below your target (now " + GilText(flag.CurrentLowest) + ", target " + GilText(flag.TargetPrice) + ")",
            FlagReason.BelowTypical =>
                Num((int)Math.Round((flag.PercentBelowTypical ?? 0) * 100, MidpointRounding.AwayFromZero))
                + "% below its typical price of " + GilText(flag.TypicalPrice)
                + ", from " + Num(flag.TypicalDaysUsed) + (flag.TypicalDaysUsed == 1 ? " day" : " days"),
            _ => string.Empty,
        };
        if (text.Length == 0)
        {
            return text;
        }

        return (nameQuality ? text + ", " + (flag.Key.Quality == Quality.Hq ? "HQ" : "NQ") : text) + ".";
    }

    /// <summary>The short form of a reason for the Flag column.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The text.</returns>
    public static string ShortReasonText(FlagReason reason) => reason switch
    {
        FlagReason.AtOrBelowTarget => "target",
        FlagReason.BelowTypical => "below typical",
        _ => string.Empty,
    };

    /// <summary>The Flag column text: "On sale: target, below typical", or empty when there are no reasons.</summary>
    /// <param name="reasons">The reasons.</param>
    /// <returns>The text.</returns>
    public static string FlagText(IEnumerable<FlagReason> reasons)
    {
        var shorts = reasons.Select(ShortReasonText).ToList();
        return shorts.Count == 0 ? string.Empty : "On sale: " + string.Join(", ", shorts);
    }

    /// <summary>The wording of a caveat.</summary>
    /// <param name="note">The note.</param>
    /// <returns>The text.</returns>
    public static string NoteText(FlagNote note) => note.Kind switch
    {
        FlagNoteKind.ThinSales =>
            "Sells about " + (note.SalesPerDay ?? 0).ToString("0.#", CultureInfo.InvariantCulture)
            + " a day, so a low price may not mean much.",
        FlagNoteKind.Stale => "Price data is " + AgeWords(note.Age) + " old.",
        FlagNoteKind.NotEnoughHistory =>
            "Not enough history (" + Num(note.DaysFound ?? 0) + " of " + Num(note.DaysRequired ?? 0) + " days).",
        FlagNoteKind.InGamePriceOnly => "Price seen in game on " + note.WorldName + " only.",
        _ => string.Empty,
    };

    /// <summary>The tooltip on a missing typical price.</summary>
    /// <param name="daysFound">Days that had a value.</param>
    /// <param name="daysRequired">Days needed.</param>
    /// <returns>The text.</returns>
    public static string TypicalTooltip(int daysFound, int daysRequired)
        => "Needs " + Num(daysRequired) + (daysRequired == 1 ? " day" : " days") + " of history; has " + Num(daysFound) + ".";

    /// <summary>
    /// The Current lowest column: the price, with "(in game, world)" when it came from a capture or the holder of the reach lowest
    /// ("1,399 (Leviathan)") otherwise, and the quality first in
    /// those brackets when one is given.
    /// </summary>
    /// <param name="price">The price, or null.</param>
    /// <param name="inGame">True when the price came from an in-game capture.</param>
    /// <param name="world">The world the capture was seen on.</param>
    /// <param name="quality">The price's quality, to label an NQ/HQ row; null for no label.</param>
    /// <param name="holder">The world holding the reach lowest (since 1.11.0.0), shown after the quality; ignored for an in-game price, which names its own world; null or blank for none.</param>
    /// <returns>The text.</returns>
    public static string CurrentText(long? price, bool inGame, string? world, Quality? quality = null, string? holder = null)
    {
        if (price is null)
        {
            return Dash;
        }

        var notes = new List<string>();
        if (quality is { } q)
        {
            notes.Add(QualityText(q));
        }

        if (inGame)
        {
            notes.Add("in game, " + world);
        }
        else if (!string.IsNullOrWhiteSpace(holder))
        {
            notes.Add(holder.Trim());
        }

        return notes.Count == 0 ? GilText(price) : GilText(price) + " (" + string.Join(", ", notes) + ")";
    }

    /// <summary>The history window's "captured" line. An NQ/HQ entry names the price, so it can be matched to the list.</summary>
    /// <param name="quality">The entry's quality.</param>
    /// <param name="latest">The price the list shows for the entry.</param>
    /// <param name="now">Now.</param>
    /// <returns>The text.</returns>
    public static string CapturedLine(WatchQuality quality, LatestPrice latest, DateTimeOffset now)
    {
        var lead = quality == WatchQuality.Either
            ? "Price in the list, " + GilText(latest.MinListing) + " (" + QualityText(latest.Key.Quality) + "), captured "
            : "Newest stored price captured ";
        return lead + AgoText(now - latest.CapturedAt);
    }

    private static string QualityText(Quality quality) => quality == Quality.Hq ? "HQ" : "NQ";

    /// <summary>The line above the table.</summary>
    /// <param name="itemsToCheck">Items that would be fetched.</param>
    /// <param name="requests">Requests that would be sent.</param>
    /// <param name="checkedInLastHour">Items skipped because they are fresh.</param>
    /// <returns>The text, for example "12 items to check (1 request), 40 checked in the last 15 minutes".</returns>
    public static string SummaryLine(int itemsToCheck, int requests, int checkedInLastHour)
        => Num(itemsToCheck) + (itemsToCheck == 1 ? " item" : " items") + " to check ("
           + Num(requests) + (requests == 1 ? " request" : " requests") + "), "
           + Num(checkedInLastHour) + " checked in the last 15 minutes";

    /// <summary>The summary line for a plan (the forced plan gives the forced count).</summary>
    /// <param name="plan">The plan.</param>
    /// <returns>The text.</returns>
    public static string SummaryLine(CheckPlan plan)
        => SummaryLine(plan.ToFetch.Sum(f => f.ItemIds.Count), plan.RequestCount, plan.Fresh.Count);

    /// <summary>Why a fetch failed, in words.</summary>
    /// <param name="kind">The failure kind.</param>
    /// <param name="httpStatus">The HTTP status for a refusal, if known.</param>
    /// <returns>The text.</returns>
    public static string FailureReason(FetchFailureKind kind, int? httpStatus = null) => kind switch
    {
        FetchFailureKind.Busy => "Market data busy, try again in a minute",
        FetchFailureKind.Timeout => "No answer when asking for market data",
        FetchFailureKind.Refused => httpStatus is null
            ? "The market data request was refused"
            : "The market data request was refused (error " + Num(httpStatus.Value) + ")",
        FetchFailureKind.NoData => "No market data for it",
        FetchFailureKind.Format => "The market data reply could not be read",
        FetchFailureKind.Cancelled => "Cancelled",
        _ => string.Empty,
    };

    /// <summary>The result line of a cancelled check, for example "Cancelled. Checked 12 of 40 items; what was already fetched was kept.".</summary>
    /// <param name="done">Items checked before the cancel.</param>
    /// <param name="total">Items asked for.</param>
    /// <returns>The text.</returns>
    // 2026-12-15 (1.11.0.0): was "Cancelled. Checked 12 of 40." Each chunk is written as it arrives (CheckInService), so what was fetched is kept.
    public static string CancelledLine(int done, int total)
        => "Cancelled. Checked " + Num(done) + " of " + Num(total) + " items; what was already fetched was kept.";

    /// <summary>The check-in result line, for example "Checked 38 of 40. 2 failed (Market data busy, try again in a minute).".</summary>
    /// <param name="result">What the fetch returned.</param>
    /// <param name="totalItems">How many items were asked for.</param>
    /// <param name="httpStatus">The HTTP status behind a refusal, if known.</param>
    /// <returns>The text.</returns>
    public static string CheckResultLine(FetchResult result, int totalItems, int? httpStatus = null)
    {
        if (result.Failure == FetchFailureKind.Cancelled)
        {
            var done = result.Snapshots.Select(s => (s.Key.Scope, s.Key.ItemId)).Distinct().Count();
            return CancelledLine(done, totalItems);
        }

        var failed = result.FailedItemIds.Count;
        var head = "Checked " + Num(Math.Max(0, totalItems - failed)) + " of " + Num(totalItems) + ".";
        if (failed == 0)
        {
            return head;
        }

        var why = FailureReason(result.Failure ?? FetchFailureKind.NoData, httpStatus);
        return head + " " + Num(failed) + " failed (" + why + ").";
    }

    // ---- v0.3 (design-v0.3 D2, D6, D7, D8) ----

    /// <summary>Shown when the market data service stayed busy and the rest of a check was not sent.</summary>
    // 2026-12-15 (1.11.0.0): was "... stopped early. Listings and past sales were not sent. Press Check again ..." (past sales leave the check).
    public const string BusyStopText = "The market data service is busy, so the check stopped early. Some listings were not sent. Press Check again in 15 minutes to include them.";

    /// <summary>Shown while a cross-world entry waits for the list of data centers.</summary>
    // 2026-12-15 (1.11.0.0): was "Other worlds can be included when you check again in 15 minutes." (the first check now re-plans once the list arrives).
    public const string OtherWorldsLaterText = "Other worlds are added during the check, as long as the total stays within your limit.";

    /// <summary>Shown when no world the player can reach matched a market data service data center.</summary>
    public const string UnmatchedWorldsText = "Couldn't match your worlds to the market data service's data centers.";

    /// <summary>When items skipped as recently checked can be checked again.</summary>
    /// <param name="fresh">The skipped pairs.</param>
    /// <returns>The sentence, empty when nothing was skipped.</returns>
    public static string RecheckWhenText(IReadOnlyList<FreshItem> fresh)
    {
        if (fresh.Count == 0)
        {
            return string.Empty;
        }

        return "Skipped items can be checked again " + WaitText(fresh) + ".";
    }

    /// <summary>What to say about items skipped as recently checked.</summary>
    /// <param name="fresh">The skipped pairs.</param>
    /// <param name="nothingSent">True when the check asked for nothing at all.</param>
    /// <param name="countAlreadySaid">True when the result line already gives the number skipped.</param>
    /// <returns>The sentences, empty when nothing was skipped.</returns>
    public static string SkippedText(IReadOnlyList<FreshItem> fresh, bool nothingSent, bool countAlreadySaid)
    {
        var n = fresh.Select(f => f.ItemId).Distinct().Count();
        if (n == 0)
        {
            return string.Empty;
        }

        if (!nothingSent && countAlreadySaid)
        {
            return RecheckWhenText(fresh);
        }

        var why = nothingSent
            ? "Nothing was sent: " + (n == 1 ? "this item was" : "all " + Num(n) + " items were") + " checked less than 15 minutes ago."
            : Counted(n, "item was", "items were") + " checked in the last 15 minutes and " + (n == 1 ? "was" : "were") + " skipped.";
        return why + (n == 1 ? " It" : " They") + " can be checked again " + WaitText(fresh) + ".";
    }

    // "in 7 min" or "in 7 to 12 min": what is left of each wait, rounded up so it never promises too early.
    private static string WaitText(IReadOnlyList<FreshItem> fresh)
    {
        var minutes = fresh.Select(f => Math.Max(1, (int)Math.Ceiling((Cache.CacheEvaluator.CacheWindow - f.Age).TotalMinutes))).ToList();
        return minutes.Min() == minutes.Max()
            ? "in " + Num(minutes.Min()) + " min"
            : "in " + Num(minutes.Min()) + " to " + Num(minutes.Max()) + " min";
    }

    /// <summary>The label of the button that cancels an over-ceiling confirmation.</summary>
    public const string OverCeilingCancelLabel = "Cancel";

    /// <summary>The result-line sentence shown when the data-center list arrived during a check but including other worlds would have gone over the request limit.</summary>
    public const string CrossWorldDeferredText = "Other worlds were left out: including them would go over your request limit. Press Check again in 15 minutes to include them.";

    /// <summary>
    /// The limiter summary line with its breakdown, for example
    /// "20 items to check: 148 requests (1 price, 7 listings, 140 past sales). 12 checked in the last 15 minutes.".
    /// Zero parts are left out of the brackets; with none left the brackets go too. The "checked in the last 15 minutes"
    /// sentence is left out when that count is 0. The optional <c>dataCenterListRequests</c> part comes after the price part.
    /// </summary>
    /// <param name="items">Items to check.</param>
    /// <param name="requests">Planned requests.</param>
    /// <param name="priceRequests">Price requests.</param>
    /// <param name="listingRequests">Listings requests.</param>
    /// <param name="pastSalesRequests">Past-sales requests.</param>
    /// <param name="checkedInLastHour">Items skipped as fresh.</param>
    /// <param name="dataCenterListRequests">The data-center list request, 0 or 1 (a part of the total like the others); default 0.</param>
    /// <returns>The text.</returns>
    public static string BackfillSummaryLine(int items, int requests, int priceRequests, int listingRequests, int pastSalesRequests, int checkedInLastHour, int dataCenterListRequests = 0)
    {
        var parts = BreakdownParts(priceRequests, dataCenterListRequests, listingRequests, pastSalesRequests);

        // Review R11 (2026-12-11): the "N checked in the last 15 minutes." sentence is left out when N is 0 (before: always
        // written, "0 checked in the last 15 minutes."), and the data-center list is a part of its own, so the parts add up.
        var breakdown = parts.Count == 0 ? string.Empty : " (" + string.Join(", ", parts) + ")";
        var line = Counted(items, "item", "items") + " to check: " + Counted(requests, "request", "requests") + breakdown + ".";
        return checkedInLastHour > 0 ? line + " " + Num(checkedInLastHour) + " checked in the last 15 minutes." : line;
    }

    // The parts of a request breakdown, in the order prices, data-center list, listings, past sales; zero parts are left out.
    private static List<string> BreakdownParts(int prices, int dataCenterLists, int listings, int pastSales)
    {
        var parts = new List<string>();
        if (prices > 0)
        {
            parts.Add(Counted(prices, "price", "prices"));
        }

        if (dataCenterLists > 0)
        {
            parts.Add(Counted(dataCenterLists, "data-center list", "data-center lists"));
        }

        if (listings > 0)
        {
            parts.Add(Counted(listings, "listing", "listings"));
        }

        if (pastSales > 0)
        {
            parts.Add(Counted(pastSales, "past sale", "past sales"));
        }

        return parts;
    }

    /// <summary>The over-ceiling confirmation sentence.</summary>
    /// <param name="requests">Planned requests.</param>
    /// <param name="ceiling">The limit.</param>
    /// <returns>The text.</returns>
    public static string OverCeilingText(int requests, int ceiling)
        => "This check needs " + Counted(requests, "request", "requests") + " to the market data service, more than your limit of "
           + Num(ceiling) + ". It will send no more than " + Num(requests) + ". Send them anyway?";

    /// <summary>The label of the button that sends an over-ceiling check, for example "Send 348 requests".</summary>
    /// <param name="requests">Planned requests.</param>
    /// <returns>The text.</returns>
    public static string OverCeilingSendLabel(int requests) => "Send " + Counted(requests, "request", "requests");

    /// <summary>
    /// The progress line over the whole plan, for example "Request 45 of 148: past sales, item 3 of 20, data center 5 of 7.".
    /// The item and data-center parts appear only when both of their numbers are given.
    /// </summary>
    /// <param name="phase">The phase.</param>
    /// <param name="completed">Requests completed.</param>
    /// <param name="total">Requests planned.</param>
    /// <param name="itemIndex">Item number, or null.</param>
    /// <param name="itemCount">Items, or null.</param>
    /// <param name="dataCenterIndex">Data center number, or null.</param>
    /// <param name="dataCenterCount">Data centers, or null.</param>
    /// <returns>The text.</returns>
    public static string BackfillProgressLine(RequestPhase phase, int completed, int total,
        int? itemIndex = null, int? itemCount = null, int? dataCenterIndex = null, int? dataCenterCount = null)
    {
        var parts = new List<string>
        {
            phase switch
            {
                RequestPhase.Prices => "prices",
                RequestPhase.DataCenterList => "data-center list",
                RequestPhase.Listings => "listings",
                RequestPhase.PastSales => "past sales",
                _ => string.Empty,
            },
        };
        if (itemIndex is { } i && itemCount is { } n)
        {
            parts.Add("item " + Num(i) + " of " + Num(n));
        }

        if (dataCenterIndex is { } d && dataCenterCount is { } c)
        {
            parts.Add("data center " + Num(d) + " of " + Num(c));
        }

        return "Request " + Num(completed) + " of " + Num(total) + ": " + string.Join(", ", parts) + ".";
    }

    /// <summary>
    /// The v0.3 result line, for example "Checked 20 items: 148 requests sent, 2 larger retries. Past sales for 19 items
    /// (1 failed: market data busy). 12 were checked in the last 15 minutes.". Zero larger retries, an empty past-sales part
    /// (nothing written and nothing failed) and zero fresh items are left out.
    /// </summary>
    /// <param name="items">Items checked.</param>
    /// <param name="requestsSent">Requests sent.</param>
    /// <param name="largerRetries">Retry-larger requests sent.</param>
    /// <param name="pastSalesItems">Items whose past sales were written.</param>
    /// <param name="pastSalesFailed">Items whose past sales failed.</param>
    /// <param name="failure">The failure kind to name, or null to name none.</param>
    /// <param name="checkedInLastHour">Items skipped as fresh.</param>
    /// <param name="priceRequests">Price requests sent, for the breakdown.</param>
    /// <param name="dataCenterListRequests">Data-center list requests sent, for the breakdown.</param>
    /// <param name="listingRequests">Listings requests sent, for the breakdown.</param>
    /// <param name="historyRequests">Past-sales requests sent, for the breakdown (left out when 0).</param>
    /// <returns>The text.</returns>
    public static string BackfillResultLine(int items, int requestsSent, int largerRetries, int pastSalesItems,
        int pastSalesFailed, FetchFailureKind? failure, int checkedInLastHour,
        int priceRequests = 0, int dataCenterListRequests = 0, int listingRequests = 0, int historyRequests = 0)
    {
        var text = "Checked " + Counted(items, "item", "items") + ": " + Num(requestsSent) + (requestsSent == 1 ? " request sent" : " requests sent");
        // 2026-12-15 (1.11.0.0): the same breakdown the idle summary line has; the past-sales part only when some were sent.
        var breakdown = BreakdownParts(priceRequests, dataCenterListRequests, listingRequests, historyRequests);
        if (breakdown.Count > 0)
        {
            text += " (" + string.Join(", ", breakdown) + ")";
        }

        if (largerRetries > 0)
        {
            text += ", " + Counted(largerRetries, "larger retry", "larger retries");
        }

        text += ".";
        if (pastSalesItems > 0 || pastSalesFailed > 0)
        {
            text += " Past sales for " + Counted(pastSalesItems, "item", "items");
            if (pastSalesFailed > 0)
            {
                text += " (" + Num(pastSalesFailed) + " failed" + (failure is { } k ? ": " + ShortFailureReason(k) : string.Empty) + ")";
            }

            text += ".";
        }

        if (checkedInLastHour > 0)
        {
            text += " " + Num(checkedInLastHour) + (checkedInLastHour == 1 ? " was" : " were") + " checked in the last 15 minutes.";
        }

        return text;
    }

    /// <summary>The short form of a failure reason, for inside a sentence ("market data busy").</summary>
    /// <param name="kind">The failure kind.</param>
    /// <returns>The text.</returns>
    public static string ShortFailureReason(FetchFailureKind kind) => kind switch
    {
        FetchFailureKind.Busy => "market data busy",
        FetchFailureKind.Timeout => "no answer when asking for market data",
        FetchFailureKind.Refused => "the market data request was refused",
        FetchFailureKind.NoData => "no market data",
        FetchFailureKind.Format => "unreadable reply",
        FetchFailureKind.Cancelled => "cancelled",
        _ => string.Empty,
    };

    /// <summary>The row note when some data centers failed, for example "Past sales: 2 of 7 data centers failed".</summary>
    /// <param name="failed">Data centers that failed.</param>
    /// <param name="total">Data centers asked.</param>
    /// <returns>The text.</returns>
    public static string PastSalesFailedNote(int failed, int total)
        => "Past sales: " + Num(failed) + " of " + Num(total) + (total == 1 ? " data center" : " data centers") + " failed";

    /// <summary>
    /// The tooltip for the failed-note: the reason in plain words that say "market data" and never name the service (sweep F7,
    /// 2026-12-12; before, it reused the <see cref="FailureReason"/> wording, which does).
    /// </summary>
    /// <param name="kind">The failure kind.</param>
    /// <param name="httpStatus">The status for a refusal.</param>
    /// <returns>The text.</returns>
    public static string PastSalesFailedTooltip(FetchFailureKind kind, int? httpStatus = null) => kind switch
    {
        FetchFailureKind.Busy => "Market data busy, try again in a minute.",
        FetchFailureKind.Timeout => "No answer when asking for market data.",
        FetchFailureKind.Refused => httpStatus is null
            ? "The market data request was refused."
            : "The market data request was refused (error " + Num(httpStatus.Value) + ").",
        FetchFailureKind.NoData => "No market data for it.",
        FetchFailureKind.Format => "The market data reply could not be read.",
        FetchFailureKind.Cancelled => "Cancelled.",
        _ => string.Empty,
    };

    /// <summary>
    /// The row note when past sales were cut off before the window's start, for example "Past sales on Chaos cover only the last
    /// 41 days (the plugin's past-sales limit)". The cut-off is the plugin's own (the largest entry count, the larger-retry
    /// count and the request budget), so the note names no service (sweep F7, 2026-12-12).
    /// </summary>
    /// <param name="dataCenter">The data center.</param>
    /// <param name="days">Days covered.</param>
    /// <returns>The text.</returns>
    public static string PastSalesTruncatedNote(string dataCenter, int days)
        => "Past sales on " + dataCenter + " cover only the last " + (days == 1 ? "day" : Num(days) + " days") + " (the plugin's past-sales limit)";

    /// <summary>The coverage column text: "30 days" (the window the plugin fetches), or "since 2026-10-02" when less than the window is covered.</summary>
    /// <param name="days">Days in the window.</param>
    /// <param name="coveredFrom">First covered day when less than the window, or null.</param>
    /// <returns>The text.</returns>
    public static string CoverageText(int days, DateOnly? coveredFrom)
        => coveredFrom is { } from
            ? "since " + from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : Counted(days, "day", "days");

    /// <summary>
    /// The main window's muted line while the background past-sales run is going (2026-12-15, 1.11.0.0), for example
    /// "Past sales: item 3 of 10, data center 2 of 4.". It never says "request" or "check": past sales are not part of a check.
    /// </summary>
    /// <param name="progress">Where the run is.</param>
    /// <returns>The text.</returns>
    public static string PastSalesProgressLine(PastSalesProgress progress) => progress.Phase switch
    {
        PastSalesPhase.Fetching when progress.ItemCount > 0 && progress.DataCenterCount > 0 =>
            "Past sales: item " + Num(progress.ItemIndex) + " of " + Num(progress.ItemCount)
            + ", data center " + Num(progress.DataCenterIndex) + " of " + Num(progress.DataCenterCount) + ".",
        PastSalesPhase.Pausing when progress.ItemCount > 0 =>
            "Past sales: waiting before item " + Num(progress.ItemIndex) + " of " + Num(progress.ItemCount) + ".",
        PastSalesPhase.Done => "Past sales: finishing up.",
        _ => "Past sales: getting ready.",
    };

    /// <summary>
    /// The short result the main window shows after a background past-sales run, until the next check starts; empty when there is
    /// nothing to say (nothing was due, the run made way for a check, or it was a one-item run).
    /// </summary>
    /// <param name="result">What the run did.</param>
    /// <returns>The text, or empty.</returns>
    public static string PastSalesDoneLine(PastSalesResult result)
    {
        if (result.Mode != PastSalesMode.Background)
        {
            return string.Empty;
        }

        switch (result.Outcome)
        {
            case PastSalesOutcome.StoppedBusy:
                return "Past sales paused: the market data service is busy. They carry on after the next check.";
            case PastSalesOutcome.Cancelled when !result.Paused:
                return "Past sales stopped. They carry on after the next check.";
            case PastSalesOutcome.Completed:
                var failed = result.Failures.Count;
                if (result.ItemsWritten.Count > 0)
                {
                    var saved = "Past sales saved for " + Counted(result.ItemsWritten.Count, "item", "items") + ".";
                    return failed == 0
                        ? saved
                        : saved + " " + Counted(failed, "data center", "data centers") + " failed and will be tried again later.";
                }

                return failed == 0
                    ? string.Empty
                    : "Past sales: " + Counted(failed, "data center", "data centers") + " failed (" + ShortFailureReason(result.Failures[0].Kind)
                      + "). " + (failed == 1 ? "It" : "They") + " will be tried again later.";
            default:
                return string.Empty;
        }
    }

    /// <summary>
    /// The line under the item name in the history window (1.12.0.0): how many worlds the past sales cover, for example
    /// "Past sales across 5 worlds (3 with data stored).", or "Past sales for Cerberus only." when no reach was known.
    /// </summary>
    /// <param name="days">What was read.</param>
    /// <returns>The text, or null when no world was read (an entry that does not watch one world).</returns>
    public static string? PastSalesReachLine(PastSaleDays days)
    {
        if (days.OwnWorldOnly is { } own)
        {
            return "Past sales for " + own + " only.";
        }

        return days.WorldsInReach == 0
            ? null
            : "Past sales across " + Counted(days.WorldsInReach, "world", "worlds") + " (" + Num(days.WorldsWithData) + " with data stored).";
    }

    /// <summary>
    /// The note above the history window's past sales (1.12.0.0) when the entry's own world could not be read but other worlds of the reach
    /// gave rows, for example "The stored past sales of Cerberus could not be read.". With no rows at all the empty text says it instead.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="days">What was read, or null.</param>
    /// <returns>The note, or null when the own world was read or there are no rows.</returns>
    public static string? PastSalesUnreadNote(WatchEntry entry, PastSaleDays? days) =>
        days is { Rows.Count: > 0 } && days.FileStatus != HistoryReadStatus.Ok
            ? "The stored past sales of " + entry.Scope.Name.Trim() + " could not be read."
            : null;

    /// <summary>What the history window shows until the first read of the reach's past sales has finished (1.12.0.0).</summary>
    public const string PastSalesReadingLine = "Reading the stored past sales.";

    /// <summary>The history window's line while its one-item past-sales fetch is going, for example "Fetching past sales: data center 2 of 4.".</summary>
    /// <param name="progress">Where the run is.</param>
    /// <returns>The text.</returns>
    public static string PastSalesOneItemProgressLine(PastSalesProgress progress) =>
        progress.Phase == PastSalesPhase.Fetching && progress.DataCenterCount > 0
            ? "Fetching past sales: data center " + Num(progress.DataCenterIndex) + " of " + Num(progress.DataCenterCount) + "."
            : "Fetching past sales: getting ready.";

    /// <summary>The history window's line when its one-item past-sales fetch ended.</summary>
    /// <param name="result">What the run did.</param>
    /// <param name="today">The current UTC day, for the "cover only the last N days" note; null uses today.</param>
    /// <returns>The text.</returns>
    public static string PastSalesOneItemResultLine(PastSalesResult result, DateOnly? today = null)
    {
        switch (result.Outcome)
        {
            case PastSalesOutcome.StoppedBusy:
                return "The market data service is busy, try later.";
            case PastSalesOutcome.DataCenterListFailed:
                return "Could not get the data-center list.";
            case PastSalesOutcome.Cancelled:
                return result.Paused ? "Stopped to make way for a check. Press Fetch past sales again afterwards." : "Cancelled.";
            case PastSalesOutcome.ReachUnknown:
                return "There are no worlds in your reach to ask yet.";
            case PastSalesOutcome.AlreadyRunning:
                return "Past sales are already being fetched.";
            case PastSalesOutcome.Unavailable:
            case PastSalesOutcome.Disabled:
                return "Past sales cannot be saved right now.";
        }

        var day = today ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var asked = result.PairsAttempted.Count;
        var failed = result.Failures.Count;
        string text;
        if (failed == 0)
        {
            text = "Past sales saved.";
        }
        else if (failed >= asked)
        {
            text = "Past sales could not be fetched. " + PastSalesFailedTooltip(result.Failures[0].Kind);
        }
        else
        {
            text = "Past sales saved for " + Num(asked - failed) + " of " + Counted(asked, "data center", "data centers") + ". "
                + PastSalesFailedTooltip(result.Failures[0].Kind);
        }

        foreach (var (pair, from) in result.Truncations)
        {
            text += " " + PastSalesTruncatedNote(pair.Scope.Name, Math.Max(1, day.DayNumber - from.DayNumber + 1)) + ".";
        }

        if (result.WriteProblems.Count > 0)
        {
            text += " " + Counted(result.WriteProblems.Count, "write", "writes") + " could not be saved (see the log).";
        }

        return text;
    }

    /// <summary>The note for watch entries left out of a check because their scope has no name, for example "2 entries skipped: scope name missing.".</summary>
    /// <param name="entries">Entries skipped.</param>
    /// <returns>The text.</returns>
    public static string ScopeNameMissingNote(int entries) => Counted(entries, "entry", "entries") + " skipped: scope name missing.";

    private static string Counted(int n, string one, string many) => Num(n) + " " + (n == 1 ? one : many);

    private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
}

/// <summary>The phase of a check named in the progress line.</summary>
public enum RequestPhase
{
    /// <summary>The aggregated price requests.</summary>
    Prices,

    /// <summary>The data-center list.</summary>
    DataCenterList,

    /// <summary>Listings on every world.</summary>
    Listings,

    /// <summary>Past sales.</summary>
    PastSales,
}
