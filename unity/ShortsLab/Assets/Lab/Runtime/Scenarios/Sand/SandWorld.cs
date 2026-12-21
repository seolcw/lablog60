namespace ShortsLab.Scenarios
{
    /// <summary>What a cell holds. Ember is wood that is burning in place; Fire is a loose flame.</summary>
    public enum Cell : byte { Empty, Stone, Sand, Water, Wood, Ember, Fire, Smoke }

    /// <summary>
    /// A falling-sand world: a grid of cells where every cell follows a small rule about its neighbors.
    ///   Sand   falls, else slides down to a side. It sinks through water.
    ///   Water  falls, else slides down to a side, else flows sideways up to Spread cells.
    ///   Fire   rises and flickers, burns the wood it touches, and dies into smoke. Water puts it out.
    ///   Ember  burning wood: it stays put, throws flames upward, spreads to wood next to it, and burns away.
    ///   Smoke  rises and fades.
    /// The rules are the easy part. The order the grid is scanned in decides whether they work:
    ///   BottomUp   scan rows from the floor up, so a falling grain lands in a row that was already scanned
    ///   FlipSides  flip the scan direction every tick, so a cell that moves sideways is not met again on one side only
    ///   MarkMoved  a cell moves at most once per tick (needed for things that move up or sideways)
    /// Row 0 is the floor. Everything outside the grid counts as stone. One Step is one fixed tick.
    /// </summary>
    public sealed class SandWorld
    {
        public readonly int W, H;
        public readonly Cell[] Kind;
        public readonly byte[] Life;  // ticks left for fire, ember and smoke
        public readonly byte[] Tone;  // a fixed color variation per grain, set when the cell is made
        readonly int[] stamp;         // the tick in which the cell last moved
        readonly int[] origin;        // the row the cell started this tick in
        readonly int[] originX;       // and its column
        readonly System.Random rng;

        public bool BottomUp = true;
        public bool FlipSides = true;
        public bool MarkMoved = true;
        public int Spread = 5;

        public int Tick { get; private set; }

        /// <summary>The longest fall of one grain of sand or water in the last tick, in cells.</summary>
        public int LongestFall { get; private set; }

        /// <summary>The longest sideways run of one water cell in the last tick, in cells.</summary>
        public int LongestSlide { get; private set; }


        public SandWorld(int w, int h, int seed)
        {
            W = w;
            H = h;
            Kind = new Cell[w * h];
            Life = new byte[w * h];
            Tone = new byte[w * h];
            stamp = new int[w * h];
            origin = new int[w * h];
            originX = new int[w * h];
            rng = new System.Random(seed);
        }

        public Cell At(int x, int y) => x < 0 || y < 0 || x >= W || y >= H ? Cell.Stone : Kind[y * W + x];

        /// <summary>With MarkMoved, a cell that already moved this tick is not updated again.</summary>
        bool AlreadyMoved(int x, int y) => MarkMoved && stamp[y * W + x] == Tick;

        /// <summary>True if the cell moved in the current tick (for drawing it highlighted).</summary>
        public bool MovedThisTick(int i) => stamp[i] == Tick && Tick > 0;

        /// <summary>Puts a new cell here, replacing what was there.</summary>
        public void Set(int x, int y, Cell kind)
        {
            if (x < 0 || y < 0 || x >= W || y >= H) return;
            int i = y * W + x;
            Kind[i] = kind;
            Tone[i] = (byte)rng.Next(256);
            Life[i] = kind == Cell.Fire ? (byte)rng.Next(14, 34)
                : kind == Cell.Ember ? (byte)rng.Next(150, 250)
                : kind == Cell.Smoke ? (byte)rng.Next(40, 90) : (byte)0;
            stamp[i] = 0;
        }

        /// <summary>Puts a new cell here only if the spot is empty (for spouts and brushes).</summary>
        public void Pour(int x, int y, Cell kind)
        {
            if (At(x, y) == Cell.Empty) Set(x, y, kind);
        }

        /// <summary>One full tick.</summary>
        public void Step()
        {
            BeginTick();
            for (int i = 0; i < H; i++) StepRow(i);
        }

        // The tick is split in two, so the scan can also be shown row by row.
        public void BeginTick()
        {
            Tick++;
            LongestFall = 0;
            LongestSlide = 0;
        }

        /// <summary>Scan right to left on every other tick.</summary>
        bool Flip => FlipSides && Tick % 2 == 1;

        /// <summary>The row scanned i-th in a tick.</summary>
        public int RowAt(int i) => BottomUp ? i : H - 1 - i;

        // The scan order. This is the whole fix.
        public void StepRow(int i)
        {
            int y = BottomUp ? i : H - 1 - i;
            for (int k = 0; k < W; k++)
            {
                int x = Flip ? W - 1 - k : k;
                if (AlreadyMoved(x, y)) continue;
                UpdateCell(x, y);
            }
        }

        void UpdateCell(int x, int y)
        {
            int i = y * W + x;
            Cell kind = Kind[i];
            if (kind == Cell.Empty || kind == Cell.Stone || kind == Cell.Wood) return;
            switch (kind)
            {
                case Cell.Sand: UpdateSand(x, y); break;
                case Cell.Water: UpdateWater(x, y); break;
                case Cell.Fire: UpdateFire(x, y); break;
                case Cell.Ember: UpdateEmber(x, y); break;
                case Cell.Smoke: UpdateSmoke(x, y); break;
            }
        }

        // ------------------------------------------------------------------ the rules

        void UpdateSand(int x, int y)
        {
            int side = FirstSide();
            if (SandCanEnter(x, y - 1)) Move(x, y, x, y - 1);
            else if (SandCanEnter(x + side, y - 1)) Move(x, y, x + side, y - 1);
            else if (SandCanEnter(x - side, y - 1)) Move(x, y, x - side, y - 1);
        }

        bool SandCanEnter(int x, int y)
        {
            Cell c = At(x, y);
            return c == Cell.Empty || c == Cell.Water || c == Cell.Smoke;
        }

        void UpdateWater(int x, int y)
        {
            int side = FirstSide();
            if (Free(x, y - 1)) { Move(x, y, x, y - 1); return; }
            if (Free(x + side, y - 1)) { Move(x, y, x + side, y - 1); return; }
            if (Free(x - side, y - 1)) { Move(x, y, x - side, y - 1); return; }
            // Flow sideways: as far as Spread cells, stopping at the first thing in the way.
            for (int pass = 0; pass < 2; pass++)
            {
                int dir = pass == 0 ? side : -side, reach = 0;
                while (reach < Spread && Free(x + dir * (reach + 1), y)) reach++;
                if (reach > 0) { Move(x, y, x + dir * reach, y); return; }
            }
        }

        void UpdateFire(int x, int y)
        {
            int i = y * W + x;
            if (Douse(x, y)) return;
            Ignite(x, y, 0.05);
            if (--Life[i] == 0) { Die(i); return; }
            // Rise with a flicker: straight up, else up to a side, else drift sideways now and then.
            int side = FirstSide();
            if (rng.NextDouble() < 0.8 && Free(x, y + 1)) Move(x, y, x, y + 1);
            else if (Free(x + side, y + 1)) Move(x, y, x + side, y + 1);
            else if (rng.NextDouble() < 0.3 && Free(x + side, y)) Move(x, y, x + side, y);
        }

        void UpdateEmber(int x, int y)
        {
            int i = y * W + x;
            if (Douse(x, y)) return;
            Ignite(x, y, 0.012);
            if (rng.NextDouble() < 0.3) // throw a flame into the air above or beside it
            {
                int fx = x + rng.Next(-1, 2), fy = y + 1;
                if (At(fx, fy) == Cell.Empty) { Set(fx, fy, Cell.Fire); stamp[fy * W + fx] = Tick; }
            }
            if (--Life[i] == 0)
            {
                if (rng.NextDouble() < 0.5) Set(x, y, Cell.Smoke);
                else Set(x, y, Cell.Empty);
            }
        }

        void UpdateSmoke(int x, int y)
        {
            int i = y * W + x;
            if (--Life[i] == 0) { Kind[i] = Cell.Empty; return; }
            int side = FirstSide();
            if (Empty(x, y + 1)) Move(x, y, x, y + 1);
            else if (Empty(x + side, y + 1)) Move(x, y, x + side, y + 1);
            else if (Empty(x + side, y)) Move(x, y, x + side, y);
        }

        /// <summary>Water next to a flame or an ember puts it out and turns partly into steam.</summary>
        bool Douse(int x, int y)
        {
            for (int n = 0; n < 4; n++)
            {
                int nx = x + Dx[n], ny = y + Dy[n];
                if (At(nx, ny) != Cell.Water) continue;
                int i = y * W + x;
                bool ember = Kind[i] == Cell.Ember;
                Set(x, y, ember ? Cell.Wood : Cell.Smoke);
                if (rng.NextDouble() < 0.5) Set(nx, ny, Cell.Smoke);
                return true;
            }
            return false;
        }

        /// <summary>Each wood cell next to (x, y) catches fire with this chance.</summary>
        void Ignite(int x, int y, double chance)
        {
            for (int n = 0; n < 4; n++)
            {
                int nx = x + Dx[n], ny = y + Dy[n];
                if (At(nx, ny) == Cell.Wood && rng.NextDouble() < chance)
                {
                    Set(nx, ny, Cell.Ember);
                    stamp[ny * W + nx] = Tick;
                }
            }
        }

        void Die(int i)
        {
            if (rng.NextDouble() < 0.12) { Kind[i] = Cell.Smoke; Life[i] = (byte)rng.Next(30, 70); }
            else Kind[i] = Cell.Empty;
        }

        static readonly int[] Dx = { 1, -1, 0, 0 };
        static readonly int[] Dy = { 0, 0, 1, -1 };

        /// <summary>Which side to try first: +1 right, -1 left, picked at random every time.</summary>
        int FirstSide() => rng.Next(2) == 0 ? -1 : 1;

        bool Empty(int x, int y) => At(x, y) == Cell.Empty;

        bool Free(int x, int y)
        {
            Cell c = At(x, y);
            return c == Cell.Empty || c == Cell.Smoke;
        }

        /// <summary>Swaps two cells. The moved cell, and what it swapped with unless that is empty, count as moved this tick.</summary>
        void Move(int x0, int y0, int x1, int y1)
        {
            int a = y0 * W + x0, b = y1 * W + x1;
            bool again = stamp[a] == Tick;
            int from = again ? origin[a] : y0, fromX = again ? originX[a] : x0;

            (Kind[a], Kind[b]) = (Kind[b], Kind[a]);
            (Life[a], Life[b]) = (Life[b], Life[a]);
            (Tone[a], Tone[b]) = (Tone[b], Tone[a]);

            stamp[b] = Tick;
            origin[b] = from;
            originX[b] = fromX;
            if (Kind[a] != Cell.Empty) { stamp[a] = Tick; origin[a] = y1; originX[a] = x1; }

            if (Kind[b] == Cell.Sand || Kind[b] == Cell.Water)
            {
                LongestFall = System.Math.Max(LongestFall, from - y1);
                if (y1 == from) LongestSlide = System.Math.Max(LongestSlide, System.Math.Abs(x1 - fromX));
            }
        }
    }
}
