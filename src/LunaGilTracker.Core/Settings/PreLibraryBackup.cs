namespace LunaGilTracker.Core.Settings;

/// <summary>
/// The one-time copy of the settings file made before the first save under the shared theme library, which versions older than
/// that cannot read back.
/// </summary>
public static class PreLibraryBackup
{
    /// <summary>Where the copy of a settings file goes.</summary>
    /// <param name="configFile">The settings file.</param>
    /// <returns>The copy's path.</returns>
    public static string PathFor(string configFile) => configFile + ".before-shared-themes";

    /// <summary>Copies the settings file unless the copy is already there or there is no settings file.</summary>
    /// <param name="configFile">The settings file.</param>
    /// <returns>True when a copy was made.</returns>
    /// <exception cref="IOException">The copy could not be made.</exception>
    public static bool Ensure(string configFile)
    {
        var copy = PathFor(configFile);
        if (File.Exists(copy) || !File.Exists(configFile))
        {
            return false;
        }

        // Copied aside first and then moved, so a copy cut short is never taken for the real one.
        var partial = copy + ".part";
        File.Copy(configFile, partial, overwrite: true);
        File.Move(partial, copy);
        return true;
    }
}
