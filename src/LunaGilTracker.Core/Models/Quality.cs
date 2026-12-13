namespace LunaGilTracker.Core.Models;

/// <summary>Item quality. NQ and HQ are separate price series, never mixed.</summary>
public enum Quality : byte
{
    /// <summary>Normal quality.</summary>
    Nq = 0,

    /// <summary>High quality.</summary>
    Hq = 1,
}

/// <summary>Which quality a watch entry cares about.</summary>
public enum WatchQuality : byte
{
    /// <summary>Normal quality only.</summary>
    Nq = 0,

    /// <summary>High quality only.</summary>
    Hq = 1,

    /// <summary>Either quality; both are evaluated.</summary>
    Either = 2,
}
