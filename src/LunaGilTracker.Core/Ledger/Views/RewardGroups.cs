namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>The group a gil reward belongs to, decided by the game message that labelled it.</summary>
public enum RewardGroup
{
    /// <summary>Leve turn-ins (probable, not verified in game).</summary>
    Leves,

    /// <summary>Duty rewards (probable, not verified in game).</summary>
    Duties,

    /// <summary>Every other reward, and any reward with no or an unknown message.</summary>
    OtherRewards,
}

/// <summary>
/// Maps the game message that labelled a reward to its <see cref="RewardGroup"/>. The one place to correct the grouping.
/// The game's messages cannot tell a quest from a leve; the leve and duty groups are probable, not verified in game.
/// </summary>
public static class RewardGroups
{
    /// <summary>The group of a reward.</summary>
    /// <param name="messageId">The game message that labelled it, or null when none did.</param>
    /// <returns>The group; an unknown or missing message is <see cref="RewardGroup.OtherRewards"/>.</returns>
    public static RewardGroup Of(uint? messageId) => messageId switch
    {
        1605 => RewardGroup.Leves,
        2163 or 2244 or 2246 => RewardGroup.Duties,
        _ => RewardGroup.OtherRewards,
    };

    /// <summary>The name shown for a group.</summary>
    /// <param name="group">The group.</param>
    /// <returns>The text.</returns>
    public static string Name(RewardGroup group) => group switch
    {
        RewardGroup.Leves => "Leves",
        RewardGroup.Duties => "Duties",
        _ => "Other rewards",
    };
}
