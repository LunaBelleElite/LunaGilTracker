namespace LunaGilTracker.Core.Ledger.Sync;

/// <summary>One sync file found in the export folder.</summary>
/// <param name="Path">The full path.</param>
/// <param name="Name">The file name, without the folder.</param>
/// <param name="Bytes">The size in bytes.</param>
/// <param name="ModifiedUtc">When the file was last written (UTC).</param>
public sealed record SyncFileInfo(string Path, string Name, long Bytes, DateTimeOffset ModifiedUtc);

/// <summary>The outcome of reading one sync file from disk.</summary>
/// <param name="Text">The file's text; null when it could not be read.</param>
/// <param name="Error">A player-readable reason when it could not be read; null on success.</param>
public sealed record SyncFileRead(string? Text, string? Error);

/// <summary>
/// Finds the sync files in a folder and reads one into text. Neither call throws: a folder that is missing or a file that cannot be read
/// gives an empty list or an error message, so the dialog that calls them never has to guard.
/// </summary>
public static class SyncFileCatalog
{
    /// <summary>The largest sync file that is read, in bytes. A bigger file is refused with a message.</summary>
    public const long MaxBytes = 64L * 1024 * 1024;

    /// <summary>Lists the <c>.lgtsync</c> files directly inside a folder, newest first (ties by name, case ignored).</summary>
    /// <param name="directory">The folder; null, blank or missing gives an empty list.</param>
    /// <returns>The files found.</returns>
    public static IReadOnlyList<SyncFileInfo> List(string? directory)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                return Array.Empty<SyncFileInfo>();
            }

            var found = new List<SyncFileInfo>();
            foreach (var path in Directory.EnumerateFiles(directory))
            {
                var name = Path.GetFileName(path);
                if (!name.EndsWith(SyncFileCodec.Extension, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    var info = new FileInfo(path);
                    found.Add(new SyncFileInfo(path, name, info.Length, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero)));
                }
                catch (Exception)
                {
                    // A file that vanished or cannot be inspected is left out of the list.
                }
            }

            return found.OrderByDescending(f => f.ModifiedUtc).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception)
        {
            return Array.Empty<SyncFileInfo>();
        }
    }

    /// <summary>Reads a sync file as UTF-8 text. A file over <see cref="MaxBytes"/> is refused before it is read.</summary>
    /// <param name="path">The file's full path.</param>
    /// <returns>The text, or an error message.</returns>
    public static SyncFileRead Read(string path)
    {
        try
        {
            var length = new FileInfo(path).Length;
            if (length > MaxBytes)
            {
                return new SyncFileRead(null, "This file is larger than " + (MaxBytes / (1024 * 1024)) + " MB, so it was not read.");
            }

            return new SyncFileRead(File.ReadAllText(path, new System.Text.UTF8Encoding(false)), null);
        }
        catch (Exception ex)
        {
            return new SyncFileRead(null, "The file could not be read: " + ex.Message);
        }
    }
}
