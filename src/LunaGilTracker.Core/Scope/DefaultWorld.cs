using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Settings;

namespace LunaGilTracker.Core.Scope;

/// <summary>Reads and writes the default world of a new watch entry through the same world list the add box uses.</summary>
public static class DefaultWorld
{
    /// <summary>The choice the settings combo shows: the stored name when it is still a listed world, else home.</summary>
    /// <param name="settings">The settings; never changed.</param>
    /// <param name="choices">The offered choices.</param>
    /// <param name="homeWorldId">The home world id, or null.</param>
    /// <returns>The choice, or null when nothing can be resolved.</returns>
    public static WorldChoice? Shown(TrackerSettings settings, IReadOnlyList<WorldChoice> choices, uint? homeWorldId)
        => WorldChoices.Resolve(settings.DefaultScopeName, choices, homeWorldId);

    /// <summary>Stores a picked world: its saved name (empty for home) and always the world scope kind.</summary>
    /// <param name="settings">The settings to change.</param>
    /// <param name="choice">The picked choice.</param>
    public static void Pick(TrackerSettings settings, WorldChoice choice)
    {
        settings.DefaultScopeKind = ScopeKind.World;
        settings.DefaultScopeName = WorldChoices.ScopeNameFor(choice);
    }

    /// <summary>Puts the default back to home: an empty name and the world scope kind.</summary>
    /// <param name="settings">The settings to change.</param>
    public static void Reset(TrackerSettings settings)
    {
        settings.DefaultScopeKind = ScopeKind.World;
        settings.DefaultScopeName = string.Empty;
    }

    /// <summary>True when the stored default is not the plain home default.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>True when a Reset would change something.</returns>
    public static bool IsChanged(TrackerSettings settings)
        => settings.DefaultScopeKind != ScopeKind.World || !string.IsNullOrWhiteSpace(settings.DefaultScopeName);
}
