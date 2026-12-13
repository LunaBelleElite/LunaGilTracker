using System.Text;
using LunaGilTracker.Core.History;

namespace LunaGilTracker.Adapters;

/// <summary>File handling shared by the stores: atomic replace, and the .bad copy or rename.</summary>
public static class AtomicFile
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    /// <summary>
    /// Writes <paramref name="text"/> to <c>&lt;path&gt;.tmp</c>, then moves it over <paramref name="path"/> through
    /// <see cref="SharedFile.Replace"/>, so it waits for reads of that file made through <see cref="SharedFile"/>. Creates the
    /// folder if needed.
    /// </summary>
    /// <remarks>The temporary file is written before any turn is taken, so two writes of the same file at once are not kept
    /// apart here. A write that fails throws and may leave the temporary file behind.</remarks>
    /// <param name="path">The target file.</param>
    /// <param name="text">The full new content.</param>
    public static void Write(string path, string text)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmp = path + ".tmp";
        var bytes = Utf8NoBom.GetBytes(text);
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            fs.Write(bytes, 0, bytes.Length);
            fs.Flush(true); // data reaches the disk before the rename, so a power cut cannot keep the rename without the data
        }

        SharedFile.Replace(tmp, path);
    }

    /// <summary>
    /// Reads a file as text, or returns null when it does not exist, through <see cref="SharedFile.ReadOrNull"/>: it waits
    /// while this process is replacing the same file, and a replace of that file waits until the read is done. Other files do
    /// not wait. Nothing here holds off another process.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <returns>The text, or null.</returns>
    public static string? ReadOrNull(string path) => SharedFile.ReadOrNull(path);

    /// <summary>Copies <paramref name="path"/> to a free .bad name and leaves the original.</summary>
    /// <param name="path">The file.</param>
    /// <param name="now">The time used if a stamped name is needed.</param>
    public static void CopyToBad(string path, DateTimeOffset now)
    {
        if (File.Exists(path))
        {
            File.Copy(path, BadFileNamer.Choose(path, now, ExistsAny));
        }
    }

    /// <summary>Moves <paramref name="path"/> to a free .bad name.</summary>
    /// <param name="path">The file.</param>
    /// <param name="now">The time used if a stamped name is needed.</param>
    public static void MoveToBad(string path, DateTimeOffset now)
    {
        if (File.Exists(path))
        {
            File.Move(path, BadFileNamer.Choose(path, now, ExistsAny));
        }
    }

    private static bool ExistsAny(string p) => File.Exists(p) || Directory.Exists(p);
}
