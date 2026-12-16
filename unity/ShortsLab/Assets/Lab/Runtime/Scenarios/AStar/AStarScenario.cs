using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// What a path search looks at: every tile it checks lights up on the floor of a coral reef (HD-2D stage).
    /// The rules live in PathSearch; this file is the stage and the drawing.
    ///   before   only counts steps from the start (Dijkstra): the light spreads in every direction
    ///   after    steps + guess (A*)
    ///   greedy   guess only: fewer tiles, longer path
    /// In manual control the arrow keys move the pearl and the search runs again.
    /// Parameters: speed (tiles per tick), view (0 whole map, 1 low gliding camera, 2 close-up with the numbers),
    /// ghost=1 (also show the tiles only the step counter would check), times (multiplies the guess, to make it too high).
    /// The "Hitboxes" switch of the lab hides the counters.
    /// </summary>
    public sealed class AStarScenario : Scenario
    {
        public override string Id => "astar";
        public override string[] Variants => new[] { "before", "after", "greedy" };
        public override float DurationSeconds => Variant == "after" ? 7f : 9f;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        // The reef, far row first. '#' is coral rock.
        static readonly string[] Reef =
        {
            "....................................",
            "........................##.#........",
            ".......................##...#.......",
            ".................####........#......",
            "......###.......#####...............",
            "......###........####........#......",
            ".......##........####.......#.......",
            ".......##.........###...............",
            ".......##...........................",
            "...########................#####....",
            "...########................#####....",
            "..............###############.......",
            "..............###############.......",
            "..............##...........###......",
            "..............##...........###......",
            "..............##...........###......",
            "..............##...........###......",
            "..............##...........##.......",
            "...........................##.......",
            "...........................##.......",
            "...........................##.......",
            "...........................##.......",
            "..................###...##..........",
            "...................##...###.........",
            "...................##.#.###.........",
            ".....................#####..........",
            "....................#####...........",
            "....................####............",
            "....................####...........#",
            "....................###...........##",
            "....................##...........###",
            "....................##..........####",
            ".................................##.",
            "..............................##....",
            ".............................#####..",
            "............................#######.",
            "...........##...............##..####",
            "...........#####................####",
            "...........#####.............####.##",
            "...........#####.............#######",
            "..............................######",
            "...............................#####",
        };

        const float Cell = 0.28f;
        const int StartCol = 13, StartRow = 13, GoalCol = 26, GoalRow = 37;
        const int FirstTick = 24;     // the search starts here
        const int TicksPerStep = 5;   // walking speed
        const int NumberTicks = 30;   // ticks per tile in the close-up
        const int NumberTiles = 10;   // the close-up stops after this many
        const float Lean = 38f;       // flat figures lean back toward the high camera

        static readonly Color Yellow = new Color32(255, 220, 100, 255); // brand yellow #ffdc64
        static readonly Color Red = new Color32(220, 44, 52, 255);      // brand red #dc2c34
        static readonly Color Near = new Color(0.16f, 0.95f, 0.9f), Middle = new Color(0.12f, 0.5f, 1f), Far = new Color(0.46f, 0.2f, 0.95f);

        GridMap map;
        PathSearch search, counted; // the visible one, and a finished run of the step counter to compare with
        bool[] reachable;
        int start, goal, ticks, searchTick, view, speed, pathTick = -1, arrivedTick = -1;
        bool ghost, interactive;
        int[] litTick, pathIndex;

        Hd2dKit kit;
        Mascot hero;
        BlockMesh floor;
        Transform clam, pearlGlow, bubble;
        MeshRenderer[] shafts;
        Transform[] kelp, bubbles;
        Vector3[] bubbleSeed;
        Light pearlLight, heroLight;

        protected override void Setup()
        {
            map = new GridMap(Reef, Cell, new Vector2(-Reef[0].Length * Cell / 2f, 0f));
            start = map.Index(StartCol, StartRow);
            goal = map.Index(GoalCol, GoalRow);
            view = Ctx.Params.GetInt("view", 0);
            speed = Mathf.Max(1, Ctx.Params.GetInt("speed", 5));
            ghost = Ctx.Params.GetBool("ghost", false);

            // Which tiles can be reached at all: search for a goal that does not exist.
            var flood = new PathSearch(map, true, false);
            flood.Begin(start, -1);
            flood.RunToEnd();
            reachable = new bool[map.Count];
            foreach (int c in flood.Checked) reachable[c] = true;

            litTick = new int[map.Count];
            pathIndex = new int[map.Count];
            search = new PathSearch(map, Variant != "greedy", Variant != "before") { GuessTimes = Mathf.Max(1, Ctx.Params.GetInt("times", 1)) };
            counted = new PathSearch(map, true, false);
            Restart();
            Debug.Log($"[ShortsLab] astar {Variant}: steps only {counted.Checked.Count} tiles, path {counted.Path.Count - 1}; reachable tiles {flood.Checked.Count}");

            kit = new Hd2dKit(Ctx);
            BuildLook();
            BuildStage();
            BuildActors();
        }

        void Restart()
        {
            search.Begin(start, goal);
            counted.Begin(start, goal);
            counted.RunToEnd();
            for (int c = 0; c < map.Count; c++) { litTick[c] = -1; pathIndex[c] = -1; }
            searchTick = 0;
            pathTick = arrivedTick = -1;
        }

        // ------------------------------------------------------------------ rules

        public override void Tick(float dt)
        {
            ticks++;
            searchTick++;
            MoveGoal();

            if (view == 2)
            {
                bool turn = searchTick >= FirstTick && (searchTick - FirstTick) % NumberTicks == 0;
                if (turn && search.Checked.Count < NumberTiles) CheckTile();
                return;
            }

            int budget = searchTick >= FirstTick ? (interactive ? speed * 4 : speed) : 0;
            while (budget-- > 0 && !search.Done) CheckTile();
            if (search.Done && pathTick < 0)
            {
                pathTick = ticks;
                for (int i = 0; i < search.Path.Count; i++) pathIndex[search.Path[i]] = i;
                Debug.Log($"[ShortsLab] astar {Variant}: found at tick {searchTick}, checked {search.Checked.Count}, path {search.Path.Count - 1} steps");
            }
            if (arrivedTick < 0 && pathTick >= 0 && Walked() >= search.Path.Count - 1) arrivedTick = ticks;
        }

        void CheckTile()
        {
            if (search.Step()) litTick[search.Checked[search.Checked.Count - 1]] = ticks;
        }

        /// <summary>Tiles the mascot has walked along the path (with a fraction).</summary>
        float Walked()
        {
            if (pathTick < 0) return 0f;
            float t = (ticks - pathTick - search.Path.Count - 6) / (float)TicksPerStep;
            return Mathf.Clamp(t, 0f, search.Path.Count - 1);
        }

        // Arrow keys: the pearl hops to the next open tile that way, over coral if needed.
        void MoveGoal()
        {
            int dx = (Ctx.Input.Pressed(LabButton.Right) ? 1 : 0) - (Ctx.Input.Pressed(LabButton.Left) ? 1 : 0);
            int dy = (Ctx.Input.Pressed(LabButton.Up) ? 1 : 0) - (Ctx.Input.Pressed(LabButton.Down) ? 1 : 0);
            if (dx == 0 && dy == 0) return;
            if (dx != 0) dy = 0;
            int col = map.Col(goal) + dx, row = map.Row(goal) + dy;
            while (col >= 0 && row >= 0 && col < map.Cols && row < map.Rows)
            {
                int c = map.Index(col, row);
                if (reachable[c] && c != start)
                {
                    goal = c;
                    interactive = true;
                    Restart();
                    return;
                }
                col += dx;
                row += dy;
            }
        }

        // ------------------------------------------------------------------ stage

        void BuildLook()
        {
            var water = new Color(0.03f, 0.1f, 0.26f);
            Ctx.Background = water;
            Ctx.Look.FogColor = water;
            Ctx.Look.FogStart = view == 0 ? 25f : 20f;
            Ctx.Look.FogEnd = 42f;
            Ctx.Look.FogMax = 0.95f;
            Ctx.Look.FocusFalloff = 9f;
            Ctx.Look.BloomThreshold = 0.72f;
            Ctx.Look.BloomIntensity = 0.85f;
            Ctx.Look.Vignette = 0.8f;
            Ctx.Look.Contrast = 1.08f;
            Ctx.Look.Saturation = 1.15f;
            Ctx.Look.Ambient = new Color(0.2f, 0.26f, 0.44f);
            Aim();
        }

        void Aim()
        {
            var cam = Ctx.Camera;
            Vector3 eye, target;
            if (view == 1)
            {
                // Low glide from behind the mascot toward the pearl.
                float k = Mathf.SmoothStep(0f, 1f, ticks / 400f);
                eye = new Vector3(Mathf.Lerp(-3.1f, 0.4f, k), Mathf.Lerp(7.2f, 8.6f, k), Mathf.Lerp(-4.6f, -2.2f, k));
                target = new Vector3(Mathf.Lerp(-0.5f, 0.7f, k), 0f, Mathf.Lerp(5.6f, 7.4f, k));
                cam.fieldOfView = 50f;
                Ctx.Look.FocusDistance = 12f;
                Ctx.Look.FocusRange = 4f;
            }
            else if (view == 2)
            {
                var s = map.Center(start);
                target = new Vector3(s.x + 0.72f, 0f, s.y + 0.3f);
                eye = target + new Vector3(0f, 5.6f, -2.1f);
                cam.fieldOfView = 39f;
                Ctx.Look.FocusDistance = 6f;
                Ctx.Look.FocusRange = 2f;
            }
            else
            {
                target = new Vector3(0f, 0f, 5.2f);
                eye = new Vector3(0f, 17.6f, -4.9f);
                cam.fieldOfView = 51f;
                Ctx.Look.FocusDistance = 20f;
                Ctx.Look.FocusRange = 5f;
            }
            cam.transform.position = eye;
            cam.transform.rotation = Quaternion.LookRotation(target - eye);
        }

        void BuildStage()
        {
            kit.Sun(new Vector3(0.35f, -1f, 0.42f), new Color(0.6f, 0.82f, 1f), 0.95f);
            kit.Box("Seabed", new Vector3(-40f, -1f, -22f), new Vector3(40f, -0.06f, 60f), kit.Lit(Sand()), false);

            // Floor tiles: raised and recolored one by one as the search reaches them.
            floor = new BlockMesh();
            for (int c = 0; c < map.Count; c++)
            {
                var p = map.Center(c);
                floor.Add(new Vector3(p.x, 0f, p.y), Cell * 0.46f, -0.06f, 0f, Color.black);
            }
            SpawnMesh("Floor", floor.Build(Ctx), kit.Emissive(Tile(), new Color(1.25f, 1.25f, 1.25f)), false);

            // Coral rock: one column per wall tile, tallest inside a reef.
            var reef = new BlockMesh();
            var r = new System.Random(5);
            for (int c = 0; c < map.Count; c++)
            {
                if (!map.Wall[c]) continue;
                int inside = 0;
                for (int k = 0; k < 8; k++)
                    if (!map.Open(map.Col(c) + GridMap.StepX[k], map.Row(c) + GridMap.StepY[k])) inside++;
                var p = map.Center(c);
                float hue = Mathf.PerlinNoise(map.Col(c) * 0.17f + 3f, map.Row(c) * 0.17f);
                var tint = Color.Lerp(new Color(0.95f, 0.32f, 0.55f), new Color(0.52f, 0.28f, 0.72f), Mathf.Clamp01(hue * 2.2f - 0.6f));
                tint *= 0.85f + (float)r.NextDouble() * 0.3f;
                tint.a = 1f;
                float height = 0.2f + inside * 0.035f + (float)r.NextDouble() * 0.16f;
                if (HidesTile(c)) height = 0.1f + (float)r.NextDouble() * 0.06f;
                reef.Add(new Vector3(p.x, 0f, p.y), Cell * 0.5f, -0.06f, height, tint);
            }
            SpawnMesh("Reef", reef.Build(Ctx), kit.Lit(Rock()), true);

            // Coral growing on the rock, and loose plants around the map.
            Material[] corals =
            {
                kit.Lit(Branch(1, C(255, 120, 150), C(255, 196, 204)), sprite: true),
                kit.Lit(Branch(2, C(196, 110, 230), C(232, 180, 255)), sprite: true),
                kit.Lit(Branch(3, C(236, 70, 110), C(255, 160, 170)), sprite: true),
                kit.Lit(Fan(C(168, 84, 200), C(214, 140, 236)), sprite: true),
                kit.Lit(Tubes(C(80, 190, 200), C(190, 250, 240)), sprite: true),
            };
            for (int c = 0; c < map.Count; c++)
            {
                if (!map.Wall[c] || HidesTile(c) || r.NextDouble() > 0.55) continue;
                var p = map.Center(c);
                bool front = map.Open(map.Col(c), map.Row(c) - 1);
                Plant(corals[r.Next(corals.Length)], new Vector3(p.x, 0.3f, p.y), (front ? 0.45f : 0.65f) + (float)r.NextDouble() * 0.3f);
            }

            var weed = kit.Lit(Kelp(), sprite: true);
            var rock = kit.Lit(Boulder(), sprite: true);
            var kelpList = new List<Transform>();
            float half = map.Cols * Cell / 2f, depth = map.Rows * Cell;
            for (int i = 0; i < 130; i++)
            {
                float x = -11f + (float)r.NextDouble() * 22f, z = -6f + (float)r.NextDouble() * 26f;
                if (Mathf.Abs(x) < half + 0.35f && z > -0.45f && z < depth + 0.3f) continue;
                int kind = r.Next(8);
                if (kind < 4) kelpList.Add(Plant(weed, new Vector3(x, -0.06f, z), 1.1f + (float)r.NextDouble() * 0.9f));
                else if (kind < 5) Plant(rock, new Vector3(x, -0.1f, z), 1f + (float)r.NextDouble());
                else Plant(corals[r.Next(corals.Length)], new Vector3(x, -0.06f, z), 0.9f + (float)r.NextDouble() * 0.8f);
            }
            kelp = kelpList.ToArray();

            // Light falling through the water, and bubbles.
            shafts = new MeshRenderer[6];
            for (int i = 0; i < shafts.Length; i++)
            {
                shafts[i] = kit.Card("Shaft", kit.Glow(Shaft(), Color.black), 1.6f + i % 3 * 0.7f, 17f, new Vector3(-6.5f + i * 2.5f, -1f, 7f + i % 2 * 4f), false);
                shafts[i].transform.localRotation = Quaternion.Euler(12f, 0f, 17f);
            }
            bubbles = new Transform[46];
            bubbleSeed = new Vector3[bubbles.Length];
            var bubbleMat = kit.Glow(Ring(12), new Color(0.5f, 0.85f, 1f, 0.8f));
            for (int i = 0; i < bubbles.Length; i++)
            {
                float s = 0.05f + (float)r.NextDouble() * 0.09f;
                bubbles[i] = kit.Card("Bubble", bubbleMat, s, s, Vector3.zero, false).transform;
                bubbles[i].localRotation = Quaternion.Euler(50f, 0f, 0f);
                bubbleSeed[i] = new Vector3(-6.5f + (float)r.NextDouble() * 13f, (float)r.NextDouble() * 6f, -1f + (float)r.NextDouble() * 15f);
            }
        }

        /// <summary>True for rock with an open tile right behind it: it stays low, so the search is never hidden.</summary>
        bool HidesTile(int c) => map.Open(map.Col(c), map.Row(c) + 1) || map.Open(map.Col(c), map.Row(c) + 2);

        Transform Plant(Material mat, Vector3 foot, float scale)
        {
            var t = kit.Sprite("Plant", mat, foot, true, scale).transform;
            t.localRotation = Quaternion.Euler(Lean, 0f, 0f);
            return t;
        }

        void BuildActors()
        {
            hero = new Mascot(Ctx, "Hero", MascotLook.Hero(), 0, view == 1 ? 0.0115f : 0.0135f) { Tilt = Lean };
            hero.UseInStage(kit.Lit(kit.White, sprite: true), 0f);
            float helmet = hero.Height * 0.68f;
            bubble = kit.Card("Helmet", kit.Glow(Ring(40), new Color(0.55f, 0.95f, 1f, 0.75f)), helmet, helmet, Vector3.zero, false).transform;
            bubble.localRotation = Quaternion.Euler(Lean, 0f, 0f);
            heroLight = kit.Point("HeroLight", Vector3.zero, new Color(0.85f, 0.95f, 1f), 0.3f, 2.4f);

            clam = Plant(kit.Lit(Clam(), sprite: true), Vector3.zero, 1.25f);
            pearlGlow = kit.Card("PearlGlow", kit.Glow(Radial(), new Color(0.9f, 0.68f, 0.28f)), 1.9f, 1.9f, Vector3.zero, false).transform;
            pearlGlow.localRotation = Quaternion.Euler(Lean, 0f, 0f);
            pearlLight = kit.Point("PearlLight", Vector3.zero, new Color(1f, 0.86f, 0.5f), 0.55f, 3.2f);
        }

        void SpawnMesh(string name, Mesh mesh, Material mat, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Ctx.Root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.TwoSided : UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }

        // ------------------------------------------------------------------ drawing

        public override void SyncVisuals()
        {
            Aim();
            PaintFloor();
            PoseHero();

            var g = map.Center(goal);
            float bounce = arrivedTick >= 0 ? Mathf.Abs(Mathf.Sin((ticks - arrivedTick) * 0.12f)) * 0.1f : 0f;
            clam.localPosition = new Vector3(g.x, 0.02f + bounce, g.y);
            pearlGlow.localPosition = new Vector3(g.x, -0.35f, g.y - 0.35f);
            float pulse = 1.1f + 0.15f * Mathf.Sin(ticks * 0.1f) + (pathTick >= 0 ? 0.35f : 0f);
            pearlGlow.localScale = new Vector3(pulse, pulse, 1f);
            pearlLight.transform.localPosition = new Vector3(g.x, 0.7f, g.y - 0.2f);

            for (int i = 0; i < kelp.Length; i++)
                kelp[i].localRotation = Quaternion.Euler(Lean, 0f, 5f * Mathf.Sin(ticks * 0.03f + i * 1.7f));
            for (int i = 0; i < shafts.Length; i++)
                shafts[i].sharedMaterial.SetColor("_Color", new Color(0.35f, 0.7f, 1f) * (0.13f + 0.07f * Mathf.Sin(ticks * 0.02f + i * 1.9f)));
            for (int i = 0; i < bubbles.Length; i++)
            {
                var s = bubbleSeed[i];
                float y = (s.y + ticks * (0.012f + i % 5 * 0.003f)) % 6f;
                bubbles[i].localPosition = new Vector3(s.x + 0.08f * Mathf.Sin(ticks * 0.05f + i), y, s.z);
            }
        }

        // The mascot waits at the start, then walks the finished path and cheers at the pearl.
        void PoseHero()
        {
            float walked = Walked();
            Vector2 at = map.Center(start);
            if (search.Done)
            {
                int i = Mathf.FloorToInt(walked), last = search.Path.Count - 1;
                at = Vector2.Lerp(map.Center(search.Path[i]), map.Center(search.Path[Mathf.Min(i + 1, last)]), walked - i);
            }
            bool walking = walked > 0f && arrivedTick < 0;
            int cheer = arrivedTick >= 0 ? (ticks - arrivedTick) % 46 : 99;
            bool jumping = cheer < 24;
            float feet = 0.06f + (pathTick >= 0 ? 0.1f : 0f) + (jumping ? Mathf.Sin(cheer / 24f * Mathf.PI) * 0.22f : 0f);
            if (view == 2) at.x = 999f; // the close-up is about the numbers

            hero.StageZ = at.y - 0.06f;
            hero.Apply(new MascotPose
            {
                X = at.x,
                FeetY = feet,
                Side = 1,
                Walking = walking,
                WalkPhase = ticks * 0.42f,
                Air = jumping,
                Vy = 1f,
                Punch = -1f,
                Frame = ticks,
            });
            float up = hero.Height * 0.36f; // the helmet's bottom edge, along the leaning figure
            bubble.localPosition = new Vector3(at.x, feet + up * Mathf.Cos(Lean * Mathf.Deg2Rad) + 0.03f, at.y - 0.12f + up * Mathf.Sin(Lean * Mathf.Deg2Rad));
            heroLight.transform.localPosition = new Vector3(at.x, 1f, at.y - 0.5f);
        }

        // Checked tiles glow by distance from the start: teal, blue, violet. The newest are white, the path is yellow.
        void PaintFloor()
        {
            float reveal = pathTick < 0 ? -1f : ticks - pathTick;
            for (int c = 0; c < map.Count; c++)
            {
                if (map.Wall[c]) { floor.Set(c, -0.06f, Color.black); continue; }
                Color col = new Color(0.085f, 0.13f, 0.24f);
                float top = 0f;
                if (search.IsChecked(c))
                {
                    float d = Mathf.Abs(map.Col(c) - map.Col(start)) + Mathf.Abs(map.Row(c) - map.Row(start));
                    float t = Mathf.Clamp01(d / 30f);
                    Color hue = t < 0.5f ? Color.Lerp(Near, Middle, t * 2f) : Color.Lerp(Middle, Far, t * 2f - 1f);
                    float fresh = Mathf.Exp(-(ticks - litTick[c]) / 9f);
                    float dim = reveal >= 0f ? Mathf.Lerp(1f, view == 1 ? 0.85f : 0.5f, Mathf.Clamp01(reveal / 30f)) : 1f;
                    col = Color.Lerp(hue * 0.5f * dim, Color.white, fresh * 0.85f);
                    top = 0.04f + 0.26f * fresh;
                }
                else if (view == 2 && search.IsWaiting(c)) col = new Color(0.13f, 0.26f, 0.42f);
                else if (ghost && pathTick >= 0 && counted.IsChecked(c))
                    col = Color.Lerp(col, new Color(0.24f, 0.035f, 0.07f), Mathf.Clamp01((reveal - 10f) / 30f));

                if (pathIndex[c] >= 0 && reveal >= pathIndex[c])
                {
                    float pop = Mathf.Exp(-(reveal - pathIndex[c]) / 10f);
                    col = Color.Lerp(new Color(1f, 0.8f, 0.3f), Color.white, pop);
                    top = 0.12f + 0.3f * pop;
                }
                col.a = 1f;
                floor.Set(c, top, col);
            }
            floor.Apply();
        }

        public override void DrawHud(DebugDraw d)
        {
            for (int i = 0; i < 60; i++) // darken the bottom, where the captions go
                d.Fill(new Rect(0f, i * 8f, LabConst.OutWidth, 8f), new Color(0.01f, 0.02f, 0.07f, 0.62f * (1f - i / 60f)));

            if (view == 2) { DrawNumbers(d); return; }
            if (!Ctx.ShowDebug) return;
            if (view == 1) { DrawBigCount(d); return; }

            // How many tiles each search has checked, as a bar and a number.
            bool alone = Variant == "before";
            float y0 = alone ? 486f : 452f;
            d.Fill(new Rect(40f, y0, 1000f, alone ? 92f : 150f), new Color(0.02f, 0.03f, 0.1f, 0.82f));
            if (alone) Row(y0 + 26f, "STEPS ONLY", search.Checked.Count, new Color(0.35f, 0.85f, 1f));
            else
            {
                Row(y0 + 88f, "STEPS ONLY", counted.Checked.Count, new Color(0.4f, 0.5f, 0.68f));
                Row(y0 + 24f, Variant == "greedy" ? "GUESS ONLY" : search.GuessTimes > 1 ? "GUESS*" + search.GuessTimes : "STEPS+GUESS", search.Checked.Count, Yellow);
            }

            void Row(float y, string name, int count, Color color)
            {
                HudFont.Draw(d, name, 62f, y + 8f, 5f, new Color(0.86f, 0.9f, 0.96f));
                d.Fill(new Rect(300f, y + 4f, 520f, 34f), new Color(1f, 1f, 1f, 0.08f));
                d.Fill(new Rect(300f, y + 4f, 520f * Mathf.Min(1f, count / (float)counted.Checked.Count), 34f), color);
                HudFont.Draw(d, count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), 846f, y, 9f, color);
            }
        }

        // One large number for the gliding camera.
        void DrawBigCount(DebugDraw d)
        {
            string number = search.Checked.Count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            d.Fill(new Rect(340f, 462f, 400f, 150f), new Color(0.02f, 0.03f, 0.1f, 0.78f));
            Centered(d, number, 518f, 16f, Variant == "before" ? new Color(0.35f, 0.85f, 1f) : Yellow);
            Centered(d, "TILES CHECKED", 478f, 5f, new Color(0.86f, 0.9f, 0.96f));
        }

        static void Centered(DebugDraw d, string text, float y, float px, Color color) =>
            HudFont.Draw(d, text, (LabConst.OutWidth - HudFont.Width(text, px)) / 2f, y, px, color);

        // Close-up: each tile the search knows shows steps + guess and the total.
        void DrawNumbers(DebugDraw d)
        {
            int last = search.Checked.Count > 0 ? search.Checked[search.Checked.Count - 1] : -1;
            for (int c = 0; c < map.Count; c++)
            {
                bool done = search.IsChecked(c);
                if (!done && !search.IsWaiting(c)) continue;
                Vector3 s = OnScreen(c);
                string total = search.Total(c).ToString(), sum = c == start ? "START" : search.Steps(c) + "+" + search.Guess(c);
                Color ink = c == last ? Yellow : done ? new Color(1f, 1f, 1f, 0.95f) : new Color(0.78f, 0.86f, 0.98f);
                d.Fill(new Rect(s.x - 52f, s.y - 52f, 104f, 104f), new Color(0.01f, 0.03f, 0.1f, done ? 0.55f : 0.45f));
                HudFont.Draw(d, total, s.x - HudFont.Width(total, 10f) / 2f, s.y - 44f, 10f, ink);
                float px = sum.Length > 4 ? 5f : 6f;
                HudFont.Draw(d, sum, s.x - HudFont.Width(sum, px) / 2f, s.y + 16f, px, ink);
                if (c == last) d.Box(new Rect(s.x - 54f, s.y - 54f, 108f, 108f), Yellow);
            }
            Vector3 sp = OnScreen(start);
            d.Box(new Rect(sp.x - 58f, sp.y - 58f, 116f, 116f), Red);

            // Legend
            d.Fill(new Rect(230f, 500f, 620f, 130f), new Color(0.02f, 0.03f, 0.1f, 0.82f));
            Centered(d, "STEPS SO FAR + GUESS", 582f, 6f, new Color(0.86f, 0.9f, 0.96f));
            Centered(d, "= TOTAL", 520f, 8f, Yellow);

            // Which way the pearl is
            HudFont.Draw(d, "PEARL", 470f, 1190f, 8f, Yellow);
            for (int i = 0; i < 9; i++) d.Fill(new Rect(650f + i * 9f, 1180f + i * 9f, 12f, 12f), Yellow);
            d.Fill(new Rect(686f, 1252f, 48f, 12f), Yellow);
            d.Fill(new Rect(722f, 1216f, 12f, 48f), Yellow);
        }

        Vector3 OnScreen(int c)
        {
            var p = map.Center(c);
            return Ctx.Camera.WorldToScreenPoint(new Vector3(p.x, 0.04f, p.y));
        }

        // ------------------------------------------------------------------ meshes

        /// <summary>Many upright blocks in one mesh. Height and color of each block can change every frame.</summary>
        sealed class BlockMesh
        {
            const int PerBlock = 16; // vertices: top, front, left, right. The back is never seen.

            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int> tri = new List<int>();
            readonly List<Color32> colors = new List<Color32>();
            Mesh mesh;

            public void Add(Vector3 c, float half, float bottom, float top, Color color)
            {
                Vector3 P(float x, float y, float z) => new Vector3(c.x + x * half, y, c.z + z * half);
                Face(P(-1, top, -1), P(-1, top, 1), P(1, top, 1), P(1, top, -1), Vector3.up);
                Face(P(-1, bottom, -1), P(-1, top, -1), P(1, top, -1), P(1, bottom, -1), Vector3.back);
                Face(P(-1, bottom, 1), P(-1, top, 1), P(-1, top, -1), P(-1, bottom, -1), Vector3.left);
                Face(P(1, bottom, -1), P(1, top, -1), P(1, top, 1), P(1, bottom, 1), Vector3.right);
                Color32 c32 = color;
                for (int i = 0; i < PerBlock; i++) colors.Add(c32);
            }

            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                for (int k = 0; k < 4; k++) n.Add(normal);
                float tall = normal.y > 0f ? 1f : Mathf.Max(0.2f, (b.y - a.y) / Cell);
                uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(0f, tall)); uv.Add(new Vector2(1f, tall)); uv.Add(new Vector2(1f, 0f));
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }

            public Mesh Build(LabContext ctx)
            {
                mesh = ctx.Own(new Mesh { name = "Blocks", hideFlags = HideFlags.HideAndDontSave });
                mesh.MarkDynamic();
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetUVs(0, uv);
                mesh.SetColors(colors);
                mesh.SetTriangles(tri, 0);
                mesh.RecalculateBounds();
                return mesh;
            }

            public void Set(int block, float top, Color color)
            {
                int i = block * PerBlock;
                for (int k = 0; k < 4; k++) SetY(i + k, top);
                for (int f = 1; f < 4; f++) { SetY(i + f * 4 + 1, top); SetY(i + f * 4 + 2, top); }
                Color32 c32 = color;
                for (int k = 0; k < PerBlock; k++) colors[i + k] = c32;
            }

            void SetY(int i, float y)
            {
                var p = v[i];
                p.y = y;
                v[i] = p;
            }

            public void Apply()
            {
                mesh.SetVertices(v);
                mesh.SetColors(colors);
            }
        }

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        Texture2D Tile()
        {
            var p = new PixelPaint(14, 14).Fill(C(226, 230, 238));
            var r = new System.Random(17);
            p.Map((x, y, c) => r.NextDouble() < 0.12 ? PixelPaint.Shade(c, 0.9f) : c);
            for (int i = 0; i < 14; i++)
            {
                p.Set(i, 0, C(150, 156, 172));
                p.Set(13, i, C(180, 186, 200));
                p.Set(i, 13, C(255, 255, 255));
                p.Set(0, i, C(246, 248, 252));
            }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Rock()
        {
            var p = new PixelPaint(14, 14).Fill(C(206, 200, 206));
            var r = new System.Random(8);
            p.Map((x, y, c) =>
            {
                double n = r.NextDouble();
                return n < 0.2 ? PixelPaint.Shade(c, 0.78f) : n < 0.34 ? PixelPaint.Shade(c, 1.18f) : c;
            });
            p.Rect(3, 4, 3, 2, C(140, 132, 148));
            p.Rect(9, 9, 2, 2, C(140, 132, 148));
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Sand()
        {
            var p = new PixelPaint(64, 64);
            var r = new System.Random(23);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float ripple = Mathf.Sin((y + Mathf.Sin(x * Mathf.PI / 32f) * 4f) * Mathf.PI / 8f);
                    Color32 c = ripple > 0.75f ? C(98, 124, 168) : ripple < -0.8f ? C(62, 82, 126) : C(78, 102, 148);
                    if (r.NextDouble() < 0.05) c = PixelPaint.Shade(c, 1.12f);
                    p.Set(x, y, c);
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        /// <summary>Branching coral, grown from the bottom by a small recursive rule.</summary>
        Texture2D Branch(int seed, Color32 body, Color32 tip)
        {
            var p = new PixelPaint(46, 44);
            var r = new System.Random(seed);
            void Grow(float x, float y, float angle, float length, int width)
            {
                float x1 = x + Mathf.Cos(angle) * length, y1 = y + Mathf.Sin(angle) * length;
                p.Line(Mathf.RoundToInt(x), Mathf.RoundToInt(y), Mathf.RoundToInt(x1), Mathf.RoundToInt(y1), body, width);
                if (length < 5f) { p.Rect(Mathf.RoundToInt(x1) - 1, Mathf.RoundToInt(y1), 3, 2, tip); return; }
                int forks = 2 + r.Next(2);
                for (int i = 0; i < forks; i++)
                    Grow(x1, y1, angle + Mathf.Lerp(-0.75f, 0.75f, i / (forks - 1f)) + (float)r.NextDouble() * 0.3f - 0.15f,
                        length * (0.62f + (float)r.NextDouble() * 0.16f), Mathf.Max(2, width - 1));
            }
            Grow(21f, 1f, Mathf.PI / 2f, 12f, 5);
            p.Map((x, y, c) => x % 5 == 0 && y % 3 == 0 ? PixelPaint.Shade(c, 0.84f) : c);
            p.Outline(PixelPaint.Shade(body, 0.35f));
            return p.ToTexture(Ctx);
        }

        Texture2D Fan(Color32 body, Color32 light)
        {
            var p = new PixelPaint(44, 38);
            p.Ellipse(22f, 18f, 19f, 17f, body);
            p.Map((x, y, c) =>
            {
                float a = Mathf.Atan2(y - 1f, x - 22f), d = Mathf.Sqrt((x - 22f) * (x - 22f) + y * y);
                if (Mathf.Abs(Mathf.Sin(a * 14f)) < 0.3f) return light;
                return (int)d % 6 == 0 ? PixelPaint.Shade(body, 0.75f) : body;
            });
            for (int y = 0; y < 10; y++) // pinch the foot
                for (int x = 0; x < 44; x++)
                    if (Mathf.Abs(x - 22) > 2 + y * 1.6f) p.Set(x, y, new Color32(0, 0, 0, 0));
            p.Outline(PixelPaint.Shade(body, 0.35f));
            return p.ToTexture(Ctx);
        }

        Texture2D Tubes(Color32 body, Color32 rim)
        {
            var p = new PixelPaint(34, 34);
            int[] xs = { 5, 12, 19, 25 }, hs = { 16, 27, 21, 12 };
            for (int i = 0; i < 4; i++)
            {
                p.Rect(xs[i], 1, 6, hs[i], body);
                p.Rect(xs[i], 1, 2, hs[i], PixelPaint.Shade(body, 1.2f));
                p.Rect(xs[i] - 1, hs[i], 8, 3, rim);
                p.Rect(xs[i] + 1, hs[i] + 1, 4, 1, PixelPaint.Shade(body, 0.4f));
            }
            p.Outline(PixelPaint.Shade(body, 0.3f));
            return p.ToTexture(Ctx);
        }

        Texture2D Kelp()
        {
            var p = new PixelPaint(26, 78);
            for (int s = 0; s < 3; s++)
            {
                int foot = 8 + s * 5, tall = 72 - s * 15;
                for (int y = 0; y < tall; y++)
                {
                    int x = foot + Mathf.RoundToInt(Mathf.Sin(y * 0.14f + s * 2f) * 3f);
                    p.Rect(x, y, 2, 1, C(34, 112, 104));
                    if (y % 7 < 4) p.Rect(y / 7 % 2 == 0 ? x + 2 : x - 4, y, 4 - y % 7 / 2, 1, C(58, 156, 124));
                }
            }
            p.Outline(C(10, 40, 62));
            return p.ToTexture(Ctx);
        }

        Texture2D Boulder()
        {
            var p = new PixelPaint(44, 28);
            p.Ellipse(20f, 9f, 18f, 15f, C(88, 98, 138));
            p.Ellipse(30f, 6f, 12f, 10f, C(74, 84, 124));
            p.Ellipse(16f, 14f, 9f, 6f, C(116, 128, 168));
            p.Outline(C(26, 30, 58));
            return p.ToTexture(Ctx);
        }

        /// <summary>An open giant clam with the pearl in it.</summary>
        Texture2D Clam()
        {
            var p = new PixelPaint(48, 42);
            p.Ellipse(24f, 24f, 21f, 16f, C(214, 120, 170));
            p.Map((x, y, c) => Mathf.Abs(Mathf.Sin(Mathf.Atan2(y - 6f, x - 24f) * 9f)) < 0.35f ? C(244, 176, 206) : c);
            p.Ellipse(24f, 20f, 16f, 10f, C(120, 44, 92));
            p.Ellipse(24f, 9f, 21f, 8f, C(232, 150, 190));
            p.Ellipse(24f, 12f, 17f, 5f, C(150, 60, 110));
            p.Ellipse(24f, 19f, 9.5f, 9.5f, C(255, 226, 130));
            p.Ellipse(22f, 21f, 6f, 6f, C(255, 244, 200));
            p.Ellipse(20f, 23f, 2.5f, 2.5f, C(255, 255, 255));
            p.Outline(C(52, 20, 60));
            return p.ToTexture(Ctx);
        }

        Texture2D Radial()
        {
            var p = new PixelPaint(32, 32);
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float d = Mathf.Clamp01(1f - new Vector2(x - 15.5f, y - 15.5f).magnitude / 15.5f);
                    p.Set(x, y, new Color(1f, 1f, 1f, d * d * 0.6f));
                }
            return p.ToTexture(Ctx, smooth: true);
        }

        /// <summary>A bubble: thin rim and a highlight.</summary>
        Texture2D Ring(int size)
        {
            var p = new PixelPaint(size, size);
            float c = (size - 1) / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = new Vector2(x - c, y - c).magnitude;
                    if (d > c - 1.3f && d <= c) p.Set(x, y, new Color(1f, 1f, 1f, 0.75f));
                    else if (d < c) p.Set(x, y, new Color(1f, 1f, 1f, 0.06f));
                }
            p.Ellipse(size * 0.3f, size * 0.72f, size * 0.1f, size * 0.07f, new Color32(255, 255, 255, 230));
            return p.ToTexture(Ctx);
        }

        Texture2D Shaft()
        {
            var p = new PixelPaint(32, 32);
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float side = Mathf.Sin(x / 31f * Mathf.PI), up = y / 31f;
                    p.Set(x, y, new Color(1f, 1f, 1f, side * side * up));
                }
            return p.ToTexture(Ctx, smooth: true);
        }
    }
}
