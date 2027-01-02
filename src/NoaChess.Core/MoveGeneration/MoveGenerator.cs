namespace NoaChess.Core;

// Move generator.
//
// Two-phase strategy (the easiest to verify): generate PSEUDO-LEGAL moves
// (they follow piece movement rules but could leave the own king in check),
// then filter to LEGAL by making each move, checking whether the own king is
// attacked, and unmaking. Castling is fully validated at generation time
// because its conditions cannot be checked with a single make/unmake.
//
// Two APIs:
// - MoveList overloads: allocation-free, for hot paths (search, perft). The
//   caller owns a reusable MoveList per recursion level.
// - List<Move> overloads: convenience wrappers for cold paths (GUI, UCI,
//   game-over detection, tests).
//
// 'capturesOnly' generates just captures and promotions - what quiescence
// search needs - skipping all quiet-move work (a large share of search nodes
// are quiescence nodes).
public static class MoveGenerator
{
    // Ranks a pawn promotes from.
    private const ulong PromotionFromWhite = 0x00FF_0000_0000_0000UL;
    private const ulong PromotionFromBlack = 0x0000_0000_0000_FF00UL;

    // ---------- Cold-path conveniences ----------

    public static List<Move> GenerateLegalMoves(Board board)
    {
        var list = new MoveList();
        GenerateLegalMoves(board, list);
        var result = new List<Move>(list.Count);
        for (int i = 0; i < list.Count; i++)
            result.Add(list[i]);
        return result;
    }

    public static List<Move> GeneratePseudoLegalMoves(Board board)
    {
        var list = new MoveList();
        GeneratePseudoLegalMoves(board, list);
        var result = new List<Move>(list.Count);
        for (int i = 0; i < list.Count; i++)
            result.Add(list[i]);
        return result;
    }

    // Cold-path convenience for game-state checks. Unlike generating the
    // complete legal list it stops as soon as one legal move is found.
    public static bool HasLegalMove(Board board)
        => HasLegalMove(board, new MoveList());

    // ---------- Hot-path API ----------

    // Fills 'list' with every legal move for the side to move.
    public static void GenerateLegalMoves(Board board, MoveList list)
    {
        GeneratePseudoLegalMoves(board, list);

        if (list.Count == 0)
            return;

        // In-place legality filter: legal moves are compacted to the front.
        // Only the moves that can expose the king are made and tested.
        Color us = board.SideToMove;
        ulong testMask = board.LegalityTestMask(board.IsInCheck());
        int legalCount = 0;
        for (int i = 0; i < list.Count; i++)
        {
            Move move = list[i];
            if (!Board.NeedsLegalityTest(move, testMask))
            {
                list[legalCount++] = move;
                continue;
            }
            board.MakeMove(move);
            // After MakeMove it is the opponent's turn; check whether OUR king was left attacked.
            if (!board.IsSquareAttacked(board.KingSquare(us), board.SideToMove))
                list[legalCount++] = move;
            board.UnmakeMove();
        }
        list.Truncate(legalCount);
    }

    // Allocation-free early-exit probe for hot paths such as quiescence
    // stalemate detection. 'scratch' is overwritten and owned by the caller.
    public static bool HasLegalMove(Board board, MoveList scratch)
    {
        GeneratePseudoLegalMoves(board, scratch);
        Color us = board.SideToMove;

        // BACKWARDS on purpose. The generator appends in piece order - pawns,
        // knights, bishops, rooks, queens, king, castling - and every search
        // caller reaches this only to tell mate from stalemate, i.e. when the
        // side to move is IN CHECK. There a pawn or knight move is legal only
        // if it happens to block or capture the checker, while a king step out
        // of the attack usually is. Scanning from the end tries the king first
        // and returns on the first hit, instead of making and unmaking most of
        // the illegal moves before ever reaching it.
        //
        // This cannot change what the search sees: the result is a bool, so the
        // order in which the moves are tried is not observable.
        for (int i = scratch.Count - 1; i >= 0; i--)
        {
            board.MakeMove(scratch[i]);
            bool legal = !board.IsSquareAttacked(board.KingSquare(us), board.SideToMove);
            board.UnmakeMove();
            if (legal)
                return true;
        }

        return false;
    }

    // Exact one-sided stalemate test for a side that is NOT in check: true
    // means a legal move certainly exists, false means "not proven here" and
    // the caller must fall back to HasLegalMove. Never generates a move and
    // never touches the board.
    //
    // WHY. Quiescence asks "is this stalemate?" at every node where no capture
    // was made - most of its leaves - and HasLegalMove answers by generating
    // every pseudo-legal move and making them until one is legal. Almost every
    // position can be settled far cheaper: when the side to move is not in
    // check, any piece that is not pinned to its king has a legal move as soon
    // as it has a square to go to, and a king step to a free square nobody
    // attacks is legal too. Only positions where every mobile piece is pinned
    // and the king is boxed in fall through to the full generator, and those
    // are exactly the positions where the exact answer matters.
    //
    // The precondition is essential and the caller owns it: in check, a piece
    // that is not pinned may still have no legal move, and an adjacent square
    // can be attacked THROUGH the king's own square, which the attack test
    // below cannot see.
    public static bool HasEvidentLegalMove(Board board)
    {
        Color us = board.SideToMove;
        Color them = Board.OppositeColor(us);
        ulong ours = board.Occupancy(us);
        ulong theirs = board.Occupancy(them);
        ulong occupied = ours | theirs;
        ulong free = ~ours;
        int king = board.KingSquare(us);

        ulong movable = ours & ~board.PinnedPieces();

        // An unpinned knight or slider with any square that is not ours.
        ulong pieces = board.Pieces(us, PieceType.Knight) & movable;
        while (pieces != 0)
            if ((Attacks.Knight(Bitboard.PopLsb(ref pieces)) & free) != 0)
                return true;
        pieces = board.Pieces(us, PieceType.Bishop) & movable;
        while (pieces != 0)
            if ((Attacks.Bishop(Bitboard.PopLsb(ref pieces), occupied) & free) != 0)
                return true;
        pieces = board.Pieces(us, PieceType.Rook) & movable;
        while (pieces != 0)
            if ((Attacks.Rook(Bitboard.PopLsb(ref pieces), occupied) & free) != 0)
                return true;
        pieces = board.Pieces(us, PieceType.Queen) & movable;
        while (pieces != 0)
            if ((Attacks.Queen(Bitboard.PopLsb(ref pieces), occupied) & free) != 0)
                return true;

        // An unpinned pawn with an empty square ahead or an enemy piece on a
        // capture diagonal. Promotions are ordinary moves here; en passant is
        // left to the fallback, since its legality has its own special case.
        ulong pawns = board.Pieces(us, PieceType.Pawn) & movable;
        if (pawns != 0)
        {
            ulong pushes = us == Color.White ? pawns << 8 : pawns >> 8;
            if ((pushes & ~occupied) != 0)
                return true;
            ulong captures = us == Color.White
                ? ((pawns & ~Bitboard.FileA) << 7) | ((pawns & ~Bitboard.FileH) << 9)
                : ((pawns & ~Bitboard.FileA) >> 9) | ((pawns & ~Bitboard.FileH) >> 7);
            if ((captures & theirs) != 0)
                return true;
        }

        // A king step to a square that is not ours and not attacked. With the
        // king not in check, no enemy line can run through its own square, so
        // testing the destination on the current occupancy is exact.
        ulong steps = Attacks.King(king) & free;
        while (steps != 0)
            if (!board.IsSquareAttacked(Bitboard.PopLsb(ref steps), them))
                return true;

        return false;
    }

    // Fills 'list' with pseudo-legal moves (castling excepted: fully legal).
    // With capturesOnly=true only captures and promotions are produced.
    public static void GeneratePseudoLegalMoves(Board board, MoveList list, bool capturesOnly = false)
    {
        list.Clear();
        Color us = board.SideToMove;
        Color them = Board.OppositeColor(us);
        ulong ourPieces = board.Occupancy(us);
        ulong theirPieces = board.Occupancy(them);
        ulong occupied = board.AllOccupancy;

        // In captures-only mode every piece's targets are masked to enemy
        // pieces; quiet destinations are never even enumerated.
        ulong targetMask = capturesOnly ? theirPieces : ~ourPieces;

        GeneratePawnMoves(board, list, us, occupied, theirPieces, capturesOnly);

        AddJumperMoves(list, board.Pieces(us, PieceType.Knight), Attacks.KnightTable, targetMask, theirPieces);
        AddSliderMoves(list, board.Pieces(us, PieceType.Bishop), occupied, bishopLike: true, rookLike: false, targetMask, theirPieces);
        AddSliderMoves(list, board.Pieces(us, PieceType.Rook), occupied, bishopLike: false, rookLike: true, targetMask, theirPieces);
        AddSliderMoves(list, board.Pieces(us, PieceType.Queen), occupied, bishopLike: true, rookLike: true, targetMask, theirPieces);
        AddJumperMoves(list, board.Pieces(us, PieceType.King), Attacks.KingTable, targetMask, theirPieces);

        if (!capturesOnly)
            GenerateCastlingMoves(board, list, us);
    }

    // ---------- Staged-generation API (search hot path) ----------
    // The staged move picker serves the TT move first (no generation at all),
    // then captures, then quiet moves - so a node cut early never pays for the
    // moves it does not visit. These appenders do NOT clear the list.

    // Captures, promotions (all of them, quiet promotions included: they are
    // tactical) and en passant. Exactly what capturesOnly mode generates.
    public static void AppendCaptureMoves(Board board, MoveList list)
    {
        Color us = board.SideToMove;
        Color them = Board.OppositeColor(us);
        ulong theirPieces = board.Occupancy(them);
        ulong occupied = board.AllOccupancy;

        GeneratePawnMoves(board, list, us, occupied, theirPieces, capturesOnly: true);
        AddJumperMoves(list, board.Pieces(us, PieceType.Knight), Attacks.KnightTable, theirPieces, theirPieces);
        AddSliderMoves(list, board.Pieces(us, PieceType.Bishop), occupied, bishopLike: true, rookLike: false, theirPieces, theirPieces);
        AddSliderMoves(list, board.Pieces(us, PieceType.Rook), occupied, bishopLike: false, rookLike: true, theirPieces, theirPieces);
        AddSliderMoves(list, board.Pieces(us, PieceType.Queen), occupied, bishopLike: true, rookLike: true, theirPieces, theirPieces);
        AddJumperMoves(list, board.Pieces(us, PieceType.King), Attacks.KingTable, theirPieces, theirPieces);
    }

    // Quiet moves only: pushes (no promotions - the capture stage already
    // emitted those), piece moves to empty squares and castling.
    public static void AppendQuietMoves(Board board, MoveList list)
    {
        Color us = board.SideToMove;
        ulong occupied = board.AllOccupancy;
        ulong empty = ~occupied;

        // Pawn pushes, skipping promotion pushes (already generated). Only the
        // pawns with an empty square ahead are visited.
        bool white = us == Color.White;
        int pushDir = white ? 8 : -8;
        int startRank = white ? 1 : 6;
        ulong pawns = board.Pieces(us, PieceType.Pawn)
                    & (white ? ~(occupied >> 8) & ~PromotionFromWhite
                             : ~(occupied << 8) & ~PromotionFromBlack);
        Move[] moves = list.Moves;
        int count = list.Count;
        while (pawns != 0)
        {
            int from = Bitboard.PopLsb(ref pawns);
            moves[count++] = new Move(from, from + pushDir, MoveFlag.Quiet);
            if (Squares.RankOf(from) == startRank)
            {
                int twoUp = from + 2 * pushDir;
                if (!Bitboard.IsSet(occupied, twoUp))
                    moves[count++] = new Move(from, twoUp, MoveFlag.DoublePawnPush);
            }
        }
        list.Truncate(count);

        AddJumperMoves(list, board.Pieces(us, PieceType.Knight), Attacks.KnightTable, empty, 0);
        AddSliderMoves(list, board.Pieces(us, PieceType.Bishop), occupied, bishopLike: true, rookLike: false, empty, 0);
        AddSliderMoves(list, board.Pieces(us, PieceType.Rook), occupied, bishopLike: false, rookLike: true, empty, 0);
        AddSliderMoves(list, board.Pieces(us, PieceType.Queen), occupied, bishopLike: true, rookLike: true, empty, 0);
        AddJumperMoves(list, board.Pieces(us, PieceType.King), Attacks.KingTable, empty, 0);

        GenerateCastlingMoves(board, list, us);
    }

    // True when 'move' is a move this position's pseudo-legal generator would
    // emit - same piece rules, same flag encoding, castling fully validated.
    // Used to vet a TT move before making it without generating anything: a
    // Zobrist collision could otherwise hand the board a corrupting garbage
    // move. Must stay in exact agreement with the generators above (the fuzz
    // test in MoveGeneratorTests asserts set equality on random game paths).
    public static bool IsPseudoLegal(Board board, Move move)
    {
        if (move == Move.None)
            return false;

        Color us = board.SideToMove;
        Color them = Board.OppositeColor(us);
        int from = move.From;
        int to = move.To;
        ulong fromBB = Bitboard.SquareBB(from);
        ulong toBB = Bitboard.SquareBB(to);

        if ((board.Occupancy(us) & fromBB) == 0)
            return false;
        if ((board.Occupancy(us) & toBB) != 0)
            return false;

        PieceType piece = board.PieceTypeAt(from);
        MoveFlag flag = move.Flag;
        ulong occupied = board.AllOccupancy;
        ulong theirPieces = board.Occupancy(them);
        bool targetOccupied = (theirPieces & toBB) != 0;

        // Castling replicates the generator's fully-legal conditions.
        if (flag is MoveFlag.KingCastle or MoveFlag.QueenCastle)
        {
            if (piece != PieceType.King)
                return false;
            int kingSq = us == Color.White ? 4 : 60;
            if (from != kingSq || board.IsSquareAttacked(kingSq, them))
                return false;

            if (flag == MoveFlag.KingCastle)
            {
                CastlingRights right = us == Color.White
                    ? CastlingRights.WhiteKingSide : CastlingRights.BlackKingSide;
                return to == kingSq + 2
                    && (board.CastlingRights & right) != 0
                    && Bitboard.IsSet(board.Pieces(us, PieceType.Rook), kingSq + 3)
                    && !Bitboard.IsSet(occupied, kingSq + 1) && !Bitboard.IsSet(occupied, kingSq + 2)
                    && !board.IsSquareAttacked(kingSq + 1, them)
                    && !board.IsSquareAttacked(kingSq + 2, them);
            }

            CastlingRights qRight = us == Color.White
                ? CastlingRights.WhiteQueenSide : CastlingRights.BlackQueenSide;
            return to == kingSq - 2
                && (board.CastlingRights & qRight) != 0
                && Bitboard.IsSet(board.Pieces(us, PieceType.Rook), kingSq - 4)
                && !Bitboard.IsSet(occupied, kingSq - 1) && !Bitboard.IsSet(occupied, kingSq - 2)
                && !Bitboard.IsSet(occupied, kingSq - 3)
                && !board.IsSquareAttacked(kingSq - 1, them)
                && !board.IsSquareAttacked(kingSq - 2, them);
        }

        if (piece == PieceType.Pawn)
        {
            int pushDir = us == Color.White ? 8 : -8;
            int promoRank = us == Color.White ? 7 : 0;

            // Promotion flag if and only if the destination is the last rank.
            if (move.IsPromotion != (Squares.RankOf(to) == promoRank))
                return false;

            if (flag == MoveFlag.EnPassant)
            {
                int capturedPawnSq = us == Color.White ? to - 8 : to + 8;
                int expectedRank = us == Color.White ? 5 : 2;
                return board.EnPassantSquare != Squares.None
                    && to == board.EnPassantSquare
                    && Squares.RankOf(to) == expectedRank
                    && board.IsEmpty(to)
                    && (Attacks.Pawn(us, from) & toBB) != 0
                    && board.PieceTypeAt(capturedPawnSq) == PieceType.Pawn
                    && Bitboard.IsSet(board.Occupancy(them), capturedPawnSq);
            }

            if (move.IsCapture)
            {
                // Guard against undefined flag encodings (6, 7): a plain pawn
                // capture must carry exactly the Capture flag (promotion
                // captures carry 12-15 and pass IsPromotion above).
                if (!move.IsPromotion && flag != MoveFlag.Capture)
                    return false;
                return targetOccupied && (Attacks.Pawn(us, from) & toBB) != 0;
            }

            // Pushes: the destination (and the middle square for the double
            // push) must be empty and straight ahead.
            if (targetOccupied)
                return false;
            if (flag == MoveFlag.DoublePawnPush)
            {
                int startRank = us == Color.White ? 1 : 6;
                return Squares.RankOf(from) == startRank
                    && to == from + 2 * pushDir
                    && !Bitboard.IsSet(occupied, from + pushDir)
                    && !Bitboard.IsSet(occupied, to);
            }
            if (flag != MoveFlag.Quiet && !move.IsPromotion)
                return false;
            return to == from + pushDir && !Bitboard.IsSet(occupied, to);
        }

        // Non-pawn pieces only ever carry the Quiet or Capture flag.
        if (flag is not (MoveFlag.Quiet or MoveFlag.Capture))
            return false;
        if (move.IsCapture != targetOccupied)
            return false;

        ulong attacks = piece switch
        {
            PieceType.Knight => Attacks.Knight(from),
            PieceType.Bishop => Attacks.Bishop(from, occupied),
            PieceType.Rook => Attacks.Rook(from, occupied),
            PieceType.Queen => Attacks.Queen(from, occupied),
            PieceType.King => Attacks.King(from),
            _ => 0,
        };
        return (attacks & toBB) != 0;
    }

    // Knights and kings: their attack set depends only on the square, so it is
    // a plain table read.
    //
    // The table arrives as an ARRAY, not as a Func<int, ulong>. The delegate
    // version read the same table but paid an indirect, non-inlinable call for
    // every piece, on every generation call - and the sibling helper below
    // already documents that this file avoids exactly that kind of cost for
    // sliders. Emissions and their order are untouched.
    private static void AddJumperMoves(MoveList list, ulong pieces, ulong[] attackTable,
                                       ulong targetMask, ulong theirPieces)
    {
        Move[] moves = list.Moves;
        int count = list.Count;
        while (pieces != 0)
        {
            int from = Bitboard.PopLsb(ref pieces);
            ulong targets = attackTable[from] & targetMask;
            while (targets != 0)
            {
                int to = Bitboard.PopLsb(ref targets);
                bool isCapture = Bitboard.IsSet(theirPieces, to);
                moves[count++] = new Move(from, to, isCapture ? MoveFlag.Capture : MoveFlag.Quiet);
            }
        }
        list.Truncate(count);
    }

    // Sliders take the occupancy, so they get their own helper (avoiding a
    // closure allocation per call, which the Func-based helper would need).
    private static void AddSliderMoves(MoveList list, ulong pieces, ulong occupied,
                                       bool bishopLike, bool rookLike,
                                       ulong targetMask, ulong theirPieces)
    {
        Move[] moves = list.Moves;
        int count = list.Count;
        while (pieces != 0)
        {
            int from = Bitboard.PopLsb(ref pieces);
            ulong attacks = 0;
            if (bishopLike) attacks |= Attacks.Bishop(from, occupied);
            if (rookLike) attacks |= Attacks.Rook(from, occupied);

            ulong targets = attacks & targetMask;
            while (targets != 0)
            {
                int to = Bitboard.PopLsb(ref targets);
                bool isCapture = Bitboard.IsSet(theirPieces, to);
                moves[count++] = new Move(from, to, isCapture ? MoveFlag.Capture : MoveFlag.Quiet);
            }
        }
        list.Truncate(count);
    }

    private static void GeneratePawnMoves(Board board, MoveList list, Color us,
                                          ulong occupied, ulong theirPieces, bool capturesOnly)
    {
        // Pawns are the piece with the most special cases: single push, double
        // push, diagonal captures, en passant and promotion (which additionally
        // multiplies each move by 4: queen, rook, bishop, knight).
        bool white = us == Color.White;
        int pushDir = white ? 8 : -8;      // Square delta when advancing one rank.
        int startRank = white ? 1 : 6;     // Starting rank (allows the double push).
        int promoRank = white ? 7 : 0;     // Promotion rank.

        // Hoisted out of the per-pawn loop. The pawn attack table is JAGGED, so
        // Attacks.Pawn re-indexes by colour on every call - and the old code
        // called it TWICE per pawn whenever an en passant square was set, once
        // for the captures and once for the en passant test.
        ulong[] pawnAttacks = Attacks.PawnTable(us);

        // Every en passant condition except "does THIS pawn attack the square"
        // is independent of the pawn, so it is decided once per call instead of
        // once per pawn. Same moves: the per-pawn test below is the only part
        // that ever varied.
        int epSquare = board.EnPassantSquare;
        bool epAvailable = false;
        if (epSquare != Squares.None)
        {
            int capturedPawnSq = white ? epSquare - 8 : epSquare + 8;
            epAvailable = Squares.RankOf(epSquare) == (white ? 5 : 2)
                          && board.IsEmpty(epSquare)
                          && board.PieceTypeAt(capturedPawnSq) == PieceType.Pawn
                          && Bitboard.IsSet(theirPieces, capturedPawnSq);
        }

        ulong pawns = board.Pieces(us, PieceType.Pawn);
        if (capturesOnly)
        {
            // Only the pawns that can capture, take en passant or promote.
            ulong targets = theirPieces | (epAvailable ? Bitboard.SquareBB(epSquare) : 0UL);
            pawns &= white
                ? ((targets & ~Bitboard.FileH) >> 7) | ((targets & ~Bitboard.FileA) >> 9) | PromotionFromWhite
                : ((targets & ~Bitboard.FileA) << 7) | ((targets & ~Bitboard.FileH) << 9) | PromotionFromBlack;
        }

        while (pawns != 0)
        {
            int from = Bitboard.PopLsb(ref pawns);
            ulong attacks = pawnAttacks[from];

            // --- Pushes (promotions always generated: they are "tactical") ---
            int oneUp = from + pushDir;
            if (!Bitboard.IsSet(occupied, oneUp))
            {
                if (Squares.RankOf(oneUp) == promoRank)
                {
                    AddPromotions(list, from, oneUp, isCapture: false);
                }
                else if (!capturesOnly)
                {
                    list.Add(new Move(from, oneUp, MoveFlag.Quiet));

                    // Double push: only from the starting rank and with both squares free.
                    if (Squares.RankOf(from) == startRank)
                    {
                        int twoUp = from + 2 * pushDir;
                        if (!Bitboard.IsSet(occupied, twoUp))
                            list.Add(new Move(from, twoUp, MoveFlag.DoublePawnPush));
                    }
                }
            }

            // --- Captures (including capture promotions) ---
            ulong captures = attacks & theirPieces;
            while (captures != 0)
            {
                int to = Bitboard.PopLsb(ref captures);
                if (Squares.RankOf(to) == promoRank)
                    AddPromotions(list, from, to, isCapture: true);
                else
                    list.Add(new Move(from, to, MoveFlag.Capture));
            }

            // --- En passant: the target square is published by the Board after a double push ---
            if (epAvailable && Bitboard.IsSet(attacks, epSquare))
                list.Add(new Move(from, epSquare, MoveFlag.EnPassant));
        }
    }

    private static void AddPromotions(MoveList list, int from, int to, bool isCapture)
    {
        // Each promotion generates 4 moves, one per possible piece.
        MoveFlag baseFlag = isCapture ? MoveFlag.PromoKnightCapture : MoveFlag.PromoKnight;
        for (int i = 0; i < 4; i++)
            list.Add(new Move(from, to, baseFlag + i));
    }

    // Rights are tested with a plain bit test, not Enum.HasFlag. The JIT
    // turns HasFlag into the same test in Release, but a Debug build boxes the
    // enum on every call, and this runs at every node that generates quiets:
    // the allocation probe measured 429 KB of boxed CastlingRights in a
    // depth-14 Debug search (audit 2026-09-07). Same answer, no dependency on
    // the optimiser.
    private static void GenerateCastlingMoves(Board board, MoveList list, Color us)
    {
        // Castling conditions:
        // 1. The right is preserved (king and rook have not moved).
        // 2. Squares between king and rook are empty.
        // 3. The king is not in check, does not pass through, nor lands on an
        //    attacked square. (The final square is checked here as well, so the
        //    generated castle is already legal.)
        CastlingRights kingSide = us == Color.White ? CastlingRights.WhiteKingSide : CastlingRights.BlackKingSide;
        CastlingRights queenSide = us == Color.White ? CastlingRights.WhiteQueenSide : CastlingRights.BlackQueenSide;
        int kingSq = us == Color.White ? 4 : 60; // e1 / e8

        // This side's rights first: the attack test is the costly part.
        if ((board.CastlingRights & (kingSide | queenSide)) == 0
            || !Bitboard.IsSet(board.Pieces(us, PieceType.King), kingSq)
            || board.IsInCheck())
            return;

        Color them = Board.OppositeColor(us);
        ulong occupied = board.AllOccupancy;

        // Short castle: f1/g1 (or f8/g8) free and not attacked.
        if ((board.CastlingRights & kingSide) != 0
            && Bitboard.IsSet(board.Pieces(us, PieceType.Rook), kingSq + 3) &&
            !Bitboard.IsSet(occupied, kingSq + 1) && !Bitboard.IsSet(occupied, kingSq + 2) &&
            !board.IsSquareAttacked(kingSq + 1, them) && !board.IsSquareAttacked(kingSq + 2, them))
        {
            list.Add(new Move(kingSq, kingSq + 2, MoveFlag.KingCastle));
        }

        // Long castle: b1/c1/d1 free; c1 and d1 not attacked (b1 may be
        // attacked: the king does not pass through it, only the rook does).
        if ((board.CastlingRights & queenSide) != 0
            && Bitboard.IsSet(board.Pieces(us, PieceType.Rook), kingSq - 4) &&
            !Bitboard.IsSet(occupied, kingSq - 1) && !Bitboard.IsSet(occupied, kingSq - 2) &&
            !Bitboard.IsSet(occupied, kingSq - 3) &&
            !board.IsSquareAttacked(kingSq - 1, them) && !board.IsSquareAttacked(kingSq - 2, them))
        {
            list.Add(new Move(kingSq, kingSq - 2, MoveFlag.QueenCastle));
        }
    }
}
