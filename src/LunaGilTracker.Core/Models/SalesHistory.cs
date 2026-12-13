namespace LunaGilTracker.Core.Models;

/// <summary>
/// One sale from a Universalis history response. There is deliberately no buyer field: a buyer name is
/// never read, stored, logged or shown.
/// </summary>
/// <param name="Quality">NQ or HQ.</param>
/// <param name="UnitPrice">Gil per unit.</param>
/// <param name="Quantity">Units sold.</param>
/// <param name="OnMannequin">True when the sale was a mannequin sale.</param>
/// <param name="SoldAt">When the sale happened (UTC).</param>
/// <param name="WorldId">The id of the world the sale happened on.</param>
/// <param name="WorldName">The name of the world the sale happened on.</param>
public sealed record HistorySale(
    Quality Quality,
    long UnitPrice,
    int Quantity,
    bool OnMannequin,
    DateTimeOffset SoldAt,
    uint WorldId,
    string WorldName);

/// <summary>One parsed history response for one item in one scope.</summary>
/// <param name="ItemId">The item id.</param>
/// <param name="ScopeName">The scope name the request used (a data-center or world name).</param>
/// <param name="Sales">The sales in body order. Record equality compares this list by reference.</param>
/// <param name="LastUpload">When the data was last uploaded (UTC), or null when the body had none.</param>
/// <param name="RegularSaleVelocity">Sales per day the service reports, or null when absent (never 0 for absent).</param>
/// <param name="Requested">The entry cap this response was requested with.</param>
/// <param name="Truncated">True when the response reached the cap and its oldest entry is still inside the window.</param>
public sealed record HistoryFetch(
    uint ItemId,
    string ScopeName,
    IReadOnlyList<HistorySale> Sales,
    DateTimeOffset? LastUpload,
    double? RegularSaleVelocity,
    int Requested,
    bool Truncated);

/// <summary>The outcome of one history request, including any larger retries it needed.</summary>
/// <param name="Fetch">The parsed response, or null when the request failed.</param>
/// <param name="RequestsSent">Requests sent for this pair, the larger retries included (a 429 or 5xx retry is not counted again).</param>
/// <param name="RetryLargerSent">How many of <paramref name="RequestsSent"/> were larger retries.</param>
/// <param name="Failure">Why there is no <paramref name="Fetch"/>; null on success.</param>
public sealed record HistoryResult(
    HistoryFetch? Fetch,
    int RequestsSent,
    int RetryLargerSent,
    FetchFailureKind? Failure);

/// <summary>The outcome of the data-center list request.</summary>
/// <param name="DataCenters">The Universalis data centers in body order; empty on failure.</param>
/// <param name="Failure">Why the list is missing; null on success.</param>
public sealed record DataCentersResult(
    IReadOnlyList<Universalis.DataCenterInfo> DataCenters,
    FetchFailureKind? Failure);
