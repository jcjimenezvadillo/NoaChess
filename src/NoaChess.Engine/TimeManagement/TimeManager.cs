using NoaChess.Engine.Search;

namespace NoaChess.Engine.TimeManagement;

// Turns a chess clock state ("go wtime ... btime ... winc ... binc ...") into
// a search budget. v2.6.5 is a direct port of a top classical engine's time
// manager (timeman.cpp): it computes two bounds,
//
// - optimumTime: the target share of the clock for this move. The search
//   modulates it every iteration with dynamic factors (falling eval, best-move
//   stability, best-move instability) and stops when the elapsed time exceeds
//   the modulated target (see AlphaBetaSearch).
// - maximumTime: the absolute deadline - the search aborts mid-iteration.
//
// Two time-control shapes are supported:
// 1) x basetime (+ z increment)          - "sudden death", bullet/blitz/rapid
// 2) x moves in y seconds (+ z increment) - classical, GUI sends "movestogo"
//
// The whole increment is folded into the usable time over the assumed move
// horizon (inc * (mtg - 1)), instead of the flat per-move percentage of
// earlier versions; MoveOverhead per expected move absorbs GUI latency.
public static class TimeManager
{
    // 'halfMax' (ClockOptimumHalfMax, off by default): the optimum may not
    // exceed half the maximum, so the dynamic factors always keep room to
    // extend a move that turns out dangerous. A large clock lead or a low
    // clock otherwise clamps the optimum onto the maximum itself.
    public static SearchLimits FromClock(long remainingMs, long incrementMs, int moveOverheadMs,
                                         int? movesToGo = null, int gamePly = 0,
                                         int timeScalePercent = 100, bool halfMax = false)
    {
        long time = Math.Max(1, remainingMs);

        // Maximum move horizon of 50 moves.
        int mtg = movesToGo is int m && m > 0 ? Math.Min(m, 50) : 50;

        // Overhead reserved for the whole horizon. Capped at half the clock:
        // the reservation is MoveOverhead x 52 at the default horizon, so a
        // large MoveOverhead silently swallows a short clock whole. Measured
        // 2026-08-02 with MoveOverhead 600 in a 30+0 game: 30000 - 600*52 is
        // negative, the Math.Max below clamped it to 1 ms, and the engine
        // played the entire game in about seven seconds at roughly one
        // millisecond per move. Reserving overhead must slow the engine down,
        // never switch it off.
        long overhead = Math.Min(moveOverheadMs * (2L + mtg), time / 2);

        // Time usable over the whole horizon: the clock plus the increments
        // that will keep coming back, minus that overhead.
        // Kept > 0 since it is used as a divisor.
        long timeLeft = Math.Max(1, time + incrementMs * (mtg - 1) - overhead);

        // optScale is the fraction of timeLeft to target for this move;
        // maxScale is the multiplier from optimum to the hard deadline.
        double optScale, maxScale;

        if (movesToGo is null or <= 0)
        {
            // x basetime (+ z increment): the target share grows slowly with
            // the game ply (openings are cheap, middlegames deserve time) and
            // is capped at 20% of the actual remaining clock - with a healthy
            // increment timeLeft can exceed the clock itself. Larger
            // increments allow using a little extra.
            double optExtra = Math.Clamp(1.0 + 12.0 * incrementMs / time, 1.0, 1.12);
            optScale = Math.Min(0.0120 + Math.Pow(gamePly + 3.0, 0.45) * 0.0039,
                                0.2 * time / (double)timeLeft)
                       * optExtra;
            maxScale = Math.Min(7.0, 4.0 + gamePly / 12.0);

            // Opening damp (NoaChess addition over the reference formula).
            // timeLeft folds the whole future increment into the usable time
            // (inc x 49 on the full horizon), which inflates the early-game
            // optimum: at 3+2 the raw formula budgets ~7.5s per opening move
            // (~19s once the dynamic factors extend it), starving the
            // middlegame. Without an opening book the first moves are the
            // cheapest of the game - shrink their share and let the ply curve
            // take over from ~move 10.
            optScale *= Math.Min(1.0, 0.55 + gamePly * 0.025);
        }
        else
        {
            // x moves in y seconds (+ z increment): the clock must cover
            // exactly mtg moves until the next time control.
            optScale = Math.Min((0.88 + gamePly / 116.4) / mtg,
                                0.88 * time / (double)timeLeft);
            maxScale = Math.Min(6.3, 1.5 + 0.11 * mtg);
        }

        long optimum = Math.Max(1, (long)(optScale * timeLeft));

        // Never use more than 80% of the available clock for one move. The
        // extra -10 ms absorbs the node-batched stop-check granularity.
        long maximum = (long)Math.Min(0.8 * time - moveOverheadMs, maxScale * optimum) - 10;
        maximum = Math.Max(1, maximum);

        // Sustainability guard (v2.6.8.1, NoaChess addition, sudden death
        // only). The reference formula folds 49 future increments into the
        // usable time, betting that the increment always comes back; its only
        // brake is the 20%-of-clock cap, which lets the clock decay
        // geometrically instead of stabilizing the spend around the
        // increment. Observed in Arena bullet (2+1): 3-4s per move in the
        // middlegame bleeding 2-3s net each move, then 1-2s moves (hard
        // deadline ~4s!) with 5s on the clock - time losses in won positions.
        // Bound the target by inc + clock/16 and the hard deadline by
        // inc + clock/4: every move stays affordable, and near-exhausted
        // clocks stabilize around the increment instead of flagging.
        // TimeScale (audit 2026-09-08): a plain multiplier on the optimum so
        // the bot's measured under-spend can be priced. Over 483 bot games at
        // 60+1, 60+2, 180+1 and 180+2 (2026-09-01 to 09-07) the engine ended
        // with a median 1.5x to 1.96x the opponent's clock and had spent about
        // 84% of what they spent, which at the measured ~65 Elo per doubling
        // of time is worth roughly 15 Elo left on the table - IF the hard
        // deadline keeps the forfeit count at zero, which is what the SPRT at
        // the deployment control decides. The hard maximum itself is never
        // scaled: it is the safety rail and stays bounded by the clock as
        // before. A percent above 100 does widen the sustainability rails
        // below, so the effective cap can rise up to that hard maximum.
        // The percent may exceed 100 by the clock-lead ratio as well (UciLoop).
        // Applied BEFORE the sustainability guard (moved 2026-09-08, from a
        // bot game that reached 0:12 against 3:52): the guard is the brake
        // that keeps every move affordable, and a scaled optimum has to obey
        // it like any other.
        if (timeScalePercent != 100)
            optimum = Math.Max(1, optimum * timeScalePercent / 100);

        if (movesToGo is null or <= 0)
        {
            long sustainableOptimum = incrementMs + time / 16;
            long sustainableMaximum = Math.Max(1, incrementMs + time / 4 - moveOverheadMs);

            // A genuine clock lead (timeScalePercent > 100, from ClockLead in
            // UciLoop) widened `optimum` a few lines up, and this guard then
            // clawed nearly all of it back: both bounds only ever looked at
            // OUR OWN clock, so a 20x lead and an even clock produced almost
            // the same ceiling (measured 2026-09-15 in a real 25+5 game: the
            // ratio was capped to 2x by ClockLead, then this guard alone cut
            // that already-capped target by roughly a third). The guard's job
            // is "stay affordable relative to what is actually on the clock",
            // and a real lead makes more affordable, not less, so widen it by
            // the same ratio ClockLead already computed. A deficit
            // (timeScalePercent < 100, from ClockDeficitBrake) is left alone
            // on purpose: tightening this guard further on top of the brake
            // buys no safety margin worth measuring, since the guard already
            // bounds `optimum` from above regardless.
            if (timeScalePercent > 100)
            {
                sustainableOptimum = sustainableOptimum * timeScalePercent / 100;
                sustainableMaximum = sustainableMaximum * timeScalePercent / 100;
            }

            optimum = Math.Min(optimum, sustainableOptimum);
            maximum = Math.Min(maximum, sustainableMaximum);
        }
        else
        {
            // Sustainability guard for "x moves in y seconds" (added
            // 2026-09-18, audit find): the block above only ever applied to
            // sudden death, so raising ClockLead's cap to 6x today (UciLoop)
            // had nothing bounding a persistent lead's repeated spend here -
            // classical/movestogo has its own maxScale reaching 6.3x with no
            // equivalent brake. Unlike sudden death, this format already has
            // a precise, GUI-reported "moves remaining" (mtg), so the bound
            // is phrased in that unit instead of borrowing sudden death's
            // assumed-infinite-game fixed fractions (clock/16, clock/4):
            // optimum cannot exceed roughly 2 average per-move shares,
            // maximum roughly 4 - the same 4x optimum:maximum ratio the
            // sudden-death guard uses, just denominated in mtg. A genuine
            // lead can still meaningfully widen the budget; it just cannot
            // spend a double-digit fraction of the whole remaining clock on
            // one move the way an unbounded 6.3x scale otherwise could.
            long sustainableOptimum = incrementMs + time * 2 / mtg;
            long sustainableMaximum = Math.Max(1, incrementMs + time * 4 / mtg - moveOverheadMs);
            if (timeScalePercent > 100)
            {
                sustainableOptimum = sustainableOptimum * timeScalePercent / 100;
                sustainableMaximum = sustainableMaximum * timeScalePercent / 100;
            }
            optimum = Math.Min(optimum, sustainableOptimum);
            maximum = Math.Min(maximum, sustainableMaximum);
        }

        if (halfMax)
            optimum = Math.Min(optimum, Math.Max(1, maximum / 2));

        if (optimum > maximum)
            optimum = maximum;

        return SearchLimits.Clock(optimum, maximum);
    }
}
