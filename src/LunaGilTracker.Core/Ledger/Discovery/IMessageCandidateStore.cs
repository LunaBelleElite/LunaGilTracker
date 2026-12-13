using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Discovery;

/// <summary>Where a character's candidate log is kept. Implementations never throw.</summary>
public interface IMessageCandidateStore
{
    /// <summary>Reads a character's log; a missing, unreadable or newer-format file gives an empty log.</summary>
    /// <param name="character">Whose log.</param>
    /// <returns>The log.</returns>
    MessageCandidateLog Load(CharacterKey character);

    /// <summary>Writes a character's log.</summary>
    /// <param name="character">Whose log.</param>
    /// <param name="log">The log to keep.</param>
    /// <returns>True when stored; false when not (a newer-format file is never overwritten, or an I/O failure the implementation logged).</returns>
    bool Save(CharacterKey character, MessageCandidateLog log);
}
