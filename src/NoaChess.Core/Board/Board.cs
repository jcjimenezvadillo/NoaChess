namespace NoaChess.Core;

// Represents a complete chess position and is THE SINGLE SOURCE OF TRUTH for
// the game state across the whole application (GUI, engine and UCI share the
// same instance or copies of it; nobody keeps a parallel board).
//
// Dual internal representation:
// - Bitboards per color and piece type: fast for move generation.
// - "Mailbox" (array of 64 piece types): fast to answer "which piece is on
//   this square?" without scanning the 12 bitboards.
// Both structures are kept in sync at all times.
//
// MakeMove/UnmakeMove are incremental: UnmakeMove restores EXACTLY the
// previous state (including the Zobrist hash) using an undo stack. This is
// essential for the engine search, which makes and unmakes millions of moves
// on the same object without cloning it.
public sealed class Board
{
    // FEN of the standard starting position.
    public const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    // Bitboard per [color, pieceType]: where the white pawns are, etc.
    // FLAT, not ulong[2,6]. Pieces() sits in the innermost loop of move
    // generation, attack detection and move ordering; .NET's multi-dimensional
    // arrays bounds-check each rank separately and cannot use the
    // single-dimension fast addressing. Layout: colour * PieceTypeCount + type.
    private const int PieceTypeCount = 6;
    private readonly ulong[] _pieces = new ulong[2 * PieceTypeCount];

    private static int PieceIndex(Color color, PieceType type)
        => ((int)color * PieceTypeCount) + (int)type;

    // Bitboard with all the pieces of each color (union of the 6 above).
    private readonly ulong[] _occupancy = new ulong[2];

    // Mailbox: piece type on each square (None if empty).
    // The color is deduced by consulting _occupancy.
    private readonly PieceType[] _mailbox = new PieceType[64];

    // Undo stack for UnmakeMove. Each entry stores everything MakeMove cannot
    // reconstruct on its own (captured piece, previous rights...).
    //
    // An array and a count, not a Stack<UndoInfo>: the repetition scans walk
    // this history at nearly every search node with a non-zero fifty-move
    // clock, and Stack<T>'s enumerator copies the whole frame and re-checks its
    // version on every step. Indexing reads only the field the scan asks for.
    // The capacity holds a long game plus the deepest search without growing.
    private UndoInfo[] _history = new UndoInfo[512];
    private int _historyCount;

    // The Zobrist keys of the same frames, kept in their own array. The
    // repetition scan reads nothing else, and packing the keys makes it touch
    // 8 bytes per ply instead of a whole 32-byte frame.
    private ulong[] _historyKeys = new ulong[512];

    // Index of the newest null-move frame, or -1 when the reversible history
    // holds none. A null move is not part of the legal game, so no repetition
    // scan may cross it; the index turns that boundary into a loop bound
    // instead of a per-frame test. Nested null moves save the previous value.
    private int _lastNullIndex = -1;
    private int[] _nullFrames = new int[MaxNestedNullMoves];
    private int _nullFrameCount;

    private const int MaxNestedNullMoves = 64;

    // Cached answer of IsInCheck; every position change resets it.
    private const byte CheckUnknown = 0;
    private const byte InCheckNo = 1;
    private const byte InCheckYes = 2;
    private byte _checkState;

    public Color SideToMove { get; private set; }
    public CastlingRights CastlingRights { get; private set; }

    // Square where an en passant capture would be possible, or Squares.None.
    public int EnPassantSquare { get; private set; } = Squares.None;

    // Half-moves since the last capture or pawn move (fifty-move rule).
    public int HalfmoveClock { get; private set; }

    // Full move number; starts at 1 and increases after every black move.
    public int FullmoveNumber { get; private set; } = 1;

    // Zobrist hash of the position, maintained incrementally.
    public ulong ZobristKey { get; private set; }

    // Zobrist hash of the PAWNS only (both colors), maintained incrementally.
    // Pawn structure changes rarely compared to piece placement, so an
    // evaluation term that depends only on pawns can be cached under this key
    // and hit almost always (see the engine's pawn hash table).
    public ulong PawnZobristKey { get; private set; }

    // Partial Zobrist keys over subsets of the material, maintained on the same
    // incremental path as the full key (v4.3.0). They exist so the search can
    // key SEPARATE correction histories on different structural signals: a
    // systematic evaluator bias that follows the minor pieces recurs across
    // positions whose pawns differ, and vice versa. One key per subset lets
    // each table generalise over exactly what it should and nothing else.
    public ulong MinorZobristKey { get; private set; }   // knights + bishops, both colours
    public ulong MajorZobristKey { get; private set; }   // rooks + queens, both colours

    // Non-pawn material of ONE side (kings included). Indexed by colour, so an
    // asymmetric bias - "this evaluator misjudges White's piece placement" -
    // has somewhere to live that a colour-blind key would average away.
    private readonly ulong[] _nonPawnZobristKeys = new ulong[2];
    public ulong NonPawnZobristKey(Color color) => _nonPawnZobristKeys[(int)color];

    // Data that MakeMove stores so UnmakeMove can restore the exact state.
    private readonly struct UndoInfo(Move move, PieceType captured, CastlingRights castling,
                                     int enPassant, int halfmove, ulong zobrist)
    {
        public readonly Move Move = move;
        public readonly PieceType CapturedPiece = captured;
        public readonly CastlingRights CastlingRights = castling;
        public readonly int EnPassantSquare = enPassant;
        public readonly int HalfmoveClock = halfmove;
        public readonly ulong ZobristKey = zobrist;
    }

    // Pushes one frame. A null move (Move.None) also becomes the new boundary
    // for the repetition scans, remembering the boundary it hides.
    private void PushHistory(Move move, PieceType captured, CastlingRights castling,
                             int enPassant, int halfmove, ulong zobrist)
    {
        if (_historyCount == _history.Length)
            GrowHistory();

        if (move == Move.None)
        {
            if (_nullFrameCount == _nullFrames.Length)
                Array.Resize(ref _nullFrames, _nullFrames.Length * 2);
            _nullFrames[_nullFrameCount++] = _lastNullIndex;
            _lastNullIndex = _historyCount;
        }

        _historyKeys[_historyCount] = zobrist;
        _history[_historyCount++] = new UndoInfo(move, captured, castling,
                                                 enPassant, halfmove, zobrist);
    }

    private void GrowHistory()
    {
        Array.Resize(ref _history, _history.Length * 2);
        Array.Resize(ref _historyKeys, _historyKeys.Length * 2);
    }

    // Pops the newest frame. Restoring the null-move boundary is the mirror of
    // pushing it: a null frame is always the newest one when it is undone.
    private ref UndoInfo PopHistory()
    {
        int index = --_historyCount;
        if (index == _lastNullIndex)
            _lastNullIndex = _nullFrames[--_nullFrameCount];
        return ref _history[index];
    }

    // Cuckoo-hash entry for a reversible non-pawn move. The key is the exact
    // Zobrist delta produced by moving one coloured piece between the two
    // squares and changing the side to move. The strict-between mask rejects
    // a slider whose return path is blocked in the current position.
    private readonly struct RepetitionMove(ulong key, Move move, ulong between)
    {
        public readonly ulong Key = key;
        public readonly Move Move = move;
        public readonly ulong Between = between;
    }

    private const int RepetitionCuckooSize = 8192;

    // Masks used to update castling rights after each move.
    // Idea: each square has a mask of the rights that SURVIVE if something
    // moves from/to it. E.g.: moving anything from e1 (white king) removes
    // both white castles; moving from / capturing on h1 removes white short castle.
    private static readonly CastlingRights[] CastlingMask = BuildCastlingMasks();

    // Every geometrically possible reversible move (all non-pawns, both
    // colours) indexed by either of two hashes of its Zobrist delta. Built once
    // at startup; the 3668 entries and table size are the reference layout.
    private static readonly RepetitionMove[] RepetitionCuckoo = BuildRepetitionCuckoo();

    private static CastlingRights[] BuildCastlingMasks()
    {
        var masks = new CastlingRights[64];
        Array.Fill(masks, CastlingRights.All);
        masks[Squares.Parse("a1")] &= ~CastlingRights.WhiteQueenSide;
        masks[Squares.Parse("h1")] &= ~CastlingRights.WhiteKingSide;
        masks[Squares.Parse("e1")] &= ~(CastlingRights.WhiteKingSide | CastlingRights.WhiteQueenSide);
        masks[Squares.Parse("a8")] &= ~CastlingRights.BlackQueenSide;
        masks[Squares.Parse("h8")] &= ~CastlingRights.BlackKingSide;
        masks[Squares.Parse("e8")] &= ~(CastlingRights.BlackKingSide | CastlingRights.BlackQueenSide);
        return masks;
    }

    private static RepetitionMove[] BuildRepetitionCuckoo()
    {
        var table = new RepetitionMove[RepetitionCuckooSize];
        int count = 0;

        for (int c = 0; c < 2; c++)
        {
            for (int p = (int)PieceType.Knight; p <= (int)PieceType.King; p++)
            {
                PieceType type = (PieceType)p;
                for (int from = 0; from < 64; from++)
                {
                    ulong attacks = type switch
                    {
                        PieceType.Knight => Attacks.Knight(from),
                        PieceType.Bishop => Attacks.Bishop(from, 0),
                        PieceType.Rook => Attacks.Rook(from, 0),
                        PieceType.Queen => Attacks.Queen(from, 0),
                        _ => Attacks.King(from)
                    };

                    // Store one direction only. The Zobrist delta is identical
                    // in reverse and the between-squares mask is symmetric.
                    for (int to = from + 1; to < 64; to++)
                    {
                        if (!Bitboard.IsSet(attacks, to))
                            continue;

                        ulong key = Zobrist.PieceKeys[Zobrist.PieceKey(c, p, from)]
                                  ^ Zobrist.PieceKeys[Zobrist.PieceKey(c, p, to)]
                                  ^ Zobrist.SideToMoveKey;
                        var displaced = new RepetitionMove(
                            key, new Move(from, to, MoveFlag.Quiet),
                            StrictBetweenMask(from, to));
                        int slot = RepetitionHash1(key);

                        while (true)
                        {
                            RepetitionMove victim = table[slot];
                            table[slot] = displaced;
                            displaced = victim;

                            if (displaced.Move == Move.None)
                                break;

                            int h1 = RepetitionHash1(displaced.Key);
                            slot = slot == h1 ? RepetitionHash2(displaced.Key) : h1;
                        }

                        count++;
                    }
                }
            }
        }

        // A changed attack table or piece enumeration would silently make the
        // lookup incomplete, so fail at startup instead of missing cycles.
        if (count != 3668)
            throw new InvalidOperationException($"Expected 3668 reversible moves, got {count}");

        return table;
    }

    private static int RepetitionHash1(ulong key) => (int)(key & 0x1FFF);
    private static int RepetitionHash2(ulong key) => (int)((key >> 16) & 0x1FFF);

    // Squares strictly between two aligned endpoints. Knights return an empty
    // mask; adjacent kings and adjacent sliders naturally do too. The table
    // lives in Attacks so the move generator's pin test reads the same set.
    private static ulong StrictBetweenMask(int from, int to) => Attacks.Between(from, to);

    // Creates a board with the standard starting position.
    public Board() => Fen.Load(this, StartFen);

    // Creates a board from a FEN string.
    public Board(string fen) => Fen.Load(this, fen);

    // ---------- Queries ----------

    public PieceType PieceTypeAt(int square) => _mailbox[square];

    // Color of the piece on the square. Only valid if the square is not empty.
    public Color ColorAt(int square) =>
        Bitboard.IsSet(_occupancy[(int)Color.White], square) ? Color.White : Color.Black;

    public bool IsEmpty(int square) => _mailbox[square] == PieceType.None;

    public ulong Pieces(Color color, PieceType type) => _pieces[PieceIndex(color, type)];
    public ulong Occupancy(Color color) => _occupancy[(int)color];
    public ulong AllOccupancy => _occupancy[0] | _occupancy[1];

    // Square where the king of the given color is.
    public int KingSquare(Color color) => Bitboard.Lsb(_pieces[PieceIndex(color, PieceType.King)]);

    // True if the side to move is in check. The answer is remembered until the
    // position changes: a parent that asks whether its move gives check and the
    // child that asks whether it is in check share one attack test.
    public bool IsInCheck()
    {
        byte state = _checkState;
        if (state == CheckUnknown)
            _checkState = state = IsSquareAttacked(KingSquare(SideToMove), OppositeColor(SideToMove))
                ? InCheckYes : InCheckNo;
        return state == InCheckYes;
    }

    // Pieces of the side to move that stand alone between their own king and an
    // enemy slider on its line.
    public ulong PinnedPieces()
    {
        Color us = SideToMove;
        int king = KingSquare(us);
        ulong ours = _occupancy[(int)us];
        ulong occupied = AllOccupancy;
        int side = (int)OppositeColor(us) * PieceTypeCount;
        ulong queens = _pieces[side + (int)PieceType.Queen];
        ulong snipers = (Attacks.Rook(king, 0) & (_pieces[side + (int)PieceType.Rook] | queens))
                      | (Attacks.Bishop(king, 0) & (_pieces[side + (int)PieceType.Bishop] | queens));

        ulong pinned = 0;
        while (snipers != 0)
        {
            ulong blockers = Attacks.Between(king, Bitboard.PopLsb(ref snipers)) & occupied;
            if (blockers != 0 && (blockers & (blockers - 1)) == 0)
                pinned |= blockers & ours;
        }
        return pinned;
    }

    // Origin squares whose pseudo-legal moves can leave the own king attacked:
    // every square when in check, otherwise the king and the pinned pieces.
    // Never zero, so a caller can use zero for "not computed yet". 'inCheck'
    // must be IsInCheck() for this position.
    public ulong LegalityTestMask(bool inCheck)
        => inCheck ? ulong.MaxValue : PinnedPieces() | _pieces[PieceIndex(SideToMove, PieceType.King)];

    // False means the pseudo-legal 'move' is certainly legal: make it without
    // testing the king. 'testMask' is LegalityTestMask of the position BEFORE
    // the move. En passant removes a second piece, so it is always tested.
    public static bool NeedsLegalityTest(Move move, ulong testMask)
        => Bitboard.IsSet(testMask, move.From) || move.Flag == MoveFlag.EnPassant;

    public static Color OppositeColor(Color c) => c == Color.White ? Color.Black : Color.White;

    // FEN may publish the square crossed by a double pawn push even when no
    // opposing pawn can capture there. Such a square changes no legal move and
    // therefore must not change the position identity used for TT/repetition.
    // This is the same pseudo-legal capturer test used by the reference engine.
    private bool HasEnPassantCapturer(Color side, int square)
        => square != Squares.None
        && (Attacks.Pawn(OppositeColor(side), square)
            & _pieces[PieceIndex(side, PieceType.Pawn)]) != 0;

    // Is the square attacked by any piece of the given color?
    // Used to detect checks and to validate castling.
    //
    // Symmetry trick: instead of generating the attacks of every enemy piece,
    // we ask "if a knight stood on this square, would it reach an enemy
    // knight?" (and the same for each piece type). It is equivalent because
    // the attacks are symmetric, and much cheaper.
    public bool IsSquareAttacked(int square, Color byColor)
    {
        // One multiply for the whole method instead of one per piece type.
        int side = (int)byColor * PieceTypeCount;
        ulong occ = AllOccupancy;

        // Pawns: the table of the OPPOSITE color is used - a white pawn on
        // 'square' would attack upwards, therefore the black pawns attacking
        // 'square' sit exactly on those squares.
        if ((Attacks.Pawn(OppositeColor(byColor), square) & _pieces[side + (int)PieceType.Pawn]) != 0) return true;
        if ((Attacks.Knight(square) & _pieces[side + (int)PieceType.Knight]) != 0) return true;
        if ((Attacks.King(square) & _pieces[side + (int)PieceType.King]) != 0) return true;

        ulong queens = _pieces[side + (int)PieceType.Queen];
        ulong bishopLike = _pieces[side + (int)PieceType.Bishop] | queens;
        if ((Attacks.Bishop(square, occ) & bishopLike) != 0) return true;

        ulong rookLike = _pieces[side + (int)PieceType.Rook] | queens;
        if ((Attacks.Rook(square, occ) & rookLike) != 0) return true;

        return false;
    }

    // ---------- Low-level internal mutators ----------
    // They keep bitboards, mailbox and Zobrist hash in sync.

    // The three mutators update the boards and the partial keys and RETURN the
    // change of the full key: MakeMove applies it, UnmakeMove ignores it because
    // it restores the full key from the undo record.
    private ulong PutPiece(Color color, PieceType type, int square)
    {
        ulong bb = Bitboard.SquareBB(square);
        _pieces[PieceIndex(color, type)] |= bb;
        _occupancy[(int)color] |= bb;
        _mailbox[square] = type;
        ulong key = Zobrist.PieceKeys[Zobrist.PieceKey((int)color, (int)type, square)];
        TogglePartialKeys(color, type, key);
        return key;
    }

    private ulong TakePiece(Color color, PieceType type, int square)
    {
        ulong bb = Bitboard.SquareBB(square);
        _pieces[PieceIndex(color, type)] &= ~bb;
        _occupancy[(int)color] &= ~bb;
        _mailbox[square] = PieceType.None;
        ulong key = Zobrist.PieceKeys[Zobrist.PieceKey((int)color, (int)type, square)];
        TogglePartialKeys(color, type, key);
        return key;
    }

    // Take plus put of the same piece in one update; 'to' must be empty.
    private ulong ShiftPiece(Color color, PieceType type, int from, int to)
    {
        ulong fromTo = Bitboard.SquareBB(from) | Bitboard.SquareBB(to);
        _pieces[PieceIndex(color, type)] ^= fromTo;
        _occupancy[(int)color] ^= fromTo;
        _mailbox[from] = PieceType.None;
        _mailbox[to] = type;
        ulong key = Zobrist.PieceKeys[Zobrist.PieceKey((int)color, (int)type, from)]
                  ^ Zobrist.PieceKeys[Zobrist.PieceKey((int)color, (int)type, to)];
        TogglePartialKeys(color, type, key);
        return key;
    }

    // XOR is its own inverse, so add and remove share one path: toggling a
    // piece's contribution is the same operation either way. Keeping it in a
    // single method is what stops the two sides from drifting apart, which for
    // an incrementally maintained hash is a bug that only shows up as
    // occasional wrong answers much later.
    private void TogglePartialKeys(Color color, PieceType type, ulong key)
    {
        if (type == PieceType.Pawn)
        {
            PawnZobristKey ^= key;
            return;
        }

        // Everything below is non-pawn material, kings included.
        _nonPawnZobristKeys[(int)color] ^= key;
        if (type is PieceType.Knight or PieceType.Bishop)
            MinorZobristKey ^= key;
        else if (type is PieceType.Rook or PieceType.Queen)
            MajorZobristKey ^= key;
    }

    // Deep copy of the entire position. Used to give each parallel search
    // thread (Lazy SMP) its OWN board: MakeMove/UnmakeMove mutate the board, so
    // threads must never share one. The static tables (castling masks,
    // repetition cuckoo) are read-only and stay shared.
    public Board Clone()
    {
        var copy = new Board();
        Array.Copy(_pieces, copy._pieces, _pieces.Length);
        Array.Copy(_occupancy, copy._occupancy, _occupancy.Length);
        Array.Copy(_mailbox, copy._mailbox, _mailbox.Length);

        // Rebuild the undo/repetition history. The arrays are already in
        // bottom-to-top order, so a straight copy preserves it; the null-move
        // boundary is part of that state and travels with it.
        if (copy._history.Length < _history.Length)
        {
            copy._history = new UndoInfo[_history.Length];
            copy._historyKeys = new ulong[_historyKeys.Length];
        }
        Array.Copy(_history, copy._history, _historyCount);
        Array.Copy(_historyKeys, copy._historyKeys, _historyCount);
        copy._historyCount = _historyCount;
        copy._lastNullIndex = _lastNullIndex;
        if (copy._nullFrames.Length < _nullFrames.Length)
            copy._nullFrames = new int[_nullFrames.Length];
        Array.Copy(_nullFrames, copy._nullFrames, _nullFrameCount);
        copy._nullFrameCount = _nullFrameCount;

        copy.SideToMove = SideToMove;
        copy.CastlingRights = CastlingRights;
        copy.EnPassantSquare = EnPassantSquare;
        copy.HalfmoveClock = HalfmoveClock;
        copy.FullmoveNumber = FullmoveNumber;
        copy.ZobristKey = ZobristKey;
        copy.PawnZobristKey = PawnZobristKey;
        copy.MinorZobristKey = MinorZobristKey;
        copy.MajorZobristKey = MajorZobristKey;
        copy._nonPawnZobristKeys[0] = _nonPawnZobristKeys[0];
        copy._nonPawnZobristKeys[1] = _nonPawnZobristKeys[1];
        return copy;
    }

    // ---------- Make / Unmake ----------

    // Executes a move (which must be pseudo-legal: produced by MoveGenerator).
    // It does not check legality regarding check; the legal generator does
    // that by making the move and verifying whether its own king is attacked.
    public void MakeMove(Move move)
    {
        Color us = SideToMove;
        Color them = OppositeColor(us);
        int from = move.From;
        int to = move.To;
        PieceType movingPiece = _mailbox[from];

        // In a normal capture the captured piece sits on 'to'; in an en
        // passant capture the captured pawn is elsewhere and is handled below.
        PieceType captured = move.Flag == MoveFlag.EnPassant ? PieceType.Pawn : _mailbox[to];

        _checkState = CheckUnknown;

        // Store everything needed to undo BEFORE touching anything.
        PushHistory(move, captured, CastlingRights, EnPassantSquare, HalfmoveClock, ZobristKey);

        // Remove the current en passant state from the hash; it will be re-added
        // with its new value at the end.
        if (HasEnPassantCapturer(us, EnPassantSquare))
            ZobristKey ^= Zobrist.EnPassantFileKeys[Squares.FileOf(EnPassantSquare)];

        // Fifty-move clock: it resets with captures and pawn moves.
        HalfmoveClock = (movingPiece == PieceType.Pawn || move.IsCapture) ? 0 : HalfmoveClock + 1;

        // By default the en passant square disappears; only a double pawn push creates one.
        EnPassantSquare = Squares.None;

        switch (move.Flag)
        {
            case MoveFlag.Quiet:
                ZobristKey ^= ShiftPiece(us, movingPiece, from, to);
                break;

            case MoveFlag.DoublePawnPush:
                ZobristKey ^= ShiftPiece(us, PieceType.Pawn, from, to);
                // The en passant square is the one between origin and destination.
                EnPassantSquare = (from + to) / 2;
                break;

            case MoveFlag.Capture:
                ZobristKey ^= TakePiece(them, captured, to)
                            ^ ShiftPiece(us, movingPiece, from, to);
                break;

            case MoveFlag.EnPassant:
                // The captured pawn is on the same file as 'to' but on the rank
                // of the capturing pawn (right "behind" the destination square).
                int capturedPawnSq = us == Color.White ? to - 8 : to + 8;
                ZobristKey ^= TakePiece(them, PieceType.Pawn, capturedPawnSq)
                            ^ ShiftPiece(us, PieceType.Pawn, from, to);
                break;

            case MoveFlag.KingCastle:
            case MoveFlag.QueenCastle:
                // The move encodes the KING's displacement (e1->g1 or e1->c1);
                // the rook is moved here as a side effect.
                (int rookFrom, int rookTo) = move.Flag == MoveFlag.KingCastle
                    ? (to + 1, to - 1)   // Rook from h1/h8 to f1/f8
                    : (to - 2, to + 1);  // Rook from a1/a8 to d1/d8
                ZobristKey ^= ShiftPiece(us, PieceType.King, from, to)
                            ^ ShiftPiece(us, PieceType.Rook, rookFrom, rookTo);
                break;

            default:
                // Promotions (with or without capture): the pawn disappears and
                // the promoted piece shows up on the destination square.
                if (move.IsCapture)
                    ZobristKey ^= TakePiece(them, captured, to);
                ZobristKey ^= TakePiece(us, PieceType.Pawn, from)
                            ^ PutPiece(us, move.PromotionPiece, to);
                break;
        }

        // Update the castling rights according to the touched squares.
        CastlingRights oldRights = CastlingRights;
        CastlingRights newRights = oldRights & CastlingMask[from] & CastlingMask[to];
        if (newRights != oldRights)
        {
            CastlingRights = newRights;
            ZobristKey ^= Zobrist.CastlingKeys[(int)oldRights] ^ Zobrist.CastlingKeys[(int)newRights];
        }

        // Re-insert the new en passant state into the hash.
        if (HasEnPassantCapturer(them, EnPassantSquare))
            ZobristKey ^= Zobrist.EnPassantFileKeys[Squares.FileOf(EnPassantSquare)];

        if (us == Color.Black)
            FullmoveNumber++;
        SideToMove = them;
        ZobristKey ^= Zobrist.SideToMoveKey;
    }

    // The key the position will most likely have after 'move', for prefetching
    // only: castling rights, a newly created en passant square, the castling
    // rook and the promoted piece are left out. A miss wastes one prefetch.
    public ulong PredictKey(Move move)
    {
        Color us = SideToMove;
        int from = move.From;
        int to = move.To;
        PieceType mover = _mailbox[from];
        ulong key = ZobristKey ^ Zobrist.SideToMoveKey
                  ^ Zobrist.PieceKeys[Zobrist.PieceKey((int)us, (int)mover, from)]
                  ^ Zobrist.PieceKeys[Zobrist.PieceKey((int)us, (int)mover, to)];
        PieceType captured = _mailbox[to];
        if (captured != PieceType.None)
            key ^= Zobrist.PieceKeys[Zobrist.PieceKey((int)OppositeColor(us), (int)captured, to)];
        if (HasEnPassantCapturer(us, EnPassantSquare))
            key ^= Zobrist.EnPassantFileKeys[Squares.FileOf(EnPassantSquare)];
        return key;
    }

    // Undoes the last move, restoring exactly the previous state.
    public void UnmakeMove()
    {
        ref UndoInfo undo = ref PopHistory();
        Move move = undo.Move;

        // The side that made the move is the opposite of the current one.
        Color us = OppositeColor(SideToMove);
        Color them = SideToMove;
        int from = move.From;
        int to = move.To;

        switch (move.Flag)
        {
            case MoveFlag.Quiet:
            case MoveFlag.DoublePawnPush:
                ShiftPiece(us, _mailbox[to], to, from);
                break;

            case MoveFlag.Capture:
                ShiftPiece(us, _mailbox[to], to, from);
                PutPiece(them, undo.CapturedPiece, to);
                break;

            case MoveFlag.EnPassant:
                ShiftPiece(us, PieceType.Pawn, to, from);
                int capturedPawnSq = us == Color.White ? to - 8 : to + 8;
                PutPiece(them, PieceType.Pawn, capturedPawnSq);
                break;

            case MoveFlag.KingCastle:
            case MoveFlag.QueenCastle:
                ShiftPiece(us, PieceType.King, to, from);
                (int rookFrom, int rookTo) = move.Flag == MoveFlag.KingCastle
                    ? (to + 1, to - 1)
                    : (to - 2, to + 1);
                ShiftPiece(us, PieceType.Rook, rookTo, rookFrom);
                break;

            default: // Promotions
                TakePiece(us, move.PromotionPiece, to);
                PutPiece(us, PieceType.Pawn, from);
                if (move.IsCapture)
                    PutPiece(them, undo.CapturedPiece, to);
                break;
        }

        // Restore the scalar state as it was. The hash is restored directly
        // from the saved copy (simpler and more foolproof than undoing every XOR).
        SideToMove = us;
        CastlingRights = undo.CastlingRights;
        EnPassantSquare = undo.EnPassantSquare;
        HalfmoveClock = undo.HalfmoveClock;
        ZobristKey = undo.ZobristKey;
        _checkState = CheckUnknown;
        if (us == Color.Black)
            FullmoveNumber--;
    }

    // ---------- Null move (for the engine's null-move pruning) ----------

    // "Passes the turn" without moving: only the side to move (and the en
    // passant square, which is no longer capturable) change. This is not a
    // legal chess move - the engine uses it as a search heuristic: "if I do
    // NOTHING and my position is still winning, this branch can be pruned".
    public void MakeNullMove()
    {
        PushHistory(Move.None, PieceType.None, CastlingRights,
                    EnPassantSquare, HalfmoveClock, ZobristKey);

        if (EnPassantSquare != Squares.None)
        {
            if (HasEnPassantCapturer(SideToMove, EnPassantSquare))
                ZobristKey ^= Zobrist.EnPassantFileKeys[Squares.FileOf(EnPassantSquare)];
            EnPassantSquare = Squares.None;
        }

        _checkState = CheckUnknown;

        // A null move is not a played half-move: the fifty-move clock stays
        // unchanged. It still forms a hard boundary for repetition scans.
        SideToMove = OppositeColor(SideToMove);
        ZobristKey ^= Zobrist.SideToMoveKey;
    }

    // Undoes a MakeNullMove (and nothing else - the two calls must pair up).
    public void UnmakeNullMove()
    {
        ref UndoInfo undo = ref PopHistory();
        SideToMove = OppositeColor(SideToMove);
        EnPassantSquare = undo.EnPassantSquare;
        HalfmoveClock = undo.HalfmoveClock;
        ZobristKey = undo.ZobristKey;
        _checkState = CheckUnknown;
    }

    // ---------- Repetition detection ----------

    // How many times the CURRENT position already occurred earlier in the
    // game (0 = first time). Only positions since the last irreversible move
    // (capture or pawn move) can repeat, so the scan is bounded by the
    // halfmove clock. Used for the threefold-repetition rule and by the
    // engine, which treats even a single repetition as a draw score.
    public int CountRepetitions()
    {
        // Both bounds of the scan are known before it starts: the fifty-move
        // clock limits how far back a repetition can reach, and a null move is
        // not part of the legal game history, so no repetition may cross it
        // even though its piece placement is unchanged.
        int oldest = OldestRepetitionFrame();
        ulong key = ZobristKey;
        ulong[] keys = _historyKeys;

        int count = 0;
        for (int i = _historyCount - 1; i >= oldest; i--)
            if (keys[i] == key)
                count++;
        return count;
    }

    // Same answer as CountRepetitions() >= 1, stopping at the first hit. Equal
    // positions are an even number of plies apart, and at least four.
    public bool IsRepeatedPosition()
    {
        if (HalfmoveClock < 4 || _historyCount < 4)
            return false;

        int oldest = OldestRepetitionFrame();
        ulong key = ZobristKey;
        ulong[] keys = _historyKeys;

        for (int i = _historyCount - 4; i >= oldest; i -= 2)
            if (keys[i] == key)
                return true;
        return false;
    }

    // The reference's repetition rule, distinguished from CountRepetitions by
    // WHERE the earlier occurrence lies. 'ply' is the distance from the search
    // root to the current position.
    //
    // A position that repeats one it reached earlier INSIDE the search
    // (distance < ply) is a draw: the side to move can force the cycle again.
    // A position that repeats one from the GAME history (at or before the root)
    // is not: the earlier occurrence is a fact, not a choice, and either side
    // may still deviate. Only a genuine threefold - the earlier occurrence had
    // itself already occurred - is a draw there.
    //
    // CountRepetitions makes no such distinction, and scoring every game-history
    // repetition as a draw has a cost in both directions: a winning engine sees
    // 0 wherever the opponent can steer back to an earlier position, so it
    // abandons plans it could still pursue by deviating later; a losing engine
    // credits itself with draws the opponent can refuse.
    public bool IsRepetition(int ply)
    {
        if (HalfmoveClock < 4 || _historyCount < 4)
            return false;

        int oldest = OldestRepetitionFrame();
        ulong key = ZobristKey;
        ulong[] keys = _historyKeys;

        // The same side to move sits an even number of plies back.
        for (int i = _historyCount - 2; i >= oldest; i -= 2)
        {
            if (keys[i] != key)
                continue;

            int distance = _historyCount - i;
            if (distance < ply)
                return true;

            // At or before the root: a draw only if that occurrence was itself
            // a repetition. Its reversible window is a prefix of ours (the
            // clock only counts up between them), so the same lower bound holds.
            for (int j = i - 2; j >= oldest; j -= 2)
                if (keys[j] == key)
                    return true;
            return false;
        }

        return false;
    }

    // Zobrist key of the position 'plies' moves back in the game history, or 0
    // when the history is shorter (or 'plies' is not positive).
    public ulong HistoryKeyBack(int plies) =>
        plies >= 1 && plies <= _historyCount ? _historyKeys[_historyCount - plies] : 0UL;

    // First frame index a repetition scan may look at. Frames below it are
    // either older than the fifty-move clock or behind a null move.
    private int OldestRepetitionFrame()
    {
        int clockBound = _historyCount - HalfmoveClock;
        int nullBound = _lastNullIndex + 1;
        return clockBound > nullBound ? clockBound : nullBound;
    }

    // True if ANY position in the reversible history since the last pawn
    // move, capture or null move has occurred before. Unlike CountRepetitions,
    // this also remembers a cycle after play has already moved on to a new
    // current position. The normal rule-50 window fits on the stack; only an
    // artificially long game continuing past 128 reversible plies allocates.
    public bool HasRepeated()
    {
        if (HalfmoveClock < 4 || _historyCount < 4)
            return false;

        int oldest = OldestRepetitionFrame();
        int capacity = _historyCount - oldest + 1;
        Span<ulong> keys = capacity <= 128
            ? stackalloc ulong[capacity]
            : new ulong[capacity];

        keys[0] = ZobristKey;
        _historyKeys.AsSpan(oldest, capacity - 1).CopyTo(keys[1..]);

        Span<ulong> visited = keys;
        visited.Sort();
        for (int i = 1; i < visited.Length; i++)
            if (visited[i] == visited[i - 1])
                return true;

        return false;
    }

    // True when the side to move has a reversible move that reaches a repeated
    // position. If the earlier occurrence lies strictly after the root
    // (distance < ply), a second occurrence is enough; at/before the root it
    // must itself already have occurred, producing a genuine threefold cycle.
    public bool HasUpcomingRepetition(int ply)
    {
        if (ply < 0)
            throw new ArgumentOutOfRangeException(nameof(ply));
        if (HalfmoveClock < 3 || _historyCount < 3)
            return false;

        // Frame at distance d back from the current position is at index
        // _historyCount - d. The scan may not reach past the oldest frame the
        // clock and the newest null move allow.
        int oldest = OldestRepetitionFrame();
        int top = _historyCount - 1;
        if (top < oldest)
            return false;

        ulong originalKey = ZobristKey;
        ulong other = originalKey ^ _historyKeys[top] ^ Zobrist.SideToMoveKey;

        for (int distance = 3; distance <= HalfmoveClock; distance += 2)
        {
            int middleIndex = _historyCount - (distance - 1);
            int earlierIndex = _historyCount - distance;
            if (earlierIndex < oldest)
                break;

            other ^= _historyKeys[middleIndex] ^ _historyKeys[earlierIndex] ^ Zobrist.SideToMoveKey;
            if (other != 0)
                continue;

            ulong earlierKey = _historyKeys[earlierIndex];
            ulong moveKey = originalKey ^ earlierKey;
            if (!TryGetRepetitionMove(moveKey, out RepetitionMove move)
                || (move.Between & AllOccupancy) != 0)
                continue;

            if (ply > distance
                || WasRepeatedBefore(earlierKey, distance, _history[earlierIndex].HalfmoveClock))
                return true;
        }

        return false;
    }

    private static bool TryGetRepetitionMove(ulong key, out RepetitionMove move)
    {
        move = RepetitionCuckoo[RepetitionHash1(key)];
        if (move.Move != Move.None && move.Key == key)
            return true;

        move = RepetitionCuckoo[RepetitionHash2(key)];
        return move.Move != Move.None && move.Key == key;
    }

    private bool WasRepeatedBefore(ulong key, int targetDistance, int reversiblePlies)
    {
        if (reversiblePlies < 4)
            return false;

        // Walk on from the frame the caller stopped at, keeping its own
        // reversible window; the null-move boundary still applies.
        int nullBound = _lastNullIndex + 1;
        for (int delta = 1; delta <= reversiblePlies; delta++)
        {
            int index = _historyCount - (targetDistance + delta);
            if (index < nullBound)
                break;
            if (delta >= 4 && (delta & 1) == 0 && _historyKeys[index] == key)
                return true;
        }

        return false;
    }

    // True if the side has any piece besides pawns and the king. Used by the
    // engine to avoid null-move pruning in king-and-pawn endgames, where
    // "zugzwang" (every move worsens the position) breaks its assumption.
    public bool HasNonPawnMaterial(Color color)
    {
        int side = (int)color * PieceTypeCount;
        return (_occupancy[(int)color]
                ^ _pieces[side + (int)PieceType.Pawn]
                ^ _pieces[side + (int)PieceType.King]) != 0;
    }

    // ---------- FEN support (internal use by the Fen class) ----------

    // Completely empties the board. Only the FEN parser uses it.
    internal void Clear()
    {
        Array.Clear(_pieces);
        Array.Clear(_occupancy);
        Array.Fill(_mailbox, PieceType.None);
        _historyCount = 0;
        _lastNullIndex = -1;
        _nullFrameCount = 0;
        SideToMove = Color.White;
        CastlingRights = CastlingRights.None;
        EnPassantSquare = Squares.None;
        HalfmoveClock = 0;
        FullmoveNumber = 1;
        ZobristKey = 0;
        PawnZobristKey = 0;
        MinorZobristKey = 0;
        MajorZobristKey = 0;
        _nonPawnZobristKeys[0] = 0;
        _nonPawnZobristKeys[1] = 0;
        _checkState = CheckUnknown;
    }

    internal void PlacePiece(Color color, PieceType type, int square)
    {
        ZobristKey ^= PutPiece(color, type, square);
        _checkState = CheckUnknown;
    }

    internal void SetState(Color sideToMove, CastlingRights castling, int enPassant,
                           int halfmove, int fullmove)
    {
        SideToMove = sideToMove;
        CastlingRights = castling;
        EnPassantSquare = enPassant;
        HalfmoveClock = halfmove;
        FullmoveNumber = fullmove;
        _checkState = CheckUnknown;

        // Hash components that do not depend on the pieces.
        if (sideToMove == Color.Black)
            ZobristKey ^= Zobrist.SideToMoveKey;
        ZobristKey ^= Zobrist.CastlingKeys[(int)castling];
        if (HasEnPassantCapturer(sideToMove, enPassant))
            ZobristKey ^= Zobrist.EnPassantFileKeys[Squares.FileOf(enPassant)];
    }
}
