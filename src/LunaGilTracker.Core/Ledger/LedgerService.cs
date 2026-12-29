using LunaGilTracker.Core.Diagnostics;
using LunaGilTracker.Core.Ledger.Abstractions;
using LunaGilTracker.Core.Ledger.Accounting;
using LunaGilTracker.Core.Ledger.Balance;
using LunaGilTracker.Core.Ledger.Discovery;
using LunaGilTracker.Core.Ledger.Evidence;
using LunaGilTracker.Core.Ledger.Inference;
using LunaGilTracker.Core.Ledger.Model;
using LunaGilTracker.Core.Ledger.Retainers;
using LunaGilTracker.Core.Ledger.Views;

namespace LunaGilTracker.Core.Ledger;

/// <summary>
/// The ledger's single entry point and its framework-tick worker (design L11). Every <see cref="ILedgerSink"/> method
/// only copies a plain value onto a lock-protected queue, so adapters may call from any game thread. <see cref="Drain"/>
/// runs on the framework tick, routes the queued events in arrival order to the inference services, resolves their
/// time-outs claimers-first, and writes what they produced through <see cref="ILedgerStore"/>. Nothing in this class
/// throws out of a sink method or out of <see cref="Drain"/>: each event and each resolver runs on its own, a failure is
/// counted and logged, and the queue and the unwritten entries survive it. Manual edits do not pass through here, so
/// nothing in this class can block them. Time is always passed in (events carry their own time; <see cref="Drain"/>
/// takes the current time), so the class reads no clock.
/// </summary>
public sealed class LedgerService : ILedgerSink
{
    private const int MaxRetries = 3;
    private const int MaxProblems = 20;

    private readonly object _gate = new();
    private readonly object _drainGate = new();
    private readonly List<object> _queue = new();
    private readonly List<string> _problems = new();

    private readonly ILedgerStore _store;
    private readonly Func<LedgerSettings> _settings;
    private readonly Action<string> _debug;
    private readonly Action<string> _warn;
    private readonly Action<string> _info;

    private readonly GilCauseLabeler _labeler;
    private readonly GilDeltaTracker _tracker;
    private readonly PurchasePairer _pairer;
    private readonly VendorTradeBuilder _vendor;
    private readonly CraftDetector _craft;
    private readonly TaxBook _taxBook;
    private readonly RetainerSaleMessageReader _reader;
    private readonly RetainerSaleInventoryInference _retainers;

    private readonly Func<Guid> _newId;
    private readonly IGilSnapshotStore? _gilSnapshots;
    private readonly IRowEvidenceStore? _evidence;
    private readonly IMessageCandidateStore? _discovery;
    private IReadOnlyList<RowEvidenceSummary> _evidenceView = Array.Empty<RowEvidenceSummary>();

    // T3 (2026-12-12): the row evidence book, used only on the drain. Null until the first drain reads it, and always null
    // when no evidence store was given (row evidence off). A store that threw on read leaves an in-memory book that is
    // never saved, so a file that could not be read is never overwritten with less.
    private RowEvidenceBook? _book;
    private bool _evidenceSaveOff;
    private bool _evidenceDirty;
    private bool _evidenceWarned;

    // T4 (2026-12-12): the discovery log. A short buffer of recent messages (ids, integer parameters and arrival time only; never
    // text) and one candidate log per character, used only on the drain. Null store = all of it off.
    private const int MaxRecent = 200;
    private readonly List<RecentMessage> _recent = new();
    private readonly Dictionary<CharacterKey, MessageCandidateLog> _logs = new();
    private readonly HashSet<CharacterKey> _logSaveOff = new();
    private readonly HashSet<CharacterKey> _logDirty = new();
    private bool _discoveryWarned;
    private int _discoveryCount;

    private readonly List<UnwrittenEntry> _unwritten = new();
    private readonly HashSet<CharacterKey> _readOnly = new();
    private CharacterKey? _current;
    private IReadOnlyList<RetainerSnapshot> _retainerView = Array.Empty<RetainerSnapshot>();
    private bool _retainerWatch;
    private DateTimeOffset _lastRetainerAt;
    private readonly Dictionary<CharacterKey, SnapshotRetry> _snapshotRetries = new();
    private int _errors;
    private string? _firstError;

    // The session's gil accounting (CheckAccounting): the first gil known since login, the latest, the player-side entries
    // kept since, and whether the check is off for this session (capture switched off or a read-only ledger) or has spoken.
    private long? _accountStart;
    private long _accountLast;
    private DateTimeOffset _accountFrom = DateTimeOffset.MaxValue;
    private long _accountSum;
    private bool _accountOff;
    private bool _accountReported;

    /// <summary>Creates the service and the inference services behind it.</summary>
    /// <param name="store">Where entries and retainer snapshots are read and written.</param>
    /// <param name="settings">Supplies the current settings; read afresh at every use.</param>
    /// <param name="newId">Supplies entry ids, as the inference services take it, so tests get predictable ids.</param>
    /// <param name="debug">Receives debug-level lines (every mapped gil message, drops, unexplained retainer rises).</param>
    /// <param name="warn">Receives warnings (failed writes, entries given up on); null sends them to <paramref name="debug"/>.</param>
    /// <param name="gilSnapshots">Where the gil balance snapshots are read, to match the gil read at login against the last known gil; null turns that check off.</param>
    /// <param name="evidence">Where the row evidence (one book shared by every character) is kept; null turns row evidence off, so no row is ever treated as verified at run time.</param>
    /// <param name="discovery">Where the per-character log of messages seen near unmatched gil changes is kept (ids and integers only); null turns the discovery log off.</param>
    /// <param name="info">Receives the information-level retainer visit lines (counts and flags only); null sends them to <paramref name="debug"/>.</param>
    public LedgerService(
        ILedgerStore store, Func<LedgerSettings> settings, Func<Guid> newId, Action<string> debug, Action<string>? warn = null,
        IGilSnapshotStore? gilSnapshots = null, IRowEvidenceStore? evidence = null, IMessageCandidateStore? discovery = null,
        Action<string>? info = null)
    {
        _evidence = evidence;
        _discovery = discovery;
        _store = store;
        _settings = settings;
        _newId = newId;
        _gilSnapshots = gilSnapshots;
        _debug = debug ?? (_ => { });
        _warn = warn ?? _debug;
        _info = info ?? _debug;

        _labeler = new GilCauseLabeler(settings);
        _tracker = new GilDeltaTracker(newId, settings, _labeler, line => Say(_debug, line));
        // Late gil (2026-12-13): a change read after a shop trade was given up settles that trade the same way as a market
        // purchase below; its remainder must be named exactly (a held message, a waiting market purchase or request).
        // Guards (2026-12-13, late-guards): a waiting trade whose window ran out waits while a young drop could still settle a
        // given-up market purchase, and a change the late search found nothing for is searched again only once the held
        // messages or the market lists have changed.
        _vendor = new VendorTradeBuilder(newId, settings, _tracker, Revisable,
            (amount, at) => _labeler.NamesExactly(amount, at) || _pairer?.WaitsForExactly(amount, at) == true,
            sign => sign < 0 && _pairer?.GivenUpCount > 0,
            () => _labeler.Version + (_pairer?.Version ?? 0));

        // Late gil (2026-12-13): a drop read after a purchase was given up settles that purchase (a new revision), only while
        // the entry is still the automatic one; any remainder must be named exactly (here: a held message, a waiting shop
        // trade, or shop trades given up earlier, which the shop builder settles from it right after in the same drain).
        // The pairer runs first, so when one drop could settle either list it settles one of them, never both: each claim
        // takes its gil out of the tracker.
        // Guards (2026-12-13, late-guards): the same names also keep a drop they name whole from any settlement, and the two
        // hooks after them are the twins of the shop builder's above.
        _pairer = new PurchasePairer(newId, settings, _tracker, _debug, MayRevise,
            (amount, at) => _labeler.NamesExactly(amount, at) || _vendor.WaitsForExactly(amount, at) || _vendor.GivenUpExactly(amount, at),
            sign => _vendor.HasGivenUp(sign),
            () => _labeler.Version + _vendor.Version);
        _craft = new CraftDetector(newId);
        _taxBook = new TaxBook();
        _reader = new RetainerSaleMessageReader(newId, settings, ExpectedTax);
        _retainers = new RetainerSaleInventoryInference(newId, settings, _tracker);
    }

    /// <summary>Raised for each new Transfer entry, with its character and the time of the gil reading it took.</summary>
    public event Action<CharacterKey, DateTimeOffset>? TransferBooked;

    /// <summary>The character the service is recording for (as of the last drain), or null when nobody is logged in.</summary>
    public CharacterKey? CurrentCharacter
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>
    /// Player-readable lines about problems the ledger had (a read-only ledger, entries given up on after failed
    /// writes), newest last and capped, for the window's problems line.
    /// </summary>
    public IReadOnlyList<string> Problems
    {
        get
        {
            lock (_gate)
            {
                return _problems.ToList();
            }
        }
    }

    /// <summary>
    /// What the service last knew of the logged-in character's retainers (gil, listings, name), as of the last drain, for
    /// a window to show per-retainer gil. A copy taken under the service's lock: safe to call from any thread, and never
    /// changed afterwards. Empty when nobody is logged in.
    /// </summary>
    /// <returns>The retainer snapshots.</returns>
    public IReadOnlyList<RetainerSnapshot> RetainerSnapshots()
    {
        lock (_gate)
        {
            return _retainerView;
        }
    }

    /// <summary>
    /// The row evidence as of the last drain, one summary per message row with evidence, ordered by id, for a settings page.
    /// A copy taken under the service's lock: safe to call from any thread, and never changed afterwards. Empty before the
    /// first drain and when row evidence is off.
    /// </summary>
    /// <returns>The summaries.</returns>
    public IReadOnlyList<RowEvidenceSummary> EvidenceSummaries()
    {
        lock (_gate)
        {
            return _evidenceView;
        }
    }

    /// <summary>
    /// How many lines the discovery log holds for the logged-in character, as of the last drain, for a settings page. Only the
    /// count is exposed, never the lines. Safe to call from any thread. Zero when nobody is logged in and when the discovery
    /// log is off.
    /// </summary>
    /// <returns>The line count.</returns>
    public int DiscoveryLineCount()
    {
        lock (_gate)
        {
            return _discoveryCount;
        }
    }

    /// <summary>
    /// Processes everything queued since the last call, resolves time-outs against <paramref name="now"/> and writes
    /// the results. Never throws.
    /// </summary>
    /// <param name="now">The current time (UTC).</param>
    /// <returns>How many events, resolvers or writes failed in this drain.</returns>
    public int Drain(DateTimeOffset now)
    {
        lock (_drainGate)
        {
            _errors = 0;
            _firstError = null;
            try
            {
                LoadEvidence();
                object[] batch;
                lock (_gate)
                {
                    batch = _queue.ToArray();
                    _queue.Clear();
                }

                foreach (var evt in batch)
                {
                    Guard("an event", () => Route(evt, now));
                }

                // Claimers first (purchases, vendor trades, retainer visits), then the gil expiry that would otherwise
                // file their gil changes as unexplained. The tracker also holds changes near unresolved work.
                // Late gil guards (2026-12-13): both given-up lists are settled before either finishes a waiting entry whose
                // window ran out, so neither takes as a mismatch a change the other would settle; and a change a given-up
                // entry may yet take is held while it is younger than the transfer window.
                Guard("late gil: purchases", () => Keep(_pairer.SettleLateGil(now)));
                Guard("late gil: vendor trades", () => Keep(Checked(_vendor.SettleLateGil(now), vendor: true)));
                Guard("purchase time-outs", () => Keep(_pairer.Resolve(now)));
                Guard("vendor time-outs", () => Keep(Checked(_vendor.Resolve(now), vendor: true)));
                Guard("retainer visits", () => ResolveRetainers(now, close: false));
                Guard("gil expiry", () => Keep(Checked(_tracker.Resolve(now, at => _pairer.HasUnresolvedNear(at) || _vendor.HasUnresolvedNear(at)
                    || _pairer.HoldsForLateGil(at, now) || _vendor.HoldsForLateGil(at, now)), vendor: false)));
                Guard("gil accounting check", CheckAccounting);
                Guard("writing entries", Persist);
                Guard("retrying the retainer save", RetrySnapshots);
                SaveEvidence();
                SaveDiscovery();
            }
            catch (Exception ex)
            {
                Failed("the drain", ex);
            }

            if (_errors > 0)
            {
                Say(_warn, $"[LGT] ledger drain had {_errors} failure(s); first: {_firstError}");
            }

            return _errors;
        }
    }

    /// <inheritdoc />
    public void CharacterLoggedIn(CharacterKey character, long? gil, DateTimeOffset at) => Push(new LoginEvent(character, gil, at));

    /// <inheritdoc />
    public void CharacterLoggedOut(DateTimeOffset at) => Push(new LogoutEvent(at));

    /// <inheritdoc />
    public void GilObserved(long gil, DateTimeOffset at) => Push(new GilEvent(gil, at));

    /// <inheritdoc />
    public void ContextChanged(GilContext flag, bool value, DateTimeOffset at) => Push(new ContextEvent(flag, value, at));

    /// <inheritdoc />
    public void LogMessageReceived(CapturedLogMessage message)
    {
        // T4 (2026-12-12): an id outside the cause map is only wanted by the discovery log; with it off it is not even queued.
        if (_discovery is null && message is not null && !GilCauseMap.KnownIds.Contains(message.LogMessageId))
        {
            return;
        }

        Push(message);
    }

    /// <inheritdoc />
    public void PurchaseRequested(CapturedPurchaseRequest request) => Push(request);

    /// <inheritdoc />
    public void ItemPurchased(CapturedPurchase purchase) => Push(purchase);

    /// <inheritdoc />
    public void TaxRatesReceived(CapturedTaxRates rates) => Push(rates);

    /// <inheritdoc />
    public void CraftingStarted(IReadOnlyList<BagItem> bag, DateTimeOffset at) => Push(bag is null ? null : new CraftStartEvent(bag, at));

    /// <inheritdoc />
    public void CraftingEnded(IReadOnlyList<BagItem> bag, DateTimeOffset at) => Push(bag is null ? null : new CraftEndEvent(bag, at));

    /// <inheritdoc />
    public void RetainerObserved(RetainerObservation observation) => Push(observation);

    /// <summary>
    /// The retainer was left (OI-122): the open retainer visit is processed at the next drain instead of waiting out the
    /// visit gap. Queued in order with the looks, so a look reported before this call belongs to the visit it closes and a
    /// look reported after it starts a new one. Safe to call twice, and before any look: with no open visit nothing happens.
    /// The visit gap still closes a visit when this is never called. Never throws.
    /// </summary>
    /// <param name="at">When the retainer was left (UTC).</param>
    public void CloseRetainerVisit(DateTimeOffset at) => Push(new RetainerCloseEvent(at));

    /// <summary>
    /// The player asked to forget one stored retainer of the logged-in character, for example a dismissed one (OI-151). At the
    /// next drain its record, and the older copies hidden only because of it (<see cref="RetainerGilView.Without"/>), leave
    /// the retainer list and the retainer file. Ledger entries are not touched. A retainer seen again is stored as new. Nothing
    /// happens for an unknown key, with nobody logged in or on a read-only ledger. It works with capture switched off, since
    /// it is the player's own action. Never throws.
    /// </summary>
    /// <param name="retainerKey">The key of the retainer.</param>
    public void ForgetRetainer(Guid retainerKey) => Push(new ForgetRetainerEvent(retainerKey));

    private void Push(object? evt)
    {
        try
        {
            if (evt is null)
            {
                return;
            }

            lock (_gate)
            {
                _queue.Add(evt);
            }
        }
        catch
        {
            // A sink method must never throw into the game; a lost event is acceptable.
        }
    }

    private void Route(object evt, DateTimeOffset now)
    {
        switch (evt)
        {
            case LoginEvent login:
                Login(login);
                return;
            case LogoutEvent logout:
                Logout(logout.At);
                return;
        }

        var character = CurrentCharacter;
        if (character is null)
        {
            Say(_debug, $"[LGT] ledger event dropped: no character is logged in ({evt.GetType().Name})");
            return;
        }

        // OI-151: before the capture switch below, because this is the player's click and not something captured.
        if (evt is ForgetRetainerEvent forget)
        {
            Forget(character.Value, forget.RetainerKey);
            return;
        }

        if (!_settings().Enabled)
        {
            // Capture is off, so nothing is recorded, but the gil baseline must stay current: otherwise the first
            // reading after switching back on would book everything gained meanwhile as one change.
            if (evt is GilEvent off)
            {
                _tracker.BaselineObserved(off.Gil);
                _accountOff = true;
            }

            return;
        }

        if (_readOnly.Contains(character.Value))
        {
            _accountOff = true;
            return;
        }

        switch (evt)
        {
            case GilEvent gil:
                _tracker.GilObserved(gil.Gil, gil.At);
                _accountStart ??= gil.Gil;
                _accountLast = gil.Gil;
                break;
            case ContextEvent context:
                _labeler.ContextChanged(context.Flag, context.Value, context.At);
                break;
            case CapturedLogMessage message:
                RouteMessage(character.Value, message, now);
                break;
            case CapturedPurchaseRequest request:
                _pairer.RequestReceived(request);
                break;
            case CapturedPurchase purchase:
                Keep(_pairer.PurchaseConfirmed(purchase));
                break;
            case CapturedTaxRates rates:
                _taxBook.Update(rates);
                break;
            case CraftStartEvent start:
                _craft.Start(start.Bag, start.At);
                break;
            case CraftEndEvent end:
                Keep(_craft.End(character.Value, end.Bag, end.At));
                break;
            case RetainerObservation observation:
                _retainers.Observe(observation);
                NoteRetainerActivity(observation.At);
                break;
            case RetainerCloseEvent close:
                // OI-122 (2026-12-12, was: a visit closed only after the visit gap with no look): the retainer was left, so the
                // open visit is processed now. With no open visit this only polls transfers and prunes, like a logout does.
                ResolveRetainers(close.At, close: true);
                break;
        }
    }

    private void RouteMessage(CharacterKey character, CapturedLogMessage message, DateTimeOffset now)
    {
        // T4 (2026-12-12): every message is noted for the discovery log before unknown ids are dropped (they were dropped here
        // before and still create nothing: they only feed the log).
        Buffer(message);
        if (!GilCauseMap.KnownIds.Contains(message.LogMessageId))
        {
            return;
        }

        var mapped = GilCauseMap.TryMap(message);
        var ints = string.Join(", ", message.IntParams.Select(v => v?.ToString() ?? "-"));
        Say(_debug, $"[LGT] gil message {message.LogMessageId}: {message.IntParams.Count} int parameter(s) [{ints}]{(mapped is null ? " (not mapped)" : string.Empty)}");
        if (mapped is null)
        {
            return;
        }

        // T3 (2026-12-12): the one place a row's run-time evidence reaches the inference services. A row that has named the
        // gil change exactly ten times in a row is read as verified; the static cause map itself never changes.
        if (_book is not null && RowEvidenceScope.Counts(mapped.Row.Cause) && _book.IsVerified(mapped.Row.LogMessageId))
        {
            mapped = mapped with { Row = mapped.Row with { Verified = true } };
        }

        var settings = _settings();
        switch (mapped.Row.Cause)
        {
            case GilCause.RetainerEntrust:
            case GilCause.RetainerWithdraw:
                _tracker.NoteTransferMessage(mapped.Row.Cause, mapped.At);
                break;
            case GilCause.SalesEntrusted:
                _retainers.NoteSalesEntrusted(mapped.At);
                NoteRetainerActivity(mapped.At);
                break;
            case GilCause.RetainerSale:
            case GilCause.MannequinSale:
                if (settings.DetectRetainerSalesFromMessages && _reader.Read(character, mapped, now) is { } sale)
                {
                    Keep(new[] { sale });
                }

                break;
            case GilCause.VendorBuy:
            case GilCause.VendorSell:
            case GilCause.VendorBuyBack:
            case GilCause.MannequinPurchase:
            case GilCause.Donation:
                _vendor.Add(character, mapped);
                break;
            default:
                if (settings.LabelFromGameMessages)
                {
                    _labeler.AddMessage(mapped);
                }

                break;
        }
    }

    private void Login(LoginEvent login)
    {
        if (CurrentCharacter is not null)
        {
            Logout(login.At);
        }

        _tracker.CharacterLoggedIn(login.Character, login.Gil, login.At);
        _accountStart = login.Gil;
        _accountLast = login.Gil ?? 0;
        _accountFrom = login.At;
        _accountSum = 0;
        _accountOff = false;
        _accountReported = false;
        _pairer.CharacterLoggedIn(login.Character);
        _craft.Discard();
        _recent.Clear();
        lock (_gate)
        {
            _current = login.Character;
        }

        if (_discovery is not null)
        {
            Guard("loading the discovery log", () => LogFor(login.Character));
            PublishDiscoveryCount();
        }

        Guard("loading the ledger", () =>
        {
            var load = _store.Load(login.Character);
            if (load.State == LedgerLoadState.ReadOnlyNewerFormat)
            {
                _readOnly.Add(login.Character);
                const string Tail = "was written by a newer LunaGilTracker and is read-only: automatic capture is off for it.";
                Say(_warn, "[LGT] The ledger for the logged-in character " + Tail);
                AddProblem($"The ledger for {login.Character.Name} {Tail}");
            }
            else
            {
                _readOnly.Remove(login.Character);
            }

            foreach (var problem in load.Problems)
            {
                AddProblem(problem);
            }
        });
        PublishRetainers(clear: true);
        Guard("loading retainer snapshots", () =>
        {
            // Sweep M2: snapshots still waiting to be saved are newer than the file, which would replay their sales.
            _retainers.Load(_snapshotRetries.TryGetValue(login.Character, out var unsaved)
                ? unsaved.Snapshots
                : _store.LoadRetainers(login.Character));
            PublishRetainers(clear: false);
        });
        Guard("matching the login gil", () => ReconcileLogin(login));
    }

    // C (2026-12-12): the gil read at login is matched against the last snapshot from before the login. The snapshot tee
    // records the forced login snapshot before the service is told, so only snapshots strictly earlier than the login count.
    // Entries recorded after that snapshot (an exit that wrote no forced logout snapshot) already explain part of the
    // difference and are taken off; an entry on a retainer moved the retainer's gil, not the player's, so it is not.
    // OI-74 (2026-12-12, was a known limit, characterised in LoginPurchaseTimingOi74Tests: a purchase entry is stamped at its
    // confirmation or request time, not at the gil reading it claimed, so when the two fell on different sides of the
    // reference snapshot and no forced logout snapshot followed (a crash), a false Adjustment of the purchase's amount was
    // written, in either direction): entries are now judged by their balance time, the time of the gil reading they claimed
    // (GilAt) when they have one, otherwise their own time (a NoGilSeen, manual or older entry, judged as before).
    private void ReconcileLogin(LoginEvent login)
    {
        if (_gilSnapshots is null || login.Gil is not { } gil || !_settings().Enabled || _readOnly.Contains(login.Character))
        {
            return;
        }

        var snapshots = _gilSnapshots.Read(login.Character).Where(s => s.Character.Equals(login.Character)).ToList();
        if (snapshots.Any(s => s.At >= login.At && s.Gil != gil))
        {
            Say(_debug, "[LGT] login gil not matched against the last snapshot: a snapshot with another balance stands at or after the login time (did the clock move back?)");
            return;
        }

        GilSnapshot? last = null;
        foreach (var s in snapshots.Where(s => s.At < login.At))
        {
            if (last is null || s.At >= last.At)
            {
                last = s;
            }
        }

        if (last is null)
        {
            return; // the first login ever is the baseline, as for the gil tracker
        }

        // Sweep L8 (2026-12-12): a saturating sum, so absurd amounts in a hand-edited or merged ledger cannot throw.
        // T2 (2026-12-12, was: its own copy of the rule, !Deleted && GilDelta != null && Venue != Retainer): the shared player-
        // balance rule, which also takes the Transfer entries now booked for entrusts and withdrawals.
        var since = Saturating.Sum(CurrentEntries(login.Character)
            .Where(e => LedgerKinds.MovesPlayerBalance(e) && LedgerKinds.BalanceTime(e) > last.At && LedgerKinds.BalanceTime(e) <= login.At)
            .Select(e => e.GilDelta!.Value));
        // Sweep2 (2026-12-12, was: plain subtraction, which wrapped to the other sign once since had saturated): saturating too.
        var drift = Saturating.Sub(Saturating.Sub(gil, last.Gil), since);
        if (drift == 0)
        {
            return;
        }

        Keep(new[]
        {
            new LedgerEntry(
                _newId(), 1, login.Character, login.At, LedgerKind.Adjustment,
                ItemId: null, Quality: null, Quantity: 0, UnitPrice: null, Tax: null, GilDelta: drift,
                LedgerSource.Auto, Confidence.Inferred, Venue: null, GilLabel.UntrackedChange, LabelBasis: null, LogMessageId: null,
                Reason: "Gil changed while the plugin was not watching", new[] { LedgerNote.NeedsReview }, Array.Empty<ItemLine>(),
                GroupId: null, Array.Empty<LedgerLink>(), Deleted: false, RecordedAt: login.At, GilAt: login.At),
        });
    }

    private void PublishRetainers(bool clear)
    {
        var view = clear ? Array.Empty<RetainerSnapshot>() : Array.AsReadOnly(_retainers.Snapshots.ToArray()) as IReadOnlyList<RetainerSnapshot>;
        lock (_gate)
        {
            _retainerView = view;
        }
    }

    private void Logout(DateTimeOffset at)
    {
        var character = CurrentCharacter;
        if (character is null)
        {
            return;
        }

        // Claimers flush before the tracker forgets its gil changes, so a pending purchase or trade finds its gil.
        Guard("logout: purchases", () => Keep(_pairer.CharacterLoggedOut(at)));
        Guard("logout: vendor trades", () => Keep(Checked(_vendor.Flush(at), vendor: true)));
        Guard("logout: retainer visit", () => ResolveRetainers(at, close: true));
        Guard("logout: craft", _craft.Discard);
        Guard("logout: gil", () => Keep(Checked(_tracker.CharacterLoggedOut(at), vendor: false)));
        // OI-98 (2026-12-12): the last stretch of the session is checked once more, after everything above has flushed and
        // while the character is still current. Still log only, once per session; nothing is written.
        Guard("logout: gil accounting check", CheckAccounting);
        _retainerWatch = false;
        PublishRetainers(clear: true);
        lock (_gate)
        {
            _current = null;
        }

        _recent.Clear();
        PublishDiscoveryCount();
    }

    private void ResolveRetainers(DateTimeOffset now, bool close)
    {
        if (CurrentCharacter is not { } character || (!_retainerWatch && !close))
        {
            return;
        }

        // Sweep L9 (2026-12-12): the entries (a full ledger load) are only read when a visit is due; on the other ticks of
        // the watch the inference only polls transfers and prunes, which need no entries.
        var entries = _retainers.HasDueVisit(now, close) ? CurrentEntries(character) : Array.Empty<LedgerEntry>();
        var result = _retainers.Resolve(now, character, entries, close);
        Keep(result.Entries);
        foreach (var part in result.Parts ?? Array.Empty<RetainerPartReport>())
        {
            Say(_info, RetainerDiagnostics.VisitLine(part));
        }

        foreach (var rise in result.UnexplainedRises)
        {
            Say(_debug, $"[LGT] retainer {rise.RetainerKey} gil rose by {rise.Rise} with no sale or transfer to explain it (proceeds hinted: {rise.ProceedsHinted})");
        }

        // Fix stack 2b (2026-12-12): an inferred sale whose gil did not fit what the gone listings were listed for.
        foreach (var refusal in result.Refused ?? Array.Empty<RetainerSaleRefusal>())
        {
            Say(_debug, $"[LGT] retainer {refusal.RetainerKey} gil rose by {refusal.Received} but the gone listings were listed for {refusal.Gross} gil ({refusal.Quantity} item(s)); no item sale was recorded");
        }

        if (result.SkippedUserEdited > 0)
        {
            Say(_debug, $"[LGT] {result.SkippedUserEdited} retainer sale(s) were left as the user edited them");
        }

        if (result.UnsureParts > 0)
        {
            Say(_debug, $"[LGT] {result.UnsureParts} retainer look(s) could not be tied to one retainer; the gil and listings were stored and nothing was inferred");
        }

        if (result.SnapshotsChanged)
        {
            PublishRetainers(clear: false);
            TrySaveSnapshots(character, 0);
        }

        if (close || now - _lastRetainerAt > _settings().RetainerVisitGap)
        {
            _retainerWatch = false;
        }
    }

    private void Forget(CharacterKey character, Guid retainerKey)
    {
        if (_readOnly.Contains(character))
        {
            return;
        }

        var before = _retainers.Snapshots;
        var after = RetainerGilView.Without(before, retainerKey);
        if (after.Count == before.Count)
        {
            return;
        }

        _retainers.Load(after);
        PublishRetainers(clear: false);
        TrySaveSnapshots(character, 0);
        Say(_info, $"[LGT] a retainer was forgotten on request ({before.Count - after.Count} stored record(s) removed)");
    }

    private void NoteRetainerActivity(DateTimeOffset at)
    {
        _retainerWatch = true;
        _lastRetainerAt = at;
    }

    // Late gil (2026-12-13): an automatic entry handed out earlier may get a new revision only while its latest revision (stored
    // or still waiting to be written) is still that one. Every user edit or delete writes a new revision, so this refuses after
    // any of them; it also refuses on a read-only ledger, with capture off, and when the entry was given up on after failed
    // writes (it is then not found).
    private bool MayRevise(LedgerEntry booked) => Revisable(booked) is not null;

    // The same rule, returning that latest revision (stored or waiting), so a revision builds on it, demotion notes and all.
    private LedgerEntry? Revisable(LedgerEntry booked)
    {
        if (CurrentCharacter is not { } who || !booked.Character.Equals(who) || _readOnly.Contains(who) || !_settings().Enabled)
        {
            return null;
        }

        var latest = CurrentEntries(who).FirstOrDefault(e => e.Id == booked.Id);
        return latest is not null && latest.Revision == booked.Revision ? latest : null;
    }

    private IReadOnlyList<LedgerEntry> CurrentEntries(CharacterKey character)
    {
        var all = new List<LedgerEntry>();
        try
        {
            all.AddRange(_store.Load(character).Revisions);
        }
        catch (Exception ex)
        {
            Failed("reading the ledger", ex);
        }

        all.AddRange(_unwritten.Select(u => u.Entry).Where(e => e.Character == character));
        return all.GroupBy(e => e.Id).Select(LedgerRevisions.Latest).ToList();
    }

    private void Keep(IReadOnlyList<LedgerEntry> entries)
    {
        foreach (var entry in entries)
        {
            _unwritten.Add(new UnwrittenEntry(entry));
            Guard("the discovery log", () => Discover(entry));
            // 2026-12-12 (was entry.At > _accountFrom): placed by balance time, the gil reading the entry booked when it has
            // one, as the audit, the interval check and the login reconciliation do; an entry with no reading keeps its own time.
            if (entry.Revision == 1 && LedgerKinds.BalanceTime(entry) > _accountFrom && _current is { } who && entry.Character.Equals(who)
                && GilAccounting.IsPlayerSide(entry))
            {
                _accountSum = Saturating.Add(_accountSum, entry.GilDelta!.Value);
            }
        }

        foreach (var transfer in entries.Where(e => e.Kind == LedgerKind.Transfer && e.Revision == 1).OrderBy(e => e.At))
        {
            Guard("the transfer reading", () => TransferBooked?.Invoke(transfer.Character, transfer.At));
        }
    }

    // 2026-12-12 (the live half of the gil accounting guarantee, I1 and I2): once nothing is waiting to be matched, the gil
    // seen since login must equal the player-side entries kept since then plus the retainer transfers. A difference is logged
    // once per session at debug level; nothing is written. OI-98 (2026-12-12, user ruling; was "whether to write an Adjustment
    // for it is not yet decided"): a live residual is never written as an Adjustment; the audit line shows the session's
    // interval as unbalanced instead.
    // T2 (2026-12-12): a transfer is now a Transfer entry. While the tracker still holds it, it is in TransferredTotal; the
    // drain that hands it out (the gil expiry, before this check) puts it in _accountSum through Keep and takes it out of
    // TransferredTotal in the same step, so each transfer is counted once.
    // OI-98 (2026-12-12): also called from Logout, after the claimers and the tracker have flushed (the tracker's logout hands
    // out its held transfers the same way), so the last stretch of a session is checked before the character is cleared.
    private void CheckAccounting()
    {
        if (_accountReported || _accountOff || _accountStart is not { } start || CurrentCharacter is null
            || _tracker.Pending.Count > 0 || _pairer.PendingPurchaseCount > 0 || _pairer.PendingRequestCount > 0 || _vendor.PendingCount > 0)
        {
            return;
        }

        var residual = Saturating.Sub(Saturating.Sub(Saturating.Sub(_accountLast, start), _accountSum), _tracker.TransferredTotal);
        if (residual == 0)
        {
            return;
        }

        _accountReported = true;
        Say(_debug, "[LGT] gil accounting: " + residual.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " gil moved this session that the ledger does not account for, or was booked without being seen (logged once per session)");
    }

    // T3 (2026-12-12): counts the evidence in entries a producer just handed out, before they are kept, so they are still
    // unwritten. Only producers that compared a message amount with the gil seen are passed here: the gil tracker (a gil change
    // labelled from a game message; GilMismatch is a disagreement) and the vendor builder (GilMismatch or NoGilSeen is a
    // disagreement). Transfer entries, retainer sales and anything else are skipped. A disagreement that demotes a verified row
    // marks that entry only (MessageDemoted, Inferred); entries already stored are never rewritten.
    private IReadOnlyList<LedgerEntry> Checked(IReadOnlyList<LedgerEntry> entries, bool vendor)
    {
        if (_book is null || entries.Count == 0)
        {
            return entries;
        }

        var result = entries.ToList();
        var counted = new HashSet<(Guid Group, uint Id)>();
        for (var i = 0; i < result.Count; i++)
        {
            var e = result[i];
            if (!Compared(e, vendor) || e.LogMessageId is not { } id)
            {
                continue;
            }

            // One message that named several gil changes made one entry per change, sharing a group id: one comparison.
            if (!vendor && e.GroupId is { } group && !counted.Add((group, id)))
            {
                continue;
            }

            var exact = !e.Notes.Contains(LedgerNote.GilMismatch) && !(vendor && e.Notes.Contains(LedgerNote.NoGilSeen));
            var wasVerified = _book.IsVerified(id);
            _book.Record(id, exact, e.At);
            _evidenceDirty = true;
            if (!exact && wasVerified)
            {
                Say(_debug, $"[LGT] message row {id} disagreed with the gil seen and is no longer treated as verified");
                result[i] = e with
                {
                    Confidence = Confidence.Inferred,
                    Notes = e.Notes.Contains(LedgerNote.MessageDemoted) ? e.Notes : e.Notes.Append(LedgerNote.MessageDemoted).ToArray(),
                };
            }
        }

        return result;
    }

    internal static bool Compared(LedgerEntry e, bool vendor) =>
        e.Revision == 1 && !e.Deleted && e.Source == LedgerSource.Auto
        && e.LogMessageId is { } id && RowEvidenceScope.Counts(id)
        && (vendor
            ? e.Kind is LedgerKind.Purchase or LedgerKind.Sale
            : e.Kind == LedgerKind.GilChange && e.LabelBasis == LabelBasis.GameMessage);

    private void LoadEvidence()
    {
        if (_evidence is null || _book is not null)
        {
            return;
        }

        try
        {
            _book = _evidence.Load() ?? throw new InvalidOperationException("the store gave no book");
        }
        catch (Exception ex)
        {
            _book = new RowEvidenceBook();
            _evidenceSaveOff = true;
            EvidenceFailed("read; this session counts it in memory and does not save it", ex);
        }

        PublishEvidence();
    }

    // Saves once per drain that counted something. A store that refuses (a newer-format file) logs that itself; one that
    // throws is logged once. Neither is retried until the next change, and neither stops anything else.
    private void SaveEvidence()
    {
        if (_book is null || !_evidenceDirty)
        {
            return;
        }

        _evidenceDirty = false;
        PublishEvidence();
        if (_evidenceSaveOff || _evidence is null)
        {
            return;
        }

        try
        {
            _evidence.Save(_book);
        }
        catch (Exception ex)
        {
            EvidenceFailed("saved", ex);
        }
    }

    private void PublishEvidence()
    {
        if (_book is null)
        {
            return;
        }

        var view = RowEvidenceSummary.Of(_book);
        lock (_gate)
        {
            _evidenceView = view;
        }
    }

    private void EvidenceFailed(string what, Exception ex)
    {
        if (_evidenceWarned)
        {
            return;
        }

        _evidenceWarned = true;
        Say(_warn, $"[LGT] row evidence could not be {what} ({ex.GetType().Name})");
    }

    // T4 (2026-12-12): notes a message (id, integer parameters, arrival time) in the bounded recent buffer. Only the current
    // character's recent messages are kept, and only when the discovery log is on. Older than twice the explain window plus the
    // transfer window, or past 200, drops out.
    private void Buffer(CapturedLogMessage message)
    {
        if (_discovery is null)
        {
            return;
        }

        var settings = _settings();
        var cutoff = message.At - (settings.ExplainWindow + settings.ExplainWindow + settings.TransferWindow);
        _recent.RemoveAll(r => r.At < cutoff);
        var ints = (message.IntParams ?? Array.Empty<int?>()).Take(MessageCandidate.MaxParams).ToArray();
        _recent.Add(new RecentMessage(message.At, message.LogMessageId, ints));
        if (_recent.Count > MaxRecent)
        {
            _recent.RemoveRange(0, _recent.Count - MaxRecent);
        }
    }

    // A gil change nothing explained (or a labelled change or trade whose amount disagreed) is a place to look for the message
    // that names it: every buffered message within the explain window that CandidateSelector finds relevant joins the log.
    private void Discover(LedgerEntry entry)
    {
        if (_discovery is null || _recent.Count == 0 || !IsDiscoveryTrigger(entry) || !_settings().Enabled
            || _current is not { } who || !entry.Character.Equals(who))
        {
            return;
        }

        var log = LogFor(who);
        var delta = entry.GilDelta ?? 0;
        var window = _settings().ExplainWindow;
        var added = new List<uint>();
        foreach (var r in _recent)
        {
            var offset = r.At - entry.At;
            if (offset.Duration() > window || !CandidateSelector.IsRelevant(r.Id, r.Ints, delta))
            {
                continue;
            }

            if (log.Add(MessageCandidate.Create(r.At, r.Id, r.Ints, delta, offset.TotalSeconds)))
            {
                added.Add(r.Id);
            }
        }

        if (added.Count == 0)
        {
            return;
        }

        _logDirty.Add(who);
        PublishDiscoveryCount();
        Say(_debug, $"[LGT] discovery: gil change {delta} near message id(s) {string.Join(", ", added.Distinct())}; {log.Lines.Count} line(s) kept");
    }

    private static bool IsDiscoveryTrigger(LedgerEntry e)
    {
        if (e.Revision != 1 || e.Deleted || e.Source != LedgerSource.Auto)
        {
            return false;
        }

        return e.Kind switch
        {
            LedgerKind.GilChange => e.Label == GilLabel.Unexplained
                || e.Notes.Contains(LedgerNote.Unexplained) || e.Notes.Contains(LedgerNote.ProbableCause) || e.Notes.Contains(LedgerNote.GilMismatch),
            LedgerKind.Purchase or LedgerKind.Sale => e.Notes.Contains(LedgerNote.GilMismatch) || e.Notes.Contains(LedgerNote.NoGilSeen),
            // OI-76 (2026-12-12): an unpaired change at the summoning bell is now an Adjustment carrying ProbableCause (it used
            // to be a GilChange with that note, caught above); the login reconciliation's Adjustment carries no such note.
            LedgerKind.Adjustment => e.Notes.Contains(LedgerNote.ProbableCause),
            _ => false,
        };
    }

    private MessageCandidateLog LogFor(CharacterKey character)
    {
        if (_logs.TryGetValue(character, out var known))
        {
            return known;
        }

        MessageCandidateLog log;
        try
        {
            log = _discovery!.Load(character) ?? throw new InvalidOperationException("the store gave no log");
        }
        catch (Exception ex)
        {
            // A log that could not be read stays in memory only and is never saved, so the file is never overwritten with less.
            log = new MessageCandidateLog();
            _logSaveOff.Add(character);
            DiscoveryFailed("read; this session counts it in memory and does not save it", ex);
        }

        _logs[character] = log;
        return log;
    }

    private void SaveDiscovery()
    {
        foreach (var who in _logDirty.ToList())
        {
            _logDirty.Remove(who);
            if (_discovery is null || _logSaveOff.Contains(who) || !_logs.TryGetValue(who, out var log))
            {
                continue;
            }

            try
            {
                _discovery.Save(who, log);
            }
            catch (Exception ex)
            {
                DiscoveryFailed("saved", ex);
            }
        }
    }

    private void PublishDiscoveryCount()
    {
        lock (_gate)
        {
            _discoveryCount = _current is { } who && _logs.TryGetValue(who, out var log) ? log.Lines.Count : 0;
        }
    }

    private void DiscoveryFailed(string what, Exception ex)
    {
        if (_discoveryWarned)
        {
            return;
        }

        _discoveryWarned = true;
        Say(_warn, $"[LGT] discovery log could not be {what} ({ex.GetType().Name})");
    }

    private void Persist()
    {
        foreach (var group in _unwritten.GroupBy(u => u.Entry.Character).ToList())
        {
            var items = group.ToList();
            if (_readOnly.Contains(group.Key))
            {
                _unwritten.RemoveAll(items.Contains);
                continue;
            }

            items = Renumber(group.Key, items);
            if (items.Count == 0)
            {
                continue;
            }

            var written = false;
            try
            {
                written = _store.Append(group.Key, items.Select(i => i.Entry).ToList());
            }
            catch (Exception ex)
            {
                Failed("writing the ledger", ex);
            }

            if (written)
            {
                _unwritten.RemoveAll(items.Contains);
                continue;
            }

            _errors++;
            foreach (var item in items)
            {
                item.Failures++;
            }

            // Each entry has its own count: one that joined the queue late is not dropped with an older one.
            var exhausted = items.Where(i => i.Failures > MaxRetries).ToList();
            var retrying = items.Where(i => i.Failures <= MaxRetries).ToList();
            if (exhausted.Count > 0)
            {
                _unwritten.RemoveAll(exhausted.Contains);
                var entries = $"{exhausted.Count} ledger entr{(exhausted.Count == 1 ? "y" : "ies")}";
                var tail = $"could not be written after {MaxRetries + 1} tries and {(exhausted.Count == 1 ? "was" : "were")} dropped.";

                // Review3 R4: the log line never names the character (players paste the log for support); the window's
                // local problem list still does.
                Say(_warn, $"[LGT] {entries} {tail}");
                AddProblem($"{entries} for {group.Key.Name} {tail}");
            }

            if (retrying.Count > 0)
            {
                Say(_warn, $"[LGT] writing {retrying.Count} ledger entr{(retrying.Count == 1 ? "y" : "ies")} failed (try {retrying.Max(i => i.Failures)} of {MaxRetries + 1}); will retry on the next tick");
            }
        }
    }

    // Sweep L7 (2026-12-12): a held revision of an existing entry may have had its number taken while it waited (a failed
    // write, then a manual edit). A number that already exists for that id is never written again: when the entry's latest
    // stored revision is user-made, the automatic revision is dropped (an automatic revision never overrides a user edit);
    // otherwise it takes the next free number. Reads the ledger only when such a revision is waiting.
    private List<UnwrittenEntry> Renumber(CharacterKey character, List<UnwrittenEntry> items)
    {
        if (!items.Any(i => i.Entry.Revision > 1))
        {
            return items;
        }

        List<LedgerEntry> stored;
        try
        {
            stored = _store.Load(character).Revisions.Where(r => items.Any(i => i.Entry.Id == r.Id)).ToList();
        }
        catch (Exception ex)
        {
            Failed("reading the ledger", ex);
            return items; // as before this check: write as numbered rather than hold the entries back
        }

        var taken = stored.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.Max(r => r.Revision));
        var kept = new List<UnwrittenEntry>();
        foreach (var item in items.OrderBy(i => i.Entry.Revision))
        {
            var entry = item.Entry;
            if (!taken.TryGetValue(entry.Id, out var max) || entry.Revision > max)
            {
                taken[entry.Id] = entry.Revision;
                kept.Add(item);
                continue;
            }

            var latest = LedgerRevisions.Latest(stored.Where(r => r.Id == entry.Id).Concat(kept.Select(k => k.Entry).Where(k => k.Id == entry.Id)));
            if (entry.Source == LedgerSource.Auto && latest.Source != LedgerSource.Auto)
            {
                _unwritten.Remove(item);
                Say(_debug, $"[LGT] an automatic revision of entry {entry.Id} was dropped: the entry was edited by the user meanwhile");
                continue;
            }

            item.Entry = entry with { Revision = max + 1 };
            taken[entry.Id] = max + 1;
            kept.Add(item);
        }

        return kept;
    }

    // Sweep M2 (2026-12-12, was: retried only while the same character was logged in, so a save that failed at logout was
    // dropped and the next session inferred the same sale again from the stale file): each retry carries the snapshots it
    // has to save and is retried against its own character whoever is logged in, until it succeeds or is given up on.
    private void RetrySnapshots()
    {
        foreach (var retry in _snapshotRetries.Values.ToList())
        {
            TrySaveSnapshots(retry.Character, retry.Snapshots, retry.Failures);
        }
    }

    private void TrySaveSnapshots(CharacterKey character, int previousFailures) =>
        TrySaveSnapshots(character, _retainers.Snapshots, previousFailures);

    private void TrySaveSnapshots(CharacterKey character, IReadOnlyList<RetainerSnapshot> snapshots, int previousFailures)
    {
        if (_readOnly.Contains(character))
        {
            _snapshotRetries.Remove(character);
            return;
        }

        var saved = false;
        try
        {
            saved = _store.SaveRetainers(character, snapshots);
        }
        catch (Exception ex)
        {
            Failed("saving retainer snapshots", ex);
        }

        _snapshotRetries.Remove(character);
        if (saved)
        {
            return;
        }

        _errors++;
        var failures = previousFailures + 1;
        if (failures > MaxRetries)
        {
            var tail = $"could not be saved after {MaxRetries + 1} tries.";
            Say(_warn, "[LGT] The retainer snapshots " + tail);
            AddProblem($"The retainer snapshots for {character.Name} {tail}");
        }
        else
        {
            _snapshotRetries[character] = new SnapshotRetry(character, snapshots, failures);
        }
    }

    private long? ExpectedTax(uint? townId, long gross, DateTimeOffset at) =>
        _taxBook.ExpectedTax(townId is { } town ? TaxBook.CityFromTownId(town) : null, gross, at);

    private void Guard(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Failed(what, ex);
        }
    }

    private void Failed(string what, Exception ex)
    {
        _errors++;
        _firstError ??= $"{what}: {LogScrub.Error(ex)}";
    }

    private void AddProblem(string line)
    {
        lock (_gate)
        {
            _problems.Add(line);
            if (_problems.Count > MaxProblems)
            {
                _problems.RemoveAt(0);
            }
        }
    }

    private static void Say(Action<string> log, string line)
    {
        try
        {
            log(line);
        }
        catch
        {
            // A logger that throws must not break the ledger.
        }
    }

    private sealed record LoginEvent(CharacterKey Character, long? Gil, DateTimeOffset At);

    private sealed record LogoutEvent(DateTimeOffset At);

    private sealed record RetainerCloseEvent(DateTimeOffset At);

    private sealed record ForgetRetainerEvent(Guid RetainerKey);

    private sealed record GilEvent(long Gil, DateTimeOffset At);

    private sealed record ContextEvent(GilContext Flag, bool Value, DateTimeOffset At);

    private sealed record CraftStartEvent(IReadOnlyList<BagItem> Bag, DateTimeOffset At);

    private sealed record CraftEndEvent(IReadOnlyList<BagItem> Bag, DateTimeOffset At);

    private sealed record RecentMessage(DateTimeOffset At, uint Id, int?[] Ints);

    private sealed record SnapshotRetry(CharacterKey Character, IReadOnlyList<RetainerSnapshot> Snapshots, int Failures);

    private sealed class UnwrittenEntry
    {
        public UnwrittenEntry(LedgerEntry entry) => Entry = entry;

        public LedgerEntry Entry { get; set; }

        public int Failures { get; set; }
    }
}
