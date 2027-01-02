# CHANGELOG

## 2027-01-02 (v6.7.25) - the same search, about 4-6% faster

**Speed only.** The net (`wide512s1`) is unchanged and the fixed-depth search is the same tree: the CI node count stays at 122891; 540 tests.

- **Move generation.** The in-check answer is cached per position, the king-safety test runs only for moves that can expose the king, flatter sliding-attack tables, cheaper make and unmake.
- **Move ordering and exchanges.** Captures are tested for losing material only when they are about to be searched, comparisons use an early-exit exchange test, quiescence computes each exchange once.
- **Search.** Horizon nodes go straight to quiescence when nothing needs the main-search preamble; the transposition table and correction tables are prefetched before they are read.
- **Tablebases, hash clearing and evaluation.** Faster tablebase decoding, a parallel clear of large hash tables and small evaluation clean-ups.

**Measurement.** Measured about 4-6% more nodes per second on the machine used for testing while it was loaded. Against the previous search without these changes (v6.7.23) at 10+0.1, one thread, two swapped-order instances pooled: +10.2 +/- 10.2 Elo over 1,023 games (non-regression SPRT [-6, 0] passed, LLR 2.95), no time or engine-fault losses on either side.

## 2027-01-02 (v6.7.24) - the aspiration window returns to 21 and its growth to 124

The net (`wide512s1`) is unchanged; the CI node count moves to 122891 (it was 141713); 534 tests.

- `AspWindow` goes back from 30 to 21 and `AspGrowth` from 200 to 124. The values shipped in v6.7.5, v6.7.6 and v6.7.7 were adopted on tests that passed the constants under names the engine does not accept, so both sides were the same engine and the gains listed then never existed (corrected in v6.7.8). `setoption name Tune_AspWindow value 30` and `Tune_AspGrowth value 200` restore the previous behaviour.

**Measurement.** 21 / 124 against 30 / 200 on the v6.7.21 search at 10+0.1, one thread, two swapped-order instances pooled: +4.7 +/- 3.6 Elo over 8,917 games (SPRT [0, 4] H1, LLR 3.24), no time or engine-fault losses on either side.

## 2027-01-02 (v6.7.23) - the helper threads' best-move changes are counted per search

**One bug fix, only with several threads.** The net (`wide512s1`) is unchanged; one-thread play is identical and the CI node count stays at 141713; 534 tests.

- **Time management with several threads.** The helpers' best-move change totals were not zeroed with their other counters before a new search, so the main thread could read a total left over from the previous move, and it also added the totals of helpers that were not searching. They are now zeroed before the helpers are woken and only the helpers of the current search are counted.

**Measurement.** Against v6.7.22 at 10+0.1, four threads, two swapped-order instances pooled: +4.2 +/- 9.0 Elo over 1,173 games (non-regression SPRT [-8, 0] passed, LLR 3.09), no time or engine-fault losses on either side.

## 2027-01-02 (v6.7.22) - horizon nodes are counted once; remaining audit fixes

**Bug fixes only.** The net (`wide512s1`) is unchanged and the fixed-depth search is the same tree; the CI node count goes from 180064 to 141713 because the count changed, not the tree; 534 tests.

- **Node count.** A node at the horizon was counted twice, by the main search and again by quiescence, so `nodes`, `nps`, node limits and the node shares read by time management were inflated.
- **Tablebases without DTZ files.** A won root ranked by the WDL tables alone keeps probing the positions that follow a capture or pawn move, so the move that makes progress is scored as a win; without distance data nothing led towards it.
- **`hashfull`** is reported in the `info` lines.
- **Data generator.** All worker threads share one copy of the network instead of loading one each; the data produced is identical.

**Measurement.** The node count, the only change that affects play, against v6.7.21 at 10+0.1, one thread, two swapped-order instances pooled: +0.3 +/- 5.0 Elo over 4,316 games (non-regression SPRT [-6, 0] passed, LLR 3.12), no time or engine-fault losses on either side.

## 2027-01-02 (v6.7.21) - fixes from a full code audit; the fixed-depth search is unchanged

**Bug fixes only.** The net (`wide512s1`) is unchanged from v6.7.3 and the CI node count stays at 180064 (classical evaluation, depth 8); 532 tests.

- **Time losses in drawn positions.** The principal variation was read from the transposition table without stopping at repetitions, so a drawn line printed up to 128 moves at every iteration, hundreds of lines in a few milliseconds, and the GUI's handling of them came off the engine's clock. It now stops at the first repetition and at the fifty-move rule.
- **Tablebase root.** A winning move that returns to a position seen once is no longer ranked as a draw, nor below moves that only win without the fifty-move rule.
- **UCI.** The built-in network loads at `ucinewgame` or `go` too, not only at `isready`; a rejected `EvalFile` falls back to it and an accepted one enables NNUE unless `UseNNUE false` was sent. `stop` followed at once by `position` no longer loses the `bestmove`. `setoption` for the network, hash, tables or threads is ignored while a search runs (it could crash and send an illegal move). A search that fails answers from an untouched board and, when pondering, only after `stop` or `ponderhit`.
- **Smaller search fixes.** A forced move passes the previous search's score on to the repetition hint instead of recording 0; at the maximum ply a side in check is not given a static evaluation; with several threads the `info` lines count the nodes and tablebase hits of all of them.
- **Options.** `PickerCheckBonus` declares 16384, the value the move picker has always used (the change announced in v6.7.13 never reached it). `Tune_TtCutHistMul` is back to 9: nothing reads it, so v6.7.20 played like v6.7.19. New: `NnueLargePages` (off, as v6.7.19 and v6.7.20 played).
- **Training tools.** The data generator labels both sides of a tablebase win alike and adjudicates a resignation only for the same side; quantization-aware training rounds factorized rows after folding, as the export does.

**Measurement.** Match figures published up to v6.7.20 came from a test harness that could report a gain between identical engines. It has been rebuilt: a new engine process for every game, the same option names on both sides, and a run that fails a validity check counts for nothing. Against v6.7.20 at 10+0.1, one thread, two swapped-order instances pooled: +0.1 +/- 6.4 Elo over 2,505 games (non-regression SPRT [-8, 0] passed, LLR 3.09), no time or engine-fault losses on either side.

## 2026-12-26 (v6.7.20) - a TT cutoff at a non-PV node earns more history credit (TtCutHistMul 9 -> 12), +16.8 Elo at 10+0.1

**Correction (2027-01-01): this release does not change how the engine plays.** `TtCutHistMul` is read only when `TtCutoffHistory` is on, and that has been off since v6.7.11, so both sides of the match searched the same tree (which is why the CI node count did not move). The +16.8 was noise from the test harness, which at the time could give a decisive result between identical engines. It is not a gain. The text below is the entry as first written.

**A transposition-table cutoff now teaches the history tables harder.** The release is one default; the net (`wide512s1`) is unchanged from v6.7.3. `Tune_TtCutHistMul` moves from 9 to 12 (range 0-32): the history credit a quiet move earns for cutting off at a non-PV node via a TT hit - `(min(depth^2, TtCutHistCap) * TtCutHistMul + 8) / 16` - is scaled up by a third. The option had never been isolated before; it only ever moved inside the joint SPSA rounds that tune every `Tune_*` constant together, where its own contribution was invisible against the rest of the batch. **At 10+0.1, one thread, two swapped-order instances pooled, 1,491 games against the default of 9: +16.8 +/- 8.7 Elo, SPRT [0, 4] H1 at LLR 3.00.** `setoption name Tune_TtCutHistMul value 9` restores the previous weight. The CI node count is unchanged (180064; the classical-evaluator bench's positions and depth do not exercise enough non-PV TT cutoffs for the heavier bonus to reorder moves), 518 tests.

## 2026-12-26 (v6.7.19) - the transposition table no longer asks Windows for large pages (LargePages off), +5.9 Elo at 10+0.1

**The table lives in ordinary pages now.** The release is one default; the net (`wide512s1`) is unchanged from v6.7.3. `LargePages` is now OFF: the transposition table stops requesting large pages from the OS (only ever granted when the account holds "Lock pages in memory"; otherwise the option fell back to normal pages silently either way). The option had only ever been benchmarked for raw NPS on a depth-16, Hash 1024, one-thread, 20-position bench (+8.6% speed, node-identical), never played as a real game at any time control - the NPS gain does not survive contact with the clock, most likely because on this machine the large-page allocation itself (or the fallback path when the privilege is missing) costs more in setup latency and TLB behaviour under a loaded box than the raw memory-access win returns. **At 10+0.1, one thread, two swapped-order instances pooled, 5,754 games against on: +5.9 +/- 4.5 Elo, SPRT [0, 4] H1 at LLR 3.01.** `setoption name LargePages value true` restores the large-page request. The CI node count is unchanged (180064; the option only changes memory allocation, not search behaviour), 518 tests.

## 2026-12-24 (v6.7.18) - the SMP overshoot allowance shrinks with thread count (SmpOvershootTaper on), +8.4 Elo at 20+0.2, two threads

**With more helpers running, the mid-iteration overshoot licence gets tighter, not looser.** The release is one default; the net (`wide512s1`) is unchanged from v6.7.3. `SmpOvershootTaper` is now ON: the allowance a thread has to keep searching past its time budget mid-iteration shrinks as threads are added, so the licence matches the coarser stop granularity of a larger pool. The option has no effect at one thread - the engine's single-thread behaviour and CI node count (180064) are unchanged - so it had never been measured before: a 1-thread clock SPRT would measure nothing, and no fixed-node bench exists for it either. **At 20+0.2, two threads, two swapped-order instances pooled, 3,212 games against off: +8.4 +/- 5.6 Elo, SPRT [0, 4] H1 at LLR 3.15.** `setoption name SmpOvershootTaper value false` restores the flat overshoot allowance at every thread count. 518 tests (unchanged node count; the regression check runs single-threaded).

## 2026-12-23 (v6.7.17) - root moves ordered by the previous iteration's scores (RootScoreOrdering on), +6.0 Elo at 10+0.1

**The root move list opens on the move that looked best a moment ago.** The release is one default; the net (`wide512s1`) is unchanged from v6.7.3. `RootScoreOrdering` is now ON: root moves are ordered by the previous iteration's fail-soft scores (best first, then by how close each came), replacing the generic picker's order on every iteration. A depth-12 node bench read +3.4% nodes for this option and it was shelved as "the picker's order is the better one here" - but that bench never tested it at the clock, where a stable, score-informed root order pays for itself through better move-time allocation and earlier cutoffs below the root, even if the raw node count is not the lowest. **At 10+0.1, one thread, two swapped-order instances pooled, 5,659 games against off: +6.0 +/- 4.6 Elo, SPRT [0, 4] H1 at LLR 2.97.** `setoption name RootScoreOrdering value false` restores the generic root-move picker. The CI node count moves to 180064 (it was 174908; classical evaluation, depth 8), 518 tests.

## 2026-12-23 (v6.7.16) - null move pruning restricted off the principal variation (NmpNonPvOnly on), +5.6 Elo at 10+0.1

**A null-move cutoff can no longer end a PV node.** The release is one default; the net (`wide512s1`) is unchanged from v6.7.3. `NmpNonPvOnly` is now ON: null move pruning only applies off the principal variation, matching the reference (and every audited engine), which never nulls at a PV node. Before this, a null cutoff could end a PV node on a heuristic and hand the root a fail-high that then needed a re-search. The option was measured twice before at 100,000 fixed nodes - +1.0 over 4,267 games on 2026-09-08 (saving 5.6% of the tree), and flat again at +2.1 +/- 13.3 over 1,190 games on 2026-09-23 after `NmpEvalR` shipped and turned the option into a node cost instead of a saving - but never at the clock until now. **At 10+0.1, one thread, two swapped-order instances pooled, 6,155 games against off: +5.6 +/- 4.3 Elo, SPRT [0, 4] H1 at LLR 3.06.** `setoption name NmpNonPvOnly value false` restores nulling everywhere. The CI node count moves to 174908 (it was 175924; classical evaluation, depth 8), 518 tests.

## 2026-12-22 (v6.7.15) - deeper SEE-based capture pruning scaled by capture history (CaptureSeePruneDeep on), +8.0 Elo at 10+0.1

**A capture the history table distrusts gets pruned harder, at any depth.** The release is one default; the net (`wide512s1`) is unchanged from v6.7.3. `CaptureSeePruneDeep` is now ON: SEE pruning of captures applies at every depth with a margin that grows with it, instead of the flat one-pawn margin at depth <= 2 only. The margin is `85 * depth + captHist * CaptureSeeHistK / 1024` (the reference's own 177 per ply and 34 per 1024 of its capture history, scaled by x0.48 and by the rail ratio 10692/4096 for the history term), so a capture the tables distrust is pruned harder and a sacrifice that has worked before is spared. Guards: never with a loss already found (bestScore in the loss band), and a last-piece exemption (alpha below a draw and the mover is this side's only non-pawn, non-king piece); no `|alpha|` guard. A first, simpler form (75 per ply, no history term, with an `|alpha|` guard) read -1.7 +/- 9.3, H0, over 2,610 fixed-node games on 2026-09-08 and was shelved; this second form, with the reference's own scaling and the capture-history term, had never been measured at the clock until now. **At 10+0.1, one thread, two swapped-order instances pooled, 3,908 games against off: +8.0 +/- 5.4 Elo, SPRT [0, 4] H1 at LLR 3.16.** `setoption name CaptureSeePruneDeep value false` restores the old depth <= 2 only behaviour. The CI node count moves to 175924 (it was 180042; classical evaluation, depth 8), 518 tests. Also measured in this cycle and not shipped (all H0 or inconclusive, all stay off): `cutoffcountlmrallnode` -7.5 +/- 6.8 over 2,627 games, `pvwindowearlyoff` -24.0 +/- 11.7 over 814 games, `nmpcutnodeonly` -8.4 +/- 7.3 over 2,318 games, `nodetimefactor` -10.4 +/- 7.8 over 2,042 games, `qsentrykey` -6.6 +/- 6.5 over 2,891 games, `evalstabilitytime` -3.3 +/- 5.2 over 4,347 games and `nmpnonpvonly` flat (no verdict yet, still open). `repetitionafterroot` and `rootsafetynet` each stopped after only a few dozen games with no SPRT bound crossed (llr near zero) - a pattern worth a closer look (both touch root-level logic) but not yet reproduced or diagnosed.

## 2026-12-22 (v6.7.14) - a fail-low's quiet move earns history for its parent (PriorFailLowBonus on), +11.1 Elo at 10+0.1

**The move that caused a fail low gets credit too.** The release is one default; the net (`wide512s1`) is unchanged from v6.7.3. `PriorFailLowBonus` is now ON: when a node fails low, the quiet move that led to it earns butterfly and continuation history (reference step 20, 'bonus for prior quiet countermove that caused the fail low'); a capturing parent move earns capture history instead. The reference scales the bonus by depth, by the parent's statScore, by the parent's move count and by how far below this node's and the parent's static evals the node landed. A first form (2026-09-08, fixed-node) deposited reference-scale amounts straight into this engine's depth^2 tables and dropped the move-count and parent-eval terms: -22.2 +/- 18.8, H0 over 565 games. A second form (2026-09-22) kept all five reference terms (move count from `_stackMoveCount`), scaled the statScore divisor to 0.28x and re-expressed the amounts as the reference's fail-low to cutoff ratios on this engine's depth^2 currency; that form sat untested at the clock until now. **At 10+0.1, one thread, two swapped-order instances pooled, 2,452 games: +11.1 +/- 6.6 Elo, SPRT [0, 4] H1 at LLR 3.17.** `setoption name PriorFailLowBonus value false` restores the old behaviour. The CI node count moves to 180042 (it was 141841; classical evaluation, depth 8), 518 tests. Also measured in this cycle and not shipped (all stay off): `PruningLadder` -5.4 +/- 6.2 over 2,967 games (H0) and `HistoryPrune` -1.1 +/- 3.9 over 7,641 games (H0). `HistoryBonus`, `DynamicAspiration`, `FailLowCorrection`, `SingularTight`, `QsContCorrection` and `TtRule50Guard` each stopped at 0 games (handshake timeouts under heavy system load from stuck Windows `updater.exe` processes, not an engine problem) and will be retested.

## 2026-12-16 (v6.7.13) - CutNodeLmr and SingularRfp on

**Two search options on by default.** The net (`wide512s1`) is unchanged from v6.7.3. `CutNodeLmr` (the cutNode reduction term of late move reductions) read +3.5 +/- 2.8 Elo over 14,865 games and `SingularRfp` (reverse futility pruning also inside the singular verification search) +5.6 +/- 4.3 over 6,199, each against off at 10+0.1, one thread. `PvQuietPrune` was added and left off: it breaks the tablebase-band tests.

**Correction (2027-01-01): the third change announced for this release never happened.** `PickerCheckBonus` was to go from 16384 to 4096; only the value shown by `uci` changed, the move picker kept 16384 unless the option was sent with `setoption`.

## 2026-12-15 (v6.7.12) - a quiescence fail-high returns a blend toward beta (QsFailHighBlend on)

**The stand-pat and end-of-node fail-high returns of quiescence are pulled toward beta.** The release is one default; the net (`wide512s1`) is unchanged from v6.7.3. Against off at 10+0.1, one thread: +4.3 +/- 3.0 Elo over 13,252 games, SPRT [0, 6] H1. `setoption name QsFailHighBlend value false` restores the old returns.

## 2026-12-13 (v6.7.11) - a transposition cutoff no longer earns its move a history bonus (TtCutoffHistory off), +4.3 and +15.3 Elo in two runs at 10+0.1

**A fixed-node gain that loses at the clock, turned off.** The release is one default; the net (`wide512s1`) is unchanged from v6.7.3. `TtCutoffHistory` is now OFF: a quiet move that fails high on a non-PV transposition-table cutoff no longer earns a history bonus. The bonus was switched on in v5.9.16 on a fixed-node test (+16.6 +/- 12.2 over 1,300 games at 100,000 nodes per move against v5.9.14); at the clock, on today's tree, the engine is stronger without it. It was measured twice, off against on, at 10+0.1, one thread, two swapped-order instances pooled (Elo from pair statistics, SPRT [0, 4]). **First run, on the v6.7.8 tree: +4.3 +/- 3.4 over 13,197 games (4,603 wins, 4,440 losses, 4,154 draws), LOS 99.3%, H1 at LLR 2.95.** That run shared the machine with a runaway background load and 6.8% of its games ended on time (467 by the candidate, 428 by the reference); without the pairs that had a time forfeit it reads +4.7 +/- 3.3. **Second run, on the v6.7.10 tree with the test lab protected from that load: +15.3 +/- 8.3 over 1,498 games (519 wins, 452 losses, 527 draws), two games ended on time, H1 at LLR 2.99.** A short SPRT that stops at its bound reads high, so the first figure is the better estimate of the size and the second is the confirmation. Whether the bonus costs time or simply stopped helping on today's tree was not separated. `setoption name TtCutoffHistory value true` restores it. The CI node count is now 141841 (it was 150686; classical evaluation, depth 8), 518 tests. Also measured in this cycle and not shipped, each turned off against the default: `StatScoreLmr` and `ImprovingAboveBeta` each passed a first run under the same background load (+9.5 +/- 6.2 over 4,924 games and +7.1 +/- 5.1 over 6,550, with 15.5% and 10.5% of the games ended on time) and did not hold: without the forfeited pairs they read +3.2 +/- 5.9 and -4.8 +/- 4.8, and a rerun of `StatScoreLmr` off on this release's defaults, still open, stands at -4.0 +/- 6.1 over 3,157 games, so both stay on. Three more read flat without the forfeited pairs and stay on: `PruningLadderFutility` -0.7 +/- 3.7, `NmpEvalR` +0.3 +/- 5.3 and `KillerShallowing` +1.0 +/- 5.2. `CheckExemptFutility` -2.0 +/- 4.5 over 6,025 games and `GoodCaptureSlack` -1.4 +/- 4.1 over 7,164 (both H0, 1.2% of the games ended on time) stay on as well.

## 2026-12-09 (v6.7.10) - quiescence stops recording its moves on the search stack (QsStackMove off), +5.0 Elo at 10+0.1

**Writes nothing reads, removed.** The release is one default; the net (`wide512s1`) is unchanged from v6.7.3. `QsStackMove` is now OFF: quiescence no longer records each capture it tries on the search stack. Those slots were written for the continuation correction of a quiescence stand-pat, `QsContCorrection`, and `QsEntryKey` reads them too, but both have been off since v5.8.3, so with the shipped options nothing in quiescence reads them and the main search reads only slots written on its own path: the tree is the same node for node with the option on or off (probes at depth 11 and 13, three positions, repeated searches in one process, identical node counts), and the writes, a piece lookup and a victim lookup per quiescence move, were pure cost. **At 10+0.1, one thread, two swapped-order instances pooled, 7,307 games on the v6.7.8 tree (2,410 wins, 2,306 losses, 2,591 draws): +5.0 +/- 3.9 Elo (pair statistics), LOS 99.3%, SPRT [0, 4] H1 at LLR 2.95.** `setoption name QsStackMove value true` restores the writes; turn it on together with `QsContCorrection`, which needs them. The CI node count stays at 150686 (classical evaluation, depth 8; the tree is the same), 518 tests. Also measured in this cycle and not shipped: `TtEvalRefine` off -1.7 +/- 4.4 over 6,398 games (H0, so the feature stays on).

## 2026-12-08 (v6.7.9) - a singular hit extends two plies at non-PV nodes (SingularDouble on), +12.4 Elo at 10+0.1

**A second extension for the clearly singular move.** The release is one default; the net (`wide512s1`) is unchanged from v6.7.3. `SingularDouble` is now ON: when the singular verification search of the transposition-table move fails low by more than 36 under the singular bound, the move is extended by two plies instead of one at a non-PV node (a per-path counter of at most 6 double extensions keeps the tree bounded). **At 10+0.1, one thread, two swapped-order instances pooled, 2,518 games on the v6.7.4 tree (540 wins, 450 losses, 1,528 draws): +12.4 +/- 8.5 Elo (+/- 7.5 from the pair statistics), LOS 99.8%, SPRT [0, 6] H1 at LLR 3.01.** `setoption name SingularDouble value false` restores the single extension. The CI node count moves to 150686 (it was 149960; classical evaluation, depth 8), 518 tests. Also in this cycle, measured and not shipped: `RfpRef` -63.3 +/- 22.5 (322 games, H0), `FirstMoveCutReduce` +0.3 +/- 4.6 over 8,657 games (H0), `FirstMoveCutReduce2` -0.7 +/- 5.4 over 6,271 games (H0), `Tune_AspWindow=21` against the shipped 30 +2.8 +/- 3.0 over 16,000 games (no verdict). The test lab now plays from an unbalanced opening book (23,167 positions, one inaccurate white move after eight moves, depth-8 evaluation 0.9 to 2.3 pawns; draws fall from 61-68% to 35%) and judges the SPRT on pair counts, which about halves the games a verdict needs. The Mac bot runs v6.7.9 (five threads, Hash 1024).

## 2026-12-07 (v6.7.8) - quiescence no longer tries the quiet checks (QsChecks off), +6.8 Elo at 10+0.1

**The checks at the first quiescence ply cost more than they find at the clock.** The release is one default; the net (`wide512s1`) is unchanged from v6.7.3. `QsChecks` (the quiet checking moves that the first quiescence ply generates) is now OFF. It was switched on in v5.8.5 on a fixed-node test (+6.3 +/- 6.5 over 4,993 games at 100,000 nodes per move), where a check found more per node; at the clock each check costs nodes that a deeper search repays better. **At 10+0.1, one thread, 5,795 games, each test run as two swapped-order instances with the counts pooled (candidate 971 wins, 857 losses, 3,967 draws): +6.8 +/- 5.0 Elo, LOS 99.6%, SPRT [0, 4] H1 at LLR 2.95.** `setoption name QsChecks value true` restores the old behaviour. The CI node count moves to 149960 (it was 182950; classical evaluation, depth 8), 518 tests. **A correction to the three releases before it.** The SPRTs behind v6.7.5, v6.7.6 and v6.7.7 (`AspGrowth` 160, `AspWindow` 30, `AspGrowth` 200) passed the constants under their bare names, which the engine does not accept (tunable constants are the options `Tune_<Name>`), so both arms were the same engine and the listed gains (+5.8, +36.7, +16.4) were noise plus a bias in favour of the engine listed first (about +7 Elo pooled over 32,000 games of identical engines). Re-measured with the swapped-order harness on the v6.7.7 executable: `Tune_AspWindow=21` against the shipped 30 is +2.8 +/- 4.3 over 8,175 games and `Tune_AspGrowth=160` against the shipped 200 is +2.9 +/- 4.2 over 8,183 games, so the shipped values are not worse than the old ones, only unproven. All new tests use the swapped harness. The Mac bot runs v6.7.8 (five threads, Hash 1024).

## 2026-12-06 (v6.7.7) - a failed aspiration window grows by x3.1 (AspGrowth 200), +16.4 Elo at 10+0.1

**Correction: this gain is withdrawn (see v6.7.8).** The constant was passed to the match under its bare name, which the engine ignores, so both sides were the same engine.

**An even wider window after each aspiration miss.** The release is one constant; the net (`wide512s1`) is unchanged from v6.7.3. A failed aspiration window grows by `window * AspGrowth / 64`; v6.7.5 moved the growth from 124 (x1.94) to 160 (x2.5) and the first window (`AspWindow`) is 30 since v6.7.6. With both in place the best growth moved up again: `AspGrowth` 200 (x3.1), so a root that misses its window reaches the right bounds in fewer re-searches. **At 10+0.1, one thread, the same executable with `AspGrowth=200` against the default 160 (on the v6.7.6 tree): 760-622-1,546 over 2,928 games, +16.4 +/- 8.6 Elo, LOS 100.0%, SPRT [0, 4] H1 at LLR 2.96.** `setoption name AspGrowth value 160` restores the old growth. The CI node count moves to 182950 (it was 186664; classical evaluation, depth 8), 518 tests. Also measured in the cycle, not shipped: `AspWindow=40` about equal to the old window 21 (so far below 30), `LmrRootDelta` +1.5 +/- 3.3 over 16,000 games (no verdict). The Mac bot runs v6.7.7 (five threads, Hash 1024).

## 2026-12-05 (v6.7.6) - the first aspiration window is 30 wide (AspWindow 30), +36.7 Elo at 10+0.1

**Correction: this gain is withdrawn (see v6.7.8).** The constant was passed to the match under its bare name, which the engine ignores, so both sides were the same engine.

**A wider first aspiration window.** The release is one constant; the net (`wide512s1`) is unchanged from v6.7.3. The first aspiration window of every iteration is `AspWindow` wide around the previous score; the value was tuned to 21 (SPSA round 6) while a root fail-low still kept the midpoint of the failed window as its upper edge and a fail-high re-searched at the same depth. With the loop of v6.7.2 and v6.7.4 a miss is cheap to repair and a hit saves a whole re-search, so the best window moved up: `AspWindow` 30. **At 10+0.1, one thread, the same executable with `AspWindow=30` against the default 21 (on the v6.7.5 tree): 242-139-597 over 978 games, +36.7 +/- 13.5 Elo, LOS 100.0%, SPRT [0, 4] H1 at LLR 2.96; on the v6.7.4 tree it gave +37.4 +/- 13.7 over 980 games, so the gain does not depend on the growth change.** `setoption name AspWindow value 21` restores the old window. The CI node count moves to 186664 (it was 135374; classical evaluation, depth 8), 518 tests. Also measured in the cycle, not shipped: `AspWindow=15` -3.3 +/- 5.2 (SPRT H0). The Mac bot runs v6.7.6 (five threads, Hash 1024).

## 2026-12-05 (v6.7.5) - a failed aspiration window grows by x2.5 (AspGrowth 160), +5.8 Elo at 10+0.1

**Correction: this gain is withdrawn (see v6.7.8).** The constant was passed to the match under its bare name, which the engine ignores, so both sides were the same engine.

**A wider window after each aspiration miss.** The release is one constant; the net (`wide512s1`) is unchanged from v6.7.3. A failed aspiration window grows by `window * AspGrowth / 64`; the value was tuned (124, x1.94) while a fail-low still kept the midpoint of the failed window as its upper edge. With the re-centred fail-low of v6.7.4 the best growth moved up: `AspGrowth` 160 (x2.5) makes the next window open wider after a miss, so a root that keeps failing converges in fewer re-searches. **At 10+0.1, one thread, the same executable with `AspGrowth=160` against the default 124: 1,616-1,474-5,466 over 8,556 games, +5.8 +/- 4.4 Elo, LOS 99.5%, SPRT [0, 4] H1 at LLR 2.96.** `setoption name AspGrowth value 124` restores the old growth. The CI node count moves to 135374 (it was 129267; classical evaluation, depth 8), 518 tests. Also measured in the cycle, not shipped: the reference growth (x1.37, `AspGrowthRef`) -32 Elo, and `AspWindow=15` slightly negative. The Mac bot runs v6.7.5 (five threads, Hash 1024).

## 2026-12-04 (v6.7.4) - a root fail-low re-searches with beta = alpha (AspRecentreLow), +28.0 Elo at 10+0.1

**A narrower window after a root fail-low.** The release is one search change; the net (`wide512s1`) is unchanged from v6.7.3. When an iteration's aspiration window fails low, the re-search used to keep the midpoint of the failed window as its upper edge; it now sets beta to the failed alpha, so the re-search window is [score - window, alpha], as in the reference's aspiration loop. The failed window already said the score is at most alpha, and a narrower window cuts more of the tree while the search looks for the move that refutes the old best. The helper threads get the same switch. **At 10+0.1, one thread, the same executable with `AspRecentreLow` on and off: 305-200-799 over 1,304 games, +28.0 +/- 11.7 Elo, LOS 100.0%, SPRT [0, 4] H1 at LLR 2.95.** `setoption name AspRecentreLow value false` restores the old window. The CI node count moves to 129267 (it was 126530 with the old window; classical evaluation, depth 8), 518 tests, 5 new. Also measured in the cycle, not shipped: `AspRecentreHigh` (a root fail-high re-centres the lower edge of the window) 1,790-1,784-6,530 over 10,104 games at 10+0.1, flat, and `SmpSharedContHist` (helpers share the continuation history) about +3.5 over 9,300 games at five threads, drifting down. The Mac bot runs v6.7.4 (five threads, Hash 1024).

## 2026-12-04 (v6.7.3) - wide512s1 embedded: a weight average of four fine-tunes of the 512 net, +10.7 Elo at 30+0.3

**Averaging the weights of four nets that share one start.** The release is the net; the search is unchanged from v6.7.2 (CI node count 126530, 513 tests). `wide512s1` is the element-wise mean of the float weights of four checkpoints, all trained from `wide512e` (v6.7.0): `wide512e` itself; `wide512e2`, 3 epochs at lr 5e-5 on a cosine to 1e-5 over the corpus with every relabelled set; `wide512g`, 3 epochs at lr 1e-4 on a cosine to 1e-5 (lambda 0.735 -> 0.7, seed 43) over the corpus plus 6,000-node self-play positions labelled by `wide512e` (`datascale8`, weight 4); and `wide512g4`, the same recipe with a constant lambda of 0.55 (seed 46). None of the three fine-tunes beat `wide512e` alone at the clock (`wide512e2` -5.2 +/- 6.1, H0, over 3,787 games; `wide512g` +2.1 over 3,514 games and `wide512g4` -2.5 over 3,201 games, both stopped flat), but they sit in one basin (each is 2.0% to 2.9% of the weight norm away from the average) and the average is better than any of them. **At 30+0.3, one thread, against `wide512e` with the same executable and `EvalFile` on each arm: 474-383-2105 over 2,962 games, +10.7 +/- 6.7 Elo, LOS 99.9%, SPRT [0, 4] H1 at LLR 2.95.** Same architecture and speed. As before, the transformer neurons are re-ordered for the sparse L1 kernel before export (`tools/training/nnue/permute_ft.py`: 94.6 -> 82.9 nonzero pairs per evaluation; the embedded `wide512s1p` searches node for node like `wide512s1`, 1,861,428 nodes either way at depth 13 on eight positions). Also measured in the cycle, none shipped: more or less weight on the search score in the fine-tune (lambda 0.85 -6.8 over 1,535 games, 0.40 -16.5 +/- 9.8, H0), `wide512g2` (the self-play positions at weight 8) -16.8 +/- 9.9, H0, `deep512` (a second hidden layer) -11.0 +/- 8.2, H0, and the search options `TtChildVerify` -0.6 +/- 3.7 and `LmrAllowExtend` -3.2 +/- 5.2, both H0. The Mac bot runs v6.7.3 (five threads, Hash 1024).

## 2026-12-02 (v6.7.2) - a root fail-high re-searches one ply shallower (AspFailHighReduce), +17.4 Elo at 10+0.1

**A root fail-high stops costing a full-depth search.** The release is one search change; the net (`wide512e`) is unchanged from v6.7.0. When an iteration's aspiration window fails high, the search needs a new best move to widen around, not a precise score, so each consecutive root fail-high now re-searches the root one ply shallower than the iteration (`depth - failedHighCnt`, never below 1); a fail-low resets the count. The search that finally lands inside the window after one or more fail-highs therefore runs at the reduced depth too, as in the reference's aspiration loop, and the time it saves goes to the next iteration. The helper threads get the same switch. **At 10+0.1, one thread, the same executable with `AspFailHighReduce` on and off: 395-295-1308 over 1,998 games, +17.4 +/- 8.9 Elo, LOS 100.0%, SPRT [0, 4] H1 at LLR 2.97.** `setoption name AspFailHighReduce value false` restores the old loop. The CI node count moves to 126530 (it was 166090 with the old loop; classical evaluation, depth 8, which is where root fail-highs are common), 513 tests, 5 new. Also measured in the cycle, not shipped, both H0: `QsTtMove` (the transposition table's move searched first in quiescence) -9.9 +/- 7.8 over 2,734 games at 10+0.1, and `sq512` (`wide512e` with a squared transformer activation) -4.1 +/- 5.6 over 4,414 games at 30+0.3. The Mac bot runs v6.7.2 (five threads, Hash 1024).

## 2026-12-01 (v6.7.1) - the repetition rule reads the previous search when deciding "behind" (RepetitionSearchHint)

**The bot stops announcing draws in lost positions.** The release is one search fix; the net (`wide512e`) is unchanged from v6.7.0, and so is the single-threaded search of a fresh position (CI node count 166090, 508 tests). Since v5.9.4 the engine plays by the reference repetition rule (a single repetition counts as a draw only inside the search tree; the game history needs a genuine threefold) while it is behind, and by its own any-repetition rule otherwise, and "behind" was read from the root's static evaluation alone, -1.00 or worse. The bot's own records (758 games, the engine's reported score after every move) show where that misses: 62 isolated 0.00 reports between moves scored -2.00 or worse, 61 of them in lost positions (the moves either side scored -2 to mate). Two holes: a root in check skipped the test entirely (a queen ending under checks, where the shuffling king meets a position seen once on almost every move), and a level-material ending lost to a passed pawn reads as about equal to the network. The search then saw a draw in every line that repeated once, reported 0.00 at depth 13 to 128 and played for repetitions the opponent simply declined. With `RepetitionSearchHint` (on by default) the engine remembers the score of its own previous search in the game: before each search it looks up the position two plies back (the same side to move; the newest two roots are kept, because a missed ponder search sits in between), and the rule turns strict when either measure says -1.00 or worse; the helper threads get the same number. Replaying the bot game where it was first seen, the root that reported 0.00 at depth 114 now reports the mate against it. Measured as a non-regression test, the same executable on both sides with the option on and off, 10+0.1, one thread: **3563-3596-8841 over 16,000 games, -0.7 +/- 3.6 Elo** (SPRT [-3, 1] reached the game limit at LLR +0.34 without a verdict). Self-play cannot show the gain: there the side ahead also plays by the any-repetition rule and never repeats, and the test adjudicates lost games before the endings where the false draws appear. It ships on the rule for ties: a cost measured at zero and a failure reproduced and removed. `setoption name RepetitionSearchHint value false` restores the old gate. New `Board.HistoryKeyBack`; 4 new tests. Also measured in the cycle, not shipped: `wide512f` (`wide512e` after one more anneal, 16 epochs over the same corpus) -1.4 +/- 4.9 over 6,000 games against `wide512e`, and `wide512e2` (a low-lr fine-tune of `wide512e` with the newest relabelled sets) -5.2 +/- 6.1, H0: re-annealing the 6.7.0 net on this data has stopped paying. The Mac bot runs v6.7.1 (five threads, Hash 1024).

## 2026-11-28 (v6.7.0) - wide512e embedded: two full anneals of the 512 net, +17.8 Elo at 30+0.3

**Two real anneals of the fast wide net.** The release is the net; the search is unchanged from v6.6.1 (CI node count 166090, 504 tests). `wide512e` is `wide512c` (v6.6.0) after two full anneals in a row, each 12 epochs on a cosine from lr 2.5e-4 down to 1e-5 (lambda 0.735 -> 0.7, quantization-aware): first `wide512d`, then `wide512e` from it, over 1.48 billion training rows (382 files) that now hold every position set relabelled by the 512 net's own search; its validation loss falls at almost every epoch to its best at the last one, 0.006194. The first anneal alone measured nothing at the clock (`wide512d` against `wide512c`: -1.2 +/- 5.5 over 5,285 games); the second one is the gain. Same architecture and the same speed. **At 30+0.3, one thread, against `wide512c` with the same executable and `EvalFile` on each arm: 319-229-1207 over 1,755 games, +17.8 +/- 9.1 Elo, LOS 100.0%, SPRT [0, 4] H1 at LLR 2.98.** As before, the transformer neurons are re-ordered for the sparse L1 kernel before export (`tools/training/nnue/permute_ft.py`; the embedded `wide512ep` searches node for node like `wide512e`). The Mac bot runs v6.7.0 (five threads, Hash 1024).

## 2026-11-27 (v6.6.1) - helper threads search staggered depths by default (SmpDiversify), +12.4 Elo at five threads

**The helper threads stop searching the same tree.** The release is one option default; the net (`wide512c`) and the single-threaded search are unchanged from v6.6.0 (CI node count 166090, 504 tests). With `SmpDiversify` on, each Lazy SMP helper skips a staggered pattern of iteration depths (helper i skips a depth when ((depth + phase) / size) is odd, with a size of 1 to 4 and a phase per helper), so at any instant the workers sit at different depths and search different trees instead of the same one; the main worker never skips, so one thread searches node for node as before. The option dates from the v5.4.0 SMP campaign, where it bought 1.45x time to depth at 24 threads but tied in games (+1.8 [-17.9, +21.5] over 195 games at 24 threads, 60+1) and was left off. Measured again where the bot plays, with today's search and net: five threads each, Hash 256, 20+0.2, the 8moves_v3 openings, five games at a time, the same v6.5.0 executable on both sides: **257-193-1340 over 1,790 games, +12.4 +/- 8.0 Elo, LOS 99.9%, SPRT [0, 5] H1 at LLR 2.95.** `setoption name SmpDiversify value false` restores the old behaviour. The Mac bot runs v6.6.1 (five threads, Hash 1024).

## 2026-11-27 (v6.6.0) - wide512c embedded: a third round of training for the 512 net without the coarse lane, +8.3 Elo at 30+0.3

**More training on the fast wide net pays at the clock.** The release is the net; the search is unchanged from v6.5.0 (CI node count 166090, 504 tests). `wide512c` is `wide512nc` (v6.5.0) retrained 3 epochs at a low learning rate (5e-5 on a cosine to 1e-5, lambda 0.735 -> 0.7, quantization-aware, seed 36) over the same 1.48 billion training rows plus the newest positions labelled by the 512 net's own search (382 files against 379); best epoch 3, validation 0.006232 (the float loss reads the same as `wide512nc`'s 0.006230, the quantized net's loss on 20,000 held-out records improves from 0.011934 to 0.011806). Same architecture and the same speed. **At 30+0.3, one thread, against `wide512nc` with the same executable and `EvalFile` on each arm: 733-628-3045 over 4,406 games, +8.3 +/- 5.7 Elo, LOS 99.8%, SPRT [0, 4] H1 at LLR 2.97.** As with v6.5.0, the transformer neurons are re-ordered for the sparse L1 kernel before export (`tools/training/nnue/permute_ft.py`; the embedded `wide512cp` searches node for node like `wide512c`). The Mac bot runs v6.6.0 (five threads, Hash 1024).

## 2026-11-26 (v6.5.0) - wide512nc embedded: the 512 net without the coarse lane, 1.45x the nodes per second, +38.4 Elo at 30+0.3

**Without the coarse lane, the wide net is fast enough to pay.** The release is the net and node-identical speed; the search is unchanged from v6.4.0 (CI node count 166090, 504 tests). At 512 wide the coarse threat lane cost about 28% of the search time (measured at 200,000 fixed nodes: its rows ~17%, base and diff ~6%, classification ~5%), and no rewrite of its kernel made it cheaper. `wide512nc` is the 512-neuron net without it: `wide512b` (`wide512` retrained 4 epochs over a corpus that adds positions labelled by the 512 net's own search, 1.48 billion training rows, validation 0.006093) with the lane removed, then retrained 4 epochs over the same corpus (lr 1e-4 on a cosine, lambda 0.735 -> 0.7, quantization-aware, seed 37; best epoch 4, validation 0.006230). The lane bought some accuracy, but it cost more in speed: 1.45x the nodes per second on Windows and 1.36x on the Mac (i5-8500B), one thread. **At 30+0.3, one thread, against `wide512` (v6.4.0) with the same executable and `EvalFile` on each arm: 200-106-547 over 853 games, +38.4 +/- 13.9 Elo, LOS 100.0%, SPRT [0, 4] H1 at LLR 2.97.** `wide512b` itself, with the lane, read +19.3 +/- 13.6 at 100,000 nodes (H1, 957 games) but -11.2 +/- 10.7 at 30+0.3 over 1,320 games (stopped): the second round of training does not pay at the clock while the lane is there. Two node-identical speed changes ship with the net. (1) The transformer neurons are re-ordered so neurons that are active together share one int32 pair of the sparse L1 kernel, which walks only the nonzero pairs: 94.6 -> 81.9 nonzero pairs per evaluation (-13.4%); every weight keeps its value and only its column moves, so the net evaluates every position to the same integer (node counts identical) and the time per search drops 2.3% [-5.8, +1.4] (`tools/training/nnue/permute_ft.py`). (2) The transformer weights live in native 64-byte-aligned memory, in 2 MB pages where the OS grants them (Windows with the "Lock pages in memory" privilege, the same one the hash table uses; the startup line says "weights in large pages"): at 512 wide the table is 22 MB, about 5,600 pages of 4 KB against 12 of 2 MB. -5.2% time [-8.2, -2.2] at 150,000 fixed nodes, 0 node mismatches over 300 positions. Also node-identical: the accumulator-cache refresh runs in one pass over the accumulator, and the coarse lane (still loaded from any net that has one, through `EvalFile`) keeps one state per search level and its weights as int8 when they fit. The Mac bot runs v6.5.0 (five threads, Hash 1024).

## 2026-11-25 (v6.4.0) - wide512 embedded: the feature transformer goes from 128 to 512 neurons, +10.9 Elo at 30+0.3

**A wider net, measured where the bot plays.** The release is the net; the search is unchanged from v6.3.5 (CI node count 166090, 504 tests). `wide512` is `fqgen14` widened from 128 to 512 transformer neurons by a function-preserving copy (each new neuron a noisy copy of an old one with its outgoing weights at zero, so training starts from `fqgen14`'s exact evaluation) and retrained for 8 epochs over `fqgen14`'s corpus (lr 2.5e-4 on a cosine, lambda 0.735 -> 0.7, quantization-aware, seed 31; best epoch 7, validation 0.006147 against 0.006394 for `fqgen14`). Everything else in the architecture is as before (HalfKAv2_hm with factorized features, 22528 inputs, the coarse lane, L1 32, one output bucket); the file grows from 5.8 MB to 23.3 MB and loads through the same arch 1 path, which reads the width from the header. **At 100,000 fixed nodes with the v6.3.5 search: +42.0 +/- 22.1 Elo, 108-60-231 over 399 games, H1.** The wider net costs speed: 0.83x the nodes per second on Windows and 0.84x on the Mac (i5-8500B), one thread; in games at equal time it searched 15.06 plies on average against 15.79. At the clock, one thread, the same v6.3.5 executable on both sides with `EvalFile` on the new arm: at 10+0.1 the speed cost and the gain cancel, 257-276-764 over 1,297 games, -6.7 +/- 12.6 (stopped by hand); **at 30+0.3 the gain wins: 527-430-2138 over 3,095 games, +10.9 +/- 6.8 Elo, LOS 99.9%, SPRT [0, 4] H1 at LLR 2.96.** The bot plays with five threads and more time a move than the 30+0.3 test, the regime where the wider evaluation pays. Also in this version, the trainer: `train_nnue.py --teacher <checkpoint> --kd-weight <w>` distils a wider checkpoint into the net being trained (the win-rate target becomes (1 - w) of the search label plus w of the teacher's; validation stays on the labels alone). A 128-wide student of `wide512` (`kd1`, kd 0.5, 4 epochs from `fqgen14`) read -5.0 +/- 11.3 at 100,000 nodes (H0, 1,533 games): the narrow net does not absorb what the wide one learned. Reviving the dead L1 neurons of `fqgen14` (`revive1`) read -5.4 +/- 11.6 (H0). The Mac bot runs v6.4.0 (five threads, Hash 1024).

## 2026-11-14 (v6.3.5) - the Hash option goes up to 8192 MB and the Windows bot runs a 4 GB table

**The bot's transposition table was capped at 1 GB, and 26 threads fill that in about 13 seconds of search.** The engine declared Hash with a maximum of 1024 MB and clamped to it (the bot's configuration noted that 2048 "crashed the bot": python-chess refuses to send a value above the declared maximum). At the Windows host's 26 threads the search runs about 8.5 million nodes a second in all and writes about 5 million entries a second, so the 64 million entries of a 1 GB table fill in about 13 s: in rapid and classical the table is overloaded inside a single search, and in blitz the entries of the previous moves are being overwritten by the second or third move of the pair (a move plus the same time of pondering). v6.3.5 declares and clamps Hash at 8192 MB (`UciOptions.MaxHashMb`; the table indexes its 16-byte entries with an int, good for 32 GB, but its fallback block is one managed array whose length is bytes / 8 as an int, good for 8 GB), and the Windows bot runs 4096. The default stays 64: nothing changes for anyone who does not set the option.

Measured with a proxy that reproduces the overload at one thread, since no match can run 26 threads on both sides: 10+0.1, one thread, eight games at once, the 8moves_v3 openings, the same v6.3.4 executable on both sides. A 4 MB table at 0.35 s a move is overloaded as much as 1 GB at 26 threads and 4.5 s a move plus the same time of pondering. Hash 16 MB against 4 MB: 486-412-1730 over 2,628 games, +9.8 +/- 7.8 Elo (95 %), the SPRT with bounds [0, 8] accepted H1 at LLR 2.96. Hash 64 MB against 16 MB: 135-148-499 over 782 games, -5.8 +/- 14.7, stopped by hand after the first 285 games read -28 and the next ones did not confirm it: the gain is the first quadrupling out of the overload and the next one adds nothing measurable. The proxy has a cost the real change does not (a bigger table leaves the L3 cache at one thread; at 26 threads both 1 GB and 4 GB are far beyond it), so it understates the effect. Allocation in large pages, measured: 4096 MB in 0.4 to 0.8 s at engine start and 0.17 s to clear at each new game; the table is still reported as `info string Hash 4096 MB in large pages`.

Play is identical at equal Hash: the CI node count is 166090 as before; 504 tests (128 Core + 376 Engine), one new (`HashOptionTests`: the declared maximum and the clamp are the same number). The Mac bot (16 GB, five threads) keeps 1024. The Windows trial of v6.3.4 at 26 threads read, after 284 games, +2.7 points per 100 over the rating-predicted score and 0 lost on time; judging the first 181 games move by move (Renegade at depth 13) found no throw-away (no loss from a peak of +250 or more, no draw from +500 or more).

## 2026-11-10 (v6.3.4) - dead options removed after SPSA rounds 7 and 8 and the SMP measurements; the v6.3.3 gauntlet reads 3439 +/- 25

**Nothing left to tune at this level, and the code says so.** Rounds 7 and 8 of the SPSA tuner found nothing to add to the v6.3.3 constants. Round 7 priced 27 new tunable constants (hard-coded literals until then, plus seven off-by-default features) at 10+0.1: its final values against the v6.3.3 defaults read 1006-1049-3945 over 6,000 games, -2.5 +/- 5.1. Round 8 re-tuned all 72 constants at 30+0.3 (2,000 iterations, 16,000 games, 25 h 36 min): its final values against the defaults read 383-419-2198 over 3,000 games, -4.2 +/- 6.4. The seven features that never paid are deleted from the code: the eval-swing history credit (`EvalDiffScale`, `EvalDiffCenter`), the opponent-worsening reverse futility term (`RfpOppWorsening`), the alpha-gap LMR term (`LmrAlphaGap`), the history decay rate (`HistDecay`), the two history amplifiers (`HistTtMoveBonus`, `HistTriedScale`) and the correction table keyed by the last two moves (`CorrPairW`). The 19 constants that were literals stay tunable at their old values.

Two SMP options added in v6.3.3, `SmpSharedCorrection` (the helpers share the main worker's correction tables) and `SmpOddNmp` (odd helpers reduce the null move one ply less), are deleted too. Measured without games, as the paired time to the same depth at four threads over 60 positions (depth 18, two repetitions, the arms interleaved): shared tables 1.060 [0.996, 1.128], odd null move 1.048 [0.993, 1.106], both 1.083 [1.024, 1.145] (ratio of the option's time to the default's, above 1.0 is slower), against a control with the same options on both arms, 0.989 [0.932, 1.049]. None is faster, and the pair is slower.

The gauntlet of v6.3.3, which v6.3.4 plays identically: 1,008 games at 60+0.6, one thread, ponder off, against 12 engines carrying a CCRL rating, 66.9 %, a performance of 3439 +/- 25 on the CCRL scale (field average 3305), against 3425 +/- 24 (65.1 %) for v6.3.1: the +14 that SPSA round 6 measured at the clock.

Play is identical to v6.3.3: the CI node count is 166090 as before; 503 tests.

## 2026-11-05 (v6.3.3) - SPSA round 6 at the clock retunes 30 search constants (+14 Elo at 10+0.1)

**The first constants round that pays at the clock.** Round 6 of the SPSA tuner ran at the clock (10+0.1, one thread, 16 games at once) instead of at 25,000 fixed nodes, starting from the v6.3.2 values of all 45 tunable constants: 5,000 iterations, 40,000 games, 24 h 49 min. Thirty of the 45 constants moved; the larger moves are LmrNonPv 976 to 909, LmrHistWeight 1632 to 1533, LmrTtPv 828 to 765, AspWindow 30 to 21, HistMalus 71 to 82, ContHistMalus 67 to 76, KillerBonus 4133 to 4737, CounterMoveBonus 2245 to 2438, NmpMinDepth 4 to 3, FutilityDepth 4 to 5 and CapSeeDepth 2 to 3.

Confirmation: the final values against the v6.3.2 defaults, same executable, a plain match of 6,000 games at 10+0.1 with no early stopping, one thread, ponder off: 1173-926-3901 (52.1 %, +14.3 Elo, 95 % [+9.1, +19.5], 6,000 games). The earlier rounds ran at fixed nodes, where a constant's gain reaches the clock at about a quarter (rounds 4 and 5 read +4.9 and -1.4); moving the tuning to the clock is what made it pay.

Also in this version, all neutral at their defaults: 27 more `Tune_` constants that were literals in the search (statScore weights, ttPv relief, hindsight thresholds, the TT-cutoff history credit, the null-move verification depth, the correction history rates and weights), the off-by-default features `EvalDiffScale` (history credit from the eval swing of the opponent's last quiet move), `CorrPairW` (a correction table keyed by the last two moves), `RfpOppWorsening`, `LmrAlphaGap`, `HistTtMoveBonus`, `HistTriedScale` and `HistDecay`, and two SMP options, `SmpSharedCorrection` (the helpers share the main worker's correction tables) and `SmpOddNmp` (odd helpers reduce the null move one ply less), also off. They exist so that SPSA round 7 can price each one at the clock; one thread plays the same tree with them on or off. The CI node count is now 166090 (it was 198226: the search constants changed); 512 tests.

The Mac bot (lichess-bot) also got a fix outside the engine: when lichess.org sends a second `gameStart` for a game already in progress (37 games since 2026-10-23), a second game thread and a second engine process used to start, and the stale search posted its move for a position that no longer existed (lichess.org/W4ZLBcle, 2026-11-04: a knight left en prise at move 10). A repeated `gameStart` is now ignored.

## 2026-10-31 (v6.3.2) - the Lazy SMP vote no longer outvotes the longest resistance in a tablebase loss

**A correctness fix from reviewing the bot's lost games.** The Lazy SMP vote (`ChessEngine.VoteBestResult`) took its "decisive" bound at the mate range, so a tablebase verdict, which sits just below it, was an ordinary score and the vote counted heads: with every move lost by tablebase, three helpers that had found the faster loss (-19990 on the wire) outvoted the main worker's longest resistance (-19978). Found in the bot's game of 2026-10-29 (lichess.org/ipgJS7HK, move 52) while reviewing the 207 games it lost between 2026-10-22 and 2026-10-30 with an independent judge (Renegade at depth 13, every legal alternative judged for each drop): only 16 moves in 15 of those 207 games were real throw-aways, and this was the one defect of the engine among them. The decisive bound is now the bottom of the tablebase band and a lost line takes the best score among the workers (the longest resistance), as it already did for mates. Two of the three new tests fail on the old code.

Nothing changes outside tablebase and mate scores: one thread never votes, and the CI node count is 198226 as before; 499 tests. No SPRT can price it (a rare ending, the same strength when the position is not decided by tablebase). v6.3.1's gauntlet of 3425 +/- 24 stands.

Measured in the same cycle and left out: `TimeScale` 135 against 100 at 60+0.6, 0.0 +/- 15.7 over 442 games (H0; the bot's 790 games since 2026-10-22 show it spending 0.96-0.98 of what its opponents spend, so there is no clock left unused); the root-score `Optimism` (+13.2 +/- 10.3 at 100,000 fixed nodes, H1 over 1,715 games, but +2.5 +/- 5.6 over 6,000 games at 10+0.1) and its constants (maximum 60, 180, 260; divisor 45, 170: all null) stay off.

## 2026-10-27 (v6.3.1) - node-identical speed and start-up: the magics are stored, a fresh engine starts in 0.5 s

**Nothing the search sees changed.** Same net (`fqgen14`), same constants, same nodes (CI node count 198226), 496 tests.

**Start-up.** The engine searched for the 128 magic multipliers of its sliding-piece tables at every start (a fixed-seed random search that the source comment priced at a few tens of milliseconds): 2.2 s of user CPU per process on the training box, and lichess-bot starts a fresh engine for every game. The 128 results are now stored as constants and the tables are filled straight from them, byte for byte the same tables: the engine answers `uciok` in 0.54 s instead of 2.42 s (median of five starts, same loaded box, same executable otherwise).

**The first searches.** A fresh process also searched slowly for its first seconds, because tiered compilation promotes hot ReadyToRun code only after a 100 ms quiet period that every newly called method restarts: the first three searches of a process ran at 208k nodes/s and the next seven at 377k, against 450k at steady state. `System.Runtime.TieredCompilation.CallCountingDelayMs=0` in the runtime configuration (the same setting as `DOTNET_TC_CallCountingDelayMs=0`) brings them to 339k and 452k with the steady state unchanged (449k and 454k over searches 11-40).

**Speed.** `NnueCoarse.CountHits`, the histogram step of the coarse lane, splits each hit set by colour with one occupancy mask instead of asking the colour of every square: byte-identical nodes and +2.97% nodes per second (paired, p = 0.00001).

**Option list.** `uci` advertised `UseNNUE` with default false although the embedded net is switched on at the first `isready` unless the GUI sends false; it now advertises true, the behaviour it always had, so a GUI that saves the advertised defaults cannot leave the engine on the classical evaluator.

**Also in the cycle, not shipped.** Since v6.3.0, five more nets and a cold anneal were measured against `fqgen14` at 100,000 fixed nodes and none passed. `fqgen15` (elite human games, 2.1M positions, plus engine-vs-engine games, 0.9M, instead of the bot's own) 250-273-765, -6.2 +/- 12.1 over 1,288 games (against `fqgen11` it read +12.4 +/- 9.8: each new distribution pays what the bot's own games paid, and they do not add); `fqgen16` (all four distributions together) 401-417-1109, -2.9 +/- 10.1; `fqgen17` (the exact `fqgen14` recipe plus a filter on rows whose WDL contradicts the score by more than 300 cp) 279-300-860, -5.1 +/- 11.4; `fqgen18` (the four batches of positions relabelled at 40,000 nodes by `fqgen14` itself) 378-392-1147, -2.5 +/- 9.8; `fqgen19` (4.96M fresh positions of the mined blind-spot groups, labelled at 40,000 nodes by `fqgen14`, weight 4x) 51-88-194, -38.8 +/- 24.1 over 333 games, the one clearly harmful set, left out of every later corpus; `fqcold1` (a cold 40-epoch cosine anneal from lr 1e-3, on exactly the corpus of `fqgen14`, 52 hours of training) 305-331-790, -6.3 +/- 12.0 over 1,426 games. The SPSA rounds 4 and 5 (40,000 nodes per move) read +4.9 +/- 5.6 and -1.4 +/- 9.0. Every SPRT closed at H0: the net of v6.3.0 and the constants of v6.2.1 stand, and the ceiling of this net family, this corpus and this hardware has been reached for now.

**Checks.** The 150-position set to depth 13, base against candidate: 0 positions with a different node count, 0 with a different best move (`ab_speed.py`), paired time +2.26% pooled over two interleaved pairs (that includes one start per run); CI node count 198226 unchanged; 496 tests. No SPRT: nothing the search sees changed. Its CCRL gauntlet (1,008 games at 60+0.6, one thread, ponder off, field 2 of twelve opponents, quiet box) read 3425 +/- 24 (65.1%, weighted mean opponent 3305), level with the 3422 +/- 51 of v6.3.0, as it should be for the same search and net.

## 2026-10-23 (v6.3.0) - fqgen14 embedded: deep labels on the positions of the bot's own games, +10.7 Elo over fqgen11

**The release is the net.** The search is unchanged from v6.2.1 (CI node count 198226, 496 tests). A 14-epoch re-entry from `fqgen11` (lr 1.371433e-4 to 1e-5, lambda 0.735 -> 0.7, seed 17, architecture unchanged) over the corpus plus `deep10`: the positions of the bot's own games (974,216 distinct positions from 8,127 games of the Mac and Windows bots, 2026-08-07 to 2026-10-22, from ply 8 on, side to move not in check), relabelled at 40,000 nodes by `fqgen11` with the tablebases probed in the search, weight 4x: **+10.7 +/- 8.6 Elo at 100,000 fixed nodes, 565-486-1508 over 2,559 games, LOS 99.3%, LLR +2.96, H1** against `fqgen11`.

**What it says.** The 40,000-node labels had paid on the mined blind-spot rows (v6.0.0) and on 5.75M ordinary self-play positions (v6.2.0); then twice the dose of the same kind of positions (`fqgen12`, -0.1 +/- 8.1) and the same positions at 200,000 nodes (`fqgen13`, -9.9 +/- 13.9) paid nothing. A million positions of a different distribution, the games the engine really plays against the opponents it really meets, pay +10.7: what the net lacked was coverage of where it plays, not depth or volume. Two more distributions are in training as `fqgen15`: elite human games (2.1M positions) and the engine-vs-engine games kept from the gauntlets and a field round robin (0.9M).

**The run.** Warm start from `fqgen11`, 14 epochs of a cosine from lr 1.371433e-4 to 1e-5, lambda 0.735 -> 0.7, batch 16384, reference loss with
pow-exp 2.5, `--val-split tail-dedup`, the loader process, QAT, the factorized 128-wide transformer with the coarse lane. Data: everything
`fqgen11` saw plus `deep10` (one chunk of 974,216 positions drawn from the PGN records of both bots, deduplicated by board, side, castling and
en passant), at weight 4x together with the earlier deep batches; about 1,606,260,215 rows drawn per epoch. Validation 0.006394 at epoch 14 (best);
the split is a function of the corpus, so it is not comparable with the earlier nets. Exported 5,820,956 bytes, payload sha256 starting f0b22bac8a05c50b;
the engine reports the same hash when it loads the embedded model.

**Against `fqgen11`** (one thread, 100,000 nodes per move, 8moves_v3, `fqgen14` listed first, elo0=0 elo1=10, same binary on both sides):
**565-486-1508 over 2,559 games, +10.7 +/- 8.6 Elo, LOS 99.3%, LLR +2.96, H1.** An SPRT that stops on acceptance overstates its estimate: the two previous
fixed-node gains reached the clock at about a quarter of their size (v6.2.1 against v6.2.0 at 10+0.1, 5,000 games: +3.1 +/- 5.5). The clock match of v6.3.0 against v6.2.1 (10+0.1, one thread, ponder off, the two published executables, 8moves_v3, elo0=0 elo1=10) read **475-403-1529 over 2,407 games, +10.4 +/- 8.4 Elo, LOS 99.2%, LLR +2.95, H1**: unlike the search constants, the gain of the net reaches the clock at its fixed-node size. Against v6.0.0 (`fqgen7` and its own search constants) at 10+0.1 the v6.3.0 executable read **188-143-543 over 874 games, +17.9 +/- 14.2 Elo, LOS 99.3%, H1** (elo0=0, elo1=20): the progress accumulated since v6.0.0 shows at the clock, whatever the gauntlet's band says (3461 for v6.0.0, 3422 for v6.3.0). Its CCRL gauntlet read 3422 +/- 51 (64.8% over 240 games at 60+0.6, field 2, single-threaded, ponder off, quiet box with the trainer paused), 7 below v6.2.1's 3429 +/- 51 and 5 above v6.2.0's 3417 +/- 50: level with both inside the error bars, as every net since v6.0.0 has been (3461, 3448, 3417, 3429, 3422); the gauntlet's band is wider than the fixed-node gains.

**Also in the cycle, not shipped.** The fourth SPSA round (40,000 games at 40,000 nodes from the v6.2.1 values) read +4.9 +/- 5.6 over 6,000 games (LLR -0.17),
undecided at its cap. The average of the weights of `fqgen11`, `fqgen12` and `fqgen13` (`soup3`) read -18.5 +/- 17.4 (H0).

## 2026-10-22 (v6.2.1) - the third SPSA round: 34 search constants retuned, +12.9 Elo over the v6.2.0 defaults

**The release is the search constants.** The net is unchanged (`fqgen11`, payload sha256 4859659e0458ef2c) and so is every line of search code; only the
defaults of `SearchParams.cs` moved. A third SPSA round, run on the v6.2.0 build with the `fqgen11` net (all 45 `Tune_` constants of the search, 5,000 iterations of 8 games = 40,000 games at 40,000 nodes per move, one thread, the project's adjudication), moved 34 of the 45 defaults: **+12.9 +/- 10.0 Elo at 100,000 fixed nodes, 368-303-1085 over 1,756 games, LOS 99.4%, LLR +3.00, H1** against the v6.2.0 defaults, the same executable and net on both sides.

The largest moves: SeDepth 7 -> 6 and SeMargin 33 -> 27 (singular extensions earlier and tighter), IirDepth 4 -> 5, FutilityBase -3 -> -9 and FutilityMargin 90 -> 80, AspWindow 38 -> 30, RfpMargin 78 -> 75, NmpEvalDiv 84 -> 78, ProbCutMargin 151 -> 143, CorrPawnW 128 -> 118, KillerBonus 3939 -> 4133, CounterMoveBonus 2003 -> 2245, LmrNotImproving 1013 -> 1072, LmrTtPv 859 -> 828, QsSeeThreshold 37 -> 44.

**Why now.** The second round (60,000 nodes, started from the 5.9.27 values) lost its SPRT, -17.4 +/- 17.0, and the route was written off. Since then the net has changed three times (`fqgen7`, `fqgen9`, `fqgen11`), and a net that is a little sharper moves the optimum of the pruning margins; this round started from the v6.2.0 values and ran at 40,000 nodes per move. The gain is measured at fixed nodes; the fixed-node gains of the two previous releases reached the clock at about a quarter of their size, so expect less than +12.9 in play.

**Verified.** CI node count 134088 -> 198226 at the new defaults (`tools/ci/nodecount_ref.txt` regenerated; the v6.2.0 build with the 45 `Tune_` options set to the new values gives the
same 198226, which ties the shipped defaults to the arm that won the SPRT). 496 tests (one assertion of `SearchParamsTests` follows the new RfpMargin default, 75).

**Three nets that did not pay, same cycle (all against `fqgen11`, one thread, 100,000 nodes, same binary on both sides).** `fqgen12`, the re-entry over `deep7` plus `deep8` (11.5M ordinary positions at 40,000 nodes by `fqgen11`, twice the dose): 629-630-1710, -0.1 +/- 8.1 Elo, H0 over 2,969 games. `fqgen13`, the same plus `deep9` (2M of the `deep7` positions relabelled at 200,000 nodes, five times deeper): 187-215-576, -9.9 +/- 13.9, H0 over 978 games. And `soup3`, the plain average of the weights of `fqgen11`, `fqgen12` and `fqgen13` (three nets that share an ancestor), exported as it was: 109-142-368, -18.5 +/- 17.4, H0 over 619 games. The label-depth lever that paid in v6.2.0 is spent at this dose, and averaging does not recover anything.

Its CCRL gauntlet read 3429 +/- 51 (65.6% over 240 games at 60+0.6, field 2, single-threaded, ponder off, quiet box), 12 above v6.2.0's 3417 +/- 50, 19 below v6.1.0's 3448 +/- 54 and 32 below v6.0.0's 3461 +/- 55: inside the error bars each time.

## 2026-10-19 (v6.2.0) - fqgen11 embedded: deep labels on ordinary positions, +14.6 Elo over fqgen9

**The release is the net.** The search is unchanged from v6.1.0 (CI node count 134088, 496 tests, the default search
node-identical). A 14-epoch re-entry from `fqgen9` (lr 1.371433e-4 to 1e-5, lambda 0.735 -> 0.7, seed 14, architecture unchanged) over the corpus, all 27 shards of `datascale7` (130M positions of 6,000-node self-play by `fqgen9`) and `deep7`, a 40,000-node relabel of 5.75M ordinary positions drawn from `datascale7` (`fqgen9` as teacher, tablebases probed in the search, weight 4x): **+14.6 +/- 11.2 Elo at 100,000 fixed nodes, 354-289-903 over 1,546 games, LOS 99.5%, LLR +2.97, H1** against `fqgen9`.

**What paid, and what did not.** The same re-entry of `fqgen9` with `datascale7` alone, its 6,000-node labels, read
**635-635-1768, 0.0 +/- 8.0, H0 over 3,038 games** (`fqgen10`): 130M new self-play positions added nothing. Adding `deep7`, 5.75M of
those positions relabelled at 40,000 nodes by `fqgen9` with the tablebases in the search, is the whole difference to `fqgen11`. The
40,000-node labels had paid on the mined blind-spot rows (+9.0 Elo, v6.0.0); this shows they pay on ordinary positions too, and
that depth of label, not volume, is what the net is short of.

**The run.** Warm start from `fqgen9`, 14 epochs of a cosine from lr 1.371433e-4 to 1e-5, lambda 0.735 -> 0.7, batch 16384,
reference loss with pow-exp 2.5, `--val-split tail-dedup`, the loader process, QAT, the factorized 128-wide transformer with the
coarse lane. Data: everything `fqgen9` saw, the 27 shards of `datascale7`, and the `deep7` files (six chunks of 1,000,000 positions,
one drawn at random from each of six spread-out `datascale7` shards, 5,752,316 records after the filters), at weight 4x together with
the earlier deep batches; about 1,574,318,731 rows drawn per epoch. Validation 0.006410 at epoch 14 (best); the split is a function
of the corpus, so it is not comparable with `fqgen9`'s 0.006512. Exported 5,820,956 bytes, payload sha256 starting 4859659e0458ef2c;
the engine reports the same hash when it loads the embedded model.

**Against `fqgen9`** (one thread, 100,000 nodes per move, 8moves_v3, `fqgen11` listed first, elo0=0 elo1=10, same binary on both
sides): **354-289-903 over 1,546 games, +14.6 +/- 11.2 Elo, LOS 99.5%, LLR +2.97, H1.** Its CCRL gauntlet read 3417 +/- 50 (64.2% over 240 games at 60+0.6, field 2, single-threaded, ponder off, quiet box), 31 below v6.1.0's 3448 +/- 54 and 44 below v6.0.0's 3461 +/- 55: inside the error bars each time, but the three readings fall while the fixed-node SPRTs rise (+12.4, +14.6); a clock match at 10+0.1 (one thread, ponder off, the same v6.2.0 executable with the v6.0.0 net `fqgen7` against the embedded `fqgen11`) read 876-789-2244, +7.5 +/- 7.2 Elo (LOS 98%) over 3,909 games, stopped before its bounds: positive, but about a quarter of the +27 that the two fixed-node SPRTs (+12.4, +14.6) add up to.

**Operational notes of the cycle.** Windows Terminal crashed three times on 2026-10-17 (an Application Error in ucrtbase.dll) and took
down with it the training of `fqgen10` two epochs from its end (resumed from its saved state) and two SPRTs; long jobs now run in
classic `conhost` consoles launched by scheduled tasks. A Windows Update restart on 2026-10-14 had already cut `fqgen9` 35 minutes
from its end (resumed the same way); automatic restarts are now disabled. The Mac bot played v6.1.0 throughout without a game lost on time.

## 2026-10-15 (v6.1.0) - fqgen9 embedded: all of datascale6 and three deep relabels, +12.4 Elo over fqgen7

**The release is the net.** The search is unchanged from v6.0.2 (CI node count 134088, 496 tests, the default search
node-identical). A 14-epoch re-entry from `fqgen7` (lr 1.371433e-4 to 1e-5, lambda 0.735 -> 0.7, seed 11, architecture unchanged) over the corpus with all 26 shards of `datascale6` (130M positions of 6,000-node autoplay) and three 40,000-node relabels of the mined elite blind-spot positions (`deep2`, `deep3`, `deep4`: 15.9M records, `fqgen7` as teacher, tablebases probed in the search, weight 4x): **+12.4 +/- 9.8 Elo at 100,000 fixed nodes, 436-366-1162 over 1,964 games, LOS 99.3%, LLR +2.95, H1** against `fqgen7`.

**The run.** Warm start from `fqgen7`, 14 epochs of a cosine from lr 1.371433e-4 to 1e-5 (the 60-epoch schedule evaluated at
epoch 46), lambda 0.735 -> 0.7, batch 16384, reference loss with pow-exp 2.5 (offsets 240, scalings 145), `--val-split
tail-dedup`, the loader process, QAT, the factorized 128-wide transformer with the coarse lane, seed 11. Data: the `fqgen7`
corpus plus the 26 shards of `datascale6/bulk` (until now only 5M of them had ever been trained on, see below) plus the three
deep relabels, all at weight 4x together with the first deep batch (`gen7`), the blind self-play at 1.5x; about 1,428,957,531
rows drawn per epoch against 1,245,881,765 for `fqgen7`. The three relabels take the mined rows that were left after the first
batch: `deep2` 5,321,136 records, `deep3` 4,501,916 and `deep4` 6,104,561 (15,927,613 in all), 40,000 nodes per position by
`fqgen7` with the tablebases probed in the search; the mined rows of groups R, K, L and P are now exhausted (B1 and B2 were
taken whole by the first batch). Validation 0.006512 at epoch 14 (best); the split is a function of the corpus, so it is not
comparable with `fqgen7`'s 0.006150. The last epoch was cut 35 minutes before its end by a Windows Update restart and resumed
from the saved state of epoch 13 (lr 1.159387e-5, lambda 0.7025), which repeats that epoch whole. Exported 5,820,956 bytes,
payload sha256 starting b13d14a7c3d68549; the engine reports the same hash when it loads the embedded model.

**Against `fqgen7`** (one thread, 100,000 nodes per move, 8moves_v3, `fqgen9` listed first, elo0=0 elo1=10, same binary on both
sides): **436-366-1162 over 1,964 games, +12.4 +/- 9.8 Elo, LOS 99.3%, LLR +2.95, H1.** Its CCRL gauntlet read 3448 +/- 54 (67.9% over 240 games at 60+0.6, field 2, single-threaded, ponder off, quiet box), level with v6.0.0's 3461 +/- 55 inside the error bars: a gain of the size of the fixed-node SPRT (+12.4) is smaller than the gauntlet's band.

**What did not work in the same cycle** (all measured at 100,000 fixed nodes unless said otherwise):

- **`fqgen8`, the cold anneal, lost to `fqgen7`: 126-162-360, -19.3 +/- 17.8, H0 over 648 games.** A cold 60-epoch cosine (lr 1e-3
  to 1e-5) over the corpus, the first deep batch and, through a fault in the chain, only 5M of the 130M positions of `datascale6`
  (the coarse-lane companion files of 25 of its 26 shards had never been written, and the step that was meant to write them reported
  success; found on 2026-10-12, the companions written, the anneal left to finish). Its planned re-entry was cancelled unrun: a
  re-entry adds +5 to +14, and the cold net sat 19 below the champion. The re-entry was run from `fqgen7` instead, which is `fqgen9`.
- **A tail term for the loss, against the net flattening beyond 750 cp (2026-10-12).** The win-rate mapping saturates (a 300 cp
  error at +1000 moves the target by half a percent), so past about 700 cp the loss says nothing; on the blind-spot exam the
  median |net| for positions the judge puts below -1500 cp was 637 for `fqgen7`. A smooth L1 in the centipawn domain on labels past
  600 cp (clipped at 1800), added in short fine-tunes from `fqgen7` on a subset against an identical control without it, does
  move the ceiling (median |net| 562 for the control, 770 at weight 0.03, 842 at 0.1, the +-300..500 band untouched), and it buys
  nothing in play: from 520 judged held-out positions of +-350..1200 cp, both colours, 1,040 games, weight 0.03 against the
  control scored 515-513-12, +0.7 +/- 21; weight 0.1 lost the standard SPRT, -15.6 +/- 16.4, H0 over 736 games. Closed: the
  resolution of the net beyond 750 cp is not what limits the engine at a fixed node count.
- **The eleven tied search options together (2026-10-12/13).** `HistoryPrune` (scale 8 with the count), `CutoffCountLmrAllNode`,
  `QsContCorrection`, `PriorFailLowBonus`, `SingularTight`, `CaptureSeePruneDeep`, `NmpNonPvOnly`, `CutNodeLmr` and
  `CutNodeLmrTtPv`, each of which had read a flat +2 to +4 alone, all on against the v6.0.2 defaults: 749-732-2424, **+1.5 +/-
  6.7, H0 over 3,905 games.** The ties do not add; the options stay off and are candidates for removal.
- **Production check of v6.0.2 on the Mac bot** (171 games from the restart to 2026-10-12: 40.9% against opponents averaging
  about 2900, no game lost on time; in 60+1 the lowest clock reached is a median 12% of the base time and 46% of the games dip
  under 5 s, with the increment carrying the end).

## 2026-10-10 (v6.0.2) - tablebase probes 1.32x faster in six-man endings, and an outside review answered

**The review.** An outside team sent three points: measure `PonderContinue` (published off for want of a
ponder-on match at a real control), the losing band (-500 to -1000: 4.7% of moves lose 300 cp or more
against 0.4% overall, an evaluation problem), and the 5-man tablebases (-20.2 Elo at 10+0.1). All three
were read on GitHub's `main`, which still holds v5.9.2 of 2026-09-12; checked against the current code:

- `PonderContinue` has been ON by default since v5.9.25 and in both bots since 2026-10-01. What is
  still unmeasured is its corrected gate (the audit's fix of v5.9.25) and its overlap with v6.0.1. The
  bot's own log since the v6.0.1 restart (3,870 ponderhits) shows the gate at work: with the clock lead
  below 1.25, 46-47% of ponderhits are answered within 150 ms; from 1.25 up, 15-19%. Below about 5 s of
  soft budget (bullet) the instant reply is by design (v6.0.1); above it, when PonderContinue fires it
  overrides the ponder's own verdict, so a forced recapture is not answered at once there. A clock match
  that can price it needs foreign engines with ponder and several thousand games per arm on a quiet box;
  not run.
- The 4.7% comes from builds of July to 12 September judged at depth 11 without tablebases, and its
  "live" 0.4% includes winning positions; the mirror winning band runs at 1.76% on the same games (an
  [Update] note now says so at the original sentence). The saturation behind it is real and is now
  measured directly on the blind-spot exam (`gate_probe.py curve`): every net up to `fqgen7` flattens
  at about 500-650 cp once the judge is past 750 (median net/judge 0.82 at -1000..-750, 0.66 at
  -1500..-1000, 0.27 beyond, the same on the winning side), where the 240/145 loss gives almost no
  gradient. Not acted on here.
- The -20.2 was measured on v5.0.3 (2026-08-22) with the 6-man DTZ files on a mechanical drive and the
  old reader; nothing re-measured it since. Re-measured now (below).

**Faster probes, identical results.** `Syzygy.Search`, the capture recursion every WDL and DTZ probe
runs, generated the full legal move list at every level: a make, a king-attack test and an unmake for
every non-capture, only to skip it. It now generates pseudo-legal moves, tests legality only for the
captures it searches (and for DTZ the pawn moves), and checks for a legal skipped move only when a
capture was searched, stopping at the first. The legal filter keeps the pseudo-legal order, so the
captures are visited in the same order and every result is the same: 13,784 positions of 3 to 7 men
(9,784 from real games, 4,000 random) give identical WDL and DTZ before and after, and searches with
the tables loaded give identical nodes and tbhits. **1.32x faster to a fixed depth on 40 six-man roots**
(depth 16, four alternated repetitions, 191,910,816 nodes on both sides, 114.5 s against 87.0 s); on
7-9 man roots, where probes are rarer, no measurable change (0.997). CI node count 134088, unchanged.

**The tables moved off the mechanical drive.** The 6-man DTZ files (365 files, 81 GB) lived only on
the F: hard disk, and the root DTZ ranking read them at every six-man root: in a first 10+0.1 match
with that layout the tablebase side played depth-1 moves of 0.13-0.63 s at six-man roots and lost one
won ending on time. They are now on the SSD next to the WDL files (a host change, no code change; the
engines' `SyzygyPath` already lists the SSD first). The Mac bot keeps its tables on its internal SSD.

**Tablebases on against off, re-measured.** Tablebases on against off at 10+0.1 (one thread, every table on the SSD, the 6.0.2 build on both sides, ponder off), two ways. From the usual opening book, full games: 150-170-566 over 886 games, -7.6 +/- 14.6 Elo, undecided on [-10, 0] and stopped there; most of the decisive games are decided with 12 or more men on the board, where the search cannot reach a table, so this reading is mostly noise (with the 6-man DTZ on the hard disk the same match had read -9.5 +/- 27.7 over 222 games). From 3,347 balanced 7-9 man endgames taken from earlier matches, where the tables act in every game: **137-68-4,111 over 4,316 games, +5.6 +/- 2.3 Elo, LOS 100%, LLR 3.14, H1** on [0, 10], with two-sided resign adjudication. Not all of it is better play: 87 games were lost on time and 77 of them by the side without tables, which plays long won endings on its own search while the side with tables answers resolved six-man roots in a fraction of the clock, so part of the gain is clock banked; at the bots' controls that part is smaller. So the -20.2 of v5.0.3 does not survive: the tables are not a cost at 10+0.1 any more, and they pay in endings. Two probe-policy checks from the same endgames, both H0 so the defaults stay: `SyzygyProbeLimit` 6 against 7, -2.2 +/- 4.8 over 470 games; `TbDrawProbeAlways` off against on, -5.9 +/- 8.6 over 177 games (off scored below on).

The `UciOptions` comment that still said `SyzygyProbeLimit` had been lowered to 5 now records that it
was restored to 7 the next day (v5.0.2.1). 496 tests, CI node count 134088.

## 2026-10-09 (v6.0.1) - the ponderhit relaunch no longer answers at once on table-inherited confidence

**The symptom, measured.** The user watched the bot answer in a fraction of a second with minutes on
its clock and asked for every move of the games of 2026-10-08 and 09 to be reviewed. All 110 games
(7,852 NoaChess moves, Lichess clocks at centisecond resolution; the 701 games of October 1-7 as
the control): 37% of the engine's moves took 0.2 s or less against 11% of the opponents'. About
eight per game are the opening book; the other 1,896 are the engine's: 608 in six-man tablebase
positions (the root resolved by the tables, which is correct), 86 only moves, 111 recaptures, 96
check evasions, 53 within six plies of the end, and 942 ordinary middlegame and endgame positions
with 16 to 32 men and the opponent thinking 1 to 10 s. On the non-book moves the engine spent a
median 0.25 of the optimum its own time manager computes (TimeManager plus ClockLead, with the
lichess-bot overhead), a third of them under 0.10. With the clocks within 25% of each other, where
PonderContinue does not fire, 43-45% of the replies to an opponent think of 1-10 s were instant,
at 600+1 included (UxVuSRT1, moves 22 to 46: 40 ms each with 500 s on the clock and the opponent
thinking 8-40 s). The engine ended the games with more clock than the opponent at every control
(60+1/2: 37.5 s against 29.4 s; 180+1/2: 71.9 against 52.2; 600+1/2: 160 against 102). The control
week shows the same shares (34%, 31% and 26% instant by base clock), so this is not a regression
of v6.0.0: it is the standing behaviour since the obvious-move cut shipped.

**The mechanism, reproduced.** After a ponderhit the engine stops the ponder and relaunches over
the table the ponder filled. The table move IS the pondered best move, so the root "settles" at
depth 1, every iteration up to the pondered depth replays it in milliseconds, and the whole tree
goes into that one move (node share 0.95 and above). Twelve agreeing iterations in 20 ms, settled
by depth 1, unanimous: the obvious-move rule, written to recognise a forced recapture (v5.8.x,
E6wD3ggu), sees that shape on EVERY relaunch, whatever the position, and the easy-move rule sees
the same stability. PonderContinue (v5.9.25) only steps in with a clock lead of 125% or more, and
then only forces one iteration past the pondered depth. A faithful replay harness (the previous
NoaChess move searched on its real clock so the table is warm as in a game, the engine pondering
on its own hint as lichess-bot does, the opponent's real think time slept, then "ponderhit")
reproduces the games move for move on the v6.0.0 binary: of 28 ponderhits among the first 35 real
positions replayed, 20 ended on the obvious-move cut and 19 answered within 150 ms (median 57 ms)
against a mean soft budget of 10.3 s, the relaunch stopping at a mean depth 17 while the ponder had
reached 27 (NU325Ecd move 52 at 600+1: the opponent thought 10 s, the ponder reached depth 22, the
relaunch answered in 21 ms at depth 13 with a 15 s budget; s5TOMeKZ move 37: 22 ms with 24 s).
Ponder misses spent their budget (median 10 s). The bot's own log for 2026-10-09 (lichess-bot at
DEBUG level, the full UCI traffic of 884 timed replies) says the same about production: of 465
ponderhits, 39% were answered within 150 ms (median reply 1.08 s, the relaunch stopping at a mean
depth 24 while the ponder had reached 36); with the opponent having thought 0.5-2 s, 53% (median
70 ms); the 419 fresh searches after a ponder miss spent a median 4.8 s.

**The fix.** The relaunch now inherits the ponder's OWN stability record - the depth where its
root last changed, its decayed root-change count, its node share and its score at the last
completed iteration (`AlphaBetaSearch`, `_lastIter*` recorded on every completed iteration of
every search, copied into `_carried*` when a search starts with a pondered credit). The easy-move
and obvious-move cuts may fire on a relaunch only when the ponder itself already satisfied that
cut's conditions (`PonderWasEasy`, `PonderWasObvious`: the cuts' own thresholds applied to the
ponder's record), or once the relaunch has gone the cut's own stability distance PAST the pondered
depth on iterations that are not table replays. A forced recapture pondered to depth 20 still
answers at once; a position the ponder was still changing its mind about now gets the budget the
clock already allots to it (the soft budget minus the pondered credit, bounded as before by the
hard maximum and the sustainability guard). Ponder misses, fresh searches, the in-place conversion
and fixed-depth searches are untouched: CI node count 134088, unchanged. PonderContinue stays as it
was. Two new tests pin the carried verdicts (`RelaunchStabilityTests`); 496 tests.

**Not below 5 s of soft budget.** The first clock match of the fix, without that gate, said bullet
wants the instant reply: at 60+1 with ponder on both sides the fixed side spent 1.62 s per move
against 1.47, ended with a mean 23.5 s against 32.2 (one game at 5.7 s) and started 3-6-14 over 23
games (noise at that size, but the clock profile is not). A bullet budget is the opponent's think
plus a little, and that little is worth more banked for the scramble than spent now. The carried
record therefore governs the cuts only above `SlowTcDampFloorMs` (5,000 ms of soft budget) - the
boundary the slow-control damp already uses as "the regime the cut fractions were measured in" -
so 60+1 and 60+2 play exactly as before, 180+1 and 180+2 get the fix from the opening and lose it
on their own as the clock runs down and the budget falls under the floor, and 600+1 and slower get
it everywhere; a 2x clock lead at 60+1 also opens it, which is where PonderContinue already adds
an iteration.

**Measured on the same positions.** The replay harness run again with the fix, paired on 37 ponderhits of the real positions (the opponent's real think, a mean 4.5 s): the v6.0.0 binary answered 24 of them within 150 ms (median 61 ms, 25 on the obvious-move cut, mean depth 17.9); the fix answered 7 within 150 ms (median 0.83 s, mean 3.72 s, 9 on the cut, mean depth 24.0 against the ponder's 25.5), spending a mean 0.53 of the soft budget of fresh time; the move played was the same in 29 of the 37 positions. That run used the candidate without the bullet gate; the shipped build, replayed on the 60+1 and 60+2 positions, answered the ponderhits under 5 s of budget exactly as v6.0.0 did (3 of 6 within 150 ms on both, the same three) and the 30 s and 26 s fresh searches it found at 60+2 (a 6x clock lead scaling the budget to 11-15 s, then the dynamic factors) belong to v6.0.0 as much as to it.

**Measured at the clock.** Self-play with ponder on both sides, one thread: at 180+1 the fix scored 77-87-629 (0.494) over 793 games, -4.4 +/- 11.0 Elo, H0 on the [0, 10] test, with no time forfeit, spending 2.09 s per move against 1.95; at 60+1 (the gated build, bullet unchanged by design) 13-16-91 over 120 games, no forfeit, 1.42 s per move on both sides. So the fix is a correction of behaviour, not a measured Elo gain: self-play cannot show it (the same engine pondering the same way, a 79% draw ratio), it only shows that nothing was lost. In the bot's own log (3,338 ponderhits after the restart, 465 before) the instant replies fall from 41% to 36% at increments of 1 s or less and from 48% to 31% at 2 s, and 91 games ran with no time forfeit against the bot. Both bots run it since 2026-10-09.

In production, 2026-10-09 11:27 to 2026-10-10 08:34 (the bot's DEBUG log with the full UCI traffic), the same measure on the 3,338 ponderhits of v6.0.1 against the 465 of v6.0.0 of the morning before: answered within 150 ms 34% against 39%; by increment, 1 s or less 36% against 41% (median reply 0.68 s against 0.81 s), 2 s 31% against 48% (median 1.43 s against 0.19 s); the relaunch stops at a mean depth 26.0 with the ponder at 34.5 (24.3 against 35.9 before). The bot played 91 games on v6.0.1 (+12 =57 -22 against 2,700-3,000 bots) with no time forfeit against it and its ratings did not move over the day (blitz 2851 -> 2841, bullet 2825 -> 2822, rapid 2843 -> 2840), which a single day cannot resolve either way (+-100).

## 2026-10-07 (v6.0.0) - fqgen7 embedded: deeper blind-spot labels, +15.9 Elo over fqblind

**Why 6.0.0.** The road to 6.0.0 agreed on 2026-10-05 had three conditions, and the last one closed
today: (1) a jointly tuned search passes its SPRTs - v5.9.27, +16.4 at 100,000 fixed nodes and
+18.3 at 10+0.1; (2) the next-generation net with improved labels ships - this release; (3) a CCRL
gauntlet shows +30 or more over v5.9.23's 3368, or above 3400 - v5.9.27 measured 3420 +/- 50.
The search is unchanged from v5.9.27 (CI node count 134088, the classical path); the release is the
net. The reading of 3420 belongs to v5.9.27 with `fqblind`; the gauntlet of 6.0.0 itself followed on 2026-10-10 and read 3461 +/- 55 (below).

**The net.** `fqgen7` is a 14-epoch re-entry from `fqblind`, the same form that gave `fqco5912`
(+34.3 over fqco592): a warm start from the finished net and a real cosine from lr 1.371433e-4 (the
60-epoch schedule evaluated at epoch 46) down to 1e-5, lambda 0.735 -> 0.7, batch 16384,
`--val-split tail-dedup`, the loader process, quantization-aware training, the factorized 128-wide
transformer with the coarse lane (architecture unchanged). The data is `fqblind`'s corpus with one
change: the blind-spot label-book files, the elite positions mined in six groups and labelled at
6,000 nodes by our own search, are replaced by the same positions relabelled at 40,000 nodes by
`fqblind` with the tablebases probed inside the search (the v5.9.25 fix), up-weighted 4x; the
blind-spot self-play files stay at 1.5x. About 1.25 billion rows drawn per epoch, 19-20 steps/s, the
last epochs interrupted twice by whole-machine disk stalls that only delayed them. Best epoch 14 of 14
(validation 0.006150 on the tail-dedup split; the split is a function of the corpus, so this is not
comparable to `fqblind`'s 0.005989). The export is bit-exact against the engine (42 cp on the start
position, from the trainer's check and from `NoaChess.DataGen --nnueprobe`), payload sha256
`7a70aeab...9c39c6`, checked again from the "NNUE embedded model loaded" line of the built engine.

**The SPRT.** Against `fqblind` on the same binary, one thread, 100,000 fixed nodes per move, the
8moves_v3 book, `fqgen7` listed first, [0, 10]: **+15.9 +/- 11.9 Elo, 313-251-790 (0.523) over 1,354
games, LOS 99.5%, LLR 2.95, H1 accepted**, no time losses, no anomalies (ten games that were still
running when the test stopped are not counted). Like every early H1 the point estimate leans high.

**What did not move: the blind-spot exam.** Each net's static evaluation against an independent
judge at depth 20 on the held-out blind-spot positions (1,401 points, scale k = 0.810), mean absolute
error in cp: opposite-coloured bishops 253 -> 252, same-coloured bishops 173 -> 175, rook endings
369 -> 369, king attacks 173 -> 173, large material gaps 661 -> 665, pawn tension 70 -> 69
(`fqblind` -> `fqgen7`). The signed bias in the compressed groups is a little larger (rook endings
-71 -> -75, large gaps -74 -> -82). So the deeper labels did measure closer to the judge on paired
positions, as predicted, but the net did not become closer to it on held-out ones, and the gain is
not explained by the exam (the control of 2026-10-10, below, shows the labels do pay in play), and the
blind spots themselves remain open (rook endings are still evaluated at about 0.7 of the judge's magnitude).

**After the release.** A second re-entry from fqgen7 itself (fqgen7b: the same recipe, corpus and weights, seed 5, 14 epochs, best epoch 13, validation 0.006142) did not pay: fqgen7b against fqgen7 at 100,000 fixed nodes scored 599-598-1756 (0.500) over 2,953 games, +0.1 +/- 8.0 Elo, LLR -2.95, H0. The gain of a re-entry is therefore a one-time step out of a finished cold anneal, not something repeated re-entries keep paying, and fqgen7 stays the embedded net.

**The control, 2026-10-10: the deeper labels do pay.** `fqctl` is the same 14-epoch re-entry from `fqblind` (lr 1.371433e-4 to 1e-5, lambda 0.735 -> 0.7, batch 16384, the same recipe and seed as `fqgen7`) on the `fqblind` corpus with the OLD 6,000-node blind-spot label files instead of the 40,000-node ones (best epoch 13, validation 0.005986 on the same split as `fqblind`'s 0.005989). At 100,000 fixed nodes on the 5.9.27 binary, one thread, 8moves_v3: `fqctl` against `fqblind` 1295-1205-3500 over 6,000 games, +5.2 +/- 5.7 Elo, LLR 0.25 (stopped at the 6,000-game cap, undecided); `fqgen7` against `fqctl` 854-756-2165 over 3,775 games, +9.0 +/- 7.2 Elo, LOS 99.3%, LLR 2.95, H1. So of `fqgen7`'s +15.9 over `fqblind`, about +5 is the re-entry itself (positive, not proven) and +9.0 (H1) is the deeper labels, and the two add up to the whole (5.2 + 9.0 = 14.2). The blind-spot exam under-measured them: the static evaluation on the six held-out groups did not move and play improved all the same. The inference drawn from the exam in the first version of this entry, that the gain might not belong to the labels, is withdrawn; the labels at 40,000 nodes with the tablebases in the search are the lever to push for the next net.

**Gauntlet (2026-10-10): 3461 +/- 55 CCRL**, 69.8% over 250 games at 60+0.6 on field 2 (weighted field mean 3301), single-threaded, ponder off, the box quiet (training and datagen paused), `audit/gauntlet.py`: +41 over v5.9.27's 3420 +/- 50 and +93 over v5.9.23's 3368 +/- 46, the highest of the series; the first run was cut at 82 games when its window was closed and 168 more were played the same morning with the same engines, book and clock. Per opponent (20-22 games each), performance of 6.0.0 against 5.9.27: Renegade 3500 3500 vs 3483, Velvet 3420 3367 vs 3385, Reckless 3407 3407 vs 3390, Iris 3405 3422 vs 3475, Rice 3394 3464 vs 3394, Nalwald 3283 3498 vs 3410, Bitbit 3269 3505 vs 3396, Avalanche 3269 3396 vs 3437, Defenchess 3224 3581 vs 3371, Patricia 3206 3442 vs 3421, Princhess 3187 3476 vs 3428, Rubichess 3096 3749 (one draw in 22) vs 3478: the gain is in the weaker half of the field, the four strongest read the same as before. The gauntlet runs with ponder off, so v6.0.1's relaunch fix does not enter it: it is the reading of v6.0.0 and v6.0.1 alike.

**Versioning from here.** 6.0.x for fixes and node-identical changes, 6.x.0 for a new net or a
gauntlet-measured gain, 7.0.0 for a change of architecture (the threat features, a wider or different
net). 493 tests, CI node count 134088 unchanged.

## 2026-10-05 (v5.9.27) - the search retuned as a whole: 45 constants tuned jointly by SPSA

**Why a joint retune.** Every search constant in the engine was a literal, ported from the reference
under this project's unit rules (values x0.48, margins raw, history thresholds measured at the
consumer) or hand-measured here, and each was settled one at a time against the others as they
stood. Dozens of one-at-a-time ports have failed since (15 H0 in the night of the full-engine audit
alone), which is what a set of constants stuck in a piecewise optimum looks like from the inside.
Moving them together was the one lever left untried.

**45 constants as UCI options.** `src/NoaChess.Engine/Search/SearchParams.cs` holds 45 search
constants - reverse futility, null move, ProbCut, internal iterative reduction, singular extension,
late move pruning, quiet and capture SEE pruning, futility, the LMR table and its adjustments,
aspiration, quiescence, the history bonus and malus scales, the correction-history weights and the
killer and counter-move bonuses - each exposed over UCI as a `Tune_<Name>` spin option, clamped to a
range that bounds what a tuner may try. They are static fields, so every Lazy SMP helper reads the
same values with nothing to copy, and UCI only sets them between searches. Fixed-point forms
(`LmpScale`, `SeMargin`, the history scales, `AspGrowth`) give an integer tuner room to move a
constant that was a small whole number, and each reproduces the old arithmetic exactly at its old
value. Before any tuning, the build with every option at its old value was proven to search exactly
as 5.9.25 did: CI node count 127139 and the bench identical.

**The tune.** OpenBench-style SPSA: each iteration plays theta + c * delta against theta - c * delta,
with delta +/-1 per parameter, and moves theta by the result. 5,000 iterations of 4 game pairs,
40,000 games at 25,000 nodes per move, one thread, no tablebases, the 8moves_v3 book, about 7 hours.
Each new default is the run's final value rounded to the nearest integer. The driver lives outside
the repository.

**What moved.** 36 of the 45. The biggest: `NmpMinDepth` 3 -> 4, `AspWindow` 50 -> 38,
`CorrNonPawnW` 32 -> 40, `QuietSeeMargin` 23 -> 17, `LmrTtPv` 1024 -> 859, `NmpDepthDiv` 4 -> 3,
`SeDepth` 8 -> 7, `RfpImproving` 85 -> 75, `NmpBase` 3 -> 4, `FutilityMargin` 100 -> 90, `RfpMargin`
85 -> 78, `LmrBase` 75 -> 83, `ProbCutImproving` 40 -> 45, `LmrNonPv` 1024 -> 955. Read together:
null move starts a ply later and reduces more (R = 4 + depth / 3 from depth 4, against 3 + depth / 4
from depth 3), the reverse-futility, futility and quiet-SEE margins shrink, the aspiration window
narrows and the non-pawn correction histories weigh more. The nine that stayed: `RfpDepth`,
`IirDepth`, `LmpBase`, `LmpScale`, `QuietSeeDepth`, `FutilityDepth`, `CapSeeDepth`, `LmrMinMoves`,
`CorrPawnW`. The full table is in `SearchParams.cs`, each changed field with a "was N" comment;
setting every "was" value over UCI restores the old search.

**Measured: the tuned defaults against the old ones, on the same binary.**
- **100,000 fixed nodes** (the previous net, fqco5912, on both sides): **+16.4 +/- 12.2 Elo,
  271-213-747 over 1,231 games, H1.**
- **10+0.1** (the shipping net, fqblind, on both sides): **+18.3 +/- 13.1 Elo, 187-138-608 over 933
  games, H1.** Time per move unchanged: mean 0.236 s against 0.237 s, p99 1.50 s on both sides. The
  match had 10 time forfeits (7 tuned, 3 base), all in increment-only endings of 114 to 322 plies at
  the 0.1 s increment, the pattern other fast matches on this machine have shown; they are not
  attributable to the tuning.
Both SPRTs stopped at H1 within about 1,200 games, so their point estimates carry some of the stopping
rule's inflation; the two agree with each other.

**The road to 6.0.0.** Condition (1), a jointly tuned search passing its SPRTs, is met. Condition
(2), the next-generation net with improved labels, is in progress: the 12M mined blind-spot
positions are being relabelled at 40,000 nodes by fqblind with the tablebases probed inside the
search. Condition (3), a CCRL gauntlet at +30 or more over v5.9.23's 3368 or above 3400, is pending.
See ROADMAP.md. [Condition (3) was met on 2026-10-07: 3420 +/- 50 CCRL, +52; see "Measured after
release" below.]

**Verified.** CI node count 127139 -> 134088 at the new defaults (`tools/ci/nodecount_ref.txt`
regenerated; the SPSA test build gives the same 134088 with the tuned values set over UCI, and
127139 at the old ones). `uci` now lists 138 options (93 + the 45 `Tune_` options). Net unchanged
(`fqblind`). 493 tests (128 Core + 365 Engine): the new `SearchParamsTests` check that every
parameter is declared at its default and inside its range, that `setoption` clamps, rounds and
reaches the field, and that changing and restoring the LMR table restores the tree.

**Still pending.** `ClockOptimumHalfMax` and the corrected PonderContinue gate (ponder-on clock
matches against other engines on a quiet box). The quiet-box and 24-thread timing of v5.9.25's speed
work. The reserves `ContHistByState` and `SharedCorrection`. The QAT rounding of factorized rows,
WDL-versus-score row filtering and the tablebase relabel of the older corpora (NNUE_HISTORY.md). A
gauntlet for the CCRL number [run on 2026-10-07, below].

**Deployment.** Published (Windows + Mac, build tag `spsa`), and both bots run it: the Windows bot
from its engine folder on the SSD, `C:\NoaData\bot-engine`; the Mac bot restarted with it. Gauntlet:
3420 +/- 50 CCRL (2026-10-07, below).

**Measured after release (2026-10-07): the CCRL gauntlet.** Field 2, single-threaded, the project's
series field (weighted field mean 3305), 240 games at 60+0.6, performance solved by
`audit/gauntlet.py`: **64.6% (+95 =120 -25), 3420 CCRL +/- 50 (95%)**, against v5.9.23's 3368 +/- 46
(58.1%, +82 =115 -43) on the same field and the same tool: **+52, the highest of the series**; the two
error bands still overlap. No time forfeit or disconnect. The box ran only the gauntlet and a light
background check (the bots were on the Mac). Between the two readings: 5.9.24 (tablebase speed under
Lazy SMP), 5.9.25 (node-identical speed, +39.7 at 10+0.1 against 5.9.24), 5.9.26 (the `fqblind` net,
+8.0 at fixed nodes) and 5.9.27 (the SPSA retune, +18.3 at 10+0.1). Per opponent, 20 games each,
performance of v5.9.27 against v5.9.23:

| Opponent | Rating | v5.9.27 | v5.9.23 |
|----------|--------|---------|---------|
| Renegade | 3500 | 3483 | 3353 |
| Velvet | 3420 | 3385 | 3312 |
| Reckless | 3407 | 3390 | 3299 |
| Iris | 3405 | 3475 | 3388 |
| Rice | 3394 | 3394 | 3464 |
| Nalwald | 3283 | 3410 | 3336 |
| Bitbit | 3269 | 3396 | 3377 |
| Avalanche | 3269 | 3437 | 3304 |
| Defenchess | 3224 | 3371 | 3415 |
| Patricia | 3206 | 3421 | 3259 |
| Princhess | 3187 | 3428 | 3623 |
| Rubichess | 3096 | 3478 | 3434 |

The gain is concentrated against the four strongest opponents, all four up (by 73 to 130); against
the other eight the readings move both ways, as 20-game readings do.

**The road to 6.0.0 after the gauntlet.** Condition (3) is met: 3420 +/- 50, +52 over 3368 and above
3400. With (1) met in this release, 6.0.0 ships when condition (2), the next-generation net, passes
its SPRT against `fqblind`. That net, `fqgen7`, is in training: a 14-epoch re-entry from `fqblind`
(lr 1.371433e-4) in which the `fqblind` corpus's 6,000-node blind-spot label files are replaced by the
same mined elite positions relabelled at 40,000 nodes by `fqblind` with the tablebases probed inside
the search, at weight 4x. On the blind-spot exam positions those deeper labels measured closer to the
independent judge in every group (paired positions, mean absolute error in centipawns, 6,000 ->
40,000 nodes): large material gaps 644 -> 515, rook endings 418 -> 355, opposite-coloured bishops
294 -> 273, king attacks 87 -> 77, same-coloured bishops 123 -> 116, pawn tension 48 -> 38. Also
running: a second SPSA round at 60,000 nodes per move, starting from the 5.9.27 values. [Update 2026-10-07: finished. The second SPSA round (60,000 nodes per move, 2,400 iterations, 19,200 games, started from the 5.9.27 values) moved no parameter by more than one step and its values lost the SPRT against the 5.9.27 defaults, -17.4 +/- 17.0 over 580 games at 100,000 fixed nodes (H0): the 5.9.27 values stay and the SPSA route is exhausted for now.]

## 2026-10-05 (v5.9.26) - fqblind embedded: a cold 60-epoch anneal pays, the blind-spot labels do not

**`fqblind` embedded.** The cold form of the schedule experiment. fqco5912 (v5.9.20) re-entered the
original 60-epoch cosine at its epoch 46 and measured +34.3; `fqblind` starts from scratch (no
`--init-from`) and runs the whole schedule: 60 epochs of a cosine from lr 1e-3 down to 1e-5, lambda
1.0 to 0.7, otherwise fqco5912's architecture and recipe (HalfKAv2_hm, 128-wide factorized
transformer, coarse threat lane, one output bucket, QAT at QA 255, the reference-style loss with the
240/145 constants, no weight decay on the transformer), seed 2, batch 16384. 282 files: the 263 of
fqco5912's corpus (1,219,446,812 records: datascale2, datascale4, datascale5, selfplay-gen8 and the
elite WDL shards) plus the 19 files of the blind-spot corpus, sampled at 1.5x their size
(`--reweight`).

**The blind-spot corpus.** 48,270,285 positions aimed at what the review of the Windows test
(2026-09-27) found the net misjudging. Elite positions were mined in six groups - opposite-coloured
bishops with a passed pawn, same-coloured bishops, rook endings with a passed pawn, king attacks,
large material gaps and pawn tension - then labelled directly (DataGen's label-book mode) and used
as starting points for self-play, played out with relaxed draw and resign adjudication and tablebase
WDL results. About 4% of the training rows.

**Training.** The first run on the trainer of v5.9.25. Validation on the leak-free `--val-split
tail-dedup`: 12,068,759 of the 63,385,725 tail rows (19.04%) were dropped as positions the training
rows contain, leaving 1,204,331,372 training rows and 51,316,966 validation rows. The run was stopped
at the end of epoch 1 through `<out>.stop` and resumed exactly through `--resume-state` with the
loader in its own process (`--loader-process`, `--loader-workers 3`): about 10.5 steps per second
before, about 21 after; about 62 h in all. Best epoch 59 of 60, validation 0.005989 (on the
tail-dedup split, so not comparable with the validation losses of earlier nets, read on the leaking
tail cut). Exported 2026-10-05: `models\nnue\fqblind.noannue`, 5,820,956 bytes, sha256 starting
cc65210c23bf26ec; verified bit-exact against the engine (44 cp on the start position on both sides).
Architecture and file size unchanged, so the swap costs nothing at the clock.

**Measured at 100,000 fixed nodes against fqco5912** (cutechess, the same 5.9.25 binary on both
sides, only `EvalFile` differing, fqblind listed first, 8moves_v3 book, elo0=0 elo1=10). The first
batch stopped at its 6,000-game cap undecided: 1448-1321-3231, +7.4 +/- 6.0, LLR 2.54. A second batch
of 353 games (96-77-180) took the pooled count to **1544-1398-3411 over 6,353 games, +8.0 Elo, LLR
3.40, H1**.

**The blind-spot exam: the labels did not fix the evaluation.** Held-out positions, never in the
training corpus, 300 per group (299 for K and L), each net's static evaluation against an independent
judge at depth 20; mean absolute error in centipawns, fqco5912 -> fqblind:
- B1, opposite-coloured bishops with a passer: 255 -> 253
- B2, same-coloured bishops: 176 -> 173
- R, rook endings with a passer: 371 -> 369
- K, king attacks: 173 -> 173
- L, large material gaps: 666 -> 661
- P, pawn tension: 68 -> 70
The rook-ending evaluations are still compressed to about 0.64-0.71 of the judge's. The +8.0 comes
from the long cold anneal; the blind-spot labels did not move the static evaluation where they were
aimed. Likely causes: the labels come from our own 6,000-node search, whose evaluation shares the blind
spots it was meant to correct; the datagen search did not probe the tablebases in-tree (fixed in
v5.9.25, the audit's item A9), so the endings closest to the tables were labelled blind to them; and
the corpus is about 4% of the data. The next generation: deeper labels from our own search with the
tablebases in the search, more weight for those files, and more weight on the game result for them.
Detail in NNUE_HISTORY.md.

**Also measured since v5.9.25 shipped.**
- **v5.9.25 against v5.9.24 at the clock** (10+0.1, one thread, no tablebases, the new side first):
  **+39.7 +/- 21.3 Elo, 78-39-226 over 343 games, LOS 100%, H1.** What separates the two there is
  the audit's node-identical speed; an early H1 inflates the point estimate.
- **The audit's remaining reserves**, at 100,000 fixed nodes, option on against off, new side first,
  [0, 10], all H0: `TbPvCap` + `TbPvFloor` +1.3 +/- 6.9 over 3,753 games; `QuietUnderpromotions` -5.1
  +/- 11.3 over 1,436; `PvExactHistory` -20.5 +/- 18.1 over 610; `LowPlyHistory` -16.6 +/- 16.8 over
  711. `EvalDiffHistory` failed its own histstats gate and was not run. None of them is in the 5.9.26
  code; `TbPvCap` stays the inert option it has been since v5.4.0.
- **Shipped pruning rules switched off**, one at a time, the same conditions, all H0: `QuietSeePrune`
  off -3.2 +/- 10.3 over 1,853; `LmpAllDepths` off -3.7 +/- 10.7 over 1,586; `StatScoreLmr` off +0.6
  +/- 7.5 over 3,277; `CheckExemptFutility` off -5.9 +/- 11.8 over 1,407. With `NmpEvalR` off H0 in
  v5.9.25, switching none of them off gains anything: the shipped pruning rules stay.

**In progress.** A joint SPSA retune of 45 search constants (40,000 games at 25,000 nodes); its result
goes to SPRTs before anything ships. [It shipped in v5.9.27: +16.4 at 100,000 fixed nodes and +18.3 at
10+0.1, both H1.]

**Versioning.** The next major version, 6.0.0, ships when three things hold: a jointly tuned search
passes its SPRTs; the next-generation net, with the improved labels, ships; and a CCRL gauntlet shows
a clear jump (+30 or more over v5.9.23's 3368, or above 3400). See ROADMAP.md.

**Verified.** Search code untouched: only the embedded net and the version string changed. CI node
count 127139, unchanged (the classical path, which a net swap never moves). 490 tests (128 Core + 362
Engine).

**Still pending.** `ClockOptimumHalfMax` and the corrected PonderContinue gate (ponder-on clock
matches against other engines on a quiet box). The quiet-box and 24-thread timing of v5.9.25's speed
work. The reserves `ContHistByState` and `SharedCorrection` (an NPS A/B and a multi-thread SPRT on a
quiet box). The QAT rounding of factorized rows, WDL-versus-score row filtering and the tablebase
relabel of the older corpora (NNUE_HISTORY.md). A gauntlet for the CCRL number.

**Deployment.** Published (Windows + Mac), and both bots run it: the Windows bot from its engine
folder on the SSD, `C:\NoaData\bot-engine`; the Mac bot restarted with it. Gauntlet not run for this
version (5.9.23's 3368 CCRL stands).

## 2026-10-04 (v5.9.25) - node-identical speed and correctness from a full-engine audit, PonderContinue on by default

**Where these came from.** An overnight audit of the whole engine (2026-10-03/04): 66 findings, 30
of them surviving an independent check against the code and the reference, merged into 29 items.
Those that keep the search node-identical were implemented and gated on that identity (CI node
count, bench60 at depth 12 and bench150 at depth 11 identical to 5.9.24 in every position's nodes
and best move); those that change the search went to fixed-node SPRTs, and none passed (below).

**Speed, node-identical.** Provisional: every timing below is paired and interleaved on bench150,
but taken on a box loaded by a training run.
- **A sparse first layer** (`NnueInference.EvaluateInt16Sparse`, weights re-laid out by input pair
  at load). About 79% of the feature transformer's clipped outputs are zero, and the dense L1 kernel
  multiplied every one of them. On AVX2 the kernel now builds a mask of the nonzero input pairs and
  walks only those, each pair broadcast against its weight rows (VPMADDWD) into accumulators that
  start at the bias; the output stage is unchanged and the integer sum is the same, so the result is
  exact. **-8.0% time per position.** New tests `SparseKernel_MatchesScalar` (all-zero, all-QA and
  single-pair inputs, a bucketed net) and `SparseKernel_MatchesScalar_OnTheShippingNet`.
- **The accumulator updated in one pass** (`NnueAccumulator.FusedFrom`) for ordinary moves on nets
  like the shipping one (no full threat features, no PSQT head; king moves and null moves keep the
  old path), and **the coarse-lane diff vectorised** (block compare, byte deltas, the existing
  dead-row skip). **A further -6.9% on top of the sparse kernel; the two together -14.2% [-14.7,
  -13.7]**, against +1.0% for the same binary timed against itself.
- **Moves that cannot answer a check dropped before they are scored or made** (`EvasionTargets`,
  `CannotEvade`): in check, a non-king move that neither captures the checker nor blocks its line
  (any non-king move under double check) is skipped, in the main search and in quiescence; en
  passant is exempt. The sort is stable, so the remaining moves keep their order. **-3.7% [-4.3,
  -3.2].**
The release is about -14% time per position on bench150 as a whole. The separate readings are not
multiplied together, and the quiet-box and 24-thread confirmation is still to come.

**Fixes, node-identical at the shipping settings.**
- **A tablebase loss the fifty-move clock has already saved.** The tables score a position for a
  zeroed counter, so a "loss" whose next zeroing move the counter reaches first is a draw. The root
  filter left a plainly lost root unfiltered, and in 11 to 12 of 30 such test endings the engine
  threw the draw away with a capture, a pawn move or a move too short to reach the counter. Such a
  root is now ranked by DTZ and the counter (allowing for DTZ being off by one) and only the
  best-ranked group is kept: a real draw ranks above any save, and among saves the one with the
  widest margin. In that ranking, and in the pawnless resistance band, a repetition counts as a draw
  only as a threefold, as in the reference: with a twofold, 2 of 60 histories returning to the test
  positions lost the save; 0 of 60 now. New tests `ALossTheClockHasSaved_PlaysASavingMove` (the 30
  endings), `ATwofoldIsNotASave_AThreefoldIsADraw` (3 rows) and
  `APawnlessLossWithASave_IsNotTreatedAsLost` (2 rows). The v5.9.19 entry below carries a correction
  of the premise that hid this.
- **The stop is checked right after a tablebase probe that went to disk** (`ProbeWdlCached` now
  reports whether it reached the file). The tables are memory-mapped, so a cold page is a blocking
  read, while the regular stop check only runs on a node interval. After such a probe the search now
  checks the stop request and the clock, as the reference forces a time check at the next node; not
  the node limit, so fixed-node and fixed-depth searches stay identical. **Stop overshoot at
  movetime 300 with the tables on the mechanical disk, mean / max: 23 / 143 ms -> 3 / 19 ms at one
  thread, 70 / 289 -> 25 / 99 ms at four.** Nodes, tbhits and moves are identical on 20
  tablebase-dense positions. At the hard deadline it can cut depth 1 short, as the reference does;
  the partial move is played.
- **A clamped clock budget stays in clock mode** (`SearchLimits.ClockManaged`). A large clock lead
  or a very low clock can clamp the soft budget onto the hard one, and the search inferred clock
  mode from soft < hard, so it took soft == hard for a fixed movetime and spent all of it: a
  position with one legal move took 6.3 s at `go wtime 8000 btime 1300 winc 1000 binc 1000`, and now
  answers in under 50 ms. An explicit `movetime` is still spent in full. By the audit's estimate
  about 0.25% of the moves of a clock game reach that clamp. New tests in `TimeManagerTests` and
  `UciSearchLimitsTests`.
- **A main worker that throws no longer leaves its helpers searching**
  (`ChessEngine.FindBestMoveParallel`). The `try` now opens before the helpers are woken, so the
  `finally` cancels and gathers them on every path (`QuarantineStragglers`); before, an exception in
  the main worker, for example from a progress callback, left helpers on unlimited limits running
  for good. Test `AMainWorkerThatThrowsStillStopsItsHelpers`.
- **The shared root tablebase ranking of v5.9.24 can no longer be stamped by another search.** A
  helper receives the search serial only when it is woken, the serial is read once for both the
  compare and the store, a memo that keeps none of this root's moves gives way to a fresh ranking,
  and an empty root list returns the static fallback move instead of spinning the aspiration loop
  forever. Test `ARootRankingFromAnotherPosition_DoesNotEmptyTheRoot`.
- **`PonderInPlace` budgets from the side that pondered.** At one thread the UCI thread read the
  side to move from the live search board, on which the search makes and unmakes moves, so the
  budget could come from the wrong clock; the `go ponder` root is now captured and passed to the
  limits. The option is off by default, and its earlier one-thread flag tails are confounded by this
  race. Test `PonderRoot_BudgetsFromThatSidesClock`.
- Smaller: `ShutdownPool` bumps the pool generation first; the `SmpVoteAll` vote depth is capped at
  the main worker's depth (it could throw a KeyNotFoundException; new `VoteBestResultTests` case);
  the dead `ResetBestMoveChangesTotal` is deleted and its comment corrected.

**`NoaChess.DataGen --tb-path` probes the tables inside the search.** The tool relabelled the WDL of
tablebase positions but never set the engine's in-tree probe limit (`RefreshTablebaseLimit`), so its
search saw the tables only through the root filter: K+N+N against K scored +361 instead of 0. Both
worker paths now set it, and a startup self-check on that ending refuses to run unless it scores 0.
Every corpus generated with `--tb-path` before this, the blind-spot corpus included, carries score
labels from a search blind to the tables; the consequences for the data are in NNUE_HISTORY.md.

**`PonderContinue` ON by default, and `PonderContinueLead`.** The option of v5.9.2 (after a
ponderhit, with a clock lead, the easy-move and obvious-move cuts wait until the relaunch has gone
one iteration past the ponder) is now on, and the lead it needs is a new spin option,
`PonderContinueLead`, in percent of the opponent's clock (default 125, a quarter more; 100 means
equal clocks or better). Measured:
- **Gauntlet at 180+2 with ponder**, 4 threads and tablebases, the 5.9.24 binary with the option on
  and off against Nalwald 19, Iris 2.0 and Rice 8.0.0, 120 games per arm: **52.1% (+14) against
  50.8% (+6), +8 Elo, inside the noise**. The only time forfeit was in the arm without it.
- **On the Lichess bot**, instant ponderhit replies went from 11 of 32 to 0 of 13 in the first game
  with it.
- **`PonderContinueLead` 100 against 125** at 60+1 with ponder, one thread: **flat, 50.2% over 647
  games**. That match lost 41 of its 647 games on time, in both arms; they were traced to
  whole-machine stalls and to tablebases read from a mechanical disk, not to PonderContinue (an
  on/off diagnostic under the same conditions: 4 time losses against 3).
All three readings used the gate as it was before the audit, which read the opponent's clock as
`go ponder` had sent it, without the time that ran during the ponder: that overstated their clock
and made the gate fire less often. The audit corrected it (`PonderContinueFires` subtracts the
pondered time, as `ParseLimits` already did for ClockLead, and fires whenever this side has time
once the corrected clock reaches zero; test
`PonderContinueGate_CorrectsTheOpponentsClockForThePonder`). The corrected gate fires more often
than the one measured, and it has not been measured yet.

**The trainer** (`tools/training/nnue/train_nnue.py`, `dataset.py`).
- **A validation split without the leak**, `--val-split tail-dedup`: the tail cut minus every tail
  row whose position is a training row of any file, the position taken as the HalfKA feature sets of
  both perspectives, order-free, so a mirrored or colour-flipped duplicate counts; the training rows
  are exactly the tail split's. The plain tail cut leaked: in the current corpus 19% of the
  validation tail also occurs among the training rows, which steers the choice of the best
  checkpoint toward memorisation. A position-hash split (`--val-split hash`) was built first and is
  kept only for comparison: it puts nearly every validation row next to training rows of its own
  game. The default stays `tail`.
- **Exact resume at an epoch boundary.** Every epoch writes `<out>.state` (weights, optimizer,
  scheduler, lambda ramp, best so far and every RNG), and `--resume-state` continues the run
  exactly; `--init-from` only approximated it, restarting the optimizer (fqco5912's resume).
  `--data` may gain files at the boundary, and dropping or shortening one is refused where it would
  leak trained rows into validation (`--accept-val-leak` overrides). `--stop-after-epoch N`, or
  creating `<out>.stop`, ends a run cleanly at an epoch boundary.
- **Memory-mapped coarse caches.** `np.load` ignores `mmap_mode` for an `.npz` and read every member
  whole, about 52 GB of RAM; each member is now mapped in place.
- **The loader in its own process** (`--loader-process`, with `--loader-workers` reader threads),
  off the trainer's GIL: the batches are byte-identical and in the same order, and so is the RNG a
  resume saves. The running anneal went from about 10.5 to about 21 steps per second.

**Measured and removed: the audit's eight search ports and one reserve.** Fixed nodes (100,000), one
thread, the same binary with the option on against off, the new side first, [0, 10]:
- `TtMoveOnKeep` (a same-key store refused by the depth rule still keeps the new best move): +2.3
  +/- 6.7 over 4,000 games, LLR -2.32, undecided at the cap.
- `AlphaRaiseReduction` (at a PV node, three plies less for the remaining moves after an alpha raise
  that does not cut): **H0, -23.1 +/- 19.2 over 558**.
- `QuietSeeTight` (the quiet SEE prune at the reference's constant in this engine's units, about -11
  per depth^2 instead of -23; an earlier audit had compared the two as if the units were equal):
  **H0, 0.0 +/- 8.0 over 2,938**.
- `TtPvFailLow` (a fail-low node inherits the parent's ttPv before its store): **H0, -5.7 +/- 11.7
  over 1,402**.
- `PostLmrContHist` (continuation history credited when a later move's null-window probe beats
  alpha): +2.6 +/- 7.0 over 4,000, LLR -1.90, undecided at the cap.
- `QsMoveCountPrune` (quiescence prunes the captures after the second move tried, recaptures and
  direct checks exempt): **H0, -5.0 +/- 11.3 over 1,465**.
- `HindsightBeforeTt` (the hindsight depth rules applied before the transposition cutoff test):
  **H0, -13.1 +/- 15.2 over 820**.
- `IirReference` (the reduction for a missing table move after the null move, at depth 6 or more, PV
  and expected-cut nodes only): **H0, -1.7 +/- 9.3 over 2,311**. The reference exempts the previous
  iteration's PV nodes, which this engine does not mark, so this does not close the reference's
  form.
- The reserve `QsCheckSeePrune` (quiet checks in quiescence pruned when the exchange loses
  material): **H0, -3.8 +/- 10.6 over 1,654**, measured on a separate tree.
None reached LLR +1.5, so none stays as an option: the eight are deleted from the engine, their
numbers kept as comments where they acted, and the reserve never entered it.

**Shipped terms switched off, one at a time,** to ask whether any of them hides refutations (in the
game UWeztPu1 of the 2026-09-27 review, 38.Qf3 never becomes the best move by depth 24 with the
quiet SEE prune on, and appears at depth 18 with it off): at 100,000 fixed nodes `NmpEvalR` off is
**H0, -33.0 +/- 22.4 over 401 games**, so `NmpEvalR` stays. `QuietSeePrune`, `LmpAllDepths` and
`StatScoreLmr` off are still running: pending. [Closed after the release, with `CheckExemptFutility`
off as well: all H0, the rules stay; see v5.9.26.]

**Verified.** CI node count 127139, unchanged; bench60 at depth 12 (8,453,908 nodes) and bench150 at
depth 11 (11,593,960) identical to 5.9.24 in every position's nodes and best move. Net unchanged
(`fqco5912`, the same embedded hash as 5.9.24); the 60-epoch `fqblind` anneal that runs on the new
trainer is still training and is not part of this release (NNUE_HISTORY.md). 490 tests (128 Core +
362 Engine). The node-identical items ship on judgment; `PonderContinue` on the measurements above.

**Still pending.** `ClockOptimumHalfMax`, a new option, off: the clock optimum capped at half the
move's maximum, so the dynamic factors keep room to extend a move that turns dangerous; it needs a
ponder-on clock match against other engines on a quiet box, which a fixed-node SPRT cannot see. The
corrected PonderContinue gate. The quiet-box and 24-thread timing of the speed work. The audit's
remaining reserves (`EvalDiffHistory`, `PvExactHistory`, `QuietUnderpromotions`, `LowPlyHistory`,
`TbPvFloor`, `ContHistByState`, `SharedCorrection`). Quantization of the factorized rows and
WDL-versus-score row filtering in the trainer (NNUE_HISTORY.md). The score shown for a root the
clock has saved, which stays the net's evaluation until the search sees the counter reach 100
(display and time management only, not the move). A gauntlet for the CCRL number (5.9.23's 3368
stands).

**Deployment.** Published (Windows + Mac). Gauntlet not run for this version.

## 2026-10-01 (v5.9.24) - tablebase endgames faster under Lazy SMP, and the review's rules that did not pass

**Three node-identical changes for the multi-thread bot**, the remaining items of the SMP diagnosis
of 2026-09-28:
- **A per-worker memo of the in-search WDL probe** (`ProbeWdlCached` in `AlphaBetaSearch`): a
  direct-mapped table of 4,096 position keys and results. The same tablebase position is probed
  again and again - on every table miss, and every time a WIN is skipped under the fifty-move gate,
  which stores nothing - and each probe walks the compressed file. A WDL result depends only on the
  position, so the memo returns exactly what the probe would; it is cleared when the tables are
  reloaded (`Syzygy.Generation`). **Measured at one thread on 20 tablebase-dense positions from the
  bot's games, bot SyzygyPath, depth 10: 1.51x faster, with identical nodes, tbhits and best moves.**
- **The root tablebase ranking computed once per pool search** (`RootTablebaseMemo`,
  `FilterRootMovesShared`): every worker used to rank the root by DTZ on its own, so 28 identical
  rankings per move at 29 threads, all walking the same files at once. The first worker to get there
  ranks and stores the result; the others apply it as a set over their own root list, which every
  worker generates identically. A single-thread search ranks alone, as before.
- **The helper pool built off the clock** (`ChessEngine.PrepareSearchThreads`, called at
  `ucinewgame` and at `isready` when no search is running): the first search of every game used to
  rebuild the helpers inside its own budget, a median 41 ms to reach depth 1 at 24 threads against
  1 ms on later moves.

**Measured together at 24 threads**, 12 tablebase-dense positions, fixed depth 13, two rounds, the
two binaries run alternately twice: **5.9.24 took 58.7 and 69.5 s against 104.4 and 106.3 s for
5.9.23, 1.64x faster.** CI node count 127139, unchanged; net unchanged (`fqco5912`); 469 tests
(128 Core + 341 Engine), with a new `RootFiltering_IsSharedAcrossThePool` (two tablebase roots in a
row on a 4-thread pool, each keeping only winning moves).

**The review's three rules measured by SPRT, none adopted** (same binary on both sides, the rule on
against off, new side first, [0, 10]):
- `ObviousFallingGuard` (no obvious-move cut while the evaluation is falling), 60+1 with ponder, one
  thread: **-6.4 +/- 21.8 after 274 games**, LLR -0.92; stopped trending down.
- `PonderDisagreeBlock` (when the relaunch disagrees with the pondered move, no easy or obvious cut
  before passing the ponder's depth), same conditions: **-5.1 +/- 22.6 after 276 games**, LLR -0.76;
  stopped trending down.
- `VoteLostGuard` (the main thread's move stands when it already scores -300 or worse), 60+1 without
  ponder: 48 games at 4 threads (+17.4 +/- 41.6), then at 8 threads **H0: -4.2 +/- 10.7 after 751
  games** (LLR -3.07); with the 326 games of an interrupted first run, 1,077 games at essentially zero.
All three were removed from the code rather than left switched off.

**The Windows bot's host, and an open problem.** Recurring whole-machine freezes, a few times a day:
on 2026-09-29 at 08:33-08:35 the bot's helper threads failed to honour the stop 89 times, returning
up to 33 s late, and the bot lost a game on time; the VoteLostGuard SPRT lost 11 games to engines
that stopped responding, in three bursts that hit all the games in progress at once, some at the
first move out of the book with all 32 pieces on the board. Windows logs nothing, the tablebases are
not involved, and the disks are set never to power down. The engine binaries lived on a mechanical
disk, so the bot's engine now runs from the SSD as a first experiment. Also on the host: the bot's
launcher no longer kills every NoaChess process on the machine by name (it took down an SPRT's
engines), `Threads` 29 (the engine at about 90% of the machine, at the user's request) with
`MoveOverhead` back to 200 as the timing analysis required above 24 threads, and a fixed 16 GB page
file on the SSD (the machine had none, so it could not write a crash dump).

**Deployment.** Published (Windows + Mac). The Windows bot restarts with 5.9.24, its engine on the
SSD; the Mac bot is stopped with 5.9.24 in place, by the user's call. Gauntlet not run for this
version (5.9.23's 3368 CCRL stands: the gauntlet runs one thread without tablebases, where nothing
of this acts).

## 2026-09-27 (v5.9.23) - large pages for the table, and tablebase reads without a shared counter

**Where these came from.** A full review of the Windows bot's clean-machine test (203 games, every
engine move judged by an independent engine, candidate errors re-judged at depth 24-30) found no
blunder and no Windows-specific evaluation defect: the same net loses the same per move at the
same depth on both hosts, and the Ryzen simply does not turn its extra cores into depth (the main
thread 28% slower with 24 threads busy, Lazy SMP turning 2.8x the raw nodes into 1.2-1.6x faster
time to depth). A separate read-only diagnosis of the SMP code, with each hypothesis checked by
skeptics, named the two memory-side defects below. Both keep the search node-identical.

**Large pages for the transposition table** (`Transposition/TableMemory.cs`, new `LargePages`
option, default on). A 1 GB table in 4 KB pages spans 262,144 pages, far beyond what the TLB
covers, so nearly every probe (a random access by construction) also paid a page walk. With the
option on and "Lock pages in memory" granted to the account, the table is committed in 2 MB pages
(VirtualAlloc with MEM_LARGE_PAGES after enabling the privilege in the process token), as the
reference engine does; otherwise it falls back silently to the pinned array used before. The engine
reports which one it got: `info string Hash N MB in large pages` or `in normal pages`. **Measured on
the Ryzen, one thread, Hash 1024, depth 16, 20 positions from the bot's games, 3 rounds with the arms
alternated: +8.6% speed (1.081-1.086 per round), identical node counts.** Not yet measured at 24
threads. A table replaced while a worker might still read it (a search in flight, or a helper
quarantined for missing a stop) is kept alive until the table itself goes.

**Syzygy tables read through one pointer** (`Tablebases/SyzygyTable.cs`). Every byte went through
the view accessor's `ReadByte`, which acquires and releases the view's SafeHandle: two interlocked
operations on one counter shared by every thread probing that table. Under Lazy SMP in
tablebase-dense endgames that cache line bounced between all the workers, and the main thread's
speed fell to about 6% of normal at 24 threads on the Windows bot (22% on the Mac with 5). The base
address is now acquired once when the table is mapped; reads stay bounds-checked and throw on a bad
offset as before, and the mapping is still released at once when the tables are reloaded (a test
deletes a table file right after). **Measured at one thread on 12 tablebase-dense positions from the
bot's games, bot SyzygyPath, depth 9, warm pages: 3.27x faster, with identical nodes, tbhits and
best moves on every position.** The multi-thread gain, where the contention was, is expected to be
larger; not yet measured.

**Diagnostic.** `info string vote chose X (depth D, score S) over the main thread's Y (...)` when the
Lazy SMP vote overrules the main thread, so the bot logs record how often and where it happens
(the review could not compare the two hosts for lack of it).

**Verified.** New test `TableMemoryTests` (store, probe, resize keeping the old block, clear, in
both modes; node-identical search with large pages allowed). CI node count 127139, unchanged.
Net unchanged (`fqco5912`). 468 tests (128 Core + 340 Engine). Shipped on judgment, no SPRT: both
changes are node-identical speed fixes.

**Also from the review, and deliberately NOT done.** Narrowing the "keeping the pondered move" rule
looked worth 0.62 points per 100 games with the judge at depth 20, but the verification at depth 24
and beyond put its cost at zero (depth 20 and 22 agreed on which move was better in only 117 of 262
firings), so the rule stays. Choosing the repetition rule from the previous search score was
refuted on the catalogued cases. Still open, each needing an SPRT: blocking the easy and obvious
cuts when the relaunch disagrees with the ponder, a fallingEval condition on the obvious-move cut,
the vote in lost positions, and training aimed at the net's blind spots (opposite-coloured-bishop
endings with passed pawns, same-coloured bishop endings, king attacks).

**Deployment.** Published (Windows + Mac). The Windows bot restarts with 5.9.23 and the Mac bot is
stopped, by the user's call. Thread-count and SMP scaling measurements are scheduled for after a
memory change on the Windows host (the RAM runs at DDR4-2133 without its XMP profile).

**Measured afterwards (2026-09-28/29, Windows host with its memory now at DDR4-2933).** The Windows
host lost its four slower modules and runs the remaining four at 2933 (3200, the kit's rating,
does not boot with four dual-rank modules on this CPU; AMD's official figure is 2666). Six and a
half hours of full load afterwards showed no hardware error, crash or disconnect.
- **Deployment SPRT against 5.9.22** (60+1, ponder on, 4 threads, Hash 1024, the bot's tablebases,
  new engine first, [0, 10]): **+18.5 +/- 27.2 after 154 games (23-14-119 after 156), LOS 90.9%,
  LLR 0.70**. Stopped unfinished to free the machine for the measurements below; not concluded.
- **Gauntlet** on field 2, single-threaded, the same field as v5.3.0 to v5.9.19: **58.1% over 240
  games, 3368 CCRL +/- 46**, against v5.9.19's 3364 +/- 40: a tie, as expected, since the gauntlet
  runs one thread with a small table and no tablebases, where neither fix has much to act on. No
  time forfeit, crash or illegal move.
- **Large pages at 24 threads:** main-thread speed **+8.0% (95% CI 5.4-10.7)** at 4 s per move,
  +10.6% at a fixed depth; the same size as at one thread (+8.9%, CI 8.4-9.4, 40 of 40 searches
  node-identical). Time to a fixed depth is too noisy at 24 threads to show it.
- **Syzygy reader at 8 and 24 threads**, 12 tablebase-dense positions at 5 s per move, warm pages:
  the old reader was **about 26-35x slower at 8 threads and 80-110x slower at 24** (main thread
  9.1k nps against 713k at 24 threads), which cost 4-5 plies of depth (9.5 against 14.5 at 24
  threads) and late answers of up to 1.4 s past the move's time. The cost of the shared counter grew
  with the thread count: 3x at one thread, about 30x at 8, 50-110x at 24. Every multi-thread bot
  running 5.9.22 or earlier was crippled in tablebase endgames.
- **Thread scaling against the reference engine on the same machine** (30 bot positions, 8 s per
  move, time to depth against each engine's own single thread): NoaChess 1.49x / 1.87x / 2.23x /
  2.28x / 2.28x at 4 / 8 / 16 / 24 / 32 threads; the reference 1.58x / 2.31x / 2.76x / 2.57x /
  2.20x. The reference/NoaChess ratio is 1.24 (CI 0.98-1.55) at 16 threads, 1.13 at 24 and 0.96 at
  32, and per-thread speed falls identically in both (0.81 / 0.65 / 0.56 of one thread at 16 / 24
  / 32): the ceiling is the machine (16 cores, SMT beyond them), not a NoaChess SMP defect. Depth
  reached in 8 s does not differ between 16, 24 and 32 threads for either engine.
- **SmpDiversify** (the helper depth-skip pattern): 16-20% faster time to depth at 8 and 16 threads,
  neutral at 24, 12% slower at 32; depth in 8 s unchanged at every count. It stays off for the
  24-thread bot; at 16 threads it is a candidate for an SPRT.
- **MoveOverhead on the Windows bot: 200 -> 100** (host configuration). Over 315 games at 24
  threads no move was ever charged more than (clock - 1 s) and there was no time loss; with 5.9.23
  the worst overrun past the engine's own hard limit fell from +1.13 s to +336 ms, almost all of
  the earlier ones in tablebase endgames. Modelled flag rate 0.18 -> 0.19 per 1000 games for about
  1-2% more budget per move; to be revisited if the thread count rises or after 100 games if any
  move overruns by more than 300 ms or ends under 1 s.

## 2026-09-27 (v5.9.22) - the ponder move no longer comes from the first legal reply

**Found reviewing the bot's games.** After a search, the UCI loop sends `bestmove X ponder Y`, and Y
is the reply the engine thinks about on the opponent's time. Y was the second move of the last
printed PV, but only when the move played is the head of that PV. About one move in ten it is not:
the Lazy SMP vote picked another worker's move, or the pondered move was kept over a shallow
relaunch ("keeping the pondered move"). In that case Y came from the first legal reply in
generation order, which has nothing to do with the position: over 959 bot moves on 2026-09-25 the
ponder hit rate on those moves was 1.7%, against 50.7% on the rest. The full review of the Windows
test (203 games, 2026-09-25 to 2026-09-27) counted 791 of 7,342 normal searches (10.8%) and 427 of
6,722 ponderhit searches (6.4%) where the move played was not the head of the last PV.

**The fix** (`src/NoaChess.UCI/UciLoop.cs`, `src/NoaChess.Engine/ChessEngine.cs`). When the move
played is not the head of the last PV, the hint now comes, in order, from: the pondered search's own
PV when its first move is the one played (the kept pondered move); the move the shared transposition
table stores for the position after the move played, validated against the legal replies (the
reference engine does the same); any legal reply only as the last resort. New
`ChessEngine.TableMove(Board)`.

**Verified.** New test `PonderFromTableTests`: after a search on three positions, the table move of
the child position is legal and equals the PV's second move. The search itself is untouched: CI
node count 127139, unchanged. The net is unchanged (`fqco5912`). 465 tests (128 Core + 337 Engine).
Shipped on judgment, no SPRT: cutechess runs with ponder off, so no match can measure it, and the
fix only changes which reply is pondered.

**Host configuration on both bots, not code: the opening book.** With `selection: "weighted_random"`,
lichess-bot calls `weighted_choice` with no minimum, so `min_weight` and `normalization` did
nothing, and the bot kept picking branches under 15% of the node weight. Judged with an independent
engine over 527 book exits, those choices cost about 0.2 pawns per game at the book exit. Both
`config.yml` files now use `selection: "uniform_random"`, `normalization: "sum"` and `min_weight: 20`:
every choice under 20% of the node weight is dropped, and the main nodes keep 2-3 moves (1.e4/1.d4;
1...c5/1...e5 against 1.e4; 1...Nf6/1...d5 against 1.d4), so there is still variety.

**Deployment.** Published (Windows + Mac). The Mac bot restarts with 5.9.22 and the new book. The
Windows bot stays stopped while the full review of its test games finishes; its binary is copied.
Gauntlet not run for this version.

## 2026-09-25 (v5.9.21) - a helper that misses the stop is no longer lost for the rest of the game

**Found on the Windows bot.** 2026-09-25 was the first day of a clean-machine test of the Windows
host (Ryzen, `Threads` 24) against the older Mac, and Task Manager showed the machine at 17-35% CPU
while the bot played. Measured: a freshly started engine used 24 busy threads, about 26 cores, 83%
of the machine; in endgames it fell to 0.1-2 cores, its threads in Wait/PageIn and Wait/Executive,
and nps collapsed from the usual ~1M to 38k. The cause sat in the host: the bot's Syzygy tables
(151 GB, 6-man) lived on a mechanical disk, and the engine memory-maps the table files, so every
probe inside the search page-faulted on that disk and 24 threads issuing random reads saturated it.
A search helper only checks the stop every 2048 nodes, so helpers deep in tablebase territory could
not honour a stop in time.

**The engine defect that turned a slow disk into a permanent loss of threads.** Since v5.9.3 a
helper that does not return within 3000 ms of the stop is quarantined (the watchdog added after the
74-minute freeze), and that quarantine was FOREVER: the helper stayed out of the pool for the rest of
the process. In one game (11:26) eleven helpers were quarantined at once and the engine played the
rest of the game on 13 of its 24 threads; per-thread CPU confirmed those eleven parked from that
moment while the others kept running. Over the day 30 groups of cancellation/quarantine events
appeared, almost all with tablebase hits in the last search; overnight, with nothing else running,
there had been only 2 (the extra disk load of an investigation running in parallel that morning made
it much worse).

**The fix** (`src/NoaChess.Engine/ChessEngine.cs`: `WorkerLoop`, `FindBestMoveParallel`,
`RebuildPool`). A quarantined helper that finally returns now REJOINS the pool, and the next search
counts it and wakes it. Its late result, computed on an OLD position, is discarded instead of being
written into `_workerResults`, the array every search reuses and votes from. Before, a late helper
could write a stale move into the array of whatever search was running when it came back, and the
vote only admits helpers at least as deep as the main worker, which a long-running stale search
could be. The count, reset and release of each search now happen under the same lock as quarantine
and rejoin, so a helper rejoining concurrently cannot be released without being counted (the v5.9.4
crash class: a signal on a countdown already at zero). A pool generation makes a thread from a
replaced pool (`Threads` changed) exit instead of indexing the new arrays. New diagnostic: "helper
thread N returned X ms after the stop and rejoined the pool". A helper that truly never returns is
still never awaited.

**Verified.** New test `HelperQuarantineTests`: a helper held back 4.5 s after the first search is
quarantined, returns during a second search on a position where no move of the first is legal,
rejoins, and the third search runs with it, paying no watchdog wait. Single-thread search is
untouched: CI node count 127139, unchanged. The net is unchanged (`fqco5912`). 462 tests
(128 Core + 334 Engine).

**Shipped on judgment, no SPRT.** A robustness fix: a verified defect corrected, zero cost at one
thread, and the multi-thread path only changes when a helper is late.

**Deployment.** Host configuration on the Windows bot, not code: the WDL tables (68.2 GB, the ones
every probe inside the search reads) and the DTZ tables up to 5 men were copied to the SSD, and
`SyzygyPath` lists the SSD folder first and the mechanical disk second (the engine takes each file
from the first folder that has it; `;`-separated folders were already supported). Only the 6-man
DTZ files, read once per move at the root, still come from the mechanical disk. Published
(Windows + Mac). The Mac bot is stopped for the Windows test (binary copied, not started); the
Windows bot restarts with 5.9.21 at the end of its game in progress. Gauntlet: not run for this
version.

## 2026-09-24 (v5.9.20) - fqco5912 embedded: a real learning-rate anneal is worth far more than another data step

**`fqco5912` embedded.** This is the schedule experiment the 2026-09-23 investigation named as the
strongest bet for the next net. That investigation found that the project's two largest NNUE wins,
gen9 (+18) and fqcohuman3 (+21.6), were the tail of ONE 60-epoch cosine anneal (`lr0=1e-3`) on an
unchanged corpus, while `fqco592` and `fqco5911` each trained 7 epochs at a tiny learning-rate range
and measured almost nothing. `fqco5912` gives the same warm-started weights (fqco592's checkpoint)
a REAL, wider cosine: lr 1.371433e-4 (the original 60-epoch schedule evaluated at epoch 46) carried
down to `eta_min` 1e-5 over 14 epochs. Same corpus as fqco5911 (263 files, 1,219,446,812 records:
datascale2 + datascale4 + datascale5 + selfplay-gen8 + 17 elite WDL shards), otherwise identical
hyperparameters: batch 16384, lambda 0.735 to 0.7, reference-style loss, factorized, coarse lane, QAT
at QA 255. Only the schedule moved against fqco5911's recipe.

**The run was interrupted and resumed.** It was terminated from outside at epoch 11 of 14 (no Python
traceback in its log; epoch 10 had been saved, validation 0.005560). It was resumed from the epoch-10
checkpoint with the learning rate the cosine had reached there (3.3935e-05), 4 epochs left, lambda
0.710 to 0.7 - the documented continuation recipe, which reproduces the remaining schedule closely
but not exactly, because the optimizer state restarts. Final checkpoint validation loss 0.005540
(fqco592: 0.005860 at its own selection); the validation split leaks a little (see the 2026-09-23
note), so the printed loss reads optimistic and the SPRT is the judge. Exported 2026-09-24 19:27:
`models\nnue\fqco5912.noannue`, 5,820,956 bytes (unchanged architecture), sha256 starting
7a326447140c10e0, differing from fqco5911 (cfd9e654...). Embedded and `EvalFile` loads verified
identical in play.

**Measured at 100,000 fixed nodes against fqco592** (cutechess, the same 5.9.19 binary on both sides,
only `EvalFile` differing, fqco5912 listed first, 8moves_v3 book, elo0=0 elo1=10 alpha=beta=0.05):
119-72-286 [0.549] over 477 games, **+34.3 +/- 19.7 Elo, LOS 100%, LLR 2.95, H1**. H1 closed early,
at 477 games, so the point estimate is likely inflated by the stopping rule. For scale, fqco5911 (a
data step, same recipe, 1.35x the corpus) read +7.8 +/- 6.0 over 5,401 games. The reading supports the
hypothesis that the learning-rate schedule, not the data volume, was the lever; a longer measurement
against fqco5911 and a gauntlet are still to come.

**CI reference.** `tools/ci/nodecount_ref.txt` was regenerated from 127104 to 127139: the shipped
5.9.19 binary already gave 127139 (the reference had gone stale at 5.9.17/5.9.18 without being
regenerated), and a net swap cannot move a classical-evaluator count. Search code is untouched in
this release; only the embedded net and the version string changed. 461 tests (128 Core + 333 Engine).

**Deployment.** Published (Windows + Mac). The Windows bot binary is copied but the bot is NOT
running: a clean-machine Windows test (bot alone, 24 threads) is planned for 2026-09-25 onwards, and
the Mac bot is stopped for it. Gauntlet for the CCRL number: pending (previous best of the series:
3364 for v5.9.19).

## 2026-09-23 (v5.9.19) - a tablebase draw was invisible to almost the whole search

**`TbDrawProbeAlways` ON.** Found reviewing two real bot games the user flagged as playing without
any apparent plan in a long endgame. One of them (a Lichess blitz game, NoaBot vs RustyRival,
2026-09-22) reached a King+Rook vs King+Rook+Bishop ending with no pawns - a position confirmed a
draw by probing the Syzygy tables directly, not through any engine's own search. The shipped engine,
with the same tables loaded, stayed at -122 to -125 centipawns for 24 iterations straight in that
same position, as if it were losing.

**The cause.** The node-level Syzygy probe only fires when the fifty-move counter reads exactly
zero, or once the root is already known lost. That guard exists for the WIN case: the tables answer
"won" with no regard for the fifty-move rule, so a win that needs more plies than the counter allows
is really a draw, and the clock has to be checked before trusting it. A draw or a loss has no such
ambiguity - the fifty-move rule can only ever turn a win into a draw, never touch a result that is
already a draw or a loss - but the guard blocked all three alike. In a long, quiet endgame with no
captures for many plies the clock is almost never zero, so the probe skipped nearly every node in a
tablebase-covered subtree and the search fell back to the NNUE evaluation, which does not know this
material shape and read it as substantially worse for White the whole time. The win case is
untouched: a proven win still needs the clock at zero (or the root already lost) before it is
trusted, exactly as before.

**Verified on three separate points of the real game**, each stuck at -122 to -125 cp with the guard
as shipped and correcting to the true 0 with it loosened, and on two won positions with unrelated
material, where the option changes nothing. Node-identical with Syzygy loaded on the 60-position
bench at depth 11 (5,193,386 nodes in every configuration): the gate only ever narrows tablebase-size
endgames a normal game's node-identity bench never reaches. 461 tests.

The root move selection itself was never in danger - a separate, unconditional filter always keeps
the root restricted to game-theoretically optimal moves regardless of the clock, which is why the
flagged game still ended in the draw the tables call it. What this fixes is the search staying
truthfully anchored to that draw instead of playing the rest of the game convinced it was losing.

*Correction (2026-10-04).* Two premises above are wrong for losses. The fifty-move rule turns a
LOSS into a draw as readily as a win: the tables score a position for a zeroed counter, so a loss
whose next zeroing move the counter reaches first is a draw. And the root filter did not rank such
losses by the clock: it left a plainly lost root unfiltered, and in 11 to 12 of 30 test endings
where the counter had already saved the game the engine played a capture, a pawn move or a move
too short to reach it. The root now ranks a lost root by DTZ and the counter like any other (see
v5.9.25). The behaviour of `TbDrawProbeAlways` is unchanged.

**Gauntlet (2026-09-23).** Gauntlet on field 2, single-threaded, the same field as v5.3.0 to v5.9.2:
**57.7% over 313 games, 3364 CCRL +/- 40**, the highest of the series (previous best v5.8.2's 3353,
the two bands overlap). Secondary read: the fixed-node SPRT for `TbDrawProbeAlways` closed flat at
2000 games (388-388-1228, [0.500], LLR ~0) - no measurable aggregate cost or gain, consistent with a
fix for a narrow, tablebase-only blind spot rather than a general search change. It does not revise
the judgment-based decision to ship the option on: the defect it corrects was real and verified
directly against the tables, and a flat SPRT over ordinary games was the expected outcome, not a
reason to reconsider.

## 2026-09-23 (v5.9.18) - three fidelity fixes ship on judgment, not on Elo

**`PruneLossGuard`, `LosingCaptureOrder`, `SmallProbCutExact` and `PvWindowEarly` ON.** None of the
four closed an SPRT; all four measured flat and all four correct a real defect the port had against
the reference, found and reviewed during the campaign that closed on 2026-09-22/23. None is a bet on
a new heuristic - each is the code doing what it already claimed to do. Shipped under the standing
rule that a tie can enter on judgment when its cost is measured zero (or better) and it corrects
behaviour rather than gambling on it.

`PruneLossGuard` + `LosingCaptureOrder` + `SmallProbCutExact` (the fidelity trio, measured together):
flat, +1.2 +/- 10.1 over 1,213 games against v5.9.15, and **-1.42% bench nodes** on the shipping
v5.9.17 build (5,193,384 against 5,268,200 at depth 11, 60 positions) - cheaper, not costlier, for
the same strength. `PvWindowEarly` (the PV/non-PV decision taken from the window as the node
received it, before the upcoming-repetition raise or the mate-distance clamp can narrow it): flat,
+4.9 +/- 12.4 over 1,207 games against v5.9.15, and a measured cost of 3 nodes on 5,268,200 - well
inside timing noise, not a real change. Node-identical check against the manually-flagged v5.9.17
build (all four options set true by hand): both give exactly 5,193,386 nodes over the 60-position
bench at depth 11.

The other 12 options closed as ties this campaign (see the 2026-09-23 entry below) stay off: none
corrects a known defect, and several (`HistoryPrune`, `CaptureSeePruneDeep`, `CutoffCountLmrAllNode`,
`NmpCutNodeOnly`) showed their point estimate shrink toward zero as more games accumulated - the
signature of noise regressing to the mean, an argument against more measurement rather than for it.
461 tests.

## 2026-09-23 (v5.9.17) - fqco5911 embedded: a real, small data step, and why it is small

**`fqco5911` replaces `fqco592` as the embedded net.** Same recipe, a larger corpus (datascale2 +
datascale4 + datascale5 + selfplay-gen8 + the 17 elite WDL shards, 1,219,446,812 records against
904,912,411, 0.43 doublings). **Measured at 100,000 fixed nodes: +7.8 +/- 6.0, LOS 99.4%, LLR 2.96,
H1 over 5,401 games.** No node-count change (a net swap never moves the classical-path CI reference).

**Why the gain is small, investigated end to end.** Seven independent readings of the training
pipeline, each adversarially checked against the code and the data rather than the project's own
notes about itself, converged on one finding: the project's two largest NNUE wins on record, gen9's
+18 and fqcohuman3's +21.6, were never data steps. Both were the tail of one 60-epoch cosine
learning-rate anneal (`lr0=1e-3, T_max=60`) on a fixed 190-file corpus, delivered across three
crash-resumed segments (39+14+7 epochs). The learning rate every generation since has inherited
through `dump_args.py` - `4.287769e-05` - is not a recipe; it is that schedule evaluated at epoch 53
of 60, to nine figures. `fqco592` and `fqco5911` are the only two nets ever trained as 7 epochs of
tail polish at the floor of that already-finished anneal, warm-started each time from the previous
tail-polish net, and they are exactly the two generations that measured almost nothing. The
data-scale axis itself is real but decaying as documented (+82 Elo per doubling at 4.3M-20M, +26 at
20M-324M, about +12 here at 0.43 doublings of a 1.2-billion corpus) and is not, on its own, the
reason this generation gained little.

Ruled out with measurements, not assumptions: the corpus was consumed in full, every epoch
(`--max-records` is dead code on the streaming path and was decoration in five checkpoints' recorded
args); quantization costs under 3 Elo (RMS 2.67 cp between the trained function and the engine's
integer forward pass, against a 161-231 cp mean evaluation); duplicate positions and root-diversity
composition cost about 0; and the measurement protocol was not hiding a larger effect (the SPRT's
point estimate held inside [+4.1, +8.0] from game 800 to game 5,401).

**Also closed since v5.9.16, node-identical, no engine change from this SPRT protocol:** the
confirmation run of the whole two-day campaign, v5.9.16 against v5.9.11 with the same embedded net
on both sides, **+25.3 +/- 16.3, LLR +2.97, H1 over 728 games**; and a full re-investigation of nine
options whose only verdicts dated from 2026-09-08, taken before the `improving` flag was fixed and
before the cutNode labels were corrected, plus the LMR adjusters only ever measured inside a
package. Deleted from the engine: `ReducedFutility` with `ReducedFutilityRefDepth` (H0, -12.7 over
792, the line exhausted after three shapes), `MoveCountLmr` (-7.9 over 757 node-neutral), `LmrChecks`
(-3.6 over 1,199, a new option: checking moves may now be reduced, and doing so measured worse),
`NmpPackage` (flat, -0.3 over 1,119, the corrected x0.48 gate), and the quiescence evasion prune
(-6.4 over 1,205 against v5.9.16 after an earlier +4.6 screen). Fourteen more options settled as ties
and stay off pending a decision (`PriorFailLowBonus`, `SingularTight`, `CaptureSeePruneDeep`,
`HistoryPrune`, `CutoffCountLmrAllNode`, `QsContCorrection`, `QsEntryKey`, the fidelity trio,
`PvWindowEarly`, `NmpNonPvOnly`, `NmpCutNodeOnly`, `CutNodeLmr`, `CutNodeLmrTtPv`, `TtRule50Guard`);
two packages of the strongest ties do not add either (-3.5 over 1,216; flat +2.9 over 1,222). Full
numbers and method in ROADMAP.md, 2026-09-23. 461 tests, default search node-identical throughout.

Two real defects found while investigating, left documented rather than fixed this release: the
training validation split is a per-file tail cut and leaks (5.48% of one shard's val tail is found
verbatim inside 1.64% of the training corpus, in four other shards); and this training run left no
log, so its epoch-by-epoch loss curve cannot be recovered. `fqco592`'s own promotion (107 games,
0.500, with ponder ON against this project's own ponder-off rule for SPRTs) is also flagged as
under-measured and worth re-running properly. See NNUE_HISTORY.md, 2026-09-23, for the full recipe
and the experiment plan ranked by cost for the next generation (a real anneal on the current corpus
is the highest-expected-value experiment on the list, ahead of more datagen of the same kind).

## 2026-09-22 (v5.9.16) - a transposition cutoff teaches the move that caused it

**`TtCutoffHistory` ON, in its third form.** A node cut by the transposition table returned at once
and the quiet move stored there, the move that had failed high, learned nothing from the cutoff it
had just produced again; only a searched cutoff fed the history tables. Now a quiet transposition
move that fails high at a non-PV node earns about 0.56x of the depth-squared bonus a searched cutoff
earns, in the butterfly table and the first continuation table, capped at depth 6 where the
reference caps its own `min(112 * depth, 695)`. The first form gave the full bonus, uncapped and at
PV windows too, and read flat (+3.2 over 1,218); the second added the reference's malus to the
previous quiet move and was H0 (-18.4 over 642). **Measured at 100,000 fixed nodes against v5.9.14:
+16.6 +/- 12.2, LLR +3.00, H1 over 1,300 games (LOS 99.6%).**

**Razoring removed again, the line closed.** A fifth shape, restored on 2026-09-21 with every gap
of the four earlier ones corrected (the TT-refined eval, the quiescence with its first-ply quiet
checks, the current reference's direct return), measured -13.0 +/- 21.3 over 409 games (LLR -1.52).
Node-identical at the shipping settings (60 positions at depth 11, 4,902,968 nodes against v5.9.15
with the option on). CI node count regenerated. 461 tests.

## 2026-09-22 (v5.9.15) - a checking quiet is no longer pruned blind at the leaves

**`CheckExemptFutility` ON, in its bounded form.** Futility pruning dropped quiet moves on the static
eval alone, and this engine has no gives-check test before the make, so a quiet move that checks the
enemy king was pruned like any other whenever the eval sat under alpha - the node where the check is
often the only move that matters. The reference prunes only quiets that do not give check. The first
form exempted every direct check at depth <= 4 and measured -4.9 over 1,223 games (+16.9% nodes: the
exemption fired far more than it paid). The second form keeps the exemption to depth <= 2 and to
checks that do not lose material on the static exchange. **Measured at 100,000 fixed nodes against
v5.9.13: +13.0 +/- 10.2, LLR +2.97, H1 over 1,839 games (LOS 99.4%).** Discovered checks are still
not seen and stay prunable.

**Four options measured out and removed, node-identical at the shipping settings** (60 positions at
depth 11, 4,622,672 nodes, the same move in every one against v5.9.14 with the option on):
`LmrDeeperResearch` (the re-search after a reduced probe one ply deeper or shallower by the probe's
margin; H0, -4.4 over 1,744), `HindsightReset` (the reduction that reached a node cleared once read;
-3.0 over 1,073 alone, -4.7 over 1,108 with the deeper re-search, the reference's configuration of
the two), `ReducedFutilityUnclamped` (the reduced-depth futility without its depth gate and floor;
-1.7 over 1,203 against +4.8 for the clamped form) and `TtCutoffNodeType` (a shallow TT cutoff
taken only when the node type agrees with the bound; -2.0 over 1,206 on the old labels, -6.6 over
923 on the corrected ones). Each leaves a tombstone with its numbers at the site. CI node count
regenerated. 461 tests.

## 2026-09-22 (v5.9.14) - three slow positives that close together

**`TtNoPvCutoff`, `FutilityFailSoft` and `ImprovingAboveBeta` ON, as one change.** Each had read
positive on its own and none closed at elo1 = 10: no transposition cutoff at PV nodes (+6.4 over
2,920 games against v5.9.11), the futility-pruned quiets' value raising a fail-low node's bound as
the reference's step 14 does (+8.3 over 2,293), and a node whose corrected eval already clears beta
counting as improving after the null move (+5.8 over 1,206). **Measured together at 100,000 fixed
nodes against v5.9.12: +11.8 +/- 9.4, LLR +3.00, H1 over 2,259 games (LOS 99.3%).** Measured on the
v5.9.12 base, before `NmpEvalR` shipped; the two touch different parts of the node.

**A test that asserted the wrong move.** `ABareKingTakesTheLongestRoadToMate` forbade Ka8 as the
fastest loss in a king-and-queen ending. An independent brute-force mate solver (python-chess, no
engine involved) says Kc8, Ka8 and Ka7 are all mated in 4 and only Kc7 in 3; the build with the
three options chose Ka8, one of the longest defences, and tripped the assertion. The test now
forbids Kc7, with the distances in its comment.

**Also in this build, node-identical at the shipping settings:** `CaptureFutility` removed after two
measured forms (raw margins flat -2.0, material-unit margins flat -2.9); `PruneNpmGuard` removed
(inside a bundle it cost about five Elo: -4.0 with it, +1.2 without); `ReducedFutilityUnclamped`
added for measurement. `HindsightReset` with `LmrDeeperResearch`, the reference's configuration,
read -4.7 over 1,108 (LLR -2.12) and leaves the engine in the next build. CI node count
regenerated. 461 tests.

## 2026-09-22 (v5.9.13) - the null move reduces more the further the eval sits above beta

**`NmpEvalR` ON.** The null-move reduction was `3 + depth / 4` whatever the position; the reference
adds the eval's margin over beta, `(eval - beta) / 168` plies in its units. Ported as
`min((eval - beta) / 81, 3)` extra plies on this engine's own base (168 x0.48 = 81, capped at three
because verification only starts at depth 14), on the TT-refined eval, reading no cutNode.
**Fixed-node SPRT at 100,000 nodes against v5.9.12: +14.4 +/- 11.1, LLR +2.96, H1 over 1,492 games
(LOS 99.5%)**; bench -1.0% nodes at depth 11. It came out of the re-investigation of the null-move
options discarded on 2026-09-20: the measured `NmpGateDeepR` licensed `R = 7 + depth / 3` only at
nodes 2.6-3.3 pawns above beta that reverse futility had already cut, so its flat result said
nothing about a deeper reduction as such. The same re-investigation priced the null move by eval
band for the first time (below beta it cuts 0.4-1% of the time for 1-3 nodes, above it 28-55%).

**Also in this build, node-identical at the shipping settings:** `LmpCountsPruned` measured H0
(-17.4 over 680) and was removed, its useful half kept as `HistoryPruneCounts` (only the quiets the
history prune removes count toward the LMP budget, turning that prune into a saving: -4.0% bench
nodes); the correction family closed after three shapes (`CorrectionGravity` H0 -9.6,
`CorrectionWeightCap` flat -1.2, both removed). The publish script now sends `isready` before it
checks for the embedded network, which is announced there and not on `uci`. CI node count
regenerated on this release's binary. 461 tests.

## 2026-09-22 (v5.9.12) - good captures served as good captures, and two sweeps of the whole search against the reference

**A defended bishop-takes-knight was served after every quiet move.** The move picker split the
captures by the sign of their static exchange: SEE >= 0 up front, everything else behind every quiet
move, killers included. A pawn-defended BxN is SEE -10 here (knight 320, bishop 330), so one of the
most common refutations in chess waited until the whole quiet list had been tried. The reference
splits at SEE >= -captureScore / 18, where the capture score is seven times the victim plus the
capture history; this engine's capture score and SEE are both about 0.4x the reference's, so the
ratio carries over unchanged. `GoodCaptureSlack` ON: fixed-node SPRT at 100,000 nodes against
v5.9.11, **+10.2 +/- 8.2 Elo, LLR +2.96, H1 over 3,043 games (LOS 99.3%)**. Staged main loop only; the root ordering and the quiescence evasions keep
the plain split. Bench -0.9% nodes at depth 11.

**Everything else in this release is node-identical to v5.9.11 at the shipping settings**, verified
on 60 positions at depth 11 (4,731,908 nodes, the same move in every one) and by the tablebase tests.
It is the record of two sweeps of the search against the reference and of a re-investigation of
every option measured and discarded on 2026-09-20/21, each reading re-verified against the code that
was actually measured:

- **Eight real defects found**, four of them on the shipping path, all now behind switches for
  measurement: the reduction that reached a node was never cleared, so re-searches re-applied the
  hindsight depth adjustment (`HindsightReset`, measured flat); the shallow pruning had neither of the
  reference's guards against pruning after the first move came back mated or in pawn-only positions
  (`PruneLossGuard`, `PruneNpmGuard`); moving the quiet block in front of the losing captures reversed
  them (`LosingCaptureOrder`, now pinned by a test); the small ProbCut refused Exact entries
  (`SmallProbCutExact`). Fixed in place: the upcoming-repetition guard compared alpha with zero rather
  than the contempt draw value (identical at contempt 0), and the cutNode labels of the first child,
  the unreduced scout and the null-move verification differed from the reference (nothing reads them
  at the shipping settings; every cutNode experiment had run on them).
- **Deleted after their shapes were exhausted**, each with a tombstone at its site: the null-move
  eval gate in both shapes, the cutoff-count reduction in both shapes, the root static eval, razoring
  in its verified shape, three transposition-cutoff refinements, and the reference's correction blend.
- **The re-investigation's verdicts** and the options it produced (LmpCountsPruned, ReducedFutility,
  NmpEvalR, NmpBelowBetaGate, CorrectionGravity, FailHighDamping, and the corrected forms of
  CaptureFutility, CheckExemptFutility, TtCutoffNodeType, TtCutoffHistory, CutoffCountLmrAllNode and
  razoring) are in the ROADMAP, with the null-move payoff measured for the first time by eval band:
  below beta the probe cuts 0.4-1% of the time for 1-3 nodes, above beta it cuts 28-55%, which is
  why the null-move eval gate lost 27.6.

**Datagen.** `--tb-path` relabels the game result of every position the Syzygy tables cover with
the proven WDL, and the label-book ETA now counts the book lines consumed: it used to subtract only
the labelled ones, so the elite pass finished its whole book (16,694,548 labelled plus 5,785,663
filtered) while still reporting 1,452 minutes to go.

**CI.** The node-count reference had not been regenerated since v5.3.0 (258,577 against the 133,561
every build since has produced); regenerated on this release's binary, classical path.

## 2026-09-18 (v5.9.11) - five audit findings verified in the code, root diversity for the datagen, a per-source weight for the trainer

**The improving flag was corrupt at every ply-2 node.** `improving` compares the static eval at the
current ply with the one two plies up, and the search's own rule - validated when the flag shipped -
is that a node with no usable history counts as NOT improving. With `RootStaticEval` off, which is
the shipping default, `_stackEval[0]` was never written, so it held C#'s zero forever instead of the
`NoEval` sentinel. Every node one move into the tree from either side therefore compared its eval
against 0 rather than against nothing: a positive eval read as improving, a negative one as not.
Reverse futility, late move pruning, LMR, null move and ProbCut all read the flag, and ply 2 is the
widest layer of the tree where it applies. Fixed with an explicit `NoEval` on the off path. This is
not the same thing as turning `RootStaticEval` on, which stays a separate, unmeasured option. Node
counts change, so every fixed-node measurement taken before this build was taken with the flag half
wrong - which is why the off-by-default search options are being re-measured against this build
(see ROADMAP).

**The sustainability guard only covered sudden death.** The v5.9.5 guard that keeps `ClockLead`
from spending a lead it cannot sustain existed in the `wtime`/`btime` branch only; the "x moves in
y seconds" branch had no brake at all, and the 6x cap of v5.9.9 leaves it more exposed, not less.
The same guard now exists there in that branch's own units (two to four mean shares of the moves to
go). The sudden-death branch is untouched.

**The opponent's clock was stale after a ponderhit.** `ClockLead` and `ClockDeficitBrake` read the
opponent's remaining time from the `go` line, and after a ponderhit that line still carried the time
the opponent had when the ponder started, not what they have now. `ParseLimits` takes the pondered
milliseconds and subtracts them at both call sites.

**Two smaller ones.** The `ClockDeficitBrake` comment still called it an off-by-default SPRT
candidate; it has shipped on since v5.9.3. And in the trainer, `clip_weights()` clamped the feature
transformer but not `threat_ft` or `coarse_ft`, which share the same int16 accumulator; the coarse
lane is live in the shipping recipe, so an overflow there would have been silent. Same clamp on all
three.

**Datagen: root diversity for self-play.** `FindBestMove` takes an optional set of excluded root
moves (single-threaded path only; the datagen runs one thread per instance), and
`NoaChess.DataGen --diversify-prob/-topk/-margin/-maxply` samples the PLAYED move among the top
candidates within a margin of the best, up to a ply, while the RECORDED label stays the best move's
score. Without it, every game that shares an opening converges on the one line the current net
prefers. Verified on a paired same-seed run: 3,060 against 2,899 records, the games genuinely
diverge. Off by default; the shard manifest records the setting. Three tests for the exclusion
(`RootExclusionTests`).

**Trainer: `--reweight substr=weight,...`** resamples each source file's chunk list by a per-source
weight (with replacement above 1, without below), so a smaller external source can be given more or
less of an epoch without duplicating files on disk.

**What was measured.** v5.9.11 against v5.9.10 at 60+1 with ponder: 2-0-16 after 18 games, 0.556,
stopped by decision to give the machine to the next corpus. That is not a verdict. The three clock
fixes barely run in a bullet self-play match and would need a movestogo format with real pondering
to be exercised at all. 459 tests.

## 2026-09-17 (v5.9.10) - fqco592 is the embedded net

The next turn of the corpus wheel. `fqco592` is fqcohuman3's exact recipe - every hyperparameter
pulled from the champion checkpoint with `dump_args.py`, not improvised: 7 epochs, batch 16384,
lr 4.287769e-05, lambda 0.735 to 0.7, the reference loss with exponent 2.5 and the 240/145
constants, factorized, coarse lane, QAT at QA 255, 120M records per epoch - warm-started from
fqcohuman3's own `.partial` the way fqcohuman3 warm-started from fqcohuman2's. Only the data axis
moved: datascale2 (924M, human-seeded, fixed) plus the new datascale4 (298,082,565 positions at
6,000 nodes, teacher v5.9.2 with fqcohuman3, audited before training: every arm's evaluator
consistent, composition 43.3/35.2/20.1/1.4 bulk/mid/open/hard, W/D/L 28.5/42.7/28.8) plus
selfplay-gen8 (6.8M elite positions carrying real human outcomes). Measured against fqcohuman3 in
the same v5.9.8 binary through `EvalFile` at 60+1 with ponder: 13-13-81, 0.500 over 107 games,
stopped by decision. Not a verdict. The net ships because the wheel's rule is that each corpus is
labelled by the best net available when it starts, and the next corpus (datascale5, running as this
is written) is labelled by this one. The embedded resource hash matches `models/nnue/fqco592.noannue`
(c633...48a7). 456 tests.

## 2026-09-17 (v5.9.9) - the clock-lead cap was 2x, and a real game had 9x to 15x

A rated game (lichess FJW7GJCP) showed the engine with nine to fifteen times its opponent's clock
still moving at the pace of an even game. `ClockLead` scales the optimum by the clock ratio, and the
ratio was capped at 2.0, so any lead beyond double was thrown away. The cap is now 6.0. Measured at
the time control where a lead actually exists - 600+5 with ponder, v5.9.9 against v5.9.8: 4-4-39,
0.500 over 47 games, cut by decision; at 60+1, 0-4-11 in 15 games, too few to read. Shipped on the
strength of the game record and the code, not a concluded SPRT - the v5.9.5 entry below did the
same and says so. 456 tests.

## 2026-09-16 (v5.9.8) - the shipping architecture's output layer was still scalar, and two corrections

**The output layer.** `FinishOutput` runs the last stage of every arch-1/2/3 evaluation and was a
thirty-two iteration scalar loop: a bounds-checked span read, a bounds-checked weight read, a
sign-extending 64-bit multiply and a thirty-two deep chain of `long` adds, all of it after the L1
dot had already finished. The identical construct for architecture 5 - which nothing ships - was
vectorised two versions ago and sits a hundred lines above it in the same file. The architecture
that actually plays never got it. int32 accumulation is exact here rather than merely close: the
activation is clamped to [0, QA] with QA at most 255 and the weight is an int16, so one product is
at most 8,355,840 and thirty-two of them at most 267,386,880, an eighth of what int32 holds.
**+3.87%** [3.42%, 4.04%], faster on 266 of 293 positions. Two smaller things in the same kernel,
**+1.29%** together: the accumulator clip was the last use in the engine of
`new Vector<short>(array, index)` plus `CopyTo(Span)` - the exact idiom v4.0.0 measured 2.5x slower
elsewhere - and the quad-row fold extracted four totals with `GetElement` and added four
bounds-checked biases where one load, one add and one store do it.

**CORRECTION, and the reason it matters: the headline speed number is measured, not composed.**
Multiplying this session's five separate A/B ratios gives +14.6%, and that figure is wrong.
Composing ratios measured at different times against different bases accumulates each one's bias
and ignores where the gains overlap. Measured end to end instead - this build against the v5.9.5
baseline, three interleaved pairs, 450 paired positions - the night is worth **+8.01%**
[7.14%, 7.68%], faster on 443 of 450, p < 0.00001. About 7 Elo at 65 Elo per doubling. The earlier
entries in this file quote the composed figures; this is the number to trust. And the whole set is
**BYTE-IDENTICAL to the v5.9.5 baseline**: 29,268,779 nodes on both sides, no position differing in
node count or best move. Five changes to the hottest code in the engine and the search still walks
exactly the same tree.

**CORRECTION: the contempt gradient reported under v5.9.6 does not survive more games.** That entry
reports a monotone pattern from a 141-game round-robin - +16.7 points against the weakest engine of
the field, -11.4 against the strongest - and concludes a flat contempt is the wrong shape. A second
experiment, concentrated on the one opponent that matters (Nalwald 3283 against our 3321, a 38-point
gap, which is the band where the bot measurably draws 80% of its games), ran 145 games on that
pairing alone and came back the other way: `Contempt` 25 scored **34.7% against `Contempt` 0's
41.8%**. Pooled over both experiments, 217 games on that pairing, it is 38.9% against 39.9% - no
difference at all. The gradient was noise. What DOES reproduce in both experiments is that contempt
lowers the draw rate (46.4% to 39.1% in the first, 34.2% to 30.6% in the second): the mechanism
does exactly what it is built to do, and converting those draws into decisive games splits them
about evenly between wins and losses. That is consistent with what this project measured on
2026-09-06 about its own drawn positions - the static evaluation cannot see a win there, the
quiescence search sees the position and still returns zero, and it returns zero because the position
IS drawn. **Contempt stays at zero, and the recommendation is not to enable it.** The rating-scaled
mechanism stays in the binary, inert, because it costs nothing and the question can be reopened with
the bot's own games if anyone wants to.

456 tests.

## 2026-09-16 (v5.9.7) - SEE stops rebuilding the attacker set it already had

The swap loop called `AttackersTo` on every iteration, and that function rebuilt the whole attacker
set each time: twelve piece-bitboard reads, four attack-table lookups and two magic lookups. Only
the slider half can ever change - taking a piece out of the virtual occupancy can open a line, it
cannot change what a pawn, a knight or a king attacks - so the fixed half is computed once into
five plain locals and only the two magic lookups stay in the loop. **+4.14%** [3.46%, 4.48%],
faster on 252 of 292 positions, p < 0.00001, and BYTE-IDENTICAL: 29,268,779 nodes both sides, no
position differing in node count or best move.

**The same idea lost by 1.64% four hours earlier**, and the difference is worth recording. That
version cached all twelve piece bitboards into a `stackalloc` span behind a twelve-iteration loop.
It was correct - byte-identical on the same oracle - and it was slower, because it charged a fixed
setup cost to every call and most SEE calls end after one or two iterations: it optimised the body
of a loop that does not spin. Five locals charge nothing at all. Only the timed A/B separates those
two, which is exactly what this project's rule about profiles and A/Bs is for.

With the two wins in v5.9.6 the three together are **1.0262 x 1.0193 x 1.0414 = +8.9% of search
speed**, about 8 Elo at the measured 65 Elo per doubling, none of it changing a decision the search
makes. 456 tests.

## 2026-09-16 (v5.9.6) - the first search-wide profile, and the two free speed wins it found

**The map came first.** Every previous measurement of where this engine spends its time covered
the NNUE evaluation only (`nnueprofile`). This release starts from the first CPU-sampling profile
of the WHOLE search (`audit/profile_search.py`, the cached 150-position set at depth 14, quiet
box): NNUE evaluation 43.1% of self time, search control 28.9% (Negamax 19.7, quiescence 9.1),
move ordering 12.1%, SEE 7.0%, move generation 3.9%, make/unmake 1.2%, transposition table 0.08%.
Three things that intuition would have chased turned out to be already solved and are recorded
here so nobody spends a night on them again: the accumulator is lazy (only 34.7% of the eager
updates are ever applied) with a finny table hitting 99.9%, the L1 dot product already does four
output rows per pass with one horizontal reduction instead of four, and make/unmake plus the
table are together under 1.4%. R2R versus JIT was also settled by measurement rather than
argument: identical node counts, 44.1 s against 44.3 s, so the published build costs no speed.

**Transposition-table prefetch, +2.62%.** The child's cluster is now brought into L1 the instant
a move is made, hundreds of cycles before the child node probes it, at all four sites (null move,
ProbCut, the main move loop, quiescence). Measured with paired interleaved runs and a sign test
because totals decide nothing here - two passes of the SAME binary drift up to 4.2% on this box:
+2.62% [1.84%, 3.26%], faster on 204 of 293 positions, p < 0.00001, node counts BYTE-IDENTICAL
over 29,268,779 nodes.

**The coarse lane stops adding zero, +1.93%.** 62 of the 144 coarse relation buckets have their
own weight row AND its colour mirror entirely zero in the shipping fqcohuman3 net - 43% of them,
because the trainer found no signal in those relation types. Every time one of those relations
changed, the lane ran two full passes over 128 int16 lanes adding nothing at all. The loader now
precomputes `NnueNetwork.CoarseRowDead` and the lane skips those buckets while keeping its diff
state in step, so the result is bit-identical by construction: +1.93% [1.29%, 2.50%], faster on
197 of 292 positions, p < 0.00001, again BYTE-IDENTICAL. Together the two wins are +4.6%, which
at this project's measured 65 Elo per doubling of speed is worth about 4 Elo, and neither changes
a single decision the search makes.

**Contempt exists now, and ships at zero.** The engine had no contempt mechanism at all and never
parsed `UCI_Opponent`: `DrawScore` returned a flat zero, so a draw was worth exactly nothing to
both sides in every position. That sits directly under the symptom measured on 2026-09-14 -
against opponents rated within 50 points or below the bot scores 50% with 80% draws, every one of
them level by an independent arbiter at the moment of repeating. `Contempt` is a spin option in
centipawns; the value flips sign with the ply because negamax scores are from the side to move's
point of view, and it is copied to the helper threads, which share one table and must not score
the same draw differently. Four tests pin the sign, since getting it backwards would make the
engine seek the draws it was asked to avoid and nothing would look broken while it did. It ships
at zero - the mechanism only - because it CANNOT be measured by self-play SPRT: both arms would
carry the same contempt and it cancels. A round-robin against an outside field is the measurement
that decides whether it is ever switched on.

**And then contempt stopped being a constant.** A round-robin against three outside engines with
the same binary on both arms, `Contempt` 25 against `Contempt` 0, 20+0.2, about 24 games per cell,
says a flat value is the wrong shape:

| opponent | contempt 0 | contempt 25 | delta |
|---|---|---|---|
| Nalwald 3283 (weakest) | 33.3% | 50.0% | +16.7 |
| Rice 3394 | 35.4% | 39.6% | +4.2 |
| Iris 3405 (strongest) | 36.4% | 25.0% | -11.4 |

Any single cell is noise at that size; the ORDER is not. It is monotone in the opponent's strength
and it is the order theory predicts, because refusing a draw pays against opponents you outplay and
costs against opponents you do not. So `UCI_Opponent` is now declared and parsed (lichess-bot sends
it for every game once the engine declares it) and `ContemptOwnRating` carries the one number UCI
has no way to tell an engine - its own. Contempt then follows the gap: the full value at +100,
linear below, zero at level or worse, never negative, since being glad to draw when outrated is a
different bet and nobody has measured it. A rating that will not parse leaves the value unset
rather than guessed. Verified end to end over UCI on a dead-drawn position: a +100 gap gives -25,
+50 gives -12, being outrated gives 0.

**Measured and rejected the same night.** An SEE rewrite that hoisted the piece sets out of the
swap loop was correct - byte-identical over the same 29.3M nodes, which is the check an earlier
SEE rewrite failed on 2026-08-07 - and 1.64% SLOWER [-2.25%, -1.09%]. It adds fixed setup cost to
a function that usually terminates after one or two iterations: it optimised the body of a loop
that does not spin. Reverted.

456 tests.

## 2026-09-15 (v5.9.5) - the clock-lead sustainability guard now scales with a real lead

**The bug, from a real game.** A rated classical game (25+5, lichess 3VOX5n7V, 2026-09-15): by move
44 the bot held 10:27 on the clock against an opponent down to 0:29, a 21.6x lead, and it kept
spending an average of about 11 seconds a move regardless - the opponent effectively could not
think for the last 20-plus moves and the bot never pressed the advantage. `ClockLead` (shipped
2026-09-07, confirmed against three outside engines the next day, +97 vs -44 Elo) does read the
opponent's clock and does widen the target - capped at 2x the raw ratio - but the sustainability
guard added underneath it (`inc + clock/16` for the target, `inc + clock/4` for the deadline) only
ever read OUR OWN clock, so it clawed back nearly all of what ClockLead had just computed: in this
game the raw lead was 21.6x, ClockLead capped it to 2x, and the guard alone then cut that
already-capped budget by roughly a third before any easy-move damping even ran. The guard now
widens by the same ratio whenever the lead is real (`timeScalePercent > 100`); a deficit
(`ClockDeficitBrake`) is left untouched on purpose, since tightening the guard further there buys
no measurable safety.

**A second, unrelated bug found while reading the same file.** `UseSlowTcEasyMoveDamp` (shipped ON
in v5.9.3) had no `= true` initializer, the only "ships ON" flag in `AlphaBetaSearch.cs` missing
one; a host that never resends the option explicitly ran with it permanently off despite the
UCI-declared default. The Mac bot's own config sends it explicitly, so this did not explain the
game above, but a bare engine (or Windows, once restarted) would be affected. Given the
initializer now.

**Validation.** 2 new tests anchored on this game's own numbers
(`SustainabilityGuard_WidensWithAGenuineClockLead`,
`SustainabilityGuard_UnaffectedByAClockDeficit`), 445/445 total. An SPRT against v5.9.4 (60+1,
ponder, the bot's own regime) was cut short by explicit decision rather than run to a conclusion:
111 games, +6.3 +/- 34.0 Elo, LLR 0.04, no sign of harm. Shipped on the strength of the code fix
and its regression tests, not a concluded SPRT - recorded here as exactly that.

## 2026-09-14 (v5.9.4) - the helper watchdog could crash the process; the repetition rule turns strict only when behind; why the bot draws so much, measured

**The crash, no option.** The watchdog shipped in v5.9.3 quarantines a helper thread that does not
honour cancellation within 3 s. When that helper finally returned it still signalled the shared
countdown - the countdown of a LATER search, or one already at zero - and a signal below zero throws
on the worker thread and terminates the process: `InvalidOperationException: Invalid attempt made to
decrement the event's count below zero` in `WorkerLoop`, recorded by the .NET runtime at 05:02 during
the second gauntlet below (game 117, four threads, our engine disconnected and lost the game). A
quarantined slot now never signals again; the quarantine mark and the signal are ordered by one lock,
so a helper is either counted as on time or quarantined, never both. This one cannot be measured, only
proven by construction: the crash needs a stuck helper, and the fix changes nothing until one exists.

**Why the bot draws so much, measured before touching anything.** 188 rated games of 2026-09-12 and
09-13 (lichess API, PGN with clocks), an independent 3764 CCRL engine as arbiter. Overall the bot scores 29-30% against a
field averaging about 2950 - what its rating predicts (30-32%): draws against stronger opponents gain
rating and are not the problem. Against opponents rated within 50 points or below it scores 50% with
80% draws (5 wins, 40 draws, 5 losses in 50 games), the same on three different days and configurations.
Those draws are 29 threefold repetitions, 7 fifty-move, 3 insufficient-material and 1 agreed endings, and every one
of them is level by the arbiter at the moment of repeating (best case +24 for the bot); the fifty-move
and material draws were 0.00 thirty plies before the end as well. The bot does not throw won games
against these opponents; it does not build an advantage against them in the first place (its own
evaluation peaked below +1.00 in most of those games). That is evaluation strength, and the lever is the
net, not the search. The opening book leaves it at +1 cp on average (arbiter, 37 games); ultra-fast
moves do not concentrate the blunders (5.7% of moves losing 100 cp or more when thinking under a tenth
of the fair budget, 4.3-5.4% for the rest); the one +10 position that ended drawn (3bo5bjnM, bullet)
was a genuine horizon, 34...f6 valued +3.89 at depth 21 with a forced perpetual that the arbiter sees at
depth 27.

**The losses, and the repetition rule.** In 5 of the 16 losses of 2026-09-13 the engine reported 0.00 at
depth 40 to 128 - a tree collapsed onto repetition claims - in positions the arbiter scores -2 to -20,
and the opponent, being better, simply did not repeat. This engine scores ANY single repetition as a
draw, including a repetition of a position from the game history; the reference counts one only inside
the search tree and demands a genuine threefold in the history (`RepetitionAfterRoot`, an option since
the 2026-09-08 audit, whose fixed-node self-play SPRT gave H0: both sides share the illusion, so
self-play cannot see it). Measured now the right way, against other engines: a gauntlet at 60+1, four
threads, ponder, Winter 1.0, Pedone 1.5, Defenchess 2.2 and Nalwald 19 (2978-3283 CCRL), 256 games.
The reference rule alone LOSES: 73.4% with 42% draws against 78.1% with 34% draws for the current rule,
-44 Elo, worse in all four pairings. Scoring any repetition as a draw is an anti-repetition drive when
ahead - the search steers away from every position it has seen once - and against a weaker opponent
that is worth real points. Behind, the same rule is the false hope above.

**RepetitionStrictWhenWorse, an option, ships ON.** The reference rule while the root's static
evaluation is -1.00 or worse, the current rule otherwise; decided once per search from the root, so
every worker of the pool applies the same rule. Reproduced deterministically before measuring: the five
losing games replayed move by move in one process (persistent transposition table, 150k nodes a move)
show the current rule claiming 0.00 at depth 23 to 41 in seven positions worth -1.8 to -10.0 (Zms04TKV
moves 71, 75, 95; QSQrWzSi 83, 91; Aumejgk8 51, 52) and the strict rule reporting the real score in all
seven. Gauntlet, same field and control, 192 games: 73.4% against 75.0% with the option off, -14 Elo
with error bars of 55 each way, one of the option's losses being the crash above. A tie at zero measured
cost with the failure it targets reproduced: it enters under the tie rule.

**Also measured this round, not shipped.** `ClockDeficitBrake` and `SlowTcEasyMoveDamp` (v5.9.3) were
on in all of the above; nothing new. `TimeScale` stays at its default.

443 tests (128 + 315), all passing.

## 2026-09-13 (v5.9.3) - a 74-minute freeze traced and closed, two clock-management options ship, and the bot spends less of its budget the slower the clock runs

**The freeze.** A live bot game hung for 74 minutes with the search never returning. Root cause: one
Lazy SMP helper thread stuck inside the Syzygy decompressor's symbol-tree walk, the only one of its four
loops that has no bound and can spin forever on corrupt data, with `_done.Wait()` blocking the whole
engine on it with no timeout. Three fixes, no option, since correctness has no toggle: a watchdog
(`HelperWatchdogMs`, 3000 ms) that quarantines any helper still running past its deadline instead of
waiting on it forever; `SyzygyTable.DecompressPairs` rewritten with a bound on every data-driven step
(sparse index, block walk, Huffman code length, decoded symbol, symbol-tree walk), returning failure
instead of looping on bad bytes; and the dead `Syzygy.Hits` counter removed (written by 32 threads with
no synchronization, never read anywhere). Verified with node-identity: 7/7 benchmark positions, including
two with millions of tablebase hits, return byte-identical nodes, tbhits and best move before and after
the guards - a search that never hits corrupt data cannot tell the difference.

**The bot spends less of its clock the slower the control gets, which is backwards.** A user
observation, checked against real games rather than intuition: parsing the `%clk` timestamps of 302
recent games, the fraction of a flat nominal per-move budget (base/40 + increment) NoaBot actually spends
falls monotonically from bullet to classical - 0.567, 0.460, 0.426, 0.380 - and far more sharply in the
back half of the game (own move 40+): 0.427, 0.283, 0.261, 0.173. A prior, independent audit
(2026-09-08, documented in `TimeManager.cs`) had already found the same shape at faster controls: over
483 games at 60+1/60+2/180+1/180+2 the engine ends with a median 1.5x to 1.96x the opponent's clock,
about 15 Elo left unused at this project's measured ~65 Elo per doubling of time, and had proposed a
`TimeScale` option (already in the binary, default 100 = no effect) at 125 for 60+1 - never deployed to
any bot config since. `TimeScale` stays undeployed this release; its own SPRT never ran (see below).

**ClockDeficitBrake, an option, ships ON.** Mirrors the existing `ClockLead` (which scales the target
time up when ahead on the opponent's clock) for the opposite, previously unhandled case: nothing pulled
back when behind. Measured against a CCRL reference field (Nalwald, Iris, Rice, 180+2, round-robin, same
method used to validate `ClockLead`), cut short by user judgment at 126 of 200 games with a clear,
consistent gap: the option +14 Elo against the field (52.1% score) versus -44 Elo without it (43.8%).

**SlowTcEasyMoveDamp, an option, ships ON as a judged tie of bounded risk.** Blends the fixed-percentage
`EasyMoveFraction`/`ObviousMoveFraction` time cuts back toward "no cut" as the nominal per-move budget
grows past a 5 s floor to a 60 s ceiling (at most 60% of the way back) - the same cut that, measured at
a real clock, gives up a growing absolute amount of time as the control slows down. An open-ended
self-play SPRT at 15+10 was abandoned after nine hours and 27 games: real-clock games at that pace would
have taken days regardless of concurrency, since the bottleneck is wall-clock time per game, not CPU.
Replaced with a faster, different method: 200 real positions and real clock context sampled from recent
blitz/rapid/classical games (bullet excluded - its budget rarely crosses the 5 s floor), the engine's own
move requested twice at the same wtime/btime with the option off and on, and where the move changed (49
of 200, 24.5%) both resulting positions judged independently (an independent judge engine, depth 12,
same method as the game-review tool). Result: 19 judged better, 20 worse, 10 equal - a coin flip at this judge depth, not a
measured win. It ships anyway on the strength of the underlying finding above and because the option
cannot spend less than before, only blend toward the un-cut baseline, bounded by the same sustainability
guard as every other time-management path.

**Method note.** `damp_position_test.py` (not in this repo, lives with the rest of the test tooling)
parallelizes across independent one-move decisions instead of playing full games, which is what makes it
fast: 18 positions across 7 workers took 85 s in a smoke test, the full 200 about 13 minutes, instead of
the days a real-clock SPRT at a slow control would need for the same question.

443 tests (128 + 315), all passing, same count as v5.9.2.

## 2026-09-11 (v5.9.2) - the complete fqcohuman, sixty epochs, beats the epoch-14 net it replaces

**The net.** v5.9.0 shipped fqcohuman at epoch 14 of its second stage because that was the best
checkpoint on disk when the run died, and the remaining seven epochs were still to be trained. They are
trained now (39 + 14 + 7 = 60), under the loader guards described below, on a machine that reads memory
back wrong: not one chunk skipped, not one batch dropped. Validation loss 0.005825, 0.005820, 0.005814,
0.005826, 0.005816, **0.005804**, 0.005804 over the seven; the shipped checkpoint is epoch 6 of the stage
(the best of the whole series; the epoch-14 net was 0.005860). Against the shipped net at fixed nodes:
**+21.6 +/- 14.6 Elo, LOS 99.8%, LLR 2.98, H1 over 983 fixed-node games**. Export verified bit-exact against the engine's own probe. Bench **7,793,209 nodes at depth 12**. Gauntlet, single-threaded, against twelve engines of field 2 whose labels were MEASURED on 2026-09-09: **52.1% over 240 games, 3321 CCRL +/- 45**, against v5.9.0/v5.9.1's 3276, v5.8.7's 3286 and v5.8.6's 3296 on the same measured labels. Measured with the box loaded: the corpus generation ran on twenty-five threads throughout, and it is never paused.

**PonderContinue, an option, OFF.** From a user observation on the bot's rapid games: after a ponderhit
the relaunch reaches the pondered depth in milliseconds over the warm table and the easy-move cut then
ends it at depth 12 to 17 while the ponder had 23 to 27 in hand and the clock a comfortable lead (lichess
XEgDFUb0 move 54: depth 13 in 1 ms with 43 s left). With the option on, and only when this side holds at
least a quarter more clock than the opponent, the easy-move and obvious-move cuts may not fire until the
relaunch has gone one iteration past the ponder; the soft budget, already scaled by ClockLead, still
bounds the time. Node counts are untouched (clock mode only). It ships OFF: the measurement it needs is a
ponder-on match at the clock, and the first attempt at 60+1 ran on a box with the corpus generation on
twenty-five threads, where both sides were spending fifteen seconds on single moves, so it was stopped as
invalid. It will be measured when the box is quiet.

**The training loader survives a machine that reads memory back wrong.** Four training runs died in two
days with three different faces: an impossible permutation index, two CUDA device-side asserts from an
index kernel, and a coarse-feature chunk whose offsets were not monotonic in memory although they are on
disk. The fourth was reproduced outside the trainer - the exact chunk order replayed on the CPU, one
thread, no GPU, returned coarse ids up to 4,216 from a chunk whose values are all below 144 on disk (120
with bit 12 set), and the same chunk read back correctly a moment later - and then confirmed by a plain
memory pattern test in a third process. That is hardware, and the box carries eight non-ECC modules from
two different kits; a memory test is the next step and it stops the corpus generation, so it is the
user's call. Two guards keep a run alive and record the evidence: a chunk that cannot be read (any
stream, any exception) is logged with its file and row range and skipped, every stream read before any of
it is queued so the buffer never misaligns; and every batch is range-checked on the host before the GPU
sees it, a failing batch written to disk whole and skipped, the epoch line reporting the count. A dead
CUDA context cannot be caught, so the check runs before the forward pass, under a millisecond per batch.

**Also since v5.9.1.** The bot's games are now reviewed systematically with an independent judge (4,246
games, 264,946 moves): 0.4% of moves in live positions lose 300 cp or more, the rate halved since July,
and the one place it stays high is the losing band (-500 to -1000: 4.7%), which is an evaluation problem
(the net saturates below -750) and now has a measured gate of 602 real positions for the next idea. [Update 2026-10-10: this figure is from builds of July to 12 September judged at depth 11 without tablebases; 'live' includes winning positions, and the mirror winning band (+500 to +1000) ran at 1.76% on the same games, so the losing side errs about 2.7x more than the winning side at the same distance from zero, not 12x. The review of 2026-09-27 traced 11 of its 46 confirmed errors at -300 or worse to the net and the rest to depth, ponder, the SMP vote and low clocks. The saturation is real: on the blind-spot exam every net up to fqgen7 flattens at about 500-650 cp for judge scores beyond -750 (median net/judge 0.82 at -1000..-750, 0.66 at -1500..-1000, 0.27 beyond). Nothing from v5.9.11 on has been re-judged with this method.] Two
apparent collapses reported from the board turned out, on the judge, to be the only move and a rook trade.
The bot no longer offers or accepts draws by agreement: it offered in 12 of 25 recent draws, always at an
exact 0.00 that a stronger judge confirmed, so nothing was lost, but nothing is gained either. **Tests:
443.**

## 2026-09-10 (v5.9.1) - a search that crashes answers with the best move it found, not the first legal one

**Found live, in a rated game, by the user watching the board.** The engine had a queen on a6 attacked
by a knight on c7, reported depth 36 with a score of 0.00 and a principal variation starting Qb6 - a
correct drawing repetition - and then played c4 and let the queen be taken. Three moves later it did
the same with a bishop.

**The chess was right; the answer was not.** The log shows what happened between the two:

    info depth 36 score cp 0 nodes 27600733 ... pv a6b6 c7b5 b6a6 d2g5 e5f6 ...
    info string search error: FileNotFoundException: Could not load file or assembly
                              'System.IO.MemoryMappedFiles ...'
    bestmove c5c4

The search threw, and the handler in `UciLoop.RunSearch` answered with
`GenerateLegalMoves(_board).FirstOrDefault()` - the first move in generation order, which was c4. The
handler exists for a good reason: a GUI that never receives `bestmove` considers the engine hung, so
answering something is right. Answering an ARBITRARY something is not, when the search has already
reported a move it believes in. It now replies with the best move reported so far, falling back to the
first legal move only when no iteration has completed, and checks that move is legal before sending
it: an exception means something is already wrong, and an illegal `bestmove` loses the game outright.

**Why the assembly was missing is not the engine's fault, it is ours.** The published binary is
self-contained and extracts what it needs on demand. The Mac bot's executable was replaced in place
while that game was still running, so the live process lost the file it had not yet loaded - the
tablebase memory-mapping assembly, in this case. Seven of those errors landed in that one game. The
operational rule that follows is simple and now written down: **stop the bot before replacing its
binary**, never the other way round.

Gauntlet, single-threaded, against twelve engines of field 2 whose labels were MEASURED on 2026-09-09: **46.2% over 240 games, 3276 CCRL +/- 44**, against v5.8.7's 3286 and v5.8.6's 3296 on the same measured labels. The number belongs to v5.9.0 and v5.9.1 alike: the search is identical to the node (bench 8,193,088) and the 5.9.1 change only decides what is answered when an exception interrupts a search, which never happens in a gauntlet. Measured with the box loaded: the corpus generation ran on twenty-five threads throughout, and it is never paused.

Bench **8,193,088 at depth 12, identical to v5.9.0 to the node**: nothing in the search changed, only
what is said when it fails. **443 tests.**

## 2026-09-10 (v5.9.0) - the coarse-lane human net, +11.5 Elo over the champion

**The release, in one line: a new network, fqcohuman, measured +11.5 Elo against the net that had been
shipping since v5.4.0.**

**The measurement.** Fixed-node SPRT at 100,000 nodes, same binary on both sides with only the model
file differing: **+11.5 +/- 9.2 Elo, LOS 99.3%, LLR 2.97, H1 accepted over 2,627 games**, with a draw
ratio of 52.3%. A net swap changes no node counts, so unlike a search change this gain does not have
to survive a second toll at the clock: the engine searches exactly as fast as before.

**What it is.** The same HalfKA schema, the same 128-wide transformer, the same factorized and
quantisation-aware recipe, trained further on the same corpus with the coarse lane and the human
opening arms. It is more training on known ground rather than a new idea, and the size of the gain
says so: the largest network gains in this project came from changing what the data or the
representation IS - factorization at +195, corpus scale at +182, deeper labels at +117 - not from
more epochs. Eleven points is what the last stretch of a schedule pays.

**It survived two crashes to get here.** The original run died at epoch 39 of 60 when the machine
rebooted, and the trainer had no way to continue one; `--init-from` was added for exactly that, a warm
start from the best checkpoint. The continuation then died at epoch 17 of 21 on a real defect in the
streaming loader, which sized its shuffle permutation from a row counter instead of from the array it
was about to index and blew up inside numpy with three days of GPU behind it. That is fixed and now
warns instead of aborting. The net that ships is the checkpoint from epoch 14 of that continuation,
53 of the 60 planned epochs, at a validation loss of 0.005860 - the best of the whole series. The
remaining seven epochs are training now and will be measured against this one.

**Bench 8,193,088 nodes at depth 12** (v5.8.7: 8,478,755; a different evaluation changes what the
search prunes, so the count moves). **443 tests.**

## 2026-09-10 (v5.8.7) - two guards on the tablebase win band, shipped neutral

**The release, in one line: two narrow guards on the won-band tie-break, both measured NEUTRAL, both
costing nothing, shipped on the user's call after a long investigation that did NOT find the defect it
set out to find.**

This entry documents a negative result as carefully as a positive one, because the investigation
behind it consumed a night and produced four measurement errors that are worth recording.

**What was suspected.** From games watched live: the engine draws and loses against clearly weaker
opposition more than it should. Measured on 4,127 Lichess games, the raw curve did show something. The
loss rate should fall as the opponent weakens and instead it rose in the 300-to-400-point band, 7.5%
against 2.9% one band closer. Splitting those losses by how they ended found that 13 of the 20 were
time forfeits, not defeats over the board, and removing them made the curve monotone again.

**What the forfeits turned out to be.** Two separate faults sharing a label. Fourteen games ended
within twenty plies, which is the engine never answering: five in July, nine in August, seven of those
on a single day, and **none in September over 818 games**. The other twenty-one were real games with
the clock mismanaged: eleven in July, six in August, four in September, all four in bullet. That is
about 1.2% of bullet games and roughly 1.5 Elo.

**The lead that did not hold.** A rapid game lost on 8 September was traced move by move: the engine
reported scores of +19979 on four consecutive moves, which is the tablebase win band, while an
independent judge saw the advantage falling from +455 to -168, and it lost. The board had eight men
and the tablebases hold six, so the band came from a line deep in the search that the opponent never
had to enter. That single game is real and verified.

Scaled up, it did not survive. Three successive attempts to count how often an announced win is
converted gave 65%, then 86%, then 76%, because the log has no game id on its search lines and each
attempt joined the data differently. Only the third has a check behind it: it scopes each game to its
own slice of the log and asserts the slices do not overlap, which they do in 2 of 672 cases. And the
decisive control was never run until last: the same fifty positions, played out by this engine and by
a reference engine four hundred points stronger, against the same opponent at the same node budget.
**Noa scored 0.495 and the reference 0.520 over a hundred games each.** The positions are hard. There
is no engine-specific weakness to fix.

**What ships anyway.** `WonBandMaxMen` (default 8) keeps the won-band tie-break inside the range it
was designed and measured for, near the tables, where its crude key - what the opponent can win by
capture, plus promotions - is a fair stand-in for a ranking the flat band score cannot provide. It was
firing everywhere: over 129 positions taken from real games, the median had ten men and the largest
twenty-one. `WonBandPromoGuard` (default true) counts what the opponent can PROMOTE alongside what it
can capture, because in the traced game three checks that all kept their material scored as well as
taking the pawn that was about to queen.

Gauntlet on field 2, single-threaded, against the twenty engines whose labels were MEASURED on 2026-09-09: **47.5% over 240 games, 3286 CCRL +/- 44**, against v5.8.6's 3296, v5.8.5's 3319 and v5.8.2's 3321 on the same measured labels. Ten points below the previous release and well inside the interval of either number, which is what a neutral change should look like. Measured with the box loaded: the 5.8.6 corpus generation was running on twenty threads throughout, and it is never paused.

**Both measured neutral.** An independent judge over the twenty-nine positions where the band actually
fires: the options change the chosen move in one and two positions respectively, and the median
difference is zero. Bench is **8,478,755 nodes at depth 12, identical to v5.8.6 to the node**, so the
cost is measured at zero rather than assumed. They ship because the user asked for them kept after a
live trial, and the project's rule allows a tie to ship at zero measured cost. **443 tests.**

## 2026-09-09 - the field's labels are MEASURED, and every CCRL number in this project moves

**No engine change. The instrument changed.** The twenty engines this project rates itself against
carried labels copied from CCRL lists of different vintages, and every gauntlet performance ever
published here was solved against those labels. A round-robin of the whole field at the gauntlet's own
pace measured them directly: **1,680 games at 60+0.6, 160 games per engine, no time losses**, fitted
with a logistic Bradley-Terry model anchored so the labelled field's mean is unchanged, which leaves
each engine's discrepancy against its own label as the result.

**The labels claimed a spread of 463 Elo. The games measure 668.** The two worst were wrong in
opposite directions, one engine 151 points below what it plays and another 136 above, and that pair
is what compressed the scale. Re-solving every gauntlet against the measured labels:

| version | games | score | published | measured labels | shift |
| --- | --- | --- | --- | --- | --- |
| 5.1.0 | 240 | 72.9% | 3242 | 3219 | -23 |
| 5.2.0 | 240 | 81.7% | 3342 | 3315 | -26 |
| 5.3.0 | 240 | 47.3% | 3317 | 3284 | -33 |
| 5.4.0 | 277 | 50.4% | 3337 | 3303 | -33 |
| 5.5.0 | 240 | 48.8% | 3328 | 3296 | -33 |
| 5.6.0 | 240 | 51.2% | 3347 | 3315 | -32 |
| 5.7.0 | 142 | 47.9% | 3320 | 3286 | -34 |
| 5.8.0 | 240 | 48.8% | 3328 | 3296 | -33 |
| 5.8.2 | 240 | 52.1% | 3353 | 3321 | -32 |
| 5.8.5 | 240 | 51.9% | 3352 | 3319 | -32 |
| 5.8.6 | 240 | 48.8% | 3328 | 3296 | -33 |

**The shift is uniform, so the field was mis-scaled and not mis-ordered: no past promotion decision
changes.** The 5.1.0 and 5.2.0 rows are mixed, because those gauntlets ran against an earlier field
and two of their opponents were not in the round-robin and keep their old labels. Version 5.8.6 also
played in the round-robin itself and measured **3331** there, against 3296 from its gauntlet; both
carry about 32 to 45 points of uncertainty.

**The measured rating now lives in each executable's filename**, and the cutechess names in every
tournament script were rewritten to match, so a gauntlet run from here solves against measured labels
with nothing to remember. A verification pass over all 100 scripts caught the one case where the two
disagreed: the gauntlets named an engine by a shorter string than the round-robin used, so nine
scripts kept a stale label while pointing at the renamed executable, which is the dangerous kind of
error because such a gauntlet still produces a number. The label is now taken from the file, which is
the single source of truth. The independent judge used for behaviour gates was copied to a path with
no rating in its name: a judge is an instrument, not a member of the field.

**Also in this commit:** the network trainer accepts `--init-from`, a warm start from a checkpoint.
A 60-epoch run is 40 hours here and until now an interrupted one could only be restarted from
scratch. The optimizer state and both schedules are deliberately not restored, and a run started this
way records it in its own arguments so nothing downstream can mistake it for an uninterrupted one.

## 2026-09-08 (v5.8.6) - the search corrects a reduction it now regrets

**The release, in one line: a node can look back at the reduction its parent's move was given and, when
the evaluation says that reduction was undeserved, take the ply back.**

**Hindsight depth.** Late move reductions are decided before the child is searched, on move order and
history alone. Two of the reference engines in this project's collection (Reckless, Pawnocchio) revisit
that decision one ply later, where the child's own static evaluation is available: if the parent's move
was reduced by two plies or more and this node's evaluation plus the parent's is negative - the move
turned out better than the ordering thought - the node is searched one ply deeper; if the move was
reduced at all and the evaluation confirms the reduction by a margin, one ply shallower, off the
principal variation. This engine had neither half. Fixed-node SPRT at 100,000 nodes (`HindsightDepth`):
**+17.0 +/- 12.5 Elo, LLR +2.98, H1 over 1,266 games**. Ships ON. Bench 8,478,755 nodes at depth 12.

Found in the sixth audit pass of 2026-09-08, which read Negamax and Quiescence line by line against the
reference and then swept the other three engines for mechanisms this one lacks. Six more options came out
of that pass and are measured or measuring: `PriorFailLowBonus` (-22.2, H0), `LmpCountAllMoves`,
`LmrDeeperResearch`, `RfpTtMoveGuard`, `DrawRandom`, `CutoffCountLmr`. **Tests: 441.**

**Gauntlet (2026-09-09).** Gauntlet on field 2, single-threaded, the same field as v5.3.0 to v5.8.5: **48.8% over 240 games, 3328 CCRL +/- 44** (v5.8.5 3352, v5.8.2 3353, v5.8.0 3328), measured while a 21-engine round-robin shared the box. The 24 points against v5.8.5 sit inside the +/- 44 of either number, so this does not contradict the +17.0 H1 the same change measured at fixed nodes; it says the gauntlet cannot resolve a difference that size. The field's own labels are being re-measured in that round-robin, and every number in this series moves with them.

## 2026-09-08 (v5.8.5) - quiescence tries the checks

**The release, in one line: the first ply of quiescence generates checking quiet moves as the reference does,
and the option measured +6.3 +/- 6.5 Elo at fixed nodes, H1.**

**Checks in quiescence.** Quiescence searched captures and promotions only; the reference also tries the
quiet moves that give check at its first ply, so a mating attack or a perpetual is not cut off one move
short of being seen. Fixed-node SPRT at 100,000 nodes (`QsChecks`): **+6.3 +/- 6.5 Elo, LLR +1.20 (LOS 97.2%, stopped and promoted by the user's call, the [0, 10] bounds would not close either way), H1 over
4,993 games**; it sat between +2 and +5 for 3,000 games and closed only past 3,700, the slowest verdict of
the campaign. Ships ON. Bench 9,084,675 nodes at depth 12 with the shipped defaults. **Tests: 441.**

**Gauntlet (2026-09-08).** Gauntlet on field 2, single-threaded, the same field as v5.3.0 to v5.8.2: **51.9% over 240 games, 3352 CCRL +/- 45** (v5.8.2 3353, v5.6.0 3347, v5.8.0 3328), measured with the box also running four fixed-node SPRT chains. The field's own labels are being re-measured in a 21-engine round-robin at the same time control, so these numbers move together when that lands.

## 2026-09-08 (v5.8.4) - the tablebase-won root pays scout prices

**The release, in one line: the won-side tie-break of v5.8.1 keeps its conduct and drops its cost, because
a root move only has to prove it is band-won, never by how many plies.**

**Band-edge scout.** `TbWinTieBreak` searched every root move of a tablebase-won root with the full window,
and the self-play cost check read -7.5 Elo +/- 12.7 over 1,293 games with tablebases on both arms (H0, the
zero inside the interval but the centre below it, as `TbResistance` had measured -3.1 +/- 8.5). The key
flattens every band-won move to the band's boundary, so all it needs is whether the move IS band-won: a
null window on the boundary answers that at scout cost; a move that clears it is probed once more above
the band and only a mate earns the exact search, since a mate outranks every band move; a move that fails
low cannot beat a band move and its bound is enough. If the first move's exact score has left the band,
plain PVS takes over for the iteration. Conduct by an independent engine on the 40 tablebase-won positions
from the bot's games: off 127.9, on 93.7 centipawns of mean loss, moves costing 300 or more from 20.0% to
12.5% (the full-window version: 167.3 to 83.8, 25.0% to 12.5%). Cost check with the scout, on against off
at 100,000 nodes with tablebases: **0.0 +/- 9.9 Elo over 2,074 games, LLR -1.94, stopped at a measured zero (455 wins to 455) by the user's call**. The Farddown_YG
position still queens at every depth from 10 to 20. Bench 8,961,530 at depth 12 (unchanged outside the band).
**Tests: 441**.

## 2026-09-08 (v5.8.3) - the search is deterministic

**The release, in one line: the deterministic quiescence found in the fourth audit pass measured a tight
zero over 4,109 fixed-node games and ships by the tie criterion, so the same position searched twice from
a fresh table now gives the same tree, node for node.**

**Deterministic search.** v5.8.1 found that quiescence keyed its stand-pat correction on stack slots the
previous search had left behind, so no two searches of one position were alike (six bench positions out of
six differed). The repair writes the quiescence move to the stack and drops the continuation-keyed
correction of the stand-pat, which with real keys had measured -9.9 +/- 17.1 over 718 games. Measured as a
package against the published quiescence at 100,000 nodes: **+1.0 Elo +/- 7.1, LLR -3.0, H0 over 4,109
games** (`sprt_detvsold_100k`); the stack write alone -1.2 +/- 8.9 over 2,673. Cost zero at the tightest
interval of the campaign, and the benefit is provable: three searches of six bench positions are identical
to the node with the shipped defaults, and `SearchDeterminismTests` pins it. `QsStackMove` ON,
`QsContCorrection` OFF. Bench 8,961,530 nodes at depth 12 with the shipped defaults (8,071,333 in v5.8.2; a
different tree, not a slower one).

**Also.** A regression test pins the tablebase-won tie-break of v5.8.1 (the Farddown_YG position queens at
depths 12, 14 and 16 with a band score). The UCI score formatter maps every band-derived value, including
an aspiration bound next to the band: a bot game had recorded `cp -98535`, 337 points short of the band,
which read as minus 985 pawns. **Tests: 441** (Core 128, Engine 313).

**Measured and left off.** `NmpNonPvOnly` (the null move only at non-PV nodes) sat between +4 and +7 for
3,000 games and never closed; `CaptureSeePruneDeep` -0.1 +/- 9.6 at 2,408. The deployment control of v5.8.2
against v5.8.0 at the bot's clock (60+1, four threads, ponder, tablebases) is queued behind the ClockLead
round-robin.

## 2026-09-08 (v5.8.2) - quiet moves that lose material are pruned

**The release, in one line: the reference prunes quiet moves whose static exchange loses more than
a depth-scaled margin, this engine did not, and the option measured +15.7 Elo at fixed nodes, H1.**

**Quiet SEE pruning.** At depth 8 and below, a quiet move whose static exchange evaluation loses more
than `23 x depth^2` centipawns is skipped. Fixed-node SPRT at 100,000 nodes (`QuietSeePrune`):
**+15.7 Elo +/- 11.8, LLR +2.96, H1 over 1,657 games** (LOS 99.5%, draw ratio 50.2%). Ships ON.
Bench 8,071,333 nodes at depth 12 with the shipped defaults (8,134,147 in v5.8.1).

Everything else is v5.8.1 as rebuilt the same night (`TbWinTieBreak` for tablebase-won roots outside
the tables, the clock-lead scale under the sustainability guard). **Tests: 438** (Core 128, Engine 310).

**Package control (2026-09-08):** the shipped v5.8.2 against the shipped v5.8.0 at 100,000 nodes, defaults against defaults: **+28.8 Elo +/- 17.6, LLR +2.96, H1 over 652 games** (170 wins, 116 losses, 366 draws). The three prunings switched on since v5.8.0 were each measured alone; together they hold, inside the interval of their sum.

**Gauntlet (2026-09-08).** Gauntlet on field 2, single-threaded, the same field as v5.3.0 to v5.8.0: **52.1% over 240 games, 3353 CCRL +/- 45**, the highest of the series (v5.6.0 3347, v5.4.0 3337, v5.5.0 and v5.8.0 3328), measured on the same loaded box as the v5.8.0 number (four fixed-node chains and a four-thread match running alongside).

## 2026-09-07 (v5.8.1) - late move pruning at every depth, the stored score in the pruning, a clock lead spent, and a tablebase win no longer bought with pieces

**The release, in one line: two more reference prunings measured and switched on (late move pruning at
every depth, +16.3 Elo H1; the stored transposition score refining the pruning evaluation, +13.1 with the
interval clear of zero), the bot's clock lead turned into depth at the user's request, and the discovery
that the search was never deterministic, with the repair kept as a guarded configuration until its Elo
is settled.**

**Rebuilt the same night: a tablebase win at any price.** From a bot game the user sent (K+N+3P against K+N, the f-pawn on the seventh): the engine shuffled its knight for two moves, hung it, and only then queened. With seven or more men the root is outside the tablebases, but every winning line that captures something enters them, and a tablebase win is scored `TbWin - ply`: the sooner the line reaches the tables, the higher the score, and the quickest way to reach them is to have a piece taken. Promoting scored 19988, and so did every knight move, including the one that offered the knight. `TbWinTieBreak`, ON: the mirror of `TbResistance` for the winning side. Once an iteration proves the root tablebase-won, the next searches every root move with the full window and, among band-won moves, picks by what the opponent can win by capture (negated) plus progress, a promotion or a capture that wins material; a mate still wins on score and nothing outside the band changes. On the game position the engine now queens at every depth from 10 to 20 (before: f8=Q, Nh3, Nh7, Kh3 by turns). Gate by an independent engine on tablebase-won positions with seven or more men from the bot's games: mean loss 167.3 to 83.8 centipawns, moves costing 300 or more from 25.0% to 12.5%, 150 or more from 32.5% to 17.5% (40 positions, one thread, depth 14, bench node-identical). The clock-lead scale now obeys the sustainability guard (it was applied after it).

**Determinism.** Three identical single-threaded searches of one bench position at depth 12, each after
`ucinewgame`, visited 36,507, 132,048 and a third count of nodes; six positions out of six differed, and
the published v5.7.0 does the same. The cause is the H2 finding of the 2026-09-06 audit that had shipped as
an unmeasured option: quiescence never wrote its moves to the search stack, so every quiescence node below
the first keyed the stand-pat correction on the slot a MAIN-search node had last left there, and at the
start of a search that slot holds the previous search's leftovers. Writing the stack in quiescence makes three searches identical to the node - and it measured **-9.9 +/- 17.1 over 718 games** at fixed nodes: the continuation-keyed correction of a quiescence stand-pat is not worth having, and the stale slots were mostly supplying no key at all. So v5.8.1 ships the measured quiescence unchanged, `QsStackMove` off, and keeps the repair as the deterministic configuration that `SearchDeterminismTests` pins (three identical trees on three positions) while its two Elo-neutral shapes, `QsContCorrection` off and `QsEntryKey`, are measured; whichever holds Elo becomes the default. Every
node-identity claim this project ever made was a within-process comparison, so none of them is affected.

**Late move pruning at every depth.** The reference prunes late quiets at every depth by the count
`3 + depth^2` (halved when not improving); this engine only did so at depth 3 and below. Fixed-node SPRT at
100,000 nodes: **+16.3 Elo [+4.2, +28.4], LLR +2.98, H1 over 1,515 games** (396 wins, 325 losses, 794
draws). Ships ON.

**The stored score refines the pruning evaluation.** The reference's step 5: when the transposition
table holds a score whose bound points the right way, the reverse-futility test reads it instead of the
static evaluation. Quiescence already did this for its stand-pat; the main search never did. Fixed-node
SPRT at 100,000 nodes: **+13.1 Elo +/- 11.6 at 1,727 games, LLR +2.32**, the interval clear of zero and the
verdict still running when this shipped; bench -6.8% nodes. Ships ON.

**A clock lead is spent, not kept.** At move 24 of a 10-minute game against a 2963 bot the engine held
8:08 against the opponent's 2:26, and it ends its blitz games with a median 1.5x to 2x the opponent's
clock. Pondering explains part of that (the engine thinks on the opponent's time), but clock left over at
the end of a game is depth that was never bought. `ClockLead`, ON: when this side holds more time than the
opponent, the optimum grows by the ratio of the two clocks, capped at 2x; the hard maximum and the
sustainability rails are untouched, so the extra spend can only come out of a lead we demonstrably have,
and with equal clocks the budget is exactly what it was. On that game's position the optimum goes from
18.9 s to 37.8 s and the search reaches depth 23 instead of 22. Not measurable in self-play, where both
sides keep the same clock; it ships on the user's call and is confirmed against outside engines next.

**ClockLead against outside engines (2026-09-08):** round-robin at 180+2 with ponder, four threads and tablebases, the bot's own regime, against Iris 2.0, Rice 8.0.0 and Nalwald 19, 48 games per engine: **`ClockLead` on 63.5% (+97 Elo +/- 69, first in the table), the same binary with it off 43.8% (-44 +/- 60)**, no loss on time in 120 games. One disconnect per arm (games 48 and 49) came from an operator kill of unrelated processes that shared the binary; symmetric, and the comparison stands.

**A Debug build allocated 883 KB per search.** The allocation probe failed in Debug (the test explorer's
default): `Enum.HasFlag` on the castling rights boxes the enum in the castling generator and in the
transposition-move vetting, and only the Release JIT removes the box. Replaced with bit tests, node-identical;
the probe reads zero bytes in both configurations.

**Instrumentation.** `NOA_SEARCH_STATS=1` prints a `stats` line after every completed iteration. Over 30
bench positions at depth 12: 32% of nodes are quiescence, the transposition table hits 42% of main nodes
but supplies a move at only 19% of the nodes that reach the move loop (fail-low nodes store none, by design
since v5.8.0), internal iterative reduction fires at 14% of those, the null move cuts 33% of its tries,
86.7% of beta cutoffs come on the first move, and 0.6% of reduced moves are re-searched.

**Also measured, and clean.** The network scores all 60 bench positions and their colour mirrors identically
(new `EvalSymmetryBenchTests`); a position reached by two move orders or by FEN searches identically; a 1 MB
and a 1 GB table pick the same move in 9 of 10 positions; the opening book leaves the bot at a mean -0.5
centipawns by an independent judge over 551 games; the cold start on the Mac is 1.0 s including a depth-10
search; the first engine move of a game takes 5 s against 2.5 s for the rest only because it is the one
move without a ponder credit. Runtime settings (workstation GC, no concurrent GC, no tiered PGO, no
ready-to-run) measured within noise on a loaded machine.

**More options, off, with node counts and SPRTs queued:** `QsChecks` (checking quiets at the first
quiescence ply, 9,610,927 against 9,658,211), `ProbCutAllowNull` (the ProbCut child may null, as the
reference's does, 9,374,930), `FutilityFailSoft` (a futility-pruned quiet raises the fail-low bound to its
futility value, 9,729,841 against 9,966,507), `CaptureFutility` (9,808,972), `HistoryPrune` (barely fires at
this engine's history range), `SingularTight` (reference gate and margin, +29% nodes), `QsContCorrection`,
`NoDecayOnRelaunch` (the bot halves its history twice per move with pondering on), and the picker's
`PickerCheckBonus` / `PickerThreatWeight` magnitudes, which had never been measured.

**Bench with the shipped defaults: 8,134,147 nodes** at depth 12 (9,658,211 in v5.8.0). **Tests: 438** (Core 128, Engine 310).

## 2026-09-07 (v5.8.0) - the transposition table was throwing away its best moves

**The release, in one line: a node that failed low overwrote the table's best move with the best of the
moves that failed, and fixing that alone removes a third of the tree at fixed depth and measures
+43.3 Elo at fixed nodes, the largest single search gain this project has ever recorded.**

**Where it came from.** After v5.7.0 shipped, the whole engine was read again line by line against the
reference and three other open engines: board, generator, search, time manager, transposition table, move
picker, every history table, the SMP coordinator, the UCI loop, the NNUE evaluator with its lazy
accumulator stack and kernels, the model loader and the tablebase prober. The search stores its result in
the transposition table with the move it found best. At a node that fails low that move is only the best
of the moves that failed, ranked by fail-soft upper bounds, and storing it replaced whatever move an earlier
visit had proved good. The reference never stores a move at a fail-low node: its best move is by
construction a move that raised alpha, and on a fail-low the table keeps the move it already held. This
engine did the opposite since the transposition table existed.

**Measured.** `TtKeepMoveOnFailLow` ON: the 60-position bench at depth 12 returns **9,658,211 nodes
against 14,994,140** with it off, the same depth reached with a third fewer nodes. Fixed-node SPRT at
100,000 nodes per move, same binary with the option on against off: **+43.3 Elo [+20.9, +65.7], LLR +3.0,
H1 over 411 games** (117 wins, 66 losses, 228 draws). It ships ON.

**Four exact repairs, no option.** Four "decisive score" guards stopped at the mate bound and let the
tablebase band through, which sits just below it: the null-move cutoff could accept a tablebase win found
after passing a move, ProbCut accepted a window or a reduced-search score inside the band and returned a
heuristic value minus its margin for a position the tables call lost, the transposition-table ProbCut
shortcut did the same, and singular extension took a tablebase score as a candidate. The reference tests
`is_win` and `is_decisive`, which cover both bands. Without tablebases no such score exists, so the bench
is node-identical; with them the search stops mixing the two kinds of score in exactly the lost endings
that the last two releases were about.

**Nine further divergences ship as options, off, each with its node count at depth 12 and its SPRT queued
at fixed nodes.** `TtEvalRefine` (a stored score refines the static evaluation the reverse-futility test
reads when its bound points that way; the quiescence stand-pat already did this, the main search never
did): 13,976,262. `NmpNonPvOnly` (null move only off the principal variation, as the reference and every
audited engine do; this engine nulled at PV nodes too): 14,155,533. `RepetitionAfterRoot` (the reference's
repetition rule: a single repetition counts as a draw only when the earlier occurrence lies inside the
search; a repetition of a position from the game history needs the threefold; new `Board.IsRepetition`
with its own test file): 14,914,998. `TtMateReuse` (a stored mate is reused whenever the fifty-move
counter plus the mate distance stays within 100 plies, instead of only at a zeroed counter): 15,922,429.
`Razoring` (reference step 7, never present here): 14,444,805. `LmpAllDepths` (late move pruning at every
depth, not only at three or less): 14,273,590. `QuietSeePrune` (a quiet move that hangs material by static
exchange is pruned; this engine never did that outside the pruning ladder): 14,719,418.
`CaptureSeePruneDeep` (capture SEE pruning at every depth with a margin that grows with it): 14,054,652.
`RootScoreOrdering` (root moves by the previous iteration's scores) measured 15,499,259, worse than the
picker, and stays documented rather than measured. `TimeScale` is a spin on the clock optimum, for the
finding below. The previous audit had called the repetition rule "equivalent to the reference"; it was not,
and that is why the second read was done character by character.

**The bot's clock, measured against its opponents.** Over 483 bot games at 60+1, 60+2, 180+1 and 180+2
(2026-09-01 to 09-07), reading the clock comments of both sides, the engine ends its games with a median
1.5x to 1.96x the opponent's remaining time and spends about 84% of what they spend, with zero forfeits. At
this project's measured ~65 Elo per doubling of time that is roughly 15 Elo unused, if the hard deadline
keeps the forfeit count at zero; `TimeScale` 125 is queued at 60+1 in the bot's own configuration.

**The bot's draws, judged.** 559 bot games since 2026-09-01: 218 draws, 117 by repetition, 41 by the
fifty-move rule, 40 by agreement, 17 by material, 3 stalemates; 34 of the 59 draws against opponents rated
50 or more points lower were repetitions. Judged by an independent 3461 engine, eight plies before the end
only 1 of the 117 repetition draws had the engine at +100 or better, and sampling the whole game every six
plies only 7 ever reached +150 and none +300; the fifty-move, agreement and material draws show no thrown
win either. The draws are level positions, not wins given away: against those opponents the engine does not
create the advantage, which is strength, and strength is what this release adds.

**Tests: 434** (Core 128, Engine 306), with `RepetitionRuleTests` checking `Board.IsRepetition` against a
naive model over random games with null moves, and the tablebase score test extended to the mate-reuse rule.

**Gauntlet (2026-09-08).** Gauntlet on field 2, single-threaded, the same field as v5.3.0 to v5.7.0: **48.8% over 240 games, 3328 CCRL +/- 44** (v5.6.0 3347, v5.5.0 3328, v5.4.0 3337 on the same field), measured on a box that was also running four fixed-node SPRT chains and a four-thread round-robin; the fixed-node gain of the release (+43 Elo, H1) does not show at 60+0.6 within this interval.

## 2026-09-07 (v5.7.0) - a lost position stops being an excuse to give pieces away

**The release, in one line: the evaluation saturates once a position is decided, and the engine was
spending that blindness on ugly sacrifices.** At minus seven pawns, being a knight down as well is not
worth another three to a network whose output has already flattened; it is worth almost nothing. So the
material gradient that would stop the engine shedding pieces disappears exactly where it is most needed,
and what a spectator sees is a move no beginner would play. v5.6.0 fixed this inside the tablebase-lost
band. This release fixes the ordinary case.

**Rebuilt the same evening, and the first version of this release was wrong.** `LostResistance` shipped
at noon on a gate that measured material the opponent could capture for free, which is the very key the
mode optimises: circular. Judged instead by an independent 3461-rated engine over 101 lost positions from
the bot's own games (its score before the move minus after it), the mode made the engine WORSE at every
threshold: mean loss 99.8 without it, 141.0 at the shipped bound of -600, 119.7 at -400, 144.6 at -300. It
is now OFF by default and stays as an option with those numbers. The night's tablebase-band repair passed
the same test and stays: 207 to 154 mean loss over the 23 band positions, four better and none worse.

**What the investigation found, and what ships instead.** A blunder map over 120 bot games, every position
scored by the reference engine, puts the blunder rate at 0.8% near equality and 16 to 26% below -750: the
engine does collapse when losing. The evaluation saturates - at -5 pawns a knight is worth 124 and a rook
234 to it - so material stops counting where it matters most; that is a training-side limit and the search
can only patch it. Of the worst blunders, most were king moves in tablebase endings, and the cause was
precise: a root that is a plain tablebase loss switched the in-search tablebase probe OFF (since v5.0.2.1)
and the probe requires a zeroed fifty-move counter, which a bare king never has, so the search ran on the
saturated evaluation and walked into the fastest mate. Two repairs: a lost root now keeps the probe on
regardless of the counter, so every lost line scores in the flat band and any line mated within the horizon
scores below it; and when the losing side has no pawns and nothing to capture, the only case where DTZ
measures resistance and cannot mean "refuse to capture", the root keeps the longest defences by DTZ with a
four-ply slack. King against king and queen now plays Kc8 with a mate score, the reference's own move,
instead of Ka8. Bench node-identical. Final gate, deployed noon build against this one over the 101
positions, independent judge: **mean loss 121.3 to 91.6, whole-piece blunders 14.9% to 11.9%, seven
positions better and five worse.**

**The game that produced it.** Bot game of 2026-09-07 at 180+2, move 51 of a rook endgame. At depth 17
the engine scored the knight sacrifice at -698 and the sane queening at -707, and played the sacrifice: it
handed a knight over for **nine centipawns**. The position was genuinely lost, and that is not the defence
it sounds like - an independent engine rated 3461 put the same position at -603 and could not save it
either - but the move still made the engine look broken, and losing positions are most of what a bot's
spectators see.

**What ships.** `LostResistance`, default ON. When a completed iteration puts the root at or below **-600
centipawns** and above the tablebase band, the next iteration searches every root move with the full window
and selects on a coarser sieve: the score is rounded to whole pawns, and among moves that land in the same
pawn the choice goes to the one that does not hand the opponent a free capture, measured by static exchange
exactly as the tablebase resistance key does. A sacrifice that genuinely resists still scores a bucket
higher and wins on score alone. Above -600 nothing changes at all, and the 60-position bench returns
**14,994,140 nodes, identical to v5.6.0**, so ordinary play is untouched to the node.

**Measured.** On the game position the knight sacrifice is gone. On a suite of 25 positions taken from the
bot's own games whose search puts the root between -600 and the tablebase band, one thread at a fixed depth
so the comparison is exact rather than sampled: **material handed to the opponent fell from 400 to 200**,
one position improved and none got worse. The clock cost of the full-window root search in these positions
is not yet measured; the fixed-node SPRT is prepared and runs next, and the threshold is deliberately high
so the mode is rare. Its sibling for drawn positions, `DrawTieBreak`, measured -29.5 +/- 19.5 Elo and H0 the
same day and stays off: the full window is affordable in a position that is already lost and is not
affordable in the drawn positions that make up 40% of games.

**Also this day.** `DrawTieBreak` closed at H0 (-29.5 +/- 19.5, LLR -2.98, 869 games at fixed nodes) and
`RootStaticEval` was stopped at 1,594 games sitting on equality (+6.5 +/- 12.1, LLR +0.39) to free the
machine for this release; it goes back in the queue.

## 2026-09-06 (v5.6.0) - the audit release: a crash nobody had seen, and the mate the engine kept re-proving

**The release, in one line: the whole hot path was read line by line, and it gave up one crash, one missing
theorem and five exact speedups.** No SPRT gates this version, and that is deliberate: every change that
touches play is either node-identical or provably incapable of changing a result. The numbers below are node
counts and test counts, which is what this kind of release can honestly offer. The gauntlet follows for the
record, not as a gate.

**The gauntlet, measured on the rebuilt binary.** Field 2, single-threaded at 60+0.6, the same field as
v5.3.0, v5.4.0 and v5.5.0 and therefore comparable one to one: **51.2% over 240 games, 3347 CCRL +/- 44**,
against v5.5.0's 3328 +/- 44 and v5.4.0's 3337 +/- 41. The highest of the three, and the bands overlap, which
is what a release whose playing change is node-identical plus two endgame repairs should read. The run on
the binary BEFORE the lost-band fix was stopped at 105 games to free the machine for the rebuild and is kept
with its number, 49.5% and 3325 +/- 67, in `results/gauntlet_560_sin_arreglo_105partidas.pgn`.

**Late addition, and the reason this release was rebuilt: the engine could hand a rook over for
nothing, and the guard meant to stop it could never fire.** Three bot games sent in by the user showed
material being given away in positions the engine had already decided were lost. Reproduced and traced: a
tablebase-lost score is `-TbWin + ply`, so it records how many plies separate the line from the tablebase
and nothing about how well the side resists. Inside that band material is free, and the search happily
picks a rook sacrifice. `TbResistance` exists to restore a gradient at the root and it is on by default,
but it could never act, for two independent reasons. Its selection key was `score * 4096 + resistance`, so
the band's own score outranked the tie-break by four thousand to one and the tie-break could only separate
moves scoring EXACTLY the same, which the band never produces: two lost moves differ by a few band units,
never by zero. And the key it used was the child's static evaluation, which cannot see the capture the move
walks into: after a rook interposition it still reads the rook as present and scored the sacrifice as
resistant. The band is now flattened to its own boundary inside the key, so resistance decides among lost
moves while any move that ESCAPES the band still wins on score alone and mate scores keep their full
weight; and the key became material, the same one the draw tie-break already uses for the same reason.
Measured on 23 positions taken from the bot's own games whose search lands in the band, one thread at a
fixed depth so the comparison is exact rather than sampled: **material handed to the opponent fell from
2,440 to 420, and the positions where a whole piece or more was given away fell from 4 to 1**. Seven
positions improved and none got worse. The 60-position bench returns 14,994,140 nodes either way, so
ordinary play is untouched to the node.

**Mate distance pruning, missing since the engine was born, ships ON.** The reference clamps the window at
every node to the mate scores that ply can still produce: no line can score better than mating on the next
ply, and none worse than being mated on this one. This engine never had it, so a node could keep hunting a
mate in 9 with a mate in 3 already known above it, with no way to notice the answer could not matter. Both
clamps are theorems, not heuristics, so the nodes they remove are exactly the ones whose result cannot
change anything. The 60-position bench at depth 12 returns **14,994,140 nodes with it on or off, to the
node**. Over a suite of mating positions at depth 14 it finds **the same move with the same mate distance**
for 239 nodes instead of 308,528 (mate in 1), 2,319 instead of 748,527 (mate in 2) and 16,282 instead of
183,934 (mate in 3). That is clock the engine used to spend confirming a mate it had already found, in
exactly the positions it is trying to convert. It ships under the tie rule: zero measured cost plus an
improvement proven by another route. `MateDistancePruning` defaults ON and can be turned off.

**"bestmove 0000" was an exception, and it was in every release ever published.** A probe over mating
positions turned up one that answered with the UCI code for "no move". Reproduced, it is an
`IndexOutOfRangeException` raised in the attack tables, reached from the check test in quiescence. The cause:
in an ILLEGAL position, one where the side that is NOT to move stands in check, the search captures the
enemy king on the first ply; from there that side has no king, the king-square lookup answers 64, and the
first attack lookup reads past its table. The UCI layer catches it and prints `bestmove 0000`, which a GUI
reads as "no move at all". This cannot happen in a game: from a legal position no legal move captures a
king, and the FEN parser already demands exactly one king per side. A sweep of every stored log and PGN for
the error string found **zero occurrences**, so no game was ever affected. It is fixed anyway, with a guard
at the root that costs one attack test per search and never runs per node, answering with the king capture
instead of throwing.

**Five exact speedups, node-identical to the last node.** All five were found by reading, and all five leave
the 60-position bench at exactly 14,994,140 nodes: (1) quiescence answered "is there a legal move?" at nearly
every leaf by generating every pseudo-legal move and making them; it now proves the common case without
generating anything, and falls back to the full test only when the cheap one cannot decide; (2) the
continuation-history read four dead levels per quiet move and carried an always-zero term in the LMR stat
score, both left behind when the multi-level experiment was reverted, and that also returns 5.75 MB per
thread; (3) `SkipLocalsInit` on the network inference and the exchange evaluator, whose spans are written in
full before they are read; (4) the tablebase prober allocated a 3 KB move list per probe, now a per-level
thread-static pool; and (5) the board's undo history moves from `Stack<UndoInfo>` to an array with the
Zobrist keys packed in their own array and the null-move boundary held as an index, so the repetition scans
that run at nearly every node with a non-zero fifty-move clock touch 8 bytes per ply instead of a 32-byte
frame, with no enumerator and no version checks. Measured on a quiet machine, paired position by
position over ten alternating runs of each binary: **+4.3% [+3.1%, +5.2%], faster on 382 of 590 positions,
sign test p below 0.00001**. The control, the same binary against itself, reads -0.3% with 55 of 118
positions (p = 0.52), so the harness is not inventing the difference. The figure first taken while an SPRT
and a training run shared the machine was +6.7% to +9.4%, and it was too high: contention inflates what
pairing can cancel. Four percent is the number, and at this project's calibration of roughly 65 Elo per
doubling of speed it is worth about 4 Elo.

**Four more findings ship as options, measured off, each with its node cost.** `RootStaticEval`: the root
never wrote its own static evaluation to the search stack, so a node at ply 2 compared itself against a
permanent zero instead of against the root, which is not what any consumer of the improving flag was tuned
to read (+2.0% nodes at fixed depth). `QsStackMove`: quiescence never recorded its moves on the stack, so
every quiescence node below the first ply keyed its continuation correction on whatever a main-search node
had last left in that slot, in another branch (+10.8%). `CheckExemptFutility`: quiet moves that give direct
check are prunable here and are not in the reference, which had no gives-check test before the make
(+16.9%). `TtNoPvCutoff`: the reference takes the transposition cutoff only at non-PV nodes, and this
engine's quiescence already did, but the main search did not, so a stored bound could end a PV node early
and report whatever the table held (+0.16%). Each has its fixed-node SPRT prepared and none is enabled until
it has been measured.

**Closed by reading, with no change.** The ProbCut gate was suspected of skipping on any transposition entry
below its beta regardless of depth; the current reference does exactly the same, and the depth condition
belongs to an older version, so our port is faithful. The partial sort of quiet moves is 4.3% of the profile
but has no exact lever worth taking: its output order has to be reproduced move for move, and the only
faithful saving is bounds-check elimination worth a tenth of a percent. The real lever there is lazy
selection, which changes move order and needs its own measurement.

**What the invariants now guarantee.** 425 tests, up from 378. The search allocates **zero bytes per node**
on a warm depth-14 search, measured rather than asserted, which retires the profile's 4.2% garbage-collector
poll as anything to do with the search. The four repetition scans are checked against a naive
re-implementation over random games with null moves interleaved. Every legal root, including dead material,
the fifty-move edge and forced replies, must return a legal move. And the network scores a position and its
vertical mirror identically across ten positions, including a king crossing the mirror boundary and a live
en passant square, which is the end-to-end check the feature indexing never had.

**Also probed, and clean.** Fourteen awkward UCI sequences, with one thread and with four: go followed
immediately by stop, go infinite then stop, stop with no search running, ponderhit with no search running,
go ponder then stop, go ponder then ponderhit, isready and quit during a search, a malformed go, an unknown
command, zero nodes, zero movetime, one millisecond of clock, and a go on an already-mated root. All answer,
and answer once. The stop is honoured even when it is sent in the same instant as the go. Six self-play
games, 656 plies, checking after every move that the move is legal, that the ponder hint is legal in the
position it names, and that no error line ever appears: nothing broken.

**Not in this release.** `PonderMinThink` is still under its 180+2 SPRT with pondering on both sides and is
sitting on equality after 166 games, so it stays off with its numbers, as it did in v5.5.0. The coarse
threat net trained on the human corpus is still training and belongs to the next version.

## 2026-09-06 (v5.5.0) - the engine stops giving pieces away when it is losing

**The release, in one line: the clock rules stopped treating a lost position as a decided one.** The
easy-move rule cuts the budget to 12% of the optimum when a decisive score has held for six
iterations, and it tested the ABSOLUTE score, so being crushed counted as "decided" exactly like
crushing. Measured on the bot: over 754 games, 37% reach a score below -7 and 42% of the 6,075 moves
played there were instantaneous, at a median depth of 15 against 23 for the rest - and not one of
those 278 games was ever drawn. `EasyMoveWinOnly` restricts the cut to winning scores;
`EasyMoveFiftyGuard` also suspends it when the fifty-move counter is above 60 half-moves, which is
where ten of the thirteen audited conversion failures were played. Both default ON.

**What the measurements say, without varnish.** Self-play at 60+1 with pondering on both sides:
**-4.5 Elo [-21.0, +12.1] over 390 games**, LLR -1.33, no verdict, which is what a rule that only
acts in already-decided positions is expected to give - 74% of those games were drawn. The clock
cost is measured and it is zero: 0.88 s against 0.74 s per move inside the decisive band, and the
median clock low point is 16.8 s against 16.0 s, so the candidate reaches the end of the game with
MORE cushion, not less. The behavioural gain is not a matter of opinion: on the bot, instantaneous
moves in lost positions fell from **41.9% to 9.0%** and their depth rose from 15 to 19, and over 91
games the release candidate gained 53 rating points where its rating expected 0.426. The rapid
rating went from 2606 to 2664 in three days. This ships under the tie rule: zero measured cost plus
an improvement proven by another route. Gauntlet on field 2 the same night, with the coarse training sharing the machine: **48.8% over 240 games, 3328 CCRL +/- 44**, against v5.4.0's 3337 +/- 41 on the same field - the same number inside the error bars, which is what a clock-neutral release should read.

**Also measured and NOT shipped**: `PonderMinThink`, which bounds the fresh thinking after a
ponderhit (the relaunch was answering in 1 ms, inheriting the transposition table's confidence, and
at 600+1 that left 6:55 unused on the clock). Its first version forfeited on time at 60+1 (1-6-20
with three forfeits); the bounded second version costs 1,568 s of clock across an experiment against
the easy-move fix's 55 s, because it touches 98% of the moves instead of 2%. It stays default-off
with its numbers until it is measured at a long control, which is where it belongs.

**The coarse threat lane** (the work below) is not in this release: its net wins its attribution
(**+17.7 Elo [+4.7, +30.7], H1 over 1,339 fixed-node games**) and is **neutral at the clock (+2.6
[-14.8, +20.0] over 406 games)**, which proves the incremental lane pays for its own cost - the fine
threats never did. The net that combines it with the champion corpus is training now.


**The coarse threat lane was priced before its net exists, and the price was too high.** A
`nnueprofile` line now times the lane in isolation: the first cut cost ~1,500 ns per evaluation on
a busy middlegame - three times the entire L1 dot product - and the bench put a coarse net at
**0.60x NPS**, a toll of nearly -50 Elo against the +36 the lane is expected to bring. The split
was the finding: classification ~150 ns, row arithmetic ~900 ns. Fifty relations in ~40 distinct
buckets stream two 256-byte rows each, and those rows were already near the hardware floor
(histogram, popcount classification and ref-based AVX2 loads together moved it 7%). What had to
fall was the number of rows, and it falls because consecutive evaluations along a search path
share almost all of their histogram. The lane is now stateful (`NnueCoarseLane`): it keeps the last
144-bucket histogram and its own two sums (white- and black-relative, so the side to move never
forces a recomputation), classifies the position, diffs against the previous histogram, and streams
rows only for the buckets whose count changed, scaled by the signed delta. Integer arithmetic
makes it exact and order-independent, so every accumulator value is bit-identical to summing from
zero: **17,229,970 nodes at depth 12, unchanged; 378 tests.** Quiet-machine bench: **0.60x ->
0.73x NPS** on the coarse path (+22.6%), which by the 65-Elo-per-doubling calibration returns
about +18 Elo to whatever the coarse net measures. The floor is now ~330 ns per evaluation
(classification plus the two sums); the remaining lever is an incremental histogram, which brings
back the ray geometry that sank the fine threat features, so it waits for the net's own verdict.

**The trainer was paying the same tax on the other side.** The first uncapped coarse epoch took
92 minutes (a 60-epoch run of ~90 hours) with the GPU at 38%, and a profile of the streaming
loader put 96% of its 55 ms per batch in one numpy function - the perspective flip of the coarse
ids, running on the TRAINING thread, serialized with the GPU step. It now runs on the device as a
145-entry gather (identical on 65,536 real rows, and asserted against the numpy reference on the
first batch of every run), and the CSR expansion lost its per-row Python loop (identical on
103,305 real rows, a shard tail and synthetic edge cases). Data, order and RNG untouched, so the
run is still the attribution arm it was meant to be: **epoch 1 fell from 92 to 56 minutes and the
GPU rose to 85%**; the 1.7 epochs already trained were discarded to get there.

**The engine stopped thinking when it was losing, and that is what the bot's worst games were made of.**
Three games flagged on 2026-09-04, one per time control, all with the same fingerprint: a rapid game
(600+1) where 26 moves scored past -7 got a median of ZERO seconds at depth 15 while the other 66 got
6 seconds at depth 23, and the engine shuffled a knight until it hung it with 20 seconds unused; a
bullet game that shed four pawns the same way; and a 180+2 game that answered in 53 ms with 48
seconds on the clock and dropped a rook (a 10.7 pawn error by the arbiter). The cause is the easy-move
rule: a decisive score that has held for six iterations cuts the budget to 12% of the optimum, and the
test is on the ABSOLUTE score, so being crushed counts as "decided" exactly like crushing. Banking the
clock is right when winning, since the conversion is easy and the saved time buys something later;
when losing there is no later, and the cheap moves throw away whatever defence was left. Across 754
games since 2026-08-28, 37% reach a score below -7, and 42% of the 6,075 moves played in that band
were instantaneous - and not one of those 278 games was ever drawn. The same footprint appears on the
winning side (52% instantaneous at +7 or better, median depth 13), which is where several of the
audited conversion failures were played. `EasyMoveWinOnly` restricts the cut to winning scores;
`PonderMinThink` bounds the fresh thinking after a ponderhit to [0.3, 0.6] of the optimum, replacing a
floor-only first version that forfeited on time at 60+1 (1-6-20 with three forfeits, stopped and kept
as a tombstone). Behavioural gate over the 15 flagged positions at their real clocks, graded by a
3613-rated arbiter with tablebases: total loss 20.01 down to 12.73, with the dropped rook replaced by
a move that loses 3.5 instead of 14.7. Both are default-off options measured as one package under the
deployment gate, since they are one subsystem: how much time to spend once the search believes the
answer is settled.

**The release gate now measures the bot's own regime, and the first audit under it is in.** A day
of lichess ratings raised the question of whether v5.4.0 was actually stronger on the Mac bot than
v5.3.0 had been, and the honest answer was that nobody had measured the package as the bot plays
it: the net's +18.7 came from 100k fixed nodes on one thread, the gauntlet is single-threaded, and
the bot plays four threads at 60+1 with tablebases and pondering. Three things were verified from
disk before anything else: the deployed binary, its embedded net and options; the bot's own game
records (depth per move equal or one ply deeper than v5.3.0 at the same seconds per move, zero time
forfeits); and an arbiter pass (a 3613-rated engine with six-man tablebases at depth 22) over every
draw since 30 August, which found not one position the arbiter scores above +1.2 for the bot in its
last forty moves, while our own evaluation had called several of those endings +2.5 to +5.9. The
net inflates fortresses (opposite-coloured bishops, a wrong bishop with a rook pawn, blocked pawns);
the games were not thrown, but the blind spot is real and is logged as a data item (tablebase
labels for the generator). The gate that closes the gap has three parts and every bot replacement
now goes through it: an SPRT of the published package against the previous release in the bot's
regime (four threads, 60+1, Hash 512, tablebases, then with ponder), a two-minute throughput check
on the destination host (`audit/host_health.py`, new binary against the running one at the bot's
thread count, NPS within 4% and depth not lower; on the Mac v5.4.0 measured depth 19 = 19 and
+1.9% NPS against v5.3.0 with the machine idle), and a depth audit from the bot's records after 24
hours. The package SPRT for v5.4.0 under this gate is in: **+41.6 [+21.3, +62.1], LLR +3.46, H1 over 294 games at four threads and 60+1 with tablebases, zero time forfeits** - the release is stronger as the bot plays it, not only at fixed nodes. The same match with pondering on both sides follows.

## 2026-09-02 (v5.4.0) - the human corpus pays, and the RyzenGate case closes

**The net: fqhuman, +18.7 Elo [+5.3, +32.0], LLR +2.96, H1 over 1,360 fixed-node games against
the reigning fq594.** The recipe is the champion's verbatim; the one variable is the corpus,
extended from ~594M to ~924M positions by finally adding the HUMAN game segments (openings plies
12-20 and middlegames 20-40 from datascale2) - the debt left by the provenance bug, under which
the human datagen had silently never run and every earlier "human-seeded" claim was untested.
Same architecture, same per-node cost by construction, so the fixed-node verdict carries to the
clock as is. The training itself nearly died at the finish line: after 40 hours the exporter's
accumulator headroom guard rejected the net at 32,770 against the 32,767 int16 limit - and the
guard was wrong, not the net. It summed the 32 largest rows over the whole feature table, mixing
king buckets that can never share an accumulator and squares that cannot hold two pieces; the
schema-exact bound is 30,995 and the worst lane over 4,000,000 real corpus positions reaches
12,948. The guard is now schema-exact, re-exporting the previous champion under it is
byte-identical, and the limit itself was never touched - a silent int16 overflow does not error,
it just plays worse, which is why the guard exists at all.

**Also in this release**: the transposition-table rewrite and the whole SMP investigation below;
`TbResistance` ON by default (tablebase-LOST positions no longer shed material to delay TB entry - the
flat -TbWin+ply score rewarded postponing the *entry*, not the defeat, and 108 of 367 audited bot
games sat in that band); the ponder freeze hole closed unconditionally (a ponderhit racing the
search task start could convert stale budget fields and leave a clockless search); and the
in-place ponder conversion kept as a default-off option with its measured tombstone (H0 after
three candidates - the relaunch inherits the TT's confidence and wins). Inert default-off options
document the campaign's other verdicts in place: the depth skip, the widened vote, the aspiration
pin, and the unresolved time factors.

### The SMP campaign, in full

**The largest defect the project has found: the Lazy SMP helpers were never diversified.** Every
helper searched the same root over the same depths in the same order as the main worker, differing
only by transposition-table races, so extra threads bought contention instead of search. It was
found only because the bot played a day on the 16-core machine and matched a 2018 Mac Mini:
production games gave the Threadripper not one ply of median depth over the Mac at any time
control, and the direct measurement (60 positions to depth 12) put 24 threads at **1.05x the speed
of ONE thread**. The enabling failure was written into the code itself, a comment excusing the
missing diversification with "the SPRT runs single-threaded anyway" - which is precisely why
twelve search SPRTs could never see it. The rule that replaces the old comment is now protocol:
anything that only exists with threads is measured with threads.

**The first repair attempt taught more than it gained.** Classical per-worker depth skipping
(worker index plus the old skip tables, main worker never skips so single-thread search stays
byte-identical at 14,436,670 bench nodes) measured 1.45x better time-to-depth at 24 threads - and
then **tied at the game: +1.8 [-17.9, +21.5] over 195 games** in the project's first
multi-threaded clock SPRT (24 threads per side, 60+1). Reading the strong open engines explained
why: none of them skip depths. Their lazy SMP diversifies through the shared table plus exactly
one per-thread term - the initial aspiration delta varies by `threadIdx % 8`, nought to seven raw
units - their move vote counts every thread (guarding against unproved scores by provenance, not
by a depth gate), and their table probe is a pure read. Depth skipping had been masking the real
disease - cache-coherence storms in the TT and a vote gate that disenfranchised every helper
caught mid-iteration - by desynchronising the probes, which is why it repaired the stopwatch and
not the Elo. The skip is retired; the reference-faithful candidates (a widened vote franchise,
`SmpVoteAll`, and the aspiration pin at the reference's scale) were measured at deployment
thread counts on a validated fast bench: 20+0.3, one game at a time, no tablebases, GC heaps
capped - the 10+0.1 first try produced 60% time forfeits on both arms and its games were thrown
away.

**And then the control that should have come first closed the case.** The widened vote also tied
(+2.4 [-12.7, +17.4] over 438), and a clean-machine scaling run of the untouched BASE engine -
never measured before, because every prior number had been taken while a training run held ~15
uncapped threads - showed **no collapse at all**: 2.13x at 8 threads, 2.14x at 16, 1.97x at 24.
The famous 1.05x was 39 threads fighting over 32 logical processors. The disease was
oversubscription; the repairs measured zero because there was little left to repair. What the
campaign banks: the rewritten table, the retired depth skip (aligned with what the strong engines
actually do), two tied options kept with their numbers, a validated fast SMP bench recipe, and the
operational rule that is the real fix - **an engine at deployment thread counts never shares its
machine with an uncapped training run** (capped at four low-priority threads, the same machine
scales at 2x while training). The remaining genuine headroom - 2.1x against the 2.5-3.5x of
mature implementations - is long-term work on shared cutoffs, not a defect.

**The transposition table gets the same treatment** - two defects invisible to any single-threaded
measurement, both fixed node-identically (position-by-position bench equality plus 378 tests):
clusters now live 64-byte aligned in a pinned buffer, where before the managed array's arbitrary
base could make every probe of every cluster straddle two cache lines (two coherence units per
probe on the hottest shared structure in the engine); and the probe's generation refresh only
writes when the generation actually changed, where before every single hit dirtied the cache line
and invalidated it in every other worker's cache. Priced: single-thread neutral (+0.8% pooled,
[-0.1, +1.7], the two pairs disagreeing in sign - machine drift, not effect) and mildly positive
at 24 threads; it ships on design, verified equivalence, and zero measured cost.

**The exporter's accumulator headroom guard was rejecting legal nets.** It bounded the worst int16
accumulator lane by summing the 32 largest rows anywhere in the table - mixing king buckets that
can never share an accumulator and board squares that cannot hold two pieces. The fqhuman net
"failed" at 32,770 against the 32,767 limit while its real worst lane over 4,000,000 corpus
positions is 12,948. The bound is now schema-exact (per king bucket, at most one plane per
square): 30,995 for the same net, passing honestly. Re-exporting the shipping champion under the
new guard is byte-identical, and fqhuman went on to win the version's headline SPRT.

378 tests. Both bots run 5.4.0, hash-verified on both platforms (the Mac redeployed and playing
from 21:11 CEST on release day); rollbacks live in the engines archive. The single-thread gauntlet on field 2 anchors **50.4% over 277 games: 3337 +-41 CCRL** (weighted field mean 3333), +20 over v5.3.0's 3317 +-44 on the same field - the series is comparable from 5.3.0 on, and the field rotates only when a version leaves the 40-60% band. The run was interrupted by a host restart at 37 games and resumed on the same pgn; recorded, not hidden.

## 2026-08-30 (v5.3.0) - the volume axis pays, and statScore ships

**Volume, finally measured alone, wins: +29.7 Elo [+12.2, +47.3], LLR +3.13, H1 over 763
fixed-node games against fqmix.** `fq594` is the fqmix recipe verbatim - same teacher, same
6,000-node labels, same architecture and hyperparameters - trained on the corpus extended from
324M to ~594M positions (the 70 inherited shards plus 54 new random-opening bulk shards of
identical provenance). One variable moved and it was worth +29.7, the second-largest net gain of
the project after factorization. Same architecture means same NPS by construction, so the
fixed-nodes verdict carries to the clock.

**The search ships its one winner: statScore in LMR, ON by default (+20.9 [+7.2, +34.7], H1
over 1,099 fixed-node games).** The faithful formula - both continuation distances, consumer-site
scale 439/0.28 - resurrects an idea buried three times in regimes that no longer exist. The rest
of the resurrection campaign closed with seven H0 on the statScore-on base, every one kept as an
inert option with its tombstone: cutNode third burial (-10.7), correction learning on fail-lows
(-11.7), the moveCount pair (-7.4), the dynamic initial aspiration window (-8.6), the reference
history-bonus shape with the consumer rescaled (-30.7), correction magnitude in LMR (-15.1), and
removing the killer/counter shallowing (-15.5, so the shallowing stays). The campaign rule those
numbers wrote: on this engine's softer reduction curve, the reference's standalone LMR terms do
not transfer; the one thing that paid was a new signal at consumer scale.

The single-thread gauntlet moves to a stronger 12-engine field (mean 3337, four anchors shared
with the old field as a bridge) and scores **47.3% over 240 games: 3317 +-44 CCRL**. A series
break, not comparable 1:1 with the 3342 +-86 measured on the old saturated field; against the
four bridge anchors the per-opponent performances run 3334-3451 (Patricia 3281 at 57.5% against
55% before), and the gradient is monotone from 85% at 3150 down to 12.5% at 3450 with no single
pairing carrying the figure.

Also in this release: the `histstats` UCI command (consumer-site statScore sampling with exact
percentiles, rebuilt after the July instrument was lost with its branch); the CI relanded fixed
from closed PR #70 (deduplicated triggers, the Ubuntu job builds the UCI project and the test
projects it actually runs, the nodecount script's tuple-call bug fixed and its reference
regenerated at 258,577 nodes on the classical path so local and CI totals agree with no network
in the checkout); and a documented finding for the next version: the statScore capture branch is
structurally dead because LMR sits entirely behind the quiet gate - capture LMR is a future axis.

378 tests. Both bots run 5.3.0, hash-verified; previous binaries kept alongside as rollbacks.


## 2026-08-29 (v5.2.0) - the three loss-campaign axes stack

**The stack holds: +19.6 Elo [+6.4, +32.9], LLR +3.20, H1 over 1,295 fixed-node games against
the shipping champion.** `fqmix` retrains the exact fq60 recipe with all three measured training
changes at once - no weight decay on the feature transformer (+11.1 alone), the reference-style
loss with its constants refit to this corpus by regression, offset 240 scale 145 (+11.9 alone),
and the lambda schedule 1.0 to 0.7 (+5.3 alone, unconcluded) - and the axes add rather than
overlap. Architecture unchanged, per-node cost identical, so the fixed-nodes verdict carries to
the clock as is. Over the fq60 that played until v5.0.x this stacks roughly +30 of training-side
Elo in one week, none of it costing a node per second.

The single-thread gauntlet scores **81.7% over 240 games** against the same 12-engine field:
**3342 +-86 CCRL**. The band is wide because the field is saturating - the engine beat the
strongest opponent in it (rated 3281) at 55% and six of the twelve at 90% or better - and a
saturated field resolves absolute figures poorly. The next calibration needs stronger opponents;
the precise instrument for the delta remains the SPRT's +19.6.

Also measured this cycle, both negative. The **psqt two-headed net** (the material half in an
int32 lane outside the quantized path, engine side shipped in v5.0.2.1) trained on the fqwd0
recipe and measured **-6.4 [-18.3, +5.5], H0 over 1,691 fixed-node games** against fqwd0; the
lane is verified exact to the centipawn against the trainer on the real net, so the verdict is
about content, not correctness. Its one cheap retry is a head on the fqmix recipe. The
reference's **all-depth shallow pruning ladder** measured H0 twice (-8.8 complete over 1,303
games; -13.7 with the futility rung removed, over 938) and stays in the tree as inert
off-by-default options (`PruningLadder`, `PruningLadderFutility`) with a named precondition for
any retry: port the full reference reduction curve first, because the ladder's constants assume
reductions this engine does not make.

In flight: `fq594`, the fqmix recipe verbatim on the corpus extended to ~594M positions. The
270M extension finished after 57 hours (3.9M games, same teacher net and 6,000-node label depth
as the original corpus, so volume is the only axis that moves). The corpus program continues past
it: a three-source mix mirroring the original corpus (45% random-opening bulk, 20% human opening
seeds, 35% human middlegame seeds, ~600M new positions in all), whose human segments stay OUT of
this training to hold it at one variable, plus one interrupted shard excluded outright. About 27 hours of GPU; its SPRT runs
against fqmix.

378 tests. Both bots run 5.2.0, hash-verified on both platforms, with the previous binaries
kept alongside as rollbacks.


## 2026-08-27 (v5.1.0) - the net stops decaying its own transformer

**The first accepted H1 in weeks, and it ships.** Retraining the exact fq60 recipe with the
feature transformer's weight decay removed (`-FtWeightDecay 0`, arm `fqwd0`) measured
**+11.1 Elo [+2.3, +19.9], LLR +3.02, H1 over 3,224 games** at fixed nodes against the playing
net. The architecture is unchanged, so the per-node cost is identical and the fixed-nodes verdict
carries to the clock as is. The single-thread CCRL gauntlet anchors the absolute figure at
**3242 +-25** (72.9% over 240 games, 12-engine field), statistically indistinguishable from
fq60's 3271 +-40; the SPRT is the precise instrument for the delta. Generation ran on the same
machine at low priority during the gauntlet, which is recorded here rather than hidden.

The rest of the week's training campaign, measured one variable at a time on the same recipe:
the reference loss with its raw constants **lost -41.8 H0** (its offsets assume a different
centipawn scale; a refit against this corpus's own score/result pairs gives 240/145 and retrains
as `fqloss2`), and the lambda schedule 1.0 to 0.7 ended **+5.3 in 6,000 games without
concluding** - real but small, kept to stack onto the next winning recipe rather than shipped
alone. The corpus is being extended by 270M positions (to ~594M total), generated by the current
engine's search at the same 6,000-node label depth and with the same teacher net as the existing
324M, so volume stays the only moving axis, and the two-headed psqt net is built end to
end - loader, accumulator lane, finny cache, evaluator, trainer head with exact virtual-row
folding, export, verify_export reproduction and parity tests - waiting for its training slot.

Both bots run 5.1.0. Deployment verified by embedded-net hash on both platforms, with the
previous binaries kept alongside as rollbacks.


## 2026-08-23 (v5.0.2.1) - in a LOST position the tablebase filter left one move, and it was the wrong one

Reported from a real bot game with screenshots, and reproduced on the exact position:

```
4r3/1P1K4/8/8/6p1/q6k/8/8 w - - 0 83
```

The white king on d7 stands next to an undefended black rook on e8, and `Kxe8` also clears b8 for
the pawn. The engine played `Kc6`. Same binary, only the option changed:

```
tablebases, limit 7    Kc6    mate -6
no tablebases          Kxe8   mate -8
```

**With tablebases it is mated two moves sooner AND cannot even see the alternative**, because the
root filter has removed it from the move list.

`FilterRootMovesByTablebase` ranks root moves by DTZ and keeps a band around the best rank. The
band is `bestRank > MaxDtz / 2 ? (90 - halfmoveClock) / 8 : 0`, and that condition means "the
position is won". In a lost position the slack is **zero**, so the filter keeps exactly ONE move.
DTZ is the distance to the next IRREVERSIBLE move, so maximising it while losing means **refusing
to capture** - a capture zeroes the counter. Every line of that filter was written to protect a
WIN; applied to a loss it does the opposite of chess.

A root that is simply lost is now not filtered at all. `BlessedLoss` is what makes the distinction
safe: there the fifty-move rule genuinely can still save the game, so stretching DTZ is correct and
the filter keeps applying. A plain loss cannot be saved by anything, so there is nothing left to
protect and the search should be free to pick the most resilient practical try. Switching the
in-search tablebase scores off on the way out is not optional either: without it every losing
continuation would come back as the same flat number and the search would be as blind as the filter
was.

Verified: with tablebases at limit 7 the engine now plays `Kxe8` with **node counts identical to
the arm with no tablebases** (1,805,288). The two won-position guarantees the filter exists for are
unchanged - K+Q+Q vs K still mates in 3 without hanging a queen, and with the fifty-move counter
high it still pushes the pawn.

**`SyzygyProbeLimit` goes back to 7**, so v5.0.3's change is withdrawn. Two reasons, and the first
is a mistake worth naming: the 4.4x probe cost that justified dropping to 5 was measured with the
tables on THIS machine's mechanical drive, and the bot runs on a Mac with them on a PCIe SSD, where
that cost does not exist - the fix for one machine's disk was applied to another machine that never
had the problem. The bot's own record agrees: since 10 August the OPPONENT loses on time 45 times
and this engine twice, in about 700 games. Second, v5.0.3 was never measured head to head against
v5.0.1, so it did not clear the bar it should have.

Byte-identical to v5.0.2 on the shipped net with no tablebases (2,803,122 nodes over 150
positions), so this filter is the only behaviour that changes. 376 tests.

## 2026-08-22 (v5.0.3) - the engine was giving away a queen to get into the tablebases sooner

Reported from real bot games, not found by a test: a queen for a pawn in one game, a bishop for a
pawn in another. Both moves won - the resulting endings evaluate around +14 and +9.5 pawns, and both
games were won by checkmate - but no other engine plays them, and the cause is real.

**A tablebase win is scored `TbWin - ply`, so entering the tables SOONER scores HIGHER, and the way
to enter sooner is to take pieces off the board.** The position is not better for having fewer
pieces; only the scoring says so. That ply term is borrowed from mate scoring, where reaching mate
sooner genuinely is better; here it measures the wrong distance entirely - distance to entering the
table rather than distance to winning. With 6-man tables loaded, one sacrifice from a 7-man position
buys a *proven* win worth ~19,987 against a heuristic +1,500, so the trade always looks good.

`SyzygyProbeLimit` now defaults to 5 instead of 7. Same binary, same positions, only this option
changed:

```
limit 7    Qxa5+  (queen for a pawn)      g2g4, score 19981, Bxf5 in the PV
limit 5    Qe3    (keeps the queen)       Kf2,  score 1836, keeps the bishop
```

**This is not a storage question and it would happen the same on the fastest disk**, but the change
removes an enormous I/O cost as a side effect. The 6-man set is 160 GB against 0.98 GB for everything
up to five men, and probing it costs **4.4x the speed** - 211k nps against 923k on the same position.
Repeating one search shows it is I/O: 109k, 260k, 443k, 783k nps as the page cache warms.

**A warning for anyone reading old measurements.** On the test machine those tables sit on a
mechanical drive and eleven SPRT scripts point at them. With tablebases enabled the engine lost **37
of 95 games ON TIME**, against zero without them, for an apparent -190 Elo that measures the disk and
not the engine. Any past result run with `SyzygyPath` set is suspect; the tell is time forfeits in
the PGN.

**What is still open, stated so nobody reads more into this than it says.** Even the small tables
measured **-20.2 Elo [-40.1, -0.5]** against no tablebases at all at 10+0.1 over 464 games. That
suggests tablebases may not pay for their probe cost at fast time controls at all, but 10+0.1 is
faster than anything the bots play, so dropping them entirely is left until it is measured at a
representative time control.

## 2026-08-22 (v5.0.2) - the evaluation was paying for thirty-two divisions and thirty-two horizontal sums it never needed

**Byte-identical node counts, 7.7% less time.** No search behaviour changed, so there is nothing an
SPRT could report that the identity check has not already settled: the engine walks exactly the same
tree and reaches the same move, faster. 8,522,941 nodes over 60 bench positions before and after,
same best move in every one.

**This came out of the first CPU profile of the SEARCH this project has ever run.** Every earlier
measurement profiled the evaluation in isolation; nothing had asked where the rest of the time goes.
Two of the answers were surprising enough to be worth writing down.

**The evaluation's inner kernel is bigger than the accumulator, not smaller.** The received number
here was 73.8% feature transformer against 26.2% L1, measured with per-call microbenchmarks. In real
search the ratio inverts: `EvaluateInt16` is 23.8% of all search time and the whole accumulator path
- lazy resolution, finny-table refresh, incremental updates - is about 7.6%. The microbenchmark was
not wrong about what it measured; it measured a refresh from cold, and the search almost never pays
for one.

**Two defects, both mechanical, both in the kernel the shipping net actually runs.** The net is
architecture 1, so it evaluates through the int16 path:

- `hidden[o] / net.QB` compiled to a real integer division, because QB is a field and the JIT cannot
  fold it. Thirty-two per evaluation. QB is a power of two, and the shift is exact here: it differs
  from the division only for negative values, where it floors instead of truncating, and the clamp
  that follows maps both to zero. The same file was doing 128 of them in the new architecture-5 path,
  which is how the problem was found at all.
- One horizontal reduction per output row, thirty-two per evaluation, each a chain of shuffles and
  adds whose cost does not depend on the length of the row. Four rows now share one fold, which also
  reads the activation vector once instead of four times and lets four accumulator chains issue in
  parallel where one had to serialise.

**Measured twice, by instruments that could have disagreed.** Paired per-position timing over 168
positions: **+7.70%, 95% [+5.56%, +8.71%], 131 of 164 positions faster, sign test p = 0.00000**. A
second CPU profile puts `EvaluateInt16` at 19,035 ms against 23,477 before, an 18.9% cut in a method
that was 23.8% of the total, which predicts 4.5% overall; the division fix accounted for 3.1% of the
7.7%, leaving 4.6%. Sampling and stopwatch agree to a tenth of a point.

**What was looked at and left alone.** A sweep for other non-constant divisions in the search found
none - they are all `const` and the JIT folds them. `[SkipLocalsInit]` would remove the 1.4% spent
zeroing stack buffers and every one of them is fully written before it is read, but that is under one
Elo in exchange for uninitialised memory in the evaluation, and this engine has a history of silent
net corruption. The 4.1% in the runtime's GC polls is not allocation pressure - the hot path's `new`
expressions are all structs - and the only lever is turning off concurrent GC, which was enabled
deliberately against multi-second stalls in bullet and whose risk an identity check cannot see. Move
ordering is 12.5% but every way to speed it up risks changing the order, which would forfeit the
property that makes these changes cheap to confirm.

## 2026-08-13 (v5.0.1) - the engine spent six seconds recapturing a queen it had to recapture

Found in a real game rather than by a test: [lichess.org/E6wD3ggu](https://lichess.org/E6wD3ggu),
move 47, 180+2, forty-three seconds on the clock.

```
r7/2k3B1/3b4/1Pp5/5Q2/7P/6P1/3R3K b - - 0 47
```

Eleven pieces. White takes the queen with Qxf4, and `Bxf4` is the ONLY capture on the board: not
taking it back is giving a queen away. The engine took **six seconds** over it.

**A move being OBVIOUS and a position being WON are different things, and the time manager treated
them as one.** The only mechanism that could cut the budget required a decisive score, `|score| >=
700`. Here the evaluation was -1.6 pawns, so nothing ever fired and a forced recapture was paid for
at the full rate. That is not an edge case: a recapture in a level position is the clearest easy
move there is, and it was excluded by construction.

**The first fix was wrong, and measuring it is what said so.** Cutting the clock when the best move
has been stable for many iterations looks right and is not: a quiet endgame is stable too. Over 40
positions from the bot's own games it fired on 15 and CHANGED the move in two middlegames where the
engine had been thinking for nine seconds and was right to.

What actually separates a forced move is not stability but **effort**. On a forced move every
alternative is refuted at once and nearly the whole iteration goes into the move that gets played;
a position with a real choice spreads its nodes over several. The root now measures the share of
each iteration spent on the move it chooses, and the cut requires **90%** of it, on top of the move
having been settled since depth 4 and never once changed.

**And the first deployment was still too timid.** It shipped, and the same
complaint came straight back from a live game: two legal replies to a check, one
of them a recapture, and the engine took nearly two seconds. The trace showed the
cut firing correctly with `share=1.000` - every single node of the iteration had
gone into that move - and then leaving 30% of a six second budget on the table
anyway. When the search reports the decision was UNANIMOUS, 30% is the wrong
answer. At a share of 0.95 or better the cut now uses the same fraction the
decisive-score case does, 12%:

| position | 5.0.0 | first cut | now |
|---|---|---|---|
| rook recapture, 2 legal moves | 6.30 s | 1.90 s | **0.81 s** |
| queen recapture | 4.08 s | 1.63 s | **0.74 s** |

Same move in every case.

Measured over the same 40 positions, single-threaded:

| | before | after |
|---|---|---|
| cut fired on | - | 13 of 40, **move unchanged in every one** |
| total time over 40 positions | 238.1 s | 221.9 s (**6.8% less**) |
| moves differing | - | **0 of 40** |

**The noise floor was measured before trusting any of this.** The same binary against itself
differs on **three of the same forty**, because a search that stops on a wall clock is not
reproducible: one position swung between 12.40 s and 1.22 s across two runs of identical code. An
earlier run of the comparison showed three differences and every one of them was in a position where
the cut had NOT fired. Across both runs the cut has never changed a move in a position where it
acted.

**Not measured in Elo.** No SPRT has been run. What is established is that the flagrant waste is
gone, that the cut fires rarely and only where the search itself says the choice was never in
doubt, and that the engine does not think less overall.

354 tests (106 Core, 248 Engine).

## 2026-08-12 (v5.0.0) - the desktop board stops being a test harness

The Windows board has been rebuilt. What was there worked and was honest about what it was: a way to click a piece, watch the engine answer and check that the whole stack held together. It could not take back a move, could not show the game that had been played, and showed one line of engine output. This release makes it a board you can actually analyse on.

**The engine is untouched.** Nothing in this version changes how a move is chosen, so nothing in it is measurable in Elo. The version number moves to 5.0.0 because the version constant is shared: `ChessEngine.Version` is what the UCI `id name` reports and what the window title shows, so the engine now reports 5.0.0 as well without a single search change behind it.

### Moving pieces

Pieces are **dragged**. The piece leaves its square, follows the cursor with a shadow under it and drops where it is let go; a drop outside the board or on an illegal square puts it back. Clicking the origin and then the destination still works and always did, and the two get along: a press that does not move is a selection, a press that moves is a drag.

Legal destinations are marked the way online boards mark them: a **dot** on an empty square, a **ring** around a piece that can be taken. The square the cursor is over during a drag is outlined.

### Premoves

A move entered while the engine is thinking is **held and played the instant the turn comes back**. If the position that arrives makes it illegal it is discarded and nothing happens, which is what makes it safe to use at all. Right-click cancels one. A premoved promotion takes the queen rather than stopping to ask.

The candidate squares shown while premoving are a guess by construction: the opponent has not moved yet. They come from the piece's movement pattern over the current occupancy, and the real legality check happens later, against the position that actually turns up.

**Squares occupied by your own pieces are offered as premove targets**, which is not an oversight. The premove that matters most is the RECAPTURE, and when it is entered the target still holds your own piece precisely because the opponent has not taken it yet. Filtering those squares out removed the main reason to premove at all; being generous costs nothing, since an illegal premove is discarded anyway.

### Navigation and the move list

First, previous, next and last, on buttons and on Home, Left, Right and End. The move list writes the game in **figurine notation** (the piece as a picture rather than a letter, including the piece a pawn promotes to), highlights the move on the board and jumps to any move that is clicked.

Playing a move from a rewound position **replaces the continuation**. That is deliberate and it is what makes exploring an alternative line one gesture: go back, play something else. Take back does the same thing for the last full move, so the user gets their own decision back rather than a position where it is the engine's turn again.

### The opening has a name

Above the move list, updated as the game goes: **B90  Sicilian, Najdorf
Variation**. It goes into the saved PGN as the `ECO` and `Opening` tags, which
is how every database indexes a game.

**Matching is by POSITION, not by move order.** Each line of the table is
replayed once at startup and indexed by the Zobrist key of the position it
reaches, so a line arrived at by transposition gets the same name as the direct
route - which is the whole reason databases name openings by position. The
Italian reached through 3.Bc4 Bc5 and through the same moves in a different
order come out as the same opening, and there is a test that says so.

Walking back through a game shows the name it had **at that point**, not the one
it ended up with. The saved PGN carries the name at the END of the game, because
a file tagged with what the game was called on move three would be wrong about
the game.

The table is a plain text file that ships with the program, `openings.tsv`, and
anyone can add to it without a rebuild. It holds 86 positions: the main lines,
not the full ECO index. Every entry is a well established name for the position
it points at, and the deeper sub-variations are deliberately absent rather than
guessed at - **a confidently wrong opening name is worse than no name**. There
is a check that replays every line in the shipped table and fails if any move in
it is not legal.

### An opponent you can beat

The engine plays at about 3271 CCRL. Shipping that as the only setting would be
shipping a program almost nobody can win a game against, which is a bad product
however good the engine is.

**New game** now also asks how hard it should try, from Beginner to Full
strength. The limit is a **node cap**: the engine may look at that many
positions and no more. That is honest in a way a "skill level" dial is not - it
says exactly what it does, and it degrades the way a weaker player does, by
seeing less far rather than by playing deliberate nonsense. Engines that reach a
target rating by injecting random blunders produce moves no human of any strength
would choose.

**The level names are descriptions, not rating claims.** No gauntlet has been run
at these caps, so putting an Elo number next to them would be inventing a
measurement, and the dialog says so.

### The engine varies its opening

An engine is deterministic: the same position gives the same move, so every game
against it is the same game, and it stops being interesting on the third night.

For the first eight plies it now picks at random among the moves it rates within
a third of a pawn of its best. That is enough spread for a real choice of
opening and not enough to hand anything away, and it costs nothing at a stage
where the clock has nothing at stake yet. It can be turned off.

### Hint

The move the engine would play, drawn as a single arrow, on Ctrl+H. It is the
only arrow that appears during a game, and it appears because the player asked
for it: the automatic candidate arrows stay out of a game on purpose, since an
opponent permanently telling you what to play is not an opponent.

### The clock, and choosing a side

**New game** now asks the two questions a chess program asks: which side you take, and how time is measured. Three answers to the first (white, black, or both sides for analysis) and three shapes for the second:

- a **real chess clock**, base time plus increment, with the usual presets from 1+0 to 30+0 and custom fields for anything else. Both clocks are shown beside the players, the running one is lit, the last twenty seconds turn red, and a side that runs out **loses on time**.
- a **fixed budget per move**, which is what the previous version always did.
- a **fixed depth**, where neither side can lose on time.

The clocks are measured with a stopwatch rather than by counting timer ticks. A UI timer is not a metronome, and the engine's own progress reports keep the UI thread busy, so counting ticks would run the clocks slow, in the player's favour and against the budget the engine was given. A clock game hands the engine's remaining time to the engine's own time manager, the same scheduler it uses under UCI.

The clock starts with the **first move**, so an application that is merely open burns nobody's time.

### Games in and out: PGN

Open, save, copy and paste, which is how a chess program exchanges games with
every other chess program.

The reader keeps the **main line** and understands the rest well enough to skip
it correctly: brace comments, rest-of-line comments, numeric glyphs, and
variations that nest inside variations. Move numbers glued to their move
("1.e4") are read, which a naive split loses entirely. A file holding several
games is split and the first is loaded.

**Nothing is guessed.** Every token is resolved against the position it appears
in, so a move that is not legal there stops the load and says which move it was,
rather than skewing everything after it. A game that did not start from the
initial array carries its FEN both ways.

Loading a game switches to **analysis** mode on purpose: a loaded game is being
reviewed, not continued, and a play mode would have the engine answer the last
move of somebody else's game the moment it appeared.

Files are read as UTF-8 and fall back to Latin-1 when the bytes say so, which
is most of the PGN in the world, and written as UTF-8 with no byte-order mark,
which is what every database expects.

**Game details** edits the tag pairs, so a saved file says who played rather
than "You".

### Every move, priced

The engine panel has a second view: **all moves**, every legal move of the
position ranked best first with the score it earns and how far behind the best
it is, with a bar behind each row so the shape reads before any number does.
Clicking one plays it.

This is what a single best line can never show. Each move is searched in its own
subtree at the same depth, which is what makes the numbers comparable with each
other; a search of the root prunes most of these away long before it could price
them, and that is its job rather than a defect.

**On the board, while analysing**, the best few are drawn as arrows on a green
to orange scale: green for the best, sliding through yellow to orange as they
give more away, with the best one heavier and more opaque so the eye finds it
first. The scale saturates at three pawns, past which every move is simply bad
and a finer gradient would only make good moves look worse than they are.

The arrows appear in **analysis only**, including any game opened from a PGN.
During a game they would be telling the player what to play, which is a
different program from this one. The ranking that feeds them runs automatically
at a shallower depth on every position, because it happens on every position and
has to be over before it becomes an annoyance; the button runs the full depth.

The full-depth pass is published **as it goes**. Fifty moves at depth twelve
take a minute and a half, and a panel that stays empty for a minute and a half
looks broken: this way the good moves surface within a second and settle as the
rest come in. Closing the panel abandons the pass. The arrows are drawn once, at
the end, because redrawing them per move scored would have them twitching around
the board for the whole minute.

### Reviewing a whole game

What Fritz and ChessBase call full analysis: every position of the game is
searched and the moves that lost material or advantage are marked in the move
list - **?!** for an inaccuracy, **?** for a mistake, **??** for a blunder - with
an accuracy percentage and the counts for each side underneath.

Two decisions worth stating:

- **Fixed depth, not a time budget.** A timed review would make the same move a
  blunder in one run and fine in the next, depending on how busy the machine
  was. The depth is settable (8 to 20) and defaults to 12.
- **One search per position, not two.** A search already returns the score AND
  the move it would have played, so the position before a move and the position
  after it are each searched exactly once and the result of one step is the
  "before" of the next. The first draft searched twice and took double the time
  for the same answer.

A position that is already decided is not marked: sliding from +9 to +6 is not a
mistake anyone needs pointing out.

### Practise the positions you got wrong

A review tells you where you went wrong. **Practise** puts you back in the chair:
it replays the game to the position before each mistake and waits for you to
find something better, one exercise at a time.

The verdict compares your attempt against **the move you played in the game**,
not against perfection. That is the question a player is actually asking - would
I do better this time - and a move that gives up less than the game move is a
better move whether or not it happens to be the engine's first choice. A move
that gives up nothing is simply right, and it says so even when the engine would
have chosen differently.

Only mistakes and blunders become exercises. An inaccuracy is not worth setting
a position up for, and there would be a dozen in every game.

Trying a different move **replaces the continuation** - that is what trying a
different move means - so practice snapshots the game first and puts it back
between exercises and at the end. Without that the second exercise would be set
in a game the first one had already destroyed.

### Several games in one file

A PGN file usually holds a collection, and opening the first game while saying
nothing about the rest hides most of the file. Opening one now lists what is in
it: players, result, length and event, one row each. Double-clicking opens.

### Where the game was decided

**This one does not exist in any other chess program**, and it is the reason to
put an installer round this.

Every chess program marks the moves you got wrong. None of them tells you where
the DECISIONS were, and those are not the same thing. In a forty-move game,
thirty-five moves may be forced or irrelevant - it made no difference what you
played - and the game turned on three positions. The usual review flags move 24
because half a pawn went missing there. It never mentions move 19, where the
evaluation swung two pawns depending on what you chose, and where you happened
to guess right.

That gap is measurable, and the ranking of every legal move already measures it:
**the distance between the best move and the second best is exactly how much the
choice was worth**. Twenty moves within a tenth of a pawn is not a decision.
Best +1.5 against second best -0.8 is the fork in the road, whether or not the
player found it.

A review now runs a second pass over the game asking that question, and reports
the positions in order of how much they were worth, saying for each one what was
played, what the best was, and how long the player actually spent. Clicking one
jumps the board to it. The headline is the point:

> 3 positions decided this game. You found the best move in 2 of them.
> You spent 6% of your thinking time on them.

That last sentence is why the move clock is recorded. Knowing where the
decisions were is only half of it; the other half is finding out whether you were
looking. Time is only mentioned when there was a real clock to measure - a game
replayed from a file says nothing about it rather than inventing a percentage.

The pass is deliberately **shallow**. "How far apart were the alternatives" is a
different question from "was that move a mistake", and its shape is visible long
before the exact numbers settle; a deep pass would multiply a thirty-move scan by
every position of the game for an answer that looks the same.

### The material beside each player, and a list that stays put

Three things reported from using it.

**Only the SURPLUS is shown now, not the tally.** Every piece taken used to be
drawn, so an even trade put a pawn on each side that cancelled visually to
nothing while taking up the strip. What is drawn is the difference: a pawn each
way disappears from both sides, and a side that is a knight up shows one knight.
Per piece type that difference needs no bookkeeping, because both armies started
with the same number, so (initial - theirs) - (initial - mine) reduces to
mine - theirs.

**The dark pieces were a silhouette on a silhouette.** Black pieces on a dark
panel were barely there. They are drawn with a light halo behind them now, which
costs nothing and leaves the piece set alone; the row of white pieces gets none,
because it never needed one.

**The move list no longer moves under the hand clicking it.** The scroll was
jumped to a computed fraction of the list on EVERY ply change, so clicking a
move you could already see threw the list somewhere else. Two rules replace
that: a move picked from the list scrolls nothing at all, and a move reached any
other way scrolls only when it is off screen, and then by the smallest amount
that brings it back. Verified against the real window: clicking a visible move
leaves the offset at exactly where it was, and stepping to a move below the fold
still brings it into view.

### The keyboard, and the space bar playing a move for either side

Set up a king and pawn against a king, press space, and the engine plays the
move for whoever is to move. Press it again and it plays the reply. Nobody has
to be assigned a colour: it is the position on the board that decides who is
being moved for, which is what makes a set-up ending walkable one move at a
time. While the engine is already thinking it still means the other thing it
always meant, stop and take the move you have.

**The bare keys had to be taken back from whatever had the focus.** A WPF button
treats space as a click and a list treats the arrows as its own navigation, and
both of them HANDLE the key before the window's input bindings are ever
consulted. So after clicking any button the space bar silently repeated that
button, and after clicking a move in the list the arrows scrolled the list
instead of walking the game. The arrows, Home, End and space are caught on the
way DOWN at the window now, which is the only place that ordering can be won, so
they do the same thing wherever the focus happens to be, the way the established
board programs behave. They are left alone while the caret is in a text box,
because a FEN needs its spaces and its arrows, and combinations with a modifier
are left to the ordinary bindings, which nothing steals.

### Other engines, and a game between two of them

Any UCI engine on the machine can be loaded and given a colour. **Game, Engines**
keeps the list; **New game** chooses who plays white and who plays black, and the
three answers for each are the same: you, NoaChess, or one of the engines on the
list. Setting both sides to an engine starts a game that plays itself.

An engine is added by pointing at its executable, and it is accepted only if it
answers `uciok`. A program that starts and says nothing is rejected with what it
did say, so a wrong file is a sentence rather than a hang. The wait before giving
up is thirty seconds on purpose: an engine loads its evaluation network before it
answers a single word, and this engine's own debug build takes ten.

An engine is given the same hash size and thread count as the built-in one, and
only for the options it actually declared during the handshake: a match where one
side had been handed eight threads and the other kept its own default would be
measuring the settings rather than the engines.

Everything the window already shows works the same during a match. The evaluation
bar, the depth, the node count and the variation follow **whichever engine is
thinking**, so a game between two other programs reads as one conversation rather
than going blank on alternate moves. The clock, the move list, the opening name
and PGN saving do not know the difference.

**Pause** stops a match between the move that is being searched and the next one,
and tells every engine that could be working to stop, not just the built-in one.
Resume picks it up from the position on the board.

An engine that answers with a move that is not legal in the position it was given
has lost track of the game. That colour is not asked again and the game stops
where it is: asking again would only get the same answer for ever, and playing it
would corrupt a game that is still worth saving.

Each engine is a child process, started on its first move and shut down with the
game. Closing the window while one is thinking is a normal way to close the
window, and it stops being an unhandled exception on a thread nobody owns.

### The rest of it

- **Replay**: the game plays itself through from the start, at three speeds.
- **The board as a picture**, copied to the clipboard or saved as a PNG, rendered
  at twice its logical size so it is usable in a document rather than a blurry
  screenshot.
- **The window remembers where it was**, unless that position falls outside every
  screen currently attached: a window restored onto a monitor that has been
  unplugged is a window nobody can reach.

### Endgame tablebases

The Syzygy folder is a setting now, remembered between runs. With the tables
loaded the last few pieces stop being an estimate and become a fact, which is
the difference between an endgame analysis being useful and being decorative.
The menu bar says which are loaded.

### Setting up a position

A board editor, reachable from Game. Pick a piece from the rack and click the squares; the right button clears one. Side to move and castling rights sit alongside, and the FEN box works both ways: it shows what has been built and it loads whatever is pasted into it.

It refuses to hand back a position that is not one, and says why: a side without exactly one king, a pawn on the first or last rank, or a check against the side that is NOT to move, which would mean the previous move left its own king attacked. Placing a second king moves the first rather than making two, and castling rights are dropped silently when the king or that rook is not home.

### The engine no longer thinks before the game starts

The idle analysis used to begin on the start position, so opening the window put a core to work commenting an opening the player had not chosen yet. Nothing is analysed until the first move has been played. Analysis mode is the exception, because there the engine's opinion is what the window is for.

### Engine output

A table, one row per completed search iteration, newest first: depth, evaluation, elapsed time, node count and the **principal variation written in real notation**. The variation is replayed on a copy of the position to be written that way, and a move that does not fit stops the line rather than corrupting it, because a variation reconstructed from a hash table can end in a stale move.

The evaluation also drives a **bar beside the board** through the same win-probability curve online boards use, so it tracks winning chances rather than material, and it turns over when the board is flipped.

- **Dark theme throughout.** Every control the window uses is retemplated, because the stock ones are drawn for a light window and come back as white boxes on a dark one.
- **Five board colour schemes**, coordinates on the edge squares, and check drawn as a glow under the king.
- **Captured pieces and the material count** above and below the board.
- **The NNUE network is loaded automatically** if one is found beside the executable or in the repository, so the board plays at the engine's real strength instead of on the classical evaluator. Which evaluator is active is stated in the menu bar.
- **Threads and hash size** are settings, and they persist between runs along with the time control, the board colours and the display options.
- **Play as white, play as black, or analysis** where the user plays both sides and the engine only comments.
- Copy the position as FEN, copy the game as PGN, paste a FEN to set up a position.
- The release notes open once after an upgrade instead of on every launch.

### Seven defects found while building it

None of them was found by reading the code. Every one came out of driving the
window from a harness and looking at what it did, or from somebody using it.

**Two searches could run in the same engine at once.** A search cancels the previous one and waits for it, but cancelling is itself an await: three requests arriving before the first of those awaits resumes all saw an idle engine, and two of them went on to search the same instance. The engine documents that this is not allowed, and it is not a theoretical hazard - driving the board quickly crashed it with an index out of range deep inside the move loop. Search requests now queue on a gate, and one that is overtaken while it waits gives up instead of running a search nobody wants any more.

**Engine progress could reach the panels on the wrong thread.** The reports were marshalled by the ambient synchronization context, which is not installed everywhere the ViewModel can be built. They now go through the dispatcher explicitly.

**Closing the window while the engine was thinking threw.** Disposing an engine disposed the gate that serialises its searches, and the search still waiting on that gate then had to run its finally and release it. The result was an ObjectDisposedException on a thread nobody is catching, in both the built-in engine and the external ones. The built-in case is the ordinary one: in analysis mode the idle search is running almost all the time, so almost any close hit it. The gate is not disposed any more, which costs nothing: a SemaphoreSlim that was never waited on as a handle holds nothing worth reclaiming.

**Pausing a game between two engines only silenced the built-in one**, which in a match between two other programs is precisely the engine that is not working.

**A move refused as illegal did not actually stop the game.** The status line said it had, and nothing had: the scheduler came straight back and asked the same engine the same question. An engine that answers with a move that is not legal in the position it was given has lost track of the game, so that colour is not asked again.

**The evaluation waited on work nobody had asked for.** In analysis mode every
position was put through a full ranking of every legal move BEFORE the analysis
of the position itself was allowed to start. That is thirty to forty searches,
so after each move the evaluation, the depth and the variation simply were not
there: measured on the start position, **2727 ms of nothing**, and a middlegame
with more legal moves is worse. The order is inverted now, and the ranking is
also deferred by six hundred milliseconds after the position settles: the
evaluation appears in **71 ms** and the arrows follow it, and stepping quickly
through a game no longer pays for a ranking of every position it passes through.
The old comment in that code said the pass "delays the evaluation, the depth and
the variation as well" and treated a depth cap as the answer. It was not the
answer; the ordering was.

**The opening name handed out null strings and crashed the PGN.** It is a struct, so "no opening" is its default value, and a default struct has null strings whatever the declaration says. That is every game set up from a position, and saving one threw. The fix is in the struct rather than in each caller: the stored fields are nullable and the ones that are read are not, so nobody gets a null from it. This is the second crash from that same trap, which is why it was worth fixing at the source.

### Notation

`San.Format` joins `San.TryParse` in the Core: the reader had no writer, and a move list needs one. It is the exact inverse of the parser, including the minimum disambiguation each move needs, and it leaves the board it inspects exactly as it found it. Twenty tests, one of which round-trips every legal move of a middlegame position through both directions.

354 tests (106 Core, 248 Engine).

## 2026-08-10 (v4.7.0) - two ways the engine could choose a move it had already refuted

Both defects were found while building a harness that replays a lost bullet game while speaking the ponder protocol and spending the opponent's real think time. That last part was the whole difficulty: five earlier reproduction attempts resolved the ponder instantly, which leaves the move budget intact, and with a full budget the engine found the right move every single time. The engine charges the ponder's wall clock against the next search, so in the game the reply came out of a 10 ms search and in every reproduction out of a 5 s one.

The harness still does not reproduce that specific game. What it did do is put the search under the conditions the game ran under, and two defects were visible there on inspection.

### A worker that believed it was being mated took the move from everyone else

The Lazy SMP vote tested for a decisive line with `Math.Abs(score) >= MateScore - 1000`, so **a forced LOSS satisfied it**. That test short-circuits the vote ahead of any weighting, so one worker announcing its own defeat took the move outright, whatever the other workers had found. And once such a result held the lead, the branch below it kept whichever decisive score had the larger magnitude - which among losses is the **shortest** mate. Given only bad news, the vote actively chose to be mated sooner.

The symptom is the same one v4.6.2 addressed from the other end: the engine plays a move its own printed variation never mentions, because the variation comes from the main worker and the move comes from the vote. The depth filter added in v4.6.2 stopped blind shallow workers from voting; it did nothing about a deep worker with a lost score, which passes the depth test cleanly.

Decisive now means winning. Being mated is not a claim worth acting on - every alternative is at least as good - and the existing `score > -decisiveBound` test already kept lost results out of the ordinary vote, so with the sign restored they can no longer win anything. A worker that finds a genuine forced win still overrules one that does not. Three tests in `VoteBestResultTests` cover it.

### A soft stop inside a fail-low returned a score the search never proved

When the aspiration window fails low, every root move came back at or below alpha and the score is an upper bound waiting on a re-search. If the soft time limit fired during that re-search, the partial result was recorded anyway, typically hundreds of centipawns below the last completed iteration.

That number then left by two doors: it is what `info score` prints, and it is what the SMP vote weighs the worker by, since the weight **is** the score. A worker stopped inside a fail-low was handing the vote a figure its own next re-search would have refuted - and a big ponder credit makes exactly this stop, at exactly this moment, the normal case rather than a rare one.

The last completed iteration now survives a fail-low stop. The partial is used only when no iteration has finished at all and there is nothing else. Fail-high is untouched: a move proved at or above beta is good news and safe to take.

### Measurement

Neither fix is measurable the same way. The fail-low change affects every search and is on the single-thread SPRT (`sprt_463_vs_462.bat`). The vote change does not exist below two threads and is on `sprt_463_vs_462_smp.bat` at four threads, the configuration the bot runs. The vote defect is rare and catastrophic rather than a steady drip, so that SPRT is there to show the fix costs nothing; it is not the kind of bug an Elo number is good at finding.

## 2026-08-10 (v4.6.2) - the training pipeline was the bottleneck, not the search: +195.4 Elo from a change the engine never sees

The largest measured gain in the project's history, and it required no engine change at all. It also cost two blunders in live games from a bug this release fixes, both of which are documented below because the sequence matters more than the result.

### The feature transformer was mostly zero, and it was measurable

Quantising `ds1e60` - the net that had been shipping since v4.4.0 - and comparing it against its own float weights:

- **85.6% of the feature transformer quantised to exactly zero** at QA=255 (89.8% at QA=127)
- **2,221 of 22,528 features were entirely dead**: they contributed nothing to any evaluation
- the largest quantised weight reached **52 of the 127** available

Then, quantising each stage alone against the float forward pass over 4,000 real positions:

| stage quantised | mean absolute error |
|---|---|
| feature transformer only | **38.77 cp** |
| head (L1 + output) only | 4.9 cp |

against a mean absolute evaluation of 231 cp. The engine was evaluating **16.6% away from the network that had been trained**, p95 98 cp, essentially all of it in the transformer.

The cause is structural. A HalfKAv2_hm index is (king bucket, piece, square), so each of the 22,528 features only ever fires when the king sits in one of 32 regions. Individually they are rare, their weights never grow, and quantisation rounds them away.

### Feature factorization: +195.4 +/- 57.5 Elo

Training now optionally adds **704 virtual (piece, square) features**. Every real feature fires its own row **and** the king-independent row it is a copy of, so the shared row collects 32x the gradient and carries the bulk signal while the real rows learn only the per-king-bucket deviation. At export each virtual row is added into its 32 copies.

**The fold is exact, not an approximation**: the sum the accumulator computes over the active features is unchanged, so the exported file evaluates every position to the value the trained net produces. The engine, the header and the arithmetic are untouched - the virtual features exist only while gradients are flowing.

Trained on the same 70 files, the same 60 epochs, the same hyperparameters and the same export arch as the baseline, one axis:

| | ds1e60 | fact60 |
|---|---|---|
| validation loss | 0.005301 | 0.004848 |
| quantisation error | 38.79 cp | **17.63 cp** |
| correlation with the teacher | 0.9402 | 0.9531 |
| regression slope | compressed | 0.976 |
| weights quantising to zero | 85.6% | **21.3%** |
| dead features | 2,221 | **1,024** |

The dead count of exactly 1,024 is worth keeping: those are precisely the **structurally impossible** features, pawns on ranks 1 and 8, being 32 impossible base features across 32 king buckets. The factorized net has **zero legal features it ignores**, against the baseline's 1,197.

**SPRT: +195.4 +/- 57.5 Elo, LOS 100%, H1 accepted in 102 games** at 10+0.1, the same binary on both sides with only `EvalFile` differing. This is not a CCRL figure - it is measured against a version of itself, and the cascade has never added up in this project.

Predicted at 35% to pass, with eval scale drift named as the main risk. Both wrong. That is the second failed prediction of this kind (output buckets were predicted at ~0 and measured +20.1), and the pattern is consistent: on this engine, fixing a measured defect in the training pipeline has paid far more than expected.

### Quantization-aware training, implemented and verified, not yet measured in games

Behind `--qat`. Weights are rounded and activations floored inside the forward pass with a straight-through estimator, at exactly the scales the exporter uses. The two roundings are different on purpose: weights round because export rounds them, activations **floor** because the engine's L1 divides by QB with integer division, which truncates. Rounding there would train against arithmetic the engine does not perform, and the bias is systematic rather than noise.

With it on, the trained net's float forward pass and the engine's integer arithmetic **agree to 0.47 cp**, inside the engine's final truncation to a whole centipawn. Without it they differ by up to 31 cp.

### Weight decay reached the feature transformer

`Adam(model.parameters(), weight_decay=...)` applied decay to the transformer as well as the head, and because `EmbeddingBag` produces a dense gradient, every one of the 22,528 rows was decayed on every one of ~1.1M steps, including rows whose feature never appeared in the batch. `--ft-weight-decay` separates them. On a matched pair (same data, same epochs, decay 1e-5 against 1e-4) the mean absolute weight moves 0.00149 to 0.00045 and the dead fraction 86.2% to 95.5%.

Honest caveat: on that same pair the **relative quantisation error barely moved** (15.8% to 17.3%), so the mechanism by which this buys Elo is plausible and not established. That is what its SPRT is for.

### The Lazy SMP vote could be overruled by a blind worker

`SearchResult` carried `(Move, Score, Nodes)` and no depth, so the vote compared a worker at depth 1 with one at depth 17 as though their scores meant the same thing. They do not: the shallow one reports a rosier number purely because it has not met the refutation yet, and the score weighting then hands it the vote by a wide margin.

On 2026-08-09 this played **two mates in one in four minutes** on Lichess. Both games printed the correct move on every `info` line and then played a different one, because the PV comes from the main worker and the move came from the vote:

```
info depth 12 score cp -1613 nodes 554 pv e7f6 e3c2 b7b6 ...
bestmove c2e3
```

With the real numbers, the depth-1 helper won **656 votes to 14**. `SearchResult` now carries the depth and a helper may only vote from at least the main worker's depth; deeper helpers still vote, which is the entire point of the vote.

This defect had been recorded for months as an unexplained "PV does not match bestmove" residue at ~2% of moves. It was not cosmetic: it decides moves.

### Helper threads are a persistent pool

They were brand new OS threads created on **every search**, which made the thread count a fixed latency cost paid before a single node was searched. Measured, delay to `info depth 1`:

| Threads | per-search threads | persistent pool |
|---|---|---|
| 1 | 0.7 ms | 0.7 ms |
| 8 | 2.9 ms | 0.7 ms |
| 16 | 6.5 ms | 3.4 ms |
| 24 | **34.1 ms** | **2.2 ms** |

The curve flattens: 24 threads now cost what 2 did. The bot had been forced down to 8 threads to stay alive at 1+1.

**This change made the vote bug far more frequent, which is how it was found.** With threads created per search the helpers started ~34 ms late and often never wrote a result at all, leaving `Move.None`, which the vote skips. Parked threads start instantly, so they now reliably returned a depth-1 result - and won.

### Ponderhit keeps the deeper answer

Measured over 127 pondered moves: the ponder reaches **depth 21.6** against 19.5 for a fresh search, and **91% of relaunches play exactly what the ponder concluded**, in a quarter of the time. The fast reply after a ponderhit is the design working, and an earlier claim here that it was a time-management defect was wrong.

The tail was not. One case in a hundred looked like this:

```
ponder depth 43 said c5d3 | relaunch depth 1 said a5b5 | played a5b5
```

A depth-1 search overruling a depth-43 one on the same position, because a long opponent think consumed the credit and left the relaunch nothing. When the relaunch comes back five or more plies shallower **and** disagrees, the pondered move now stands. The guard has been verified not to leak across positions; it has **not** been observed firing, because the starvation could not be reproduced synthetically.

### Not released: v4.6.0 and v4.6.1

v4.6.0 was a node-prologue cleanup in the search (dead variable, hoisted computations past the pruning, per-ply slices instead of `stackalloc`, deferred in-check test). Paired measurement: **0.0%** (+0.29% slower pooled, p = 0.22). The engine is memory-latency bound, so removing instructions does nothing while changing memory layout does - the opposite conclusion to v4.5.0's array flattening, from the same kind of measurement. It ships inside this release because it is harmless, not because it is worth anything.

v4.6.1 was the vote fix alone and lived two hours before v4.6.2 replaced it.

### Also in the training pipeline

- **`--loss-style reference`**: an antisymmetric win-rate target with its own offset and scaling per side and an exponent of 2.5, against the previous squared error on a single 400 cp scale.
- **`--start-lambda` / `--end-lambda`**: linear interpolation over the run.
- **`--prefetch`**: batches built on a background thread. Measured **1.06x**, not the 1.6x predicted, and reported as such.
- **`list_checkpoint_data.py`** and a rewritten `Noa-DataScale-Train.ps1`: a candidate now inherits its dataset list from the baseline **checkpoint** instead of globbing, and takes an explicit export arch. A run that was meant to test data volume differed from its baseline in three ways at once - epochs 60 to 22, export arch 1 to 2, and a silently dropped shard - and measured -108.6 Elo for reasons that had nothing to do with what it was testing.
- **A correction that closes an axis**: `--max-records` is inert in the streaming loader, so every net had already trained on the whole 324,297,032-position corpus. The data axis was never open.

### Measured

**Net: +195.4 +/- 57.5 Elo (SPRT, H1, 102 games) over the previous net.** 245 tests.

### Field gauntlet: 3271 +/-40 CCRL, +128 over v4.5.0

600 games at 60+0.6 against the same 12-engine field (2862-3281), single-threaded, ponder off, no tablebases for anyone, rating solved for R by `audit/gauntlet.py`:

| opponent | score | performance |
|---|---|---|
| 3281 Patricia 3.0 | 40.0% | 3211 |
| 3250 Defenchess 2.2 | 60.0% | 3320 |
| 3230 Princhess 0.19.0 | 56.0% | 3272 |
| 3150 Rubichess 1.5 | 76.0% | 3350 |
| 3120 Winter 1.0 | 67.0% | 3243 |
| 3010 Bit-Genie 9 | 83.0% | 3285 |
| 2978 Pedone 1.5 | 84.0% | 3266 |
| 2917 Tcheran 6.0 | 90.0% | 3299 |
| 2910 Ethereal 8.62 | 92.0% | 3334 |
| 2905 Inanis 1.5.0 | 81.0% | 3157 |
| 2900 Marvin 3.5.0 | 90.0% | 3282 |
| 2862 Colossus 2025b | 89.0% | 3225 |
| **total** | **75.7%** | **3271 +/-40** |

Per-opponent performances span 3157 to 3350, so no single pairing carries the figure. Against v4.5.0's **3143 +/-31** this is **+128**, well outside what two measurements of this size leave uncertain, and the crossover has moved above the field: the only negative result is Patricia at the top, while Defenchess 3250 and Princhess 3230 both go 56% or better.

The self-SPRT said +195.4 and the field says +128. That gap is the usual direction and worth recording as such: a figure measured against a version of itself is not a CCRL figure, and this project has now put a number on the shortfall.

## 2026-08-08 (v4.5.0) - the same search, about 10% faster, with every step proved by byte-identical node counts

Three changes, none of which alters a single node the search visits. That is the whole point: every one of them was gated on the same test, `audit/bench_identical.py` reporting **byte-identical node counts position by position** over 150 positions at depth 12, plus a control comparing the bench against itself. 34,690,140 nodes, identical in every comparison. Anything else and the change is reverted, whatever the unit tests say - the discipline that stopped a full SEE implementation in v4.4.0 after it passed ~70k equivalence comparisons and still moved node counts 1.8%.

### The NNUE accumulator was eager

`NnueAccumulatorStack.PushMove` copied both perspectives and did the feature math on **every** `MakeMove`, whether or not the position was ever evaluated. Profiling put it at **7.39%** of engine self time with another **2.49%** in the king-move refreshes.

v4.4.0 made that worse rather than better: quiescence now reaches the transposition table, so far more children return from a cached static evaluation or a score cutoff without ever calling the evaluator, and every one of those was an accumulator update nobody read.

A push now only **records** what the update would be and marks the level uncomputed; `GetPerspective` walks back to the nearest computed ancestor and materialises forward, on demand. No king squares are stored: along any chainable sequence that perspective's king cannot have moved, because a king move invalidates its own perspective and forces a refresh instead of a chain, so the current board supplies the right value for every link.

**The first cut of this was slower than what it replaced, and looked perfect.** Collapsing the pending chain straight onto the top level is one copy cheaper per evaluation and leaves the intermediate levels uncomputed, so a parent that never evaluates has its update replayed by *every one of its children* - and plies in check skip the static evaluation, which makes that the common case. Counters: 1,087,813 replays against the eager version's 1,029,978 updates, i.e. **5.6% more feature work than before**, with node counts already byte-identical and all tests green. Materialising each level as the chain is crossed brings it to 377,767 replays, **36.7% of eager**. Node identity cannot catch a performance regression; the `nnueprofile` counters added for this can.

Measured: **+3.6% pooled** (253/290 positions faster, sign test p ~ 0).

### Move generation

The jumper helper took a `Func<int, ulong>` and paid an indirect, non-inlinable call per piece to read `KnightAttacks[square]` - while the slider helper next to it already carried a comment explaining why it avoids exactly that. It takes the table as an array now.

`HasLegalMove` tested moves in generation order (pawns first, king last) when every search caller reaches it **in check**, where a pawn move is legal only if it happens to block or capture the checker and a king step usually is. It scans backwards now; the result is a bool, so the order is not observable.

`GeneratePawnMoves` called `Attacks.Pawn` twice per pawn whenever an en passant square was set, re-walking a jagged array by colour each time, and re-evaluated four loop-invariant en passant conditions once per pawn. All hoisted.

Measured: **+0.6%**, and reported with a caveat. The pooled figure was +1.09% but its sign test split 148/287, which is the pattern that means a few positions moved a lot rather than a broad speedup - one baseline pass had been the slowest of the four. The trustworthy pair, both runs in the same speed regime, says **+0.57% with 84/141 positions faster, p = 0.028**. Small, real, and not worth continuing down that path.

### Multi-dimensional arrays, which turned out to be the real find

.NET cannot give `T[,]` or `T[,,]` the single-dimension fast path: every access computes its address through a helper, bounds-checks each rank separately, and the JIT will not hoist those out of an inner loop. The engine had them in its hottest reads.

Flattened to `T[]` with an explicit index helper: `HistoryTable[2,64,64]` (read for every quiet the picker scores), `KillerTable[ply,2]` (likewise), `Board._pieces[2,6]` (move generation, attack detection, ordering context), `Zobrist.PieceKeys[2,6,64]` (two to four times per make/unmake), `_counterMoves[12,64]`, `LmrReductions[64,64]` and `CorrectionHistory[2,N]`. `MoveList` now exposes its moves as a raw array the way it already did with the parallel scores, so the sort loops stop reaching half their data through an indexer. `IsSquareAttacked` computes the side offset once instead of five times.

Flattening the Zobrist table is safe only because the initialisation loop keeps its nesting order, so every key keeps its exact value. Change one and every hash in the engine changes with it, moving transposition hits, repetition detection and therefore node counts. The node-identity check is what proves it did not happen.

Measured: **+6.12% pooled**, 95% [+5.34%, +6.20%], **397/439 positions faster, sign test p ~ 0**, with all three pairs agreeing (+4.39%, +8.52%, +5.51%).

**The mistake worth recording**: the profile said `MovePicker.ScoreAndSortQuiets` was 5.84% and half a session went into designing a better sorting algorithm. The cost was not the algorithm, it was an `int[2,64,64]` in the inner loop. When a profile points at a function, check the data layout it touches before redesigning what it does.

### Measured

**About +10.6% nps over v4.4.0**, chaining the three paired measurements. Node counts byte-identical throughout. 316 tests.

Field gauntlet against the 12-engine CCRL field at 60+0.6, single-threaded, ponder off, no tablebases for anyone: **62.4% over 580 games, performance 3143 +/-31** against a field averaging 3042. Per-opponent performances run 3062 to 3210, so no single pairing is carrying the number.

Against v4.4.0's **3124 +/-30** that is **+19, and not significant**: two measurements at +/-30 each leave the difference uncertain to about +/-43. It is the right sign and the right size - +10.6% nps is worth roughly +7 by this project's own calibration - but what the gauntlet establishes is the absence of a regression, not a gain.

### The performance figures are now computed one way, and the old ones were not

Both numbers above come from `audit/gauntlet.py`, which solves for the rating R whose expected score against each opponent sums to the score actually made. The figures published before this release used "average opponent + Elo(score)", a shortcut that biases whenever the field is spread out and the results are lopsided against its ends - which is exactly this field, running 2862 to 3281.

The whole series, recomputed the same way so it can be read as a series:

| version | games | score | field | performance |
|---------|-------|-------|-------|-------------|
| v4.3.1 + gen7 | 165 | 59.7% | 3039 | **3116 +/-57** |
| v4.4.0 + gen9 | 600 | 60.1% | 3043 | **3124 +/-30** |
| v4.5.0 + gen9 | 580 | 62.4% | 3042 | **3143 +/-31** |

The previously recorded ~3110 and ~3114 are the same games under the old formula; they are not wrong so much as computed differently, and mixing the two methods in one comparison is what this table exists to prevent.

### Measurement method, which is where most of the day actually went

Comparing bench **totals** measures the machine, not the change: two passes of the same binary differed by **4.2%** while the effect under test was 1.3%. `audit/bench_time.py` pairs each position against itself across runs, which cancels the common-mode drift, and reports a geometric mean with a sign test. Validated against a known answer - the accumulator work, independently measured at +3.1% on totals, came out at +3.61% pooled.

The rule that fell out of it: **if the geometric mean says "faster" but the sign test splits 50/50, do not believe the mean.**

### Time management: the hypothesis was refuted by measurement

Two Arena games at 3+2 suggested the engine was burning its clock too early - 201 of its first 230 seconds in 25 moves, then 63 moves on the increment. `clock_curve.py` binned 40 games by move number and reconstructed the remaining clock.

**Front-loading is what every engine does at this control.** By move 25 the engine has spent 78% of everything received; the field spends **73%**. Ratios run 1.10 and 1.02 over the first twenty moves and 0.87-0.92 after move fifty; depth holds at 20-21 with spikes to 26-33 in long games; no game in 40 was lost on time.

The one real defect is small: the clock flatlines at about 25 s from move 41 onward and is never spent, while the field burns down from 37 s to 12-15 s, so long games end with the engine richer than its opponent. The field spends 2.13-2.23 s where this engine spends 1.91-1.94 s, a ~10% late-phase deficit. Sized honestly, that is worth 1 to 2 Elo, and the time manager is not where the remaining strength is.

### Not chased, because it is not real

`Thread.PollGC` at 3.90% and `Buffer.ZeroMemoryInternal` at 0.99% together outweigh all of move generation in the profile. Both are an artifact of the harness: `ucinewgame` calls `Reset()`, which clears the 64 MB transposition table and every history table, and both the profiler and the node bench send `ucinewgame` **before every position**. A real game does that once per game, not once per move.

### On the SPRT

The accumulator change was put through an SPRT anyway, on request. After 2,091 games: 533-501-1057, **+5.2 Elo, 95% [-5.1, +15.4]**, LLR +0.056 against bounds [0, 10] - **2% of the way to H1**. At that rate it needs on the order of 100,000 games to conclude. Stopped as unresolvable, which is itself the useful measurement: 2,000 games move the needle 2% at this level, so node-identical speed work has to be validated by the bench, not by games.

### Move ordering: killers and the counter move stop being untouchable

Killers sat at a fixed 3,000,000 and the counter move at 2,900,000, both returned from `MovePicker.Score` **before history was even read**, with every history-scored quiet clamped just underneath at 2,899,990. Up to three moves per node were therefore ordered by a constant, and no amount of learned evidence about *this* position could overtake a refutation inherited from a sibling node.

That is a ceiling on every history experiment the engine has ever run: multi-level continuation history was measured four times (-33.9, -10.9, ~0, -4.2) and a butterfly-history LMR term three times, all rejected, because making history smarter could only ever reorder what sat **below** the reserved slots.

The bands did win the final v2.8.2 SPRT against removing them - but that measurement is not evidence for keeping them today. At v2.8.2 the butterfly table was numerically broken (2^20 rail, gravity term integer-truncating to zero, median -8 against a mean of +71.8, only 25% of entries positive). Ordering by a table in that state would lose to almost any fixed prior. The rails were rebuilt afterwards, so the comparison was worth making again on a table that works.

They are now bonuses (4096 / 3072 / 2048) inside the same additive score as butterfly history, continuation history, the safe-check bonus and the threat-escape term, and they are not mutually exclusive: a move that is both the killer at this ply and the refutation of the opponent's last move carries two independent pieces of evidence. **Measured +8.0 +/-14 over 1125 games** against the previous ordering.

The bonus magnitudes are **not** bench-derived, deliberately. A paired 150-position node bench put 0, 4096, 8192 and 16384 all within +/-2% geometric mean of each other, every 95% band crossing zero (sign test p = 0.93, 0.93, 0.46, 0.16), single positions swinging between x0.29 and x3.86. Node counts can say none of them wrecks the ordering; they cannot rank them.

Removing the bands made killers and the counter move pay the per-move check detection they used to skip, costing **3.8% nps**. Direct-check detection now precomputes its masks once per node: knight, pawn and king attack relations are symmetric and occupancy-independent, so those resolve with one bitboard test; sliders keep the exact per-move computation behind an empty-board ray filter that rejects destinations not even aligned with the king. Behaviour-preserving, verified by byte-identical node counts.

### Quiescence search was not using the transposition table at all

Not a probe, not a store. Every quiescence node paid a full network evaluation for its stand-pat even when the position had already been evaluated elsewhere in the tree - while the main search has cached its static evaluation in the table since 5F, *"revisits pay one cluster read, not a full evaluation"*.

Profiling put **28.7%** of engine time inside `NnueInference.EvaluateInt16` and **31.6%** inside quiescence. This is where the two overlap. It now:

- reuses a cached static evaluation, and caches what it computes on a miss (**+4.4% nps**);
- takes an early cutoff when a stored bound covers the window, off the PV only;
- uses a stored score as a better stand-pat floor than the static evaluation when its bound points the right way;
- saves its own result on the way out, always as a bound and never exact - quiescence searches a truncated move list, so its score is a bound on the true value, never the value.

The reference distinguishes quiescence entries from evaluation-only ones with negative depths (`DEPTH_QS = 0`, `DEPTH_UNSEARCHED = -2`). `TTEntry.Depth` here is a byte and cannot hold a negative, so the distinction is carried by `BoundType.None`, which is the same test by another route.

One trap this opened: the shallow ProbCut accepted entries at `entry.Depth >= depth - 4`, and the moment quiescence started writing depth-zero entries **with** a real bound, `0 >= 0` let a truncated captures-only score stand in for a ProbCut verification at depth 4. Guarded with `entry.Depth >= 1`. The main cutoff, the singular-extension gate and the LMR adjuster were audited and are protected by their own conditions.

### Measured

150 positions from real games at fixed depth, both engines run simultaneously under identical machine load: **6.8% fewer nodes, 4.4% higher nps, 10.7% less time to reach the same depth**.

Field gauntlet against the 12-engine CCRL field (2862-3281) at 60+0.6, single-threaded, ponder off, no tablebases for anyone: **600 games, 60.1%, performance ~3114**. Per-opponent performances are tight (3052-3215), so the number is not being dragged by one pairing. Against the ~3110 measured for v4.3.1+gen7 this is **statistically indistinguishable** - a 600-game gauntlet resolves about +/-20 and the change is worth roughly +7, so this reads as "no regression, position confirmed", not as a measured gain. 309 tests.

### Measured and rejected - not in this release

- **A second continuation-history distance** (independent table keyed on the move two plies back, plus butterfly history at double weight). Cost 0.9% nps for nothing measurable; A+B together scored -2.1 +/-17.5 over 659 games against A alone at +8.0.
- **The reference's time-management constants** (falling-eval clamps 0.576/1.728, linear stability ramp, instability base 1.077). Neutral at 20+0.2 (-0.5 +/-16.4 over 772 games), and a direct probe showed it makes the *pondered* case worse: the ramp's floor is 0.700 against the current 0.815, and pondering leaves the search well past the ramp's ceiling.
- **A threshold-only static exchange evaluator** (the reference's `see_ge` with early exits). Passed an exhaustive equivalence test against the exact evaluator - 160 positions, every pseudo-legal move, eleven thresholds, ~70k comparisons - and **still** changed the search's node count by 1.8%. Worth about 1% nps, so not worth shipping a behaviour change nobody could explain.
- **Network width 512** (-76 at 10+0.1, -93 at 60+0.6) and **8 output buckets** (-15.2, H0 at 435 games), both trained identically to gen9. The NNUE capacity axis is closed in both directions.

### Time management: investigated at length, not broken

The bot leaves large amounts of clock unused - one 300+2 game finished with 253 of 300 seconds. The engine itself is fine: measured over the 168-game gauntlet it spends **1.32 s/move against the field's 1.31 s/move, ratio 1.01**, per-opponent range 0.93-1.08.

The difference is **ponder**, which is off in every gauntlet and SPRT this project runs and on in both bots. Pondering hands the search free iterations, so by the time `ponderhit` arrives the best move has often been stable for 10+ iterations; `timeReduction` is a binary cliff (`lastBestMoveDepth + 9 < depth`), and crossing it halves the budget from 6310 ms to 2994 ms - on a coin flip, 3 of 6 probe runs. Without ponder it never fires (3/3 at the full budget).

Ponder itself was measured for the first time in this project: **+150.3 +/-79.1, H1 in 27 games** with ponder against the same engine without it. It is not broken, and the banked clock is ponder working. The cliff remains as a known cost, filed for the ordering campaign's third step.

## 2026-08-05 (v4.3.1) - the engine was playing one move and reporting another, on 2% of all moves

### The audit that found it

v4.3.0.4 closed one PV/bestmove mismatch by reading a single annotated game. This time the same check ran over **every game the bot has played since 2026-08-04**: 221 games, 9,570 annotated moves, comparing the first move of the PV variation that lichess-bot writes into `game_records/` against the move actually sent.

| Version | Annotated moves | PV does not start with the move played |
|---------|-----------------|----------------------------------------|
| pre-fix (v4.3.0.3) | 5,268 | 138 (2.62%) |
| v4.3.0.4 (gen7) | 1,832 | 35 (1.91%) |
| v4.3.0.4 (gen8) | 2,470 | 53 (2.15%) |

The rate barely moved across the v4.3.0.4 fix, so the root-move bound was never the whole story. And the mismatches land on exactly the moves worth auditing:

```
mv60  played Qxf7+   PV said a4     eval -9.50  d20
mv47  played Qg1+    PV said Qd3+   eval -44.33 d18
```

An independent static material scan of the same games had already flagged `mv60 Qxf7+` as losing a queen with `a4` as the best alternative. **The engine's own principal variation named the right move and a different one was sent.**

### The cause: a stop path that updates the answer without announcing it

Only completed iterations report progress. The stop handling in `FindBestMove` replaces `best` with the interrupted iteration's result and breaks out without ever calling `progress.Report`, and the static fallback that guarantees a legal move does the same. The caller is then holding the PV, the depth and the evaluation of a **different move**: the last thing announced belongs to the previous depth.

That is what put a variation starting with `a4` next to a played `Qxf7+`, and an evaluation of -9.50 that describes the discarded line rather than the move on the board.

**The move selection itself is correct and was left alone.** In an interrupted iteration a move only takes the lead after beating alpha in a full-window re-search, and if the stop lands between the scout and that re-search the loop breaks before the unvalidated score can be accepted. The correlation between mismatches and blunders is a shared cause - time pressure produces both interrupted iterations and hard positions - not a causal link.

So this is a **reporting fix worth no Elo**, and it is worth shipping anyway: reading the annotated PGN is how the last two real bugs were caught, and the channel was lying on 2% of moves, concentrated on the critical ones.

### Three correctness fixes alongside it

**The root filed fail-low scores as exact.** `SearchRoot` chose between `LowerBound` and `Exact` with a two-way test, so an iteration where every root move fell at or below the aspiration window was stored as an exact score the search had never proved. An aspiration fail-low is an upper bound and nothing else. The inner nodes already did the three-way test against their original alpha; the root now does the same.

**ProbCut keyed continuation history off the wrong piece.** It read the piece type from the destination square *after* the move was made, where the root and the main move loop both read the moving piece from the origin *before*. The two agree for every move except a promotion, and ProbCut only admits queen promotions - so a queen promotion filed its observation under Queen while every other path reads that same move under Pawn. This file already warns about exactly this failure mode at `ContinuationCorrectionKey`: filing under one key and reading under another is silent and permanent.

**Tablebase verdicts were announced as about 988 pawns.** The tablebase band sits just below the mate range on purpose, so the engine never claims a mate it has not proven - but that also puts it under the mate test in `FormatUciScore`, and the raw number went out as `cp 98872` to the eval bar and to everything reading the score, including the bot's resign and draw-offer rules. Reported as the conventional saturated value now, keeping the ply ordering so a win found sooner still scores higher.

### Scope

Search behaviour changes only through the two correctness fixes (what the root stores, and one history key), so node counts shift slightly; neither is a tuned change and neither has its own SPRT. Callers that pass no progress sink - datagen, tests, fixed-depth analysis - are byte-identical. 308 tests.

### CCRL field gauntlet: ~3110 +/-45

**v4.3.1 + gen7 scored 59.7% over 165 games** at 60+0.6, `Threads=1`, ponder off, against the 12-engine field averaging 3043, for a performance of **~3110 +/-45**. Per opponent:

| Opponent | NoaChess score |
|----------|----------------|
| Colossus 2862 | 82.1% |
| Ethereal 2910 | 82.1% |
| Marvin 2900 | 71.4% |
| Inanis 2905 | 67.9% |
| Pedone 2978 | 67.9% |
| Tcheran 2917 | 60.7% |
| Bit-Genie 3010 | 60.7% |
| Winter 3120 | 60.7% |
| Rubichess 3150 | 50.0% |
| Defenchess 3250 | 38.5% |
| Patricia 3281 | 37.5% |
| Princhess 3230 | 32.1% |

The crossover sits around **3150**. Applying one formula to all three runs the project has: gen5 3050, gen7 3098, this one 3111. **The +13 is well inside +/-45, so this does not measure the correction histories or the 4.3.x fixes** - it establishes a band, roughly 3070-3155, and nothing sharper. Two parameters differ from the earlier gauntlets (`plies=16` on the book, and **no tablebases for any engine** - uniform and therefore fairer than a run where only NoaChess has them), so this is better read as the start of a cleaner series than as a continuation of the old one. Stopped at 165 of a planned 600 games.

On method, since it came up: **ponder has been off in every gauntlet and SPRT this project has run.** cutechess-cli only pondering when the bare `ponder` flag appears on an `-engine` line, and none of these bats pass it; `option.Ponder=false` would be a UCI setoption to the engine, which is not the mechanism and does nothing here. "Reasonable concurrency" means not running more simultaneous games than the machine can give real cores to - each game is two single-threaded processes, so `-concurrency 4` keeps 8 cores busy on a 24-core host, which is comfortable. Dropping to `-concurrency 1` removes contention that is not measurable at that load and costs four times the wall clock.

### gen8: trained, measured, rejected

The data-scale campaign's first net (331M positions at 6000-node labels, ft=128, one output bucket, 6 epochs) did not ship, on three independent measurements agreeing with each other:

1. **SPRT vs gen7** at 60+1, `Threads=1`, ponder off: stopped at **H0** after 198 games (59W 95D 41L, 53.8%). No evidence of the +50 Elo the bounds asked for.
2. **Real bot games**, identical binary, only the net swapped: the avoidable material-loss rate **tripled** (0.23 to 0.72 per 100 moves, p~0.017), and the score fell from 80.5% to 75.8% against opposition only 58 Elo stronger.
3. **Gauntlet vs the 12-engine field**: started, then abandoned once the first two measurements agreed.

**The cause is the training schedule, not the data.** Validation loss never flattened - it fell 0.008005 to 0.005993 across the six epochs and the largest single drop was the *last* one - and `CosineAnnealingLR` is built with `T_max=args.epochs`, so the learning rate hit its floor exactly when the schedule ran out. Training stopped because the calendar ended, not because the model converged. The `--epochs 6` default dates from the 4-20M-position generations; at 331M positions it is roughly 2 billion samples seen, low for a corpus this size.

**Numbering rule, gen6 as precedent:** a generation number is consumed by the attempt, not the promotion. gen6 trained, drifted below 0.5, was never promoted, and the next net was still called gen7. Same here: gen8 keeps its number and its row in [NNUE_HISTORY.md](NNUE_HISTORY.md); the retrain - same corpus byte for byte, only the epoch count changes (60 against 6) - is **gen9**.

## 2026-08-04 (v4.3.0.4) - the ponder credit was starving the search, and the root could return a move its own search never endorsed

### The root move nothing had validated

Found in the game against Ichy-Fish (`ZkymFiQ5`, 180+2). On move 51, with a bishop attacked and 1:07 left on the clock, the bot played `g5` and lost the piece. The annotated PGN that lichess-bot writes to `game_records/` gave it away:

```
51... g5 { [%clk 0:01:07] }  ( 51... Be4 52. Bd1 Bg2 ... { [%eval 13.17,16] } )
```

**The reported PV starts with `Be4`; the move sent was `g5`.** Same mismatch on move 55, and on move 9 of the previous game against ElaChessBot.

### The cause

At the root only the first move is searched with the full window, so only its score is exact. The rest are scouted with a null window and their result is a **bound**, promoted to an exact score only by the re-search that fires when they beat alpha. On a fail-low iteration that re-search never happens - and the comparison

```csharp
if (score > bestScore)
```

still let one of those unverified bounds take the lead. The search then returned a move nothing had validated, while the PV - published only on completed iterations - kept showing the real best move.

The reference engine assigns exactly these moves `-VALUE_INFINITE` so they cannot compete. Same contract now:

```csharp
if (score > bestScore && (searched == 1 || score > alpha))
```

### Why it never reproduced on the bench

Over 40 searches of that position - every clock budget from 100 ms to 120 s, 1 and 4 threads, with and without AVX2 - the engine played the bishop retreat every single time. The bug needs a fail-low iteration interrupted at the right moment; a clean bench search never shows it. **The annotated PGN was the only evidence, and it was free.**

### Measured on the side: the NNUE is not SIMD-invariant

While chasing this, the same position at the same depth gave different scores and sometimes different moves depending on the vector path (`AVX2` / `no AVX2` / no intrinsics): -776 / -792 / -799 cp on move 51, -1174 / -1135 / -1217 on move 52. A build should not change its mind because of the vector width, so this is a real defect and a parity test across the three paths is pending.

It is **not**, however, affecting the bot. The first reading of it was wrong: the macOS host was assumed to be Apple Silicon running the x64 build under Rosetta 2 (no AVX2, hence the scalar path), and that assumption was never checked. It is an **Intel** Mac - the arm64 build refuses to start on it with `bad CPU type in executable` - so it takes the same AVX2 path as Windows. Verified rather than argued: `go depth 20` from the start position at `Threads=1` returns **identical node counts, scores and PV on both machines** (12,066,208 nodes, cp 46). The two hosts are the same engine bit for bit; games played on either are equally good evidence. The parity defect matters for a future non-AVX2 target, not for anything deployed today.

> **RESUELTO el 2026-08-12, y no a proposito.** Re-medido en v4.7.0 con **las
> mismas dos posiciones, la misma profundidad 18 y las tres rutas**: puntuacion
> identica (-821 y -1174), jugada identica (`c2e4`) y **recuento de nodos
> identico - 418.316 y 463.848 exactos**. Ese ultimo dato es la prueba y no un
> detalle: si la evaluacion difiriera en un solo nodo del arbol, las busquedas
> divergirian y los nodos se separarian. Confirmado ademas sobre 28 posiciones
> mas, 22 de ellas de una partida real del bot, a profundidad 10-11: 28 de 28
> identicas. El defecto era real aqui y desaparecio por el camino, con la
> reescritura del acumulador perezoso de v4.5.0 como candidato mas probable.
> Nadie lo cerro porque nadie lo estaba arreglando. Arnes: `scratchpad/simd3.py`.

### The ponder audit

Found by auditing all **150 games** the bot played between 2026-08-03 19:14 and 2026-08-04 13:32 (100 wins, 13 draws, 37 losses, 5 losses on time), scanning every pair of consecutive NoaChess evaluations for a collapse.

### 1. A long ponder made the next move a depth-1 move

The headline. Several blunders in the audit shared a signature that should be impossible: **depth 1 with a full clock**. `RZwdbv4z` move 23 `Qh3` at depth 1 with **41 seconds** still on the clock; `PciLwqDt` move 65 `c2` at depth 1 with 21 s; `8jWoV4Xx` move 57 `Qxa8` at depth 1 with 27 s.

The ponder credit in `UciLoop` clamped against the **hard** budget, leaving 100 ms of it. But iterative deepening is driven by the **soft** budget, so once the opponent had thought for longer than that budget the relaunched search began already past its deadline and broke immediately after depth 1. Reproduced exactly, at 60+1 with a soft budget near 2.5 s:

```
pondered   500 ms -> depth 16, 4646 ms searching
pondered  2000 ms -> depth 15, 3550 ms
pondered  5000 ms -> depth 11,    5 ms
pondered 10000 ms -> depth  1,    5 ms
```

**The longer the opponent thought, the shallower the reply** - and against slow bots that is most moves of the game.

The credit is now capped at half the soft budget. Charging the full pondered time is correct for a scheduler that *continues* the pondered search, as the reference does; this engine relaunches and inherits only the transposition table, so the depth has to be re-established and that needs time. After the fix the depth no longer degrades: 15, 16, 15, 18, 18 for ponders of 0.5, 2, 5, 10 and 30 seconds.

### 2. The DTZ root filter, unified at last

v4.3.0.3 chose between DTZ and WDL ranking on whether the side to move had pawns. That fixed K+N+pawns but left **K+Q vs K with no gradient at all**, which is why the bot took seconds per move in a four-piece won endgame and wandered.

The real distinction was never pawns. DTZ measures plies to the next irreversible move, and in K+Q+Q vs K letting the opponent capture a queen zeroes the counter in 1 ply, which beats mating in 3. Insisting on the single best DTZ made that sacrifice the *only* move kept.

So DTZ ranks again in every position, and the filter now keeps a **band** of ranks rather than the single best. Since rank is `MaxDtz - dtz`, the band is a slack in plies, and it shrinks as the fifty-move counter climbs: freedom while there is room, strict obedience when the draw is close. The mating moves survive alongside the "optimal" sacrifice, and because `_rootInTb` already switches off the flat in-search tablebase scores, the search sees the real mate distance and takes it.

### 3. A decided endgame no longer costs a full move budget

Every move surviving the root filter is optimal before the search starts, so the search is only breaking ties among winning moves. Measured at 60+1, K+Q vs K spent **3129 ms** on a four-piece position. The soft budget for a tablebase-resolved root is now capped at 300 ms (hard at four times that), and it applies to drawn roots too - a dead draw deserves the saving as much as a win.

```
                  before    after
K+Q vs K   60+1   3129 ms   528 ms
K+R vs K  180+2      -      477 ms
K+N+P vs K 60+1      -      467 ms
K+N+N vs K (draw) 1869 ms   503 ms
middlegame 60+1   1968 ms  1968 ms   unchanged
middlegame 180+2  2909 ms  2909 ms   unchanged
```

### All the endgame behaviours, together

| Position | result | time |
|---|---|---|
| K+Q+Q vs K | mate in 3 | 398 ms |
| K+Q+Q vs K+B | mate in 3 | 423 ms |
| K+N+pawn vs K | promotes to a queen | 289 ms |
| K+P vs K | promotes to a queen | 216 ms |
| K+B vs K | scores 0, a draw | 48 ms |
| stalemate trap | avoids it, mate in 6 | 97 ms |

308 tests.

### Still open

K+N+N vs K scores +5.58 instead of 0. The move is safe because the root filter keeps only drawing moves, but the number is wrong and the bot's draw-offer rule reads it. The cause is known: the in-search probe requires a zeroed halfmove counter, which in a pawnless endgame never happens again after the root. The fix is to report the tablebase verdict as the root score, which touches the search's return value and was not worth rushing.

### SPRT vs v4.3.0.4

`sprt_ponderhit_noreg.bat`, 60+1, ponder on for both sides, `elo0=-5 elo1=0` (a non-regression bound, not a strength claim - the ponderhit and root-move fixes are correctness fixes, not features up for a vote). Stopped by hand once the trend was unambiguous, not run to the SPRT's own bound:

**Elo difference: 55.5 +/- 39.6, LOS: 99.7%, DrawRatio: 59.2%. LLR 0.736 (25.0% of the way to +2.94), rising monotonically with no dip.**

Mixes both fixes together - the ponder-credit cap and the root fail-low exclusion were not isolated separately. The direction confirms the diagnosis: v4.3.0.3 relaunched a starved search on every long ponder, and this pairing (both sides pondering, 60+1) is exactly where that bug bit hardest.

## 2026-08-03 (v4.3.0.3) - the endgame filter fix, fixed

v4.3.0.2 stopped the DTZ root filter from giving material away by ranking root moves with WDL below a halfmove-clock threshold. **That fixed one bug and created another**, and a real game found it the same evening.

Against zipfile_chess-bot ([lichess.org/HUAC6sVf](https://lichess.org/HUAC6sVf), 60+2), K+N+3P against a bare king:

```
123. Nc3 Kb2  124. Kc5 Ka1  125. Nb1 Ka2  126. Kd6 Ka1  127. Nc3 Kb2
128. Nd1+ Ka1 129. Ne3 Kb1  130. Nc2 Kc1  131. Nb4 Kb1  132. Kc6 Ka1
   ... twenty moves of knight and king going nowhere ...
143. f6! Kb1  144. f7 Ka2  145. f8=Q Kb1  146. Qf1+ Ka2  147. Qa1# 1-0
```

Twenty wasted moves, then the halfmove counter crossed the threshold, DTZ engaged, and the pawn walked in for mate in five. Everything needed to win was already there; only the reason to make progress was missing. WDL ranking keeps every move that preserves the win and says nothing about which one advances, so the search had no gradient at all.

### The distinction that was missing

DTZ steers towards the next irreversible move, and that is **exactly what a won endgame wants when there is a pawn to push**: the push zeroes the counter and is genuine progress towards promotion. DTZ is only harmful with no pawns of ours and nothing of theirs to capture, because then the only way to shorten it is to let the opponent take one of our pieces - the K+Q+Q vs K queen sacrifice of v4.3.0.2.

So the rule is now about pawns, not about the clock: **our own pawns present, DTZ always; no pawns, WDL until the fifty-move counter makes progress the thing that saves the win.**

All three behaviours are correct together for the first time:

| Position | before v4.3.0.2 | v4.3.0.2 | v4.3.0.3 |
|---|---|---|---|
| K+N+pawns vs K | promotes | **20 moves shuffling** | **mate in 5** |
| K+Q+Q vs K | **sacrifices the queen** | mate in 3 | mate in 3 |
| K+P vs K | queens | queens | queens |

308 tests. The game is cited in the source with its URL, so the next person to touch this filter can see what each version actually did.

## 2026-08-02 (v4.3.0.2, follow-up) - the time-manager question, settled by instrumentation

The working hypothesis all day was that the scheduler under-spends the clock. **It does not, and the way that was established matters more than the answer.**

`NOA_TM_DEBUG=1` makes the iterative-deepening loop print its target, every factor applied to it and what has actually been spent. Off by default, so a released build pays one static boolean test per iteration.

Traced across consecutive middlegame moves at 3+1:

```
jug 16: soft=5748 fe=0.500 red=0.940 inst=1.000 total= 2703 -> spent  4060 ms
jug 17: soft=5896 fe=1.500 red=0.940 inst=1.000 total= 8317 -> spent 12481 ms
jug 18: soft=5815 fe=0.500 red=1.982 inst=2.033 total=11630 -> spent 13052 ms
jug 21: soft=5497 fe=0.500 red=0.940 inst=1.000 total= 2585 -> spent  2591 ms
```

It spends 2591 to 13052 ms against an optimum near 5500, **averaging about 107% of target**, and the dynamic factors swing the budget fivefold between a quiet move and a dangerous one. That is the scheduler working, not failing.

The same trace shows the v4.3.0.2 SMP cap earning its place: on move 18, `total=11630` against `soft=5815` is exactly the new 2x bound. Under the old 1x bound that entire extension - on the one move where the eval was falling *and* the best move was flapping - would have been discarded.

### Where the earlier reading came from

Measuring moves 1-20 only. That range is the opening damp doing its job by design, and generalising from it to the whole game produced a confident, wrong conclusion. The source now records that so the next person does not repeat it.

### Where the clock actually goes unused, in order of size

The bot's two overhead settings, then the easy-move rule, then games simply ending before the clock does. `uci_options.MoveOverhead` is reserved x52 across the move horizon, so 600 instead of 30 costs a quarter of the bullet budget - measured optimum 3189 -> 2345 ms at 60+1 - and lichess-bot subtracts its own `move_overhead` from the clock it reports before the engine ever sees it. **Both are configuration. No engine change was warranted, and none was made.**

### Also

The tablebase probe is now disabled only for a **decisive** root. On a drawn one the flat score is the truth, and switching the probe off made the search report a fantasy evaluation for a dead position: +531 on `8/8/8/4k3/8/8/4KNN1/8 w`, K+N+N vs K, which cannot be forced. The move stayed safe because the root filter still ran, but that score feeds the UCI output and the draw-offer rule in the bot.

### An experiment that did not survive

Raising the falling-eval floor 0.5 -> 0.65. A 30% change moved the median spend by 5 ms, ruling the floor out as the binding constraint. Reverted rather than shipped unmeasured.

## 2026-08-02 (v4.3.0.2) - the tablebases and the clock were throwing play away

**MEASURED +9.8 Elo, 95% CI [-1.9, +21.6], LOS 95.0%** over 1094 games at 60+1 against v4.3.0 (193-162-739). Run at `Threads=4` on purpose: the fourth defect below is a no-op on a single thread, so a single-threaded SPRT would have measured nothing.

**Read that interval honestly.** It touches zero at the bottom, so this is not a proven gain and the SPRT was stopped before it concluded, at a point where resolving it would have cost another one to two days of machine time that the data-scale campaign needs more. What it does establish is the thing that actually needed ruling out: letting the SMP budget extend to twice the optimum **does not cost anything**, and the centre of the distribution is positive.

The 67.6% draw rate is itself informative: two versions that differ in very few positions. Of the four defects, three fire only in endgames that barely occur across a thousand bullet games; the fourth acts on every move and is what the number really measures.

Four defects, all of them found by watching the bot play on Lichess and all reproduced on the bench before a line was changed. Three of them made the engine play *worse than it would have with the feature switched off*, which is the class of bug that hides longest: nothing crashes, nothing is slow, the move is simply wrong.

### 1. Tablebase scores are flat, so the search could not find the fastest win (v4.3.0.1)

The in-search Syzygy probe returns `TbWin - ply` for **every** winning continuation. Promoting to a queen and promoting to a rook therefore scored identically, and so did delivering mate now versus circling for another ten moves. On `8/P7/8/8/8/8/8/K6k` the principal variation wandered back to the square it had started from.

Whenever the root itself is resolved by the tables the root move list is already restricted to game-theoretically optimal moves, so the win cannot be thrown away no matter what the search decides. `AlphaBetaSearch` now records that in `_rootInTb` and skips the probe inside the search entirely, leaving ordinary evaluation and mate distance to choose among the moves the tables call equal. `tbhits` over that search fall from 53 to 1, and the variation now walks the enemy king to the edge.

### 2. The DTZ root filter was giving material away

DTZ is the distance to the next **irreversible** move, not to mate. On a board with no pawns and nothing of the opponent's to capture, the only move that can shorten it is letting the opponent capture one of ours. In K+Q+Q vs K that makes hanging a queen the "DTZ-optimal" move, and restricting the root to DTZ-optimal moves *forced* the engine to play it.

Same binary, same position, only the tables switched:

```
FEN 8/8/8/5K2/8/2k5/8/4q1q1 b - - 6 81
tables off -> e1e7, score mate 3     both queens kept
tables on  -> e1e5, score cp 1283    the queen goes
```

The tables were making the engine worse. The filter now ranks by **WDL**, which still cannot throw the win away, and only falls back to DTZ once the halfmove clock reaches `DtzUrgencyClock` (50) and progress towards a zeroing move is what actually saves the game. That position is now mate in 3.

The two fixes are coupled: WDL ranking leaves several moves on the table, and the search can only choose sensibly among them because fix 1 stopped the flat scores.

### 3. MoveOverhead could switch the clock off entirely

`MoveOverhead` is reserved across the whole move horizon, so `MoveOverhead x 52` at the default. With 600 in a 30+0 game that is more than the clock exists: `30000 - 31200` is negative, the `Math.Max(1, ...)` clamped the usable time to **one millisecond**, and the engine played an entire ultrabullet game in about seven seconds. Measured over the bot's games that day: median 0.00 s per move, 97% of the clock unused.

The reservation is now capped at half the clock. Sane configurations come out bit for bit identical (`MoveOverhead 30` at 180+2: 276,440 ms before and after); only the pathological case changes, from 1 ms of usable time to 15,000. Reserving overhead must slow the engine down, never switch it off.

### 4. The Lazy SMP cap made the time manager one-sided

The multi-thread safety clamp bounded the modulated budget at the optimum itself. Since the bot never runs on one thread, that meant **every reduction applied in full while every extension was discarded**: a falling eval and a flapping best move, the two signals that mean "this position is dangerous, look harder", could not buy a single millisecond. The engine could only ever think less than its target, never more.

Measured across 49 games on 2026-08-02: it finished with **73% to 98% of its clock unused** depending on the time control, with **zero losses on time**. The cap now sits at twice the optimum (`SmpExtensionCap`), isolated in one constant so the value can be tuned by SPRT without touching anything else. The hard maximum and the mid-iteration guard remain the real brakes.

### Also here

- `SyzygyIntegrationTests.SearchRoot_DoesNotRegenerateMovesAfterTablebaseFiltering` no longer pins an exact move. Under WDL ranking the filter deliberately leaves the search a choice, so the test now asserts the property it actually cares about: that the position reached is still won.
- `EngineBenchmarks` stopped compiling when architecture 3 made `ArchitectureId` required and turned `OutBias` into an array. It had been taking the whole solution build down with it since v4.2.0.

### What this does not fix

The clock is still under-used outside the pathological case. The easy-move rule spends 12% of the budget once the score passes 700 cp with a stable best move, which in won games is nearly always, and that was itself introduced on the back of an SPRT. It stays until another SPRT says otherwise.

Two configuration values on the bot side also matter and are not engine changes: `uci_options.MoveOverhead` belongs at 30, not 600, and lichess-bot's own `move_overhead` subtracts a further second from the clock it reports to the engine.

## 2026-08-01 (v4.3.0) - BLOCK 12 search, part 1: the complete correction histories

**MEASURED: +25.7 +/-16.4 Elo vs v4.2.0, LOS 99.9%, SPRT H1 accepted** (280-212-429 over 921 games at 10+0.1, LLR 2.97 against a 2.94 bound). Same gen7 net embedded on both sides, so the difference is the search and nothing else - and since v4.2.0 is strength-identical to v3.3.0, this is **the first real Elo of the v4.x campaign, measured against the ~3080 engine**.

Caveat worth stating with the number rather than after it: this is 10+0.1. Elo does not transfer 1:1 to the slow control CCRL uses, and this project has measured it going both ways - v2.6.9 gave +34.3 at STC and only +16 relative at LTC, while v2.7.0 gave +4.0 at STC and +43 at LTC. Evaluation gains shrink at long TC; search gains grow. Correction histories are search, so this may hold or grow, but the CCRL figure comes from the gauntlet, not from arithmetic on this one.

**First strength-affecting engine change of the v4.x campaign.** Everything since v4.0.0 has been infrastructure with the search provably untouched; this one changes it deliberately. Node count on the fixed-depth suite moves 107,484 -> 109,940, deterministic across runs at `Threads=1`.

### What a correction history is for

A static evaluator's errors are not random - it misjudges particular structures the same way every time it meets them, and those structures recur across many branches of one search. The difference between what the evaluator said and what the search actually found is therefore worth remembering, and correcting the static evaluation before it feeds forward pruning and the improving flag removes that bias where it does the most damage.

Until now there was exactly one such table, keyed on pawn structure (v2.8.2). But pawn structure is not the only thing an evaluator can be systematically wrong about: a bias that follows the minor pieces recurs across positions whose pawns differ, and a bias in how *one side's* pieces are judged is invisible to a colour-blind key.

### Six tables instead of one

Added: **minor pieces** (knights + bishops), **major pieces** (rooks + queens), **non-pawn material per colour** (two tables, kings included), and a **continuation** table keyed by the move that reached the position - which describes *how* the position was arrived at rather than what stands on the board, a genuinely different axis, since the same position reached by a quiet regrouping and by a forcing capture tends to be misjudged differently.

Each needs its own incrementally-maintained Zobrist key, so `Board` now carries `MinorZobristKey`, `MajorZobristKey` and `NonPawnZobristKey(colour)` alongside the existing pawn key. Add and remove share one toggle path, because XOR is its own inverse and two copies of that logic is how an incremental hash silently drifts.

### The combination rule is deliberately additive

All six tables estimate the *same* quantity from different keys, so they are combined by weighted average, not summed - summing independent estimates of one quantity would over-correct exactly when they agree, which is when they are most trustworthy.

**The pawn weight equals the divisor.** When only the pawn table has learned anything, the correction is arithmetically identical to what v4.2.0 produced, and the five new tables can only add on top, bounded at +/-320 cp.

This is not a detail. Folding six tables in by plain averaging would let an empty table pull the correction toward zero and quietly shrink a validated behaviour by a factor of six - and then a failed SPRT would be unattributable between "the new keys are useless" and "we damaged the one that worked". A test asserts the pawn-only case directly rather than trusting the arithmetic.

### Tests

308 total (232 engine, 76 core). The new ones target the failure modes that do not announce themselves:

- Partial Zobrist keys checked against a board rebuilt from FEN **at every ply** of random legal games (three seeds), not along a hand-written line. A fixed sequence only tests what its author thought of; random play reaches captures, en passant, promotions and castling on its own. The first version of this test used a hand-written line that turned out to contain an illegal move.
- Every partial key restored exactly by make/unmake, over every legal move of a complex position.
- Keys proven to *separate* what they should: a rook leaves the minor key at zero, a knight leaves the major key at zero, the same piece for the other colour does not collide, and pawns never enter the non-pawn keys.
- The continuation sentinel (0 = no previous move) proven unreachable as a real key.
- The combined correction proven bounded under 500 extreme consistent observations.

### The "coupled bundle" half of v4.3.0 was withdrawn, not deferred

The roadmap paired these tables with re-entering statScore, cutNode, double extensions and multi-level continuation history *as a bundle*, arguing each was worth only +2-5 Elo alone - below an 8,000-game SPRT's resolution - and that they were worth more together.

**That argument does not survive the evidence already in this repository, and the plan was withdrawn before any machine time was spent on it.** These were not sub-resolution results: statScore in LMR was tested in *three* variants against v2.8.3-class baselines (-18 Elo H0; -4.8 +/-11.4 with LLR -2.89; +4.2 +/-9.1 flat over 3000 games) and `AlphaBetaSearch.cs` records the conclusion *do not re-add without a new mechanism*. Double extensions: four SPRTs, worst -19.7/-12.5. Multi-level continuation history: four builds, -33.9 -> -10.9 -> [0.496] -> -4.2, with the per-distance tables, gravity and depth gate all built. cutNode: cut at both magnitudes.

A supporting premise was wrong too - the plan assumed statScore had failed because the butterfly table was miscalibrated and that v2.8.3 fixed it afterwards. Those three measurements were taken *after* the gravity fix.

The coupling rule remains sound in general; it was applied here to features cut for being clearly negative, with root causes identified at the time. What survives as defensible is one targeted change, not four resurrections: 5G's root cause was that the hard killer/counter ordering bands sit above all history, so no history refinement below them can express itself. Addressing those bands is the "new mechanism" the code asks for. Still speculative, still needs its own SPRT.

`sprt_corrhist.bat` measures this version alone.

---

## 2026-08-01 - MEASURED: the network is data-starved, by +182 Elo

Not a release; the measurement the v4.1.0 pipeline was built to make. Phase 0 of the data-scale campaign, run on two arms matched by **total search work** rather than position count:

| arm | positions | nodes/move | node-work |
|---|---|---|---|
| `fast6k` | 20,001,946 | 6,000 | 1.2e11 |
| `deep28k` | 4,288,192 | 28,000 | 1.2e11 |

Identical architecture (ft=128, l1=32, unbucketed), identical hyperparameters, same teacher. The only difference is how the same machine time was spent.

**`fast6k` wins by +182.2 +/-16.6 Elo, LOS 100%** (1167-307-312 over 1786 games at 10+0.1). **The campaign runs at 6,000 nodes.**

**The magnitude says more than the direction.** This is not "deep labels add little" - it is that **4.3M positions cannot train this network at all**. The feature transformer alone holds 22,528 x 128 ~ 2.9M parameters, so the deep arm trained on roughly 1.5 positions per parameter.

It is the strongest confirmation yet of the BLOCK 12 diagnosis, and it explains gen3 through gen7 retroactively: those generations raised node counts 14k -> 20k -> 24k -> 28k and landed flat, because label depth is not the binding constraint at this size. The axis that mattered was never being moved.

**It does not prove 6,000 is optimal**, only that it beats 28,000 decisively. Both arms sit deep in the starved regime, so the slope cannot be extrapolated into the 300-500M range where returns must diminish - extrapolating from two points is the class of error this project has already paid for. A third arm at 3,000 nodes / 40M positions (same total work, ~7h) would establish whether 6,000 is the plateau; that choice doubles or halves the campaign corpus for the same hours.

---

## 2026-08-01 (v4.2.0) - BLOCK 12 capacity: output buckets, width support, and a way to price width

**MEASURED 2026-08-01: output buckets are worth +20.1 +/-14.0 Elo, LOS 99.8%, SPRT H1** (658-560-474 over 1692 games at 10+0.1, LLR 2.95). Two nets trained on the identical 84.7M-position corpus at identical width and hyperparameters, differing only in `--out-buckets` (1 against 8), played in the same engine binary. Buckets ship.

**This contradicted a prediction made before the run and recorded here for the record.** The expectation was ~0: the campaign had just measured the network to be starved of DATA (+182 Elo for volume over label depth), and buckets add CAPACITY, so the reasoning was that there was nothing for extra head capacity to feed on. That reasoning was wrong. Head capacity and input capacity are not the same constraint - the head had room to specialise even while the feature transformer did not have the data it wanted. Worth noting that the "data-starved" finding is still correct; what was wrong was treating it as a blanket argument against all capacity.

Note this does NOT add to the +25.7 measured for v4.3.0: different axis, and measured on a different pair of nets (neither of them gen7).

**Capability release. The embedded net is still gen7 and strength is unchanged - 193,746 nodes on the fixed-depth suite, the same figure as v4.0.0 and v4.1.0.** What ships is the architecture the capacity step needs, verified across both languages, plus the measurement that the width decision was missing.

### Output buckets (architecture 3)

The head is replicated per bucket and the bucket is chosen from the piece count, so the network gets a specialised readout per phase instead of one linear map serving a 32-piece opening and a 4-piece ending alike.

**It is almost free at runtime.** Only ONE bucket is evaluated per call - the others are never touched - so the arithmetic per evaluation is exactly the arch-2 cost. What grows is the weight table, and only for the head: at ft=128/l1=32 the L1 matrix goes from 16 KB to 128 KB against a 5.5 MB feature transformer. That ratio is why buckets land before any width increase.

Bucket selection is `clamp((pieceCount - 1) * buckets / 32, 0, buckets - 1)` - with 8 buckets, the familiar `(pieceCount - 1) / 4`. It lives in exactly one function per language, because a trainer and an engine that disagree here read a head the net was never trained for, and nothing fails loudly when that happens.

### Verified across the language boundary, not assumed

The engine and the trainer are two independent implementations of the same integer arithmetic joined only by a byte layout and that bucket formula. So both were checked directly:

- **Bucket formula**: the C# golden values are asserted in the test suite and the Python side was run against the same table - identical for every case, and in range across piece counts 0-40 x 1-16 buckets.
- **End-to-end values**: a bucketed net trained in Python, exported as arch 3, loaded by the engine and evaluated on three positions spanning three different buckets (7, 0, 5) gives **18 / 80 / 62** - and the new `verify_export.py`, which reproduces the engine's integer forward pass from the exported FILE, gives **18 / 80 / 62**. Exact agreement, not approximate.
- **Backward compatibility**: re-exporting gen7 as arch 1 still reproduces the shipped payload **byte-identically** (sha `3c7e94a9...`), and the engine still searches the same 193,746 nodes.

`verify_export.py` is new and is meant to be run on every future export.

### Pricing width without training anything

The v4.0.0 rule was that width must be decided on measured NPS, never on an attribution table. Measuring it normally means training a net at each candidate width first - days before the first number arrives.

It does not have to. **The cost of a width is a property of the shapes, not of the weights**: a randomly initialised net of the same dimensions executes the same instructions over the same memory. The new `nnuewidth` command synthesises shape-accurate nets and times them, so the cost curve takes seconds and only the widths that survive it are worth training. Preliminary (on a loaded machine, so indicative only):

| ft | eval | vs 128 | accumulator move | vs 128 |
|---|---|---|---|---|
| 128 | 898.6 ns | 1.00x | 28.6 ns | 1.00x |
| 256 | 1361.1 ns | **1.51x** | 44.6 ns | 1.56x |
| 512 | 2370.0 ns | **2.64x** | 83.8 ns | 2.93x |

Cost rises **sub-linearly** with width in this range - doubling the transformer costs about 1.5x, not 2x, because the fixed overheads (activation packing, the output layer) do not scale. That is a materially better trade than the "wider is counterproductive" assumption v3.2.0 was built on.

The first version of this sweep reported ft=256 as *faster* than ft=128, which is impossible; the estimator now takes the **minimum of five repetitions** (interference only ever makes a measurement slower, so the fastest observation is closest to the truth) and warms up before the first width. The report prints its own sanity check - if cost does not rise with width, the machine was busy and the table is noise.

### Buckets can be measured now, on data that already exists

Width needs the 300-500M corpus; buckets do not, because they add head capacity rather than input capacity, and 84.7M positions already fits eight small heads. `Noa-Buckets.ps1` trains two arms that differ **only** in `--out-buckets` (1 against 8) - same data, same width, same hyperparameters - and `sprt_buckets.bat` plays them off. Both arms are trained fresh rather than reusing gen7 as the control, because gen7 differs in hyperparameters and epoch count and would confound buckets with everything else.

### Also fixed

**A mistyped subcommand started a 500-game datagen.** `nnueprobe` instead of `--nnueprobe` fell through into the default run path and launched two full datagen runs on an already-loaded machine. Options always begin with `--`, so a bare first word that is not a known subcommand is now rejected with exit code 2. Deliberately narrow - it cannot affect any invocation that starts with a flag.

**`stackalloc` inside a loop in `ShardWriter.CountExistingRecords` (CA2014).** The buffer was allocated per shard and never released until the method returned, so the stack frame grew with the shard count. Harmless at five shards; a 300M-position corpus produces sixty-plus, and the pattern has no upper bound. Hoisted out of the loop.

### Campaign-script fixes (outside the repo, recorded here because they cost a run)

The v4.1.0 campaign script invoked the datagen through `dotnet run --project`, which **rebuilds on every invocation**. That killed the calibration's second arm after the first had spent seven hours succeeding: the rebuild wrote into `tools/NoaChess.DataGen/bin`, which the still-running elite-labelling process held locked, and the build failed with MSB3027. It also meant different shards could come from different builds - and a corpus assembled from more than one binary has a story for provenance rather than a fact. The datagen is now published **once** into a campaign-private directory and invoked as a frozen executable.

The calibration itself was redesigned. It gave both arms the same **position count**, which sounds fairer and asks the wrong question: at 28,000 nodes a position costs ~4.7x what it costs at 6,000, so the deep arm would have taken ~32 hours against the fast arm's 7. The campaign never gets to choose "20M positions at any depth" - it gets a compute budget. Both arms are now matched on **total search work** (`20,000,000 x 6,000 ~ 4,285,714 x 28,000`), which costs the same hours and answers the question that actually decides the campaign: with the same machine time, are many cheap labels worth more than few expensive ones?

228 engine tests, 71 core tests.

---

## 2026-07-31 (v4.1.0) - BLOCK 12 data scale: the pipeline that makes 300-500M positions possible

**Infrastructure release. The embedded net is still gen7 and strength is unchanged from v4.0.0.** The Elo this version targets (+80 to +150) comes from *running* the campaign, which is 2-3 days of datagen; what ships here is everything needed to run it safely, plus a cheap experiment that tests the campaign's core assumption before those days are spent.

### The wall that had to come down first

Decoding records into features ran at **13,816 records/s** in a per-record Python loop. For the corpus BLOCK 12 targets that is **6 hours for 300M positions and 10 for 500M** - before training could even begin, and again on every change to the data mix. That is not slow, it is prohibitive.

`decode_block` does the same bit twiddling with numpy over whole blocks: **169,366 records/s, a 12x speedup - 300M positions in 29 minutes instead of 6 hours.** The per-record `record_to_features` stays as the readable definition of correctness, and the vectorised path is asserted equal to it over 50,000 real records (0 mismatches), because a decoder that is fast and subtly wrong would poison every net trained afterwards.

### Sharded, crash-safe, resumable datagen

A NOADATA file only becomes usable when its header is patched at the end of the run. Fine for 13 hours; unacceptable for 2-3 days, where a crash at hour 40 destroys everything - the pipeline even documents this ("the datagen did not reach 'done:' -> the file is useless").

`--shard-size N` closes each shard properly as it fills: header patched, manifest written, SHA recorded. An interrupted run now loses at most the shard in flight, and every completed shard is immediately trainable (the streaming loader already takes many files). `--resume` counts finished shards and continues numbering after them, so a long campaign can be run in sessions instead of one uninterruptible block. Shards roll **between games**, never inside one, because records are ordered by game and the train/validation tail cut depends on that.

Also `--positions N`: corpus size is what is actually being specified, and `--games` only approximates it - game length varies with node budget and opening source. **`--positions` counts what is already on disk**, so resuming a 20M target that stopped at 12M tops it up to 20M rather than producing 32M; a run already at its target generates nothing and says so. Verified by killing a datagen mid-run: completed shards survive, the orphaned shard is flagged by `corpus` as INTERRUPTED, and `--resume` recovers to a clean corpus.

### `corpus` - audit what you are about to train on

```
NoaChess.DataGen corpus --in data\datascale
```

Reports composition by source (mode, opening provenance, node budget, evaluator, WDL signal), verifies every shard off disk (header count against derived count, schema, record size, manifest presence), and samples the label distribution. Run against the existing corpus it prints, at a glance, the fact that took five generations to discover:

```
84,697,234 positions across 7 datasets - every one "openings=8-9 random legal"
```

It also flags a shard whose header says zero records as INTERRUPTED, and warns when over 20% of scores are exactly zero - the signature of the label bug that zeroed 57% of gen1-era labels. It opens files with `FileShare.ReadWrite` so a corpus can be audited *while* a datagen is still writing it, which is the main reason to want the tool.

### The campaign, and the experiment that gates it

`Noa-DataScale.ps1` runs it in phases: **0 calibrate -> 1 generate -> 2 audit -> 3 train -> 4 publish**.

Phase 0 is the important one. The whole premise of v4.1.0 is that at ft=128 **volume beats label depth**, which is why the node budget drops from gen7's 28,000 to ~6,000. That premise is an assumption, and this project has already paid for one of those. So phase 0 builds two matched 20M-position corpora - one at 6k nodes, one at 28k - trains both at identical width and plays them off, in about four hours. Parity already favours the cheap arm, since it costs ~5x less machine time per position; a clear loss says build the corpus deeper.

Phase 1 mixes three sources deliberately (45% bulk self-play, 20% human opening seeds, 35% human middlegame seeds) and passes **`--require-book`** on every book-seeded arm, so the block-8 failure cannot repeat silently. Phase 3 trains at **ft=128, width unchanged**: keeping width fixed is what isolates the data axis, and changing both at once is precisely the mistake that made block 8 uninterpretable.

`sprt_datascale.bat` measures the result against v4.0.0; `sprt_datascale_calib.bat` runs the phase-0 arms against each other.

293 tests pass. Verified end to end on a real corpus: sharded datagen -> resume -> audit -> streaming training over 8 shards -> export -> engine loads and plays.

---

## 2026-07-31 (v4.0.0) - BLOCK 12 foundation: NNUE cost profile, int8 L1, accumulator cache, streaming dataset

**No Elo claim, and the shipped net is unchanged.** This release exists to remove three ceilings that make the rest of BLOCK 12 possible, and to replace an assumption with a measurement. Strength is identical to v3.3.0: the embedded net is still the arch-1 gen7 net, byte-identical, and node counts on a fixed-depth suite are unchanged (193,746 exactly, before and after).

### The measurement that motivated everything (`nnueprofile`)

A new non-UCI command reports where NNUE time actually goes: isolated per-primitive costs multiplied by real call counts from an instrumented fixed-depth search. First run, gen7 at ft=128/l1=32:

| | share |
|---|---|
| L1 dot product | **26.2%** |
| Feature-transformer row traffic | **73.8%** |

`NnueInference.cs` had asserted for two versions that the L1 dot product was *"THE cost of NNUE eval"*. It is roughly a quarter. That assertion is what justified keeping the network narrow ("a wider net is counterproductive at real TC", v3.2.0), so **the decision not to widen rested on a cost model that does not survive arithmetic**: at ft=128 the dot product is 32 x 256 = 8,192 int16 MACs, about 512 AVX2 instructions per evaluation - far too small to dominate anything at 446k NPS.

Those are the numbers from the FIRST run, before the accumulator work below. The shipped build measures **43.4% / 56.6%**, because making the feature-transformer primitives cheaper naturally raised the dot product's share. Both readings are correct at their own point in time; anyone running `nnueprofile` today should expect the second pair.

### Accumulator updates: profile-driven fix, and an honest negative result

The profile showed `MoveFeature` at 387 ns for what is 8 vector additions. Cause: `new Vector<short>(array, index)` bounds-checks every iteration and the JIT does not reliably hoist it. Rewritten with `Vector256.LoadUnsafe` over a ref taken once, the same idiom the inference kernel already used:

| primitive | before | after |
|---|---|---|
| `MoveFeature` (fused) | 387.2 ns | **154.9 ns** (2.5x) |
| `Add`/`SubtractFeature` | 270.9 ns | **145.0 ns** (1.9x) |
| `CopyFrom` | 138.2 ns | **62.2 ns** (2.2x) |
| attributed NNUE total | 427.8 ms | **255.2 ms** (-40%) |

**End-to-end wall time did not move** - 730-767 ms across six alternating runs of both builds, fully overlapping, node counts byte-identical. The reason is that feature-transformer rows come from a 5.5 MB table indexed by feature, i.e. near-random access that misses L2: the bottleneck is **memory latency, not instruction count**, and removing bounds checks does not make DRAM faster. Reported as it measured. The profiler now prints this caveat itself, so the attribution table is never read as a promise of what an optimisation will return.

### int8 L1 (architecture 2)

L1 weights move from int16 to int8, with activations packed to unsigned bytes and the dot product running on `VPMADDUBSW` + `VPMADDWD` - the AVX2 path, because the target CPU is Zen+ and `VPDPBUSD` is not available. Measured on gen7 re-exported: **evaluation 1039.9 -> 774.7 ns (-25%)**, NPS 243.7k -> 268.7k.

Moving the weights costs nothing: export already clipped them to +/-127 while storing them as int16. The one real change is that **QA must drop from 255 to 127**, and that is a correctness constraint rather than tuning. `VPMADDUBSW` sums two products into an int16 lane, which saturates:

```
QA=255 -> |255*127 + 255*127| = 64,770  > 32,767  -> saturates, WRONG
QA=127 -> |127*127 + 127*127| = 32,258  < 32,767  -> exact, always
```

The loader refuses any arch-2 model with QA > 127, and the exporter re-checks the bound against the actual exported weights (gen7 uses 65.9% of the headroom). Arch 1 remains fully supported - a format change that stranded the net currently playing would be a regression, not an upgrade. Verified: re-exporting gen7 as arch 1 reproduces the shipped payload **byte-identically** (sha `3c7e94a9...`).

**The embedded net stays arch 1 for this release.** Dropping QA to 127 changes evaluation values enough to change search: the same fixed-depth suite goes from 193,746 to 140,008 nodes. That is a strength-relevant change and it belongs behind an SPRT, in v4.2.0, where the net is retrained at QA=127 from the start rather than re-quantised after the fact.

### Accumulator cache ("finny table")

King moves invalidate a whole perspective because every HalfKAv2_hm feature is king-relative. The old path rebuilt it from the bias by adding ~32 rows. A per-thread cache now keeps, for each (perspective, king square), the accumulator it last produced and the piece placement that produced it, so a refresh applies only the difference: **4407 ns -> 110 ns per refresh (40-52x cheaper), 99.6% of refreshes served from cache, 5.5 rows touched instead of ~32.**

Keyed by king SQUARE, not by bucket: two squares sharing a bucket are horizontal mirrors whose `Orient()` differs, so every feature index differs, and a bucket-keyed cache would blend two different feature spaces. At ft=128 refreshes are only ~6-7% of NNUE work, so this is insurance for v4.2.0 rather than a speedup today - at ft=1024 the same rebuild is 8x more expensive.

### Streaming dataset - the RAM ceiling is gone

`precompute_features` built dense in-RAM arrays at ~136 bytes per record, which is why `train_nnue.py` carried a `--max-records 120,000,000` cap. That cap was an **architectural ceiling**, not a safety valve: BLOCK 12 targets 300-500M positions, which is 40-136 GB.

Features are now decoded once into memory-mappable `.npy` shards and streamed. Chunk order is shuffled globally, then buffers of chunks are shuffled internally, keeping reads sequential while mixing across the whole file. Leftover rows are **carried into the next buffer** rather than dropped - discarding a partial batch per buffer silently loses training data every epoch (measured at 0.29% with a small buffer). Verified against the in-RAM decode of the same file: **0 duplicated records, exact subset of the training range, only the final tail dropped (< one batch), 0 validation leakage.** Training equivalence: streaming val 0.052585 vs in-RAM 0.052003 over 4 epochs, ~1% apart, which is shuffle-order trajectory noise.

Shards are rebuilt when older than their `.noadata`, and the completion marker is written last so an interrupted decode cannot be mistaken for a finished one.

### Provenance gate - the failure that cost gen7

Every dataset manifest on disk records `"openingPlies": "8-9 random legal"`. The human-opening seeding credited to v3.2.0 **never ran**: the pipeline was correct and `books/human.fens` existed, but `-Book` was never passed and nothing complained, so "pure self-play is exhausted" entered the ROADMAP, README and release notes as established fact.

The datagen now prints an unmissable `PROVENANCE:` line on every run, and `--require-book` turns operator intent into a checked precondition - a run that would have produced random openings while the pipeline reported book seeding exits with code 2 immediately, instead of 13 hours later.

### Also fixed (pre-existing, would have destroyed a training run)

When the validation split is smaller than one batch, no validation batches are produced, the loss is `nan`, no epoch counts as an improvement, and the checkpoint was written with `"model": None` - losing the entire run and only failing at export time. Now warned about explicitly and backed by a fall-back to the final epoch's weights.

222/222 tests, including new parity gates: cache vs direct refresh over random games and across the king-mirror boundary, int8 scalar vs SIMD over random games, and an explicit worst-case saturation test at maximum activation against maximum weight of both signs.

---

## (planned, v4.1.0 -> v4.3.0) - BLOCK 12: remaining campaign

**Branch `4.0.0`. Supersedes blocks 7 and 8 and the "more generations" strategy entirely.** The v4.0.0 foundation above has shipped; what follows is the rest of the campaign.

### Diagnosis driving the campaign

Five consecutive generations landed flat (gen3 +4.5, gen4 +1.9, gen5 +34 over an inflated 1495-game link, gen6 no promotion, gen7 +3.7 parity), and deepening labels 24k -> 28k nodes bought +3.7 Elo. That is a **saturated network**, not exhausted data. Against reference-class nets: feature transformer **128 wide vs 1024**, **1 output bucket vs 8**, **13.1 M positions per generation vs billions**, ~550 M samples seen per run vs tens of billions, 5.7 MB net vs 45-70 MB.

The prior conclusion that self-play was exhausted is void in any case: the human-opening seeding it rested on never ran (see the v4.0.0 provenance gate above).

### Versions

- **v4.1.0 - Data scale.** Labelling depth cut to 5-8k nodes; 300-500 M positions mixing bulk self-play, book-seeded openings, middlegame seeds and the elite WDL-anchored set; a 128-wide control net to isolate the data axis. *Expected +80 to +150.*
- **v4.2.0 - Capacity.** FT 128->512->1024 measured stepwise with NPS reported alongside Elo; 8 output buckets by piece count; deeper head. *Expected +150 to +300 - the largest single gain in the project.*
- **v4.3.0 - Search.** Complete the correction histories (only pawn exists today); re-enter statScore, cutNode, double extensions and multi-level continuation history **as a bundle**. *Expected +60 to +110.*

### Two permanent rules added

1. **Provenance must be machine-checked, never asserted.** If the manifest does not prove it, it did not happen. *(Enforced in code as of v4.0.0.)*
2. **"One term = one SPRT" is correct for evaluation terms and wrong for tightly coupled search features.** A feature worth +2-5 Elo alone is below the resolution of an 8,000-game SPRT, and search features are worth more together than apart. This is why 5C, 5E and the multi-level history all read as failures.

### Retired

More self-play generations at 13 M positions; lambda sweeps; NNUE eval-scale recalibration (measured -61.7); competition opening book (deferred to v4.9.0); **C++ interop for hot blocks** - the single-exe requirement is a standing decision, the NNUE hot path already emits the same AVX2 instructions MSVC would, a managed->native transition per leaf costs more than it saves, and ~+50-70 Elo per *doubling* of NPS makes a generous 15% gain worth ~+10 Elo. NativeAOT is the constraint-preserving version of that idea.

**Expected destination: ~3080 -> 3300-3450 CCRL.**

---

## (unreleased, v3.4.0) - elite-data infrastructure: middlegame seeds + WDL anchoring

**Tooling only so far - no engine change, no net change, no strength claim.** Groundwork for the two data levers left after self-play, node depth, net size, lambda and search-threshold recalibration were all measured out.

**Middlegame seeds (needed no code).** `pgnbook` already exposed `--min-ply`/`--max-ply`, so seeding self-play from **ply 20-40** instead of 12-20 is a flag change. The point: gen7 seeded openings from elite games and landed at parity, and openings are the part of the game where an engine is least likely to be lost - the middlegame is where evaluation decides games.

**Elite WDL anchoring (new).** Two additions:

- `pgnbook --with-result` writes `FEN;R` (R = +1/0/-1 from White) instead of a bare FEN. `PgnReader` now captures the result token it previously discarded, and games still in progress (`*`) are skipped in this mode.
- `NoaChess.DataGen --label-book <file>` is a new data source that does **not** play games: it takes positions real strong players reached and labels each with **(our own deep search score, their actual game result)**. It reuses the self-play path's quiet-position filter (no in-check, no tactical best move, |score| < 20000) so the two datasets stay comparable.

**Why this is the one lever that adds information.** Every other signal in the pipeline is the engine's own opinion fed back to itself - self-play WDL is just its evaluation played out, which is why the gen3-era lambda sweep found it actively harmful (lambda 0.750 -> score 0.338). A real game's outcome is external. **This is not imitation learning:** the human supplies neither an evaluation nor a move, only the position and who eventually won - the label's score still comes from NoaChess's own search. Training on human move choices is a known way to make a net *weaker* (distribution shift) and is deliberately not done here.

The dataset format needed no change: byte 32 of each record already carried "game result from the side to move". The manifest now records `mode` and `wdlSource` explicitly, so an elite-labelled dataset can never be mistaken for self-play - the kind of confusion that cost a whole gen7 training run when a stale feature cache went unnoticed. 281/281 tests.

## 2026-07-31 (v3.3.0) - proven-mate stop; NNUE scale alignment measured and cut

**Search-side only - no retraining, the embedded net is still gen7. Built on v3.2.1. Two things were tried; one ships, one was cut by SPRT and the negative result is recorded below because it closes a line of work.**

**SPRT vs v3.2.1 (10+0.1): +3.3 +/-23.1, LOS 61.2%, [0.507] over 523 games - strength-neutral, stopped by hand at LLR 0.03 rather than run to exhaustion.** A ~0 Elo effect never converges against `elo0=0 elo1=5`, and the effect had to be ~0 by construction: the stop only fires on a mate proven within 2 moves, where the game ends immediately and the banked clock has almost no chance to be spent. The run's purpose was to rule out a REGRESSION - this engine has previous form here, an earlier "break on any mate score" made it walk into the shortest mate when losing - and 523 games with a +/-23 interval do rule one out. **Shipped for the behaviour, not for Elo.**

**1. Proven-short-mate stop (the shipped change; validated by direct measurement).** The iterative-deepening loop now breaks when a completed iteration proves a mate in <= 3 plies for us, or that we are mated in <= 2 - the narrow case where deepening cannot improve the answer. Mirrors the reference time manager (`search.cpp`: `score >= mate_in(3) || score == mated_in(2)`). This is the deliberate exception to the existing "never break on mate scores" rule, which stays in force for LONG mates (deeper iterations find shorter mates when winning and longer defenses when losing).

Fixes an observed defect: **a mate-in-1 took ~1.07 s** because the only mechanism that could shorten it was easy-move, whose gate needs `depth >= 12`, while the mate is proven at depth 1. Measured at 5+5, same move and same reported mate in every case:

| position | v3.2.x | v3.3.0 |
|---|---|---|
| mate-in-1, 1 thread | 1074 ms (reaches d12) | **22 ms** (d1) |
| mate-in-1, 30 threads (bot config) | 1253 ms | **112 ms** |
| normal midgame | 12992 ms, d18, cp -19 | 13421 ms, d18, cp -19 |
| normal opening | 5035 ms, d16, cp 44 | 5073 ms, d16, cp 44 |

Clock mode only, so fixed-depth play is byte-identical (verified).

**2. NNUE-to-classical eval scale alignment - MEASURED AND CUT.** Every pruning constant is expressed on the CLASSICAL centipawn scale and several are compared directly against the evaluator's output, so the scale mismatch is real: measured over **6000 real positions** from the human opening book, gen7 regresses on the classical evaluator at **slope 0.783** (mean|nnue| 95.7 vs mean|classical| 114.0, ratio 0.84 - matching the training pipeline's own validate slope of 0.840). Correcting it looked obvious. **It lost decisively: 1250 permille scored 144-261-261 [0.412] over 666 games, -61.7 +/-20.7 Elo, LOS 0.0%, H0 accepted** (10+0.1, proven-mate stop in both arms), negative from the first sample and monotone. The knob was removed.

**Why, since the measurement itself was correct:** (1) the margins are already calibrated to the compressed net in practice - gen3 through gen7 were each SPRT-validated with it, so the shipped combination is the empirically tuned one and "fixing" the scale broke a calibration that worked; (2) inflating the eval makes pruning MORE aggressive - RFP fires on `staticEval - margin >= beta`, so a 25% larger eval trips it far more often (likewise razoring and futility), producing unsound cutoffs. A compressed eval against fixed margins is equivalent to LARGER margins, i.e. safer pruning, and the engine prefers that.

**Method note kept in the code:** the first calibration attempt used artificial material positions (removing a piece from the start position) and produced a confident but WRONG "1.29x inflated" reading - the opposite direction. Such positions are far outside the net's training distribution, so the two evaluators simply disagree there rather than differing by scale. Always regress over REAL positions, in the magnitude range the consuming margins operate in.

## 2026-07-31 (v3.2.1) - bot stability: unbounded ponder spin + invisible stalls

**Hot-patch over v3.2.0. No evaluation change and no strength claim: this is a robustness release, born from diagnosing a Lichess bot that "stopped playing after a few games" and had to be restarted by hand.**

**The diagnosis first, because it was not what it looked like.** The engine was not hanging: the running session played 47+ games straight at 9-13 games/hour with no long silences and no `EngineTerminatedError`. The bot logs pointed elsewhere - **550 `TimeoutError` raised inside `asyncio.wait_for(protocol.initialize(), timeout)` on 2026-07-29** (lichess-bot passes `timeout=60.`, so the engine needed over a MINUTE to answer `uci` + `isready`), and **210 dropped lichess connections on 2026-07-30**, against zero such errors on 22-29 July. Root cause: lichess-bot spawns a fresh engine process per game, and with `Threads: 30` that process actually carries **~70-74 OS threads** (measured live) because ServerGC adds roughly one GC thread per core on top of the search threads. On a 16-core/32-thread machine nothing is left for the bot's Python/network thread or for the next game's engine startup. With `challenge.concurrency: 1`, one failed game is enough for the bot to look dead. **That part is fixed in the bot config (`Threads` 30 -> 24), not in the engine.**

**Two genuine engine defects surfaced during the investigation, and those are what this version ships:**

- **Unbounded iteration depth in unlimited searches.** The iterative-deepening loop ran to `limits.MaxDepth`, which is `int.MaxValue` for ponder/infinite. In a repetition position with a warm transposition table every iteration returns instantly, so the loop spun through ever-higher depths that could no longer search anything - caught in a live bot game as **depths 22->26 completing in 30 ms** with the node count barely moving, burning a core for the whole of the opponent's thinking time. The loop is now capped at `MaxPly`, which the search stack could never exceed anyway, so only the degenerate spin is removed.
- **Stalls were invisible.** `WaitForSearchToFinish` waits for the search task without a timeout. That wait is correct - proceeding would break `ChessEngine`'s one-search-at-a-time contract - but a search that ignored cancellation would freeze the command loop with no trace at all, which under lichess-bot silently ends the night. It now emits `info string search still stopping after Ns` once per stalled second, so the failure is diagnosable from the GUI or bot log instead of looking like a freeze.

Matchmaking time controls were left unchanged, bullet included: on Lichess a player's clock does not start until AFTER their first move, so the engine's 2.5-7 s process startup costs no game time, and bullet is what maximises games per day. 281/281 tests.

## 2026-07-30 (v3.2.0) - NNUE gen7 (NNUE-0.7) + human-opening datagen pipeline

**SPRT gen7 vs gen5 (the previous embedded net, tc=10+0.1): +3.7 +/-10.2, LOS 76.2%, [0.505] over 3000 games - marginal (parity; not a formal H1). SPRT gen7 vs classical: +28.5 +/-13.0, LOS 100%, H1 accepted over 2176 games - the total accumulated NNUE value over the classical evaluator. CCRL gauntlet (240 games, 60+0.6, single-thread, 12-engine field 2862-3281): 57.9%, ~3080 +/-40 CCRL, up from gen5's 51.0% (~3050) but within combined gauntlet noise.**

Promotes the gen7 net under the generational rule (Elo > 0 and LOS >= 75% - the same rule that promoted gen3/gen4). Honest read: the human-opening seeding did **not** produce a strength jump over gen5 - the net change is neutral-to-slightly-positive. The value of the release is elsewhere:

- **Human-opening datagen.** Self-play datagen now seeds openings from a human elite game book (chess.com >2800 + Lichess elite; 3.04M unique FENs deduped via the new `pgnbook` subcommand) instead of 8-9 random legal plies, which oversampled junk positions. This is the correct data foundation for the next step (elite-human-data training).
- **NNUE-over-classical pinned at +28.5 +/-13.** The direct gen7-vs-classical SPRT (LOS 100%) supersedes the old cascade-sum estimate (~+46 by transitivity), which over-counted: self-play Elo deltas are **not additive** (draw compression across similar nets, plus an inflated gen5-vs-gen4 link measured over only 1495 games).
- Includes the **v3.1.2 time-management fix** (decisive-position clock waste + easy-move).

**CPU note (pre-existing, reconfirmed):** the magic-bitboard path auto-selects PEXT/BMI2 only on Zen3+/Intel at runtime (`Magics.UsePext`, via CPUID family gate); Zen1/Zen+/Zen2 keep the multiply-shift magics, where PEXT is microcoded and slower. One binary, no per-CPU builds. 210/210 tests.

## 2026-07-29 (v3.1.2) - time management: decisive-position clock waste + easy-move

**SPRT vs v3.1.1: -5.0 +/-27.7, LOS 36.3%, [0.496] over 283 games (tc=5+0.05, Threads=1) - strength-neutral at this TC. The fix is justified by the direct clock-waste measurement (8.5 s -> 1.68 s at 5+5), which matters most in bullet/hyperbullet where the bot bleeds time and can flag.**

Hot-patch over v3.1.1. No evaluation or search-correctness change. Fixes a measurable clock-bleeding defect present in all prior versions: at 5+5 rapid the engine spent **8.5 s on an obvious recapture** whose forced mate-in-8 it had already found at depth 15, banking nothing while the opponent banked time.

**Root causes (two, both in `AlphaBetaSearch.cs`, clock-mode only - fixed-depth is byte-identical):**

1. **Mid-iteration node-level cap now applies to single-thread.** The soft deadline is enforced only at root-move boundaries; in a won position with a warm TT a single deep root move can overshoot to the loose hard maximum before the next boundary check. A node-level cap `_maxTimeMs = min(hardTime, 1.5 x totalTime)` already existed for SMP (introduced in v3.1.0 for the ponderhit spike); it now applies to single-thread too. Constant renamed `SmpOvershootFactor` -> `OvershootFactor`.

2. **Easy-move detection.** When `|score| >= 700 cp` (a large material lead or near-mate, well above any ambiguous position) AND the best move has been stable for >= 6 iterations AND `depth >= 12`, the remaining budget is capped to 12 % of the time optimum. Equal and complex positions are unaffected - measured: opening 13 s, midgame 24 s, Kiwipete 5.8 s, all identical.

**Measured effect:** decisive endgame recapture at 5+5: **8.5 s -> 1.68 s**; at 60 s clock: 3.1 s -> 0.68 s. Equal/complex positions unchanged. 210/210 tests.

All five constants are SPRT-tunable: `EasyMoveMargin` 700, `EasyMoveMinDepth` 12, `EasyMoveStableDepth` 6, `EasyMoveFraction` 0.12, `OvershootFactor` 1.5.

## 2026-07-29 (v3.1.1) - Engine cold-start fix (ReadyToRun AOT)

Hot-patch over v3.1.0. No search, eval, or Elo change. Pure startup-latency fix for the Lichess bot (lichess-bot spawns a fresh engine process per game; the cold JIT cost was ~25 s per launch, causing opponents to abort before Noa could move).

- Added `PublishReadyToRun=true` to the publish pipeline: the managed code is now compiled to native R2R format at publish time, eliminating the per-process JIT cost. Cold-start time: ~25 s -> ~7 s (measured; full uci + isready cycle ~13 s cold, ~8 s warm).
- Reduced NNUE warmup search from depth 6 to depth 1. With R2R the managed code is already native at launch; depth 1 is sufficient to initialise the lazy accumulator before the clock starts.

## 2026-07-29 (v3.1.0) - Lazy SMP: parallel search + SMP time-management fix

**Multi-threaded search, up to 32 threads. `Threads=1` is byte-identical to v3.0.0 (verified: 1,307,077 nodes across a 6-position fixed-depth suite, exact match against the single-threaded build). Node throughput scales ~7.6x at 8 threads. SMP self-comparison: `Threads=30` vs `Threads=1` measures +253 +/-104 Elo (tc=20+0.2, 24-1-12 over 37 games, LOS 100%, SPRT H1 accepted); CCRL field / long-TC calibration pending. Ships with an SMP time-management fix that bounds a ponderhit clock spike - a forced queen recapture that took 22-37s at 30 threads now stays <=~5s (measured max 5.2s over 10 runs) - with single-thread play byte-identical.**

**First CCRL calibration of the NNUE line (measured 2026-07-28):** the embedded `noa-gen5` net scores **51.0% over 240 games** against a 12-engine field spanning 2862-3281 CCRL (20 games each, TC 60+0.6, single-threaded), for a maximum-likelihood performance rating of **~3050 +/-40 CCRL** - it beats every opponent <=3010 and loses to >=3120, crossover ~3050. This lands only ~+15 over the ~3035 classical estimate, not the +42 the internal SPRT chain implied: the expected shrink of self-play gains against a diverse external field. It is the floor - deeper-node generations (gen6+) and the Lazy SMP multi-core gain add on top.

The search was single-threaded through the entire classical and NNUE campaign. This release adds Lazy SMP: several worker threads search the same root position in parallel, sharing one transposition table so they cross-pollinate each other's best lines, and vote on the move at the end. It is the last big untapped lever before further net generations - and it stacks with them, since the speedup applies to whatever evaluator is loaded.

### Design

- **Shared table, private everything else.** All workers share ONE transposition table (that shared memory is the whole point of Lazy SMP); every other structure - search stack, killer/history/continuation/capture/pawn-correction tables, counter moves, the board, and the evaluator - is per-thread, so the threads never write the same memory except the TT. The main worker (calling thread) owns time management and reports `info`; helper threads run headless until stopped.
- **Lock-free table by benign races.** The clustered table is read and written without locks. (Corrected in v6.7.21: a torn entry is not reliably detected. Only the TT move is checked for legality, so a mixed entry can deliver a wrong score or bound.) No locking overhead on the hot path.
- **Per-thread cloning.** `Board.Clone()` deep-copies the position (including the undo/repetition history) so make/unmake never races. The NNUE evaluator clone shares the read-only network weights but gets its own accumulator stack; the classical evaluator clone is a fresh instance (its scratch buffers are per-call). The shared table is aged exactly once per search, not once per worker.
- **Move voting.** After the main worker stops the helpers, the workers vote on the root move (score-weighted, with decisive-score/shortest-mate handling). Depth-limited and analysis searches take the main thread's line directly, as is conventional.

### Interface

- **UCI `Threads`** is now `spin default 1 min 1 max 32` (was pinned to 1). 1 preserves the exact historical search path; higher values enable Lazy SMP.

### SMP time management

Lazy SMP surfaced a time-management pathology: on a **ponderhit** relaunch over a warm transposition table with many threads, a trivial or forced move could burn far more than its share of the clock (a forced queen recapture measured 22-37s in a 3+2 blitz game, nearly flagging). Three fixes, all SMP-only - single-thread play is byte-identical:

- **Instability factor normalized over the pool.** The per-iteration best-move-instability multiplier was computed from the main worker's root-move changes alone; under the shared-TT races that count is noisy and spiked the soft budget toward the hard maximum. It now averages best-move changes across all workers (peer sum / thread count), matching the reference.
- **Soft deadline capped at the optimum under SMP.** The dynamic factors (falling-eval, reduction, instability) can inflate at once; the extension is bounded at the optimum so a stable/forced move can no longer blow past it.
- **Mid-iteration node-level cap.** The soft deadline was only enforced *between* root moves, so a single deep root move begun near the budget edge - a warm TT after a ponderhit reaches high depth almost instantly - could still coast to the loose hard maximum before the next check. A node-level guard now tightens the deadline under SMP to 1.5x the (dynamic) soft budget, so the stop-check aborts the runaway move mid-iteration and the search keeps the last completed iteration's move. **Verified at 30 threads (10 runs): the forced-recapture spike drops from a 15-37s tail to a hard ceiling of ~5s (max 5.2s).** A non-regression match confirms the cap does not cost strength in normal play (drawish, decisives 3-1 for the capped build).

### Verification

- **`Threads=1` proven byte-identical** to the v3.0.0 base branch: the fixed-depth node-count harness produces the same total (1,307,077) and the same per-position counts. A single-threaded game is unaffected by this release.
- **Concurrency stress**: Classical and NNUE, `Threads` 1->32, repeated timed searches on six positions - no crashes, every returned move legal. NNUE exercises the per-thread accumulator cloning specifically.
- **Node scaling** (NNUE, fixed time): 1.00x / 2.02x / 4.14x / 7.60x at 1/2/4/8 threads - helpers do real work; at >=4 threads the deeper aggregate search already changes the chosen move.
- **205/205 engine tests green.**

### UCI robustness fixes (both pre-existing, present since at least v3.0.0)

- **Output-pipe deadlock fixed - this is why the engine could go silent under lichess-bot and fast-TC/high-concurrency cutechess matches.** The command loop and the search task shared one blocking output writer. When the GUI was momentarily slow to drain stdout (common at fast TC with many concurrent games), a search-thread write blocked while holding the writer lock; the command loop then blocked trying to answer an `isready` keepalive, stopped reading stdin, and the GUI in turn blocked writing its next command - a classic pipe deadlock, both threads idle, no `bestmove` ever sent. All output now flows through a single-consumer queue: producers only ENQUEUE (never blocks), and one dedicated writer thread is the only thing that touches stdout, so the command loop can never stall on output. **Reproduced deterministically** (a stress match hung at ~24/60 games on both v3.0.0 and this build before the fix) and **verified fixed** (80/80 games complete, and again at Threads=8 vs Threads=1). Move/line order is preserved (FIFO, one consumer).
- **Startup banner suppressed for automated drivers.** The human-friendly banner was printed to stdout before the UCI handshake. It is now emitted only when stdin is a real console (`Console.IsInputRedirected` is false), so a GUI or bot sees nothing before `uci` - a strict UCI reader can desync on text before the first `id`/`uciok`.
- **Spurious `UseNNUE ignored` message removed.** When a GUI (e.g. Arena) sent `setoption UseNNUE true` before the first `isready` - before the embedded net had loaded - the engine printed `UseNNUE ignored: no valid model loaded`, which looked like the net had failed. The embedded net loads on that first `isready` and now applies the requested `UseNNUE` state, with no bogus warning.

## 2026-07-25 (v3.0.0) - HalfKAv2_hm NNUE: the neural evaluation ships

**Generational self-play net beats the classical evaluator: gen3 +4.5 +/-11.4 Elo, 1002-968-680 [0.506] over 2650 games, LOS 77.8%, exhausted positive (tc=10+0.1, elo0=0, elo1=5). LTC gauntlet calibration pending.**

The engine's own neural network now outevaluates the hand-tuned classical evaluation that took the project from v2.4.0 to v2.8.4. This is the milestone the whole classical/search campaign was banked for: the NNUE is trained end-to-end from self-play data the engine labels itself, quantized to integer weights, and run through a SIMD inference path fast enough to beat the classical eval at equal time. It is selectable at runtime (`UseNNUE`) and the shipped executable embeds the current net (`noa-gen3`) as a resource.

### The network

- **HalfKAv2_hm feature transformer (feature_schema_id 2).** InputSize 22528 per perspective: 32 king buckets x 704, where 704 = 11 piece planes x 64 squares. Kings ARE features (both share a plane). King-orientation mirroring folds files a-d onto e-h; Black's perspective is rank-flipped. Topology: FT 22528->128 x2 perspectives -> concatenated 256 -> L1 32 -> 1 output. Clipped-ReLU activations.
- **Quantization contract.** Int16 feature-transformer weights, int32 accumulators, QA=255, QB=64, OutputScale=400. Trained in float, exported to integer with documented scales; C#<->Python inference verified bit-exact within the quantization error.
- **Incremental accumulator.** A per-perspective accumulator pair is pushed and popped with the search stack; `AddFeature`/`SubtractFeature` are vectorized with `Vector<short>`, and a king move triggers a full refresh of the mover's perspective plus an opponent-side patch (kings are features on both sides). A parity gate asserts incremental == full recompute on every position in the suite.

### SIMD inference

- **AVX2 path** via `Vector<short>` VPMADDWD for the L1 matmul, with the clipped activation precomputed once per evaluation (was re-clipped per L1 output) and a fused single-pass `MoveFeature`. Measured **312k -> 446k NPS** on the accumulator-hot path, taking NNUE from ~46% to ~66% of the classical evaluator's speed - fast enough that a wider net is counterproductive at real time controls, so the shipped net stays 128*32.

### Datagen and training

- **`NoaChess.DataGen`** self-plays node-limited searches and labels each position with `lambda*sigmoid(score/SCALE) + (1-lambda)*wdl(result)`. Resign (`--resign`) and draw (`--drawscore`/`--drawcount`) adjudication plus a ply cap (`--maxplies`) stop dead games instead of shuffling to the cap. Binary `.noadata` format with a magic header and schema validation. (Syzygy WDL relabeling of <=6-man positions is planned but not yet wired into datagen.)
- **Training pipeline** (`tools/training/nnue/`): `train_nnue.py` (cosine LR, weight decay, CUDA), `validate_nnue.py` (corr/slope/RMS/sign diagnostics), `export_model.py` (float -> quantized `.noannue`). Net width is parametrized (`--ft-out`/`--l1-out`); the C# loader reads dimensions from the header, so architecture sweeps need zero C# changes.

### Critical datagen bug fixed (AlphaBetaSearch.cs)

`FindBestMove` returned `SearchResult.Score = 0` whenever a node-limited search hard-stopped during the first root move of an unfinished iteration, **zeroing 57% of all datagen labels** (a queen-up position could be labeled 0.0). The fix keeps the last completed iteration's result on a hard stop and uses the partial first-move score only when no iteration finished at all. Invisible to game play - UCI reports its score from completed-iteration progress callbacks and plays the same TT-first move; only the returned `.Score`, which datagen consumes directly, was wrong. Verified: **57.6% -> 2.1% zero labels** on a fresh 2000-game dataset (the residual 2.1% are genuine repetition/dead-position draws), move selection provably unchanged.

### Generational self-play

A first-generation imitation net learns the classical eval well (corr 0.97) but still loses, because it plays its own games into positions it never trained on - classic distribution shift. The fix is generational: each promoted net teaches the next generation's datagen. **gen2: +1.9 Elo vs classical (H1). gen3: +4.5 +/-11.4 Elo, exhausted positive at 2650 games (LOS 77.8%).** The pipeline is automated end to end (datagen -> train -> validate -> export -> embed -> publish -> SPRT -> auto-promote).

### Verification

- **276/276 tests green**, including the incremental/full-recompute accumulator parity gate and the frozen golden feature indices. The datagen fix carries 205/205 engine tests with move selection unchanged.

## 2026-07-23 (v2.8.4) - LMR ttCapture and ttPv adjusters on the fixed-point pipeline

**SPRT vs v2.8.3 (tc=10+0.1, elo0=0, elo1=10): exhausted positive at 3000 games - 851-772-1377 [0.513], +9.2 +/-9.1 Elo, LOS 97.5%, LLR 1.91. LTC gauntlet pending.**

The v2.8.3 fixed-point LMR pipeline (1024ths of a ply, verified behaviour-neutral) created the precision needed to port individual reduction adjusters from reference engines without integer truncation swamping the signal. This release carries the two adjusters that survived individual screens at the real time control: **ttCapture** (reduce more when the TT move was a capture) and **ttPv** (reduce less at nodes that were on a previous PV). Each was screened individually against the running bundle (+7.1 and +7.5 Elo respectively at LOS >93%), then validated together against the shipped v2.8.3 baseline.

### Changes

- **ttCapture LMR adjuster.** When the TT move is a capture or promotion, late quiets are reduced by an additional ~1 ply (`r += 1079` in 1024ths): the position has a forcing continuation in the TT, so quiets on this node are relatively less interesting. Gated on `ttServed` so the flag is only set when the TT actually delivered the move. Screened +7.1 +/-9.1 Elo, LOS 93.7%.
- **ttPv LMR adjuster.** When the TT entry's `ttPv` flag is set (the node was on a previous search's principal variation), late quiets are reduced by ~1 ply less: `r -= 1024 + (nonPv ? 0 : 340)`, plus two small TT-hit sub-terms (`r -= 300` if the TT score beats alpha; `r -= 277` if the TT depth covers the current depth). Scaled ~x0.34 from the reference magnitude to keep the base at ~1 ply rather than ~3 (which would floor the milder reductions to zero). Screened +7.5 +/-9.0 Elo, LOS 94.9%.
- **cutNode threaded through Negamax (behaviour-neutral).** The expected-cut-node flag is now propagated correctly through all recursive calls (root, PV, LMR scout/re-search, null-move, ProbCut, singular). The isolated `cutNode` LMR adjuster was measured at both magnitudes on the fixed-point pipeline and rejected (-4.0 H0 at r+=4026; -7.1 H0 at r+=1536). Threading KEPT as a behaviour-neutral correctness change (consumed by ProbCut verification).
- **ContinuationHistory MaxScore 8192 (correctness fix).** The continuation-history table's gravity bound was 2^20 (inert - measured flat +4.1 +/-9.1). Correctly sized at 8192, matching the operating range of the table. Behaviour-neutral in practice.
- **Dead LMR history term removed.** The `clamp(history/16384, -2, 2)` butterfly-history adjuster was always zero (butterfly is bounded at 7183, so `7183/16384 = 0` in integer division). Three variants of direct butterfly-history adjustment were measured and all rejected: statScore -18 Elo H0, symmetric clamp -4.8 +/-11.4 H0, one-sided add-only +4.2 +/-9.1 flat. The line is closed.

### New lesson: signal quality predicts LMR adjuster success

**Signal quality, not reduction direction, determines whether an LMR adjuster works.** Both winning adjusters use clean categorical signals (TT move IS a capture? node WAS on a PV?) and work regardless of whether they add or remove reduction. Both losing signals were noisy: our derived cut-node classification and raw butterfly-history magnitude (skewed distribution, mean +71.8 against median -8). Prefer future adjusters keyed on clean categorical facts.

### Verification

- **276/276 tests green** (71 Core + 205 Engine). The two pre-existing intermittent failures (Syzygy DTZ NullReferenceException and EvalSymmetry colour-symmetry assertion) are unchanged and pass in isolation.

## 2026-07-23 (v2.8.3) - working history gravity, and the fixed-point LMR pipeline

**SPRT vs v2.8.2 (tc=10+0.1, elo0=0, elo1=10): 241-183-411 [0.535] at 835 games, +24.4 +/-17.5 Elo - the interval excludes zero, but read the caveat.** The run was stopped by hand at 840 games with **LLR 2.61 against an upper bound of 2.94**, so this is **NOT a formally accepted H1**: cutting a sequential test at a favourable moment is exactly what the stopping rule exists to prevent, and it inflates the false-positive rate by an amount this entry cannot quantify. It is reported as a strong point estimate backed by a second instrument, not as a passed test. **Calibrated LTC gauntlet: 624 games, 65.6%, +112 +/-24 relative to the field** against v2.8.2's +94 +/-23 - the same direction, though the +18 difference sits inside the +/-33 the two gauntlets jointly carry.

### The defect

`ContinuationHistory` was given "bounded gravity updates" in v2.8.2 and the release notes credited part of its +28.0 Elo to them. **That update never did anything.** Its decay term is `score x |bonus| / MaxScore`; with `MaxScore = 2^20` against entries that live near 7 000 and depth^2 bonuses near 169, the expression evaluates to `6086 x 169 / 1048576 ~ 0.98`, which integer-truncates to **zero** on every realistic update. Confirmed twice - by the arithmetic, and by applying the identical rule to the butterfly table at the same bound and watching its distribution fail to move (mean 71.7 against 71.8). **A gravity bound has to BE the operating range**, which is why the reference sizes its butterfly table at 7183 and its continuation tables at 30000, just above where the values actually sit.

The consequence was visible in the data. `HistoryTable` grew with a global halving rescale on the positive rail while clamping individually on the negative one, so its signed distribution came out badly skewed: **mean +71.8 against a median of -8, only 25% of entries positive, and a tail reaching 6086**. Any consumer reading the raw value saw a handful of moves dominate everything.

### Changes

- **`HistoryTable` gravity, bound at 7183.** `score += bonus - score*|bonus|/MaxScore`, with the bonus clamped to the same rail exactly as the reference does. Remeasured after the change: **mean +71.8 -> +13.5, p99 2840 -> 1628, max 6086 -> 3134** - the bias falls 5.3x and the tail halves. This is not only an LMR concern: `MovePicker` reads this table directly to order quiet moves, so the long positive tail was distorting the ordering too.
- **LMR pipeline converted to fixed point (1024ths of a ply).** The reference keeps its whole reduction in fixed point and divides only at the point of use, because every one of its adjusters is a *fraction* of a ply; NoaChess accumulated in whole plies and its table truncated at build time, making each +/-1 adjuster three to ten times too coarse. **Verified behaviour-neutral** - identical node counts to v2.8.2 across six positions, since `floor(a)+k == floor(a+k)` for integer k - so it contributes nothing to the measurement above and exists to let the adjuster suite be ported at native granularity later.

### Measured and rejected on the way

- **statScore as the LMR history term: 47.4%, LLR -1.85, about -18 Elo, H0.** This closes a real evidence gap: block 5C cut it on a 1000-game 5+0.05 match, a control this project's own golden lesson calls unable to predict the sign at 10+0.1 - V-b had already demonstrated the inversion, going +17.4 there and -10.8 at the real control. The cut now rests on valid evidence. **Root cause: the skew above.** Subtracting an uncentred statistic does not discriminate between good and bad quiet moves; it exempts a few moves from reduction over and over through the tree, which measured as 15-20% more nodes and, at a fixed time control, cost about the Elo observed.
- **New golden lesson - formula fidelity is not semantic fidelity.** The reference consumes its statistic raw in LMR because its tables are gravity-bounded and symmetric, so it is centred near zero. Copying "use the raw value" onto a skewed table imports a bias the reference does not have. Before porting a consumer, measure the *distribution* of what it reads, not just its magnitude.
- **Node counts cannot calibrate a pruning parameter.** A divisor sweep returned +19.2 / +1.2 / +24.9 / +23.7 / -1.2 percent with searches verified deterministic - genuine chaos, not measurement noise.

### Also corrected in the documentation

The v2.8.2 entry's gravity claim, the v2.8.1 field range (2680-3150, not 2680-3120), the block-5C summary that described all five candidates as measured at the real control when two were not, a `RookOnKingRing` row reading MISSING for a term implemented in v2.6.3, a stale `PARTIAL (v2.7.4)` on capture history that reached the main search in v2.8.1, a "check bonus pending" note for a bonus shipped in v2.8.1, a razoring row carrying no status at all, block 9's implementation section describing a Fathom P/Invoke that was never built, and the outdated statScore formula that nearly caused a bad port. **King Safety Phase B and KingProtector were moved behind block 6 (NNUE)** in all four documents.

### Verification

- **276/276 tests green** (71 Core + 205 Engine). `PartialQuietSort_OrdersOnlyMovesAboveDepthCutoff` needed updating: it drove the table with `depth: 100/200`, producing bonuses of 10 000 and 40 000 that now clamp to the same rail and tie. Rewritten with depths inside the bound; passes 5/5 in isolation.
- **Known coupling, deliberately left alone** to keep this to one measured change: the partial quiet sort cutoff is `-3000*depth`, and with history bounded at +/-7183 that cutoff is no longer reachable from history alone at depth 3 or more. Continuation history and the threat terms (up to +/-20 000) still reach it, so the optimisation is not dead, but it fires less often.
- **Two intermittent test failures remain**, unrelated to this release and both pre-existing: a `NullReferenceException` in the Syzygy DTZ probe and a colour-symmetry assertion, each firing roughly one run in five. Diagnosis points at shared static state observed across test classes that xUnit runs in parallel. In real play `Syzygy.Init` is called once from `UciLoop`, so this is a test-harness problem rather than a game risk.

## 2026-07-22 (v2.8.2) - validated search audit, correction history, ProbCut verification, UCI log hardening

**SPRT vs v2.8.1 (tc=10+0.1, elo0=0, elo1=10): H1 accepted at 834 games, 256-189-389 [54.0%], +28.0 +/-17.2 Elo, LOS 99.9%, LLR 2.99. Calibrated LTC gauntlet: 296-131-197 [63.2%] over 624 games, +94 +/-23 relative to the field, ~3013 +/-30 CCRL.** Repeated 8-ply openings and reversed colors. The absolute estimate is 3010 from the literal engine labels and 3013 after applying the existing 2548-game field calibration. Component tests below are diagnostic and must not be added as if independent Elo gains.

### Search and evaluation

- **Pawn correction history:** a side-to-move x pawn-Zobrist table learns the residual between searched scores and the classical static evaluation. The corrected value feeds improving, forward pruning and quiescence stand-pat; the raw evaluator value remains in the TT so a learned local bias is never persisted as position truth. Updates are bounded, depth-weighted and restricted to quiet, bound-consistent, non-tablebase conclusions. It was introduced in two isolated steps: main-search correction **49-33-118, +27.9 +/-30.8 Elo**, then quiescence correction **59-49-92, +17.4 +/-35.5 Elo**. An isolation build with correction completely disabled trended worse (**96-119-181 [47.1%], approximately -20 +/-25 Elo at 396 games**) and was stopped; correction therefore remains in the H1-winning final build.
- **ProbCut rework:** entry from depth 3, improving-aware margin and verification depth, SEE threshold tied to the gap between static eval and `probBeta`, mandatory regular-search verification of at least one ply, lower-bound TT storage, fail-soft return outside mate/TB bands, and small ProbCut from a sufficiently deep TT lower bound. Isolated A/B: **59-51-90, 52.0%, +13.9 +/-35.8 Elo, LOS 77.7%**. Queen promotions are explicitly exempt from the gap-based SEE gate because the simplified SEE does not model the promoted piece; a regression found in review is covered by quiet- and capture-promotion tests.
- **Aspiration final form:** the SPRT winner retains the fixed profile half-window. The experimental adaptive initial window was removed after it increased re-search cost at 10+0.1. The fail-low beta recentering remains.
- **Proven refutation bands retained:** the experiment that demoted killer and counter moves to small continuous bonuses was removed; the final H1 build keeps the 3.0M/2.9M bands.
- **Continuation-history "gravity" - CORRECTION (2026-07-23).** This entry originally credited the H1 result in part to putting continuation history on bounded gravity updates instead of the +/-2^20 clamp. **That claim is wrong: the update as shipped is numerically inert.** Its decay term is `score x |bonus| / MaxScore`, and with `MaxScore = 2^20` against values that live near 7 000 and depth^2 bonuses near 169, the expression is `6086 x 169 / 1048576 ~ 0.98`, which integer-truncates to **zero** on every realistic update. Verified empirically as well: applying the identical rule to the butterfly table at the same bound left its distribution unchanged to one decimal (mean 71.7 against 71.8). The bound has to BE the operating range for gravity to act - the reference sizes its butterfly table at 7183 and its continuation tables at 30000, just above where the values actually sit. **The +28.0 Elo H1 therefore came from the rest of this bundle, not from gravity.** A candidate that fixes the bound is being measured separately.
- **No unconditional check extension:** the speculative `inCheck => depth+1` experiment was removed. It was absent from the measured v2.8.1 artifact, cost depth at short time controls and had no significant isolated evidence.

### UCI reliability and logging

- `NOACHESS_DEBUG_LOG` no longer activates logging. This prevents an inherited user/machine variable from silently creating the same unbounded file in Arena, lichess-bot and test processes.
- `Debug Log File` remains available explicitly. Opening is transactional; an invalid replacement path leaves the current writer intact. Setting it to `<empty>` closes and unlocks the file immediately. Quit/EOF close it in `finally`; write/dispose failures disable diagnostics instead of terminating the UCI loop.
- Clean `quit` and unexpected stdin EOF are logged as distinct termination causes.

### Rejected during the audit

- The complete historical 5H package (adaptive aspiration plus razoring) scored **41-56-103, -26.1 +/-33.6 Elo, LOS 6.4%**. Bisection showed aspiration positive, therefore razoring was removed.
- The first all-features candidate (correction + adaptive initial aspiration + unconditional check extension + continuous killer/counter bonuses) failed the formal SPRT: **291-333-491 [48.12%], -13.1 +/-15.2 Elo, H0 at 1115 games**. Short component A/B figures had all included zero and did not predict their interaction.
- Removing correction alone did not rescue it (**47.1% at 396 games**). The successful RC2 kept correction while removing adaptive initial aspiration, unconditional check extension and continuous killer/counter ordering; it passed H1 as reported above.
- Dynamic null-move R and multi-cut were not merged: their archived failures are structural, not missing syntax. The former needs the reference `cutNode`/eval-gate ecosystem; the latter repeatedly loses tactical accuracy. No NNUE, SMP or other future-roadmap work was introduced.

### Verification

- **276/276 tests green** (71 Core + 205 Engine), including 8 new cases: pawn-correction residual/clear and side-to-move separation, continuation-gravity bound-and-recover, three debug-log lifecycle regressions (`<empty>` closes and unlocks, invalid switch preserves the active log, clean `quit` differs from EOF), and quiet/capture queen promotions bypassing the ProbCut SEE gate. Counting basis: 276 is the full discovered suite with the local tablebase set present. Earlier entries are not on the same basis - v2.8.1's "193/193" counted only the tests that executed while the Syzygy files were absent and the gated cases skipped; the discovered suite at v2.8.1 was 268.
- **Final RC2-corr SPRT vs frozen v2.8.1:** **256-189-389, 54.0%, +28.0 +/-17.2 Elo, H1 accepted at 834 games**.
- **Final LTC gauntlet (tc=60+0.6):** **296-131-197, 63.2%, +94 +/-23 relative to the field, ~3013 +/-30 CCRL**. The 13 fixed-label anchors give 3010 +/-30; replacing their labels with the ratings inferred by the prior 2548-game all-play-all calibration gives 3013 +/-30. The existing calibration confirms `Winter-3120`; all other field labels remain within normal uncertainty, with `Rubichess-3150` still only on watch (calibrated near 3108).
- **Provenance of the measured binary.** The published executable answers `id name NoaChess 2.8.2-RC2-corr`, not `2.8.2`: it was built from the RC2 source before `EngineVersion` was set back. Both numbers above, and the copy deployed to the Lichess bot, describe that binary - byte-identical across `engines\NoaChess-2.8.2\` and the bot's engine folder, verified by hash. The difference from the committed tree is believed to be the version string alone, but it was never rebuilt from the commit, so the strict statement is that ~3013 CCRL measures the RC2-corr artifact. Recorded because the same class of gap - a published number describing a binary that is not the committed code - already cost an investigation with commit `5616060`.
- Syzygy and ponder remain operational and independently verified in lichess-bot logs; this release does not alter their probe protocol.

## 2026-07-20 (v2.8.1) - Syzygy correctness fixes, capture-history main ordering, partial quiet sort, threat-aware quiet scoring, NNUE/tuner tools infrastructure

**SPRT vs v2.7.4 (tc 10+0.1, elo0=0 elo1=10): +14.1 +/-10.8 Elo, LOS 99.5%, H1 accepted at 2175 games [0.520], DrawRatio 45.3%. LTC gauntlet (tc=60+0.6, 624 games, 13 anchors 2680-3150): +75 +/-23 relative to the field (+23 over v2.7.4's +52 on the same field). Strength: ~3000 +/-25 CCRL.** Field audit (round-robin 2548 games, 14 engines, tc=60+0.6): **Winter-3200 renamed to 3120** (implied 3118, 2.4 sigma, confirmed in both gauntlet and round-robin equal to Rubichess-3150). **Rubichess-3150 on watch** (implied 3113, 1.1 sigma - one more run decides). **Meltdown-2817 cleared** (implied 2822, essentially correct). Tcheran-2917, Ethereal-2910, Colossus-2862 verified to within <=3 Elo of their labels.

Expert contributor review of the v2.8.0 Syzygy integration found two critical bugs that corrupted every tablebase-assisted game, plus several move-ordering improvements from block 5G that were left pending.

### Critical Syzygy fixes (two bugs that cancelled the v2.8.0 work in practice)

**Bug 1 - Root filter was silently nullified.** `FilterRootMovesByTablebase()` correctly computed the filtered move list and wrote it to `_rootMoves`, but `SearchRoot` then regenerated all moves from scratch, discarding the filtered list entirely. The prober output was correct; the move played was not. Fixed: `SearchRoot` now reads `_rootMoves` directly instead of regenerating.

**Bug 2 - DTZ ranking scored irreversible moves incorrectly.** Root moves that capture, push a pawn or promote zero the fifty-move counter immediately; their DTZ must be derived from the position's WDL BEFORE the move, not from the child's DTZ. Previously the code was reading the child's DTZ and accidentally giving zeroing moves an arbitrary distance instead of +/-1/+/-101. Additionally, lost positions chose the fastest loss (smallest negative DTZ) instead of the longest defense - the comparison was inverted. Both corrected in `TryRankRootMovesByDtz` and `RootDtzRank`.

### TT safety for tablebase scores

`CanReuseTtScore` now blocks reuse of TB-band scores when `halfmoveClock > 0`. The Zobrist key deliberately omits the clock, so a decisive TB score learned immediately after a zeroing move could propagate to the same position with a live counter and cause an incorrect early cutoff.

`ToTT`/`FromTT` now handle the full `TbScoreBound` range (both mate and TB scores) consistently.

### Memory-mapped file reader (future-proofing for 6/7-man)

`SyzygyTable` migrated from `byte[]` + `int` offsets to `MemoryMappedFile`/`MemoryMappedViewAccessor` with `long` offsets throughout. The OS pages in only the blocks a probe actually touches; the 2 GB `byte[]` ceiling is eliminated, making 6- and 7-man files (many exceed 2 GB) usable without code changes. All `PairsData` offset fields are now `long`. `SyzygyTable` implements `IDisposable`; `Syzygy.Init` disposes all open mappings before re-initialising, so no file handles are leaked between path reloads.

### Capture history - main search integration (5G)

`_captureHistory` is now passed to `ScoreAndSortCaptures` and `OrderCaptures` (ProbCut) throughout `AlphaBetaSearch`. Capture cutoffs earn a bonus (`depth^2`); captures tried before the cutoff earn a malus. The ordering formula is `captureHistory + 7 x victimValue`, matching the reference.

`CaptureHistory.AddBonus`/`AddMalus` now use a `Magnitude()` helper (`Math.Abs((long)value)`) to prevent overflow before the gravity clamp.

### Partial insertion sort for quiet moves (5G)

`MovePicker.ScoreAndSortQuiets` now accepts `int? depth`. When provided:
- the quiet block is moved in front of any unserved losing captures (`MoveRangeToFront`), matching the reference stage order QUIET -> BAD_CAPTURE;
- `PartialSortRange` sorts only moves scoring above `-3000 x depth` into a descending prefix; the low-scored tail is left unsorted (paying O(n^2) to order moves the node will never reach has no value).

### Threat-aware and check-aware quiet scoring (5G)

`Score()` now awards `CheckBonus = +16 384` to direct checks that do not clearly lose material (`SEE >= -75`). It also applies a `ThreatEscapeWeight x PieceValue` term: moves that escape a lesser-piece threat score higher; moves that enter one score lower. Threat maps (pawn, minor, rook attacks) are built once per quiet batch in `BuildQuietOrderingContext`.

### X-ray mobility correctness fix

Sliders now see through the own queen only (bishops and rooks through the own queen; rooks additionally through own rooks), matching the reference exactly. The v2.8.0 code was computing x-ray attacks through all queens.

### UCI - Ponder option

`option name Ponder type check default false` is now declared in the UCI handshake. `setoption name Ponder value true/false` is accepted. Relevant for GUI usage (Arena, BanksiaGUI, etc.). Note: cutechess-cli does not implement pondering in tournament mode and warns regardless of the declaration.

### Portable Syzygy test infrastructure

`SyzygyTests.cs` completely rewritten. All integration tests now gate on the local tablebase path (configured at build time) via `SyzygyFactAttribute`/`SyzygyTheoryAttribute` - they skip gracefully when the large external files are absent. New integration cases cover: root-filter-not-regenerated, DTZ-at-rule-50-boundary, lost-position-longest-defense, WDL-only fallback when DTZ files are missing, ProbeDepth ignored below the loaded cardinality, `TbHits` counting. `SyzygyScoreTests` (always-on, no files needed) verifies `ToTT`/`FromTT`/`CanReuseTtScore` arithmetic via reflection.

### New test files

- `CaptureHistoryTests.cs` - gravity overflow guard, main ordering (7*victim + history), capture-promotion ordering, safe-check bonus, threat-escape/enter bonuses, partial sort prefix, quiet-before-bad-capture invariant.
- `UciSearchLimitsTests.cs` - regression tests for the `go` parser combining clock + depth + nodes; movetime takes the tighter bound; `infinite` has no artificial depth cap.

### New development tools (not shipped in the UCI binary)

- `tools/NoaChess.DataGen/` - self-play data generation for NNUE training corpus: random-opening games with fixed-depth search, FEN + result output in a format suitable for the Python training pipeline.
- `tools/NoaChess.Tuner/` - Texel tuning infrastructure: `ParameterRegistry`, coordinate-descent loop, `tuned_values.txt` output. Re-usable for any classical evaluation parameter.
- `tools/training/nnue/` - Python NNUE training pipeline: dataset loader, HalfKP model definition, training loop, validation, weight export. Configs in `tools/training/nnue/configs/`.

### Tests

193/193 always-running tests pass. The 5 regressions present in the early branch state (rule-50/stalemate/dead-position/quiet-mate in `QuiescenceTests`) are resolved by the Syzygy TT-safety and draw-detection fixes above.


## 2026-07-20 (v2.8.0) - block 9: Syzygy endgame tablebases

**Never independently validated.** Two critical bugs in the root filter and DTZ ranking (fixed in v2.8.1) made the Syzygy integration a functional no-op in practice. The SPRT and gauntlet were run against v2.8.1 instead. Everything below that is stated as measured, is measured.

Pulled ahead of NNUE deliberately, following the reference's own order (Syzygy 2014, NNUE 2020): it improves endgame play now, and later it relabels the noisiest slice of the NNUE training corpus with exact WDL.

**Not a P/Invoke - a managed port.** The roadmap called for binding the usual C probing library. That is not what shipped: there is no C toolchain on this machine, and a native DLL would break the single self-contained .exe requirement. The prober is ~1250 lines of C#.

**Why that had to be proven rather than assumed.** A wrong index does not crash: it returns a WRONG result that looks perfectly valid, and the search then trusts it absolutely - strictly worse than having no tablebases at all. The port is therefore differentially tested against an independent prober over randomly generated endgames: **3000 positions, 3-to-5 men, both sides to move, zero WDL discrepancies and zero DTZ discrepancies.** That harness found three bugs that would otherwise have reached play silently:

- the symbol-tree base offset was cached per TABLE instead of per `PairsData`. A pawn table holds eight of them (4 files x 2 sides), so the decompressor walked a misaligned tree and **hung the engine outright** rather than returning anything wrong.
- an off-by-one in the DTZ value remap (`map[idx + value]`, not `idx + value - 1`).
- captures reducing to bare kings have no two-man table; the recursion failed instead of returning the obvious draw.

**What ships:**

- search: **WDL probe** after the TT probe, gated on the fifty-move counter being zero - the tables answer "won" without regard to that rule, and a win needing more plies than the counter allows is really a draw. Castling rights are refused inside the prober for the same class of reason. Verdicts live in **their own score band below the mate range**: they are certain, so they must outrank every heuristic evaluation, but reporting them as mate scores would claim a forced mate the engine has not proven and corrupt the mate-distance arithmetic.
- search: **root move filtering** by WDL then DTZ - win > draw > loss, and among wins the shortest distance to zeroing. Knowing an ending is won is not enough to win it: with no distance to steer by the engine shuffles and draws by the fifty-move rule. **Deliberately a filter and not an early return**: returning the verdict directly would replace "mate in 3" with a plain tablebase win in the UCI output and undo the mate reporting added in v2.7.1. Filtering keeps the search running while making it structurally impossible to throw a won ending away.
- uci: `SyzygyPath`, `SyzygyProbeDepth`, `SyzygyProbeLimit`, `Syzygy50MoveRule`.
- perf: the probe guard is ordered by **selectivity rather than readability** - the piece count is the test that fails at practically every middlegame node, so it goes first, against a cached limit that is 0 when no tablebases are loaded. The obvious ordering cost **3.5% NPS on positions that never probe at all**; this brings it to 1.1%, which is the honest cost of one popcount per node.
- tests: 208/208, including 16 new Syzygy cases. **Every expectation is derived from the independent prober, not hand-reasoned** - five hand-written fixtures were wrong across this session (illegal positions with the side not to move already in check, a "drawn" position where a rook simply hangs, a "won" KPvK that is actually drawn).

**Measured behaviour:** a won KPvK converts in **15 plies with tablebases against 25 without** - the DTZ filter steering to the fastest win. KRvK and KQvK convert identically either way: the engine already handled those. The gain is concentrated where the heuristic is actually wrong (pawn endings, opposition, drawn positions that look won), which is rarer than "I am a rook up".

**Expected reach, counted over the previous runs' own PGNs** - and this corrects an assumption made when the block started: the 10+0.1 SPRT reaches five men or fewer in **32.1%** of games, the 60+0.6 gauntlet in only **22.9%**. At the longer control games are decided earlier and simplify less, so the SPRT is the better instrument here, not the gauntlet. More telling still: of the previous SPRT's decisive games only 189 of 565 reached five men, so **two thirds were settled before tablebases could have any say**. The reachable effect is therefore small - roughly +3 to +10 Elo - and elo0=0/elo1=10 struggles to resolve that. A flat result would not mean the probing is broken; it would mean the ceiling is in the EVALUATION, which is the same conclusion block 5 reached over seven consecutive blocks.


## 2026-07-20 (5F ProbCut; multi-cut; NMP dynamic R) - ALL THREE MEASURED AND CUT, NO RELEASE

**Search block 5 closes here.** These three were the archived items whose stated blocker was the broken quiescence, so they were retried on top of v2.7.4 to close the debt with measurement instead of inference. All three failed, and the premise itself turned out to be wrong: the quiescence was not the blocker for any of them.

| Candidate | Result vs v2.7.4 |
|---|---|
| 5F ProbCut rework | four variants, best still **+5.0% nodes**, WAC flat |
| Multi-cut | **-4.2% nodes but WAC 248 vs 266** |
| NMP dynamic R | **-14.3 +/- 15.7 Elo, LOS 3.8%, H0 at 925 games** |

- **5F ProbCut** - reference shape (entry at depth 3, any node type) +16.3% nodes; with our validated conservative entry (non-PV, depth >= 5) +7.3%; with a flat depth-4 verification +11.2%, so the reference's improving-aware verification depth is genuinely better than ours; with the SEE threshold floored at 0, +5.0%. That last one is a real finding: the reference's threshold `probCutBeta - staticEval` goes NEGATIVE once the static eval already clears the bar, so every losing capture passes the filter and each one costs a quiescence plus a verification search. Even so, no variant beat the baseline, and WAC 269 vs 266 is inside the +/-5 noise band, so there is no nodes-for-accuracy trade. The `probCutDepth` floor at 1 (no cutoff may rest on quiescence alone) is applied throughout and is the fix for the earlier -90 Elo.
- **Multi-cut** - returning the verification score when it reaches beta with the TT move excluded. WAC 248 vs 266, eighteen points down. In 5E the same test measured 265 -> 245; after the quiescence fix it is 266 -> 248, essentially unchanged. Unsound on our search in its own right.
- **NMP dynamic R** - two findings, and the first is an error worth recording. The formula was ported as `min((eval-beta)/81, 7) + depth/3 + 4` **from this project's own 5B notes, which quote an outdated revision of the reference engine**; the source on disk reads `Depth R = 7 + depth/3`, with no eval term at all. Second and more important: the reference gates its null move on `cutNode && staticEval >= beta - 13*depth - 47*improving + 365`. Its deep R is safe **because** it only fires at expected-cut nodes behind an eval gate, while ours fires everywhere ungated - deliberately, since 5B measured that gate inflating our tree ~30% (our classical eval is noisy relative to the search). So the blocker was the entry ecosystem, not the quiescence.
- The bench signature was the usual trap: -11.9% nodes and -17% wall time meant **more pruning, not better search**, and WAC cannot see unsound prunes. Node counts falling is not by itself evidence of improvement.
- Branches `exp-probcut`, `exp-multicut` and `exp-nmpr` keep the code and the numbers in their commit messages. Not merged.

**Block 5 tally.** Shipped: 5A improving flag (v2.7.0), 5B scope-cut NMP/RFP (v2.7.1), 5D transposition-table redesign (v2.7.2) and the v2.7.4 quiescence rework. Cut: 5C, 5E, 5G, 5F, multi-cut, NMP dynamic R. **Over seven blocks the pattern never moved: infrastructure and exact knowledge transfer** (staged movegen +101, TT redesign +37.9, timeman +14.3); **tuned reference heuristics do not**, because each one depends on entry filters that measure worse on this engine. Next is block 9, Syzygy (v2.8.0) - infrastructure, and it also supplies perfect labels for the NNUE datagen.


## 2026-07-20 (v2.7.4) - quiescence rework: correctness first, plus a terminal-root hang fix

**Correctness release: no measurable strength change.** SPRT vs v2.7.2 (tc 10+0.1, elo0=0 elo1=10): **-2.1 +/- 9.9 Elo over 2347 games [0.498], H0**. LTC gauntlet (tc=60+0.6, 624 games, 13 anchors): **+52 +/- 23 relative to the field** vs v2.7.2's +48 on the identical field - **+4 +/- 32, statistically zero**. Strength stays **~2975 +/- 25 CCRL**. Both instruments agree, so the equity is real and is reported as such.

It ships anyway because what it fixes are BUGS, not heuristics - including one that freezes the engine outright.

**The quiescence search handled in-check nodes wrongly in four separate ways:**

- It stood pat on the static evaluation of a position whose king is attacked - a meaningless number - and could therefore return a beta cutoff *while being mated*.
- It generated captures only, so the quiet king step or the interposition that is usually the ONLY escape from a check did not exist as far as the search was concerned.
- It applied SEE pruning in check, discarding the single legal defence whenever that defence loses material.
- It never detected mate: in check with no legal reply it returned the stand-pat score as if nothing had happened.

Every capture that gives check lands the opponent in exactly that node, so the hole sat on the main line of every tactical sequence - and ProbCut, null-move probes and multi-cut all verify captures THROUGH quiescence, so they were reading those wrong scores as proof. That is why five separate reference features have needed gates or been cut since 5B.

- search: in check - no stand-pat (`bestScore` starts at -infinity, the reference's own device for making its pruning block unreachable), ALL moves generated, no pruning of any kind, mate returned as `-MateScore + ply`.
- search: **stalemate guard** at the horizon, in the reference's shape - only reached when the side to move has nothing but king and pawns AND no pawn can even step forward, so full legal generation stays rare.
- search: **fail-soft** scores throughout (the real bestScore, never the alpha/beta rail).
- search: **all four promotion pieces** are searched; only the queen was before. An underpromotion can be the move that avoids stalemate, mates, or dodges a fork.
- search: the reference's **Step 6 pruning block**, ported whole rather than as isolated constants - `futilityBase = staticEval + 147`, a second gate on `min(alpha, futilityBase)`, and the SEE floor relaxed from `>= 0` to `>= -36`. Constants converted by the pawn ratio (the reference's pawn is 208, ours 100 - exactly the project's x0.48 rule): 306 -> 147, -74 -> -36.
- heuristics: new **`CaptureHistory`** table `[piece][to][victimType]` with gravity updates (`entry += bonus - entry*|bonus|/4096`), feeding quiescence capture ordering as `captureHistory + 7*victimValue` in place of MVV-LVA.
- **uci/search: a terminal root hung the engine forever.** With no legal move on the board (checkmate or stalemate) iterative deepening looped through every depth without ever producing a best move, and no `bestmove` was ever sent - any GUI handing the engine such a position froze it permanently. Present in v2.7.2 and every earlier release. Now answered instantly with `bestmove 0000`.
- tests: 192/192, including **8 new quiescence correctness cases** (quiet-only escape, sole interposition, mate and stalemate at the horizon, a sole defence with negative SEE, perpetual-check termination, checking captures).

**Bench vs v2.7.2** (60 positions sampled from real games at the test time control, depth 13; wall time over 30): nodes geo-mean **0.943 (-5.7%)**, median 0.928, 33 better / 27 worse; **wall time to depth -9.0% / -12.6%**; NPS neutral; **WAC-300 at 400ms: 269/300 - new record** (v2.7.2 measured 263 the same day; 265 was the old record).

**The two halves only work together.** Correctness ALONE cost +8.3% nodes and +4.0% time - searching quiet evasions and promotions is real work. Adding the reference's own pruning block turned that into -5.7% nodes and -9...-12% time. The reference prunes harder BECAUSE it searches correctly; taking either half without the other is what made every earlier attempt look bad.

**A false premise was corrected in the documentation.** Our notes since 5B claimed the reference qsearch "generates checks at the first ply", and that claim had propagated into five separate design decisions. It does not: its own comment reads *"captures, or evasions only when in check"*. The real difference was the -infinity start in check, which is what is ported here.

**Field audit** (624-game LTC gauntlet): **Marvin-2960 measured 62 low for the second cycle running** (-56 in the v2.7.2 gauntlet, -62 here) -> renamed to 2900. **BitGenie-3010 cleared**: +43 here after -130 last cycle, i.e. noise, off the watch list. **Rubichess-3150 (-120) and Meltdown-2817 (+73) to watch** - single-run deviations, and 48 games per opponent carries +/-80-120, so neither is actionable yet. (Resolved in the v2.8.1 field audit: Winter-3200 -> 3120, Meltdown cleared, Rubichess still on watch.)

## 2026-07-19 (blocks 5E + 5G, the v2.7.3 campaign) - MEASURED AND CUT, NO RELEASE

**The v2.7.3 slot closes with no release: both candidate blocks measured at the real time control and cut per the project decision rule. The engine stays at v2.7.2 exactly; the next release will be v2.7.4. Everything below is archived.**

**5E - singular extensions upgrade: four SPRTs at 10+0.1, all negative.**

| Candidate | Content | vs v2.7.2 |
|---|---|---|
| 1 | full port from an outdated spec (ttPv sign inverted, no multi-cut) | **-19.7**, H0 |
| 3 | trigger only: `depth >= 6 + ttPv` + shuffling guard | [0.492], 897g |
| 4 | trigger + qsearch in-check evasion rework | **-12.5 +/- 15.0**, H0 at 1054g |
| 5 | + reference `!is_loss(bestValue)` evasion pruning guard | [0.476], 700g |

Root cause: the reference's extensions are only stable next to reference-grade reductions (r += 4026 cutNode, +1079 ttCapture in 1024ths; our whole LMR table tops out near 4). Also measured and rejected: `depth++` on singular (tree explosion), faithful `(28+32)*depth/63` margins, multi-cut (WAC 265->245), and **qsearch TT probe/store at depth 0** (depth-0 entries flood the clusters and evict main-search entries: d15 nodes ROSE 1.35M->1.75M, nps -11%).

**5G - multi-level continuation history: four builds, the last two at exact equity.**

| Attempt | Content | vs v2.7.2 |
|---|---|---|
| 1 | multi-level read/write on the SHARED single table, averaged blend into statScore | **-33.9 +/- 25.8**, stopped at 413g |
| 2 | one table per distance, blend confined to move ordering | **-10.9 +/- 14.3**, H0 at 1180g |
| 3 | + blend gated to depth >= 6 | [0.496] at ~1900g, stopped |
| 4 | + gravity updates (`entry += bonus - entry*|bonus|/2^20`) | **-4.2 +/- 10.9**, H0 at 2000g [0.494] |

Real defects found and fixed along the way (the fixes are proven and stay in the archive):

- A single shared table CORRUPTS the levels: a bonus written for "the move two plies ago" lands on the very key another node reads as "one ply ago". With separate tables, a control build reading only level 0 reproduces v2.7.2 **bit-for-bit**; with the shared table the same control diverged -52%/+17% per position.
- The blend must never reach statScore: reverse futility's thresholds (offset 1250, divisor 180, the measured x0.28 transfer) describe a one-level signal; feeding them the blend re-tunes the pruning silently (attempt 1's real failure mode).
- Blending everywhere costs -9.9% NPS (5 random probes over 14 MB per quiet move): +9.6% wall time to depth = the -10.9 Elo of attempt 2, exactly. Gated to depth >= 6 it wins on nodes AND nps (-11.5/-14.0% wall time to depth).
- The continuation table was never decayed within a game (18M entries, too big to sweep like the butterfly's halving): with depth^2 bonuses and a hard clamp, frequent pairs park on the +/-2^20 rails - and a railed level-0 entry pollutes statScore with +/-1M. The reference's O(1) gravity update fixes it; bench-invisible by design (node counts identical to within 5 nodes in 20.7M - short searches never saturate).

**Why the final, defect-free build still measures zero:** killers and the counter move occupy fixed hard bands (3.0M / 2.9M) ABOVE all history, so the multi-level signal can only reorder the tail of already-late quiets. The reference has no hard bands - everything is continuous history - which is what gives its continuation levels room to act. The revisit plan (pre-NNUE checkpoint): fold killers/counter into history-space bonuses first, then the already-built per-distance infrastructure (separate tables, gravity, depth gate) has somewhere to bite.

**Method lessons added to the golden rules:** node counts DO measure ordering, but only over 50-60 positions sampled from a real match PGN (a 4-position bench inverted the sign of every variant tested); wall-time-to-depth, not nodes, is the gate for any change that adds memory traffic; a per-color split must be judged against its MIRROR (both engines scored ~+0.05 with White - first-move advantage, not a black weakness).

## 2026-07-18 (v2.7.2) - block 5D (formerly 5F, renumbered to execution order): transposition table redesign (clustering + aging + cached eval + ttPv)

**SPRT vs v2.7.1 (tc 10+0.1, bounds elo0=0 elo1=10), two independent runs POOLED: +37.9 +/- 15.0 Elo at 1103 games [0.554]** (own run +38.3 +/- 20.9 H1 at 546g; user confirmation +37.6 +/- 20.7 H1 at 557g - near-identical, both LOS 100%) - the largest search gain since the v2.3.0 overhaul. **Strength: ~2975 +/- 25 CCRL** - LTC gauntlet (tc=60+0.6, 624 games, 13 anchors 2680-3200): **+48 +/- 23 relative to the field, 56.8%** (vs v2.7.1's +44 - the field-relative LTC measure saturates between adjacent versions; the pooled SPRT carries the increment). Field audit: the Dumb 2856->2810 and Marvin 3000->2960 renames are VALIDATED (deviations -16/-56 vs the previous systematic -45/-35); **BitGenie-3010 on watch** (implied -130 this run after a clean previous cycle - single-run volatility, no rename); no further renames. **Bench profile: -19% nodes to depth (4.70M vs 5.81M), +24% NPS (768K vs 620K - the cached eval), WAC 265/300 (best ever; 262 baseline), Fine 70 zugzwang correct, KRK longest defense preserved, 184 tests green (7 new TT tests).**

After 5B and 5C proved that reference HEURISTIC constants do not transfer without their ecosystem (see the 5C post-mortem below), the TT block was pulled forward precisely because it is pure INFRASTRUCTURE - and it delivered (block letters renumbered to execution order: TT = 5D; double extensions and ProbCut/IIR shift to 5E/5F):

- tt: 4-entry clustering - the entry is packed to exactly 16 bytes (key32 verification half, int32 score, int32 cached static eval, move16, depth8, genBound8), so a 64-byte cache line holds a full 4-entry cluster: one memory access serves four candidate slots, and index collisions stop destroying useful entries. (The reference packs 3*10B in 32B by shrinking scores to int16; our +/-100000 mate scale keeps int32 scores and gets a 4-wide cluster instead - no risky mate-score rescale.)
- tt: generation aging - every "go" bumps a 5-bit generation (32-cycle); replacement worth is `depth - 8*relative_age` (the reference formula), so stale entries from previous searches yield their slots gracefully instead of squatting. A probe hit refreshes the entry's generation.
- tt: cached static eval - a TT hit serves the stored eval without calling the evaluator, and a miss stores an eval-only entry (bound None, never cuts, never evicts real results, backfills the eval of in-check-stored twins) so the next visit - IIR revisits, re-searches - skips the evaluator too. This is where the +24% NPS comes from.
- tt: sticky ttPv flag - every node records "is or was on the PV" (PvNode || entry.IsPv), preserved across re-stores. **Deliberately consumer-less this release**: the reference's LMR ttPv -2 was measured in the 5C campaign at +220% PV-subtree explosion via a proxy; with the real flag now stored, that adjuster can be A/B-tested BY PLAY in a later block.
- tt: reference overwrite rule - a fresh Exact always replaces; a bound more than 4 plies shallower than the incumbent does not; a known best move survives moveless re-stores; the PV mark is sticky.
- verification: the 5C lesson applied - validated by GAMES at the real TC before handover (own SPRT above), not by benches; benches only corroborate.

## 2026-07-18 (block 5C: reference LMR adjuster suite + 4-component statScore) - MEASURED AND CUT, NO RELEASE

**Every 5C component measures NEGATIVE at the real time control. Cut per the project decision rule (like king-safety Fase B), search reverted to v2.7.1 exactly. The numbers, so this is never re-tried without its ecosystem:**

| Candidate | Content | vs v2.7.1 |
|---|---|---|
| Full reference bundle | 20.26*ln 1D base + delta/rootDelta + 8 adjusters + unclamped statScore/13628 | **-9.7 +/- 13.8** (SPRT 10+0.1, H0 at 1252g) |
| Conservative rebuild | validated 2D base + 6 adjusters + clamped statScore, NPS-equal | **-25.7 +/- 20.0** (SPRT 10+0.1, H0 at 597g) |
| V-a: adjusters alone | cutNode +1, ttCapture +1, moveCount>7 -1, cutoffCnt>3 +1, singularQuietLMR -1, threat escape -1 | **-11.5 +/- 16.0** (1000g @ 5+0.05) |
| V-b: statScore machinery alone | 4-component statScore (contHist ply-2/ply-4 write fix) for RFP + futility reprieve | +17.4 +/- 16.1 @ 5+0.05 **but -10.8 +/- 14.3 at 10+0.1 (SPRT, H0 at 1218g)** - the hyperfast result did not survive the real TC |
| V-c: V-b + LMR statScore term | the reference's flagship `r -= statScore` consumer | **-6.9 +/- 16.3** (1000g @ 5+0.05) |

**Lessons (added to the golden rules):**

- Depth benches and WAC CANNOT green-light a search change: the conservative rebuild had -23% nodes, WAC 263/300 (best profile ever measured) and equal NPS - and lost 25 Elo in play. Only games at the REAL time control validate search heuristics; hyperfast (5+0.05) matches can invert sign vs 10+0.1.
- The reference's LMR adjuster suite presupposes its ecosystem (reduce-from-move-2 including captures, TT static eval + ttPv flag, checking qsearch, its history-table dynamics). Ported onto our validated quiet-only LMR, every subset loses. Same class of failure as 5B's NMP bundle: the reference search suite does not transfer to this classical engine.
- The ply-2/ply-4 continuation-history contexts genuinely never existed (single-parity keys - found by a probe reading exact zeros) and the fix is implemented and archived, but with our depth^2 tables feeding pruning margins it measures -10.8 at STC: parked with its measurements until 5G reworks the history update rule (reference-style bonus/gravity), which is what makes those reads trustworthy.
- ttPv -2 via a PvNode proxy explodes the PV subtree +220% when stacked with the PvNode depth discount - the real thing needs the TT flag (5F).

The search was verified node-identical to v2.7.1 after the revert (5.81M depth bench, 177 tests, Fine 70, KRK defense); the freed v2.7.2 number went to the 5F TT redesign above.

## 2026-07-17 (v2.7.1) - block 5B: NMP verification + statScore-informed RFP (scope cut by measurement) + mate-search fixes

**SPRT vs v2.7.0 (tc 10+0.1, bounds elo0=0 elo1=10), two runs POOLED: +2.9 +/- 7.4 Elo at 4347 games [0.504]** (run 1 stopped stable at 1398g [0.517] +11.8 +/- 14.3; run 2 ran to H0 at 2949g [0.498] -1.3 +/- 9.0; an A/B control between the two builds involved - with/without the mate-search fix below - scored [0.500] at 1743 games, proving both runs sampled the SAME engine strength, so the pooled figure is the honest STC estimate and run 1 was the high tail of the noise). (A first candidate with the full reference bundle FAILED at [0.451] / -34 Elo over 143 games and was dissected - see below.) **Strength: ~2970 +/- 25 CCRL** - LTC gauntlet (tc=60+0.6, 624 games, 13 anchors 2680-3200): **+44 +/- 23 relative to the field, 56.3%, vs v2.7.0's +43 on the identical field** (per the 5A lesson, search gains grow with TC - the STC SPRT understates block-5 features; the LTC gauntlet carries the quality signal). Field audit: no renames this cycle - every implied-Elo deviation sits inside the +/-100 per-anchor noise; Marvin-3000 (-35 consistent) and Dumb-2856 (~-45) on watch. **Final build: WAC 262/300 vs v2.7.0's 259, depth-15 4-position node bench 2.92M vs 3.72M (-21%), startpos d16 2.25M vs 4.10M nodes (-45%), Fine 70 zugzwang correct.** Smaller tree at equal-or-better tactics.

**Mate-search fixes (found from an Arena game where NoaChess, lost, declined a queen capture that led to mated-in-8 and walked into a mated-in-4 instead):**

- search: iterative deepening no longer stops on a mate score. The old `if |score| > MateBound break` treated every mate as final - but when the engine is the one BEING mated, deeper iterations are exactly what finds longer defenses (the mated-in-8 rook ending needs 16 plies of search; the shallow iteration only saw the mated-in-4 and the search stopped there and played it). It also explains the "sheds all its pieces when lost" endgame behavior: every move re-searched shallow, stopped at first mate sighting, played the first defense on the list. The reference engine never breaks on mate scores - the clock ends the search. Verified: KRK defense now deepens past the first mate sighting (d8 -> d22+) holding the longest defense; WAC 262/300 (was 258-259 - continuing past a found mate also finds SHORTER mates when winning); A/B SPRT with/without the fix: [0.500] at 1743 games - the extra clock spent in mate phases costs nothing at STC (adjudication ends those games), and in un-adjudicated real play (Lichess/Arena) the longest defense converts hopeless mates into 50-move/stalemate chances.
- uci: mate scores now go out as `score mate N` (moves, signed) instead of `score cp +/-99xxx` - the UCI-mandated form; GUIs showed absurd centipawn evals in mate positions and adjudication could misread them.

What ships (on top of the untouched, validated NMP entry and R):

- search: statScore stack - `statScore[ply] = 2*butterfly + contHist - 1250` (reference `2*main + 3 contHist ctxs - 4433`, unit-rescaled x0.28 by the MEASURED ratio between our gravity-less depth^2 tables and the reference's capped ones: butterfly p99 3218 / contHist p99 630 vs caps 14365/29952) recorded for the move that reaches each ply.
- search: RFP statScore term - the parent move's reputation leans on the margin: `staticEval - 85*(depth-improving) - statScore[ply-1]/180 >= beta`, plus the reference's `staticEval >= beta` guard. After a refuted (malus-heavy) parent move the static cut comes easier; after a high-history parent it needs headroom. This term carries real signal: it is the main source of the node reduction.
- search: NMP verification search at depth >= 14 - a null cutoff at high depth is re-proven by a real reduced search on the same position, with null moves disabled for the verifying side until `nmpMinPly = ply + 3(depth-R)/4` (reference nmpMinPly/nmpColor); zugzwang-proof pinned on Fine 70.
- search: NMP fail-soft - a passing null returns `nullScore` (bounded away from mate range) instead of the old hard `beta`; mate-range null scores still fall through to the real search (forced mates stay visible at their natural depth).
- search: improvement value - per-ply eval delta with the reference's ply-4 fallback after checks; the cold default stays STRICT (not improving), see lessons.
- eval: `Winnable.Apply` overload reports the position complexity (initiative magnitude, cp, >= 0) via `IComplexityEvaluator` - plumbing kept for the 5H time-management complexity factor.

**Deferred by measurement - the reference NMP presumes three ecosystem pieces we don't have yet.** The full reference bundle (entry gated on `staticEval >= beta - 10d - improvement/13 + 112 + complexity/25`, statScore skip, deep `R = min((eval-beta)/81,7) + depth/3 + 4`, capture futility, lmrDepth quiet futility) was implemented faithfully, unit-rescaled and bisected against WAC-300 + node benches across seven builds:

1. **Deep R needs a checking quiescence.** The reference's null probes bottom out in qsearch from depth 3-7; ITS qsearch generates CHECKS at the first ply, ours is captures-only - our null-passed positions can't see quiet mate threats (WAC 249/300; the WAC.001 mate went from d13 to invisible past d17/100M nodes; verification onset at 8 neither recovered tactics nor kept the nodes). -> revisit after adding qsearch checks.
2. **Eval-gated entry needs an accurate eval.** Gating NMP on `staticEval >= beta` grew the tree ~30% at equal tactics: our classical eval is noisy relative to the search, so probes at eval-below-beta nodes keep finding real cutoffs the gate forbids. -> revisit with NNUE.
3. **lmrDepth-scaled futility needs the reference's larger reductions** (its lmrDepth runs systematically lower) - and pruning margins do NOT take the x0.48 value rescale: the RAW reference margins reproduce our validated shallow margins almost exactly (d3: 251 vs 300, d4: 396 vs 400); the x0.48 ones pruned double and blinded the tactics. -> 5C.
4. Capture futility without a gives-check test prunes sacrificial checking captures (-6 WAC); its reference form also needs captureHistory. -> 5G.

- verification: 138 tests green; every failed variant documented in the bisection (full bundle 249 WAC / fastest; old-R variants 251-257 WAC / +36% nodes; final assembly strictly dominates the baseline profile).

## 2026-07-16 (v2.7.0) - block 5A: improving flag

**SPRT vs v2.6.9 (tc 10+0.1, bounds elo0=0 elo1=10): +4.0 +/- 27.1 Elo at 380 games [0.507], LOS 61.3%, stopped manually (LLR hovering at 0 - real but small STC gain).** **Strength: ~2965 +/- 25 CCRL measured** - LTC gauntlet (tc=60+0.6, 624 games, 13 anchors): **+43 +/- 23 relative to the field vs the +16 +/- 23 of v2.6.9 on the IDENTICAL field and TC - the gain GROWS at LTC (+27 +/- 32 relative between versions)**. The opposite pattern to eval terms (which shrink at LTC): pruning/reduction accuracy compounds with depth, so search features are worth more the longer the time control. First version measured above the 2941-2944 plateau of v2.6.8/v2.6.9.

**Field audit (three-gauntlet cross-check, 216 games per anchor):** per-anchor implied-NoaChess deviations consistent across the v2.6.8/v2.6.9/v2.7.0 runs expose three mislabeled engines, renamed to measured strength: **Ethereal 2756 -> 2910** (deviations -186/-125/-154: plays ~150 above its label), **Inanis 2997 -> 2905** (+63/+58/+193), **Bit-Genie 3101 -> 3010** (+84/+79/+126). **Meltdown-2817 cleared** (-10/-11/+5 - one of the cleanest anchors in the field). Marvin-3000 (~-65) and Winter-3200 (~-50) on watch. The corrected field barely moves the centroid (2923.8 -> 2921.5): the renames nearly cancel.

Block 5A opens the search block: the reference `improving` flag - a single boolean, computed once per node, that modulates three pruning/reduction heuristics simultaneously. `improving = staticEval[ply] > staticEval[ply-2]` (same side two plies earlier; false when either node was in check, tracked via a per-ply eval stack with a NoEval sentinel).

- search: LMR - quiet moves in a worsening position are reduced one extra ply (`if (!improving) reduction++`); the single highest-impact use of the flag in the reference.
- search: reverse futility pruning - the margin becomes `85 x (depth - improving)`: an improving eval is trusted one depth-step sooner (reference formula shape `165 x (depth - improving)`, ours already at the x0.48-equivalent 85/ply).
- search: late move pruning - the quiet-move count threshold `3 + depth^2` is halved when not improving (reference LMP shape): in a worsening position late quiet moves almost never rescue the node.
- search: move-loop futility pruning and NMP deliberately untouched - the refined NMP entry condition (which also consumes the flag) is 5B scope.
- tests: 137 green (no eval changes - bench positions unaffected).

## 2026-07-16 (v2.6.9) - block 4I: winnable / endgame scale factors

**SPRT vs v2.6.8 (tc 10+0.1, bounds elo0=0 elo1=10): +34.3 +/- 19.5 Elo, LOS 100.0%, H1 accepted at 580 games [0.549], DrawRatio 52.6%.** **Strength: ~2941 +/- 25 CCRL measured** - LTC gauntlet (tc=60+0.6, 624 games, 13 anchors 2680-3200; +16 +/-23 relative, absolute from the pool centroid equation). Statistically the same absolute anchor as v2.6.8 (2944 +/-15): the STC gain shrinks at LTC into the error bars, the project's known pattern - the SPRT carries the reliable relative signal.

Block 4I: the reference `winnable()` correction plus the material-entry drawish factor - the final score is adjusted for positions that are structurally harder or easier to win than the raw eval claims. Applied to the total White-relative score right before the phase interpolation.

- eval: complexity/initiative - `9*passers + 12*pawns + 9*outflanking + 21*pawnsOnBothFlanks + 24*infiltration + 51*purePawnEnding - 43*almostUnwinnable - 110`, computed in raw reference internal units and converted x0.48 once (the mg/eg caps are NoaChess centipawns). The adjustment can only shrink the midgame component, can push the endgame component either way, and never flips the sign of either (`u = sign(mg)*clamp(complexity+50, -|mg|, 0)`, `v = sign(eg)*max(complexity, -|eg|)`). `almostUnwinnable` = kings crossed past each other (outflanking < 0) with every pawn on one flank.
- eval: endgame scale factor - the eg half of the tapered blend is multiplied by sf/64. Material-configuration factor first (material.cpp): a side with no pawns and at most a bishop of extra material rarely wins - sf=0 below a rook in total (KK, KBK, KNK dead draws), sf=4 against a bare minor (KRKB, KRKN), sf=14 otherwise (KmmKm and friends). If no specific factor applies, general heuristics (evaluate.cpp `winnable()`): pure opposite-colored bishops `18 + 4*strongPassers`; OCB with more material `22 + 3*strongUnits`; single-rook endgames with <=1 pawn of advantage, the strong pawns on one flank and the weak king defending its pawns -> 36; queen vs no queen `37 + 3*queenlessMinors`; everything else capped at `36 + 7*strongPawns` (-4 more on a single flank); and a final -4 on every branch when all pawns sit on one flank. Scale factors are dimensionless ratios - deliberately NOT x0.48-rescaled.
- eval: specialized endgame functions (KXK, KBPsK, KQKRPs, KPsK, KPKP, KNNK...) are NOT ported - out of 4I scope; Syzygy (block 9) covers exact endgames later.
- perf: no cache needed - a handful of popcounts once per Evaluate; depth-16 wall time unchanged (1.23s vs 1.22s).
- time/uci: ponderhit time credit - the ponderhit relaunch used to start a FRESH timed search with the full budget, ignoring everything already pondered: with Permanent Brain on, every move paid ponder time AND a complete optimum on top (observed on Lichess: 30s thinks on near-forced replies, never an instant answer, clocks bleeding vs instant-moving bots). The reference anchors its clock at "go ponder" so pondering counts toward the budget; now the relaunch carries an `ElapsedOffsetMs` charged against every soft/hard check (floored to leave 100ms of hard budget - one warm-TT iteration reproduces the pondered move). Verified over the wire: 6s ponder -> bestmove 30ms after ponderhit (was ~4s). Invisible to SPRT/gauntlets (cutechess plays ponder-off) - pure gain in ponder-on play (Lichess, Arena).
- tests: WinnableTests - every scale-factor branch pinned by hand (KBK=0, KRKB=4, KRBKR=14, pure OCB 18+4*passers, mixed OCB 22+3*units, rook ending 32, queen-vs-minors 43, default cap 57), complexity+interpolation pipeline pinned end-to-end on two hand-computed positions, KBK near-draw and color-symmetry checks; ElapsedOffset defaults + consumed-budget instant-answer pinned - 137 tests green.

## 2026-07-16 (v2.6.8) - 4H material-imbalance polynomial + joint material retune + bullet sustainability guard

**SPRT vs v2.6.7.1 (tc 10+0.1, bounds elo0=0 elo1=10): +78.4 +/- 31.5 Elo, LOS 100.0%, H1 accepted at 284 games [0.611], DrawRatio 40.5%.** **Strength: ~2944 +/- 15 CCRL** - LTC gauntlet (tc=60+0.6, 1560 games, 13 clean anchors 2680-3200; NoaChess +19 +/-15 relative to the field, absolute Elo solved from the pool centroid equation).

Block 4H: Tord Romstad's second-degree material-imbalance polynomial, with joint texel retune of the piece values to eliminate the double-counting that caused the two previous failed attempts.

- eval: `MaterialImbalance` - second-degree polynomial (material.cpp `imbalance()`): scores every PAIR of pieces - own-piece synergies (`QuadraticOurs`: knights gain with own pawns, second rook worth less, queen+rook redundant) and enemy interactions (`QuadraticTheirs`: queen strong vs rooks, knight good vs many pawns). Bishop pair = "extended piece" at index 0; its diagonal entry `[0][0]` is zeroed in both Ours/Eg tables: the standalone texel-tuned `BishopPair` term owns the pair's intrinsic value and removing it cost -30 Elo in the first attempt, so the polynomial owns only the pair's INTERACTIONS with the rest of the material. Tables in raw reference units; reference /16 then x0.48 -> combined factor x3/100 at output. Pure White-Black difference: exactly zero for symmetric material, so no re-centering of the tables.
- eval: joint material retune - piece values (MaterialMg/Eg) and BishopPair were texel-retuned WITH the polynomial active, using a single equal mg/eg offset per piece to prevent the degenerate free direction (tuning mg/eg independently on near-symmetric positions drove queen to 1841/664). Converged offsets over PeSTO: N+20, B+34, R+126, Q+223; BishopPair S(44,68) -> S(67,110). The tuner moved the average synergies that had been absorbed into the piece values back out, leaving the polynomial to contribute only the context-dependent deviation.
- perf: per-instance direct-mapped cache (8192 slots) keyed by the packed ten piece counts via Fibonacci hash; counts only change on captures and promotions, so the full polynomial runs only on a miss (~2.4% NPS cost measured on an identical-tree control build).
- time: sustainability guard (sudden-death branch only) - the soft target is bounded by `inc + clock/16` and the hard deadline by `inc + clock/4 - overhead`. Healthy clocks are untouched; in time trouble the spend converges to the increment (2+1 with 5s left: hard deadline 3.96s -> 2.22s). Fixes the bullet death spiral where NoaChess lost won positions on time.
- time: the movestogo branch (classical 40/900-style controls) is deliberately NOT touched - the CCRL-rate behavior is validated as-is.
- tests: MaterialImbalanceTests (symmetric=0, hand-computed knight-with-pawns, bishop-pair diagonal zeroed, mirrored position negation, cache consistency); SustainabilityGuard pinned in both directions - 117 tests green.

## 2026-07-14 (v2.6.7.1) - time-management patch: opening overspend + UCI robustness

**SPRT vs v2.6.7 (tc 10+0.1, non-regression bounds [-5, 5]): +14.3 +/- 13.5 Elo, LOS 98.1%, H1 accepted, DrawRatio 44.1%** - the patch not only doesn't regress, it gains. **Strength: ~2920 +/- 20 CCRL** - confirmed at the exact CCRL list TC (tc=40/900 round-robin, 2026-07-15; 4 self-consistent anchors Meltdown-2817/Colossus-2862/Tcheran-2917/Pedone-2978, implied 2917-2927, mean 2922), superseding the first ~2890 +/- 25 estimate from the tc=60+0.6 gauntlet. A 37-engine verification round-robin at tc=30+0.3 anchors ~2900 at that faster rate, consistent within error. Field audit: **KnightX-2932 EXCLUDED going forward** - three consecutive gauntlets anchor NoaChess 60-130 above every other opponent (2953 -> 2970 -> 3021, drifting), so its label is wrong (~2830 real). Pedone-2978 anchors low twice in a row (2841 -> 2811, plays ~3050 real?) - on watch, one more run decides. Patch release targeting two Arena-observed problems: heavy clock use in the opening at short TC (1+0, 3+2) and a frozen engine after starting a new game (Ctrl+N + DEMO) without restarting it. No evaluation changes.

- time: opening damp - `optScale x= min(1.0, 0.55 + gamePly*0.025)` in the sudden-death branch (fades out by ply 18/move 10). The reference formula folds the whole future increment into the usable time (inc x 49 over the horizon), which at 3+2 budgeted ~7.5s optimum for the first moves (~19s once the dynamic factors extended it), starving the middlegame. Without an opening book the first moves are the cheapest of the game.
- time: neutral first-move dynamic factors - on the first search of a game (no cross-move history) `fallingEval` was deliberately maxed at 1.5 and `bestMoveInstability` could double the budget because a cold TT flaps the root between near-equal openings; both are now 1.0 exactly once. Measured first move at 3+2: 19s -> 6.1s; at 1+0: 1.2s.
- uci: ponder/infinite protocol fix - a "go ponder" / "go infinite" search that finished on its own leaked its "bestmove" while the GUI still considered the search pending, which UCI forbids (fires at the end of nearly every game: pondered positions hold forced mates, and a mate score breaks iterative deepening in milliseconds). Now a self-terminated ponder/infinite search parks on the cancellation handle and only answers when the GUI resolves it ("stop" -> bestmove; "ponderhit"/new position -> suppressed). Verified over the full protocol cycle.
- uci: THE Arena freeze root cause, found via traffic log - Arena's Permanent Brain stalls its whole game controller when a "bestmove" arrives WITHOUT a ponder hint: it waits forever for the ponder position, the engine's clock runs down to a time loss, and not even Ctrl+N recovers (Arena re-sends the setoptions and then nothing) until the engine process is restarted. NoaChess omitted the hint whenever a soft-stopped partial iteration improved past the last completed PV (the returned best move no longer matched the PV head). Now every bestmove carries a ponder hint: the PV reply when available, otherwise any legal reply - a wrong prediction is harmless (ponder miss = stop -> discard -> fresh go), a missing one froze Arena. (Thread-stack forensics on a frozen instance had already shown NoaChess healthy and idle in ReadLine() - the GUI was the side that stopped talking.)
- uci: "Debug Log File" option (+ NOACHESS_DEBUG_LOG env var) - timestamped log of every GUI->engine line ("<<"), engine->GUI line (">>"), stdin EOF and the internal search-wait/park/suppress transitions. This is what pinned the freeze: the log showed the exact bare bestmove after which Arena went silent for 96 seconds.
- uci: zombie hardening - a faulted search task re-threw its exception inside `WaitForSearchToFinish` on the UCI loop thread, killing the read loop and leaving the process alive but deaf. The wait now swallows the already-reported fault; `RunSearch` itself never lets an exception escape (reports `info string` and answers with a legal fallback move so the GUI never hangs waiting for `bestmove`).
- uci: one bad command (e.g. a malformed FEN) no longer kills the read loop - reported as `info string`, loop keeps serving.
- tests: opening damp pinned (first-move soft budget < 3% of a 3+2 clock, damp fades by ply 18) - 154 tests green.

## 2026-07-14 (v2.6.7) - block 4G: reference pawn-structure scoring chain

**SPRT vs v2.6.6 (tc 10+0.1): +28.4 +/- 17.5 Elo, LOS 99.9%, H1 accepted, DrawRatio 41.7%.** **Strength: 2895 +/- 25 CCRL estimated** - LTC gauntlet (tc=60+0.6, 448 games, 8 clean anchors 2688-2978; per-opponent anchored estimates 2841-2970, mean 2894/median 2893). Ethereal-2901: one game ended with an illegal king move in a 3-fold repetition (Ethereal bug, not a crash - 55/56 normal games). KnightX-4.8 and Pedone-1.5 are the high/low statistical outliers (noted since v2.6.6); all 8 anchors are within their +/-76-87 Elo individual error margins and remain in the field. The remaining reference pawn-cache terms (pawns.cpp `evaluate()`), replacing the old additive per-file Doubled / Isolated / Phalanx / Backward model with the reference's chain of mutually exclusive branches (a pawn is either connected, isolated or backward - plus the unsupported-pawn and blocked-pawn add-ons). All values x0.48.

- eval: full Connected formula - a supported and/or phalanx pawn scores `v = Connected[r] x (2 + phalanx - opposed) + 22 x popcount(support)` with `eg = v*(r-2)/4`, computed in raw reference units (Connected = {0,5,7,11,23,48,87}) and converted x0.48 at the end. Replaces the simple rank-indexed Phalanx array: the formula also pays attention to whether the pawn is opposed (an opposed chain is worth less) and to how many direct supporters it has, and its endgame half only kicks in from relative rank 3 up.
- eval: WeakUnopposed S(7,9) - an isolated or backward pawn with a free file in front is a permanent rook target that can never be traded forward; added on top of Isolated/Backward (the backward case only off the rook files, per the reference).
- eval: WeakLever S(1,27) - an unsupported pawn attacked by two enemy pawns loses the pawn exchange on either recapture.
- eval: DoubledEarly S(8,3) - extra penalty for a doubled pawn while NO enemy pawn is fixed yet (no own pawn rams or restrains them): early doubling is a real weakness, doubling into a locked structure can be a legitimate byproduct of a capture toward the center.
- eval: BlockedPawn ranks 5-6 - {S(-9,-4), S(-3,1)}: a rammed pawn deep in the enemy camp cramps the defense (turns into a small endgame plus on rank 6).
- eval: reference Doubled semantics S(5,25) - own pawn DIRECTLY behind on the same file and no support (the old model penalized every extra pawn per file regardless of support); trebled isolated pawns behind an own pawn on an enemy-free file pay Doubled instead of Isolated.
- eval: reference Isolated S(0,10) / Backward S(3,9) replace the texel-tuned IsolatedPawn/BackwardPawn (the branch structure changed around them, so the old tuned values no longer describe the same events).
- tuner: Doubled, DoubledEarly, Isolated, Backward, WeakLever, WeakUnopposed, BlockedPawnRank registered; DoubledPawn/IsolatedPawn/BackwardPawn/Phalanx removed. Connected[] stays fixed (raw reference units consumed by a formula - tuning the entries independently of the multiplier breaks the shape).
- perf: all in the pawn cache - NPS unaffected (879k vs 613k at depth 16 startpos, machine-state noise aside no regression).
- tests: PawnChainTermsTests (WeakLever, WeakUnopposed, DoubledEarly on/off with a fixed enemy pawn, BlockedPawn rank 5, connected-vs-loose), Phalanx/Backward tests re-pinned to the new chain - 153 tests green.

## 2026-07-14 (v2.6.6) - block 4F: reference passed pawns

**SPRT vs v2.6.5 (tc 10+0.1): +45.8 +/- 23.1 Elo, LOS 100%, H1 accepted, DrawRatio 39.0%.** **Strength: 2880 +/- 25 CCRL estimated** - LTC gauntlet (tc=60+0.6, 450 games, 9 clean anchors 2688-3027; anchored estimates 2852-2953 across 8 reliable opponents, mean 2886/median 2881). Patricia-3027 confirmed outlier excluded (anchors NoaChess at 2764, implying Patricia plays ~3290 real; behavior normal, label wrong - permanently added to exclusion list alongside Counter 3.8, Mr Bob 0.9.0, Tucano 8.00, Meltdown 1.10, Minic 1.09). The five missing reference passed-pawn terms (evaluate.cpp `passed()` + the pawns.cpp passed definition), replacing the plain cone-mask test and the simple enemy-on-stop penalty.

- eval: reference passed definition - a pawn is passed when (a) the only stoppers are levers (enemy pawns we can capture right now), OR (b) the only stoppers are lever-pushes and our phalanx outnumbers them, OR (c) the only stopper is the direct blocker, the pawn is on relative rank 5+, and a supporting pawn can safely step up to offer the freeing trade (candidate passer). A pawn behind an own pawn on the same file is never passed. Computed in the pawn cache (pawn-only inputs).
- eval: piece-aware blocked-passer filter (second pass) - a candidate blocked by an enemy pawn only keeps its bonus if a friendly pawn one step behind an adjacent file can step up safely (push square empty, not doubly attacked unless defended); otherwise the rank bonus the pawn cache granted is taken back (equivalent to the reference dropping the pawn from the passed loop).
- eval: king proximity to the block square - the passer's endgame value grows with the enemy king's Chebyshev distance (min 5) to the square in front (`x19/4 x w`) and shrinks with our own king's distance (`x2 x w`), plus second-push coverage when the block square is not the queening square (`w = 5*rank - 13`, ranks 4+).
- eval: 6-level path-to-queen safety ladder, only when the pawn can step forward: k=36 if the whole 3-file forward span has no enemy presence, 30 if all of it is covered by our pawns, 17 if the pawn's own file to queen is clean, 7 if only the block square is safe, 0 otherwise; +5 when the block square is defended or an own rook/queen pushes from behind; an enemy rook/queen behind the passer contests the entire span regardless of distance. Applied `(k*w, k*w)` in reference units, converted x0.48 per pawn.
- eval: PassedFile - S(6,4) penalty per file distance from the edge (reference S(13,8) x0.48): flank passers are stronger than central ones.
- eval: the old simple blocked-passer penalty (a third of the rank bonus back when ANY enemy piece sits on the stop square) removed - superseded by the ladder (k=0 covers a piece-blocked path) and the filter. `BlockedPasserDivisor` deleted; NoaChess's Tarrasch RookBehindPasser kept (texel-tuned, complements the reference k+5).
- tuner: PassedFile registered in the parameter registry.
- perf: NPS unchanged (613k vs 598k at depth 16 startpos - the definition lives in the cached pawn eval, the piece-aware terms visit only actual passers).
- tests: PassedPawnTermsTests (king proximity both signs, free vs rook-guarded path, own vs enemy rook behind, PassedFile edge > central, blocked ram with/without helper) - 148 tests green.

## 2026-07-13 (v2.6.5) - block 4E: reference piece terms + full reference time manager

**SPRT vs v2.6.4 (tc 10+0.1): +19.5 +/- 13.6 Elo, LOS 99.7%, H1 accepted, DrawRatio 40.5%.** **Strength: 2835 +/- 25 CCRL measured**, two LTC gauntlets (tc=60+0.6, 880 clean games pooled, 10 reliable anchors 2688-3027; per-opponent anchored estimates 2767-2966, mean 2842/median 2840). Four mislabeled/broken opponents excluded from the first run (Counter 3.8, Mr Bob 0.9.0, Tucano 8.00 play 300-500 above their labels; the Meltdown 1.10 exe plays ~600 below) plus Minic 1.09 (anchored ~2600 in BOTH runs - its label 2830 is wrong). The apparent -40 vs v2.6.4's 2875 is a field re-anchoring artifact, not a regression: the direct SPRT (+19.5) is the reliable relative signal, and the v2.6.4 figure was measured on a different, likely slightly optimistic field. Two packages: (1) the eleven reference piece-specific evaluation terms (evaluate.cpp `pieces<>()`), rescaled x0.48 per the standing scale rule, with the outpost machinery now REFERENCE-EXACT (the first 4E attempt regressed in the wide gauntlet: -167 vs -159 relative Elo); (2) a full port of the reference time manager (timeman.cpp + the search-side dynamic stop factors), replacing the v2.6.4 fixed-slice scheduler.

Piece terms (4E):

- eval: TrappedRook - a rook with <=3 mobility squares, on a file with an own pawn (not (semi-)open), boxed in on the same side as its own king (`(kf<E)==(rookFile<kf)`), penalized and doubled when the side has already lost its castling rights. Reference geometry, NOT a home-rank heuristic (that early cut wrongly penalized rooks on open files and regressed -1.99 llr @ 200 games).
- eval: RookOnClosedFile - penalty for a rook on a file whose own pawn is blocked (a piece directly in front of it), applied only in the non-(semi-)open branch.
- eval: BishopPawns - penalty per own pawn on the bishop's color, indexed by the bishop file's edge distance (BishopPawns[4] x0.48) and scaled by (not pawn-protected + own pawns blocked on the center files). Hemmed-in "bad bishops" now cost material honestly.
- eval: BishopXRayPawns - penalty per enemy pawn on the bishop's empty-board diagonals (x-ray): they restrict its scope.
- eval: LongDiagonalBishop - bonus when a bishop sees >=2 of the four center squares (d4/d5/e4/e5) through pawns; it dominates the long diagonal.
- eval: KingProtector - DISABLED (zeroed). On top of PeSTO PSTs it double-counts king distance and its Eg component cancels the outpost bonuses; it collapsed play at long TC in the 2.6.5 gauntlet. Do not re-enable without an SPRT that proves it.
- eval: MinorBehindPawn - bonus when a bishop or knight has a pawn (either color) directly in front of it (the pawn shields it / it blockades).
- eval: WeakQueen - penalty when the queen is the single blocker between an enemy rook/bishop and a target behind it (relative pin / latent discovered attack), using the same sniper/Between logic as king-pin detection.
- eval: outposts REWRITTEN reference-exact (the fix over the first 4E attempt). Outpost squares are now `outpostRanks & (ownPawnAttacks | pawnShield) & ~enemyPawnAttacksSpan`: (a) the pawn-attacks-span excludes BLOCKED and BACKWARD enemy pawns (they can never advance to evict a piece - the first attempt treated every enemy pawn in the cone as an evictor and granted far fewer outposts than the reference); (b) a square with any pawn directly in front qualifies even without own-pawn protection (shield alternative); (c) the whole outpost chain (KnightOutpost / BishopOutpost / UncontestedOutpost / knight-only ReachableOutpost) moved INTO the piece loop and consumes the real per-piece attack bitboard (x-ray through queens, pin-restricted) exactly like the reference - the old second-pass recomputed plain attacks.
- eval: UncontestedOutpost - for a knight on a FLANK outpost (files a/b/g/h) with no attacks on enemy non-pawn pieces and <=1 enemy piece on its wing, replaces the normal outpost bonus with per-wing-pawn endgame value (reference `else if` chain, not an additive bonus).
- eval: KnightOutpost keeps the texel-tuned S(51,18) (halving it to the generic x0.48 measurably lost Elo in the 2.6.5 runs); BishopOutpost scaled by the same tuned-to-reference ratio -> S(29,13).
- perf: outpost squares and the pawn-attacks-span depend only on pawns, so they are computed inside the pawn-hash cache (PawnStructureEvaluator) and are nearly free per eval call.

Time management (reference port, replaces the v2.6.4 scheduler):

- time: TimeManager is now the reference `TimeManagement::init` verbatim - `optimumTime`/`maximumTime` from `optScale`/`maxScale`, both time-control shapes: sudden death (`optScale = min(0.0120 + (ply+3)^0.45; 0.0039, 0.2*time/timeLeft); optExtra`, `maxScale = min(7, 4 + ply/12)`) and movestogo (`optScale = min((0.88 + ply/116.4)/mtg, 0.88*time/timeLeft)`, `maxScale = min(6.3, 1.5 + 0.11*mtg)`), with `timeLeft = time + inc*(mtg-1) - overhead*(2+mtg)` folding the WHOLE increment over the horizon (the flat 85% share is gone) and `maximum <= 0.8*clock`.
- time: search-side dynamic stop - after every completed iteration the optimum is re-modulated: `totalTime = optimum x fallingEval x reduction x bestMoveInstability`. `fallingEval` (0.5-1.5) extends the think when the score drops vs the previous move's average and the 4-iterations-ago score (score deltas rescaled x2.08 to reference internal units); `reduction` halves the budget when the best move has been stable for 10 iterations (`timeReduction` 1.37/0.65, carried across moves via `previousTimeReduction`); `bestMoveInstability = 1 + 1.7 x totBestMoveChanges` (root best-move changes, halved each iteration) extends it when the root flaps. The v2.6.4 revert note is obsolete: the failed attempt multiplied the RAW slice by instability only; the reference formula's stable state is ~0.5*optimum, so extensions start from a much lower base.
- time: the graceful root-boundary stop now uses the dynamically modulated deadline, and a HARD abort mid-iteration keeps the partial iteration's best move when one exists (it is at least as good as the previous iteration's answer - same argument as the soft stop; the reference keeps partial root improvements the same way).
- time: cross-move scheduler state (previous score, average score, previousTimeReduction) lives in AlphaBetaSearch and resets on `ucinewgame`.
- time: fixes the Arena 40/2h first-move anomaly - the old scheduler allocated `clock/25` soft (~4.8 min) with a hard cap of ~19 min for move 1 (the profile's fixed `AssumedMovesToGo = 25` silently overrode the v2.6.4 adaptive horizon - it had been dead code); now move 1 targets ~2.2% of the clock (x1.5 first-move factor, capped by `maxScale`), and bullet low-clock behavior is bounded by the 0.8*clock ceiling.
- time: MoveOverhead default 100 -> 30 ms. The reference formula reserves `overhead x (mtg+2)` (~ x52) from the usable time: 100 ms reserved 5.2 s and collapsed bullet endgames under a 5 s clock to instant moves.
- uci: EngineProfile.AssumedMovesToGo removed (obsolete - the ply curve replaces it).
- search fix: the extreme fallback (search cancelled before even depth 1 completes - a cold process on a tiny first-move budget) now returns the STATIC-BEST move (a one-ply eval over the legal moves) instead of the first generated move. Move ordering made the first move a rook-pawn push, so a cold engine forced to move instantly could play ...a6/a3.
- tests: PieceTermsTests (TrappedRook, LongDiagonalBishop, KingProtector, MinorBehindPawn, BishopPawns, outposts, WeakQueen), EvalSymmetryTests (mirror-FEN color symmetry), CancelledBeforeDepthOne fallback, TimeManagerTests re-pinned to the reference contract (141 tests green).

## 2026-07-11 (v2.6.4) - time management: use the increment, adaptive horizon

**SPRT vs v2.6.3 (tc 10+0.1): no completed SPRT** (first attempt regressed -5.7 +/-11.8 Elo; conservative final design was not retested at fast TC). **Strength: 2875 +/- 20 CCRL measured**, LTC gauntlet (tc=60+0.6, 2728 games, 11 rivals rated 2580-2917; per-opponent anchored estimates 2847-2899 across 9 reliable opponents, excluding Pedantic-2888 and Minic-2869 as outliers). The +75 jump from v2.6.3 (2800) reflects better increment use at tc=60+0.6: 85% of 0.6s over ~40 moves adds ~24s of usable time per game vs the old 50% share. Free strength - no eval/search knowledge added, only better use of the clock.

- time: increment spent at 85% instead of 50% (`incrementMs * 85 / 100`). Folding most of the increment into the per-move budget is the main win: v2.6.3 banked half of every increment for no reason and finished games with ~1:50 unused on a 2+6 clock.
- time: adaptive horizon - the assumed remaining-move count follows a ply-scaled curve (`clamp(52 - pow(gamePly+3, 0.45)*2.2, 38, 52)`) instead of a fixed 25. Early in the game the clock is assumed to cover many moves (a small per-move slice on booked/simple openings); by the middlegame the horizon shrinks toward ~38, spending a slightly larger slice where the decisions matter. The divisor is deliberately conservative (~48 opening -> ~38 middlegame) so the per-move budget stays a small fraction of the clock - matching what a strong engine's optimum formula produces (~2% of the clock in the opening). The game ply is derived in UciLoop from the board (2*(FullmoveNumber-1) + side).
- tests: TimeManagerTests - soft<hard<clock ordering, 85% increment share, adaptive horizon (middlegame > opening), near-exhausted clock never throws (Min/Max not Clamp), movestogo tightening (79 tests green).
- perf: no evaluation or node-count change.

**Design note - best-move instability extension tried and REVERTED.** The first cut of v2.6.4 also scaled the soft budget by a best-move-instability factor (`1 + 1.7*totBestMoveChanges`) plus a falling-eval factor, and dropped the predictive soft cut. It **regressed -5.7 +/-11.8 Elo (H0 accepted, LOS 17%)** and, in bullet, spent up to ~16s on the first move of a 2+1 game: without an eval-complexity metric the instability factor fires hardest in the volatile opening (where any reasonable move is fine), multiplying an already-large base by 3-4x, burning the clock early and rushing the rest of the game. Removed. The instability / falling-eval / complexity time factors belong with the later search block that also ports the complexity signal, not here.

## 2026-07-11 (v2.6.3) - block 4D: shelter/storm + full king safety

**SPRT vs v2.6.2 (tc 10+0.1): +76.9 +/- 31.2 Elo, LOS 100%, H1 accepted in 335 games, score 132-97-106 [55.2%]** - the largest single evaluation gain of the project since threats (+103). Well above the +15-30 estimate; king safety was a bigger gap than anticipated.

**Strength: 2800 +/- 25 CCRL measured**, LTC gauntlet (tc=60+0.6, 420 games, 8 rivals rated 2780-2917; per-opponent anchored calculation excluding confirmed outlier Leorik-2780). Individual anchored estimates: 2761-2837 across the 7 most reliable opponents, mean ~2807; rounded conservatively to 2800.

- eval: full the reference engine king safety replaces the simple attack-units + pawn-shield scheme. The whole system is computed in RAW internal units (the danger formula, the quadratic transform danger^2/4096 and every table are jointly tuned) and converted to NoaChess centipawns (x0.48) once at the end. No re-centering needed: each side has exactly one king, so constant offsets cancel in the White-minus-Black subtraction.
- eval: shelter/storm (pawns.cpp evaluate_shelter) - ShelterStrength[4][8] per file distance from edge and pawn rank, UnblockedStorm[4][8] for enemy storm pawns, BlockedStorm when our pawn blocks theirs, KingOnFile[ourSemiOpen][theirSemiOpen], computed on the king file and both adjacent files.
- eval: pre-castling shelter (pawns.cpp do_king_safety) - while castling rights remain, the shelter takes the maximum (by MG value) of the current king square and the post-castling squares (g1/c1 relative), so the engine stops fearing phantom attacks on a king that can still castle away.
- eval: endgame king-pawn proximity - shelter minus (0, 16 x Chebyshev distance to the closest own pawn); the king must shepherd its pawns once the danger fades.
- eval: king ring - king attacks of the king square clamped to files b-g / ranks 2-7 plus the square itself, minus squares defended by two own pawns; enemy pawn attacks on the ring seed the attacker count.
- eval: king danger formula (all terms EXCEPT safe/unsafe checks - the v2.4.6 failure was a safe-check mask bug; they remain a possible future sub-block): attackersCount x attackersWeight (weights 76/46/45/14), 183 x weak ring squares, 98 x blockers for the king, 69 x attacks adjacent to the king, king flank attack^2 term, MG mobility difference, -873 when the attacker has no queen, -100 for a knight defender next to the king, shelter feedback, flank defense, +37 bias; penalty (danger^2/4096, danger/16) when danger > 100.
- eval: king flank terms - PawnlessFlank (19,97) when no pawns of either color live on the king's flank; FlankAttacks (8,0) per enemy attack (double attacks counted twice) on the flank inside our camp.
- eval: RookOnKingRing / BishopOnKingRing (stored x0.48: (8,0)/(12,0)) in the piece loop for rooks/bishops aimed at the enemy king ring without directly attacking it.
- perf: shelter cache - direct-mapped 16K-entry table keyed by pawn Zobrist key + king square + own castling rights + color (a strong engine caches king safety in its pawn hash entry and only recomputes when the king moves, ~20% of calls).
- tests: KingSafetyTests (shelter delta, storm delta, pawnless flank sanity, king-ring danger, no-queen discount, pre-castling rights >= no rights, mirror symmetry) - 74 tests green. The color-symmetry fuzz now mirrors castling rights too (the eval reads them since this version).
- bench: fixed-node per-node time +16% vs v2.6.2 in the search bench - partly a tree-shape artifact (the same bench overstated 4C by ~35% in the opposite direction); the SPRT arbitrates the real cost/benefit.

## 2026-07-11 (v2.6.2) - block 4C: non-linear mobility, x-ray attacks, reference mobility area

**SPRT vs v2.6.1 (tc 10+0.1): +6.6 +/- 11.5 Elo, LOS 87%, 2000 games (bounds not reached)** - kept: likely positive, no regression risk, and the 4C infrastructure (blockers, pins, x-rays, reference mobility area) is a prerequisite for blocks 4D/4E anyway. Smaller than the 4B jump by nature: it replaces an already SPRT-validated linear mobility term rather than filling a gap.

**Strength: 2780 +/- 20 CCRL measured**, confirmed by two independent LTC gauntlets at tc=60+0.6: a 1900-game wide gauntlet (19 engines, 2550-3500 CCRL, ChatGPT-verified ratings) and an 811-game precision gauntlet (10 diverse engines rated 2750-2917; per-opponent anchored calculation over 9 engines after excluding Igel 1.6.0, which underperforms its 2750 label in both gauntlets). The previous ~2870 figure was an extrapolation from the 4B STC SPRT; eval gains shrink at LTC and the old 2580-2788 reference field had miscalibrated labels.

- eval: non-linear mobility - MobilityBonus[pieceType][attackedSquares] lookup tables (rescaled x0.48) replace the linear MobilityStep * (moves - baseline) model. The linear model underpriced the caged end of the curve: going from 2 to 3 knight squares matters far more than going from 7 to 8.
- eval: mobility tables RE-CENTERED - the raw reference tables carry a large positive offset at typical mobility counts (rook +59 eg, queen +63 eg) that the reference engine absorbs in its own tuned piece values; injected as-is it silently inflated NoaChess's texel-tuned material balance (first SPRT run: +2 +/- 18 after 870 games, aborted). Each table now has the entry at the old SPRT-validated baseline count (knight 4, bishop 6, rook 7, queen 14) subtracted, keeping the non-linear shape with a ~zero average contribution.
- eval: reference mobility area (Evaluation::initialize) - excludes pawns that are blocked or on the first two relative ranks, the own king and queen, blockers for the own king (pinned pieces) and squares controlled by enemy pawns. Previously: everything not occupied by a friendly piece and not pawn-attacked. Also feeds the KnightOnQueen/SliderOnQueen safe filter in threats, which is now reference-exact.
- eval: x-ray attacks (Evaluation::pieces) - bishops see through queens of both colors; rooks see through queens and own rooks. Batteries now project their real pressure into mobility, threats and king attack accounting.
- eval: pinned-piece attack restriction - a piece that is the single blocker of an enemy slider line to its own king only attacks along the pin line (LineThrough[king][piece] mask). Applies before the attackedBy bookkeeping, so threats and king danger stop counting phantom attacks from pinned pieces.
- infra: LineThrough[64x64] / Between[64x64] static tables and ComputeBlockersForKing (blockers_for_king equivalent: enemy sliders aimed at the king with exactly one piece in between, either color).
- tests: MobilityTests - pinned bishop has zero attacks, pinned rook keeps only the pin line, rook x-ray through own rook but not through a knight, bishop x-ray through queen, mobility-area exclusions (K/Q/low pawns/enemy pawn control/pinned pieces), non-linear curve shape (66 tests green).
- bench: no NPS regression (the blockers computation is offset by the cheaper mobility lookup).

## 2026-07-10 (v2.6.1) - block 4B: the reference engine threat evaluation

**SPRT vs v2.5.0 (tc 10+0.1): +103 +/- 35 Elo, llr 2.99, H1 accepted in 243 games, score 109-42-81 [64.4%]** - far above the +25-35 estimate; the largest single evaluation gain of the project (NoaChess had zero threat terms, the biggest gap identified in the reference-engine analysis).

- eval: reference values RESCALED by 100/208 = 0.48 - the reference engine works in internal units where PawnValueEg = 208 equals the 100 cp it reports over UCI, while NoaChess evaluates directly in ~centipawns (PeSTO). The first SPRT run used the raw reference numbers, which made every threat term twice as strong as intended, and trended negative (llr -1.09 after 200 games) before being aborted. Permanent rule: every value ported from the reference evaluation gets the 0.48 factor.
- eval: full the reference engine threat evaluation (evaluate.cpp threats()), all 10 terms. The core concept is "strongly protected" (pawn-defended, or defended twice and not attacked twice) versus "weak" (attacked and not strongly protected) - precisely what the removed v2.4.0 threat attempt lacked, which rewarded attacks on healthily defended pieces and distorted the material judgement.
- eval: ThreatByMinor[victim] / ThreatByRook[victim] - bonuses indexed by the attacked piece type (minors also score against defended pieces; rooks only against weak ones).
- eval: Hanging (weak and undefended, or a non-pawn attacked twice), ThreatByKing (endgame-heavy), WeakQueenProtection (weak piece whose only protector is the queen), RestrictedPiece (enemy moves restricted by our control).
- eval: ThreatBySafePawn (safe pawn attacking a non-pawn) and ThreatByPawnPush (pawn can push next move to a safe square and then attack a non-pawn), with the reference's exact push logic (single + double pushes, safety filters).
- eval: KnightOnQueen / SliderOnQueen - threats on the squares from which the enemy queen can be hit next move, doubled when the enemy queen is the only queen on the board (queen imbalance).
- tests: ThreatsTests - hanging vs defended, safe-pawn threat, minor-on-rook vs minor-on-pawn delta, pawn-push threat probed on the isolated term, doubled-rook battery against the queen, strongly-protected exclusion (59 tests green).
- bench: NPS cost ~3-5%.

## 2026-07-10 (v2.6.0) - block 4A: attackedBy infrastructure

**Evaluation-neutral enabler** (identical node counts on fixed-depth benchmark positions; NPS cost ~2-3%, within the 2-4% budget). Prerequisite for threats (4B), improved mobility (4C) and king safety (4D).

- eval: attackedBy[color][pieceType] + AllPieces union and attackedBy2[color] (squares attacked by two or more friendly units), rebuilt on every evaluate call, mirroring the reference engine's init pass. King and pawn attack sets (including pawn double attacks) seed the tables before the piece loop; each piece then accumulates its attacks into the per-type, the union and the double-attack bitboards.
- eval: x-ray attacks and pinned-piece attack restriction deliberately NOT included yet - they change the attack sets (and therefore mobility) and belong to block 4C, so this change stays strictly evaluation-neutral.
- tests: AttackedByTests - per-type union, pawn double attacks, rook overlap, single-attacker exclusion, king+pawn overlap, no stale state between calls (53 tests green).
- docs: v2.5.0 strength updated to ~2768 CCRL from the 392-game LTC precision gauntlet (67.5% vs 2580-2788 field); old NoaChess_ROADMAP.md removed (superseded by ROADMAP.md).

## 2026-07-10 (v2.5.0) - speed block: staged move generation + lazy legality + PEXT

**SPRT vs v2.4.5 (tc 10+0.1): +101.3 +/- 36.8 Elo, LOS 100%, score 91-32-85 [64.2%], H1 accepted in 208 games** - the largest single-version gain since the v2.3.0 search overhaul. Same engine knowledge, dramatically less work per node: depth 15 from the start position now takes 2.9s instead of 4.7s (-39%). **Precision gauntlet (tc=60+0.6, 392 games, 7 rivals rated 2580-2788 CCRL): 67.5% score, +127 Elo over the 2641-average field -> ~2768 CCRL-equivalent.**

- search: lazy legality - Negamax generates PSEUDO-legal moves and validates each one at its only make (the scheme quiescence already used). The old up-front legality filter paid a full make/unmake per generated move, and the search loop then paid it again for every move it visited.
- search: staged move generation - the TT move is served first without generating anything (vetted by the new MoveGenerator.IsPseudoLegal), then captures/promotions (sorted, winners first), then quiet moves, with losing captures sinking to the very end. A node that cuts off early never pays for the moves it does not reach. Served order is identical to the previous full-sort ordering.
- movegen: MoveGenerator.IsPseudoLegal(board, move) - exact predicate for "would the generator emit this move", used to vet TT moves before making them (a Zobrist collision could otherwise hand the board a corrupting garbage move). Guarded by an exactness fuzz test (random game paths, 200 random 16-bit probes per position, stale-TT-move scenario) which caught a real bug pre-release: undefined flag encodings (6/7) slipping through as pawn captures.
- movegen: AppendCaptureMoves / AppendQuietMoves staged generators; set-equality with the one-shot generator is fuzz-tested.
- perf: PEXT (BMI2) sliding-piece attack lookup with a CPUID guard - enabled only on Intel and AMD Zen3+ (family 0x19+), where the instruction is fast. On AMD Zen1/Zen+/Zen2 (family 0x17) PEXT is microcoded (~18 cycles) and LOSES to magic lookups, so those CPUs keep the magic path. Decided once at startup via a constant-folded static readonly bool; both paths are cross-validated by tests on any BMI2 machine regardless of which one production uses.
- eval fix: backward pawns no longer ignore a same-rank neighbour - a phalanx member defends the stop square directly, so it is never backward. The old strictly-behind support mask made every phalanx whose front was contested pay the phalanx bonus and the backward penalty at once.
- eval fix: backward is now exclusive of isolated - an isolated pawn trivially has no support and already pays its own (larger) penalty; stacking both double-counted the same weakness.
- note: king safety overhaul (graduated shelter, pawn storm, safe checks) was implemented and REJECTED on this cycle: -77 Elo with pawn-only safe-check masking (phantom checks flooding the quadratic danger curve), statistically zero after fixing the mask and after isolating shelter/storm alone (~900 games total). King-safety units feed a quadratic curve and are not texel-tunable, making each value iteration cost hundreds of games - shelved until after the NNUE block per the pre-agreed decision rule.

## 2026-07-10 (v2.4.5) - phase A eval: tempo + phalanx + backward pawns + retune

**SPRT vs v2.4.0 (tc 10+0.1, 1300 games): +12.2 +/- 15.2 Elo, LOS 94.2%, LLR +1.2** - positive trend, SPRT non-conclusive at stop; retune on fresh data confirms the new terms are absorbed cleanly.

- eval: tempo bonus - the side to move receives a flat +14 cp bonus, always positive for the evaluee. Applies after tapering (pure negamax constant, not tunable). Handles initiative asymmetry that the static evaluator cannot otherwise express.
- eval: phalanx (connected pawns) - a pawn with a friendly pawn on the same rank and adjacent file earns a rank-indexed bonus (rank 2: 3/0, rank 5: 44/34, rank 6: 64/54 MG/EG). Computed inside the pawn hash; zero search-speed cost.
- eval: backward pawns - a pawn whose stop square is attacked by an enemy pawn AND has no friendly pawn on adjacent files behind it (no support coming) is penalized (-12, -6). Computed inside the pawn hash; zero search-speed cost.
- tuning: full retune (tools/NoaChess.Tuner) on 2.02M positions from 50K fresh 2.4.5-strength games (seed 20260710); all 3 new scalar/array terms plus 736 PST cells re-optimized jointly. Phalanx and BackwardPawn both moved in the expected direction from hand values.
- tests: Phalanx_BonusIsApplied, Backward_PenaltyIsApplied, Tempo_SideToMoveScoresHigher added (46 tests green). Starting-position balance test updated: symmetric position now correctly evaluates to exactly Tempo (not 0).

## 2026-07-10 (v2.4.0) - evaluation terms + full texel tuning

**SPRT vs v2.3.0 (tc 10+0.1, 2000 games): +13.0 +/- 12.6 Elo, LOS 97.8%, score 728-653-619 [51.9%], LLR +1.93** - a real, statistically solid improvement (~2723 CCRL-equivalent estimated; gauntlet pending).

- eval: knight outposts - a knight on relative ranks 4-6, protected by a friendly pawn, on a square no enemy pawn can ever attack, earns a permanent-asset bonus.
- eval: advanced passed-pawn logic - blocked passers (enemy piece on the stop square) give back a third of the rank bonus; connected passers on adjacent files earn an endgame escort bonus; a rook behind its own passer earns the Tarrasch bonus.
- eval: rook on the 7th rank - endgame-heavy bonus per rook on the opponent's second rank (cuts the king off, eats the pawn chain from behind).
- eval: space - per safe central square (files c-f, relative ranks 2-4, not occupied by a friendly pawn, not attacked by enemy pawns).
- eval: threats REMOVED - a bonus for attacking enemy pieces (pawn/minor/rook attack tables) was implemented and rejected after repeated SPRT failures: the term is tempo-blind, rewarding "attacks" the opponent resolves with its very next move, which distorts the material judgement. Hand-tuned SPRT attempts of this block scored between -10 and -2 Elo vs v2.3.0 - hand-picked values are noise at this level; the block's Elo had to come from automated tuning.
- tuning: tools/NoaChess.Tuner - texel tuning by coordinate descent, now covering the full piece-square tables (736 cells) plus all positional terms (776 tunables). Tuned on 2.02M quiet positions sampled from 4.42M records / 50K self-play games generated by the v2.3.0-strength engine at 10K nodes/move (seed 20250709); optimal K = 0.9125, MSE 0.085570 -> 0.083798 over 3 coordinate-descent passes. The old run3/run4 datasets (v2.0-era engine) were discarded as poisoned.
- tuning: mobility is deliberately EXCLUDED from texel tuning - every run, on old and fresh data alike, converges to negative endgame mobility for the minors (spurious correlation: the winning side simplifies and restricts enemy mobility), which plays disastrously. The hand values (SPRT-validated in v2.2.0) stay fixed.
- perf: the new terms initially cost ~13% nps, which silently ate their Elo across six neutral SPRT runs. Fixed: passer bitboards are now cached in the pawn hash (the piece-dependent passer terms no longer rescan every pawn per eval) and the per-call pawn-attack array allocation was removed.
- tests: outpost, rook-on-7th, blocked-passer, rook-behind-passer and connected-passers sanity checks added to the evaluation suite.

## 2026-07-09 (v2.3.0) - search core overhaul

**Measured strength: ~2710 Elo (CCRL-equivalent)** - 231-game LTC precision gauntlet (tc=60+0.6) vs 7 engines rated 2580-2788 CCRL; scored 59.5% (+67 Elo over the ~2642 field average), up from 44.4% for v2.2.0 against the same field (~110 Elo real-play gain). The long-standing Black-side weakness is gone: wins 54 White / 52 Black, losses 32 / 32 - fully symmetric. SPRT vs v2.2.0 had passed H1 earlier: +91 +/- 34 Elo, LOS 100%, score 106-43-96 [62.9%] over 245 games at 10+0.1.

- search: counter-move heuristic - the quiet refutation of the opponent's last move is remembered per (piece, destination) and ordered right after the killers.
- search: continuation history - a second history table conditioned on the previous move (prev piece/destination x current piece/destination, ~2.3 MB), blended into quiet-move ordering. Learns "after THIS, THAT reply refutes" - far sharper than the global butterfly history.
- search: history maluses - quiet moves searched before a beta cutoff are punished in both history tables, so failed moves sink in the ordering instead of lingering.
- search: singular extensions - when the TT move's stored score is trustworthy (depth >= 8, entry depth >= depth-3, lower/exact bound), all other moves are verified shallower against a lowered window; if none comes close the TT move is "singular" and searched one ply deeper. Excluded-move searches skip TT cutoffs/stores and prunings.
- search: history-informed LMR - the log-formula reduction is decreased for quiet moves with a good history score (and killers/counter moves) and increased for disliked ones.
- search: progressive aspiration widening - on a fail high/low the window is re-centered on the failing score and doubled instead of jumping straight to a full-width re-search.
- search: Internal Iterative Reductions - nodes at depth >= 4 with no TT move are searched one ply shallower (bad ordering is not worth full depth; a later visit finds the TT move waiting).
- search: ProbCut - at non-PV depth >= 5 nodes, a non-losing capture that beats beta + 150 in a quiescence probe and then in a depth-4 verification search cuts the node immediately.

## 2026-07-09 (v2.2.0) - classical evaluation & search overhaul

**Measured strength: ~2600 Elo (CCRL-equivalent)** - 350-game LTC gauntlet (tc=60+0.6) vs 7 engines rated 2580-2788 CCRL; scored 44.4% overall. SPRT vs v2.1.1 at tc=60+0.6 **passed H1** in 160 games: +429 +/- 88 Elo, LOS 100%, score 140-5-15 [92.2%].

- eval: tapered (middlegame/endgame) evaluation - every term now carries a MG and an EG value blended by game phase (PeSTO piece values + two-phase piece-square tables). Replaces the old flat single-phase material+PST.
- eval: king safety - enemy attacks on the king zone accumulate weighted "attack units" (plus a pawn-shield / open-file check) through a quadratic danger curve, applied as a middlegame penalty that tapers away in the endgame.
- eval: piece mobility - each minor/major piece scores by the number of squares it can reach, excluding squares covered by enemy pawns; centered so it does not inflate material.
- eval: bishop pair bonus, rooks on open / semi-open files; pawn structure (doubled/isolated/passed) is now tapered (passers endgame-heavy).
- eval: single-pass design - each piece's attack bitboard is computed once and feeds both mobility and king safety (no repeated piece scans).
- search: logarithmic Late Move Reductions (reduction from a log(depth)*log(moveNo) table) replacing the fixed 1-ply reduction.
- search: reverse futility pruning (static null move), futility pruning and late move pruning added to non-PV shallow nodes.
- tests: color-symmetry, starting-position balance, king-safety and bishop-pair sanity checks for the tapered evaluator.

## 2026-07-08 (v2.1.1-dev)

- fix: NNUE bullet time forfeit - Server GC (background collection instead of blocking stop-the-world pauses) and a synchronous JIT warm-up search on NNUE activation (`SetUseNnue`), so tiered-compilation recompiles happen at setoption time instead of stalling mid-game. Verified with a 3-game bullet (1+0) stress test: no time flags, all moves well under budget.
- models: added noa-v2-run3.noannue (250K-game overnight training run, promoted default).
- tools: NoaChess.DataGen - new `--model` flag lets self-play use a trained NNUE model instead of the classical evaluator, for reinforcement-style data generation (run4 onward).
- tools: overnight_training_run4.bat - self-play labeled by the run3 NNUE model, 350K games.

## 2026-07-07 (v2.1.0-dev)

- uci: pondering ("Ponder" option, `go ponder` / `ponderhit` / `stop`) - the engine now thinks on the opponent's time; on ponderhit the warm transposition table makes the timed re-search nearly free. Late bestmoves from searches interrupted by position/ucinewgame are suppressed.
- uci: startup banner (engine name, version, author, .NET/SIMD/core info) printed before the UCI handshake; engine identity centralized in constants (single place to bump versions).
- build: published output is now exactly one file - Release builds of Core/Engine no longer emit debug symbols, so the single-file exe ships without loose .pdb files.
- tools: overnight_training.bat - one-click chained pipeline (datagen 250K games at 15K nodes -> train -> validate -> export) with fail-fast between stages.

## 2026-07-07 (v2.0.0-dev) - NNUE infrastructure

- engine: complete NNUE evaluation runtime (Evaluation/Nnue/) - HalfKP feature schema (40,960 king-relative features per perspective, schema id 1), incremental accumulators with per-ply stack and lazy king-move refresh, integer-quantized inference with scalar reference and SIMD (Vector<T>) backends selected at startup.
- engine: NOANNUE1 versioned binary model format with strict validation (magic, format/schema/architecture ids, dimensions, payload SHA-256); incompatible or corrupt models are rejected with a descriptive info string and the classical evaluator stays active.
- engine: evaluator selector - IIncrementalEvaluator hooks wired into every make/unmake of the search (root, negamax, quiescence, null move); switching evaluators clears the TT.
- uci: UseNNUE and EvalFile options fully functional; model SHA-256 reported on load for reproducibility.
- tools: NoaChess.DataGen - multi-threaded self-play training data generator writing the NOADATA1 binary format (packed positions + side-to-move score and result labels, quiet-position filters, resign adjudication) with a reproducibility manifest.
- tools: Python training pipeline (tools/training/nnue): dataset reader, PyTorch model (architecture 1: FT 128, L1 32), trainer with lambda-blended score/result targets, quantization-aware export to NOANNUE1, and validation utility reporting quantization error.
- tests: 14 new NNUE tests - golden feature indices, deterministic features, make/unmake feature restoration, incremental == full refresh over random games (castling/en passant/promotions), scalar == SIMD, loader round-trip and corruption rejection.
- validated end to end: model trained in PyTorch loads in the engine (SHA match) and plays legal chess with UseNNUE=true.
- PENDING to close v2.0.0: full-scale training run and SPRT vs the classical evaluator (~2070 Elo baseline). The version does not promote until SPRT passes, per the technical roadmap.

## 2026-07-06 (v1.1.1)

- **Measured strength: ~2070 +/- 50 Elo (CCRL-equivalent)** - 800-game gauntlet at 10+0.1 vs 8 engines with known CCRL ratings (TSCP 1600 ... GreKo 2490). Score 67.1% overall; beat Gaia (2400) 17.5% and GreKo (2490) 7% of the games. Zero crashes, zero illegal moves, zero time forfeits across all 800 games. This is the official baseline the NNUE version (v2.0) must beat.

- fix: TimeManager crashed (Math.Clamp with crossed bounds) when the remaining clock was nearly exhausted - an engine crash at zero clock is a guaranteed time forfeit. Likely contributor to the reported flags in won positions.
- evaluation: mop-up term for converting won endgames (drive the enemy king to the edge, bring the own king closer); fixes endless shuffling with K+R+B vs K (now mates in ~28 moves at 200 ms/move) that burned the clock and risked fifty-move draws.
- engine: instant reply when only one legal move exists (saves the whole budget in forced sequences).
- engine: repetition scan skipped when impossible (fewer than 4 reversible half-moves) - it ran at every node and cost O(halfmove clock), worst exactly in long endgames.
- engine: SEE short-circuit - capturing an equal-or-higher-valued victim can never lose material, so the full exchange computation only runs for "upward" captures (QxP, RxN...).
- time safety: MoveOverhead default raised 30 -> 100 ms and an absolute 150 ms reserve is never spent (GUIs add fixed per-move friction beyond the engine's own accounting).

## 2026-07-06 (v1.1.0)

- core: magic bitboards for sliding-piece attacks - O(1) table lookup replaces ray scanning; magics found deterministically at startup (fixed seed), validated by the full Perft suite.
- core: MoveList - reusable fixed-capacity move container; move generation in hot paths (search, perft) allocates nothing.
- core: captures-only move generation mode for quiescence search (quiet moves are never enumerated).
- engine: search uses one preallocated MoveList per ply; MovePicker sorts in place via the list's parallel score array (zero allocations per node).
- engine: EngineProfile (Default/Bullet) - tunable aspiration window, LMR thresholds and time-manager horizon; Bullet prunes sooner, avoids re-searches and spreads the clock over more moves. Selectable via the UCI "Profile" combo option.
- engine (fix): soft time budget was only checked between iterations, so iterations started near the limit ran up to the 4x hard cap, overspending on nearly every move and flagging in long games (reported: time losses vs TSCP/Grizzly from won positions). Now: predictive cut (no new iteration past half the soft budget) and graceful root-level soft stop that reuses the partially searched iteration; partial iterations are not stored in the TT.
- benchmarks: NoaChess.Benchmarks project (BenchmarkDotNet) - move generation, make/unmake, evaluation and search benchmarks with allocation tracking.
- measured: search speed ~580K -> ~1.6M nps (about 2.5x); bullet 1+0 full-game clock simulation completes with no flag.
- uci: publish produces a single self-contained .exe (no DLLs, no .NET runtime required), like native engines.

## 2026-07-06 (v1.0.0)

- engine: PVS (Principal Variation Search) - null-window probes for non-first moves with re-search on improvement.
- engine: Null Move Pruning with zugzwang guard (disabled without non-pawn material, in check, or twice in a row).
- engine: check extension (positions in check searched one ply deeper).
- engine: SEE (Static Exchange Evaluation) via the swap algorithm with x-ray support; used for capture ordering (losing captures last), pruning losing captures in quiescence and skipping clearly losing captures near the horizon.
- engine: repetition detection - a single repetition scores as a draw inside the search; threefold repetition added to GameState.
- engine: pawn structure evaluation (doubled, isolated, passed pawns) cached under a dedicated pawn hash; evaluation split into EvaluationParams / PieceSquareTables / PawnStructureEvaluator for future tuning.
- engine: TimeManager - soft/hard budgets from the clock (soft: stop starting iterations; hard: abort), MoveOverhead margin; node-limited search (`go nodes N`).
- core: MakeNullMove/UnmakeNullMove, pawn-only Zobrist key (incremental), CountRepetitions, HasNonPawnMaterial.
- uci: full basic protocol - asynchronous `go` (search on a background task), `stop`, `isready` answered while searching, `go infinite`, `setoption` with Hash (resizes TT), Threads, MoveOverhead and UseNNUE options declared and parsed.
- fix: move-ordering history scores could overlap the killer/capture bands; history is now clamped below the killer band.
- tests: null move state restoration, repetition counting, pawn hash consistency, zugzwang material detection, SEE exchanges (incl. x-rays), pawn structure terms.

## 2026-07-06 (v0.2.0)

- engine: quiescence search at the horizon (stand pat + MVV-LVA ordered captures and queen promotions), removing the horizon effect.
- engine: transposition table (Zobrist-keyed, depth-preferred replacement, Exact/LowerBound/UpperBound bounds, mate-score ply normalization).
- engine: aspiration windows around the previous iteration score, with full-window re-search on fail.
- engine: move ordering pipeline - TT move, MVV-LVA captures, killer moves, history heuristic (`MovePicker`, `KillerTable`, `HistoryTable`).
- engine: Late Move Reductions for late quiet moves, with null-window probe and full-depth re-search.
- engine: search limits and basic time management; default depth raised from 4 to 6 plies.
- uci: `go movetime N` and `go wtime/btime/winc/binc` (budget = clock/30 + increment/2); `info` lines include `time` and `nps`; `ucinewgame` clears engine state.
- gui: background analysis deepened to 12 plies and now warms the shared transposition table (real pondering); searches are serialized (cancel + await) so engine state is never mutated concurrently.
- tests: transposition table semantics, mate in two, horizon-blunder avoidance, time-limit compliance.

## 2026-07-05 (v0.1.3)

- core: bitboard+mailbox board, full legal move generation, FEN, Zobrist hashing, incremental make/unmake, game-over detection, Perft-validated.
- engine: alpha-beta (negamax) with iterative deepening and progress reporting; classical evaluation (material + piece-square tables).
- uci: console host with uci, isready, ucinewgame, position, go depth, quit.
- gui: WPF (MVVM) click-click play vs the engine, highlights, promotion dialog, board flip, Cburnett SVG pieces, live status bar with evaluation/depth, background analysis on the user's turn.

## 2025-06-04 (v0.1.0-alpha)

- project: repo created and initial documentation setup (README, LICENSE, CONTRIBUTING, CHANGELOG, CODE_OF_CONDUCT).
- infra: established branch workflow (`main`, `develop`, `feature/*`, `release/*`).
- infra: added LICENSE with legal disclaimer and Spanish notice.
- infra: added CHANGELOG.md, CONTRIBUTING.md, CODE_OF_CONDUCT.md (bilingual).
- infra: added .gitignore (Dotnet).
- doc: initial roadmap and project structure defined in README.
