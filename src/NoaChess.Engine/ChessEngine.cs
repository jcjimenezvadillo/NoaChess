using NoaChess.Core;
using NoaChess.Engine.Evaluation.Classical;
using NoaChess.Engine.Evaluation.Nnue;
using NoaChess.Engine.Search;

namespace NoaChess.Engine;

// Engine facade: the single entry point used by the GUI and the UCI host.
// It encapsulates the internal wiring (evaluator + search) so consumers do not
// depend on the engine's internal classes.
//
// NOTE: the engine keeps state between searches (transposition table, history
// heuristic), which is a big part of its strength - but it also means a single
// instance must not run two searches CONCURRENTLY. Callers are responsible for
// finishing/cancelling one search before starting the next.
public sealed class ChessEngine
{
    public const string Version = "6.7.22";

    private readonly AlphaBetaSearch _search = new(new ClassicalEvaluator());

    // ---- Lazy SMP parallel search ----
    // Extra worker threads search the SAME root position on their own board and
    // heuristics but SHARE the main worker's transposition table; they diverge
    // through TT races and cross-pollinate the best lines. At the end the
    // workers vote on the move. Threads=1 keeps the exact single-threaded path.
    public const int MaxThreads = 32;
    private int _threads = 1;
    private AlphaBetaSearch[] _helpers = [];
    private bool _helpersStale = true;

    // ---- Persistent worker pool ----
    // The helpers used to be brand new OS threads created on EVERY search, which
    // made the thread count a fixed latency cost paid once per move BEFORE a
    // single node was searched. Measured on the Windows bot machine, delay until
    // "info depth 1":
    //
    //     Threads=1     1 ms      Threads=8    16 ms
    //     Threads=2     1 ms      Threads=24  480 ms
    //     Threads=4     2 ms
    //
    // It grew superlinearly, and in real 1+1 games it reached a median of
    // 2178 ms and a peak of 6864 ms, so the search was flagging before it began.
    // The bot had to run at 8 threads to stay alive.
    //
    // Now the threads are created once and PARK on a semaphore between searches.
    // Waking a parked thread is a kernel signal, not a thread creation, so the
    // per-move cost stops depending on the thread count.
    private Thread[] _pool = [];
    private SemaphoreSlim[] _go = [];
    private CountdownEvent? _done;
    private volatile bool _poolShutdown;

    // A helper that never returns from FindBestMove - a real hang, not just a
    // slow node - is quarantined forever: .NET has no safe way to reclaim a
    // stuck managed thread, so the only way to stop it from re-freezing every
    // future move is to never wait on it again. Measured once on 2026-09-12
    // (Threads=12, an 8-man king+bishop+pawns ending): the helper never came
    // back after "info depth 23", _done.Wait() blocked with no timeout, and
    // the whole engine - and the lichess bot behind it, concurrency 1 - sat
    // frozen for 74 minutes until the process was killed by hand. The
    // position sat right at WonBandMaxMen's default cutoff (8 men), the area
    // of this codebase with the worst history of tablebase-adjacent bugs, but
    // the exact stuck code path was not isolated; this bounds the damage
    // instead of chasing a repro that did not reproduce outside the game.
    //
    // Quarantine is NOT forever any more (2026-09-25): a quarantined helper
    // that finally returns rejoins the pool at the next search. Most helpers
    // that miss the deadline are not hung, they are slow - the Windows bot's
    // tablebases lived on a mechanical disk, the tables are memory-mapped, and
    // a helper deep in tablebase territory page-faults on every probe while
    // the stop check only runs every StopCheckInterval nodes. Eleven of 24
    // helpers were quarantined at once in one game and the engine played the
    // rest of it on 13 threads; the parked helpers were all back within
    // minutes. A helper that really never returns is still never awaited.
    private const int HelperWatchdogMs = 3000;
    private bool[] _helperQuarantined = [];
    private bool[] _workerFinished = [];
    private long[] _quarantinedAt = [];
    // Bumped by every RebuildPool. A thread from an older pool that returns
    // from a stale search after the arrays were replaced exits instead of
    // indexing (or parking on) the new pool's slots.
    private int _poolGeneration;
    // Tests only (set by reflection): runs on a helper between its search and
    // publishing the result, to simulate a helper that comes back late.
    private static Action<int>? s_helperReturnHook;
    // Orders "the watchdog quarantines this slot" against "this slot signals
    // _done" (2026-09-14): a helper quarantined after the timeout used to
    // signal the countdown of a LATER search when it finally returned, and a
    // signal on a countdown already at zero throws on the worker thread and
    // takes the whole process down (unhandled InvalidOperationException in
    // WorkerLoop, gauntlet game 117, 60+1, four threads).
    private readonly object _quarantineGate = new();

    // Raised with a plain diagnostic line when something abnormal happens
    // that the UCI host should surface as "info string" (the engine facade
    // has no output stream of its own). Currently only the helper watchdog
    // uses it.
    public event Action<string>? Diagnostic;

    // Per-search state handed to the workers. Written by the main thread before
    // the go signal is released and read by the worker after it, so the
    // semaphore is what publishes them - no other synchronisation is needed.
    private Board[] _workerBoards = [];
    private SearchResult[] _workerResults = [];
    private SearchLimits _workerLimits;
    private CancellationToken _workerToken;

    // UCI "Threads": number of parallel search threads (1 = single-threaded).
    public int Threads
    {
        get => _threads;
        set
        {
            int v = Math.Clamp(value, 1, MaxThreads);
            if (v == _threads)
                return;
            _threads = v;
            _helpersStale = true; // pool size changed: rebuild before next search
        }
    }

    // Default search depth when no explicit limit is given. v0.2's TT,
    // quiescence, move ordering and LMR make depth 6 respond in well under a
    // second in typical middlegames (v0.1 could only afford 4).
    public int DefaultDepth { get; set; } = 6;

    // Searches with an explicit depth/time limit. Synchronous and potentially
    // slow: interactive consumers (GUI) must invoke it from a background
    // thread and use the token to be able to cancel it. 'progress' (optional)
    // receives a snapshot after each completed search depth.
    // 'excludedRootMoves' (default null): forwarded to the single-threaded
    // search only (see AlphaBetaSearch.FindBestMove) - DataGen's self-play
    // loop, the only caller that uses this, always runs Threads=1 per game
    // instance. Passing it with Threads>1 is a no-op, not an error: the
    // Lazy-SMP vote path does not thread exclusion through the helper pool.
    public SearchResult FindBestMove(Board board, SearchLimits limits,
                                     CancellationToken cancellation = default,
                                     IProgress<SearchProgress>? progress = null,
                                     MoveList? excludedRootMoves = null)
    {
        Volatile.Write(ref _searchInFlight, true);
        ulong rootKey = board.ZobristKey;
        _search.RepetitionHintScore = RepetitionHint(board);
        try
        {
            SearchResult result;
            if (_threads <= 1)
            {
                _search.SearchSerial = 0; // alone: rank the tablebase root directly
                result = _search.FindBestMove(board, limits, cancellation, progress, excludedRootMoves: excludedRootMoves);
            }
            else
            {
                result = FindBestMoveParallel(board, limits, cancellation, progress);
            }
            RecordRootScore(rootKey, result);
            return result;
        }
        finally
        {
            Volatile.Write(ref _searchInFlight, false);
        }
    }

    // The scores of the two newest searches of this game, by root key, for
    // AlphaBetaSearch.RepetitionHintScore. Two, because a "go ponder" search
    // that missed sits between our previous move's search and the next one:
    // the position two plies back is then the OLDER of the two roots.
    private ulong _hintKeyNew, _hintKeyOld;
    private int _hintScoreNew, _hintScoreOld;

    private int RepetitionHint(Board board)
    {
        if (!_search.UseRepetitionSearchHint)
            return AlphaBetaSearch.NoRepetitionHint;
        ulong back = board.HistoryKeyBack(2);
        if (back == 0)
            return AlphaBetaSearch.NoRepetitionHint;
        if (back == _hintKeyNew)
            return _hintScoreNew;
        if (back == _hintKeyOld)
            return _hintScoreOld;
        return AlphaBetaSearch.NoRepetitionHint;
    }

    // The hint the most recent search ran with (tests).
    public int LastRepetitionHint => _search.RepetitionHintScore;

    private void RecordRootScore(ulong rootKey, SearchResult result)
    {
        if (result.BestMove == Move.None)
            return;

        // Depth 0 is an answer without a search (a forced move, say) and its
        // score is a placeholder. What this search knew about the game is the
        // hint it ran with, from the same side to move: pass that on, or the
        // search two plies later cannot tell that the game was already lost.
        int score = result.Score;
        if (result.Depth == 0)
        {
            score = _search.RepetitionHintScore;
            if (score == AlphaBetaSearch.NoRepetitionHint)
                return;
        }

        _hintKeyOld = _hintKeyNew;
        _hintScoreOld = _hintScoreNew;
        _hintKeyNew = rootKey;
        _hintScoreNew = score;
    }

    // True between the start and the end of FindBestMove; read by ResizeHash.
    private bool _searchInFlight;

    // The pool's shared root tablebase ranking and the serial of its search.
    private readonly RootTablebaseMemo _rootTbMemo = new();
    private int _searchSerial;

    // Hands a running "go ponder" search its real clock instead of stopping it
    // and starting again (see AlphaBetaSearch.ApplyClockLimits). Returns false
    // when the search cannot take one, and the caller must then relaunch.
    //
    // Only the MAIN worker owns time management under Lazy SMP - the helpers
    // run until the token stops them - so converting it is the whole job: when
    // it returns, the normal end-of-search path stops and gathers the pool
    // exactly as it does for any other search.
    public bool ApplyPonderhitClock(SearchLimits limits) =>
        _search.ApplyClockLimits(limits);

    // The move the shared transposition table stores for this position, or
    // Move.None. Not validated: the caller checks it against the legal moves.
    public Move TableMove(Board board) =>
        _search.Tt.Probe(board.ZobristKey, out var entry) ? entry.BestMove : Move.None;

    // Lazy SMP search: main worker (this thread) plus Threads-1 helpers on
    // dedicated threads, all sharing one transposition table. The main worker
    // owns time management; when it returns, the helpers are stopped and the
    // workers vote on the best move.
    private SearchResult FindBestMoveParallel(Board board, SearchLimits limits,
                                              CancellationToken cancellation,
                                              IProgress<SearchProgress>? progress)
    {
        EnsureHelpers();
        int n = _threads;

        // One root tablebase ranking for the whole pool (see RootTablebaseMemo).
        // The helpers get the serial only as they are woken (below): a helper
        // still out in quarantine may be inside the root filter of an OLDER
        // search, and stamping the memo with this serial would hand this
        // search the root moves of another position.
        int serial = ++_searchSerial;
        if (serial == 0)
            serial = ++_searchSerial;
        _search.SearchSerial = serial;

        // Age the shared table exactly ONCE; every worker then runs with
        // newSearch:false so the shared generation is not bumped n times.
        _search.NewSearchTt();

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation);

        // Arrays are allocated once by EnsureHelpers and reused, so a search
        // allocates nothing here beyond the cloned boards.
        SearchResult[] results = _workerResults;
        for (int i = 0; i < n; i++)
        {
            results[i] = new SearchResult(Move.None, 0, 0);
            _workerBoards[i] = board.Clone();
        }

        // Helpers search until stopped (token), but respect an explicit depth
        // cap so "go depth N" does not run them unbounded.
        _workerLimits = limits.MaxDepth == SearchLimits.DepthUnlimited
            ? SearchLimits.Unlimited()
            : SearchLimits.Depth(limits.MaxDepth);
        _workerToken = linked.Token;

        // THE HELPERS' CHANGE COUNTERS ARE DELIBERATELY *NOT* ZEROED HERE.
        //
        // Each helper zeroes its own inside FindBestMove, i.e. AFTER the
        // semaphore release below, so the main worker's first iteration can read
        // a helper still carrying the PREVIOUS search's total. The peer delta
        // then comes back inflated on iteration 1 and NEGATIVE on iteration 2,
        // when the helper finally resets and the sum collapses. A negative delta
        // drove the instability factor below zero and the whole time budget with
        // it, and a negative budget is already expired at elapsed 0, so the
        // search returned its depth-2 move: the bot handing a rook to an
        // adjacent king with 34 s on the clock. Reproduced by replaying a real
        // game against one warm process, traced to total=-246 ms, and the
        // arithmetic reproduces that trace to three decimals.
        //
        // Zeroing them here closes the race properly, and it MEASURED WORSE:
        // -7.9 Elo over 836 games at 30+0.3, SPRT concluding H0.
        //
        // Because the race had TWO effects and only one was a disaster. The
        // stale total inflated the instability factor on the FIRST iteration
        // (inst=3.306 in the captured trace) and only collapsed the budget on
        // the second. On every move where it never collapsed, the engine simply
        // thought about three times longer - and this engine is measured
        // spending 43% of its clock, so that accidental extension was
        // compensating a time manager that is too conservative.
        //
        // So the negative clamp in the search keeps the disaster impossible
        // while the extension stays. That is knowingly keeping a wrong number
        // for a right effect, defensible only because both halves are measured.
        // The honest repair is the time manager itself, and it is a separate
        // change with its own measurement.

        // The try opens before the wake on purpose: a wake that throws (the
        // SemaphoreFullException a broken protocol raises, see RebuildPool)
        // would otherwise leave the helpers already woken searching on an
        // uncancelled token, the zombie pool the finally exists to prevent.
        // A helper counted but never woken then costs the watchdog once and
        // ends in quarantine, which is the lesser failure.
        try
        {
            // Wake the parked workers. Everything they read was written above,
            // and the semaphore release is the barrier that publishes it. _done
            // counts them back in after the main worker decides. Quarantined
            // helpers (see the watchdog below) are still inside a previous call
            // - skip them, both in the release and in the count _done waits
            // for, or this move would pay the watchdog timeout again. Under the
            // gate: a helper rejoining concurrently must not flip its flag
            // between the count and the release, or a released-but-uncounted
            // helper would signal a countdown already at zero.
            int activeHelpers = 0;
            lock (_quarantineGate)
            {
                for (int i = 0; i < n - 1; i++)
                {
                    _workerFinished[i] = _helperQuarantined[i];
                    if (!_helperQuarantined[i])
                        activeHelpers++;
                }
                _done!.Reset(activeHelpers);
                for (int i = 1; i < n; i++)
                {
                    if (!_helperQuarantined[i - 1])
                    {
                        _helpers[i - 1].SearchSerial = serial;
                        _helpers[i - 1].ResetLiveCounters();
                        _go[i - 1].Release();
                    }
                }
            }

            // Couple the pool to the main worker's time manager: its
            // instability factor averages root best-move changes over ALL
            // workers (peer sum / thread count), which keeps it low-variance
            // instead of letting one thread's noisy count spike the budget.
            // Reset afterwards so the single-threaded path (which uses _search
            // directly) is never affected.
            AlphaBetaSearch[] pool = _helpers;
            int lastPeerTotal = 0; // fresh per search; peer func runs only on the main thread
            _search.SearchThreadCount = n;
            _search.PeerBestMoveChanges = () =>
            {
                int cur = 0;
                for (int i = 0; i < pool.Length; i++)
                    cur += pool[i].BestMoveChangesTotal;
                int delta = cur - lastPeerTotal; // changes since the last main iteration
                lastPeerTotal = cur;
                return delta;
            };

            // The main worker runs on the calling thread so its "info" progress
            // is reported from where the UCI host expects it.
            IProgress<SearchProgress>? poolProgress =
                progress is null ? null : new PoolProgress(this, progress, n);
            results[0] = _search.FindBestMove(_workerBoards[0], limits, linked.Token, poolProgress, newSearch: false);
        }
        finally
        {
            _search.SearchThreadCount = 1;
            _search.PeerBestMoveChanges = null;

            // Main decided (time/depth/nodes) or threw: stop the helpers and
            // gather. The workers are NOT joined - they park again for the
            // next search - so this waits on the countdown instead. Waiting is
            // still mandatory: reading their results while they are
            // mid-search would race.
            //
            // Stop and gather the helpers on every exit path: disposing the
            // linked source uncancelled also unlinks it from the caller token,
            // and helpers on unlimited limits would never stop. A main worker
            // that threw (a progress sink that failed, say) used to leave the
            // whole pool searching forever, and every later search then lost
            // HelperWatchdogMs and its helpers to the quarantine.
            //
            // Bounded, not unbounded: every helper checks the cancellation
            // token every StopCheckInterval nodes, so in the overwhelming
            // majority of searches this returns in well under a millisecond of
            // the deadline. A helper that is not back within HelperWatchdogMs
            // is quarantined: not awaited, not used, its late result
            // discarded, until it returns on its own and rejoins (see
            // WorkerLoop).
            linked.Cancel();
            if (!_done!.Wait(HelperWatchdogMs))
                QuarantineStragglers(n);
        }

        long totalNodes = 0;
        foreach (SearchResult r in results)
            totalNodes += r.NodesSearched;

        // Depth-limited / analysis searches take the main thread's line as-is;
        // time-controlled play votes across the threads for robustness.
        SearchResult chosen = limits.MaxDepth != SearchLimits.DepthUnlimited
            ? results[0]
            : VoteBestResult(results);

        // Logged so the bot's logs can say how often, and where, the vote
        // overrules the main thread (the 2026-09-27 review could not compare
        // the two hosts because nothing recorded it).
        if (chosen.BestMove != results[0].BestMove && results[0].BestMove != Move.None)
            Diagnostic?.Invoke(
                $"vote chose {chosen.BestMove} (depth {chosen.Depth}, score {chosen.Score}) over the "
              + $"main thread's {results[0].BestMove} (depth {results[0].Depth}, score {results[0].Score})");

        return chosen with { NodesSearched = totalNodes };
    }

    // Quarantines every helper of an n-thread search that has not come back
    // from the stop (see HelperWatchdogMs).
    private void QuarantineStragglers(int n)
    {
        lock (_quarantineGate)
        {
            for (int i = 0; i < n - 1; i++)
            {
                if (_helperQuarantined[i] || _workerFinished[i])
                    continue;
                _helperQuarantined[i] = true;
                _quarantinedAt[i] = Environment.TickCount64;
                Diagnostic?.Invoke(
                    $"helper thread {i + 1} did not honour cancellation within "
                  + $"{HelperWatchdogMs} ms - quarantined until it returns");
            }
        }
    }

    // Builds the helper pool ahead of the first search (UCI "ucinewgame" and
    // "isready"), so rebuilding up to 31 searchers and their threads is not
    // paid inside the first move's clock: measured on the bot at 24 threads,
    // the first search of every game spent a median 41 ms reaching depth 1
    // against 1 ms on later moves. Skipped while a search is in flight; the
    // search itself still calls EnsureHelpers, which is then a cheap re-sync.
    public void PrepareSearchThreads()
    {
        if (_threads > 1 && !Volatile.Read(ref _searchInFlight))
            EnsureHelpers();
    }

    // Rebuilds the helper pool when the thread count or evaluator changed, then
    // re-syncs the tunable settings onto every helper.
    private void EnsureHelpers()
    {
        int need = _threads - 1;
        if (_helpersStale || _helpers.Length != need)
        {
            var pool = new AlphaBetaSearch[need];
            for (int i = 0; i < need; i++)
                pool[i] = new AlphaBetaSearch(_search.Evaluator.Clone(), _search.Tt);
            _helpers = pool;
            _helpersStale = false;
        }

        _search.RootTbMemo = _rootTbMemo;
        foreach (AlphaBetaSearch h in _helpers)
            h.RootTbMemo = _rootTbMemo;

        // The worker THREADS are rebuilt only when the count changes, not when
        // the searchers are replaced. A new game or a new evaluator swaps
        // _helpers, and the parked threads simply pick up the new instances on
        // their next wake-up - which is the whole point of keeping them alive.
        if (_pool.Length != need)
            RebuildPool(need);

        // Helpers are numbered from 1; the main worker keeps 0 and never skips
        // a depth, which is what preserves the single-threaded node counts.
        for (int i = 0; i < _helpers.Length; i++)
            _helpers[i].WorkerIndex = i + 1;

        foreach (AlphaBetaSearch h in _helpers)
        {
            h.UseSmpDiversify = _search.UseSmpDiversify;
            h.UseAspFailHighReduce = _search.UseAspFailHighReduce;
            h.UseAspRecentreLow = _search.UseAspRecentreLow;
            h.UseSingularDouble = _search.UseSingularDouble;
            h.UseQsFailHighBlend = _search.UseQsFailHighBlend;
            h.UseSmpAspDiversify = _search.UseSmpAspDiversify;
            h.Profile = _search.Profile;
            h.UseOptimism = _search.UseOptimism;
            h.UseFailLowCorrection = _search.UseFailLowCorrection;
            h.UseDynamicAspiration = _search.UseDynamicAspiration;
            h.UseHistoryBonus = _search.UseHistoryBonus;
            h.UseCorrectionLmr = _search.UseCorrectionLmr;
            h.UseKillerShallowing = _search.UseKillerShallowing;
            h.UseTbPvCap = _search.UseTbPvCap;
            h.UseTbResistance = _search.UseTbResistance;
            h.UseTbDrawProbeAlways = _search.UseTbDrawProbeAlways;
            h.UseTbWinTieBreak = _search.UseTbWinTieBreak;
            h.WonBandMaxMen = _search.WonBandMaxMen;
            h.UseWonBandPromoGuard = _search.UseWonBandPromoGuard;
            h.UseLostResistance = _search.UseLostResistance;
            h.LostResistanceBound = _search.LostResistanceBound;
            // Helpers MUST carry the same contempt as the main thread: they
            // share one transposition table, and two threads scoring the same
            // draw differently would write disagreeing bounds into it.
            h.ContemptCp = _search.ContemptCp;
            h.UseCaptureLmr = _search.UseCaptureLmr;
            h.UseCutNodeLmr = _search.UseCutNodeLmr;
            h.UseCutNodeLmrTtPv = _search.UseCutNodeLmrTtPv;
            h.UseSingularRfp = _search.UseSingularRfp;
            h.UsePvQuietPrune = _search.UsePvQuietPrune;
            h.UseStatScoreLmr = _search.UseStatScoreLmr;
            h.UseNodeTimeFactor = _search.UseNodeTimeFactor;
            h.UseEvalStabilityTime = _search.UseEvalStabilityTime;
            h.UseRootSafetyNet = _search.UseRootSafetyNet;
            h.UsePonderMinThink = _search.UsePonderMinThink;
            h.UseEasyMoveWinOnly = _search.UseEasyMoveWinOnly;
            h.UseSlowTcEasyMoveDamp = _search.UseSlowTcEasyMoveDamp;
            h.UseQsStackMove = _search.UseQsStackMove;
            h.UseCheckExemptFutility = _search.UseCheckExemptFutility;
            h.UseMateDistancePruning = _search.UseMateDistancePruning;
            h.UseTtNoPvCutoff = _search.UseTtNoPvCutoff;
            h.UseEasyMoveFiftyGuard = _search.UseEasyMoveFiftyGuard;
            h.UseDrawTieBreak = _search.UseDrawTieBreak;
            h.UseSmpOvershootTaper = _search.UseSmpOvershootTaper;
            h.UseRepetitionAfterRoot = _search.UseRepetitionAfterRoot;
            h.UseRepetitionStrictWhenWorse = _search.UseRepetitionStrictWhenWorse;
            h.UseRepetitionSearchHint = _search.UseRepetitionSearchHint;
            h.RepetitionHintScore = _search.RepetitionHintScore;
            h.UseNmpNonPvOnly = _search.UseNmpNonPvOnly;
            h.UseNmpCutNodeOnly = _search.UseNmpCutNodeOnly;
            h.UseTtEvalRefine = _search.UseTtEvalRefine;
            h.UseTtKeepMoveOnFailLow = _search.UseTtKeepMoveOnFailLow;
            h.UseRootScoreOrdering = _search.UseRootScoreOrdering;
            h.UseNoDecayOnRelaunch = _search.UseNoDecayOnRelaunch;
            h.UseQsChecks = _search.UseQsChecks;
            h.UseFutilityFailSoft = _search.UseFutilityFailSoft;
            h.UseHistoryPrune = _search.UseHistoryPrune;
            h.HistoryPruneScale = _search.HistoryPruneScale;
            h.UsePruneLossGuard = _search.UsePruneLossGuard;
            h.UseLosingCaptureOrder = _search.UseLosingCaptureOrder;
            h.UseSmallProbCutExact = _search.UseSmallProbCutExact;
            h.UseImprovingAboveBeta = _search.UseImprovingAboveBeta;
            h.UseGoodCaptureSlack = _search.UseGoodCaptureSlack;
            h.UseHistoryPruneCounts = _search.UseHistoryPruneCounts;
            h.UseNmpEvalR = _search.UseNmpEvalR;
            h.UseTtCutoffHistory = _search.UseTtCutoffHistory;
            h.UseCutoffCountLmrAllNode = _search.UseCutoffCountLmrAllNode;
            h.UsePvWindowEarly = _search.UsePvWindowEarly;
            h.UseTtRule50Guard = _search.UseTtRule50Guard;
            h.UseQsContCorrection = _search.UseQsContCorrection;
            h.UseSingularTight = _search.UseSingularTight;
            h.UseQsEntryKey = _search.UseQsEntryKey;
            h.UseLmpAllDepths = _search.UseLmpAllDepths;
            h.UseQuietSeePrune = _search.UseQuietSeePrune;
            h.UsePriorFailLowBonus = _search.UsePriorFailLowBonus;
            h.UseHindsightDepth = _search.UseHindsightDepth;
            h.UseCaptureSeePruneDeep = _search.UseCaptureSeePruneDeep;
            h.CaptureSeeHistK = _search.CaptureSeeHistK;
            h.UsePruningLadder = _search.UsePruningLadder;
            h.UsePruningLadderFutility = _search.UsePruningLadderFutility;
            h.SyzygyProbeLimit = _search.SyzygyProbeLimit;
            h.SyzygyProbeDepth = _search.SyzygyProbeDepth;
            h.Syzygy50MoveRule = _search.Syzygy50MoveRule;
        }
    }

    // Creates the worker threads for a helper count, retiring the previous ones
    // first. Called once at startup and then only if "Threads" changes, so
    // thread creation stops being a per-move cost.
    private void RebuildPool(int need)
    {
        ShutdownPool();

        // Slot 0 belongs to the main worker, so both arrays hold need + 1.
        _workerBoards = new Board[need + 1];
        _workerResults = new SearchResult[need + 1];
        if (need == 0)
            return;

        _poolShutdown = false;
        _go = new SemaphoreSlim[need];
        _pool = new Thread[need];
        lock (_quarantineGate)
        {
            _poolGeneration++;
            _helperQuarantined = new bool[need];
            _workerFinished = new bool[need];
            _quarantinedAt = new long[need];
        }
        // Seeded at 1 only so the countdown is valid before the first search;
        // every search resets it to the live worker count.
        _done = new CountdownEvent(1);
        for (int i = 0; i < need; i++)
        {
            // maxCount 1: a search releases exactly one permit per worker and
            // then waits for all of them, so a second outstanding permit would
            // mean the protocol had already been broken. Let it throw there
            // rather than silently run a worker twice on one position.
            _go[i] = new SemaphoreSlim(0, 1);
            int index = i;
            _pool[i] = new Thread(() => WorkerLoop(index))
            {
                IsBackground = true,
                Name = $"NoaSearch-{index + 1}",
            };
            _pool[i].Start();
        }
    }

    // Retires the current worker threads. Only ever called with no search in
    // flight (from EnsureHelpers, before a search starts), which is what makes
    // it safe to swap the arrays the workers index into afterwards.
    private void ShutdownPool()
    {
        // Retire the generation FIRST. A quarantined thread that returns
        // between the shutdown below and the bump in RebuildPool would
        // otherwise still match it and index (or park on) slots this method
        // disposes - and with a pool rebuilt for zero helpers the bump there
        // never came at all.
        lock (_quarantineGate)
            _poolGeneration++;

        if (_pool.Length == 0)
            return;

        _poolShutdown = true;
        foreach (SemaphoreSlim go in _go)
            go.Release();
        for (int i = 0; i < _pool.Length; i++)
        {
            // A quarantined thread is still inside a stale FindBestMove call
            // and may never come back - joining it would just trade one
            // unbounded wait for another (e.g. the GUI changing "Threads"
            // would freeze here instead of at the next move). If it does come
            // back, the generation check in WorkerLoop makes it exit.
            if (i < _helperQuarantined.Length && _helperQuarantined[i])
                continue;
            _pool[i].Join();
        }
        foreach (SemaphoreSlim go in _go)
            go.Dispose();
        _done?.Dispose();

        _pool = [];
        _go = [];
        _done = null;
    }

    // A parked worker: wait to be woken, search, report, park again. It reads
    // _helpers on every wake-up rather than capturing it, so replacing the
    // searchers (new game, new evaluator) needs no new threads.
    private void WorkerLoop(int index)
    {
        int generation = Volatile.Read(ref _poolGeneration);
        while (true)
        {
            _go[index].Wait();
            if (_poolShutdown)
                return;

            SearchResult result;
            try
            {
                result = _helpers[index].FindBestMove(
                    _workerBoards[index + 1], _workerLimits, _workerToken, null, newSearch: false);
            }
            catch
            {
                // A helper that throws must not take the search down with it:
                // the main worker's line is what gets played. Report an empty
                // result, which the vote skips.
                result = new SearchResult(Move.None, 0, 0);
            }
            s_helperReturnHook?.Invoke(index);

            // MUST run on every path (the catch above swallows everything). A
            // missed signal used to hang the engine forever on the next
            // _done.Wait() - _done.Wait() is bounded now. Under the gate: a
            // slot the watchdog has quarantined does not signal - its
            // countdown belongs to a search that stopped waiting for it - and
            // does not publish its result either: _workerResults is reused by
            // every search, so a late result from an OLD position written into
            // it could win the vote of the search running now. It rejoins
            // instead, and the next search counts and wakes it again.
            long lateMs = -1;
            lock (_quarantineGate)
            {
                if (generation != _poolGeneration)
                    return;
                _workerFinished[index] = true;
                if (_helperQuarantined[index])
                {
                    _helperQuarantined[index] = false;
                    lateMs = Environment.TickCount64 - _quarantinedAt[index];
                }
                else
                {
                    _workerResults[index + 1] = result;
                    _done!.Signal();
                }
            }
            if (lateMs >= 0)
                Diagnostic?.Invoke(
                    $"helper thread {index + 1} returned {HelperWatchdogMs + lateMs} ms after the stop and rejoined the pool");
        }
    }

    // Move voting across the workers (score-weighted, decisive-aware). Each
    // worker contributes its last completed iteration's best move and score.
    private SearchResult VoteBestResult(SearchResult[] results)
    {
        // The decisive range starts at the bottom of the tablebase band, not at
        // the mate range: a tablebase verdict is as certain as a mate and sits
        // just below it (see TbScoreBound). With the bound at the mate range a
        // tablebase loss was an ordinary score and the vote counted heads: on
        // 2026-10-29 (lichess.org/ipgJS7HK, move 52) the main worker's longest
        // resistance, -19978, lost the vote to a faster loss, -19990.
        const int decisiveBound = AlphaBetaSearch.TbScoreBound;

        // A HELPER MAY ONLY VOTE IF IT SEARCHED AT LEAST AS DEEP AS THE MAIN
        // WORKER. Scores from different depths are not comparable: a helper
        // still at depth 1 reports a far rosier number than a main worker at
        // depth 17, purely because it has not met the refutation yet, and the
        // weighting below then hands it the vote by a wide margin.
        //
        // This is not hypothetical. On 2026-08-09 the bot played 18...Nxe3 into
        // mate in one while every info line it printed reported the correct
        // move: the PV comes from the main worker, the move came from here. It
        // happened twice in four minutes once the helpers started fast enough to
        // return a depth-1 result at all. The deeper helpers still vote, which
        // is the whole point of the vote; the blind ones no longer do.
        //
        // SmpVoteAll relaxes the gate by ONE ply. The reference gates by score
        // provenance, not depth, and counts every thread; our hard gate
        // disenfranchises every helper caught mid-iteration when the stop
        // lands, which at 24 workers is roughly half the pool at the moment
        // the vote is what the thread count is paying for. One ply below the
        // main is a completed iteration of essentially current information;
        // depth-1 rosiness stays excluded by the distance to mainDepth.
        int mainDepth = results[0].Depth;
        // Never above the main's own depth: a main worker stopped before its
        // first iteration completed reports depth 0, and a floor of 1 then
        // left it out of its own vote - the comparison below reads its tally
        // unconditionally and threw KeyNotFoundException.
        int voteDepth = UseSmpVoteAll ? Math.Min(mainDepth, Math.Max(1, mainDepth - 1)) : mainDepth;
        if (results[0].BestMove == Move.None)
            return results[0]; // no legal move: nothing to vote on

        static bool Eligible(SearchResult r, int minDepth)
            => r.BestMove != Move.None && r.Depth >= minDepth;

        int minScore = int.MaxValue;
        foreach (SearchResult r in results)
            if (Eligible(r, voteDepth) && r.Score < minScore)
                minScore = r.Score;

        var votes = new Dictionary<Move, long>();
        foreach (SearchResult r in results)
        {
            if (!Eligible(r, voteDepth))
                continue;
            votes.TryGetValue(r.BestMove, out long v);
            votes[r.BestMove] = v + (r.Score - minScore) + 14;
        }

        int bestIdx = 0; // worker 0 (main) always has a valid completed result
        for (int i = 1; i < results.Length; i++)
        {
            if (!Eligible(results[i], voteDepth))
                continue;

            SearchResult best = results[bestIdx];
            SearchResult cur = results[i];

            // DECISIVE MEANS WINNING, NOT "FAR FROM ZERO". These two tests
            // used Math.Abs, so a worker that had found a forced LOSS counted
            // as decisive - and `curDecisive` short-circuits the whole vote.
            // A single worker announcing "I am mated" therefore took the move
            // outright, no matter what the others had found; and once such a
            // result sat in bestIdx, the branch below preferred the largest
            // |score| among decisive ones, which for losses is the SHORTEST
            // mate. The engine picked the fastest way to be mated and then
            // printed the main worker's sane PV next to it.
            //
            // Being mated is not a claim worth acting on: every alternative is
            // at least as good. The `cur.Score > -decisiveBound` test below
            // already keeps mated workers out of the ordinary vote, so with
            // the sign restored a lost result can no longer win anything.
            bool bestDecisive = best.Score >= decisiveBound;
            bool bestLost = best.Score <= -decisiveBound;
            bool curDecisive = cur.Score >= decisiveBound;

            if (bestDecisive)
            {
                // Among winning lines prefer the shortest mate: higher score.
                if (curDecisive && cur.Score > best.Score)
                    bestIdx = i;
            }
            else if (bestLost)
            {
                // Every line seen so far loses by force: take the one that
                // resists longest, or any worker that found something better,
                // and never count heads among defeats.
                if (cur.Score > best.Score)
                    bestIdx = i;
            }
            else if (curDecisive
                     || (cur.Score > -decisiveBound
                         && votes[cur.BestMove] > votes[best.BestMove]))
            {
                bestIdx = i;
            }
        }
        return results[bestIdx];
    }

    // Convenience overload: fixed-depth search (DefaultDepth when omitted).
    public SearchResult FindBestMove(Board board, int? depth = null,
                                     CancellationToken cancellation = default,
                                     IProgress<SearchProgress>? progress = null)
        => FindBestMove(board, SearchLimits.Depth(depth ?? DefaultDepth), cancellation, progress);

    // Forgets everything learned in the current game (transposition table,
    // heuristics). Call it when a NEW game starts ("ucinewgame").
    public void NewGame()
    {
        _search.Reset();
        _helpersStale = true; // rebuild helpers fresh (empty history) next search
        _hintKeyNew = _hintKeyOld = 0;
    }

    // Reallocates the transposition table ("setoption name Hash value N", or
    // the large-pages switch). The old block is released at once unless a
    // worker may still be reading it: a search in flight (a GUI resizing
    // mid-search) or a helper quarantined for missing a stop, which keeps
    // searching until it notices. Then it lives as long as the table.
    public void ResizeHash(int sizeMb)
    {
        bool readerOut = Volatile.Read(ref _searchInFlight);
        lock (_quarantineGate)
            readerOut |= Array.IndexOf(_helperQuarantined, true) >= 0;
        _search.ResizeTT(sizeMb, releaseOld: !readerOut);
    }

    // Whether the transposition table currently sits in large pages.
    public bool HashInLargePages => _search.Tt.UsesLargePages;
    public int HashSizeMb => _search.Tt.SizeMb;

    // Permill of the transposition table in use by the current search.
    public int HashFull => _search.Tt.Hashfull();

    // Syzygy probing settings, driven by the UCI options of the same name.
    public int SyzygyProbeLimit { set => _search.SyzygyProbeLimit = value; }
    public int SyzygyProbeDepth { set => _search.SyzygyProbeDepth = value; }
    public bool Syzygy50MoveRule { set => _search.Syzygy50MoveRule = value; }

    // Positions this search resolved from tablebases (UCI "tbhits").
    public long TbHits
    {
        get
        {
            long hits = _search.TbHits;
            for (int i = 0; i < _threads - 1 && i < _helpers.Length; i++)
                if (CountsForThisSearch(i))
                    hits += _helpers[i].TbHits;
            return hits;
        }
    }

    // A helper back from quarantine in the middle of a search still holds the
    // counters of the search it was stuck in.
    private bool CountsForThisSearch(int i) =>
        !_helperQuarantined[i] && _helpers[i].SearchSerial == _searchSerial;

    // The info lines count the whole pool: the main worker reports its own
    // nodes and each helper's counter is added as it stands.
    private sealed class PoolProgress(ChessEngine engine, IProgress<SearchProgress> inner, int threads)
        : IProgress<SearchProgress>
    {
        public void Report(SearchProgress value)
        {
            long nodes = value.NodesSearched;
            for (int i = 0; i < threads - 1 && i < engine._helpers.Length; i++)
                if (engine.CountsForThisSearch(i))
                    nodes += engine._helpers[i].NodesSoFar;
            inner.Report(value with { NodesSearched = nodes });
        }
    }

    // Must be called after the tablebases are (re)loaded: the search caches
    // the largest piece count worth probing.
    public void RefreshTablebaseLimit() => _search.RefreshTbLimit();

    // Active parameter profile (Default/Bullet, see EngineProfile).
    public Profiles.EngineProfile Profile
    {
        get => _search.Profile;
        set => _search.Profile = value;
    }

    // Root-score optimism (off by default, measured before it ships).
    public bool UseOptimism
    {
        get => _search.UseOptimism;
        set => _search.UseOptimism = value;
    }

    // The same gate licensing the reference's deep null reduction instead of
    // forbidding probes (off by default, measured before it ships).

    public bool UseFailLowCorrection
    {
        get => _search.UseFailLowCorrection;
        set => _search.UseFailLowCorrection = value;
    }

    public bool UseDynamicAspiration
    {
        get => _search.UseDynamicAspiration;
        set => _search.UseDynamicAspiration = value;
    }

    public bool UseHistoryBonus
    {
        get => _search.UseHistoryBonus;
        set => _search.UseHistoryBonus = value;
    }

    public bool UseTbPvCap
    {
        get => _search.UseTbPvCap;
        set => _search.UseTbPvCap = value;
    }

    public bool UseTbResistance
    {
        get => _search.UseTbResistance;
        set => _search.UseTbResistance = value;
    }

    public bool UseTbDrawProbeAlways
    {
        get => _search.UseTbDrawProbeAlways;
        set => _search.UseTbDrawProbeAlways = value;
    }
    public bool UseTbWinTieBreak
    {
        get => _search.UseTbWinTieBreak;
        set => _search.UseTbWinTieBreak = value;
    }

    public bool UseLostResistance
    {
        get => _search.UseLostResistance;
        set => _search.UseLostResistance = value;
    }

    public bool UseWonBandPromoGuard
    {
        get => _search.UseWonBandPromoGuard;
        set => _search.UseWonBandPromoGuard = value;
    }

    public int WonBandMaxMen
    {
        get => _search.WonBandMaxMen;
        set => _search.WonBandMaxMen = value;
    }

    public int LostResistanceBound
    {
        get => _search.LostResistanceBound;
        set => _search.LostResistanceBound = value;
    }

    public int ContemptCp
    {
        get => _search.ContemptCp;
        set => _search.ContemptCp = value;
    }

    public bool UseCaptureLmr
    {
        get => _search.UseCaptureLmr;
        set => _search.UseCaptureLmr = value;
    }

    public bool UseCorrectionLmr
    {
        get => _search.UseCorrectionLmr;
        set => _search.UseCorrectionLmr = value;
    }

    public bool UseKillerShallowing
    {
        get => _search.UseKillerShallowing;
        set => _search.UseKillerShallowing = value;
    }

    // histstats instrument: sampling lives on the main search only, so the
    // calibration runs single-threaded by construction.
    public void ArmStatScoreSampling() => _search.ArmStatScoreSampling();
    public string DumpStatScoreStats() => _search.DumpStatScoreStats();

    public bool UseCutNodeLmr
    {
        get => _search.UseCutNodeLmr;
        set => _search.UseCutNodeLmr = value;
    }

    public bool UseCutNodeLmrTtPv
    {
        get => _search.UseCutNodeLmrTtPv;
        set => _search.UseCutNodeLmrTtPv = value;
    }

    public bool UseSingularRfp
    {
        get => _search.UseSingularRfp;
        set => _search.UseSingularRfp = value;
    }

    public bool UsePvQuietPrune
    {
        get => _search.UsePvQuietPrune;
        set => _search.UsePvQuietPrune = value;
    }

    public bool UseNodeTimeFactor
    {
        get => _search.UseNodeTimeFactor;
        set => _search.UseNodeTimeFactor = value;
    }

    public bool UseEvalStabilityTime
    {
        get => _search.UseEvalStabilityTime;
        set => _search.UseEvalStabilityTime = value;
    }

    public bool UseRootSafetyNet
    {
        get => _search.UseRootSafetyNet;
        set => _search.UseRootSafetyNet = value;
    }

    public bool UsePonderMinThink
    {
        get => _search.UsePonderMinThink;
        set => _search.UsePonderMinThink = value;
    }

    public bool UseEasyMoveWinOnly
    {
        get => _search.UseEasyMoveWinOnly;
        set => _search.UseEasyMoveWinOnly = value;
    }

    public bool UseSlowTcEasyMoveDamp
    {
        get => _search.UseSlowTcEasyMoveDamp;
        set => _search.UseSlowTcEasyMoveDamp = value;
    }

    public bool UseQsStackMove
    {
        get => _search.UseQsStackMove;
        set => _search.UseQsStackMove = value;
    }

    public bool UseCheckExemptFutility
    {
        get => _search.UseCheckExemptFutility;
        set => _search.UseCheckExemptFutility = value;
    }


    public bool UseMateDistancePruning
    {
        get => _search.UseMateDistancePruning;
        set => _search.UseMateDistancePruning = value;
    }

    public bool UseTtNoPvCutoff
    {
        get => _search.UseTtNoPvCutoff;
        set => _search.UseTtNoPvCutoff = value;
    }

    public bool UseEasyMoveFiftyGuard
    {
        get => _search.UseEasyMoveFiftyGuard;
        set => _search.UseEasyMoveFiftyGuard = value;
    }

    public bool UseDrawTieBreak
    {
        get => _search.UseDrawTieBreak;
        set => _search.UseDrawTieBreak = value;
    }

    public bool UseSmpOvershootTaper
    {
        get => _search.UseSmpOvershootTaper;
        set => _search.UseSmpOvershootTaper = value;
    }

    public bool UseSmpDiversify
    {
        get => _search.UseSmpDiversify;
        set => _search.UseSmpDiversify = value;
    }

    public bool UseAspFailHighReduce
    {
        get => _search.UseAspFailHighReduce;
        set => _search.UseAspFailHighReduce = value;
    }

    public bool UseAspRecentreLow
    {
        get => _search.UseAspRecentreLow;
        set => _search.UseAspRecentreLow = value;
    }

    public bool UseSingularDouble
    {
        get => _search.UseSingularDouble;
        set => _search.UseSingularDouble = value;
    }

    public bool UseQsFailHighBlend
    {
        get => _search.UseQsFailHighBlend;
        set => _search.UseQsFailHighBlend = value;
    }

    // The 2026-09-08 audit switches (see AlphaBetaSearch for each one).
    public bool UseRepetitionAfterRoot
    {
        get => _search.UseRepetitionAfterRoot;
        set => _search.UseRepetitionAfterRoot = value;
    }

    public bool UseRepetitionSearchHint
    {
        get => _search.UseRepetitionSearchHint;
        set => _search.UseRepetitionSearchHint = value;
    }

    public bool UseRepetitionStrictWhenWorse
    {
        get => _search.UseRepetitionStrictWhenWorse;
        set => _search.UseRepetitionStrictWhenWorse = value;
    }

    public bool UseNmpNonPvOnly
    {
        get => _search.UseNmpNonPvOnly;
        set => _search.UseNmpNonPvOnly = value;
    }

    public bool UseNmpCutNodeOnly
    {
        get => _search.UseNmpCutNodeOnly;
        set => _search.UseNmpCutNodeOnly = value;
    }

    public bool UseTtEvalRefine
    {
        get => _search.UseTtEvalRefine;
        set => _search.UseTtEvalRefine = value;
    }

    public bool UseTtKeepMoveOnFailLow
    {
        get => _search.UseTtKeepMoveOnFailLow;
        set => _search.UseTtKeepMoveOnFailLow = value;
    }

    public bool UseRootScoreOrdering
    {
        get => _search.UseRootScoreOrdering;
        set => _search.UseRootScoreOrdering = value;
    }


    public bool UseNoDecayOnRelaunch
    {
        get => _search.UseNoDecayOnRelaunch;
        set => _search.UseNoDecayOnRelaunch = value;
    }

    public bool UseQsChecks
    {
        get => _search.UseQsChecks;
        set => _search.UseQsChecks = value;
    }

    public bool UseFutilityFailSoft
    {
        get => _search.UseFutilityFailSoft;
        set => _search.UseFutilityFailSoft = value;
    }



    public bool UseHistoryPrune
    {
        get => _search.UseHistoryPrune;
        set => _search.UseHistoryPrune = value;
    }

    public int HistoryPruneScale
    {
        get => _search.HistoryPruneScale;
        set => _search.HistoryPruneScale = value;
    }


    public bool UsePruneLossGuard
    {
        get => _search.UsePruneLossGuard;
        set => _search.UsePruneLossGuard = value;
    }


    public bool UseLosingCaptureOrder
    {
        get => _search.UseLosingCaptureOrder;
        set => _search.UseLosingCaptureOrder = value;
    }

    public bool UseSmallProbCutExact
    {
        get => _search.UseSmallProbCutExact;
        set => _search.UseSmallProbCutExact = value;
    }

    public bool UseImprovingAboveBeta
    {
        get => _search.UseImprovingAboveBeta;
        set => _search.UseImprovingAboveBeta = value;
    }

    public bool UseGoodCaptureSlack
    {
        get => _search.UseGoodCaptureSlack;
        set => _search.UseGoodCaptureSlack = value;
    }

    public bool UseHistoryPruneCounts
    {
        get => _search.UseHistoryPruneCounts;
        set => _search.UseHistoryPruneCounts = value;
    }

    public bool UseNmpEvalR
    {
        get => _search.UseNmpEvalR;
        set => _search.UseNmpEvalR = value;
    }

    public bool UseTtCutoffHistory
    {
        get => _search.UseTtCutoffHistory;
        set => _search.UseTtCutoffHistory = value;
    }

    public bool UseCutoffCountLmrAllNode
    {
        get => _search.UseCutoffCountLmrAllNode;
        set => _search.UseCutoffCountLmrAllNode = value;
    }

    public bool UsePvWindowEarly
    {
        get => _search.UsePvWindowEarly;
        set => _search.UsePvWindowEarly = value;
    }

    public bool UseTtRule50Guard
    {
        get => _search.UseTtRule50Guard;
        set => _search.UseTtRule50Guard = value;
    }



    public bool UseQsContCorrection
    {
        get => _search.UseQsContCorrection;
        set => _search.UseQsContCorrection = value;
    }

    public bool UseSingularTight
    {
        get => _search.UseSingularTight;
        set => _search.UseSingularTight = value;
    }

    public bool UseQsEntryKey
    {
        get => _search.UseQsEntryKey;
        set => _search.UseQsEntryKey = value;
    }

    public bool UseLmpAllDepths
    {
        get => _search.UseLmpAllDepths;
        set => _search.UseLmpAllDepths = value;
    }

    public bool UseQuietSeePrune
    {
        get => _search.UseQuietSeePrune;
        set => _search.UseQuietSeePrune = value;
    }
    public bool UsePriorFailLowBonus
    {
        get => _search.UsePriorFailLowBonus;
        set => _search.UsePriorFailLowBonus = value;
    }
    public bool UseHindsightDepth
    {
        get => _search.UseHindsightDepth;
        set => _search.UseHindsightDepth = value;
    }

    public bool UseCaptureSeePruneDeep
    {
        get => _search.UseCaptureSeePruneDeep;
        set => _search.UseCaptureSeePruneDeep = value;
    }

    public int CaptureSeeHistK
    {
        get => _search.CaptureSeeHistK;
        set => _search.CaptureSeeHistK = value;
    }

    public bool UseSmpAspDiversify
    {
        get => _search.UseSmpAspDiversify;
        set => _search.UseSmpAspDiversify = value;
    }

    // Widens the vote to helpers one completed iteration behind the main
    // worker (see VoteBestResult). Engine-level state because the vote is the
    // engine's, not any single worker's.
    public bool UseSmpVoteAll { get; set; }

    public bool UseStatScoreLmr
    {
        get => _search.UseStatScoreLmr;
        set => _search.UseStatScoreLmr = value;
    }

    public bool UsePruningLadder
    {
        get => _search.UsePruningLadder;
        set => _search.UsePruningLadder = value;
    }

    public bool UsePruningLadderFutility
    {
        get => _search.UsePruningLadderFutility;
        set => _search.UsePruningLadderFutility = value;
    }

    // ---- Evaluator selection (Classical / NNUE) ----

    private NnueEvaluator? _nnue;

    // True while the NNUE evaluator is the active one.
    public bool NnueActive { get; private set; }

    // SHA-256 of the loaded model (reproducibility logging), or null.
    public string? NnueModelSha256 => _nnue?.ModelSha256;

    // Loaded network weights, or null when no model is loaded. Exposed for the
    // `nnueprofile` command, which times the inference primitives directly.
    public NnueNetwork? NnueNetwork => _nnue?.Network;

    // Loads a .noannue model. On success the evaluator can be switched with
    // SetUseNnue; on failure the classical evaluator stays active and the
    // error explains why (the UCI host forwards it as "info string").
    public bool TryLoadNnueModel(string path, out string error)
    {
        if (!NnueModelLoader.TryLoad(path, out NnueNetwork? network, out error))
            return false;

        _nnue = new NnueEvaluator(network!);
        if (NnueActive)
        {
            _search.SetEvaluator(_nnue); // Refresh active instance.
            _helpersStale = true;        // helpers must clone the new evaluator
        }
        return true;
    }

    // Uses weights another engine already loaded: a process that runs many
    // engines (the data generator) needs one copy of the network, not one each.
    // The accumulators stay private to this engine.
    public void UseNnueNetwork(NnueNetwork network)
    {
        _nnue = new NnueEvaluator(network);
        if (NnueActive)
        {
            _search.SetEvaluator(_nnue);
            _helpersStale = true;
        }
    }

    public bool TryLoadNnueModel(ReadOnlySpan<byte> bytes, out string error)
    {
        if (!NnueModelLoader.TryParse(bytes, out NnueNetwork? network, out error))
            return false;

        _nnue = new NnueEvaluator(network!);
        if (NnueActive)
        {
            _search.SetEvaluator(_nnue);
            _helpersStale = true;
        }
        return true;
    }

    // Switches between the classical evaluator and the loaded NNUE model.
    // Returns false when NNUE is requested but no model is loaded.
    public bool SetUseNnue(bool useNnue)
    {
        if (useNnue && _nnue is null)
            return false;

        NnueActive = useNnue;
        _search.SetEvaluator(useNnue ? _nnue! : new ClassicalEvaluator());
        _helpersStale = true; // helpers must clone the newly active evaluator

        // NNUE accumulator warm-up: a depth-1 search initialises the lazy
        // accumulator for the start position and exercises the inference path.
        // It does not warm the whole search: tiered compilation still
        // recompiles the hot methods during the first real searches, so a fresh
        // process is slower there (see CallCountingDelayMs in the UCI project).
        // (Depth 6 was the original value; PublishReadyToRun made the deeper
        // search unnecessary.)
        if (useNnue)
            _search.FindBestMove(new Board(), SearchLimits.Depth(1));

        return true;
    }
}
