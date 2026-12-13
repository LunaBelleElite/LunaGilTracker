using LunaGilTracker.Core.Backfill;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Settings;

/// <summary>
/// Replaces null and out-of-range values in a loaded <see cref="TrackerSettings"/> with the defaults
/// (design section 10: "a null list becomes empty, a negative window becomes the default").
/// Defaults are read from a fresh <see cref="TrackerSettings"/>, so they are never written twice.
/// </summary>
public static class SettingsRepair
{
    /// <summary>Repairs the settings in place.</summary>
    /// <param name="settings">The settings to repair; null yields a fresh default object.</param>
    /// <returns>The repaired settings (the same object unless null was passed).</returns>
    public static TrackerSettings Repair(TrackerSettings? settings) => Repair(settings, out _);

    /// <summary>Repairs the settings in place and reports which members were replaced.</summary>
    /// <param name="settings">The settings to repair; null yields a fresh default object.</param>
    /// <param name="repaired">Names of the members that were replaced by their default.</param>
    /// <returns>The repaired settings (the same object unless null was passed).</returns>
    public static TrackerSettings Repair(TrackerSettings? settings, out IReadOnlyList<string> repaired) => Repair(settings, out repaired, out _);

    /// <summary>Repairs the settings in place, reports which members were replaced, and gives a plain sentence for each repair worth telling the user about.</summary>
    /// <param name="settings">The settings to repair; null yields a fresh default object.</param>
    /// <param name="repaired">Names of the members that were replaced by their default.</param>
    /// <param name="notes">Plain sentences for the user; empty when there is nothing to say.</param>
    /// <returns>The repaired settings (the same object unless null was passed).</returns>
    public static TrackerSettings Repair(TrackerSettings? settings, out IReadOnlyList<string> repaired, out IReadOnlyList<string> notes)
    {
        var fixedNames = new List<string>();
        var noteList = new List<string>();
        notes = noteList;
        repaired = fixedNames;
        if (settings is null)
        {
            return new TrackerSettings();
        }

        var d = new TrackerSettings();

        if (settings.MedianWindowDays is < 1 or > 365) { settings.MedianWindowDays = d.MedianWindowDays; fixedNames.Add(nameof(settings.MedianWindowDays)); }
        if (settings.MinDays is < 1 or > 365) { settings.MinDays = d.MinDays; fixedNames.Add(nameof(settings.MinDays)); }
        if (!(settings.PercentBelow > 0 && settings.PercentBelow < 1)) { settings.PercentBelow = d.PercentBelow; fixedNames.Add(nameof(settings.PercentBelow)); }
        if (!(settings.ThinSalesPerDay >= 0 && settings.ThinSalesPerDay <= 1000)) { settings.ThinSalesPerDay = d.ThinSalesPerDay; fixedNames.Add(nameof(settings.ThinSalesPerDay)); }
        if (!(settings.StaleAfterHours > 0 && settings.StaleAfterHours <= 8760)) { settings.StaleAfterHours = d.StaleAfterHours; fixedNames.Add(nameof(settings.StaleAfterHours)); }
        if (settings.FullResolutionDays is < 1 or > 3650) { settings.FullResolutionDays = d.FullResolutionDays; fixedNames.Add(nameof(settings.FullResolutionDays)); }
        if (settings.RollupKeepDays is < 0 or > 36500) { settings.RollupKeepDays = d.RollupKeepDays; fixedNames.Add(nameof(settings.RollupKeepDays)); }
        if (settings.CaptureCoalesceSeconds is < 0 or > 3600) { settings.CaptureCoalesceSeconds = d.CaptureCoalesceSeconds; fixedNames.Add(nameof(settings.CaptureCoalesceSeconds)); }
        if (settings.CaptureReplaceMinutes is < 0 or > 1440) { settings.CaptureReplaceMinutes = d.CaptureReplaceMinutes; fixedNames.Add(nameof(settings.CaptureReplaceMinutes)); }
        if (settings.HistoryDays is < 1 or > BackfillSettings.MaxHistoryDays) { settings.HistoryDays = d.HistoryDays; fixedNames.Add(nameof(settings.HistoryDays)); }
        if (settings.RequestCeiling > BackfillSettings.MaxRequestCeiling)
        {
            noteList.Add($"Your saved limit of {settings.RequestCeiling} requests before a check asks first is above the highest allowed ({BackfillSettings.MaxRequestCeiling}), so it was lowered to {BackfillSettings.MaxRequestCeiling}.");
        }

        if (settings.RequestCeiling is < 1 or > BackfillSettings.MaxRequestCeiling) { settings.RequestCeiling = d.RequestCeiling; fixedNames.Add(nameof(settings.RequestCeiling)); }
        if (settings.MaxEntriesToReturn is < BackfillSettings.MinMaxEntriesToReturn or > BackfillSettings.MaxMaxEntriesToReturn) { settings.MaxEntriesToReturn = d.MaxEntriesToReturn; fixedNames.Add(nameof(settings.MaxEntriesToReturn)); }
        if (!Enum.IsDefined(settings.JudgeBy)) { settings.JudgeBy = d.JudgeBy; fixedNames.Add(nameof(settings.JudgeBy)); }
        if (!Enum.IsDefined(settings.ReachKind)) { settings.ReachKind = d.ReachKind; fixedNames.Add(nameof(settings.ReachKind)); }
        if (!Enum.IsDefined(settings.DefaultScopeKind) || settings.DefaultScopeKind == ScopeKind.Region) { settings.DefaultScopeKind = d.DefaultScopeKind; fixedNames.Add(nameof(settings.DefaultScopeKind)); }

        // A string member that arrived as null (or an explicit JSON null) becomes its default text.
        if (settings.DefaultScopeName is null) { settings.DefaultScopeName = d.DefaultScopeName; fixedNames.Add(nameof(settings.DefaultScopeName)); }
        if (settings.SortColumn is null) { settings.SortColumn = d.SortColumn; fixedNames.Add(nameof(settings.SortColumn)); }
        if (settings.EntriesSortColumn is null) { settings.EntriesSortColumn = d.EntriesSortColumn; fixedNames.Add(nameof(settings.EntriesSortColumn)); }
        if (settings.EntriesHiddenColumns is null) { settings.EntriesHiddenColumns = new List<string>(); fixedNames.Add(nameof(settings.EntriesHiddenColumns)); }

        return settings;
    }
}
