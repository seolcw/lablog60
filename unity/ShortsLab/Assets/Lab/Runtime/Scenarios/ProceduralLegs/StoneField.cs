using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Uneven ground made of square stone columns. HeightAt stands in for the ray a game would cast
    /// straight down to find where a foot can land.
    /// </summary>
    public sealed class StoneField
    {
        public const float Cell = 0.5f;
        public const int Size = 112; // columns per side

        readonly float[] top = new float[Size * Size];

        public StoneField(int seed)
        {
            var r = new System.Random(seed);
            for (int z = 0; z < Size; z++)
                for (int x = 0; x < Size; x++)
                {
                    float h = Mathf.PerlinNoise(x * 0.06f + 7f, z * 0.06f) * 1.5f + Mathf.PerlinNoise(x * 0.19f, z * 0.19f + 4f) * 0.8f;
                    double odd = r.NextDouble();
                    if (odd < 0.12) h += 0.3f;
                    else if (odd < 0.18) h += 0.55f;
                    else if (odd < 0.24) h -= 0.35f;
                    top[z * Size + x] = Mathf.Round(h / 0.1f) * 0.1f;
                }
        }

        public float Column(int x, int z) => top[Mathf.Clamp(z, 0, Size - 1) * Size + Mathf.Clamp(x, 0, Size - 1)];

        public float HeightAt(Vector3 p) => Column(Mathf.FloorToInt(p.x / Cell) + Size / 2, Mathf.FloorToInt(p.z / Cell) + Size / 2);

        /// <summary>The same point, moved up or down onto the stone.</summary>
        public Vector3 OnGround(Vector3 p) => new Vector3(p.x, HeightAt(p), p.z);
    }
}
