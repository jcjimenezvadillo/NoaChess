using System.Linq;
using NoaChess.Core;
using NoaChess.Engine;
using NoaChess.Engine.Search;
using Xunit;

namespace NoaChess.Engine.Tests;

// A root fail-high re-searches the root one ply shallower than the iteration
// (AlphaBetaSearch.UseAspFailHighReduce, on by default). The iteration still
// counts as the depth it was asked for, and the search still finds what it
// found before.
public class AspFailHighReduceTests
{
    // Two-rook ladder: 1.Ra7 then 2.Rb8#.
    private const string MateInTwo = "7k/8/8/8/8/8/R7/1R5K w - - 0 1";

    // A quiet-looking middlegame where the first iterations disagree about the score.
    private const string Middlegame = "r2q1rk1/pp2bppp/2n1pn2/3p4/2PP4/2N1PN2/PP3PPP/R2QKB1R w KQ - 0 9";

    [Fact]
    public void IsOnByDefault()
    {
        Assert.True(new ChessEngine().UseAspFailHighReduce);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FindsTheMate_WithTheOptionOnAndOff(bool on)
    {
        var engine = new ChessEngine { UseAspFailHighReduce = on };
        SearchResult result = engine.FindBestMove(new Board(MateInTwo), depth: 6);
        Assert.True(result.Score > AlphaBetaSearch.MateScore - 100, $"expected a mate score, got {result.Score}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReportsTheRequestedDepthAndALegalMove(bool on)
    {
        var engine = new ChessEngine { UseAspFailHighReduce = on };
        var board = new Board(Middlegame);
        SearchResult result = engine.FindBestMove(board, depth: 8);
        Assert.Equal(8, result.Depth);
        Assert.Contains(result.BestMove, MoveGenerator.GenerateLegalMoves(board).ToArray());
    }
}
