namespace LunaGilTracker.Core.Models;

/// <summary>The breadth of a market a price belongs to.</summary>
public enum ScopeKind : byte
{
    /// <summary>A single world.</summary>
    World = 0,

    /// <summary>A Universalis data center.</summary>
    DataCenter = 1,

    /// <summary>A region.</summary>
    Region = 2,
}

/// <summary>
/// The market a price belongs to. <see cref="Name"/> is the Universalis path segment (a world or
/// data-center name). Equality and hashing ignore case and outer spaces in <see cref="Name"/>.
/// </summary>
/// <param name="Kind">World, data center or region.</param>
/// <param name="Name">The world, data-center or region name.</param>
public readonly record struct MarketScope(ScopeKind Kind, string Name)
{
    private static string Normalize(string? name) => (name ?? string.Empty).Trim();

    /// <summary>Equal when the kinds match and the names match ignoring case and outer spaces.</summary>
    /// <param name="other">The scope to compare with.</param>
    /// <returns>True when equal.</returns>
    public bool Equals(MarketScope other) =>
        Kind == other.Kind
        && string.Equals(Normalize(Name), Normalize(other.Name), StringComparison.OrdinalIgnoreCase);

    /// <summary>Hash consistent with <see cref="Equals(MarketScope)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() =>
        HashCode.Combine(Kind, StringComparer.OrdinalIgnoreCase.GetHashCode(Normalize(Name)));
}

/// <summary>Identifies one price series: a scope, an item and a quality.</summary>
/// <param name="Scope">The market.</param>
/// <param name="ItemId">The game's base item id (HQ is never a separate id).</param>
/// <param name="Quality">NQ or HQ.</param>
public readonly record struct PriceKey(MarketScope Scope, uint ItemId, Quality Quality);
