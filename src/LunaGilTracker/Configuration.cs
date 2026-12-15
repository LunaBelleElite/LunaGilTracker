using Dalamud.Configuration;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Settings;
using LunaPluginsLibrary.Theme;
using ThemeSettings = LunaGilTracker.Core.Theme.ThemeSettings;

namespace LunaGilTracker;

/// <summary>Persisted plugin settings.</summary>
public sealed class Configuration : IPluginConfiguration
{
    /// <summary>Settings schema version.</summary>
    public int Version { get; set; } = CurrentVersion;

    /// <summary>The settings schema version this build writes; a file with a higher one came from a newer build.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The user's tracker settings (rules, retention, scope default, table sort).</summary>
    public TrackerSettings Settings { get; set; } = new();

    /// <summary>The ledger switches and windows (all switches on by default), edited in the settings window's Ledger section.</summary>
    /// <remarks>
    /// Starts as this configuration's own instance: Dalamud's loader populates it in place, so it must never be a shared
    /// object such as a cached default (review3 A1).
    /// </remarks>
    public LedgerSettings Ledger { get; set; } = new();

    /// <summary>The colour theme choice and overrides, edited in the settings window. Starts as this configuration's own instance (the loader populates it in place).</summary>
    public ThemeSettings Theme { get; set; } = new();

    /// <summary>Each character's remembered gil graph choices, keyed by <see cref="GilViewPrefs.KeyFor"/>.</summary>
    public Dictionary<string, GilViewPrefs> GilViewPrefs { get; set; } = new();

    /// <summary>
    /// Replaces a null or out-of-range <see cref="Settings"/> with defaults. Call once after loading the configuration;
    /// a file written before settings existed, or with a hand-edited value, then still yields a usable object.
    /// </summary>
    /// <returns>The repaired settings (also stored in <see cref="Settings"/>).</returns>
    public TrackerSettings RepairSettings()
    {
        Settings = SettingsRepair.Repair(Settings);
        Ledger = LedgerSettingsUi.Repair(Ledger);
        Theme = ThemeResolver.Repair(Theme, out _);
        GilViewPrefs = Core.Ledger.Balance.GilViewPrefs.Repair(GilViewPrefs).Prefs;
        return Settings;
    }
}
