using System.Collections.Concurrent;
using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.History;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Adapters;

/// <summary>
/// History files on disk under <c>&lt;base directory&gt;/history</c>, laid out by <see cref="HistoryPaths"/>.
/// File handling only: the .bad and newer-format decisions belong to the history writer.
/// </summary>
public sealed class JsonLinesHistoryStore : IHistoryStore, IHistoryFileGuard
{
    private readonly string _baseDir;
    private readonly IClock _clock;
    private readonly ConcurrentDictionary<string, HistoryReadReport> _reports = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates the store.</summary>
    /// <param name="baseDirectory">The plugin config folder that holds <c>history/</c>.</param>
    /// <param name="clock">The clock, used to stamp a .bad name when the plain one is taken.</param>
    public JsonLinesHistoryStore(string baseDirectory, IClock clock)
    {
        _baseDir = baseDirectory;
        _clock = clock;
    }

    /// <inheritdoc />
    public IReadOnlyList<HistoryLine> ReadItem(MarketScope scope, uint itemId)
    {
        var path = PathOf(scope, itemId);
        var text = AtomicFile.ReadOrNull(path);
        if (text is null)
        {
            _reports.TryRemove(path, out _);
            return Array.Empty<HistoryLine>();
        }

        var result = HistoryCodec.Decode(text);
        _reports[path] = result.Report;
        return result.Lines;
    }

    /// <summary>Replaces one item's file. Throws <see cref="InvalidOperationException"/> rather than overwrite a file written by a newer format.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="lines">The full new content.</param>
    public void WriteItem(MarketScope scope, uint itemId, IReadOnlyList<HistoryLine> lines)
    {
        var path = PathOf(scope, itemId);
        var existing = AtomicFile.ReadOrNull(path);
        if (existing is not null && HistoryCodec.Decode(existing).Report.Status == HistoryReadStatus.NewerFormat)
        {
            throw new InvalidOperationException("Refusing to overwrite a history file written by a newer format: " + path);
        }

        AtomicFile.Write(path, HistoryCodec.Encode(scope, itemId, lines));
        _reports.TryRemove(path, out _);
    }

    /// <inheritdoc />
    public IEnumerable<(MarketScope Scope, uint ItemId)> ListItems()
    {
        var root = Path.Combine(_baseDir, "history");
        if (!Directory.Exists(root))
        {
            yield break;
        }

        foreach (var file in Directory.EnumerateFiles(root, "*.jsonl", SearchOption.AllDirectories))
        {
            string? header;
            try
            {
                using var reader = new StreamReader(file);
                header = reader.ReadLine();
            }
            catch (IOException)
            {
                continue;
            }

            if (header is null)
            {
                continue;
            }

            var result = HistoryCodec.Decode(header);
            if (result.Report.Status == HistoryReadStatus.Ok && result.Scope is { } scope && result.ItemId is { } id)
            {
                yield return (scope, id);
            }
        }
    }

    /// <inheritdoc />
    public HistoryReadReport? LastReadReport(MarketScope scope, uint itemId) =>
        _reports.TryGetValue(PathOf(scope, itemId), out var report) ? report : null;

    /// <inheritdoc />
    public void MakeBadCopy(MarketScope scope, uint itemId) => AtomicFile.CopyToBad(PathOf(scope, itemId), _clock.UtcNow);

    /// <inheritdoc />
    public void SetAside(MarketScope scope, uint itemId)
    {
        var path = PathOf(scope, itemId);
        AtomicFile.MoveToBad(path, _clock.UtcNow);
        _reports.TryRemove(path, out _);
    }

    private string PathOf(MarketScope scope, uint itemId) =>
        Path.Combine(_baseDir, HistoryPaths.File(scope, itemId).Replace('/', Path.DirectorySeparatorChar));
}
