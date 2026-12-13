using System.Text.Json;

namespace LunaGilTracker.Core.Ledger.Evidence;

/// <summary>What a small jsonl file's first line says.</summary>
internal enum HeaderVerdict : byte
{
    /// <summary>The file holds no text at all.</summary>
    Empty,

    /// <summary>A readable header of a format this build knows.</summary>
    Ok,

    /// <summary>A readable header of a newer format.</summary>
    Newer,

    /// <summary>Text, but no readable header.</summary>
    Unreadable,
}

/// <summary>Reads the <c>{"format":n}</c> first line shared by the small per-character jsonl files.</summary>
internal static class JsonlHeader
{
    /// <summary>Judges a header line. Never throws.</summary>
    /// <param name="text">The whole file text.</param>
    /// <param name="currentFormat">The format this build reads.</param>
    /// <param name="rest">The lines after the header; empty unless the verdict is Ok.</param>
    /// <returns>The verdict.</returns>
    public static HeaderVerdict Read(string text, int currentFormat, out string[] rest)
    {
        rest = Array.Empty<string>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return HeaderVerdict.Empty;
        }

        var lines = text.Split('\n');
        try
        {
            using var doc = JsonDocument.Parse(lines[0].TrimEnd('\r'));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("format", out var f)
                || f.ValueKind != JsonValueKind.Number
                || !f.TryGetInt32(out var format)
                || format < 1)
            {
                return HeaderVerdict.Unreadable;
            }

            if (format > currentFormat)
            {
                return HeaderVerdict.Newer;
            }

            rest = lines[1..];
            return HeaderVerdict.Ok;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return HeaderVerdict.Unreadable;
        }
    }
}
