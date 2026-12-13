namespace LunaGilTracker.Core.Ledger.Balance;

/// <summary>Which series the gil graph shows.</summary>
public enum GilViewKind
{
    /// <summary>The gil balance over time.</summary>
    Balance,

    /// <summary>Gil made against gil spent.</summary>
    MadeVsSpent,

    /// <summary>Profit from crafted items sold.</summary>
    CraftedProfit,
}
