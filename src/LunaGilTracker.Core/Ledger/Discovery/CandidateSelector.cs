using LunaGilTracker.Core.Ledger.Inference;

namespace LunaGilTracker.Core.Ledger.Discovery;

/// <summary>Decides which messages near an unmatched gil change are worth logging.</summary>
public static class CandidateSelector
{
    /// <summary>
    /// The amount rule: true when any integer parameter equals the delta or its absolute value, or the absolute delta is the sum
    /// of two different parameters. A zero delta matches nothing; null parameters are skipped.
    /// </summary>
    /// <param name="intParams">The message's integer parameters.</param>
    /// <param name="delta">The gil change.</param>
    /// <returns>True when the numbers fit the change.</returns>
    public static bool ParametersMatch(IReadOnlyList<int?> intParams, long delta)
    {
        if (delta == 0)
        {
            return false;
        }

        var abs = delta == long.MinValue ? long.MaxValue : Math.Abs(delta);
        for (var i = 0; i < intParams.Count; i++)
        {
            if (intParams[i] is not { } a)
            {
                continue;
            }

            if (a == delta || a == abs)
            {
                return true;
            }

            for (var j = i + 1; j < intParams.Count; j++)
            {
                if (intParams[j] is { } b && (long)a + b == abs)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Relevant when <see cref="ParametersMatch"/> fits, or the id is not a row in the cause map (so new reward or fee types show up).</summary>
    /// <param name="logMessageId">The row id.</param>
    /// <param name="intParams">The message's integer parameters.</param>
    /// <param name="delta">The gil change.</param>
    /// <returns>True when the message should be logged.</returns>
    public static bool IsRelevant(uint logMessageId, IReadOnlyList<int?> intParams, long delta) =>
        !GilCauseMap.KnownIds.Contains(logMessageId) || ParametersMatch(intParams, delta);
}
