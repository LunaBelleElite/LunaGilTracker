namespace LunaGilTracker.Core.Theme;

/// <summary>The stored theme choice: a preset plus per-slot colour overrides. Plain and mutable so the host's loader can fill it.</summary>
public sealed class ThemeSettings
{
    /// <summary>The id of the preset the look starts from.</summary>
    public string PresetId { get; set; } = ThemePresets.DefaultId;

    /// <summary>Colours that replace the preset's, keyed by slot name, each a packed 0xAABBGGRR value.</summary>
    public Dictionary<string, uint> Overrides { get; set; } = new();

    /// <summary>A fresh default each time (the host loader populates existing objects, so this must never be shared).</summary>
    public static ThemeSettings Default => new();
}
