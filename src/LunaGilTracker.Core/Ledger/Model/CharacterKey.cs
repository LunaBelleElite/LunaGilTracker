namespace LunaGilTracker.Core.Ledger.Model;

/// <summary>
/// Who a ledger belongs to: a character name and home world. Equality and hashing ignore case and
/// outer spaces in both parts.
/// </summary>
/// <param name="Name">The character name.</param>
/// <param name="HomeWorld">The home world name.</param>
public readonly record struct CharacterKey(string Name, string HomeWorld)
{
    /// <summary>The key as <c>Name@World</c>, outer spaces trimmed and case kept, for messages and notes.</summary>
    /// <returns>The display text.</returns>
    public string ToDisplayString() => $"{Normalize(Name)}@{Normalize(HomeWorld)}";

    private static string Normalize(string? part) => (part ?? string.Empty).Trim();

    /// <summary>Equal when both parts match ignoring case and outer spaces.</summary>
    /// <param name="other">The key to compare with.</param>
    /// <returns>True when equal.</returns>
    public bool Equals(CharacterKey other) =>
        string.Equals(Normalize(Name), Normalize(other.Name), StringComparison.OrdinalIgnoreCase)
        && string.Equals(Normalize(HomeWorld), Normalize(other.HomeWorld), StringComparison.OrdinalIgnoreCase);

    /// <summary>Hash consistent with <see cref="Equals(CharacterKey)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() =>
        HashCode.Combine(
            StringComparer.OrdinalIgnoreCase.GetHashCode(Normalize(Name)),
            StringComparer.OrdinalIgnoreCase.GetHashCode(Normalize(HomeWorld)));
}
