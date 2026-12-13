using System.Text;
using System.Text.Json;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.WatchList;

namespace LunaGilTracker.Core.Ipc;

/// <summary>
/// Answers every gate from stored data only; <see cref="AddToWatchList"/> is the one that changes it. Nothing here can
/// start a network request, and no method throws: a failure comes back as <c>{"ok":false,"message":"..."}</c>.
/// </summary>
public sealed class IpcApi
{
    private const string Failed = "LunaGilTracker could not answer that request.";

    private readonly IPriceQuery _query;
    private readonly IWorldInfo _worlds;
    private readonly WatchListService? _watch;
    private readonly Action? _watchListChanged;

    /// <summary>Create the api.</summary>
    /// <param name="query">The stored-data questions.</param>
    /// <param name="worlds">World names, for the home world.</param>
    /// <param name="watch">The shared watch list for the add gate, or null when there is none.</param>
    /// <param name="watchListChanged">Told after the add gate adds an entry, so an open window can redraw.</param>
    public IpcApi(IPriceQuery query, IWorldInfo worlds, WatchListService? watch = null, Action? watchListChanged = null)
    {
        _query = query;
        _worlds = worlds;
        _watch = watch;
        _watchListChanged = watchListChanged;
    }

    /// <summary>The contract version.</summary>
    /// <returns>The version.</returns>
    public int ApiVersion() => IpcContract.ApiVersion;

    /// <summary>Latest price JSON.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="scopeKind">World, DataCenter or Region; empty means World.</param>
    /// <param name="scopeName">The scope name; empty with a world means the home world.</param>
    /// <returns>JSON.</returns>
    public string GetLatestPrice(uint itemId, string scopeKind, string scopeName) =>
        Run(itemId, scopeKind, scopeName, (w, scope) =>
        {
            var latest = _query.GetLatest(scope, itemId);
            if (latest is null)
            {
                // OI-163: a flag with a data time means a price look is stored, so the item has no listing now (sold out),
                // which is not the same as never looked at. Either: both qualities, whichever one is watched.
                return Fail(_query.GetFlags(scope, itemId, WatchQuality.Either).Any(f => f.DataTime is not null)
                    ? $"Item {itemId} has no listings at {scope.Name} at its last check."
                    : $"No price is stored for item {itemId} at {scope.Name}.");
            }

            Header(w, itemId, scope);
            foreach (var q in new[] { Quality.Nq, Quality.Hq })
            {
                w.WritePropertyName(q == Quality.Nq ? "nq" : "hq");
                if (latest.Key.Quality != q)
                {
                    w.WriteNullValue();
                    continue;
                }

                w.WriteStartObject();
                w.WriteNumber("minListing", latest.MinListing);
                w.WriteString("source", latest.Source.ToString());
                w.WriteNumber("capturedAt", latest.CapturedAt.ToUnixTimeMilliseconds());
                Nullable(w, "dataTime", latest.DataTime?.ToUnixTimeMilliseconds());
                w.WriteEndObject();
            }

            return null;
        });

    /// <summary>History JSON.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="scopeKind">World, DataCenter or Region; empty means World.</param>
    /// <param name="scopeName">The scope name; empty with a world means the home world.</param>
    /// <param name="days">How many days back.</param>
    /// <returns>JSON.</returns>
    public string GetHistory(uint itemId, string scopeKind, string scopeName, int days) =>
        Run(itemId, scopeKind, scopeName, (w, scope) =>
        {
            if (days < 1)
            {
                return Fail("Days must be 1 or more.");
            }

            var values = _query.GetDays(scope, itemId, days);
            Header(w, itemId, scope);
            w.WriteStartArray("days");
            foreach (var d in values)
            {
                w.WriteStartObject();
                w.WriteString("day", d.Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
                w.WriteString("q", d.Quality.ToString());
                w.WriteNumber("min", d.Min);
                w.WriteNumber("median", d.Median);
                w.WriteNumber("max", d.Max);
                w.WriteNumber("count", d.SampleCount);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            return null;
        });

    /// <summary>Flag state JSON.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="scopeKind">World, DataCenter or Region; empty means World.</param>
    /// <param name="scopeName">The scope name; empty with a world means the home world.</param>
    /// <returns>JSON.</returns>
    public string GetFlagState(uint itemId, string scopeKind, string scopeName) =>
        Run(itemId, scopeKind, scopeName, (w, scope) =>
        {
            var flags = _query.GetFlags(scope, itemId);
            var watched = _query.GetWatchList().Any(e => e.ItemId == itemId && e.Scope == scope);
            Header(w, itemId, scope);
            w.WriteBoolean("watched", watched);
            w.WriteStartArray("flags");
            foreach (var f in flags)
            {
                w.WriteStartObject();
                w.WriteString("q", f.Key.Quality.ToString());
                w.WriteBoolean("onSale", f.Reasons.Count > 0);
                w.WriteStartArray("reasons");
                foreach (var r in f.Reasons)
                {
                    w.WriteStringValue(r.ToString());
                }

                w.WriteEndArray();
                Nullable(w, "current", f.CurrentLowest);
                Nullable(w, "typical", f.TypicalPrice);
                Nullable(w, "target", f.TargetPrice);
                Nullable(w, "dataAgeSeconds", f.DataAge is { } age ? (long)age.TotalSeconds : null);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            return null;
        });

    /// <summary>Watch list JSON.</summary>
    /// <returns>JSON.</returns>
    public string GetWatchList()
    {
        try
        {
            var entries = _query.GetWatchList();
            return Write(w =>
            {
                w.WriteStartArray();
                foreach (var e in entries)
                {
                    w.WriteStartObject();
                    w.WriteNumber("itemId", e.ItemId);
                    w.WriteString("world", e.Scope.Name);
                    w.WriteString("scopeKind", e.Scope.Kind.ToString());
                    w.WriteString("quality", e.Quality.ToString());
                    Nullable(w, "target", e.TargetPrice);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
            });
        }
        catch (Exception)
        {
            return FailJson(Failed);
        }
    }

    /// <summary>
    /// Watches an item on the home world, with no target price and no note. If the item already has an entry there,
    /// whatever its quality, nothing changes. Call it on the thread that draws the window.
    /// </summary>
    /// <param name="itemId">The base item id.</param>
    /// <param name="quality">Nq, Hq or Either, case-insensitive; empty means Either.</param>
    /// <returns>JSON with <c>result</c> "Added" or "AlreadyWatched", or the failure object.</returns>
    public string AddToWatchList(uint itemId, string quality)
    {
        try
        {
            if (_watch is null)
            {
                return FailJson("The LunaGilTracker watch list is not available.");
            }

            if (itemId == 0)
            {
                return FailJson("That is not a valid item.");
            }

            WatchQuality? wanted = (quality ?? string.Empty).Trim().ToUpperInvariant() switch
            {
                "NQ" => WatchQuality.Nq,
                "HQ" => WatchQuality.Hq,
                "EITHER" or "" => WatchQuality.Either,
                _ => null,
            };
            if (wanted is not { } q)
            {
                return FailJson("The quality must be Nq, Hq or Either.");
            }

            if (_watch.IsReadOnly)
            {
                return FailJson("The watch list is read-only right now.");
            }

            var home = (_worlds.HomeWorldName ?? string.Empty).Trim();
            if (home.Length == 0)
            {
                return FailJson("Log in to a character so LunaGilTracker knows your home world.");
            }

            // A blank world name is an entry loaded before login; it means the home world too.
            var scope = new MarketScope(ScopeKind.World, home);
            if (_watch.Entries.Any(e => e.ItemId == itemId
                && (e.Scope == scope || (e.Scope.Kind == ScopeKind.World && string.IsNullOrWhiteSpace(e.Scope.Name)))))
            {
                return AddJson(itemId, "AlreadyWatched");
            }

            // No name: the watch list resolves the home world itself, as the window's add box does.
            var added = _watch.Add(itemId, q, ScopeKind.World, null, null);
            if (!added.Ok)
            {
                return FailJson("LunaGilTracker could not add that item on your home world.");
            }

            try
            {
                _watchListChanged?.Invoke();
            }
            catch (Exception)
            {
                // The entry is saved; a window that could not be told redraws on its own timer.
            }

            return AddJson(itemId, "Added");
        }
        catch (Exception)
        {
            return FailJson("LunaGilTracker could not save the watch list.");
        }
    }

    private static string AddJson(uint itemId, string result) =>
        Write(w =>
        {
            w.WriteStartObject();
            w.WriteBoolean("ok", true);
            w.WriteString("message", string.Empty);
            w.WriteNumber("itemId", itemId);
            w.WriteString("result", result);
            w.WriteEndObject();
        });

    private static string FailJson(string message) =>
        Write(w =>
        {
            w.WriteStartObject();
            w.WriteBoolean("ok", false);
            w.WriteString("message", message);
            w.WriteEndObject();
        });

    private static string Write(Action<Utf8JsonWriter> body)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            body(w);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Nullable(Utf8JsonWriter w, string name, long? value)
    {
        if (value is { } v)
        {
            w.WriteNumber(name, v);
        }
        else
        {
            w.WriteNull(name);
        }
    }

    private static string Fail(string message) => message;

    private static void Header(Utf8JsonWriter w, uint itemId, MarketScope scope)
    {
        w.WriteBoolean("ok", true);
        w.WriteString("message", string.Empty);
        w.WriteNumber("itemId", itemId);
        w.WriteString("world", scope.Name);
        w.WriteString("scopeKind", scope.Kind.ToString());
        w.WriteString("scopeName", scope.Name);
    }

    private string Run(uint itemId, string? scopeKind, string? scopeName, Func<Utf8JsonWriter, MarketScope, string?> body)
    {
        try
        {
            if (!TryScope(scopeKind, scopeName, out var scope, out var error))
            {
                return FailJson(error);
            }

            string? failure = null;
            var json = Write(w =>
            {
                w.WriteStartObject();
                failure = body(w, scope);
                if (failure is null)
                {
                    w.WriteEndObject();
                }
            });
            return failure is null ? json : FailJson(failure);
        }
        catch (Exception)
        {
            return FailJson(Failed);
        }
    }

    private bool TryScope(string? kindText, string? nameText, out MarketScope scope, out string error)
    {
        scope = default;
        error = string.Empty;
        var kind = (kindText ?? string.Empty).Trim();
        var name = (nameText ?? string.Empty).Trim();
        ScopeKind parsed;
        if (kind.Length == 0)
        {
            parsed = ScopeKind.World;
        }
        else if (!Enum.TryParse(kind, ignoreCase: true, out parsed) || !Enum.IsDefined(parsed))
        {
            error = "The scope kind must be World, DataCenter or Region.";
            return false;
        }

        if (name.Length == 0)
        {
            if (parsed != ScopeKind.World)
            {
                error = "A data center or region needs a name.";
                return false;
            }

            var home = _worlds.HomeWorldName;
            if (string.IsNullOrWhiteSpace(home))
            {
                error = "Log in to a character so LunaGilTracker knows your home world.";
                return false;
            }

            name = home.Trim();
        }

        scope = new MarketScope(parsed, name);
        return true;
    }
}
