using NoaChess.Core;

namespace NoaChess.Core.Tests;

// PredictKey only feeds a prefetch, so it may ignore rare state changes, but it
// must be right for ordinary moves or the prefetch is wasted.
public class PredictKeyTests
{
    [Fact]
    public void MatchesTheMadeKeyForOrdinaryMoves()
    {
        var random = new Random(20270102);
        var legal = new MoveList();
        int checkedMoves = 0;

        for (int game = 0; game < 100; game++)
        {
            var board = new Board();
            for (int ply = 0; ply < 160; ply++)
            {
                MoveGenerator.GenerateLegalMoves(board, legal);
                if (legal.Count == 0)
                    break;
                Move move = legal[random.Next(legal.Count)];
                ulong predicted = board.PredictKey(move);
                var rights = board.CastlingRights;
                board.MakeMove(move);
                if ((move.Flag == MoveFlag.Quiet || move.Flag == MoveFlag.Capture)
                    && rights == board.CastlingRights)
                {
                    Assert.Equal(board.ZobristKey, predicted);
                    checkedMoves++;
                }
            }
        }

        Assert.True(checkedMoves > 5000);
    }
}
