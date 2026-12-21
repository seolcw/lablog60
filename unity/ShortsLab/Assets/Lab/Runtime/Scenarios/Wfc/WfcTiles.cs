using System.Collections.Generic;

namespace ShortsLab.Scenarios
{
    /// <summary>What a tile edge is made of. Two touching edges must fit (see WfcTiles.Fits).</summary>
    public enum Side { Grass, Sand, Water, Road, Door }

    /// <summary>What a tile is, for drawing. The rules only look at the four sides.</summary>
    public enum TileKind { Grass, Tree, Sand, Water, Road, House }

    /// <summary>One tile of the village set. Sides are listed north, east, south, west (north = toward the sea).</summary>
    public sealed class WfcTile
    {
        public int Id;
        public string Name;
        public TileKind Kind;
        public Side[] Sides;   // N, E, S, W
        public float Weight;   // how often it is picked when a cell collapses

        public bool Road(int dir) => Sides[dir] == Side.Road;
    }

    /// <summary>
    /// The village tile set: 19 tiles drawn in code (no sample tilesets are used).
    /// Grass, tree, sand and water have one side all round. Roads have road on 2, 3 or 4 sides, in every rotation.
    /// A house has its door on one of four sides, and a door must face a road, so every house touches a road.
    /// </summary>
    public static class WfcTiles
    {
        public const int N = 0, E = 1, S = 2, W = 3;

        public static int Opposite(int dir) => (dir + 2) % 4;

        /// <summary>The adjacency rule: road meets road, a door meets a road, water meets sand or water, grass and sand meet each other.</summary>
        public static bool Fits(Side a, Side b)
        {
            if (a == Side.Door || b == Side.Door) return a == Side.Road || b == Side.Road; // a door opens onto a road, never onto another door
            if (a == Side.Road || b == Side.Road) return a == b;
            if (a == Side.Water) return b == Side.Water || b == Side.Sand;
            if (b == Side.Water) return a == Side.Sand;
            return true; // grass and sand meet each other freely
        }

        public static WfcTile[] Build(float house = 1f, int maxRoads = 4)
        {
            var list = new List<WfcTile>();
            void Add(string name, TileKind kind, float weight, Side n, Side e, Side s, Side w) =>
                list.Add(new WfcTile { Id = list.Count, Name = name, Kind = kind, Weight = weight, Sides = new[] { n, e, s, w } });

            const Side G = Side.Grass, R = Side.Road, D = Side.Door;
            Add("grass", TileKind.Grass, 4f, G, G, G, G);
            Add("tree", TileKind.Tree, 2f, G, G, G, G);
            Add("sand", TileKind.Sand, 0.3f, Side.Sand, Side.Sand, Side.Sand, Side.Sand);
            Add("water", TileKind.Water, 0.2f, Side.Water, Side.Water, Side.Water, Side.Water);

            // Roads: every set of 2, 3 or 4 road sides (dead ends only happen at a door).
            for (int mask = 0; mask < 16; mask++)
            {
                int bits = (mask & 1) + (mask >> 1 & 1) + (mask >> 2 & 1) + (mask >> 3 & 1);
                if (bits < 2 || bits > maxRoads) continue;
                bool straight = mask == 0b0101 || mask == 0b1010;
                float weight = bits == 4 ? 0.1f : bits == 3 ? 0.2f : straight ? 0.8f : 0.5f;
                Side Pick(int dir) => (mask >> dir & 1) == 1 ? R : G;
                Add("road", TileKind.Road, weight, Pick(N), Pick(E), Pick(S), Pick(W));
            }

            // Houses: the door side must face a road.
            for (int door = 0; door < 4; door++)
                Add("house", TileKind.House, 1.0f * house, door == N ? D : G, door == E ? D : G, door == S ? D : G, door == W ? D : G);

            return list.ToArray();
        }
    }
}
