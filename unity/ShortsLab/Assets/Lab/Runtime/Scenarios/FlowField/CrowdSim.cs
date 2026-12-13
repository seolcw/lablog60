using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// A crowd walking to the exit of a walled court, steered in one of two ways:
    ///   per-unit A*   every unit asks for its own path; searches share a budget of cells per tick, so units queue
    ///   flow field    one flood from the exit; every unit reads the arrow of the cell it stands on
    /// Movement, separation and wall handling are identical in both, so only the path-finding cost differs.
    /// </summary>
    public sealed class CrowdSim
    {
        public const float Radius = 0.07f;
        public const float Speed = 2.4f;

        public struct Unit
        {
            public Vector2 P, V;
            public int[] Path;   // per-unit A* only
            public int Next;     // index of the path cell being walked to
            public bool Waiting; // still in the queue for a path
            public bool Arrived;
            public float Phase;  // walk cycle, for drawing
        }

        public readonly GridMap Map;
        public readonly FlowField Field;
        public readonly Unit[] Units;
        public readonly int[] Goals;
        public readonly bool PerUnit;

        /// <summary>Cells the path finder may visit per tick.</summary>
        public int Budget;

        /// <summary>While true nobody walks (used to show the field being built first).</summary>
        public bool Hold;

        public int Searches { get; private set; }
        public int CellsVisited { get; private set; }
        public int Waiting { get; private set; }
        public int Arrived { get; private set; }
        public int Ticks { get; private set; }

        /// <summary>Tick on which the last unit got its path (per-unit A*) or the field was finished; -1 until then.</summary>
        public int ReadyTick { get; private set; } = -1;

        readonly GridAStar astar;
        readonly Queue<int> requests = new Queue<int>();
        readonly int[] bucketHead, bucketNext;
        readonly float exitMinX, exitMaxX, top;
        int allowance;

        public CrowdSim(GridMap map, int[] goals, int unitCount, bool perUnit, int budget, int seed)
        {
            Map = map;
            Goals = goals;
            PerUnit = perUnit;
            Budget = budget;
            Field = new FlowField(map);
            astar = new GridAStar(map);
            Units = new Unit[unitCount];
            bucketHead = new int[map.Count];
            bucketNext = new int[unitCount];

            // The exit is the strip beyond the goal cells: units walk on through it and are gone.
            top = map.Origin.y + map.Rows * map.Cell;
            exitMinX = float.MaxValue;
            exitMaxX = float.MinValue;
            foreach (int g in goals)
            {
                float cx = map.Center(g).x;
                exitMinX = Mathf.Min(exitMinX, cx - map.Cell / 2f);
                exitMaxX = Mathf.Max(exitMaxX, cx + map.Cell / 2f);
            }

            Spawn(seed);
            if (perUnit)
            {
                // Units closest to the exit ask first.
                var order = new List<int>();
                for (int i = 0; i < Units.Length; i++) order.Add(i);
                order.Sort((a, b) => Units[b].P.y != Units[a].P.y ? Units[b].P.y.CompareTo(Units[a].P.y) : a.CompareTo(b));
                foreach (int i in order) requests.Enqueue(i);
                Waiting = Units.Length;
            }
            else Field.Begin(goals);
        }

        // Fill the near end of the court row by row on a jittered lattice.
        void Spawn(int seed)
        {
            var rng = new System.Random(seed);
            float width = Map.Cols * Map.Cell, depth = 3f;
            float spacing = Mathf.Min(0.22f, Mathf.Sqrt(width * depth / Units.Length) * 0.98f);
            int perRow = Mathf.FloorToInt((width - 0.3f) / spacing);
            for (int i = 0; i < Units.Length; i++)
            {
                int col = i % perRow, row = i / perRow;
                float x = Map.Origin.x + 0.15f + (col + 0.25f + (row % 2) * 0.5f) * spacing; // odd rows are offset by half a step
                float z = Map.Origin.y + 0.12f + row * spacing;
                Units[i].P = new Vector2(x + Jitter(rng), z + Jitter(rng));
                Units[i].Phase = (float)rng.NextDouble() * 6.28f;
                Units[i].Waiting = PerUnit;
            }
        }

        static float Jitter(System.Random rng) => ((float)rng.NextDouble() - 0.5f) * 0.03f;

        public void Step(float dt)
        {
            Think();
            if (!Hold) Move(dt);
            Ticks++;
        }

        // ------------------------------------------------------------------ path finding

        void Think()
        {
            if (!PerUnit)
            {
                if (Field.Done) return;
                int used = Field.Step(Budget);
                CellsVisited += used;
                if (used > 0) Searches = 1;
                if (Field.Done) ReadyTick = Ticks;
                return;
            }

            // A search cannot be paused halfway, so one that overruns is paid back on the following ticks.
            allowance = Mathf.Min(allowance + Budget, Budget);
            while (allowance > 0 && requests.Count > 0)
            {
                int i = requests.Dequeue();
                int start = Map.CellAt(Units[i].P);
                Units[i].Path = astar.Find(start, Goals, out int visited);
                Units[i].Next = 1;
                Units[i].Waiting = false;
                allowance -= visited;
                CellsVisited += visited;
                Searches++;
                Waiting--;
                if (requests.Count == 0) ReadyTick = Ticks;
            }
        }

        // ------------------------------------------------------------------ movement

        void Move(float dt)
        {
            for (int i = 0; i < Units.Length; i++)
            {
                ref Unit u = ref Units[i];
                if (u.Arrived) continue;

                Vector2 want = PerUnit ? FollowPath(ref u) : FollowField(u.P);
                u.V = Vector2.Lerp(u.V, want * Speed, 0.25f);
                Slide(ref u.P, u.V * dt);
                u.Phase += u.V.magnitude * dt * 14f;

                if (u.P.y > top + 0.45f)
                {
                    u.Arrived = true;
                    Arrived++;
                }
            }
            Separate();
            Separate(); // a second pass keeps a dense crowd from sinking into itself
        }

        Vector2 FollowField(Vector2 p)
        {
            if (p.y >= top) return TowardExit(p);
            int c = Map.CellAt(p);
            if (!Field.Reached(c)) return Vector2.zero;
            if (Field.Dist[c] == 0) return TowardExit(p);
            return Field.Flow(c);
        }

        Vector2 FollowPath(ref Unit u)
        {
            if (u.Path == null) return Vector2.zero;
            if (u.P.y >= top) return TowardExit(u.P);
            while (u.Next < u.Path.Length && (Map.Center(u.Path[u.Next]) - u.P).sqrMagnitude < 0.3f * 0.3f) u.Next++;
            if (u.Next >= u.Path.Length) return TowardExit(u.P);
            return (Map.Center(u.Path[u.Next]) - u.P).normalized;
        }

        // On a goal cell and beyond, head for the middle of the exit so nobody gets stuck against a gate post.
        Vector2 TowardExit(Vector2 p) => (new Vector2((exitMinX + exitMaxX) / 2f, top + 1f) - p).normalized;

        bool Blocked(Vector2 p)
        {
            if (p.y >= top) return p.x < exitMinX + Radius || p.x > exitMaxX - Radius;
            int c = Map.CellAt(p);
            return c < 0 || Map.Wall[c];
        }

        // Move along each axis on its own, so a unit slides along a wall instead of sticking to it.
        void Slide(ref Vector2 p, Vector2 step)
        {
            var px = new Vector2(p.x + step.x, p.y);
            if (!Blocked(px)) p = px;
            var py = new Vector2(p.x, p.y + step.y);
            if (!Blocked(py)) p = py;
        }

        // Push overlapping units apart. Units are bucketed by grid cell so only close pairs are tested.
        void Separate()
        {
            for (int c = 0; c < bucketHead.Length; c++) bucketHead[c] = -1;
            for (int i = 0; i < Units.Length; i++)
            {
                bucketNext[i] = -1;
                if (Units[i].Arrived) continue;
                int c = Map.CellAt(Units[i].P);
                if (c < 0) continue;
                bucketNext[i] = bucketHead[c];
                bucketHead[c] = i;
            }

            const float min = Radius * 2f;
            for (int i = 0; i < Units.Length; i++)
            {
                if (Units[i].Arrived) continue;
                int c = Map.CellAt(Units[i].P);
                if (c < 0) continue;
                int col = Map.Col(c), row = Map.Row(c);
                for (int dr = -1; dr <= 1; dr++)
                    for (int dc = -1; dc <= 1; dc++)
                    {
                        int nc = col + dc, nr = row + dr;
                        if (nc < 0 || nr < 0 || nc >= Map.Cols || nr >= Map.Rows) continue;
                        for (int j = bucketHead[Map.Index(nc, nr)]; j >= 0; j = bucketNext[j])
                        {
                            if (j <= i) continue;
                            Vector2 d = Units[j].P - Units[i].P;
                            float len = d.magnitude;
                            if (len >= min) continue;
                            Vector2 push = len > 1e-4f ? d / len : new Vector2(1f, 0f);
                            push *= (min - len) * 0.5f;
                            Slide(ref Units[i].P, -push);
                            Slide(ref Units[j].P, push);
                        }
                    }
            }
        }
    }
}
