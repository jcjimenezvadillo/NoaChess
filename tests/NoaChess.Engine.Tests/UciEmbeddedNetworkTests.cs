using NoaChess.UCI;

namespace NoaChess.Engine.Tests;

public sealed class UciEmbeddedNetworkTests
{
    // A host may skip "isready". The built-in network must be in place before the
    // first search all the same, or the game is played with the classical evaluation.
    [Theory]
    [InlineData("go depth 1\nquit\n")]
    [InlineData("ucinewgame\nposition startpos\ngo depth 1\nquit\n")]
    public void NetworkLoadsWithoutIsready(string commands)
    {
        using Stream? resource = typeof(UciLoop).Assembly.GetManifestResourceStream("noa-embedded.noannue");
        if (resource is null)
            return; // built without a model

        var output = new StringWriter();
        new UciLoop(new StringReader(commands), output).Run();

        string protocol = output.ToString();
        int loaded = protocol.IndexOf("NNUE embedded model loaded", StringComparison.Ordinal);
        Assert.True(loaded >= 0, protocol);
        Assert.True(loaded < protocol.IndexOf("bestmove", StringComparison.Ordinal), protocol);
        Assert.Equal(loaded, protocol.LastIndexOf("NNUE embedded model loaded", StringComparison.Ordinal));
    }
}
