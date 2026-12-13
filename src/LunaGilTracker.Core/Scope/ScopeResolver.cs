using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Scope;

/// <summary>Why a scope request was turned down.</summary>
public enum ScopeRejection
{
    /// <summary>The request was accepted.</summary>
    None = 0,

    /// <summary>A world scope with no name was asked for and the home world is not known (not logged in).</summary>
    NoHomeWorld,

    /// <summary>The world name is not one the game knows.</summary>
    UnknownWorld,

    /// <summary>A data-center scope was asked for but no data-center list has been supplied.</summary>
    DataCenterListUnavailable,

    /// <summary>A data-center scope has no name, and a data center has no default.</summary>
    DataCenterNameRequired,

    /// <summary>The data-center name is not in the supplied list.</summary>
    UnknownDataCenter,

    /// <summary>Region scopes are not offered in this version.</summary>
    RegionNotSupported,
}

/// <summary>The outcome of resolving a scope request.</summary>
/// <param name="Scope">The resolved scope, or null when rejected.</param>
/// <param name="Rejection">Why it was rejected, or <see cref="ScopeRejection.None"/>.</param>
public sealed record ScopeResolution(MarketScope? Scope, ScopeRejection Rejection)
{
    /// <summary>True when a scope was produced.</summary>
    public bool Ok => Scope is not null;
}

/// <summary>
/// Turns a requested scope (kind and possibly empty name) into a concrete <see cref="MarketScope"/>.
/// An empty world name means the home world, read from the caller at the time of the call and never
/// hard-coded. A data-center scope is allowed only when a data-center list is supplied.
/// </summary>
public static class ScopeResolver
{
    /// <summary>Resolves a requested scope.</summary>
    /// <param name="kind">The requested kind.</param>
    /// <param name="name">The requested name; null or blank means "the default" for a world.</param>
    /// <param name="homeWorld">The player's home world name now, or null when unknown.</param>
    /// <param name="worldNames">Every world name the game knows; when empty, names are not checked.</param>
    /// <param name="dataCenters">The Universalis data-center names, or null when no list has been fetched.</param>
    /// <returns>The resolved scope or the reason it was rejected.</returns>
    public static ScopeResolution Resolve(
        ScopeKind kind,
        string? name,
        string? homeWorld,
        IReadOnlyList<string> worldNames,
        IReadOnlyList<string>? dataCenters)
    {
        var requested = (name ?? string.Empty).Trim();
        switch (kind)
        {
            case ScopeKind.World:
                if (requested.Length == 0)
                {
                    var home = (homeWorld ?? string.Empty).Trim();
                    return home.Length == 0
                        ? new ScopeResolution(null, ScopeRejection.NoHomeWorld)
                        : new ScopeResolution(new MarketScope(ScopeKind.World, home), ScopeRejection.None);
                }

                if (worldNames.Count > 0)
                {
                    var known = Find(worldNames, requested);
                    return known is null
                        ? new ScopeResolution(null, ScopeRejection.UnknownWorld)
                        : new ScopeResolution(new MarketScope(ScopeKind.World, known), ScopeRejection.None);
                }

                return new ScopeResolution(new MarketScope(ScopeKind.World, requested), ScopeRejection.None);

            case ScopeKind.DataCenter:
                if (dataCenters is null || dataCenters.Count == 0)
                {
                    return new ScopeResolution(null, ScopeRejection.DataCenterListUnavailable);
                }

                if (requested.Length == 0)
                {
                    return new ScopeResolution(null, ScopeRejection.DataCenterNameRequired);
                }

                var dc = Find(dataCenters, requested);
                return dc is null
                    ? new ScopeResolution(null, ScopeRejection.UnknownDataCenter)
                    : new ScopeResolution(new MarketScope(ScopeKind.DataCenter, dc), ScopeRejection.None);

            default:
                return new ScopeResolution(null, ScopeRejection.RegionNotSupported);
        }
    }

    private static string? Find(IReadOnlyList<string> names, string requested)
    {
        foreach (var n in names)
        {
            if (string.Equals(n.Trim(), requested, StringComparison.OrdinalIgnoreCase))
            {
                return n.Trim();
            }
        }

        return null;
    }
}
