namespace LunaGilTracker.Core.Settings;

/// <summary>How the saved configuration looked when the plugin started.</summary>
public enum ConfigLoadOutcome
{
    /// <summary>The file was read and is not newer than this build.</summary>
    Loaded,

    /// <summary>There was no file (a first install), so there is nothing to lose by saving.</summary>
    Fresh,

    /// <summary>A file exists but could not be read, so the defaults in use would overwrite the user's real settings.</summary>
    FailedLoad,

    /// <summary>The file was written by a newer build; saving from this build would drop its newer fields.</summary>
    NewerVersion,
}

/// <summary>Decides whether an existing configuration file must be copied aside before it is first overwritten.</summary>
public static class ConfigLoadPolicy
{
    /// <summary>Classifies the start-up load.</summary>
    /// <param name="threw">Whether reading the configuration threw.</param>
    /// <param name="gotConfiguration">Whether a usable configuration object came back.</param>
    /// <param name="fileExists">Whether a configuration file exists on disk.</param>
    /// <param name="loadedVersion">The version stored in the loaded configuration (ignored unless one was loaded).</param>
    /// <param name="currentVersion">The version this build writes.</param>
    /// <returns>The outcome.</returns>
    public static ConfigLoadOutcome Classify(bool threw, bool gotConfiguration, bool fileExists, int loadedVersion, int currentVersion)
    {
        if (threw || !gotConfiguration)
        {
            return fileExists ? ConfigLoadOutcome.FailedLoad : ConfigLoadOutcome.Fresh;
        }

        return loadedVersion > currentVersion ? ConfigLoadOutcome.NewerVersion : ConfigLoadOutcome.Loaded;
    }

    /// <summary>Whether the existing file must be copied to a .bad name before this save.</summary>
    /// <param name="outcome">The start-up outcome.</param>
    /// <param name="alreadyBackedUp">Whether the copy was already made (or attempted) this session.</param>
    /// <returns>True only for a failed load or a newer-version file, and only once.</returns>
    public static bool ShouldBackUpBeforeSave(ConfigLoadOutcome outcome, bool alreadyBackedUp) =>
        !alreadyBackedUp && outcome is ConfigLoadOutcome.FailedLoad or ConfigLoadOutcome.NewerVersion;
}
