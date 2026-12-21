using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// An empty plot on a seaside hill fills itself in with a village, one tile at a time (HD-2D stage).
    /// The rules live in WfcGrid and WfcTiles; this file is the stage, the tiles' models and the HUD.
    ///   before    every cell gets a random tile, no rules: roads that go nowhere, doors that open onto grass
    ///   after     Wave Function Collapse: fewest options first, and every collapse spreads to the neighbors
    ///   nospread  any cell, and a collapse only tells its four neighbors: it runs into dead ends and starts over
    /// In manual control, Jump builds a new village with the next seed.
    /// Parameters: cols, rows (grid size), sea (1: the far row may only be water), speed (ticks per tile),
    /// wait (ticks before the first tile), hold (ticks a dead end stays on screen), nums (0: hide how many options each open cell has left),
    /// view (0 high diagonal, 1 the same from closer, 2 rising hook shot, 3 close over the middle), seed, hud=0 (no HUD), seconds, house (weight).
    /// The "Hitboxes" switch of the lab hides the HUD too.
    /// </summary>
    public sealed class WfcScenario : Scenario
    {
        public override string Id => "wfc";
        public override string[] Variants => new[] { "before", "after", "nospread" };
        public override float DurationSeconds => seconds;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        enum Phase { Waiting, Running, Broken, Done }

        static readonly Color Yellow = new Color32(255, 220, 100, 255); // brand yellow #ffdc64
        static readonly Color Red = new Color32(220, 44, 52, 255);      // brand red #dc2c34
        static readonly Color White = new Color(0.97f, 0.98f, 1f);
        static readonly Color Ink = new Color(0.05f, 0.08f, 0.14f, 0.82f);

        int cols, rows, speed, wait, hold, view, seed;
        float seconds;
        bool sea, nums, hud;

        WfcTile[] tiles;
        WfcGrid grid;
        System.Random dice;          // the "before" variant's own dice
        readonly List<int> order = new List<int>();
        int orderAt;

        int ticks, phaseTick, attempt, restarts, broken = -1, chosen = -1;
        Phase phase;
        int[] shown, popTick, changedTick;

        Hd2dKit kit;
        Mascot hero;
        Transform[] cellRoots;
        MeshRenderer[] slabs;
        GameObject[] active;
        readonly Dictionary<int, GameObject> built = new Dictionary<int, GameObject>();
        readonly Dictionary<int, Material> roadMats = new Dictionary<int, Material>();
        Material grassMat, sandMat, waterMat, soilMat, soilRedMat, wallMat, roofMat, roof2Mat, doorMat, glassMat, trunkMat, leafMat, leaf2Mat, chimneyMat, flowerMat;

        protected override void Setup()
        {
            cols = Ctx.Params.GetInt("cols", 10);
            rows = Ctx.Params.GetInt("rows", 14);
            sea = Ctx.Params.GetBool("sea", false);
            speed = Mathf.Max(1, Ctx.Params.GetInt("speed", 2));
            wait = Ctx.Params.GetInt("wait", 30);
            hold = Ctx.Params.GetInt("hold", 45);
            nums = Ctx.Params.GetBool("nums", true);
            hud = Ctx.Params.GetBool("hud", true);
            view = Ctx.Params.GetInt("view", 0);
            seed = Ctx.Params.GetInt("seed", 7);
            seconds = Ctx.Params.GetFloat("seconds", 12f);

            tiles = WfcTiles.Build(Ctx.Params.GetFloat("house", 1f));
            var pick = Variant == "nospread" ? WfcGrid.Order.AnyCell : WfcGrid.Order.Fewest;
            grid = new WfcGrid(cols, rows, tiles, pick) { Spread = Variant != "nospread" };

            int n = cols * rows;
            shown = new int[n];
            popTick = new int[n];
            changedTick = new int[n];
            cellRoots = new Transform[n];
            slabs = new MeshRenderer[n];
            active = new GameObject[n];

            kit = new Hd2dKit(Ctx);
            BuildLook();
            BuildMaterials();
            BuildHill();
            BuildPlot();

            hero = new Mascot(Ctx, "Hero", MascotLook.Hero(), 0, 0.024f) { Tilt = 24f };
            var skin = kit.Emissive(kit.White, new Color(0.22f, 0.2f, 0.18f));
            skin.SetFloat("_SpriteNormal", 1f);
            hero.UseInStage(skin, -0.9f);

            Restart();
            phase = Phase.Waiting;
            phaseTick = 0;
            int prefill = Ctx.Params.GetInt("prefill", 0); // start with this many tiles already down
            for (int i = 0; i < prefill && phase == Phase.Waiting; i++) StepOnce();
            for (int c = 0; c < popTick.Length; c++) popTick[c] = -100;

            if (Ctx.Params.GetBool("stats", false)) LogStats();
            Debug.Log($"[ShortsLab] wfc {Variant}: {cols}x{rows} = {n} cells, {tiles.Length} tiles, sea row {sea}, seed {seed}");
        }

        // ------------------------------------------------------------------ rules

        public override void Tick(float dt)
        {
            ticks++;
            if (Ctx.Input.Pressed(LabButton.Jump)) // web demo: a new village with the next seed
            {
                seed += 1000;
                attempt = restarts = 0;
                Restart();
                phase = Phase.Running;
                return;
            }

            switch (phase)
            {
                case Phase.Waiting:
                    if (ticks >= wait) { phase = Phase.Running; phaseTick = ticks; }
                    break;
                case Phase.Running:
                    if ((ticks - phaseTick) % speed == 0) StepOnce();
                    break;
                case Phase.Broken:
                    if (ticks - phaseTick >= hold)
                    {
                        restarts++;
                        attempt++;
                        Restart();
                        phase = Phase.Running;
                    }
                    break;
            }
        }

        void Restart()
        {
            if (Variant == "before")
            {
                dice = new System.Random(seed + attempt * 7919);
                order.Clear();
                for (int c = 0; c < cols * rows; c++) order.Insert(dice.Next(order.Count + 1), c);
                orderAt = 0;
            }
            else grid.Reset(seed + attempt * 7919, sea);

            for (int c = 0; c < shown.Length; c++)
            {
                shown[c] = -1;
                changedTick[c] = -100000; // never highlighted until it really shrinks
            }
            broken = chosen = -1;
            phaseTick = ticks;
        }

        void StepOnce()
        {
            if (Variant == "before")
            {
                if (orderAt >= order.Count) { phase = Phase.Done; return; }
                int c = order[orderAt++];
                if (sea && c / cols == rows - 1) Place(c, 3); // the far row is sea here too
                else Place(c, RandomTile());
                return;
            }

            var result = grid.Step();
            if (result == WfcGrid.Result.Done) { phase = Phase.Done; return; }
            Place(grid.LastCell, grid.TileOf(grid.LastCell));
            foreach (int c in grid.Changed) changedTick[c] = ticks;
            if (result == WfcGrid.Result.Contradiction)
            {
                broken = grid.Broken;
                phase = Phase.Broken;
                phaseTick = ticks;
            }
        }

        void Place(int cell, int tile)
        {
            shown[cell] = tile;
            popTick[cell] = ticks;
            chosen = cell;
        }

        int RandomTile()
        {
            float total = 0f;
            foreach (var t in tiles) total += t.Weight;
            float r = (float)dice.NextDouble() * total;
            for (int t = 0; t < tiles.Length; t++)
            {
                r -= tiles[t].Weight;
                if (r <= 0f) return t;
            }
            return tiles.Length - 1;
        }

        /// <summary>Edges between two placed tiles that break the rules (only the "before" variant has any).</summary>
        int BrokenEdges(List<Vector4> where)
        {
            int k = 0;
            for (int c = 0; c < shown.Length; c++)
            {
                if (shown[c] < 0) continue;
                for (int d = 0; d < 2; d++) // north and east: each edge once
                {
                    int nb = grid.Neighbor(c, d);
                    if (nb < 0 || shown[nb] < 0) continue;
                    if (WfcTiles.Fits(tiles[shown[c]].Sides[d], tiles[shown[nb]].Sides[WfcTiles.Opposite(d)])) continue;
                    k++;
                    if (where == null) continue;
                    float x = c % cols, z = c / cols;
                    where.Add(d == WfcTiles.N ? new Vector4(x, z + 1f, x + 1f, z + 1f) : new Vector4(x + 1f, z, x + 1f, z + 1f));
                }
            }
            return k;
        }

        int Placed()
        {
            int k = 0;
            foreach (int s in shown) if (s >= 0) k++;
            return k;
        }

        void LogStats()
        {
            foreach (var mode in new[] { "fewest+spread", "any+spread", "fewest+nospread", "any+nospread" })
            {
                var g = new WfcGrid(cols, rows, tiles, mode.StartsWith("fewest") ? WfcGrid.Order.Fewest : WfcGrid.Order.AnyCell) { Spread = mode.EndsWith("+spread") };
                int runs = 200, first = 0, gaveUp = 0;
                for (int s = 0; s < runs; s++)
                {
                    int t = g.Solve(s * 1000, sea, 50);
                    if (t == 1) first++;
                    if (t > 50) gaveUp++;
                }
                Debug.Log($"[ShortsLab] wfc stats {mode}: finished on the first try {first}/{runs}, gave up after 50 tries {gaveUp}/{runs}");
            }
        }

        // ------------------------------------------------------------------ stage

        void BuildLook()
        {
            Ctx.Background = new Color(0.56f, 0.76f, 0.92f);
            Ctx.Look.FogColor = new Color(0.72f, 0.84f, 0.92f);
            Ctx.Look.FogStart = 30f;
            Ctx.Look.FogEnd = 120f;
            Ctx.Look.FogMax = 0.75f;
            Ctx.Look.FocusRange = 9f;
            Ctx.Look.FocusFalloff = 14f;
            Ctx.Look.BlurStrength = 0.8f;
            Ctx.Look.BloomThreshold = 0.9f;
            Ctx.Look.BloomIntensity = 0.6f;
            Ctx.Look.Vignette = 0.55f;
            Ctx.Look.Contrast = 1.05f;
            Ctx.Look.Saturation = 1.08f;
            Ctx.Look.Ambient = new Color(0.5f, 0.56f, 0.66f);
            kit.Sun(new Vector3(-0.55f, -0.6f, 0.45f), new Color(1f, 0.94f, 0.82f), 1.05f); // low morning sun from the east
        }

        void BuildMaterials()
        {
            grassMat = kit.Lit(Grass(false));
            flowerMat = kit.Lit(Plain(C(255, 255, 255)));
            sandMat = kit.Lit(Sand());
            waterMat = kit.Emissive(Water(), new Color(0.05f, 0.16f, 0.17f));
            soilMat = kit.Lit(Soil(false));
            soilRedMat = kit.Emissive(Soil(true), new Color(0.35f, 0.04f, 0.05f));
            wallMat = kit.Lit(Wall());
            roofMat = kit.Lit(Roof(C(48, 104, 186)));
            roof2Mat = kit.Lit(Roof(C(70, 140, 206)));
            doorMat = kit.Lit(Plain(C(120, 78, 52)));
            glassMat = kit.Lit(Plain(C(44, 70, 110)));
            trunkMat = kit.Lit(Plain(C(118, 84, 60)));
            leafMat = kit.Lit(Leaves(C(70, 140, 80)));
            leaf2Mat = kit.Lit(Leaves(C(96, 166, 92)));
            chimneyMat = kit.Lit(Plain(C(220, 44, 52)));
        }

        void BuildHill()
        {
            float shore = sea ? rows - 1f : rows + 5f; // where the hill meets the beach
            var hill = kit.Lit(Grass(true));
            kit.Box("Hill", new Vector3(-40f, -3f, -40f), new Vector3(cols + 40f, -0.06f, shore), hill, false);
            kit.Box("Beach", new Vector3(-40f, -3f, shore), new Vector3(cols + 40f, -0.1f, shore + 1.6f), sandMat, false);
            kit.Box("Sea", new Vector3(-200f, -3f, shore + 1.6f), new Vector3(cols + 200f, -0.16f, 400f), waterMat, false);
            if (sea) kit.Box("SeaUnderPlot", new Vector3(-0.2f, -3f, rows - 1f), new Vector3(cols + 0.2f, -0.16f, shore + 1.6f), waterMat, false);

            // A low stone curb around the plot (open on the sea side when the far row is sea).
            var curb = kit.Lit(Stone());
            float back = sea ? shore : rows;
            kit.Box("Curb", new Vector3(-0.16f, -0.06f, -0.16f), new Vector3(cols + 0.16f, 0.06f, 0f), curb);
            kit.Box("Curb", new Vector3(-0.16f, -0.06f, 0f), new Vector3(0f, 0.06f, back), curb);
            kit.Box("Curb", new Vector3(cols, -0.06f, 0f), new Vector3(cols + 0.16f, 0.06f, back), curb);
            if (!sea) kit.Box("Curb", new Vector3(-0.16f, -0.06f, rows), new Vector3(cols + 0.16f, 0.06f, rows + 0.16f), curb);

            // Trees, rocks and mounds around the plot; none in front of the camera.
            var r = new System.Random(31);
            var rock = kit.Lit(Stone());
            int placed = 0;
            for (int tries = 0; placed < 70 && tries < 3000; tries++)
            {
                float x = (float)(r.NextDouble() * (cols + 28.0) - 14.0), z = (float)(r.NextDouble() * (shore + 14.0) - 14.0);
                if (z > shore - 0.8f) continue;
                if (x > -2.8f && x < cols + 1.4f && z > -1.4f && z < rows + 1.2f) continue; // the plot, and the mascot on its left
                if (z < -1.4f && x > cols * 0.5f - 3f) continue; // the camera looks over here
                if (r.NextDouble() < 0.7)
                {
                    float s = 0.7f + (float)r.NextDouble() * 0.6f;
                    Tree(null, new Vector3(x, -0.06f, z), s, placed % 2 == 0 ? leafMat : leaf2Mat);
                }
                else
                {
                    float w = 0.2f + (float)r.NextDouble() * 0.3f;
                    kit.Box("Rock", new Vector3(x - w, -0.06f, z - w * 0.8f), new Vector3(x + w, 0.05f + w * 0.5f, z + w * 0.8f), rock);
                }
                placed++;
            }

            // A few boats on the sea.
            var hull = kit.Lit(Plain(C(240, 240, 236)));
            var sail = kit.Lit(Plain(C(250, 250, 246)));
            var stripe = kit.Lit(Plain(C(220, 44, 52)));
            for (int i = 0; i < 4; i++)
            {
                float x = -6f + i * 6.5f + (i % 2) * 2.2f, z = shore + 7f + i * 5.5f;
                kit.Box("Hull", new Vector3(x - 0.6f, -0.2f, z - 0.22f), new Vector3(x + 0.6f, 0.05f, z + 0.22f), hull);
                kit.Box("Stripe", new Vector3(x - 0.61f, -0.05f, z - 0.23f), new Vector3(x + 0.61f, 0.0f, z + 0.23f), stripe);
                kit.Box("Sail", new Vector3(x - 0.05f, 0.05f, z - 0.02f), new Vector3(x + 0.35f, 0.95f, z + 0.02f), sail);
            }
        }

        void BuildPlot()
        {
            for (int c = 0; c < cols * rows; c++)
            {
                var root = new GameObject("Cell" + c).transform;
                root.SetParent(Ctx.Root, false);
                root.localPosition = new Vector3(c % cols, 0f, c / cols);
                cellRoots[c] = root;
                slabs[c] = Local(kit.Box("Lot", new Vector3(0.04f, -0.2f, 0.04f), new Vector3(0.96f, -0.045f, 0.96f), soilMat, false), root);
            }
        }

        static MeshRenderer Local(MeshRenderer mr, Transform parent)
        {
            mr.transform.SetParent(parent, false);
            return mr;
        }

        /// <summary>The model of one tile in one cell, built the first time it is needed and kept for restarts.</summary>
        GameObject TileModel(int cell, int tile)
        {
            int key = cell * 64 + tile;
            if (built.TryGetValue(key, out var go)) return go;
            go = new GameObject("Tile");
            var root = go.transform;
            root.SetParent(cellRoots[cell], false);
            var t = tiles[tile];
            int hash = (cell * 73 + 11) % 97;
            switch (t.Kind)
            {
                case TileKind.Grass:
                    Part(kit.Box("Grass", new Vector3(0f, -0.16f, 0f), new Vector3(1f, 0f, 1f), grassMat, false));
                    for (int k = 0; k < 3; k++)
                    {
                        float fx = 0.2f + ((hash * (k + 3)) % 60) / 100f, fz = 0.2f + ((hash * (k + 7)) % 60) / 100f;
                        Part(kit.Box("Flower", new Vector3(fx, 0f, fz), new Vector3(fx + 0.05f, 0.05f, fz + 0.05f), k == 1 ? chimneyMat : flowerMat));
                    }
                    break;
                case TileKind.Tree:
                    Part(kit.Box("Grass", new Vector3(0f, -0.16f, 0f), new Vector3(1f, 0f, 1f), grassMat, false));
                    Tree(root, new Vector3(0.5f, 0f, 0.5f), 0.95f, hash % 2 == 0 ? leafMat : leaf2Mat);
                    break;
                case TileKind.Sand:
                    Part(kit.Box("Sand", new Vector3(0f, -0.16f, 0f), new Vector3(1f, -0.04f, 1f), sandMat, false));
                    break;
                case TileKind.Water:
                    Part(kit.Box("Water", new Vector3(0f, -0.2f, 0f), new Vector3(1f, -0.13f, 1f), waterMat, false));
                    break;
                case TileKind.Road:
                    Part(kit.Box("Road", new Vector3(0f, -0.16f, 0f), new Vector3(1f, 0f, 1f), RoadMat(t), false));
                    break;
                case TileKind.House:
                    House(root, t, hash);
                    break;
            }
            built[key] = go;
            go.SetActive(false);
            return go;

            void Part(MeshRenderer mr) => mr.transform.SetParent(root, false);
        }

        void House(Transform root, WfcTile t, int hash)
        {
            int door = 0;
            for (int d = 0; d < 4; d++) if (t.Sides[d] == Side.Door) door = d;
            // The ground carries a path from the door to the road.
            Put(kit.Box("Yard", new Vector3(0f, -0.16f, 0f), new Vector3(1f, 0f, 1f), RoadMatMask(1 << door), false));

            // Model it with the door facing south, then turn the whole house.
            var house = new GameObject("House").transform;
            house.SetParent(root, false);
            house.localPosition = new Vector3(0.5f, 0f, 0.5f);
            house.localRotation = Quaternion.Euler(0f, (door + 2) % 4 * 90f, 0f);
            float h = 0.42f + (hash % 3) * 0.06f;
            var roof = hash % 2 == 0 ? roofMat : roof2Mat;
            In(kit.Box("Walls", new Vector3(-0.32f, 0f, -0.28f), new Vector3(0.32f, h, 0.3f), wallMat));
            for (int k = 0; k < 4; k++) // a stepped roof, ridge from left to right
            {
                float inset = k * 0.11f;
                In(kit.Box("Roof", new Vector3(-0.38f, h + k * 0.07f, -0.36f + inset), new Vector3(0.38f, h + (k + 1) * 0.07f, 0.38f - inset), roof));
            }
            In(kit.Box("Chimney", new Vector3(0.14f, h + 0.1f, 0.05f), new Vector3(0.24f, h + 0.36f, 0.15f), chimneyMat));
            In(kit.Box("Door", new Vector3(-0.08f, 0f, -0.31f), new Vector3(0.08f, 0.26f, -0.27f), doorMat));
            In(kit.Box("Window", new Vector3(0.14f, h * 0.45f, -0.3f), new Vector3(0.25f, h * 0.45f + 0.11f, -0.27f), glassMat));
            In(kit.Box("Window", new Vector3(-0.25f, h * 0.45f, -0.3f), new Vector3(-0.14f, h * 0.45f + 0.11f, -0.27f), glassMat));
            In(kit.Box("Window", new Vector3(0.31f, h * 0.45f, -0.06f), new Vector3(0.34f, h * 0.45f + 0.11f, 0.06f), glassMat));
            In(kit.Box("Window", new Vector3(-0.34f, h * 0.45f, -0.06f), new Vector3(-0.31f, h * 0.45f + 0.11f, 0.06f), glassMat));

            void Put(MeshRenderer mr) => mr.transform.SetParent(root, false);
            void In(MeshRenderer mr) => mr.transform.SetParent(house, false);
        }

        void Tree(Transform parent, Vector3 at, float s, Material leaves)
        {
            var root = new GameObject("Tree").transform;
            root.SetParent(parent != null ? parent : Ctx.Root, false);
            root.localPosition = at;
            root.localScale = Vector3.one * s;
            void In(MeshRenderer mr) => mr.transform.SetParent(root, false);
            In(kit.Box("Trunk", new Vector3(-0.06f, 0f, -0.06f), new Vector3(0.06f, 0.26f, 0.06f), trunkMat));
            In(kit.Box("Leaves", new Vector3(-0.3f, 0.22f, -0.3f), new Vector3(0.3f, 0.56f, 0.3f), leaves));
            In(kit.Box("Leaves", new Vector3(-0.2f, 0.56f, -0.2f), new Vector3(0.2f, 0.78f, 0.2f), leaves));
        }

        Material RoadMat(WfcTile t)
        {
            int mask = 0;
            for (int d = 0; d < 4; d++) if (t.Road(d)) mask |= 1 << d;
            return RoadMatMask(mask);
        }

        Material RoadMatMask(int mask)
        {
            if (roadMats.TryGetValue(mask, out var m)) return m;
            m = kit.Lit(Road(mask));
            roadMats[mask] = m;
            return m;
        }

        // ------------------------------------------------------------------ drawing

        public override void SyncVisuals()
        {
            PlaceCamera(out float yaw);

            for (int c = 0; c < shown.Length; c++)
            {
                GameObject want = shown[c] >= 0 ? TileModel(c, shown[c]) : null;
                if (active[c] != want)
                {
                    if (active[c] != null) active[c].SetActive(false);
                    if (want != null) want.SetActive(true);
                    active[c] = want;
                }
                slabs[c].enabled = want == null;
                slabs[c].sharedMaterial = c == broken ? soilRedMat : soilMat;
                if (want == null) continue;
                // Pop up out of the ground: grow from flat with a small overshoot.
                float k = Mathf.Clamp01((ticks - popTick[c]) / 10f);
                float grow = k >= 1f ? 1f : Mathf.Lerp(0.05f, 1f, k) + Mathf.Sin(k * Mathf.PI) * 0.18f;
                want.transform.localScale = new Vector3(1f, grow, 1f);
            }

            // The mascot watches from the front corner and jumps when the village is done.
            bool done = phase == Phase.Done;
            bool sad = phase == Phase.Broken;
            float hop = done ? Mathf.Abs(Mathf.Sin((ticks - phaseTick) * 0.12f)) * 0.16f : 0f;
            hero.Yaw = yaw;
            hero.StageZ = rows * 0.45f;
            hero.Apply(new MascotPose
            {
                X = cols <= 6 || view == 1 ? -0.75f : -1.3f, // closer shots need the mascot nearer the plot
                FeetY = -0.06f + hop,
                Side = 1,
                Air = done && hop > 0.02f,
                Vy = 1f,
                Punch = -1f,
                Hurt = sad,
                Frame = ticks,
            });
        }

        void PlaceCamera(out float yaw)
        {
            float t = ticks / 60f;
            var center = new Vector3(cols / 2f, 0f, rows / 2f + rows * 0.06f); // a little behind the middle: the plot sits low, clear of the counters
            float size = Mathf.Max(cols * 1.45f, rows * 1.05f);
            float pitch = 52f, dist = size * 2.1f;
            yaw = -15f + t * 0.8f; // a slow drift keeps the shot alive
            if (view == 1)
            {
                dist *= 0.9f;
                pitch = 56f;
            }
            else if (view == 2) // the hook: start close and low over the plot, rise while it fills
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Mathf.Max(1f, seconds - 1f)));
                dist *= Mathf.Lerp(0.55f, 1f, k);
                pitch = Mathf.Lerp(38f, 54f, k);
                yaw = Mathf.Lerp(-26f, -12f, k);
            }
            else if (view == 3) // close over the middle of the plot, sliding sideways
            {
                dist *= 0.42f;
                pitch = 48f;
                center += new Vector3((t - seconds * 0.5f) * 0.12f, 0f, -rows * 0.1f);
            }
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            var cam = Ctx.Camera;
            cam.transform.position = center - rot * Vector3.forward * dist;
            cam.transform.rotation = rot;
            cam.fieldOfView = 50f;
            Ctx.Look.FocusDistance = dist;
        }

        public override void DrawHud(DebugDraw d)
        {
            for (int i = 0; i < 50; i++) // darken the bottom, where the captions go
                d.Fill(new Rect(0f, i * 8f, LabConst.OutWidth, 8f), new Color(0.04f, 0.07f, 0.12f, 0.5f * (1f - i / 50f)));
            if (!hud || !Ctx.ShowDebug) return;

            float px = cols * rows <= 36 ? 9f : 5f;
            if (nums && Variant != "before")
                for (int c = 0; c < shown.Length; c++)
                {
                    if (shown[c] >= 0) continue;
                    var s = ToScreen(c % cols + 0.5f, c / cols + 0.5f);
                    if (s.z <= 0f) continue;
                    string text = grid.Count(c).ToString();
                    float w = HudFont.Width(text, px);
                    bool fresh = ticks - changedTick[c] < Mathf.Max(speed, 12);
                    var col = c == broken ? Red : fresh ? Yellow : White;
                    d.Fill(new Rect(s.x - w / 2f - px, s.y - px * 3.5f, w + px * 2f, px * 7f), Ink);
                    HudFont.Draw(d, text, s.x - w / 2f, s.y - px * 2.5f, px, col);
                }

            if (chosen >= 0 && phase == Phase.Running) Outline(chosen, Yellow);
            if (broken >= 0)
            {
                Outline(broken, Red);
                var s = ToScreen(broken % cols + 0.5f, broken / cols + 1.4f);
                Label("NO TILE FITS", s, Red);
            }

            var edges = new List<Vector4>();
            int bad = Variant == "before" ? BrokenEdges(edges) : 0;
            foreach (var e in edges)
                for (int i = 0; i <= 6; i++)
                {
                    var s = ToScreen(Mathf.Lerp(e.x, e.z, i / 6f), Mathf.Lerp(e.y, e.w, i / 6f));
                    if (s.z > 0f) d.Fill(new Rect(s.x - 6f, s.y - 6f, 12f, 12f), Red);
                }

            // Counters at the top, under the title band.
            string line1 = $"PLACED {Placed()}/{cols * rows}";
            string line2 = Variant == "before" ? $"BROKEN EDGES {bad}" : $"RESTARTS {restarts}";
            var c2 = Variant == "before" || restarts > 0 ? Red : White;
            const float hp = 7f;
            float w1 = Mathf.Max(HudFont.Width(line1, hp), HudFont.Width(line2, hp));
            float x0 = LabConst.OutWidth / 2f - w1 / 2f, y0 = 1340f;
            d.Fill(new Rect(x0 - 26f, y0 - 24f, w1 + 52f, 128f), Ink);
            HudFont.Draw(d, line1, x0, y0 + 56f, hp, White);
            HudFont.Draw(d, line2, x0, y0, hp, c2);

            void Outline(int cell, Color col)
            {
                float x = cell % cols, z = cell / cols;
                Dots(x, z, x + 1f, z, col);
                Dots(x + 1f, z, x + 1f, z + 1f, col);
                Dots(x + 1f, z + 1f, x, z + 1f, col);
                Dots(x, z + 1f, x, z, col);
            }

            void Dots(float ax, float az, float bx, float bz, Color col)
            {
                for (int i = 0; i <= 8; i++)
                {
                    var s = ToScreen(Mathf.Lerp(ax, bx, i / 8f), Mathf.Lerp(az, bz, i / 8f));
                    if (s.z > 0f) d.Fill(new Rect(s.x - 5f, s.y - 5f, 10f, 10f), col);
                }
            }

            void Label(string text, Vector3 s, Color col)
            {
                if (s.z <= 0f) return;
                float w = HudFont.Width(text, 6f);
                float x = Mathf.Clamp(s.x, w / 2f + 40f, LabConst.OutWidth - w / 2f - 40f);
                d.Fill(new Rect(x - w / 2f - 14f, s.y - 12f, w + 28f, 54f), Ink);
                HudFont.Draw(d, text, x - w / 2f, s.y, 6f, col);
            }
        }

        Vector3 ToScreen(float x, float z) => Ctx.Camera.WorldToScreenPoint(new Vector3(x, 0.02f, z));

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        Texture2D Plain(Color32 c) => new PixelPaint(2, 2).Fill(c).ToTexture(Ctx);

        // Tile textures are 50 texels wide: exactly one meter, so every cell starts on a texel edge.
        Texture2D Grass(bool hill)
        {
            var p = new PixelPaint(50, 50);
            var r = new System.Random(hill ? 4 : 2);
            for (int y = 0; y < 50; y++)
                for (int x = 0; x < 50; x++)
                {
                    double n = r.NextDouble();
                    p.Set(x, y, n < 0.06 ? C(170, 206, 120) : n < 0.3 ? C(98, 158, 92) : hill ? C(108, 166, 98) : C(116, 176, 100));
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Sand()
        {
            var p = new PixelPaint(50, 50).Fill(C(236, 214, 168));
            var r = new System.Random(6);
            p.Map((x, y, c) => r.NextDouble() < 0.12 ? C(222, 196, 148) : r.NextDouble() < 0.03 ? C(250, 238, 210) : c);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Water()
        {
            var p = new PixelPaint(50, 50).Fill(C(44, 160, 168));
            var r = new System.Random(8);
            for (int i = 0; i < 26; i++)
            {
                int x = r.Next(50), y = r.Next(50), w = 3 + r.Next(6);
                p.Rect(x, y, w, 1, i % 3 == 0 ? C(200, 240, 236) : C(80, 190, 192));
            }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Soil(bool red)
        {
            var body = red ? C(214, 120, 112) : C(204, 182, 146);
            var p = new PixelPaint(50, 50).Fill(body);
            var r = new System.Random(10);
            p.Map((x, y, c) => r.NextDouble() < 0.1 ? PixelPaint.Shade(body, 0.92f) : c);
            for (int i = 0; i < 50; i += 4) // a dotted border: an empty lot
            {
                p.Set(i, 0, PixelPaint.Shade(body, 0.8f));
                p.Set(i, 49, PixelPaint.Shade(body, 0.8f));
                p.Set(0, i, PixelPaint.Shade(body, 0.8f));
                p.Set(49, i, PixelPaint.Shade(body, 0.8f));
            }
            return p.ToTexture(Ctx, repeat: true);
        }

        /// <summary>Grass with a cobbled road from the middle to each side in the mask (bit 0 north, 1 east, 2 south, 3 west).</summary>
        Texture2D Road(int mask)
        {
            var src = Grass(false);
            var p = new PixelPaint(50, 50);
            var px = src.GetPixels32();
            for (int i = 0; i < px.Length; i++) p.Px[i] = px[i];
            var stone = C(214, 204, 186);
            var seam = C(176, 166, 150);
            var edge = C(150, 140, 126);
            const int a = 17, b = 33; // the road is 16 texels (32 cm) wide
            void Strip(int x0, int y0, int x1, int y1)
            {
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                        p.Set(x, y, (x * 7 + y * 3) % 9 == 0 || (y % 6 == 0 && x % 2 == 0) ? seam : stone);
            }
            Strip(a, a, b, b);
            if ((mask & 1) != 0) Strip(a, b, b, 50);
            if ((mask & 2) != 0) Strip(b, a, 50, b);
            if ((mask & 4) != 0) Strip(a, 0, b, a);
            if ((mask & 8) != 0) Strip(0, a, a, b);
            // a darker kerb where the road meets the grass
            var copy = (Color32[])p.Px.Clone();
            bool IsRoad(int x, int y) => x >= 0 && y >= 0 && x < 50 && y < 50 && (copy[y * 50 + x].Equals(stone) || copy[y * 50 + x].Equals(seam));
            for (int y = 0; y < 50; y++)
                for (int x = 0; x < 50; x++)
                    if (IsRoad(x, y) && (!IsRoad(x - 1, y) && x > 0 || !IsRoad(x + 1, y) && x < 49 || !IsRoad(x, y - 1) && y > 0 || !IsRoad(x, y + 1) && y < 49))
                        p.Set(x, y, edge);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Wall()
        {
            var p = new PixelPaint(20, 20).Fill(C(244, 242, 236));
            var r = new System.Random(12);
            p.Map((x, y, c) => r.NextDouble() < 0.08 ? C(230, 228, 222) : c);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Roof(Color32 body)
        {
            var p = new PixelPaint(20, 20).Fill(body);
            for (int x = 0; x < 20; x++) { p.Set(x, 0, PixelPaint.Shade(body, 0.75f)); p.Set(x, 10, PixelPaint.Shade(body, 0.75f)); }
            for (int y = 0; y < 10; y++) { p.Set(0, y, PixelPaint.Shade(body, 0.85f)); p.Set(10, y + 10, PixelPaint.Shade(body, 0.85f)); }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Leaves(Color32 body)
        {
            var p = new PixelPaint(20, 20).Fill(body);
            var r = new System.Random(14);
            p.Map((x, y, c) => r.NextDouble() < 0.2 ? PixelPaint.Shade(body, 0.8f) : r.NextDouble() < 0.08 ? PixelPaint.Shade(body, 1.2f) : c);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Stone()
        {
            var p = new PixelPaint(20, 20).Fill(C(176, 174, 168));
            var r = new System.Random(16);
            p.Map((x, y, c) => r.NextDouble() < 0.15 ? C(150, 148, 144) : c);
            return p.ToTexture(Ctx, repeat: true);
        }
    }
}
