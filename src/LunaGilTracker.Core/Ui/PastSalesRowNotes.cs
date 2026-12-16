using LunaGilTracker.Core.CheckIn;

namespace LunaGilTracker.Core.Ui;

/// <summary>
/// The per-item row notes a past-sales run leaves on the watch list (1.11.0.0, 2026-12-15): before, a check built them from its own
/// summary; now the background runner (or a one-item run) does, from its <see cref="PastSalesResult"/>.
/// </summary>
public static class PastSalesRowNotes
{
    /// <summary>
    /// One entry per item the run really asked: its note, or null to clear an earlier note (the item went through clean). An item whose
    /// pairs were all skipped or never reached is absent, so its earlier note stays.
    /// </summary>
    /// <param name="result">What the run did.</param>
    /// <param name="today">The current UTC day.</param>
    /// <returns>Item id to the note, or null.</returns>
    public static IReadOnlyDictionary<uint, RowPastSales?> Build(PastSalesResult result, DateOnly today)
    {
        var notes = new Dictionary<uint, RowPastSales?>();
        foreach (var id in result.PairsAttempted.Select(p => p.ItemId).Distinct())
        {
            var failures = result.Failures.Where(f => f.Pair.ItemId == id).ToList();
            var truncations = result.Truncations.Where(t => t.Pair.ItemId == id)
                .Select(t => UiText.PastSalesTruncatedNote(t.Pair.Scope.Name, Math.Max(1, today.DayNumber - t.CoveredFrom.DayNumber + 1)))
                .ToList();
            if (failures.Count > 0)
            {
                var total = result.PairsAttempted.Count(p => p.ItemId == id);
                var tooltip = new List<string> { UiText.PastSalesFailedTooltip(failures[0].Kind) };
                tooltip.AddRange(truncations.Select(t => t + "."));
                notes[id] = new RowPastSales(UiText.PastSalesFailedNote(failures.Count, total), string.Join("\n", tooltip));
            }
            else if (truncations.Count > 0)
            {
                notes[id] = new RowPastSales(truncations[0], string.Join("\n", truncations.Select(t => t + ".")));
            }
            else
            {
                notes[id] = null;
            }
        }

        return notes;
    }
}
