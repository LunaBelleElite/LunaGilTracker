using FFXIVClientStructs.FFXIV.Client.Game;

namespace LunaGilTracker.Adapters;

/// <summary>
/// The names in the game's retainer list (RetainerManager), read the same way <see cref="RetainerSaleWatcher"/> reads it: a
/// plain memory read of each filled row (retainer id not zero), copied into strings. Call on the framework or draw thread. Used
/// only to feed the diagnostic report's name replacement and the known-names file (OI-128, 2026-12-12). The list is filled
/// once the game has loaded the retainers (normally after a summoning bell was used this session); before that it is empty.
/// Never throws. Compile-checked only.
/// </summary>
internal static class RetainerRosterNames
{
    /// <summary>The roster's names; empty when the list is not loaded or cannot be read.</summary>
    /// <returns>The names.</returns>
    public static IReadOnlyList<string> Read()
    {
        try
        {
            unsafe
            {
                var manager = RetainerManager.Instance();
                if (manager is null)
                {
                    return Array.Empty<string>();
                }

                var names = new List<string>();
                foreach (ref var retainer in manager->Retainers)
                {
                    if (retainer.RetainerId != 0 && !string.IsNullOrWhiteSpace(retainer.NameString))
                    {
                        names.Add(retainer.NameString);
                    }
                }

                return names;
            }
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }
}
