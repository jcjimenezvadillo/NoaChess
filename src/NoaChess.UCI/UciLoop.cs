using System.Diagnostics;
using NoaChess.Core;
using NoaChess.Engine;
using NoaChess.Engine.Evaluation.Nnue;
using NoaChess.Engine.Profiles;
using NoaChess.Engine.Search;
using NoaChess.Engine.TimeManagement;
using NoaChess.Engine.Transposition;
using NoaChess.UCI.Options;

namespace NoaChess.UCI;

// UCI loop. UCI (Universal Chess Interface) is the standard text protocol any
// chess GUI (Arena, CuteChess, Fritz...) uses to talk to an engine: the GUI
// writes commands to stdin and the engine replies on stdout.
//
// v1.0 implements the full basic protocol:
//   uci / isready / ucinewgame / setoption / position / go / stop / quit
//
// Threading model: "go" launches the search on a background task and the loop
// keeps reading stdin, so "stop" and "isready" are answered WHILE searching
// (a GUI that gets no "readyok" mid-search declares the engine dead). Output
// is synchronized because both the loop thread and the search task write.
public sealed class UciLoop
{
    // Single source of truth for the engine identity (banner + "id" reply).
    public const string EngineName = "NoaChess";
    public const string EngineVersion = ChessEngine.Version;
    public const string EngineAuthor = "Juan Carlos Jimenez Vadillo";

    private readonly TextReader _input;
    private TextWriter _output;
    private readonly UciOptions _options = new();
    // Created in the constructor, after the large-pages switch is set, so the
    // first table is already allocated the way the options say.
    private readonly ChessEngine _engine;

    // Optional UCI traffic log ("Debug Log File"): every stdin line ("<<"),
    // every stdout line (">>") and the stdin EOF, timestamped. It is never
    // enabled by an environment variable, so an inherited machine setting
    // cannot silently create an unbounded log in Arena or lichess-bot.
    private StreamWriter? _log;
    private readonly Lock _logLock = new();

    private Board _board = new();
    private CancellationTokenSource? _searchCts;
    private Task? _searchTask;
    private bool _embeddedNnueChecked;

    // Pondering state: while thinking on the opponent's time, the original
    // "go ponder ..." tokens are kept so a "ponderhit" can relaunch the same
    // search with the real clock limits. _suppressBestmove silences the
    // aborted ponder search (UCI forbids a bestmove between ponderhit and
    // the timed search's own answer). _ponderTimer measures how long the
    // ponder ran: the relaunched search charges that time against its budget
    // (the reference anchors its clock at "go ponder"), so a long successful
    // ponder answers almost instantly instead of re-spending the whole
    // optimum over the warm TT.
    private string[]? _pendingPonderTokens;
    private readonly Stopwatch _ponderTimer = new();
    // Side to move and move number of the position "go ponder" was sent for,
    // for the in-place conversion (see ParseLimits).
    private (Color Side, int Fullmove)? _ponderRoot;

    // Handoff between "ponderhit" and the ponder search finishing on its own.
    // Exactly one of the two decides how that search ends - converted in place
    // (it answers) or relaunched (it is silenced) - and they race: the search
    // can complete in the microsecond before the ponderhit is read. Both sides
    // read and write these under the gate, so the decision is taken once.
    private readonly object _ponderGate = new();
    private bool _ponderSearchDone;
    private bool _ponderConverted;

    // Deepest answer the CURRENT ponder search reached, kept so a ponderhit
    // relaunch that gets almost no clock cannot throw it away.
    //
    // Measured over 127 pondered moves on 2026-08-10: the ponder averages depth
    // 21.6 against 19.5 for a fresh search, and 91% of relaunches play exactly
    // what the ponder concluded - answering in a quarter of the time. That is
    // the design working, not a defect. But the remaining tail contained this:
    //
    //   ponder depth 43 said c5d3 | relaunch depth 1 said a5b5 | played a5b5
    //
    // A depth-1 search overruling a depth-43 one ON THE SAME POSITION, because
    // a long opponent think consumed the credit and left the relaunch nothing.
    // Depth 1 cannot know anything depth 43 did not, so when the relaunch comes
    // back far shallower AND disagrees, the pondered move stands.
    private const int PonderTrustMargin = 4; // plies the relaunch may fall short by
    private int _ponderDepth;
    private Move _ponderMove = Move.None;
    // The ponder search's own PV, kept with _ponderMove: when the pondered move
    // is the one played, its second move is the reply to ponder on next.
    private Move[] _ponderPv = [];

    // The best move the search has reported so far, kept for the one case that
    // needs it: an exception mid-search (2026-09-10). The handler used to answer
    // with the first legal move in generation order, which threw a queen away in
    // a real game - the search had already reported depth 36 with a drawing line
    // starting Qb6, and the engine sent c4 instead because c4 came first in the
    // move list. Whatever went wrong, the best move found so far is a far better
    // answer than an arbitrary one, and it costs a single assignment per
    // iteration to have it.
    private Move _bestSoFar = Move.None;
    private volatile bool _suppressBestmove;

    private readonly QueuedWriter _queuedOutput;

    public UciLoop(TextReader input, TextWriter output)
    {
        _input = input;
        // All output goes through ONE background writer thread via a queue.
        // Both producers (the command loop AND the search task) only ENQUEUE,
        // which never blocks. This is what prevents the classic UCI pipe
        // deadlock: with a shared blocking writer, a full stdout pipe (GUI slow
        // to read under fast TC / high concurrency) stalls whichever thread
        // holds the write lock; if that is the command loop it stops reading
        // stdin, the GUI then blocks writing its next command, and neither side
        // ever drains the other. Queuing decouples the loop from the actual
        // write so it keeps reading stdin no matter what.
        _queuedOutput = new QueuedWriter(output, this);
        _output = _queuedOutput;
        TranspositionTable.LargePagesAllowed = _options.LargePages;
        NnueNetwork.LargePagesAllowed = _options.NnueLargePages;
        _engine = new ChessEngine();
        _engine.Diagnostic += message => _output.WriteLine("info string " + message);
    }

    // Loads the built-in network once, before the first search, unless EvalFile
    // names another one. "isready" is where a GUI normally gets there;
    // "ucinewgame" and "go" cover hosts that skip it, which used to play the
    // whole game with the classical evaluation.
    private void EnsureEmbeddedNnue()
    {
        if (_embeddedNnueChecked)
            return;
        _embeddedNnueChecked = true;
        // Also when EvalFile named a file that was rejected.
        if (_engine.NnueNetwork is null)
            TryLoadEmbeddedNnue();
    }

    // Loads the .noannue model compiled into the exe as an embedded resource
    // (LogicalName "noa-embedded.noannue"). If the resource is absent the
    // method is a no-op (pre-training builds ship without a model).
    private void TryLoadEmbeddedNnue()
    {
        using Stream? stream = typeof(UciLoop).Assembly
                                              .GetManifestResourceStream("noa-embedded.noannue");
        if (stream is null) return;

        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        if (_engine.TryLoadNnueModel(bytes.AsSpan(), out string error))
        {
            _output.WriteLine($"info string NNUE embedded model loaded ({_engine.NnueModelSha256})");
            // Which SIMD path the evaluator will actually take. The engine
            // branches on Avx2.IsSupported in seven places and never said so,
            // which makes a whole class of problem invisible: the lichess bot
            // machine can silently take a different one, and in v4.3.0.4 the
            // paths were NOT bit-identical: the same position at depth 18 gave
            // -776 and c2b1 on AVX2 against -792 and c2e4 without it. Two hosts
            // could play different moves with no way to tell from any log.
            //
            // Re-measured on 2026-08-12 with v4.7.0, same positions, same depth,
            // all three paths (AVX2, no-AVX2, no-intrinsics): identical score,
            // identical move and IDENTICAL NODE COUNTS - 418,316 exactly, which
            // is the real proof, since a single differing evaluation anywhere in
            // the tree would make the searches diverge. The divergence is gone,
            // most likely fixed as a side effect of the v4.5.0 accumulator
            // rewrite. The line stays: it costs nothing and it is how the next
            // divergence gets noticed.
            _output.WriteLine("info string NNUE SIMD path: "
                            + (System.Runtime.Intrinsics.X86.Avx2.IsSupported
                               ? "AVX2" : "scalar (no AVX2 on this machine)")
                            + (_engine.NnueNetwork?.FtWeightsInLargePages == true ? ", weights in large pages" : ""));
            // Auto-enable unless the GUI sent "setoption name UseNNUE value false" first.
            if (!_options.UseNnueExplicitlySet || _options.UseNnue)
                _engine.SetUseNnue(true);
        }
        else
        {
            _output.WriteLine($"info string embedded NNUE model rejected: {error}");
        }
    }

    // Opens (or switches) the traffic log and tees stdout through it. The new
    // writer is opened before replacing the old one, so a bad path cannot leave
    // _log pointing at a disposed writer.
    private void OpenLog(string path)
    {
        StreamWriter? next = null;
        try
        {
            next = new StreamWriter(File.Open(path, FileMode.Append, FileAccess.Write,
                                              FileShare.ReadWrite))
            { AutoFlush = true };
            next.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] === log opened (pid {Environment.ProcessId}, {EngineName} {EngineVersion}) ===");

            lock (_logLock)
            {
                StreamWriter? previous = _log;
                _log = next;
                next = null;
                try { previous?.Dispose(); }
                catch { /* Logging must never break the UCI loop. */ }
            }
            // Output already flows through QueuedWriter, which logs ">>" lines
            // as it enqueues them, so no extra tee is needed once _log is set.
        }
        catch (Exception ex)
        {
            try { next?.Dispose(); }
            catch { /* Best effort only. */ }
            _output.WriteLine($"info string debug log rejected: {ex.Message}");
        }
    }

    private void CloseLog()
    {
        StreamWriter? current;
        lock (_logLock)
        {
            current = _log;
            _log = null;
        }

        if (current is null)
            return;

        try { current.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] === log closed ==="); }
        catch { /* Best effort only. */ }
        try { current.Dispose(); }
        catch { /* Best effort only. */ }
    }
    private void LogLine(string direction, string text)
    {
        lock (_logLock)
        {
            try
            {
                _log?.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {direction} {text}");
            }
            catch
            {
                // A full disk, disconnected drive or revoked permission must
                // disable diagnostics, never terminate an engine game.
                StreamWriter? failed = _log;
                _log = null;
                try { failed?.Dispose(); }
                catch { /* Best effort only. */ }
            }
        }
    }
    // Single-writer output queue. Every engine->GUI line is enqueued (a
    // non-blocking operation) and logged; a dedicated background thread is the
    // ONLY thing that ever writes to the real stdout, so no producer thread can
    // ever block on a full pipe. Line order is preserved (FIFO, one consumer).
    private sealed class QueuedWriter : TextWriter
    {
        private readonly TextWriter _sink;
        private readonly UciLoop _owner;
        private readonly System.Collections.Concurrent.BlockingCollection<string> _queue = new();
        private readonly Thread _pump;

        public QueuedWriter(TextWriter sink, UciLoop owner)
        {
            _sink = sink;
            _owner = owner;
            _pump = new Thread(Pump) { IsBackground = true, Name = "NoaUciOutput" };
            _pump.Start();
        }

        public override System.Text.Encoding Encoding => _sink.Encoding;

        public override void WriteLine(string? value)
        {
            string line = value ?? "";
            _owner.LogLine(">>", line); // log at enqueue time (logical order, non-blocking)
            try { _queue.Add(line); }
            catch (InvalidOperationException) { /* queue completed at shutdown */ }
        }

        private void Pump()
        {
            try
            {
                foreach (string line in _queue.GetConsumingEnumerable())
                {
                    // The ONLY place a full stdout can block - and it blocks only
                    // this pump thread, never a producer.
                    try { _sink.WriteLine(line); _sink.Flush(); }
                    catch { /* GUI gone: keep draining so producers never block */ }
                }
            }
            catch { /* CompleteAdding raced with GetConsumingEnumerable */ }
        }

        // Flush remaining lines (e.g. the final bestmove) at shutdown.
        public void CompleteAndDrain(int millis)
        {
            try { _queue.CompleteAdding(); } catch { }
            try { _pump.Join(millis); } catch { }
        }
    }

    public void Run()
    {
        try
        {
            string? line;
            bool quitReceived = false;
            while ((line = _input.ReadLine()) != null)
            {
                LogLine("<<", line);
                string[] tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length == 0)
                    continue;

                // One bad command (e.g. a malformed FEN) must not kill the read
                // loop: report it and keep serving the GUI.
                try
                {
                    if (!Dispatch(tokens))
                    {
                        quitReceived = true;
                        LogLine("--", "quit received - read loop ends");
                        break;
                    }
                }
                catch (Exception ex)
                {
                    _output.WriteLine($"info string command error: {ex.GetType().Name}: {ex.Message}");
                }
            }
            if (!quitReceived)
                LogLine("--", "stdin EOF - read loop ends");
        }
        finally
        {
            _queuedOutput.CompleteAndDrain(2000); // flush the final bestmove
            CloseLog();
        }
    }
    // Executes one UCI command. Returns false when the loop must exit (quit).
    private bool Dispatch(string[] tokens)
    {
        switch (tokens[0])
        {
                case "uci":
                    // Identification + option declarations + end of handshake.
                    _output.WriteLine($"id name {EngineName} {EngineVersion}");
                    _output.WriteLine($"id author {EngineAuthor}");
                    _options.Print(_output);
                    _output.WriteLine("uciok");
                    break;

                case "isready":
                    // Must answer even while a search runs - the GUI uses it
                    // as a heartbeat. The loop thread is free, so just reply.
                    EnsureEmbeddedNnue();
                    // With no search running, build the helper pool now so
                    // the first "go" does not pay for it (after the net has
                    // loaded, so the helpers clone the right evaluator).
                    if (_searchTask is null or { IsCompleted: true })
                        _engine.PrepareSearchThreads();
                    _output.WriteLine("readyok");
                    break;

                case "setoption":
                    HandleSetOption(tokens);
                    break;

                case "tbprobe":
                {
                    // Not UCI: prints the tablebase verdict for the current
                    // position. Drives the differential test harness.
                    bool okW = NoaChess.Engine.Tablebases.Syzygy.ProbeWdl(
                        _board, out var wdlScore);
                    bool okD = NoaChess.Engine.Tablebases.Syzygy.ProbeDtz(
                        _board, out int dtzScore);
                    _output.WriteLine($"tbresult wdl {(okW ? ((int)wdlScore).ToString() : "none")}"
                                    + $" dtz {(okD ? dtzScore.ToString() : "none")}");
                    break;
                }

                case "nnueprofile":
                {
                    // Not UCI: measures where NNUE evaluation time actually
                    // goes (v4.0.0 foundation gate). The v4.2.0 width decision
                    // must rest on this instead of on intuition - the previous
                    // decision not to widen rested on a cost model that does
                    // not survive arithmetic. Forces single-threaded search so
                    // the unsynchronised counters stay meaningful.
                    WaitForSearchToFinish(suppressBestmove: true);
                    HandleNnueProfile(tokens);
                    break;
                }

                case "threatfinny":
                {
                    // Not UCI: measures whether a finny table for THREAT
                    // features would pay, over a whole position set rather
                    // than the single position nnueprofile searches. One
                    // position decides nothing here - four of them inverted
                    // the sign of an ordering measurement in both directions
                    // on this engine.
                    WaitForSearchToFinish(suppressBestmove: true);
                    HandleThreatFinny(tokens);
                    break;
                }

                case "threatbands":
                {
                    // Not UCI: which RELATION TYPES a trained threat net
                    // actually uses, crossed with how often each one occurs.
                    WaitForSearchToFinish(suppressBestmove: true);
                    HandleThreatBands(tokens);
                    break;
                }

                case "threatcoarse":
                {
                    // Not UCI: prices the COARSE threat encoding (144
                    // attacker-class x victim-class counts straight off the
                    // bitboards) at evaluation time, with the engine's real
                    // attack infrastructure. Gate 2 of the coarse-threats
                    // design: the probe already said the signal is there
                    // (+4.14%); this says what the engine would pay for it.
                    WaitForSearchToFinish(suppressBestmove: true);
                    HandleThreatCoarse(tokens);
                    break;
                }

                case "histstats":
                {
                    // Not UCI: "histstats on" arms raw statScore sampling on
                    // the main search; "histstats" prints exact percentiles
                    // of what LMR actually consumed since arming. Rebuilt for
                    // the history-bonus package calibration; the July
                    // measurement it replaces was hand-rolled and
                    // unrepeatable.
                    WaitForSearchToFinish(suppressBestmove: true);
                    if (tokens.Length > 1 && tokens[1] == "on")
                    {
                        _engine.ArmStatScoreSampling();
                        _output.WriteLine("info string histstats sampling armed");
                    }
                    else
                        _output.WriteLine(_engine.DumpStatScoreStats());
                    break;
                }

                case "nnuewidth":
                {
                    // Not UCI: measures what each feature-transformer width
                    // COSTS, using shape-accurate synthetic nets so no training
                    // is needed. This is the v4.2.0 gate input - the width
                    // decision must rest on measurement, and previously the
                    // measurement did not exist. Run on an idle machine.
                    WaitForSearchToFinish(suppressBestmove: true);
                    HandleNnueWidth(tokens);
                    break;
                }

                case "ucinewgame":
                    WaitForSearchToFinish(suppressBestmove: true);
                    _board = new Board();
                    EnsureEmbeddedNnue(); // before the helpers clone the evaluator
                    _engine.NewGame(); // Clear TT/heuristics from the previous game.
                    _engine.PrepareSearchThreads(); // fresh helpers, off the clock
                    break;

                case "position":
                    WaitForSearchToFinish(suppressBestmove: true);
                    HandlePosition(tokens);
                    break;

                case "go":
                    WaitForSearchToFinish();
                    EnsureEmbeddedNnue();
                    HandleGo(tokens);
                    break;

                case "stop":
                    // Cancel the running search and wait for it: its task still
                    // prints the "bestmove". Without the wait, a "position" sent
                    // right behind "stop" marked that bestmove as stale.
                    _pendingPonderTokens = null;
                    WaitForSearchToFinish();
                    break;

                case "ponderhit":
                    // The opponent played the predicted move: everything the
                    // ponder search has - its tree, its heuristics and its TT
                    // entries - is valid for the position we must now answer.
                    if (_pendingPonderTokens is string[] goTokens)
                    {
                        long ponderedMs = _ponderTimer.ElapsedMilliseconds;
                        string[] timedTokens = goTokens.Where(t => t != "ponder").ToArray();
                        _pendingPonderTokens = null;

                        // Preferred: hand the RUNNING search its clock and let
                        // it answer. Its timer has been going since "go
                        // ponder", so the elapsed time already spans the
                        // ponder, which is what the reference does.
                        bool converted = false;
                        if (_options.PonderInPlace)
                        {
                            // The root captured at "go ponder": at one thread
                            // the running search owns _board right now.
                            SearchLimits timedLimits = ParseLimits(timedTokens, ponderElapsedMs: ponderedMs,
                                                                   root: _ponderRoot);
                            lock (_ponderGate)
                            {
                                if (!_ponderSearchDone
                                    && _engine.ApplyPonderhitClock(timedLimits))
                                    converted = _ponderConverted = true;
                            }
                        }

                        // Fallback: silently stop the ponder and search again
                        // over its warm TT, the pondered time charged against
                        // the new budget so a long ponder answers quickly.
                        // Never inside the gate - this joins the search task,
                        // which takes the gate itself when it finishes.
                        if (!converted)
                        {
                            WaitForSearchToFinish(suppressBestmove: true);
                            HandleGo(timedTokens, ponderedMs, fromPonderhit: true);
                        }
                    }
                    break;

                case "quit":
                    _searchCts?.Cancel();
                    try { _searchTask?.Wait(TimeSpan.FromSeconds(2)); }
                    catch (AggregateException) { }
                    return false;

                // Unknown commands are silently ignored, as UCI mandates.
            }

        return true;
    }

    // Cancels and joins any running search. Called before commands that touch
    // the board or the engine: a search still running would race with them.
    // 'suppressBestmove' silences the aborted search's answer - used when the
    // GUI moved on (new position / new game / ponderhit) and a late bestmove
    // would be misattributed to the new context.
    private void WaitForSearchToFinish(bool suppressBestmove = false)
    {
        if (suppressBestmove)
            _suppressBestmove = true;
        if (_searchTask is { IsCompleted: false })
            LogLine("--", $"waiting for search task (suppress={suppressBestmove})");
        _searchCts?.Cancel();
        // A faulted search task re-throws its exception here, on the UCI loop
        // thread - which would kill the read loop and leave a zombie process
        // (alive but deaf; Arena's Ctrl+N new game shows exactly this). The
        // search already reported the failure; the loop must survive it.
        //
        // The wait is UNBOUNDED by design (proceeding while a search still runs
        // would break ChessEngine's "one search at a time" contract), but a
        // search that ignored cancellation would hang the command loop with no
        // trace at all - under lichess-bot, with concurrency 1, that silently
        // ends the bot's night. Report every stalled second so the failure is
        // diagnosable from the GUI/bot log instead of looking like a freeze.
        try
        {
            if (_searchTask is { } task)
            {
                for (int waitedSeconds = 0; !task.Wait(TimeSpan.FromSeconds(1)); waitedSeconds++)
                {
                    _output.WriteLine("info string search still stopping after "
                                    + $"{waitedSeconds + 1}s - cancellation not honoured");
                    LogLine("--", $"STALL: search task not finishing after {waitedSeconds + 1}s");
                }
            }
        }
        catch (AggregateException) { }
        _searchTask = null;
        _suppressBestmove = false;
    }

    // "nnueprofile [depth]" - not UCI. Prints the NNUE cost breakdown that the
    // v4.0.0 gate is defined against. Runs single-threaded: the profiling
    // counters are deliberately unsynchronised, and a parallel search would
    // both corrupt them and blur the per-primitive attribution.
    private void HandleNnueProfile(string[] tokens)
    {
        var network = _engine.NnueNetwork;
        if (network is null)
        {
            _output.WriteLine("info string nnueprofile: no NNUE model loaded");
            return;
        }

        int depth = 8;
        if (tokens.Length > 1 && int.TryParse(tokens[1], out int requested) && requested > 0)
            depth = Math.Min(requested, 20);

        int savedThreads = _engine.Threads;
        bool savedNnue = _engine.NnueActive;
        try
        {
            _engine.Threads = 1;
            if (!savedNnue)
                _engine.SetUseNnue(true);

            string report = NoaChess.Engine.Evaluation.Nnue.NnueProfiler.Run(
                network,
                (board, d) =>
                {
                    _engine.NewGame(); // cold tables, so counts are comparable
                    return _engine.FindBestMove(board, depth: d).NodesSearched;
                },
                depth);

            foreach (string line in report.Split('\n'))
            {
                string trimmed = line.TrimEnd('\r');
                if (trimmed.Length > 0)
                    _output.WriteLine("info string " + trimmed);
            }
        }
        finally
        {
            _engine.Threads = savedThreads;
            if (!savedNnue)
                _engine.SetUseNnue(false);
            NoaChess.Engine.Evaluation.Nnue.NnueProfiling.Enabled = false;
            _engine.NewGame();
        }
    }

    // "threatfinny [depth] [fenfile]" - not UCI.
    //
    // A threat refresh rebuilds from the bias and touches every active threat
    // relation, each one a random row in a 21 MB weight table. HalfKA avoids
    // that with a finny table - the last accumulator built for each king
    // square, diffed instead of rebuilt - and threats have no such table.
    //
    // Whether one would pay comes down to how far the cached position sits
    // from the current one, because the version worth building reuses the
    // delta machinery: take the squares whose contents differ and run the
    // affected-attackers argument over them, which scales with that count and
    // not with the length of the feature list. So this reports the differing
    // square count alongside the rows saved, and does it over a whole set of
    // positions because the answer is phase-dependent: a quiet opening has far
    // fewer live threats than a middlegame.
    private void HandleThreatFinny(string[] tokens)
    {
        var network = _engine.NnueNetwork;
        if (network is null || !network.UsesThreats)
        {
            _output.WriteLine("info string threatfinny: needs a net that carries threat features");
            return;
        }

        int depth = 8;
        if (tokens.Length > 1 && int.TryParse(tokens[1], out int requested) && requested > 0)
            depth = Math.Min(requested, 20);

        string[] positions;
        if (tokens.Length > 2 && File.Exists(tokens[2]))
        {
            positions = File.ReadAllLines(tokens[2])
                            .Select(l => l.Trim())
                            .Where(l => l.Length > 0 && !l.StartsWith('#'))
                            .ToArray();
        }
        else
        {
            _output.WriteLine("info string threatfinny: needs a FEN file, one position per line");
            return;
        }

        int savedThreads = _engine.Threads;
        bool savedNnue = _engine.NnueActive;
        try
        {
            _engine.Threads = 1;
            if (!savedNnue)
                _engine.SetUseNnue(true);

            NoaChess.Engine.Evaluation.Nnue.NnueProfiling.Reset();
            NoaChess.Engine.Evaluation.Nnue.NnueProfiling.Enabled = true;

            long nodes = 0;
            int searched = 0;
            var board = new Board();
            foreach (string fen in positions)
            {
                try { Fen.Load(board, fen); }
                catch { continue; }
                _engine.NewGame();
                nodes += _engine.FindBestMove(board, depth: depth).NodesSearched;
                searched++;
            }

            NoaChess.Engine.Evaluation.Nnue.NnueProfiling.Enabled = false;

            long refreshes = NoaChess.Engine.Evaluation.Nnue.NnueProfiling.ThreatRefreshes;
            long hits = NoaChess.Engine.Evaluation.Nnue.NnueProfiling.ThreatFinnyHits;
            long rowsFull = NoaChess.Engine.Evaluation.Nnue.NnueProfiling.ThreatRowsFull;
            long rowsDiff = NoaChess.Engine.Evaluation.Nnue.NnueProfiling.ThreatRowsChanged;
            long squares = NoaChess.Engine.Evaluation.Nnue.NnueProfiling.ThreatSquaresChanged;
            int worst = (int)NoaChess.Engine.Evaluation.Nnue.NnueProfiling.ThreatSquaresWorst;

            void Say(string line) => _output.WriteLine("info string " + line);

            Say($"threatfinny: {searched} positions at depth {depth}, {nodes:N0} nodes");
            if (refreshes == 0)
            {
                Say("  no threat refreshes happened - nothing to decide");
                return;
            }

            Say($"  threat refreshes     : {refreshes,12:N0}"
              + $"   ({100.0 * refreshes / Math.Max(nodes, 1):F2}% of nodes)");
            Say($"  cache would hit      : {100.0 * hits / refreshes,12:F1} %");
            Say($"  rows, full rebuild   : {(double)rowsFull / refreshes,12:F1}   per refresh");
            if (hits > 0)
            {
                double full = rowsFull / (double)refreshes;
                double diff = rowsDiff / (double)hits;
                Say($"  rows, diff from cache: {diff,12:F1}   per refresh"
                  + $"   ({100.0 * diff / full:F1}% of a rebuild)");
                Say($"  squares differing    : {(double)squares / hits,12:F1}   (worst {worst})");
                // Only the refreshes a cache would actually SERVE can save
                // anything; a miss rebuilds in full either way, so charging its
                // rows to the saving would invent a gain.
                long onHit = NoaChess.Engine.Evaluation.Nnue.NnueProfiling.ThreatRowsFullOnHit;
                Say($"  rows saved per node  : {(onHit - rowsDiff) / (double)Math.Max(nodes, 1),12:F2}");
            }
        }
        finally
        {
            _engine.Threads = savedThreads;
            if (!savedNnue)
                _engine.SetUseNnue(false);
            NoaChess.Engine.Evaluation.Nnue.NnueProfiling.Enabled = false;
            _engine.NewGame();
        }
    }

    // "threatbands [fenfile]" - not UCI.
    //
    // WHAT IT IS FOR. What is left of the threat cost is generating the
    // relation lists and differencing them, and that scales with how many
    // relations a position PRODUCES. Deferring the row updates was measured and
    // bought nothing, because the rows are cache-warm in a real search. So the
    // only lever left is producing fewer relations, and the way to do that
    // without guessing is to ask the trained net which relation types it uses.
    //
    // TWO NUMBERS, AND NEITHER IS ENOUGH ALONE. A relation type with tiny
    // weights still costs nothing to drop only if it is also common enough to
    // matter; a rare type with large weights is cheap to keep. So this reports
    // the mean row weight AND the occurrences per position, and the product,
    // which is what ranks them.
    // "threatcoarse <fens>" - not UCI. Times the coarse threat extraction the
    // AMENAZAS_COMPACTAS design proposes: per piece, its attack set off the
    // magics, AND-ed against the twelve piece-class occupancies, popcounts
    // accumulated into 144 buckets, plus the pawn-stopped-by-pawn shift. The
    // per-position cost is the whole question - the fine set died on per-node
    // geometry, and this path is paid per EVALUATION only. Min-of-5 passes
    // (paired-time lesson: totals measure the machine). Counts are NOT
    // asserted against the fine enumerator: symmetric relations deduplicate
    // there and count twice here, by design of each encoding.
    private void HandleThreatCoarse(string[] tokens)
    {
        string[] positions = tokens.Length > 1 && File.Exists(tokens[1])
            ? File.ReadAllLines(tokens[1]).Select(l => l.Trim())
                  .Where(l => l.Length > 0 && !l.StartsWith('#')).ToArray()
            : [];
        if (positions.Length == 0)
        {
            _output.WriteLine("info string threatcoarse: needs a FEN file, one position per line");
            return;
        }

        var boards = new List<Board>();
        foreach (string fen in positions)
        {
            var b = new Board();
            try { Fen.Load(b, fen); boards.Add(b); }
            catch { }
        }
        if (boards.Count == 0)
        {
            _output.WriteLine("info string threatcoarse: no valid positions");
            return;
        }

        var counts = new int[144];
        var victims = new ulong[12];
        long checksum = 0;

        void ExtractCoarse(Board b)
        {
            Array.Clear(counts);
            ulong occ = b.AllOccupancy;
            for (int v = 0; v < 12; v++)
                victims[v] = b.Pieces((Color)(v / 6), (PieceType)(v % 6));

            for (int a = 0; a < 12; a++)
            {
                var color = (Color)(a / 6);
                var type = (PieceType)(a % 6);
                ulong pieces = victims[a];
                int rowBase = a * 12;
                while (pieces != 0)
                {
                    int sq = System.Numerics.BitOperations.TrailingZeroCount(pieces);
                    pieces &= pieces - 1;
                    ulong att = type switch
                    {
                        PieceType.Pawn => Attacks.Pawn(color, sq),
                        PieceType.Knight => Attacks.Knight(sq),
                        PieceType.Bishop => Attacks.Bishop(sq, occ),
                        PieceType.Rook => Attacks.Rook(sq, occ),
                        PieceType.Queen => Attacks.Queen(sq, occ),
                        _ => Attacks.King(sq),
                    };
                    for (int v = 0; v < 12; v++)
                        counts[rowBase + v] +=
                            System.Numerics.BitOperations.PopCount(att & victims[v]);
                }
            }

            // The one threat relation that is not an attack: a pawn stopped
            // dead by the pawn in front of it.
            ulong wp = victims[(int)Color.White * 6 + (int)PieceType.Pawn];
            ulong bp = victims[(int)Color.Black * 6 + (int)PieceType.Pawn];
            counts[0] += System.Numerics.BitOperations.PopCount((wp << 8) & bp);

            for (int i = 0; i < 144; i++)
                checksum += counts[i];
        }

        // Warmup pass, then min-of-5 timed passes with many repetitions.
        foreach (var b in boards)
            ExtractCoarse(b);

        const int passes = 5;
        const int reps = 200;
        double bestNs = double.MaxValue;
        var sw = new System.Diagnostics.Stopwatch();
        for (int p = 0; p < passes; p++)
        {
            sw.Restart();
            for (int r = 0; r < reps; r++)
                foreach (var b in boards)
                    ExtractCoarse(b);
            sw.Stop();
            double ns = sw.Elapsed.TotalMilliseconds * 1_000_000.0 / (reps * boards.Count);
            if (ns < bestNs) bestNs = ns;
        }

        long relations = 0;
        foreach (var b in boards)
        {
            Array.Clear(counts);
            checksum = 0;
            ExtractCoarse(b);
            relations += checksum;
        }

        _output.WriteLine($"info string threatcoarse: {boards.Count} positions, "
            + $"{relations / boards.Count} coarse relations/pos on average");
        _output.WriteLine($"info string threatcoarse: {bestNs:F0} ns per extraction "
            + $"(min of {passes} passes x {reps} reps), target < 500 ns");
        _output.WriteLine(bestNs < 500
            ? "info string threatcoarse: VERDICT under target - the eval-time path is affordable"
            : "info string threatcoarse: VERDICT OVER target - price it against the 65 Elo/doubling constant before building");
    }

    private void HandleThreatBands(string[] tokens)
    {
        var network = _engine.NnueNetwork;
        if (network is null || !network.UsesThreats || network.ThreatWeights is null)
        {
            _output.WriteLine("info string threatbands: needs a net that carries threat features");
            return;
        }

        string[] positions = tokens.Length > 1 && File.Exists(tokens[1])
            ? File.ReadAllLines(tokens[1]).Select(l => l.Trim())
                  .Where(l => l.Length > 0 && !l.StartsWith('#')).ToArray()
            : [];
        if (positions.Length == 0)
        {
            _output.WriteLine("info string threatbands: needs a FEN file, one position per line");
            return;
        }

        short[] weights = network.ThreatWeights;
        int width = network.FtOutputs;

        // Occurrences per relation type, counted over the position set. The
        // pairs are perspective-free, so one pass covers both.
        var occurrences = new long[12 * 12];
        int counted = 0;
        var pairs = new int[NoaChess.Engine.Evaluation.Nnue.ThreatFeatureIndex.MaxActiveFeatures];
        var board = new Board();
        foreach (string fen in positions)
        {
            try { Fen.Load(board, fen); }
            catch { continue; }
            int n = NoaChess.Engine.Evaluation.Nnue.ThreatDelta.CollectPairs(board, board.AllOccupancy, pairs);
            for (int i = 0; i < n; i++)
            {
                int att = (pairs[i] >> 12) & 15;
                int def = (pairs[i] >> 16) & 15;
                // ONE PAIR FEEDS TWO BANDS, not one. The indexing swaps both
                // colours for the black perspective, so the same relation lands
                // in (attacker, attacked) seen from white and in its
                // colour-swapped counterpart seen from black. Counting only the
                // absolute-colour band attributed half the occurrences to the
                // wrong row and made a band that IS used look dead.
                occurrences[att * 12 + def]++;
                occurrences[((att + 6) % 12) * 12 + ((def + 6) % 12)]++;
            }
            counted++;
        }

        void Say(string line) => _output.WriteLine("info string " + line);
        Say($"threatbands: {counted} positions, net width {width}");
        Say("  atacante      objetivo      dims   |w| medio   veces/pos   producto");

        var rows = new List<(string Name, int Dims, double MeanW, double Occ, double Product)>();
        double totalProduct = 0;

        for (int a = 0; a < 12; a++)
        {
            var aCol = (Color)(a / 6);
            var aType = (PieceType)(a % 6);
            for (int d = 0; d < 12; d++)
            {
                var dCol = (Color)(d / 6);
                var dType = (PieceType)(d % 6);

                (int start, int length) = NoaChess.Engine.Evaluation.Nnue.ThreatFeatureIndex.BandRange(aCol, aType, dCol, dType);
                if (length == 0)
                    continue;

                double sum = 0;
                for (int f = start; f < start + length; f++)
                {
                    int off = f * width;
                    for (int j = 0; j < width; j++)
                        sum += Math.Abs(weights[off + j]);
                }

                double meanW = sum / (length * (double)width);
                double occ = occurrences[a * 12 + d] / (double)Math.Max(counted, 1);
                double product = meanW * occ;
                totalProduct += product;

                string name = $"{(aCol == Color.White ? "b" : "n")}{aType}"
                            + $" -> {(dCol == Color.White ? "b" : "n")}{dType}";
                rows.Add((name, length, meanW, occ, product));
            }
        }

        foreach (var r in rows.OrderByDescending(r => r.Product))
        {
            Say($"  {r.Name,-26}{r.Dims,6}{r.MeanW,11:F2}{r.Occ,12:F2}"
              + $"{100.0 * r.Product / Math.Max(totalProduct, 1e-9),10:F1}%");
        }

        double tail = rows.OrderBy(r => r.Product).Take(rows.Count / 2)
                          .Sum(r => r.Product);
        double tailOcc = rows.OrderBy(r => r.Product).Take(rows.Count / 2)
                             .Sum(r => r.Occ);
        double allOcc = rows.Sum(r => r.Occ);
        Say($"  la mitad mas floja: {100.0 * tail / Math.Max(totalProduct, 1e-9):F1}% del producto"
          + $" y {100.0 * tailOcc / Math.Max(allOcc, 1e-9):F1}% de las relaciones generadas");
    }

    // "nnuewidth [w1,w2,...] [l1] [buckets]" - not UCI. Defaults sweep the
    // widths BLOCK 12 is choosing between."""
    private void HandleNnueWidth(string[] tokens)
    {
        int[] widths = [128, 256, 512, 1024];
        int l1 = 32;
        int buckets = 8;

        if (tokens.Length > 1)
        {
            var parsed = tokens[1].Split(',', StringSplitOptions.RemoveEmptyEntries)
                                  .Select(t => int.TryParse(t, out int w) ? w : 0)
                                  .Where(w => w > 0 && w % 32 == 0 && w <= 4096)
                                  .ToArray();
            if (parsed.Length > 0)
                widths = parsed;
        }
        if (tokens.Length > 2 && int.TryParse(tokens[2], out int parsedL1) && parsedL1 > 0)
            l1 = parsedL1;
        if (tokens.Length > 3 && int.TryParse(tokens[3], out int parsedBuckets) && parsedBuckets > 0)
            buckets = parsedBuckets;

        string report = NoaChess.Engine.Evaluation.Nnue.NnueProfiler.RunWidthSweep(widths, l1, buckets);
        foreach (string line in report.Split('\n'))
        {
            string trimmed = line.TrimEnd('\r');
            if (trimmed.Length > 0)
                _output.WriteLine("info string " + trimmed);
        }
    }

    // "setoption name <name...> value <value...>". The name may contain
    // spaces, so everything between "name" and "value" is the name.
    private static bool IsIdleOnlyOption(string name) =>
        name.ToLowerInvariant() is "evalfile" or "usennue" or "nnuelargepages" or "hash" or "largepages"
            or "threads" or "syzygypath";

    private void HandleSetOption(string[] tokens)
    {
        int nameIndex = Array.IndexOf(tokens, "name");
        int valueIndex = Array.IndexOf(tokens, "value");
        if (nameIndex == -1)
            return;

        int nameEnd = valueIndex == -1 ? tokens.Length : valueIndex;
        string name = string.Join(' ', tokens[(nameIndex + 1)..nameEnd]);
        string value = valueIndex == -1 ? "" : string.Join(' ', tokens[(valueIndex + 1)..]);

        // These swap the evaluator, the hash, the tables or the helper pool.
        // UCI allows setoption only while the engine is idle; doing it under a
        // running search crashed it and could send an illegal bestmove. The
        // short wait covers a host that answers "bestmove" before the task ends.
        if (IsIdleOnlyOption(name) && _searchTask is { } running && !running.Wait(100))
        {
            _output.WriteLine($"info string option {name} ignored: a search is running");
            return;
        }

        string? changed = _options.Set(name, value);

        // Options that require engine-side action.
        if (changed is "Hash" or "LargePages")
        {
            TranspositionTable.LargePagesAllowed = _options.LargePages;
            _engine.ResizeHash(_options.Hash);
            _output.WriteLine($"info string Hash {_engine.HashSizeMb} MB in " +
                              (_engine.HashInLargePages ? "large pages" : "normal pages"));
        }
        if (changed == "NnueLargePages")
        {
            NnueNetwork.LargePagesAllowed = _options.NnueLargePages;
            // The weights are placed when a network is loaded: load again if one already was.
            if (_options.EvalFile.Length > 0)
                changed = "EvalFile";
            else if (_embeddedNnueChecked)
                TryLoadEmbeddedNnue();
        }
        if (changed == "Threads")
            _engine.Threads = _options.Threads;
        if (changed == "Profile")
            _engine.Profile = EngineProfile.ByName(_options.Profile);
        if (changed == "Optimism")
            _engine.UseOptimism = _options.Optimism;
        if (changed == "PruningLadder")
            _engine.UsePruningLadder = _options.PruningLadder;
        if (changed == "PruningLadderFutility")
            _engine.UsePruningLadderFutility = _options.PruningLadderFutility;
        if (changed == "StatScoreLmr")
            _engine.UseStatScoreLmr = _options.StatScoreLmr;
        if (changed == "NodeTimeFactor")
            _engine.UseNodeTimeFactor = _options.NodeTimeFactor;
        if (changed == "EvalStabilityTime")
            _engine.UseEvalStabilityTime = _options.EvalStabilityTime;
        if (changed == "RootSafetyNet")
            _engine.UseRootSafetyNet = _options.RootSafetyNet;
        if (changed == "PonderMinThink")
            _engine.UsePonderMinThink = _options.PonderMinThink;
        if (changed == "EasyMoveWinOnly")
            _engine.UseEasyMoveWinOnly = _options.EasyMoveWinOnly;
        if (changed == "SlowTcEasyMoveDamp")
            _engine.UseSlowTcEasyMoveDamp = _options.SlowTcEasyMoveDamp;
        if (changed == "QsStackMove")
            _engine.UseQsStackMove = _options.QsStackMove;
        if (changed == "CheckExemptFutility")
            _engine.UseCheckExemptFutility = _options.CheckExemptFutility;
        if (changed == "MateDistancePruning")
            _engine.UseMateDistancePruning = _options.MateDistancePruning;
        if (changed == "TtNoPvCutoff")
            _engine.UseTtNoPvCutoff = _options.TtNoPvCutoff;
        if (changed == "EasyMoveFiftyGuard")
            _engine.UseEasyMoveFiftyGuard = _options.EasyMoveFiftyGuard;
        if (changed == "DrawTieBreak")
            _engine.UseDrawTieBreak = _options.DrawTieBreak;
        if (changed == "SmpOvershootTaper")
            _engine.UseSmpOvershootTaper = _options.SmpOvershootTaper;
        if (changed == "RepetitionAfterRoot")
            _engine.UseRepetitionAfterRoot = _options.RepetitionAfterRoot;
        if (changed == "RepetitionStrictWhenWorse")
            _engine.UseRepetitionStrictWhenWorse = _options.RepetitionStrictWhenWorse;
        if (changed == "RepetitionSearchHint")
            _engine.UseRepetitionSearchHint = _options.RepetitionSearchHint;
        if (changed == "NmpNonPvOnly")
            _engine.UseNmpNonPvOnly = _options.NmpNonPvOnly;
        if (changed == "NmpCutNodeOnly")
            _engine.UseNmpCutNodeOnly = _options.NmpCutNodeOnly;
        if (changed == "TtEvalRefine")
            _engine.UseTtEvalRefine = _options.TtEvalRefine;
        if (changed == "TtKeepMoveOnFailLow")
            _engine.UseTtKeepMoveOnFailLow = _options.TtKeepMoveOnFailLow;
        if (changed == "RootScoreOrdering")
            _engine.UseRootScoreOrdering = _options.RootScoreOrdering;
        if (changed == "PickerCheckBonus")
            NoaChess.Engine.Heuristics.MovePicker.CheckBonus = _options.PickerCheckBonus;
        if (changed == "PickerThreatWeight")
            NoaChess.Engine.Heuristics.MovePicker.ThreatEscapeWeight = _options.PickerThreatWeight;
        if (changed == "NoDecayOnRelaunch")
            _engine.UseNoDecayOnRelaunch = _options.NoDecayOnRelaunch;
        if (changed == "QsChecks")
            _engine.UseQsChecks = _options.QsChecks;
        if (changed == "FutilityFailSoft")
            _engine.UseFutilityFailSoft = _options.FutilityFailSoft;
        if (changed == "HistoryPrune")
            _engine.UseHistoryPrune = _options.HistoryPrune;
        if (changed == "HistoryPruneScale")
            _engine.HistoryPruneScale = _options.HistoryPruneScale;
        if (changed == "PruneLossGuard")
            _engine.UsePruneLossGuard = _options.PruneLossGuard;
        if (changed == "LosingCaptureOrder")
            _engine.UseLosingCaptureOrder = _options.LosingCaptureOrder;
        if (changed == "SmallProbCutExact")
            _engine.UseSmallProbCutExact = _options.SmallProbCutExact;
        if (changed == "ImprovingAboveBeta")
            _engine.UseImprovingAboveBeta = _options.ImprovingAboveBeta;
        if (changed == "GoodCaptureSlack")
            _engine.UseGoodCaptureSlack = _options.GoodCaptureSlack;
        if (changed == "HistoryPruneCounts")
            _engine.UseHistoryPruneCounts = _options.HistoryPruneCounts;
        if (changed == "NmpEvalR")
            _engine.UseNmpEvalR = _options.NmpEvalR;
        if (changed == "TtCutoffHistory")
            _engine.UseTtCutoffHistory = _options.TtCutoffHistory;
        if (changed == "CutoffCountLmrAllNode")
            _engine.UseCutoffCountLmrAllNode = _options.CutoffCountLmrAllNode;
        if (changed == "PvWindowEarly")
            _engine.UsePvWindowEarly = _options.PvWindowEarly;
        if (changed == "TtRule50Guard")
            _engine.UseTtRule50Guard = _options.TtRule50Guard;
        if (changed == "QsContCorrection")
            _engine.UseQsContCorrection = _options.QsContCorrection;
        if (changed == "SingularTight")
            _engine.UseSingularTight = _options.SingularTight;
        if (changed == "QsEntryKey")
            _engine.UseQsEntryKey = _options.QsEntryKey;
        // ClockLead is read by ParseLimits directly; nothing to push.
        if (changed == "LmpAllDepths")
            _engine.UseLmpAllDepths = _options.LmpAllDepths;
        if (changed == "PriorFailLowBonus")
            _engine.UsePriorFailLowBonus = _options.PriorFailLowBonus;
        if (changed == "HindsightDepth")
            _engine.UseHindsightDepth = _options.HindsightDepth;
        if (changed == "QuietSeePrune")
            _engine.UseQuietSeePrune = _options.QuietSeePrune;
        if (changed == "CaptureSeePruneDeep")
            _engine.UseCaptureSeePruneDeep = _options.CaptureSeePruneDeep;
        if (changed == "CaptureSeeHistK")
            _engine.CaptureSeeHistK = _options.CaptureSeeHistK;
        if (changed == "SmpDiversify")
            _engine.UseSmpDiversify = _options.SmpDiversify;
        if (changed == "AspFailHighReduce")
            _engine.UseAspFailHighReduce = _options.AspFailHighReduce;
        if (changed == "AspRecentreLow")
            _engine.UseAspRecentreLow = _options.AspRecentreLow;
        if (changed == "SingularDouble")
            _engine.UseSingularDouble = _options.SingularDouble;
        if (changed == "QsFailHighBlend")
            _engine.UseQsFailHighBlend = _options.QsFailHighBlend;
        if (changed == "SmpAspDiversify")
            _engine.UseSmpAspDiversify = _options.SmpAspDiversify;
        if (changed == "SmpVoteAll")
            _engine.UseSmpVoteAll = _options.SmpVoteAll;
        if (changed == "CutNodeLmr")
            _engine.UseCutNodeLmr = _options.CutNodeLmr;
        if (changed == "CutNodeLmrTtPv")
            _engine.UseCutNodeLmrTtPv = _options.CutNodeLmrTtPv;
        if (changed == "SingularRfp")
            _engine.UseSingularRfp = _options.SingularRfp;
        if (changed == "PvQuietPrune")
            _engine.UsePvQuietPrune = _options.PvQuietPrune;
        if (changed == "FailLowCorrection")
            _engine.UseFailLowCorrection = _options.FailLowCorrection;
        if (changed == "DynamicAspiration")
            _engine.UseDynamicAspiration = _options.DynamicAspiration;
        if (changed == "HistoryBonus")
            _engine.UseHistoryBonus = _options.HistoryBonus;
        if (changed == "CorrectionLmr")
            _engine.UseCorrectionLmr = _options.CorrectionLmr;
        if (changed == "KillerShallowing")
            _engine.UseKillerShallowing = _options.KillerShallowing;
        if (changed == "TbPvCap")
            _engine.UseTbPvCap = _options.TbPvCap;
        if (changed == "TbResistance")
            _engine.UseTbResistance = _options.TbResistance;
        if (changed == "TbDrawProbeAlways")
            _engine.UseTbDrawProbeAlways = _options.TbDrawProbeAlways;
        if (changed == "TbWinTieBreak")
            _engine.UseTbWinTieBreak = _options.TbWinTieBreak;
        if (changed == "WonBandMaxMen")
            _engine.WonBandMaxMen = _options.WonBandMaxMen;
        if (changed == "WonBandPromoGuard")
            _engine.UseWonBandPromoGuard = _options.WonBandPromoGuard;
        if (changed == "LostResistance")
            _engine.UseLostResistance = _options.LostResistance;
        if (changed == "LostResistanceBound")
            _engine.LostResistanceBound = _options.LostResistanceBound;
        if (changed is "Contempt" or "ContemptOwnRating" or "UCI_Opponent")
            _engine.ContemptCp = EffectiveContempt();
        if (changed == "CaptureLmr")
            _engine.UseCaptureLmr = _options.CaptureLmr;
        // ClockOptimumHalfMax is read by ParseLimits directly; nothing to push.
        if (changed is "SyzygyProbeLimit" or "SyzygyProbeDepth" or "Syzygy50MoveRule")
        {
            _engine.SyzygyProbeLimit = _options.SyzygyProbeLimit;
            _engine.SyzygyProbeDepth = _options.SyzygyProbeDepth;
            _engine.Syzygy50MoveRule = _options.Syzygy50MoveRule;
        }
        if (changed == "SyzygyPath")
        {
            NoaChess.Engine.Tablebases.Syzygy.Init(_options.SyzygyPath);
            // Push the probe settings HERE too, not only when they change. A
            // host that sets SyzygyPath and nothing else - which is what both
            // bots do - would otherwise run on the search's own defaults and
            // ignore the option entirely.
            _engine.SyzygyProbeLimit = _options.SyzygyProbeLimit;
            _engine.SyzygyProbeDepth = _options.SyzygyProbeDepth;
            _engine.Syzygy50MoveRule = _options.Syzygy50MoveRule;
            _engine.RefreshTablebaseLimit();
            _output.WriteLine(NoaChess.Engine.Tablebases.Syzygy.Available
                ? $"info string Syzygy: {NoaChess.Engine.Tablebases.Syzygy.Cardinality}-man tablebases loaded"
                : "info string Syzygy: no tablebases found");
        }
        if (changed == "Debug Log File")
        {
            if (_options.DebugLogFile.Length > 0)
                OpenLog(_options.DebugLogFile);
            else
                CloseLog();
        }

        // NNUE wiring: EvalFile loads/validates the model; UseNNUE switches
        // the evaluator. Failures are reported as "info string" (per UCI, a
        // bad option must not kill the engine) and the classical evaluator
        // stays in charge.
        if (changed == "EvalFile" && _options.EvalFile.Length > 0)
        {
            if (_engine.TryLoadNnueModel(_options.EvalFile, out string loadError))
            {
                _output.WriteLine($"info string NNUE model loaded ({_engine.NnueModelSha256})");
                // Same rule as the built-in network: on unless UseNNUE false was sent.
                if (!_options.UseNnueExplicitlySet || _options.UseNnue)
                    _engine.SetUseNnue(true);
            }
            else
            {
                _output.WriteLine($"info string NNUE model rejected: {loadError}");
            }
        }
        if (changed == "UseNNUE")
        {
            if (!_engine.SetUseNnue(_options.UseNnue) && _options.UseNnue)
            {
                // Suppress the error before the built-in network is loaded (isready,
                // ucinewgame or go): it picks up _options.UseNnue by itself.
                if (_embeddedNnueChecked)
                    _output.WriteLine("info string UseNNUE ignored: no valid model loaded (set EvalFile first)");
            }
        }
    }

    // "position startpos [moves e2e4 e7e5 ...]" or "position fen <fen> [moves ...]".
    // The GUI always resends the whole game from the start, so the board is
    // rebuilt from scratch on every command.
    private void HandlePosition(string[] tokens)
    {
        int movesIndex = Array.IndexOf(tokens, "moves");

        if (tokens.Length > 1 && tokens[1] == "fen")
        {
            // The FEN spans 6 tokens (or up to "moves" if it appears earlier).
            int fenEnd = movesIndex == -1 ? tokens.Length : movesIndex;
            string fen = string.Join(' ', tokens[2..fenEnd]);
            _board = new Board(fen);
        }
        else
        {
            _board = new Board(); // startpos
        }

        if (movesIndex == -1)
            return;

        // The moves come in UCI notation ("e2e4"). Each text is translated by
        // looking it up among the legal moves: this way the correct flag
        // (capture, castle, en passant...) is always decided by the Core, never
        // by the parser.
        for (int i = movesIndex + 1; i < tokens.Length; i++)
        {
            string uciMove = tokens[i];
            Move move = MoveGenerator.GenerateLegalMoves(_board)
                .FirstOrDefault(m => m.ToString() == uciMove);
            if (move == Move.None)
                break; // Illegal or malformed move: stop applying.
            _board.MakeMove(move);
        }
    }

    // "go [ponder] [depth N] [nodes N] [movetime N] [wtime N btime N
    //      [winc N] [binc N] [movestogo N] | infinite]".
    // Limits are cumulative: a GUI may send clock + depth + nodes and the
    // first one reached must stop the search. "searchmoves" and "mate" are
    // not implemented yet because SearchLimits cannot express a root subset
    // or a mate-search horizon; they are deliberately ignored, never
    // approximated with incorrect semantics.
    // Launches the search asynchronously so the loop keeps serving stop/isready.
    // 'ponderedMs' (ponderhit relaunch only) is the time the ponder search
    // already ran; it is charged against this search's clock budget, floored
    // so at least 100 ms of hard budget always remain (a warm-TT iteration
    // needs almost nothing to reproduce the pondered move).
    private void HandleGo(string[] tokens, long ponderedMs = 0, bool fromPonderhit = false)
    {
        // Any search that is NOT the relaunch of a ponderhit starts from a
        // position the pondered answer says nothing about. Clearing here is
        // what stops a stale move from leaking into an unrelated position.
        if (!fromPonderhit)
        {
            _ponderMove = Move.None;
            _ponderDepth = 0;
            _ponderPv = [];
        }

        // "go ponder": think on the opponent's time. The search runs without
        // limits (the opponent's clock is ticking, not ours) until the GUI
        // resolves it with "ponderhit" (prediction right -> timed re-search
        // over a warm TT, pondered time deducted) or "stop" (prediction
        // wrong -> discarded).
        bool ponder = Array.IndexOf(tokens, "ponder") != -1;
        bool infinite = Array.IndexOf(tokens, "infinite") != -1;
        _pendingPonderTokens = ponder ? tokens : null;
        if (ponder)
        {
            _ponderTimer.Restart();
            // Read now, while no search is touching _board (see ParseLimits).
            _ponderRoot = (_board.SideToMove, _board.FullmoveNumber);
            lock (_ponderGate)
            {
                _ponderSearchDone = false;
                _ponderConverted = false;
            }
        }

        SearchLimits limits = ponder
            ? SearchLimits.Unlimited()
            : ParseLimits(tokens, ponderElapsedMs: ponderedMs);

        // Clock-managed searches only: movetime/depth/nodes budgets are
        // explicit GUI requests and stay untouched.
        if (ponderedMs > 0 && limits.IsClockMode)
        {
            // Charge at most HALF the soft budget, never more.
            //
            // The credit used to be clamped against the HARD budget only,
            // leaving 100 ms of it. But iterative deepening is driven by the
            // SOFT budget, so a ponder longer than that budget made the search
            // start already past its deadline and break straight after depth 1.
            // Measured 2026-08-04 at 60+1 (soft budget about 2.5 s), pondering
            // for the stated time and then sending ponderhit:
            //
            //   pondered   500 ms -> depth 16, 4646 ms searching
            //   pondered  2000 ms -> depth 15, 3550 ms
            //   pondered  5000 ms -> depth 11,    5 ms
            //   pondered 10000 ms -> depth  1,    5 ms
            //
            // The longer the opponent thought, the shallower the reply, which
            // against slow bots is most moves of the game. It produced real
            // blunders on Lichess: RZwdbv4z move 23 Qh3 at depth 1 with 41 s
            // still on the clock, and several more the same night.
            //
            // Charging the full pondered time is right for a scheduler that
            // CONTINUES the pondered search, as the reference does. This engine
            // relaunches instead, inheriting only the transposition table, so
            // the pondered depth has to be re-established and that needs time.
            // Half the soft budget is enough to reach the previous depth over a
            // warm table while still answering visibly faster than a fresh move.
            long maxCredit = Math.Min(limits.SoftTimeMs / 2,
                                      Math.Max(0, limits.HardTimeMs - 100));
            limits = limits with { ElapsedOffsetMs = Math.Min(ponderedMs, maxCredit) };

            // PonderContinue (2026-09-11, from a user observation): the relaunch
            // reaches the pondered depth in milliseconds over the warm table and
            // the easy-move cut then ends it at depth 12 to 17 while the ponder had
            // 23 to 27 in hand and the clock a comfortable lead (XEgDFUb0 move 54:
            // depth 13 in 1 ms with 43 s left). With the option on, the cuts may
            // not fire until the relaunch has gone one iteration past the ponder;
            // the soft budget, already scaled by ClockLead, still bounds the time.
            // Only with a clock lead: the extra iteration is paid from time the
            // opponent does not have. With equal clocks the instant reply stays,
            // which is what the bullet regime wants.
            if (_options.PonderContinue && _ponderDepth > 0)
            {
                static long? Clock(string[] t, string key)
                {
                    int i = Array.IndexOf(t, key);
                    return i >= 0 && i + 1 < t.Length && long.TryParse(t[i + 1], out long v) ? v : null;
                }
                long? mine = _board.SideToMove == Color.White ? Clock(tokens, "wtime") : Clock(tokens, "btime");
                long? theirs = _board.SideToMove == Color.White ? Clock(tokens, "btime") : Clock(tokens, "wtime");
                if (PonderContinueFires(mine, theirs, ponderedMs, _options.PonderContinueLead))
                    limits = limits with { MinEasyDepth = _ponderDepth + 1 };
            }
        }

        // UCI: during "go ponder" / "go infinite" the engine must NOT send
        // "bestmove" until the GUI resolves the search with "stop" or
        // "ponderhit" - even if the search finishes on its own (a forced mate
        // breaks iterative deepening in milliseconds, which happens all the
        // time in pondered positions near the end of a game). A bestmove
        // leaked here desyncs the GUI: Arena consumes it as the answer to the
        // NEXT "go" and the engine looks frozen from the next game on.
        bool waitForStop = ponder || infinite;

        var cts = new CancellationTokenSource();
        _searchCts = cts;
        _searchTask = Task.Run(() => RunSearch(limits, cts.Token, waitForStop, ponder, fromPonderhit));
    }

    // The PonderContinue gate: this side's clock against the opponent's, both
    // as the "go ponder" command sent them. Ours did not move during the
    // ponder (it was their turn), theirs ran for the whole of it, so it is
    // corrected by the pondered time exactly as ParseLimits corrects it for
    // ClockLead; read stale, it overstated their clock and the gate under-
    // fired. No increment is added: the clock the GUI sends already has it.
    // A correction that reaches zero (network latency inside the ponder time,
    // an opponent in a scramble) is the biggest lead of all, so it fires
    // whenever this side has time; flooring it at zero and requiring a
    // positive clock had turned the gate off in exactly that case.
    internal static bool PonderContinueFires(long? mine, long? theirs, long ponderedMs, int leadPercent)
    {
        if (mine is not long t || theirs is not long raw)
            return false;
        long o = raw - ponderedMs;
        if (o <= 0)
            return t > 0;
        return t >= o * leadPercent / 100;
    }

    // Mate scores carry distance-to-mate in plies from the root; UCI wants
    // "mate N" in MOVES (negative when the engine is being mated).
    private static string FormatUciScore(int score)
    {
        const int mateBound = AlphaBetaSearch.MateScore - 1_000;
        if (score > mateBound)
            return $"mate {(AlphaBetaSearch.MateScore - score + 1) / 2}";
        if (score < -mateBound)
            return $"mate {-(AlphaBetaSearch.MateScore + score + 1) / 2}";

        // Tablebase verdicts live in their own band just below the mate range
        // (AlphaBetaSearch.TbWin), deliberately so they are never announced as
        // a mate the engine has not proven. Left raw they came out as
        // "cp 98872" - about 988 pawns - on the eval bar and in everything that
        // reads the score, including the bot's resign and draw-offer rules.
        // Report the conventional saturated value, keeping the ply ordering so
        // a win found sooner still scores higher.
        // The margin below the band is wide (4,096) because an aspiration
        // window that fails high or low next to the band reports its bound,
        // which sits a widening delta outside it: a bot game of 2026-09-07
        // recorded "cp -98535", 337 points short of the band, and the eval
        // annotation read minus 985 pawns. No heuristic score comes anywhere
        // near this range, so everything above it is band-derived.
        const int tbBand = AlphaBetaSearch.TbWin - 4_096;
        if (score > tbBand)
            return $"cp {20_000 - (AlphaBetaSearch.TbWin - score)}";
        if (score < -tbBand)
            return $"cp {-20_000 + (AlphaBetaSearch.TbWin + score)}";

        return $"cp {score}";
    }

    private void RunSearch(SearchLimits limits, CancellationToken token, bool waitForStop,
                           bool isPonder = false, bool fromPonderhit = false)
    {
        // Never let an exception escape: a faulted task would poison the next
        // WaitForSearchToFinish, and a GUI that never receives "bestmove"
        // considers the engine hung. Report the error and answer with a legal
        // move so the game (and the process) survives.
        _bestSoFar = Move.None;
        try
        {
            RunSearchCore(limits, token, waitForStop, isPonder, fromPonderhit);
        }
        catch (Exception ex)
        {
            _output.WriteLine($"info string search error: {ex.GetType().Name}: {ex.Message}");

            // A ponder or infinite search still owes the GUI silence until it
            // is stopped, and a ponderhit must see it as finished.
            bool park = waitForStop && !token.IsCancellationRequested;
            if (isPonder)
            {
                lock (_ponderGate)
                {
                    _ponderSearchDone = true;
                    if (_ponderConverted)
                        park = false;
                }
            }
            if (park)
                token.WaitHandle.WaitOne();

            if (_suppressBestmove)
                return;
            // Answer with the best move the search actually found, not with
            // whatever the move generator happens to produce first. On
            // 2026-09-10 this handler fired at depth 36 in a real game, with a
            // drawing line starting Qb6 already reported, and sent c4 - the
            // first legal move - hanging the queen. The legality check is
            // belt and braces: the move came from a search of this very
            // position, but an exception means something is already wrong and
            // an illegal bestmove would lose the game outright.
            var legal = MoveGenerator.GenerateLegalMoves(_board);
            Move fallback = _bestSoFar != Move.None && legal.Contains(_bestSoFar)
                ? _bestSoFar
                : legal.FirstOrDefault();
            _output.WriteLine(fallback == Move.None ? "bestmove 0000" : $"bestmove {fallback}");
        }
    }

    private void RunSearchCore(SearchLimits limits, CancellationToken token, bool waitForStop,
                               bool isPonder = false, bool fromPonderhit = false)
    {
        var stopwatch = Stopwatch.StartNew();

        // Kept for the "ponder" hint: the second move of the last full PV is
        // the opponent reply we expect - the GUI needs it to ponder at all.
        Move[] lastPv = [];

        // One "info" line per completed depth (standard UCI progress output).
        // SynchronousProgress guarantees the lines are written before "bestmove".
        var progress = new SynchronousProgress(p =>
        {
            lastPv = p.Pv;
            // Kept for the exception handler in RunSearch; see _bestSoFar.
            if (p.BestMove != Move.None)
                _bestSoFar = p.BestMove;
            // Recorded per ITERATION rather than when the ponder search returns:
            // ponderhit cancels it, and the relaunch would then race the losing
            // thread's final write.
            if (isPonder)
            {
                _ponderDepth = p.Depth;
                _ponderMove = p.BestMove;
                _ponderPv = p.Pv;
            }
            long ms = Math.Max(1, stopwatch.ElapsedMilliseconds);
            long nps = p.NodesSearched * 1000 / ms;
            // Mate scores go out as "score mate N" (moves, signed) per UCI;
            // reporting them as huge cp values confuses GUI eval displays
            // and adjudication.
            string score = FormatUciScore(p.Score);
            _output.WriteLine(
                $"info depth {p.Depth} score {score} nodes {p.NodesSearched} time {ms} nps {nps} hashfull {_engine.HashFull} tbhits {_engine.TbHits} pv {string.Join(' ', p.Pv)}");
        });

        // The search gets its own copy: an exception in the middle of the tree
        // leaves that copy half-made, and _board stays at the root for the
        // fallback move in RunSearch.
        var result = _engine.FindBestMove(_board.Clone(), limits, token, progress);

        // The relaunch searched the position the ponder had already settled. If
        // it came back far shallower AND disagrees, it is answering from a
        // budget the pondered time already spent, and the deeper answer wins.
        if (fromPonderhit && _ponderMove != Move.None
            && result.BestMove != _ponderMove
            && _ponderDepth > result.Depth + PonderTrustMargin)
        {
            _output.WriteLine($"info string keeping the pondered move {_ponderMove} "
                            + $"(depth {_ponderDepth}) over {result.BestMove} "
                            + $"(depth {result.Depth}): the relaunch had no clock left");
            result = result with { BestMove = _ponderMove };
        }

        // Ponder/infinite search that finished on its own (e.g. a forced
        // mate): park here until the GUI sends "stop" (-> answer below) or
        // "ponderhit"/new position (-> cancelled with bestmove suppressed).
        // Answering early violates UCI and desyncs the GUI.
        bool park = waitForStop && !token.IsCancellationRequested;

        // A ponder search that was CONVERTED by "ponderhit" is no longer a
        // ponder search: it owns the clock and it owes the GUI the answer, so
        // it must not park. Publishing completion under the same gate the
        // conversion takes is what stops the two from both deciding - the
        // search finishing one instruction before the ponderhit arrives would
        // otherwise park forever on a converted search, or answer twice.
        if (isPonder)
        {
            lock (_ponderGate)
            {
                _ponderSearchDone = true;
                if (_ponderConverted)
                    park = false;
            }
        }

        if (park)
        {
            LogLine("--", "ponder/infinite search self-finished, parked until stop/ponderhit");
            token.WaitHandle.WaitOne();
        }

        // A ponder search converted by "ponderhit" must stay silent: its only
        // job was warming the TT; the relaunched timed search answers.
        if (_suppressBestmove)
        {
            LogLine("--", "search finished with bestmove suppressed");
            return;
        }

        if (result.BestMove == Move.None)
        {
            _output.WriteLine("bestmove 0000"); // UCI: "no move" (mate/stalemate).
            return;
        }

        // "bestmove X ponder Y": Y is the predicted opponent reply. The PV
        // provides it when it starts with the returned best move (a
        // soft-stopped partial iteration may have improved past the last
        // completed PV). When it does not, predict ANY legal reply instead of
        // omitting the hint: Arena's Permanent Brain stalls its whole game
        // controller on a bare bestmove - it waits forever for the ponder
        // position, the engine's clock runs out, and not even a new game
        // recovers until the engine process is restarted (seen in the
        // 2026-07-14 traffic log). A wrong prediction is harmless: a ponder
        // miss is just stop -> discard -> fresh go.
        Move ponderHint = lastPv.Length >= 2 && lastPv[0] == result.BestMove
            ? lastPv[1]
            : Move.None;
        // The move played is not the head of the last printed PV in about one
        // move in ten: the Lazy SMP vote chose another worker's move, or the
        // pondered move was kept over a shallow relaunch. The first legal reply
        // used there predicted almost nothing (ponder hit 1.7% against 50.7%,
        // measured 2026-09-25 over 959 bot moves). The pondered PV when its move
        // is the one played, then the reply the shared table stores after the
        // move played, as the reference does; any legal reply only last.
        if (ponderHint == Move.None && fromPonderhit
            && _ponderPv.Length >= 2 && _ponderPv[0] == result.BestMove)
        {
            ponderHint = _ponderPv[1];
        }
        if (ponderHint == Move.None)
        {
            _board.MakeMove(result.BestMove);
            var replies = MoveGenerator.GenerateLegalMoves(_board);
            Move tableReply = _engine.TableMove(_board);
            if (tableReply != Move.None && replies.Contains(tableReply))
                ponderHint = tableReply;
            else if (replies.Count > 0)
                ponderHint = replies[0];
            _board.UnmakeMove();
        }
        _output.WriteLine(ponderHint == Move.None
            ? $"bestmove {result.BestMove}"
            : $"bestmove {result.BestMove} ponder {ponderHint}");
    }

    // How much contempt this game actually gets.
    //
    // A FLAT contempt is the wrong shape, measured 2026-09-16 over a 141-game
    // round-robin against three outside engines with the same binary on both
    // arms, Contempt 25 against Contempt 0:
    //
    //     Nalwald 3283 (weakest)   33.3% -> 50.0%   (+16.7)
    //     Rice 3394                35.4% -> 39.6%   ( +4.2)
    //     Iris 3405 (strongest)    36.4% -> 25.0%   (-11.4)
    //
    // Each cell is noisy at ~24 games, but the ORDER is monotone in the
    // opponent's strength and it is the order theory predicts: refusing draws
    // pays against opponents you outplay and costs against opponents you do
    // not. So the scale follows the rating gap instead of being a constant.
    //
    // Zero own rating (the default) means "no scaling", which reproduces the
    // flat behaviour exactly; an unknown opponent rating does the same, since
    // guessing is worse than not scaling. The gap reaches full contempt at
    // +100, which is the band the bot's own measured problem lives in - it
    // scores 50% with 80% draws against opponents within 50 points or below.
    // Never negative: being happy to draw when outrated is a different bet and
    // it has not been measured.
    private int EffectiveContempt()
        => ScaleContempt(_options.Contempt, _options.ContemptOwnRating, _options.OpponentRating);

    // Split out as a pure function so the scaling can be tested without
    // driving a whole UCI session.
    internal static int ScaleContempt(int contempt, int ownRating, int? opponentRating)
    {
        if (contempt == 0 || ownRating <= 0 || opponentRating is not int opp)
            return contempt;

        int gap = ownRating - opp;
        if (gap <= 0)
            return 0;
        return contempt * Math.Min(gap, 100) / 100;
    }

    // 'ponderElapsedMs' (ponderhit relaunch only, default 0): how long the
    // preceding ponder search actually ran. Bug fixed 2026-09-18 (audit
    // find): wtime/btime below come straight from 'tokens', which for a
    // ponderhit relaunch is the ORIGINAL "go ponder ..." command's tokens,
    // snapshotted before the ponder started. Our own clock genuinely does
    // not move during a ponder (it is the opponent's turn), so 'time' needs
    // no correction, but the OPPONENT'S clock has been ticking down for
    // real for 'ponderElapsedMs' the whole time - oppTime below was stale by
    // that amount for as long as this fix did not exist, systematically
    // overstating the opponent's remaining clock right after every
    // ponderhit and under-firing ClockLead (or spuriously firing
    // ClockDeficitBrake) for however long the ponder ran.
    //
    // 'root' (PonderInPlace only): the side to move and move number of the
    // position "go ponder" was sent for. The in-place conversion runs on the
    // UCI thread while a single-threaded search is making and unmaking moves
    // on _board itself, so _board then describes whichever node the search is
    // in, and the budget could be read off the wrong clock.
    internal SearchLimits ParseLimits(string[] tokens, long ponderElapsedMs = 0,
                                      (Color Side, int Fullmove)? root = null)
    {
        Color side = root?.Side ?? _board.SideToMove;
        int fullmove = root?.Fullmove ?? _board.FullmoveNumber;

        // Reads the numeric value following a keyword ("wtime 60000" -> 60000).
        long? Value(string keyword)
        {
            int i = Array.IndexOf(tokens, keyword);
            return i != -1 && i + 1 < tokens.Length && long.TryParse(tokens[i + 1], out long v) ? v : null;
        }

        if (Array.IndexOf(tokens, "infinite") != -1)
            return SearchLimits.Unlimited(); // Runs until "stop".

        long? requestedDepth = Value("depth");
        long? requestedNodes = Value("nodes");
        long? moveTime = Value("movetime");

        // Clock mode: the TimeManager turns remaining time + increment into a
        // soft/hard budget, discounting MoveOverhead for GUI latency.
        // "movestogo N" (classical time controls) tightens the budget to the
        // moves left until the next time control.
        long? myTime = side == Color.White ? Value("wtime") : Value("btime");
        SearchLimits limits = SearchLimits.Unlimited();
        bool hasLimit = false;
        if (myTime is long time)
        {
            long inc = (side == Color.White ? Value("winc") : Value("binc")) ?? 0;
            int? movesToGo = Value("movestogo") is long mtg
                ? (int)Math.Clamp(mtg, 1, int.MaxValue)
                : null;
            // Game ply (halfmoves elapsed) drives the optimum-time curve: the
            // engine spends a growing share of its clock as the game advances.
            int gamePly = 2 * (fullmove - 1) + (side == Color.Black ? 1 : 0);
            // ClockLead (2026-09-07, from a user observation): when this side
            // holds more clock than the opponent, the optimum grows by the
            // ratio of the two clocks. A scale above 100 also widens the two
            // sustainability rails of TimeManager by the same ratio; the hard
            // maximum itself is not scaled, so the budget stays bounded by our
            // own clock and the extra spend comes out of a lead we have. With
            // equal clocks the budget is exactly what it was.
            //
            // REVISED 2026-09-17: the cap was 2.0, sized from bullet/blitz bot
            // games where the median lead was 1.5x-2x. A real classical game
            // (FJW7GJCP, 1800+10) reached a 9x-15x lead (30:42 vs 2:04 at one
            // point) and the cap threw away everything past 2x, so the spend
            // per move tracked the UNSCALED formula almost exactly (~78-110s,
            // matching a hand computation of optScale with no lead applied at
            // all) despite the opponent being nearly out of clock. Raised to
            // 6.0 - the same order of magnitude as this file's own maxScale
            // ceilings a few lines below (Math.Min(7.0, ...) and
            // Math.Min(6.3, ...)) - so a genuinely large lead can actually be
            // spent instead of silently discarded past 2x.
            int scalePercent = _options.TimeScale;
            long? oppTime = side == Color.White ? Value("btime") : Value("wtime");
            if (ponderElapsedMs > 0 && oppTime is long oppRaw)
                oppTime = Math.Max(0, oppRaw - ponderElapsedMs);
            if (_options.ClockLead && oppTime is long opp && opp > 0 && time > opp)
            {
                double lead = Math.Min(6.0, time / (double)opp);
                scalePercent = (int)Math.Round(scalePercent * lead);
            }
            // ClockDeficitBrake (12-09, shipped ON by default since - this
            // comment was stale, caught 2026-09-18 during an audit that
            // almost re-flagged an already-shipped feature as an untested
            // candidate): the symmetric
            // case ClockLead never covered - when this side holds LESS clock
            // than the opponent, shrink the optimum by the same ratio, capped
            // at half. The hard maximum and sustainability rails are untouched
            // exactly as with ClockLead; only the target share shrinks, so a
            // brief deficit against a sharp opponent does not compound move
            // after move with nothing pulling back.
            else if (_options.ClockDeficitBrake && oppTime is long opp2 && opp2 > 0 && time < opp2)
            {
                double deficit = Math.Max(0.5, time / (double)opp2);
                scalePercent = (int)Math.Round(scalePercent * deficit);
            }
            limits = TimeManager.FromClock(time, inc, _options.MoveOverhead, movesToGo, gamePly,
                                           scalePercent, halfMax: _options.ClockOptimumHalfMax);
            hasLimit = true;
        }

        // Every supplied constraint narrows the same limit object. This is
        // important for tournament GUIs, which routinely add a safety depth
        // or node cap to normal clock parameters.
        if (moveTime is long milliseconds)
        {
            long budget = Math.Max(1, milliseconds);
            limits = limits with
            {
                HardTimeMs = Math.Min(limits.HardTimeMs, budget),
                SoftTimeMs = Math.Min(limits.SoftTimeMs, budget),
                // A movetime that binds the deadline is spent as a movetime,
                // exactly as before ClockManaged existed; one that does not
                // leaves the clock budget, and its mode, as they were.
                ClockManaged = limits.ClockManaged && budget >= limits.HardTimeMs,
            };
            hasLimit = true;
        }

        if (requestedDepth is long depth)
        {
            limits = limits with { MaxDepth = (int)Math.Clamp(depth, 1, int.MaxValue) };
            hasLimit = true;
        }

        if (requestedNodes is long nodes)
        {
            limits = limits with { MaxNodes = Math.Max(1, nodes) };
            hasLimit = true;
        }

        return hasLimit ? limits : SearchLimits.Depth(_engine.DefaultDepth);
    }

    // IProgress<T> implementation that invokes the callback on the calling
    // thread. The standard Progress<T> class posts to a SynchronizationContext
    // (or the thread pool), which could emit "info" lines AFTER "bestmove";
    // UCI GUIs expect them before.
    private sealed class SynchronousProgress(Action<SearchProgress> callback) : IProgress<SearchProgress>
    {
        public void Report(SearchProgress value) => callback(value);
    }
}
