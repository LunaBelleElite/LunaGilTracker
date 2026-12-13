namespace LunaGilTracker.Core.Ledger.Discovery;

/// <summary>What reading the candidate log file gave.</summary>
/// <param name="Log">The log; empty when the file is missing, newer-format or has no readable header.</param>
/// <param name="NewerFormat">True when a newer build wrote the file; it must not be rewritten.</param>
/// <param name="CopyToBad">True when the file has text that a rewrite would lose, so a copy should be set aside as a .bad file.</param>
public sealed record MessageCandidateFileRead(MessageCandidateLog Log, bool NewerFormat, bool CopyToBad);

/// <summary>What saving the candidate log file should do.</summary>
/// <param name="Refused">True when the file on disk is newer-format: nothing is written.</param>
/// <param name="CopyToBadFirst">True when the file on disk would lose something (no readable header, or unreadable lines), so a .bad copy is kept first.</param>
/// <param name="Text">The new file text, or null when refused.</param>
public sealed record MessageCandidateFileSave(bool Refused, bool CopyToBadFirst, string? Text);

/// <summary>
/// The decisions behind a character's candidate log file, so the file store only moves bytes: a newer-format file is never
/// rewritten, and a file that would lose something on rewrite is copied aside first. Never throws.
/// </summary>
public static class MessageCandidateFile
{
    /// <summary>Reads the file's text.</summary>
    /// <param name="text">The file text, or null when there is no file.</param>
    /// <returns>The log and what to do about the file.</returns>
    public static MessageCandidateFileRead Read(string? text)
    {
        if (text is null)
        {
            return new MessageCandidateFileRead(new MessageCandidateLog(), false, false);
        }

        var d = MessageCandidateCodec.Decode(text);
        return new MessageCandidateFileRead(new MessageCandidateLog(d.Lines), d.NewerFormat, d.HeaderUnreadable || d.SkippedLines > 0);
    }

    /// <summary>Decides how to save a log over what the file holds now.</summary>
    /// <param name="existing">The file text now, or null when there is no file.</param>
    /// <param name="log">The log to save.</param>
    /// <returns>What to write, or that nothing may be written.</returns>
    public static MessageCandidateFileSave PlanSave(string? existing, MessageCandidateLog log)
    {
        var copy = false;
        if (existing is not null)
        {
            var d = MessageCandidateCodec.Decode(existing);
            if (d.NewerFormat)
            {
                return new MessageCandidateFileSave(true, false, null);
            }

            copy = d.HeaderUnreadable || d.SkippedLines > 0;
        }

        return new MessageCandidateFileSave(false, copy, MessageCandidateCodec.Encode(log.Lines));
    }
}
