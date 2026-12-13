namespace LunaGilTracker.Core.Ledger.Discovery;

/// <summary>A capped, newest-last log of candidate messages for one character.</summary>
public sealed class MessageCandidateLog
{
    /// <summary>The most lines kept; the oldest are dropped.</summary>
    public const int MaxLines = 200;

    /// <summary>Two identical candidates this close together (seconds, inclusive) count once.</summary>
    public const double CollapseSeconds = 2;

    private readonly List<MessageCandidate> _lines = new();

    /// <summary>An empty log.</summary>
    public MessageCandidateLog()
    {
    }

    /// <summary>A log holding lines read from a file, in order.</summary>
    /// <param name="lines">The lines; only the newest <see cref="MaxLines"/> are kept. Nothing is collapsed.</param>
    public MessageCandidateLog(IEnumerable<MessageCandidate> lines)
    {
        foreach (var l in lines)
        {
            Append(l);
        }
    }

    /// <summary>The kept lines, newest last.</summary>
    public IReadOnlyList<MessageCandidate> Lines => _lines;

    /// <summary>Adds a line unless an identical one (same id, parameters and delta) is within <see cref="CollapseSeconds"/>.</summary>
    /// <param name="candidate">The candidate; parameters beyond <see cref="MessageCandidate.MaxParams"/> are dropped.</param>
    /// <returns>True when added; false when it collapsed into an existing line.</returns>
    public bool Add(MessageCandidate candidate)
    {
        var c = Normalize(candidate);
        foreach (var l in _lines)
        {
            if (l.LogMessageId == c.LogMessageId
                && l.GilDelta == c.GilDelta
                && l.IntParams.SequenceEqual(c.IntParams)
                && Math.Abs((l.At - c.At).TotalSeconds) <= CollapseSeconds)
            {
                return false;
            }
        }

        Append(c);
        return true;
    }

    /// <summary>How many kept lines carry a message id.</summary>
    /// <param name="logMessageId">The row id.</param>
    /// <returns>The count.</returns>
    public int CountOf(uint logMessageId) => _lines.Count(l => l.LogMessageId == logMessageId);

    private static MessageCandidate Normalize(MessageCandidate c) =>
        c.IntParams.Count <= MessageCandidate.MaxParams ? c : c with { IntParams = c.IntParams.Take(MessageCandidate.MaxParams).ToArray() };

    private void Append(MessageCandidate c)
    {
        _lines.Add(Normalize(c));
        if (_lines.Count > MaxLines)
        {
            _lines.RemoveRange(0, _lines.Count - MaxLines);
        }
    }
}
