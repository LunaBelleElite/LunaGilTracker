namespace LunaGilTracker.Core.Ledger.Balance;

/// <summary>How far back the balance graph looks.</summary>
public enum GilRange
{
    /// <summary>The last 24 hours.</summary>
    Day,

    /// <summary>The last 7 days.</summary>
    Week,

    /// <summary>The last 30 days.</summary>
    Month,

    /// <summary>The last 90 days.</summary>
    ThreeMonths,

    /// <summary>The last 365 days.</summary>
    Year,

    /// <summary>From the earliest entry or snapshot.</summary>
    AllTime,
}
