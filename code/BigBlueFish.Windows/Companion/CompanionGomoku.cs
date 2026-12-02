using System;
using System.Collections.Generic;
using System.Linq;

namespace BigBlueFish.Windows;

// 五子棋 with her on a 15 × 15 board (free style: five or more in a row wins, no forbidden moves). Cells are row * 15 + column.
// She picks moves by scoring every empty point near the stones for attack (the shapes her stone would make) and defence
// (the shapes it would spoil for the owner): five, open four, four, open three, three, two. Three levels:
// 入门 often plays a weaker point and sometimes misses a block, 认真 plays the best point with a little variety,
// 高手 also looks one reply ahead (the owner's best answer to each of her best points).
internal static class CompanionGomoku
{
    internal const int Size = 15, Cells = Size * Size, Empty = 0, Owner = 1, Her = 2;
    internal static readonly string[] Levels = ["入门", "认真", "高手"];
    private static readonly (int Dr, int Dc)[] Directions = [(0, 1), (1, 0), (1, 1), (1, -1)];

    internal static int Other(int who) => who == Owner ? Her : Owner;
    internal static int Cell(int row, int column) => row * Size + column;

    // Five or more through `cell` for whoever is on it: the cells of the line, else null.
    internal static int[]? FiveAt(int[] board, int cell)
    {
        int who = board[cell];
        if (who == Empty) return null;
        int r = cell / Size, c = cell % Size;
        foreach (var (dr, dc) in Directions)
        {
            var line = new List<int> { cell };
            for (int s = -1; s <= 1; s += 2)
                for (int k = 1; k < Size; k++)
                {
                    int rr = r + dr * k * s, cc = c + dc * k * s;
                    if (rr < 0 || rr >= Size || cc < 0 || cc >= Size || board[Cell(rr, cc)] != who) break;
                    line.Add(Cell(rr, cc));
                }
            if (line.Count >= 5) return line.OrderBy(x => x).ToArray();
        }
        return null;
    }

    internal static bool Full(int[] board) => Array.IndexOf(board, Empty) < 0;

    // Empty points within two of a stone (the centre on an empty board).
    internal static List<int> Candidates(int[] board)
    {
        var result = new List<int>();
        bool any = false;
        for (int i = 0; i < Cells; i++)
        {
            if (board[i] != Empty) { any = true; continue; }
            int r = i / Size, c = i % Size;
            bool near = false;
            for (int dr = -2; dr <= 2 && !near; dr++)
                for (int dc = -2; dc <= 2 && !near; dc++)
                {
                    int rr = r + dr, cc = c + dc;
                    if ((dr != 0 || dc != 0) && rr >= 0 && rr < Size && cc >= 0 && cc < Size && board[Cell(rr, cc)] != Empty) near = true;
                }
            if (near) result.Add(i);
        }
        if (!any) result.Add(Cell(Size / 2, Size / 2));
        return result;
    }

    // ---------------------------------------------------------------- shapes
    internal const double Five = 1_000_000, OpenFour = 100_000, Four = 12_000, OpenThree = 6_000, Three = 600, OpenTwo = 400, Two = 60, One = 10;

    // The line through `cell` in one direction as text, four either side: 'X' who, '_' empty, 'O' the other or the edge.
    private static string Window(int[] board, int cell, int who, int dr, int dc)
    {
        int r = cell / Size, c = cell % Size;
        var chars = new char[9];
        for (int k = -4; k <= 4; k++)
        {
            int rr = r + dr * k, cc = c + dc * k;
            chars[k + 4] = rr < 0 || rr >= Size || cc < 0 || cc >= Size ? 'O'
                : k == 0 ? 'X' : board[Cell(rr, cc)] == who ? 'X' : board[Cell(rr, cc)] == Empty ? '_' : 'O';
        }
        return new string(chars);
    }

    private static readonly (string Pattern, double Score)[] Shapes =
    [
        ("XXXXX", Five),
        ("_XXXX_", OpenFour),
        ("XXXX_", Four), ("_XXXX", Four), ("XXX_X", Four), ("X_XXX", Four), ("XX_XX", Four),
        ("__XXX_", OpenThree), ("_XXX__", OpenThree), ("_XX_X_", OpenThree), ("_X_XX_", OpenThree),
        ("XXX__", Three), ("__XXX", Three), ("XX_X_", Three), ("_X_XX", Three), ("X_XX_", Three), ("_XX_X", Three), ("X__XX", Three), ("XX__X", Three), ("X_X_X", Three),
        ("__XX__", OpenTwo), ("_X_X__", OpenTwo), ("__X_X_", OpenTwo), ("_X__X_", OpenTwo),
        ("XX___", Two), ("___XX", Two), ("_XX__", Two), ("__XX_", Two), ("X_X__", Two), ("__X_X", Two),
    ];

    // The best shape `who` gets in one direction by playing `cell` (the shape has to use that stone).
    private static double LineShape(string window)
    {
        foreach (var (pattern, score) in Shapes)
        {
            int from = 0;
            while (true)
            {
                int at = window.IndexOf(pattern, from, StringComparison.Ordinal);
                if (at < 0) break;
                if (at <= 4 && at + pattern.Length > 4) return score;
                from = at + 1;
            }
        }
        return One;
    }

    // What playing `cell` is worth to `who`: the shapes in the four directions, with the winning combinations
    // (two fours, a four and an open three, two open threes) counted as almost an open four.
    internal static double Attack(int[] board, int cell, int who)
    {
        double total = 0;
        int fours = 0, threes = 0;
        foreach (var (dr, dc) in Directions)
        {
            double shape = LineShape(Window(board, cell, who, dr, dc));
            if (shape >= Five) return Five;
            if (shape >= Four) fours++;
            else if (shape >= OpenThree) threes++;
            total += shape;
        }
        if (fours >= 2 || fours >= 1 && threes >= 1) total += OpenFour * .9;
        else if (threes >= 2) total += OpenFour * .5;
        return total;
    }

    internal static double Value(int[] board, int cell, int who, double defence = .95) =>
        Attack(board, cell, who) + Attack(board, cell, Other(who)) * defence;

    // ---------------------------------------------------------------- her move
    internal static int Choose(int[] board, int level, Random random)
    {
        var candidates = Candidates(board);
        if (candidates.Count == 0) return -1;
        if (candidates.Count == 1 && board.All(x => x == Empty))
            return level == 0 ? Cell(Size / 2 + random.Next(-1, 2), Size / 2 + random.Next(-1, 2)) : candidates[0];
        // a five of her own, then stopping the owner's five
        foreach (int cell in candidates)
            if (Attack(board, cell, Her) >= Five && (level > 0 || random.NextDouble() < .8)) return cell;
        foreach (int cell in candidates)
            if (Attack(board, cell, Owner) >= Five && (level > 0 || random.NextDouble() < .7)) return cell;

        double defence = level == 0 ? .6 : .95;
        var scored = candidates.Select(cell => (Cell: cell, Score: Value(board, cell, Her, defence))).OrderByDescending(s => s.Score).ToList();
        if (level == 0)
        {
            // one of the better points, not always the best
            int pick = Math.Min(scored.Count - 1, (int)Math.Floor(Math.Pow(random.NextDouble(), 1.6) * Math.Min(6, scored.Count)));
            return scored[pick].Cell;
        }
        if (level == 1)
        {
            if (scored.Count > 1 && scored[1].Score >= scored[0].Score * .9 && random.NextDouble() < .3) return scored[1].Cell;
            return scored[0].Cell;
        }
        // 高手: a win by fours in a row (each one forces the block), her own open four or double threat, stopping the
        // owner's; otherwise one reply ahead.
        int budget = 3000;
        if (WinByFours(board, Her, 8, ref budget) is int forced and >= 0) return forced;
        var mine = scored.Where(s => Attack(board, s.Cell, Her) >= OpenFour).ToList();
        if (mine.Count > 0) return mine[0].Cell;
        var theirs = scored.Where(s => Attack(board, s.Cell, Owner) >= OpenFour).ToList();
        if (theirs.Count > 0) return theirs.OrderByDescending(s => s.Score).First().Cell;
        int best = scored[0].Cell;
        double bestValue = double.NegativeInfinity;
        foreach (var (cell, score) in scored.Take(10))
        {
            board[cell] = Her;
            double reply = 0;
            foreach (int answer in Candidates(board))
                reply = Math.Max(reply, Attack(board, answer, Owner) + Attack(board, answer, Her) * .5);
            board[cell] = Empty;
            double value = Attack(board, cell, Her) * 1.3 + Attack(board, cell, Owner) - reply * .7;
            if (value > bestValue) { bestValue = value; best = cell; }
        }
        return best;
    }

    // Points where `who` would make five.
    internal static List<int> FivePoints(int[] board, int who) => Candidates(board).Where(cell => Attack(board, cell, who) >= Five).ToList();

    // Victory by continuous fours: a first move for `who` from which every move is a four the other side must block, ending in
    // two five-points at once (or a five). -1 when there is none within `depth` fours (or the search budget runs out).
    internal static int WinByFours(int[] board, int who, int depth, ref int budget)
    {
        if (depth <= 0 || budget <= 0) return -1;
        foreach (int cell in Candidates(board))
        {
            if (--budget <= 0) return -1;
            double attack = Attack(board, cell, who);
            if (attack >= Five) return cell;
            if (attack < Four) continue;
            board[cell] = who;
            var fives = FivePoints(board, who);
            int result = -1;
            if (fives.Count >= 2) result = cell;
            else if (fives.Count == 1)
            {
                int block = fives[0];
                board[block] = Other(who);
                if (FiveAt(board, block) == null && FivePoints(board, Other(who)).Count == 0 && WinByFours(board, who, depth - 1, ref budget) >= 0) result = cell;
                board[block] = Empty;
            }
            board[cell] = Empty;
            if (result >= 0) return result;
        }
        return -1;
    }

    // For her remarks: does `who` have a four (a five next move) somewhere, or an open three?
    internal static bool HasFour(int[] board, int who) => Candidates(board).Any(cell => Attack(board, cell, who) >= Five);
    internal static bool HasOpenThree(int[] board, int who) => Candidates(board).Any(cell => Attack(board, cell, who) >= OpenFour);
}
