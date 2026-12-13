using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Plain A* for one unit on a GridMap (octile heuristic, same step costs as the flow field).
    /// The scratch arrays are reused between searches; `visited` reports how many cells a search expanded.
    /// </summary>
    public sealed class GridAStar
    {
        readonly GridMap map;
        readonly int[] cost, parent, seen, closed;
        readonly MinHeap open = new MinHeap();
        readonly List<int> trace = new List<int>();
        int run;

        public GridAStar(GridMap map)
        {
            this.map = map;
            cost = new int[map.Count];
            parent = new int[map.Count];
            seen = new int[map.Count];
            closed = new int[map.Count];
        }

        /// <summary>Cells from start to the nearest goal, or null when there is no way.</summary>
        public int[] Find(int start, int[] goals, out int visited)
        {
            run++;
            visited = 0;
            open.Clear();
            cost[start] = 0;
            parent[start] = -1;
            seen[start] = run;
            open.Push(start, Estimate(start, goals));

            while (open.Count > 0)
            {
                int c = open.Pop(out _);
                if (closed[c] == run) continue;
                closed[c] = run;
                visited++;
                if (System.Array.IndexOf(goals, c) >= 0) return Trace(c);

                for (int k = 0; k < 8; k++)
                {
                    int n = map.Neighbor(c, k);
                    if (n < 0 || closed[n] == run) continue;
                    int nc = cost[c] + GridMap.Cost[k];
                    if (seen[n] == run && nc >= cost[n]) continue;
                    seen[n] = run;
                    cost[n] = nc;
                    parent[n] = c;
                    open.Push(n, nc + Estimate(n, goals));
                }
            }
            return null;
        }

        int Estimate(int cell, int[] goals)
        {
            int best = int.MaxValue;
            foreach (int goal in goals)
            {
                int dx = Mathf.Abs(map.Col(cell) - map.Col(goal));
                int dy = Mathf.Abs(map.Row(cell) - map.Row(goal));
                best = Mathf.Min(best, 10 * (dx + dy) - 6 * Mathf.Min(dx, dy));
            }
            return best;
        }

        int[] Trace(int end)
        {
            trace.Clear();
            for (int c = end; c >= 0; c = parent[c]) trace.Add(c);
            trace.Reverse();
            return trace.ToArray();
        }
    }
}
