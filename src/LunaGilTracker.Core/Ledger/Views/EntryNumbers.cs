using System.Globalization;
using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>
/// The ledger number of each entry: its place when the character's entries are put in the order they were first recorded.
/// Pure and stable: the number comes only from the entry's first revision, so editing, deleting or restoring an entry never
/// changes it, and an entry recorded later always gets a larger number than every entry recorded before it.
/// </summary>
public static class EntryNumbers
{
    /// <summary>
    /// Numbers every entry of one character, deleted ones included, from 1 (recorded first) upward with no gaps. The order is the
    /// <see cref="LedgerEntry.RecordedAt"/> of each entry's first revision (its lowest revision number; the earlier written of two
    /// copies of that revision), and two entries first recorded at the same instant are ordered by their id text, so the result does
    /// not depend on the order the revisions arrive in. Only an entry recorded earlier than the existing ones (for example one copied in
    /// by a merge that keeps its recorded time) can move the numbers of later ones.
    /// </summary>
    /// <param name="revisions">Every revision of the ledger; other characters' entries are ignored.</param>
    /// <param name="character">Whose entries to number.</param>
    /// <returns>Entry id to number.</returns>
    public static IReadOnlyDictionary<Guid, int> Of(IEnumerable<LedgerEntry> revisions, CharacterKey character)
    {
        var firsts = revisions
            .Where(r => r.Character.Equals(character))
            .GroupBy(r => r.Id)
            .Select(g => g.OrderBy(r => r.Revision).ThenBy(r => r.RecordedAt).First())
            .OrderBy(f => f.RecordedAt)
            .ThenBy(f => f.Id.ToString("D"), StringComparer.Ordinal)
            .ToArray();
        var numbers = new Dictionary<Guid, int>(firsts.Length);
        for (var i = 0; i < firsts.Length; i++)
        {
            numbers[firsts[i].Id] = i + 1;
        }

        return numbers;
    }

    /// <summary>The number as shown, such as "#12".</summary>
    /// <param name="number">The entry's number.</param>
    /// <returns>A hash sign followed by the number.</returns>
    public static string Text(int number) => "#" + number.ToString(CultureInfo.InvariantCulture);

    /// <summary>The short form of an id: the first 8 characters of the id.</summary>
    /// <param name="id">The entry's id.</param>
    /// <returns>Eight lower-case hexadecimal characters.</returns>
    public static string ShortId(Guid id) => id.ToString("D", CultureInfo.InvariantCulture)[..8];

    /// <summary>The line the row tooltip and the history window show to name an entry, such as "Entry #12, id 1a2b3c4d".</summary>
    /// <param name="number">The entry's number.</param>
    /// <param name="id">The entry's id.</param>
    /// <returns>The line, without a trailing full stop.</returns>
    public static string IdLine(int number, Guid id) => "Entry " + Text(number) + ", id " + ShortId(id);
}
