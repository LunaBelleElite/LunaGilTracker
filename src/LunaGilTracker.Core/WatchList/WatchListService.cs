using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Scope;

namespace LunaGilTracker.Core.WatchList;

/// <summary>What a watch-list change did.</summary>
public enum WatchListChange
{
    /// <summary>The change was made and saved.</summary>
    Done = 0,

    /// <summary>The list is read-only (newer file format, or a corrupt file not yet set aside); nothing changed.</summary>
    ReadOnly,

    /// <summary>The scope request was rejected; see <see cref="WatchListChangeResult.Rejection"/>.</summary>
    ScopeRejected,

    /// <summary>An entry with the same item, quality and scope already exists.</summary>
    Duplicate,

    /// <summary>No entry matches the given item, quality and scope.</summary>
    NotFound,

    /// <summary>The item id is zero.</summary>
    InvalidItem,
}

/// <summary>The result of a watch-list change.</summary>
/// <param name="Change">What happened.</param>
/// <param name="Rejection">The scope rejection when <see cref="WatchListChange.ScopeRejected"/>.</param>
/// <param name="Entry">The entry after the change (for add and edit), else null.</param>
public sealed record WatchListChangeResult(WatchListChange Change, ScopeRejection Rejection, WatchEntry? Entry)
{
    /// <summary>True when the change was made.</summary>
    public bool Ok => Change == WatchListChange.Done;
}

/// <summary>
/// The one shared watch list, each entry carrying its own scope. Loads through <see cref="IWatchListStore"/>
/// when constructed and saves the whole document after every successful change. The default scope of a
/// new entry is the home world read from <see cref="IWorldInfo"/> at the moment of the call. A list that
/// was written by a newer format, or that was corrupt, refuses every change: the newer file is never
/// touched, and the corrupt file must be set aside by the store owner, who then calls
/// <see cref="AcknowledgeSetAside"/>.
/// </summary>
public sealed class WatchListService
{
    private readonly IWatchListStore _store;
    private readonly IWorldInfo _world;
    private readonly IClock _clock;
    private readonly List<WatchEntry> _entries = new();

    /// <summary>Loads the list.</summary>
    /// <param name="store">Where the document lives.</param>
    /// <param name="world">Source of the home world and the known world names.</param>
    /// <param name="clock">Source of the added-at time.</param>
    public WatchListService(IWatchListStore store, IWorldInfo world, IClock clock)
    {
        _store = store;
        _world = world;
        _clock = clock;
        var load = WatchListCodec.Decode(store.Read());
        Status = load.Status;
        SkippedOnLoad = load.SkippedEntries;
        foreach (var e in load.Entries)
        {
            // A stored blank world name means "the home world": fill it from the live value when known.
            var home = world.HomeWorldName;
            _entries.Add(e.Scope.Kind == ScopeKind.World && string.IsNullOrWhiteSpace(e.Scope.Name) && !string.IsNullOrWhiteSpace(home)
                ? e with { Scope = new MarketScope(ScopeKind.World, home.Trim()) }
                : e);
        }
    }

    /// <summary>What loading found.</summary>
    public WatchListLoadStatus Status { get; private set; }

    /// <summary>Entries dropped while loading (unusable or duplicated).</summary>
    public int SkippedOnLoad { get; }

    /// <summary>True when the list was written by a newer format (the window should say so).</summary>
    public bool IsNewerFormat => Status == WatchListLoadStatus.NewerFormat;

    /// <summary>True when the file was unreadable and still has to be set aside by the store owner.</summary>
    public bool NeedsSetAside => Status == WatchListLoadStatus.Corrupt;

    /// <summary>True when changes are refused (newer format, or corrupt and not yet set aside).</summary>
    public bool IsReadOnly => IsNewerFormat || NeedsSetAside;

    /// <summary>The entries in the order they were added.</summary>
    public IReadOnlyList<WatchEntry> Entries => _entries;

    /// <summary>Records that the corrupt file has been set aside, so the list starts empty and writable.</summary>
    public void AcknowledgeSetAside()
    {
        if (Status == WatchListLoadStatus.Corrupt)
        {
            Status = WatchListLoadStatus.Missing;
        }
    }

    /// <summary>Adds an entry.</summary>
    /// <param name="itemId">The base item id.</param>
    /// <param name="quality">Which quality to watch.</param>
    /// <param name="kind">The scope kind.</param>
    /// <param name="scopeName">The scope name; blank for a world means the home world now.</param>
    /// <param name="dataCenters">The Universalis data-center names, or null when no list is available.</param>
    /// <param name="targetPrice">Per-unit target, or null (zero or less is also no target).</param>
    /// <param name="note">Free text, or null.</param>
    /// <returns>The outcome.</returns>
    public WatchListChangeResult Add(
        uint itemId,
        WatchQuality quality,
        ScopeKind kind,
        string? scopeName,
        IReadOnlyList<string>? dataCenters,
        long? targetPrice = null,
        string? note = null)
    {
        if (IsReadOnly)
        {
            return Fail(WatchListChange.ReadOnly);
        }

        if (itemId == 0)
        {
            return Fail(WatchListChange.InvalidItem);
        }

        var resolved = ResolveScope(kind, scopeName, dataCenters);
        if (resolved.Scope is not { } scope)
        {
            return new WatchListChangeResult(WatchListChange.ScopeRejected, resolved.Rejection, null);
        }

        if (IndexOf(itemId, quality, scope) >= 0)
        {
            return Fail(WatchListChange.Duplicate);
        }

        var entry = new WatchEntry(itemId, quality, scope, Positive(targetPrice), null, _clock.UtcNow, note);
        _entries.Add(entry);
        try
        {
            Save();
        }
        catch
        {
            // Not saved means not added: otherwise the next try would be told it is already there.
            _entries.Remove(entry);
            throw;
        }

        return Done(entry);
    }

    /// <summary>Changes an entry's target price.</summary>
    /// <param name="itemId">The entry's item id.</param>
    /// <param name="quality">The entry's quality.</param>
    /// <param name="scope">The entry's scope.</param>
    /// <param name="targetPrice">The new target; null (or zero or less) removes it.</param>
    /// <returns>The outcome.</returns>
    public WatchListChangeResult SetTarget(uint itemId, WatchQuality quality, MarketScope scope, long? targetPrice) =>
        Edit(itemId, quality, scope, e => e with { TargetPrice = Positive(targetPrice) });

    /// <summary>Changes an entry's rule overrides.</summary>
    /// <param name="itemId">The entry's item id.</param>
    /// <param name="quality">The entry's quality.</param>
    /// <param name="scope">The entry's scope.</param>
    /// <param name="overrides">The new overrides; null means use the global settings.</param>
    /// <returns>The outcome.</returns>
    public WatchListChangeResult SetOverrides(uint itemId, WatchQuality quality, MarketScope scope, RuleOverrides? overrides) =>
        Edit(itemId, quality, scope, e => e with { Overrides = overrides });

    /// <summary>Changes an entry's own cross-world choice. The entry's identity (item, quality, scope) is unchanged.</summary>
    /// <param name="itemId">The entry's item id.</param>
    /// <param name="quality">The entry's quality.</param>
    /// <param name="scope">The entry's scope.</param>
    /// <param name="mode">The new mode; an undefined value is stored as <see cref="CrossWorldMode.Inherit"/>.</param>
    /// <returns>The outcome.</returns>
    public WatchListChangeResult SetCrossWorld(uint itemId, WatchQuality quality, MarketScope scope, CrossWorldMode mode) =>
        Edit(itemId, quality, scope, e => e with { CrossWorld = Enum.IsDefined(mode) ? mode : CrossWorldMode.Inherit });

    /// <summary>Whether an entry tracks across worlds: an entry's own On or Off wins, otherwise the global setting decides.</summary>
    /// <param name="entry">The watch entry.</param>
    /// <param name="trackAcrossWorlds">The global <c>TrackAcrossWorlds</c> setting.</param>
    /// <returns>True when the entry is tracked across worlds.</returns>
    public static bool IsCrossWorld(WatchEntry entry, bool trackAcrossWorlds) => entry.CrossWorld switch
    {
        CrossWorldMode.On => true,
        CrossWorldMode.Off => false,
        _ => trackAcrossWorlds,
    };

    /// <summary>Moves an entry to another scope.</summary>
    /// <param name="itemId">The entry's item id.</param>
    /// <param name="quality">The entry's quality.</param>
    /// <param name="scope">The entry's current scope.</param>
    /// <param name="newKind">The new scope kind.</param>
    /// <param name="newName">The new scope name; blank for a world means the home world now.</param>
    /// <param name="dataCenters">The Universalis data-center names, or null when no list is available.</param>
    /// <returns>The outcome; <see cref="WatchListChange.Duplicate"/> when the new scope already has that entry.</returns>
    public WatchListChangeResult SetScope(
        uint itemId,
        WatchQuality quality,
        MarketScope scope,
        ScopeKind newKind,
        string? newName,
        IReadOnlyList<string>? dataCenters)
    {
        if (IsReadOnly)
        {
            return Fail(WatchListChange.ReadOnly);
        }

        if (IndexOf(itemId, quality, scope) < 0)
        {
            return Fail(WatchListChange.NotFound);
        }

        var resolved = ResolveScope(newKind, newName, dataCenters);
        if (resolved.Scope is not { } target)
        {
            return new WatchListChangeResult(WatchListChange.ScopeRejected, resolved.Rejection, null);
        }

        var clash = IndexOf(itemId, quality, target);
        if (clash >= 0 && !target.Equals(scope))
        {
            return Fail(WatchListChange.Duplicate);
        }

        return Edit(itemId, quality, scope, e => e with { Scope = target });
    }

    /// <summary>Removes an entry.</summary>
    /// <param name="itemId">The entry's item id.</param>
    /// <param name="quality">The entry's quality.</param>
    /// <param name="scope">The entry's scope.</param>
    /// <returns>The outcome.</returns>
    public WatchListChangeResult Remove(uint itemId, WatchQuality quality, MarketScope scope)
    {
        if (IsReadOnly)
        {
            return Fail(WatchListChange.ReadOnly);
        }

        var i = IndexOf(itemId, quality, scope);
        if (i < 0)
        {
            return Fail(WatchListChange.NotFound);
        }

        var removed = _entries[i];
        _entries.RemoveAt(i);
        Save();
        return Done(removed);
    }

    private WatchListChangeResult Edit(uint itemId, WatchQuality quality, MarketScope scope, Func<WatchEntry, WatchEntry> change)
    {
        if (IsReadOnly)
        {
            return Fail(WatchListChange.ReadOnly);
        }

        var i = IndexOf(itemId, quality, scope);
        if (i < 0)
        {
            return Fail(WatchListChange.NotFound);
        }

        var updated = change(_entries[i]);
        _entries[i] = updated;
        Save();
        return Done(updated);
    }

    private ScopeResolution ResolveScope(ScopeKind kind, string? name, IReadOnlyList<string>? dataCenters) =>
        ScopeResolver.Resolve(kind, name, _world.HomeWorldName, _world.WorldNames, dataCenters);

    private int IndexOf(uint itemId, WatchQuality quality, MarketScope scope) =>
        _entries.FindIndex(e => e.ItemId == itemId && e.Quality == quality && e.Scope.Equals(scope));

    private void Save() => _store.Write(WatchListCodec.Encode(_entries));

    private static long? Positive(long? price) => price is > 0 ? price : null;

    private static WatchListChangeResult Fail(WatchListChange change) => new(change, ScopeRejection.None, null);

    private static WatchListChangeResult Done(WatchEntry entry) => new(WatchListChange.Done, ScopeRejection.None, entry);
}
