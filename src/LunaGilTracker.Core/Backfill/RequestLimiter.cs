namespace LunaGilTracker.Core.Backfill;

/// <summary>The limiter's answer for one plan.</summary>
public sealed record LimiterVerdict
{
    /// <summary>Planned requests.</summary>
    public int Total { get; init; }

    /// <summary>The user's ceiling.</summary>
    public int Ceiling { get; init; }

    /// <summary>True when the total is above the ceiling.</summary>
    public bool OverCeiling { get; init; }

    /// <summary>True only when over the ceiling; under it, Check simply sends.</summary>
    public bool ConfirmationRequired { get; init; }

    /// <summary>The breakdown, for example "1 price, 7 listings, 140 past sales"; empty when nothing is planned.</summary>
    public string Breakdown { get; init; } = string.Empty;

    /// <summary>The line shown before anything is sent.</summary>
    public string SummaryLine { get; init; } = string.Empty;

    /// <summary>The confirmation question; null when under the ceiling.</summary>
    public string? ConfirmationMessage { get; init; }

    /// <summary>The confirm button label; null when under the ceiling.</summary>
    public string? ConfirmButtonLabel { get; init; }
}

/// <summary>Counts a plan against the request ceiling (design v0.3 D2).</summary>
public static class RequestLimiter
{
    /// <summary>Evaluates a plan: total, breakdown, summary text and the ceiling verdict (a total equal to the ceiling is under it).</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="settings">The settings carrying the ceiling.</param>
    /// <returns>The verdict.</returns>
    public static LimiterVerdict Evaluate(BackfillPlan plan, BackfillSettings settings)
    {
        var total = plan.TotalRequests;
        var ceiling = settings.RequestCeiling;
        var over = total > ceiling;

        var parts = new List<string>();
        AddPart(parts, plan.AggregatedRequests, "price", "prices");
        AddPart(parts, plan.DataCenterListRequests, "data-center list", "data-center lists");
        AddPart(parts, plan.ListingRequests, "listing", "listings");
        AddPart(parts, plan.HistoryRequestCount, "past sale", "past sales");
        var breakdown = string.Join(", ", parts);

        var line = $"{plan.ItemsToCheck} {(plan.ItemsToCheck == 1 ? "item" : "items")} to check: "
            + $"{total} {(total == 1 ? "request" : "requests")}"
            + (breakdown.Length > 0 ? $" ({breakdown})" : string.Empty)
            + ".";
        if (plan.FreshItems > 0)
        {
            line += $" {plan.FreshItems} checked in the last 15 minutes.";
        }

        // OI-86: larger past-sales retries come out of the room left under the limit, so N alone can be too low. Over the
        // limit the budget is the confirmed total, so N is exact there.
        var extra = Math.Min(ceiling - total, 2 * plan.HistoryRequestCount); // at most 2 larger retries per item (UniversalisClient.MaxRetryLarger)
        if (plan.HistoryRequestCount > 0 && extra > 0)
        {
            line += $" Past sales may need up to {extra} more {(extra == 1 ? "request" : "requests")} if a reply is cut short,"
                + $" never more than your limit of {ceiling}.";
        }

        return new LimiterVerdict
        {
            Total = total,
            Ceiling = ceiling,
            OverCeiling = over,
            ConfirmationRequired = over,
            Breakdown = breakdown,
            SummaryLine = line,
            ConfirmationMessage = over
                ? $"This check needs {total} requests to the market data service, more than your limit of {ceiling}. Send them anyway?"
                : null,
            ConfirmButtonLabel = over ? $"Send {total} requests" : null,
        };
    }

    private static void AddPart(List<string> parts, int count, string singular, string plural)
    {
        if (count > 0)
        {
            parts.Add($"{count} {(count == 1 ? singular : plural)}");
        }
    }
}
