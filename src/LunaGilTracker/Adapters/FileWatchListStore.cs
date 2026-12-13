using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.WatchList;

namespace LunaGilTracker.Adapters;

/// <summary>The watch list as <c>watchlist.json</c> in the plugin config folder. File handling only.</summary>
public sealed class FileWatchListStore : IWatchListStore
{
    private readonly string _path;
    private readonly IClock _clock;

    /// <summary>Creates the store.</summary>
    /// <param name="baseDirectory">The plugin config folder.</param>
    /// <param name="clock">The clock, used to stamp a .bad name when the plain one is taken.</param>
    public FileWatchListStore(string baseDirectory, IClock clock)
    {
        _path = Path.Combine(baseDirectory, "watchlist.json");
        _clock = clock;
    }

    /// <inheritdoc />
    public string? Read() => AtomicFile.ReadOrNull(_path);

    /// <summary>
    /// Replaces the file. A file written by a newer format is never overwritten (throws <see cref="InvalidOperationException"/>);
    /// an unreadable one is first moved to a free .bad name.
    /// </summary>
    /// <param name="json">The new content.</param>
    public void Write(string json)
    {
        var existing = AtomicFile.ReadOrNull(_path);
        if (existing is not null)
        {
            var status = WatchListCodec.Decode(existing).Status;
            if (status == WatchListLoadStatus.NewerFormat)
            {
                throw new InvalidOperationException("Refusing to overwrite a watch list written by a newer format: " + _path);
            }

            if (status == WatchListLoadStatus.Corrupt)
            {
                AtomicFile.MoveToBad(_path, _clock.UtcNow);
            }
        }

        AtomicFile.Write(_path, json);
    }
}
