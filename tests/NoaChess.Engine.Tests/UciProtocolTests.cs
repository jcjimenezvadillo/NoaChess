using System.Globalization;
using System.Text.RegularExpressions;
using NoaChess.Engine.Heuristics;
using NoaChess.UCI;

namespace NoaChess.Engine.Tests;

public sealed class UciProtocolTests
{
    private static string Run(string commands)
    {
        var output = new StringWriter();
        new UciLoop(new StringReader(commands), output).Run();
        return output.ToString();
    }

    // Every command cancels a running search, so a fixed-depth search can only
    // be waited for by holding the input back until its answer is out.
    private static string RunAndWaitForBestMove(string before, string search)
    {
        var output = new BestMoveWriter();
        var input = new ScriptReader((before + search).Split('\n'), output.Answered);
        new UciLoop(input, output).Run();
        return output.Text;
    }

    private sealed class BestMoveWriter : TextWriter
    {
        private readonly System.Text.StringBuilder _text = new();

        public ManualResetEventSlim Answered { get; } = new();

        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

        public string Text
        {
            get { lock (_text) return _text.ToString(); }
        }

        public override void WriteLine(string? value)
        {
            lock (_text)
                _text.Append(value).Append('\n');
            if (value is not null && value.StartsWith("bestmove", StringComparison.Ordinal))
                Answered.Set();
        }
    }

    private sealed class ScriptReader(string[] lines, ManualResetEventSlim answered) : TextReader
    {
        private int _next;

        public override string? ReadLine()
        {
            if (_next >= lines.Length)
                return null;
            string line = lines[_next++];
            if (line == "quit")
                Assert.True(answered.Wait(TimeSpan.FromSeconds(120)), "no bestmove");
            return line;
        }
    }

    private static int Count(string protocol, string text) =>
        Regex.Matches(protocol, Regex.Escape(text)).Count;

    // "position" right behind "stop" used to mark the stopped search's answer
    // as stale, and the GUI never got a bestmove.
    [Fact]
    public void StopFollowedByPosition_StillAnswers()
    {
        string protocol = Run("position startpos\ngo infinite\nstop\nposition startpos moves e2e4\nquit\n");
        Assert.Equal(1, Count(protocol, "bestmove"));
    }

    [Theory]
    [InlineData("Hash value 32")]
    [InlineData("Threads value 2")]
    [InlineData("UseNNUE value false")]
    [InlineData("EvalFile value missing.noannue")]
    public void OptionThatSwapsWhatTheSearchReads_IsIgnoredWhileSearching(string option)
    {
        string protocol = Run($"position startpos\ngo infinite\nsetoption name {option}\nstop\nquit\n");
        Assert.Contains("ignored: a search is running", protocol);
        Assert.DoesNotContain("search error", protocol);
        Assert.Equal(1, Count(protocol, "bestmove"));
    }

    // The value "uci" declares must be the value the engine runs with. The move
    // picker's check bonus declared 4096 and used 16384.
    [Fact]
    public void PickerCheckBonus_DeclaresTheValueInUse()
    {
        Match declared = Regex.Match(Run("uci\nquit\n"), @"option name PickerCheckBonus type spin default (\d+)");
        Assert.True(declared.Success);
        Assert.Equal(16_384, int.Parse(declared.Groups[1].Value, CultureInfo.InvariantCulture));
        Assert.Equal(16_384, MovePicker.CheckBonus);
    }

    // The same for every switch and number a fixed-depth search can see:
    // sending each declared default must leave the search as it was.
    [Fact]
    public void SendingEveryDeclaredDefault_DoesNotChangeTheSearch()
    {
        var setOptions = new System.Text.StringBuilder();
        foreach (Match option in Regex.Matches(Run("uci\nquit\n"),
                     @"option name (.+?) type (?:check|spin) default (\S+)"))
        {
            setOptions.Append("setoption name ").Append(option.Groups[1].Value)
                      .Append(" value ").Append(option.Groups[2].Value).Append('\n');
        }

        const string search = "isready\nposition fen r1bqkb1r/pppp1ppp/2n2n2/4p2Q/2B1P3/8/PPPP1PPP/RNB1K1NR w KQkq - 4 4\n"
                              + "go depth 10\nquit\n";
        string plain = Signature(RunAndWaitForBestMove("", search));
        Assert.Contains("info depth 10 ", plain);
        Assert.Equal(plain, Signature(RunAndWaitForBestMove(setOptions.ToString(), search)));
    }

    // Depth, score and node count of every iteration, and the move chosen.
    private static string Signature(string protocol) =>
        string.Join('\n', Regex.Matches(protocol, @"info depth \d+ score \S+ \S+ nodes \d+|bestmove \S+")
                               .Select(match => match.Value));
}
