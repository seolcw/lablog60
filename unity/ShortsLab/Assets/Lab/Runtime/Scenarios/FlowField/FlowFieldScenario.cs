using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Flow field against per-unit A*: a crowd crossing a ruined desert court at noon (HD-2D stage).
    /// The rules live in CrowdSim, FlowField and GridAStar; this file is the stage and the drawing.
    ///   before / after          500 units: one A* each (queued behind a per-tick budget) / one flow field
    ///   build                   the field built slowly, step by step: goal, distances, arrows, then the crowd follows
    ///   before_big / after_big  the same with 1000 units
    /// Parameters: units (crowd size), budget (cells the path finder may visit per tick, default 300), close=1 or 2 (close-up cameras), panel=0 (hide the counters).
    /// </summary>
    public sealed class FlowFieldScenario : Scenario
    {
        public override string Id => "flowfield";
        public override string[] Variants => new[] { "before", "after", "build", "before_big", "after_big" };
        public override float DurationSeconds => Variant == "build" ? 12f : 10f;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        // The court, far row first. The exit is in the middle of the far wall.
        static readonly string[] Court =
        {
            "................",
            "................",
            "#####......#####",
            "................",
            "....##....##....",
            "................",
            "................",
            "................",
            "..#######...####",
            "................",
            "................",
            ".......##.......",
            "................",
            "................",
            "###...########..",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
        };

        const float CellSize = 0.5f;
        const float CourtX0 = -4f, CourtZ1 = 11f;

        // "build" timeline, in ticks.
        const int FloodStartTick = 50, FloodPerTick = 3, ArrowsPerTick = 5, PauseTicks = 30;

        static readonly Color Yellow = new Color32(255, 220, 100, 255); // brand yellow #ffdc64
        static readonly Color Red = new Color32(220, 44, 52, 255);      // brand red #dc2c34
        static readonly Color FloorBase = new Color(0.36f, 0.42f, 0.56f);

        GridMap map;
        CrowdSim sim;
        bool perUnit, staged;
        int budget, arrowsShown, floodDoneTick = -1, arrowsDoneTick = -1, hopTick = -999, lastHopCount, logged;

        Hd2dKit kit;
        Mascot hero;
        Mesh floorMesh;
        Color32[] floorColors;
        int floorShown = -1;
        float floorStrength = -1f;
        Transform[] arrows;
        Transform[] unitT;
        MeshRenderer[] unitR;
        Material[] unitMats; // 0 red, 1 yellow, 2 waiting
        Material goalGlow;
        Transform marker; // halo that makes a lone unit findable (units=1)

        protected override void Setup()
        {
            perUnit = Variant.StartsWith("before");
            staged = Variant == "build";
            bool big = Variant.EndsWith("_big");
            int units = Ctx.Params.GetInt("units", big ? 1000 : 500);
            budget = Ctx.Params.GetInt("budget", 300);

            map = new GridMap(Court, CellSize, new Vector2(CourtX0, 0f));
            int[] goals = { map.Index(7, map.Rows - 1), map.Index(8, map.Rows - 1) };
            sim = new CrowdSim(map, goals, units, perUnit, staged ? 0 : budget, 7);
            sim.Hold = staged;

            kit = new Hd2dKit(Ctx);

            // High three-quarter view of the whole court.
            Ctx.Camera.fieldOfView = 53f;
            Ctx.Camera.transform.position = new Vector3(0f, 12.6f, -8.6f);
            Ctx.Camera.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 0.2f, 8.7f) - Ctx.Camera.transform.position);
            var haze = new Color(0.86f, 0.9f, 0.92f);
            Ctx.Background = haze;
            Ctx.Look.FocusDistance = 18.5f;
            Ctx.Look.FocusRange = 6.5f;
            Ctx.Look.FocusFalloff = 12f;
            Ctx.Look.BloomThreshold = 1.02f;
            Ctx.Look.BloomIntensity = 0.5f;
            Ctx.Look.FogColor = haze;
            Ctx.Look.FogStart = 27f;
            Ctx.Look.FogEnd = 75f;
            Ctx.Look.FogMax = 0.9f;
            Ctx.Look.Vignette = 0.55f;
            Ctx.Look.Contrast = 1.08f;
            Ctx.Look.Saturation = 1.12f;
            Ctx.Look.Ambient = new Color(0.4f, 0.41f, 0.48f);
            int close = Ctx.Params.GetInt("close", 0);
            if (close == 2)
            {
                // Low close-up of the starting crowd, to watch units wait for their turn in the path queue.
                Ctx.Camera.fieldOfView = 40f;
                Ctx.Camera.transform.position = new Vector3(-0.6f, 3.4f, -4.6f);
                Ctx.Camera.transform.rotation = Quaternion.LookRotation(new Vector3(-0.2f, 0f, 2.2f) - Ctx.Camera.transform.position);
                Ctx.Look.FocusDistance = 7.2f;
                Ctx.Look.FocusRange = 2.6f;
                Ctx.Look.FocusFalloff = 7f;
            }
            else if (close == 1)
            {
                // Close-up of the gap in the middle wall, to watch units read the arrows under their feet.
                Ctx.Camera.fieldOfView = 40f;
                Ctx.Camera.transform.position = new Vector3(1.3f, 5.6f, 0.2f);
                Ctx.Camera.transform.rotation = Quaternion.LookRotation(new Vector3(1.1f, 0f, 6.3f) - Ctx.Camera.transform.position);
                Ctx.Look.FocusDistance = 8.2f;
                Ctx.Look.FocusRange = 2.6f;
                Ctx.Look.FocusFalloff = 7f;
            }

            BuildStage();
            BuildField();
            BuildActors();
        }

        // ------------------------------------------------------------------ rules

        public override void Tick(float dt)
        {
            if (staged)
            {
                // Slow the flood down so it can be watched, then show the arrows, then let the crowd go.
                sim.Budget = sim.Ticks >= FloodStartTick ? FloodPerTick : 0;
                if (sim.Field.Done && sim.Field.Visited > 0)
                {
                    if (floodDoneTick < 0) floodDoneTick = sim.Ticks;
                    if (sim.Ticks >= floodDoneTick + PauseTicks && arrowsShown < sim.Field.Visited)
                    {
                        arrowsShown = Mathf.Min(arrowsShown + ArrowsPerTick, sim.Field.Visited);
                        if (arrowsShown == sim.Field.Visited) arrowsDoneTick = sim.Ticks;
                    }
                    if (arrowsDoneTick >= 0 && sim.Ticks >= arrowsDoneTick + PauseTicks) sim.Hold = false;
                }
            }

            sim.Step(dt);
            if (!staged && !perUnit) arrowsShown = sim.Field.Visited;

            if (sim.Arrived / 60 > lastHopCount)
            {
                lastHopCount = sim.Arrived / 60;
                if (sim.Ticks - hopTick > 40) hopTick = sim.Ticks;
            }

            if (logged == 0 && sim.ReadyTick >= 0)
            {
                logged = 1;
                Debug.Log($"[ShortsLab] flowfield {Variant}: ready at tick {sim.ReadyTick}, units={sim.Units.Length}, searches={sim.Searches}, cells={sim.CellsVisited}");
            }
            if (logged == 1 && sim.Ticks == Mathf.CeilToInt(DurationSeconds * LabConst.Fps))
            {
                logged = 2;
                Debug.Log($"[ShortsLab] flowfield {Variant}: end, arrived={sim.Arrived}/{sim.Units.Length}, searches={sim.Searches}, cells={sim.CellsVisited}");
            }
        }

        // ------------------------------------------------------------------ stage

        void BuildStage()
        {
            kit.Sun(new Vector3(0.34f, -1f, 0.3f), new Color(1f, 0.97f, 0.88f), 1f); // noon: short, hard shadows

            var stone = kit.Lit(Sandstone());
            var sand = kit.Lit(Sand());

            kit.Box("Desert", new Vector3(-70f, -1f, -16f), new Vector3(70f, -0.3f, 90f), sand, false);
            kit.Box("Platform", new Vector3(-4.7f, -0.3f, -0.6f), new Vector3(4.7f, -0.004f, 12f), stone);

            // Rim: low side walls, a curb in front and the tall far wall with the exit gate.
            kit.Box("RimL", new Vector3(-4.7f, 0f, -0.6f), new Vector3(-4f, 0.45f, 12f), stone);
            kit.Box("RimR", new Vector3(4f, 0f, -0.6f), new Vector3(4.7f, 0.45f, 12f), stone);
            kit.Box("Curb", new Vector3(-4f, 0f, -0.6f), new Vector3(4f, 0.14f, 0f), stone);
            kit.Box("FarL", new Vector3(-4f, 0f, CourtZ1), new Vector3(-0.5f, 1.4f, 12f), stone);
            kit.Box("FarR", new Vector3(0.5f, 0f, CourtZ1), new Vector3(4f, 1.4f, 12f), stone);
            kit.Box("PostL", new Vector3(-1f, 0f, CourtZ1 - 0.06f), new Vector3(-0.5f, 2.1f, 12f), stone);
            kit.Box("PostR", new Vector3(0.5f, 0f, CourtZ1 - 0.06f), new Vector3(1f, 2.1f, 12f), stone);
            kit.Box("Lintel", new Vector3(-0.5f, 1.45f, CourtZ1 + 0.1f), new Vector3(0.5f, 1.75f, 12f), stone);
            var banner = kit.Lit(Banner());
            kit.Card("BannerL", banner, 0.34f, 0.9f, new Vector3(-0.75f, 0.95f, CourtZ1 - 0.08f), false);
            kit.Card("BannerR", banner, 0.34f, 0.9f, new Vector3(0.75f, 0.95f, CourtZ1 - 0.08f), false);

            // Walls inside the court: one box per run of wall cells, with uneven tops like a ruin.
            var r = new System.Random(3);
            for (int row = 0; row < map.Rows; row++)
                for (int col = 0; col < map.Cols; col++)
                {
                    if (!map.Wall[map.Index(col, row)]) continue;
                    int end = col;
                    while (end + 1 < map.Cols && map.Wall[map.Index(end + 1, row)] && end - col < 2) end++;
                    float h = 0.5f + r.Next(4) * 0.08f;
                    kit.Box("Wall", new Vector3(CourtX0 + col * CellSize, 0f, row * CellSize),
                        new Vector3(CourtX0 + (end + 1) * CellSize, h, (row + 1) * CellSize), stone);
                    col = end;
                }

            // Around the court: broken columns, palms, dunes fading into the haze.
            float[] cx = { -5.9f, -6.1f, -5.7f, 5.8f, 6.2f, 5.9f, -7.6f, 7.8f };
            float[] cz = { 1.4f, 5.2f, 9.6f, 2.6f, 6.8f, 10.4f, 12.5f, 13.5f };
            float[] ch = { 1.9f, 0.7f, 2.6f, 1.1f, 2.3f, 0.6f, 3.1f, 2.8f };
            for (int i = 0; i < cx.Length; i++)
            {
                kit.Box("Column", new Vector3(cx[i] - 0.28f, -0.3f, cz[i] - 0.28f), new Vector3(cx[i] + 0.28f, ch[i], cz[i] + 0.28f), stone);
                kit.Box("ColumnBase", new Vector3(cx[i] - 0.4f, -0.3f, cz[i] - 0.4f), new Vector3(cx[i] + 0.4f, -0.1f, cz[i] + 0.4f), stone);
            }
            kit.Box("Fallen", new Vector3(5.3f, -0.3f, 4.2f), new Vector3(7.2f, 0.1f, 4.75f), stone);
            kit.Box("Fallen", new Vector3(-7.4f, -0.3f, 7.4f), new Vector3(-5.6f, 0.05f, 7.9f), stone);

            var palm = kit.Lit(Palm(), sprite: true);
            float[] px = { -6.8f, 6.9f, -7.4f, 7.3f, -5.6f, 5.4f, -9f, 9.4f, -2.8f, 3.4f };
            float[] pz = { 3.4f, 8.6f, 10.8f, 0.8f, 13.6f, 14.2f, 16f, 17f, 15.5f, 16.5f };
            float[] ps = { 2.1f, 2.4f, 2.7f, 1.9f, 2.6f, 2.3f, 3f, 3.1f, 2.4f, 2.8f };
            for (int i = 0; i < px.Length; i++)
                kit.Sprite("Palm", palm, new Vector3(px[i], -0.3f, pz[i]), true, ps[i]);

            var dune = Dune();
            var dr = new System.Random(9);
            for (int i = 0; i < 14; i++)
            {
                float z = 17f + i * 4.2f, w = 22f + (float)dr.NextDouble() * 18f;
                float k = i / 13f;
                var tint = Color.Lerp(new Color(0.9f, 0.82f, 0.62f), new Color(0.88f, 0.89f, 0.86f), k);
                kit.Card("Dune", kit.Unlit(dune, tint), w, w * 0.11f, new Vector3(Mathf.Lerp(-22f, 22f, (float)dr.NextDouble()), -0.3f, z), false);
            }
        }

        // The floor is one mesh with four vertices per cell, so each cell can be tinted on its own.
        void BuildField()
        {
            int n = map.Count;
            var v = new Vector3[n * 4];
            var nrm = new Vector3[n * 4];
            var uv = new Vector2[n * 4];
            var tri = new int[n * 6];
            floorColors = new Color32[n * 4];
            for (int c = 0; c < n; c++)
            {
                float x = CourtX0 + map.Col(c) * CellSize, z = map.Row(c) * CellSize;
                v[c * 4] = new Vector3(x, 0f, z);
                v[c * 4 + 1] = new Vector3(x, 0f, z + CellSize);
                v[c * 4 + 2] = new Vector3(x + CellSize, 0f, z + CellSize);
                v[c * 4 + 3] = new Vector3(x + CellSize, 0f, z);
                uv[c * 4] = new Vector2(0f, 0f);
                uv[c * 4 + 1] = new Vector2(0f, 1f);
                uv[c * 4 + 2] = new Vector2(1f, 1f);
                uv[c * 4 + 3] = new Vector2(1f, 0f);
                for (int k = 0; k < 4; k++) nrm[c * 4 + k] = Vector3.up;
                tri[c * 6] = c * 4; tri[c * 6 + 1] = c * 4 + 1; tri[c * 6 + 2] = c * 4 + 2;
                tri[c * 6 + 3] = c * 4; tri[c * 6 + 4] = c * 4 + 2; tri[c * 6 + 5] = c * 4 + 3;
            }
            floorMesh = Ctx.Own(new Mesh { name = "Floor", hideFlags = HideFlags.HideAndDontSave });
            floorMesh.vertices = v;
            floorMesh.normals = nrm;
            floorMesh.uv = uv;
            floorMesh.triangles = tri;
            floorMesh.RecalculateBounds();
            SpawnMesh("Floor", floorMesh, kit.Lit(Tile()), Vector3.zero, Quaternion.identity, false);

            // One flat arrow per open cell, hidden until the flood has settled that cell.
            var quad = Ctx.Own(new Mesh { name = "Arrow", hideFlags = HideFlags.HideAndDontSave });
            const float h = 0.2f;
            quad.vertices = new[] { new Vector3(-h, 0f, -h), new Vector3(-h, 0f, h), new Vector3(h, 0f, h), new Vector3(h, 0f, -h) };
            quad.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            quad.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            quad.RecalculateBounds();
            var arrowMat = kit.Unlit(Arrow(), new Color(1.3f, 1.12f, 0.5f));
            arrows = new Transform[n];
            for (int c = 0; c < n; c++)
            {
                if (map.Wall[c]) continue;
                var p = map.Center(c);
                arrows[c] = SpawnMesh("Arrow", quad, arrowMat, new Vector3(p.x, 0.012f, p.y), Quaternion.identity, false).transform;
                arrows[c].gameObject.SetActive(false);
            }

            // Soft red glow over the exit cells.
            goalGlow = kit.Glow(Radial(), Color.black);
            var glow = SpawnMesh("GoalGlow", quad, goalGlow, new Vector3(0f, 0.03f, CourtZ1 - 0.25f), Quaternion.identity, false);
            glow.transform.localScale = new Vector3(4.5f, 1f, 3f);
        }

        MeshRenderer SpawnMesh(string name, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Ctx.Root, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.TwoSided : UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            return mr;
        }

        void BuildActors()
        {
            var ink = C(40, 30, 44);
            unitMats = new[]
            {
                kit.Lit(UnitTex(C(220, 47, 52), C(58, 48, 66), ink), sprite: true),
                kit.Lit(UnitTex(C(255, 220, 100), C(58, 48, 66), ink), sprite: true),
                kit.Lit(UnitTex(C(126, 132, 148), C(84, 86, 100), C(60, 62, 76)), sprite: true),
            };

            // All units share one card mesh; only the material and the transform differ.
            var first = kit.Sprite("Unit", unitMats[0], Vector3.zero);
            var mesh = first.GetComponent<MeshFilter>().sharedMesh;
            int n = sim.Units.Length;
            unitT = new Transform[n];
            unitR = new MeshRenderer[n];
            unitT[0] = first.transform;
            unitR[0] = first;
            for (int i = 1; i < n; i++)
            {
                unitR[i] = SpawnMesh("Unit", mesh, unitMats[0], Vector3.zero, Quaternion.identity, true);
                unitT[i] = unitR[i].transform;
            }

            if (n == 1)
                marker = kit.Card("Marker", kit.Glow(Radial(), new Color(2.2f, 1.9f, 0.7f)), 1.5f, 1.5f, Vector3.zero, false).transform;

            // The mascot watches from the lintel of the exit gate.
            hero = new Mascot(Ctx, "Hero", MascotLook.Hero(), 0, Hd2dKit.Dot * 0.6f);
            hero.UseInStage(kit.Lit(kit.White, sprite: true), CourtZ1 + 0.5f);
        }

        // ------------------------------------------------------------------ drawing

        public override void SyncVisuals()
        {
            TintFloor();

            // Arrows appear in the order the flood settled the cells.
            var field = sim.Field;
            for (int i = 0; i < field.Visited; i++)
            {
                int c = field.Order[i];
                var a = arrows[c];
                bool on = i < arrowsShown && field.Dir[c] >= 0;
                if (a.gameObject.activeSelf == on) continue;
                a.gameObject.SetActive(on);
                if (on) a.localRotation = Quaternion.Euler(0f, 90f - field.Dir[c] * 45f, 0f);
            }

            float pulse = 0.55f + 0.25f * Mathf.Sin(sim.Ticks * 0.12f);
            if (staged && sim.Ticks < FloodStartTick) pulse = 0.6f + 0.6f * Mathf.Abs(Mathf.Sin(sim.Ticks * 0.19f));
            goalGlow.SetColor("_Color", new Color(1f, 0.2f, 0.22f) * pulse);

            for (int i = 0; i < sim.Units.Length; i++)
            {
                ref CrowdSim.Unit u = ref sim.Units[i];
                if (unitT[i].gameObject.activeSelf == u.Arrived) unitT[i].gameObject.SetActive(!u.Arrived);
                if (u.Arrived) continue;
                float speed = u.V.magnitude;
                float bob = speed > 0.3f ? Mathf.Abs(Mathf.Sin(u.Phase)) * 0.04f : 0f;
                unitT[i].localPosition = new Vector3(u.P.x, bob, u.P.y);
                if (Mathf.Abs(u.V.x) > 0.3f) unitT[i].localScale = new Vector3(u.V.x < 0f ? -1f : 1f, 1f, 1f);
                var mat = u.Waiting ? unitMats[2] : unitMats[i % 6 == 0 ? 1 : 0];
                if (unitR[i].sharedMaterial != mat) unitR[i].sharedMaterial = mat;
            }

            if (marker != null)
            {
                marker.gameObject.SetActive(!sim.Units[0].Arrived);
                marker.localPosition = new Vector3(sim.Units[0].P.x, -0.55f, sim.Units[0].P.y - 0.02f);
            }

            // A small hop every time another sixty units make it out.
            int since = sim.Ticks - hopTick;
            float hop = since < 24 ? 0.5f * (since / 24f) * (1f - since / 24f) * 4f * 0.35f : 0f;
            hero.Apply(new MascotPose
            {
                X = 0f,
                FeetY = 1.75f + hop,
                Side = 1,
                Air = hop > 0f,
                Vy = since < 12 ? 1f : -1f,
                Punch = -1f,
                Crouch = since >= 24 && since < 30 ? 1f - (since - 24) / 6f : 0f,
                Frame = sim.Ticks,
            });
        }

        // Cells the flood has settled are colored by distance: yellow by the exit, green, then blue far away.
        void TintFloor()
        {
            var field = sim.Field;
            float strength = perUnit ? 0f : 0.5f;
            if (staged)
                strength = arrowsDoneTick < 0 ? 1f : Mathf.Lerp(1f, 0.5f, Mathf.Clamp01((sim.Ticks - arrowsDoneTick) / (float)PauseTicks));
            bool flooding = staged && !field.Done;
            if (!flooding && field.Visited == floorShown && Mathf.Approximately(strength, floorStrength)) return;
            floorShown = field.Visited;
            floorStrength = strength;

            for (int c = 0; c < map.Count; c++)
            {
                Color col = FloorBase;
                if (field.Reached(c) && field.Dist[c] <= field.MaxDist && strength > 0f)
                {
                    float t = Mathf.Clamp01(field.Dist[c] / 420f);
                    Color heat = t < 0.45f
                        ? Color.Lerp(new Color(1f, 0.87f, 0.42f), new Color(0.3f, 0.78f, 0.62f), t / 0.45f)
                        : Color.Lerp(new Color(0.3f, 0.78f, 0.62f), new Color(0.14f, 0.3f, 0.72f), (t - 0.45f) / 0.55f);
                    col = Color.Lerp(FloorBase, heat, strength);
                    if (flooding && field.MaxDist - field.Dist[c] < 24) col = Color.Lerp(col, Color.white, 0.6f); // the wave front
                }
                if (System.Array.IndexOf(sim.Goals, c) >= 0) col = new Color(0.95f, 0.3f, 0.3f);
                Color32 c32 = col;
                for (int k = 0; k < 4; k++) floorColors[c * 4 + k] = c32;
            }
            floorMesh.colors32 = floorColors;
        }

        public override void DrawHud(DebugDraw d)
        {
            // Darken the bottom of the frame, where the captions go.
            for (int i = 0; i < 10; i++)
                d.Fill(new Rect(0f, i * 44f, LabConst.OutWidth, 44f), new Color(0.05f, 0.04f, 0.07f, 0.6f * (1f - i / 10f)));

            if (!Ctx.Params.GetBool("panel", true)) return;

            // Counters: how much path finding the crowd has cost so far.
            const float x0 = 44f, y0 = 1298f, w = 992f, h = 140f, col = 330f;
            d.Fill(new Rect(x0, y0, w, h), new Color(0.05f, 0.05f, 0.09f, 0.82f));
            Color label = new Color(0.82f, 0.85f, 0.9f), dim = new Color(0.5f, 0.53f, 0.6f);
            Stat(d, x0 + 28f, y0, "PATH SEARCHES", sim.Searches, Yellow);
            Stat(d, x0 + 28f + col, y0, "CELLS VISITED", sim.CellsVisited, Yellow);
            Stat(d, x0 + 28f + col * 2f, y0, "UNITS WAITING", sim.Waiting, sim.Waiting > 0 ? Red : dim);

            void Stat(DebugDraw dd, float x, float y, string name, int value, Color color)
            {
                HudFont.Draw(dd, name, x, y + 96f, 5f, label);
                HudFont.Draw(dd, value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), x, y + 24f, 9f, color);
            }
        }

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        /// <summary>One flagstone per cell, light so the vertex tint decides its color.</summary>
        Texture2D Tile()
        {
            var p = new PixelPaint(25, 25).Fill(C(206, 210, 218));
            var r = new System.Random(17);
            p.Map((x, y, c) => r.NextDouble() < 0.1 ? PixelPaint.Shade(c, 0.93f) : r.NextDouble() < 0.04 ? PixelPaint.Shade(c, 1.06f) : c);
            for (int i = 0; i < 25; i++)
            {
                p.Set(i, 0, C(128, 132, 146));
                p.Set(0, i, C(128, 132, 146));
                p.Set(i, 24, C(232, 234, 240));
                p.Set(24, i, C(176, 180, 190));
            }
            for (int i = 0; i < 7; i++) p.Set(8 + i, 14 - i / 2, C(160, 164, 176)); // a crack
            return p.ToTexture(Ctx);
        }

        Texture2D Sandstone()
        {
            var p = new PixelPaint(64, 32);
            var r = new System.Random(11);
            for (int row = 0; row < 2; row++)
                for (int col = 0; col < 2; col++)
                {
                    int x0 = col * 32 + row * 16, y0 = row * 16;
                    var block = PixelPaint.Shade(C(208, 184, 130), 0.92f + (float)r.NextDouble() * 0.14f);
                    for (int y = 0; y < 16; y++)
                        for (int x = 0; x < 32; x++)
                        {
                            Color32 c = block;
                            if (x == 0 || y == 0) c = C(150, 128, 96);
                            else if (x == 1 || y == 15) c = PixelPaint.Shade(block, 1.08f);
                            else if (x == 31 || y == 1) c = PixelPaint.Shade(block, 0.86f);
                            else
                            {
                                double n = r.NextDouble();
                                if (n < 0.08) c = PixelPaint.Shade(block, 0.92f);
                                else if (n < 0.12) c = PixelPaint.Shade(block, 1.05f);
                            }
                            p.SetWrap(x0 + x, y0 + y, c);
                        }
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Sand()
        {
            var p = new PixelPaint(64, 64).Fill(C(236, 212, 150));
            var r = new System.Random(23);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float ripple = Mathf.Sin((y + Mathf.Sin(x * 0.2f) * 3f) * 0.6f);
                    Color32 c = ripple > 0.7f ? C(246, 226, 168) : ripple < -0.8f ? C(220, 194, 134) : C(236, 212, 150);
                    if (r.NextDouble() < 0.04) c = PixelPaint.Shade(c, 0.93f);
                    p.Set(x, y, c);
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        /// <summary>Arrow pointing up the texture (+z on the floor).</summary>
        Texture2D Arrow()
        {
            var p = new PixelPaint(20, 20);
            var w = new Color32(255, 255, 255, 255);
            p.Rect(8, 2, 4, 10, w);
            for (int i = 0; i < 7; i++) p.Rect(3 + i, 11 + i, 14 - i * 2, 1, w);
            return p.ToTexture(Ctx);
        }

        Texture2D Radial()
        {
            var p = new PixelPaint(32, 32);
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float d = Mathf.Clamp01(1f - new Vector2(x - 15.5f, y - 15.5f).magnitude / 15.5f);
                    p.Set(x, y, new Color(1f, 1f, 1f, d * d));
                }
            return p.ToTexture(Ctx, smooth: true);
        }

        /// <summary>A tiny walker in the mascot's colors: cap, face, jacket with a zip, legs.</summary>
        Texture2D UnitTex(Color32 jacket, Color32 hair, Color32 ink)
        {
            var p = new PixelPaint(12, 17);
            var legs = C(52, 54, 72);
            var skin = C(255, 214, 170);
            p.Rect(3, 1, 2, 4, legs);
            p.Rect(7, 1, 2, 4, legs);
            p.Rect(2, 5, 8, 6, jacket);
            p.Rect(1, 6, 1, 4, PixelPaint.Shade(jacket, 0.85f));
            p.Rect(10, 6, 1, 4, PixelPaint.Shade(jacket, 0.85f));
            p.Rect(6, 5, 1, 6, C(246, 246, 246));
            p.Rect(3, 11, 6, 3, skin);
            p.Rect(2, 13, 8, 3, jacket); // a cap in the jacket color, so a packed crowd still reads as red and yellow
            p.Rect(2, 13, 8, 1, PixelPaint.Shade(jacket, 0.8f));
            p.Rect(2, 11, 1, 2, hair);
            p.Rect(9, 11, 1, 2, hair);
            p.Set(4, 12, ink);
            p.Set(7, 12, ink);
            p.Outline(ink);
            return p.ToTexture(Ctx);
        }

        Texture2D Palm()
        {
            var p = new PixelPaint(64, 80);
            for (int y = 0; y < 52; y++) // trunk leaning slightly, with ring marks
            {
                int x = 30 + Mathf.RoundToInt(Mathf.Sin(y * 0.05f) * 3f);
                p.Rect(x, y, 4, 1, y % 5 == 0 ? C(120, 92, 66) : C(156, 122, 86));
            }
            var r = new System.Random(4);
            for (int f = 0; f < 9; f++) // fronds arching out of the crown
            {
                float ang = Mathf.Lerp(-0.4f, 3.54f, f / 8f);
                float len = 24f + r.Next(6);
                for (int s = 0; s < len; s++)
                {
                    float k = s / len;
                    int x = 32 + Mathf.RoundToInt(Mathf.Cos(ang) * s);
                    int y = 54 + Mathf.RoundToInt(Mathf.Sin(ang) * s * 0.8f - k * k * 12f);
                    var c = f % 2 == 0 ? C(62, 140, 98) : C(44, 112, 88);
                    p.Rect(x - 1, y - 1, 3, 3 - (k > 0.7f ? 1 : 0), c);
                    if (s % 3 == 0) p.Set(x, y - 2, C(96, 172, 112));
                }
            }
            p.Ellipse(32f, 54f, 4f, 3f, C(120, 92, 66));
            p.Outline(C(30, 56, 60));
            return p.ToTexture(Ctx);
        }

        Texture2D Dune()
        {
            var p = new PixelPaint(128, 16);
            for (int x = 0; x < 128; x++)
            {
                float k = x / 127f;
                int top = Mathf.RoundToInt(15f * Mathf.Pow(Mathf.Sin(k * Mathf.PI), 0.7f) * (0.75f + 0.25f * Mathf.Sin(k * 9f)));
                for (int y = 0; y < top; y++)
                    p.Set(x, y, y > top - 2 ? C(255, 252, 240) : C(244, 238, 224));
            }
            return p.ToTexture(Ctx);
        }

        Texture2D Banner()
        {
            var p = new PixelPaint(17, 45);
            for (int y = 0; y < 45; y++)
                for (int x = 0; x < 17; x++)
                {
                    if (y < 6 && Mathf.Abs(x - 8) > y + 2) continue; // pointed end
                    p.Set(x, y, x % 4 == 0 ? C(30, 62, 150) : C(38, 78, 176));
                }
            p.Rect(5, 22, 7, 7, C(255, 220, 100));
            p.Rect(7, 24, 3, 3, C(38, 78, 176));
            p.Outline(C(18, 30, 80));
            return p.ToTexture(Ctx);
        }
    }
}
