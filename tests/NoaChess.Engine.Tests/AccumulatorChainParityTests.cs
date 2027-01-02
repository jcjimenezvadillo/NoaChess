using NoaChess.Core;
using NoaChess.Engine.Evaluation.Nnue;
using Xunit;

namespace NoaChess.Engine.Tests;

// The lazy stack on a net without psqt head or threats takes the one-pass
// paths: king moves seen from the other side, castling, null moves (which
// borrow the parent's array) and captures. The oracle is a full Refresh from
// the board. Levels are materialised only where the walk asks, so chains of
// several pending moves and reused levels are both exercised.
public class AccumulatorChainParityTests
{
    private static readonly string[] Positions =
    [
        "r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1",
        "8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1",
        "r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1",
        "rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8",
    ];

    private static NnueNetwork SyntheticNet(int ftOut)
    {
        var rng = new Random(20270102);
        var net = new NnueNetwork
        {
            ArchitectureId = NnueModelHeader.ArchitectureInt16L1,
            FtInputs = NnueFeatureIndex.InputSize,
            FtOutputs = ftOut,
            L1Outputs = 8,
            QA = 255,
            QB = 64,
            OutputScale = 400,
            FtWeights = new short[NnueFeatureIndex.InputSize * ftOut],
            FtBias = new short[ftOut],
            L1Weights = new short[8 * 2 * ftOut],
            L1Bias = new int[8],
            OutWeights = new short[8],
            OutBias = [0],
            QbShift = 6,
            Sha256 = "chain",
        };
        for (int i = 0; i < net.FtWeights.Length; i++)
            net.FtWeights[i] = (short)rng.Next(-300, 301);
        for (int i = 0; i < ftOut; i++)
            net.FtBias[i] = (short)rng.Next(-300, 301);
        return net;
    }

    [Fact]
    public void RandomWalksMatchRefresh()
    {
        NnueNetwork net = SyntheticNet(48);
        var stack = new NnueAccumulatorStack(net);
        var reference = new NnueAccumulator(net.FtOutputs);
        var rng = new Random(7);
        int checks = 0;

        void Walk(Board board, int depth, bool afterNull)
        {
            if (rng.Next(3) == 0 || depth == 0)
            {
                // One perspective or both, in either order, as chance has it.
                int first = rng.Next(2);
                int count = 1 + rng.Next(2);
                for (int k = 0; k < count; k++)
                {
                    var color = (Color)((first + k) & 1);
                    reference.Refresh(net, board, color);
                    Assert.Equal(reference.Values[(int)color], stack.GetPerspective(board, color));
                    checks++;
                }
            }
            if (depth == 0)
                return;

            if (!afterNull && !board.IsInCheck() && rng.Next(3) == 0)
            {
                stack.PushNull();
                board.MakeNullMove();
                Walk(board, depth - 1, true);
                board.UnmakeNullMove();
                stack.Pop();
            }

            Move[] moves = MoveGenerator.GenerateLegalMoves(board).ToArray();
            if (moves.Length == 0)
                return;
            for (int n = 0; n < 3; n++)
            {
                // Castling and king moves are rare among random picks.
                Move move = moves[rng.Next(moves.Length)];
                if (rng.Next(3) == 0)
                    foreach (Move m in moves)
                        if (board.PieceTypeAt(m.From) == PieceType.King && rng.Next(2) == 0)
                            move = m;

                stack.PushMove(board, move);
                board.MakeMove(move);
                Walk(board, depth - 1, false);
                board.UnmakeMove();
                stack.Pop();
            }
        }

        foreach (string fen in Positions)
        {
            var board = new Board();
            Fen.Load(board, fen);
            for (int repeat = 0; repeat < 6; repeat++)
            {
                stack.Reset(board);
                Walk(board, 6, false);
            }
        }

        Assert.True(checks > 5000, $"only {checks} checks");
    }
}
