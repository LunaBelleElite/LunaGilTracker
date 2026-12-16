using LunaGilTracker.Core.Abstractions;
using LunaGilTracker.Core.Backfill;
using LunaGilTracker.Core.Models;
using LunaGilTracker.Core.Universalis;

namespace LunaGilTracker.Core.CheckIn;

/// <summary>Why a past-sales run was started.</summary>
public enum PastSalesMode
{
    /// <summary>Started by itself after a check: only when "Fetch past sales" is on, skipping pairs fetched in the last 24 hours.</summary>
    Background = 0,

    /// <summary>The user asked for one item: whatever "Fetch past sales" says and whatever the 24-hour skip says.</summary>
    OneItemNow = 1,
}

/// <summary>Where a past-sales run is, for a progress line.</summary>
public enum PastSalesPhase
{
    /// <summary>Starting: working out the reach and what is due; nothing sent yet.</summary>
    Waiting = 0,

    /// <summary>About to send (or sending) the request for the data center in the report.</summary>
    Fetching = 1,

    /// <summary>The 10-second rest between two items; the report names the item about to start.</summary>
    Pausing = 2,

    /// <summary>The run ended (finished, cancelled or stopped); the figures are final.</summary>
    Done = 3,
}

/// <summary>How a past-sales run ended.</summary>
public enum PastSalesOutcome
{
    /// <summary>Every due pair was asked.</summary>
    Completed = 0,

    /// <summary>Another run was already going, so nothing was started.</summary>
    AlreadyRunning = 1,

    /// <summary>A background run with "Fetch past sales" off: nothing was done.</summary>
    Disabled = 2,

    /// <summary>The service has no history store or file guard, so past sales cannot be written.</summary>
    Unavailable = 3,

    /// <summary>No travel reach is known (no data-center list yet, or no world data): a background run does nothing and never guesses a reach.</summary>
    ReachUnknown = 4,

    /// <summary>A one-item run could not get the data-center list.</summary>
    DataCenterListFailed = 5,

    /// <summary>The run was cancelled (by the caller, by a check starting, or by a one-item request).</summary>
    Cancelled = 6,

    /// <summary>A request ended busy after its retries, so the rest was not sent.</summary>
    StoppedBusy = 7,
}

/// <summary>Progress of a past-sales run: "Past sales: item 3 of 10, data center 2 of 4".</summary>
/// <param name="ItemIndex">The 1-based item being worked on, among the items that have something due; 0 before the first.</param>
/// <param name="ItemCount">The items that have something due.</param>
/// <param name="DataCenterIndex">The 1-based data center of the item being asked; 0 when none is.</param>
/// <param name="DataCenterCount">The data centers asked for that item.</param>
/// <param name="ItemId">The item, or 0 before the first.</param>
/// <param name="Phase">What the run is doing.</param>
/// <param name="PairsFetched">Pairs answered so far.</param>
/// <param name="PairsFailed">Pairs that failed so far.</param>
/// <param name="RequestsSent">Past-sales requests sent so far, larger retries included.</param>
public sealed record PastSalesProgress(
    int ItemIndex,
    int ItemCount,
    int DataCenterIndex,
    int DataCenterCount,
    uint ItemId,
    PastSalesPhase Phase,
    int PairsFetched,
    int PairsFailed,
    int RequestsSent);

/// <summary>What a past-sales run did.</summary>
/// <param name="Mode">The mode the run was asked for.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="ItemsDone">Items with every due pair asked.</param>
/// <param name="PairsFetched">Pairs the service answered.</param>
/// <param name="PairsSkipped">Pairs left out because they were fetched in the last 24 hours.</param>
/// <param name="PairsFailed">Pairs whose request failed.</param>
/// <param name="RequestsSent">Requests sent, larger retries included.</param>
public sealed record PastSalesResult(
    PastSalesMode Mode,
    PastSalesOutcome Outcome,
    int ItemsDone,
    int PairsFetched,
    int PairsSkipped,
    int PairsFailed,
    int RequestsSent)
{
    /// <summary>True when the run was cancelled.</summary>
    public bool Cancelled => Outcome == PastSalesOutcome.Cancelled;

    /// <summary>False when another run was already going and this call did nothing.</summary>
    public bool Started => Outcome != PastSalesOutcome.AlreadyRunning;

    /// <summary>True when the run was cancelled to make way (a check, or a one-item request) rather than by its own caller.</summary>
    public bool Paused { get; init; }

    /// <summary>On a one-item result: a background run was cancelled to make way and should be started again.</summary>
    public bool BackgroundShouldResume { get; init; }

    /// <summary>Why the data-center list could not be had, for <see cref="PastSalesOutcome.DataCenterListFailed"/>.</summary>
    public FetchFailureKind? DataCenterListFailure { get; init; }

    /// <summary>Larger retries among <see cref="PastSalesResult.RequestsSent"/>.</summary>
    public int RetryLargerSent { get; init; }

    /// <summary>The pairs asked, in order.</summary>
    public IReadOnlyList<HistoryPairKey> PairsAttempted { get; init; } = Array.Empty<HistoryPairKey>();

    /// <summary>Pairs whose request failed, and why; nothing was written and their record was left as it was.</summary>
    public IReadOnlyList<(HistoryPairKey Pair, FetchFailureKind Kind)> Failures { get; init; } = Array.Empty<(HistoryPairKey Pair, FetchFailureKind Kind)>();

    /// <summary>Pairs still at the cap after the larger retries, and the first UTC day they cover.</summary>
    public IReadOnlyList<(HistoryPairKey Pair, DateOnly CoveredFrom)> Truncations { get; init; } = Array.Empty<(HistoryPairKey Pair, DateOnly CoveredFrom)>();

    /// <summary>Items with at least one pair written and no failed pair.</summary>
    public IReadOnlyList<uint> ItemsWritten { get; init; } = Array.Empty<uint>();

    /// <summary>Writes that were refused or threw.</summary>
    public IReadOnlyList<WriteProblem> WriteProblems { get; init; } = Array.Empty<WriteProblem>();

    /// <summary>Plain-language notes from resolving the reach.</summary>
    public IReadOnlyList<string> ReachNotes { get; init; } = Array.Empty<string>();
}

/// <summary>What fetching one (item, data center) pair did; shared by the runner and the service.</summary>
internal sealed record PastSalesPairOutcome(HistoryRequest Request, BackfillState State)
{
    public int RequestsSent { get; init; }

    public int RetryLarger { get; init; }

    public FetchFailureKind? Failure { get; init; }

    public bool CancelledAfterResponse { get; init; }

    public DateOnly? CutShortFrom { get; init; }

    public bool AllWritten { get; init; }

    public IReadOnlyList<WriteProblem> Problems { get; init; } = Array.Empty<WriteProblem>();
}

/// <summary>
/// Fetches past sales in the background, slowly (1.11.0.0). A check no longer asks for any: "initial prices check can happen right
/// away, but sales histories are staggered slowly in the background". A run goes through the items one at a time in the order
/// given; for each it asks every data center of the selected travel reach (the same reach a check resolves) for at most 30 days of
/// sales, the client keeping its 2-second gap between any two past-sales requests, then rests
/// <see cref="BackfillSettings.PastSalesItemPause"/> before the next item (never after the last, never for an item with nothing
/// to ask). There is no request ceiling and no confirmation.
/// <para>
/// Each pair is written and recorded as soon as it is answered, so a cancel keeps everything already done. That is the whole of
/// pause and resume: <see cref="PauseAsync"/> (or a one-item request) cancels the run, and starting a background run again skips
/// the pairs the stopped one finished, because they were fetched less than 24 hours ago.
/// </para>
/// <para>
/// One run at a time. A second background start while a run is going is ignored (<see cref="PastSalesOutcome.AlreadyRunning"/>).
/// A one-item run cancels a running background run, waits for it to stop, runs, and reports
/// <see cref="PastSalesResult.BackgroundShouldResume"/>. A caller must not run a check while a run is going: call
/// <see cref="PauseAsync"/> first and await it. The runner shares the service's data-center list cache, which is not thread-safe.
/// </para>
/// <para>
/// A run is registered before <see cref="RunAsync"/> returns (a one-item run too, while the background run it stops is still ending), and
/// everything after that runs on a thread-pool thread, so RunAsync may be called on the draw thread. Cancels are made outside the
/// runner's lock: a run can finish, and raise <see cref="Completed"/>, inside the cancelling call.
/// </para>
/// </summary>
public sealed class PastSalesRunner
{
    private readonly CheckInService _check;
    private readonly IDelay _delay;
    private readonly object _gate = new();

    // The run that is going, or null. Each run has its own slot, so a run that ends late never clears or reads another run's state.
    private RunSlot? _current;

    /// <summary>Creates the runner over a check service (its client, stores, settings, data-center list and past-sales record).</summary>
    /// <param name="check">The check service the runner shares its state with.</param>
    /// <param name="delay">Waits, for the pause between items; the same instance the client was given makes one list of every wait.</param>
    public PastSalesRunner(CheckInService check, IDelay delay)
    {
        _check = check;
        _delay = delay;
    }

    /// <summary>Raised once when a run ends, however it ended (not for a start that was refused as already running). The run is no longer counted as running when it is raised.</summary>
    public event Action<PastSalesResult>? Completed;

    /// <summary>True while a run is going.</summary>
    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _current is not null;
            }
        }
    }

    /// <summary>
    /// The items a background run would ask for now, in the order given: those with a reach data center not fetched in the last 24
    /// hours. Empty when "Fetch past sales" is off, when no data-center list has been seen, or when nothing is due. Sends nothing.
    /// </summary>
    /// <param name="entries">The watch entries.</param>
    /// <param name="world">World data taken on the caller's thread, or null to take it now (so call this on that thread).</param>
    /// <returns>The item ids.</returns>
    public IReadOnlyList<uint> ItemsDue(IReadOnlyList<WatchEntry> entries, WorldSnapshot? world = null)
    {
        if (!_check.PastSalesAvailable)
        {
            return Array.Empty<uint>();
        }

        var settings = _check.PastSalesSettings();
        if (!settings.FetchPastSales || _check.LastKnownDataCenters is null)
        {
            return Array.Empty<uint>();
        }

        var reach = _check.PastSalesReach(settings, world ?? _check.SnapshotWorld(), out _);
        if (reach.Count == 0)
        {
            return Array.Empty<uint>();
        }

        var (state, _) = _check.LoadPastSalesState();
        return BackfillPlanner.PlanPastSales(PlanInput(reach, settings, state), DistinctItems(entries), false)
            .Select(r => r.ItemId).Distinct().ToList();
    }

    /// <summary>
    /// Cancels the run that is going, if any, and completes when it has stopped. What it finished stays written and recorded, so
    /// starting a background run again carries on where it left off. Call this before a check.
    /// </summary>
    /// <returns>A task that completes when no run is going.</returns>
    public async Task PauseAsync()
    {
        RunSlot? slot;
        lock (_gate)
        {
            slot = _current;
            if (slot is null)
            {
                return;
            }

            slot.PauseRequested = true;
        }

        // 2026-12-16: captured above, cancelled here outside the lock. Cancel() runs the token's callbacks on this thread, so a run whose
        // wait ends inside one can finish entirely within this call (and raise Completed); before, the run's task was read after the Cancel,
        // inside the lock, and could already be cleared. Done never faults: the run sets it in its finally.
        CancelQuietly(slot.Cts);
        await slot.Done.ConfigureAwait(false);
    }

    /// <summary>
    /// Runs past sales for the items of <paramref name="entries"/> (each item once, in order). A cancel is reported in the result, not thrown.
    /// </summary>
    /// <param name="entries">The watch entries; for a one-item run, the entries of that item.</param>
    /// <param name="mode">Background (only when "Fetch past sales" is on, skipping pairs fetched in the last 24 hours) or one item now (always, every pair).</param>
    /// <param name="progress">Told where the run is.</param>
    /// <param name="ct">Cancels this run.</param>
    /// <param name="world">World data taken on the caller's thread, or null to take it now (so call this on that thread).</param>
    /// <returns>What the run did; a refused start says so in <see cref="PastSalesResult.Outcome"/>.</returns>
    public async Task<PastSalesResult> RunAsync(
        IReadOnlyList<WatchEntry> entries,
        PastSalesMode mode,
        IProgress<PastSalesProgress>? progress,
        CancellationToken ct,
        WorldSnapshot? world = null)
    {
        // Taken before the first await, so on the caller's own thread.
        world ??= _check.SnapshotWorld();
        var items = DistinctItems(entries);

        // 2026-12-16: the run is registered here, before this method first yields, also when a one-item run must first stop a background run:
        // from the moment RunAsync returns, IsRunning is true and a PauseAsync (a check) stops this run too. Before, a one-item run waited for
        // the background run to stop before registering, so a check's pause in that window saw only the background run.
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        RunSlot? background = null;
        RunSlot slot;
        lock (_gate)
        {
            if (_current is not null)
            {
                if (mode != PastSalesMode.OneItemNow || _current.Mode != PastSalesMode.Background)
                {
                    return new PastSalesResult(mode, PastSalesOutcome.AlreadyRunning, 0, 0, 0, 0, 0);
                }

                background = _current;
                background.PauseRequested = true;
            }

            slot = new RunSlot(finished.Task, CancellationTokenSource.CreateLinkedTokenSource(ct), mode);
            _current = slot;
        }

        var resume = background is not null;
        PastSalesResult result;
        var pausedForOthers = false;
        try
        {
            // Everything after the registration goes on a pool thread, never the caller's (which may be the draw thread).
            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
            if (background is not null)
            {
                // Outside the lock, for the reason PauseAsync gives. The background run's end leaves _current alone: it is this run's slot.
                CancelQuietly(background.Cts);
                await background.Done.ConfigureAwait(false);            }

            result = await RunCoreAsync(items, mode, world, progress, slot.Cts.Token).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                pausedForOthers = slot.PauseRequested;
                if (ReferenceEquals(_current, slot))
                {
                    _current = null;
                }
            }

            slot.Cts.Dispose();
            finished.SetResult();
        }

        if (result.Cancelled && pausedForOthers && !ct.IsCancellationRequested)
        {
            // Cancelled, and not by the caller's own token: a check or a one-item request asked it to make way.
            result = result with { Paused = true };
        }

        if (resume)
        {
            result = result with { BackgroundShouldResume = true };
        }

        try
        {
            Completed?.Invoke(result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A listener that throws never breaks the run's own result.
        }

        return result;
    }

    private static List<uint> DistinctItems(IReadOnlyList<WatchEntry> entries) => entries.Select(e => e.ItemId).Distinct().ToList();

    // The run may have ended and disposed its source between being captured and this call; then there is nothing left to cancel.
    private static void CancelQuietly(CancellationTokenSource cts)
    {
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    // The input the planner needs for data-center pairs: when each pair was last fetched, from the record.
    private BackfillPlanInput PlanInput(IReadOnlyList<string> reach, BackfillSettings settings, BackfillState state)
    {
        var lastFetched = new Dictionary<HistoryPairKey, DateTimeOffset>();
        foreach (var record in state.Pairs)
        {
            lastFetched[new HistoryPairKey(new MarketScope(ScopeKind.DataCenter, record.DataCenter), record.ItemId)] = record.LastFetchedAt;
        }

        return new BackfillPlanInput
        {
            Items = Array.Empty<BackfillItem>(),
            ReachDataCenters = reach,
            Settings = settings,
            Now = _check.PastSalesClock.UtcNow,
            LastFetchedAt = lastFetched,
        };
    }

    private async Task<PastSalesResult> RunCoreAsync(
        IReadOnlyList<uint> items, PastSalesMode mode, WorldSnapshot world, IProgress<PastSalesProgress>? progress, CancellationToken ct)
    {
        var tally = new Tally();
        var dueItems = 0;
        var skipped = 0;
        IReadOnlyList<string> notes = Array.Empty<string>();

        void Report(PastSalesPhase phase, int item, uint id, int dc, int dcs) =>
            progress?.Report(new PastSalesProgress(item, dueItems, dc, dcs, id, phase, tally.Fetched, tally.Failed, tally.Requests));

        PastSalesResult Finish(PastSalesOutcome outcome, FetchFailureKind? listFailure = null)
        {
            Report(PastSalesPhase.Done, dueItems, 0, 0, 0);
            return new PastSalesResult(mode, outcome, tally.ItemsDone, tally.Fetched, skipped, tally.Failed, tally.Requests)
            {
                DataCenterListFailure = listFailure,
                RetryLargerSent = tally.RetryLarger,
                PairsAttempted = tally.Attempted,
                Failures = tally.Failures,
                Truncations = tally.Truncations,
                // Items whose pairs were written and none of whose asked pairs failed (as the check's old HistoryItemsWritten counted).
                ItemsWritten = tally.ItemsWritten.Except(tally.Failures.Select(f => f.Pair.ItemId)).ToList(),
                WriteProblems = tally.Problems,
                ReachNotes = notes,
            };
        }

        try
        {
            if (!_check.PastSalesAvailable)
            {
                return Finish(PastSalesOutcome.Unavailable);
            }

            var settings = _check.PastSalesSettings();
            if (mode == PastSalesMode.Background && !settings.FetchPastSales)
            {
                return Finish(PastSalesOutcome.Disabled);
            }

            Report(PastSalesPhase.Waiting, 0, 0, 0, 0);
            if (items.Count == 0)
            {
                return Finish(PastSalesOutcome.Completed);
            }

            if (mode == PastSalesMode.OneItemNow)
            {
                // The user asked: try for a fresh list if the held one is over six hours old (and no ask is waiting). OI-207, 2026-12-16: when that
                // fails or is held back, the list already held is used (membership of a data center changes rarely); only with none held at
                // all is the run refused.
                var list = await _check.DataCenterList.GetAsync(ct).ConfigureAwait(false);
                if ((list.Failure is not null || list.DataCenters.Count == 0) && _check.LastKnownDataCenters is not { Count: > 0 })
                {
                    return Finish(PastSalesOutcome.DataCenterListFailed, list.Failure ?? FetchFailureKind.NoData);
                }
            }
            else if (_check.LastKnownDataCenters is null)
            {
                return Finish(PastSalesOutcome.ReachUnknown);
            }

            var reach = _check.PastSalesReach(settings, world, out notes);
            if (reach.Count == 0)
            {
                return Finish(PastSalesOutcome.ReachUnknown);
            }

            var (state, writable) = _check.LoadPastSalesState();
            var input = PlanInput(reach, settings, state);
            var requests = BackfillPlanner.PlanPastSales(input, items, mode == PastSalesMode.OneItemNow);
            var perItem = requests.GroupBy(r => r.ItemId).Select(g => g.ToList()).ToList();
            dueItems = perItem.Count;
            skipped = (items.Count * reach.Count) - requests.Count;
            var writer = _check.NewPastSalesWriter();

            for (var i = 0; i < perItem.Count; i++)
            {
                var pairs = perItem[i];
                var itemId = pairs[0].ItemId;
                if (i > 0)
                {
                    // Not before the first item, not after the last, and an item with nothing to ask is not in this list at all.
                    Report(PastSalesPhase.Pausing, i + 1, itemId, 0, 0);
                    await _delay.Delay(BackfillSettings.PastSalesItemPause, ct).ConfigureAwait(false);
                }

                for (var d = 0; d < pairs.Count; d++)
                {
                    ct.ThrowIfCancellationRequested();
                    Report(PastSalesPhase.Fetching, i + 1, itemId, d + 1, pairs.Count);
                    var outcome = await _check.FetchPastSalesPairAsync(
                        pairs[d], input.Now, settings, writer, state, writable, world, ct).ConfigureAwait(false);
                    tally.Add(outcome);
                    state = outcome.State;
                    if (outcome.CancelledAfterResponse)
                    {
                        ct.ThrowIfCancellationRequested();
                    }

                    if (outcome.Failure == FetchFailureKind.Busy)
                    {
                        return Finish(PastSalesOutcome.StoppedBusy);
                    }
                }

                tally.ItemsDone++;
            }

            return Finish(PastSalesOutcome.Completed);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Finish(PastSalesOutcome.Cancelled);
        }
    }

    // One run's state. PauseRequested is read and written under _gate only.
    private sealed class RunSlot
    {
        public RunSlot(Task done, CancellationTokenSource cts, PastSalesMode mode)
        {
            Done = done;
            Cts = cts;
            Mode = mode;
        }

        // Completes (never faults) once the run has stopped and is no longer the current run.
        public Task Done { get; }

        public CancellationTokenSource Cts { get; }

        public PastSalesMode Mode { get; }

        // A pause or a one-item run asked this run to make way.
        public bool PauseRequested { get; set; }
    }

    private sealed class Tally
    {
        public int ItemsDone { get; set; }

        public int Fetched { get; private set; }

        public int Failed { get; private set; }

        public int Requests { get; private set; }

        public int RetryLarger { get; private set; }

        public List<HistoryPairKey> Attempted { get; } = new();

        public List<(HistoryPairKey Pair, FetchFailureKind Kind)> Failures { get; } = new();

        public List<(HistoryPairKey Pair, DateOnly CoveredFrom)> Truncations { get; } = new();

        public HashSet<uint> ItemsWritten { get; } = new();

        public List<WriteProblem> Problems { get; } = new();

        public void Add(PastSalesPairOutcome outcome)
        {
            var pair = new HistoryPairKey(outcome.Request.Scope, outcome.Request.ItemId);
            Requests += outcome.RequestsSent;
            RetryLarger += outcome.RetryLarger;
            if (outcome.CancelledAfterResponse)
            {
                return;
            }

            Attempted.Add(pair);
            if (outcome.Failure is { } kind)
            {
                Failed++;
                Failures.Add((pair, kind));
                return;
            }

            Fetched++;
            Problems.AddRange(outcome.Problems);
            if (outcome.CutShortFrom is { } from)
            {
                Truncations.Add((pair, from));
            }

            if (outcome.AllWritten)
            {
                ItemsWritten.Add(pair.ItemId);
            }
        }
    }
}
