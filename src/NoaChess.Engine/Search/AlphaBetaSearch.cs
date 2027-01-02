using System.Diagnostics;
using NoaChess.Core;
using NoaChess.Engine.Evaluation;
using NoaChess.Engine.Heuristics;
using NoaChess.Engine.Transposition;

namespace NoaChess.Engine.Search;

// Alpha-Beta search (negamax formulation), v1.0 feature set.
//
// On top of the v0.2 baseline (iterative deepening, aspiration windows,
// transposition table, quiescence, killers/history ordering, LMR):
//
// - PVS (Principal Variation Search): only the first move of each node is
//   searched with the full (alpha, beta) window. The rest get a "null window"
//   (alpha, alpha+1) - the cheapest possible way to prove "this move is NOT
//   better than what we already have", which is true for almost all of them.
//   Only the rare move that beats alpha is re-searched with the real window.
// - Null Move Pruning: before trying real moves, let the opponent move twice
//   in a row (we "pass"). If our position is STILL >= beta after that, it is
//   so good that the branch can be pruned. Disabled in check (passing is
//   illegal), in pawn endgames (zugzwang breaks the assumption) and twice in
//   a row (the position must be re-anchored to reality between passes).
// - SEE pruning: losing captures (per static exchange evaluation) are skipped
//   near the horizon and ordered last elsewhere.
// - Repetition detection: a single repetition already scores as a draw inside
//   the search (if a position repeated once, nothing stops it repeating again).
// - Adaptive time management: TimeManager supplies an optimum and a maximum
//   time; each completed iteration re-modulates the optimum by falling-eval,
//   best-move-stability and best-move-instability factors and the search stops
//   past the modulated budget (gracefully at root-move boundaries, keeping the
//   partial iteration's best). Past the maximum the search aborts outright.
public sealed class AlphaBetaSearch
{
    private const int Infinity = 1_000_000;
    public const int MateScore = 100_000;

    // Scores beyond this bound are mate scores and carry a distance-to-mate
    // component that must be adjusted when stored in / read from the TT.
    private const int MateBound = MateScore - 1_000;

    // ---- Syzygy tablebase score band ----
    // A tablebase verdict is certain, so it must outrank every heuristic
    // evaluation, but it is NOT a mate score: reporting it as one would make
    // the engine claim a forced mate it has not proven and would corrupt the
    // mate-distance arithmetic. It therefore sits in its own band just below
    // the mate range. The ply term makes a win found sooner preferable.
    public const int TbWin = MateBound - MaxPly;

    // Lowest score that still belongs to the decisive tablebase band. Like
    // mate scores, TB scores carry a root-ply component and must be converted
    // when they cross the TT boundary. Measured 2026-08-30: this bound CANNOT
    // be widened - scores DERIVED from band scores (singular margins, window
    // edges) land just below the band, and a wider ToTT threshold starts
    // ply-shifting them, which changed off-state node counts. Any resistance
    // grade has to live outside the score space entirely (see SearchRoot).
    internal const int TbScoreBound = TbWin - MaxPly;

    // Scale used by the reference root DTZ ranking. It leaves separate bands
    // for certain wins/losses and outcomes affected by the fifty-move rule.
    private const int MaxDtz = 1 << 18;

    // Set from the UCI SyzygyProbeLimit / SyzygyProbeDepth options.
    public int SyzygyProbeLimit
    {
        get => _syzygyProbeLimit;
        set { _syzygyProbeLimit = value; RefreshTbLimit(); }
    }
    // MUST MATCH UciOptions.SyzygyProbeLimit's default, and the two being
    // separate is how the first attempt at lowering it did nothing: UciLoop only
    // pushes the option when it CHANGES, so an engine whose host never touches
    // it runs on THIS number and the UCI declaration is decoration. The loop now
    // also pushes it when SyzygyPath is set, which is the moment the limit
    // starts to matter, so the option wins from then on - but a bare engine that
    // is never configured still runs on this line.
    private int _syzygyProbeLimit = 7;

    // Largest piece count worth probing: the smaller of the option and what is
    // actually loaded, or 0 when there are no tablebases at all.
    private int _tbMaxMen;
    private int _tbMinProbeDepth = 1;

    // Time-manager diagnostic, enabled with NOA_TM_DEBUG=1. Off by default and
    // read once, so a released build pays a single boolean test per iteration.
    private static readonly bool TimeDebug =
        Environment.GetEnvironmentVariable("NOA_TM_DEBUG") == "1";

    // SETTLED 2026-08-02 with NOA_TM_DEBUG, and it settled the opposite way to
    // the first guess. The scheduler is NOT under-spending: traced across
    // consecutive middlegame moves at 3+1 it spends 2591-13052 ms against an
    // optimum near 5500, averaging about 107% of target, and the dynamic
    // factors swing the budget by 5x between a quiet move (fe 0.500) and a
    // dangerous one (fe 1.500, instability 2.033) exactly as intended.
    //
    // The earlier "it spends half its target" reading came from measuring
    // moves 1-20 only, which is the opening damp doing its job by design. Do
    // not draw conclusions about the time manager from opening plies.
    //
    // Where the clock actually goes unused in real games, in order of size:
    // the bot's own two overhead settings (uci_options.MoveOverhead is
    // reserved x52, so 600 instead of 30 costs 25% of the bullet budget -
    // measured optimum 3189 -> 2345 ms; and lichess-bot subtracts its own
    // move_overhead from the clock it reports), the easy-move rule spending
    // 12% once the score passes 700 cp, and games simply ending before the
    // clock does. The first two are configuration, not engine.

    // How far past the optimum the dynamic factors may extend the soft budget
    // under Lazy SMP. Single-thread searches are not capped here at all; they
    // are already bounded by the hard maximum. See the clamp in FindBestMove.
    private const double SmpExtensionCap = 2.0;

    // Soft budget for a root the tablebases have already decided. The move is
    // guaranteed optimal by the root filter before the search starts, so the
    // search is only breaking ties among winning moves and does not need the
    // whole clock to do it. The hard deadline gets four times this.
    private const long TbResolvedBudgetMs = 300;

    // True once the root move list was successfully ranked from the tablebases,
    // whatever the verdict. Every surviving move is then optimal, so the clock
    // budget can be cut right down - a dead draw deserves the saving as much as
    // a won position does.
    private bool _rootTbResolved;

    // True once the root position itself was resolved by the tablebases and the
    // root move list was ranked by DTZ. It disables tablebase probing INSIDE the
    // search, which is what lets the search choose between moves the tables call
    // equal. See the probe guard in Negamax for the full reasoning.
    private bool _rootInTb;

    // A won root that only the WDL tables ranked (no usable .rtbz): the
    // in-search probe stays on, at a zeroing clock only, and a loss caps a PV
    // node, so the capture or pawn move that keeps the win scores as one.
    private bool _rootWdlOnlyWin;

    // The root is a plain tablebase LOSS (set by the root filter, 2026-09-07).
    // Distinct from _rootInTb on purpose: a lost root keeps the in-search
    // probe ON and lets it fire regardless of the fifty-move clock, so every
    // losing line scores in the flat band while any line that is MATED within
    // the horizon scores below it. That is what stops a bare king walking into
    // the fastest mate, which is what the saturated evaluation used to pick.
    private bool _rootLostInTb;

    // Recomputed after the tablebases are (re)loaded or the limit changes.
    public void RefreshTbLimit()
    {
        if (!Tablebases.Syzygy.Available)
        {
            _tbMaxMen = 0;
            _tbMinProbeDepth = _syzygyProbeDepth;
            return;
        }

        _tbMaxMen = Math.Min(_syzygyProbeLimit, Tablebases.Syzygy.Cardinality);

        // Matching reference: if the requested limit exceeds the largest
        // installed table, that installed cardinality is effectively a
        // sub-cardinality table and is therefore probed at every depth.
        _tbMinProbeDepth = _syzygyProbeLimit > Tablebases.Syzygy.Cardinality
            ? 0 : _syzygyProbeDepth;
    }

    public int SyzygyProbeDepth
    {
        get => _syzygyProbeDepth;
        set { _syzygyProbeDepth = value; RefreshTbLimit(); }
    }
    private int _syzygyProbeDepth = 1;
    public bool Syzygy50MoveRule { get; set; } = true;

    // Number of positions this search resolved from tablebases.
    public long TbHits { get; private set; }

    // Nodes of the search in progress, read by the main thread for the info
    // lines of a parallel search.
    internal long NodesSoFar => Volatile.Read(ref _nodes);

    // Clears what the main thread reads before this helper is woken, so the
    // first info line does not count the previous search.
    internal void ResetLiveCounters()
    {
        _nodes = 0;
        TbHits = 0;
        _bestMoveChangesTotal = 0;
    }

    internal const int MaxPly = 128;

    // Tunable search parameters (aspiration window width, LMR triggers...).
    // Selected via the UCI "Profile" option; see EngineProfile.
    public Profiles.EngineProfile Profile { get; set; } = Profiles.EngineProfile.Default;

    // The profile's knobs as this search uses them, resolved at its start:
    // under the Default profile the aspiration window and the LMR move
    // threshold come from SearchParams (tunable), every other profile keeps
    // its recorded values.
    private int _aspWindow;
    private int _lmrMinMoves;
    private int _lmrMinDepth;

    // How often (in nodes) the time/cancellation check runs. A power-of-two
    // mask makes the check nearly free.
    private const int StopCheckInterval = 2048;

    // "Easy move" time control (clock mode). A decisively winning or losing
    // score that has held for several iterations is not going to change, so the
    // engine plays it on a small fraction of the optimum instead of burning the
    // whole budget. Without this it spent 8.5 s at 5+5 on an obvious recapture
    // whose forced mate it had already seen - bleeding the clock while an
    // instant-moving opponent banked time. Tunable by SPRT.
    private const int EasyMoveMargin = 700;       // |score| (cp) that counts as decisive
    private const int EasyMoveMinDepth = 12;      // do not trust it before this depth
    // Per search: EasyMoveMinDepth, or the depth a ponderhit relaunch must reach
    // before it may stop early (SearchLimits.MinEasyDepth, PonderContinue).
    private int _minEasyDepth = EasyMoveMinDepth;
    private const int EasyMoveStableDepth = 6;    // best move unchanged for this many iterations
    private const double EasyMoveFraction = 0.12; // spend at most this share of the optimum

    // The stability evidence the easy-move and obvious-move cuts read is
    // FAKE on a ponderhit relaunch, and that made the relaunch answer at once
    // in positions that were anything but obvious. The relaunch restarts at
    // depth 1 over the table the ponder filled: the table move IS the pondered
    // best move, so the root "settles" at depth 1, every iteration up to the
    // pondered depth replays it in a few milliseconds, and the whole tree goes
    // into that one move (node share 0.95 and above). Twelve agreeing
    // iterations in 20 ms, settled by depth 1, unanimous: the obvious-move
    // rule, written to recognise a forced recapture, sees that shape on EVERY
    // relaunch, whatever the position. Measured over the bot's 110 games of
    // 2026-10-08/09 (7,852 moves, centisecond clocks): 37% of its moves took
    // 0.2 s or less against 11% of the opponents'; with the clocks within
    // 25% of each other (where PonderContinue does not fire) 43-45% of the
    // replies to an opponent think of 1-10 s were instant, at 600+1 with
    // 500 s on the clock included (UxVuSRT1 moves 22-46: 40 ms each); the
    // engine spent a median 0.25 of its own optimum on non-book moves and
    // ended games with more clock than the opponent at every control. The
    // ponder's OWN record is the evidence that is real: the depth where its
    // root last changed, its decayed change count, its node share and its
    // score at the last completed iteration are what a continued search would
    // carry, so the relaunch carries exactly those. A cut may fire on a
    // relaunch only when the ponder itself already satisfied that cut's
    // conditions, or once the relaunch has gone the cut's own stability
    // distance PAST the pondered depth on iterations that are not table
    // replays. A forced recapture pondered to depth 20 still answers at once;
    // a position the ponder was still changing its mind about gets the budget
    // the clock already allots to it (soft budget minus the pondered credit).
    // Ponder misses, fresh searches and fixed-depth searches are untouched.
    // Not below SlowTcDampFloorMs of soft budget either: that boundary is
    // where the cut fractions were measured (bullet, 60+1 and 60+2) and the
    // regime the slow-control damp leaves alone, and the first clock match of
    // the fix without this gate said bullet wants the instant reply - at 60+1
    // with ponder the fixed side spent 1.62 s per move against 1.47, ended
    // with 23.5 s against 32.2 (one game at 5.7 s) and started 3-6-14. A
    // bullet budget is the opponent's think plus a little, and that little is
    // worth more banked for the scramble than spent now. Above the floor
    // (180+1 from the opening, 600+1 everywhere, a 2x lead at 60+1) the gate
    // is open, and as a blitz clock runs down and the budget falls under it,
    // the instant reply comes back on its own.
    private int _lastIterDepth;           // last completed iteration of the previous search on this worker
    private int _lastIterSettledBy;       // depth where its root move last changed
    private double _lastIterChanges;      // its decayed root change count
    private double _lastIterShare;        // its node share into the best move
    private int _lastIterScore;           // its score
    private int _carriedDepth;            // the relaunch's copy of the above, taken at search start
    private bool _carriedEasy;
    private bool _carriedObvious;

    // An OBVIOUS move is not the same thing as a WON position, and treating
    // them as one was a real defect: a recapture in a level position is the
    // clearest easy move there is and the decisive-score gate above excluded it
    // by construction. Measured in a real game (lichess E6wD3ggu, move 47, 180+2
    // with 43 s left): the opponent takes the queen, the only capture on the
    // board takes it back, the engine never once changes its mind - and it spent
    // SIX SECONDS on it, because the score was -1.6 pawns and so nothing ever
    // cut the budget.
    //
    // The corroboration a decisive score used to provide is replaced by a much
    // stricter demand on stability, and the saving is smaller to match: this
    // fires only when the choice has not moved for twelve straight iterations
    // and no worker ever changed its mind, which a genuinely difficult position
    // does not do.
    // MEASURED, and the first version of this was wrong. "Unchanged for twelve
    // iterations" is satisfied by any quiet endgame that reaches depth 30 having
    // settled at depth 18, and cutting those changed the move in 2 of 40 real
    // positions - the engine was thinking for seven seconds there and it was
    // right to. What separates a forced move is that it was NEVER in doubt: it
    // is chosen at the first iterations and survives every one after. Requiring
    // the choice to have settled by depth 4 is what encodes that, and it is the
    // condition the recapture satisfies and a hard endgame does not.
    private const int ObviousMoveSettledBy = 4;      // best move fixed from this depth on
    private const int ObviousMoveStableDepth = 12;   // and unchanged for this many iterations
    private const double ObviousMoveMaxChanges = 0.05; // decayed root changes: none, in practice
    private const double ObviousMoveNodeShare = 0.90; // and this share of the search went into it
    private const double ObviousMoveFraction = 0.30; // less aggressive than a decisive score

    // A share at or above this means the alternatives were not merely worse,
    // they were refuted outright: every node of the iteration went into the one
    // move. Reported in a real game at 0.999 and 1.000 on a position with TWO
    // legal replies to a check, one of them a recapture - and 30% of a six
    // second budget is still two seconds to play the only move there is. When
    // the search itself says the decision was unanimous, treat it like the
    // decisive-score case and bank the clock for a position that needs it.
    private const double ObviousMoveUnanimousShare = 0.95;

    // Whether a ponder search's last completed iteration already satisfied the
    // easy-move cut (a decisive score the root had held for EasyMoveStableDepth
    // iterations, at a trusted depth) or the obvious-move cut (settled by
    // depth ObviousMoveSettledBy, held ObviousMoveStableDepth iterations, no
    // root changes, the tree concentrated on it). These are the cuts' own
    // conditions on the ponder's own record; the relaunch inherits the verdict
    // (see _carriedDepth) instead of re-deriving it from table replays.
    public static bool PonderWasEasy(int depth, int settledBy, int score, bool winOnly) =>
        depth >= EasyMoveMinDepth
        && (winOnly ? score >= EasyMoveMargin : Math.Abs(score) >= EasyMoveMargin)
        && settledBy + EasyMoveStableDepth <= depth;

    public static bool PonderWasObvious(int depth, int settledBy, double changes, double share) =>
        depth >= EasyMoveMinDepth
        && settledBy <= ObviousMoveSettledBy
        && settledBy + ObviousMoveStableDepth <= depth
        && changes <= ObviousMoveMaxChanges
        && share >= ObviousMoveNodeShare;

    // Proven-short-mate stop (clock mode). Once a completed iteration proves a
    // forced mate in <= 3 plies for us - which cannot get materially shorter -
    // or that we are mated in <= 2 (no longer defense exists), searching on is
    // pointless: stop and play it. This is the NARROW exception to the "never
    // break on mate scores" rule below: LONG mates still deepen (finding
    // shorter mates / longer defenses), only the shortest proven ones stop
    // early. Mirrors the reference time-manager (search.cpp: score >=
    // mate_in(3) || score == mated_in(2)). Fixes multi-second thinks on an
    // already-seen mate-in-1: the easy-move gate needs depth >= 12, but a
    // mate-in-1 is proven at depth 1-2. Measured at 5+5: 1074 ms -> 22 ms at
    // one thread, 1253 ms -> 112 ms at 30. Clock mode only -> fixed-depth is
    // byte-identical. Set EnableProvenMateStop false for the isolated
    // no-mate-stop candidate build.
    private const bool EnableProvenMateStop = true;
    private const int MateStopGivePlies = 3; // reference mate_in(3): we give mate in <= 3 plies
    private const int MateStopGetPlies = 2;  // reference mated_in(2): we are mated in <= 2 plies

    // Mid-iteration overshoot guard: bound how far a single deep root move may
    // run past the (dynamic) soft budget before the node-level stop fires. The
    // soft deadline is only enforced at root-move boundaries, so a deep
    // iteration whose first root move takes seconds (a won/decisive position
    // reached over a warm TT) otherwise runs to the loose hard maximum. Applies
    // to single-thread AND SMP. See the _maxTimeMs update in FindBestMove.
    private const double OvershootFactor = 1.5;

    // How fast the overshoot allowance shrinks as threads are added, per
    // DOUBLING of the thread count, and the floor it may not go below.
    //
    // The soft budget is enforced at ROOT-MOVE boundaries, and when it fires
    // the root move in progress is finished. What that costs in wall time is
    // not a constant: with four threads the search is shallower and a root
    // move is cheap, with twenty-four it is deep and a single root move can
    // run over a second. So "allow 1.5x the budget" is a much bigger licence
    // at 24 threads than at 4 - the STOP GRANULARITY grows with the thread
    // count while the allowance does not.
    //
    // Observed on the bot on 2026-09-01, Ryzen at 24 threads against the Mac
    // at 4, same day and same opponent pool: 1.77 s per move against 1.37 at
    // 60+1 and 2.51 against 2.17 at 60+2, with the clock low point falling
    // from 14.7 s to 9.8 - and NO gain in depth (21 against 20). Time paid
    // for nothing, and a margin thin enough to flag in a long game.
    //
    // The taper is logarithmic because SMP depth gain is: each doubling of
    // threads buys a similar increment, so each doubling should cost a
    // similar slice of the allowance. At one thread this is exactly
    // OvershootFactor, so the single-threaded path stays byte-identical and
    // only SMP play changes.
    //
    //     hilos:      1      2      4      8     12     16     24
    //     factor:  1.500  1.410  1.320  1.230  1.177  1.140  1.091
    private const double OvershootTaperPerDoubling = 0.09;
    private const double OvershootFloor = 1.05;

    // The same guard for a search converted in place by a ponderhit, and it
    // is deliberately 1.0: no overshoot at all.
    //
    // MEASURED, and this is what the first version of PonderInPlace got wrong.
    // A converted search is DEEP when its budget expires - it never restarted -
    // so the partial iteration it is inside costs seconds, while a relaunch
    // that restarted at depth one expires among cheap iterations and stops
    // almost at once. Over 25 games at 60+0.6 that made the converted arm
    // spend a median 1.00 s per move against 0.74 s, and it lost three games
    // on time to the other arm's zero.
    //
    // Paying for an iteration it cannot finish is the worst use of a clock the
    // ponder already bought depth with: the answer comes from the last
    // COMPLETED iteration either way, so cutting here costs no depth.
    private const double ConvertedOvershootFactor = 1.0;

    // Share of the optimum a CONVERTED search may spend. This is the piece the
    // first two candidates were missing, and the measurements say it is not
    // optional: converting in place and then spending the full budget costs
    // 20-22% more clock per move and loses games on time in every clock regime
    // tried (60+0.6: 30 forfeits to 6 in 421 games; 60+1, which is what the
    // bot actually plays: 12 to 1 in 152, at -25 Elo).
    //
    // The relaunch it replaces was spending less by ACCIDENT - the obvious-move
    // shortcut firing on confidence inherited from the transposition table -
    // and that accident turns out to be load-bearing for the whole clock. So
    // this does the same saving ON PURPOSE, and keeps what the relaunch threw
    // away: the tree, the heuristics and the real depth.
    //
    // The share is of NEW time, measured from the ponderhit, NOT of total
    // elapsed - and that distinction is the whole design. Capping total
    // elapsed was tried first and it is far too blunt: elapsed already spans
    // the ponder, so with any opponent think longer than half the optimum the
    // search stops the instant it is converted. Measured at 60+1: it spent
    // 337 ms against the relaunch's 1935 and came out 0.83 plies SHALLOWER,
    // which is losing the argument on both counts at once.
    //
    // Half, because the relaunch it replaces spent about 0.6 of the optimum
    // and that produced the clock profile the engine is measurably healthy
    // with: it reaches every stage of a 60+1 game with more clock than
    // opponents rated 2700-2900. Spending slightly less than that, while
    // keeping the tree the relaunch threw away, is the only shape that can
    // win on both.
    private const double ConvertedBudgetShare = 0.5;

    // Elapsed time at the moment a ponderhit converted this search, so the
    // share above can be measured from there.
    private long _convertedAtMs;

    private IPositionEvaluator _evaluator;

    // Set when the evaluator keeps incremental state (NNUE accumulators):
    // the search notifies it around every make/unmake. Null for stateless
    // evaluators (classical) - one branch-predicted null check per node.
    private IIncrementalEvaluator? _incremental;

    // The transposition table. A standalone search owns a fresh 64 MB table; a
    // Lazy SMP helper worker instead SHARES the main worker's table (that shared
    // memory is the whole point - threads cross-pollinate through it).
    private readonly TranspositionTable _tt;
    private readonly KillerTable _killers = new(MaxPly);
    private readonly HistoryTable _history = new();
    // Continuation history, one INDEPENDENT table per ply distance: index 0 is
    // keyed on the move one ply back, index 1 on the move two plies back.
    //
    // Independence is the whole point. A single table shared across distances
    // has both keys writing the same entries, which cost -26 Elo when measured
    // in 5G - "the reply to what was just played" and "the reply to what was
    // played two plies ago" are different distributions. Each table is ~2.3 MB,
    // and Lazy SMP gives every worker its own set, so the level count is not
    // free in cache terms either; this is why it starts at two rather than the
    // reference's five.
    //
    // The ORDERING read sums every active level with equal weight. The
    // statScore consumer used by pruning deliberately keeps reading level 0
    // only, so this change cannot move the pruning thresholds as a side effect.
    // One INDEPENDENT table per ply-distance, 1 to 6 back. Independence is the
    // whole point: a single shared table cost -26 Elo when 5G first tried this,
    // because every distance writes the same entry and the levels destroy each
    // other. Index i holds the table keyed on the move (i + 1) plies back.
    //
    // ONE LEVEL IS ALLOCATED, and the audit of 2026-09-06 is why. The 5G revert
    // took the multi-level WRITE out (only _contHist[0] receives a bonus or a
    // malus anywhere in this file; AddWeighted has no caller) and left the
    // READ side summing five levels in the quiet ordering and two in the LMR
    // statScore. Four of those five reads, and the second statScore term, were
    // therefore reading tables that had been zero since the day they were
    // allocated: four random lookups into 1.15 MB arrays per quiet move
    // scored, for a value of exactly nought. Removing the reads is
    // node-identical by construction; the multi-level write stays a separate,
    // measured arm and gets its tables back the day it is tried again.
    private readonly ContinuationHistory[] _contHist = [new ContinuationHistory()];

    // The reference's per-distance write weights, out of 1024. A move one ply
    // back explains a reply far better than one six plies back, so the bonuses
    // are not credited equally. Read side stays flat; only the write is weighted.

    // Victim values for the capture half of statScore, indexed by the same slot
    // CaptureHistory.VictimIndex produces (6 = no victim). These are VALUE terms,
    // not margins, so they carry the project's x0.48 scale against the
    // reference's PieceValue table rather than being copied raw.
    private static readonly int[] StatScoreVictimValues =
        [98, 384, 402, 605, 1164, 0, 0];

    private static int StatScoreVictimValue(int victimIndex) => StatScoreVictimValues[victimIndex];

    // One continuation level read for the move about to be searched, or 0 when
    // that distance has no usable previous move (root, after a null move, or not
    // yet deep enough). 'distance' is 0-based: 0 is one ply back, and it is the
    // only distance with a table behind it (see _contHist).
    private int ContLevel(int distance, int ply, int piece, int to)
    {
        int back = ply - 1 - distance;
        return distance < _contHist.Length && back >= 0 && _stackPiece[back] >= 0
            ? _contHist[distance].Get(_stackPiece[back], _stackTo[back], piece, to)
            : 0;
    }
    private readonly CaptureHistory _captureHistory = new();
    private readonly CorrectionHistorySet _corrections = new();

    // Key for the continuation correction table: the (piece, destination) of
    // the move that reached this node, or 0 at the root and after a null move
    // where no such move exists. Kept next to the call sites so the update and
    // the lookup can never end up keyed differently - filing an observation
    // under one key and reading it back under another is silent and permanent.
    private ulong ContinuationCorrectionKey(int ply)
        => ply > 0 && _stackPiece[ply - 1] >= 0
            ? CorrectionHistorySet.ContinuationKey(_stackPiece[ply - 1], _stackTo[ply - 1])
            : 0;

    private readonly Stopwatch _timer = new();

    // ---- Quiescence pruning constants (reference Step 6) ----
    // The reference's values live in ITS units, where a pawn is 208; ours is
    // 100, so both are converted by that ratio (the project's x0.48 rule,
    // which is exactly 100/208). Margin 306 -> 147, SEE floor -74 -> -36.
    // Now SearchParams.QsFutilityMargin and SearchParams.QsSeeThreshold
    // (LosesAtLeast takes the threshold positive).

    // Victim values for the quiescence futility margin, in our own units.
    private static readonly int[] PieceValueQs = [100, 320, 330, 500, 900, 0, 0];

    // Counter move: the quiet refutation of the opponent's last move, indexed
    // by (mover piece 0-11, destination). Cheaper and more specific than a
    // killer: it follows the MOVE being answered, not the ply.
    // FLAT, not Move[12, 64]: read once per node and written on every quiet
    // cutoff. Layout: piece * 64 + to.
    private readonly Move[] _counterMoves = new Move[12 * 64];

    // Moves already tried at a node, kept so a beta cutoff can apply the
    // history malus to the ones that failed to produce it. Preallocated per ply
    // instead of stackalloc'd per node: a stackalloc is zero-initialised on
    // every call, and this is 224 bytes of memset at every node for data that
    // is always written before it is read.
    private const int MaxTriedQuiets = 64;
    private const int MaxTriedCaptures = 48;
    private readonly Move[] _triedQuiets = new Move[(MaxPly + 2) * MaxTriedQuiets];
    private readonly Move[] _triedCaptures = new Move[(MaxPly + 2) * MaxTriedCaptures];

    // Search stack: piece index (color*6+type) and destination of the move
    // played to REACH each ply. -1 piece marks "no usable previous move"
    // (a null move); continuation history and counter moves then skip it.
    private readonly int[] _stackPiece = new int[MaxPly + 2];
    private readonly int[] _stackTo   = new int[MaxPly + 2];
    // The move played to reach each ply and the victim it took (6 = none),
    // for the PriorFailLowBonus (the reference reads (ss-1)->currentMove
    // and pos.captured_piece()). Written wherever _stackPiece is.
    private readonly Move[] _stackMove = new Move[MaxPly + 2];
    // The LMR reduction (plies) applied to the move that reached each ply
    // (HindsightDepth).
    private readonly int[] _stackReduction = new int[MaxPly + 2];
    private readonly int[] _stackVictim = new int[MaxPly + 2];
    // Static eval at each ply (sentinel NoEval when in check). Used to derive
    // the improving flag: eval[ply] > eval[ply-2] means our position is trending
    // upward, which gates several pruning and reduction heuristics.
    private const int NoEval = int.MinValue / 2;
    private readonly int[] _stackEval = new int[MaxPly + 2];

    // statScore of the move played to REACH each ply: 2x butterfly history plus
    // the move's continuation history, minus an offset - in OUR history units.
    // The child consults [ply-1]: a parent move the tables love means the
    // parent line keeps refuting things, so the child skips NMP (the fail-high
    // is already cheap without a null probe) and its RFP margin leans on it.
    private readonly int[] _stackStatScore = new int[MaxPly + 2];
    // The parent's move count when the move that reached each ply was made
    // (reference (ss-1)->moveCount): 1 for its first move, legal moves only.
    private readonly int[] _stackMoveCount = new int[MaxPly + 2];

    // statScore-derived thresholds. The reference values are in ITS history
    // units (tables gravity-capped at 14365/29952); ours accumulate depth^2
    // with far smaller magnitudes (measured 2026-07-17: butterfly p99 3218,
    // contHist p99 630 - combined statScore range ~0.28x the reference's), so
    // every threshold is scaled by that measured ratio, and value-producing
    // divisors additionally by the x0.48 value-unit rule.
    // The RFP divisor (reference 303 / 0.48 x 0.28) is SearchParams.RfpStatDiv.
    private static int StatScoreOffset => SearchParams.StatScoreOffset; // reference  4433 x 0.28

    // ProbCut safety margins (SearchParams.ProbCutMargin, ProbCutImproving,
    // SmallProbCutMargin). As in the reference search, an improving node
    // gets both a cheaper bar and a shallower verification: the static trend
    // is treated as extra confidence, reducing ProbCut's cost.
    // NMP verification-search state (reference nmpMinPly/nmpColor): while the
    // verification search runs, null moves stay disabled for the verifying
    // side below this ply, so a false null-move cutoff cannot verify itself.
    private int _nmpMinPly;
    private Color _nmpColor;


    // One reusable MoveList per ply (plus root and PV scratch lists): move
    // generation in the search allocates NOTHING. At any moment a given ply
    // has at most one active node, so sharing the list per ply is safe.
    private readonly MoveList[] _moveLists = CreateMoveLists();
    private readonly MoveList _rootMoves = new();
    private readonly MoveList _pvScratch = new();

    private static MoveList[] CreateMoveLists()
    {
        var lists = new MoveList[MaxPly + 2];
        for (int i = 0; i < lists.Length; i++)
            lists[i] = new MoveList();
        return lists;
    }

    // Late Move Reduction table: how many plies to shave off a quiet move that
    // is ranked late in a deep node. The reduction grows with BOTH the depth
    // and how far down the move order the move sits (a logarithmic product,
    // the standard shape). A move ordered 20th at depth 12 is almost certainly
    // not the best move, so it is searched much shallower first and only
    // re-searched at full depth if it surprisingly beats alpha.
    // FLAT, not int[64, 64]: read for every reduced move. Layout: depth * 64 + move.
    private static readonly int[] LmrReductions = BuildLmrTable();

    // Reductions are accumulated in 1024ths of a ply and truncated once, at the
    // point of use. The reference keeps its whole reduction pipeline in fixed
    // point for a reason: every one of its adjusters is a FRACTION of a ply.
    // Truncating per term - which an integer table forces - makes each adjuster
    // three to ten times too coarse, and eight of them stack into swings the
    // reference never applies. That granularity is the unnamed "ecosystem" the
    // 5C adjuster suite kept measuring against.
    private const int LmrScale = 1024;

    // History-informed LMR: closed for most of the engine's life, REOPENED and
    // WON on 2026-08-29 (+20.9 H1, see UseStatScoreLmr). The old closure below
    // is kept because its evidence was real for the regime it measured: no
    // contHist[1], killer/counter hard bands still in place, and the v4.4.0
    // ordering fix still in the future. Three variants of "let LMR read the
    // butterfly history" were tested against v2.8.3-class baselines and land on
    // a monotone curve by how much reduction they remove:
    //     statScore, continuous, biased to LESS reduction   -18 Elo (H0)
    //     clamp(hist/384, -2, +2), symmetric                -4.8 +/-11.4, LLR -2.89 (H0)
    //     clamp(hist/256, -2,  0), one-sided add-only        +4.2 +/-9.1  flat, 3000 games
    // Every version that clawed moves out of reduction lost, in proportion to how
    // aggressively it did so; the add-only version merely returned to noise. Our
    // base reductions are milder than the reference's, so a history term here is
    // redundant with the killer/counter shallowing already applied and only costs
    // nodes. (For most of the engine's life this line shipped as
    // clamp(hist/16384, -2, 2) and was arithmetically DEAD - the butterfly table
    // is bounded at 7183 so it returned 0 at every node - which is the third
    // inert-threshold bug of that family and is why it was investigated at all.)
    // Do not re-add without a new mechanism; the direct form is settled.


    private static int[] BuildLmrTable()
    {
        var table = new int[64 * 64];
        FillLmrTable(table);
        return table;
    }

    // 0.83 + ln(depth) ln(move) / 2.28 at the defaults (0.75 and 2.25 before
    // the 2026-10-05 tune); both constants are SearchParams in hundredths
    // (75 / 100.0 and 225 / 100.0 are exactly 0.75 and 2.25, so the pre-tune
    // values rebuild a table bit-identical to the old literal one).
    private static void FillLmrTable(int[] table)
    {
        double lmrBase = SearchParams.LmrBase / 100.0;
        double lmrDiv = SearchParams.LmrDiv / 100.0;
        for (int depth = 1; depth < 64; depth++)
            for (int move = 1; move < 64; move++)
                table[(depth * 64) + move] =
                    (int)((lmrBase + Math.Log(depth) * Math.Log(move) / lmrDiv) * LmrScale);
    }

    // Refills the shared table in place after Tune_LmrBase or Tune_LmrDiv
    // changed. UCI sets options between searches only, so no search reads it
    // half-written.
    internal static void RebuildLmrTable() => FillLmrTable(LmrReductions);

    private long _nodes;

    // The squares a non-king move must land on to answer a check: the single
    // checker or a square between it and our king. ~0 when not in check, 0
    // under double check (only the king can move). Speed only: a move outside
    // the set is illegal, and the lazy legality test after the make would
    // reject it anyway, so skipping it earlier changes no node.
    private static ulong EvasionTargets(Board board, Color us)
    {
        Color them = Board.OppositeColor(us);
        int ksq = board.KingSquare(us);
        ulong occ = board.AllOccupancy;
        ulong queens = board.Pieces(them, PieceType.Queen);
        ulong checkers = (Attacks.Pawn(us, ksq) & board.Pieces(them, PieceType.Pawn))
            | (Attacks.Knight(ksq) & board.Pieces(them, PieceType.Knight))
            | (Attacks.Bishop(ksq, occ) & (board.Pieces(them, PieceType.Bishop) | queens))
            | (Attacks.Rook(ksq, occ) & (board.Pieces(them, PieceType.Rook) | queens));
        if (checkers == 0)
            return ~0UL;
        if ((checkers & (checkers - 1)) != 0)
            return 0;
        return checkers | Attacks.Between(ksq, Bitboard.Lsb(checkers));
    }

    // True for a move that cannot answer the check described by 'targets'.
    // King moves and en passant are never judged here (the king leaves the
    // line; en passant can remove a checking pawn off its own square), and
    // keep going through the legality test as before.
    private static bool CannotEvade(Board board, Move move, ulong targets)
        => (targets & Bitboard.SquareBB(move.To)) == 0
           && move.Flag != MoveFlag.EnPassant
           && board.PieceTypeAt(move.From) != PieceType.King;

    // Search statistics, printed as "info string stats ..." after each
    // completed iteration when NOA_SEARCH_STATS=1 (audit 2026-09-07). Off,
    // they cost one predicted branch per event. The first-move cutoff rate,
    // the transposition-move hit rate and the null-move cut rate are the
    // numbers every engine author compares against the field.
    private static readonly bool SearchStats =
        Environment.GetEnvironmentVariable("NOA_SEARCH_STATS") == "1";
    private long _stMain, _stQs, _stTtHit, _stTtCut, _stTtServed, _stNullTry, _stNullCut,
                 _stCut, _stCutFirst, _stCutTt, _stFutility, _stLmp, _stSeePrune, _stLmr, _stLmrResearch,
                 _stLoop, _stLmrReduced, _stIir, _stLmrTtPvCut,
                 _stSgProbe, _stSgExt, _stSgMultiCut, _stSgNeg3, _stSgNeg2;

    // Share of the last completed root iteration spent on the move it chose.
    // Near 1.0 when every alternative was refuted at once, which is what a
    // forced move looks like from the inside.
    public double BestMoveNodeShare { get; private set; }
    private long _hardTimeMs;
    // Node-level (mid-iteration) deadline. Equals _hardTimeMs except under Lazy
    // SMP, where it is tightened to a small multiple of the soft budget so a
    // runaway single root move cannot coast to the loose hard maximum (see the
    // update in FindBestMove and the check in CheckStop).
    private long _maxTimeMs;
    private long _softTimeMs;
    // True while a real clock governs this search. A FIELD rather than the
    // local it used to be, because a ponderhit can install a clock on a search
    // that started unlimited (see ApplyClockLimits) and the iterative-deepening
    // loop has to read it fresh on every iteration.
    private volatile bool _clockMode;
    // True from the moment this search's budget fields are set until it
    // returns. Read by ApplyClockLimits from the UCI thread: only a search
    // that is genuinely running can be handed a clock.
    private volatile bool _searching;
    // True once a ponderhit converted this search in place; it selects the
    // tighter mid-iteration guard above and is cleared at every search start.
    private volatile bool _convertedPonder;
    private long _maxNodes;
    private CancellationToken _cancellation;

    // Time already spent against this move's budget before the search started
    // (pondering time on a ponderhit relaunch). Added to every elapsed-time
    // check so the budget spans go-ponder -> ponderhit -> move, like the
    // reference scheduler.
    private long _elapsedOffsetMs;
    private long ElapsedMs => _timer.ElapsedMilliseconds + _elapsedOffsetMs;

    // MEASURED AND REJECTED, 2026-09-01. Kept inert behind PonderInPlace
    // (default false) with its number, like every other arm that did not pay.
    //
    //   candidate         own clock   depth    forfeits   SPRT
    //   convert in place    1.45x     +1.00    4 / 41     -
    //   + overshoot 1.0     1.22x     +0.61    12 / 175   -20.0 at 60+1
    //   + budget share      1.05x     +0.06    0 / 385    -23.7 [-41.2, -6.3]
    //                                                     LLR -3.65, H0
    //
    // The last one had the clock problem SOLVED - zero time forfeits against
    // the relaunch's three - and still lost by 24 Elo. So relaunching from
    // depth one over the warm table is genuinely BETTER chess than continuing
    // the pondered tree, whatever the depth counter says while it does it.
    // Hypothesis, unmeasured and labelled as such: the relaunch re-walks every
    // depth with a fresh aspiration window and the table's move first, which
    // re-verifies the pondered answer, and it does not inherit a stability
    // history built over a long unlimited search.
    //
    // Do not reopen on the strength of the depth numbers above. The 415
    // absurd-looking depths this was meant to fix are mostly COSMETIC:
    // PonderTrustMargin keeps the good move and only the REPORTED depth is
    // short. See CHESSTEST/notas/PONDER_ACANTILADO_DISENO.md.
    //
    // A caveat found on 2026-10-04: at one thread the conversion read the side
    // to move and the move number off the board the search was still making
    // and unmaking moves on, so it could budget from the opponent's clock
    // (fixed in UciLoop.ParseLimits). The time-forfeit tails of any of these
    // runs played at one thread, and the reading that the converted budget
    // was too aggressive, are confounded by that race.
    //
    // What it does: installs a real clock on a search already running
    // unlimited ("go ponder"), converting it in place instead of stopping it
    // and starting over, which is what the reference scheduler does.
    //
    // A relaunch re-derives the answer from depth one over a warm
    // transposition table - and a table that already knows the answer makes
    // the first iteration reproduce it and never change its mind. The
    // "obvious move" shortcut then reads settled-by-depth-4, zero best-move
    // changes and a node share near 1.0, all three INHERITED from the ponder
    // rather than earned, and cuts the budget to a fraction of the optimum.
    // MEASURED on the published 5.3.0 build at 180+2, one position: a plain
    // search reaches depth 17-19, and the relaunch after a 5 s ponder answered
    // at DEPTH 13 in 20 ms with 175 s still on the clock (budget collapsed to
    // 441 ms with share=0.986).
    //
    // Converting keeps the tree, the heuristics and the real stability
    // history, and the timer has run since "go ponder", so elapsed time
    // already spans the ponder exactly as the reference intends: no elapsed
    // offset is needed and none is applied. A budget the ponder has already
    // outspent simply ends the search at the next boundary WITH THE PONDERED
    // DEPTH IN HAND, which is the whole point.
    //
    // Called from the UCI thread while this thread is deep in the search.
    // Every field written here is a single aligned word and the volatile flag
    // is written last, so a reader that sees clock mode sees the budget too.
    // The caller serializes this against the search's own completion (UciLoop
    // publishes it under the same gate) and falls back to a relaunch when this
    // returns false.
    internal bool ApplyClockLimits(SearchLimits limits)
    {
        if (!_searching || _clockMode || _hardTimeMs != long.MaxValue
            || !limits.IsClockMode)
            return false;

        long soft = limits.SoftTimeMs;
        long hard = limits.HardTimeMs;

        // A tablebase-resolved root deserves the same cut a fresh search gets.
        if (_rootTbResolved)
        {
            soft = Math.Min(soft, TbResolvedBudgetMs);
            hard = Math.Min(hard, TbResolvedBudgetMs * 4);
        }

        _softTimeMs = soft;
        _hardTimeMs = hard;
        _softDeadlineMs = soft;
        // The mid-iteration guard is re-derived per iteration from the
        // modulated budget; seeding it here bounds a conversion that lands in
        // the middle of a long iteration instead of leaving it at the
        // unlimited deadline until that iteration ends.
        _convertedAtMs = ElapsedMs;
        _maxTimeMs = Math.Min(hard, (long)(_convertedAtMs
                                           + soft * ConvertedBudgetShare
                                                  * ConvertedOvershootFactor));
        _convertedPonder = true;
        _clockMode = true;
        return true;
    }

    // ---- Adaptive time management state (v2.6.5) ----
    // The per-move budget from TimeManager is the OPTIMUM time; every
    // completed iteration re-modulates it into the actual deadline
    // (optimum x fallingEval x reduction x bestMoveInstability). This is the
    // dynamic part of a top engine's scheduler: stable searches with a rising
    // eval stop at about half the optimum, while a falling eval or a flapping
    // best move extends the think up to ~3x.

    // Deadline used by the iteration/root-boundary soft checks. Starts at the
    // optimum and is re-derived after each completed iteration (clock mode).
    private long _softDeadlineMs;

    // Root best-move changes during the current iteration (root fills it,
    // reset each iteration).
    private int _bestMoveChanges;
    // Monotonic best-move-change count for the whole search (reset once per
    // search, never per iteration). The coordinator reads DELTAS of this across
    // main iterations so a helper's changes are counted once, not re-summed
    // every iteration.
    private int _bestMoveChangesTotal;

    // Lazy SMP time-manager coupling. The instability factor must be the AVERAGE
    // root best-move-change rate across ALL workers (reference: totBestMoveChanges
    // / threads.size()), not just this thread's. A single thread's count is noisy
    // and, under the shared-TT races, occasionally spikes the budget to the hard
    // maximum on trivial moves (measured: a forced recapture taking 22s in a 3+2
    // game). Averaging over the pool keeps the factor low-variance. Set by the
    // coordinator on the main worker only; defaults keep the single-thread path
    // byte-identical (count/1 = count, peer func null).
    internal int SearchThreadCount = 1;
    internal Func<int>? PeerBestMoveChanges;
    // Racy read of this worker's monotonic counter for the coordinator's peer
    // delta. The read itself is atomic and a slightly stale count only nudges a
    // heuristic. The coordinator zeroes it before waking the helper
    // (ResetLiveCounters): a total left from the previous search once turned
    // the time budget negative. The clamp of the decayed change count at zero
    // in the iteration loop stays as a backstop.
    internal int BestMoveChangesTotal => _bestMoveChangesTotal;

    // Sentinel for "no previous score yet" (first search of the game).

    // The signed optimism contribution for one node. The sign follows the
    // root side automatically under negamax negation because the opponent's
    // optimism is the exact negation of ours. The material weight uses the
    // reference's own piece values so the ratio (7191+material)/77871 keeps
    // its meaning as a dimensionless blend weight; converting them to this
    // engine's values would silently rescale the term.
    //
    // Applied AFTER the transposition-table static-eval merge, never before:
    // this table stores raw evaluations and reuses them across searches, so a
    // baked-in optimism would leak a stale root average from an earlier search
    // into this one. The reference bakes it in and tolerates the staleness;
    // layering it like the correction history costs nothing here and removes
    // that failure mode entirely.
    private int OptimismTerm(Board board)
    {
        if (_optimism == 0)
            return 0;

        int material =
              534 * Bitboard.PopCount(board.Pieces(Color.White, PieceType.Pawn)
                                      | board.Pieces(Color.Black, PieceType.Pawn))
            + 781 * Bitboard.PopCount(board.Pieces(Color.White, PieceType.Knight)
                                      | board.Pieces(Color.Black, PieceType.Knight))
            + 825 * Bitboard.PopCount(board.Pieces(Color.White, PieceType.Bishop)
                                      | board.Pieces(Color.Black, PieceType.Bishop))
            + 1276 * Bitboard.PopCount(board.Pieces(Color.White, PieceType.Rook)
                                       | board.Pieces(Color.Black, PieceType.Rook))
            + 2538 * Bitboard.PopCount(board.Pieces(Color.White, PieceType.Queen)
                                       | board.Pieces(Color.Black, PieceType.Queen));

        int signed_ = board.SideToMove == _rootSide ? _optimism : -_optimism;
        return (int)((long)signed_ * (7191 + material) / 77871);
    }

    private const int ScoreNone = int.MaxValue / 2;

    // Root-score optimism, ported from the reference and OFF by default until
    // the SPRT speaks. The root move's average score across iterations feeds
    // a small bias toward the side the search already believes is better:
    // optimism = 114*avg/(|avg|+85), sign-flipped for the opponent, weighted
    // by material so it fades in bare endings. The complexity half of the
    // reference formula is NOT ported: it needs the psqt/positional split of
    // a two-headed net, and this engine's net has one output. The material
    // scaling of the NNUE value itself is also not ported: measured alone on
    // 2026-08-21 it lost 34.3 Elo (sprt_material.pgn).
    public bool UseOptimism { get; set; }

    // The shallow pruning ladder (off by default, measured before it ships):
    // the reference's step-14 family that the old note below the flag's use
    // site documents as deferred and never measured. All margins raw per the
    // value-scale rule; the SPRT judges the units.
    // The reference correction read blend (see CorrectionHistorySet): inert
    // until measured.
    // Correction learning from fail-low nodes (see the update site). Measured
    // 2026-08-29: H0, -11.7 [-26.4, +3.0] over 982 fixed-node games
    // (sprt_faillow.pgn). The extra learning class hurts here; stays inert.
    public bool UseFailLowCorrection;

    // MoveCountLmr: removed, see the LMR reduction site.

    // The reference's dynamic initial aspiration window (see the root loop).
    // Measured 2026-08-30: H0, -8.6 [-21.6, +4.4], LLR -3.10 over 1,251
    // fixed-node games (sprt_dynasp.pgn). The tight window pays +13% nodes
    // in re-searches at fixed depth and buys nothing back. Stays inert.
    public bool UseDynamicAspiration;

    // The reference's history bonus/malus SHAPE for the butterfly and capture
    // tables (see the cutoff site), with the statScore consumer rescaled to
    // constant mean torque (1568 -> 27, histstats-measured). Measured
    // 2026-08-30: H0, -30.7 [-51.5, -10.1], LLR -3.26 in only 510 fixed-node
    // games (sprt_histbonus.pgn) - clearly negative, not noise. The likely
    // culprit is balance, not recency itself: the picker's killer/counter/
    // check constants and the small continuation tables are tuned around the
    // depth^2 ranges, and a rail-saturated butterfly swamps them all. Any
    // reopening must re-tune those consumers as part of the arm. Stays inert.
    public bool UseHistoryBonus;

    // NmpPackage: removed, see the null-move site.

    // Extend LMR eligibility to CAPTURES (see the LMR gate): the reference
    // reduces captures through the same pipeline and this engine never has -
    // the whole block sits behind the quiet gate, which is also why the
    // capture branch of statScore was found structurally dead on 2026-08-30.
    // Measured 2026-08-31: H0, -8.2 [-21.2, +4.7], LLR -3.04 over 1,310
    // fixed-node games (sprt_caplmr.pgn) - the eighth straight H0 of the
    // campaign era, and the coverage class falls with the rest: this
    // engine's soft curve wants no more reduction than it has. The capture
    // statScore branch returns to documented dead code. Stays inert.
    public bool UseCaptureLmr;

    // LmrChecks: removed, see the LMR gate.

    // The reference's PV handling for in-search tablebase LOSSES (see the
    // probe block): at a PV node a non-exact loss bound becomes a CEILING
    // and the search continues, instead of returning the flat band score.
    // The Bothev2 case (iBC7gh3K, 2026-08-30): -TbWin+ply rewards delaying
    // TB ENTRY, not the defeat, so a lost engine gave checks and let a pawn
    // promote rather than capture it - more material means out of probe
    // reach means a higher score. 108 of 367 bot games in four days sat in
    // that flat band. BEHAVIORAL GATE FAILED ALONE (2026-08-30): the flat
    // band also enters through the WIN-side cutoffs of the opponent's
    // nodes, which the cap does not touch - on the move-74 position both
    // arms still checked instead of killing the passer. Kept inert; the
    // graded band below is the arm that carries the gradient.
    public bool UseTbPvCap;

    // TbResistance: restore a resistance gradient at the ROOT of a
    // tablebase-lost position, entirely outside the score space. Two failed
    // designs taught where it cannot live: grading the band scores breaks
    // the TT's ply arithmetic (the band is exactly MaxPly wide and ToTT
    // depends on it), and widening the band ply-shifts scores DERIVED from
    // band values (singular margins), changing off-state node counts. So:
    // once an iteration concludes the root is band-lost, the next iteration
    // searches every root move with the full window and picks by a local
    // key, score + clamp(1024 - childEval/8, 0, 2048) - the child's real
    // evaluation as the tiebreak among flat-equal losses. The key is never
    // returned and never stored; the extra cost only exists in positions
    // that are already hopeless. Behavioral gate PASSED (move 74 of the
    // Bothev2 game: off checks, on kills the passer). Measured 2026-08-30:
    // H0, -3.1 [-11.6, +5.5], LLR -4.25 over 2,146 fixed-node games with
    // tablebases on both arms (sprt_tbres.pgn) - a tight zero, which is
    // what self-play CAN say here: against its own twin, the winning side
    // converts regardless of resistance, so the instrument prices the cost
    // (none) but cannot see the swindle value against imperfect opponents.
    // ON by default since 2026-08-31, by explicit call: conduct provably
    // better at measured zero cost. Off restores the published behavior.
    public bool UseTbResistance = true;

    // TbDrawProbeAlways: see the comment at its use site (the node-level
    // Syzygy probe). Off restores the shipped guard (probe only at clock
    // zero or once the root is proven lost); on also probes proven draws
    // and losses at any clock, which is what a long quiet drawn endgame
    // needs to keep the search anchored to the truth instead of NNUE eval.
    // A loss read at a high clock can be a fifty-move draw (the tables know
    // no clock); the site says why the behaviour is kept as measured.
    // ON since v5.9.19 by criterion, not by H1: verified against Syzygy
    // directly (not just our own search) on three separate points of one
    // real bot game (a K+R vs K+R+B draw, WDL=0), each stuck at -122 to
    // -125 cp off and correcting to 0 on; identical bench nodes with
    // Syzygy loaded (5,193,386, 60 positions) in either state, since the
    // gate only ever narrows the pieceCount <= _tbMaxMen endgames a normal
    // game does not reach; wins untouched (checked on two win positions).
    public bool UseTbDrawProbeAlways = true;

    // Set between iterations: the completed root score sat in the TB loss
    // band, so the NEXT iteration runs SearchRoot in resistance mode.
    private bool _rootLostTb;

    // TbWinTieBreak (2026-09-08, from a bot game the user sent): the mirror
    // of TbResistance for the WINNING side. With seven or more men on the
    // board the root is outside the tablebases, but every winning line that
    // captures something enters them, and a tablebase win is scored
    // TbWin - ply: the sooner the line reaches the tables, the higher the
    // score. The quickest way to reach them is to have a piece taken. In a
    // K+N+3P vs K+N ending with the f-pawn on the seventh, promoting scored
    // 19988 and so did every knight move, including the one that hung the
    // knight - a capture on it would have brought the position to five men.
    // The engine shuffled the knight for two moves, offered it, and only then
    // queened. When the previous iteration proved the root tablebase-won,
    // every root move is searched with the full window and, among band-won
    // moves, the key is what the opponent can win by capture (negated) plus
    // progress: a promotion or a capture that wins material. Moves that
    // escape the band upward (mates) still win on score; nothing outside the
    // band changes. The key never leaves SearchRoot.
    public bool UseTbWinTieBreak = true;
    private bool _rootWonTb;

    // How far from the tablebases the won-band tie-break above is allowed to
    // decide (2026-09-09). It was designed and measured on a SEVEN-man ending,
    // one capture from the tables, where the band score is a near-certainty and
    // the key's crude notion of progress - what the opponent can win by capture,
    // plus promotions - is a fair substitute for ranking the search cannot do.
    //
    // It was firing everywhere. Over 129 positions taken from real bot games in
    // which the search announced a tablebase win, the median had TEN men and the
    // largest had TWENTY-ONE: a deep forcing line reaches the tables from almost
    // any endgame, and every one of those roots switched into a mode that throws
    // the search's own move ordering away. Conversion fell with distance from
    // the tables: 72.7% with six men or fewer, 65.4% at seven to eight, 65.7%
    // at nine to twelve, and 40.0% at thirteen or more. An announced forced win
    // converted two times in five is not a tie-break problem, it is a mode
    // running far outside the range where anyone checked it.
    //
    // With this at 32 the behaviour is exactly what shipped in 5.8.1.
    // Ships at 8 in 5.8.7 by the user's call. The measurements are honest about
    // what that is worth: neutral. See the changelog.
    public int WonBandMaxMen = 8;

    // The second half of the same repair: inside the won band, count what the
    // opponent can PROMOTE alongside what it can capture. Independent of
    // WonBandMaxMen and measured separately, because they fix opposite blind
    // spots and either could be the one that matters.
    public bool UseWonBandPromoGuard = true;

    // LostResistance: the same idea as TbResistance, for a position that is
    // merely LOST BY A LOT rather than lost to a tablebase (added 2026-09-07
    // from a bot game the user sent).
    //
    // The evaluation saturates once a position is decided: at minus seven
    // pawns, being a knight down as well is not worth another three, it is
    // worth almost nothing, so the material gradient the engine needs to stop
    // shedding pieces is exactly the gradient it loses. Measured on that game
    // (a rook endgame at move 51, depth 17): the knight sacrifice scored -698
    // and the sane queening -707, so the engine handed a knight over to gain
    // nine centipawns, and a 3461-rated engine put the same position at -603
    // and could not save it either. The position was lost; the move still made
    // the engine look broken, and losing positions are most of what a bot's
    // spectators see.
    //
    // So below the bound the root rounds its scores to whole pawns and lets
    // the material key separate what is left: among moves the search calls the
    // same, prefer the one that does not hand the opponent a free capture. A
    // sacrifice that genuinely resists still scores a bucket higher and wins on
    // score. Above the bound nothing changes at all.
    //
    // MEASURED OFF THE SAME DAY (2026-09-07 evening). The 400-to-200 figure
    // above was judged by the very key the mode optimises - material the
    // opponent can capture for free - and that is circular. Judged instead by
    // an independent 3461-rated engine over 101 lost positions from the bot's
    // own games (reference score before the move minus after it):
    //
    //     without the mode      mean loss  99.8   >=300: 11.9%
    //     bound 600 (shipped)             141.0          16.8%
    //     bound 400                       119.7          16.0%
    //     bound 300                       144.6          19.8%
    //
    // The mode makes the engine WORSE by an outside judgement at every
    // threshold: refusing to hang material is not the same as resisting, and
    // the full-window root search spends nodes a lost position cannot spare.
    // A fixed-node SPRT read -18.5 +/- 41.8 at 152 games in the same direction.
    // Kept as an option, OFF. The lesson is the instrument: our own evaluation
    // and any key derived from it cannot judge a fix for our own blindness.
    public bool UseLostResistance = false;
    // Root score at or below which the mode arms, in centipawns. A field so the
    // behavioural gate can sweep it; 600 is where the bench stays node-identical.
    public int LostResistanceBound = 600;
    private const int LostResistanceBucket = 100;  // one pawn per bucket
    private bool _rootLostBadly;

    // DrawTieBreak: the same idea one band up. When the root score is exactly
    // zero, every move the search considers is worth the same and the engine
    // keeps whichever the move ordering put first - which is the previous
    // iteration's best, not the most natural move. Reported from a real game
    // (lichess qrVwTTzH, move 50, king and knight with a passed b-pawn against
    // king, knight and three pawns): our evaluation read 0.00 at depth 36 for
    // every legal move, and the engine pushed a pawn straight into a capture.
    // The arbiter scores that move 0.00 as well, so nothing was thrown away -
    // but nothing tells the engine to prefer the move that keeps the pawn
    // either, and a spectator reads it as a blunder.
    //
    // The mechanism is the one TbResistance already uses one band below: when
    // the previous completed iteration returned a dead draw, search every root
    // move with the full window and pick among score-EQUAL moves by the child's
    // static evaluation. The key never leaves this method and cannot change a
    // move that is genuinely better, only one that is genuinely equal.
    //
    // Cost is bounded to positions the search itself calls drawn, where the
    // scout window saves the least. Off by default.
    //
    // MEASURED, 2026-09-06, and the honest summary is "it helps a little".
    // Deterministic gate over 40 positions mined from the bot's own games
    // (our evaluation exactly 0.00 and the move actually played handed the
    // opponent a capture), one thread, fixed depth 18: the engine gives
    // material away in 32 of the 40 with the tie-break off and 29 with it on,
    // 5,800 against 5,650 centipawns handed over. The two keys tried before
    // this one were worse and both failed for the same instructive reason: a
    // static evaluation cannot see the capture, and a quiescence score sees it
    // and still returns zero, because the position IS drawn and the network is
    // right about that. Only material tells these moves apart, which is why
    // the key is material and why the whole rule is cosmetic by construction.
    public bool UseDrawTieBreak = false;
    private bool _rootDrawn;
    private readonly MoveList _tieMoves = new();

    // Consumer gain when the package is on, holding the consumer's MEAN
    // torque constant: mean|statScore| measured 117 off vs 6825 on (30 bench
    // positions, depth 10, histstats command), 1568 * 117/6825 = 27. The
    // package changes the distribution FAMILY - long-tail (p99 991, max
    // 6410) to rail-saturated (p50 7066, max 15816 = 2252*7183/1024) - so no
    // scalar preserves every quantile; the mean is the anchor, and a
    // p99-matched 116 is the documented follow-up arm if this one fails.
    private const int PackagedStatScoreScale = 27;

    // The reference's correction-magnitude LMR term (see the LMR block).
    // Measured 2026-08-30: H0, -15.1 [-30.6, +0.4], LLR -3.21 over 900
    // fixed-node games (sprt_corrlmr.pgn). Even a NEW signal into the
    // reduction formula fails here - statScore stays the resurrection
    // campaign's only winner. Stays inert.
    public bool UseCorrectionLmr;

    // The killer/counter one-ply LMR shallowing, ON since it measured net
    // positive in the classical era. The 5C tombstone once called statScore
    // redundant with THIS, so removing it was measured 2026-08-30: H0,
    // -15.5 [-31.6, +0.6], LLR -3.06 over 898 games with the removal
    // (sprt_killershallow.pgn). Not redundant - it earns its keep even with
    // statScore shipped. Stays true.
    public bool UseKillerShallowing = true;

    // histstats sampling: raw statScore reservoirs for exact percentiles.
    // Armed only by the histstats command; in matches the fields stay null
    // and the hot path pays one predicted-not-taken branch. The July
    // measurement this replaces was hand-rolled and unrepeatable.
    private int[]? _ssQuiet, _ssCapture, _ssPrune;
    private int _ssQuietN, _ssCaptureN, _ssPruneN;

    public void ArmStatScoreSampling()
    {
        _ssQuiet = new int[1 << 22];
        _ssCapture = new int[1 << 22];
        _ssPrune = new int[1 << 22];
        _ssQuietN = 0;
        _ssCaptureN = 0;
        _ssPruneN = 0;
        _nmpStatsTries = new long[NmpBuckets];
        _nmpStatsCuts = new long[NmpBuckets];
        _nmpStatsProbeNodes = new long[NmpBuckets];
        _nmpStatsAfterFailNodes = new long[NmpBuckets];
        _nmpStatsAfterFailCount = new long[NmpBuckets];
    }

    // Null-move payoff by how far the refined eval sits from beta, in 25 cp
    // buckets from -300 to +300 (re-investigation of 2026-09-21, to price the
    // below-beta probes the NmpEvalGate tombstone says earn their keep): tries,
    // cuts, nodes the probe itself cost, and what the node went on to cost
    // when the probe failed. A bucket's probes pay when
    // cuts * (after-fail cost) > tries * (probe cost), roughly.
    private const int NmpEvalBuckets = 25;
    private const int NmpBuckets = NmpEvalBuckets * 10;   // x depth 3..12
    private long[]? _nmpStatsTries, _nmpStatsCuts, _nmpStatsProbeNodes,
                    _nmpStatsAfterFailNodes, _nmpStatsAfterFailCount;

    // Floor division, so each bucket is [lower, lower + 25) and the one
    // labelled 0 starts exactly at beta; one row of 25 per depth 3..12.
    private static int NmpBucket(int evalMinusBeta, int depth)
        => (Math.Clamp(depth, 3, 12) - 3) * NmpEvalBuckets
           + Math.Clamp((int)Math.Floor(evalMinusBeta / 25.0), -12, 12) + 12;

    private void RecordNmpAfterFail(int bucket, long nodes0)
    {
        _nmpStatsAfterFailNodes![bucket] += _nodes - nodes0;
        _nmpStatsAfterFailCount![bucket]++;
    }

    // HistoryPruneCounts: is a quiet the pruning just skipped actually legal?
    // Only asked with the switch on. The board is restored exactly; the NNUE
    // accumulator stack is not touched because nothing is evaluated.
    private static bool QuietIsLegal(Board board, Move move, Color stm)
    {
        board.MakeMove(move);
        bool legal = !board.IsSquareAttacked(board.KingSquare(stm), board.SideToMove);
        board.UnmakeMove();
        return legal;
    }

    private string DumpNmpStats()
    {
        if (_nmpStatsTries == null)
            return "info string histstats nmp: sampling never armed";
        var sb = new System.Text.StringBuilder();
        // All depths together, by eval - beta (label = the bucket's lower bound).
        for (int e = 0; e < NmpEvalBuckets; e++)
        {
            long tries = 0, cuts = 0, probe = 0, failNodes = 0, failCount = 0;
            for (int d = 0; d < 10; d++)
            {
                int b = d * NmpEvalBuckets + e;
                tries += _nmpStatsTries[b];
                cuts += _nmpStatsCuts![b];
                probe += _nmpStatsProbeNodes![b];
                failNodes += _nmpStatsAfterFailNodes![b];
                failCount += _nmpStatsAfterFailCount![b];
            }
            if (tries == 0)
                continue;
            sb.Append($"info string histstats nmp eval-beta {(e - 12) * 25,5}: tries {tries} cuts {cuts}"
                    + $" cut% {100.0 * cuts / tries:F1} probe-nodes/try {probe / tries}"
                    + $" after-fail nodes/node {(failCount > 0 ? failNodes / failCount : 0)}");
            sb.Append(Environment.NewLine);
        }
        // By depth: below beta (eval - beta < -25), the band [-25, 0), above.
        for (int d = 0; d < 10; d++)
        {
            long bt = 0, bc = 0, nt = 0, nc = 0, at = 0, ac = 0;
            for (int e = 0; e < NmpEvalBuckets; e++)
            {
                int b = d * NmpEvalBuckets + e;
                if (e < 11) { bt += _nmpStatsTries[b]; bc += _nmpStatsCuts![b]; }
                else if (e == 11) { nt += _nmpStatsTries[b]; nc += _nmpStatsCuts![b]; }
                else { at += _nmpStatsTries[b]; ac += _nmpStatsCuts![b]; }
            }
            if (bt + nt + at == 0)
                continue;
            sb.Append($"info string histstats nmp depth {d + 3,2}: below-25 {bc}/{bt}"
                    + $" near {nc}/{nt} above {ac}/{at} (cuts/tries)");
            sb.Append(Environment.NewLine);
        }
        return sb.ToString().TrimEnd();
    }

    // Third arm (2026-09-20): the SIGNED continuation-history value per ply
    // of depth for every quiet that reaches the history-pruning test, which
    // is the quantity HistoryPruneScale is compared with. Sampled at the
    // consumer, as the value-scale rule requires, so the bar is read off
    // the population that is actually pruned rather than off the table.
    private void RecordPruneHistory(int valuePerDepth)
    {
        if (_ssPruneN < _ssPrune!.Length)
            _ssPrune[_ssPruneN++] = valuePerDepth;
    }

    private void RecordStatScore(bool capture, int value)
    {
        if (capture)
        {
            if (_ssCaptureN < _ssCapture!.Length)
                _ssCapture[_ssCaptureN++] = value;
        }
        else if (_ssQuietN < _ssQuiet!.Length)
            _ssQuiet[_ssQuietN++] = value;
    }

    public string DumpStatScoreStats()
    {
        if (_ssQuiet == null || _ssCapture == null || _ssPrune == null)
            return "info string histstats: sampling never armed";
        return Describe("quiet", _ssQuiet, _ssQuietN) + Environment.NewLine
             + Describe("capture", _ssCapture, _ssCaptureN) + Environment.NewLine
             + DescribeSigned("prune-conthist-per-depth", _ssPrune, _ssPruneN) + Environment.NewLine
             + DumpNmpStats();

        // Signed percentiles, for a one-sided threshold: how much of the
        // population sits below each candidate bar.
        static string DescribeSigned(string arm, int[] buffer, int n)
        {
            if (n == 0)
                return $"info string histstats {arm}: no samples";
            int[] sorted = new int[n];
            Array.Copy(buffer, sorted, n);
            Array.Sort(sorted);
            int negative = 0;
            for (int i = 0; i < n; i++)
                if (sorted[i] < 0) negative++;
            return $"info string histstats {arm}: n {n} negative {100L * negative / n}%"
                 + $" p1 {Quantile(sorted, 0.01)} p2 {Quantile(sorted, 0.02)} p5 {Quantile(sorted, 0.05)}"
                 + $" p10 {Quantile(sorted, 0.10)} p25 {Quantile(sorted, 0.25)} p50 {Quantile(sorted, 0.50)}"
                 + $" min {sorted[0]} max {sorted[n - 1]}";
        }

        static string Describe(string arm, int[] buffer, int n)
        {
            if (n == 0)
                return $"info string histstats {arm}: no samples";
            int[] abs = new int[n];
            long sum = 0;
            for (int i = 0; i < n; i++)
                sum += abs[i] = Math.Abs(buffer[i]);
            Array.Sort(abs);
            return $"info string histstats {arm}: n {n} mean {sum / n}"
                 + $" p50 {Quantile(abs, 0.50)} p90 {Quantile(abs, 0.90)}"
                 + $" p99 {Quantile(abs, 0.99)} max {abs[n - 1]}";
        }

        static int Quantile(int[] sorted, double q)
            => sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * q))];
    }

    // The reference's cutNode LMR term, faithful. Fourth measurement
    // reopened the burial: at 10+0.1, one thread, +3.5 +/- 2.8 Elo over
    // 14,865 games against off (SPRT [0, 4] H1, LOS 99.9%). On by default
    // since v6.7.13.
    public bool UseCutNodeLmr = true;

    // Contingency arm of the term above, read only when UseCutNodeLmr is on:
    // at a cut node the ttPv block takes the reference's full treatment
    // (+929 - 3023, -885 on a stored score above alpha, -816 - 940 on a
    // stored depth that reaches this one) instead of this engine's scaled
    // block. The scaling exists only to keep the ttPv base from flooring our
    // milder reductions, which a node that just took +4026 cannot suffer.
    // Untested on its own (only UseCutNodeLmr was measured) - stays off.
    public bool UseCutNodeLmrTtPv;

    // SingularRfp: reverse futility also runs inside the singular
    // verification search. On by default since v6.7.13: 10+0.1, one thread,
    // +5.6 +/- 4.3 Elo over 6,199 games against off (SPRT [0, 4] H1, LOS 99.7%).
    public bool UseSingularRfp = true;

    // PvQuietPrune: the forward pruning of quiet moves also runs at PV
    // nodes. Measured +15.1 +/- 8.1 Elo over 1,871 games against off at
    // 10+0.1, one thread (SPRT [0, 4] H1, LOS 99.98%), but it breaks
    // WonBandTieBreakTests/LostBandResistanceTests: at PV nodes it can
    // prune away the only move that reaches a forced mate or tablebase win
    // within the tested depth. Left wired but OFF pending a guard (e.g.
    // skip it near a mate/TB score) - not shipped in v6.7.13.
    public bool UsePvQuietPrune;

    // 5C statScore in LMR, faithful formula at consumer scale. Measured
    // 2026-08-29: +20.9 [+7.2, +34.7], LLR +3.24, H1 over 1,099 fixed-node
    // games - on by default since 5.3.0.
    public bool UseStatScoreLmr = true;

    // Steer the clock budget by how concentrated the tree is on the best move.
    // Clock mode only, so fixed-depth and fixed-node searches are untouched.
    public bool UseNodeTimeFactor = false;

    // Steer the clock budget by how long the SCORE has stayed put, which is a
    // separate question from how long the MOVE has. Clock mode only.
    public bool UseEvalStabilityTime = false;

    // How close to the running average a score must land to count as stable.
    // Just above our measured median iteration-to-iteration movement of 10.
    private const int EvalStabilityMargin = 12;

    // Keep a completed iteration's answer when an interrupted one comes back
    // losing, or without a mate the completed one had already proved.
    public bool UseRootSafetyNet = false;

    // Minimum NEW thinking after a ponderhit, as a share of the optimum.
    //
    // The relaunch after a ponderhit re-reaches the pondered depth over the
    // warm table in a millisecond, and from there two things cut it short:
    // the pondered time is charged against the budget (up to half the soft
    // optimum) and the obvious-move rule reads settled-by-depth-4 and a node
    // share near 1.0, both INHERITED from the ponder, and cuts to 12-30% of
    // the optimum. At 60+1 the optimum is a second or two and the relaunch
    // already spends about half of it (median 0.93-1.09 s on the bot), so
    // this changes almost nothing there. At 600+2 the same rules answered 23
    // ponderhits in 2-7 s against 35-49 s on the six misses, and the game
    // (fz29OQxm, 2026-09-04) ended in a repetition draw with 6:55 unused on
    // the clock against the opponent's 2:52. This floor makes the relaunch
    // spend at least PonderhitMinShare of the optimum in fresh nodes, measured
    // from the relaunch itself (the offset is excluded), unless the score is
    // decisive (easy move) - and, since the floor-only version forfeited on
    // time at 60+1, also CAPPED at RelaunchMaxShare so a relaunch never spends
    // like a fresh move. Off by default until measured under the deployment
    // gate: 60+1 with ponder for safety, 180+2 for the gain.
    public bool UsePonderMinThink = false;
    private const double RelaunchMinShare = 0.3;
    private const double RelaunchMaxShare = 0.6;
    // True for a search relaunched after a ponderhit (it carries a ponder credit).
    private bool _relaunch;

    // Shrink the mid-iteration overshoot allowance as threads are added, so
    // the licence matches the stop granularity. No effect at one thread. ON
    // since v6.7.18: +8.4 +/- 5.6 Elo, LLR +3.15, H1 over 3,212 games at
    // 20+0.2, two threads, two swapped-order instances pooled - the first
    // measurement of this option at the clock, at any thread count.
    public bool UseSmpOvershootTaper = true;

    // Suspend the easy-move cut when the fifty-move counter is high, which is
    // where conversion needs precision (see the easy-move block). Clock mode
    // only; node counts at fixed depth and fixed nodes are untouched.
    public bool UseEasyMoveFiftyGuard = true;
    private const int EasyMoveFiftyGuardClock = 60; // half-moves without pawn move or capture

    // Restrict the easy-move budget cut to WINNING decisive scores, so a lost
    // position keeps the full budget (see the easy-move block for the three
    // production games that measured why). Clock mode only; fixed-depth and
    // fixed-node searches are untouched, so node counts stay identical.
    public bool UseEasyMoveWinOnly = true;

    // Slow-control damp (12-09, SPRT candidate, OFF). EasyMoveFraction and
    // ObviousMoveFraction were each measured at fast controls (5+5 and 180+2
    // respectively - see their own comments below): a FIXED SHARE of the
    // optimum. At a much slower control (15+10 and beyond) the same share is
    // many real seconds banked on a single recapture, repeatedly flagged
    // watching slow games live - the user's own long-standing complaint, and
    // the project's own audit already priced roughly 15 Elo left on the table
    // this way (2026-09-08). Below SlowTcDampFloorMs of NOMINAL per-move
    // budget - the regime the fractions were actually measured in - nothing
    // changes at all, so blitz stays exactly as measured.
    // Missing "= true" here until 2026-09-15: every other "ships ON" flag in
    // this file has an explicit initializer, this one silently defaulted to
    // false. UciLoop only pushes an option into the engine when a client
    // actually sends "setoption" for it (UciOptions.cs Set(), dispatched from
    // HandleSetOption) - it never applies its own declared UCI defaults on
    // startup. A host that trusts "option ... default true" and never resends
    // it therefore ran with the damp permanently off, capping every easy/
    // obvious move at a flat 12%/30% of the budget at EVERY time control,
    // not just fast ones - the opposite of what the option exists to do.
    public bool UseSlowTcEasyMoveDamp = true;
    private const double SlowTcDampFloorMs = 5000;  // below this, unchanged (the measured regime)
    private const double SlowTcDampCeilMs = 60000;  // at/above this, damped toward the full cap
    private const double SlowTcDampMaxBlend = 0.6;  // never blends more than 60% of the way to "no cut"

    private double SlowTcDamp(double fraction)
    {
        if (!UseSlowTcEasyMoveDamp || _softTimeMs <= SlowTcDampFloorMs)
            return fraction;
        double t = Math.Min(1.0, (_softTimeMs - SlowTcDampFloorMs) / (SlowTcDampCeilMs - SlowTcDampFloorMs));
        return fraction + (1.0 - fraction) * t * SlowTcDampMaxBlend;
    }

    // Record each quiescence move on the search stack (audit find, 2026-09-06).
    // Quiescence made its captures without writing _stackPiece/_stackTo, so
    // every quiescence node below the first ply keyed its continuation
    // correction on whatever move a MAIN-search node had last left in that
    // slot, in some other branch: a random entry read as if it were this
    // line's. The reference sets ss->currentMove in qsearch.
    //
    // MEASURED 2026-09-07 and the finding is two-sided. With it off the
    // search is NOT DETERMINISTIC: the same position after ucinewgame
    // searched three times at depth 12 gave three different trees (36,507
    // against 132,048 nodes on one bench position, 6 of 6 positions
    // differing, on every release ever published), because the stale slots
    // hold whatever the PREVIOUS search left there. With it on, three runs
    // are identical to the node on all six. But the real keys LOSE at fixed
    // nodes: -9.9 +/- 17.1 over 718 games (LLR -1.96 towards H0), so the
    // continuation-keyed correction of a quiescence stand-pat is not worth
    // having, and the stale slots were mostly supplying "no key". Off for
    // v5.8.1, exactly the measured behaviour; the deterministic shapes
    // (QsContCorrection off, QsEntryKey) are under measurement and
    // SearchDeterminismTests pins the deterministic configuration.
    // ON since v5.8.3 by criterion: the deterministic configuration (this plus
    // QsContCorrection off) measured +1.0 +/- 7.1 over 4,109 fixed-node games
    // (H0, sprt_detvsold_100k), and alone -1.2 +/- 8.9 over 2,673; cost zero,
    // and the search becomes reproducible (SearchDeterminismTests).
    // OFF since v6.7.10: with QsContCorrection and QsEntryKey off (their shipped
    // state) nothing in quiescence reads these slots, and the main search reads
    // only slots written on its own path, so the tree is the same node for node
    // either way (depth 11 and 13 probes, repeated searches in one process,
    // identical counts) and the writes were pure cost: off is +5.0 +/- 3.9 at
    // 10+0.1, one thread, over 7,307 games (SPRT [0, 4] H1, LOS 99.3%). Turn it
    // back on together with QsContCorrection.
    public bool UseQsStackMove = false;

    // Exempt quiet moves that give DIRECT check from futility pruning (audit
    // find, 2026-09-06). The reference prunes quiets on the static eval only
    // when they do not give check; this engine had no gives-check test before
    // the make, so at depth 4 and below a checking move was pruned like any
    // other quiet whenever the eval sat under alpha - which is precisely the
    // node where the check is the move that matters. The masks are built
    // lazily, once per node that actually reaches the prune, from the enemy
    // king's square on the current occupancy: exact for the moved piece's own
    // check (a piece already on the line to the king would be checking now,
    // so no legal move crosses its own square). Discovered checks are not
    // seen and stay prunable, as before. Off until measured at fixed nodes.
    // First form (every direct check exempt at depth <= 4) measured
    // 2026-09-21: -5.7 +/- 12.2 over 1,220 games, LLR -2.77, +16.9% nodes.
    // ON since v5.9.15 in the bounded form, depth <= 2 and SEE >= 0 (see the
    // site): fixed-node SPRT at 100,000 nodes against v5.9.13, +13.0 +/- 10.2,
    // LLR +2.97, H1 over 1,839 games (2026-09-22).
    public bool UseCheckExemptFutility = true;

    // Clamp the window to the mate scores this ply can still produce (audit
    // find, 2026-09-06). This engine had never had the reference's step 3: a
    // node could keep searching for a mate in 9 with a mate in 3 already known
    // above it, and the deeper node had no way to notice the answer could not
    // matter. Two compares per node, and they cut the node outright whenever a
    // shorter mate is already in hand.
    //
    // ON since v5.6.0, and the only option of this audit that ships enabled.
    // Both clamps are theorems, not heuristics - no line can score better than
    // mating on the next ply, nor worse than being mated on this one - so the
    // nodes they remove are exactly the ones whose result cannot matter.
    // Measured: the 60-position bench at depth 12 returns 14,994,140 nodes with
    // it on or off, to the node; over a suite of mating positions at depth 14 it
    // finds the same move with the same mate distance for 239 nodes instead of
    // 308,528 (mate in 1), 2,319 instead of 748,527 (mate in 2) and 16,282
    // instead of 183,934 (mate in 3). That is clock this engine used to spend
    // confirming a mate it had already found.
    public bool UseMateDistancePruning = true;

    // Take the transposition cutoff only at non-PV nodes (audit find,
    // 2026-09-06). Our quiescence already gates its cutoff on the window;
    // Negamax did not, so a stored bound could end a PV node early. The line
    // reported then comes from whatever the table holds rather than from a
    // search of this window, which both costs PV accuracy and can truncate it.
    // The reference has never cut at PV nodes. Off until measured at fixed
    // nodes: it changes node counts.
    // ON since v5.9.14 as one of three (TtNoPvCutoff, FutilityFailSoft,
    // ImprovingAboveBeta): each alone a slow positive that would not close,
    // together +11.8 +/- 9.4, LLR +3.00, H1 over 2,259 fixed-node games against
    // v5.9.12 (2026-09-22).
    public bool UseTtNoPvCutoff = true;

    // Three refinements of the transposition cutoff from the reference
    // (fail-high entries one ply deeper, the cutoff refused at depth <= 4
    // when the node type disagrees with the bound, and history updates on
    // the cutoff in both the reference's halves) were measured 2026-09-21
    // and removed; the numbers are at the cutoff site. One finding from the
    // port is worth keeping: relative to a base that cuts at the current
    // depth, the reference's ttData.depth > depth - (value <= beta) tightens
    // the fail-high side to depth + 1, it does not loosen the fail-low one.

    // ---- Audit of 2026-09-08: six divergences from the reference, each behind
    // its own switch so it can be measured alone. ----

    // The reference's repetition rule (see Board.IsRepetition). This engine
    // scored ANY single repetition as a draw, including a repetition of a
    // position from the game history before the root. Over 559 bot games
    // (2026-09-01 to 09-07) 218 ended drawn and 117 of those by repetition,
    // far ahead of the fifty-move rule (41) and agreement (40); 34 of the 59
    // draws against opponents rated 50+ points lower were repetitions.
    public bool UseRepetitionAfterRoot = false;

    // The reference rule only while the root is WORSE (2026-09-14). The two
    // rules pull in opposite directions and the sign of the root decides which
    // one pays. Scoring any single repetition as a draw is an anti-repetition
    // drive when ahead: the search steers away from every position it has
    // seen once, and against a weaker opponent that is worth real points
    // (gauntlet 2026-09-14, 60+1, four engines 2978-3283 CCRL: the reference
    // rule alone scored 73.4% with 42% draws against 78.1% with 34% draws for
    // the single-repetition rule, -44 Elo). Behind, the same rule is a false
    // hope: walking into a position seen once counts as 0.00 although the
    // opponent may simply decline the cycle. In 5 of the bot's 16 losses of
    // 2026-09-13 the search reported 0.00 at depth 40 to 128 (a tree collapsed
    // onto such claims) in positions an arbiter scores -2 to -20, and the
    // opponent did not repeat. Gated on the root's static evaluation, which
    // every worker computes identically from the same root, so the pool
    // agrees on the rule without any cross-thread plumbing.
    public bool UseRepetitionStrictWhenWorse = true;
    private const int StrictRepetitionMargin = 100;

    // "Worse" read from the static evaluation alone missed the very games the
    // rule was made for (2026-11-30, 758 bot games: 61 roots reported 0.00 in
    // positions the moves either side of them scored -2 to -mate). Two holes:
    // a root IN CHECK skipped the test (a queen ending under checks, where the
    // shuffling king meets a position seen once on almost every move), and a
    // level-material ending lost to a passed pawn reads as about equal to the
    // network. The previous search of the same game already knows: ChessEngine
    // hands its score for the position two plies back (the side now to move),
    // NoRepetitionHint when there is none, and the rule is strict when EITHER
    // measure says worse. Main worker and helpers get the same number.
    public bool UseRepetitionSearchHint = true;
    public const int NoRepetitionHint = int.MinValue;
    public int RepetitionHintScore = NoRepetitionHint;
    private bool _strictRepetition;

    // Null move pruning only off the principal variation. The reference (and
    // every audited engine) never nulls at a PV node; this engine nulled
    // everywhere, so a null cutoff could end a PV node on a heuristic and hand
    // the root a fail-high it then re-searched. Measured twice at 100,000
    // fixed nodes: +1.0 over 4,267 games on 2026-09-08 (when it saved 5.6% of
    // the tree), and, after NmpEvalR shipped in v5.9.13 and turned the option
    // into a +4.1% node toll, flat again, +2.1 +/- 13.3 over 1,190 games on
    // 2026-09-23. The PV-node probes carry about 72% of NmpEvalR's saving.
    // ON since v6.7.16: +5.6 +/- 4.3 Elo, LLR +3.06, H1 over 6,155 games at
    // 10+0.1, one thread, two swapped-order instances pooled - the first
    // measurement of this option at the clock.
    public bool UseNmpNonPvOnly = true;
    // NmpCutNodeOnly: the reference's own node condition, which is stricter
    // than "off the PV" - it nulls only at EXPECTED CUT nodes, so the all
    // nodes of a non-PV subtree keep their probes. Read with the shipped R
    // and NmpEvalR, no eval gate (that family is closed at the site below).
    public bool UseNmpCutNodeOnly = false;

    // A stored transposition score refines the static evaluation the pruning
    // reads when its bound points that way (reference step 5). Quiescence
    // already does this for its stand-pat; the main search never did.
    // ON since v5.8.1: fixed-node SPRT (100k, 2026-09-07) +13.1 +/- 11.6 at
    // 1,727 games, LLR +2.32, the interval clear of zero; bench -6.8% nodes.
    public bool UseTtEvalRefine = true;

    // A fail-low node stores NO move, so the table keeps the move it already
    // had for the position (the reference's bestMove is only ever a move that
    // raised alpha). This engine stored the best of the failing moves, which
    // overwrote a cutoff move from an earlier visit with a fail-soft bound.
    //
    // ON since v5.8.0. Bench at depth 12: 9,658,211 nodes against 14,994,140,
    // a third of the tree gone at the same depth, and the fixed-node SPRT
    // (100k nodes, 2026-09-07) read +43.3 [+20.9, +65.7], LLR +3.0, H1 over
    // 411 games - the largest single search gain this project has measured.
    public bool UseTtKeepMoveOnFailLow = true;

    // No mate reuse (TtMateReuse): a stored MATE score was reused whenever
    // the fifty-move counter plus the mate distance stayed within 100 plies,
    // instead of only at a zeroed counter (see CanReuseTtScore). Removed
    // 2026-09-22. It measured -3.0 +/- 10.2, LLR -2.95, H0 over 2,091
    // fixed-node games (481-499-1111) on 2026-09-08, and the behaviour gate
    // that was meant to give it a reason to read differently came out flat:
    // over 30 middlegame forced mates (mate in 4 to 8, taken from the bot's
    // own games, one thread, hash 64, no tablebases, depth 16) the median
    // nodes to first report the final mate distance fell 3.2% with it on
    // (1.8% to the first mate score of any distance), faster in 16 positions
    // and slower in 12 on that metric (15 and 13 on the looser one), and one
    // position lost the mate at that depth; the reported mate distance
    // differed in 5 of the 30 (shorter in 3, longer in 1, absent in 1), so
    // the gate's "distances must be identical" condition failed as well. The
    // trees at a halfmove clock of 10, 30 and 60 were identical to the node,
    // because the test only bites once clock plus distance passes 100.
    // Nodes to complete depth 16 on this suite: 6.1% fewer (median), the
    // opposite of the 60-position bench at depth 12, where it cost +6.2%
    // (15,922,429 against 14,994,140 with everything off).

    // Order the root moves by the previous iteration's fail-soft scores
    // (best first, then by how close each came) instead of by the generic
    // picker every iteration. Bench at depth 12: +3.4% nodes, so the picker's
    // order is the better one here; kept as an option for the record. ON
    // since v6.7.17: +6.0 +/- 4.6 Elo, LLR +2.97, H1 over 5,659 games at
    // 10+0.1, one thread, two swapped-order instances pooled - the node
    // bench did not predict the clock result.
    public bool UseRootScoreOrdering = true;


    // Late move pruning at EVERY depth (reference moveCountPruning), not only
    // at depth <= 3. The count is the same 3 + depth^2, halved when not
    // improving. The pruning ladder measured this only as part of a four-rung
    // package; this is the rung alone.
    //
    // ON since v5.8.1: fixed-node SPRT (100k, 2026-09-07) +16.3 [+4.2, +28.4],
    // LLR +2.98, H1 over 1,515 games; bench -4.8% nodes at depth 12.
    public bool UseLmpAllDepths = true;

    // SEE pruning of quiet moves (reference: see_ge(-23 * lmrDepth^2)), which
    // this engine never applied outside the ladder: a quiet move that hangs a
    // piece outright is searched like any other. The constant was copied raw,
    // but the reference's SEE is in its material units, where a pawn is 208:
    // its -23 is about -11 of our centipawns, so ours prunes at about twice
    // the reference's width in pawns, and on the full depth instead of the
    // reduced one. An earlier audit compared the two constants as if the
    // units were equal. The reference's width (QuietSeeTight) was measured
    // flat and removed on 2026-10-04 (see the audit block below).
    // Measured 2026-09-07 at 100,000 nodes: +15.7 Elo +/- 11.8, LLR +2.96, H1
    // over 1,657 games (sprt_quietseeprune_100k). ON since v5.8.2.
    public bool UseQuietSeePrune = true;

    // PriorFailLowBonus: when a node fails low, the quiet move that led to it
    // did its job for the parent and earns butterfly and continuation history
    // (reference step 20, 'bonus for prior quiet countermove that caused the
    // fail low'); a capturing parent move earns capture history instead. The
    // reference scales the bonus by depth, by the parent's statScore, by the
    // parent's move count and by how far below this node's and the parent's
    // static evals the node landed.
    // First form measured 2026-09-08 at 100,000 nodes: -22.2 +/- 18.8, LLR
    // -2.96, H0 over 565 games, bench +20% nodes. It deposited the
    // reference-scale amounts into our depth^2 tables (a fail-low bonus 21x a
    // cutoff's at depth 5, where the reference's is 1.4x) and dropped the
    // move-count and parent-eval terms. Second form (2026-09-22): all five
    // terms (move count from _stackMoveCount), the statScore divisor at
    // 0.28x, and the amounts re-expressed as the reference's fail-low to
    // cutoff ratios on our depth^2 currency.
    // ON since v6.7.14: +11.1 +/- 6.6 Elo, LLR +3.17, H1 over 2,452 games at
    // 10+0.1, one thread, two swapped-order instances pooled.
    public bool UsePriorFailLowBonus = true;
    // LmrDeeperResearch: removed, see the HindsightReset tombstone below.
    // RfpTtMoveGuard: removed, see the reverse futility site.
    // LmpCountAllMoves: removed, see the LmpCountsPruned tombstone below.
    // No draw jitter (DrawRandom, reference value_draw): a draw scored
    // 1 - (nodes & 2) instead of a flat zero, so two draw lines never tie
    // exactly. Removed 2026-09-22. The first form jittered every draw,
    // leaves included, and measured -0.1 over 3,522 games at 100,000 fixed
    // nodes (785-786-1951, two runs pooled). The corrected form (jitter only
    // at depth > 0 and at the upcoming-repetition raise, flat at the horizon
    // and in quiescence, as the reference) was gated out before an SPRT: on
    // the 60-position bench the draws it would flatten were 2.9% of the
    // jittered returns (324 of 11,061; the raise cutoffs are 94% of them),
    // and its bench differed from the first form's in 11 positions of 60
    // with no best move changed. It was the measured feature again.
    // HindsightDepth (Reckless, Pawnocchio): a node reached through a move
    // reduced by two plies or more, whose static eval says the reduction
    // was undeserved (our eval plus the parent's is negative: the parent's
    // move turned out well), is searched one ply deeper; one reached through
    // any reduced move whose eval confirms the reduction (the sum clears a
    // margin) is searched one ply shallower, off the ttPv.
    // ON since v5.8.6: +17.0 Elo +/- 12.5, LLR +2.98, H1 over 1,266 fixed-node
    // games (sprt_hindsightdepth_100k), found in the sixth audit pass.
    public bool UseHindsightDepth = true;
    // No cutoff-count reduction (reference step 17, Reckless): a node whose
    // children keep cutting off reduced its remaining moves more. Measured
    // twice at 100,000 fixed nodes and removed 2026-09-20: the coarse shape
    // (one whole ply past three cutoffs) -21.3 H0 on 2026-09-08, the
    // reference's own shape (counter two plies down, one per fail-high,
    // graded 264/1095/1138 in 1024ths) -33.4 +/- 22.5 H0 over 397 games.
    // On this engine's softer reduction curve the siblings' cutoffs are not
    // a reason to reduce.
    // Contempt: what a draw COSTS the side that started the search, in
    // centipawns. Zero reproduces the previous behaviour exactly - every draw
    // is worth exactly nothing to both sides - and zero is what it ships at,
    // because this is a mechanism and not yet a measured setting.
    //
    // Why the mechanism is worth having at all: measured over 188 rated games
    // (2026-09-14), against opponents rated within 50 points or below this bot
    // scores 50% with 80% DRAWS, and an independent arbiter puts every one of
    // those draws at level at the moment of repeating. It does not throw won
    // games against that band; it agrees to split the point in positions it
    // has no reason to fear. Refusing the first repetition by a few centipawns
    // is the classical answer and it costs nothing per node.
    //
    // It cannot be measured by self-play SPRT: both sides would carry the same
    // contempt and it cancels. It has to be measured against an outside field
    // or with the bot itself, the same way ClockLead was.
    public int ContemptCp;

    // Negamax scores are from the SIDE TO MOVE's point of view, so the sign has
    // to follow whose turn it is rather than being a constant. At an even ply
    // the side to move is the side that started the search, and the draw costs
    // it ContemptCp; at an odd ply the score is returned from the opponent's
    // point of view, where that same draw is worth exactly what it costs us.
    // Getting this sign wrong makes the engine seek draws when it means to
    // avoid them, which is why it is written as one expression and not as a
    // flag that some call site could forget to flip.
    private int DrawScore(int ply)
    {
        return (ply & 1) == 0 ? -ContemptCp : ContemptCp;
    }

    // SEE pruning of captures at every depth with a margin that grows with
    // it, instead of the flat one pawn at depth <= 2 only. Second form, the
    // reference's logic: margin 85 * depth + captHist * CaptureSeeHistK / 1024
    // (reference 177 per ply and 34 per 1024 of its capture history; x0.48,
    // and the history term also by the rail ratio 10692 / 4096), so a
    // capture the tables distrust is pruned harder and a sacrifice that has
    // worked is spared. Guards: never with a loss already found
    // (bestScore in the loss band), and the last-piece exemption (alpha below
    // a draw and the mover is our only non-pawn, non-king piece). No |alpha|
    // guard. A history negative enough to turn the margin below zero prunes
    // captures that win less than that, as the reference does.
    // CaptureSeeHistK measured at the site before the first games
    // (2026-09-22, 60 bench positions at depth 11, 531k captures reaching the
    // test with SEE < 0): |captHist| p50 203, p90 1530, p99 2836, so 42 moves
    // the margin by 63 cp at p90 and 116 at p99; the term is live and 42
    // stays. 88% of those values are positive, so it mostly spares.
    // First form (75 per ply, no history term, |alpha| guard): -1.7 +/- 9.3,
    // H0 over 2,610 fixed-node games, 2026-09-08. This second form: ON since
    // v6.7.15, +8.0 +/- 5.4 Elo, LLR +3.16, H1 over 3,908 games at 10+0.1,
    // one thread, two swapped-order instances pooled.
    public bool UseCaptureSeePruneDeep = true;
    public int CaptureSeeHistK = 42;

    // Continuation-keyed correction of the quiescence stand-pat. With the
    // stack written in quiescence the keys are real; off, the stand-pat is
    // corrected by the structural tables only (continuation and context keys
    // 0). The determinism repair does not depend on this: both states read
    // nothing left over from another search.
    // OFF since v5.8.3: with real keys the correction measured -9.9 +/- 17.1
    // over 718 games; without it the deterministic configuration is a tight zero.
    public bool UseQsContCorrection = false;

    // Singular extension on the reference's terms, second form: depth gate
    // 6 + ttPv instead of 8, the reference margin (59 + 66 * (ttPv && !PvNode))
    // * depth / 63 at x0.48 (singularBeta is compared to a search value, so it
    // is eval-valued), +1 on a singular hit, multi-cut (the verification fails
    // high over beta without the TT move: return), and the negative extensions
    // (-3 when the stored score is at or over beta, -2 at cut nodes). The TT
    // move must be pseudo-legal and not a shuffle (reference is_shuffling).
    // Left out on purpose: the whole-node depth++ and the double and triple
    // tiers, which every losing 5E arm carried.
    // First form (8 -> 6 gate and a margin of one centipawn per ply, +1 only,
    // no pruning half): -0.3 over 3,091 games at 100,000 nodes, H0
    // (2026-09-08), at +47% nodes on the depth-11 bench.
    public bool UseSingularTight = false;

    // Third deterministic shape for the quiescence correction key: every
    // quiescence node below a main-search node keys its stand-pat correction
    // on the move that ENTERED quiescence (the last main-search move), not on
    // its own capture. Deterministic like the other two, and the closest
    // stand-in for what the stale slots used to supply, which was mostly a
    // recent main-search move at that ply.
    public bool UseQsEntryKey = false;

    // Fail-soft accounting for futility-pruned quiets (reference step 14):
    // the pruned move's value is at most its futility value, so a fail-low
    // node's returned upper bound is raised to it instead of ignoring the move.
    // ON since v5.9.14 as one of three (TtNoPvCutoff, FutilityFailSoft,
    // ImprovingAboveBeta): each alone a slow positive that would not close,
    // together +11.8 +/- 9.4, LLR +3.00, H1 over 2,259 fixed-node games against
    // v5.9.12 (2026-09-22).
    public bool UseFutilityFailSoft = true;

    // Capture futility: measured twice and removed (see the capture-pruning site).

    // Continuation-history pruning of quiets (reference step 14), which this
    // engine only had inside the pruning ladder package. The bar is
    // HistoryPruneScale per ply of depth, in this engine's continuation
    // units (see the site for why it is measured, not scaled). Measured
    // 2026-09-20 over 89 middlegame positions at depth 11 (histstats prune
    // arm, 4.2M late quiets): 19% of the values are negative, and per ply
    // of depth p10 is -8, p5 is -21, p2 is -49, p1 is -69. 20 prunes the
    // worst 5%; 8 (p10) and 49 (p2) are the second and third shapes.
    public bool UseHistoryPrune = false;
    public int HistoryPruneScale = 20;

    // ---- Search sweep of 2026-09-21 (five region readers plus a verifier,
    //      against the reference on disk). Each finding is behind its own
    //      switch, off, because every one of them changes node counts. ----
    //
    // No HindsightReset and no LmrDeeperResearch. The reduction that reached
    // a node is read by the hindsight depth adjustment and is never cleared,
    // so the full-depth re-search after a reduced probe, the PV re-search and
    // the null-move verification read the probe's reduction again; the
    // reference zeroes the slot on child entry and right after the reduced
    // search. The deeper/shallower re-search (reference step 17, 53 and 8 in
    // its units, x0.48) is the other half of that configuration. Measured at
    // 100,000 fixed nodes and removed 2026-09-22: the deeper re-search alone
    // H0, -4.4 +/- 10.9 over 1,744 games; the reset alone -3.0 +/- 13.3 over
    // 1,073 (LLR -1.73); the two together, on the corrected improving flag,
    // -4.7 +/- 13.3 over 1,108 (LLR -2.12). This engine's +17.0 hindsight
    // rule was tuned on the stale slot, and reading the reduction again is
    // part of what it measures.
    // PruneLossGuard: the reference enters its shallow pruning only while the
    // node's best score is not already a loss (!is_loss(bestValue)). Without
    // it, once the first move comes back mated the remaining moves could be
    // pruned on the static eval and the node returned a mate its pruned moves
    // might have escaped. The same switch adds the reference's !is_loss(beta)
    // to the null-move entry.
    // PruneNpmGuard (the reference enters step 14 only with non-pawn material
    // for the side to move, so king-and-pawn positions search every move) was
    // measured inside two bundles on 2026-09-22 against v5.9.12: with it H0
    // -3.8 over 1,729, without it flat +1.7 over 1,211 - about five Elo lost
    // to it alone. Removed. The other three switches of the bundle, this one
    // included, are real defects whose fixes measured level (flat, +1.2 over
    // 1,213 as a bundle against v5.9.15): not H1, but not a bet either, since
    // each one corrects a case the unfixed code gets wrong.
    // ON since v5.9.18 by criterion, not by H1: the bundle also measured
    // -1.42% bench nodes on the shipping build (5,193,384 against 5,268,200
    // at depth 11, 60 positions) - cheaper, not costlier, for a flat Elo read.
    public bool UsePruneLossGuard = true;
    // LosingCaptureOrder: moving the quiet block in front of the losing
    // captures swapped two ranges of different length, which reverses or
    // rotates the captures; they are re-sorted afterwards.
    // ON since v5.9.18, with UsePruneLossGuard (see its comment).
    public bool UseLosingCaptureOrder = true;
    // SmallProbCutExact: the small ProbCut accepted only LowerBound entries;
    // the reference tests the lower-bound BIT, which an Exact entry carries.
    // ON since v5.9.18, with UsePruneLossGuard (see its comment).
    public bool UseSmallProbCutExact = true;
    // ImprovingAboveBeta: after the null move, a node whose corrected eval
    // already clears beta counts as improving (reference improving |=
    // staticEval >= beta) for ProbCut, LMP and LMR.
    // ON since v5.9.14 as one of three (TtNoPvCutoff, FutilityFailSoft,
    // ImprovingAboveBeta): each alone a slow positive that would not close,
    // together +11.8 +/- 9.4, LLR +3.00, H1 over 2,259 fixed-node games against
    // v5.9.12 (2026-09-22).
    public bool UseImprovingAboveBeta = true;
    // GoodCaptureSlack: in the staged main loop a capture is served with the
    // good ones when SEE >= -captureScore / 18 (reference movepick), not only
    // when SEE >= 0, so a defended BxN is no longer served after every quiet.
    // captureScore and SEE are both in this engine's material units, about
    // 0.4x the reference's, so the ratio carries over unchanged.
    // ON since v5.9.12: fixed-node SPRT at 100,000 nodes against v5.9.11,
    // +10.2 +/- 8.2, LLR +2.96, H1 over 3,043 games (2026-09-22).
    public bool UseGoodCaptureSlack = true;
    // QsEvasionPrune: removed, see the quiescence move loop.

    // ---- Re-investigation of the features discarded on 2026-09-20/21
    //      (seven investigators and a judge, every diagnosis re-verified
    //      against the code that was actually measured). ----
    //
    // No LmpCountAllMoves (the LMP count over every searched move, captures
    // included, as the reference's move count): measured 2026-09-08 at
    // 100,000 nodes, H0, -6.0 +/- 11.9 over 1,446 games. With LmpCountsPruned
    // below, both ways of counting more moves toward the same threshold lost;
    // the reference's full count is their union. Removed 2026-09-22.
    //
    // LmpCountsPruned (quiets pruned by history or SEE counted toward the LMP
    // budget, as the reference's moveCount counts every legal move) measured
    // 2026-09-22 against v5.9.12: H0, -17.4 +/- 16.9 over 680 games - counting
    // the SEE-pruned quiets fires LMP far earlier than the thresholds this
    // engine calibrated on searched quiets, and it changed the shipped
    // QuietSeePrune. Removed. What survives is the part HistoryPrune needs:
    // HistoryPruneCounts counts only the quiets HistoryPrune itself removes,
    // so that pruning stops being a swap (each pruned quiet let one more
    // later quiet through at an LMP-bound node) and becomes a saving.
    public bool UseHistoryPruneCounts = false;
    // ReducedFutility: removed, see the quiet futility site.
    // NmpEvalR: the null reduction grows with how far the refined eval sits
    // above beta, min((eval - beta) / 81, 3) extra plies (168 x0.48 per ply,
    // capped because verification only exists from depth 14). The measured
    // NmpGateDeepR licensed R = 7 + depth/3 on a set that RFP had already cut;
    // this form reads no cutNode and grows R only with the eval margin. It
    // does turn some shallow probes into quiescence calls (depth 5 from
    // beta + 81, depth 7-8 from beta + 243), as the reference's own R does;
    // the tactical check before measuring is WAC-300 against the base.
    // ON since v5.9.13: fixed-node SPRT at 100,000 nodes against v5.9.12,
    // +14.4 +/- 11.1, LLR +2.96, H1 over 1,492 games (2026-09-22).
    public bool UseNmpEvalR = true;
    // No NmpBelowBetaGate (null probes only where the refined eval is at
    // least beta - 25, the band below beta gated alone, so the tombstone's
    // claim that those probes pay was put to the test): -3.5 +/- 12.7 over
    // 1,217 games (LLR -2.02) against v5.9.15, removed 2026-09-22. The null
    // move entry gate is closed after three shapes (see the null-move site).
    // No TtCutoffNodeType (a shallow TT cutoff taken only when the node type
    // agrees with the bound's direction, the reference's cutNode test).
    // Measured twice at 100,000 fixed nodes and removed 2026-09-22: on the
    // old cutNode labels and at PV windows too, -2.0 +/- 13.4 over 1,206
    // games; on the corrected labels, depth <= 4 and non-PV only as the
    // reference keeps it, -6.6 +/- 14.7 over 923 (LLR -2.05). The cuts it
    // refuses are worth more here than the re-searches they would save.
    // TtCutoffHistory, re-measured scaled: a quiet ttMove that fails high on
    // a non-PV TT cutoff earns about 0.56x of a searched cutoff's depth-squared
    // bonus, capped at depth 6 as the reference caps min(112 * depth, 695).
    // The first form gave the full bonus with no cap and at PV windows too
    // (+3.4 over 1,215, flat); the second added the reference's malus to the
    // previous quiet move (-18.4 over 642, H0).
    // ON since v5.9.16: fixed-node SPRT at 100,000 nodes against v5.9.14,
    // +16.6 +/- 12.2, LLR +3.00, H1 over 1,300 games (2026-09-22).
    // OFF since v6.7.11: at the clock the bonus loses. Off against on at
    // 10+0.1, one thread, two swapped-order instances pooled, SPRT [0, 4]:
    // +4.3 +/- 3.4 over 13,197 games on the v6.7.8 tree (H1, LOS 99.3%) and,
    // run again on the v6.7.10 tree, +15.3 +/- 8.3 over 1,498 games (H1). The
    // fixed-node gain above, measured against v5.9.14, did not carry over to
    // today's tree at the clock; whether the bonus costs time or stopped
    // helping was not separated.
    public bool UseTtCutoffHistory = false;
    // No FailHighDamping. The reference pulls a non-decisive fail-high toward
    // beta before storing and returning it, (score * depth + beta) /
    // (depth + 1) in the main search and about halfway (441/583 at the
    // stand-pat, 462/562 at the end, in 1024ths) in quiescence; this engine
    // stores and returns the raw fail-soft maximum. Ported faithfully and
    // measured at 100,000 fixed nodes, removed 2026-09-22: the main search
    // alone flat, +1.2 +/- 9.7 over 2,017 games (LLR -1.53); with the
    // quiescence half -8.7 +/- 18.3 over 606 (LLR -1.56).
    // CutoffCountLmrAllNode: the reference's cutoff counter kept faithfully
    // (reset two plies down at every node, SearchRoot clears plies 1 and 2,
    // counted only on a real fail-high) and read by one small term, +0.5 ply
    // at expected all-nodes whose children cut off more than twice. The
    // measured Ref shape added up to +1.33 ply, ran on the wrong cutNode
    // labels, and never reset the slot the root's children read.
    public bool UseCutoffCountLmrAllNode = false;
    private readonly int[] _stackCutoff = new int[MaxPly + 3];
    private readonly int[] _stackDoubleExt = new int[MaxPly + 3];
    // PvWindowEarly: the PV/non-PV decision is taken from the window as the
    // node received it, before the upcoming-repetition raise or the
    // mate-distance clamp can narrow it (the reference's node type is a
    // template parameter nothing can change). Rare: measured flat, +4.9 +/-
    // 12.4 over 1,207 games against v5.9.15.
    // ON since v5.9.18 by criterion, not by H1: it corrects a real
    // classification bug (the unfixed code can mislabel the rare node whose
    // window narrows after entry) at a measured cost of 3 nodes on 5,268,200
    // (depth 11, 60 positions) - rounding, not a real change.
    public bool UsePvWindowEarly = true;
    // TtRule50Guard: no transposition cutoff at a fifty-move clock of 96 or
    // more (reference: rule50_count() < 96), where a score stored at a low
    // clock can end a node whose line is drawn by rule.
    public bool UseTtRule50Guard = false;
    // CorrectionGravity and CorrectionWeightCap were measured and removed on
    // 2026-09-22; the numbers are at CorrectionHistory.Update.
    // ProbCutAllowNull was measured and removed on 2026-09-22; the numbers
    // are at the ProbCut verification search.

    // Quiet checking moves at the FIRST quiescence ply (reference qsearch
    // generates checks at depth 0). This engine only ever had them inside the
    // NMP package, which was measured as a whole and lost; the checks alone
    // were never priced. Direct checks only, as the package generates them.
    // ON from v5.8.5 (+6.3 Elo +/- 6.5 over 4,993 FIXED-NODE games: the checks
    // find more per node), OFF from v6.7.8: at the clock they cost more nodes
    // than they repay, +6.8 Elo +/- 5.0 for OFF over 5,795 games at 10+0.1, one
    // thread (two swapped-order instances, SPRT [0, 4] H1, LOS 99.6%).
    public bool UseQsChecks = false;

    // The butterfly history is halved between searches. With pondering on,
    // a ponderhit relaunch is a second search for the same move, so the bot
    // halves its history TWICE per move where every fixed-node measurement
    // halved it once: the deployed regime is not the measured one. On, a
    // relaunch keeps the ponder's history whole. Clock games only, by
    // construction; a search without a ponder credit is untouched.
    public bool UseNoDecayOnRelaunch = false;

    // ---- Audit of 2026-10-04: reference ports, each measured at 100,000
    //      fixed nodes against the same build with it off. None passed, and
    //      all were removed. ----
    //
    // No AlphaRaiseReduction (reference step 19: at a PV node, once a move
    // has raised alpha without cutting, the rest searched three plies
    // shallower, depth 4 to 11): -23.1 +/- 19.2 over 558 games, H0.
    // No QuietSeeTight (the quiet SEE prune at -11 per depth^2, the
    // reference's width in pawns; see the QuietSeePrune site for the units):
    // 0.0 +/- 8.0 over 2,938 games, H0.
    // No TtPvFailLow (a fail-low stores its parent's PV mark, reference
    // ss->ttPv = ss->ttPv || (ss - 1)->ttPv): -5.7 +/- 11.7 over 1,402
    // games, H0.
    // No PostLmrContHist (a later quiet whose null-window probe beats alpha
    // earns one cutoff's worth of continuation history, reference step 17):
    // +2.6 +/- 7.0 over 4,000 games, LLR -1.90, undecided at the cap.
    // No QsMoveCountPrune (quiescence skips the captures after the second,
    // with recaptures and direct checks exempt from that cut and from the
    // futility prunes, reference qsearch step 6): -5.0 +/- 11.3 over 1,465
    // games, H0.
    // No HindsightBeforeTt (the hindsight depth rules applied before the TT
    // cutoff test, in the reference's order): -13.1 +/- 15.2 over 820 games,
    // H0.
    // No IirReference (IIR after the null move, from depth 6, PV and
    // expected cut nodes only): -1.7 +/- 9.3 over 2,311 games, H0. Not the
    // reference's whole condition: it also spares nodes on the previous
    // iteration's PV (followPV), a mark this engine lacks, so this does not
    // close that form.
    // No QsCheckSeePrune (quiescence quiet checks skipped when SEE loses
    // beyond QsSeeThreshold): -3.8 +/- 10.6 over 1,654 games, H0; measured
    // on a separate tree and never merged.
    // TtMoveOnKeep is recorded at TranspositionTable.Store.

    private readonly int[] _rootPrevScores = new int[1 << 16];
    private static int MoveKey(Move move) => ((int)move.Flag << 12) | (move.To << 6) | move.From;

    // ---- Lazy SMP worker diversification ----
    //
    // 0 is the main worker; helpers get 1, 2, 3... Until 2026-09-01 helpers
    // carried NO index, and the consequence was measured that day: every
    // worker searched the same root, with the same window, walking the same
    // depths in the same order. The only thing separating them was the luck
    // of transposition-table races.
    //
    // What that costs, time to depth 17 on one position, two machines:
    //
    //     hilos      Mac i5-8500B (ocioso)      Ryzen 2950X (con carga)
    //       1        2111 ms                    2751 ms
    //       2        1503 ms  (1.40x)           2164 ms  (1.27x)
    //       4        1271 ms  (1.66x)           1668 ms  (1.65x)
    //      6/8       1377 ms  (PEOR)            2025 ms  (PEOR)
    //
    // Identical shape on completely different hardware: a peak at four
    // threads and regression beyond. That is not a machine, it is duplicated
    // work - past four threads the extra workers add table traffic and no
    // information. It also explains why an eight-year-old Mac Mini with six
    // cores matches a sixteen-core Threadripper: neither uses more than about
    // four threads' worth.
    //
    // The fix is the standard one: each helper SKIPS a pattern of iteration
    // depths, so at any instant the workers sit at different depths and
    // genuinely explore different trees. Index 0 never skips, so the
    // single-threaded search stays byte-identical.
    public int WorkerIndex;

    // Skip pattern, indexed by (WorkerIndex - 1) % 20. A worker skips a depth
    // when ((depth + phase) / size) is odd, which staggers the workers across
    // depths instead of stacking them on the same one.
    private static readonly int[] SkipSize =
        [1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 3, 3, 4, 4, 4, 4, 4, 4, 4, 4];
    private static readonly int[] SkipPhase =
        [0, 1, 0, 1, 2, 3, 0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5, 6, 7];

    private bool SkipDepth(int depth)
    {
        if (!UseSmpDiversify || WorkerIndex <= 0)
            return false;
        int i = (WorkerIndex - 1) % SkipSize.Length;
        return ((depth + SkipPhase[i]) / SkipSize[i]) % 2 != 0;
    }

    // Diversify the helpers' iteration depths. No effect at one thread and no
    // effect on the main worker, so node counts stay identical off AND on.
    // On by default since v6.6.1: at five threads (the bot's count), 20+0.2,
    // +12.4 +/- 8.0 Elo over 1,790 games against off (SPRT [0, 5] H1).
    public bool UseSmpDiversify = true;

    // Aspiration: each consecutive root fail-high re-searches the root one ply
    // shallower than the iteration (the reference's failedHighCnt, never below
    // depth 1); a fail-low resets the count. A fail-high needs no precision,
    // only a new best move to widen around, so the cheaper search saves the
    // time the wider window then spends.
    // On by default since v6.7.2: 10+0.1, one thread, +17.4 +/- 8.9 Elo over
    // 1,998 games against off (SPRT [0, 4] H1, LOS 100.0%).
    public bool UseAspFailHighReduce = true;

    // Aspiration: a root fail-low sets beta = alpha for the re-search, so
    // the window is [score - window, alpha] instead of keeping the midpoint
    // of the failed window as the upper edge (the reference aspiration loop).
    // On by default since v6.7.4: 10+0.1, one thread, +28.0 +/- 11.7 Elo over
    // 1,304 games against off (SPRT [0, 4] H1, LOS 100.0%).
    public bool UseAspRecentreLow = true;

    // SingularDouble: a singular hit whose verification falls 36 under the
    // singular bound extends two plies at a non-PV node (the reference double
    // extension, capped by a per-path counter of at most 6). On by default
    // since v6.7.9: 10+0.1, one thread, +12.4 +/- 8.5 Elo over 2,518 games
    // against off (two swapped-order instances pooled, SPRT [0, 6] H1, LOS 99.8%).
    public bool UseSingularDouble = true;

    // QsFailHighBlend: a quiescence fail-high returns a blend toward beta,
    // (441 * v + 583 * beta) / 1024 at stand-pat and (462 * v + 562 * beta)
    // / 1024 at the end of the node (the reference). On by default since
    // v6.7.12: 10+0.1, one thread, +4.3 +/- 3.0 Elo over 13,252 games against
    // off (two swapped-order instances pooled, SPRT [0, 6] H1, LOS 100.0%).
    public bool UseQsFailHighBlend = true;

    // Second SMP diversification axis, gated separately so each pays its own
    // way: helpers aspire through progressively wider windows, so the pool
    // stops failing low and high in lockstep and disagrees earlier about
    // which root moves deserve a re-search. Worker 0 is untouched.
    public bool UseSmpAspDiversify = false;

    public bool UsePruningLadder { get; set; }

    // The futility rung alone, separable for the ablation the measurement
    // plan requires: it is the one rung with a history of hiding mates here.
    public bool UsePruningLadderFutility { get; set; } = true;
    private int _optimism;                       // for the root side to move
    private Color _rootSide;
    private int _rootAverageScore = ScoreNone;   // EWMA across iterations
    // EWMA of score*|score| across iterations, same 1/2 weight and the same
    // validity sentinel as the average above (both are set together).
    private long _rootMeanSquaredScore;

    // Cross-move state (persists between searches, cleared on new game):
    // the previous move's score/average score, the previous move's stability
    // factor and the last four iteration scores of the previous search.
    private int _bestPreviousScore = ScoreNone;
    private int _bestPreviousAverageScore = ScoreNone;
    private double _previousTimeReduction = 1.0;
    private readonly int[] _iterValue = new int[4];

    // Set when the hard deadline, the node cap or a cancellation fires. From
    // that point every node returns immediately and all partial scores are
    // discarded: only the last fully completed iteration is trusted.
    private bool _stopped;

    // Set when the SOFT budget expires at a root-move boundary. Unlike a hard
    // stop, everything searched so far in the iteration is fully valid - the
    // iteration just does not continue with the remaining root moves. Without
    // this cut, an iteration started 1 ms before the soft limit would run all
    // the way to the hard limit (4x soft), overspending on nearly every move
    // and flagging in long games.
    private bool _softStopped;

    // Standalone search: owns a fresh 64 MB transposition table (the historical
    // behaviour - one search, one table).
    public AlphaBetaSearch(IPositionEvaluator evaluator)
        : this(evaluator, new TranspositionTable(sizeMb: 64)) { }

    // Lazy SMP helper worker: shares the main worker's transposition table.
    // Everything else (history, killers, search stack, evaluator) stays
    // per-instance so the threads never write the same memory except the TT.
    public AlphaBetaSearch(IPositionEvaluator evaluator, TranspositionTable sharedTt)
    {
        _evaluator = evaluator;
        _incremental = evaluator as IIncrementalEvaluator;
        _tt = sharedTt;
    }

    // The transposition table, so a Lazy SMP coordinator can share this (main)
    // worker's table with the helper workers and age it exactly once per search.
    internal TranspositionTable Tt => _tt;

    // The active evaluator, so the coordinator can Clone() it for each helper.
    internal IPositionEvaluator Evaluator => _evaluator;

    // Ages the shared table one generation. Called ONCE by the coordinator
    // before launching the pool, so helpers run with newSearch:false and do not
    // each re-age the same shared table.
    internal void NewSearchTt() => _tt.NewSearch();

    // Reallocates the transposition table ("setoption name Hash value N").
    public void ResizeTT(int sizeMb, bool releaseOld = true) => _tt.Resize(sizeMb, releaseOld);

    // Swaps the evaluator (Classical <-> NNUE). Never call during a search.
    public void SetEvaluator(IPositionEvaluator evaluator)
    {
        _evaluator = evaluator;
        _incremental = evaluator as IIncrementalEvaluator;
        _tt.Clear(); // Cached scores from another evaluator are poison.
    }

    // Clears all inter-search state (TT, killers, history). Called on
    // "ucinewgame" / GUI new game.
    public void Reset()
    {
        _tt.Clear();
        _killers.Clear();
        _history.Clear();
        foreach (ContinuationHistory level in _contHist)
            level.Clear();
        _captureHistory.Clear();
        _corrections.Clear();
        Array.Clear(_counterMoves);
        _bestPreviousScore = ScoreNone;
        _bestPreviousAverageScore = ScoreNone;
        _previousTimeReduction = 1.0;
    }

    // newSearch: age the shared TT one generation at the start (true for a
    // standalone/main search). A Lazy SMP coordinator ages the shared table
    // once itself and passes false to every worker so it is not aged N times.
    //
    // The wrapper exists for ApplyClockLimits: it publishes "a search owns
    // this object" and, crucially, RETRACTS it on every exit path. Without the
    // finally a search that threw would leave the flag set and the next
    // ponderhit would install a clock on nothing.
    // 'excludedRootMoves' (default null, added 2026-09-18 for self-play root
    // diversity - see NoaChess.DataGen): when set, those moves are removed
    // from consideration BEFORE the search runs, so the result is the best
    // move among everything ELSE at the root. Every existing caller passes
    // null and gets byte-identical behaviour to before this parameter
    // existed - it is filtered in exactly one place, right after the root's
    // legal moves are generated, and nowhere else in the search reads it.
    public SearchResult FindBestMove(Board board, SearchLimits limits,
                                     CancellationToken cancellation = default,
                                     IProgress<SearchProgress>? progress = null,
                                     bool newSearch = true,
                                     MoveList? excludedRootMoves = null)
    {
        try
        {
            return FindBestMoveCore(board, limits, cancellation, progress, newSearch, excludedRootMoves);
        }
        finally
        {
            _searching = false;
        }
    }

    private SearchResult FindBestMoveCore(Board board, SearchLimits limits,
                                          CancellationToken cancellation,
                                          IProgress<SearchProgress>? progress,
                                          bool newSearch,
                                          MoveList? excludedRootMoves = null)
    {
        if (limits.MaxDepth < 1)
            throw new ArgumentOutOfRangeException(nameof(limits), "Minimum depth is 1.");

        _nodes = 0;
        TbHits = 0;
        bool defaultProfile = ReferenceEquals(Profile, Profiles.EngineProfile.Default);
        _aspWindow = defaultProfile ? SearchParams.AspWindow : Profile.AspirationWindow;
        _lmrMinMoves = defaultProfile ? SearchParams.LmrMinMoves : Profile.LmrMinMoves;
        _lmrMinDepth = Profile.LmrMinDepth;
        if (SearchStats)
            _stMain = _stQs = _stTtHit = _stTtCut = _stTtServed = _stNullTry = _stNullCut
                = _stCut = _stCutFirst = _stCutTt = _stFutility = _stLmp = _stSeePrune = _stLmr = _stLmrResearch
                = _stLoop = _stLmrReduced = _stIir = _stLmrTtPvCut
                = _stSgProbe = _stSgExt = _stSgMultiCut = _stSgNeg3 = _stSgNeg2 = 0;
        _rootInTb = false;
        _rootWdlOnlyWin = false;
        _rootLostInTb = false;
        _rootTbResolved = false;
        _stopped = false;
        _softStopped = false;
        _cancellation = cancellation;
        _hardTimeMs = limits.HardTimeMs;
        _maxTimeMs = limits.HardTimeMs; // tightened per-iteration under SMP (see below)
        _softTimeMs = limits.SoftTimeMs;
        _softDeadlineMs = limits.SoftTimeMs;
        _maxNodes = limits.MaxNodes;
        _elapsedOffsetMs = limits.ElapsedOffsetMs;
        _relaunch = limits.ElapsedOffsetMs > 0;
        _minEasyDepth = Math.Max(EasyMoveMinDepth, limits.MinEasyDepth);
        // A relaunch inherits the ponder's stability record (see the fields);
        // any other search starts with none, and the record is consumed so a
        // stale one can never serve a later relaunch.
        _carriedDepth = _relaunch ? _lastIterDepth : 0;
        _carriedEasy = _relaunch && PonderWasEasy(_lastIterDepth, _lastIterSettledBy, _lastIterScore, UseEasyMoveWinOnly);
        _carriedObvious = _relaunch && PonderWasObvious(_lastIterDepth, _lastIterSettledBy, _lastIterChanges, _lastIterShare);
        _lastIterDepth = 0;
        _lastIterSettledBy = 0;
        _lastIterChanges = 0;
        _lastIterShare = 0;
        _lastIterScore = 0;
        _convertedPonder = false;
        _timer.Restart();

        // Only now, with the budget fields holding THIS search's limits, may a
        // ponderhit convert us. Publishing it any earlier reopens the hole it
        // closes: a "go ponder" whose task has not started yet still carries
        // the PREVIOUS ponder's unlimited budget, so a conversion would appear
        // to succeed, be overwritten by the lines above, and leave a search
        // with no clock that nobody is waiting to stop. That is a frozen game.
        _searching = true;

        // Clock mode: a clock-derived budget (ClockManaged), or soft < hard;
        // "movetime" sets them equal and the budget must then be used in
        // full, not predictively. Soft < hard alone used to decide it, and a
        // clock budget clamped to soft == hard was read as a movetime.
        // The local serves the two entry-time decisions below; everything
        // inside the loop reads the field, which a ponderhit may flip.
        _clockMode = limits.IsClockMode;
        bool clockMode = _clockMode;

        // Terminal root: checkmate or stalemate on the board. There is nothing
        // to search and, crucially, nothing to return - the iterative-deepening
        // loop below would spin through every depth without ever producing a
        // best move, and the caller would wait forever for a "bestmove" that
        // never comes. Answer at once with the game-theoretic score and a null
        // move; the UCI layer turns that into "bestmove 0000".
        // (Measured 2026-07-19: v2.7.2 and every earlier release hang outright
        // on a stalemated position - a GUI sending one froze the engine.)
        MoveGenerator.GenerateLegalMoves(board, _rootMoves);
        if (_rootMoves.Count == 0)
            return new SearchResult(Move.None, board.IsInCheck() ? -MateScore : 0, 0);
        int legalRootMoveCount = _rootMoves.Count;

        // Root exclusion (see the parameter's own comment above FindBestMove):
        // applied here, once, on the freshly generated list - everything below
        // this point (forced-move shortcut, TB filtering, the iterative
        // search itself) only ever sees the already-filtered _rootMoves, same
        // as if the excluded moves were simply not legal. If exclusion leaves
        // nothing to search (the position's only legal move was excluded),
        // there is no alternative to report: return Move.None rather than
        // pretending one exists.
        if (excludedRootMoves is { Count: > 0 })
        {
            // MoveList has no RemoveAt; swap the match to the tail and
            // truncate, same pattern the picker uses elsewhere in this file.
            for (int i = 0; i < _rootMoves.Count; i++)
            {
                if (!excludedRootMoves.Contains(_rootMoves[i]))
                    continue;
                _rootMoves.Swap(i, _rootMoves.Count - 1);
                _rootMoves.Truncate(_rootMoves.Count - 1);
                i--; // the tail element just moved into slot i - recheck it
            }
            if (_rootMoves.Count == 0)
                return new SearchResult(Move.None, 0, 0);
        }

        // ---- Illegal root: the side NOT to move is in check ----
        // No game reaches this, but a GUI can set such a position up by hand
        // and press go. Searching it captures the enemy king within a ply, and
        // from there the board has no king for one side: KingSquare answers 64
        // and the first attack lookup reads past its table. The UCI layer turns
        // the resulting exception into "bestmove 0000", which a GUI reads as
        // "no move at all" (found 2026-09-06 by an audit probe, present in
        // every release). Answer with the capture instead: it is what the
        // search would return if it could finish, and it costs one attack test
        // per search - never per node.
        Color them = Board.OppositeColor(board.SideToMove);
        int theirKing = board.KingSquare(them);
        if (theirKing < 64 && board.IsSquareAttacked(theirKing, board.SideToMove))
        {
            for (int i = 0; i < _rootMoves.Count; i++)
                if (_rootMoves[i].To == theirKing)
                    return new SearchResult(_rootMoves[i], MateScore, 1);
            return new SearchResult(_rootMoves[0], 0, 1);
        }

        // ---- Syzygy root filtering ----
        // Knowing the position is won is not enough to WIN it: with no distance
        // to steer by the engine shuffles and draws by the fifty-move rule. DTZ
        // supplies that gradient. The root move list is therefore restricted to
        // the tablebase-optimal moves - win > draw > loss, and among wins the
        // shortest distance to the next irreversible move.
        //
        // Deliberately a FILTER and not an early return. Returning the verdict
        // straight away would replace "mate in 3" with a plain tablebase win in
        // the UCI output, undoing the mate reporting added in v2.7.1. Filtering
        // keeps the search running - so it still finds and announces the mate -
        // while making it structurally impossible to play a move that throws
        // the win away.
        if (Tablebases.Syzygy.Available
            && board.CastlingRights == CastlingRights.None
            && System.Numerics.BitOperations.PopCount(board.AllOccupancy)
               <= Math.Min(SyzygyProbeLimit, Tablebases.Syzygy.Cardinality))
        {
            FilterRootMovesShared(board);

            // A decisive tablebase root needs a fraction of the clock, not all
            // of it. Every surviving move is already game-theoretically optimal
            // (or within the slack band), so the search is only choosing among
            // moves that all win; it cannot find anything better than winning.
            // Measured 2026-08-04 at 60+1: K+Q vs K spent 3129 ms per move on a
            // position with four pieces on the board, which is most of the
            // budget for a move that was decided before the search began.
            // A warm table and four pieces reach a deep, stable answer in a
            // fraction of that.
            if (clockMode && _rootTbResolved)
            {
                _softTimeMs = Math.Min(_softTimeMs, TbResolvedBudgetMs);
                _hardTimeMs = Math.Min(_hardTimeMs, TbResolvedBudgetMs * 4);
                _maxTimeMs = _hardTimeMs;
                _softDeadlineMs = _softTimeMs;
            }

            // Defensive: a root filter must never leave nothing to search. An
            // empty root list makes every iteration fail low against a window
            // that widens to infinity and stays there, so the loop below never
            // ends and no bestmove is ever sent. Answer from the legal moves.
            if (_rootMoves.Count == 0)
            {
                MoveGenerator.GenerateLegalMoves(board, _rootMoves);
                if (excludedRootMoves is { Count: > 0 })
                {
                    for (int i = 0; i < _rootMoves.Count; i++)
                    {
                        if (!excludedRootMoves.Contains(_rootMoves[i]))
                            continue;
                        _rootMoves.Swap(i, _rootMoves.Count - 1);
                        _rootMoves.Truncate(_rootMoves.Count - 1);
                        i--;
                    }
                }
                if (_rootMoves.Count == 0)
                    return new SearchResult(Move.None, 0, 0);
                _incremental?.Reset(board);
                return StaticFallback(board, _rootMoves);
            }
        }

        // Forced move: with a single legal reply no amount of searching can
        // change the choice - answer instantly and bank the whole budget.
        // Only under a clock (analysis/movetime callers still want the eval).
        if (clockMode && legalRootMoveCount == 1)
            return new SearchResult(_rootMoves[0], 0, 0);

        // Killers are per-search (ply meanings change); history persists
        // between searches but decays so fresh information dominates. The TT
        // ages one generation: previous-search entries yield their cluster
        // slots gracefully as this search fills the table.
        _killers.Clear();
        if (!(UseNoDecayOnRelaunch && _relaunch))
            _history.Decay();
        if (newSearch)
            _tt.NewSearch();

        // Per-search NMP verification state and statScore stack (stale scores
        // from the previous search describe other positions).
        _nmpMinPly = 0;
        Array.Clear(_stackStatScore);
        // In the deterministic configuration no slot may carry a previous
        // search's move into this one: every read is then either preceded by
        // a write on the current path or sees the "no move" sentinel, so the
        // tree depends on the position alone. Gated on the option so the
        // shipped (measured) quiescence behaviour stays byte-identical.
        // (_stackEval is left as it is: every read of it is preceded by a
        // write on the current path, and SearchRoot writes its root slot to
        // NoEval every iteration.)
        if (UseQsStackMove)
        {
            Array.Fill(_stackPiece, -1);
            Array.Clear(_stackTo);
        }
        if (UseRootScoreOrdering)
            Array.Fill(_rootPrevScores, -Infinity);

        // Anchor the incremental evaluator's state (NNUE accumulators) at
        // the new root position.
        _incremental?.Reset(board);

        // Which repetition rule this search plays by (see UseRepetitionStrictWhenWorse).
        _strictRepetition = UseRepetitionAfterRoot;
        if (!_strictRepetition && UseRepetitionStrictWhenWorse)
        {
            if (UseRepetitionSearchHint && RepetitionHintScore != NoRepetitionHint
                && RepetitionHintScore <= -StrictRepetitionMargin)
                _strictRepetition = true;
            else if (!board.IsInCheck())
                _strictRepetition = _evaluator.Evaluate(board) <= -StrictRepetitionMargin;
        }

        SearchResult best = default;
        int previousScore = 0;
        // What the TIME MANAGER carries to the next move, which is not always
        // what the search returns. They diverge on exactly one case (a soft
        // stop inside a fail-low) and the scheduler wants the raw number there.
        int carryScore = ScoreNone;

        // Last move actually announced to the caller through 'progress', and the
        // depth it was announced at. Only COMPLETED iterations report, but an
        // interrupted iteration may still replace 'best' (see the stop handling
        // below), so without these the caller's last info line can describe a
        // different move from the one finally played. Measured over 221 bot
        // games: 2% of all moves were played with the previous depth's PV and
        // eval still standing as the last thing reported, which is exactly the
        // signal used to audit the engine from a PGN.
        Move lastReportedMove = Move.None;
        int lastReportedDepth = 0;

        // ---- Dynamic time management (per-search state) ----
        // Exponentially decayed count of root best-move changes: a search that
        // keeps flapping between root moves needs more time to settle.
        double totBestMoveChanges = 0;
        // Stability factor carried to the NEXT move via _previousTimeReduction.
        double timeReduction = 1.0;
        // The last completed-iteration best move and the depth where it last
        // changed ("stable for 10 iterations" halves the budget).
        Move lastBestMove = Move.None;
        int lastBestMoveDepth = 0;
        // Running average of the best score across iterations (weights recent
        // iterations 2:1), carried to the next move for the falling-eval term.
        int averageScore = ScoreNone;
        // Ring buffer index over the previous 4 iteration scores.
        int iterIdx = 0;
        // Consecutive iterations whose score stayed near the running average.
        int evalStability = 0;
        // Seed the iteration scores with the previous move's score so the
        // falling-eval factor reacts to drops ACROSS moves, not only within
        // this search. First move of the game: no history, seeded with 0 and
        // the sentinel keeps the factor neutral (see the fallingEval note
        // below).
        int seed = _bestPreviousScore == ScoreNone ? 0 : _bestPreviousScore;
        for (int i = 0; i < _iterValue.Length; i++)
            _iterValue[i] = seed;

        _bestMoveChangesTotal = 0; // monotonic; coordinator reads deltas of it

        // Cap the iteration depth at the search stack's own limit. Without it,
        // an unlimited search (ponder/infinite) in a position where every
        // iteration returns instantly from the transposition table - a
        // repetition dance with a warm TT - spins the loop through ever-higher
        // depths that can no longer search anything, burning a core for the
        // whole of the opponent's thinking time. Observed in a bot game: depths
        // 22->26 completed in 30 ms with the node count barely moving. Beyond
        // MaxPly the stack cannot go deeper anyway, so this only removes the
        // degenerate spin; no real search ever reaches it.
        int maxIterationDepth = Math.Min(limits.MaxDepth, MaxPly);
        _rootSide = board.SideToMove;
        _rootAverageScore = ScoreNone;
        _rootLostTb = false;
        _rootWonTb = false;
        _rootLostBadly = false;
        _rootDrawn = false;
        _optimism = 0;
        for (int depth = 1; depth <= maxIterationDepth; depth++)
        {
            CheckStop();
            if (_stopped)
                break;

            // Helper diversification: this worker sits out this depth so the
            // pool spreads across depths instead of repeating one another.
            if (SkipDepth(depth))
                continue;

            // Age out the best-move variability metric and restart the
            // per-iteration change counter (SearchRoot increments it).
            totBestMoveChanges /= 2;
            _bestMoveChanges = 0;

            // Aspiration window around the previous iteration's score (only
            // once there is a reasonably stable score to aspire around).
            // On a fail the window is re-centered on the failing score and
            // DOUBLED, instead of jumping straight to a full-width re-search:
            // most fails land just outside the window, so the progressive
            // widening usually resolves them in one cheap retry.
            // The fixed profile window won the final v2.8.2 SPRT. Adaptive
            // narrowing increased re-search cost at short time controls.
            int window = _aspWindow;
            int alpha = depth >= 3 ? previousScore - window : -Infinity;
            int beta = depth >= 3 ? previousScore + window : Infinity;

            // The reference's dynamic initial window: delta grows with the
            // volatility of the root score (EWMA of score*|score|) and the
            // window centers on the EWMA score rather than the last one.
            // Base 5 raw; the divisor is the reference's 10193 calibrated to
            // our centipawn scale (theirs is ~3.3x larger per pawn, and the
            // term is quadratic in the score). Their per-thread aspiration
            // diversification now HAS a live path here: helpers carry a
            // WorkerIndex (SmpDiversify staggers them across depths), so
            // widening the window by worker index is the next candidate if
            // depth skipping is not enough. An earlier version of this
            // comment excused the gap with "the SPRT runs single-threaded
            // anyway" - which is precisely how a helper pool that duplicated
            // the main worker went unnoticed for months. Anything that only
            // exists with threads gets measured with threads. Widening below
            // is untouched: that part of our loop won its own SPRT long ago.
            if (UseDynamicAspiration && depth >= 3 && _rootAverageScore != ScoreNone)
            {
                window = (int)Math.Min(5 + Math.Abs(_rootMeanSquaredScore) / 3000,
                                       Infinity);
                alpha = Math.Max(_rootAverageScore - window, -Infinity);
                beta = Math.Min(_rootAverageScore + window, Infinity);
            }

            // Helper aspiration diversification, at the REFERENCE's scale: its
            // per-thread term is delta += threadIdx % 8, i.e. nought to seven
            // RAW units of gentle decorrelation, not a rework of the window
            // (a first cut here widened by a quarter per index and that is a
            // cannon where the reference uses a pin). Their raw unit is ~2x
            // our centipawn, so halve it. Applied to the bounds so it composes
            // with either window mode above; worker 0 never enters, which
            // keeps the single-threaded search byte-identical.
            if (UseSmpAspDiversify && WorkerIndex > 0 && depth >= 3)
            {
                int extra = (WorkerIndex % 8 + 1) / 2;
                alpha = Math.Max(alpha - extra, -Infinity);
                beta = Math.Min(beta + extra, Infinity);
            }

            // Optimism follows the same guard as the aspiration window: it
            // exists only once there is a stable average to derive it from.
            // The reference updates its average with an adaptive weight built
            // on the mean squared score; a fixed half-half average is used
            // here (the midpoint of the reference's clamp range) because the
            // adaptive machinery is a refinement of a signal this engine has
            // never measured at all - measure the signal first.
            _optimism = UseOptimism && depth >= 3 && _rootAverageScore != ScoreNone
                ? 114 * _rootAverageScore / (Math.Abs(_rootAverageScore) + 85)
                : 0;

            int score;
            Move bestMove;
            // Whether the window was still failing LOW when the loop ended.
            // Recorded before alpha is widened below, which would erase it.
            bool failedLow = false;
            int failedHighCnt = 0;
            while (true)
            {
                int searchDepth = UseAspFailHighReduce ? Math.Max(1, depth - failedHighCnt) : depth;
                score = SearchRoot(board, searchDepth, alpha, beta, out bestMove);
                failedLow = score <= alpha;
                if (_stopped || _softStopped || (score > alpha && score < beta))
                    break;

                if (score <= alpha)
                {
                    // Keep the upper edge near the failed window instead of
                    // carrying a needlessly high beta into the re-search.
                    beta = UseAspRecentreLow ? alpha : alpha + (beta - alpha) / 2;
                    alpha = Math.Max(score - window, -Infinity);
                    failedHighCnt = 0;
                }
                else
                {
                    beta = Math.Min(score + window, Infinity);
                    failedHighCnt++;
                }

                // Doubling at a growth of 128 (130 by default); always at least
                // one wider, so no growth setting can retry the same window.
                window = Math.Max(window + 1, window * SearchParams.AspGrowth / 64);
                if (window > 1000) // Give up widening: full window.
                {
                    alpha = -Infinity;
                    beta = Infinity;
                }
            }

            if (_stopped || _softStopped)
            {
                // Interrupted mid-iteration. A SOFT stop lands on a root-move
                // boundary, so every move searched so far (the previous best
                // first, thanks to TT ordering) is complete and the partial
                // result is reliable - use it. A HARD stop aborts mid-node:
                // the interrupted Negamax returns 0, so if it hit during the
                // first root move, SearchRoot reports that move with score 0.
                // Trusting that 0 silently zeroed the returned score of ~half
                // of all node-limited searches (harmless to game play, which
                // reports its score from completed-iteration progress and plays
                // the same TT-first move - but it wrecked datagen labels, which
                // take the returned score). On a hard stop keep the last
                // completed iteration's result; fall back to the partial only
                // when no iteration has finished yet.
                // depth - 1: this iteration did NOT complete, so the deepest
                // fully searched one is the previous. Claiming `depth` here
                // would let a partial result outvote a complete one.
                //
                // A soft stop that lands while the window is still FAILING LOW
                // is the one case where the partial result must be thrown away.
                // Nothing was proved there: every root move came back at or
                // below alpha, so the score is an upper bound the search never
                // resolved, typically hundreds of centipawns below the last
                // completed iteration. That number then leaves by two doors -
                // it is what "info score" prints, and it is what the Lazy SMP
                // vote weighs this worker by, since the weight is the score
                // itself. A worker stopped inside a fail-low was handing the
                // vote a figure its own next re-search would have refuted.
                // The last COMPLETED iteration is the deepest thing actually
                // proved, so that is what survives; the partial is used only
                // when no iteration has finished at all and it is all there is.
                //
                // THERE IS A THIRD DOOR, and withholding the score from it was
                // a regression. `_bestPreviousScore` seeds the next move's
                // falling-eval term, so a fail-low is also how the scheduler
                // learns the position is coming apart and buys time for it.
                // Suppressing that fed a tuned time manager an input it had
                // never been tuned against, on the moves that need the time
                // most. `carryScore` therefore keeps the old value exactly:
                // the vote and the report get the proved score, the scheduler
                // still sees the drop, and at one thread - where there is no
                // vote at all - the whole change is once again a no-op.
                // Root safety net, from the 2026-09-01 audit. A partial
                // iteration must not replace a COMPLETED one in two cases the
                // fail-low guard below does not catch:
                //
                //   - it comes back LOSING while the completed answer was not.
                //     A cut-off iteration has searched some root moves and not
                //     others, so a loss it reports is a statement about the
                //     moves it happened to reach, not about the position.
                //   - it FORGOT a mate the completed answer had already proved.
                //     Losing a proven mate to the clock is pure loss: the
                //     completed line is still there and still mates.
                //
                // Our existing guard only rejects a partial result that failed
                // low, which covers neither of these on its own.
                bool rejectByNet = UseRootSafetyNet
                    && best.BestMove != Move.None
                    && ((score <= -MateBound && best.Score > -MateBound)
                        || (best.Score >= MateBound && score < best.Score));

                if (rejectByNet && TimeDebug)
                    Console.Out.WriteLine(
                        $"info string TM d={depth} reason=root-safety-net"
                      + $" partial={score} kept={best.Score} move={best.BestMove}");

                if (bestMove != Move.None && !rejectByNet
                    && (_softStopped || best.BestMove == Move.None))
                {
                    carryScore = score;
                    if (best.BestMove == Move.None || !failedLow)
                        best = new SearchResult(bestMove, score, _nodes, depth - 1);
                }
                break;
            }

            best = new SearchResult(bestMove, score, _nodes, depth);
            carryScore = score;
            previousScore = score;
            // TbResistance: a completed iteration concluding in the loss band
            // switches the NEXT iteration's root into resistance mode.
            _rootLostTb = UseTbResistance && score <= -TbScoreBound && score > -MateBound;
            // TbWinTieBreak: the mirror for a root proved tablebase-won.
            _rootWonTb = UseTbWinTieBreak && score >= TbScoreBound && score < MateBound;
            // Plain "losing badly", strictly above the tablebase band so the two
            // modes never fight over the same iteration.
            _rootLostBadly = UseLostResistance && score <= -LostResistanceBound
                             && score > -TbScoreBound;
            // A completed iteration that ended in a dead draw switches the next
            // one into tie-break mode (see UseDrawTieBreak).
            _rootDrawn = UseDrawTieBreak && score == 0;
            if (_rootAverageScore == ScoreNone)
            {
                _rootAverageScore = score;
                _rootMeanSquaredScore = (long)score * Math.Abs(score);
            }
            else
            {
                _rootAverageScore = (score + _rootAverageScore) / 2;
                _rootMeanSquaredScore =
                    ((long)score * Math.Abs(score) + _rootMeanSquaredScore) / 2;
            }
            progress?.Report(new SearchProgress(depth, score, _nodes, bestMove,
                                                ExtractPv(board, bestMove, depth)));
            if (SearchStats)
                Console.Out.WriteLine(
                    $"info string stats d={depth} main={_stMain} qs={_stQs}"
                  + $" qsShare={(double)_stQs / Math.Max(1, _stMain + _stQs):F3}"
                  + $" ttHit={(double)_stTtHit / Math.Max(1, _stMain):F3}"
                  + $" ttCut={(double)_stTtCut / Math.Max(1, _stMain):F3}"
                  + $" loop={_stLoop} ttMoveServedAtLoop={(double)_stTtServed / Math.Max(1, _stLoop):F3} iir={_stIir}"
                  + $" nullTry={_stNullTry} nullCut={(double)_stNullCut / Math.Max(1, _stNullTry):F3}"
                  + $" cuts={_stCut} firstMoveCut={(double)_stCutFirst / Math.Max(1, _stCut):F3}"
                  + $" ttMoveCut={(double)_stCutTt / Math.Max(1, _stCut):F3}"
                  + $" lmr={_stLmr} lmrReduced={_stLmrReduced} lmrResearch={(double)_stLmrResearch / Math.Max(1, _stLmrReduced):F3}"
                  + $" lmrTtPvCut={_stLmrTtPvCut} lmrTtPvCutShare={(double)_stLmrTtPvCut / Math.Max(1, _stLmr):F4}"
                  + $" futility={_stFutility} lmp={_stLmp} seePrune={_stSeePrune}"
                  + $" singular={_stSgProbe} ext={_stSgExt} multiCut={_stSgMultiCut} neg3={_stSgNeg3} neg2={_stSgNeg2}");
            lastReportedMove = bestMove;
            lastReportedDepth = depth;

            // Never stop deepening on a mate score. When MATED, deeper
            // iterations find longer defenses or refute the mate entirely
            // (stopping here made the engine walk into the SHORTEST mate:
            // it played the first shallow defense instead of, e.g., trading
            // into a mated-in-8 rook ending it could only see at d16+).
            // When MATING, deeper iterations find shorter mates. The
            // reference engine never breaks on mate scores either; the
            // clock is what ends the search.

            // ---- Dynamic per-iteration budget (clock mode only) ----
            if (bestMove != lastBestMove)
            {
                lastBestMove = bestMove;
                lastBestMoveDepth = depth;
            }
            // Sum this worker's changes plus every helper's (peer func); the
            // instability factor below divides the total by the thread count to
            // get the per-thread average, matching the reference. Single-thread:
            // PeerBestMoveChanges is null and SearchThreadCount is 1 -> unchanged.
            totBestMoveChanges += _bestMoveChanges + (PeerBestMoveChanges?.Invoke() ?? 0);

            // A decayed COUNT of best-move changes cannot be negative, and the
            // budget below multiplies by it. Restoring the invariant here means
            // no ordering mistake in the peer delta can ever again produce a
            // negative instability factor and hence a negative time budget - a
            // deadline already expired at elapsed 0, which ends the search after
            // one iteration. Inert on the single-thread path, where the sum is
            // of non-negative per-iteration counts.
            if (totBestMoveChanges < 0)
                totBestMoveChanges = 0;
            // The record a ponderhit relaunch of this worker will inherit
            // (see _carriedDepth): kept for every search so it is the ponder's
            // last completed iteration when the relaunch comes.
            _lastIterDepth = depth;
            _lastIterSettledBy = lastBestMoveDepth;
            _lastIterChanges = totBestMoveChanges;
            _lastIterShare = BestMoveNodeShare;
            _lastIterScore = score;
            averageScore = averageScore == ScoreNone ? score : (2 * score + averageScore) / 3;

            // Eval stability: consecutive iterations whose score sits close to
            // the running average. This is a DIFFERENT signal from best-move
            // stability, and the audited engines all carry both: a move can
            // hold for fifteen iterations while the score swings 80 cp, and
            // that position deserves time even though the choice looks settled.
            //
            // Compared against the AVERAGE, not the previous iteration, which
            // is what the reference does and what the measurement says matters:
            // against the previous score our counter averages 1.34 and the
            // factor spans only 9%, against the average it averages 5.72 and
            // uses its range. Margin 12 sits just above our measured median
            // iteration-to-iteration movement of 10.
            if (Math.Abs(score - averageScore) < EvalStabilityMargin)
                evalStability++;
            else
                evalStability = 0;

            if (_clockMode)
            {
                // Proven-short-mate stop: a mate in <= 3 for us cannot get
                // shorter and a mate-in-2 loss has no longer defense, so the
                // remaining budget buys nothing. Depth-gate-free (unlike
                // easy-move), so a mate-in-1 seen at depth 1-2 plays at once
                // instead of coasting to depth 12. Excludes TB win/loss scores
                // (those sit in a band below MateScore, well under this bound).
                if (EnableProvenMateStop
                    && (score >= MateScore - MateStopGivePlies
                        || score <= -MateScore + MateStopGetPlies))
                {
                    // This path exits before the regular per-iteration debug
                    // print below ever runs, so a mate-stopped move would
                    // otherwise vanish from the NOA_TM_DEBUG trace entirely -
                    // indistinguishable from a move that simply used almost no
                    // time for some other reason. Own line, reason=mate-stop.
                    if (TimeDebug)
                        Console.Out.WriteLine(
                            $"info string TM d={depth} score={score} reason=mate-stop"
                          + $" elapsed={ElapsedMs} softDl={_softDeadlineMs}"
                          + $" maxT={_maxTimeMs} hardT={_hardTimeMs}");
                    break;
                }

                // Falling eval: when the score is dropping against the
                // previous move's average and the recent iterations, think
                // longer (the position is deteriorating and the move matters);
                // rising scores stop sooner. Constants are the reference
                // engine's with score differences rescaled to NoaChess
                // centipawns (x2.083: its internal pawn ~ 208, so a reference
                // coefficient c applies here as c * 2.083). The offset and the
                // divisor are dimensionless and stay raw.
                //
                // The previous port carried an older revision's tune (71 /
                // 25.0 / 12.5 over 656.7, clamped to [0.5, 1.5]). That clamp
                // was where the factor actually lived rather than a safety
                // rail: measured at 3+0 AND again at 180+2 in the bot's own
                // configuration, 62% of moves sat pinned at the 0.5 floor and
                // 34% at the 1.5 cap - 96% of the time this picked one of two
                // constants instead of modulating, and both sat below the
                // reference's own bounds. Combined with the reduction factor
                // it is what turns a 4052 ms budget into a 3015 ms spend.
                //
                // First move of the game: no cross-move history to compare
                // against, so use the neutral factor. (The reference maxes it
                // at 1.728 here; combined with the early-depth reduction factor
                // ~1.7 that tripled the first-move budget - visible clock
                // burn at short TC with no upside on an empty TT.)
                double fallingEval = _bestPreviousAverageScore == ScoreNone
                    ? 1.0
                    : Math.Clamp((11.48 + 4.79 * (_bestPreviousAverageScore - score)
                                        + 2.29 * (_iterValue[iterIdx] - score)) / 100.0,
                                 0.576, 1.728);

                // Stability: the longer the best move has held, the less time
                // the position needs; the factor also carries over to the next
                // move via previousTimeReduction.
                //
                // This used to be a cliff at exactly 10 iterations (1.37 above,
                // 0.65 below), which made a move stable for 9 iterations
                // indistinguishable from one that had just changed, and one
                // stable for 10 indistinguishable from one stable for 30. In
                // the same measurements the resulting 'reduction' collapsed
                // onto a single value on 85-90% of moves. The reference ramps
                // it linearly over the stability age instead, which is what the
                // two endpoints below encode; the clamp flattens it outside
                // roughly [5, 17] iterations of age.
                double stableAge = depth - lastBestMoveDepth;
                timeReduction = Math.Clamp(
                    0.639 + (1.712 - 0.639) * (stableAge - 4.96) / (18.79 - 4.96),
                    0.629, 1.544);
                double reduction = (1.468 + _previousTimeReduction) / (2.284 * timeReduction);

                // Instability: each root best-move change (decayed per
                // iteration) extends the budget. Neutral on the first move of
                // the game: on an empty TT the root flaps between near-equal
                // openings, and that flapping carries no urgency signal -
                // extending for it just burns the clock before the game starts.
                //
                // The base is 1.077, not 1.0: the reference spends slightly
                // over the nominal budget even on a perfectly stable root, and
                // 93% of measured moves saw no root change at all, so that
                // 7.7% applies to nearly every move of a game.
                double bestMoveInstability = _bestPreviousAverageScore == ScoreNone
                    ? 1.0
                    : 1.077 + 2.229 * totBestMoveChanges / SearchThreadCount;

                double totalTime = _softTimeMs * fallingEval * reduction * bestMoveInstability;

                // Node share as a CONTINUOUS factor, not a switch.
                //
                // BestMoveNodeShare has been computed all along and thrown away
                // on 91% of iterations: the easy/obvious-move rules are the only
                // consumers and they need >= 0.90, which fires on 46 of 531
                // measured iterations. The three engines audited on 2026-09-01
                // all use this same quantity as a continuous multiplier on EVERY
                // move instead - a tree concentrated on one move has already
                // decided, whatever the score says.
                //
                // It is the same shape of mistake as the old timeReduction
                // cliff, fixed in 4.4.0 for exactly this reason.
                //
                // The constants are OURS, not theirs. The reference slope is
                // normalized and re-centred on our own measured median share
                // (0.541 over 531 iterations at 60+1; p10 0.165, p90 0.890) so
                // the AVERAGE budget is unchanged and the SPRT measures the
                // steering rather than "more time". The clamp is deliberately
                // narrower than the reference's, which would swing 0.31x-1.82x:
                // this factor multiplies three others that already swing 5x
                // between them.
                if (UseNodeTimeFactor)
                    totalTime *= Math.Clamp(1.822 - 1.520 * BestMoveNodeShare, 0.65, 1.35);

                // Same discipline as the node factor: the reference slope is
                // kept, the BASE is solved by bisection so the mean factor over
                // our own measured counter distribution is exactly 1.000. The
                // lower clamp truncates the tail and biases the mean upward, so
                // the base cannot simply be derived - it has to be searched.
                if (UseEvalStabilityTime)
                    totalTime *= Math.Clamp(1.1735 - 0.0416 * evalStability, 0.86, 1.30);

                // A converted search has already been paid for on the
                // opponent's clock, so the marginal value of more of OUR clock
                // is lower than on a fresh move. Capping it here is what the
                // relaunch used to do by accident; see ConvertedBudgetShare.
                if (_convertedPonder)
                    totalTime = Math.Min(totalTime,
                        _convertedAtMs + _softTimeMs * ConvertedBudgetShare);

                // Multi-thread safety cap on the soft deadline. Under the
                // shared-TT races the dynamic factors (falling-eval, reduction,
                // instability) can inflate at once and spike the budget toward
                // the hard maximum on a trivial move.
                //
                // This used to clamp at the optimum itself, which made the whole
                // scheduler one-sided: every reduction applied in full while
                // every extension was thrown away, because the bot always runs
                // with more than one thread. The engine could only ever think
                // LESS than the target, never more, so a falling eval or a
                // flapping best move - the two signals that say "this position
                // is dangerous, look harder" - did nothing at all. Measured
                // 2026-08-02 over 49 games on the Mac: it finished with 73% to
                // 98% of the clock unused depending on the time control, and
                // zero losses on time.
                //
                // Bound the extension at twice the optimum instead. The spike is
                // still contained (the hard maximum sits at 4x to 7x, and the
                // mid-iteration _maxTimeMs guard below is the real brake), but
                // the position-danger signals can once again buy thinking time.
                if (SearchThreadCount > 1 && totalTime > _softTimeMs * SmpExtensionCap)
                    totalTime = _softTimeMs * SmpExtensionCap;

                // Easy move: a decisively winning/losing score (including a
                // found mate/tablebase result, whose magnitude is far above the
                // margin) that has not changed the best move for several
                // iterations will not change. Play it on a fraction of the
                // budget and bank the clock rather than spend the full optimum
                // on an obvious move. Only after a trustworthy depth.
                //
                // MEASURED IN PRODUCTION, 2026-09-04: the rule is symmetric in
                // the score, and being decisively LOST is not a reason to stop
                // thinking. Three games the same day, one per time control:
                // rapid BSmM1FxX (600+1) spent a median 0 s at depth 15 on the
                // 26 moves scored past -7, against 6 s at depth 23 on the rest,
                // and shuffled a knight until it hung it; 60+2 QRnmayrV gave
                // away four pawns the same way; 180+2 VRnJEzKA answered in 53 ms
                // with 48 s on the clock and dropped a rook (-10.7 by arbiter).
                // Banking the clock is right when WINNING - the conversion is
                // easy and the saved time is worth something later. When
                // losing, the saved time is worth nothing (there is no later)
                // and the cheap moves throw away the defence that might still
                // hold. EasyMoveWinOnly restricts the cut to winning scores.
                bool decisive = UseEasyMoveWinOnly
                    ? score >= EasyMoveMargin
                    : Math.Abs(score) >= EasyMoveMargin;
                // And the other half of the same rule: a WON position is not a
                // reason to hurry either when the fifty-move counter is the
                // real opponent. Of the 13 conversion failures audited on
                // 2026-09-03 (draws the bot entered with its own evaluation at
                // +1.5 or better), TEN were fifty-move draws in endings the
                // engine kept calling +2 to +6 while playing them at a median
                // depth of 13 - the cut fires at +7 and the arbiter scored
                // those same positions 0.00, so the search never got the time
                // to find out the win was not there, or to find it when it
                // was. Above this counter the cut is suspended and the normal
                // budget applies; below it nothing changes, so the clock
                // banking that the rule exists for is untouched.
                bool fiftyPressure = UseEasyMoveFiftyGuard
                    && board.HalfmoveClock >= EasyMoveFiftyGuardClock;
                // On a relaunch the stability below is a table replay (see
                // _carriedDepth): the cut needs the ponder's own verdict, or
                // the same stability distance past the pondered depth.
                bool easyMoveEligible = depth >= _minEasyDepth
                    && decisive
                    && !fiftyPressure
                    && lastBestMoveDepth + EasyMoveStableDepth <= depth
                    && (!_relaunch || _softTimeMs <= SlowTcDampFloorMs || _carriedEasy
                        || depth >= _carriedDepth + EasyMoveStableDepth);
                if (easyMoveEligible)
                    totalTime = Math.Min(totalTime, _softTimeMs * SlowTcDamp(EasyMoveFraction));

                // Obvious move: the score says nothing, but twelve iterations
                // have agreed on the same move and not one worker has changed
                // its mind all search. Deeper iterations are buying a decision
                // that was made at depth one. See the constants above for the
                // game this came from.
                bool obviousMoveEligible = !easyMoveEligible
                    && depth >= _minEasyDepth
                    && lastBestMoveDepth <= ObviousMoveSettledBy
                    && lastBestMoveDepth + ObviousMoveStableDepth <= depth
                    && totBestMoveChanges <= ObviousMoveMaxChanges
                    && BestMoveNodeShare >= ObviousMoveNodeShare
                    && (!_relaunch || _softTimeMs <= SlowTcDampFloorMs || _carriedObvious
                        || depth >= _carriedDepth + ObviousMoveStableDepth);
                if (obviousMoveEligible)
                {
                    double share = BestMoveNodeShare >= ObviousMoveUnanimousShare
                        ? EasyMoveFraction
                        : ObviousMoveFraction;
                    totalTime = Math.Min(totalTime, _softTimeMs * SlowTcDamp(share));
                }

                // Diagnostic for the time manager, off unless NOA_TM_DEBUG=1.
                // Prints the target, every factor applied to it, the score and
                // what has actually been spent, so a disagreement between the
                // arithmetic and the behaviour is visible instead of guessed
                // at. 'reason' distinguishes the two named early-exit paths
                // (mate-stop has its own line above, since it breaks before
                // reaching here) from a move that just naturally settled under
                // budget for some OTHER reason - a TT-saturated, heavily
                // repeated self-play position resolving in a couple of cheap
                // iterations, for instance - which this alone cannot name, but
                // ruling out the two known causes narrows it down by elimination.
                // Ponderhit WINDOW (see UsePonderMinThink): a relaunch gets a
                // bounded amount of FRESH thinking, [min, max] x optimum on top
                // of the pondered credit, whatever the shortcuts or the dynamic
                // factors say. A floor alone was measured and rejected the same
                // day it was written: once it kept the search alive past the
                // obvious-move cut, the instability factors took over and the
                // relaunch spent like a fresh move (7-9 s single moves at 60+1,
                // three time forfeits in the first 27 games with ponder on both
                // sides). The cap is what keeps bullet's clock profile; the
                // floor is what stops the 1 ms answers at longer controls.
                bool ponderWindow = false;
                if (UsePonderMinThink && _relaunch && !easyMoveEligible)
                {
                    double lo = _elapsedOffsetMs + _softTimeMs * RelaunchMinShare;
                    double hi = _elapsedOffsetMs + _softTimeMs * RelaunchMaxShare;
                    double clamped = Math.Clamp(totalTime, lo, hi);
                    ponderWindow = clamped != totalTime;
                    totalTime = Math.Min(clamped, _hardTimeMs);
                }

                string reason = easyMoveEligible ? "easy-move"
                              : ponderWindow ? "ponder-window"
                              : obviousMoveEligible ? "obvious-move"
                              : "budget";
                if (TimeDebug)
                    Console.Out.WriteLine(
                        $"info string TM d={depth} score={score} reason={reason}"
                      + $" soft={_softTimeMs} fe={fallingEval:F3}"
                      + $" red={reduction:F3} inst={bestMoveInstability:F3}"
                      + $" share={BestMoveNodeShare:F3}"
                      + $" total={totalTime:F0} elapsed={ElapsedMs}"
                      + $" softDl={_softDeadlineMs} maxT={_maxTimeMs} hardT={_hardTimeMs}");

                // Stop if past the modulated budget; otherwise it becomes the
                // deadline the next iteration's root-boundary checks use.
                if (ElapsedMs > totalTime)
                    break;
                _softDeadlineMs = (long)totalTime;

                // Mid-iteration overshoot guard. The root-boundary soft-stop
                // (SearchRoot) only fires BETWEEN root moves, so a single deep
                // root move begun near the budget edge can run for many seconds
                // to the loose hard maximum before the next check - a won
                // position reaches high depth almost instantly, so this burned
                // 8.5 s at 5+5 on an obvious recapture whose mate was already
                // seen (and 22-37 s on a ponderhit at 30 threads). Tighten the
                // NODE-level deadline to a small multiple of the (dynamic) soft
                // budget: CheckStop then aborts the runaway move mid-iteration
                // and the hard-stop keeps the last completed iteration's move.
                // Never above the hard maximum; applies to single-thread and SMP.
                // Fixed-depth/analysis is unaffected (this whole block is clock
                // mode only), so those node counts stay byte-identical.
                double overshoot = _convertedPonder ? ConvertedOvershootFactor
                                                    : OvershootFactor;
                if (UseSmpOvershootTaper && !_convertedPonder && SearchThreadCount > 1)
                    overshoot = Math.Max(OvershootFloor,
                        OvershootFactor - OvershootTaperPerDoubling
                                          * Math.Log2(SearchThreadCount));
                _maxTimeMs = Math.Min(_hardTimeMs, (long)(totalTime * overshoot));
            }

            _iterValue[iterIdx] = score;
            iterIdx = (iterIdx + 1) & 3;
        }

        // Carry the scheduler state to the next move of the game.
        if (_clockMode)
        {
            _previousTimeReduction = timeReduction;
            if (best.BestMove != Move.None)
            {
                // carryScore, not best.Score: see the fail-low note in the
                // iteration loop. These two feed the falling-eval term and must
                // keep seeing the drop the returned result no longer carries.
                int carried = carryScore == ScoreNone ? best.Score : carryScore;
                _bestPreviousScore = carried;
                _bestPreviousAverageScore = averageScore == ScoreNone ? carried : averageScore;
            }
        }

        // Extreme fallback (e.g. cancelled before depth 1 finished - a cold
        // process under a tiny first-move budget): never return "no move" while
        // legal moves exist. Instead of the FIRST generated move (move ordering
        // makes that a rook-pawn push, which looks absurd), pick the move with
        // the best static eval - a one-ply search that costs one eval per legal
        // move and guarantees a sane reply even when the real search never ran.
        if (best.BestMove == Move.None && _rootMoves.Count > 0)
            best = StaticFallback(board, _rootMoves);

        // Announce the move actually being returned whenever it is not the one
        // the last completed iteration reported. An interrupted iteration and
        // the static fallback above both replace 'best' without going through
        // the per-iteration report, which left the caller holding a PV and an
        // evaluation belonging to a DIFFERENT move - the annotated PGN then
        // shows a variation that does not start with the move played, and the
        // recorded eval belongs to the discarded line. Purely a reporting fix:
        // the search itself is untouched, and callers that pass no progress
        // sink (datagen, tests, fixed-depth) are byte-identical.
        if (progress is not null && best.BestMove != Move.None
            && best.BestMove != lastReportedMove)
        {
            int reportDepth = Math.Max(1, lastReportedDepth);
            progress.Report(new SearchProgress(reportDepth, best.Score, _nodes, best.BestMove,
                                               ExtractPv(board, best.BestMove, reportDepth)));
        }

        return best;
    }

    // The move among 'legal' (not empty) with the best static evaluation: one
    // evaluation per move, no search. The incremental evaluator must be
    // anchored at this root.
    private SearchResult StaticFallback(Board board, MoveList legal)
    {
        Move fallbackMove = legal[0];
        int fallbackVal = int.MinValue;
        for (int i = 0; i < legal.Count; i++)
        {
            _incremental?.PushMove(board, legal[i]);
            board.MakeMove(legal[i]);
            _incremental?.CompleteThreatDelta(board);
            int val = -_evaluator.Evaluate(board); // child is opponent-relative
            board.UnmakeMove();
            _incremental?.Pop();
            if (val > fallbackVal)
            {
                fallbackVal = val;
                fallbackMove = legal[i];
            }
        }
        return new SearchResult(fallbackMove, fallbackVal, _nodes);
    }

    // Root node. Separated from Negamax because it must track WHICH move is
    // best (inner nodes only need the score) and must never cut off on the TT
    // (we need a move, not just a bound).
    private int SearchRoot(Board board, int depth, int alpha, int beta, out Move bestMove)
    {
        bestMove = Move.None;

        // CutoffCountLmrAllNode: nothing above the root resets the counters
        // its children and grandchildren read, so the root does it (the
        // measured Ref shape never reset slot 2, which every ply-1 node read
        // saturated since the process started).
        if (UseCutoffCountLmrAllNode)
        {
            _stackCutoff[1] = 0;
            _stackCutoff[2] = 0;
        }

        MoveList moves = _rootMoves;

        _tt.Probe(board.ZobristKey, out TTEntry entry);
        MovePicker.Order(moves, board, entry.BestMove, _killers, _history, ply: 0,
            contHist: default, counterMove: Move.None,
            captureHistory: _captureHistory);

        // Root moves by what the previous iteration learned about each of
        // them: the best move first, then the rest by their fail-soft scout
        // scores, which say how close each came. Stable, so moves the previous
        // iteration never reached keep the picker's order among themselves.
        if (UseRootScoreOrdering && depth > 1)
        {
            int[] scores = moves.Scores;
            for (int i = 0; i < moves.Count; i++)
                scores[i] = _rootPrevScores[MoveKey(moves[i])];
            Move[] items = moves.Moves;
            for (int i = 1; i < moves.Count; i++)
            {
                Move m = items[i];
                int s = scores[i];
                int j = i - 1;
                while (j >= 0 && scores[j] < s)
                {
                    items[j + 1] = items[j];
                    scores[j + 1] = scores[j];
                    j--;
                }
                items[j + 1] = m;
                scores[j + 1] = s;
            }
        }

        // The root has no usable history for the improving flag: a ply-2 node
        // compares against NoEval and reads "not improving", the documented
        // and validated rule. Bug fixed 2026-09-18: this slot was never
        // written, so it held the array's default 0 forever and every ply==2
        // node in every search read "improvement = staticEval - 0" instead.
        // The alternative - the root's own corrected static evaluation here,
        // as the reference stores ss->staticEval at the root - was measured at
        // 100,000 fixed nodes on 2026-09-20 and came back flat (-0.4 +/- 11.0
        // over 1,670 games, LLR -1.71), so it was removed rather than kept as
        // an option.
        _stackEval[0] = NoEval;

        int bestScore = -Infinity;
        int searched = 0;
        // alpha is raised in the loop below, so the bound test at the store
        // needs the window this node actually started with.
        int originalAlpha = alpha;

        // TbResistance root mode: the previous iteration proved the root is
        // tablebase-lost, so every move comes back with the same flat band
        // score and selection would fall to the entry-ply artifact - the one
        // that lets pawns promote. Search every move with the full window
        // and pick by a LOCAL key that adds the child's real evaluation as
        // the tiebreak. The key never leaves this method.
        bool lostMode = _rootLostTb;
        bool lostBadlyMode = _rootLostBadly && !lostMode;
        bool drawMode = _rootDrawn && !lostMode && !lostBadlyMode;
        // The won-band tie-break only decides while the position is near enough
        // to the tables for its key to mean anything; see WonBandMaxMen. Far
        // from them the search's own ordering is the better judge, and taking it
        // away is what turned announced wins into draws and losses.
        bool wonMode = _rootWonTb && !lostMode && !lostBadlyMode && !drawMode
                       && System.Numerics.BitOperations.PopCount(board.AllOccupancy) <= WonBandMaxMen;
        bool fullWindowMode = lostMode || drawMode || lostBadlyMode || wonMode;
        long bestKey = long.MinValue;

        // Effort per root move. Best-move STABILITY alone cannot tell a forced
        // move from a merely quiet one - measured on 40 real positions, cutting
        // the clock on stability changed the move in middlegames where the
        // engine was thinking for nine seconds and was right to. Effort can:
        // on a forced move every alternative fails low at once and nearly the
        // whole iteration goes into the move that gets played, while a position
        // with a real choice spreads its nodes over several.
        long iterationNodes = 0, bestMoveNodes = 0;

        for (int i = 0; i < moves.Count; i++)
        {
            Move move = moves[i];
            long nodesBefore = _nodes;
            // TbWinTieBreak progress term, read while the parent is still on
            // the board: a capture that wins material is progress, a capture
            // that loses it is not.
            int moveGain = wonMode && move.IsCapture
                ? StaticExchangeEvaluator.Evaluate(board, move) : 0;
            _stackPiece[0] = ContinuationHistory.PieceIndex(board.SideToMove, board.PieceTypeAt(move.From));
            _stackTo[0] = move.To;
            _stackMove[0] = move;
            _stackReduction[0] = 0;
            _stackVictim[0] = move.IsCapture ? CaptureHistory.VictimIndex(board, move) : 6;
            _stackStatScore[0] = (move.IsCapture || move.IsPromotion ? 0
                : 2 * _history.Get(board.SideToMove, move)) - StatScoreOffset;
            _stackMoveCount[0] = i + 1;
            _incremental?.PushMove(board, move);
            board.MakeMove(move);
            _incremental?.CompleteThreatDelta(board);

            // PVS at the root: first move with the full window, the rest with
            // a null window plus re-search when they surprise. In lostMode
            // every move gets the full window: a scout would reject the
            // resistant move for scoring a few band points under the leader.
            int score;
            if (searched == 0 || (fullWindowMode && !(wonMode && bestScore >= TbScoreBound)))
            {
                // The root is a PV node; its first child stays on the PV.
                score = -Negamax(board, depth - 1, -beta, -alpha, ply: 1, allowNull: true,
                                 cutNode: false);
            }
            else if (wonMode && bestScore >= TbScoreBound)
            {
                // TbWinTieBreak, band-edge scout (v5.8.4). The key flattens
                // every band-won move to the band's boundary, so all it needs
                // to know is whether the move IS band-won, never by how many
                // plies: a null window on the boundary answers that at scout
                // cost, where the full window of v5.8.1 measured -7.5 +/- 12.7
                // over 1,293 self-play games. A move that clears the boundary
                // is probed once more above the band, and only a mate earns
                // the exact search, because a mate outranks every band move.
                // A move that fails low is below the band and its bound is all
                // the key needs. Guarded on the first move's exact score: if
                // the root has dropped out of the band this iteration, the
                // plain scout below takes over.
                score = -Negamax(board, depth - 1, -TbScoreBound, -(TbScoreBound - 1), ply: 1,
                                 allowNull: true, cutNode: true);
                if (score >= TbScoreBound && !_stopped)
                {
                    int probe = -Negamax(board, depth - 1, -(TbWin + 1), -TbWin, ply: 1,
                                         allowNull: true, cutNode: true);
                    if (probe > TbWin && !_stopped)
                        score = -Negamax(board, depth - 1, -beta, -alpha, ply: 1, allowNull: true,
                                         cutNode: false);
                    else
                        score = bestScore < MateBound ? bestScore : TbScoreBound + 1;
                }
            }
            else
            {
                // Scout children of the PV root are expected cut nodes.
                score = -Negamax(board, depth - 1, -alpha - 1, -alpha, ply: 1, allowNull: true,
                                 cutNode: true);
                if (score > alpha && !_stopped)
                    score = -Negamax(board, depth - 1, -beta, -alpha, ply: 1, allowNull: true,
                                     cutNode: false);
            }

            // The resistance tiebreak, read off the child while it is still
            // on the board: the opponent's view negated. Only lost-band
            // scores get one; the 2048 cap keeps any graded loss below every
            // non-band score by orders of magnitude.
            int resistance = 0;
            bool bandLoss = lostMode && score <= -TbScoreBound && score > -MateBound;
            bool badLoss = lostBadlyMode && score <= -LostResistanceBound && score > -TbScoreBound;
            bool bandWin = wonMode && score >= TbScoreBound && score < MateBound;
            if (bandWin && !_stopped)
            {
                // Same material key as the loss band (what the opponent can
                // win by capture), plus progress: a promotion outranks every
                // quiet move, and a capture counts what it wins, capped so
                // that no capture outranks a promotion. Range 0..1736, inside
                // the 2048 the score key reserves.
                int worst = 0;
                MoveGenerator.GenerateLegalMoves(board, _tieMoves);
                for (int t = 0; t < _tieMoves.Count; t++)
                {
                    Move reply = _tieMoves[t];
                    // What the opponent can PROMOTE counts as much as what the
                    // opponent can capture (2026-09-09). The key was built to
                    // stop us handing pieces over to reach the tables sooner,
                    // and it does that; it was blind in the other direction. In
                    // the rapid game lost on 2026-09-08 the engine held a queen
                    // against bishop and knight, announced a forced win, and
                    // spent three moves giving checks while a passed pawn walked
                    // from a6 to a8. Each of those checks kept its own material
                    // and so scored as well as taking the pawn did. A promotion
                    // the opponent can play next move is worth more than any
                    // capture in such a position, so it enters the key at about
                    // a queen's value.
                    if (UseWonBandPromoGuard && reply.IsPromotion)
                    {
                        if (900 > worst)
                            worst = 900;
                        continue;
                    }
                    if (!reply.IsCapture)
                        continue;
                    int gain = StaticExchangeEvaluator.Evaluate(board, reply);
                    if (gain > worst)
                        worst = gain;
                }
                int progress = move.IsPromotion ? 512 : 0;
                if (move.IsCapture)
                    progress += Math.Clamp(moveGain, 0, 400) / 2;
                resistance = Math.Clamp(1024 - worst + progress, 0, 2048);
            }
            else if ((bandLoss || badLoss) && !_stopped)
            {
                // The key is MATERIAL, not the evaluation (changed 2026-09-07).
                // The static evaluation is blind to the capture the move walks
                // into: after a rook interposition it still reads the rook as
                // present, so it scored the sacrifice as resistant and the
                // engine handed the rook over. That is the same trap the draw
                // tie-break below documents and already avoids, and it is the
                // reason it uses this key instead. What the opponent can win
                // by capture right now is exactly what "throwing a piece"
                // means, and it is the one thing the flat band cannot see.
                int worst = 0;
                MoveGenerator.GenerateLegalMoves(board, _tieMoves);
                for (int t = 0; t < _tieMoves.Count; t++)
                {
                    Move reply = _tieMoves[t];
                    if (!reply.IsCapture)
                        continue;
                    int gain = StaticExchangeEvaluator.Evaluate(board, reply);
                    if (gain > worst)
                        worst = gain;
                }
                resistance = Math.Clamp(1024 - worst, 0, 2048);
            }
            // Draw tie-break: what the opponent can WIN BY CAPTURE after this
            // move, and nothing else. MEASURED, and the two obvious keys were
            // both wrong before this one: the child's static evaluation does
            // not see the capture it walks into, and the child's quiescence
            // score does see it but reports zero anyway - because the position
            // IS a dead draw and the evaluation is right about that. A drawn
            // position cannot be told apart by an evaluation function; only by
            // what it looks like. So the key is material: among moves the
            // search scores identically, prefer the one that does not hand the
            // opponent a free capture. This is cosmetic by construction and it
            // is meant to be: it can never override a real score difference.
            else if (drawMode && score == 0 && !_stopped)
            {
                int worst = 0;
                MoveGenerator.GenerateLegalMoves(board, _tieMoves);
                for (int t = 0; t < _tieMoves.Count; t++)
                {
                    Move reply = _tieMoves[t];
                    if (!reply.IsCapture)
                        continue;
                    int gain = StaticExchangeEvaluator.Evaluate(board, reply);
                    if (gain > worst)
                        worst = gain;
                }
                resistance = Math.Clamp(1024 - worst, 0, 2048);
            }

            board.UnmakeMove();
            _incremental?.Pop();
            searched++;

            // What this iteration learned about the move, for the next one's
            // ordering. A hard stop leaves garbage, which the next line skips.
            if (UseRootScoreOrdering && !_stopped)
                _rootPrevScores[MoveKey(move)] = score;

            long nodesSpent = _nodes - nodesBefore;
            iterationNodes += nodesSpent;

            // A score computed after the stop signal is garbage; only use it
            // if we have nothing at all yet.
            if (_stopped && bestMove != Move.None)
                break;

            // A scout score is only a bound. A root move that failed low was
            // never re-searched with the full window, so its value is not
            // comparable with the first move's exact score and must not be
            // allowed to take the lead - otherwise a fail-low iteration can
            // hand back a move the search never actually endorsed, while the
            // reported PV still shows the previous (real) best.
            // In lostMode every move was searched with the full window, so
            // the scores ARE comparable and the key decides.
            // Scores are multiplied out so the tie-break can only separate moves
            // whose search scores are EQUAL: one centipawn of score outweighs
            // the whole 2048-point key range.
            //
            // Inside the LOST BAND that rule defeated the whole mode (found
            // 2026-09-07 from three bot games). A band score is -TbWin + ply:
            // its differences encode only how many plies separate the line
            // from the tablebase, never how well it resists - the entry-ply
            // artifact this mode exists to defeat. Two lost moves therefore
            // differ by a few band units, never by zero, and at 4096 per unit
            // those few units outrank the entire resistance range, so the
            // tie-break waited for an exact tie the band never produces. On
            // the game position the engine threw a rook in 3 runs of 8.
            // Flattening the band to its own boundary lets resistance decide
            // among lost moves, while any move that ESCAPES the band still
            // scores above the boundary and wins on score alone, and mate
            // scores stay outside the band and keep their full weight.
            //
            // A position that is merely lost by a lot gets the same treatment
            // with a coarser sieve: the score is rounded to whole pawns, so
            // moves the search calls the same to within a pawn are separated by
            // the material key instead of by noise the saturated evaluation
            // cannot justify. A move that is genuinely a pawn better still
            // lands in a higher bucket and wins on score alone.
            long scoreKey;
            if (bandLoss)
                scoreKey = -TbScoreBound;
            else if (bandWin)
                scoreKey = TbScoreBound;
            else if (badLoss)
                scoreKey = (long)Math.Round(score / (double)LostResistanceBucket)
                           * LostResistanceBucket;
            else
                scoreKey = score;
            long key = scoreKey * 4096 + resistance;
            if (fullWindowMode ? key > bestKey
                               : score > bestScore && (searched == 1 || score > alpha))
            {
                bestKey = key;
                bestScore = score;
                bestMove = move;
                bestMoveNodes = nodesSpent;

                // Best-move change bookkeeping for the time manager: a root
                // move other than the first one taking over the lead signals
                // an unstable position that deserves more time. The monotonic
                // counter feeds the cross-thread peer delta (Lazy SMP).
                if (searched > 1)
                {
                    _bestMoveChanges++;
                    _bestMoveChangesTotal++;
                }

                if (score > alpha)
                    alpha = score;
            }

            if (alpha >= beta)
                break;

            // Soft time boundary: root moves are the only place where the
            // search can stop "gracefully" - everything searched so far is
            // complete and usable. The deadline is the dynamically modulated
            // budget from the previous iteration (see FindBestMove). Requires
            // at least one searched move and never fires at depth 1 (a full
            // depth-1 pass costs nothing and guarantees a sane fallback move).
            if (depth > 1 && bestMove != Move.None
                && ElapsedMs >= _softDeadlineMs)
            {
                _softStopped = true;
                break;
            }
        }

        // The share of this iteration that went into the move being played. A
        // fail-low iteration proves nothing about effort (every move was
        // searched with a window it could not beat), so it reports zero and the
        // time manager simply does not use the signal there.
        BestMoveNodeShare = iterationNodes > 0 && bestScore > originalAlpha
            ? bestMoveNodes / (double)iterationNodes
            : 0.0;

        // A partial (soft-stopped) iteration must not be recorded in the TT
        // as if the position had been fully searched at this depth.
        // Three-way bound, as the inner nodes already do. The old two-way test
        // filed a fail-low root (every move at or below the aspiration window)
        // as Exact, which is a score the search never proved: an aspiration
        // fail-low is an UPPER bound and nothing more.
        if (!_stopped && !_softStopped)
        {
            BoundType bound = bestScore <= originalAlpha ? BoundType.UpperBound
                            : bestScore >= beta ? BoundType.LowerBound
                            : BoundType.Exact;
            _tt.Store(board.ZobristKey, depth, ToTT(bestScore, 0), TTEntry.NoStaticEval,
                      bound, bestMove, isPv: true);
        }

        return bestScore;
    }

    // Per-worker memo of the in-search WDL probe: position key -> result,
    // direct-mapped. The same tablebase position is probed again and again -
    // on every TT miss, and every time a WIN is skipped under the fifty-move
    // gate (it stores nothing in the table) - and each probe walks the
    // compressed file. A WDL result depends only on the position, so the memo
    // returns exactly what the probe would: same results, same nodes. Cleared
    // when the tables are reloaded (Syzygy.Generation).
    // One word per entry: the key without its low 12 bits, which the slot
    // implies (the size is a power of two, 4096 or more), and in their place
    // the code: 0 empty, 1 no answer, 10 + WDL.
    private const int WdlCacheSize = 1 << 18;
    private const ulong WdlCodeMask = 0xFFF;
    private readonly ulong[] _wdlCache = new ulong[WdlCacheSize];
    private int _wdlCacheGeneration = -1;

    // 'fromFile': false on a memo hit, true when the probe went to the tables.
    private bool ProbeWdlCached(Board board, out Tablebases.WdlScore wdl, out bool fromFile)
    {
        int generation = Tablebases.Syzygy.Generation;
        if (generation != _wdlCacheGeneration)
        {
            Array.Clear(_wdlCache);
            _wdlCacheGeneration = generation;
        }

        ulong key = board.ZobristKey;
        int slot = (int)(key & (WdlCacheSize - 1));
        ulong entry = _wdlCache[slot];
        int cached = (int)(entry & WdlCodeMask);
        if (cached != 0 && ((entry ^ key) & ~WdlCodeMask) == 0)
        {
            wdl = cached == 1 ? default : (Tablebases.WdlScore)(cached - 10);
            fromFile = false;
            return cached != 1;
        }

        fromFile = true;
        bool ok = Tablebases.Syzygy.ProbeWdl(board, out wdl);
        _wdlCache[slot] = (key & ~WdlCodeMask) | (uint)(ok ? 10 + (int)wdl : 1);
        return ok;
    }

    // Set by ChessEngine for a Lazy SMP search: the pool's shared root ranking
    // and the serial of the current search (0 = not a pool search, rank alone).
    internal RootTablebaseMemo? RootTbMemo;
    internal int SearchSerial;

    // The root tablebase filter, run once per pool search: the first worker
    // ranks and stores the result, the others apply it. Every worker generates
    // the same root list, so the stored result is exactly what each would have
    // computed; it is applied as a set over the worker's own list regardless.
    private void FilterRootMovesShared(Board board)
    {
        RootTablebaseMemo? memo = RootTbMemo;
        // Read once: the coordinator writes it from another thread, and the
        // compare and the stamp below must name the same search.
        int serial = SearchSerial;
        if (memo is null || serial == 0)
        {
            FilterRootMovesByTablebase(board);
            return;
        }

        lock (memo)
        {
            if (memo.Serial == serial)
            {
                int kept = 0;
                for (int i = 0; i < _rootMoves.Count; i++)
                    if (Array.IndexOf(memo.RootMoves, _rootMoves[i]) >= 0)
                        _rootMoves.Swap(kept++, i);
                // A ranking that keeps none of this root's moves belongs to
                // another position (every worker's list holds the moves the
                // ranking kept). Nothing was swapped, so the list is intact:
                // rank it here instead of searching an empty root, which spins
                // the aspiration loop forever.
                if (kept == 0)
                {
                    FilterRootMovesByTablebase(board);
                    return;
                }
                _rootMoves.Truncate(kept);
                _rootLostInTb = memo.LostInTb;
                _rootTbResolved = memo.TbResolved;
                _rootInTb = memo.InTb;
                _rootWdlOnlyWin = memo.WdlOnlyWin;
                TbHits += memo.TbHits;
                return;
            }

            long hitsBefore = TbHits;
            FilterRootMovesByTablebase(board);
            var stored = new Move[_rootMoves.Count];
            for (int i = 0; i < stored.Length; i++)
                stored[i] = _rootMoves[i];
            memo.RootMoves = stored;
            memo.LostInTb = _rootLostInTb;
            memo.TbResolved = _rootTbResolved;
            memo.InTb = _rootInTb;
            memo.WdlOnlyWin = _rootWdlOnlyWin;
            memo.TbHits = TbHits - hitsBefore;
            memo.Serial = serial;
        }
    }

    // Restricts _rootMoves to the tablebase-optimal ones. DTZ is expressed from
    // the ROOT position: a move that zeroes the counter has distance 1, while a
    // reversible move adds one ply to the child's DTZ. The rank then separates
    // certain wins/losses from outcomes affected by rule 50, exactly as the
    // reference does. If DTZ data is incomplete, WDL still prevents the search
    // from choosing a move with a worse game-theoretic result. If either full
    // pass succeeds, all equally optimal moves remain available to the search.
    private void FilterRootMovesByTablebase(Board board)
    {
        int n = _rootMoves.Count;
        if (n <= 1)
            return;

        // A ROOT THAT IS SIMPLY LOST GETS NO FILTER AT ALL. Everything below
        // was designed to protect a WIN, and applied to a loss it does the
        // opposite of chess.
        //
        // DTZ is the distance to the next IRREVERSIBLE move, so maximising it
        // in a lost position means REFUSING TO CAPTURE - a capture zeroes the
        // counter. The slack band further down is zero for any non-winning
        // root, so the filter then keeps exactly ONE move and the search is
        // left with no choice; the budget cut that follows a resolved root
        // finishes the job.
        //
        // Reproduced from a real bot game on 2026-08-23,
        // 4r3/1P1K4/8/8/6p1/q6k/8/8 w: the white king on d7 stands next to an
        // undefended rook on e8, and Kxe8 also clears b8 for the pawn. Same
        // binary, only the option changed:
        //
        //     no tablebases          b8=Q
        //     SyzygyProbeLimit 5     b8=Q     (six men, so never probed)
        //     SyzygyProbeLimit 7     Kc7      nodes 0, decided before the search
        //
        // BlessedLoss is what makes this safe to separate. There the fifty-move
        // rule genuinely can still save the game, so stretching DTZ is the
        // correct play and the filter must keep applying. A plain Loss is
        // plain only for a ZEROED counter - the tables know nothing of the
        // clock - so with the counter already high the rule can save it too
        // (corrected 2026-10-04: this comment used to say a plain Loss cannot
        // be saved by anything). That case is ranked first, below; a loss no
        // move can save has nothing left to protect, and the search should be
        // free to pick the most resilient practical try.
        //
        // _rootInTb is set on the way out and that is not optional: it is what
        // switches off the flat in-search tablebase scores. Without it every
        // losing continuation would come back as the same number and the search
        // would be just as blind as the filter was.
        //
        // REVISED 2026-09-07. Switching the in-search scores off left the
        // search with only the heuristic evaluation, which saturates in a lost
        // position and cannot tell mate in two from mate in twenty: measured on
        // the bot, a bare king against king and queen walked into the fastest
        // mate available (Ka8, a 1,648-point loss by an independent engine).
        // The flat scores are no longer blinding since TbResistance can act
        // (its key was repaired the same day), and mate scores sit BELOW the
        // band, so with the probe on the search prefers any not-yet-mated
        // line over a mated one. The clock condition on the probe is lifted
        // for this root only: with nothing to capture the counter never
        // returns to zero, and that is precisely the ending that needs it.
        if (Tablebases.Syzygy.ProbeWdl(board, out var lostRoot)
            && lostRoot == Tablebases.WdlScore.Loss)
        {
            TbHits++;

            // A LOSS THE CLOCK HAS ALREADY SAVED (2026-10-04). The WDL above is
            // for a zeroed counter; with the counter already high, a move that
            // keeps the game reversible until it reaches 100 is a draw, and
            // every capture or pawn move hands the winner a fresh counter. The
            // code below threw those draws away: 11 to 12 of 30 such test
            // positions from real endings played a zeroing or too-short move.
            // So the root is ranked exactly as the reference ranks every root
            // (RootDtzRank, a repetition counted only when it is a threefold),
            // and when the best rank is above its draw bound only the
            // best-ranked group is kept, as the reference searches only its top
            // tbRank group: a real draw before any save, then the save with the
            // widest margin over the counter, the one a DTZ one ply off is
            // least likely to break. The search picks within that group with
            // the in-search probe off, as for any root the tables resolved.
            // The pre-check skips the ranking when even the root's own distance
            // cannot reach the rule; 98, not 100, because a stored DTZ may be
            // one ply off.
            if (Syzygy50MoveRule && board.HalfmoveClock > 0
                && Tablebases.Syzygy.ProbeDtz(board, out int rootDtz)
                && -rootDtz + board.HalfmoveClock > 98)
            {
                Span<int> saveRanks = stackalloc int[n];
                if (TryRankRootMovesByDtz(board, saveRanks, out int bestSave))
                {
                    const int drawBound = -(MaxDtz / 2 - 100);
                    if (bestSave > drawBound)
                    {
                        var saves = new MoveList();
                        for (int i = 0; i < n; i++)
                            if (saveRanks[i] == bestSave)
                                saves.Add(_rootMoves[i]);
                        _rootMoves.Clear();
                        for (int i = 0; i < saves.Count; i++)
                            _rootMoves.Add(saves[i]);
                        _rootTbResolved = true;
                        _rootInTb = true;
                        return;
                    }
                }
            }

            _rootLostInTb = true;

            // The one lost case where DTZ IS resistance (added 2026-09-07): no
            // pawn of ours and nothing of theirs to capture, so the only event
            // that can zero the counter is the opponent taking one of our
            // pieces or mating us. Maximising DTZ then means exactly "be
            // captured or mated as late as possible", and the objection that
            // sank the filter for lost roots in 5.0.2.1 - it refused to
            // capture - cannot arise because there is nothing to capture.
            // Measured on 60 tablebase-lost roots from the bot's games, 25 are
            // of this kind, and with the probe alone 4 of them still walked
            // into a mate the search could not see. A slack band of a few
            // plies keeps the search a choice among the longest defences.
            // Threefold only here too: a twofold ranked as a draw would take
            // the band over with a move the winner simply declines to repeat.
            Color us = board.SideToMove;
            bool pawnless = board.Pieces(us, PieceType.Pawn) == 0;
            bool nothingToTake = true;
            for (int i = 0; i < n && nothingToTake; i++)
                if (_rootMoves[i].IsCapture)
                    nothingToTake = false;
            if (pawnless && nothingToTake)
            {
                Span<int> lostRanks = stackalloc int[n];
                if (TryRankRootMovesByDtz(board, lostRanks, out int longest))
                {
                    const int resistSlack = 4;
                    var resist = new MoveList();
                    for (int i = 0; i < n; i++)
                        if (lostRanks[i] >= longest - resistSlack)
                            resist.Add(_rootMoves[i]);
                    if (resist.Count > 0 && resist.Count < n)
                    {
                        _rootMoves.Clear();
                        for (int i = 0; i < resist.Count; i++)
                            _rootMoves.Add(resist[i]);
                    }
                }
            }
            return;
        }

        Span<int> ranks = stackalloc int[n];

        // WDL by default, DTZ only when the fifty-move rule is close enough to
        // matter.
        //
        // DTZ is the distance to the next IRREVERSIBLE move, not to mate. On a
        // board with no pawns and nothing of the opponent's to capture, the
        // only move that can shorten it is letting the opponent capture one of
        // OUR pieces. In K+Q+Q vs K that makes hanging a queen the
        // "DTZ-optimal" move, and restricting the root to DTZ-optimal moves
        // forced the engine to play it. Measured 2026-08-02 on
        // 8/8/8/5K2/8/2k5/8/4q1q1 b: mate in 3 with the tables switched off, a
        // queen sacrifice with them on. Same binary, same position.
        //
        // WDL ranking keeps every move that preserves the game-theoretic
        // result, so the win still cannot be thrown away, and the search picks
        // the fastest mate among them (it can, now that _rootInTb stops the
        // flat in-search tablebase scores). DTZ only takes over once the
        // halfmove clock is high enough that making progress towards a zeroing
        // move is what actually saves the win.
        // Refined 2026-08-03 after the first version caused the opposite bug.
        // DTZ steers towards the next irreversible move, and that is exactly
        // what a won endgame wants WHEN there is a pawn to push: the push zeroes
        // the counter and is genuine progress towards promotion. DTZ is only
        // harmful with NO pawns of ours and nothing of theirs to capture,
        // because then the sole way to shorten it is to let them take one of
        // ours - the K+Q+Q vs K queen sacrifice.
        //
        // Ranking by WDL in every position below the urgency clock produced a
        // real game against zipfile_chess-bot (lichess.org/HUAC6sVf): K+N+3P vs
        // K, twenty moves of knight and king shuffling from move 123, then the
        // halfmove counter hit the threshold, DTZ engaged, f6-f7-f8=Q and mate
        // in five. Everything needed to win was already there; only the reason
        // to make progress was missing.
        // DTZ first, always, with WDL only as the fallback when the .rtbz files
        // cannot answer. See the slack band below for how the queen sacrifice
        // is avoided without giving up the progress DTZ provides.
        bool rankedByDtz = TryRankRootMovesByDtz(board, ranks, out int bestRank);
        if (!rankedByDtz && !TryRankRootMovesByWdl(board, ranks, out bestRank))
            return;

        TbHits++;
        _rootTbResolved = true;

        // The ranking covered every root move, so whatever survives below is
        // game-theoretically optimal. From here the search runs WITHOUT
        // tablebase scores (see the probe guard in Negamax): it is the only
        // thing left that can tell two equally-winning moves apart.
        //
        // Only for a DECISIVE root, though. A flat score is a problem when it
        // hides which win is fastest; on a drawn position zero is simply the
        // truth, and switching the probe off would make the search report a
        // fantasy evaluation for a position the tables call dead. Measured on
        // 8/8/8/4k3/8/8/4KNN1/8 w (K+N+N vs K, which cannot be forced): +531
        // instead of 0. The move stayed safe because the filter still ran, but
        // the score feeds the UCI output and anything reading it, including the
        // draw-offer rule in the bot.
        //
        // A WON root keeps the probe when only WDL ranked it, as the reference
        // does: without the distance tables nothing at the root pulls towards
        // the next zeroing move. See the probe guard for how that probe differs.
        bool decisive = Tablebases.Syzygy.ProbeWdl(board, out var rootWdl)
                        && rootWdl is Tablebases.WdlScore.Win or Tablebases.WdlScore.Loss;
        _rootWdlOnlyWin = decisive && rootWdl == Tablebases.WdlScore.Win && !rankedByDtz;
        _rootInTb = decisive && !_rootWdlOnlyWin;

        // Keep every move with the best TB rank, so the search still gets a
        // choice among equally optimal continuations.
        // Keep a BAND of ranks, not only the exact best.
        //
        // For a certain win the rank is MaxDtz - dtz, so a slack in rank units
        // is a slack in plies-to-the-next-irreversible-move. Insisting on the
        // single best DTZ is what made K+Q+Q vs K hang a queen: letting the
        // opponent capture one zeroes the counter in 1 ply, which beats mating
        // in 3, so the "optimal" move was the only one kept and the search had
        // no say. Widening the band keeps the mating moves as well, and since
        // _rootInTb switches off the flat in-search tablebase scores, the search
        // sees the real mate distance and picks it.
        //
        // The slack shrinks as the fifty-move counter climbs: freedom while
        // there is room, strict obedience to DTZ when the draw is close. That
        // is the guarantee that matters, and it is kept exactly where it counts.
        int slack = bestRank > MaxDtz / 2
            ? Math.Max(0, (90 - board.HalfmoveClock) / 8)
            : 0;

        var keep = new MoveList();
        for (int i = 0; i < n; i++)
            if (ranks[i] >= bestRank - slack)
                keep.Add(_rootMoves[i]);

        if (keep.Count == 0 || keep.Count == n)
            return;

        _rootMoves.Clear();
        for (int i = 0; i < keep.Count; i++)
            _rootMoves.Add(keep[i]);
    }

    // A root move is a repetition draw only when it completes a true threefold,
    // as the reference ranks every root (is_repetition(1)). A position seen
    // once before is no draw: ranking it 0 kept a losing move as a "save"
    // (2 of 60 four-ply histories looping back to the clock-save test positions
    // played a loss that way), and in a won root it levelled the only winning
    // move with the drawing ones. A WINNING move that repeats once comes after
    // every other win of its own class and stays above anything worse (see
    // TwofoldDtzRank and TwofoldWdlRank).
    private bool TryRankRootMovesByDtz(Board board, Span<int> ranks,
                                       out int bestRank)
    {
        bestRank = int.MinValue;
        int rule50Count = board.HalfmoveClock;
        bool repeated = board.HasRepeated();
        var replies = new MoveList();

        for (int i = 0; i < _rootMoves.Count; i++)
        {
            board.MakeMove(_rootMoves[i]);
            int dtz;
            bool ok;

            if (board.HalfmoveClock == 0)
            {
                // The root move itself captured, pushed a pawn or promoted: it
                // already is the next zeroing move, whatever the child's DTZ.
                ok = Tablebases.Syzygy.ProbeWdl(board, out var childWdl);
                var rootWdl = (Tablebases.WdlScore)(-(int)childWdl);
                dtz = ok ? Tablebases.Syzygy.DtzBeforeZeroing(rootWdl) : 0;
            }
            else if ((Syzygy50MoveRule && board.HalfmoveClock >= 100)
                     || board.CountRepetitions() >= 2)
            {
                // A reversible root move that immediately reaches a draw must
                // rank as a draw, regardless of the counter-free TB verdict.
                ok = true;
                dtz = 0;
            }
            else
            {
                ok = Tablebases.Syzygy.ProbeDtz(board, out int childDtz);
                dtz = -childDtz;
                dtz += Math.Sign(dtz);            // Include the root ply

                // probe_dtz reports the child mate as -1; after adding the
                // root ply that becomes 2, but the mating move itself is DTZ 1.
                if (ok && dtz == 2 && board.IsInCheck())
                {
                    MoveGenerator.GenerateLegalMoves(board, replies);
                    if (replies.Count == 0)
                        dtz = 1;
                }
            }

            bool twofold = board.CountRepetitions() == 1;
            board.UnmakeMove();

            if (!ok)
                return false;

            int rank = RootDtzRank(dtz, rule50Count, repeated);
            if (twofold && rank > 0)
                rank = dtz + rule50Count <= 99 ? TwofoldDtzRank : 1;
            ranks[i] = rank;
            if (rank > bestRank)
                bestRank = rank;
        }

        return true;
    }

    // Reference root_probe_wdl fallback. It deliberately keeps cursed wins
    // and blessed losses in distinct bands, so missing .rtbz files cost only
    // DTZ precision rather than the game-theoretic safety of the root choice.
    private bool TryRankRootMovesByWdl(Board board, Span<int> ranks,
                                       out int bestRank)
    {
        bestRank = int.MinValue;

        for (int i = 0; i < _rootMoves.Count; i++)
        {
            board.MakeMove(_rootMoves[i]);
            bool draw = (Syzygy50MoveRule && board.HalfmoveClock >= 100)
                     || board.CountRepetitions() >= 2;
            bool twofold = !draw && board.CountRepetitions() == 1;
            bool ok;
            Tablebases.WdlScore rootWdl;

            if (draw)
            {
                ok = true;
                rootWdl = Tablebases.WdlScore.Draw;
            }
            else
            {
                ok = Tablebases.Syzygy.ProbeWdl(board, out var childWdl);
                rootWdl = (Tablebases.WdlScore)(-(int)childWdl);
            }

            board.UnmakeMove();

            if (!ok)
                return false;

            // Do not collapse cursed wins or blessed losses to draws here.
            // Reference deliberately gives them the bands immediately above
            // and below a draw, retaining their practical preference while
            // still distinguishing them from unconditional wins and losses.
            int rank = rootWdl switch
            {
                Tablebases.WdlScore.Loss => -MaxDtz,
                Tablebases.WdlScore.BlessedLoss => -MaxDtz + 101,
                Tablebases.WdlScore.Draw => 0,
                Tablebases.WdlScore.CursedWin => MaxDtz - 101,
                Tablebases.WdlScore.Win => MaxDtz,
                _ => throw new InvalidOperationException("Invalid WDL result")
            };
            if (twofold && rank > 0)
                rank = rank == MaxDtz ? TwofoldWdlRank : 1;

            ranks[i] = rank;
            if (rank > bestRank)
                bestRank = rank;
        }

        return true;
    }

    // A winning move that repeats once and still fits the fifty-move clock:
    // below every other such win, above every win the clock turns into a draw.
    private const int TwofoldDtzRank = MaxDtz / 2 - 99;
    // The same without DTZ files: below the other wins by more than the slack
    // band, above a cursed win.
    private const int TwofoldWdlRank = MaxDtz - 50;

    private static int RootDtzRank(int dtz, int rule50Count, bool repeated)
        => dtz > 0
            ? dtz + rule50Count <= 99 && !repeated
                ? MaxDtz - dtz
                : MaxDtz / 2 - (dtz + rule50Count)
         : dtz < 0
            ? -dtz * 2 + rule50Count < 100
                ? -MaxDtz - dtz              // Longer loss (more negative DTZ) ranks higher
                : -MaxDtz / 2 + (-dtz + rule50Count)
         : 0;

    private bool TooManyMenToProbe(Board board, int depth)
    {
        int men = System.Numerics.BitOperations.PopCount(board.AllOccupancy);
        return men > _tbMaxMen || (men == _tbMaxMen && depth < _tbMinProbeDepth);
    }

    // 'excluded' is the singular-extension verification mode: that one move is
    // skipped and the node must NOT use its own TT entry (which describes the
    // search WITH the move) nor store its result (it describes a different,
    // move-less position). Move.None means a normal search.
    private int Negamax(Board board, int depth, int alpha, int beta, int ply, bool allowNull,
                        bool cutNode, Move excluded = default)
    {
        // A horizon node is quiescence's: it repeats the draw tests and the
        // table probe made here, so go straight there when nothing below could
        // answer first (no tablebase probe possible, no TT-cutoff variant on,
        // and a window the mate-distance clamp narrows without closing).
        if (depth <= 0 && ply < MaxPly && excluded == Move.None && !SearchStats
            && UseTtNoPvCutoff && !UseTtRule50Guard && !UseTtCutoffHistory
            && (_rootInTb || TooManyMenToProbe(board, depth)))
        {
            int low = alpha, high = beta;
            if (UseMateDistancePruning)
            {
                low = Math.Max(low, -MateScore + ply);
                high = Math.Min(high, MateScore - (ply + 1));
            }
            if (low < high)
            {
                // The one piece of node state another node can still read: a
                // null-move verification runs at its caller's ply.
                if (UseCutoffCountLmrAllNode)
                    _stackCutoff[ply + 2] = 0;
                return Quiescence(board, low, high, ply, genChecks: UseQsChecks,
                                  pvHint: UsePvWindowEarly ? (beta - alpha != 1 ? 1 : 0) : -1);
            }
        }

        if ((++_nodes & (StopCheckInterval - 1)) == 0)
            CheckStop();
        if (_stopped)
            return 0;
        if (SearchStats) _stMain++;

        // Ply overflow guard for recursive and singular-extension searches. In
        // check there is no static evaluation to return (as in quiescence).
        if (ply >= MaxPly)
            return board.IsInCheck() ? 0 : _evaluator.Evaluate(board) + OptimismTerm(board);

        // The reduction that reached this node, read once for the hindsight
        // depth adjustment (never cleared: see the HindsightReset tombstone).
        int priorReduction = ply > 0 ? _stackReduction[ply - 1] : 0;

        // The window as this node received it (PvWindowEarly), before the
        // draw-rule and mate-distance adjustments below can narrow it.
        bool pvWindowAtEntry = beta - alpha != 1;

        // histstats null-move instrument: set when this node's null probe
        // failed, read at every return below (locals, so a same-ply singular
        // verification cannot clobber them).
        int nmpFailBucket = -1;
        long nmpFailNodes0 = 0;
        // CutoffCountLmrAllNode: this node's grandchildren start counting
        // afresh (reference: (ss + 2)->cutoffCnt = 0 at node init).
        if (UseCutoffCountLmrAllNode)
            _stackCutoff[ply + 2] = 0;
        int dblBase = ply > 0 ? _stackDoubleExt[ply - 1] : 0;
        _stackDoubleExt[ply] = dblBase;

        // NOTE: the check test is NOT computed here. It is two magic-bitboard
        // lookups into multi-megabyte tables, and everything between this point
        // and the static evaluation below can return first: the transposition
        // cutoff, the tablebase probe, and above all the depth<=0 delegation to
        // quiescence - which computes the same thing again on the same board.
        // The two rare paths that need it before then ask for it themselves.

        // ---- Draws by rule. Checked before the TT: a cached score cannot
        // know the path's repetition count or fifty-move clock. Checkmate has
        // precedence at clock 100, so an in-check node first proves that an
        // escape exists; this path is exceptionally rare and can afford the
        // allocation-free legal-move probe.
        if (board.HalfmoveClock >= 100)
        {
            if (!board.IsInCheck() || MoveGenerator.HasLegalMove(board, _moveLists[ply]))
                return DrawScore(ply);
            return -MateScore + ply;
        }
        if (_strictRepetition
                ? board.IsRepetition(ply)
                : board.IsRepeatedPosition())
            return DrawScore(ply);
        if (GameState.IsDeadPosition(board))
            return DrawScore(ply);

        // A reversible move may be about to enter a repeated position even
        // though the current key itself is new. Raising alpha to draw avoids
        // searching for a loss below a cycle the side can force immediately.
        // The test is against the draw value THIS side gets, not zero (sweep
        // find, 2026-09-21): with contempt on, an alpha between -contempt and
        // zero at an even ply was LOWERED to the draw score, which widened a
        // null window. Identical at contempt 0, the shipping default.
        if (alpha < ((ply & 1) == 0 ? -ContemptCp : ContemptCp)
            && board.HasUpcomingRepetition(ply))
        {
            alpha = DrawScore(ply);
            if (alpha >= beta)
                return alpha;
        }

        // ---- Mate distance pruning ----
        // The best this node can possibly return is a mate delivered on the
        // very next ply, and the worst is being mated right here. Clamping the
        // window to that range costs two compares and cuts the whole node
        // whenever a shorter mate is already known higher up the tree, which
        // also stops the search from wandering off after longer mates once it
        // has found a short one. Reference step 3, applied at every non-root
        // node (this function is never called with ply 0).
        if (UseMateDistancePruning)
        {
            int mated = -MateScore + ply;
            if (mated > alpha)
                alpha = mated;
            int mating = MateScore - (ply + 1);
            if (mating < beta)
                beta = mating;
            if (alpha >= beta)
                return alpha;
        }

        // ---- Transposition table probe ----
        // Whether this node owns a real window, decided before anything below
        // narrows it. The reference carries the same fact as a template
        // parameter, so it never changes inside the node. The comment was
        // only half true: the upcoming-repetition raise and the mate-distance
        // clamp above run first and can turn a PV window into a null one
        // (beta == draw + 1 with alpha raised to the draw). PvWindowEarly
        // takes the window as the node received it.
        bool pvWindow = UsePvWindowEarly ? pvWindowAtEntry : beta - alpha != 1;
        Move ttMove = Move.None;
        bool ttHit = _tt.Probe(board.ZobristKey, out TTEntry entry);
        if (ttHit)
        {
            ttMove = entry.BestMove; // Always useful for ordering.
            if (SearchStats) _stTtHit++;

            // The stored score is only reusable if it comes from a search at
            // least as deep as the one we are about to do, and its bound type
            // allows a conclusion within the current window (None = eval-only
            // entry, no score). Never in singular verification mode: the
            // entry describes the search WITH the excluded move available.
            //
            // The reference takes this cutoff only at non-PV nodes: on the
            // principal variation a stored bound ends the node early and the
            // line it reports is whatever the table happens to hold, so the PV
            // both loses accuracy and can come back truncated.
            //
            // Three refinements of this cutoff from the reference were measured
            // here on 2026-09-21 at 100,000 nodes against v5.9.11 and removed
            // the same day: a fail-high entry needing one ply more than the
            // node (+0.3 +/- 12.7, flat over 1,214 games), the cutoff refused
            // at depth <= 4 when the node type disagrees with the bound (-1.7
            // +/- 12.7, flat over 1,202), and history updates on the cutoff -
            // the quiet ttMove's bonus alone +3.4 +/- 12.2, flat over 1,215;
            // with the reference's malus to the previous ply's early quiet
            // -18.4 +/- 17.5, H0 over 642 (LOS 2%). The cutoff itself stays.
            //
            // Re-measured forms (re-investigation of 2026-09-21), each behind
            // its switch: the node-type rule non-PV only on the corrected
            // labels, the ttMove history bonus scaled and non-PV only, and
            // the reference's fifty-move guard on the whole cutoff.
            //
            // No HindsightBeforeTt: the hindsight depth rules applied to the
            // depth this test compares, as the reference orders them, lost
            // (-13.1 +/- 15.2 over 820 games, H0, 2026-10-04).
            if (entry.Depth >= depth && excluded == Move.None
                && (!UseTtNoPvCutoff || !pvWindow)
                && (!UseTtRule50Guard || board.HalfmoveClock < 96)
                && CanReuseTtScore(entry.Score, board.HalfmoveClock)
                && entry.Bound != BoundType.None)
            {
                int score = FromTT(entry.Score, ply);
                bool cut = entry.Bound == BoundType.Exact
                        || (entry.Bound == BoundType.LowerBound && score >= beta)
                        || (entry.Bound == BoundType.UpperBound && score <= alpha);
                if (cut)
                {
                    if (SearchStats) _stTtCut++;
                    if (UseTtCutoffHistory && !pvWindow && depth > 0 && score >= beta && ttMove != Move.None
                        && !ttMove.IsCapture && !ttMove.IsPromotion
                        && board.PieceTypeAt(ttMove.From) != PieceType.None
                        && (board.Occupancy(board.SideToMove) & (1UL << ttMove.From)) != 0)
                    {
                        // 1, 2, 5, 9, 14, 20 for depth 1..6+: about 0.56x of
                        // the depth-squared bonus a searched cutoff earns,
                        // capped where the reference's min(112 * depth, 695)
                        // caps.
                        int amt = (Math.Min(depth * depth, SearchParams.TtCutHistCap) * SearchParams.TtCutHistMul + 8) / 16;
                        Color stmTt = board.SideToMove;
                        _history.Add(stmTt, ttMove, amt);
                        if (ply > 0 && _stackPiece[ply - 1] >= 0)
                            _contHist[0].Add(_stackPiece[ply - 1], _stackTo[ply - 1],
                                ContinuationHistory.PieceIndex(stmTt, board.PieceTypeAt(ttMove.From)),
                                ttMove.To, amt);
                    }
                    return score;
                }
            }
        }

        // ---- Syzygy tablebase probe ----
        // A hit here is exact knowledge, so the node is finished: no search can
        // improve on it. Only when the fifty-move counter is zero, because the
        // tables answer "won" without regard to that rule and a win that needs
        // more plies than the counter allows is really a draw. Castling rights
        // are refused inside the prober for the same class of reason.
        // Guard ordered by selectivity, not by readability. The piece count is
        // the test that fails at practically every middlegame node, so it goes
        // first and short-circuits the rest; _tbMaxMen is 0 when no tablebases
        // are loaded, which disables the whole block with a single compare.
        // Measured: the previous ordering cost 3.5% NPS on positions that never
        // probe at all, which is pure loss.
        //
        // Skipped entirely when the ROOT was already resolved by the tables
        // (_rootInTb). A tablebase score is flat: every winning continuation
        // returns exactly TbWin - ply, so the search cannot rank them and keeps
        // whichever it happened to try first. In K+P vs K that made promoting to
        // a rook score identical to promoting to a queen - both simply "win" -
        // and the engine underpromoted. The root move list is already restricted
        // to DTZ-optimal moves at that point, so the win cannot be thrown away;
        // turning the probe off lets normal evaluation and mate distance pick
        // the fastest win among the moves the tables call equal.
        int pieceCount = System.Numerics.BitOperations.PopCount(board.AllOccupancy);
        // Ceiling from a tablebase LOSS at a PV node (TbPvCap): the truth is
        // "lost", but among lost moves the eval still knows which resists.
        // Infinity means no cap.
        int tbCeiling = Infinity;
        // TbDrawProbeAlways: the clock==0 gate below exists for the 50-move
        // rule's sake. That rule never turns a genuine draw into anything
        // else. It CAN turn a loss into a draw, exactly as it turns a win
        // into one (a loss whose zeroing move the counter reaches first is a
        // draw): the premise this comment shipped with, that a loss stays a
        // loss regardless of the clock, was false (corrected 2026-10-04).
        // So a loss probed here at a high clock may really be a fifty-move
        // draw; the behaviour is unchanged and measured as it is, and the
        // root, where the move is chosen, now ranks such losses by DTZ and
        // the clock (FilterRootMovesByTablebase). Gating draw recognition on
        // the clock as well was found 2026-09-23 investigating a real bot
        // game (a K+R vs K+R+B ending, WDL=0 confirmed against the tables
        // directly): with no captures for many plies the clock almost never
        // reads 0, so this node-level probe skipped nearly every node in a
        // long, quiet, tablebase-drawn endgame, and the search fell back to
        // the NNUE eval, which does not know this material shape and read a
        // stable, wrong -125 cp for a dead draw for 24 iterations straight.
        // Off: exactly the shipped guard. On: a proven draw or loss keeps
        // probing every node in range regardless of the clock; a win still
        // needs it at 0 (or the root already known lost) to respect the rule.
        bool tbClockOk = board.HalfmoveClock == 0 || _rootLostInTb;
        if (!_rootInTb
            && pieceCount <= _tbMaxMen
            && (pieceCount < _tbMaxMen || depth >= _tbMinProbeDepth)
            // A won root ranked by WDL alone probes at a zeroing clock only:
            // a win credited after a quiet move would not pull towards one.
            && (tbClockOk || (UseTbDrawProbeAlways && !_rootWdlOnlyWin)) && ply > 0
            && excluded == Move.None)
        {
            bool probed = ProbeWdlCached(board, out var wdlScore, out bool fromFile);

            // A probe that reached the file may have waited on the disk: the
            // tables are memory-mapped and a cold page is a blocking read,
            // while the regular stop check only runs every StopCheckInterval
            // nodes. Check the clock and the stop request right here, so a
            // stop waits for one probe at most (the reference forces a time
            // check at the next node for the same reason). Not the node
            // limit: fixed-node and fixed-depth searches stay identical.
            if (fromFile && (_cancellation.IsCancellationRequested || ElapsedMs >= _maxTimeMs))
                _stopped = true;

            if (probed)
            {
                // With the option on and the clock gate the only reason this
                // node was reached, a WIN cannot be trusted yet: skip it and
                // let the normal search continue instead of hard-returning a
                // win the fifty-move counter might not actually allow.
                if (UseTbDrawProbeAlways && !tbClockOk && wdlScore == Tablebases.WdlScore.Win)
                    goto SkipTbProbe;

                TbHits++;

                // With the fifty-move rule respected a cursed win is only a
                // draw; analysis that ignores the rule wants the real verdict.
                int wdl = (int)wdlScore;
                if (Syzygy50MoveRule)
                    wdl = wdl switch { 1 => 0, -1 => 0, _ => wdl };

                int tbScore = wdl > 0 ? TbWin - ply
                            : wdl < 0 ? -TbWin + ply
                            : 0;

                BoundType tbBound = wdl > 0 ? BoundType.LowerBound
                                  : wdl < 0 ? BoundType.UpperBound
                                  : BoundType.Exact;

                // The reference's PV exception (TbPvCap): a LOSS at a PV node
                // never hard-returns its flat band score - it becomes a
                // ceiling and the search keeps ranking the lost moves by what
                // the evaluation still sees. Without it the flat -TbWin+ply
                // rewards delaying TB ENTRY rather than the defeat, which is
                // how a lost engine lets a pawn promote instead of taking it.
                // The WDL-only won root needs the ceiling too: without it the
                // zeroing move loses its tablebase score in the PV re-search.
                bool capLoss = (UseTbPvCap || _rootWdlOnlyWin) && pvWindow
                               && tbBound == BoundType.UpperBound;

                // Only cut when the bound actually resolves the window; an
                // exact draw always does.
                if (!capLoss
                    && (tbBound == BoundType.Exact
                        || (tbBound == BoundType.LowerBound && tbScore >= beta)
                        || (tbBound == BoundType.UpperBound && tbScore <= alpha)))
                {
                    _tt.Store(board.ZobristKey, depth + 6, ToTT(tbScore, ply),
                              TTEntry.NoStaticEval, tbBound, Move.None,
                              isPv: pvWindow || (ttHit && entry.IsPv));
                    return tbScore;
                }

                if (capLoss)
                    tbCeiling = tbScore;
            }
        }
        SkipTbProbe:

        // ---- Internal Iterative Reductions ----
        // No TT move at a node that deserves real depth means either the
        // position was never searched or its entry was overwritten - move
        // ordering will be poor and the full depth is not worth its cost.
        // Search one ply shallower; if the node matters, a later (deeper)
        // visit will find a TT move waiting and search it properly.
        // The reference's placement (after the null move, from depth 6, PV
        // and expected cut nodes only) was measured and removed, IirReference
        // in the audit block of 2026-10-04.
        if (depth >= SearchParams.IirDepth && ttMove == Move.None && excluded == Move.None)
        {
            if (SearchStats) _stIir++;
            depth--;
        }

        // ---- Horizon: switch to quiescence instead of a raw evaluation ----
        if (depth <= 0)
        {
            // Quiescence counts this node itself; counted here as well, every
            // horizon node weighed double in nodes, nps and node limits.
            _nodes--;
            return Quiescence(board, alpha, beta, ply, genChecks: UseQsChecks,
                              pvHint: UsePvWindowEarly ? (pvWindowAtEntry ? 1 : 0) : -1);
        }

        // Only now, past every early return above. Same board, so the same
        // answer as computing it at the top - just not paid by the nodes that
        // never reach here.
        bool inCheck = board.IsInCheck();

        // Non-PV nodes are searched with a null window (beta == alpha + 1);
        // the aggressive prunings below only fire there, never on the principal
        // variation where a wrong cut would corrupt the reported line.
        // With PvWindowEarly, the window as received (see pvWindow above).
        bool nonPv = UsePvWindowEarly ? !pvWindowAtEntry : beta - alpha == 1;

        // "Is or has been on the PV": every PV node, plus any node whose TT
        // entry carries the flag from an earlier visit through the PV.
        // Stored back on every write so the mark survives re-searches.
        bool ttPv = !nonPv || (ttHit && entry.IsPv);

        // Static evaluation, reused by the forward-pruning heuristics. Skipped
        // in check (the position is not "quiet" and the eval is meaningless).
        // A TT hit serves the cached eval instead of running the evaluator
        // (the big 5F speedup: revisits pay one cluster read, not a full
        // evaluation); a miss caches what we compute in an eval-only entry so
        // the NEXT visit - often via IIR or a re-search - skips it too.
        int rawStaticEval;
        int staticEval;
        // How many centipawns the correction history moved this node's eval.
        // The LMR correction term reads its magnitude: a heavily corrected
        // eval is one the tables distrust, and the reference searches such
        // nodes deeper. Zero in check, where no eval exists.
        int correctionDelta = 0;
        if (inCheck)
        {
            rawStaticEval = 0;
            staticEval = 0;
        }
        else
        {
            if (ttHit && entry.StaticEval != TTEntry.NoStaticEval)
            {
                rawStaticEval = entry.StaticEval;
            }
            else
            {
                rawStaticEval = _evaluator.Evaluate(board);
                if (excluded == Move.None)
                    _tt.Store(board.ZobristKey, 0, 0, rawStaticEval,
                              BoundType.None, Move.None, ttPv);
            }

            int optimismTerm = OptimismTerm(board);
            staticEval = _corrections.Correct(board, rawStaticEval + optimismTerm,
                                              ContinuationCorrectionKey(ply));
            correctionDelta = staticEval - rawStaticEval - optimismTerm;
        }

        // The evaluation the reverse-futility test reads: the corrected static
        // eval, or a stored search score when its bound says it is a better
        // estimate (reference step 5). Never a mate or tablebase score, and
        // never in check. staticEval itself is untouched so improving, the
        // stack and the correction update keep reading the evaluation.
        int pruningEval = staticEval;
        if (UseTtEvalRefine && !inCheck && ttHit && entry.Bound != BoundType.None
            && CanReuseTtScore(entry.Score, board.HalfmoveClock))
        {
            int ttValue = FromTT(entry.Score, ply);
            // MateBound, deliberately. A review of 2026-09-21 tightened this to
            // TbScoreBound (the reference excludes decisive values here), but a
            // tablebase-band score stored for this very position is a proven
            // bound, reverse futility returning it is sound, and the same
            // tightening in quiescence stopped a tablebase win from reaching
            // the root (WonBandTieBreakTests). Kept as it was validated; the
            // "never a tablebase score" in the comment above means never an
            // unproven one. Node-identical without tablebases either way.
            if (Math.Abs(ttValue) < MateBound
                && (ttValue > staticEval
                        ? entry.Bound is BoundType.LowerBound or BoundType.Exact
                        : entry.Bound is BoundType.UpperBound or BoundType.Exact))
                pruningEval = ttValue;
        }

        // ---- Improvement / improving ----
        // How much our static eval gained over our previous position - two
        // plies back, or four when the previous position was a check. Feeds
        // the NMP entry margin as a value and everything else as the boolean
        // improving flag. The cold-start default (+83cp, the reference's 173
        // x0.48) assumes improving: near the root prunings stay conservative.
        // Strict semantics (5A, validated): no eval history means NOT
        // improving. The reference defaults to improving (+173) instead, but
        // that default relaxes LMR and LMP across every cold shallow node and
        // measurably bloats our tree (+36% at depth 15 with it in place).
        _stackEval[ply] = inCheck ? NoEval : staticEval;
        int improvement = inCheck ? 0
            : ply >= 2 && _stackEval[ply - 2] != NoEval ? staticEval - _stackEval[ply - 2]
            : ply >= 4 && _stackEval[ply - 4] != NoEval ? staticEval - _stackEval[ply - 4]
            : 0;
        bool improving = improvement > 0;

        // ---- Hindsight depth (HindsightDepth) ----
        if (UseHindsightDepth && !inCheck && excluded == Move.None && ply > 0
            && _stackEval[ply - 1] != NoEval)
        {
            int evalDelta = staticEval + _stackEval[ply - 1];
            int parentReduction = priorReduction;
            if (parentReduction >= SearchParams.HindsightUpRed && evalDelta < 0)
                depth++;
            else if (!ttPv && depth >= 2 && parentReduction > 0 && evalDelta > SearchParams.HindsightDownDelta)
                depth--;
        }

        // No razoring. Four shapes measured and none beat its absence (raw
        // margins -27.3, x0.48 margins -19.1, the same unverified +3.8 +/- 6.1
        // over 6,000 games without closing, the reference's verified probe on
        // a null window -8.2 +/- 13.0 H0 on 2026-09-20): reverse futility and
        // the parent futility already cover what razoring would, and the
        // quiescence probe costs more than it saves here. Removed 2026-09-20.
        //
        // A fifth shape, restored on 2026-09-21 by the re-investigation,
        // corrected every gap the four had: the TT-refined eval reverse
        // futility and the reference use, the depth-0 quiescence with its
        // first-ply quiet checks, and the current reference's direct return
        // of the full window's quiescence value, margins 483 + 318 * depth^2
        // x0.48. Measured -13.0 +/- 21.3 over 406 games (LLR -1.52) against
        // v5.9.15 and removed again on 2026-09-22: the razoring line is closed.

        // ---- Reverse futility pruning (a.k.a. static null move) ----
        // If our static eval is so far above beta that even conceding a healthy
        // margin per remaining ply keeps us above it, the opponent will avoid
        // this line - return without searching. Only at shallow depth and away
        // from mate scores, where the static eval is a trustworthy proxy.
        // An improving eval is trending up and can be trusted one depth-step
        // sooner (reference: margin x (depth - improving)); the parent move's
        // statScore leans on the margin - after a well-reputed parent move the
        // cut comes easier, after a maligned one it needs more headroom.
        // With PruneLossGuard, beta must also sit above the tablebase-LOSS
        // band (reference !is_loss(beta); sweep find, 2026-09-21): the old
        // |beta| < MateBound lets a beta inside the loss band through. Behind
        // the switch because it is NOT node-identical with tablebases loaded:
        // the TbWinTieBreak root probe searches its children on a window at
        // -TbWin, where reverse futility used to fire (review, 2026-09-21).
        // No table-move guard (RfpTtMoveGuard, reference step 8: reverse
        // futility only when the table holds no move or a capturing one):
        // -11.1 +/- 14.3 over 1,002 games at 100,000 nodes, H0 (2026-09-08).
        // The reference pairs the guard with a margin a third the size of ours
        // (x0.48) that runs to depth 18; ours asks 85 a ply up to depth 6 and
        // cuts only the clear cases, so the guard only gave up sound cuts.
        // Removed 2026-09-22.
        // Margins: SearchParams.RfpMargin per ply, RfpImproving off it when
        // improving (85 and 85 before the 2026-10-05 tune: the old
        // 85 x (depth - improving)).
        if (!inCheck && nonPv && depth <= SearchParams.RfpDepth
            && (UsePruneLossGuard ? beta > -TbScoreBound : beta > -MateBound) && beta < MateBound
            && (excluded == Move.None || UseSingularRfp)
            && pruningEval >= beta
            && pruningEval - SearchParams.RfpMargin * depth + (improving ? SearchParams.RfpImproving : 0)
               - (ply > 0 ? _stackStatScore[ply - 1] : 0) / SearchParams.RfpStatDiv >= beta)
            return pruningEval;

        // ---- Null Move Pruning (with verification search) ----
        // "Pass" the turn: if the opponent moving twice in a row still cannot
        // bring us below beta, no real move will either - prune the branch.
        // Reference entry condition: non-PV only, never in check or right
        // after another null (the position must re-anchor between passes),
        // never without non-pawn material (zugzwang), only when the static
        // eval clears beta by a margin that shrinks with depth and improvement
        // and grows with complexity, and not while the parent move's statScore
        // says the parent is already refuting everything cheaply. During a
        // verification search the verifying side cannot null again below
        // nmpMinPly (a false null cutoff must not verify itself).
        // Entry: the previously validated shape (any node at depth >= 3, no
        // eval precondition - a cheap probe everywhere). The reference gates
        // entry on staticEval >= beta plus a depth/improvement/complexity
        // margin and a statScore filter; measured here, that gating grows the
        // tree ~30% at equal tactics because our classical eval is noisy
        // relative to the search - probes at eval-below-beta nodes keep
        // finding real cutoffs the gate would forbid.
        // REVISITED WITH NNUE (2026-08-25): the answer did not change. With
        // the NNUE eval and its correction history, the gate still grows the
        // tree 32.7% at depth 9 over 50 positions (2,656,282 vs 2,000,995
        // nodes). MEASURED AND REMOVED (2026-09-19/20, 100,000 fixed nodes
        // against v5.9.11): the gate alone H0, -27.6 +/- 20.6 over 505 games;
        // the gate used the reference's way, licensing R = 7 + depth/3 at cut
        // nodes that clear it with the probe-everywhere entry kept elsewhere,
        // a flat 0.496 over 964. The below-beta probes earn their keep, and a
        // deeper probe where the eval is comfortable buys nothing at these
        // node counts. The third shape gated only the band below beta
        // (eval >= beta - 25): -3.5 over 1,217, LLR -2.02, removed 2026-09-22.
        // The reference's whole null-move subsystem as one package (quiet
        // checks at the first quiescence ply, R = 7 + depth/3, and the
        // cut-node entry gate) was measured twice and removed 2026-09-22: on
        // 2026-09-01 with the raw gate H0, -23.2 [-41.4, -5.2], LLR -3.33
        // over 614 games and +67% fixed-depth nodes; re-measured on the
        // corrected x0.48 gate (6/23/175) against v5.9.16, flat, -0.3 +/-
        // 13.1 over 1,119 games (LLR -1.19). The reference affords that shape
        // only inside its whole tree; this one is at a measured local optimum.
        // PruneLossGuard also covers the reference's !is_loss(beta) here: no
        // null probe when beta is a mated or tablebase-lost score. Not
        // node-identical even without tablebases (mated betas occur in any
        // search that has seen a mate), so it is measured with the option.
        if (allowNull && !inCheck && depth >= SearchParams.NmpMinDepth && ply > 0 && excluded == Move.None
            && (!UsePruneLossGuard || beta > -TbScoreBound)
            && (!UseNmpNonPvOnly || nonPv)
            && (!UseNmpCutNodeOnly || cutNode)
            && board.HasNonPawnMaterial(board.SideToMove)
            && (ply >= _nmpMinPly || board.SideToMove != _nmpColor))
        {
            // Reduction: the previously validated shape (child depth
            // depth - 3 - depth/4). The reference's deeper dynamic R
            // (min((eval-beta)/168, 7) + depth/3 + 4 - (complexity > 861))
            // is DEFERRED to 5C+: its null probes bottom out in quiescence
            // across depths 3-7, and OUR quiescence is captures-only - the
            // reference's generates CHECKS at the first qs ply, which is what
            // keeps its shallow null cutoffs tactically safe (measured here:
            // WAC 249-251/300 vs 257-259 with the old R, and verification
            // onset at 8 neither recovers the tactics nor keeps the nodes).
            // SearchParams.NmpBase + depth / NmpDepthDiv (3 + depth / 4).
            int r = SearchParams.NmpBase + depth / SearchParams.NmpDepthDiv;
            // NmpEvalR: the reference's eval-proportional term on our base R,
            // (eval - beta) / 168 in its units, 81 here (NmpEvalDiv), at most
            // three plies.
            if (UseNmpEvalR && pruningEval > beta)
                r += Math.Min((pruningEval - beta) / SearchParams.NmpEvalDiv, 3);
            // histstats instrument (armed only by the histstats command).
            int nmpBucket = -1;
            long nmpNodes0 = 0;
            if (_nmpStatsTries != null)
            {
                nmpBucket = NmpBucket(pruningEval - beta, depth);
                nmpNodes0 = _nodes;
            }

            _stackPiece[ply] = -1; // No usable "previous move" for the child.
            _stackMove[ply] = Move.None;
            _stackVictim[ply] = 6;
            _stackReduction[ply] = 0;
            _stackStatScore[ply] = 0;
            _stackMoveCount[ply] = 0;
            if (SearchStats) _stNullTry++;
            _incremental?.PushNull();
            board.MakeNullMove();
            _tt.Prefetch(board.ZobristKey);
            int nullScore = -Negamax(board, depth - r, -beta, -beta + 1,
                                     ply + 1, allowNull: false, cutNode: false);
            board.UnmakeNullMove();
            _incremental?.Pop();

            if (nmpBucket >= 0)
            {
                _nmpStatsTries![nmpBucket]++;
                _nmpStatsProbeNodes![nmpBucket] += _nodes - nmpNodes0;
            }

            if (_stopped)
                return 0;

            if (nullScore >= beta && nullScore < TbScoreBound)
            {
                if (SearchStats) _stNullCut++;
                // Mate-range null scores never cut (the guard above): a mate
                // "found" after passing a move is exactly the unproven kind -
                // falling through to the real search keeps forced mates visible
                // at the depth they deserve (measured: the reference's cap-to-
                // beta hid a WAC mate-in-4 through depth 17 on our search).
                // Tablebase-band scores are excluded for the same reason
                // (audit 2026-09-08: the guard stopped at MateBound, so a null
                // move could "prove" a tablebase win). The reference tests
                // is_win, which covers both bands. Node-identical without
                // tablebases, where no such score exists.

                // Shallow nodes trust the null cutoff outright; so does any
                // node inside a verification search (no recursive verifying).
                if (_nmpMinPly > 0 || (Math.Abs(beta) < MateBound && depth < SearchParams.NmpVerifyDepth))
                {
                    if (nmpBucket >= 0) _nmpStatsCuts![nmpBucket]++;
                    return nullScore;
                }

                // High depth: verify with a real reduced search on the SAME
                // position, null moves disabled for us until past nmpMinPly.
                _nmpMinPly = ply + 3 * (depth - r) / 4;
                _nmpColor = board.SideToMove;
                // cutNode false, as the reference verifies (search.cpp step 9).
                // Nothing reads cutNode at the default settings, so this label
                // changes no node count (sweep find, 2026-09-21).
                int v = Negamax(board, depth - r, beta - 1, beta, ply, allowNull: false,
                                cutNode: false);
                _nmpMinPly = 0;

                if (_stopped)
                    return 0;
                if (v >= beta)
                {
                    if (nmpBucket >= 0) _nmpStatsCuts![nmpBucket]++;
                    return nullScore;
                }
            }

            // The probe did not end the node: what the node costs from here
            // is what a successful probe would have saved (histstats).
            if (nmpBucket >= 0)
            {
                nmpFailBucket = nmpBucket;
                nmpFailNodes0 = _nodes;
            }
        }

        // ImprovingAboveBeta (reference: improving |= staticEval >= beta, right
        // after the null move and before ProbCut): a node whose corrected eval
        // already clears beta is not treated as worsening by ProbCut's margin
        // and depth, LMP's count or LMR's extra ply.
        if (UseImprovingAboveBeta && !inCheck && staticEval >= beta)
            improving = true;

        // ---- ProbCut ----
        // A promising capture may prune this node only after passing both a
        // qsearch filter and a regular reduced search. The depth floor is the
        // critical correction: no cutoff may rest on qsearch alone.
        int probBeta = beta + SearchParams.ProbCutMargin
                     - (improving ? SearchParams.ProbCutImproving : 0);
        // Decisive windows - mate OR tablebase band - are excluded, as the
        // reference's is_decisive does (audit 2026-09-08: the guard stopped
        // at MateBound, and a window inside the tablebase-loss band let a
        // capture's reduced search return a heuristic score minus the margin
        // for a position the tables call lost). Node-identical without
        // tablebases.
        if (!inCheck && depth >= 3 && excluded == Move.None
            && Math.Abs(beta) < TbScoreBound
            && !(ttHit && entry.Bound != BoundType.None
                 && FromTT(entry.Score, ply) < probBeta))
        {
            int probCutDepth = Math.Max(depth - (improving ? 5 : 3), 1);
            MoveList captures = _moveLists[ply];
            MoveGenerator.GeneratePseudoLegalMoves(board, captures, capturesOnly: true);
            MovePicker.OrderCaptures(captures, board, _captureHistory);
            Color mover = board.SideToMove;
            ulong probLegalityMask = 0; // Built at the first move made.

            for (int i = 0; i < captures.Count; i++)
            {
                Move move = captures[i];

                if (move.IsPromotion && move.Flag is not (MoveFlag.PromoQueen or MoveFlag.PromoQueenCapture))
                    continue;

                // The exchange must be capable of bridging the gap between the
                // static evaluation and the deliberately higher ProbCut bar.
                // The simplified SEE intentionally cannot model the material
                // gain of promotion. Queen promotions are therefore always
                // admitted, as they were before the gap-based SEE gate.
                if (!PassesProbCutSeeGate(board, move, probBeta - staticEval))
                    continue;

                // Read the MOVING piece before the move is made, exactly as the
                // root and the main move loop do. Reading it off the
                // destination afterwards returns the PROMOTED piece for a
                // promotion, so a queen promotion filed its continuation
                // history under Queen while every other path files the same
                // move under Pawn - the split key this file warns about at
                // ContinuationCorrectionKey, and it is silent when it happens.
                int movedPiece = ContinuationHistory.PieceIndex(mover, board.PieceTypeAt(move.From));
                int probVictim = move.IsCapture ? CaptureHistory.VictimIndex(board, move) : 6;
                if (probLegalityMask == 0)
                    probLegalityMask = board.LegalityTestMask(inCheck);
                bool testLegality = Board.NeedsLegalityTest(move, probLegalityMask);
                _incremental?.PushMove(board, move);
                board.MakeMove(move);
                _tt.Prefetch(board.ZobristKey);
                if (testLegality && board.IsSquareAttacked(board.KingSquare(mover), board.SideToMove))
                {
                    board.UnmakeMove();
                    _incremental?.Pop();
                    continue;
                }
            _incremental?.CompleteThreatDelta(board);
                _stackPiece[ply] = movedPiece;
                _stackTo[ply] = move.To;
                _stackMove[ply] = move;
                _stackVictim[ply] = probVictim;
                _stackReduction[ply] = 0;
                _stackStatScore[ply] = 0;
                _stackMoveCount[ply] = 0;

                int score = -Quiescence(board, -probBeta, -probBeta + 1, ply + 1);
                // No null move in the ProbCut child (ProbCutAllowNull): +0.7
                // +/- 7.4 over 3,892 games at 100,000 nodes, H0 (2026-09-08),
                // and 0.2% more nodes at depth 11. The reference's child cannot
                // pass its own null entry, since its stand-pat already sits
                // below its beta, so the probe was one it never makes.
                // Removed 2026-09-22.
                if (score >= probBeta)
                    score = -Negamax(board, probCutDepth, -probBeta, -probBeta + 1,
                                     ply + 1, allowNull: false, cutNode: !cutNode);

                board.UnmakeMove();
                _incremental?.Pop();

                if (_stopped)
                    return 0;
                if (score >= probBeta)
                {
                    _tt.Store(board.ZobristKey, probCutDepth + 1, ToTT(score, ply),
                              rawStaticEval, BoundType.LowerBound, move, ttPv);

                    // Reduced searches do not establish mate/TB scores.
                    if (Math.Abs(score) < TbScoreBound)
                    {
                        if (nmpFailBucket >= 0) RecordNmpAfterFail(nmpFailBucket, nmpFailNodes0);
                        return score - (probBeta - beta);
                    }
                }
            }
        }

        // A sufficiently deep TT lower bound far above beta can provide the
        // same evidence without repeating the capture probe.
        int smallProbBeta = beta + SearchParams.SmallProbCutMargin;
        // Depth >= 1 is not redundant. Quiescence now writes its own results at
        // depth 0 with a real bound, and at depth 4 the "depth - 4" test alone
        // would let a quiescence score - a truncated, captures-only search -
        // stand in for a ProbCut verification. Only entries from a real search
        // qualify here.
        // SmallProbCutExact: an Exact entry is a lower bound too (the
        // reference tests the lower-bound bit, which Exact carries).
        if (!inCheck && excluded == Move.None && ttHit
            && (entry.Bound == BoundType.LowerBound
                || (UseSmallProbCutExact && entry.Bound == BoundType.Exact))
            && entry.Depth >= 1 && entry.Depth >= depth - 4
            && Math.Abs(beta) < TbScoreBound)
        {
            int ttScore = FromTT(entry.Score, ply);
            if (ttScore >= smallProbBeta && Math.Abs(ttScore) < TbScoreBound)
            {
                if (nmpFailBucket >= 0) RecordNmpAfterFail(nmpFailBucket, nmpFailNodes0);
                return smallProbBeta;
            }
        }
        // ---- Singular extension detection ----
        // A TT move whose stored score is trustworthy gets a verification
        // search: all OTHER moves are searched shallower against a lowered
        // window. If none comes close, the TT move is "singular" - the only
        // move holding the position - and deserves an extra ply, because
        // getting forced lines right is what wins/saves games.
        // REBUILT 2026-08-14 against the reference source, because the version
        // that lived here implemented about a quarter of the mechanism and the
        // block was then buried on four SPRTs (worst -19.7) as "singular does
        // not work in this engine". What was actually measured:
        //
        //   - the margin was `2 * depth`, an invented number. The reference uses
        //     `(59 + 66 * (ttPv && !PvNode)) * depth / 63`, which at depth 8 is
        //     7.5 against this engine's 16. Twice the margin puts singularBeta
        //     twice as far below the TT score, so `score < singularBeta` almost
        //     never held and the extension almost never fired. The rebuild ported
        //     that margin raw, which was wrong: singularBeta is compared to a
        //     search value, so the margin is eval-valued and takes the 0.48
        //     scale (UseSingularTight's second form carries it at x0.48).
        //   - MULTI-CUT was missing entirely. That is not an extension at all, it
        //     is pruning: when the verification search fails high over beta the
        //     whole subtree returns immediately. Very likely the larger half of
        //     the mechanism's value, and it was simply absent.
        //   - NEGATIVE extensions were missing: when the move is probably not
        //     singular, the reference REDUCES it by 2 or 3 plies.
        //   - double and triple extensions were missing.
        //   - the depth gate was 8 flat instead of 6 + ttPv.
        //
        // Two terms of the reference's double/triple margins are dropped because
        // this engine has no equivalent: its raw correction value and its ttMove
        // history. Both enter as subtractions, so dropping them makes the margins
        // slightly larger and the double/triple tiers fire slightly LESS often.
        // Conservative in the right direction, and recorded rather than hidden.
        int singularExtension = 0;

        // The depth the CHILD is searched at is fixed here, before the singular
        // block can touch `depth`.
        //
        // The reference assigns `newDepth = depth - 1` at its line 1139, does
        // `depth++` inside the singular hit at 1253, and only then adds the
        // extension at 1291 - so its increment reaches the later uses of depth
        // (the LMR table lookup, the pruning gates) and never the child. This
        // engine computes newDepth further down, past the block, so without
        // this snapshot the increment leaked in and every singular hit extended
        // one ply MORE than intended. Found by reading the source line numbers
        // rather than the logic, and before the SPRT rather than after it.
        int depthBeforeSingular = depth;
        // 5E REVERTED TO THE v5.0.1 BLOCK, and this is a measurement result
        // rather than a change of mind.
        //
        // The rebuilt version added the reference's margin, its lowered gate,
        // double and triple tiers, multi-cut and negative extensions. Measured
        // against v5.0.1 at 10+0.1, every configuration lost:
        //
        //     full                    -13.1 [-28.5, +2.2]  H0 in 743 games
        //     + whole-node deepening  -28.6 [-54.5, -3.0]
        //     without multi-cut       -20.4 [-43.1, +2.1]
        //
        // Auditing the port against the source found two real divergences and
        // neither explains it: newDepth's base (fixed, measured WORSE) and ttPv
        // preservation under exclusion (fixed, inert at 10 nodes in 371,000).
        // Root guard, verification depth, the TT-write guard, null move under
        // exclusion, both margins and the gate all match.
        //
        // What the instrument says instead: multi-cut prunes 44% of eligible
        // nodes and does NOT respond to the margin or to the gate (43.4% at gate
        // 6, 44.1% at 8, 48.2% at 9). At 44% of nodes where the TT expects a
        // fail-high, a half-depth search WITHOUT that move fails high anyway.
        // That is a statement about move ordering, not about extensions, so this
        // block gets re-measured after the killers and counter reform and not
        // before. The knobs to do it with are on branch bisect-5x.
        //
        // UseSingularTight brings back the pruning half on its own terms (see
        // the field): multi-cut and the -3/-2 reductions, at the x0.48 margin,
        // with the TT move preserved on fail-low and the cutNode labels fixed.
        // Gate >= 6 keeps the TT move's child depth >= 2 even at -3. The
        // pseudo-legality guard is new: the reference runs this block only
        // for a TT move that reached its move loop, and multi-cut returns on
        // the verification's word, so a colliding non-move must not get here.
        bool sg = UseSingularTight;
        if (depth >= (sg ? 6 + (ttPv ? 1 : 0) : SearchParams.SeDepth) && excluded == Move.None && ttMove != Move.None
            && ttHit && entry.Depth >= depth - 3 && entry.Bound != BoundType.UpperBound
            && CanReuseTtScore(entry.Score, board.HalfmoveClock)
            && (!sg || (MoveGenerator.IsPseudoLegal(board, ttMove) && !IsShuffling(board, ttMove, ply))))
        {
            int ttScore = FromTT(entry.Score, ply);
            // Decisive (mate or tablebase) stored scores are not singular
            // material: the reference tests !is_decisive here too.
            if (Math.Abs(ttScore) < TbScoreBound)
            {
                // Reference margin (59 + 66 * (ttPv && !PvNode)) * depth / 63, x0.48:
                // singularBeta is compared to a search value, so it is eval-valued.
                // The shipped form's 2 * depth is SearchParams.SeMargin in 16ths.
                int singularBeta = sg ? ttScore - (28 + (ttPv && nonPv ? 32 : 0)) * depth / 63
                                      : ttScore - SearchParams.SeMargin * depth / 16;
                int score = Negamax(board, (depth - 1) / 2, singularBeta - 1, singularBeta,
                                    ply, allowNull: false, cutNode: cutNode, excluded: ttMove);
                if (_stopped)
                    return 0;
                if (SearchStats && sg) _stSgProbe++;

                if (score < singularBeta)
                {
                    singularExtension = 1;
                    if (UseSingularDouble && nonPv && dblBase <= 6 && score < singularBeta - 36)
                        singularExtension = 2;
                    if (SearchStats && sg) _stSgExt++;
                }
                else if (sg && score >= beta && Math.Abs(score) < TbScoreBound)
                {
                    // Multi-cut: without the TT move the node still fails high,
                    // so more than one move refutes it. Return the soft bound.
                    if (SearchStats) _stSgMultiCut++;
                    if (nmpFailBucket >= 0) RecordNmpAfterFail(nmpFailBucket, nmpFailNodes0);
                    return score;
                }
                // Negative extensions: other moves reach singularBeta, so the
                // TT move is not singular, but no multi-cut was taken; it is
                // searched shallower in favour of the rest.
                else if (sg && ttScore >= beta)
                {
                    singularExtension = -3;
                    if (SearchStats) _stSgNeg3++;
                }
                else if (sg && cutNode)
                {
                    singularExtension = -2;
                    if (SearchStats) _stSgNeg2++;
                }
            }
        }

        // ---- Staged move picking ----
        // Legality is checked lazily at make time (like quiescence does), and
        // generation itself is staged so a node that cuts off early never pays
        // for moves it does not reach:
        //   stage 0: the TT move alone, vetted by IsPseudoLegal - no generation.
        //   stage 1: captures/promotions, sorted; served while SEE-good.
        //   stage 2: quiet moves (sorted with any unserved losing captures,
        //            which sink to the very end by score band).
        // The order served is identical to the old full-sort ordering.
        MoveList moves = _moveLists[ply];
        moves.Clear();
        if (SearchStats) _stLoop++;
        bool ttServed = ttMove != Move.None && MoveGenerator.IsPseudoLegal(board, ttMove);
        if (ttServed)
        {
            moves.Add(ttMove);
            if (SearchStats) _stTtServed++;
        }

        // If the TT's best move is itself a capture, quiet alternatives are less
        // likely to be the refutation, so late quiets are reduced one extra ply
        // in the LMR block below. Gated on ttServed so the flag is known coherent
        // with this position (pseudo-legality already validated), matching the
        // reference's capture_stage(ttMove) rather than a stale stored flag.
        bool ttCapture = ttServed && (ttMove.IsCapture || ttMove.IsPromotion);

        // Previous-move context for counter moves and continuation history
        // (absent at the root or right after a null move).
        int prevPiece = ply > 0 ? _stackPiece[ply - 1] : -1;
        int prevTo = prevPiece >= 0 ? _stackTo[ply - 1] : 0;
        Move counterMove = prevPiece >= 0 ? _counterMoves[(prevPiece * 64) + prevTo] : Move.None;

        // The reference reads distances 1, 2, 3, 4 and 6 here. This engine
        // WRITES distance 1 only (see _contHist), so that is the one distance
        // read: the other four were lookups into tables that are always zero.
        var contHist = new ContinuationContext(
            prevPiece >= 0 ? _contHist[0] : null, prevPiece, prevTo);

        Color stm = board.SideToMove;
        int originalAlpha = alpha;
        Move bestMove = Move.None;
        int bestScore = -Infinity;
        int searched = 0;
        // The reference's moveCount: every move that reaches the pruning
        // tests counts, pruned or searched (searched counts only the made
        // ones). Counted before the ladder; a move the lazy legality test
        // rejects is uncounted again, so searched moves and moves in check
        // (where the whole ladder is off) are exact. A move the ladder prunes
        // is counted without ever being made, so outside check the count can
        // still include a rare pseudo-legal move that was illegal.
        // Read by PriorFailLowBonus (via _stackMoveCount) and by
        // ReducedFutilityRefDepth's reduced depth.
        int moveCount = 0;
        int quietsSearched = 0;
        int quietsPruned = 0;    // removed by HistoryPrune (HistoryPruneCounts)
        ulong legalityMask = 0;  // See Board.LegalityTestMask; built at the first move made.
        bool skipQuiets = false; // pruning ladder: LMP at every depth
        int stage = 0; // 0 = only TT move in the list, 1 = captures appended, 2 = quiets appended
        // Direct-check masks for the futility exemption, built on first use.
        bool checkMasksReady = false;
        ulong pawnCheck = 0, knightCheck = 0, bishopCheck = 0, rookCheck = 0;

        // Quiet moves actually searched at this node, kept so that a later
        // beta cutoff can punish them (history malus): they had their chance
        // before the cutoff move and did not refute.
        // Per-ply slices of a preallocated buffer, not stackalloc. A stackalloc
        // is ZERO-INITIALISED on every call - 224 bytes here, at every node, for
        // data that is always written before it is read. The per-ply aliasing is
        // the same one _moveLists already relies on and is safe for the same
        // reason: the singular verification search runs at this same ply but
        // returns before the move loop below writes anything, and every read is
        // bounded by the local count.
        Span<Move> triedCaptures = _triedCaptures.AsSpan(ply * MaxTriedCaptures, MaxTriedCaptures);
        int triedCaptureCount = 0;
        Span<Move> triedQuiets = _triedQuiets.AsSpan(ply * MaxTriedQuiets, MaxTriedQuiets);
        int triedQuietCount = 0;
        // In check, the moves that cannot answer it (see EvasionTargets) are
        // dropped before they are counted, scored or made. Every one of them
        // used to be made, found illegal and unmade, with its history read and
        // its accumulator pushed on the way.
        ulong evasionTargets = inCheck ? EvasionTargets(board, stm) : ~0UL;

        for (int i = 0; ; i++)
        {
            // Stage transitions: generate the next batch when the list runs
            // out, or when serving is about to reach a losing capture (those
            // must wait until after the quiets). Loops because a stage can
            // come up empty (no captures / no quiets).
            bool exhausted = false;
            while (true)
            {
                // Lazy SEE: a capture is tested only when it is next to be
                // served; a losing one moves to the back of the list and its
                // successor takes this index.
                if (stage == 1 && i < moves.Count
                    && MovePicker.DemoteIfLosing(moves, i, board, UseGoodCaptureSlack))
                    continue;
                if (i < moves.Count && (stage != 1 || moves.Scores[i] >= 0))
                    break;
                if (stage == 0)
                {
                    stage = 1;
                    MoveGenerator.AppendCaptureMoves(board, moves);
                    MovePicker.ScoreAndSortCapturesLazy(moves, i, board, _captureHistory);
                }
                else if (stage == 1)
                {
                    stage = 2;
                    int quietsFrom = moves.Count;
                    MoveGenerator.AppendQuietMoves(board, moves);
                    MovePicker.ScoreAndSortQuiets(moves, quietsFrom, sortFrom: i, board,
                        _killers, _history, ply, contHist, counterMove,
                        depth, UseLosingCaptureOrder);
                }
                else
                {
                    exhausted = true;
                    break;
                }
            }
            if (exhausted)
                break;

            Move move = moves[i];
            if (ttServed && i > 0 && move == ttMove)
                continue; // The generators re-emit the TT move; already served.
            if (move == excluded)
                continue; // Singular verification searches everything BUT this.
            if (inCheck && CannotEvade(board, move, evasionTargets))
                continue;
            moveCount++;
            bool isQuiet = !move.IsCapture && !move.IsPromotion;

            // NOTE for whoever ports the reference's lmrDepth-scaled pruning
            // margins: an `lmrDepth` used to be estimated here - a full
            // LmrReductions lookup plus two conditionals and a division, on
            // every move - and NOTHING read it. It existed for the reshape the
            // futility block below documents as deferred, and was left behind
            // when that was cut. Recompute it here if the reshape is ever
            // attempted; until then it is pure cost.

            // ---- THE PRUNING LADDER (UsePruningLadder only) ----
            // The reference's step-14 family, ported as one coherent unit with
            // its own lmrDepth. Divergences, all deliberate and visible:
            // capture futility is omitted in v1 (its givesCheck exemption has
            // no cheap test at this point in our loop, and pruning checking
            // captures on eval alone is exactly the mate-hiding failure the
            // old note below records); the quiet history sum uses level-0
            // continuation plus butterfly (pawn history is closed on
            // measurement here); and the parent-futility fail-soft bestValue
            // update is dropped, keeping prune-only semantics.
            //
            // THIRD FORM (2026-09-20), after two H0s (-8.8 over 1,303 and
            // -13.7 over 938 without the futility rung): both earlier forms
            // carried the reference's constants in the reference's UNITS on
            // this engine's values. Every SEE margin was in a material scale
            // twice ours, the continuation bar (-4136 per ply) sat below any
            // value this engine's tables reach, so that rung never fired,
            // and the history-to-lmrDepth divisor (4096) turned a term that
            // moves the reference's reduced depth by whole plies into one
            // that moved ours by nothing. This form keeps the shapes and
            // converts each unit as the value-scale rule says: SEE margins
            // x0.48, the continuation bar measured at the site (shared with
            // HistoryPrune), the divisor at the measured 0.28x, the
            // butterfly weighted 69/32 as the reference weights it, the
            // missing 127 * !bestMove term restored, the reduced depth fed
            // to the futility margin unclamped as the reference feeds it,
            // and the last-piece exemption made the reference's (alpha below
            // a draw AND the mover is the last non-pawn piece) instead of
            // "alpha below a draw", which switched the capture rung off in
            // most of every losing search. The best-score guard is the
            // reference's !is_loss(bestValue): the old |bestScore| < MateBound
            // let the tablebase-loss band through and refused a found win.
            if (UsePruningLadder && searched > 0 && !inCheck
                && Math.Abs(alpha) < MateBound && bestScore > -TbScoreBound
                && board.HasNonPawnMaterial(stm))
            {
                if (searched >= (3 + depth * depth) / (2 - (improving ? 1 : 0)))
                    skipQuiets = true;

                if (isQuiet && skipQuiets)
                    continue;

                int ladLmrDepth = Math.Max(0, depth - 1
                    - LmrReductions[(Math.Min(depth, 63) * 64) + Math.Min(searched, 63)] / LmrScale);
                int ladPiece = ContinuationHistory.PieceIndex(stm, board.PieceTypeAt(move.From));

                if (move.IsCapture && !move.IsPromotion)
                {
                    var victim = move.Flag == MoveFlag.EnPassant
                        ? PieceType.Pawn : board.PieceTypeAt(move.To);
                    int captHist = _captureHistory.Get(ladPiece, move.To, (int)victim);
                    // SEE pruning for captures, margin grown by depth and eased
                    // by the capture's own reputation (reference 177 * depth +
                    // captHist * 34 / 1024 in its material units; x0.48 here).
                    // The stalemate-sacrifice exemption: never prune away our
                    // last piece when a draw still beats alpha. A king move is
                    // never that piece (the king is outside the count, so it
                    // used to pass for the last piece beside a lone minor).
                    int margin = 85 * depth + captHist * 16 / 1024;
                    bool lastPiece = board.PieceTypeAt(move.From) != PieceType.Pawn
                        && board.PieceTypeAt(move.From) != PieceType.King
                        && Bitboard.PopCount(board.Occupancy(stm)
                            & ~board.Pieces(stm, PieceType.Pawn)
                            & ~board.Pieces(stm, PieceType.King)) == 1;
                    if ((alpha >= 0 || !lastPiece)
                        && !StaticExchangeEvaluator.IsAtLeast(board, move, -margin))
                        continue;
                }
                else if (isQuiet && GivesDirectCheck(board, move))
                {
                    // A quiet check goes to the reference's capture-or-check
                    // branch: never the history or futility rungs, only SEE
                    // against the capture margin (no capture history for a
                    // quiet, so the depth term alone). Direct checks only, the
                    // test this file already uses. Missed by the third form's
                    // first write and caught in review before its measurement
                    // (2026-09-21).
                    bool lastPieceQ = board.PieceTypeAt(move.From) != PieceType.Pawn
                        && board.PieceTypeAt(move.From) != PieceType.King
                        && Bitboard.PopCount(board.Occupancy(stm)
                            & ~board.Pieces(stm, PieceType.Pawn)
                            & ~board.Pieces(stm, PieceType.King)) == 1;
                    if ((alpha >= 0 || !lastPieceQ)
                        && !StaticExchangeEvaluator.IsAtLeast(board, move, -85 * depth))
                        continue;
                }
                else if (isQuiet && (nonPv || UsePvQuietPrune))
                {
                    int ladCont = prevPiece >= 0
                        ? _contHist[0].Get(prevPiece, prevTo, ladPiece, move.To) : 0;

                    // Continuation-history pruning: a quiet the tables hate is
                    // not worth a search at shallow depth. Bar measured at the
                    // site (HistoryPruneScale), not the reference's -4136.
                    if (ladCont < -HistoryPruneScale * depth)
                        continue;

                    // The reference adds 69/32 of the butterfly entry and
                    // divides by a per-depth divisor near 3000 in its units;
                    // 0.28x of that (the measured ratio of this engine's
                    // history ranges) is 840, rounded to the power of two.
                    int ladHist = ladCont + 69 * _history.Get(stm, move) / 32;
                    int ladAdjusted = ladLmrDepth + ladHist / 1024;

                    // Parent futility on the REDUCED depth, the reshape the old
                    // note defers, with the reduced depth fed UNCLAMPED as the
                    // reference feeds it (a badly reputed move prunes harder).
                    // The reference's 127 * !bestMove is a CONSTANT 127 here:
                    // its bestMove only records alpha-raisers, and at a non-PV
                    // node raising alpha is a cutoff, so at this branch it is
                    // always none. The first write of the third form tested
                    // this engine's bestMove, which records the best TRIED
                    // move and is never none once a move was searched, so the
                    // term never fired (sweep find, 2026-09-21; the SPRT run
                    // on that build was stopped and kept as *_bug127). The
                    // pruned move's value is bounded by the futility value, so
                    // the node's fail-low bound is raised to it, never across
                    // a decisive score (reference step 14).
                    int ladFutility = staticEval + 39 + 127 + 119 * ladAdjusted
                        + 90 * (staticEval > alpha ? 1 : 0);
                    if (UsePruningLadderFutility && ladAdjusted < 12 && ladFutility <= alpha)
                    {
                        if (bestScore <= ladFutility && Math.Abs(bestScore) < TbScoreBound
                            && ladFutility < TbScoreBound)
                            bestScore = ladFutility;
                        continue;
                    }

                    ladAdjusted = Math.Max(ladAdjusted, 0);
                    if (!StaticExchangeEvaluator.IsAtLeast(board, move,
                            -11 * ladAdjusted * ladAdjusted))
                        continue;
                }
            }

            // ---- Forward pruning of quiet moves (shallow, non-PV, not in
            //      check, at least one move already searched so a best move is
            //      guaranteed) ----
            if (!UsePruningLadder && isQuiet && searched > 0 && (nonPv || UsePvQuietPrune) && !inCheck && Math.Abs(alpha) < MateBound
                && (!UsePruneLossGuard || bestScore > -TbScoreBound))
            {
                // Late move pruning: once enough quiet moves have been tried at
                // low depth, the remaining ones are very unlikely to be best.
                // In a worsening position quiet moves rarely save the node -
                // halve the count before the cut (reference LMP shape).
                // 3 + depth^2 at the defaults (SearchParams.LmpBase, LmpScale 16ths).
                int lmpThreshold = SearchParams.LmpBase + depth * depth * SearchParams.LmpScale / 16;
                if (!improving) lmpThreshold /= 2;
                // HistoryPruneCounts: quiets that HistoryPrune removed use up the
                // LMP budget too (quietsPruned stays 0 otherwise), so that
                // pruning saves nodes instead of letting one more later quiet
                // through (re-investigation of 2026-09-21: HistoryPrune moved
                // paired depth by 0.000).
                if ((depth <= 3 || UseLmpAllDepths)
                    && quietsSearched + quietsPruned >= lmpThreshold)
                {
                    if (SearchStats) _stLmp++;
                    continue;
                }

                // Continuation-history pruning (reference step 14: the SUM of
                // its continuation tables below -4136 * depth skips the
                // quiet; the butterfly table is NOT in that test, it only
                // enters the lmrDepth adjustment that follows). This engine
                // keeps one continuation level whose values sit an order of
                // magnitude below the reference's (depth-squared bonus,
                // bound 8192 against 30000), so the bar is MEASURED at this
                // site rather than scaled: HistoryPruneScale is read off the
                // histstats prune arm. The first shape here compared
                // 2 * butterfly + continuation with -500 * depth, which is a
                // butterfly test in all but name, and was replaced on review
                // (2026-09-20) before its first measurement.
                if (UseHistoryPrune || _ssPrune != null)
                {
                    int pruneHist = prevPiece >= 0
                        ? _contHist[0].Get(prevPiece, prevTo,
                            ContinuationHistory.PieceIndex(stm, board.PieceTypeAt(move.From)), move.To)
                        : 0;
                    if (_ssPrune != null && prevPiece >= 0)
                        RecordPruneHistory(pruneHist / depth);
                    if (UseHistoryPrune && pruneHist < -HistoryPruneScale * depth)
                    {
                        if (UseHistoryPruneCounts && QuietIsLegal(board, move, stm))
                            quietsPruned++;
                        continue;
                    }
                }

                // A quiet move that loses material outright by SEE is not the
                // one that rescues a node; the bar tightens with depth squared.
                // 23 in our centipawns is about twice the reference's width
                // (its 23 is in units where a pawn is 208); its width, 11,
                // measured flat (QuietSeeTight, removed 2026-10-04).
                if (UseQuietSeePrune && depth <= SearchParams.QuietSeeDepth
                    && !StaticExchangeEvaluator.IsAtLeast(board, move,
                           -SearchParams.QuietSeeMargin * depth * depth))
                    continue;

                // Futility pruning (reference parent-node shape): if the static
                // eval plus a margin that grows with the LMR-reduced depth
                // cannot reach alpha, the quiet move will not rescue the node.
                // The move's own history buys a reprieve - a move the tables
                // like must not be pruned on eval alone (values 106/145 at
                // their x0.48 equivalents, history divisor unit-rescaled).
                // Futility pruning: if even a generous per-ply margin over the
                // static eval cannot lift it to alpha, a quiet move will not
                // rescue the node - skip it. The reference's lmrDepth-scaled
                // reshape (106 + 145*lmrDepth up to lmrDepth 13) is DEFERRED
                // to 5C: it presupposes the reference's larger LMR reductions
                // (which keep its lmrDepth systematically lower) - measured
                // here, both the x0.48 and the raw margins made forced mates
                // invisible (WAC.001 mate-in-4: found at d13 before, hidden
                // past d17 / 100M nodes with the reshape in either scale).
                //
                // ReducedFutility (re-investigation of 2026-09-21): the one
                // rung of the reference's step 14 that carries real value,
                // measured alone rather than inside the ladder that swapped
                // five rungs at once. The margin runs on the depth this move
                // would actually be searched at - our own LMR's unconditional
                // terms (table, non-PV, not improving, capture TT move) minus
                // the move's history (continuation + 69/32 butterfly, per
                // 1024) - with the reference's constants raw, as futility
                // margins stay (39 + 127 for the always-absent alpha-raiser at
                // a non-PV node, 119 per ply, 90 when the eval already beats
                // alpha). Depth-gated at 8 and floored at -1 in this first arm.
                // ReducedFutilityRefDepth swaps only the reduced depth for the
                // reference's pre-adjuster one: its own log-product table on
                // the legal move count, no non-PV ply, no capture-TT-move term,
                // 0.385x more when not improving, +929 at a ttPv node. With
                // history 0 the low-depth margins come back to about the
                // base's level: depth 1 off a ttPv node is 166 against the
                // first arm's 47, depth 3 at the 6th move not improving 166
                // against 47, depth 4 at the 9th improving 285 against 166.
                // The margins stay raw by this project's futility rule (x0.48
                // hid the WAC.001 mate); read in pawns they are about 2.08x
                // the reference's width, the wide side, so a x0.48 arm would
                // prune harder still.
                // No ReducedFutility (the reference's step-14 quiet futility
                // on the depth the move would really be searched at, with its
                // history, against our flat staticEval + 100 * depth at depth
                // <= 4). Three forms measured at 100,000 fixed nodes and the
                // line removed 2026-09-22: the clamped arm a slow positive,
                // +4.8 +/- 13.1 over 1,180 games that never closed; the
                // reference's own unclamped arm -1.7 +/- 12.6 over 1,203; and
                // the reference's pre-adjuster reduced depth (its log-product
                // table on the move count, 0.385x when not improving, +982,
                // +929 at ttPv) H0, -12.7 +/- 15.2 over 792 games, LLR -2.95.
                // Inside a package with CutNodeLmr and the quiescence evasion
                // prune the three slow positives read -5.0 over 741 together.
                // staticEval + 100 * depth at depth <= 4 before the
                // 2026-10-05 tune (FutilityBase 0, FutilityMargin 100).
                int futilityValue = staticEval + SearchParams.FutilityBase
                                  + SearchParams.FutilityMargin * depth;
                bool futile = depth <= SearchParams.FutilityDepth && futilityValue <= alpha;
                if (futile)
                {
                    // The exemption is decided FIRST, so the fail-soft
                    // accounting below only ever sees a move that is really
                    // pruned: a checking quiet that goes on to be searched
                    // must not raise the node's floor to a value it may
                    // fall short of (ordering fixed 2026-09-20, before
                    // either option's first measurement).
                    bool exempt = false;
                    if (UseCheckExemptFutility)
                    {
                        if (!checkMasksReady)
                        {
                            int theirKing = board.KingSquare(Board.OppositeColor(stm));
                            ulong occNow = board.AllOccupancy;
                            pawnCheck = Attacks.Pawn(Board.OppositeColor(stm), theirKing);
                            knightCheck = Attacks.Knight(theirKing);
                            bishopCheck = Attacks.Bishop(theirKing, occNow);
                            rookCheck = Attacks.Rook(theirKing, occNow);
                            checkMasksReady = true;
                        }
                        ulong toBit = 1UL << move.To;
                        ulong checkMask = board.PieceTypeAt(move.From) switch
                        {
                            PieceType.Pawn => pawnCheck,
                            PieceType.Knight => knightCheck,
                            PieceType.Bishop => bishopCheck,
                            PieceType.Rook => rookCheck,
                            PieceType.Queen => bishopCheck | rookCheck,
                            _ => 0UL,
                        };
                        // Bounded form (re-investigation of 2026-09-21). The
                        // first form exempted every direct check at depth <= 4
                        // and measured -5.7 over 1,220 games at +16.9% nodes:
                        // an exempt check is never LMR-reduced here (the LMR
                        // gate skips moves that give check unless LmrChecks is
                        // on), so each one at depth 2-4 cost a full subtree.
                        // Now only at depth <= 2,
                        // where the child is at most one ply, and only a check
                        // that does not hang material (SEE >= 0).
                        exempt = (checkMask & toBit) != 0 && depth <= 2
                            && StaticExchangeEvaluator.IsAtLeast(board, move, 0);
                    }
                    if (!exempt)
                    {
                        if (SearchStats) _stFutility++;
                        // Fail-soft accounting for the pruned move (reference
                        // step 14): the move's value is bounded by the futility
                        // value, so the node's returned upper bound may not sit
                        // below it. Without this a fail-low node stored a bound
                        // that ignored every pruned move.
                        // Never across a decisive score (reference: !is_decisive
                        // (bestValue) && !is_win(futilityValue)): a node already
                        // holding a mate against it must not report a quiet
                        // heuristic bound instead - read in the code 2026-09-20,
                        // before this option's first measurement.
                        if (UseFutilityFailSoft && futilityValue > bestScore
                            && Math.Abs(bestScore) < TbScoreBound
                            && futilityValue < TbScoreBound)
                            bestScore = futilityValue;
                        continue;
                    }
                }
            }

            // ---- Shallow capture pruning (not in check) ----
            if (!UsePruningLadder && move.IsCapture && !move.IsPromotion && searched > 0 && !inCheck
                && (!UsePruneLossGuard || bestScore > -TbScoreBound))
            {
                // SEE pruning near the horizon: a capture that clearly loses
                // material will not recover the loss in the couple of plies
                // left; skip it.
                if (UseCaptureSeePruneDeep
                    ? CaptureSeePrunes(board, move, stm, depth, alpha, bestScore)
                    : depth <= SearchParams.CapSeeDepth
                      && StaticExchangeEvaluator.LosesAtLeast(board, move,
                             threshold: SearchParams.CapSeeMargin))
                {
                    if (SearchStats) _stSeePrune++;
                    continue;
                }

                // No capture futility. Measured twice at 100,000 nodes and removed
                // on 2026-09-22: raw margins 234 + 247 * depth on the full depth,
                // which practically never fired (flat, -1.7 over 1,202 against
                // v5.9.11), and the corrected form in this engine's material
                // units on the depth the capture is searched at (flat, -2.9 over
                // 1,202 against v5.9.13). The reduced-depth raw form was rejected
                // in review before measurement. Our SEE prune above already
                // covers the captures worth dropping here.
            }

            // The singular extension applies to the TT move only: it is the
            // move whose uniqueness the verification search just proved.
            // depthBeforeSingular, not depth: see the snapshot above.
            int newDepth = depthBeforeSingular - 1 + (move == ttMove ? singularExtension : 0);
            _stackDoubleExt[ply] = dblBase + (move == ttMove && singularExtension >= 2 ? 1 : 0);

            // The move's combined history signal (2x butterfly + continuation
            // history). Computed HERE, past every pruning test above, because
            // it is only ever read by the stack write below: a pruned or
            // illegal move used to pay both table reads for nothing, and the
            // continuation-history table is 2.3 MB, so that lookup is a likely
            // cache miss bought for a move that is never made.
            int movePieceIdx = ContinuationHistory.PieceIndex(stm, board.PieceTypeAt(move.From));
            int butterfly = _history.Get(stm, move);
            int continuation = prevPiece >= 0
                ? _contHist[0].Get(prevPiece, prevTo, movePieceIdx, move.To) : 0;
            int moveHistory = 2 * butterfly + continuation;

            // The victim, read while it is still ON the board. The LMR block
            // below computes a statScore that needs it, and that block runs
            // AFTER the move is made, when PieceTypeAt(move.To) returns the
            // piece that just arrived rather than the one it captured. The
            // reference reaches the same place and is safe because it asks
            // pos.captured_piece(), a value it stored; copying the position of
            // its code without copying that mechanism read the wrong piece for
            // every capture.
            int victimIdx = move.IsCapture ? CaptureHistory.VictimIndex(board, move) : 6;

            _stackPiece[ply] = movePieceIdx;
            _stackTo[ply] = move.To;
            _stackMove[ply] = move;
            _stackVictim[ply] = victimIdx;
            _stackStatScore[ply] = moveHistory - StatScoreOffset;
            _stackMoveCount[ply] = moveCount;
            if (legalityMask == 0)
                legalityMask = board.LegalityTestMask(inCheck);
            bool testLegality = Board.NeedsLegalityTest(move, legalityMask);
            _tt.Prefetch(board.PredictKey(move));
            _incremental?.PushMove(board, move);
            board.MakeMove(move);
            _tt.Prefetch(board.ZobristKey);

            // Lazy legality: a pseudo-legal move that leaves our king attacked
            // is discarded here, at the only make it will ever get.
            if (testLegality && board.IsSquareAttacked(board.KingSquare(stm), board.SideToMove))
            {
                board.UnmakeMove();
                _incremental?.Pop();
                moveCount--;
                continue;
            }
            _incremental?.CompleteThreatDelta(board);
            _corrections.Prefetch(board, CorrectionHistorySet.ContinuationKey(movePieceIdx, move.To));

            int score;

            if (searched == 0)
            {
                // PVS: the first (best-ordered) move gets the full window. At
                // a PV node its child is a PV node; at a non-PV node it takes
                // the opposite of this node's type (reference step 18: !cutNode),
                // so the first child of an expected all-node is a cut node.
                // It was labelled false everywhere until the 2026-09-21 sweep;
                // nothing reads cutNode at the default settings, so node counts
                // do not move, but every cutNode experiment ran on the old labels.
                _stackReduction[ply] = 0;
                score = -Negamax(board, newDepth, -beta, -alpha, ply + 1, allowNull: true,
                                 cutNode: nonPv && !cutNode);
            }
            else
            {
                // ---- Late Move Reductions ----
                // Quiet moves ranked far down the ordered list are rarely
                // best: probe them several plies shallower (amount from the
                // logarithmic LmrReductions table), then re-search at full
                // depth only if the probe beats alpha. Tactical moves, checks
                // and check evasions always get full depth. The trigger
                // thresholds come from the active profile (Bullet reduces
                // sooner); board.IsInCheck() here means "the move gives check".
                // No LmrChecks. The reference has no gives-check exclusion
                // in its LMR step, and letting late checking moves be reduced
                // (direct and discovered alike, evasions still excluded) was
                // measured at 100,000 fixed nodes on 2026-09-22 and removed:
                // -3.6 +/- 12.7 over 1,199 games, LLR -2.05, cut. About 2% of
                // the reduced moves were checks and the bench lost 2.0% of its
                // nodes, so the saving is real and the play is worse: this
                // engine's checking moves earn their full depth.
                int reduction = 0;
                if ((isQuiet || (UseCaptureLmr && move.IsCapture && !move.IsPromotion))
                    && searched >= _lmrMinMoves && depth >= _lmrMinDepth
                    && !inCheck && !board.IsInCheck())
                {
                    if (SearchStats) _stLmr++;
                    // Population of the CutNodeLmrTtPv arm: the reduced moves
                    // whose node is both ttPv and an expected cut node. Read
                    // as a share of every reduced move, it says whether that
                    // arm is worth a match at all.
                    if (SearchStats && ttPv && cutNode) _stLmrTtPvCut++;
                    // Everything below is in 1024ths. Every adjuster here is a
                    // whole number of plies, so the single truncation at the
                    // end reproduces the previous per-term integer arithmetic
                    // exactly: floor(a) + k == floor(a + k) for integer k.
                    // The 1024ths below come from SearchParams (Lmr*); each
                    // pre-tune value is the literal it replaced.
                    int r = LmrReductions[(Math.Min(depth, 63) * 64) + Math.Min(searched, 63)];
                    if (nonPv) r += SearchParams.LmrNonPv;   // Reduce harder off the PV.

                    // 5C statScore term, REOPENED 2026-08-14.
                    //
                    // Buried at -18 Elo (H0) as "statScore, continuous, biased to
                    // LESS reduction". That measurement cannot stand, for a reason
                    // that is structural rather than statistical: the reference's
                    // statScore reads TWO continuation levels,
                    //
                    //   (2252*mainHistory + 1126*contHist[0] + 1093*contHist[1]) / 1024
                    //
                    // and until the multi-level tables were built today this engine
                    // HAD NO contHist[1]. The term was fed a signal missing half of
                    // its continuation content, so what was measured was a crippled
                    // formula, not the reference's. On top of that the run predates
                    // the v4.4.0 killer/counter fix, which was worth +8.0 and which
                    // the ROADMAP already blames for the neighbouring 5G zero.
                    //
                    // Captures get a statScore too in the reference, from the victim
                    // and the capture history; that half was never ported either.
                    //
                    // SCALE. Our history tables run at about 0.28x the reference's
                    // range (contHist p99 630), which is why StatScoreOffset is its
                    // 4433 x 0.28. Here the constant MULTIPLIES our statScore rather
                    // than being compared against it, so it goes the other way:
                    // 439 / 0.28 = 1568. Same rule, opposite direction, and the rule
                    // is applied at the consumer site as this project learned to.
                    // Gated with its consumer: the rebuild left this computation
                    // in the tree with the adjuster line missing, so every
                    // LMR-eligible move paid the table reads for a value nothing
                    // used. Off skips the reads entirely.
                    if (UseStatScoreLmr)
                    {
                        int statScore = move.IsCapture
                            ? SearchParams.StatCapVictim * StatScoreVictimValue(victimIdx) / 128
                              + _captureHistory.Get(movePieceIdx, move.To, victimIdx)
                            // The reference adds 1093 * contHist[1] here. That
                            // level is never written in this engine (see
                            // _contHist), so the term was always zero and is not
                            // read; the +20.9 that shipped this consumer was
                            // measured with exactly this arithmetic.
                            : (SearchParams.StatQuietHist * butterfly
                               + SearchParams.StatQuietCont * continuation) / 1024;
                        if (_ssQuiet != null)
                            RecordStatScore(move.IsCapture, statScore);
                        r -= statScore
                             * (UseHistoryBonus ? PackagedStatScoreScale : SearchParams.LmrHistWeight) / 4096;
                    }

                    // No base-offset + moveCount LMR pair (the reference's
                    // r += base - moveCount * 65, which moves reduction from
                    // the late moves toward the early ones). Measured twice at
                    // 100,000 fixed nodes and removed 2026-09-22: with the
                    // reference's own base H0, -7.4 [-19.8, +4.9] over 1,400
                    // games, a form that behind this engine's LMR gate (quiets
                    // from the fifth move) was net LESS reduction and cost
                    // +14.7% nodes at depth 12; with the base recalibrated
                    // node-neutral (1347, inside 0.4% at depth 12), -7.9 +/-
                    // 16.1 over 757 games, LLR -1.92, cut. The redistribution
                    // itself does not pay here.

                    // cutNode term, REOPENED 2026-08-29. Rejected twice pre-IIR
                    // (-4.0 at 4026, -7.1 at 1536) with "no IIR, noisy cut-node
                    // classification" as the written reason. IIR exists now
                    // (depth-- without a ttMove), statScore modulates the same
                    // budget, and the faithful term carries the !ttMove sub-term
                    // the old arms lacked. Plies scale: no unit conversion.
                    if (UseCutNodeLmr && cutNode)
                        r += 4026 + (ttMove == Move.None ? 933 : 0);

                    // Killer/counter shallowing, kept: measured net positive.
                    // The flag exists to measure REMOVING it now that
                    // statScore covers the same ground from history space.
                    if (UseKillerShallowing
                        && (move == counterMove || _killers.Rank(ply, move) > 0))
                        r -= SearchParams.LmrKiller;

                    // The reference's correction-magnitude term: a node whose
                    // eval the correction tables moved hard is a node the
                    // tables distrust, and it gets searched deeper. Unit
                    // calibration, not range: their correctionValue carries
                    // 131072 fixed-point per cp and their divisor 26310 makes
                    // the term 131072/26310 = 4.98 r per internal unit, which
                    // is 16.3 r per OUR centipawn (their internal unit is
                    // ~3.28x smaller than a cp). Eval error in pawns means
                    // the same thing in both engines, so 16 needs no range
                    // measurement the way the history consumers did.
                    if (UseCorrectionLmr)
                        r -= Math.Abs(correctionDelta) * 16;

                    // 5C adjuster (shipped, +7.1 Elo): reduce quiet moves one
                    // extra ply when the TT best move is a capture. Reference
                    // value 1079 in 1024ths (~1.05 plies); a reduction is measured
                    // in plies so neither the value-unit nor history-unit scaling
                    // applies.
                    if (ttCapture) r += SearchParams.LmrTtCapture;

                    // NO cutNode reduction term. The reference's largest LMR
                    // adjuster (r += 4026 at cut nodes) was measured at two
                    // magnitudes and rejected both times: 4026 (~3.9 plies) at
                    // -4.0 +/- 10.8 H0, 1536 (~1.5 plies) at -7.1 +/- 12.5 H0 - losing
                    // ~5 Elo regardless of strength, the two intervals overlapping.
                    // Most likely our cut-node classification is noisier than the
                    // reference's (no IIR, thinner node-type discipline), so the
                    // adjuster reduces the wrong nodes at any magnitude. cutNode
                    // stays THREADED (behaviour-neutral) because allNode/cutoffCnt
                    // adjusters need it, but it drives no reduction directly.

                    // 5C adjuster under test: reduce LESS at ttPv nodes (a node
                    // that was on a previous search's principal variation is worth
                    // searching more carefully). Reference removes 3023 + 1004*PV
                    // + 885*(ttValue>alpha) + 816*(ttDepth>=depth) [+940*cutNode].
                    // Scaled x0.34 so the base is ~1 ply instead of ~3: at 3 plies
                    // it would floor our milder reductions to zero at every ttPv
                    // node and the conditionals would stop modulating. The cutNode
                    // sub-term is dropped - our cut-node signal is too noisy to
                    // trust (see above). Conditionals gated on ttHit so ttValue and
                    // ttDepth are real.
                    //
                    // CutNodeLmrTtPv, the contingency arm of the cutNode term
                    // above and read only with it: at a cut node the flooring
                    // that the scaling defends against cannot happen, because
                    // the same move just took +4026 there, so the reference's
                    // full ttPv treatment applies unscaled (+929 from its step
                    // 14, then its whole step 17 block; the PV sub-term is zero
                    // by construction, a cut node is never a PV node).
                    if (ttPv)
                    {
                        if (UseCutNodeLmr && UseCutNodeLmrTtPv && cutNode)
                        {
                            r += 929 - 3023;
                            if (ttHit)
                            {
                                if (entry.Bound != BoundType.None && FromTT(entry.Score, ply) > alpha)
                                    r -= 885;
                                if (entry.Depth >= depth) r -= 816 + 940;
                            }
                        }
                        else
                        {
                            r -= SearchParams.LmrTtPv + (nonPv ? 0 : SearchParams.LmrTtPvNonPv);
                            if (ttHit)
                            {
                                if (entry.Bound != BoundType.None && FromTT(entry.Score, ply) > alpha)
                                    r -= SearchParams.LmrTtPvAlpha;
                                if (entry.Depth >= depth) r -= SearchParams.LmrTtPvDepth;
                            }
                        }
                    }

                    // Position is worsening: the remaining moves are even less
                    // likely to be good - reduce them one extra ply.
                    if (!improving) r += SearchParams.LmrNotImproving;

                    // CutoffCountLmrAllNode: at an expected all-node whose
                    // children have already cut off more than twice, half a
                    // ply more. The measured shape added up to +1.33 ply (and
                    // bought +0.52 ply of nominal depth while losing -33.4);
                    // this one adds the reference's all-node idea at the size
                    // this engine's softer curve can take.
                    if (UseCutoffCountLmrAllNode && nonPv && !cutNode && _stackCutoff[ply + 1] > 2)
                        r += LmrScale / 2;

                    reduction = r / LmrScale;
                    if (reduction < 0) reduction = 0;
                    if (reduction > newDepth - 1) reduction = newDepth - 1;
                    if (SearchStats && reduction > 0) _stLmrReduced++;
                }

                _stackReduction[ply] = reduction;

                // PVS null window (cheap refutation attempt), possibly reduced.
                // The reference sends EVERY later move at depth >= 2 through its
                // LMR step as an expected cut node, reduced or not; only below
                // depth 2 does it take the non-LMR path with !cutNode. The label
                // used to depend on whether a reduction was applied (sweep find,
                // 2026-09-21; not read at the default settings).
                score = -Negamax(board, newDepth - reduction, -alpha - 1, -alpha,
                                 ply + 1, allowNull: true,
                                 cutNode: reduction > 0 || depth >= 2 || !cutNode);

                // The reduced probe beat alpha: verify at full depth first
                // (reference re-search flips the parent's node type).
                if (score > alpha && reduction > 0 && !_stopped)
                {
                    if (SearchStats) _stLmrResearch++;
                    score = -Negamax(board, newDepth, -alpha - 1, -alpha,
                                     ply + 1, allowNull: true, cutNode: !cutNode);
                }

                // Still inside the window: it is a genuine PV candidate,
                // re-search with the real window as a PV (non-cut) child.
                if (score > alpha && score < beta && !_stopped)
                    score = -Negamax(board, newDepth, -beta, -alpha,
                                     ply + 1, allowNull: true, cutNode: false);
            }

            board.UnmakeMove();
            _incremental?.Pop();
            searched++;
            if (isQuiet)
            {
                quietsSearched++;
                if (triedQuietCount < triedQuiets.Length)
                    triedQuiets[triedQuietCount++] = move;
            }
            else if (move.IsCapture && triedCaptureCount < triedCaptures.Length)
            {
                triedCaptures[triedCaptureCount++] = move;
            }

            if (_stopped)
                return 0;

            if (score > bestScore)
            {
                bestScore = score;
                bestMove = move;

                if (score > alpha)
                {
                    alpha = score;

                    if (alpha >= beta)
                    {
                        // CutoffCountLmrAllNode: the reference counts a real
                        // fail-high of this node for its parent's next moves.
                        if (UseCutoffCountLmrAllNode)
                            _stackCutoff[ply]++;
                        if (SearchStats)
                        {
                            _stCut++;
                            if (searched == 1) _stCutFirst++;
                            if (move == ttMove && ttServed) _stCutTt++;
                        }
                        // Beta cutoff by a quiet move: exactly the signal the
                        // ordering heuristics feed on. The cutoff move gets a
                        // bonus everywhere (killers, counter move, butterfly
                        // and continuation history); the quiets tried before
                        // it get a malus - they had their chance and failed.
                        if (isQuiet)
                        {
                            _killers.Store(ply, move);

                            // Reference bonus/malus shape for the BUTTERFLY
                            // table only: linear-saturating amounts replace
                            // depth*depth at the table's own bound, with the
                            // reference's quiet gains (899/1024 bonus,
                            // 1159/1024 malus) and its multiplicative 921/1024
                            // malus decay across the quiets tried before the
                            // cutoff. Their ttMove bonus, statScore feedback
                            // and tried-count scaling are separate axes, not
                            // ported here. Continuation below keeps depth^2:
                            // its shape was measured alone (-5.8, see the 5G
                            // note) and that verdict stands.
                            // The depth^2 amounts, each scaled by its
                            // SearchParams 64ths (64 = depth^2 exactly).
                            int depthSq = depth * depth;
                            int quietMalus = 0;
                            if (UseHistoryBonus)
                            {
                                _history.Add(stm, move,
                                    Math.Min(133 * depth - 81, 1487) * 899 / 1024);
                                quietMalus =
                                    Math.Min(968 * depth - 235, 2244) * 1159 / 1024;
                            }
                            else
                                _history.Add(stm, move, depthSq * SearchParams.HistBonus / 64);

                            // movePieceIdx already holds exactly this: it was
                            // read from the same square of the same position,
                            // and the board has been unmade above.
                            if (prevPiece >= 0)
                                _counterMoves[(prevPiece * 64) + prevTo] = move;

                            // 5G REVERTED: one level, unweighted, as in v5.0.1.
                            //
                            // Six weighted distances measured -40.9 [-63.6,
                            // -18.5], H0 in 350 games - the worst arm of the
                            // whole bisection - and NOT because it is slow: the
                            // multi-level table costs -3.2% NPS on two paired
                            // runs on an idle machine, about 2 Elo of the 40.9.
                            //
                            // The version measured was also the FIXED one. The
                            // first port wrote integer ZERO into all six
                            // distances at depth 1, because this engine credits
                            // history with depth*depth (1, 4, 9) while the
                            // reference uses min(133*depth - 81, 1487), and a
                            // far distance's weight takes 1 to nothing. Fixing
                            // the shape made every distance live - their p99
                            // comes out in the exact order of their weights -
                            // and it still lost.
                            //
                            // Splitting that fix from the levels is what makes
                            // this a revert of ONE thing: the bonus shape alone,
                            // with a single level, measured -5.8 [-26.8, +15.1],
                            // indistinguishable from zero. The levels are what
                            // cost. See ContinuationHistory for the shape.
                            if (prevPiece >= 0)
                                _contHist[0].Add(prevPiece, prevTo, movePieceIdx, move.To,
                                                 depthSq * SearchParams.ContHistBonus / 64);

                            int histMalus = depthSq * SearchParams.HistMalus / 64;
                            int contMalus = depthSq * SearchParams.ContHistMalus / 64;
                            for (int q = 0; q < triedQuietCount; q++)
                            {
                                Move tried = triedQuiets[q];
                                if (tried == move)
                                    continue;
                                if (UseHistoryBonus)
                                {
                                    quietMalus = quietMalus * 921 / 1024;
                                    _history.Add(stm, tried, -quietMalus);
                                }
                                else
                                    _history.Add(stm, tried, -histMalus);
                                int triedPiece =
                                    ContinuationHistory.PieceIndex(stm, board.PieceTypeAt(tried.From));
                                if (prevPiece >= 0)
                                    _contHist[0].Add(prevPiece, prevTo, triedPiece, tried.To,
                                                     -contMalus);
                            }
                        }
                        else if (move.IsCapture)
                        {
                            // A capture produced the cutoff: it earns capture
                            // history, which is what the quiescence capture
                            // ordering reads. The board is restored here, so
                            // the victim is back on its square.
                            // Package shape: the reference's capture gain
                            // (1427/1024) rescaled into OUR bound, 4096 vs
                            // their 10692, so every consumer keeps its
                            // calibrated ratio to the rail: 1427*4096/1024
                            // = 5708 over 10692.
                            if (UseHistoryBonus)
                                _captureHistory.AddBonus(
                                    movePieceIdx,
                                    move.To, CaptureHistory.VictimIndex(board, move),
                                    Math.Min(133 * depth - 81, 1487) * 5708 / 10692);
                            else
                                _captureHistory.AddBonus(
                                    movePieceIdx,
                                    move.To, CaptureHistory.VictimIndex(board, move), depth * depth);
                        }

                        // Captures tried before the cutoff move failed to
                        // produce it and sink in the ordering next time, no
                        // matter what kind of move actually cut (reference).
                        for (int c = 0; c < triedCaptureCount; c++)
                        {
                            Move tried = triedCaptures[c];
                            if (tried == move)
                                continue;
                            // Package: flat reference malus (their 1489/1024
                            // gain, same bound rescale: 1489*4096/1024 = 5956
                            // over 10692); the reference does not decay this
                            // one across tried captures.
                            if (UseHistoryBonus)
                                _captureHistory.AddMalus(
                                    ContinuationHistory.PieceIndex(stm, board.PieceTypeAt(tried.From)),
                                    tried.To, CaptureHistory.VictimIndex(board, tried),
                                    Math.Min(968 * depth - 235, 2244) * 5956 / 10692);
                            else
                                _captureHistory.AddMalus(
                                    ContinuationHistory.PieceIndex(stm, board.PieceTypeAt(tried.From)),
                                    tried.To, CaptureHistory.VictimIndex(board, tried), depth * depth);
                        }
                        break;
                    }
                }
            }
        }

        // No legal move was made: mate or stalemate. The ply is added to the
        // mate score so the engine prefers the SHORTEST mate and, when mated,
        // drags it out as long as possible. In singular verification mode the
        // excluded TT move is the only legal move - report a fail-low so the
        // caller marks it singular (never a mate score: the move exists).
        if (searched == 0)
        {
            if (nmpFailBucket >= 0) RecordNmpAfterFail(nmpFailBucket, nmpFailNodes0);
            return excluded != Move.None ? alpha
                 : inCheck ? -MateScore + ply : 0;
        }

        // TbPvCap: the node is a proven tablebase loss, so whatever the
        // evaluation said below, the reported score may not exceed the loss
        // band. Clamped before the store so the TT carries the capped truth;
        // the move RANKING inside used the uncapped eval, which is the point.
        if (tbCeiling != Infinity && bestScore > tbCeiling)
            bestScore = tbCeiling;

        // Every move may have been SEE-pruned except the first; bestMove is
        // then still valid (the first move is never pruned).

        // ---- Store the result in the TT with the right bound type ----
        // Not in singular verification mode: the searched position (one move
        // forbidden) is not the position the key describes.
        if (excluded == Move.None)
        {
            BoundType bound = bestScore <= originalAlpha ? BoundType.UpperBound
                            : bestScore >= beta ? BoundType.LowerBound
                            : BoundType.Exact;
            // A fail-low proved nothing about any move, so the table keeps the
            // move it had (Store preserves the old move when given none).
            Move storedMove = UseTtKeepMoveOnFailLow && bound == BoundType.UpperBound
                ? Move.None : bestMove;
            _tt.Store(board.ZobristKey, depth, ToTT(bestScore, ply),
                      inCheck ? TTEntry.NoStaticEval : rawStaticEval, bound, storedMove, ttPv);

            // Learn only from quiet conclusions whose bound points in the same
            // direction as the evaluation error. Captures/promotions change the
            // material picture too abruptly to teach a pawn-structure bias.
            bool quietBest = bestMove != Move.None && !bestMove.IsCapture && !bestMove.IsPromotion;
            bool boundAgrees = bestScore >= beta ? bestScore > staticEval
                              : bestScore <= originalAlpha ? bestScore < staticEval
                              : true;
            // Fail-low learning (audit find, 2026-08-30). The reference's
            // bestMove only records alpha-raisers, so on a fail-low it is None
            // and its correction update fires whatever kind of move was tried.
            // Ours records the best TRIED move (fail-soft), so quietBest
            // already covers the fail-lows whose best try was quiet - the
            // class this engine never learned from is fail-lows whose best try
            // was a CAPTURE, and captures are tried first, so it is most of
            // the all-nodes. Directionally safe by the fail-low upper bound:
            // the truth sits at or under bestScore, so requiring
            // bestScore < staticEval means the eval was genuinely high.
            // Excluded-move searches stay out: their fail-lows are engineered.
            // The reference weighs this class 18/128 vs 12/128; our update
            // keeps its validated rate, one variable at a time.
            // Measured 2026-08-29: H0, -11.7 over 982 games; the flag stays off.
            bool failLowLearn = UseFailLowCorrection && excluded == Move.None
                && !quietBest && bestScore <= originalAlpha && bestScore < staticEval;
            if (!inCheck && (quietBest && boundAgrees || failLowLearn)
                && Math.Abs(bestScore) < TbScoreBound)
                _corrections.Update(board, bestScore - staticEval, depth,
                                    ContinuationCorrectionKey(ply));
        }

        // PriorFailLowBonus (reference step 20). This node failed low, so
        // the move that led here refuted its parent's hopes: a quiet one
        // earns butterfly and continuation history for the side that played
        // it, a capture earns capture history. Scaled by depth, by the
        // parent's statScore, by the parent's move count and by how far
        // under both static evals the node landed; clamped at zero so a
        // well-reputed parent move gets nothing. Excluded-move searches stay
        // out, as they do from fail-low correction learning above.
        if (UsePriorFailLowBonus && excluded == Move.None && bestScore <= originalAlpha
            && ply >= 1 && _stackPiece[ply - 1] >= 0 && _stackMove[ply - 1] != Move.None)
        {
            Move parentMove = _stackMove[ply - 1];
            Color them = Board.OppositeColor(stm);
            if (_stackVictim[ply - 1] == 6 && !parentMove.IsPromotion)
            {
                // The reference's statScore carries no offset; its divisor
                // 98 goes x0.28 here (a divisor on our 0.28x history, as
                // SearchParams.RfpStatDiv does).
                int rawStat = _stackStatScore[ply - 1] + StatScoreOffset;
                int scale = -241 + Math.Min(59 * depth, 420) - rawStat / 27
                    + (_stackMoveCount[ply - 1] > 9 ? 186 : 0)
                    + (!inCheck && bestScore <= staticEval - 51 ? 142 : 0)
                    + (_stackEval[ply - 1] != NoEval && bestScore <= -_stackEval[ply - 1] - 33 ? 159 : 0);
                if (scale > 0)
                {
                    // Re-expressed in this engine's depth^2 currency: the
                    // reference's fail-low to cutoff ratios, capped where its
                    // min(150d - 85, 1337) caps.
                    int d2 = Math.Min(depth * depth, 100);
                    _history.Add(them, parentMove, d2 * scale / 100);
                    if (ply >= 2 && _stackPiece[ply - 2] >= 0)
                        _contHist[0].Add(_stackPiece[ply - 2], _stackTo[ply - 2],
                                         _stackPiece[ply - 1], _stackTo[ply - 1], d2 * scale / 36);
                }
            }
            else
            {
                // The reference's flat 892 is 2.0x/0.9x/0.43x its capture
                // cutoff bonus at D = 3/6/12: about 5*D against our D^2.
                // The branch above already excluded promotions, so this is
                // exactly (capture) or (quiet promotion); a plain quiet can
                // never reach it. A quiet promotion lands in victim slot 6,
                // the slot CaptureHistory keeps for "none". Nothing reads
                // that slot: promotions are ordered before any history.
                _captureHistory.AddBonus(_stackPiece[ply - 1], _stackTo[ply - 1], _stackVictim[ply - 1],
                                         5 * (depth + 1));
            }
        }

        // histstats: what the node cost after its null probe failed.
        if (nmpFailBucket >= 0)
            RecordNmpAfterFail(nmpFailBucket, nmpFailNodes0);

        return bestScore;
    }

    // Promotions are deliberately exempt: the current SEE does not model the
    // promoted piece and reports only the captured victim (or one pawn for a
    // quiet promotion), grossly understating their material gain.
    private static bool PassesProbCutSeeGate(Board board, Move move, int threshold)
        => move.IsPromotion || StaticExchangeEvaluator.IsAtLeast(board, move, threshold);

    // Quiescence search: at the horizon, keep searching forcing moves until the
    // position is quiet, then evaluate. This removes the horizon effect: a
    // depth-limited search would otherwise happily evaluate a position right
    // after QxP, never seeing the recapture ...RxQ one ply beyond its horizon.
    //
    // IN CHECK the node follows a completely different path, matching the
    // reference. This is CORRECTNESS, not a strength tweak: the previous
    // captures-only version got all four parts wrong, and every capture that
    // gives check lands the opponent in exactly this node - so the hole sat on
    // the main line of every tactical sequence, and every caller that verifies
    // a capture through quiescence (ProbCut, null-move probes, multi-cut) was
    // reading those wrong scores as proof.
    //
    //   * No stand-pat. The static eval of a position whose king is attacked
    //     is meaningless, and the side to move is NOT free to "do nothing", so
    //     the premise of the stand-pat floor fails outright. The old code
    //     stood pat anyway and could return a beta cutoff while being mated.
    //   * ALL moves, not just captures. The only escape from a check is often
    //     a quiet king step or an interposition; searching captures alone made
    //     those escapes literally invisible.
    //   * No pruning at all. The reference expresses this by starting bestValue
    //     at -infinity, which makes its whole pruning block unreachable while
    //     in check; here the guards are explicit for clarity.
    //   * Mate detection. In check with no legal reply it is checkmate; the old
    //     code returned the stand-pat score as if nothing had happened.
    //
    // Scores are fail-soft (the real bestScore, never the alpha/beta rail), so
    // callers receive the tightest bound this node actually established.
    //
    // The reference's quiescence constants, as they stand here: the futility
    // base (staticEval + 306 in its units) and the SEE floor (-74) are ported
    // at x0.48 (QsFutilityMargin 147, QsSeeThreshold 36); the stand-pat beta
    // softening (441/583 and 462/562 in 1024ths) was measured and removed
    // (the FailHighDamping tombstone); the moveCount > 2 cut with its
    // recapture and check exemptions was measured and removed
    // (QsMoveCountPrune, -5.0 +/- 11.3 over 1,465 games, H0, 2026-10-04).
    // The table is probed for a cutoff off the PV and written at depth 0
    // with a real bound (see both sites).
    // pvHint (PvWindowEarly): 1 or 0 when the caller knows whether the window
    // it passes was a PV window before its own draw-rule narrowing; -1 means
    // take the window as received.
    private int Quiescence(Board board, int alpha, int beta, int ply,
                           bool genChecks = false, int entryPly = -1,
                           int pvHint = -1)
    {
        bool pvAtEntry = pvHint >= 0 ? pvHint == 1 : beta - alpha != 1;
        // The ply at which quiescence was entered from the main search; the
        // recursion passes it down so every node of the subtree can key on
        // the entering move when UseQsEntryKey asks for it.
        if (entryPly < 0)
            entryPly = ply;
        if ((++_nodes & (StopCheckInterval - 1)) == 0)
            CheckStop();
        if (_stopped)
            return 0;
        if (SearchStats) _stQs++;

        // Same reasoning as the main search: the check test is two magic-bitboard
        // lookups and the transposition cutoff below can finish the node without
        // it, which v4.4.0 made the common case by giving quiescence a TT probe
        // at all. The two rare paths that need it first ask for it themselves.

        // Ply ceiling, checked before the per-ply move list is indexed.
        if (ply >= MaxPly)
            return board.IsInCheck() ? 0 : _evaluator.Evaluate(board) + OptimismTerm(board);

        // Quiet check evasions can reach clock 100 or complete a repetition,
        // so every qsearch node must enforce the rules, not only checked ones.
        // As in the main search, a mate on the 100th halfmove wins before the
        // draw claim and is verified by the rare legal-move probe.
        if (board.HalfmoveClock >= 100)
        {
            if (!board.IsInCheck() || MoveGenerator.HasLegalMove(board, _moveLists[ply]))
                return DrawScore(ply);
            return -MateScore + ply;
        }
        if (_strictRepetition
                ? board.IsRepetition(ply)
                : board.IsRepeatedPosition())
            return DrawScore(ply);
        if (GameState.IsDeadPosition(board))
            return DrawScore(ply);

        // Against this side's draw value, not zero (see the main search).
        if (alpha < ((ply & 1) == 0 ? -ContemptCp : ContemptCp)
            && board.HasUpcomingRepetition(ply))
        {
            alpha = DrawScore(ply);
            if (alpha >= beta)
                return alpha;
        }

        // Quiescence used to ignore the transposition table completely, so
        // every node here paid a full NNUE evaluation for its stand-pat even
        // when the position had already been evaluated elsewhere in the tree.
        // Profiling (2026-08-07) put 28.7% of engine time inside
        // NnueInference.EvaluateInt16 and 31.6% inside quiescence; this is
        // where the two overlap. The main search has cached its static eval in
        // the TT since 5F - "revisits pay one cluster read, not a full
        // evaluation" - and quiescence simply never got the same treatment.
        //
        // Static eval ONLY. No TT score cutoff and no TT move for ordering:
        // both of those change WHICH nodes get searched, so they are a
        // separate change with its own measurement, not a speed patch.
        bool ttHit = _tt.Probe(board.ZobristKey, out TTEntry entry);
        bool nonPv = UsePvWindowEarly ? !pvAtEntry : beta - alpha == 1;
        bool ttPv = !nonPv || (ttHit && entry.IsPv);

        // Reference qsearch step 3: a stored bound from ANY earlier search of
        // this position - main search or quiescence - already answers the
        // question when it covers the window, so the node is finished before a
        // single move is generated. Off the PV only, where a wrong cut cannot
        // corrupt the reported line.
        //
        // No depth test is needed. The reference has to write DEPTH_UNSEARCHED
        // (-2) on its eval-only entries and compare against DEPTH_QS (0) to
        // tell them apart; TTEntry.Depth here is a BYTE and cannot hold a
        // negative, so this engine marks eval-only entries with
        // BoundType.None instead. Excluding that bound is the same test.
        if (nonPv && ttHit && entry.Bound != BoundType.None
            && CanReuseTtScore(entry.Score, board.HalfmoveClock))
        {
            int ttScore = FromTT(entry.Score, ply);
            switch (entry.Bound)
            {
                case BoundType.Exact:
                    return ttScore;
                case BoundType.LowerBound when ttScore >= beta:
                    return ttScore;
                case BoundType.UpperBound when ttScore <= alpha:
                    return ttScore;
            }
        }

        int bestScore;
        int futilityBase;
        int rawEval = TTEntry.NoStaticEval;
        Move bestMove = Move.None;

        // Only now, past the transposition cutoff above.
        bool inCheck = board.IsInCheck();

        if (inCheck)
        {
            // No stand-pat floor: every evasion must be searched, and this
            // sentinel is also what makes "no move improved it" mean mate.
            // The reference relies on exactly this value to make its whole
            // pruning block unreachable while in check; here the pruning is
            // additionally guarded explicitly.
            bestScore = -Infinity;
            futilityBase = -Infinity;
        }
        else
        {
            // "Stand pat": the side to move is never forced to capture, so the
            // static evaluation is a floor for its score. If even doing nothing
            // beats beta, the opponent will avoid this line - cut immediately.
            if (ttHit && entry.StaticEval != TTEntry.NoStaticEval)
            {
                rawEval = entry.StaticEval;
            }
            else
            {
                rawEval = _evaluator.Evaluate(board);
                // Cache it in an eval-only entry (depth 0, no bound, no move),
                // exactly as the main search does on a miss, so the next visit
                // to this position - from either search - skips the evaluator.
                _tt.Store(board.ZobristKey, 0, 0, rawEval,
                          BoundType.None, Move.None, ttPv);
            }

            int keyPly = UseQsEntryKey ? entryPly : ply;
            bestScore = UseQsContCorrection
                ? _corrections.Correct(board, rawEval + OptimismTerm(board),
                                       ContinuationCorrectionKey(keyPly))
                : _corrections.Correct(board, rawEval + OptimismTerm(board), 0);

            // A stored SCORE beats the static evaluation as a stand-pat floor
            // when its bound points the right way: it came from a real search
            // of this position, the eval is only a guess about it. Decisive
            // scores are excluded - a mate or tablebase value is relative to
            // its own root distance and does not belong in a stand-pat.
            if (ttHit && entry.Bound != BoundType.None
                && CanReuseTtScore(entry.Score, board.HalfmoveClock))
            {
                int ttScore = FromTT(entry.Score, ply);
                bool pointsUp = entry.Bound is BoundType.LowerBound or BoundType.Exact;
                bool pointsDown = entry.Bound is BoundType.UpperBound or BoundType.Exact;
                // MateBound, deliberately, and the comment above is only half
                // right: a tablebase-band score stored for THIS position is a
                // proven result, and this refine is one of the paths by which a
                // tablebase win reaches the root's score. Tightened to
                // TbScoreBound on 2026-09-21 (the reference excludes every
                // decisive value here), it broke WonBandTieBreakTests - the
                // won root scored 1229 instead of the band that switches
                // TbWinTieBreak on - so it was put back. Node-identical without
                // tablebases either way.
                if (Math.Abs(ttScore) < MateBound
                    && (ttScore > bestScore ? pointsUp : pointsDown))
                    bestScore = ttScore;
            }

            if (bestScore >= beta)
            {
                if (UseQsFailHighBlend && Math.Abs(bestScore) < TbScoreBound)
                    bestScore = (441 * bestScore + 583 * beta) / 1024;
                return bestScore;
            }
            if (bestScore > alpha)
                alpha = bestScore;
            futilityBase = bestScore + SearchParams.QsFutilityMargin;
        }

        // In check: every legal reply is a candidate escape. Otherwise captures
        // and promotions only, which is what keeps quiescence finite.
        MoveList moves = _moveLists[ply];
        MoveGenerator.GeneratePseudoLegalMoves(board, moves, capturesOnly: !inCheck);
        if (inCheck)
        {
            // Drop the moves that cannot answer the check before they are
            // scored (see EvasionTargets). The ordering sort is a stable
            // insertion sort, so the survivors keep their relative order.
            ulong qsTargets = EvasionTargets(board, board.SideToMove);
            int kept = 0;
            for (int k = 0; k < moves.Count; k++)
            {
                Move m = moves[k];
                if (!CannotEvade(board, m, qsTargets))
                    moves.Moves[kept++] = m;
            }
            moves.Truncate(kept);
        }
        if (inCheck)
            MovePicker.Order(moves, board, Move.None, _killers, _history, ply,
                contHist: default, counterMove: Move.None,
                captureHistory: _captureHistory);
        else
            MovePicker.ScoreAndSortCapturesQs(moves, board, _captureHistory);

        // NMP package: the FIRST quiescence ply also tries quiet moves that
        // give DIRECT check, which is what keeps the deep null probes
        // tactically honest (their subtree bottoms out here). Appended after
        // the sorted captures so they run last; discovered checks are a
        // documented divergence from the reference's generator. The scratch
        // list is the child ply's, borrowed strictly BEFORE any recursion.
        if (genChecks && !inCheck && ply + 1 < MaxPly)
        {
            MoveList quiets = _moveLists[ply + 1];
            quiets.Clear();
            MoveGenerator.AppendQuietMoves(board, quiets);
            Color enemy = Board.OppositeColor(board.SideToMove);
            int kSq = board.KingSquare(enemy);
            ulong occNow = board.AllOccupancy;
            ulong knightChk = Attacks.Knight(kSq);
            ulong bishopChk = Attacks.Bishop(kSq, occNow);
            ulong rookChk = Attacks.Rook(kSq, occNow);
            ulong pawnChk = Attacks.Pawn(enemy, kSq);
            for (int q = 0; q < quiets.Count; q++)
            {
                Move m = quiets[q];
                ulong toBb = 1UL << m.To;
                ulong mask = board.PieceTypeAt(m.From) switch
                {
                    PieceType.Pawn => pawnChk,
                    PieceType.Knight => knightChk,
                    PieceType.Bishop => bishopChk,
                    PieceType.Rook => rookChk,
                    PieceType.Queen => bishopChk | rookChk,
                    _ => 0UL,
                };
                if ((mask & toBb) != 0)
                    moves.Add(m);
            }
        }

        Color us = board.SideToMove;
        int moveCount = 0;
        ulong legalityMask = 0; // Built at the first move made.

        for (int i = 0; i < moves.Count; i++)
        {
            Move move = moves[i];

            // QsEvasionPrune (sweep find, 2026-09-21). The note below says the
            // reference prunes nothing in check; that is true only until an
            // evasion has come back better than a loss. Its step-6 block is
            // gated on !is_loss(bestValue), and from then on it skips every
            // non-capture and every capture below its SEE floor, so a check
            // answered once is not answered again by every king move. Mate
            // detection is unaffected: the guard implies an evasion was
            // searched. Queen promotions count as captures, as the
            // reference's capture_stage does.
            // Second shape (QsEvasionPruneExemptQsChecks): the reference's
            // quiescence generates no quiet checks, this engine's does at its
            // first ply (QsChecks), and the first shape raised the bench's
            // nodes by 11.2% - pruning the answers to OUR OWN quiet checks
            // makes every such check look stronger than it is. The node that
            // answers one keeps every evasion; the rest prune as the
            // reference does. The fact is passed down explicitly: a first
            // write inferred it from "one ply below the entry, reached by a
            // non-capture", which also caught checking evasions of an entry
            // node that was itself in check (review find, 2026-09-21).
            // Nothing is pruned while in check: any of these may be the only
            // legal move, and pruning it could turn a save or a draw into a
            // reported mate.
            // Pruning, reference Step 6. Entirely skipped while in check: any
            // of these may be the only legal move, and pruning it could turn a
            // save or a draw into a reported mate. Promotions are exempt too -
            // the piece changes mid-sequence, which the swap algorithm cannot
            // model, and an underpromotion is sometimes the only move that
            // avoids stalemate, delivers mate or dodges a fork. All four
            // promotion pieces are searched (the reference does not drop the
            // minors either); the ordering ranks the queen first, so the
            // others only cost the tail of the list.
            // The capture test is what exempts the package's quiet checks:
            // their destination square is empty, so the futility read below
            // would price a non-existent victim, and the reference exempts
            // checking moves from this pruning anyway. Without the package
            // every move here IS a capture, so the test changes nothing.
            if (!inCheck && !move.IsPromotion && move.IsCapture)
            {
                // Futility: even winning the piece standing on the destination
                // square, plus a generous margin, cannot reach alpha - the
                // capture is pointless. bestScore is raised to the futility
                // value so the fail-soft bound stays honest (reference).
                int futilityValue = futilityBase + PieceValueQs[(int)(move.Flag == MoveFlag.EnPassant
                    ? PieceType.Pawn : board.PieceTypeAt(move.To))];
                if (futilityValue <= alpha)
                {
                    if (futilityValue > bestScore)
                        bestScore = futilityValue;
                    continue;
                }

                // Even the margin itself cannot reach alpha and the exchange
                // does not bridge the gap on material: skip, again keeping the
                // bound honest (reference: min(alpha, futilityBase)).
                if (futilityBase <= alpha)
                {
                    if (!StaticExchangeEvaluator.IsAtLeast(board, move, 1))
                    {
                        int bound = Math.Min(alpha, futilityBase);
                        if (bound > bestScore)
                            bestScore = bound;
                        continue;
                    }
                }

                // Deep-losing captures never pay off at the horizon. The
                // reference allows down to -74 in ITS units, where a pawn is
                // 208; ours is 100, so the same threshold is -36. This is
                // looser than the old SEE >= 0 rule on purpose: a slightly
                // losing capture can still be the move that resolves a
                // tactic, and ProbCut/NMP verify their captures through here.
                // A capture that has just proved SEE > 0 above cannot lose
                // anything (the threshold is never negative), so the exchange
                // is played out once per capture.
                else if (StaticExchangeEvaluator.LosesAtLeast(board, move,
                             threshold: SearchParams.QsSeeThreshold))
                    continue;
            }

            // The move that reaches the child, so its correction-history key
            // names THIS capture and not a stale main-search move. The mover
            // is read before the make, exactly as the main search reads it, so
            // a promotion files under the pawn on both paths.
            if (UseQsStackMove)
            {
                _stackPiece[ply] = ContinuationHistory.PieceIndex(us, board.PieceTypeAt(move.From));
                _stackTo[ply] = move.To;
                _stackMove[ply] = move;
                _stackVictim[ply] = move.IsCapture ? CaptureHistory.VictimIndex(board, move) : 6;
            }

            if (legalityMask == 0)
                legalityMask = board.LegalityTestMask(inCheck);
            bool testLegality = Board.NeedsLegalityTest(move, legalityMask);
            _tt.Prefetch(board.PredictKey(move));
            _incremental?.PushMove(board, move);
            board.MakeMove(move);
            _tt.Prefetch(board.ZobristKey);

            // Discard moves that leave our own king in check.
            if (testLegality && board.IsSquareAttacked(board.KingSquare(us), board.SideToMove))
            {
                board.UnmakeMove();
                _incremental?.Pop();
                continue;
            }
            _incremental?.CompleteThreatDelta(board);
            // The child reads these entries only if it has to evaluate.
            _corrections.Prefetch(board, ContinuationCorrectionKey(ply + 1));

            moveCount++;
            int score = -Quiescence(board, -beta, -alpha, ply + 1, entryPly: entryPly);
            board.UnmakeMove();
            _incremental?.Pop();

            if (_stopped)
                return 0;

            if (score > bestScore)
            {
                bestScore = score;
                if (score > alpha)
                {
                    bestMove = move;
                    if (score >= beta)
                        break; // Fail high; fail-soft returns bestScore below.
                    alpha = score;
                }
            }
        }

        if (moveCount == 0)
        {
            // In check with no legal reply: checkmate. The ply is added so the
            // engine prefers the SHORTEST mate and, when mated, drags out the
            // longest defense - the same convention the main search uses.
            if (inCheck)
                return -MateScore + ply;

            // Exact stalemate. The old king-and-pawns shortcut missed legal
            // stalemates with a pinned minor. HasLegalMove generates into the
            // already-owned ply buffer and stops at the first legal quiet, so
            // correctness does not require allocating or filtering a full list.
            //
            // But it is asked at nearly every quiescence leaf, and generating a
            // whole move list to learn that a knight can move is most of what
            // those leaves cost. The evident-move probe settles almost all of
            // them from the bitboards without generating anything and is exact
            // in one direction only (true means a legal move exists), so the
            // full generator still answers whatever it could not prove. Same
            // answers at every node, so node counts are untouched.
            if (!MoveGenerator.HasEvidentLegalMove(board)
                && !MoveGenerator.HasLegalMove(board, moves))
                return 0;
        }

        // Save what this node learned, so the next visit can take the cutoff
        // above instead of repeating the whole capture sequence. Depth 0 with
        // a REAL bound is what distinguishes a quiescence result from the
        // eval-only entries written further up (BoundType.None).
        //
        // Never EXACT: quiescence searches a truncated move list, so its score
        // is a bound on the true value, never the value itself. The reference
        // stores LOWER or UPPER here for the same reason.
        //
        // The mate-score paths above return without storing - a mate found
        // here is relative to this ply and the store would need the root
        // distance folded in, which is what ToTT does but only for scores this
        // node actually searched for.
        if (UseQsFailHighBlend && bestScore > beta && Math.Abs(bestScore) < TbScoreBound)
            bestScore = (462 * bestScore + 562 * beta) / 1024;
        _tt.Store(board.ZobristKey, 0, ToTT(bestScore, ply), rawEval,
                  bestScore >= beta ? BoundType.LowerBound : BoundType.UpperBound,
                  bestMove, ttPv);

        return bestScore;
    }

    // Reconstructs the principal variation (the expected best play for both
    // sides) by walking the transposition table: play the best move, look up
    // the resulting position's stored best move, and repeat. The PV may be
    // shorter than the search depth when TT entries were overwritten. Each
    // stored move is validated against the legal moves of the position - a
    // TT index collision could otherwise inject a corrupt move.
    //
    // The walk also stops at the first repetition and at the fifty-move rule.
    // The table's moves go round in circles in a drawn position, so every
    // iteration printed a line of up to 128 moves, hundreds of them in a few
    // milliseconds, and the time the GUI took to read them came off the
    // engine's clock.
    private Move[] ExtractPv(Board board, Move firstMove, int maxLength)
    {
        bool IsLegal(Move move)
        {
            MoveGenerator.GenerateLegalMoves(board, _pvScratch);
            return _pvScratch.Contains(move);
        }

        var pv = new List<Move>(maxLength) { firstMove };
        board.MakeMove(firstMove);
        int made = 1;

        while (pv.Count < maxLength
               && board.HalfmoveClock < 100
               && board.CountRepetitions() == 0
               && _tt.Probe(board.ZobristKey, out TTEntry entry)
               && entry.BestMove != Move.None
               && IsLegal(entry.BestMove))
        {
            pv.Add(entry.BestMove);
            board.MakeMove(entry.BestMove);
            made++;
        }

        while (made-- > 0)
            board.UnmakeMove();

        return [.. pv];
    }

    private void CheckStop()
    {
        if (_cancellation.IsCancellationRequested
            || ElapsedMs >= _maxTimeMs
            || _nodes >= _maxNodes)
        {
            _stopped = true;
        }
    }

    // Mate and TB scores encode distance from the ROOT. Stored in the TT they
    // must be relative to the NODE, because the same position can be reached
    // at a different ply from another root.
    private static int ToTT(int score, int ply)
    {
        if (score >= TbScoreBound) return score + ply;
        if (score <= -TbScoreBound) return score - ply;
        return score;
    }

    private static int FromTT(int score, int ply)
    {
        if (score >= TbScoreBound) return score - ply;
        if (score <= -TbScoreBound) return score + ply;
        return score;
    }

    // Does the move give check with the moved piece itself? The picker's own
    // direct-check test, without its per-node context: one attack lookup from
    // the destination over the occupancy AFTER the move (the mover leaving
    // its square can be what opens the line). Discovered checks are not
    // seen. A promotion answers true so a promoting capture is never pruned
    // on the evaluation alone.
    private static bool GivesDirectCheck(Board board, Move move)
    {
        if (move.IsPromotion)
            return true;
        Color us = board.SideToMove;
        int to = move.To;
        ulong toBB = Bitboard.SquareBB(to);
        ulong king = Bitboard.SquareBB(board.KingSquare(Board.OppositeColor(us)));
        ulong occ = (board.AllOccupancy & ~Bitboard.SquareBB(move.From)) | toBB;
        ulong attacks = board.PieceTypeAt(move.From) switch
        {
            PieceType.Pawn => Attacks.Pawn(us, to),
            PieceType.Knight => Attacks.Knight(to),
            PieceType.Bishop => Attacks.Bishop(to, occ),
            PieceType.Rook => Attacks.Rook(to, occ),
            PieceType.Queen => Attacks.Queen(to, occ),
            _ => 0UL,
        };
        return (attacks & king) != 0;
    }

    // CaptureSeePruneDeep's test (see the field): does this capture lose more
    // than a margin grown by depth and eased by its capture history? A
    // negative margin cannot go through LosesAtLeast, whose early exit on
    // victim >= attacker only holds for a threshold of zero or more, so it
    // asks the full exchange whether the capture wins at least -margin.
    private bool CaptureSeePrunes(Board board, Move move, Color stm, int depth, int alpha, int bestScore)
    {
        if (bestScore <= -TbScoreBound)
            return false;
        PieceType mover = board.PieceTypeAt(move.From);
        if (alpha < 0 && mover != PieceType.Pawn && mover != PieceType.King
            && Bitboard.PopCount(board.Occupancy(stm)
                & ~board.Pieces(stm, PieceType.Pawn)
                & ~board.Pieces(stm, PieceType.King)) == 1)
            return false;
        int captHist = _captureHistory.Get(ContinuationHistory.PieceIndex(stm, mover), move.To,
                                           CaptureHistory.VictimIndex(board, move));
        int margin = 85 * depth + captHist * CaptureSeeHistK / 1024;
        return margin >= 0
            ? StaticExchangeEvaluator.LosesAtLeast(board, move, margin)
            : !StaticExchangeEvaluator.IsAtLeast(board, move, -margin);
    }

    // Noa's Zobrist key deliberately omits the halfmove clock. A decisive TT
    // score learned immediately after a zeroing move is therefore unsafe in
    // the same placement with a live rule-50 counter. Keep its move for
    // ordering, but conservatively refuse its bound until the counter resets.
    // The mate-distance relaxation of this test (TtMateReuse) was measured
    // and removed; see its tombstone in the option list.
    private static bool CanReuseTtScore(int score, int halfmoveClock)
        => halfmoveClock == 0 || (score > -TbScoreBound && score < TbScoreBound);

    // Reference is_shuffling: a quiet move that walks a piece back along the
    // path it came, deep in a line without progress (fifty-move clock >= 10,
    // ply >= 20, no null move in the last six plies; the null writes Move.None).
    // Six, not five: after a null at ply p the node at p + k is k - 1 plies
    // from it, and the reference needs at least six.
    private bool IsShuffling(Board board, Move move, int ply)
    {
        if (move.IsCapture || move.IsPromotion || board.HalfmoveClock < 10 || ply < 20)
            return false;
        for (int i = 1; i <= 6; i++)
            if (_stackMove[ply - i] == Move.None)
                return false;
        return move.From == _stackMove[ply - 2].To && _stackMove[ply - 2].From == _stackMove[ply - 4].To;
    }

}
