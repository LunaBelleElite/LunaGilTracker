using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.History;
using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Backfill;

/// <summary>One world that could not be written.</summary>
/// <param name="World">The world.</param>
/// <param name="Outcome">The writer's outcome, or null when an exception stopped it.</param>
/// <param name="Detail">Plain text of why.</param>
public sealed record BackfillWriteProblem(string World, HistoryWriteOutcome? Outcome, string Detail);

/// <summary>What writing one response did.</summary>
/// <param name="WorldsWritten">The worlds whose file was written.</param>
/// <param name="Problems">The worlds that were not written.</param>
/// <param name="SummariesWritten">Daily summaries written.</param>
/// <param name="SalesAdded">Own-world sales added.</param>
/// <param name="DuplicateSalesSkipped">Own-world sales skipped as already stored.</param>
public sealed record BackfillWriteResult(
    IReadOnlyList<string> WorldsWritten,
    IReadOnlyList<BackfillWriteProblem> Problems,
    int SummariesWritten,
    int SalesAdded,
    int DuplicateSalesSkipped)
{
    /// <summary>True when nothing went wrong, so the pair's state may be updated.</summary>
    public bool AllWritten => Problems.Count == 0;
}

/// <summary>
/// Writes a <see cref="DaySummary"/> idempotently, one world file at a time, through
/// <see cref="HistoryWriter.AddGuarded"/> (so a newer-format or unreadable file is never written over; see D4 and D5).
/// </summary>
/// <remarks>
/// <para>A summary replaces: the stored <see cref="RollupKind.MarketSales"/> line for the same (quality, day) is passed as a
/// removal and the new one as an addition, so fetching the same days twice leaves one line per (world, quality, day). A day
/// the response did not mention is not touched.</para>
/// <para>An own-world fetched sale is skipped when a stored <see cref="SaleLine"/> of any source has the same quality, unit
/// price, quantity and sold-at second; each stored sale matches at most one fetched sale, so two real sales in one second
/// both survive and a re-fetch adds none. The stored lines are read just before the guarded add; another writer adding a
/// sale in between is not seen, which can at worst leave one duplicate that the read side never doubles (it takes the
/// largest candidate per day).</para>
/// <para>One world failing (a newer-format file, a read-only outcome, an exception from the store) is reported in the result
/// and never stops the others. Nothing here reads a clock.</para>
/// </remarks>
public sealed class BackfillWriter
{
    private readonly HistoryWriter _writer;
    private readonly IHistoryStore _store;
    private readonly IHistoryFileGuard _guard;

    /// <summary>Creates a writer.</summary>
    /// <param name="writer">The history writer (it owns the per-item lock and the compaction).</param>
    /// <param name="store">The store, read for the lines to replace and to dedupe against.</param>
    /// <param name="guard">The file guard of the store.</param>
    public BackfillWriter(HistoryWriter writer, IHistoryStore store, IHistoryFileGuard guard)
    {
        _writer = writer;
        _store = store;
        _guard = guard;
    }

    /// <summary>Writes a summary, world by world.</summary>
    /// <param name="summary">The summary.</param>
    /// <param name="settings">The retention settings.</param>
    /// <returns>What was written and what was not.</returns>
    public BackfillWriteResult Write(DaySummary summary, RuleSettings settings)
    {
        var written = new List<string>();
        var problems = new List<BackfillWriteProblem>();
        int summaries = 0, added = 0, skipped = 0;
        foreach (var original in summary.Worlds)
        {
            var world = original;
            try
            {
                var scope = new MarketScope(ScopeKind.World, world.WorldName);
                var stored = _store.ReadItem(scope, summary.ItemId);
                world = AgeLikeTheCompactor(world, stored, settings);
                var removals = stored
                    .OfType<DayLine>()
                    .Where(d => d.Rollup.Kind == RollupKind.MarketSales
                        && world.Days.Any(n => n.Quality == d.Rollup.Quality && n.Day == d.Rollup.Day))
                    .Cast<HistoryLine>()
                    .ToList();
                var (newSales, dupes) = WithoutStored(world.Sales, stored);

                var additions = new List<HistoryLine>();
                additions.AddRange(world.Days.Select(d => (HistoryLine)new DayLine(d)));
                additions.AddRange(newSales.Select(s => (HistoryLine)new SaleLine(s)));
                if (additions.Count == 0)
                {
                    skipped += dupes;
                    continue;
                }

                var outcome = _writer.AddGuarded(_guard, scope, summary.ItemId, additions, settings, removals);
                if (outcome == HistoryWriteOutcome.Written)
                {
                    written.Add(world.WorldName);
                    summaries += world.Days.Count;
                    added += newSales.Count;
                    skipped += dupes;
                }
                else
                {
                    problems.Add(new BackfillWriteProblem(world.WorldName, outcome, outcome.ToString()));
                }
            }
            // Any store failure is that world's problem and never leaves the check (review R6/N6, 2026-12-11; before only IO,
            // access, invalid-operation and argument exceptions were caught). Cancellation is the one thing that must get out.
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                problems.Add(new BackfillWriteProblem(world.WorldName, null, ex.Message));
            }
        }

        return new BackfillWriteResult(written, problems, summaries, added, skipped);
    }

    // Review R7 (2026-12-11): the summarizer judges "recent" by the clock, but the compactor that runs on this write judges it by
    // the later of the clock and the newest stored stamp (a future-stamped line makes it later). A sale the summarizer kept as a
    // line would then be rolled into a Sales rollup on write, and writing the same fetch again would find no line to dedupe
    // against and merge it into the rollup a second time. So the sales the compactor is about to age are written as daily
    // summaries instead, which a re-write replaces: the day can then only ever be counted once.
    private WorldSummary AgeLikeTheCompactor(WorldSummary world, IReadOnlyList<HistoryLine> stored, RuleSettings settings)
    {
        if (world.Sales.Count == 0)
        {
            return world;
        }

        var effective = _writer.EffectiveNow(stored.Concat(world.Sales.Select(s => (HistoryLine)new SaleLine(s))));
        // Review2 R4 (2026-12-11): a day already rolled up (a Sales rollup or a MarketSales summary, neither of which carries a
        // stamp to protect it) is authoritative: the sales of that (quality, day) are written as a summary that replaces, never as
        // lines the compactor would merge into the rollup a second time.
        var rolled = stored.OfType<DayLine>()
            .Where(d => d.Rollup.Kind is RollupKind.Sales or RollupKind.MarketSales)
            .Select(d => (d.Rollup.Quality, d.Rollup.Day))
            .ToHashSet();
        var aged = world.Sales
            .Where(s => rolled.Contains((s.Quality, DateOnly.FromDateTime(s.SoldAt.UtcDateTime)))
                || !HistoryCompactor.IsFullResolutionSaleDay(DateOnly.FromDateTime(s.SoldAt.UtcDateTime), effective, settings.FullResolutionDays))
            .ToList();
        if (aged.Count == 0)
        {
            return world;
        }

        var days = world.Days
            .Concat(DaySummarizer.SummarizeAged(aged, aged.Max(s => s.CapturedAt)))
            .OrderBy(d => d.Day).ThenBy(d => d.Quality)
            .ToList();
        return new WorldSummary(world.WorldName, days, world.Sales.Where(s => !aged.Contains(s)).ToList());
    }

    private static (List<SaleRecord> New, int Duplicates) WithoutStored(IReadOnlyList<SaleRecord> fetched, IReadOnlyList<HistoryLine> stored)
    {
        var counts = new Dictionary<(Quality, long, long, int), int>();
        foreach (var line in stored.OfType<SaleLine>())
        {
            var k = Key(line.Sale);
            counts[k] = counts.GetValueOrDefault(k) + 1;
        }

        var fresh = new List<SaleRecord>();
        var dupes = 0;
        foreach (var sale in fetched)
        {
            var k = Key(sale);
            if (counts.GetValueOrDefault(k) > 0)
            {
                counts[k]--;
                dupes++;
            }
            else
            {
                fresh.Add(sale);
            }
        }

        return (fresh, dupes);
    }

    // Quality, sold-at as whole seconds since the epoch (floor, so 10:00:05.4 and 10:00:05.0 agree), unit price, quantity.
    private static (Quality, long, long, int) Key(SaleRecord s) =>
        (s.Quality, s.SoldAt.ToUnixTimeSeconds(), s.UnitPrice, s.Quantity);
}
