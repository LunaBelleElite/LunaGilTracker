using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Views;

/// <summary>One reward entry and its group.</summary>
/// <param name="Entry">The entry's current revision.</param>
/// <param name="Group">Its group.</param>
public sealed record RewardRow(LedgerEntry Entry, RewardGroup Group);

/// <summary>The subtotal of one reward group.</summary>
/// <param name="Group">The group.</param>
/// <param name="Count">How many entries.</param>
/// <param name="Gil">Their signed gil, summed without overflow.</param>
public sealed record RewardGroupTotal(RewardGroup Group, int Count, long Gil);

/// <summary>The Rewards tab's data.</summary>
/// <param name="Rows">Grouped in group order, each group ordered by time.</param>
/// <param name="Groups">One subtotal per group, in group order, empty groups included.</param>
/// <param name="Count">Entries in all groups.</param>
/// <param name="Gil">Gil in all groups.</param>
public sealed record RewardsView(IReadOnlyList<RewardRow> Rows, IReadOnlyList<RewardGroupTotal> Groups, int Count, long Gil);

/// <summary>Builds the rewards view.</summary>
public static class RewardsViews
{
    /// <summary>
    /// Live entries of the query's character labelled as a reward, inside its range, grouped by the message that labelled them.
    /// The venue filter does not apply: a reward has no venue.
    /// </summary>
    /// <param name="revisions">Every revision.</param>
    /// <param name="query">Whose ledger, which range and which direction.</param>
    /// <returns>The view.</returns>
    public static RewardsView Build(IEnumerable<LedgerEntry> revisions, LedgerViewQuery query)
    {
        var rewards = LedgerViews.Current(revisions)
            .Where(e => e.Character.Equals(query.Character)
                && e.Label == GilLabel.Reward
                && (query.From is null || e.At >= query.From)
                && (query.To is null || e.At < query.To))
            .Select(e => new RewardRow(e, RewardGroups.Of(e.LogMessageId)))
            .ToArray();
        var rows = new List<RewardRow>(rewards.Length);
        var groups = new List<RewardGroupTotal>();
        foreach (var group in Enum.GetValues<RewardGroup>())
        {
            var inGroup = rewards.Where(r => r.Group == group).ToArray();
            rows.AddRange(query.NewestFirst
                ? inGroup.OrderByDescending(r => r.Entry.At).ThenByDescending(r => r.Entry.Id)
                : inGroup.OrderBy(r => r.Entry.At).ThenBy(r => r.Entry.Id));
            groups.Add(new RewardGroupTotal(group, inGroup.Length, Saturating.Sum(inGroup.Select(r => r.Entry.GilDelta ?? 0))));
        }

        return new RewardsView(rows, groups, rewards.Length, Saturating.Sum(groups.Select(g => g.Gil)));
    }
}
