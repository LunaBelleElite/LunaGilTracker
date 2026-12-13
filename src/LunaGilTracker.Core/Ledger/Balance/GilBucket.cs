namespace LunaGilTracker.Core.Ledger.Balance;

/// <summary>How wide one point of the balance graph is, aligned to local time.</summary>
public enum GilBucket
{
    /// <summary>One local hour.</summary>
    Hour,

    /// <summary>One local day, from local midnight.</summary>
    Day,

    /// <summary>One local week, from Monday's local midnight.</summary>
    Week,

    /// <summary>One local month, from the first's local midnight.</summary>
    Month,
}
