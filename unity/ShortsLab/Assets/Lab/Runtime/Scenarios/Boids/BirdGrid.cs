using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// A uniform 3D grid for neighbor search. Cells are at least as wide as the search radius,
    /// so every neighbor of a bird sits in its own cell or in one of the 26 around it.
    /// Rebuilt every tick with a counting sort: no allocations after the first tick, same order every run.
    /// Birds outside the box are clamped into the edge cells, which keeps the search correct.
    /// </summary>
    public sealed class BirdGrid
    {
        const int MaxCellsPerAxis = 48;

        Vector3 origin;
        float cell;
        int nx, ny, nz;
        int[] start = new int[1]; // birds of cell c are items[start[c] .. start[c + 1])
        int[] fill = new int[0];
        int[] items = new int[0];
        int[] cellOf = new int[0];

        public void Build(Vector3[] pos, int count, Vector3 min, Vector3 max, float radius)
        {
            Vector3 size = max - min;
            float longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            cell = Mathf.Max(radius, longest / MaxCellsPerAxis, 0.05f);
            origin = min;
            nx = Mathf.Max(1, Mathf.CeilToInt(size.x / cell));
            ny = Mathf.Max(1, Mathf.CeilToInt(size.y / cell));
            nz = Mathf.Max(1, Mathf.CeilToInt(size.z / cell));

            int cells = nx * ny * nz;
            if (start.Length < cells + 1) { start = new int[cells + 1]; fill = new int[cells]; }
            if (items.Length < count) { items = new int[count]; cellOf = new int[count]; }
            System.Array.Clear(start, 0, cells + 1);
            System.Array.Clear(fill, 0, cells);

            for (int i = 0; i < count; i++)
            {
                int c = CellIndex(pos[i]);
                cellOf[i] = c;
                start[c + 1]++;
            }
            for (int c = 0; c < cells; c++) start[c + 1] += start[c];
            for (int i = 0; i < count; i++)
            {
                int c = cellOf[i];
                items[start[c] + fill[c]++] = i;
            }
        }

        int Axis(float v, float o, int n) => Mathf.Clamp(Mathf.FloorToInt((v - o) / cell), 0, n - 1);

        int CellIndex(Vector3 p) => (Axis(p.y, origin.y, ny) * nz + Axis(p.z, origin.z, nz)) * nx + Axis(p.x, origin.x, nx);

        /// <summary>Copies every bird in the 3x3x3 block of cells around p into found. Returns how many.</summary>
        public int Gather(Vector3 p, int[] found)
        {
            int cx = Axis(p.x, origin.x, nx), cy = Axis(p.y, origin.y, ny), cz = Axis(p.z, origin.z, nz);
            int n = 0;
            for (int y = Mathf.Max(0, cy - 1); y <= Mathf.Min(ny - 1, cy + 1); y++)
                for (int z = Mathf.Max(0, cz - 1); z <= Mathf.Min(nz - 1, cz + 1); z++)
                    for (int x = Mathf.Max(0, cx - 1); x <= Mathf.Min(nx - 1, cx + 1); x++)
                    {
                        int c = (y * nz + z) * nx + x;
                        for (int k = start[c]; k < start[c + 1]; k++) found[n++] = items[k];
                    }
            return n;
        }

        /// <summary>World-space corners of the 3x3x3 block of cells around p (for drawing it).</summary>
        public void Block(Vector3 p, out Vector3 min, out Vector3 max)
        {
            int cx = Axis(p.x, origin.x, nx), cy = Axis(p.y, origin.y, ny), cz = Axis(p.z, origin.z, nz);
            min = origin + new Vector3(Mathf.Max(0, cx - 1), Mathf.Max(0, cy - 1), Mathf.Max(0, cz - 1)) * cell;
            max = origin + new Vector3(Mathf.Min(nx, cx + 2), Mathf.Min(ny, cy + 2), Mathf.Min(nz, cz + 2)) * cell;
        }
    }
}
