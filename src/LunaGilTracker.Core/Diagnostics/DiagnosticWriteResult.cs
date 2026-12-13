namespace LunaGilTracker.Core.Diagnostics;

/// <summary>What happened when a diagnostic report was written.</summary>
/// <param name="Ok">True when the file was written.</param>
/// <param name="Path">The written file's full path; null when it failed.</param>
/// <param name="Error">Why it failed, in a few plain words; null when it worked.</param>
public sealed record DiagnosticWriteResult(bool Ok, string? Path, string? Error)
{
    /// <summary>A written report.</summary>
    /// <param name="path">The file's full path.</param>
    /// <returns>The result.</returns>
    public static DiagnosticWriteResult Written(string path) => new(true, path, null);

    /// <summary>A report that could not be written.</summary>
    /// <param name="error">Why.</param>
    /// <returns>The result.</returns>
    public static DiagnosticWriteResult Failed(string error) => new(false, null, string.IsNullOrWhiteSpace(error) ? "unknown error" : error);
}
