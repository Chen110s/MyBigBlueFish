using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace BigBlueFish.Windows;

// 中国象棋 with her: the rules and her moves. The board is 10 rows × 9 files, square = row * 9 + file, row 0 at the top (黑方's
// back rank) and row 9 at the bottom (红方's); 红方 moves first. Pieces are signed: positive 红, negative 黑 — 1 帅/将, 2 仕/士,
// 3 相/象, 4 马, 5 车, 6 炮, 7 兵/卒. Full rules: the palace for 帅 and 仕, 相 not crossing the river and blocked at its eye, 马
// blocked at its leg, 炮 jumping exactly one piece to take, 兵 sideways once across the river, and the two generals may never
// face each other on an open file. A side with no legal move loses (将死 or 困毙). The game is drawn by a position coming up a
// third time or by 60 moves each without a capture (long-check rules are left out).
// Her moves: alpha-beta search with captures searched to the end, a transposition table and iterative deepening. 入门 looks two
// plies ahead and often takes a weaker move, 认真 three plies, 高手 deepens until about two seconds are used.
internal static class CompanionXiangqi
{
    internal const int Rows = 10, Files = 9, Squares = 90;
    internal const int King = 1, Advisor = 2, Elephant = 3, Horse = 4, Rook = 5, Cannon = 6, Pawn = 7;
    internal const int Red = 1, Black = -1;
    internal static readonly string[] Levels = ["入门", "认真", "高手"];
    internal static readonly string[] RedNames = ["", "帅", "仕", "相", "傌", "俥", "炮", "兵"];
    internal static readonly string[] BlackNames = ["", "将", "士", "象", "馬", "車", "砲", "卒"];
    internal const int NoCaptureDraw = 120; // plies without a capture: 60 moves each

    internal static int Row(int sq) => sq / Files;
    internal static int File(int sq) => sq % Files;
    internal static int Sq(int row, int file) => row * Files + file;
    internal static int Side(int piece) => Math.Sign(piece);
    internal static int Kind(int piece) => Math.Abs(piece);
    internal static int From(int move) => move >> 8;
    internal static int To(int move) => move & 0xff;
    internal static int Move(int from, int to) => from << 8 | to;
    internal static string Name(int piece) => piece > 0 ? RedNames[piece] : piece < 0 ? BlackNames[-piece] : "";

    internal static int[] Start()
    {
        var b = new int[Squares];
        int[] back = [Rook, Horse, Elephant, Advisor, King, Advisor, Elephant, Horse, Rook];
        for (int f = 0; f < Files; f++) { b[Sq(0, f)] = -back[f]; b[Sq(9, f)] = back[f]; }
        b[Sq(2, 1)] = b[Sq(2, 7)] = -Cannon;
        b[Sq(7, 1)] = b[Sq(7, 7)] = Cannon;
        for (int f = 0; f < Files; f += 2) { b[Sq(3, f)] = -Pawn; b[Sq(6, f)] = Pawn; }
        return b;
    }

    private static bool OnBoard(int r, int f) => r >= 0 && r < Rows && f >= 0 && f < Files;
    private static bool InPalace(int side, int r, int f) => f >= 3 && f <= 5 && (side == Red ? r >= 7 && r <= 9 : r >= 0 && r <= 2);
    private static bool OwnHalf(int side, int r) => side == Red ? r >= 5 : r <= 4;
    private static bool Crossed(int side, int r) => !OwnHalf(side, r);

    private static readonly (int Dr, int Df)[] Orthogonal = [(-1, 0), (1, 0), (0, -1), (0, 1)];
    private static readonly (int Dr, int Df)[] Diagonal = [(-1, -1), (-1, 1), (1, -1), (1, 1)];
    // 马: the jump and the leg (the square next to the horse that must be empty)
    private static readonly (int Dr, int Df, int Lr, int Lf)[] HorseJumps =
        [(-2, -1, -1, 0), (-2, 1, -1, 0), (2, -1, 1, 0), (2, 1, 1, 0), (-1, -2, 0, -1), (1, -2, 0, -1), (-1, 2, 0, 1), (1, 2, 0, 1)];

    internal static int KingSquare(int[] b, int side)
    {
        int lo = side == Red ? 7 : 0;
        for (int r = lo; r < lo + 3; r++)
            for (int f = 3; f <= 5; f++)
                if (b[Sq(r, f)] == side * King) return Sq(r, f);
        return -1;
    }

    // Is `sq` attacked by `by`? Counts the generals facing each other on an open file as an attack.
    internal static bool Attacked(int[] b, int sq, int by)
    {
        int r = Row(sq), f = File(sq);
        foreach (var (dr, df) in Orthogonal)
        {
            int rr = r + dr, ff = f + df, seen = 0;
            while (OnBoard(rr, ff))
            {
                int p = b[Sq(rr, ff)];
                if (p != 0)
                {
                    if (seen == 0)
                    {
                        if (p == by * Rook) return true;
                        // the generals facing each other on an open file, or a general next to it in its palace
                        if (p == by * King && (df == 0 || Math.Abs(ff - f) == 1 && InPalace(by, r, f))) return true;
                        if (p == by * Pawn)
                        {
                            // a pawn takes forward, and sideways once across the river
                            int forward = by == Red ? -1 : 1;
                            if (rr + forward == r && ff == f) return true;
                            if (rr == r && Math.Abs(ff - f) == 1 && Crossed(by, rr)) return true;
                        }
                    }
                    else if (p == by * Cannon) return true;
                    if (++seen == 2) break;
                }
                rr += dr; ff += df;
            }
        }
        foreach (var (dr, df, lr, lf) in HorseJumps)
        {
            int hr = r - dr, hf = f - df;
            if (!OnBoard(hr, hf) || b[Sq(hr, hf)] != by * Horse) continue;
            if (b[Sq(hr + lr, hf + lf)] == 0) return true;
        }
        // 仕 and 相 only ever reach their own side, so these matter for pieces there, never for the other general
        if (InPalace(by, r, f))
            foreach (var (dr, df) in Diagonal)
                if (OnBoard(r + dr, f + df) && b[Sq(r + dr, f + df)] == by * Advisor && InPalace(by, r + dr, f + df)) return true;
        if (OwnHalf(by, r))
            foreach (var (dr, df) in Diagonal)
                if (OnBoard(r + 2 * dr, f + 2 * df) && b[Sq(r + 2 * dr, f + 2 * df)] == by * Elephant && b[Sq(r + dr, f + df)] == 0) return true;
        return false;
    }

    internal static bool InCheck(int[] b, int side)
    {
        int k = KingSquare(b, side);
        return k < 0 || Attacked(b, k, -side);
    }

    // Moves that follow how each piece moves (they may still leave the own general in check).
    internal static void Pseudo(int[] b, int side, List<int> moves, bool capturesOnly = false)
    {
        for (int sq = 0; sq < Squares; sq++)
        {
            int p = b[sq];
            if (p == 0 || Side(p) != side) continue;
            int r = Row(sq), f = File(sq);
            void Add(int rr, int ff)
            {
                int t = b[Sq(rr, ff)];
                if (t == 0 ? !capturesOnly : Side(t) != side) moves.Add(Move(sq, Sq(rr, ff)));
            }
            switch (Kind(p))
            {
                case King:
                    foreach (var (dr, df) in Orthogonal)
                        if (InPalace(side, r + dr, f + df)) Add(r + dr, f + df);
                    break;
                case Advisor:
                    foreach (var (dr, df) in Diagonal)
                        if (InPalace(side, r + dr, f + df)) Add(r + dr, f + df);
                    break;
                case Elephant:
                    foreach (var (dr, df) in Diagonal)
                    {
                        int rr = r + 2 * dr, ff = f + 2 * df;
                        if (OnBoard(rr, ff) && OwnHalf(side, rr) && b[Sq(r + dr, f + df)] == 0) Add(rr, ff);
                    }
                    break;
                case Horse:
                    foreach (var (dr, df, lr, lf) in HorseJumps)
                        if (OnBoard(r + dr, f + df) && b[Sq(r + lr, f + lf)] == 0) Add(r + dr, f + df);
                    break;
                case Rook:
                    foreach (var (dr, df) in Orthogonal)
                        for (int rr = r + dr, ff = f + df; OnBoard(rr, ff); rr += dr, ff += df)
                        {
                            Add(rr, ff);
                            if (b[Sq(rr, ff)] != 0) break;
                        }
                    break;
                case Cannon:
                    foreach (var (dr, df) in Orthogonal)
                    {
                        bool screen = false;
                        for (int rr = r + dr, ff = f + df; OnBoard(rr, ff); rr += dr, ff += df)
                        {
                            int t = b[Sq(rr, ff)];
                            if (!screen)
                            {
                                if (t == 0) { if (!capturesOnly) moves.Add(Move(sq, Sq(rr, ff))); }
                                else screen = true;
                            }
                            else if (t != 0)
                            {
                                if (Side(t) != side) moves.Add(Move(sq, Sq(rr, ff)));
                                break;
                            }
                        }
                    }
                    break;
                case Pawn:
                    {
                        int fr = r + (side == Red ? -1 : 1);
                        if (OnBoard(fr, f)) Add(fr, f);
                        if (Crossed(side, r))
                        {
                            if (f > 0) Add(r, f - 1);
                            if (f < Files - 1) Add(r, f + 1);
                        }
                    }
                    break;
            }
        }
    }

    internal static List<int> Legal(int[] b, int side, bool capturesOnly = false)
    {
        var pseudo = new List<int>(48);
        Pseudo(b, side, pseudo, capturesOnly);
        var legal = new List<int>(pseudo.Count);
        foreach (int m in pseudo)
        {
            int from = From(m), to = To(m), taken = b[to];
            b[to] = b[from]; b[from] = 0;
            if (!InCheck(b, side)) legal.Add(m);
            b[from] = b[to]; b[to] = taken;
        }
        return legal;
    }

    internal static bool IsLegal(int[] b, int side, int move) => Legal(b, side).Contains(move);

    // ---------------------------------------------------------------- hashing (repetitions, the search table)
    private static readonly ulong[,] Keys = MakeKeys();
    private static readonly ulong BlackToMove = 0x9E3779B97F4A7C15UL;
    private static ulong[,] MakeKeys()
    {
        var keys = new ulong[15, Squares];
        ulong x = 0x2545F4914F6CDD1DUL;
        for (int p = 0; p < 15; p++)
            for (int s = 0; s < Squares; s++)
            {
                x ^= x << 13; x ^= x >> 7; x ^= x << 17;
                keys[p, s] = x;
            }
        return keys;
    }
    private static ulong Key(int piece, int sq) => Keys[piece + 7, sq];
    internal static ulong Hash(int[] b, int side)
    {
        ulong h = side == Black ? BlackToMove : 0;
        for (int s = 0; s < Squares; s++) if (b[s] != 0) h ^= Key(b[s], s);
        return h;
    }

    // ---------------------------------------------------------------- evaluation (from 红's side)
    private static readonly int[] Value = [0, 0, 200, 200, 400, 900, 450, 100];

    private static int Positional(int kind, int side, int sq)
    {
        int r = Row(sq), f = File(sq);
        int ahead = side == Red ? 9 - r : r;           // rows advanced from the own back rank
        int centre = 4 - Math.Abs(f - 4);               // 0 at the edge, 4 on the middle file
        switch (kind)
        {
            case Pawn:
                if (!Crossed(side, r)) return 0;
                int deep = side == Red ? 4 - r : r - 5; // 0 just across, 4 on the far back rank
                return 100 + centre * 12 + (deep is >= 1 and <= 3 ? 30 : deep == 4 ? -40 : 10);
            case Horse:
                return centre * 8 + Math.Min(ahead, 6) * 6 - (f is 0 or 8 ? 20 : 0);
            case Cannon:
                return (f == 4 ? 20 : 0) + (ahead <= 2 ? 6 : 0) + centre * 2;
            case Rook:
                return Math.Min(ahead, 6) * 5 + centre * 3;
            case King:
                return f == 4 ? 10 : 0;
            default:
                return 0;
        }
    }

    internal static int Evaluate(int[] b)
    {
        int score = 0;
        for (int s = 0; s < Squares; s++)
        {
            int p = b[s];
            if (p == 0) continue;
            int side = Side(p), kind = Kind(p);
            score += side * (Value[kind] + Positional(kind, side, s));
        }
        return score;
    }

    internal static int MaterialOf(int piece) => Value[Kind(piece)];

    // ---------------------------------------------------------------- her move
    internal const int Mate = 100_000;

    private sealed class Search
    {
        public readonly int[] B;
        public readonly Stopwatch Clock = Stopwatch.StartNew();
        public long Limit, Nodes;
        public bool Stopped;
        public readonly HashSet<ulong> Seen;
        public readonly Dictionary<ulong, (int Depth, int Score, int Flag, int Move)> Table = new();
        public readonly int[,] History = new int[Squares, Squares];
        public Search(int[] b, HashSet<ulong> seen, long limitMs) { B = b; Seen = seen; Limit = limitMs; }
    }

    private const int Exact = 0, Lower = 1, Upper = 2;

    // The move she plays as `side` on `board` at `level`. `seen` = the positions of this game so far (a repetition scores as a
    // draw). -1 when she has no legal move.
    internal static int Choose(int[] board, int side, int level, Random random, IEnumerable<ulong>? seen = null)
    {
        var b = (int[])board.Clone();
        var legal = Legal(b, side);
        if (legal.Count == 0) return -1;
        if (legal.Count == 1) return legal[0];
        int depth = level switch { 0 => 2, 1 => 3, _ => 8 };
        long limit = level switch { 0 => 600, 1 => 1500, _ => 2200 };
        var search = new Search(b, new HashSet<ulong>(seen ?? []), limit);
        var scores = new Dictionary<int, int>();
        int best = legal[0];
        for (int d = 1; d <= depth; d++)
        {
            var (move, done) = Root(search, side, d, legal, scores, exact: level < 2);
            if (!done) break;
            best = move;
            if (Math.Abs(scores[best]) > Mate - 100) break; // a forced mate found
            if (level == 2 && search.Clock.ElapsedMilliseconds > limit / 3) break; // the next depth would not finish
        }
        if (level == 0 && scores.Count == legal.Count)
        {
            // 入门: a weaker move now and then, but not one that throws a piece away for nothing or misses a mate
            var ranked = new List<(int Move, int Score)>();
            foreach (var kv in scores) ranked.Add((kv.Key, kv.Value + random.Next(-60, 61)));
            ranked.Sort((x, y) => y.Score.CompareTo(x.Score));
            if (scores[best] < Mate - 100 && random.NextDouble() < .35)
            {
                var near = ranked.FindAll(x => x.Score >= scores[best] - 180);
                if (near.Count > 1) return near[random.Next(Math.Min(3, near.Count))].Move;
            }
            return ranked[0].Score >= scores[best] - 120 ? ranked[0].Move : best;
        }
        if (level == 1 && scores.Count == legal.Count && scores[best] < Mate - 100)
        {
            // 认真: now and then one of the moves that score almost as well
            var close = new List<int>();
            foreach (var kv in scores) if (kv.Value >= scores[best] - 15) close.Add(kv.Key);
            if (close.Count > 1 && random.NextDouble() < .3) return close[random.Next(close.Count)];
        }
        return best;
    }

    // exact: every move gets its own score (the lower levels pick among the good ones), not only a bound
    private static (int Move, bool Done) Root(Search s, int side, int depth, List<int> legal, Dictionary<int, int> scores, bool exact)
    {
        var b = s.B;
        // the best move so far first, then captures of bigger pieces
        legal.Sort((x, y) => Order(s, y, scores).CompareTo(Order(s, x, scores)));
        int alpha = -Mate - 1, best = legal[0];
        foreach (int m in legal)
        {
            int from = From(m), to = To(m), taken = b[to];
            b[to] = b[from]; b[from] = 0;
            int score = -Negamax(s, -side, depth - 1, -Mate - 1, exact ? Mate + 1 : -alpha, 1);
            b[from] = b[to]; b[to] = taken;
            if (s.Stopped) return (best, false);
            scores[m] = score;
            if (score > alpha) { alpha = score; best = m; }
        }
        return (best, true);
    }

    private static int Order(Search s, int m, Dictionary<int, int>? scores = null)
    {
        if (scores != null && scores.TryGetValue(m, out int known)) return 10_000_000 + known;
        int taken = s.B[To(m)];
        if (taken != 0) return 1_000_000 + MaterialOf(taken) * 10 - MaterialOf(s.B[From(m)]);
        return s.History[From(m), To(m)];
    }

    private static int Negamax(Search s, int side, int depth, int alpha, int beta, int ply)
    {
        var b = s.B;
        if ((++s.Nodes & 1023) == 0 && s.Clock.ElapsedMilliseconds > s.Limit) s.Stopped = true;
        if (s.Stopped) return 0;
        ulong hash = Hash(b, side);
        if (s.Seen.Contains(hash)) return 0; // back to a position of the game: a repetition
        bool check = InCheck(b, side);
        if (check && ply < 12) depth++; // look one further when in check
        if (depth <= 0) return Quiesce(s, side, alpha, beta, ply, 0);
        int alpha0 = alpha, hashMove = -1;
        if (s.Table.TryGetValue(hash, out var entry))
        {
            hashMove = entry.Move;
            if (entry.Depth >= depth)
            {
                if (entry.Flag == Exact) return entry.Score;
                if (entry.Flag == Lower && entry.Score >= beta) return entry.Score;
                if (entry.Flag == Upper && entry.Score <= alpha) return entry.Score;
            }
        }
        var moves = new List<int>(48);
        Pseudo(b, side, moves);
        moves.Sort((x, y) => (y == hashMove ? int.MaxValue : Order(s, y)).CompareTo(x == hashMove ? int.MaxValue : Order(s, x)));
        int best = -Mate - 1, bestMove = -1, legal = 0;
        foreach (int m in moves)
        {
            int from = From(m), to = To(m), taken = b[to];
            b[to] = b[from]; b[from] = 0;
            if (InCheck(b, side)) { b[from] = b[to]; b[to] = taken; continue; }
            legal++;
            int score = -Negamax(s, -side, depth - 1, -beta, -alpha, ply + 1);
            b[from] = b[to]; b[to] = taken;
            if (s.Stopped) return 0;
            if (score > best) { best = score; bestMove = m; }
            if (score > alpha) alpha = score;
            if (alpha >= beta)
            {
                if (taken == 0) s.History[from, to] += depth * depth;
                break;
            }
        }
        if (legal == 0) return -(Mate - ply); // 将死 or 困毙: the side to move loses
        if (s.Table.Count < 400_000)
            s.Table[hash] = (depth, best, best <= alpha0 ? Upper : best >= beta ? Lower : Exact, bestMove);
        return best;
    }

    // Captures only, until the position is quiet, so the search does not stop in the middle of an exchange.
    private static int Quiesce(Search s, int side, int alpha, int beta, int ply, int qdepth)
    {
        var b = s.B;
        if ((++s.Nodes & 1023) == 0 && s.Clock.ElapsedMilliseconds > s.Limit) s.Stopped = true;
        if (s.Stopped) return 0;
        int stand = side * Evaluate(b);
        if (stand >= beta) return stand;
        if (stand > alpha) alpha = stand;
        if (qdepth >= 8) return stand;
        var moves = new List<int>(16);
        Pseudo(b, side, moves, capturesOnly: true);
        moves.Sort((x, y) => Order(s, y).CompareTo(Order(s, x)));
        foreach (int m in moves)
        {
            int from = From(m), to = To(m), taken = b[to];
            b[to] = b[from]; b[from] = 0;
            if (InCheck(b, side)) { b[from] = b[to]; b[to] = taken; continue; }
            int score = -Quiesce(s, -side, -beta, -alpha, ply + 1, qdepth + 1);
            b[from] = b[to]; b[to] = taken;
            if (s.Stopped) return 0;
            if (score >= beta) return score;
            if (score > alpha) alpha = score;
        }
        return alpha;
    }

    // ---------------------------------------------------------------- for the board and her remarks
    // Is the piece on `sq` (of `side`'s opponent) attacked by `side`?
    internal static bool Threatens(int[] b, int side, int sq) => b[sq] != 0 && Side(b[sq]) == -side && Attacked(b, sq, side);
}
