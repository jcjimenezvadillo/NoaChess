using NoaChess.Core;
using NoaChess.Engine.Heuristics;

namespace NoaChess.Engine.Tests;

// The staged picker runs SEE on a capture only when it is about to be served.
// The served order must be the one the eager form (SEE on every capture before
// sorting) produces, over many positions and capture-history states.
public class LazyCaptureOrderingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LazyServingOrderMatchesEagerOrder(bool captureSlack)
    {
        var random = new Random(20270102);
        var history = new CaptureHistory();
        for (int i = 0; i < 200_000; i++)
            history.AddBonus(random.Next(12), random.Next(64), random.Next(7),
                             random.Next(-1500, 1500));

        var legal = new MoveList();
        var eager = new MoveList();
        var lazy = new MoveList();
        int losers = 0;

        for (int game = 0; game < 400; game++)
        {
            var board = new Board();
            for (int ply = 0; ply < 160; ply++)
            {
                eager.Clear();
                lazy.Clear();
                MoveGenerator.AppendCaptureMoves(board, eager);
                MoveGenerator.AppendCaptureMoves(board, lazy);
                MovePicker.ScoreAndSortCaptures(eager, 0, board, history, captureSlack);
                MovePicker.ScoreAndSortCapturesLazy(lazy, 0, board, history);
                for (int i = 0; i < lazy.Count; i++)
                    while (MovePicker.DemoteIfLosing(lazy, i, board, captureSlack))
                        losers++;

                Assert.Equal(eager.Count, lazy.Count);
                for (int i = 0; i < eager.Count; i++)
                {
                    Assert.Equal(eager[i], lazy[i]);
                    Assert.Equal(eager.Scores[i], lazy.Scores[i]);
                }

                MoveGenerator.GenerateLegalMoves(board, legal);
                if (legal.Count == 0 || board.HalfmoveClock >= 100)
                    break;
                board.MakeMove(legal[random.Next(legal.Count)]);
            }
        }

        Assert.True(losers > 1000, $"only {losers} losing captures were exercised");
    }
}
