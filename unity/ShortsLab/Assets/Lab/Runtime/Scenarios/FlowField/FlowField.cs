using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// A flow field: one flood from the goal gives every cell its distance, and every cell then points
    /// at its lowest neighbor. Any number of units can follow it by reading the arrow under their feet.
    /// The flood is Dijkstra on the grid (10 per straight step, 14 per diagonal) and can be run a few
    /// cells at a time, which the demo uses to show it spreading.
    /// </summary>
    public sealed class FlowField
    {
        public const int Unreached = int.MaxValue;

        /// <summary>Cost to walk from each cell to the goal.</summary>
        public readonly int[] Dist;

        /// <summary>Direction index (see GridMap.StepX/StepY) each cell points in; -1 for goals and unreached cells.</summary>
        public readonly sbyte[] Dir;

        /// <summary>Cells in the order the flood settled them.</summary>
        public readonly List<int> Order = new List<int>();

        public int Visited => Order.Count;
        public bool Done => open.Count == 0;
        public int MaxDist { get; private set; }

        readonly GridMap map;
        readonly MinHeap open = new MinHeap();

        public FlowField(GridMap map)
        {
            this.map = map;
            Dist = new int[map.Count];
            Dir = new sbyte[map.Count];
            for (int i = 0; i < Dist.Length; i++)
            {
                Dist[i] = Unreached; // nothing is reached until Begin has run
                Dir[i] = -1;
            }
        }

        public void Begin(int[] goals)
        {
            Order.Clear();
            open.Clear();
            MaxDist = 0;
            for (int i = 0; i < Dist.Length; i++)
            {
                Dist[i] = Unreached;
                Dir[i] = -1;
            }
            foreach (int goal in goals)
            {
                Dist[goal] = 0;
                open.Push(goal, 0);
            }
        }

        /// <summary>Settles up to `budget` cells and returns how many it settled.</summary>
        public int Step(int budget)
        {
            int used = 0;
            while (used < budget && open.Count > 0)
            {
                int c = open.Pop(out int d);
                if (d > Dist[c]) continue; // an older, longer entry for this cell
                used++;
                Order.Add(c);
                MaxDist = d;
                Aim(c);
                for (int k = 0; k < 8; k++)
                {
                    int n = map.Neighbor(c, k);
                    if (n < 0) continue;
                    int nd = d + GridMap.Cost[k];
                    if (nd >= Dist[n]) continue;
                    Dist[n] = nd;
                    open.Push(n, nd);
                }
            }
            return used;
        }

        // Point the cell at its lowest neighbor. Everything lower is already settled.
        void Aim(int c)
        {
            int best = Dist[c];
            for (int k = 0; k < 8; k++)
            {
                int n = map.Neighbor(c, k);
                if (n < 0 || Dist[n] >= best) continue;
                best = Dist[n];
                Dir[c] = (sbyte)k;
            }
        }

        public bool Reached(int cell) => cell >= 0 && Dist[cell] != Unreached;

        /// <summary>Unit vector of the arrow in a cell; zero on goals and unreached cells.</summary>
        public Vector2 Flow(int cell)
        {
            if (cell < 0 || Dir[cell] < 0) return Vector2.zero;
            int k = Dir[cell];
            return new Vector2(GridMap.StepX[k], GridMap.StepY[k]).normalized;
        }
    }
}
