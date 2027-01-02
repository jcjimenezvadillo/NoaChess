# NNUE Training History

Generational self-play pipeline. Each generation's datagen uses the previously
promoted net as teacher; the training data accumulates across generations.

**Current state (v6.7.3, 2026-12-04).** The embedded net is `wide512s1` (see the section below). **State at v6.7.0 (2026-11-28).** The embedded net was `wide512e`. **State at v6.6.0 (2026-11-27).** The embedded net was `wide512c`. **State at v6.5.0 (2026-11-26).** The embedded net was `wide512nc`. **State at v6.4.0 (2026-11-25).** The embedded net was `wide512`. **State at v6.3.1 (2026-10-30).** The embedded net was still `fqgen14` (v6.3.0); v6.3.1 changes speed and start-up only. Since v6.3.0, five more nets and a cold anneal were measured against `fqgen14` at 100,000 fixed nodes and none passed. `fqgen15` (elite human games, 2.1M positions, plus engine-vs-engine games, 0.9M, instead of the bot's own) 250-273-765, -6.2 +/- 12.1 over 1,288 games (against `fqgen11` it read +12.4 +/- 9.8: each new distribution pays what the bot's own games paid, and they do not add); `fqgen16` (all four distributions together) 401-417-1109, -2.9 +/- 10.1; `fqgen17` (the exact `fqgen14` recipe plus a filter on rows whose WDL contradicts the score by more than 300 cp) 279-300-860, -5.1 +/- 11.4; `fqgen18` (the four batches of positions relabelled at 40,000 nodes by `fqgen14` itself) 378-392-1147, -2.5 +/- 9.8; `fqgen19` (4.96M fresh positions of the mined blind-spot groups, labelled at 40,000 nodes by `fqgen14`, weight 4x) 51-88-194, -38.8 +/- 24.1 over 333 games, the one clearly harmful set, left out of every later corpus; `fqcold1` (a cold 40-epoch cosine anneal from lr 1e-3, on exactly the corpus of `fqgen14`, 52 hours of training) 305-331-790, -6.3 +/- 12.0 over 1,426 games. The SPSA rounds 4 and 5 (40,000 nodes per move) read +4.9 +/- 5.6 and -1.4 +/- 9.0. Every SPRT closed at H0: the net of v6.3.0 and the constants of v6.2.1 stand, and the ceiling of this net family, this corpus and this hardware has been reached for now. As of v6.3.0 the state was: **Current state (v6.3.0, 2026-10-23).** The embedded net is `fqgen14` (v6.3.0, first entry below): a 14-epoch re-entry from `fqgen11` over its corpus plus `deep10`, 974,216 positions of the bot's own games relabelled at 40,000 nodes by `fqgen11` at weight 4x; +10.7 +/- 8.6 Elo, H1 over 2,559 fixed-node games against `fqgen11`. As of v6.2.1 (2026-10-22) the state was: **Current state (v6.2.1, 2026-10-22).** The embedded net is still `fqgen11` (v6.2.0): v6.2.1 changes search constants only. Three further nets were trained from `fqgen11` in the cycle and none beat it: `fqgen12` (`deep7` + `deep8`, 11.5M ordinary positions at 40,000 nodes, twice the dose) 629-630-1710, -0.1 +/- 8.1 Elo, H0 over 2,969 games; `fqgen13` (plus `deep9`, 2M positions at 200,000 nodes) 187-215-576, -9.9 +/- 13.9, H0 over 978 games; `soup3`, the average of the weights of `fqgen11`, `fqgen12` and `fqgen13`, 109-142-368, -18.5 +/- 17.4, H0 over 619 games. The label-depth lever of v6.2.0 is spent at this dose. As of v6.2.0 (2026-10-19) the state was: The embedded net is `fqgen11` (v6.2.0, first entry below): a 14-epoch re-entry from `fqgen9` (lr 1.371433e-4 down to 1e-5, lambda 0.735 -> 0.7, seed 14) over the corpus, the 27 shards of `datascale7` and `deep7`, a 40,000-node relabel of 5.75M ordinary positions of `datascale7` at weight 4x; +14.6 Elo, H1 over 1,546 fixed-node games against `fqgen9`. Before it, `fqgen9` (v6.1.0) was the re-entry of `fqgen7` over all of `datascale6` and three deep relabels, +12.4 Elo. Everything said below about the line up to v6.1.0 still holds. As of v6.0.0, the embedded net was `fqgen7` (v6.0.0, second entry below):
a 14-epoch re-entry from `fqblind` (lr 1.371433e-4 down to 1e-5, lambda 0.735 -> 0.7) over its corpus
with the 6,000-node blind-spot label files replaced by the same mined elite positions relabelled at
40,000 nodes by `fqblind` with the tablebases probed inside the search, at weight 4x; +15.9 Elo, H1
over 1,354 fixed-node games against `fqblind`. Before it, `fqblind` (v5.9.26) was a cold 60-epoch
cosine anneal from lr 1e-3 over fqco5912's corpus plus the blind-spot corpus, +8.0 Elo over
`fqco5912` (v5.9.20), which re-annealed fqco592's weights over 14 epochs of a real cosine on
fqco5911's corpus; fqco5911 (v5.9.17) was fqco592's recipe over a larger corpus, warm-started from
`fqco592.pt.partial`. v5.9.18 and v5.9.19, v5.9.21 to v5.9.25 and v5.9.27 (the joint SPSA retune of
45 search constants) changed search, time management and the trainer, not the net (see
CHANGELOG.md). On the blind-spot exam `fqgen7` is no closer to the independent judge than `fqblind`
on held-out positions, although its deeper labels were closer on paired ones, yet the control of 2026-10-10 shows they pay in play: +9.0 +/- 7.2, H1, over the same re-entry on the old labels (entry below). Architecture is HalfKAv2_hm with factorized features, 128-wide feature transformer,
coarse threat lane, quantization-aware training - unchanged since fq60/v4.7.0 (see the 2026-08-11
status entry further down). Last measured CCRL: **3417 +/- 50** (v6.2.0 with `fqgen11`, 64.2% over 240 games, 2026-10-19; **3448 +/- 54** v6.1.0 with `fqgen9`, 2026-10-15; **3461 +/- 55** v6.0.0 with `fqgen7`, 69.8% over 250 games, 2026-10-10; v5.9.27 with `fqblind` read 3420 +/- 50; gauntlet on field 2,
single-threaded, 64.6% over 240 games, 2026-10-07; v5.9.23 read 3368 +/- 46, v5.9.19 3364 +/- 40,
v5.9.2 3321 +/- 45); a net swap does not move it, only a new gauntlet would. 496 tests.

**Read this before training another generation the same way.** The investigation that explains
`fqco5911`'s small gain (CHANGELOG.md, 2026-09-23) found that the project's two largest NNUE wins -
gen9's +18 and fqcohuman3's +21.6 - were not data steps at all: both were the tail of a 60-epoch
cosine anneal (`lr0=1e-3, T_max=60`) on an unchanged 190-file corpus, split across crash-resumed
segments. `fqco592` and `fqco5911` are the only two nets ever trained as 7 epochs of tail polish at
the floor of that same finished schedule (`--lr 4.287769e-05`, evaluated: it is the reference
schedule at epoch 53 of 60, to nine figures) - and they are exactly the two that measured almost
nothing. The recipe `dump_args.py` reads off a champion checkpoint is a **resume stub**, not a
recipe: copying it forward again is the most expensive mistake available. The next generation needs
either a cold 60-epoch anneal or a real re-entry point in the schedule (not its last 12%), not
another `--epochs 7` run at this learning rate. [Both forms have since run and both paid: the
re-entry `fqco5912`, +34.3 over fqco592 (v5.9.20), and the cold 60-epoch `fqblind`, +8.0 over
fqco5912 (v5.9.26).] `--max-records 120000000` in `Train-Fqco5911.ps1` is
dead code on the streaming path (`train_streaming` returns before it is read) and should not be
copied forward as if it limited anything - every run described here consumed its entire corpus,
every epoch.

**Open issues found by the audit of 2026-10-04** (they waited for fqblind, which has since finished
and shipped in v5.9.26; they belong to the next generation):

- *Quantization with factorization.* Quantization-aware training rounded the real and the virtual
  (factorized) feature-transformer rows separately, while the exporter folds them and rounds the
  sum: 1.67-1.70 cp of eval on average, with 25.6% of the entries one LSB off. **Fixed in v6.7.21**
  (fold before fake-quantizing, for piece and threat rows; `verify_qat.py` covers both). A net
  re-exported from a run trained this way is a new net and needs its own SPRT.
- *Tablebase labels.* `NoaChess.DataGen --tb-path` relabelled the WDL of positions inside the tables
  but its search never probed them in-tree (it only ever filtered the root): the per-engine probe
  limit was never set. Fixed in v5.9.25, with a startup self-check. Every corpus generated with
  `--tb-path` before then - the blind-spot batch included - carries score labels from a search blind
  to the tables, and the corpora generated without `--tb-path` labelled their rows with six men or
  fewer without tables at all. A relabel into a new directory, with a DTZ and fifty-move guard, is
  due before the next anneal. The fix also changes what a new corpus contains: a search that finds a
  decisive tablebase result now scores it in the tablebase band (about 98,700), which the
  `|score| < 20000` row filter drops and the resign adjudication ends on, and a drawn tablebase
  subtree scores 0, which brings the draw adjudication forward. Expect fewer late-endgame rows than
  in the older corpora. **Since v6.7.21** a position the tables call won or lost is kept and
  labelled +-10000 whatever the search scored, and the resign adjudication needs six plies in favour
  of the same side.
- *Elite results decided on time* are taken as the game result; the next label-book pass should keep
  those positions with a neutral or omitted result.
- *WDL-versus-score row filtering* (dropping rows whose result contradicts a large score) has never
  been tried; it belongs to the next training cycle, measured with two cold anneals and an SPRT.

---

## wide512s1 ships as v6.7.3 (2026-12-04): a weight average of four fine-tunes of the fast wide net

**Averaging the weights of four nets that share one start.** The release is the net; the search is unchanged from v6.7.2 (CI node count 126530, 513 tests). `wide512s1` is the element-wise mean of the float weights of four checkpoints, all trained from `wide512e` (v6.7.0): `wide512e` itself; `wide512e2`, 3 epochs at lr 5e-5 on a cosine to 1e-5 over the corpus with every relabelled set; `wide512g`, 3 epochs at lr 1e-4 on a cosine to 1e-5 (lambda 0.735 -> 0.7, seed 43) over the corpus plus 6,000-node self-play positions labelled by `wide512e` (`datascale8`, weight 4); and `wide512g4`, the same recipe with a constant lambda of 0.55 (seed 46). None of the three fine-tunes beat `wide512e` alone at the clock (`wide512e2` -5.2 +/- 6.1, H0, over 3,787 games; `wide512g` +2.1 over 3,514 games and `wide512g4` -2.5 over 3,201 games, both stopped flat), but they sit in one basin (each is 2.0% to 2.9% of the weight norm away from the average) and the average is better than any of them. **At 30+0.3, one thread, against `wide512e` with the same executable and `EvalFile` on each arm: 474-383-2105 over 2,962 games, +10.7 +/- 6.7 Elo, LOS 99.9%, SPRT [0, 4] H1 at LLR 2.95.** Same architecture and speed. As before, the transformer neurons are re-ordered for the sparse L1 kernel before export (`tools/training/nnue/permute_ft.py`: 94.6 -> 82.9 nonzero pairs per evaluation; the embedded `wide512s1p` searches node for node like `wide512s1`, 1,861,428 nodes either way at depth 13 on eight positions). Also measured in the cycle, none shipped: more or less weight on the search score in the fine-tune (lambda 0.85 -6.8 over 1,535 games, 0.40 -16.5 +/- 9.8, H0), `wide512g2` (the self-play positions at weight 8) -16.8 +/- 9.9, H0, `deep512` (a second hidden layer) -11.0 +/- 8.2, H0, and the search options `TtChildVerify` -0.6 +/- 3.7 and `LmrAllowExtend` -3.2 +/- 5.2, both H0. The Mac bot runs v6.7.3 (five threads, Hash 1024).

## wide512e ships as v6.7.0 (2026-11-28): two full anneals of the fast wide net

The release is the net; the search is unchanged from v6.6.1 (CI node count 166090, 504 tests). `wide512e` is `wide512c` (v6.6.0) after two full anneals in a row, each 12 epochs on a cosine from lr 2.5e-4 down to 1e-5 (lambda 0.735 -> 0.7, quantization-aware): first `wide512d`, then `wide512e` from it, over 1.48 billion training rows (382 files) that now hold every position set relabelled by the 512 net's own search; its validation loss falls at almost every epoch to its best at the last one, 0.006194. The first anneal alone measured nothing at the clock (`wide512d` against `wide512c`: -1.2 +/- 5.5 over 5,285 games); the second one is the gain. Same architecture and the same speed. **At 30+0.3, one thread, against `wide512c` with the same executable and `EvalFile` on each arm: 319-229-1207 over 1,755 games, +17.8 +/- 9.1 Elo, LOS 100.0%, SPRT [0, 4] H1 at LLR 2.98.** As before, the transformer neurons are re-ordered for the sparse L1 kernel before export (`tools/training/nnue/permute_ft.py`; the embedded `wide512ep` searches node for node like `wide512e`). The Mac bot runs v6.7.0 (five threads, Hash 1024).

## wide512c ships as v6.6.0 (2026-11-27): more training on the fast wide net

The release is the net; the search is unchanged from v6.5.0 (CI node count 166090, 504 tests). `wide512c` is `wide512nc` (v6.5.0) retrained 3 epochs at a low learning rate (5e-5 on a cosine to 1e-5, lambda 0.735 -> 0.7, quantization-aware, seed 36) over the same 1.48 billion training rows plus the newest positions labelled by the 512 net's own search (382 files against 379); best epoch 3, validation 0.006232 (the float loss reads the same as `wide512nc`'s 0.006230, the quantized net's loss on 20,000 held-out records improves from 0.011934 to 0.011806). Same architecture and the same speed. **At 30+0.3, one thread, against `wide512nc` with the same executable and `EvalFile` on each arm: 733-628-3045 over 4,406 games, +8.3 +/- 5.7 Elo, LOS 99.8%, SPRT [0, 4] H1 at LLR 2.97.** As with v6.5.0, the transformer neurons are re-ordered for the sparse L1 kernel before export (`tools/training/nnue/permute_ft.py`; the embedded `wide512cp` searches node for node like `wide512c`). The Mac bot runs v6.6.0 (five threads, Hash 1024).

## wide512nc ships as v6.5.0 (2026-11-26): the coarse lane goes, the speed pays

The coarse lane came in with v5.9.0 (`fqcohuman`), when the transformer was 128 wide and the lane a small share of the evaluation. At 512 wide its rows, base and classification took about 28% of the search. The release is the net and node-identical speed; the search is unchanged from v6.4.0 (CI node count 166090, 504 tests). At 512 wide the coarse threat lane cost about 28% of the search time (measured at 200,000 fixed nodes: its rows ~17%, base and diff ~6%, classification ~5%), and no rewrite of its kernel made it cheaper. `wide512nc` is the 512-neuron net without it: `wide512b` (`wide512` retrained 4 epochs over a corpus that adds positions labelled by the 512 net's own search, 1.48 billion training rows, validation 0.006093) with the lane removed, then retrained 4 epochs over the same corpus (lr 1e-4 on a cosine, lambda 0.735 -> 0.7, quantization-aware, seed 37; best epoch 4, validation 0.006230). The lane bought some accuracy, but it cost more in speed: 1.45x the nodes per second on Windows and 1.36x on the Mac (i5-8500B), one thread. **At 30+0.3, one thread, against `wide512` (v6.4.0) with the same executable and `EvalFile` on each arm: 200-106-547 over 853 games, +38.4 +/- 13.9 Elo, LOS 100.0%, SPRT [0, 4] H1 at LLR 2.97.** `wide512b` itself, with the lane, read +19.3 +/- 13.6 at 100,000 nodes (H1, 957 games) but -11.2 +/- 10.7 at 30+0.3 over 1,320 games (stopped): the second round of training does not pay at the clock while the lane is there. Two node-identical speed changes ship with the net. (1) The transformer neurons are re-ordered so neurons that are active together share one int32 pair of the sparse L1 kernel, which walks only the nonzero pairs: 94.6 -> 81.9 nonzero pairs per evaluation (-13.4%); every weight keeps its value and only its column moves, so the net evaluates every position to the same integer (node counts identical) and the time per search drops 2.3% [-5.8, +1.4] (`tools/training/nnue/permute_ft.py`). (2) The transformer weights live in native 64-byte-aligned memory, in 2 MB pages where the OS grants them (Windows with the "Lock pages in memory" privilege, the same one the hash table uses; the startup line says "weights in large pages"): at 512 wide the table is 22 MB, about 5,600 pages of 4 KB against 12 of 2 MB. -5.2% time [-8.2, -2.2] at 150,000 fixed nodes, 0 node mismatches over 300 positions. Also node-identical: the accumulator-cache refresh runs in one pass over the accumulator, and the coarse lane (still loaded from any net that has one, through `EvalFile`) keeps one state per search level and its weights as int8 when they fit. The Mac bot runs v6.5.0 (five threads, Hash 1024).

## wide512 ships as v6.4.0 (2026-11-25): width pays at the longer clock

After `fqgen15` to `fqgen19` and the cold anneal had all read H0 against `fqgen14`, the 128-neuron transformer was the limit. The release is the net; the search is unchanged from v6.3.5 (CI node count 166090, 504 tests). `wide512` is `fqgen14` widened from 128 to 512 transformer neurons by a function-preserving copy (each new neuron a noisy copy of an old one with its outgoing weights at zero, so training starts from `fqgen14`'s exact evaluation) and retrained for 8 epochs over `fqgen14`'s corpus (lr 2.5e-4 on a cosine, lambda 0.735 -> 0.7, quantization-aware, seed 31; best epoch 7, validation 0.006147 against 0.006394 for `fqgen14`). Everything else in the architecture is as before (HalfKAv2_hm with factorized features, 22528 inputs, the coarse lane, L1 32, one output bucket); the file grows from 5.8 MB to 23.3 MB and loads through the same arch 1 path, which reads the width from the header. **At 100,000 fixed nodes with the v6.3.5 search: +42.0 +/- 22.1 Elo, 108-60-231 over 399 games, H1.** The wider net costs speed: 0.83x the nodes per second on Windows and 0.84x on the Mac (i5-8500B), one thread; in games at equal time it searched 15.06 plies on average against 15.79. At the clock, one thread, the same v6.3.5 executable on both sides with `EvalFile` on the new arm: at 10+0.1 the speed cost and the gain cancel, 257-276-764 over 1,297 games, -6.7 +/- 12.6 (stopped by hand); **at 30+0.3 the gain wins: 527-430-2138 over 3,095 games, +10.9 +/- 6.8 Elo, LOS 99.9%, SPRT [0, 4] H1 at LLR 2.96.** The bot plays with five threads and more time a move than the 30+0.3 test, the regime where the wider evaluation pays. Also in this version, the trainer: `train_nnue.py --teacher <checkpoint> --kd-weight <w>` distils a wider checkpoint into the net being trained (the win-rate target becomes (1 - w) of the search label plus w of the teacher's; validation stays on the labels alone). A 128-wide student of `wide512` (`kd1`, kd 0.5, 4 epochs from `fqgen14`) read -5.0 +/- 11.3 at 100,000 nodes (H0, 1,533 games): the narrow net does not absorb what the wide one learned. Reviving the dead L1 neurons of `fqgen14` (`revive1`) read -5.4 +/- 11.6 (H0). The Mac bot runs v6.4.0 (five threads, Hash 1024).

The search compresses an evaluation gain: the same `wide512` against `fqgen14` at 100,000 nodes read +85.7 +/- 33.6 (182 games) with the older v5.9.27 search and +42.0 +/- 22.1 with the v6.3.5 one. Labels from the wide net's own search were also produced for the bot-game, elite and engine-game position sets (40,000 nodes, not yet trained on).

## fqgen14 ships as v6.3.0 (2026-10-23): the distribution of the labelled positions is the lever

**The run.** Warm start from `fqgen11`, 14 epochs of the usual cosine (lr 1.371433e-4 to 1e-5, lambda 0.735 -> 0.7, batch 16384, reference loss with
pow-exp 2.5, `--val-split tail-dedup`, the loader process, QAT, seed 17). New against `fqgen11`'s corpus: `deep10`, 974,216 positions drawn from the
PGN records of both bots (the Mac log from 2026-08-07 and the Windows log, 8,127 games; from ply 8, side to move not in check, deduplicated by board),
relabelled at 40,000 nodes by `fqgen11` with the tablebases probed in the search, at weight 4x. About 1,606,260,215 rows per epoch; validation
0.006394 at the best epoch, 14. Exported 5,820,956 bytes, payload sha256 f0b22bac8a05....

**The result in context.** **565-486-1508 over 2,559 games, +10.7 +/- 8.6 Elo, LOS 99.3%, LLR +2.96, H1** against `fqgen11`. The same cycle's other nets, all
against `fqgen11`: `fqgen12` (`deep7` + `deep8`, 11.5M self-play positions at 40,000 nodes) -0.1 +/- 8.1; `fqgen13` (plus 2M positions at 200,000 nodes)
-9.9 +/- 13.9; `soup3`, the average of the weights of the three, -18.5 +/- 17.4. Volume and depth had stopped paying; a new distribution paid. At the clock (10+0.1, one thread, ponder off) v6.3.0 beat v6.2.1 by +10.4 +/- 8.4 Elo, 475-403-1529 over 2,407 games, LOS 99.2%, H1: the gain of the net reaches the clock at full size. Against v6.0.0 (`fqgen7` and its own search constants) at 10+0.1 the v6.3.0 executable read **188-143-543 over 874 games, +17.9 +/- 14.2 Elo, LOS 99.3%, H1** (elo0=0, elo1=20): the progress accumulated since v6.0.0 shows at the clock, whatever the gauntlet's band says (3461 for v6.0.0, 3422 for v6.3.0).

**What it leaves open.** `fqgen15` (in training at the time of writing) takes two other distributions, elite human games and engine-vs-engine games, without
the bot's own; if each pays, a net with all three is the obvious next step, with a fresh SPSA round on top.

---

## fqgen11 ships as v6.2.0 (2026-10-19): deep labels pay on ordinary positions

**The run.** Warm start from `fqgen9`, 14 epochs of the cosine of `fqgen7` and `fqgen9` (lr 1.371433e-4 to 1e-5, lambda 0.735 -> 0.7, batch
16384, reference loss with pow-exp 2.5, `--val-split tail-dedup`, the loader process, QAT, seed 14). New against `fqgen9`'s corpus: the 27
shards of `datascale7` (130M positions of 6,000-node self-play, `fqgen9` as teacher, tablebases probed in the search) and `deep7`: one
million positions drawn at random from each of six spread-out `datascale7` shards, relabelled at 40,000 nodes by `fqgen9`
(5,752,316 records after the filters), at weight 4x. About 1,574,318,731 rows per epoch; validation 0.006410 at the best epoch, 14.
Exported 5,820,956 bytes, payload sha256 4859659e0458....

**The control that makes it readable.** `fqgen10` is the same re-entry with `datascale7` and without `deep7`: 635-635-1768, 0.0 +/- 8.0,
H0 over 3,038 games. Its 130M new positions at 6,000 nodes added nothing to a net that already had 660M; the 5.75M at 40,000 nodes
are the whole of `fqgen11`'s gain: **354-289-903 over 1,546 games, +14.6 +/- 11.2 Elo, LOS 99.5%, LLR +2.97, H1** against `fqgen9`.
Its CCRL gauntlet read 3417 +/- 50 (64.2% over 240 games at 60+0.6, field 2, single-threaded, ponder off, quiet box), 31 below v6.1.0's 3448 +/- 54 and 44 below v6.0.0's 3461 +/- 55: inside the error bars each time, but the three readings fall while the fixed-node SPRTs rise (+12.4, +14.6); a clock match at 10+0.1 (one thread, ponder off, the same v6.2.0 executable with the v6.0.0 net `fqgen7` against the embedded `fqgen11`) read 876-789-2244, +7.5 +/- 7.2 Elo (LOS 98%) over 3,909 games, stopped before its bounds: positive, but about a quarter of the +27 that the two fixed-node SPRTs (+12.4, +14.6) add up to. Two measurements now say the same thing from two directions (the blind-spot rows at +9.0 in v6.0.0, ordinary positions here):
label depth is the lever, and volume at the shallow depth is not.

**What it leaves open.** The mined elite rows are exhausted; `deep7` took 5.75M of the 130M positions of `datascale7`. A further
relabel of more of them at 40,000 nodes by `fqgen11` (or at a still deeper node count) is the obvious next experiment, and the dose
is not yet known: `deep7` is 0.4% of the epoch.

---

## fqgen9 ships as v6.1.0 (2026-10-15): more data and more deep labels, on the champion

**The run.** Warm start from `fqgen7`, 14 epochs of the same cosine as `fqgen7` (lr 1.371433e-4 to 1e-5, lambda 0.735 -> 0.7, batch
16384, reference loss with pow-exp 2.5, `--val-split tail-dedup`, the loader process, QAT, seed 11). New against `fqgen7`'s corpus: the 26
shards of `datascale6/bulk` (130M positions of 6,000-node autoplay with `fqblind` as teacher and the tablebases probed in the search) and
three 40,000-node relabels by `fqgen7` of the rows the first deep batch had not taken (`deep2` 5,321,136 records, `deep3` 4,501,916,
`deep4` 6,104,561), at weight 4x with the first batch. About 1,428,957,531 rows per epoch; validation 0.006519 (epoch 12), 0.006523
(13) and 0.006512 (14, best). The last epoch was resumed from the epoch-13 state after a restart of the machine. Exported 5,820,956
bytes, payload sha256 b13d14a7c3d6...; against the 20,000-record label sample the net reads pearson 0.9432, RMS 117.7 cp.

**Result.** 436-366-1162 over 1,964 games, +12.4 +/- 9.8 Elo, LOS 99.3%, LLR +2.95, H1 against `fqgen7` (100,000 nodes, one thread,
8moves_v3). Its CCRL gauntlet read 3448 +/- 54 (67.9% over 240 games at 60+0.6, field 2, single-threaded, ponder off, quiet box), level with v6.0.0's 3461 +/- 55 inside the error bars: a gain of the size of the fixed-node SPRT (+12.4) is smaller than the gauntlet's band.

**The mined elite rows are exhausted.** Groups R, K, L and P are all labelled (R and the K, L and P rows in the three batches); B1 and
B2 were taken whole by the first. A next generation needs new positions, not another pass over these.

**The cold anneal did not pay (`fqgen8`).** A cold 60-epoch cosine (lr 1e-3 to 1e-5, lambda 1.0 to 0.7, seed 7) over the corpus, the first
deep batch and 5M positions of `datascale6` (the other 25 shards had no coarse companion files: the step of the chain that encodes them
reported success without writing them, found on 2026-10-12) read 126-162-360, -19.3 +/- 17.8, H0 over 648 games against `fqgen7`. The
lesson of the fqblind step (a cold anneal pays) held when the lineage had not been re-entered since; here the lineage had been, and the
re-entry gains it carries (+8 for fqgen7's deep labels, about +5 for the re-entry itself) were not rebuilt by one anneal on a
corpus 9% smaller than the one it was meant to have. The re-entry planned from it was cancelled unrun.

**A tail term in the loss, closed.** The win-rate mapping saturates beyond about 700 cp, so the net flattens (median |net| 637 for
judged positions below -1500 cp). Short fine-tunes from `fqgen7` with a smooth L1 in centipawns on labels past 600 cp, against a control
without it: median |net| 562 (control), 770 (weight 0.03), 842 (0.1), the +-300..500 cp band untouched; in play, from 520 held-out
positions of +-350..1200 cp judged by an independent engine, 1,040 games, weight 0.03 against the control 515-513-12, +0.7 +/- 21; weight
0.1 -15.6 +/- 16.4, H0 over 736 games on the standard book. The resolution beyond 750 cp is not what limits the engine at a fixed node
count; the option stays in the experiment trainer only.

---

## fqgen7 ships as v6.0.0 (2026-10-07): deeper labels pay in play, not on the exam

**The run.** Warm start from `fqblind`, 14 epochs of a cosine from lr 1.371433e-4 (the 60-epoch
schedule evaluated at epoch 46) to 1e-5, lambda 0.735 -> 0.7, batch 16384, reference loss with
pow-exp 2.5, `--val-split tail-dedup`, the loader process with three readers, QAT, the factorized
128-wide transformer with the coarse lane. Data: the `fqblind` corpus with its blind-spot label-book
files (the elite positions mined in six groups, labelled at 6,000 nodes by our search) replaced by the
same positions relabelled at 40,000 nodes by `fqblind` with the tablebases probed in the search,
sampled at 4x, the blind self-play files at 1.5x; about 1,245,881,765 rows drawn per epoch. It ran at
19-21 steps/s and finished on 2026-10-07 with the validation 0.006154 (epoch 12), 0.006158 (epoch 13) and
0.006150 (epoch 14, best); the split is a function of the corpus, so this is not comparable with `fqblind`'s 0.005989.
Exported 5,820,956 bytes, sha256 starting 7a70aeab80c2339f; bit-exact against the engine (42 cp on
the start position from the trainer's check and from `NoaChess.DataGen --nnueprobe`), accumulator
headroom with the coarse lane 98.5% of the int16 range in the worst lane. Two whole-machine disk
stalls (reads of one to four seconds on the SSD) slowed it for minutes each; neither changed a number.

**Measured at 100,000 fixed nodes against `fqblind`, the same 5.9.27 binary on both sides (only
`EvalFile` differing, `fqgen7` listed first, 8moves_v3, elo0=0 elo1=10, one thread):
+15.9 +/- 11.9 Elo, 313-251-790 (0.523) over 1,354 games, LOS 99.5%, LLR 2.95, H1**, no time losses,
no anomalies; ten games still running when the test stopped are not counted. As with every early H1
the point estimate leans high.

**The blind-spot exam, again.** The same 1,401 held-out points (scale k = 0.810), each net's static
evaluation against the independent judge at depth 20, mean absolute error in centipawns, and the signed
bias (negative = the net is compressed towards zero against the judge):

| Group | fqco5912 | fqblind | fqgen7 | bias fqblind | bias fqgen7 |
|-------|----------|---------|--------|--------------|-------------|
| B1, opposite-coloured bishops | 255 | 253 | 252 | -57 | -59 |
| B2, same-coloured bishops | 176 | 173 | 175 | -32 | -35 |
| R, rook endings with a passer | 371 | 369 | 369 | -71 | -75 |
| K, king attacks | 173 | 173 | 173 | -86 | -87 |
| L, large material gaps | 666 | 661 | 665 | -74 | -82 |
| P, pawn tension | 68 | 70 | 69 | -28 | -27 |

Nothing moved by more than a few centipawns, and the compression grew a little where the labels
were deepest. The rate of positions the net gets wrong outright stays at 0-3% for all three nets.

**A second re-entry does not repeat it (2026-10-08).** A second re-entry from fqgen7 itself (fqgen7b: the same recipe, corpus and weights, seed 5, 14 epochs, best epoch 13, validation 0.006142) did not pay: fqgen7b against fqgen7 at 100,000 fixed nodes scored 599-598-1756 (0.500) over 2,953 games, +0.1 +/- 8.0 Elo, LLR -2.95, H0. The gain of a re-entry is therefore a one-time step out of a finished cold anneal, not something repeated re-entries keep paying, and fqgen7 stays the embedded net.

**The control, 2026-10-10: the deeper labels do pay.** `fqctl` is the same 14-epoch re-entry from `fqblind` (lr 1.371433e-4 to 1e-5, lambda 0.735 -> 0.7, batch 16384, the same recipe and seed as `fqgen7`) on the `fqblind` corpus with the OLD 6,000-node blind-spot label files instead of the 40,000-node ones (best epoch 13, validation 0.005986 on the same split as `fqblind`'s 0.005989). At 100,000 fixed nodes on the 5.9.27 binary, one thread, 8moves_v3: `fqctl` against `fqblind` 1295-1205-3500 over 6,000 games, +5.2 +/- 5.7 Elo, LLR 0.25 (stopped at the 6,000-game cap, undecided); `fqgen7` against `fqctl` 854-756-2165 over 3,775 games, +9.0 +/- 7.2 Elo, LOS 99.3%, LLR 2.95, H1. So of `fqgen7`'s +15.9 over `fqblind`, about +5 is the re-entry itself (positive, not proven) and +9.0 (H1) is the deeper labels, and the two add up to the whole (5.2 + 9.0 = 14.2). The blind-spot exam under-measured them: the static evaluation on the six held-out groups did not move and play improved all the same. The inference drawn from the exam in the first version of this entry, that the gain might not belong to the labels, is withdrawn; the labels at 40,000 nodes with the tablebases in the search are the lever to push for the next net.

**Reading.**
- The deeper labels were closer to the judge on the paired positions they replaced (6,000 -> 40,000
  nodes: large material gaps 644 -> 515, rook endings 418 -> 355, opposite-coloured bishops 294 ->
  273, king attacks 87 -> 77), yet the trained net is not closer to it on positions it has not seen:
  the static evaluation does not generalise the deeper label from a few million examples in 4% of a
  1.2-billion-row corpus.
- The +15.9 splits, by the control below, into about +5 for the re-entry itself (what `fqco5912` shares with it: a warm re-entry at a real point
  of the schedule) and +9.0, H1, for the 40,000-node labels with the tablebases in the search. The exam did not see it; play did.
- Rook endings are still evaluated at about 0.7 of the judge's magnitude. If they are to move, the
  next net needs them from a source that sees the answer (the tablebases in the label, the game
  result) rather than more of our own shallow labels.

**The next generation (`fqgen8` -> `fqgen9`).** The plan of 2026-10-10 (a cold anneal `fqgen8`, then a re-entry with `deep2`) failed at its first step and was replaced by a re-entry of `fqgen7`; see the `fqgen9` entry above. Still open: the QAT rounding of the factorized rows and WDL-versus-score row filtering.

---

## fqblind ships as v5.9.26 (2026-10-05): the cold anneal pays, the blind-spot labels do not

The run is described in the next entry, written while it trained. It finished on 2026-10-05 after
about 62 h (all 60 epochs on the 282 files, the loader process from epoch 2 on: about 10.5 steps per
second before it, about 21 after). Best epoch 59 of 60, validation 0.005989 on the tail-dedup split
(1,204,331,372 training rows, 51,316,966 validation rows after 12,068,759 tail rows, 19.04%, were
dropped as training positions); that number is not comparable with the validation losses of any
earlier net, all read on the leaking tail cut. Exported 2026-10-05, 5,820,956 bytes, sha256 starting
cc65210c23bf26ec; verified bit-exact against the engine (44 cp on the start position on both sides).
Architecture and file size unchanged, so the swap costs nothing at the clock.

**Measured at 100,000 fixed nodes against fqco5912, the same 5.9.25 binary on both sides (only
`EvalFile` differing, fqblind listed first, 8moves_v3, elo0=0 elo1=10).** The first batch stopped at
its 6,000-game cap undecided: 1448-1321-3231, +7.4 +/- 6.0, LLR 2.54. A second batch of 353 games
(96-77-180) took the pooled count to **1544-1398-3411 over 6,353 games, +8.0 Elo, LLR 3.40, H1**.

**The blind-spot exam.** Held-out positions of the six groups, never in the training corpus, 300 per
group (299 for K and L); each net's static evaluation against an independent judge at depth 20. Mean
absolute error in centipawns:

| Group | fqco5912 | fqblind |
|-------|----------|---------|
| B1, opposite-coloured bishops with a passer | 255 | 253 |
| B2, same-coloured bishops | 176 | 173 |
| R, rook endings with a passer | 371 | 369 |
| K, king attacks | 173 | 173 |
| L, large material gaps | 666 | 661 |
| P, pawn tension | 68 | 70 |

The rook-ending evaluations are still compressed to about 0.64-0.71 of the judge's. Nothing here
moved by more than a few centipawns, so **the +8.0 comes from the long cold anneal, not from the
blind-spot labels**: they did not fix the static evaluation where they were aimed.

**Why, most likely.**
- The labels come from our own 6,000-node search, whose evaluation shares the blind spots the corpus
  was meant to correct: a shallow search does not label correctly what its own evaluation misjudges
  at that depth.
- The datagen search did not probe the tablebases in-tree (the `--tb-path` defect, fixed in
  v5.9.25), so the endings closest to the tables, the rook endings among them, were scored blind to
  them.
- The corpus is about 4% of the data (sampled at 1.5x), a small voice against 1.2 billion rows that
  carry the old judgment.

**Lessons.**
- The schedule is the lever, again: a cold 60-epoch anneal over the same data, plus 4%, beat a
  14-epoch re-entry anneal by +8.0. Both forms the "Read this before training" note asked for have now
  paid.
- Positions alone do not teach what their labels do not know. A blind-spot corpus is only as good as
  the search that scores it, and that search has to be deeper than the eval it corrects, or see the
  answer some other way (the tables, the game result).
- Measure the target, not only the Elo: the +8.0 alone would have credited the blind-spot corpus;
  the held-out exam against an independent judge says it did not do its job.

**The next generation.** Deeper labels from our own search with the tablebases probed in the search,
more weight for the blind-spot files, and more weight on the game result for them; the open issues at
the top of this file (QAT rounding of factorized rows, the tablebase relabel, results decided on time,
WDL-versus-score row filtering) belong to the same cycle. Shipping that net is one of the three
conditions for 6.0.0 (ROADMAP.md).

---

## fqblind in training, and the trainer rebuilt under it (2026-10-01 to 2026-10-04, v5.9.25)

**Not a shipped net.** v5.9.25 still embeds `fqco5912`. `fqblind` is the long anneal the fqco5912
result pointed to, and it is still training; it will be judged by its own SPRT when it ends. On the
evening of 2026-10-04 it was in epoch 46 of 60. [It finished on 2026-10-05 and shipped as v5.9.26,
+8.0 over fqco5912: entry above.]

**The run.** A cold start (no `--init-from`): 60 epochs of a cosine from lr 1e-3, lambda 1.0 to 0.7,
otherwise fqco5912's architecture and recipe (HalfKAv2_hm, 128/32/32, one output bucket, factorized,
coarse lane, QAT at QA 255, the reference-style loss with exponent 2.5, 240/145 constants, weight
decay 1e-05 and none on the transformer), seed 2, batch 16384. 282 files: datascale2, datascale4,
datascale5, selfplay-gen8, the elite WDL shards and the 19 files of the blind-spot corpus, sampled
at 1.5x their size with `--reweight`. Validation is the new `--val-split tail-dedup` (below), so its
validation losses are not comparable with those of earlier nets, which were read on the leaking tail
cut.

**The blind-spot corpus.** 48,270,285 positions aimed at what the review of the Windows test
(2026-09-27) found the net misjudging. Elite positions were mined in six groups - opposite-coloured
bishops with a passed pawn, same-coloured bishops, rook endings with a passed pawn, king attacks,
large material gaps and pawn tension - and given to `NoaChess.DataGen` both to label directly and as
starting points for self-play, one labelled file and one to three self-play files per group. Its
labels carry the `--tb-path` defect recorded under the open issues at the top of this file (the
search that scored them did not probe the tables in-tree).

**The trainer changes it runs on, shipped with v5.9.25** (`tools/training/nnue/train_nnue.py`,
`dataset.py`):
- **`--val-split tail-dedup`.** The tail cut, minus every tail row whose position is a training row
  of any file; the training rows are exactly the tail split's. A position is the pair of HalfKA
  feature sets the net reads, each taken as a set, so a mirrored board or a colour-flipped one
  counts as the same input (on datascale5, one shard's tail against three others: identical rows
  2.47%, identical feature sets 3.63% - hashing rows in order would have left a third of the leak).
  The fqco5911 entry below measured 5.48% of one shard's tail inside other files; on fqblind's 282
  files 12,068,759 of 63,385,725 validation tail rows (19.04%; 18.66% without the blind-spot corpus)
  are positions the training rows contain, and the trainer keeps the checkpoint with the best
  validation loss, so the leak steered that choice toward memorisation. A position-hash split
  (`--val-split hash`) was built first and kept only for comparison: it splits every game across
  both sides, so 99.99% of its validation rows have training rows from their own game, and its
  validation pass reads the whole corpus. The masks are cached next to the feature shards. The
  default stays `tail`.
- **Exact resume at an epoch boundary.** Every epoch writes `<out>.state`: weights, optimizer,
  scheduler, lambda ramp, best validation so far and every RNG the loop draws from. `--resume-state`
  restores all of it and continues at the next epoch, where `--init-from` only approximated it with
  a fresh optimizer (fqco5912's resume, and the crash-resumed segments of the 60-epoch anneals
  above). The other arguments must be the run's own; `--data` may gain files at the boundary, and
  dropping or shortening one is refused where it would leak trained rows into validation
  (`--accept-val-leak` overrides). `--stop-after-epoch N`, or creating `<out>.stop` in a running
  job, ends it cleanly at the next epoch boundary (exit code 3); a fresh run refuses to start over
  an unfinished one in the same `--out`.
- **Memory-mapped coarse caches.** `np.load` ignores `mmap_mode` for an `.npz` and read every member
  whole: about 52 GB of RAM for the coarse caches. Each member is now mapped where it sits in the
  archive, and the page cache keeps what fits.
- **The loader in its own process** (`--loader-process`, plus `--loader-workers` reader threads).
  The GPU sat idle about half the time waiting for a single-threaded buffer build; the same
  `stream_batches` now runs in a child process, off the trainer's GIL, with byte-identical batches
  in the same order and the same RNG a resume saves. fqblind was stopped at the end of its first
  epoch through `<out>.stop` and resumed with it through `--resume-state`, the first real use of the
  exact resume: about 10.5 steps per second before, about 21 after.

**DataGen.** `NoaChess.DataGen --tb-path` now probes the tables inside the search, with a startup
self-check (K+N+N against K must score 0; it scored +361 before). What that means for the corpora
already on disk, and for the next one, is under the open issues at the top of this file.

---

## fqco5912 ships as v5.9.20 (2026-09-24): the schedule experiment, a real anneal

The experiment the "Read this before training another generation" note above asked for. One axis
moved against fqco5911: the learning-rate schedule. Same warm start (`fqco592.pt.partial`), same
corpus (263 files, 1,219,446,812 records), same hyperparameters (batch 16384, lambda 0.735 to 0.7,
reference-style loss, factorized, coarse lane, QAT at QA 255) - but a fresh 14-epoch cosine from lr
1.371433e-4 (the original 60-epoch schedule evaluated at epoch 46) down to `eta_min` 1e-5, in place
of 7 epochs at the floor (4.287769e-05).

The run was terminated from outside at epoch 11 of 14 (no Python traceback in its log; epoch 10 saved,
validation 0.005560) and resumed from the epoch-10 checkpoint at the learning rate the cosine had
reached there (3.3935e-05), 4 epochs left, lambda 0.710 to 0.7. That is the documented continuation
recipe: it reproduces the remaining schedule closely but not exactly, since the optimizer state
restarts. Final checkpoint validation 0.005540 (fqco592: 0.005860 at its own selection; the
validation split leaks a little, see the fqco5911 entry, so the loss reads optimistic and the SPRT is
the judge). Exported 2026-09-24 19:27, 5,820,956 bytes, sha256 starting 7a326447140c10e0 (fqco5911:
cfd9e654...); embedded and `EvalFile` loads verified identical in play. Architecture and file size
unchanged, so the swap costs nothing at the clock.

**Measured at 100,000 fixed nodes against fqco592, the same 5.9.19 binary on both sides (fqco5912
listed first, 8moves_v3, elo0=0 elo1=10 alpha=beta=0.05): 119-72-286 [0.549] over 477 games, +34.3
+/- 19.7 Elo, LOS 100%, LLR 2.95, H1.** It closed early, so the point estimate is likely inflated by
the stopping rule; fqco5911, a data step of the same recipe on 1.35x the corpus, read +7.8 +/- 6.0
over 5,401 games. **Mechanism finding:** the reading supports the hypothesis of the 2026-09-23
investigation - the learning-rate schedule, not the data volume, was the lever behind the project's
large NNUE gains, and a real wider anneal on the same data pays several times what the data step
did. Still to come: a longer measurement against fqco5911 and a gauntlet. A cold 60-epoch anneal
remains the other untested form of the same idea.

---

## fqco5911 ships as v5.9.17 (2026-09-23): a data step, measured small and real

fqco592's exact recipe (7 epochs, batch 16384, lr 4.287769e-05, lambda 0.735 to 0.7, the reference
loss with exponent 2.5, 240/145 input and output constants, weight decay 1e-05, 128/32/32 widths, one
output bucket, factorized, coarse lane, QAT at QA 255, seed 1, 5% validation), warm-started from
`fqco592.pt.partial`, on a larger corpus: datascale2 (600,006,650) + datascale4 (298,082,565) +
datascale5 (297,839,853, 6,000 nodes, root diversity on, teacher fqco592, completed 2026-09-22) +
selfplay-gen8 (6,823,196) + the 17 elite WDL shards (16,694,548, teacher fqco592) - 263 files,
1,219,446,812 records, against fqco592's 904,912,411 (a 1.3475x, 0.43 doublings). Best epoch 6 of 7,
val 0.005543. Export report against its own teacher labels: pearson 0.9470, slope 0.817, RMS 114.0
cp, sign agreement 90.2% - the slope and RMS are unremarkable on this architecture (fqcohuman3 reads
0.811 on the same file) and explain none of the result below. Export verified bit-exact against the
engine's own probe (`--nnueprobe`, value 57 both sides). Architecture and file size unchanged
(5,820,956 bytes), so a net swap changes no node counts and costs nothing at the clock.

**Measured at 100,000 fixed nodes against fqco592: +7.8 +/- 6.0 Elo, LOS 99.4%, LLR 2.96, H1 over
5,401 games** (1,199-1,078-3,124, draw ratio 57.8%; the point estimate held inside [+4.1, +8.0] from
game 800 onward, so the run was topped up past the SPRT bounds for precision rather than stopped
early). At the project's own data-scale curve (+82 Elo per doubling at 4.3M-20M, +26 at 20M-324M,
NNUE_HISTORY.md, 2026-08-01/09), 0.43 doublings measured here gives about **+11.6 Elo per doubling**
at this corpus size - the expected shape of diminishing returns, not a broken step. See CHANGELOG.md,
2026-09-23, for the full investigation into why this generation's gain is small and what it costs to
recover more: in short, the schedule collapsed from 60 epochs to 7 while the corpus grew, and that
axis - not data volume - is where the missing Elo most likely is.

Two defects found and fixed while investigating this run, not yet acted on beyond documenting them:
the validation split is a per-file tail cut, and 5.48% of one shard's tail is found verbatim inside
1.64% of the training corpus (a real, small leak in every validation number on record); and no
training log exists for this run (`Lanzar-Train-Fqco5911.bat` redirects nothing), so its epoch-by-
epoch loss curve is lost. `NNUE_HISTORY.md` previously called datascale2 "924M, human-seeded, the
fixed base" (2026-09-17 entry below); the shard headers give 600,006,650 records in 121 files - the
924M figure was wrong and is left uncorrected below as originally published, per this file's own
convention for stale historical numbers.

---

## fqco592 ships as v5.9.10 (2026-09-17): the same recipe on the datascale4 corpus

One axis moved: the data. Everything else is fqcohuman3's, pulled from the champion checkpoint with
`dump_args.py` on 2026-09-16 rather than typed from memory - 7 epochs, batch 16384, lr 4.287769e-05,
lambda 0.735 at the start and 0.7 at the end, the reference loss with exponent 2.5 and the 240/145
input and output constants, weight decay 1e-05 (none on the transformer), 128/32/32 widths, one
output bucket, factorized, coarse lane, no fine threats, QAT at QA 255, 120M records per epoch,
chunk 8192, 64 buffered chunks, 4 prefetch workers, seed 1, 5% validation. Warm-started from
`fqcohuman3.pt.partial` the way fqcohuman3 started from fqcohuman2's.

Data: datascale2 (924M, human-seeded, the fixed base) + datascale4 + selfplay-gen8. datascale4 is
the corpus the previous champion generated: 298,082,565 positions at 6,000 nodes, teacher v5.9.2
with fqcohuman3, four arms (bulk 43.3% from random openings, mid 35.2% from a human middlegame book,
open 20.1% from a human opening book, hard 1.4% from the bot's own judged losses - the hard arm's
book was small and came up short of its 2% target), 62 shards, audited before training with the same
check that caught datascale3 labelled by the classical evaluator: every arm's manifest names
fqcohuman3 as the evaluator. W/D/L 28.5/42.7/28.8.

Measured against fqcohuman3 in the same v5.9.8 binary through `EvalFile`, 60+1 with ponder:
13-13-81, 0.500 over 107 games, stopped by decision. Not a verdict either way. The net ships because
the wheel's rule is that a corpus is labelled by the best net available when it starts, and
datascale5 started on this one. The v5.9.10 binary embeds it (resource hash c633...48a7 matches the
exported file).

> **Note on the CCRL numbers below.** On 2026-09-09 the project measured, rather than assumed, the
> rating of its own CCRL reference field (a 1,680-game round-robin) and found it had been
> systematically mislabeled: every gauntlet performance published before that date (fq60's 3271,
> fq594's 3317, fqmix's 3342, fqwd0's 3242, and so on) was solved against ratings that read roughly
> 30-34 points too high, uniformly, so no promotion decision changes but the absolute figures are
> not directly comparable to anything from v5.9.0 onward. Those older figures are left as originally
> published below rather than restated; the first numbers on the corrected scale are fqcohuman's
> 3276 (v5.9.0/v5.9.1) and 3321 (v5.9.2). See CHANGELOG.md, 2026-09-09.

---

## The complete fqcohuman ships as v5.9.2 (2026-09-11): +21.6 Elo over the epoch-14 net

The two stages that died young (below) are finished: 39 + 14 + 7 = 60 epochs, trained under new
loader guards on a machine that reads memory back wrong (see below). Validation loss over the final
seven epochs: 0.005825, 0.005820, 0.005814, 0.005826, 0.005816, **0.005804**, 0.005804 - the shipped
checkpoint is epoch 6 of this stage, the best of the whole series (the epoch-14 net that shipped in
v5.9.0 was 0.005860). Against that shipped net, at fixed nodes: **+21.6 +/- 14.6 Elo, LOS 99.8%,
LLR 2.98, H1 over 983 games**. Export verified bit-exact against the engine's own probe. Bench
7,793,209 nodes at depth 12. Gauntlet, single-threaded, field 2, measured labels: **52.1% over 240
games, 3321 +/- 45 CCRL**, against v5.9.0/v5.9.1's 3276, v5.8.7's 3286 and v5.8.6's 3296 on the same
measured labels. Internally this final checkpoint is referred to as `fqcohuman3`; it was the embedded
net until `fqco592` replaced it in v5.9.10 (see "Current state" above).

**The training loader now survives a machine that reads memory back wrong.** Four training runs died
in two days with three different faces: an impossible permutation index, two CUDA device-side
asserts from an index kernel, and a coarse-feature chunk whose offsets were not monotonic in memory
although they are on disk. The fourth was reproduced outside the trainer - the same chunk order
replayed on the CPU, one thread, no GPU, returned coarse ids up to 4,216 from a chunk whose values
are all below 144 on disk, and the same chunk read back correctly a moment later - and then confirmed
by a plain memory-pattern test in a third process. That points at hardware (the box carries eight
non-ECC modules from two different kits); a memory test is the next step and it stops the corpus
generation, so it is the user's call. Two guards keep a run alive and record the evidence instead of
dying: a chunk that cannot be read is logged with its file and row range and skipped, and every batch
is range-checked on the host before the GPU sees it, a failing batch written to disk whole and
skipped.

## fqcohuman ships as v5.9.0 (2026-09-10): +11.5 Elo, an interrupted training run

**+11.5 +/- 9.2 Elo, LOS 99.3%, LLR 2.97, H1 over 2,627 fixed-node games against fqhuman**, the net
shipping since v5.4.0, draw ratio 52.3%. Same HalfKA schema, same 128-wide transformer, same
factorized and quantization-aware recipe as every net since fq60, trained further on the same corpus
with the coarse threat lane and the human opening arms together for the first time (the recipe
`fqcoarse` announced below, on the fqhuman corpus). A net swap changes no node counts, so the
fixed-node verdict carries to the clock as is.

**It survived two crashes to get here.** The original run died at epoch 39 of 60 when the machine
rebooted, and the trainer had no way to continue one; `--init-from` (a warm start from a checkpoint)
was added for exactly that. The continuation then died at epoch 17 of 21 on a real defect in the
streaming loader, which sized its shuffle permutation from a row counter instead of from the array it
was about to index; fixed to warn instead of abort. The net that shipped is the checkpoint from
epoch 14 of that continuation, 53 of the 60 planned epochs, validation loss 0.005860 - the best of
the series at the time. The remaining seven epochs trained afterward and shipped as the complete
fqcohuman / `fqcohuman3` in v5.9.2, above.

Bench 8,193,088 nodes at depth 12. 443 tests. Gauntlet (shared with v5.9.1, identical search and
net): single-threaded, field 2, measured labels: **46.2% over 240 games, 3276 +/- 44 CCRL**, against
v5.8.7's 3286 and v5.8.6's 3296.

---

## fqcoarse (2026-09-05): the coarse threat features win their attribution

The champion recipe with the 144-bucket coarse threat lane (12 attacker classes by 12 victim
classes, multiplicity counted, one histogram per evaluation), trained on the fq594 corpus so the
only variable is the features. **+17.7 Elo [+4.7, +30.7], LLR +2.90, H1 over 1,339 games at
100,000 fixed nodes** against fq594, and **neutral at the clock: +2.6 [-14.8, +20.0] over 406 games**
at 60+1 with four threads. The second number is the one that matters historically: the fine threat
features scored +60.4 at fixed nodes and died at the clock at -14.9 because they ran at 0.48x, while
this lane runs at 0.73x and its content is delivered intact. The incremental lane pays for itself.

The net is NOT promoted: fq594 is not the reigning champion, and the comparison that decides is
against fqhuman. `fqcohuman` (this recipe plus the human corpus segments, the two proven axes
together for the first time) is training; every one of the champion's 190 shards already has its
coarse companion, so no data generation was needed.

## The headroom guard that cried wolf (2026-09-02)

After 40 hours of training, `fqhuman` failed the exporter's accumulator headroom check by three units: worst int16 lane 32,770 against the 32,767 limit. The first instinct - tighten the clipping, or worse, retrain - would have been wrong both ways, because **the guard's bound was loose, not the net's weights large**. It summed the MAX_ACTIVE largest row magnitudes over the whole feature table, freely mixing combinations the schema cannot produce. Two exact properties tighten it:

1. A feature index is `bucket * 704 + plane * 64 + square`, and one accumulator belongs to one perspective whose king square fixes ONE bucket - rows from different king buckets never share an accumulator.
2. Inside a bucket the layout is plane-major over 64 squares, and a square holds at most one piece, so at most one plane can be active per square.

| bound | fqhuman | verdict |
|---|---|---|
| global tail (the old guard) | 32,770 | false positive |
| per king bucket | 31,052 | passes |
| per bucket and per square (now) | 30,995 | passes |
| measured over 4,000,000 real positions | 12,948 | 39.5% of int16 |

The control that justifies trusting the change: re-exporting the shipping champion under the new guard produces a **byte-identical** file, so the fix touches only the check, never the payload. The lesson generalizes the negative-control rule: **a guard that aborts is also a measurement, and its bound must be interrogated for reachability before it is obeyed.** Asked against the corpus, this one overstated reality by 2.4x. The limit itself was never raised - a silent int16 accumulator overflow does not error, it just plays worse, which is exactly why the guard exists.

## fqhuman: the human segments finally measured (v5.4.0, 2026-09-02)

**+18.7 [+5.3, +32.0], LLR +2.96, H1 over 1,360 fixed-node games against
fq594.** The champion recipe verbatim; the single variable is the corpus,
extended ~594M -> ~924M by adding the human game segments from datascale2
(opening plies 12-20 and middlegames 20-40, open.0010 excluded). This
closes the provenance-bug debt: the human datagen had silently never run,
so every earlier belief about human seeding was untested. The honest
confounder, recorded as ever: volume also rose, like every corpus decision
in the series. Fourth consecutive net promotion by the same protocol
(fqwd0 +11.1, fqmix +19.6, fq594 +29.7, fqhuman +18.7), all same-arch
fixed-node SPRTs whose verdicts carry to the clock by construction. It
shipped as v5.4.0; the SMP investigation and transposition-table fixes
from the same release are search-side, not NNUE, and are documented in
CHANGELOG.md.

## 2026-08-31 - the coarse-threat pipeline closes end to end; fqhuman in flight

Two training-side builds between releases, neither an Elo claim yet.

**The coarse-threat lane (gate 2b) is complete and parity-proven at every
joint.** The probe had already said the 144-bucket aggregate encoding
carries as much signal as the fine set (+4.14% of validation loss vs
3.96%) at 1/400th the dimensionality; what was missing was everything
between the probe and a playing engine. Now built: a C# shard encoder
(7 s per 5M-position shard, 3000/3000 record parity against the probe's
own enumeration - the fine set's target filters, the blocked-pawn
relation, multiplicity kept), 191 CSR companions (16 GB - the companion
format IS the CSR cache, the same trick that saved the fine cache from
1.24 TB), a trainer lane mirroring the threat transformer (same
accumulator, same QAT grid, smoke-trained green), the export block
(payload flag 1<<2, 144 x ft_out int16 appended last), the engine loader
and an evaluation-time lane that sums the relation rows into LOCAL copies
of the accumulators - per evaluation, never per node, which is exactly
the cost mechanism that killed the fine set at the clock. The chain ends
with exact integer parity: verify_export and the engine agree to the
centipawn on both contract positions. The real net trains as soon as the
GPU frees; its fixed-node SPRT against the champion decides whether the
banked +60.4 of threat content finally converts.

**fqhuman is training**: the champion recipe verbatim on the full ~924M
corpus - the 594M fq594 saw plus the human opening and middlegame
segments the corpus program just finished. It answers the oldest open
question of the campaign (does human-position seeding pay?), never
actually measured because of the gen7-era provenance bug. SPRT against
fq594 on export.

## 2026-08-30 - fq594 ships as v5.3.0: volume, measured alone, wins

**+29.7 Elo [+12.2, +47.3], LLR +3.13, H1 over 763 fixed-node games against
fqmix**, with the trend rising at the close (the last 160 games near 59%).
The recipe is fqmix verbatim - factorized + QAT, no transformer weight decay,
the refit reference-style loss (240/145), lambda 1.0 to 0.7, 60 epochs, seed 1 -
on the corpus extended from 324M to ~594M positions: the 70 inherited shards
plus 54 new random-opening bulk shards of identical provenance (gen7 teacher,
6,000-node labels, engine 5.0.2.1). One variable moved. Volume had never been
measured alone at this scale - the -108.6 that once seemed to close the data
axis had moved three variables at once - and it turns out to be worth the
second-largest net gain of the project after factorization. Training took ~54
wall-clock hours sharing the GPU with datagen; validate/export/verify all
green, engine-side parity exact on both contract FENs (54 / -137 cp).

Held out on purpose: the corpus program's human segments (openings done,
middlegames still generating at the time). They are the NEXT arm - mix at
comparable volume, one variable again - and close a historical debt: the
human-seeding hypothesis from the gen7 era was never actually tested (the
provenance bug: every manifest said random).

The gauntlet moves to a stronger field (mean 3337) and anchors **3317 +-44
CCRL (47.3% over 240)** - a series break by design, with four bridge anchors
shared with the old field running 3334-3451 per-opponent. Both bots run it,
hash-verified, previous binaries kept as rollbacks.

## 2026-08-29 - fqmix ships as v5.2.0: the axes add

**+19.6 Elo [+6.4, +32.9], LLR +3.20, H1 over 1,295 fixed-node games against
fqwd0**, the shipping champion, with a rising trend (the last 300 games at
58%). The three arms measured one at a time on the fq60 recipe - fqwd0 +11.1,
fqloss2 +11.9, fqlam +5.3 unconcluded - stack rather than overlap; over fq60
that is roughly +30 in a week, all of it training-side. The gauntlet anchors
**3342 +-86 CCRL (81.7% over 240 games)**, with the honest caveat that the
12-engine field is saturating: 55% against its strongest member at 3281, six
opponents at 90% or better. The absolute series needs a stronger field from
here on; the SPRT remains the instrument for deltas. Both bots run it,
hash-verified, previous binaries kept as rollbacks.

Same day, the psqt verdict (entry below) and the launch of **fq594**: the fqmix
recipe verbatim on the 70 inherited shards plus the 54 new bulk shards - ~594M
positions, teacher net and 6,000-node label depth held fixed so volume is the
only moving axis, epochs held at 60 by series convention (which knowingly mixes
volume with training compute, as the told-vs-fq60 row did). The corpus program's human
segments (openings and middlegames, still generating) stay out of this run,
and the interrupted open.0010 shard is excluded outright. About 27 hours; SPRT against fqmix.

## 2026-08-28 - the loss axis runs at last, and wins

**fqloss2: +11.9 Elo [+2.6, +21.2], LLR +3.08, H1 over 2,832 fixed-node games
against fq60.** The exact fq60 recipe with only the loss changed: symmetric
win-probability loss, separate scales for net and label, exponent 2.5 - and the
constants REFIT to this corpus by logistic regression on its own (score, result)
pairs: offset 240, scale 145. The raw constants had already measured **-41.8 H0**
(their offsets assume another centipawn scale), so the axis needed two runs to
speak: **the scale was the poison, not the loss.** Every net published before
this week had trained on raw MSE over a single-segment sigmoid; the loss
implemented on 2026-08-11 finally trained, and won.

That makes two H1 arms of the same size against fq60 - fqwd0 +11.1 (shipping in
v5.1.0) and fqloss2 +11.9 - plus the lambda schedule at +5.3 unconcluded.
Whether they ADD is the only question left. `fqmix` (all three axes on the fq60
recipe) takes the GPU the moment the psqt net trains out, and its SPRT runs
against **fqwd0, the shipping champion**, because that is the question v5.2.0
has to answer. If the stack disappoints, the diagnosis is overlap and fqloss2
runs against fqwd0 alone.

**And the psqt two-headed net measured the same day: H0.** fqpsqt (the fqwd0
recipe plus a 1-bucket psqt head trained with MSE at lambda 0.85) against
fqwd0 at fixed nodes: **-6.4 [-18.3, +5.5], LLR -3.10 over 1,691 games**,
steady between -3 and -10 from game 400 on. The lane itself is proven correct -
trainer, export, verify_export and the engine agree to the centipawn on the
real net (sha a85696e8) - so this is content that does not buy Elo, not a bug.
What the verdict does not cover: the head trained on the MSE loss that fqloss2
beat that same morning, and with 1 bucket against the reference's 8. The one
cheap retry left is a psqt head ON the fqmix recipe, one arm against fqmix,
and only if fqmix wins; the complexity machinery the head was meant to unlock
waits behind that same door.

One number corrected from the v5.1.0 entries: the corpus in flight is a
**270M-position extension** of the existing 324M (to ~594M total), generated at
the same 6,000-node label depth and with the same teacher net as the original
corpus, by the current engine's search. Holding the teacher fixed is the point:
volume is then the only axis that moves, and volume is the axis every
measurement this month has named as the binding one.

## 2026-08-27 - fqwd0 ships as v5.1.0

The no-ft-weight-decay arm measured +11.1 [+2.3, +19.9] H1 over fq60 in 3,224 fixed-node games
and anchors at 3242 +-25 CCRL on the single-thread gauntlet. Raw reference loss lost -41.8 H0
(scale mismatch; refit 240/145 trains as fqloss2); the lambda schedule ended +5.3 in 6,000
unconcluded and waits to stack. The corpus extension and the psqt net are next.

## 2026-08-26 - the capacity axis closes at the clock, and two of this file's own claims fall

**Width 512 at the clock: -27.0, H0.** At fixed nodes it had won +38.4; at 180+2
it pays all of that back in speed, and more. With the 256 at -31.9 the capacity
axis is CLOSED, this time with converged, valid arms at both widths.

**And the disk audit that preceded the verdict corrected this file twice.** The
2026-08-24 doubt about the 256 ("its -31.9 comes from a log that ends at epoch
5") was itself false: the tail of a queue log belongs to the LAST arm the queue
ran, and that epoch-5 tail was the 512's - the 256's own run converged and its
number stands. And the clean output-bucket pair this file kept calling pending
had in fact run on 2026-08-16: **-49.7 H0**, both arms arch 3 at 60 epochs, one
variable. The contradiction with v4.2.0's +20.1 resolves the unhappy way. Both
"top candidates" named two entries below are dead, and the rule that came out of
it: **every "this was never measured" claim gets verified ON DISK before it
reorders a queue.**

## 2026-08-25/26 - in flight (superseded by the entries above)

The three training arms the crashed 11-08 queue never reached are running in
series on the fq60 recipe, one variable each: fqloss (the reference loss
instead of the raw MSE every published net trained with), fqlam (lambda
scheduled 1.0 to 0.7) and fqwd0 (no ft weight decay). Fixed-nodes SPRTs
follow each export; same architecture means the verdict transfers to the
clock unchanged. The psqt two-headed net is built end to end (engine lane,
trainer head, exact virtual-row folding, parity tests) and trains on top of
whichever recipe wins; verify_export must learn the psqt block first.

---

## Status 2026-08-24: threats CLOSED, width OPEN, and speed finally calibrated

> **Superseded 2026-08-26** (entry above): the width question closed at the
> clock, and the doubt this entry casts on the 256 measurement was itself wrong.

Two verdicts and one constant. The constant is worth more than both verdicts.

### Threats lose at the clock and do not ship

    723 games at 180+2 (131W 162L 430D, 59.5% draws)
    Elo   -14.9   95% [-30.1, +0.1]
    LLR   -3.371  against [-2.94, +2.94]   H0 ACCEPTED

    trend in blocks of 100:
      -17.4  -8.7  -18.5  -14.8  -9.7  -10.4  -12.9

Stable across all seven blocks, no drift. Both arms in the same binary, with the
engine already 15.9% faster that same day. **They evaluate better - that much
was proved with +47.8 at fixed nodes - but they cost so much speed that the
complete package loses.**

### Width 512 wins, and its burial was not valid

    637 games at fixed nodes (226W 156L 255D)
    Elo   +38.4   95% [+18.7, +58.3]
    LLR   +3.338   H1 ACCEPTED

The previous verdict was -30.3, and width had been declared dead on it for
weeks. **That arm was cut at EPOCH 5 OF 60** to save 13.5 hours. Comparing a
truncated arm against a converged one measures the truncation.

**And the 256 has not been measured properly either:** its -31.9 comes from a
log that ends at epoch 5, exactly the same way. The apparent contradiction - 256
losing 32 while 512 wins 38 - disappears the moment the log is read.

> **Correction 2026-08-26: the paragraph above about the 256 was FALSE.** The
> epoch-5 tail in that log belonged to the 512 arm; the 256's own run converged
> and its -31.9 stands.

### THE CONSTANT: ~65 Elo per doubling of speed

Crossing the two threat verdicts gives something this project never had:

    at fixed nodes   +47.8      (evaluation only)
    at the clock     -14.9      (evaluation + speed)
    NPS ratio         0.510x
    ------------------------------------------------
    speed costs  47.8 + 14.9 = 62.7 Elo
    log2(0.510) = -0.971
    =>  ~64.6 Elo PER DOUBLING, at 180+2

Until today this was estimated with a borrowed constant, and the break-even came
out anywhere between 0.58x and 0.70x depending on who wrote it. **Use 65.**

It also reorders the capacity question: no longer "wider?" but **"CHEAP
capacity?"**. The 512 runs at 0.655x against a threshold of 0.664x - right on
the edge, which is why its clock SPRT could not be replaced by arithmetic. The
two candidates that move to the front are the **converged 256** (less gain,
considerably faster) and **output buckets**, which add capacity at no
per-evaluation cost because only one bucket is evaluated per call.

> **Superseded 2026-08-26:** the 512 clock SPRT ran and lost (-27.0), and the
> disk audit found the clean bucket pair had already run on 2026-08-16 and lost
> -49.7 H0. Both candidates are dead; the axis that stayed open was training,
> and it paid (+11.9, top entry).

---

## Status 2026-08-23 (night): the three ENGINE levers for threats, measured and closed

Threats are worth +47.8 Elo at fixed nodes and the only thing blocking them is
that they do not fit in the clock. All three engine-side levers were attacked
and none opens the door on its own:

    perspective-free delta   +15.9%   DONE, 0.446x -> 0.510x of fq60's NPS
    lazy rows                NULL     they are hot in cache
    finny table              ~1%      only saves rows
    pruning relations        NO       signal proportional to cost

### 1. The delta never depended on perspective, and ran twice

Which piece attacks which is a fact of the BOARD. Perspective does not change
the fact, only the NUMBER it is indexed with. The delta took perspective as a
parameter, so per node it repeated identical geometry - magic lookups and target
loops - to produce two copies of the same fact, and the O(n*n) diff also ran
twice.

                       before  after
    AffectedAttackers     3      2
    CollectPairs/From     4      2
    diff                  2      1

**+15.87% [+12.0%, +15.3%]**, paired, 4 alternated pairs, 208/238 positions,
sign test p = 0.00000, with BYTE-IDENTICAL nodes (1,109,671 exactly).

What had to be checked first: the pair-to-index map is INJECTIVE, and `Map` and
`symmetric` depend only on TYPES, so "this relation gets recorded" does not
depend on perspective. The only thing that does is which direction survives in
the symmetric relations, and the final indexing resolves that.

The target masks are what save the design: the pair lists carry BOTH directions
of the symmetric relations and the diff is quadratic, so a 1.4x length would
have cancelled half the gain. With the masks they come out 1.043x longer and the
diff drops 45.1%.

### 2. Deferring rows until materialisation: NULL

With a threat net the accumulator was eager, while a HalfKA one defers and only
applies 54%. The per-level difference was recorded and applied at
materialisation:

    delta rows      8.00 -> 5.28 per node   (-34%)
    copies          eager -> 36.9%
    clock           +2.37%, sign test p = 0.139  ->  NULL

**Removing a third of the row work moved the clock zero.** The random-row
microbenchmark prices them at 109 ns and 12-20% of the clock; in real search
they are almost always hot in cache because sibling nodes touch similar
relations. Third time in this project that an isolated cost exaggerates the
bottleneck.

And it found a real bug the 376 tests did NOT see: `PushNull` does not call
`CompleteThreatDelta`, so a null level inherited a sibling's STALE diff. With
the eager code it was harmless; with the lazy code it was silent corruption.
The identical-nodes checker caught it, not the suite.

### 3. Pruning relations: there is nothing to prune

Command **`threatbands`**, which crosses mean per-row weight with how often each
relation type appears:

    target      % of signal   relations/pos
    Pawn           63.4%         36.32
    Knight         16.1%          9.76
    Rook           11.1%          7.62
    Bishop          8.1%          4.78
    Queen           1.0%          0.86

Proportional in every type. The weaker half of the 84 bands is 5.8% of the
signal and 9.7% of the relations: a swap, not a jump.

### Where that leaves it

The remaining cost is COMPUTE - generating the lists and diffing them - and **it
cannot be deferred**, because the diff needs the board from BEFORE, which
disappears when the move is made. It is paid at every node whether or not anyone
evaluates that node.

There is no model left to build: the question is empirical and a clock SPRT of
the threat net against fq60 answers it, both arms in the same accelerated
binary.

Instruments left in the engine: **`threatfinny`** (how much a threat accumulator
cache would save) and **`threatbands`**.

---

## Status 2026-08-23: threats BEAT the playing net, and cannot ship

**+47.8 Elo [+21.6, +74.5] at fixed nodes, 345 games, LLR +4.29, H1 accepted.**
It is the first thing to beat `fq60` since August 10. The first block of 100
games already read +45.4, so it is not end-of-run drift.

    training      60/60 epochs, 125.5 h, epoch 60 was the BEST (val 0.005856)
    exported      --arch 4 explicit, verified: arch 4, 21.3 MB
    baseline      noa-fq60 (hash 7f18eade), which is the net EMBEDDED in the
                  executable the bots play

**Mind the baseline**: the bat that existed compared against `noa-fqc60`, which
is a different net. Checked by loading all three candidates and reading the hash
the engine reports. Against the wrong net the result would have meant nothing.

### Why it does not ship: it costs two thirds of the speed

    NPS with fq60        ~746,000
    NPS with amthreat    ~245,000     -> 0.33x
    depth at 3+2         19.1 against 17.5   -> 1.6 plies of handicap

At the clock that is +48 of evaluation against around -55 of speed. That is not
a draw a release can be cut from: it is a better net that does not fit in the
time it has.

**Where the time goes, measured with the search profiler:**

    ThreatDelta.CollectFrom        16.4%
    CompleteThreatDelta            19.9%
    NnueAccumulator.Refresh        10.5%
    ThreatDelta.AddPawn             3.8%
                                   -----
    threat machinery               ~50% of search time

That is the inherent cost of tracking ~37 features per position with a delta,
not something a micro-optimisation removes. **The route to shipping it is
redesigning the refresh, not tuning what exists.**

### Two attempts to speed it up, both measured, one reverted

**Preallocated buffers instead of `stackalloc`.** The profile put
`Buffer.ZeroMemoryInternal` at **96.6%** of the time: `MaxActiveFeatures` went
from 128 to 512 while fixing an overflow that killed games, and that number
sizes three `stackalloc`s that C# ZEROES, in a method that runs per node.
Removed, the zeroing fell to 1.62%.

**And the timed A/B says it was worth ~3%, not 96%.** Same binary before and
after, same net, alternated passes: 241,788 against 249,692 nps, with 10%
dispersion inside each arm. The arithmetic agrees: 2 KB of memset is ~50 ns,
times 805,073 nodes is 40 ms out of 3,200, or 1.25%. **A sampling profile says
WHERE to look; only a stopwatch says HOW MUCH it is worth.** The change stays
because it is node-identical and cleaner, not for its Elo.

**Ordered merge instead of the O(n*n) sweep: REVERTED for measuring worse.**

    original linear sweep        19.87% self
    merge + IntroSort            21.61%  (5.47% just sorting)
    merge + insertion            22.51%

The lists have ~37 entries and **83% of features survive the move**, so
`Contains` exits early almost always while ordering pays for every element. The
original comment said a linear sweep beats any structure, and it was right.

## Status 2026-08-23: architecture 5 was measured and LOSES

Head rebuilt in the reference style - pairwise transformer read, squared
activation beside the clipped one, second hidden layer that the output reads
past, and a linear bridge. Two 3-epoch arms, identical except `--dual`, at fixed
nodes:

    575 games   -32.8 Elo [-56.5, -9.3]   LLR -6.01   H0 accepted

Both nets verified: `noa-a5dual` is arch 5 and `noa-a5ctrl` arch 2.

**The most likely cause is design, not implementation: the pairwise read HALVES
the L1 input**, from 256 to 128, leaving 64 values per perspective. The
reference can afford it because its transformer is 1024-wide and pairing leaves
512. We copied the technique without the width that carries it.

**What the parity tests could not see.** They came out exact - engine against
numpy, and QAT float against integer below 1 cp - and the architecture is still
bad. **They verify that both sides compute THE SAME THING, not that the thing
they compute is GOOD.**

The experiment that would separate the causes, if this is ever retaken: arch 5
WITHOUT the pairing. If that wins, the culprit is pairing at this width and the
right move is widening first.

---

## Status 2026-08-11: the playing net is `fq60`, and it measures 3271 +-40 CCRL

**+128 over v4.5.0's 3143**, and the first jump in the project that lands
cleanly outside its neighbouring version's error bar. It did not come from
architecture or from more generations: it came from **fixing the trainer**.

| change | measured |
|---|---|
| feature factorization | **+195.4 +-57.5** SPRT, H1 in 102 games; **+128** in the field |
| quantization-aware training | **+23.5 +-15.5** on top of the previous |

**The defect was measured before it was fixed:** **85.6%** of the feature
transformer quantised to exactly zero, 2,221 of 22,528 features were dead, and
attributing the error stage by stage gave **38.77 cp from the transformer
against 4.9 from the head** on a mean absolute evaluation of 231 cp. The engine
was playing 16.6% away from the net that had been trained. After factorizing:
zeros 85.6% -> 21.3%, error 38.79 -> 17.63 cp, and dead features fall to
**exactly 1,024** - the structurally impossible ones (pawns on ranks 1 and 8) -
so no legal feature is ignored at all.

**Own-SPRT to field conversion: +195.4 became +128.** Record that before
promising anything from an SPRT against yourself.

### The axes, re-measured 2026-08-14: it is the DATA, not the teacher

| axis | measured | how |
|---|---|---|
| more DATA (20M to 324M) | **+104.6** [+68.8, +142.8] | `told` vs `fq60`, H1 in 171 games |
| more DATA at equal compute | **+182** +-16.6 | scale calibration, LOS 100% |
| better LABELS at 20M | **+21.2** [+6.8, +35.7] | teacher test, 1,295 games |
| better LABELS at 324M | **+10.7** [-3.4, +24.9] | `fqc60` vs `fq60`, 1,100 games, unconcluded |
| more CAPACITY (width 256) | **-30.3** [-52.4, -8.5] | `fqw256`, H0 in 494 games |

**The bottleneck is POSITIONS, and the teacher matters little.** The two label
rows are the same question at two corpus scales: **+21.2 with 20M positions per
arm became +10.7 at the real 324M**. That is this campaign's expensive lesson,
and it is written out separately because it repeats: **an effect measured on a
small corpus does not predict the same effect on the full corpus**. The 59 h of
datagen that regenerated the 324,299,195 positions with `fq60` as teacher bought
a slightly better baseline, not a jump.

Two caveats on the first row, which is the one that governs:

- `told` (20M) and `fq60` (324M) both trained **60 epochs**, so the 324M net
  also received 16x more gradient steps. The +104.6 **mixes more unique
  positions with more training compute** and this measurement does not separate
  them.
- The **+182** from the calibration is not a pure volume measure: it compared
  20M at 6,000 nodes against 4.3M at 28,000 - volume against depth at equal
  compute. The only clean volume measure is the row above.

Per corpus doubling that gives **+82 Elo at the bottom** (4.3M to 20M) and
**+26 up here** (20M to 324M). It decays fast, and it is two points: they do not
support extrapolating the next doubling.

### Audit of the negatives: which of these burials hold

Written 2026-08-14 after nearly burying the threat features with two design
defects inside the test. The rule that was missing, now applied to everything
declared dead:

**Before accepting a negative, four questions must be answered.** 1) Did every
arm converge? 2) Is the configuration in the regime where the thing is known to
work? 3) Is there a **positive control** - an arm that measures something
already measured as a gain? 4) What difference remains against the reference?
If any is missing, the verdict is "no verdict", not "does not work".

Running the list through those four questions:

| buried conclusion | status after the audit |
|---|---|
| "the data axis is closed" | **WAS FALSE**. Never measured. Measured 2026-08-14: **+104.6** |
| `fqw512`, width 512, loser | **INVALID**: cut at **epoch 5 of 60** to save 13.5 h. Exactly the truncated arm question 1 forbids |
| `fqw256`, width 256, -30.3 | **IN DOUBT**: 494 games, converged, but measured on the POOR input. If input and capacity are coupled, this measures the coupling, not the width |
| `ds1b8`, buckets, -15.2 | already known invalid: mixes buckets with arch 1 vs arch 3 quantisation |
| "self-play is exhausted" | already known false: measured with the broken trainer |
| King safety phase B | **VALID**: three independent measurements, classical eval, no scale dependency |

Five of six burials do not survive the audit. The pattern is not that the ideas
were bad: it is that **the bar for saying "no" sat far below the bar for saying
"yes"**, and that biases an entire campaign toward abandoning things that
worked.

### The epochs axis, MEASURED: +6.4 and unconcluded

`fqc120` (same corpus, same recipe, 120 epochs instead of 60) against `fq60`:

    2,920 games at 10+0.1   score 0.5092
    +6.4 Elo  95% [-2.1, +14.9]   LLR +0.756 of +-2.94, 26% of the way to H1

**It does not conclude.** The honest reading is "small positive, below what
3,000 games resolve". Not enough to ship - the interval touches zero - but it
does not close the axis either: doubling the epochs is worth **something**, on
the order of +6.

**Cost: 19 h of training plus 14 h of SPRT for a number that does not
conclude.** That is the figure that matters for planning: 33 machine-hours for
an effect the available budget cannot resolve.

#### My prediction failed, and for trusting validation

I predicted **flat**, in writing and before the result, based on `fqc120`
finishing with validation **0.10% WORSE** than `fqc60` (0.005860 against
0.005854), and on it running +0.42% worse at the two comparable annealing
fractions.

Both nets trained the same corpus with the same validation split, so it was the
cleanest possible comparison between validations. **And it still pointed at the
wrong sign.**

Third time in the same week that a cheap proxy gave the wrong sign:

| proxy | said | measured |
|---|---|---|
| teacher at 20M | +21.2 | +10.7 at 324M |
| threat probe v1 | -5.43% | +3.96% with its defects fixed |
| fqc120 validation | -0.10% (worse) | **+6.4 Elo (better)** |

**Validation loss orients; it does not decide.** It was written as a warning in
this very file before I ignored it in a prediction of my own.

### The net is under-trained, not saturated

`fqc60`'s validation curve was still falling **5.59% over its last ten epochs**
and only flattened at 60 because the learning-rate cosine bottomed out at
1.07e-05. Its training loss (0.005545) remains **below** validation (0.005866)
with the gap closing, which is the opposite of overfitting. In flight:
`fqc120`, the same recipe with the cosine stretched to 120 epochs
(`T_max=args.epochs`, checked before launching), about 19 h.

### Two conclusions of this file are OVERTURNED

**1. "Do not re-propose network capacity" stands, but for a different reason.**
It was written when width 512 measured -76/-93 with the broken trainer. I
reopened the axis on 2026-08-11 arguing that measurement was tainted, because
widening worsens exactly the defect factorization fixed: the same signal spread
over more neurons gives smaller weights, and small weights are what quantisation
erases. **The argument was reasonable and it was wrong**: with factorization and
QAT in place, width 256 still loses 30 Elo. The axis is now closed with valid
evidence.

**2. "Self-play is exhausted" was FALSE, but only half-resolved.** Five flat
generations produced that conclusion, measured with the trainer that quantised
85.6% of the transformer to zero: a generation could come out flat because the
net could not exploit better labels, not because there were none. Repeated with
the trainer fixed, the new teacher wins, but **+10.7 at real scale, not the +22
the 20M test promised**. The correct conclusion is not "the teacher matters":
it is that **changing teacher over the same positions buys little, and adding
positions buys much**.

### What comes next, reordered 2026-08-14

The order is set by cost per Elo, not by how interesting the idea is:

1. **`fqc120`**, 120 epochs on the new corpus. Attacks the half of the +104.6
   that is compute, requires generating nothing and touches no engine code, and
   costs 19 h. IN FLIGHT.
2. **More corpus.** About 60 h per doubling, on the order of +26 expected from
   the current slope, and it pays to measure first how much of the +104.6 was
   compute.
3. **Threat features**: the reference adds to HalfKA an entire 60,720-dimension
   set with 128 active that encodes which piece attacks which, and we have none
   of it. Still the structural attack, but it is weeks of C# and two cheaper
   axes sit ahead. The probe that decides whether it is worth it is already
   written and verified (`probe_threats.py`).

**Of the old queue only `fqb1`/`fqb8` survives** (output buckets with their int8
control - a bucketed net only exports as arch 3, which is int8 with QA=127, so
measuring it against arch 1 `fq60` would move two variables). It survives
because it resolves a real contradiction (+20.1 at LOS 99.8% in v4.2.0 against
-15.2 in `ds1b8`), not to tune a number. **`fqwd0`, `fqloss` and `fqlam` are
dropped**: they are hyperparameter search, they live in the +-10-20 band, and at
10+0.1 resolving **+10 Elo takes ~8,700 games (45 h)** and **+5 Elo takes
~35,000 (181 h)**. Nothing gets tested whose expected effect is smaller than
the measuring instrument.

> **Overturned 2026-08-25 to 28: all three "dropped" arms ran after all, and the
> only H1s of the month came from them.** fqwd0 measured +11.1 H1 and shipped as
> v5.1.0; the reference loss, refit to this corpus, measured +11.9 H1 (raw
> constants -41.8); the lambda schedule +5.3 unconcluded, kept to stack. The
> instrument argument was right about the cost - each verdict took 2,800-6,000
> fixed-node games - and wrong about the value. And `fqb1`/`fqb8` resolved the
> other way before ever running as a pair: the disk audit found the clean
> bucket comparison had already run on 2026-08-16, **-49.7 H0**.

---

## Earlier history (generations gen2-gen9, up to v4.5.0)

> Everything below describes the generational era and **ends at gen9 / v4.5.0**.
> It is kept because it documents how the project got here and what was
> discarded along the way, but the current figures are the ones above. Where a
> conclusion of this section has been overturned, a note cites the measurement
> that overturned it.

**Key finding of that era:** the dominant lever looked like datagen label depth
(`--nodes`), not the generational loop itself. gen2-gen4 all used 14000-node
labels and made small steps (+2 to +6 Elo); gen5 raised labels to 20000 nodes and
jumped +34. **Superseded on 2026-08-01:** at equal total search work, 20M
positions at 6,000 nodes beat 4.3M at 28,000 by **+182.2 +/-16.6, LOS 100%**. The
network was starved of DATA and label depth was never the binding constraint.

Internal SPRTs run at TC 10+0.1. Note that vs-classical comparisons at that fast
TC are speed-sensitive (the NNUE eval is ~66% the speed of classical), so the
absolute CCRL placement of a net comes from `gauntlet_nnue.bat` (vs the 12-engine
CCRL field), not from the internal SPRT. Classical baseline (2.8.4-equivalent,
NNUE off) ~ 3020-3035 CCRL.

**NEWEST AT THE TOP.** The table used to run in ascending order, and what gets
consulted is always the latest net, never the first.

**And from `fact60` on, the axis stops being generational.** The gen2-gen9 rows
differ by WHO labelled the data and at how many nodes; the rows below differ by
HOW THE NET IS TRAINED on data that does not change. That is why the node column
freezes at 6000 and a "what changes" column appears.

| Net | Engine | What changes | Measured step | CCRL (gauntlet) |
|---|---|---|---|---|
| **NNUE-1.1 `fq60`** | v4.6.2, v4.7.0 | factorization **+ quantization-aware training** | **+23.5 +-15.5 vs fact60**, H1 | **3271 +-40** (600 games, 75.7%) |
| **NNUE-1.0 `fact60`** | v4.6.2 (never shipped alone) | **feature factorization**: 704 virtual (piece, square) features folded EXACTLY into their 32 copies at export | **+195.4 +-57.5 vs ds1e60**, LOS 100%, H1 in 102 games | - (fq60 measured it) |
| `ds1e60` | v4.4.0-v4.5.0 base | 60 epochs on the full 324M corpus | the campaign's comparison base | - |
| **NNUE-0.9 `gen9`** | v4.3.1, v4.4.0, v4.5.0 | same corpus as gen8, only epochs 6 &rarr; 60 | **+18 vs gen7** (1178 games, H1, LLR 2.97) | **~3114** (v4.4.0, 600 games) |
| - `gen8` | - | 6000 nodes, first at-scale corpus | **NOT promoted** (H0 at 198 games; real-game blunders TRIPLED) | gauntlet started and abandoned |
| NNUE-0.7 `gen7` | v3.2.0, v4.3.1 | 28000 nodes | +3.7 +-10.2 vs gen5 (parity, no formal H1) | **~3080 +-40** |
| NNUE-0.6 `gen6` | - | 24000 nodes | **NOT promoted** (fell to 0.494 by 800 games) | - |
| NNUE-0.5 `gen5` | v3.1.x | 20000 nodes | +34.0 +-14.4 vs gen4, LOS 100% | **~3050 +-40** |
| NNUE-0.4 `gen4` | - | 14000 nodes | +3.5 +-9.9 vs gen3 | - |
| NNUE-0.3 `gen3` | - | 14000 nodes | +6.2 +-11.3 vs classical | - |
| NNUE-0.2 `gen2` | v3.0.0 | 14000 nodes | +1.9 vs classical, H1 | - |

**What the table teaches at a glance:** seven generations of self-play took the
net from ~3050 to ~3114, that is **+64 in seven steps**. The next two changes
touched no data at all and were worth **+157** (3114 to 3271). The problem was
never where the games came from.

**Nets discarded along the way** (same corpus, same hyperparameters, one axis
different): `ds1w512` width 512 **-76 / -93**, `ds1b8` 8 buckets **-15.2** (NOT
a clean comparison, see the note at the end), `ds2` **-108.6** (moved three
variables at once), `fqw256` width 256 **-30.3, H0** with factorization and QAT
already in place.

**v4.5.0 changes no net, but it changes what serving one costs.** gen9 is still
the shipped network; the runtime around it got about 10% faster, and roughly a
third of that is NNUE-side. The accumulator stack was **eager** - it copied both
perspectives and did the feature math on every `MakeMove` whether or not the
position was ever evaluated - and now records the update and materialises it on
demand from the nearest computed ancestor (+3.6%, node-identical). Anyone
re-reading the speed notes above should treat "the NNUE eval is ~66% the speed of
classical" as the pre-4.5.0 figure; the gap is narrower now and was never
re-measured, because with NNUE shipped in every build the comparison stopped
mattering.

**gen5 CCRL calibration (2026-07-28):** field gauntlet vs the 12 CCRL engines
(2862-3281, 20 games each, 240 total) at TC 60+0.6, single-threaded. **51.0%
overall; ML performance rating ~ 3050 CCRL** against a field averaging 3043.
gen5 beats every opponent <=3010 (Colossus 2862: 92.5%, Bit-Genie 3010: 57.5%)
and loses to >=3120 (Winter 3120: 37.5%, Patricia 3281: 17.5%), crossover ~3050.
This is the first CCRL number for the NNUE line. Note it lands only ~+15 over the
classical estimate (~3035), NOT the +42 the internal SPRT chain suggested - the
expected shrink of self-play gains against a diverse external field. It is the
FLOOR: Lazy SMP (v3.1.0, measured +253 Elo Threads=30 vs Threads=1 at 20+0.2, LOS 100%; CCRL field gauntlet pending); cold-start fix (v3.1.1, no Elo change)
and deeper-node generations (gen7+ at 28000+ nodes) add on top. This 3050 is
single-threaded.

**gen6 (2026-07-28):** 24000 nodes. SPRT vs gen5 (TC 10+0.1) drifted below 0.5
at 800 games and was stopped. Not promoted; gen5 remains the active teacher.
The gen6 dataset is included in the gen7 combined training set.

**gen7 (2026-07-29, v3.2.0):** 28000 nodes, embedded and promoted as a
**marginal** generation - the vs-gen5 SPRT is parity (76.2% LOS), not a formal
H1. Its own gauntlet (240 games, 60+0.6, single-thread, field 2862-3281)
placed it at **57.9%, ~3080 +/-40 CCRL**, up from gen5's 51.0%/~3050 but inside
combined gauntlet noise. The honest read at the time: the human-opening
seeding this generation shipped with did not itself buy strength over gen5 -
the value was the data pipeline and pinning the NNUE-over-classical delta at
+28.5 (the old cascade-sum ~+46 had over-counted, since self-play Elo is not
additive). **Correction (2026-07-31):** the human-opening seeding never
actually ran - every manifest on disk says `"openingPlies": "8-9 random
legal"`, the `-Book` argument was never passed. The +28.5 and ~3080 figures
stand; what is void is the provenance claim and the "pure self-play is
exhausted" conclusion drawn from it, since gen7 was trained on random
openings after all. See [README](README.md) for the full correction.

Notes:
- gen2's SPRT log was later removed in a cleanup; its +1.9 (H1) is on record from
  the run, not a file.
- gen5's +34 is the deeper-labels payoff (14000->20000 nodes). Its absolute CCRL
  placement (~3050) comes from the field gauntlet; the internal-vs-classical step
  is skipped for gen5 because the gauntlet is the more direct placement.

**gen8 (2026-08-05): trained, measured, NOT PROMOTED.** The data-scale campaign's
first net: 331M positions (314,564,250 train / 16,555,978 val from 70 files) at
6000-node labels, ft=128, one output bucket, **6 epochs**. Three independent
measurements all said no:

1. **SPRT vs gen7** at 60+1, `Threads=1`, ponder off: stopped at **H0** after 198
   games (59W 95D 41L, 53.8%). No evidence of the +50 Elo the bounds asked for.
2. **Real games on the bot**, same binary, only the net swapped: the avoidable
   material-loss rate **tripled**, 0.23 to 0.72 per 100 moves (p~0.017), and the
   score fell from 80.5% to 75.8% against opposition only 58 Elo stronger. See
   [[bot-version-timeline-aug2026]] in the session memory for the exact cutoffs.
3. **Gauntlet** vs the 12-engine field: started, then abandoned once the first
   two measurements agreed. No number recorded.

**The cause is the training schedule, not the data.** The loss curve never
flattened - validation loss fell 0.008005 -> 0.005993 across the six epochs and
**the largest single drop was the last one** (-0.00065, against -0.00005 for the
first), with every epoch marked as a new best. `CosineAnnealingLR` is built with
`T_max=args.epochs`, so the learning rate hit its 7.63e-05 floor exactly when the
schedule ran out. Training stopped because the calendar ended, not because the
model converged. The `--epochs 6` default dates from the 4-20M-position
generations; at 331M it is roughly 2 billion samples seen, which is low by any
standard for this size of corpus.

**Numbering rule (settled here, precedent from gen6):** a generation number is
consumed by the ATTEMPT, not by the promotion. gen6 was trained, drifted below
0.5 and was never promoted, and the next net was still called gen7. Same now:
**gen8 keeps its number and this row**, and the retrain is **gen9**. Note that
gen9 is not a new generation in the datagen sense - it reuses gen8's corpus
byte for byte and changes only the training length (60 epochs against 6, on
disk-speed grounds - see below - not 120 as first planned), which is exactly
what makes the comparison between them clean.

**gen9 (2026-08-06): trained, measured, PROMOTED.** Same corpus as gen8, same
ft=128/one-bucket architecture, only `--epochs` changed from 6 to 60. The first
attempt used 120 and projected 3.7 days: the corpus lived on the repo's
mechanical HDD, so training was disk-starved rather than compute-bound (GPU
utilization 8-43%, step rate collapsed from ~40/s to ~7/s), and the shards had
only looked fast for gen8 because they were still warm in the OS page cache
from having just been written. Copied to an SSD instead (`train_ssd.bat`),
throughput recovered to ~28 steps/s and 60 epochs completed in 8.1 h. Validation
loss reached **0.005518** at epoch 60 (gen8: 0.005993 at epoch 6 - about 8%
lower), and the tail of the curve was flattening (-0.000063, -0.000058,
-0.000056 across the last three epochs), unlike gen8's accelerating tail -
consistent with a schedule that ran its course rather than one cut short.

**SPRT vs gen7 at 10+0.1, `Threads=1`, ponder off, no tablebases for either
side: H1 accepted, LLR 2.97 crossing the 2.94 bound at 1178 games** (352W 536D
290L, 52.63%, ~+18 Elo - close to the elo1=20 upper bound tested, not a
marginal scrape past elo0=0). The score drifted down substantially as the
sample grew (56.4% at 141 games, 54.8% at 221, 53.1% at 289, 52.5% at 702, 52.0%
at 950) before the final tally settled at 52.63% - a reminder that the
project's own naive score-tracking during a run is not the SPRT's actual
statistic; cutechess's pentanomial LLR is what decided this, not the eyeballed
trend. First real, confirmed Elo gain of the data-scale campaign, and a modest
one, matching what the flattening loss curve predicted rather than the dramatic
jump the campaign hoped for - the next lever (width, ft=128 to 512) is already
running, corpus and epoch count held fixed, to isolate that axis next.

**Status as of v4.3.0.4 (2026-08-04): still gen7, unchanged since v3.2.0.**
Everything shipped between v3.2.0 and v4.3.0.4 - Lazy SMP, complete correction
histories, output buckets, the ponderhit and root-move fixes - is search or
scheduling, not training, so this table has nothing new to record. The next
entry here is gated on the data-scale campaign (`Noa-DataScale.ps1`): phase 0
already measured the current net as **data-starved by +182 Elo** at equal
compute (20M positions @ 6000 nodes beat 4.3M @ 28000 nodes, LOS 100%), which
is why the campaign trains at 6000 nodes instead of pushing label depth
further - see [README](README.md) and [CHANGELOG](CHANGELOG.md).

**Status as of v4.3.1 (2026-08-05): still gen7, and now measured with the
current engine.** A field gauntlet of **v4.3.1 + gen7** scored **59.7% over 165
games** against the same 12 CCRL engines (average 3043), for a performance of
**~3110 +/-45**. Applying one formula to all three runs for once: gen5 3050, gen7
3098, v4.3.1+gen7 3111. The **+13** over the gen7 figure sits well inside +/-45,
so the correction histories and the 4.3.x fixes are **not measurably visible
here** - what the run establishes is a band, roughly **3070-3155**, with the
crossover against the field around 3150 (50.0% against Rubichess 3150, 60.7%
against Winter 3120, and losses to Princhess 3230 and above).

Two parameters differ from the gen5 and gen7 gauntlets, so treat this as the
start of a cleaner series rather than a strict continuation: the opening book
was cut at `plies=16`, and **no engine had tablebases** (uniform, therefore fair,
and stricter than a run where only NoaChess has them). Ponder was off, as it has
been throughout - cutechess only ponders when the bare `ponder` flag is present
on an `-engine` line, which these runs never pass. The run was stopped at 165 of
a planned 600 games.


---

## gen9's absolute number, measured 2026-08-07 (v4.4.0 gauntlet)

The first full-length gauntlet carrying gen9: **600 games, 60.1%, performance
~3114** against the 12-engine field averaging 3043, at 60+0.6 single-threaded,
ponder off, no tablebases for anyone. Per-opponent performances land between
3052 and 3215, so no single pairing is dragging the figure.

**This does NOT measure gen9's +18.** The previous full reading was ~3110 for
v4.3.1+gen7, and a 600-game gauntlet resolves roughly +/-20. gen9 (+18 by SPRT)
plus the v4.4.0 search work (~+7 by node and nps measurement) should land near
3135; 3114 is inside the band either way. The honest statement is that the
engine sits around **3100-3150** and that nothing regressed - the gauntlet
confirms position, it does not resolve a delta of this size.

> **SUPERSEDED 2026-08-10.** That 3100-3150 band was true for four versions and
> stopped being so with `fq60`: **3271 +-40** over 600 games, +128 over
> v4.5.0's 3143, and the first jump landing cleanly outside the neighbouring
> version's bar. What follows is kept because it explains how the engine got
> here, not where it is.

### The capacity axis is now closed in both directions

Two capacity experiments were trained on gen9's exact corpus and
hyperparameters, differing in one flag each, and both **lost**:

| variant | difference | result |
|---|---|---|
| `ds1w512` | `--ft-out 512` instead of 128 | **-76** at 10+0.1, **-93** at 60+0.6 |
| `ds1b8` | `--out-buckets 8` instead of 1 | **-15.2 +/-25.3, H0** at 435 games |

The b8 result is clean - checkpoint metadata confirms 60 epochs, batch 16384,
lambda 0.85, ft_out 128, l1_out 32 and the same 70 shards for both, with
`out_buckets` the only difference - so it is not the undertraining that sank
gen8. Wider loses and more heads loses. **Do not re-propose network capacity as
the next NNUE lever**; if this axis reopens it will be from the data side.

> **CONFIRMED 2026-08-11, after reopening it and being wrong.** The axis was
> reopened arguing these measurements came from the broken trainer. Repeated
> with factorization and QAT in place, width 256 measures **-30.3 [-52.4,
> -8.5], H0 in 494 games**, and `fqw512` was cut at epoch 5 rather than spend
> 13.5 hours confirming the same direction. The sentence above stands, now with
> valid evidence behind it. Separate note on buckets: **`ds1b8` was not a clean
> comparison** after all, because a bucketed net only exports as arch 3 (int8,
> QA=127) while the base was arch 1 (int16, QA=255), so that -15.2 mixes
> buckets with quantisation. The same 8 buckets measured **+20.1 at LOS 99.8%**
> in v4.2.0 on another corpus, and that contradiction was to be resolved by the
> `fqb1`/`fqb8` PAIR in the queue. **Resolved 2026-08-26 by the disk audit**:
> the clean pair had already run on 2026-08-16 and measured **-49.7 H0**.

Each published engine bakes its net in as an embedded resource, so a net swap
requires a republish, and `src/NoaChess.UCI/Resources/noa-embedded.noannue`
persists between builds - verify the reported hash before every measurement.

**The headroom guard and fqhuman's promotion (v5.4.0, 2026-09-02) are documented earlier in this
file, right after the fqcoarse entry, in their correct chronological place.**

