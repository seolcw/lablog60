using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Four hundred sea birds over a cliff with a white lighthouse at noon, seen from below (HD-2D stage).
    /// The rules live in Flock; this file is the stage and the drawing.
    ///   before      no rules: every bird wanders on its own
    ///   separation  rule 1 only
    ///   alignment   rules 1 and 2
    ///   after       all three rules: separation, alignment, cohesion
    /// Parameters: birds (default 400), radius (neighborhood in meters, default 4), warm (seconds simulated before the first frame),
    /// view (0 from the cliff top, 1 long lens on the flock, 2 long lens on one bird, 3 from the rocks at the foot of the cliff),
    /// hud (0 none, 1 biggest flock, 2 distance checks), seconds (recording length, default 12).
    /// The lab's overlay switch hides the markers too.
    /// </summary>
    public sealed class BoidsScenario : Scenario
    {
        public override string Id => "boids";
        public override string[] Variants => new[] { "before", "separation", "alignment", "after" };
        public override float DurationSeconds => Ctx != null ? Ctx.Params.GetFloat("seconds", 12f) : 12f;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        const float CliffEdge = 14f;     // z where the cliff top ends
        const float SeaLevel = -30f;
        const float ArrowScale = 0.5f;   // meters of arrow per m/s^2 of steering
        const float MaxArrow = 2.6f;     // longest arrow in meters, so a big push stays on screen
        const float MinArrowPx = 90f;    // shortest arrow on screen, in output pixels
        const float BirdSize = 1.4f;     // drawn a little larger than a real gull, to read at this distance

        static readonly Color Yellow = new Color32(255, 220, 100, 255); // brand yellow #ffdc64
        static readonly Color Red = new Color32(220, 44, 52, 255);      // brand red #dc2c34
        static readonly Color White = new Color(0.96f, 0.98f, 1f);
        static readonly Color Teal = new Color(0.5f, 0.95f, 0.92f);
        static readonly Color Ink = new Color(0.05f, 0.08f, 0.16f, 0.84f);
        static readonly Vector3 Lighthouse = new Vector3(1.5f, 0f, 11f);

        Flock flock;
        int ticks, view, hud;
        Vector3 aim;             // smoothed look point
        float peakChecks;

        Hd2dKit kit;
        Mascot hero;
        Mesh birdMesh;
        Vector3[] bv, bn;
        Color32[] bc;
        readonly List<Transform> cards = new List<Transform>(); // flat scenery, always turned to the camera

        protected override void Setup()
        {
            view = Ctx.Params.GetInt("view", 0);
            hud = Ctx.Params.GetInt("hud", 1);
            int rules = Variant == "before" ? 0 : Variant == "separation" ? 1 : Variant == "alignment" ? 2 : 3;

            flock = new Flock(Mathf.Clamp(Ctx.Params.GetInt("birds", 400), 2, 2000), 14)
            {
                Separation = rules >= 1,
                Alignment = rules >= 2,
                Cohesion = rules >= 3,
                Radius = Ctx.Params.GetFloat("radius", 4f),
            };
            int warm = Mathf.RoundToInt(Ctx.Params.GetFloat("warm", 0f) * 60f);
            for (int i = 0; i < warm; i++) flock.Tick(1f / 60f);

            kit = new Hd2dKit(Ctx);
            BuildLook();
            BuildSky();
            BuildCliff();
            BuildLighthouse();
            BuildBirds();
            aim = AimTarget();
        }

        // ------------------------------------------------------------------ rules

        public override void Tick(float dt)
        {
            ticks++;
            flock.Tick(dt);
            peakChecks = Mathf.Max(peakChecks, flock.Checks);
            aim = Vector3.Lerp(aim, AimTarget(), view == 2 ? 0.15f : view == 1 ? 0.06f : 0.03f);
            if (ticks % 60 == 0)
                Debug.Log($"[ShortsLab] boids {Variant}: tick {ticks}, radius {flock.Radius:F1} m, biggest flock {flock.Biggest}/{flock.Count}, distance checks {flock.Checks} (all pairs {flock.AllPairs}, peak {peakChecks:F0}), bird 0 sees {flock.WatchedSeen} of {flock.WatchedLooked} looked at");
        }

        // ------------------------------------------------------------------ camera

        /// <summary>Where each view stands. All of them look up at the sky from the cliff or from the rocks below it.</summary>
        Vector3 CameraPosition()
        {
            switch (view)
            {
                case 1: return new Vector3(-1f, 0.4f, 6f);              // long lens on the whole flock
                case 2: return new Vector3(-1f, 1.1f, 13.6f);           // long lens on bird 0, from the cliff edge (lighthouse behind)
                case 3: return new Vector3(-20f, SeaLevel + 2.2f, 66f); // from the rocks at the foot of the cliff
                default: return new Vector3(-4.5f, 1.1f, 0f);           // cliff top, lighthouse at the right edge
            }
        }

        Vector3 AimTarget()
        {
            Vector3 c = flock.Centroid();
            switch (view)
            {
                case 1: return c;
                case 2: return flock.Pos[Flock.Watched];
                case 3: return Vector3.Lerp(new Vector3(-2f, 4f, 22f), c, 0.45f);
                default: return Vector3.Lerp(new Vector3(0.5f, 13f, 26f), c, 0.7f);
            }
        }

        void Aim()
        {
            var cam = Ctx.Camera;
            cam.fieldOfView = view == 1 ? 44f : view == 2 ? 26f : view == 3 ? 62f : 60f;
            cam.farClipPlane = 900f;
            cam.transform.position = CameraPosition();
            Vector3 look = aim;
            if (view == 0) look.y = Mathf.Min(look.y, 16f); // keep the lighthouse in the frame
            cam.transform.rotation = Quaternion.LookRotation(look - cam.transform.position);
            Ctx.Look.FocusDistance = Vector3.Distance(cam.transform.position, view == 2 ? flock.Pos[Flock.Watched] : flock.Centroid());
            Ctx.Look.FocusRange = view == 2 ? 4f : 14f;
        }

        // ------------------------------------------------------------------ stage

        void BuildLook()
        {
            var haze = new Color(0.74f, 0.88f, 0.95f);
            Ctx.Background = haze;
            Ctx.Look.FogColor = haze;
            Ctx.Look.FogStart = 55f;
            Ctx.Look.FogEnd = 170f;
            Ctx.Look.FogMax = 0.55f;
            Ctx.Look.FocusFalloff = 30f;
            Ctx.Look.BlurStrength = 0.7f;
            Ctx.Look.BloomThreshold = 0.97f;
            Ctx.Look.BloomIntensity = 0.45f;
            Ctx.Look.Vignette = 0.45f;
            Ctx.Look.Contrast = 1.06f;
            Ctx.Look.Saturation = 1.1f;
            Ctx.Look.Ambient = new Color(0.5f, 0.56f, 0.64f);
            // Noon: the sun stands high, behind the camera, so the birds are lit from our side.
            // From the rocks (view 3) the camera faces the cliff, so there the sun comes from over the sea to light its face.
            kit.Sun(view == 3 ? new Vector3(0.2f, -0.9f, -0.35f) : new Vector3(0.2f, -0.92f, 0.32f), new Color(1f, 0.97f, 0.9f), 1.0f);
        }

        // A dome painted from the pale horizon to a deep blue overhead, and a few clouds.
        void BuildSky()
        {
            const int rings = 14, segments = 32;
            const float radius = 600f;
            var v = new List<Vector3>();
            var col = new List<Color32>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            Color horizon = new Color(0.72f, 0.87f, 0.96f), mid = new Color(0.38f, 0.66f, 0.92f), top = new Color(0.17f, 0.42f, 0.8f);
            for (int r = 0; r <= rings; r++)
            {
                float el = Mathf.Lerp(-0.25f, Mathf.PI / 2f, r / (float)rings);
                float t = Mathf.Clamp01(el / (Mathf.PI / 2f));
                Color c = t < 0.35f ? Color.Lerp(horizon, mid, t / 0.35f) : Color.Lerp(mid, top, (t - 0.35f) / 0.65f);
                for (int s = 0; s <= segments; s++)
                {
                    float az = s / (float)segments * Mathf.PI * 2f;
                    v.Add(new Vector3(Mathf.Cos(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(az) * Mathf.Cos(el)) * radius);
                    col.Add(c);
                    uv.Add(Vector2.zero);
                }
            }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < segments; s++)
                {
                    int a = r * (segments + 1) + s, b = a + segments + 1;
                    tri.Add(a); tri.Add(b); tri.Add(a + 1);
                    tri.Add(a + 1); tri.Add(b); tri.Add(b + 1);
                }
            var mesh = NewMesh("Sky");
            mesh.SetVertices(v);
            mesh.SetColors(col);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            Spawn("Sky", mesh, kit.Unlit(kit.White, Color.white), false);

            var cloud = kit.Unlit(Cloud(), Color.white);
            var r2 = new System.Random(5);
            for (int i = 0; i < 16; i++)
            {
                float a = Mathf.Lerp(-1.1f, 1.1f, (float)r2.NextDouble());
                float d = 180f + (float)r2.NextDouble() * 150f;
                var pos = new Vector3(Mathf.Sin(a) * d, 8f + (float)r2.NextDouble() * 30f, Mathf.Cos(a) * d); // low, under the flock
                cards.Add(kit.Card("Cloud", cloud, 34f + (float)r2.NextDouble() * 26f, 12f, pos, false).transform);
            }
        }

        void BuildCliff()
        {
            // The cliff top: grass over chalky rock, ending in a straight drop to the sea.
            kit.Box("Grass", new Vector3(-90f, -0.6f, -60f), new Vector3(90f, 0f, CliffEdge), kit.Lit(Grass()));
            kit.Box("Rock", new Vector3(-90f, SeaLevel - 1f, -60f), new Vector3(90f, -0.6f, CliffEdge - 0.4f), kit.Lit(Rock()));
            var r = new System.Random(8);
            var rock = kit.Lit(Rock());
            for (int i = 0; i < 18; i++) // ledges and buttresses on the face
            {
                float x = -40f + i * 5f + (float)r.NextDouble() * 3f;
                float top = -4f - (float)r.NextDouble() * 18f;
                kit.Box("Ledge", new Vector3(x, SeaLevel - 1f, CliffEdge - 0.6f), new Vector3(x + 2f + (float)r.NextDouble() * 4f, top, CliffEdge + 0.6f + (float)r.NextDouble() * 1.6f), rock);
            }
            // Rocks at the foot of the cliff (the camera of view 3 stands on one).
            for (int i = 0; i < 14; i++)
            {
                float x = -24f + (float)r.NextDouble() * 34f, z = CliffEdge + 2f + (float)r.NextDouble() * 34f;
                float w = 1.5f + (float)r.NextDouble() * 4f;
                kit.Box("Stack", new Vector3(x, SeaLevel - 1f, z), new Vector3(x + w, SeaLevel + 0.6f + (float)r.NextDouble() * 2.5f, z + w * 0.8f), rock);
            }
            kit.Box("CamRock", new Vector3(-22f, SeaLevel - 1f, 64f), new Vector3(-18f, SeaLevel + 0.6f, 68f), rock);
            kit.Box("Sea", new Vector3(-700f, SeaLevel - 2f, -60f), new Vector3(700f, SeaLevel, 800f), kit.Lit(Sea()), false);

            // A far headland across the bay.
            var chalk = kit.Lit(Rock());
            var green = kit.Lit(Grass());
            for (int i = 0; i < 6; i++)
            {
                float z0 = 70f + i * 28f, h = 18f - i * 1.5f;
                kit.Box("Headland", new Vector3(-170f, SeaLevel - 1f, z0), new Vector3(-62f - i * 9f, h, z0 + 30f), chalk);
                kit.Box("HeadlandTop", new Vector3(-170f, h, z0), new Vector3(-62f - i * 9f, h + 0.8f, z0 + 30f), green);
            }

            // Grass tufts and flowers along the edge.
            var tuft = kit.Lit(Tuft(C(98, 156, 92), C(150, 196, 110)), sprite: true);
            var flower = kit.Lit(Tuft(C(98, 156, 92), C(255, 240, 246)), sprite: true);
            for (int i = 0; i < 46; i++)
            {
                var p = new Vector3(-20f + (float)r.NextDouble() * 30f, 0f, 3f + (float)r.NextDouble() * (CliffEdge - 3.5f));
                cards.Add(kit.Sprite("Tuft", i % 4 == 0 ? flower : tuft, p, true, 1.4f).transform);
            }
        }

        void BuildLighthouse()
        {
            var white = kit.Lit(Tower());
            var red = kit.Lit(Plain(C(220, 44, 52)));
            var dark = kit.Lit(Plain(C(44, 54, 70)));
            var teal = kit.Lit(Plain(C(44, 150, 150)));
            var glass = kit.Emissive(Plain(C(255, 236, 170)), new Color(0.9f, 0.82f, 0.5f));
            Vector3 b = Lighthouse;

            void Ring(float y0, float y1, float half, Material m) =>
                kit.Box("Tower", b + new Vector3(-half, y0, -half), b + new Vector3(half, y1, half), m);

            Ring(0f, 0.6f, 1.7f, dark);      // plinth
            Ring(0.6f, 3.2f, 1.35f, white);
            Ring(3.2f, 4.4f, 1.22f, white);
            Ring(4.4f, 5.5f, 1.17f, red);
            Ring(5.5f, 7.4f, 1.08f, white);
            Ring(7.4f, 9.6f, 0.98f, white);
            Ring(9.6f, 9.85f, 1.65f, dark);  // gallery floor
            Ring(9.85f, 11.2f, 0.72f, glass); // lantern room
            Ring(11.2f, 11.55f, 0.95f, red);
            Ring(11.55f, 12.1f, 0.55f, red);
            Ring(12.1f, 12.5f, 0.12f, dark);
            // Gallery railing: corner posts and a top rail on each side.
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    kit.Box("Post", b + new Vector3(sx * 1.55f - 0.05f, 9.85f, sz * 1.55f - 0.05f), b + new Vector3(sx * 1.55f + 0.05f, 10.6f, sz * 1.55f + 0.05f), dark);
            kit.Box("Rail", b + new Vector3(-1.6f, 10.5f, -1.6f), b + new Vector3(1.6f, 10.6f, -1.5f), dark);
            kit.Box("Rail", b + new Vector3(-1.6f, 10.5f, 1.5f), b + new Vector3(1.6f, 10.6f, 1.6f), dark);
            kit.Box("Rail", b + new Vector3(-1.6f, 10.5f, -1.6f), b + new Vector3(-1.5f, 10.6f, 1.6f), dark);
            kit.Box("Rail", b + new Vector3(1.5f, 10.5f, -1.6f), b + new Vector3(1.6f, 10.6f, 1.6f), dark);
            // Door and windows facing the camera.
            kit.Box("Door", b + new Vector3(-0.4f, 0.6f, -1.38f), b + new Vector3(0.4f, 2.2f, -1.34f), teal);
            kit.Box("Window", b + new Vector3(-0.22f, 6.1f, -1.11f), b + new Vector3(0.22f, 6.8f, -1.07f), dark);
            kit.Point("Lamp", b + new Vector3(0f, 10.5f, 0f), new Color(1f, 0.9f, 0.6f), 1.2f, 5f);

            // Keeper's cottage beside it.
            var c = new Vector3(8f, 0f, 9f);
            kit.Box("Cottage", c + new Vector3(-2.2f, 0f, -1.6f), c + new Vector3(2.2f, 2.4f, 1.6f), white);
            kit.Box("Roof", c + new Vector3(-2.4f, 2.4f, -1.8f), c + new Vector3(2.4f, 2.9f, 1.8f), teal);
            kit.Box("CottageDoor", c + new Vector3(-0.4f, 0f, -1.64f), c + new Vector3(0.4f, 1.6f, -1.6f), red);

            // The mascot watches from the gallery, leaning over the rail toward us.
            hero = new Mascot(Ctx, "Hero", MascotLook.Hero(), 0, 0.02f);
            var skin = kit.Emissive(kit.White, new Color(0.3f, 0.3f, 0.3f));
            skin.SetFloat("_SpriteNormal", 1f);
            hero.UseInStage(skin, b.z - 1.25f);
            hero.Tilt = -28f;
        }

        // ------------------------------------------------------------------ birds

        // All birds are one mesh, rewritten every frame: 10 vertices and 6 triangles each, one shared material.
        void BuildBirds()
        {
            int n = flock.Count;
            bv = new Vector3[n * 10];
            bn = new Vector3[n * 10];
            bc = new Color32[n * 10];
            var tri = new int[n * 18];
            int[] pattern = { 0, 2, 1, 0, 1, 3, 2, 6, 4, 6, 8, 4, 3, 5, 7, 7, 5, 9 };
            for (int i = 0; i < n; i++)
                for (int k = 0; k < 18; k++) tri[i * 18 + k] = i * 10 + pattern[k];
            birdMesh = NewMesh("Birds");
            birdMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            birdMesh.vertices = bv;
            birdMesh.normals = bn;
            birdMesh.colors32 = bc;
            birdMesh.uv = new Vector2[n * 10];
            birdMesh.triangles = tri;
            birdMesh.bounds = new Bounds(flock.FenceCenter, Vector3.one * 400f);
            var mr = Spawn("Birds", birdMesh, kit.Lit(kit.White), false);
            mr.receiveShadows = false;
        }

        void UpdateBirds()
        {
            bool marked = hud != 0 && Ctx.ShowDebug;
            for (int i = 0; i < flock.Count; i++)
            {
                Vector3 p = flock.Pos[i], f = flock.Vel[i].normalized;
                Vector3 side = Vector3.Cross(Vector3.up, f).normalized, up = Vector3.Cross(f, side);
                float beat = Mathf.Sin(flock.Flap[i]);
                float tipY = beat * 0.26f, elbowY = beat * 0.1f + 0.05f;
                Vector3 L(float x, float y, float z) => p + (side * x + up * y + f * z) * BirdSize;

                int o = i * 10;
                bv[o + 0] = L(0f, 0f, 0.34f);        // beak
                bv[o + 1] = L(0f, 0.02f, -0.32f);    // tail
                bv[o + 2] = L(-0.08f, 0.02f, 0.06f); // shoulders
                bv[o + 3] = L(0.08f, 0.02f, 0.06f);
                bv[o + 4] = L(-0.07f, 0.02f, -0.12f);
                bv[o + 5] = L(0.07f, 0.02f, -0.12f);
                bv[o + 6] = L(-0.27f, elbowY, 0.05f); // elbows
                bv[o + 7] = L(0.27f, elbowY, 0.05f);
                bv[o + 8] = L(-0.56f, tipY, -0.1f);   // wing tips
                bv[o + 9] = L(0.56f, tipY, -0.1f);

                bool watched = marked && i == Flock.Watched;
                byte shade = (byte)(232 + (i * 37) % 24);
                Color32 body = watched ? new Color32(220, 44, 52, 255) : new Color32(shade, shade, (byte)Mathf.Min(255, shade + 6), 255);
                Color32 tip = watched ? new Color32(120, 20, 28, 255) : new Color32(70, 82, 100, 255);
                for (int k = 0; k < 10; k++) { bn[o + k] = up; bc[o + k] = k >= 8 ? tip : body; }
            }
            birdMesh.vertices = bv;
            birdMesh.normals = bn;
            birdMesh.colors32 = bc;
        }

        // ------------------------------------------------------------------ drawing

        public override void SyncVisuals()
        {
            Aim();
            float yaw = Ctx.Camera.transform.eulerAngles.y;
            foreach (var card in cards) card.localRotation = Quaternion.Euler(0f, yaw, 0f);
            UpdateBirds();

            // The mascot cheers with both arms now and then.
            bool cheer = ticks % 300 < 90;
            hero.Apply(new MascotPose
            {
                X = Lighthouse.x - 0.7f,
                FeetY = 9.85f + (cheer ? Mathf.Abs(Mathf.Sin(ticks * 0.15f)) * 0.1f : 0f),
                Side = 1,
                Air = cheer,
                Vy = 1f,
                Punch = -1f,
                Frame = ticks,
            });
        }

        public override void DrawHud(DebugDraw d)
        {
            for (int i = 0; i < 60; i++) // darken the bottom, where the captions go
                d.Fill(new Rect(0f, i * 8f, LabConst.OutWidth, 8f), new Color(0.04f, 0.07f, 0.16f, 0.55f * (1f - i / 60f)));
            if (hud == 0 || !Ctx.ShowDebug) return;

            if (view == 2) DrawNeighborhood(d);
            if (hud == 2) DrawChecks(d);
            else if (view == 2) DrawLegend(d);
            else DrawBiggest(d);
        }

        // Close-up: the circle the bird can see, the birds inside it, and one arrow per rule.
        void DrawNeighborhood(DebugDraw d)
        {
            Vector3 p = flock.Pos[Flock.Watched];
            var cam = Ctx.Camera;
            Vector3 s = cam.WorldToScreenPoint(p);
            if (s.z <= 0f) return;

            if (hud == 2)
            {
                flock.Grid.Block(p, out var min, out var max);
                DrawCube(d, min, max, new Color(1f, 1f, 1f, 0.75f));
            }

            float rPx = (cam.WorldToScreenPoint(p + cam.transform.right * flock.Radius) - s).magnitude;
            for (int k = 0; k < 64; k++)
            {
                float a = k / 64f * Mathf.PI * 2f;
                d.Fill(new Rect(s.x + Mathf.Cos(a) * rPx - 5f, s.y + Mathf.Sin(a) * rPx - 5f, 10f, 10f), Yellow);
            }
            for (int k = 0; k < flock.WatchedSeen; k++)
            {
                Vector3 q = cam.WorldToScreenPoint(flock.Pos[flock.WatchedNear[k]]);
                if (q.z <= 0f) continue;
                d.Box(new Rect(q.x - 16f, q.y - 16f, 32f, 32f), Yellow);
            }
            if (hud == 2) return;
            Arrow(d, p, flock.WatchedSep, Red, "1");
            Arrow(d, p, flock.WatchedAli, Yellow, "2");
            Arrow(d, p, flock.WatchedCoh, Teal, "3");
        }

        void Arrow(DebugDraw d, Vector3 from, Vector3 force, Color c, string label)
        {
            if (force.sqrMagnitude < 0.01f) return;
            Vector3 to = from + Vector3.ClampMagnitude(force * ArrowScale, MaxArrow);
            Vector3 a = Ctx.Camera.WorldToScreenPoint(from), b = Ctx.Camera.WorldToScreenPoint(to);
            if (a.z <= 0f || b.z <= 0f) return;
            a.z = b.z = 0f;
            if ((b - a).magnitude < MinArrowPx) b = a + (b - a).normalized * MinArrowPx; // a tiny push still gets a readable arrow
            int steps = Mathf.Max(3, Mathf.RoundToInt((b - a).magnitude / 12f));
            for (int pass = 0; pass < 2; pass++) // dark outline first, so the arrow reads on white birds and on a red one
                for (int t = 0; t <= steps; t++)
                {
                    Vector3 m = Vector3.Lerp(a, b, t / (float)steps);
                    float r = pass == 0 ? 10f : 6f;
                    d.Fill(new Rect(m.x - r, m.y - r, 2f * r, 2f * r), pass == 0 ? Ink : c);
                }
            d.Fill(new Rect(b.x - 22f, b.y - 22f, 44f, 44f), Ink);
            d.Fill(new Rect(b.x - 18f, b.y - 18f, 36f, 36f), c);
            d.Fill(new Rect(b.x + 22f, b.y - 4f, 40f, 50f), Ink);
            HudFont.Draw(d, label, b.x + 30f, b.y + 4f, 8f, c);
        }

        void DrawCube(DebugDraw d, Vector3 min, Vector3 max, Color c)
        {
            Vector3 P(int x, int y, int z) => new Vector3(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z);
            int[,] edges = { { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };
            for (int e = 0; e < 12; e++)
            {
                int i = edges[e, 0], j = edges[e, 1];
                Vector3 a = P(i & 1, (i >> 1) & 1, (i >> 2) & 1), b = P(j & 1, (j >> 1) & 1, (j >> 2) & 1);
                for (int t = 0; t <= 24; t++)
                {
                    Vector3 s = Ctx.Camera.WorldToScreenPoint(Vector3.Lerp(a, b, t / 24f));
                    if (s.z > 0f) d.Fill(new Rect(s.x - 4f, s.y - 4f, 8f, 8f), c);
                }
            }
        }

        void DrawBiggest(DebugDraw d)
        {
            int big = flock.Biggest;
            Panel(d, "BIGGEST FLOCK", $"{big} / {flock.Count}", big * 2 > flock.Count ? Yellow : White, 13f);
        }

        void DrawLegend(DebugDraw d)
        {
            d.Fill(new Rect(230f, 430f, 620f, 160f), Ink);
            Line("1 SEPARATION", 548f, flock.Separation ? Red : Dim(Red));
            Line("2 ALIGNMENT", 500f, flock.Alignment ? Yellow : Dim(Yellow));
            Line("3 COHESION", 452f, flock.Cohesion ? Teal : Dim(Teal));

            void Line(string text, float y, Color c) => HudFont.Draw(d, text, 270f, y, 8f, c);
        }

        static Color Dim(Color c) => new Color(c.r, c.g, c.b, 0.3f);

        void DrawChecks(DebugDraw d)
        {
            d.Fill(new Rect(150f, 420f, 780f, 210f), Ink);
            Centered(d, "DISTANCE CHECKS PER TICK", 586f, 5f, White);
            Centered(d, "GRID  " + Thousands(flock.Checks), 520f, 10f, Yellow);
            Centered(d, "ALL PAIRS  " + Thousands(flock.AllPairs), 448f, 10f, Red);
        }

        void Panel(DebugDraw d, string label, string value, Color c, float px)
        {
            d.Fill(new Rect(270f, 440f, 540f, 142f), Ink);
            Centered(d, label, 536f, 5f, White);
            Centered(d, value, 458f, px, c);
        }

        static void Centered(DebugDraw d, string text, float y, float px, Color color) =>
            HudFont.Draw(d, text, (LabConst.OutWidth - HudFont.Width(text, px)) / 2f, y, px, color);

        static string Thousands(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ meshes

        Mesh NewMesh(string name) => Ctx.Own(new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave });

        MeshRenderer Spawn(string name, Mesh mesh, Material mat, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Ctx.Root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.TwoSided : UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            return mr;
        }

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        Texture2D Plain(Color32 c) => new PixelPaint(2, 2).Fill(c).ToTexture(Ctx);

        Texture2D Grass()
        {
            var p = new PixelPaint(48, 48);
            var r = new System.Random(9);
            for (int y = 0; y < 48; y++)
                for (int x = 0; x < 48; x++)
                {
                    double n = r.NextDouble();
                    p.Set(x, y, n < 0.08 ? C(232, 226, 150) : n < 0.3 ? C(92, 150, 96) : C(112, 170, 104));
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        /// <summary>Pale chalk with darker layers.</summary>
        Texture2D Rock()
        {
            var p = new PixelPaint(64, 64);
            var r = new System.Random(6);
            for (int y = 0; y < 64; y++)
            {
                bool layer = y % 16 < 2;
                for (int x = 0; x < 64; x++)
                {
                    double n = r.NextDouble();
                    Color32 c = layer ? C(168, 172, 176) : n < 0.12 ? C(200, 204, 206) : n < 0.2 ? C(240, 240, 236) : C(222, 224, 222);
                    p.Set(x, y, c);
                }
            }
            for (int i = 0; i < 10; i++) p.Line(r.Next(64), r.Next(64), r.Next(64), r.Next(64), C(182, 186, 190));
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Sea()
        {
            var p = new PixelPaint(128, 128).Fill(C(22, 92, 138));
            var r = new System.Random(12);
            p.Map((x, y, c) =>
            {
                double n = r.NextDouble();
                return n < 0.06 ? C(36, 128, 160) : n < 0.1 ? C(16, 70, 116) : c;
            });
            for (int i = 0; i < 30; i++) // whitecaps
            {
                int x = r.Next(128), y = r.Next(128);
                p.Rect(x, y, 3 + r.Next(5), 1, C(214, 238, 244));
            }
            return p.ToTexture(Ctx, repeat: true);
        }

        /// <summary>White tower plaster with faint horizontal courses.</summary>
        Texture2D Tower()
        {
            var p = new PixelPaint(40, 40).Fill(C(244, 246, 248));
            var r = new System.Random(3);
            p.Map((x, y, c) => y % 10 == 0 ? C(222, 226, 232) : r.NextDouble() < 0.06 ? C(232, 236, 240) : c);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Tuft(Color32 body, Color32 tip)
        {
            var p = new PixelPaint(16, 14);
            for (int i = 0; i < 6; i++) p.Line(2 + i * 2, 0, 1 + i * 2 + (i % 3), 6 + (i * 5) % 7, body);
            p.Rect(4, 9, 2, 2, tip);
            p.Rect(10, 11, 2, 2, tip);
            return p.ToTexture(Ctx);
        }

        Texture2D Cloud()
        {
            var p = new PixelPaint(96, 34);
            int[] xs = { 18, 34, 52, 70, 82 };
            float[] rs = { 9f, 14f, 17f, 12f, 8f };
            for (int i = 0; i < xs.Length; i++) p.Ellipse(xs[i], 10f + rs[i] * 0.35f, rs[i] * 1.2f, rs[i], C(255, 255, 255));
            p.Map((x, y, c) => y < 7 ? C(222, 236, 246) : c);
            return p.ToTexture(Ctx);
        }
    }
}
