using LunaGilTracker.Core.Scope;

namespace LunaGilTracker.Core.Settings;

/// <summary>The wording of the two reach radios in the Check prices window; the window only draws these.</summary>
public static class ReachSettingsUi
{
    /// <summary>Label of the same-region radio.</summary>
    public const string CrossWorldLabel = "My region (cross-world)";

    /// <summary>Tooltip of the same-region radio.</summary>
    // 2026-12-12 (v0.6.1): was "Worlds you can reach from a main-city aetheryte."
    public const string CrossWorldTip = "Every world in your home region. You can visit them from a main-city aetheryte.";

    /// <summary>Label of the all-data-centers radio.</summary>
    public const string CrossDataCenterLabel = "All data centers";

    /// <summary>Tooltip of the all-data-centers radio.</summary>
    // 2026-12-12 (v0.6.1): was "Your region, the other of North America or Europe, and Materia (Oceania). Needs Data Center Travel."
    // (wrong for a Japan home world, which reaches Materia only, and for an Oceania one, which reaches nothing more).
    public const string CrossDataCenterTip = "Your region plus the data centers Data Center Travel reaches from yours: North America and Europe reach each other and Materia, Japan reaches Materia.";

    /// <summary>The radio label for a reach kind.</summary>
    /// <param name="kind">The reach kind.</param>
    /// <returns>The label.</returns>
    public static string Label(TravelReachKind kind) => kind == TravelReachKind.CrossWorld ? CrossWorldLabel : CrossDataCenterLabel;
}
