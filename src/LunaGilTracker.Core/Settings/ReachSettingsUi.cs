using LunaGilTracker.Core.Scope;

namespace LunaGilTracker.Core.Settings;

/// <summary>The wording of the two reach radios in the Check prices window; the window only draws these.</summary>
public static class ReachSettingsUi
{
    /// <summary>Label of the same-region radio.</summary>
    // 2026-12-15 (1.11.0.0): was "My region (cross-world)".
    public const string CrossWorldLabel = "My region";

    /// <summary>Tooltip of the same-region radio.</summary>
    // 2026-12-12 (v0.6.1): was "Worlds you can reach from a main-city aetheryte."
    // 2026-12-15 (1.11.0.0): was "Every world in your home region. You can visit them from a main-city aetheryte." (now says what is searched)
    public const string CrossWorldTip = "Every world in your home region, for every item on the list.";

    /// <summary>Label of the all-data-centers radio.</summary>
    public const string CrossDataCenterLabel = "All data centers";

    /// <summary>Tooltip of the all-data-centers radio.</summary>
    // 2026-12-12 (v0.6.1): was "Your region, the other of North America or Europe, and Materia (Oceania). Needs Data Center Travel."
    // (wrong for a Japan home world, which reaches Materia only, and for an Oceania one, which reaches nothing more).
    // 2026-12-15 (1.11.0.0): was "Your region, plus where Data Center Travel can take you: North America and Europe reach each other and Materia; Japan reaches Materia."
    public const string CrossDataCenterTip = "Every world in your region plus where Data Center Travel reaches, for every item: North America and Europe reach each other and Materia; Japan reaches Materia.";

    /// <summary>The muted line under the two radios; it says what a check searches.</summary>
    public const string SearchLine = "Every check searches every world in the chosen reach.";

    /// <summary>The radio label for a reach kind.</summary>
    /// <param name="kind">The reach kind.</param>
    /// <returns>The label.</returns>
    public static string Label(TravelReachKind kind) => kind == TravelReachKind.CrossWorld ? CrossWorldLabel : CrossDataCenterLabel;
}
