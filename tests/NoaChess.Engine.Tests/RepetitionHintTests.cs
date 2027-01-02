using System.Linq;
using NoaChess.Core;
using NoaChess.Engine;
using NoaChess.Engine.Search;
using NoaChess.Engine.TimeManagement;
using Xunit;

namespace NoaChess.Engine.Tests;

// The repetition rule turns strict when the side to move is worse, and "worse"
// also reads the previous search of the same game: the score this engine found
// two plies back, for the side now to move (AlphaBetaSearch.RepetitionHintScore).
public class RepetitionHintTests
{
    // White to move against a lone queen: clearly lost.
    private const string QueenDown = "4k3/8/8/3q4/8/8/8/4K3 w - - 0 1";

    private static void Play(Board board, string moves)
    {
        foreach (string uci in moves.Split(' ', System.StringSplitOptions.RemoveEmptyEntries))
            board.MakeMove(MoveGenerator.GenerateLegalMoves(board).Single(m => m.ToString() == uci));
    }

    [Fact]
    public void SecondSearch_RunsWithTheScoreFoundTwoPliesBack()
    {
        var engine = new ChessEngine();
        var board = new Board(QueenDown);
        SearchResult first = engine.FindBestMove(board, depth: 6);
        Assert.True(first.Score <= -500);
        Assert.Equal(AlphaBetaSearch.NoRepetitionHint, engine.LastRepetitionHint);

        Play(board, "e1f1 e8e7");
        engine.FindBestMove(board, depth: 6);
        Assert.Equal(first.Score, engine.LastRepetitionHint);
    }

    // A forced move is answered without a search. Its placeholder score of 0
    // must not hide, two plies later, that the game is lost.
    [Fact]
    public void ForcedMove_PassesThePreviousScoreOn()
    {
        var engine = new ChessEngine();
        var board = new Board("4k3/8/8/1r1q4/8/8/8/6K1 w - - 0 1");
        SearchResult first = engine.FindBestMove(board, depth: 6);
        Assert.True(first.Score <= -500);

        Play(board, "g1h2 d5g2");
        SearchResult forced = engine.FindBestMove(board, TimeManager.FromClock(60_000, 0, 30, null, 2));
        Assert.Equal(0, forced.Depth);

        Play(board, "h2g2 e8f8");
        engine.FindBestMove(board, depth: 6);
        Assert.Equal(first.Score, engine.LastRepetitionHint);
    }

    [Fact]
    public void Hint_IsNotCarriedIntoANewGameNorWhenSwitchedOff()
    {
        var engine = new ChessEngine();
        var board = new Board(QueenDown);
        engine.FindBestMove(board, depth: 5);
        Play(board, "e1f1 e8e7");
        engine.NewGame();
        engine.FindBestMove(board, depth: 5);
        Assert.Equal(AlphaBetaSearch.NoRepetitionHint, engine.LastRepetitionHint);

        var off = new ChessEngine { UseRepetitionSearchHint = false };
        var b2 = new Board(QueenDown);
        off.FindBestMove(b2, depth: 5);
        Play(b2, "e1f1 e8e7");
        off.FindBestMove(b2, depth: 5);
        Assert.Equal(AlphaBetaSearch.NoRepetitionHint, off.LastRepetitionHint);
    }
}
