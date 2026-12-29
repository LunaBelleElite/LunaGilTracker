using System.Globalization;

namespace LunaGilTracker.Core.Ledger.Inference;

/// <summary>What became of one processed retainer visit (or one part of a cut visit); for the diagnostic log only.</summary>
public enum RetainerVisitOutcome
{
    /// <summary>No earlier record matched, so a new record was stored.</summary>
    New,

    /// <summary>An earlier record matched and was replaced by this visit's look (a sale may or may not have been inferred).</summary>
    Refreshed,

    /// <summary>A look without a name matched a record that has one; nothing was stored (sweep M3).</summary>
    DroppedNamelessMatchedNamed,

    /// <summary>Several records held the look's gil and tied on shared listings; nothing was stored (C3).</summary>
    DroppedTie,

    /// <summary>A record held the look's gil but shared no listing with it and nothing else matched; nothing was stored (C2).</summary>
    DroppedSameGilNoOverlap,
}

/// <summary>One processed visit part, as the diagnostic log reports it. Numbers only: no name, id or item.</summary>
/// <param name="Looks">How many looks the part held.</param>
/// <param name="Outcome">What became of it.</param>
/// <param name="Records">How many retainer records were stored after it was processed.</param>
/// <param name="SalesRefused">How many inferred sales were not recorded because the gil did not fit the gone listings' prices
/// (fix stack 2b, 2026-12-12).</param>
/// <param name="GilBefore">The retainer's stored gil before this part, or null when unknown (first look, or nothing stored).</param>
/// <param name="GilAfter">The gil stored for the retainer by this part, or null when unknown.</param>
public sealed record RetainerPartReport(
    int Looks, RetainerVisitOutcome Outcome, int Records, int SalesRefused = 0, long? GilBefore = null, long? GilAfter = null);

/// <summary>What a single look could say about which retainer it was.</summary>
public enum RetainerLookIdentity
{
    /// <summary>Neither a name nor an id was read.</summary>
    None,

    /// <summary>Only a name was read.</summary>
    Name,

    /// <summary>Only an id was read.</summary>
    Id,

    /// <summary>Both a name and an id were read.</summary>
    NameAndId,
}

/// <summary>Why a look carries a note in the diagnostic log.</summary>
public enum RetainerLookNote
{
    /// <summary>Nothing: the look was passed on.</summary>
    None,

    /// <summary>Both the gil and the listings were empty, so the look was not passed on.</summary>
    Empty,

    /// <summary>Reading the active retainer threw; the look was passed on without an identity.</summary>
    IdentityReadFailed,
}

/// <summary>
/// Formats the two diagnostic lines about retainer looks and visits. The inputs are enums, booleans and numbers only, so a
/// line can never carry a retainer name, an id or an item. The only gil is the retainer's, on the visit line.
/// </summary>
public static class RetainerDiagnostics
{
    /// <summary>The line for one look at a retainer.</summary>
    /// <param name="identity">What the look could say about who the retainer was.</param>
    /// <param name="gilRead">True when the retainer's gil was read.</param>
    /// <param name="listings">How many market listings were read.</param>
    /// <param name="note">Whether the look was skipped, or the identity read failed.</param>
    /// <param name="check">Whether the selected retainer was checked against the look's gil and listing count (OI-114/115).</param>
    /// <param name="via">Where the identity came from.</param>
    /// <param name="retried">How many extra identity reads the look waited for.</param>
    /// <returns>The log line.</returns>
    public static string LookLine(
        RetainerLookIdentity identity, bool gilRead, int listings, RetainerLookNote note, RetainerIdentityCheck check, RetainerIdentityVia via, int retried) =>
        "[LGT] retainer look: identity=" + (identity switch
        {
            RetainerLookIdentity.None => "none",
            RetainerLookIdentity.Name => "name",
            RetainerLookIdentity.Id => "id",
            RetainerLookIdentity.NameAndId => "name+id",
            _ => throw new ArgumentOutOfRangeException(nameof(identity)),
        })
        + " gilRead=" + (gilRead ? "true" : "false")
        + " listings=" + listings.ToString(CultureInfo.InvariantCulture)
        + " skipped=" + (note switch
        {
            RetainerLookNote.None => "none",
            RetainerLookNote.Empty => "empty",
            RetainerLookNote.IdentityReadFailed => "identity-read-failed",
            _ => throw new ArgumentOutOfRangeException(nameof(note)),
        })
        + " validated=" + (check switch
        {
            RetainerIdentityCheck.NotApplicable => "na",
            RetainerIdentityCheck.Validated => "true",
            RetainerIdentityCheck.Stale => "false",
            _ => throw new ArgumentOutOfRangeException(nameof(check)),
        })
        + " via=" + (via switch
        {
            RetainerIdentityVia.None => "none",
            RetainerIdentityVia.Active => "active",
            RetainerIdentityVia.Roster => "roster",
            _ => throw new ArgumentOutOfRangeException(nameof(via)),
        })
        + " retried=" + retried.ToString(CultureInfo.InvariantCulture);

    /// <summary>The line for one processed visit part.</summary>
    /// <param name="part">The part's report.</param>
    /// <returns>The log line.</returns>
    public static string VisitLine(RetainerPartReport part) =>
        "[LGT] retainer visit: looks=" + part.Looks.ToString(CultureInfo.InvariantCulture)
        + " outcome=" + (part.Outcome switch
        {
            RetainerVisitOutcome.New => "new",
            RetainerVisitOutcome.Refreshed => "refreshed",
            RetainerVisitOutcome.DroppedNamelessMatchedNamed => "dropped-nameless-matched-named",
            RetainerVisitOutcome.DroppedTie => "dropped-tie",
            RetainerVisitOutcome.DroppedSameGilNoOverlap => "dropped-same-gil-no-overlap",
            _ => throw new ArgumentOutOfRangeException(nameof(part)),
        })
        + " records=" + part.Records.ToString(CultureInfo.InvariantCulture)
        // Fix stack 2b (2026-12-12): written only when a sale was refused.
        + (part.SalesRefused > 0 ? " sales-refused=" + part.SalesRefused.ToString(CultureInfo.InvariantCulture) : string.Empty)
        + " gil-before=" + Gil(part.GilBefore)
        + " gil-after=" + Gil(part.GilAfter);

    private static string Gil(long? gil) => gil?.ToString(CultureInfo.InvariantCulture) ?? "unknown";
}
