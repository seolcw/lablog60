using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// A grid of open and wall cells on the ground plane. Positions are (x, z) in world units stored in a Vector2.
    /// Neighbor k runs counter-clockwise from +x; odd k is a diagonal and is refused when it would cut a wall corner.
    /// </summary>
    public sealed class GridMap
    {
        public static readonly int[] StepX = { 1, 1, 0, -1, -1, -1, 0, 1 };
        public static readonly int[] StepY = { 0, 1, 1, 1, 0, -1, -1, -1 };
        public static readonly int[] Cost = { 10, 14, 10, 14, 10, 14, 10, 14 };

        public readonly int Cols, Rows;
        public readonly float Cell;
        public readonly Vector2 Origin; // world position of the corner of cell (0, 0)
        public readonly bool[] Wall;

        /// <summary>Rows are listed far to near (the first string is the top row). '#' is a wall.</summary>
        public GridMap(string[] rowsFarToNear, float cell, Vector2 origin)
        {
            Rows = rowsFarToNear.Length;
            Cols = rowsFarToNear[0].Length;
            Cell = cell;
            Origin = origin;
            Wall = new bool[Cols * Rows];
            for (int row = 0; row < Rows; row++)
                for (int col = 0; col < Cols; col++)
                    Wall[Index(col, row)] = rowsFarToNear[Rows - 1 - row][col] == '#';
        }

        public int Count => Cols * Rows;
        public int Index(int col, int row) => row * Cols + col;
        public int Col(int cell) => cell % Cols;
        public int Row(int cell) => cell / Cols;

        public bool Open(int col, int row) =>
            col >= 0 && row >= 0 && col < Cols && row < Rows && !Wall[Index(col, row)];

        /// <summary>The open neighbor in direction k, or -1.</summary>
        public int Neighbor(int cell, int k)
        {
            int col = Col(cell), row = Row(cell);
            int nc = col + StepX[k], nr = row + StepY[k];
            if (!Open(nc, nr)) return -1;
            if ((k & 1) == 1 && (!Open(nc, row) || !Open(col, nr))) return -1;
            return Index(nc, nr);
        }

        /// <summary>The cell under a point, or -1 outside the grid.</summary>
        public int CellAt(Vector2 p)
        {
            int col = Mathf.FloorToInt((p.x - Origin.x) / Cell);
            int row = Mathf.FloorToInt((p.y - Origin.y) / Cell);
            if (col < 0 || row < 0 || col >= Cols || row >= Rows) return -1;
            return Index(col, row);
        }

        public Vector2 Center(int cell) =>
            Origin + new Vector2((Col(cell) + 0.5f) * Cell, (Row(cell) + 0.5f) * Cell);
    }

    /// <summary>Binary min-heap of (item, key) pairs. Shared by the flood fill and by A*.</summary>
    public sealed class MinHeap
    {
        int[] items = new int[256];
        int[] keys = new int[256];

        public int Count { get; private set; }

        public void Clear() => Count = 0;

        public void Push(int item, int key)
        {
            if (Count == items.Length)
            {
                System.Array.Resize(ref items, Count * 2);
                System.Array.Resize(ref keys, Count * 2);
            }
            int i = Count++;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (keys[parent] <= key) break;
                items[i] = items[parent];
                keys[i] = keys[parent];
                i = parent;
            }
            items[i] = item;
            keys[i] = key;
        }

        public int Pop(out int key)
        {
            int top = items[0];
            key = keys[0];
            Count--;
            if (Count > 0)
            {
                int item = items[Count], k = keys[Count], i = 0;
                while (true)
                {
                    int child = 2 * i + 1;
                    if (child >= Count) break;
                    if (child + 1 < Count && keys[child + 1] < keys[child]) child++;
                    if (keys[child] >= k) break;
                    items[i] = items[child];
                    keys[i] = keys[child];
                    i = child;
                }
                items[i] = item;
                keys[i] = k;
            }
            return top;
        }
    }
}
