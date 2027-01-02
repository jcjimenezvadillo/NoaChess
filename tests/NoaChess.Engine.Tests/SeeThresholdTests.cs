using NoaChess.Core;
using NoaChess.Engine.Heuristics;

namespace NoaChess.Engine.Tests;

// IsAtLeast is the early-exit form of Evaluate: for every move and every bound
// the two must give the same answer, or the search tree changes.
public class SeeThresholdTests
{
    private static readonly int[] Thresholds =
    [
        -20_000, -2_000, -900, -580, -500, -330, -320, -230, -180, -100, -85, -46,
        -11, -10, -1, 0, 1, 10, 46, 75, 98, 100, 170, 180, 220, 230, 300, 320,
        330, 400, 500, 570, 580, 800, 900, 1000, 20_000,
    ];

    [Fact]
    public void IsAtLeastAgreesWithEvaluateOnRandomGames()
    {
        var random = new Random(20270102);
        var moves = new MoveList();
        var legal = new MoveList();

        for (int game = 0; game < 600; game++)
        {
            var board = new Board();
            for (int ply = 0; ply < 200; ply++)
            {
                MoveGenerator.GeneratePseudoLegalMoves(board, moves);
                for (int i = 0; i < moves.Count; i++)
                {
                    int exact = StaticExchangeEvaluator.Evaluate(board, moves[i]);
                    foreach (int threshold in Thresholds)
                        if (StaticExchangeEvaluator.IsAtLeast(board, moves[i], threshold) != exact >= threshold)
                            Assert.Fail($"{Fen.Save(board)} {moves[i]} exact {exact} threshold {threshold}");
                }

                MoveGenerator.GenerateLegalMoves(board, legal);
                if (legal.Count == 0 || board.HalfmoveClock >= 100)
                    break;
                // Captures are rarer than quiet moves but make the crowded
                // exchanges, so prefer them now and then.
                Move next = legal[random.Next(legal.Count)];
                if (random.Next(3) == 0)
                    for (int i = 0; i < legal.Count; i++)
                        if (legal[i].IsCapture)
                            next = legal[i];
                board.MakeMove(next);
            }
        }
    }
}
