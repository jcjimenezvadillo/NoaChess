using System.Globalization;
using System.Linq;
using NoaChess.Engine.Search;
namespace NoaChess.UCI.Options;

// The engine options exposed over UCI ("setoption name X value Y").
// - Hash: transposition table size in MB.
// - Threads: number of parallel search threads (Lazy SMP). 1 keeps the exact
//   single-threaded search; more threads share the transposition table.
// - MoveOverhead: per-move milliseconds reserved for GUI/network latency.
//   The time manager deducts it once per expected remaining move
//   (overhead x horizon), so the default must stay small: 100 ms would
//   reserve over 5 s of the clock and collapse low-clock bullet endgames to
//   instant moves. Raise it for laggy online play, not for local GUIs.
// - UseNNUE / EvalFile: neural evaluation switch and model path (v2.0).
public sealed class UciOptions
{
    // Largest table the options accept. The table indexes 16-byte entries with an int (good for 32 GB) and its
    // fallback block is one managed array whose length is (bytes / 8) as an int (good for 8 GB), so 8192 is the
    // safe ceiling; the bot sets 4096 and the table is still rounded down to a power of two of clusters.
    public const int MaxHashMb = 8192;
    public int Hash { get; private set; } = 64;
    // Transposition table in large pages when the OS grants them (Windows,
    // "Lock pages in memory"); falls back to normal pages silently.
    // OFF since v6.7.19: +5.9 +/- 4.5 Elo, LLR +3.01, H1 over 5,754 games at 10+0.1,
    // one thread, two swapped-order instances pooled.
    public bool LargePages { get; private set; } = false;
    // The network's transformer weights in large pages (same privilege). Until
    // v6.7.20 "LargePages" switched this too, so turning the table's pages off
    // in v6.7.19 moved the weights to small pages without measuring them.
    public bool NnueLargePages { get; private set; } = false;
    public int Threads { get; private set; } = 1;
    public int MoveOverhead { get; private set; } = 30;
    public bool Ponder { get; private set; }
    public bool UseNnue { get; private set; }
    public bool UseNnueExplicitlySet { get; private set; }
    public string EvalFile { get; private set; } = "";
    public string Profile { get; private set; } = "Default";
    public bool Optimism { get; private set; }
    public bool PruningLadder { get; private set; }
    public bool PruningLadderFutility { get; private set; } = true;
    public bool StatScoreLmr { get; private set; } = true;
    public bool NodeTimeFactor { get; private set; }
    public bool EvalStabilityTime { get; private set; }
    public bool RootSafetyNet { get; private set; }
    // Floor on the fresh thinking after a ponderhit (see AlphaBetaSearch.UsePonderMinThink).
    public bool PonderMinThink { get; private set; }
    // Easy-move cut only when winning (see AlphaBetaSearch.UseEasyMoveWinOnly).
    public bool EasyMoveWinOnly { get; private set; } = true;
    // Damp the easy/obvious-move cuts at slow controls (see AlphaBetaSearch.UseSlowTcEasyMoveDamp).
    public bool SlowTcEasyMoveDamp { get; private set; } = true;
    // Quiescence moves recorded on the search stack (see AlphaBetaSearch.UseQsStackMove).
    public bool QsStackMove { get; private set; }
    // Checking quiets exempt from futility (see AlphaBetaSearch.UseCheckExemptFutility).
    public bool CheckExemptFutility { get; private set; } = true;
    // Window clamped to the reachable mate scores (see AlphaBetaSearch.UseMateDistancePruning).
    public bool MateDistancePruning { get; private set; } = true;
    // Transposition cutoff refused at PV nodes (see AlphaBetaSearch.UseTtNoPvCutoff).
    public bool TtNoPvCutoff { get; private set; } = true;
    // Suspend the easy-move cut under fifty-move pressure (see AlphaBetaSearch).
    public bool EasyMoveFiftyGuard { get; private set; } = true;
    // Break ties between equal-scored root moves in drawn positions (see AlphaBetaSearch).
    public bool DrawTieBreak { get; private set; }
    public bool SmpOvershootTaper { get; private set; } = true;
    // The 2026-09-08 audit switches (see AlphaBetaSearch for each one).
    public bool RepetitionAfterRoot { get; private set; }
    // The reference repetition rule only while the root is worse (see AlphaBetaSearch.UseRepetitionStrictWhenWorse).
    public bool RepetitionStrictWhenWorse { get; private set; } = true;
    // ...where "worse" also reads the previous search's score (see AlphaBetaSearch.RepetitionHintScore).
    public bool RepetitionSearchHint { get; private set; } = true;
    public bool NmpNonPvOnly { get; private set; } = true;
    public bool NmpCutNodeOnly { get; private set; }
    public bool TtEvalRefine { get; private set; } = true;
    public bool TtKeepMoveOnFailLow { get; private set; } = true;
    public bool RootScoreOrdering { get; private set; } = true;
    public bool LmpAllDepths { get; private set; } = true;
    public bool QuietSeePrune { get; private set; } = true;
    public bool PriorFailLowBonus { get; private set; } = true;
    public bool HindsightDepth { get; private set; } = true;
    public bool CaptureSeePruneDeep { get; private set; } = true;
    public int CaptureSeeHistK { get; private set; } = 42;
    // Percent multiplier on the clock optimum (see TimeManager.FromClock).
    public int TimeScale { get; private set; } = 100;
    // Move picker magnitudes (see MovePicker.CheckBonus / ThreatEscapeWeight).
    public int PickerCheckBonus { get; private set; } = 16_384;
    public int PickerThreatWeight { get; private set; } = 20;
    // Skip the between-search history halving on a ponderhit relaunch (see AlphaBetaSearch).
    public bool NoDecayOnRelaunch { get; private set; }
    public bool QsChecks { get; private set; }
    public bool FutilityFailSoft { get; private set; } = true;
    public bool HistoryPrune { get; private set; }
    public int HistoryPruneScale { get; private set; } = 20;
    // Search sweep of 2026-09-21 (see AlphaBetaSearch for each one).
    public bool PruneLossGuard { get; private set; } = true;
    public bool LosingCaptureOrder { get; private set; } = true;
    public bool SmallProbCutExact { get; private set; } = true;
    public bool ImprovingAboveBeta { get; private set; } = true;
    public bool GoodCaptureSlack { get; private set; } = true;
    // Re-investigation of 2026-09-21 (see AlphaBetaSearch for each one).
    public bool HistoryPruneCounts { get; private set; }
    public bool NmpEvalR { get; private set; } = true;
    public bool TtCutoffHistory { get; private set; }
    public bool CutoffCountLmrAllNode { get; private set; }
    public bool PvWindowEarly { get; private set; } = true;
    public bool TtRule50Guard { get; private set; }
    public bool QsContCorrection { get; private set; }
    public bool SingularTight { get; private set; }
    public bool QsEntryKey { get; private set; }
    // Spend a clock lead over the opponent (see UciLoop.ParseLimits). ON since
    // v5.8.1 at the user's explicit request: the bot ends games with up to twice
    // the opponent's clock, which is depth left unused.
    public bool ClockLead { get; private set; } = true;
    // 12-09, SPRT candidate: ClockLead only ever SCALES UP when this side holds
    // more clock than the opponent - there was no symmetric brake for the
    // opposite case. Observed live (vs Bothev, a strong/sharp opponent): once
    // slightly behind on the clock, nothing pulls back, and repeated
    // "unstable position, extend" moves compound the deficit move after move.
    // Mirrors ClockLead's own ratio/cap, just downward.
    public bool ClockDeficitBrake { get; private set; } = true;
    public bool SmpDiversify { get; private set; } = true;
    public bool AspFailHighReduce { get; private set; } = true;
    public bool AspRecentreLow { get; private set; } = true;
    public bool SingularDouble { get; private set; } = true;
    public bool QsFailHighBlend { get; private set; } = true;
    public bool SmpAspDiversify { get; private set; }
    public bool SmpVoteAll { get; private set; }
    public bool CutNodeLmr { get; private set; } = true;
    public bool CutNodeLmrTtPv { get; private set; }
    public bool SingularRfp { get; private set; } = true;
    public bool PvQuietPrune { get; private set; }
    public bool FailLowCorrection { get; private set; }
    public bool DynamicAspiration { get; private set; }
    public bool HistoryBonus { get; private set; }
    public bool CorrectionLmr { get; private set; }
    public bool KillerShallowing { get; private set; } = true;
    public bool TbPvCap { get; private set; }
    public bool TbResistance { get; private set; } = true;
    public bool TbDrawProbeAlways { get; private set; } = true;
    // Progress tie-break in tablebase-won roots outside the tables (see AlphaBetaSearch.UseTbWinTieBreak).
    public bool TbWinTieBreak { get; private set; } = true;
    // Resistance tie-break in plainly lost roots (see AlphaBetaSearch.UseLostResistance).
    public bool LostResistance { get; private set; }
    public int LostResistanceBound { get; private set; } = 600;
    // What a draw costs the side that started the search, in centipawns.
    // Zero is the historical behaviour and the default. See
    // AlphaBetaSearch.ContemptCp for why the mechanism exists and why it
    // cannot be measured by self-play.
    public int Contempt { get; private set; }
    // Our own rating, which UCI has no way to tell the engine. Zero (the
    // default) means "apply Contempt flat", which is the behaviour that
    // existed before rating scaling. Set it and Contempt is scaled by how far
    // we outrate the opponent - see UciLoop.EffectiveContempt for why.
    public int ContemptOwnRating { get; private set; }
    // The raw "UCI_Opponent" string the GUI sent, kept only so the rating can
    // be parsed out of it. lichess-bot sends this for every game when the
    // engine declares the option.
    public string UciOpponent { get; private set; } = "";
    // The opponent's rating parsed out of UciOpponent, or null when the GUI
    // sent "none" or nothing at all.
    public int? OpponentRating { get; private set; }
    // How near the tablebases the won-band tie-break may decide; 32 is the
    // 5.8.1 behaviour of always. See AlphaBetaSearch.WonBandMaxMen.
    public int WonBandMaxMen { get; private set; } = 8;
    public bool WonBandPromoGuard { get; private set; } = true;
    public bool CaptureLmr { get; private set; }
    // Convert a pondered search in place on "ponderhit" instead of relaunching
    // it over the warm table. Affects nothing unless the GUI actually ponders.
    // MEASURED -23.7 [-41.2, -6.3] at 60+1 with ponder on both arms, H0 at 382
    // games, with zero time forfeits - it lost on chess, not on the clock.
    // Kept inert; the full record is in AlphaBetaSearch.ApplyClockLimits.
    public bool PonderInPlace { get; private set; }
    // ON by default since 5.9.25: on the Lichess bots it took the instant
    // ponderhit replies from 11 of 32 to 0 of 13 in the first game, and the
    // 180+2 ponder gauntlet against three foreign engines read +8 Elo for it
    // (inside the noise) with no time forfeit.
    public bool PonderContinue { get; private set; } = true;
    // The clock lead PonderContinue needs, in percent of the opponent's clock
    // (125 = a quarter more; 100 = equal clocks or better).
    public int PonderContinueLead { get; private set; } = 125;
    // Cap the clock optimum at half the move's hard maximum (see
    // TimeManager.FromClock). Off until a ponder-on clock match against
    // foreign engines on a quiet machine says otherwise; fixed-node SPRTs
    // cannot see it.
    public bool ClockOptimumHalfMax { get; private set; }

    // Must match EngineProfile.ByName and the combo declaration in Print().
    private static readonly string[] KnownProfiles =
        ["Default", "Bullet", "WideWindow", "EarlyLmr"];
    public string DebugLogFile { get; private set; } = "";

    // ---- Syzygy endgame tablebases ----
    // SyzygyPath: semicolon-separated directories holding the .rtbw/.rtbz
    // files; empty disables probing entirely.
    // SyzygyProbeDepth: probing costs a file read, so shallow nodes can skip
    // it. 1 means "probe everywhere the piece count allows".
    // SyzygyProbeLimit: never probe positions with more men than this, even if
    // larger tables happen to be installed.
    // Syzygy50MoveRule: when false, cursed wins and blessed losses are treated
    // as plain wins and losses (used for analysis where the rule is ignored).
    public string SyzygyPath { get; private set; } = "";
    public int SyzygyProbeDepth { get; private set; } = 1;
    // ---- HISTORY: lowered 7 -> 5 on 2026-08-22, RESTORED TO 7 the next day ----
    // (v5.0.2.1: the 4.4x probe cost below was measured with the tables on a
    // mechanical drive while the bot ran them from an SSD, and v5.0.3 had never
    // been measured against v5.0.1; see CHANGELOG.md, 2026-08-23). The default
    // is 7. The record of why it was lowered is kept below because the cost
    // question it raises is real; v6.0.2 re-measures it with the tables on the
    // SSD.
    //
    // THE COMPLAINT THAT STARTED IT. Two bot games where the engine gave away a
    // QUEEN for a pawn and, in another, a BISHOP for a pawn. Both moves won, but
    // no other engine plays them, and the cause is this option.
    //
    // WHY IT HAPPENS. A tablebase win is scored TbWin - ply, so entering the
    // tables SOONER scores HIGHER - and the way to enter sooner is to take
    // pieces off the board. The position is not better for having fewer pieces;
    // only the scoring says so. The ply term is borrowed from mate scoring,
    // where reaching mate sooner genuinely is better, and here it measures the
    // wrong distance entirely: distance to entering the table, not distance to
    // winning. With 6-man tables loaded, a single sacrifice from a 7-man
    // position buys a "proven win" worth ~19,987 against a heuristic +1,500, so
    // the trade always looks good.
    //
    // MEASURED, both positions, same binary, only this option changed:
    //     limit 7   Qxa5+ (queen for a pawn)      /  score 19981, keeps Bxf5
    //     limit 5   Qe3   (keeps the queen)       /  Kf2, score 1836, keeps the bishop
    // Lowering the limit removes both moves. It is not a storage question: it
    // would happen the same on the fastest disk.
    //
    // IT ALSO REMOVES AN ENORMOUS I/O COST, which is a separate finding. The
    // 6-man set is 160 GB against 0.98 GB for everything up to 5 men, and
    // probing it costs 4.4x the speed (211k nps against 923k on the same
    // position). On a mechanical drive that is fatal - a fixed-node-free SPRT
    // lost 37 of 95 games ON TIME with tables against ZERO without them.
    //
    // WHAT IS STILL OPEN, stated so nobody reads more into this than it says:
    // even the small tables measured -20.2 Elo [-40.1, -0.5] against no tables
    // at all at 10+0.1, over 464 games. That says tablebases may not be worth
    // their probe cost at fast time controls AT ALL, but 10+0.1 is faster than
    // anything the bots play, so dropping them entirely needs a measurement at a
    // representative time control before it is done.
    public int SyzygyProbeLimit { get; private set; } = 7;
    public bool Syzygy50MoveRule { get; private set; } = true;

    // Prints the option declarations the GUI expects right after "id".
    public void Print(TextWriter output)
    {
        output.WriteLine($"option name Hash type spin default 64 min 1 max {MaxHashMb}");
        output.WriteLine("option name LargePages type check default false");
        output.WriteLine("option name NnueLargePages type check default false");
        output.WriteLine("option name Threads type spin default 1 min 1 max 32");
        output.WriteLine("option name MoveOverhead type spin default 30 min 0 max 5000");
        output.WriteLine("option name Ponder type check default false");
        // The embedded model is switched on when it loads unless the GUI sends false, so true is the real default.
        output.WriteLine("option name UseNNUE type check default true");
        output.WriteLine("option name EvalFile type string default <empty>");
        output.WriteLine("option name Profile type combo default Default var Default var Bullet var WideWindow var EarlyLmr");
        output.WriteLine("option name Optimism type check default false");
        output.WriteLine("option name PruningLadder type check default false");
        output.WriteLine("option name PruningLadderFutility type check default true");
        output.WriteLine("option name StatScoreLmr type check default true");
        output.WriteLine("option name NodeTimeFactor type check default false");
        output.WriteLine("option name EvalStabilityTime type check default false");
        output.WriteLine("option name RootSafetyNet type check default false");
        output.WriteLine("option name PonderMinThink type check default false");
        output.WriteLine("option name EasyMoveWinOnly type check default true");
        output.WriteLine("option name SlowTcEasyMoveDamp type check default true");
        output.WriteLine("option name QsStackMove type check default false");
        output.WriteLine("option name CheckExemptFutility type check default true");
        output.WriteLine("option name MateDistancePruning type check default true");
        output.WriteLine("option name TtNoPvCutoff type check default true");
        output.WriteLine("option name EasyMoveFiftyGuard type check default true");
        output.WriteLine("option name DrawTieBreak type check default false");
        output.WriteLine("option name SmpOvershootTaper type check default true");
        output.WriteLine("option name RepetitionAfterRoot type check default false");
        output.WriteLine("option name RepetitionStrictWhenWorse type check default true");
        output.WriteLine("option name RepetitionSearchHint type check default true");
        output.WriteLine("option name NmpNonPvOnly type check default true");
        output.WriteLine("option name NmpCutNodeOnly type check default false");
        output.WriteLine("option name TtEvalRefine type check default true");
        output.WriteLine("option name TtKeepMoveOnFailLow type check default true");
        output.WriteLine("option name RootScoreOrdering type check default true");
        output.WriteLine("option name LmpAllDepths type check default true");
        output.WriteLine("option name QuietSeePrune type check default true");
        output.WriteLine("option name PriorFailLowBonus type check default true");
        output.WriteLine("option name HindsightDepth type check default true");
        output.WriteLine("option name CaptureSeePruneDeep type check default true");
        output.WriteLine("option name CaptureSeeHistK type spin default 42 min 0 max 1024");
        output.WriteLine("option name TimeScale type spin default 100 min 50 max 200");
        output.WriteLine("option name PickerCheckBonus type spin default 16384 min 0 max 65536");
        output.WriteLine("option name PickerThreatWeight type spin default 20 min 0 max 100");
        output.WriteLine("option name NoDecayOnRelaunch type check default false");
        output.WriteLine("option name QsChecks type check default false");
        output.WriteLine("option name FutilityFailSoft type check default true");
        output.WriteLine("option name HistoryPrune type check default false");
        output.WriteLine("option name HistoryPruneScale type spin default 20 min 1 max 8192");
        output.WriteLine("option name PruneLossGuard type check default true");
        output.WriteLine("option name LosingCaptureOrder type check default true");
        output.WriteLine("option name SmallProbCutExact type check default true");
        output.WriteLine("option name ImprovingAboveBeta type check default true");
        output.WriteLine("option name GoodCaptureSlack type check default true");
        output.WriteLine("option name HistoryPruneCounts type check default false");
        output.WriteLine("option name NmpEvalR type check default true");
        output.WriteLine("option name TtCutoffHistory type check default false");
        output.WriteLine("option name CutoffCountLmrAllNode type check default false");
        output.WriteLine("option name PvWindowEarly type check default true");
        output.WriteLine("option name TtRule50Guard type check default false");
        output.WriteLine("option name QsContCorrection type check default false");
        output.WriteLine("option name SingularTight type check default false");
        output.WriteLine("option name QsEntryKey type check default false");
        output.WriteLine("option name ClockLead type check default true");
        output.WriteLine("option name ClockDeficitBrake type check default true");
        output.WriteLine("option name SmpDiversify type check default true");
        output.WriteLine("option name AspFailHighReduce type check default true");
        output.WriteLine("option name AspRecentreLow type check default true");
        output.WriteLine("option name SingularDouble type check default true");
        output.WriteLine("option name QsFailHighBlend type check default true");
        output.WriteLine("option name SmpAspDiversify type check default false");
        output.WriteLine("option name SmpVoteAll type check default false");
        output.WriteLine("option name CutNodeLmr type check default true");
        output.WriteLine("option name CutNodeLmrTtPv type check default false");
        output.WriteLine("option name SingularRfp type check default true");
        output.WriteLine("option name PvQuietPrune type check default false");
        output.WriteLine("option name FailLowCorrection type check default false");
        output.WriteLine("option name DynamicAspiration type check default false");
        output.WriteLine("option name HistoryBonus type check default false");
        output.WriteLine("option name CorrectionLmr type check default false");
        output.WriteLine("option name KillerShallowing type check default true");
        output.WriteLine("option name TbPvCap type check default false");
        output.WriteLine("option name TbResistance type check default true");
        output.WriteLine("option name TbDrawProbeAlways type check default true");
        output.WriteLine("option name TbWinTieBreak type check default true");
        output.WriteLine("option name WonBandMaxMen type spin default 8 min 4 max 32");
        output.WriteLine("option name WonBandPromoGuard type check default true");
        output.WriteLine("option name LostResistance type check default false");
        output.WriteLine("option name LostResistanceBound type spin default 600 min 100 min 100 max 5000".Replace("min 100 min 100", "min 100"));
        output.WriteLine("option name Contempt type spin default 0 min -100 max 100");
        output.WriteLine("option name ContemptOwnRating type spin default 0 min 0 max 4000");
        output.WriteLine("option name UCI_Opponent type string default <empty>");
        output.WriteLine("option name CaptureLmr type check default false");
        output.WriteLine("option name PonderInPlace type check default false");
        output.WriteLine("option name PonderContinue type check default true");
        output.WriteLine("option name PonderContinueLead type spin default 125 min 0 max 1000");
        output.WriteLine("option name ClockOptimumHalfMax type check default false");
        output.WriteLine("option name SyzygyPath type string default <empty>");
        output.WriteLine("option name SyzygyProbeDepth type spin default 1 min 1 max 100");
        output.WriteLine("option name SyzygyProbeLimit type spin default 7 min 0 max 7");
        output.WriteLine("option name Syzygy50MoveRule type check default true");
        output.WriteLine("option name Debug Log File type string default <empty>");
        // The search constants open to a joint retune (see SearchParams), one
        // spin each, defaulting to the engine's value (the 2026-10-05 SPSA).
        foreach (SearchParams.Param p in SearchParams.All)
            output.WriteLine($"option name Tune_{p.Name} type spin default {p.Default} min {p.Min} max {p.Max}");
    }

    // Applies "setoption name <name> value <value>". Returns the canonical
    // option name that changed, or null if the option is unknown/invalid
    // (UCI mandates silently ignoring those).
    public string? Set(string name, string value)
    {
        switch (name.ToLowerInvariant())
        {
            case "hash" when int.TryParse(value, out int hash):
                Hash = Math.Clamp(hash, 1, MaxHashMb);
                return "Hash";

            case "largepages" when bool.TryParse(value, out bool largePages):
                LargePages = largePages;
                return "LargePages";

            case "nnuelargepages" when bool.TryParse(value, out bool nnueLargePages):
                NnueLargePages = nnueLargePages;
                return "NnueLargePages";

            case "threads" when int.TryParse(value, out int threads):
                Threads = Math.Clamp(threads, 1, 32); // Lazy SMP parallel search.
                return "Threads";

            case "moveoverhead" when int.TryParse(value, out int overhead):
                MoveOverhead = Math.Clamp(overhead, 0, 5000);
                return "MoveOverhead";

            case "ponder" when bool.TryParse(value, out bool ponder):
                Ponder = ponder; // The GUI drives pondering; we just declare support.
                return "Ponder";

            case "usennue" when bool.TryParse(value, out bool useNnue):
                UseNnue = useNnue;
                UseNnueExplicitlySet = true;
                return "UseNNUE";

            case "evalfile":
                EvalFile = value == "<empty>" ? "" : value;
                return "EvalFile";

            case "profile":
                // The known names are listed ONCE. The previous version tested
                // for "Bullet" and mapped everything else to "Default", so a
                // profile added to EngineProfile but not here was accepted by
                // the parser and then silently ignored - two arms of an SPRT
                // selecting different profiles would have played identical
                // chess and reported a perfect draw as if it were a result.
                // Caught by a positive control, not by a test.
                Profile = KnownProfiles.FirstOrDefault(
                    p => p.Equals(value, StringComparison.OrdinalIgnoreCase)) ?? "Default";
                return "Profile";

            case "optimism" when bool.TryParse(value, out bool optimism):
                Optimism = optimism;
                return "Optimism";

            case "pruningladder" when bool.TryParse(value, out bool ladder):
                PruningLadder = ladder;
                return "PruningLadder";

            case "pruningladderfutility" when bool.TryParse(value, out bool ladFut):
                PruningLadderFutility = ladFut;
                return "PruningLadderFutility";
            case "statscorelmr" when bool.TryParse(value, out bool statLmr):
                StatScoreLmr = statLmr;
                return "StatScoreLmr";
            case "nodetimefactor" when bool.TryParse(value, out bool ntf):
                NodeTimeFactor = ntf;
                return "NodeTimeFactor";
            case "evalstabilitytime" when bool.TryParse(value, out bool est):
                EvalStabilityTime = est;
                return "EvalStabilityTime";
            case "rootsafetynet" when bool.TryParse(value, out bool rsn):
                RootSafetyNet = rsn;
                return "RootSafetyNet";
            case "ponderminthink" when bool.TryParse(value, out bool pmt):
                PonderMinThink = pmt;
                return "PonderMinThink";
            case "easymovewinonly" when bool.TryParse(value, out bool emw):
                EasyMoveWinOnly = emw;
                return "EasyMoveWinOnly";
            case "slowtceasymovedamp" when bool.TryParse(value, out bool stcd):
                SlowTcEasyMoveDamp = stcd;
                return "SlowTcEasyMoveDamp";
            case "qsstackmove" when bool.TryParse(value, out bool qsm):
                QsStackMove = qsm;
                return "QsStackMove";
            case "checkexemptfutility" when bool.TryParse(value, out bool cef):
                CheckExemptFutility = cef;
                return "CheckExemptFutility";
            case "matedistancepruning" when bool.TryParse(value, out bool mdp):
                MateDistancePruning = mdp;
                return "MateDistancePruning";
            case "ttnopvcutoff" when bool.TryParse(value, out bool tnp):
                TtNoPvCutoff = tnp;
                return "TtNoPvCutoff";
            case "easymovefiftyguard" when bool.TryParse(value, out bool emf):
                EasyMoveFiftyGuard = emf;
                return "EasyMoveFiftyGuard";
            case "drawtiebreak" when bool.TryParse(value, out bool dtb):
                DrawTieBreak = dtb;
                return "DrawTieBreak";
            case "smpovershoottaper" when bool.TryParse(value, out bool sot):
                SmpOvershootTaper = sot;
                return "SmpOvershootTaper";
            case "repetitionafterroot" when bool.TryParse(value, out bool rar):
                RepetitionAfterRoot = rar;
                return "RepetitionAfterRoot";
            case "repetitionstrictwhenworse" when bool.TryParse(value, out bool rsw):
                RepetitionStrictWhenWorse = rsw;
                return "RepetitionStrictWhenWorse";
            case "repetitionsearchhint" when bool.TryParse(value, out bool rsh):
                RepetitionSearchHint = rsh;
                return "RepetitionSearchHint";
            case "nmpnonpvonly" when bool.TryParse(value, out bool nnp):
                NmpNonPvOnly = nnp;
                return "NmpNonPvOnly";
            case "nmpcutnodeonly" when bool.TryParse(value, out bool ncn):
                NmpCutNodeOnly = ncn;
                return "NmpCutNodeOnly";
            case "ttevalrefine" when bool.TryParse(value, out bool ter):
                TtEvalRefine = ter;
                return "TtEvalRefine";
            case "ttkeepmoveonfaillow" when bool.TryParse(value, out bool tkm):
                TtKeepMoveOnFailLow = tkm;
                return "TtKeepMoveOnFailLow";
            case "rootscoreordering" when bool.TryParse(value, out bool rso):
                RootScoreOrdering = rso;
                return "RootScoreOrdering";
            case "timescale" when int.TryParse(value, out int ts):
                TimeScale = Math.Clamp(ts, 50, 200);
                return "TimeScale";
            case "pickercheckbonus" when int.TryParse(value, out int pcb):
                PickerCheckBonus = Math.Clamp(pcb, 0, 65536);
                return "PickerCheckBonus";
            case "pickerthreatweight" when int.TryParse(value, out int ptw):
                PickerThreatWeight = Math.Clamp(ptw, 0, 100);
                return "PickerThreatWeight";
            case "nodecayonrelaunch" when bool.TryParse(value, out bool ndr):
                NoDecayOnRelaunch = ndr;
                return "NoDecayOnRelaunch";
            case "qschecks" when bool.TryParse(value, out bool qsc):
                QsChecks = qsc;
                return "QsChecks";
            case "futilityfailsoft" when bool.TryParse(value, out bool ffs):
                FutilityFailSoft = ffs;
                return "FutilityFailSoft";
            case "historyprune" when bool.TryParse(value, out bool hpr):
                HistoryPrune = hpr;
                return "HistoryPrune";
            case "historyprunescale" when int.TryParse(value, out int hps):
                HistoryPruneScale = Math.Clamp(hps, 1, 8192);
                return "HistoryPruneScale";
            case "prunelossguard" when bool.TryParse(value, out bool plg):
                PruneLossGuard = plg;
                return "PruneLossGuard";
            case "losingcaptureorder" when bool.TryParse(value, out bool lco):
                LosingCaptureOrder = lco;
                return "LosingCaptureOrder";
            case "smallprobcutexact" when bool.TryParse(value, out bool spe):
                SmallProbCutExact = spe;
                return "SmallProbCutExact";
            case "improvingabovebeta" when bool.TryParse(value, out bool iab):
                ImprovingAboveBeta = iab;
                return "ImprovingAboveBeta";
            case "goodcaptureslack" when bool.TryParse(value, out bool gcs):
                GoodCaptureSlack = gcs;
                return "GoodCaptureSlack";
            case "historyprunecounts" when bool.TryParse(value, out bool ri0):
                HistoryPruneCounts = ri0;
                return "HistoryPruneCounts";
            case "nmpevalr" when bool.TryParse(value, out bool ri2):
                NmpEvalR = ri2;
                return "NmpEvalR";
            case "ttcutoffhistory" when bool.TryParse(value, out bool ri5):
                TtCutoffHistory = ri5;
                return "TtCutoffHistory";
            case "cutoffcountlmrallnode" when bool.TryParse(value, out bool ri8):
                CutoffCountLmrAllNode = ri8;
                return "CutoffCountLmrAllNode";
            case "pvwindowearly" when bool.TryParse(value, out bool ri10):
                PvWindowEarly = ri10;
                return "PvWindowEarly";
            case "ttrule50guard" when bool.TryParse(value, out bool ri11):
                TtRule50Guard = ri11;
                return "TtRule50Guard";
            case "qscontcorrection" when bool.TryParse(value, out bool qcc):
                QsContCorrection = qcc;
                return "QsContCorrection";
            case "singulartight" when bool.TryParse(value, out bool sgt):
                SingularTight = sgt;
                return "SingularTight";
            case "qsentrykey" when bool.TryParse(value, out bool qek):
                QsEntryKey = qek;
                return "QsEntryKey";
            case "clocklead" when bool.TryParse(value, out bool cld):
                ClockLead = cld;
                return "ClockLead";
            case "clockdeficitbrake" when bool.TryParse(value, out bool cdb):
                ClockDeficitBrake = cdb;
                return "ClockDeficitBrake";
            case "lmpalldepths" when bool.TryParse(value, out bool lad):
                LmpAllDepths = lad;
                return "LmpAllDepths";
            case "priorfaillowbonus" when bool.TryParse(value, out bool a0):
                PriorFailLowBonus = a0;
                return "PriorFailLowBonus";
            case "hindsightdepth" when bool.TryParse(value, out bool b0):
                HindsightDepth = b0;
                return "HindsightDepth";
            case "quietseeprune" when bool.TryParse(value, out bool qsp):
                QuietSeePrune = qsp;
                return "QuietSeePrune";
            case "captureseeprunedeep" when bool.TryParse(value, out bool csp):
                CaptureSeePruneDeep = csp;
                return "CaptureSeePruneDeep";
            case "captureseehistk" when int.TryParse(value, out int cshk):
                CaptureSeeHistK = Math.Clamp(cshk, 0, 1024);
                return "CaptureSeeHistK";
            case "smpdiversify" when bool.TryParse(value, out bool sdv):
                SmpDiversify = sdv;
                return "SmpDiversify";
            case "aspfailhighreduce" when bool.TryParse(value, out bool afh):
                AspFailHighReduce = afh;
                return "AspFailHighReduce";
            case "asprecentrelow" when bool.TryParse(value, out bool arl):
                AspRecentreLow = arl;
                return "AspRecentreLow";
            case "singulardouble" when bool.TryParse(value, out bool sdb):
                SingularDouble = sdb;
                return "SingularDouble";
            case "qsfailhighblend" when bool.TryParse(value, out bool v_qsfailhighblend):
                QsFailHighBlend = v_qsfailhighblend;
                return "QsFailHighBlend";
            case "smpaspdiversify" when bool.TryParse(value, out bool sad):
                SmpAspDiversify = sad;
                return "SmpAspDiversify";
            case "smpvoteall" when bool.TryParse(value, out bool sva):
                SmpVoteAll = sva;
                return "SmpVoteAll";
            case "cutnodelmr" when bool.TryParse(value, out bool cutLmr):
                CutNodeLmr = cutLmr;
                return "CutNodeLmr";
            case "cutnodelmrttpv" when bool.TryParse(value, out bool cutLmrTtPv):
                CutNodeLmrTtPv = cutLmrTtPv;
                return "CutNodeLmrTtPv";
            case "singularrfp" when bool.TryParse(value, out bool v_singularrfp):
                SingularRfp = v_singularrfp;
                return "SingularRfp";
            case "pvquietprune" when bool.TryParse(value, out bool v_pvquietprune):
                PvQuietPrune = v_pvquietprune;
                return "PvQuietPrune";
            case "faillowcorrection" when bool.TryParse(value, out bool flc):
                FailLowCorrection = flc;
                return "FailLowCorrection";
            case "dynamicaspiration" when bool.TryParse(value, out bool dyna):
                DynamicAspiration = dyna;
                return "DynamicAspiration";
            case "historybonus" when bool.TryParse(value, out bool hb):
                HistoryBonus = hb;
                return "HistoryBonus";
            case "correctionlmr" when bool.TryParse(value, out bool clmr):
                CorrectionLmr = clmr;
                return "CorrectionLmr";
            case "killershallowing" when bool.TryParse(value, out bool ks):
                KillerShallowing = ks;
                return "KillerShallowing";
            case "tbpvcap" when bool.TryParse(value, out bool tbc):
                TbPvCap = tbc;
                return "TbPvCap";
            case "tbresistance" when bool.TryParse(value, out bool tbr):
                TbResistance = tbr;
                return "TbResistance";
            case "tbdrawprobealways" when bool.TryParse(value, out bool tbd):
                TbDrawProbeAlways = tbd;
                return "TbDrawProbeAlways";
            case "tbwintiebreak" when bool.TryParse(value, out bool tbw):
                TbWinTieBreak = tbw;
                return "TbWinTieBreak";
            case "lostresistance" when bool.TryParse(value, out bool lrs):
                LostResistance = lrs;
                return "LostResistance";
            case "wonbandpromoguard" when bool.TryParse(value, out bool wpg):
                WonBandPromoGuard = wpg;
                return "WonBandPromoGuard";
            case "wonbandmaxmen" when int.TryParse(value, out int wbm):
                WonBandMaxMen = Math.Clamp(wbm, 4, 32);
                return "WonBandMaxMen";
            case "lostresistancebound" when int.TryParse(value, out int lrb):
                LostResistanceBound = Math.Clamp(lrb, 100, 5000);
                return "LostResistanceBound";
            case "contempt" when int.TryParse(value, out int cont):
                Contempt = Math.Clamp(cont, -100, 100);
                return "Contempt";

            case "contemptownrating" when int.TryParse(value, out int own):
                ContemptOwnRating = Math.Clamp(own, 0, 4000);
                return "ContemptOwnRating";

            // "UCI_Opponent value <title> <elo> <computer|human> <name>", where
            // title and elo are both allowed to be the literal "none". Only the
            // rating is used, and anything unparseable leaves it null rather
            // than guessing - a wrong rating would silently mis-scale contempt,
            // which is worse than not scaling it at all.
            case "uci_opponent":
                UciOpponent = value;
                OpponentRating = null;
                foreach (string token in value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (int.TryParse(token, out int elo) && elo is > 0 and <= 4000)
                    {
                        OpponentRating = elo;
                        break;
                    }
                }
                return "UCI_Opponent";
            case "capturelmr" when bool.TryParse(value, out bool clm):
                CaptureLmr = clm;
                return "CaptureLmr";
            case "ponderinplace" when bool.TryParse(value, out bool pip):
                PonderInPlace = pip;
                return "PonderInPlace";
            case "pondercontinue" when bool.TryParse(value, out bool pcn):
                PonderContinue = pcn;
                return "PonderContinue";
            case "pondercontinuelead" when int.TryParse(value, out int pcl):
                PonderContinueLead = Math.Clamp(pcl, 0, 1000);
                return "PonderContinueLead";
            case "clockoptimumhalfmax" when bool.TryParse(value, out bool ohm):
                ClockOptimumHalfMax = ohm;
                return "ClockOptimumHalfMax";

            case "syzygypath":
                SyzygyPath = value == "<empty>" ? "" : value;
                return "SyzygyPath";

            case "syzygyprobedepth" when int.TryParse(value, out int probeDepth):
                SyzygyProbeDepth = Math.Clamp(probeDepth, 1, 100);
                return "SyzygyProbeDepth";

            case "syzygyprobelimit" when int.TryParse(value, out int probeLimit):
                SyzygyProbeLimit = Math.Clamp(probeLimit, 0, 7);
                return "SyzygyProbeLimit";

            case "syzygy50moverule" when bool.TryParse(value, out bool rule50):
                Syzygy50MoveRule = rule50;
                return "Syzygy50MoveRule";

            case "debug log file":
                DebugLogFile = value == "<empty>" ? "" : value;
                return "Debug Log File";

            default:
                // "Tune_<Name>": a SearchParams constant, clamped to its range
                // and applied at once - they are statics every search thread
                // reads, so there is nothing to push to the engine or its
                // helpers. A fractional value (a tuner's raw theta) rounds to
                // the nearest integer.
                if (name.StartsWith("tune_", StringComparison.OrdinalIgnoreCase)
                    && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture,
                                       out double tuned)
                    && SearchParams.Find(name[5..]) is { } param)
                {
                    int v = (int)Math.Clamp(Math.Round(tuned, MidpointRounding.AwayFromZero),
                                            param.Min, param.Max);
                    param.Set(v);
                    return "Tune_" + param.Name;
                }
                return null;
        }
    }
}
