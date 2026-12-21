using System.Collections.Generic;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Wave Function Collapse on a grid of tiles (the "simple tiled model" of Maxim Gumin's WaveFunctionCollapse, 2016).
    /// Every cell starts with every tile still possible. One Step:
    ///   1. pick a cell (the one with the fewest options left, or any cell for comparison),
    ///   2. collapse it to one tile, chosen at random by weight,
    ///   3. propagate: neighbors drop the tiles that can no longer touch it, and their neighbors, and so on.
    /// If a cell runs out of options, that is a contradiction; this demo then starts over with a new seed.
    /// Pure C#: no Unity types, so it can be tested on its own.
    /// </summary>
    public sealed class WfcGrid
    {
        public enum Order { Fewest, AnyCell, Scan }
        public enum Result { Collapsed, Contradiction, Done }

        public readonly int Cols, Rows;
        public readonly WfcTile[] Tiles;
        public readonly Order PickOrder;

        /// <summary>False: a collapse only tells its four neighbors, and the news stops there (for comparison).</summary>
        public bool Spread = true;

        readonly bool[,] options;   // [cell, tile]: still possible?
        readonly int[] count;       // options left per cell
        readonly bool[] collapsed;  // picked by Step (a cell narrowed to 1 by its neighbors is not collapsed yet)
        readonly bool[,,] fits;     // [dir, a, b]: tile b may sit on side dir of tile a
        readonly Stack<int> stack = new Stack<int>();
        System.Random rng;

        /// <summary>Cells whose options shrank in the last Step, and the cell that ran out (or -1).</summary>
        public readonly List<int> Changed = new List<int>();
        public int LastCell = -1, Broken = -1;
        public int Collapses;

        public WfcGrid(int cols, int rows, WfcTile[] tiles, Order order)
        {
            Cols = cols;
            Rows = rows;
            Tiles = tiles;
            PickOrder = order;
            int n = cols * rows, t = tiles.Length;
            options = new bool[n, t];
            count = new int[n];
            collapsed = new bool[n];
            fits = new bool[4, t, t];
            for (int d = 0; d < 4; d++)
                for (int a = 0; a < t; a++)
                    for (int b = 0; b < t; b++)
                        fits[d, a, b] = WfcTiles.Fits(tiles[a].Sides[d], tiles[b].Sides[WfcTiles.Opposite(d)]);
        }

        public int Cells => Cols * Rows;
        public int Count(int cell) => count[cell];
        public bool IsCollapsed(int cell) => collapsed[cell];
        public bool Has(int cell, int tile) => options[cell, tile];

        /// <summary>The tile of a cell with exactly one option, or -1.</summary>
        public int TileOf(int cell)
        {
            if (count[cell] != 1) return -1;
            for (int t = 0; t < Tiles.Length; t++) if (options[cell, t]) return t;
            return -1;
        }

        /// <summary>Back to "every tile everywhere". If seaRow is set, the far row may only be water.</summary>
        public bool Reset(int seed, bool seaRow)
        {
            rng = new System.Random(seed);
            for (int c = 0; c < Cells; c++)
            {
                for (int t = 0; t < Tiles.Length; t++) options[c, t] = true;
                count[c] = Tiles.Length;
                collapsed[c] = false;
            }
            Changed.Clear();
            LastCell = Broken = -1;
            Collapses = 0;
            if (!seaRow) return true;
            for (int x = 0; x < Cols; x++)
            {
                int c = (Rows - 1) * Cols + x;
                for (int t = 0; t < Tiles.Length; t++)
                    if (options[c, t] && Tiles[t].Kind != TileKind.Water) Remove(c, t);
                if (!Propagate(c)) return false;
            }
            Changed.Clear();
            return true;
        }

        public Result Step()
        {
            Changed.Clear();
            int cell = Pick();
            if (cell < 0)
                return Result.Done;
            Collapse(cell);
            if (Propagate(cell))
                return Result.Collapsed;
            return Result.Contradiction;
        }

        // ------------------------------------------------------------------ the three parts

        int Pick()
        {
            int best = -1, bestCount = int.MaxValue, ties = 0;
            for (int c = 0; c < Cells; c++)
            {
                if (collapsed[c]) continue;
                if (PickOrder == Order.Scan) return c; // row by row, like reading a page
                int k = PickOrder == Order.Fewest ? count[c] : 0; // AnyCell: every open cell ties
                if (k < bestCount) { best = c; bestCount = k; ties = 1; }
                else if (k == bestCount && rng.Next(++ties) == 0) best = c; // a fair pick among ties
            }
            return best;
        }

        void Collapse(int cell)
        {
            float total = 0f;
            for (int t = 0; t < Tiles.Length; t++) if (options[cell, t]) total += Tiles[t].Weight;
            float r = (float)rng.NextDouble() * total;
            int keep = -1;
            for (int t = 0; t < Tiles.Length; t++)
            {
                if (!options[cell, t]) continue;
                keep = t;
                r -= Tiles[t].Weight;
                if (r <= 0f) break;
            }
            for (int t = 0; t < Tiles.Length; t++)
                if (t != keep && options[cell, t]) Remove(cell, t);
            collapsed[cell] = true;
            LastCell = cell;
            Collapses++;
        }

        bool Propagate(int start)
        {
            stack.Clear();
            stack.Push(start);
            while (stack.Count > 0)
            {
                int c = stack.Pop();
                for (int d = 0; d < 4; d++)
                {
                    int n = Neighbor(c, d);
                    if (n < 0) continue;
                    if (!Narrow(n, c, d)) continue;
                    if (count[n] == 0) { Broken = n; return false; }
                    if (Spread) stack.Push(n);
                }
            }
            return true;
        }

        /// <summary>Drops every tile of cell n that no tile left in cell c (n is on side dir of c) can touch.</summary>
        bool Narrow(int n, int c, int dir)
        {
            bool shrank = false;
            for (int b = 0; b < Tiles.Length; b++)
            {
                if (!options[n, b]) continue;
                bool supported = false;
                for (int a = 0; a < Tiles.Length && !supported; a++)
                    supported = options[c, a] && fits[dir, a, b];
                if (supported) continue;
                Remove(n, b);
                shrank = true;
            }
            if (shrank && !Changed.Contains(n)) Changed.Add(n);
            return shrank;
        }

        void Remove(int cell, int tile)
        {
            options[cell, tile] = false;
            count[cell]--;
        }

        /// <summary>The cell on side dir (N = row + 1, E = column + 1), or -1 at the border.</summary>
        public int Neighbor(int cell, int dir)
        {
            int x = cell % Cols, y = cell / Cols;
            switch (dir)
            {
                case WfcTiles.N: return y + 1 < Rows ? cell + Cols : -1;
                case WfcTiles.E: return x + 1 < Cols ? cell + 1 : -1;
                case WfcTiles.S: return y > 0 ? cell - Cols : -1;
                default: return x > 0 ? cell - 1 : -1;
            }
        }

        /// <summary>Plays the whole thing out with no drawing. Returns how many tries it took (1 = no contradiction), up to maxTries.</summary>
        public int Solve(int seed, bool seaRow, int maxTries)
        {
            for (int tryNo = 1; tryNo <= maxTries; tryNo++)
            {
                if (!Reset(seed + tryNo - 1, seaRow)) continue;
                Result r;
                do r = Step(); while (r == Result.Collapsed);
                if (r == Result.Done) return tryNo;
            }
            return maxTries + 1;
        }
    }
}
