using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// One loop, three searches. Every step opens the waiting tile with the lowest total, and the two switches
    /// decide what the total is made of:
    ///   CountSteps             Dijkstra's algorithm (every move costs 1 here, so it spreads like a ripple)
    ///   CountSteps + AddGuess  A*
    ///   AddGuess               greedy best-first search
    /// Movement is 4-way. The search advances one tile per call, so it can be watched.
    /// </summary>
    public sealed class PathSearch
    {
        public readonly bool CountSteps, AddGuess;

        /// <summary>1 is honest. Anything above it makes the guess too high, and the path may stop being the shortest.</summary>
        public int GuessTimes = 1;

        /// <summary>Tiles in the order they were checked.</summary>
        public readonly List<int> Checked = new List<int>();

        /// <summary>Start to goal, filled when the goal is reached.</summary>
        public readonly List<int> Path = new List<int>();

        public int Start { get; private set; }
        public int Goal { get; private set; }
        public bool Done { get; private set; }

        readonly GridMap map;
        readonly int[] steps, cameFrom;
        readonly bool[] reached, closed;
        readonly MinHeap open = new MinHeap();

        public PathSearch(GridMap map, bool countSteps, bool addGuess)
        {
            this.map = map;
            CountSteps = countSteps;
            AddGuess = addGuess;
            steps = new int[map.Count];
            cameFrom = new int[map.Count];
            reached = new bool[map.Count];
            closed = new bool[map.Count];
        }

        public int Steps(int tile) => steps[tile];
        public bool IsChecked(int tile) => closed[tile];
        public bool IsWaiting(int tile) => reached[tile] && !closed[tile];

        /// <summary>Steps left if there were no walls (times GuessTimes). At 1 it is never too high, so A* keeps the shortest path.</summary>
        public int Guess(int tile) =>
            GuessTimes * (Mathf.Abs(map.Col(tile) - map.Col(Goal)) + Mathf.Abs(map.Row(tile) - map.Row(Goal)));

        public int Total(int c)
        {
            int total = 0;
            if (CountSteps) total += steps[c];
            if (AddGuess) total += Guess(c);
            return total;
        }

        public void Begin(int start, int goal)
        {
            Start = start;
            Goal = goal;
            Done = false;
            Checked.Clear();
            Path.Clear();
            open.Clear();
            System.Array.Clear(reached, 0, reached.Length);
            System.Array.Clear(closed, 0, closed.Length);
            steps[start] = 0;
            cameFrom[start] = -1;
            reached[start] = true;
            Enqueue(start);
        }

        /// <summary>Checks one more tile. Returns false when there is nothing left to do.</summary>
        public bool Step()
        {
            while (!Done && open.Count > 0)
            {
                int current = open.Pop(out _);
                if (closed[current]) continue; // an older, longer entry of the same tile
                closed[current] = true;
                Checked.Add(current);
                if (current == Goal)
                {
                    Done = true;
                    for (int c = Goal; c >= 0; c = cameFrom[c]) Path.Add(c);
                    Path.Reverse();
                    return true;
                }

                for (int k = 0; k < 8; k += 2) // the four straight neighbors
                {
                    int next = map.Neighbor(current, k);
                    if (next < 0 || closed[next]) continue;
                    if (reached[next] && steps[next] <= steps[current] + 1) continue;
                    reached[next] = true;
                    steps[next] = steps[current] + 1;
                    cameFrom[next] = current;
                    Enqueue(next);
                }
                return true;
            }
            return false;
        }

        public void RunToEnd()
        {
            while (Step()) { }
        }

        // Lowest total first. Equal totals: the tile with the lower guess first, in all three searches.
        void Enqueue(int tile) => open.Push(tile, Total(tile) * 1024 + Guess(tile));
    }
}
