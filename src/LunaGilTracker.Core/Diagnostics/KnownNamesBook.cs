using System.Text.Json;

namespace LunaGilTracker.Core.Diagnostics;

/// <summary>The character and retainer names the plugin has seen, oldest first.</summary>
/// <param name="Characters">Character names.</param>
/// <param name="Retainers">Retainer names.</param>
public sealed record KnownNames(IReadOnlyList<string> Characters, IReadOnlyList<string> Retainers);

/// <summary>
/// The plugin's local known-names file (OI-128, 2026-12-12): every character and retainer name the plugin has seen, kept so a
/// renamed, pruned or never-stored name is still replaced in a later diagnostic report. The file is only ever read to feed the
/// report's scrubber; it is never written into a report. Pure; never throws.
/// </summary>
public static class KnownNamesBook
{
    /// <summary>The most names kept of each kind; past it the oldest are dropped.</summary>
    public const int MaxPerKind = 200;

    private const int MaxNameChars = 64;

    /// <summary>An empty book.</summary>
    public static KnownNames Empty { get; } = new(Array.Empty<string>(), Array.Empty<string>());

    /// <summary>Reads the file text. A missing, damaged or odd file reads as whatever names it still holds, or none.</summary>
    /// <param name="text">The text, or null.</param>
    /// <returns>The names.</returns>
    public static KnownNames Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Empty;
        }

        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Empty;
            }

            return Add(Empty, Strings(doc.RootElement, "characters"), Strings(doc.RootElement, "retainers")).Book;
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    /// <summary>
    /// Whether the text holds something <see cref="Parse"/> would silently drop: not JSON, a root that is not an object, or a
    /// name list that is not a list. A blank text, a null list and a null item are not damage (OI-139).
    /// </summary>
    /// <param name="text">The text, or null.</param>
    /// <returns>True when the file should be kept aside before it is written over.</returns>
    public static bool IsDamaged(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.ValueKind != JsonValueKind.Object
                || NotAList(doc.RootElement, "characters")
                || NotAList(doc.RootElement, "retainers");
        }
        catch (JsonException)
        {
            return true;
        }

        static bool NotAList(JsonElement root, string property) =>
            root.TryGetProperty(property, out var value) && value.ValueKind is not (JsonValueKind.Array or JsonValueKind.Null);
    }

    /// <summary>The file text.</summary>
    /// <param name="names">The names.</param>
    /// <returns>The text.</returns>
    public static string Serialize(KnownNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["version"] = 1,
            ["characters"] = names.Characters,
            ["retainers"] = names.Retainers,
        });
    }

    /// <summary>
    /// Adds the names not yet known (trimmed; compared ignoring case; blank and overlong names are skipped). A name seen again
    /// keeps its place. Past <see cref="MaxPerKind"/> the oldest names are dropped.
    /// </summary>
    /// <param name="book">The names so far.</param>
    /// <param name="characters">Character names seen.</param>
    /// <param name="retainers">Retainer names seen.</param>
    /// <returns>The names, and whether anything was added (so the file is written only then).</returns>
    public static (KnownNames Book, bool Changed) Add(KnownNames book, IEnumerable<string?> characters, IEnumerable<string?> retainers)
    {
        ArgumentNullException.ThrowIfNull(book);
        var (c, changedC) = Merge(book.Characters, characters);
        var (r, changedR) = Merge(book.Retainers, retainers);
        return changedC || changedR ? (new KnownNames(c, r), true) : (book, false);
    }

    private static (IReadOnlyList<string> List, bool Changed) Merge(IReadOnlyList<string> known, IEnumerable<string?>? seen)
    {
        var list = known.ToList();
        var set = new HashSet<string>(list, StringComparer.OrdinalIgnoreCase);
        var changed = false;
        foreach (var raw in seen ?? Array.Empty<string?>())
        {
            var name = raw?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > MaxNameChars || !set.Add(name))
            {
                continue;
            }

            list.Add(name);
            changed = true;
        }

        if (list.Count > MaxPerKind)
        {
            list.RemoveRange(0, list.Count - MaxPerKind);
        }

        return (list, changed);
    }

    private static IEnumerable<string?> Strings(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string?>();
        }

        return array.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()).ToArray();
    }
}
