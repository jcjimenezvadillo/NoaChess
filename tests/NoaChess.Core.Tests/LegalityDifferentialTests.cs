using NoaChess.Core;

namespace NoaChess.Core.Tests;

// The shortcuts that avoid make-and-test (the legality test mask, the cached
// in-check answer, the early-exit repetition scan) must agree with the plain
// computation on every position reached.
public class LegalityDifferentialTests
{
    private static readonly string[] Fens =
    [
        Board.StartFen,
        // Castling on both sides, pins and a position full of captures.
        "r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1",
        "r3k2r/8/8/8/8/8/8/R3K2R b KQkq - 0 1",
        "r3k2r/8/3Q4/8/8/5q2/8/R3K2R w KQkq - 0 1",
        // En passant: horizontal pin, diagonal pin, evasion by en passant,
        // discovered check.
        "8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1",
        "8/8/8/8/k2Pp2Q/8/8/3K4 b - d3 0 1",
        "4k3/8/8/2KPp2r/8/8/8/8 w - e6 0 1",
        "4k3/6b1/8/3pP3/8/2K5/8/8 w - d6 0 1",
        "4k3/8/8/8/3Pp3/8/8/4RK2 b - d3 0 1",
        "8/8/8/2k5/3Pp3/8/8/4K3 b - d3 0 1",
        // Promotions, under pins and into checks.
        "r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1",
        "n1n5/PPPk4/8/8/8/8/4Kppp/5N1N b - - 0 1",
        "rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8",
        // Double check and several pins at once.
        "4k3/8/5N2/8/8/8/8/4R1K1 b - - 0 1",
        "4r2k/8/8/b7/8/2P1R3/3BKN1r/3q4 w - - 0 1",
    ];

    [Fact]
    public void ShortcutsAgreeWithMakeAndTest()
    {
        var rng = new Random(20270102);
        var pseudo = new MoveList();
        var legal = new MoveList();
        var captures = new MoveList();

        foreach (string fen in Fens)
        {
            for (int game = 0; game < 150; game++)
            {
                var board = new Board(fen);
                for (int ply = 0; ply < 80; ply++)
                {
                    Check(board, pseudo, legal, captures);
                    if (legal.Count == 0 || board.HalfmoveClock >= 100)
                        break;
                    board.MakeMove(legal[rng.Next(legal.Count)]);
                }
            }
        }
    }

    private static void Check(Board board, MoveList pseudo, MoveList legal, MoveList captures)
    {
        Color us = board.SideToMove;
        string before = ToFen(board);
        bool inCheck = Attacked(board, us);
        Assert.Equal(inCheck, board.IsInCheck());
        Assert.Equal(board.CountRepetitions() >= 1 && board.HalfmoveClock >= 4,
                     board.IsRepeatedPosition());

        ulong testMask = board.LegalityTestMask(inCheck);
        MoveGenerator.GeneratePseudoLegalMoves(board, pseudo);
        var expected = new List<Move>();
        for (int i = 0; i < pseudo.Count; i++)
        {
            Move move = pseudo[i];
            ulong key = board.ZobristKey;
            board.MakeMove(move);
            bool isLegal = !Attacked(board, us);
            bool givesCheck = Attacked(board, board.SideToMove);
            Assert.Equal(givesCheck, board.IsInCheck());
            AssertKeysMatchRebuild(board);
            board.UnmakeMove();

            Assert.Equal(key, board.ZobristKey);
            Assert.Equal(inCheck, board.IsInCheck());
            if (!Board.NeedsLegalityTest(move, testMask))
                Assert.True(isLegal, $"{before}: {move} skipped the test but is illegal");
            if (isLegal)
                expected.Add(move);
        }
        Assert.Equal(before, ToFen(board));
        AssertKeysMatchRebuild(board);

        MoveGenerator.GenerateLegalMoves(board, legal);
        Assert.Equal(expected, Enumerable.Range(0, legal.Count).Select(i => legal[i]));

        // Captures-only mode keeps the tactical moves in the same order.
        MoveGenerator.GeneratePseudoLegalMoves(board, captures, capturesOnly: true);
        Assert.Equal(
            Enumerable.Range(0, pseudo.Count).Select(i => pseudo[i])
                      .Where(m => m.IsCapture || m.IsPromotion),
            Enumerable.Range(0, captures.Count).Select(i => captures[i]));
    }

    private static string ToFen(Board board)
    {
        var fen = new System.Text.StringBuilder();
        for (int rank = 7; rank >= 0; rank--)
        {
            int empty = 0;
            for (int file = 0; file < 8; file++)
            {
                int square = Squares.FromFileRank(file, rank);
                if (board.IsEmpty(square)) { empty++; continue; }
                if (empty > 0) fen.Append(empty);
                empty = 0;
                char piece = "pnbrqk"[(int)board.PieceTypeAt(square)];
                fen.Append(board.ColorAt(square) == Color.White ? char.ToUpperInvariant(piece) : piece);
            }
            if (empty > 0) fen.Append(empty);
            if (rank > 0) fen.Append('/');
        }
        fen.Append(board.SideToMove == Color.White ? " w " : " b ");
        string rights = "";
        if ((board.CastlingRights & CastlingRights.WhiteKingSide) != 0) rights += "K";
        if ((board.CastlingRights & CastlingRights.WhiteQueenSide) != 0) rights += "Q";
        if ((board.CastlingRights & CastlingRights.BlackKingSide) != 0) rights += "k";
        if ((board.CastlingRights & CastlingRights.BlackQueenSide) != 0) rights += "q";
        fen.Append(rights.Length == 0 ? "-" : rights).Append(' ');
        fen.Append(board.EnPassantSquare == Squares.None ? "-" : Squares.ToAlgebraic(board.EnPassantSquare));
        return fen.Append(' ').Append(board.HalfmoveClock).Append(' ').Append(board.FullmoveNumber).ToString();
    }

    private static bool Attacked(Board board, Color side)
        => board.IsSquareAttacked(board.KingSquare(side), Board.OppositeColor(side));

    // Every incrementally kept key equals the one of the same position loaded
    // from scratch.
    private static void AssertKeysMatchRebuild(Board board)
    {
        var fresh = new Board(ToFen(board));
        Assert.Equal(fresh.ZobristKey, board.ZobristKey);
        Assert.Equal(fresh.PawnZobristKey, board.PawnZobristKey);
        Assert.Equal(fresh.MinorZobristKey, board.MinorZobristKey);
        Assert.Equal(fresh.MajorZobristKey, board.MajorZobristKey);
        Assert.Equal(fresh.NonPawnZobristKey(Color.White), board.NonPawnZobristKey(Color.White));
        Assert.Equal(fresh.NonPawnZobristKey(Color.Black), board.NonPawnZobristKey(Color.Black));
    }
}
