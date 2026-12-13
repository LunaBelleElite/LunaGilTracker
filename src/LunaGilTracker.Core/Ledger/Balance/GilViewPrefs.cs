using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Balance;

/// <summary>What <see cref="GilViewPrefs.Repair"/> produced.</summary>
/// <param name="Prefs">A repaired copy; the input is never changed.</param>
/// <param name="Changes">One line per thing that was repaired or dropped; empty when nothing was.</param>
public sealed record GilViewPrefsRepair(Dictionary<string, GilViewPrefs> Prefs, IReadOnlyList<string> Changes);

/// <summary>One character's remembered choices for the gil graph.</summary>
public sealed class GilViewPrefs
{
    /// <summary>Which series to show.</summary>
    public GilViewKind View { get; set; } = GilViewKind.Balance;

    /// <summary>How far back to look.</summary>
    public GilRange Range { get; set; } = GilRange.Month;

    /// <summary>How wide each point is.</summary>
    public GilBucket Bucket { get; set; } = GilBucket.Day;

    /// <summary>Fresh default choices; a new object on every read.</summary>
    public static GilViewPrefs Default => new();

    /// <summary>The key a character's prefs are stored under: name and world, trimmed and lower-cased.</summary>
    /// <param name="character">The character.</param>
    /// <returns>The key.</returns>
    public static string KeyFor(CharacterKey character) =>
        $"{Normalize(character.Name)}@{Normalize(character.HomeWorld)}".ToLowerInvariant();

    /// <summary>
    /// Repairs stored prefs: keys lower-cased (the form <see cref="KeyFor"/> writes) with keys that differ only in case merged
    /// into one entry, undefined values back to defaults, the bucket to one its range allows, null entries dropped.
    /// </summary>
    /// <remarks>
    /// When case-twins collide, the entry already stored under the lower-case key wins, because that is what the app itself
    /// writes and so is the most recently saved; with no lower-case twin the first one seen wins. Each merge is reported.
    /// </remarks>
    /// <param name="stored">The stored prefs, or null.</param>
    /// <returns>The repaired copy and what changed.</returns>
    public static GilViewPrefsRepair Repair(Dictionary<string, GilViewPrefs>? stored)
    {
        var prefs = new Dictionary<string, GilViewPrefs>();
        var changes = new List<string>();
        var chosen = new Dictionary<string, (string Key, GilViewPrefs Value)>();
        foreach (var (key, value) in stored ?? new Dictionary<string, GilViewPrefs>())
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                changes.Add("Dropped an entry with a blank key.");
                continue;
            }

            if (value is null)
            {
                changes.Add($"Dropped the empty entry for {key}.");
                continue;
            }

            var canonical = key.ToLowerInvariant();
            if (!chosen.TryGetValue(canonical, out var kept))
            {
                chosen[canonical] = (key, value);
            }
            else if (key == canonical && kept.Key != canonical)
            {
                changes.Add($"{canonical}: kept this entry and dropped the one stored as {kept.Key}.");
                chosen[canonical] = (key, value);
            }
            else
            {
                changes.Add($"{canonical}: dropped the duplicate stored as {key}.");
            }
        }

        foreach (var (canonical, (storedKey, value)) in chosen)
        {
            var key = canonical;
            if (storedKey != canonical)
            {
                changes.Add($"{storedKey}: key lower-cased to {canonical}.");
            }

            var view = value.View;
            if (!Enum.IsDefined(view))
            {
                view = GilViewKind.Balance;
                changes.Add($"{key}: unknown view reset to {view}.");
            }

            var range = value.Range;
            if (!Enum.IsDefined(range))
            {
                range = GilRange.Month;
                changes.Add($"{key}: unknown range reset to {range}.");
            }

            var bucket = value.Bucket;
            var coerced = Enum.IsDefined(bucket) ? BucketPicker.Coerce(range, bucket) : BucketPicker.Default(range);
            if (coerced != bucket || !Enum.IsDefined(bucket))
            {
                changes.Add($"{key}: bucket changed to {coerced} for range {range}.");
            }

            prefs[key] = new GilViewPrefs { View = view, Range = range, Bucket = coerced };
        }

        return new GilViewPrefsRepair(prefs, changes);
    }

    private static string Normalize(string? part) => (part ?? string.Empty).Trim();
}
