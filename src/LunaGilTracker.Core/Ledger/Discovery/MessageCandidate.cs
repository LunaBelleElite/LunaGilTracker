namespace LunaGilTracker.Core.Ledger.Discovery;

/// <summary>A game message seen near a gil change nothing explained. Numbers only: no names, no chat text.</summary>
/// <param name="At">When the message arrived.</param>
/// <param name="LogMessageId">The log message row id.</param>
/// <param name="IntParams">The message's integer parameters, at most <see cref="MaxParams"/>; null marks a parameter that was not a number.</param>
/// <param name="GilDelta">The gil change it was seen near, signed.</param>
/// <param name="SecondsOffset">Seconds from the gil change to the message; negative when the message came first.</param>
public sealed record MessageCandidate(
    DateTimeOffset At,
    uint LogMessageId,
    IReadOnlyList<int?> IntParams,
    long GilDelta,
    double SecondsOffset)
{
    /// <summary>The most parameters kept.</summary>
    public const int MaxParams = 8;

    /// <summary>Builds a candidate, keeping only the first <see cref="MaxParams"/> parameters.</summary>
    /// <param name="at">When the message arrived.</param>
    /// <param name="logMessageId">The row id.</param>
    /// <param name="intParams">The integer parameters.</param>
    /// <param name="gilDelta">The gil change.</param>
    /// <param name="secondsOffset">Seconds from the gil change to the message.</param>
    /// <returns>The candidate.</returns>
    public static MessageCandidate Create(DateTimeOffset at, uint logMessageId, IEnumerable<int?> intParams, long gilDelta, double secondsOffset) =>
        new(at, logMessageId, intParams.Take(MaxParams).ToArray(), gilDelta, secondsOffset);
}
