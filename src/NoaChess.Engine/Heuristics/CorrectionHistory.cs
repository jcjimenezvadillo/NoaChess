using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using NoaChess.Core;
using NoaChess.Engine.Search;

namespace NoaChess.Engine.Heuristics;

// One correction-history table: the learned residual between static evaluation
// and searched scores, indexed by (side to move, some structural key).
//
// WHY IT WORKS. A static evaluator has systematic biases, not just random ones -
// it misjudges particular structures the same way every time it meets them.
// Those structures recur across many branches of a search, so the difference
// between what the evaluator said and what the search actually found is worth
// remembering. Correcting the static evaluation before it feeds forward pruning
// and the improving flag removes that bias where it does the most damage.
//
// v4.3.0 generalises what was PawnCorrectionHistory. The pawn key was the only
// one available and it validated in v2.8.2, but pawn structure is not the only
// signal an evaluator can be systematically wrong about: a bias that follows
// the minor pieces recurs across positions whose pawns differ, and a bias in
// how one side's pieces are judged is invisible to a colour-blind key. One
// table per key, combined by CorrectionHistorySet.
public sealed class CorrectionHistory
{
    private const int TableSize = 1 << 14;

    // Entries are stored at Scale times the centipawn residual so the
    // exponential update below keeps sub-centipawn resolution in integers.
    public const int Scale = 64;

    // FLAT, not int[2, TableSize]: read on every corrected static evaluation.
    // Layout: side * TableSize + slot.
    // Pinned, so that Prefetch can take an entry's address.
    private readonly int[] _entries = GC.AllocateArray<int>(2 * TableSize, pinned: true);

    private static int Index(Board board, ulong key)
        => ((int)board.SideToMove * TableSize) + (int)(key & (TableSize - 1));

    public void Clear() => Array.Clear(_entries);

    // Brings this position's entry into L1 ahead of the read.
    public unsafe void Prefetch(Board board, ulong key)
    {
        if (Sse.IsSupported)
            Sse.Prefetch0(Unsafe.AsPointer(ref Unsafe.Add(
                ref MemoryMarshal.GetArrayDataReference(_entries), Index(board, key))));
    }

    // Raw (still scaled) entry for this position. The caller combines several
    // tables before dividing, so that rounding happens once at the end instead
    // of once per table.
    public int RawEntry(Board board, ulong key) => _entries[Index(board, key)];

    // The update rule was measured three other ways on 2026-09-21/22 against
    // v5.9.11/v5.9.12 at 100,000 nodes, and all three were removed: the
    // reference's read weights and context tables (CorrectionBlend, flat
    // +1.6 over 2,014), the reference's gravity integrator that corrects a
    // shared bias almost fully instead of the ~69% this EMA settles at
    // (CorrectionGravity, H0 -9.6 over 1,082), and this EMA with its
    // per-update weight capped at 64/256 (CorrectionWeightCap, flat -1.4 over
    // 1,209). Neither more correction nor gentler updates pay here.
    public void Update(Board board, ulong key, int errorCp, int depth)
    {
        int target = Math.Clamp(errorCp, -SearchParams.CorrMaxCp, SearchParams.CorrMaxCp) * Scale;
        int weight = Math.Min(SearchParams.CorrUpdBase + depth * depth, SearchParams.CorrUpdCap);
        ref int entry = ref _entries[Index(board, key)];

        // Bounded exponential update toward the observed residual. Deep results
        // are better teachers, while shallow noise changes the estimate slowly.
        entry += (int)(((long)target - entry) * weight / 256);
    }
}
