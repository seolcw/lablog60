using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Camera window (dead zone) on a snowy forest trail (HD-2D stage).
    /// The rules live in CameraWindow and Stroller; this file is the stage, the scripted player and the drawing.
    ///   before  position lock: the camera copies every step and every hop
    ///   after   camera window: the camera moves only when the runner pushes an edge of the box
    ///   tiny    a 0.7 x 0.7 window: almost a locked camera again
    ///   huge    a 5.2 x 2.3 window: the camera rarely moves, but the runner ends up at the screen's edge
    /// Parameters: w, h (window size in world units, default 2.2 x 2.3), hud (0 hides the window, trail and counter),
    /// counter (0 hides only the counter).
    /// The runner fidgets left and right, hops three times, runs right, climbs two steps, then takes one step back.
    /// </summary>
    public sealed class CameraWindowScenario : Scenario
    {
        public override string Id => "camerawindow";
        public override string[] Variants => new[] { "before", "after", "tiny", "huge" };
        public override float DurationSeconds => 9.5f;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        const float StartX = 0f, StopX = 9.6f;
        const float AimHeight = 0.55f;  // the camera follows the middle of the jacket
        const float ZFront = -1.3f, ZBack = 45f;
        const int RunTick = 294;
        static readonly int[] FidgetTicks = { 36, 66, 96, 126 }; // right, left, right, left; 18 ticks each
        static readonly int[] HopTicks = { 168, 207, 246 };

        static readonly Stroller.Step[] Ground =
        {
            new Stroller.Step(-100f, 0f),
            new Stroller.Step(5.5f, 0.7f),
            new Stroller.Step(7.5f, 1.4f),
        };

        Stroller walker;
        CameraWindow cam;
        bool windowed, configured, showHud, showCounter;
        float halfW, halfH;

        Hd2dKit kit;
        Mascot hero;
        int ticks, landedAgo = 99;
        int pushXAgo = 99, pushYAgo = 99, pushXDir, pushYDir;

        const int TrailLength = 150;
        readonly List<Vector2> trail = new List<Vector2>();

        struct Flake { public Transform T; public Vector3 P; public float Fall, Sway, Phase; }
        readonly List<Flake> flakes = new List<Flake>();

        void Configure()
        {
            if (configured) return;
            configured = true;
            windowed = Variant != "before";
            showHud = Ctx.Params.GetBool("hud", true);
            showCounter = Ctx.Params.GetBool("counter", true);
            float w = Variant == "tiny" ? 0.7f : Variant == "huge" ? 5.2f : 2.2f;
            float h = Variant == "tiny" ? 0.7f : 2.3f;
            halfW = windowed ? Ctx.Params.GetFloat("w", w) / 2f : 0f;
            halfH = windowed ? Ctx.Params.GetFloat("h", h) / 2f : 0f;
        }

        protected override void Setup()
        {
            Configure();
            walker = new Stroller(Ground, StartX);
            cam = new CameraWindow(walker.X, walker.Y + AimHeight, halfW, halfH);
            kit = new Hd2dKit(Ctx);

            Ctx.Camera.transform.rotation = Quaternion.Euler(6f, 0f, 0f);
            Ctx.Camera.fieldOfView = 40f;
            PlaceCamera();
            Ctx.Background = new Color(0.8f, 0.86f, 0.93f);
            Ctx.Look.FocusDistance = 15.1f;
            Ctx.Look.FocusRange = 1.8f;
            Ctx.Look.FocusFalloff = 6f;
            Ctx.Look.BloomThreshold = 1.02f;
            Ctx.Look.BloomIntensity = 0.4f;
            Ctx.Look.FogColor = new Color(0.82f, 0.88f, 0.94f);
            Ctx.Look.FogStart = 13f;
            Ctx.Look.FogEnd = 64f;
            Ctx.Look.FogMax = 0.88f;
            Ctx.Look.Vignette = 0.6f;
            Ctx.Look.Saturation = 1.08f;
            Ctx.Look.Ambient = new Color(0.44f, 0.5f, 0.62f);

            BuildStage();
            hero = new Mascot(Ctx, "Hero", MascotLook.Hero(), 0, Hd2dKit.Dot);
            hero.UseInStage(kit.Lit(kit.White, sprite: true), 0f);
        }

        /// <summary>The camera looks 1.95 units above its follow point, so the runner stands in the lower half of the frame.</summary>
        void PlaceCamera() => Ctx.Camera.transform.position = new Vector3(cam.X, cam.Y + 3.53f, -15f);

        // ------------------------------------------------------------------ scripted player

        static bool FidgetLeft(int f) => In(f, FidgetTicks[1]) || In(f, FidgetTicks[3]);
        static bool FidgetRight(int f) => In(f, FidgetTicks[0]) || In(f, FidgetTicks[2]);
        static bool In(int f, int from) => f >= from && f < from + 18;

        /// <summary>
        /// The jumps over the two steps are placed by dry-running the walker:
        /// press when it is on the ground and within 0.6 units of the next wall.
        /// </summary>
        public override void BuildScript(ScriptedInput s)
        {
            var w = new Stroller(Ground, StartX);
            var jumps = new List<int>(HopTicks);
            int stop = 0;
            for (int f = 0; f < 900; f++)
            {
                bool run = f >= RunTick;
                bool jump = System.Array.IndexOf(HopTicks, f) >= 0;
                if (run && w.Grounded)
                    foreach (var step in Ground)
                    {
                        float gap = step.X0 - Stroller.HalfBody - w.X;
                        if (step.Top > w.Y + 0.01f && gap > 0f && gap < 0.6f) { jump = true; jumps.Add(f); }
                    }
                w.Advance(!run && FidgetLeft(f), run || FidgetRight(f), jump, LabConst.Dt);
                if (w.X >= StopX) { stop = f; break; }
            }

            foreach (int from in FidgetTicks)
                s.Hold(from == FidgetTicks[1] || from == FidgetTicks[3] ? LabButton.Left : LabButton.Right, from / 60f, (from + 18) / 60f);
            foreach (int j in jumps) s.Tap(LabButton.Jump, j / 60f, 2);
            s.Hold(LabButton.Right, RunTick / 60f, (stop + 1) / 60f);
            s.Hold(LabButton.Left, (stop + 30) / 60f, (stop + 48) / 60f);
        }

        // ------------------------------------------------------------------ rules

        public override void Tick(float dt)
        {
            var input = Ctx.Input;
            walker.Advance(input.Held(LabButton.Left), input.Held(LabButton.Right), input.Pressed(LabButton.Jump), dt);
            cam.Follow(walker.X, walker.Y + AimHeight);
            ticks++;

            landedAgo = walker.Landed ? 0 : landedAgo + 1;
            if (cam.PushX != 0) { pushXAgo = 0; pushXDir = cam.PushX; } else pushXAgo++;
            if (cam.PushY != 0) { pushYAgo = 0; pushYDir = cam.PushY; } else pushYAgo++;

            trail.Add(new Vector2(cam.X, cam.Y));
            if (trail.Count > TrailLength) trail.RemoveAt(0);
        }

        // ------------------------------------------------------------------ stage

        static float HeightAt(float x)
        {
            float top = 0f;
            foreach (var s in Ground) if (x >= s.X0) top = s.Top;
            return top;
        }

        void BuildStage()
        {
            kit.Sun(new Vector3(-0.38f, -0.74f, 0.5f), new Color(1f, 0.98f, 0.95f), 0.85f); // pale winter sun from the upper right

            var snow = kit.Lit(Snow());
            var stone = kit.Lit(Stone());
            var wood = kit.Lit(Wood());

            // Ground in three levels: stone underneath, a cap of snow on top.
            float[] x0 = { -40f, 5.5f, 7.5f }, x1 = { 5.5f, 7.5f, 40f };
            for (int i = 0; i < 3; i++)
            {
                float top = Ground[i].Top;
                kit.Box("Ground", new Vector3(x0[i], -10f, ZFront), new Vector3(x1[i], top - 0.12f, ZBack), stone);
                kit.Box("SnowCap", new Vector3(x0[i] - 0.05f, top - 0.12f, ZFront - 0.05f), new Vector3(x1[i], top, ZBack), snow);
            }

            // Fence behind the trail, up to the first step.
            for (float x = -12f; x < 5.2f; x += 1.3f)
                kit.Box("Post", new Vector3(x, 0f, 1.42f), new Vector3(x + 0.1f, 0.62f, 1.52f), wood);
            kit.Box("Rail", new Vector3(-12f, 0.4f, 1.45f), new Vector3(5.1f, 0.48f, 1.5f), wood);
            kit.Box("Rail2", new Vector3(-12f, 0.18f, 1.45f), new Vector3(5.1f, 0.25f, 1.5f), wood);

            // Lamp post with a warm light, a snowman, and the goal flag in brand red.
            kit.Box("LampPole", new Vector3(3.3f, 0f, 1.1f), new Vector3(3.4f, 2.3f, 1.2f), wood);
            kit.Card("Lamp", kit.Glow(Radial(), new Color(1.6f, 1.3f, 0.6f, 1f)), 0.7f, 0.7f, new Vector3(3.35f, 2.05f, 1.05f), false);
            kit.Point("LampLight", new Vector3(3.35f, 2.3f, 0.6f), new Color(1f, 0.86f, 0.5f), 1.1f, 5f);
            kit.Card("Snowman", kit.Lit(Snowman()), 1.0f, 1.4f, new Vector3(-1.7f, 0f, 1.0f));
            kit.Box("FlagPole", new Vector3(10.6f, 1.4f, 0.9f), new Vector3(10.68f, 3.9f, 0.98f), wood);
            kit.Card("Flag", kit.Lit(Flag()), 0.84f, 0.56f, new Vector3(11.1f, 3.26f, 0.94f));

            // Cabins.
            var cabin = kit.Lit(Cabin());
            kit.Card("Cabin", cabin, 4.6f, 3.6f, new Vector3(-3.4f, 0f, 6.5f));
            kit.Card("Cabin", cabin, 4.6f, 3.6f, new Vector3(13.2f, 1.4f, 8f));
            var window = kit.Glow(kit.White, new Color(1.5f, 1.2f, 0.5f));
            kit.Card("Window", window, 0.5f, 0.56f, new Vector3(-4.18f, 0.94f, 6.45f), false);
            kit.Card("Window", window, 0.5f, 0.56f, new Vector3(12.42f, 2.34f, 7.95f), false);

            // Snowy pines, thinning out into the haze.
            var pine = kit.Lit(Pine());
            var r = new System.Random(31);
            for (int i = 0; i < 34; i++)
            {
                float x = Mathf.Lerp(-16f, 24f, (float)r.NextDouble());
                float z = Mathf.Lerp(2.6f, 30f, Mathf.Pow((float)r.NextDouble(), 1.6f));
                if (Mathf.Abs(x + 3.4f) < 2.8f && z < 7.5f) continue;   // keep the cabins clear
                if (Mathf.Abs(x - 13.2f) < 2.8f && z < 9f) continue;
                kit.Sprite("Pine", pine, new Vector3(x, HeightAt(x), z), true, Mathf.Lerp(2.2f, 3.6f, (float)r.NextDouble()));
            }

            // Mountains and sky.
            kit.Card("Peaks", kit.Unlit(Peaks(7), new Color(0.74f, 0.82f, 0.92f)), 150f, 30f, new Vector3(6f, -3f, 62f), false);
            kit.Card("Peaks", kit.Unlit(Peaks(19), new Color(0.84f, 0.9f, 0.96f)), 210f, 44f, new Vector3(-10f, -4f, 84f), false);
            kit.Card("Sky", kit.Unlit(Sky(), Color.white), 320f, 150f, new Vector3(0f, -50f, 96f), false);

            // Out-of-focus pines close to the camera, away from the path of the run.
            kit.Sprite("NearPine", pine, new Vector3(-4.7f, -0.5f, -4.8f), false, 3.4f);
            kit.Sprite("NearPine", pine, new Vector3(15.5f, 0.2f, -5f), false, 3.6f);

            // Falling snow. Flakes live in the world, so a restless camera shows.
            var flakeMat = kit.Unlit(kit.White, new Color(1f, 1f, 1f, 1f));
            var fr = new System.Random(77);
            for (int i = 0; i < 90; i++)
            {
                float size = Mathf.Lerp(0.035f, 0.075f, (float)fr.NextDouble());
                var p = new Vector3((float)fr.NextDouble() * 12f, (float)fr.NextDouble() * 12f, Mathf.Lerp(-4f, 7f, (float)fr.NextDouble()));
                var card = kit.Card("Flake", flakeMat, size, size, p, false);
                flakes.Add(new Flake
                {
                    T = card.transform, P = p,
                    Fall = Mathf.Lerp(0.7f, 1.3f, (float)fr.NextDouble()),
                    Sway = Mathf.Lerp(0.1f, 0.3f, (float)fr.NextDouble()),
                    Phase = (float)fr.NextDouble() * 6.28f,
                });
            }
        }

        // ------------------------------------------------------------------ drawing

        static float Wrap(float v, float size) => v - Mathf.Floor(v / size) * size;

        public override void SyncVisuals()
        {
            PlaceCamera();

            hero.Apply(new MascotPose
            {
                X = walker.X,
                FeetY = walker.Y,
                Side = walker.Facing,
                Walking = walker.Walking,
                WalkPhase = walker.X * 3.9f,
                Air = !walker.Grounded,
                Vy = walker.Vy,
                Punch = -1f,
                Crouch = walker.Grounded && landedAgo < 6 ? 1f - landedAgo / 6f : 0f,
                Frame = ticks,
            });

            // Flakes wrap inside a 12 x 12 box that travels with the camera, so there is always snow in view
            // while each flake stays put in the world.
            float t = ticks * LabConst.Dt;
            foreach (var f in flakes)
            {
                float x = f.P.x + Mathf.Sin(t * 0.9f + f.Phase) * f.Sway;
                float y = f.P.y - t * f.Fall;
                x = cam.X - 6f + Wrap(x - (cam.X - 6f), 12f);
                y = cam.Y - 4f + Wrap(y - (cam.Y - 4f), 12f);
                f.T.localPosition = new Vector3(x, y, f.P.z);
            }
        }

        static readonly Color Yellow = new Color32(255, 220, 100, 255); // brand yellow #ffdc64
        static readonly Color Red = new Color32(220, 44, 52, 255);      // brand red #dc2c34
        static readonly Color Ink = new Color(0.04f, 0.06f, 0.1f, 0.8f);

        Vector2 ToScreen(float x, float y)
        {
            Vector3 v = Ctx.Camera.WorldToViewportPoint(new Vector3(x, y, 0f));
            return new Vector2(v.x * LabConst.OutWidth, v.y * LabConst.OutHeight);
        }

        public override void DrawHud(DebugDraw d)
        {
            PlaceCamera();

            // Darken the bottom of the frame, where the captions go.
            for (int i = 0; i < 10; i++)
                d.Fill(new Rect(0f, i * 44f, LabConst.OutWidth, 44f), new Color(0.02f, 0.04f, 0.07f, 0.62f * (1f - i / 10f)));
            if (!showHud) return;

            // Where the camera has been looking: one dot per tick, oldest faintest.
            for (int i = 0; i < trail.Count; i++)
            {
                float k = (i + 1f) / trail.Count;
                Vector2 p = ToScreen(trail[i].x, trail[i].y);
                var c = windowed ? Yellow : Red;
                c.a = 0.15f + 0.75f * k;
                d.Fill(new Rect(p.x - 4f, p.y - 4f, 8f, 8f), c);
            }

            // The window: a yellow box around the middle of the view. The edge being pushed turns red.
            Vector2 mid = ToScreen(cam.X, cam.Y);
            if (windowed)
            {
                Vector2 lo = ToScreen(cam.X - halfW, cam.Y - halfH), hi = ToScreen(cam.X + halfW, cam.Y + halfH);
                float w = hi.x - lo.x, h = hi.y - lo.y;
                d.Fill(new Rect(lo.x, lo.y, w, h), new Color(1f, 0.86f, 0.39f, 0.07f));
                Edge(d, new Rect(lo.x, lo.y, 6f, h), pushXAgo < 6 && pushXDir < 0, true);
                Edge(d, new Rect(hi.x - 6f, lo.y, 6f, h), pushXAgo < 6 && pushXDir > 0, true);
                Edge(d, new Rect(lo.x, lo.y, w, 6f), pushYAgo < 6 && pushYDir < 0, false);
                Edge(d, new Rect(lo.x, hi.y - 6f, w, 6f), pushYAgo < 6 && pushYDir > 0, false);
            }

            // Camera centre mark.
            var mark = windowed ? Yellow : Red;
            d.Fill(new Rect(mid.x - 18f, mid.y - 3f, 36f, 6f), mark);
            d.Fill(new Rect(mid.x - 3f, mid.y - 18f, 6f, 36f), mark);

            // The point the camera follows, on the runner's jacket: a hollow white square.
            Vector2 aim = ToScreen(walker.X, walker.Y + AimHeight);
            Frame(d, aim, 17f, 9f, new Color(0.06f, 0.07f, 0.12f));
            Frame(d, aim, 15f, 5f, Color.white);

            if (!showCounter) return;
            // Counter: how far the camera has moved so far, in output pixels.
            float pixelsPerUnit = ToScreen(cam.X + 1f, cam.Y).x - mid.x;
            string label = "CAMERA MOVED", value = Mathf.RoundToInt(cam.Travel * pixelsPerUnit) + " PX";
            const float px = 7f;
            float wl = HudFont.Width(label, px), wv = HudFont.Width("00000 PX", px);
            float x0 = (LabConst.OutWidth - (wl + 36f + wv)) / 2f, y0 = 1352f;
            d.Fill(new Rect(x0 - 24f, y0 - 20f, wl + 36f + wv + 48f, px * 5f + 40f), Ink);
            HudFont.Draw(d, label, x0, y0, px, new Color(0.9f, 0.93f, 0.96f));
            HudFont.Draw(d, value, x0 + wl + 36f + wv - HudFont.Width(value, px), y0, px, windowed ? Yellow : Red);
        }

        /// <summary>A hollow square centred on `c`: `half` to its outer edge, `t` thick.</summary>
        static void Frame(DebugDraw d, Vector2 c, float half, float t, Color color)
        {
            d.Fill(new Rect(c.x - half, c.y - half, half * 2f, t), color);
            d.Fill(new Rect(c.x - half, c.y + half - t, half * 2f, t), color);
            d.Fill(new Rect(c.x - half, c.y - half, t, half * 2f), color);
            d.Fill(new Rect(c.x + half - t, c.y - half, t, half * 2f), color);
        }

        static void Edge(DebugDraw d, Rect r, bool pushed, bool vertical)
        {
            if (pushed)
            {
                if (vertical) { r.x -= 4f; r.width += 8f; } else { r.y -= 4f; r.height += 8f; }
            }
            d.Fill(r, pushed ? Red : Yellow);
        }

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        Texture2D Snow()
        {
            var p = new PixelPaint(64, 64).Fill(C(214, 224, 238));
            var r = new System.Random(3);
            p.Map((x, y, c) =>
            {
                double n = r.NextDouble();
                return n < 0.06 ? C(190, 204, 226) : n < 0.1 ? C(232, 238, 246) : c;
            });
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Stone()
        {
            var p = new PixelPaint(64, 64);
            var r = new System.Random(9);
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < 2; col++)
                {
                    int bx = col * 32 + (row % 2) * 16, by = row * 16;
                    var slab = PixelPaint.Shade(C(108, 116, 132), 0.88f + (float)r.NextDouble() * 0.22f);
                    for (int y = 0; y < 16; y++)
                        for (int x = 0; x < 32; x++)
                        {
                            Color32 c = slab;
                            if (x == 0 || y == 0) c = C(62, 68, 84);
                            else if (y == 15) c = PixelPaint.Shade(slab, 1.12f);
                            else if (r.NextDouble() < 0.07) c = PixelPaint.Shade(slab, 0.9f);
                            p.SetWrap(bx + x, by + y, c);
                        }
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Wood()
        {
            var p = new PixelPaint(16, 16).Fill(C(104, 76, 62));
            var r = new System.Random(5);
            p.Map((x, y, c) => x % 4 == 0 ? PixelPaint.Shade(c, 0.8f) : r.NextDouble() < 0.12 ? PixelPaint.Shade(c, 0.9f) : c);
            return p.ToTexture(Ctx, repeat: true);
        }

        /// <summary>A pine with snow lying on every tier.</summary>
        Texture2D Pine()
        {
            var p = new PixelPaint(64, 88);
            p.Rect(30, 0, 4, 26, C(70, 52, 50));
            for (int tier = 0; tier < 5; tier++)
            {
                float y = 20f + tier * 13f, w = 28f - tier * 5f;
                p.Ellipse(32f, y, w, 8f, C(38, 78, 82));
                p.Ellipse(30f, y + 1f, w - 5f, 5f, C(58, 106, 100));
                p.Ellipse(32f, y + 5f, w - 4f, 3.4f, C(226, 234, 244));
                p.Ellipse(30f, y + 6f, w - 9f, 2f, C(246, 250, 252));
            }
            p.Outline(C(24, 44, 56));
            return p.ToTexture(Ctx);
        }

        Texture2D Cabin()
        {
            var p = new PixelPaint(92, 72);
            for (int y = 0; y < 40; y++) // log walls
                for (int x = 8; x < 84; x++)
                    p.Set(x, y, y % 6 == 0 ? C(74, 52, 46) : (x * 7 + y / 6 * 13) % 17 == 0 ? C(112, 80, 62) : C(128, 92, 68));
            p.Rect(40, 0, 14, 24, C(84, 58, 50));   // door
            p.Rect(50, 11, 2, 2, C(255, 220, 100));
            p.Rect(18, 14, 14, 14, C(60, 44, 44));  // window frame (the glow card sits in front)
            p.Rect(62, 14, 14, 14, C(60, 44, 44));
            p.Rect(64, 16, 10, 10, C(150, 176, 204));
            for (int y = 40; y < 72; y++)           // snow-covered roof
            {
                int half = Mathf.RoundToInt(Mathf.Lerp(46f, 4f, (y - 40) / 31f));
                for (int x = 46 - half; x < 46 + half; x++)
                    p.Set(x, y, x - (46 - half) < 3 || y == 40 ? C(196, 208, 228) : C(232, 238, 246));
            }
            p.Rect(64, 58, 9, 14, C(96, 86, 90));   // chimney
            p.Rect(63, 70, 11, 2, C(236, 242, 248));
            p.Outline(C(40, 34, 46));
            return p.ToTexture(Ctx);
        }

        Texture2D Snowman()
        {
            var p = new PixelPaint(40, 56);
            p.Ellipse(20f, 13f, 14f, 13f, C(232, 238, 246));
            p.Ellipse(20f, 32f, 10f, 9.5f, C(238, 242, 248));
            p.Ellipse(20f, 46f, 7f, 6.5f, C(244, 247, 250));
            p.Ellipse(16f, 9f, 8f, 6f, C(206, 218, 236));   // shade on the lower left
            p.Rect(17, 47, 2, 2, C(30, 32, 44));            // eyes
            p.Rect(22, 47, 2, 2, C(30, 32, 44));
            p.Rect(20, 44, 5, 2, C(220, 44, 52));           // nose in brand red
            p.Rect(13, 39, 14, 3, C(220, 44, 52));          // scarf
            p.Rect(24, 33, 3, 7, C(196, 36, 46));
            p.Rect(19, 31, 2, 2, C(30, 32, 44));            // buttons
            p.Rect(19, 25, 2, 2, C(30, 32, 44));
            p.Line(6, 36, 11, 33, C(86, 62, 54), 2);        // stick arms
            p.Line(29, 33, 35, 38, C(86, 62, 54), 2);
            p.Outline(C(70, 84, 112));
            return p.ToTexture(Ctx);
        }

        Texture2D Flag()
        {
            var p = new PixelPaint(42, 28);
            for (int x = 0; x < 42; x++)
            {
                int wave = Mathf.RoundToInt(Mathf.Sin(x * 0.3f) * 1.6f);
                int tail = x > 30 ? (x - 30) / 2 : 0;
                for (int y = 2 + tail; y < 26 - tail; y++)
                    p.Set(x, y + wave, (x / 7) % 2 == 0 ? C(220, 44, 52) : C(196, 36, 46));
            }
            p.Rect(4, 12, 20, 4, C(255, 220, 100));
            p.Outline(C(96, 20, 32));
            return p.ToTexture(Ctx);
        }

        /// <summary>A jagged ridge with snow fields; near-white so the material tint sets the layer's colour.</summary>
        Texture2D Peaks(int seed)
        {
            var p = new PixelPaint(256, 64);
            var r = new System.Random(seed);
            float h = 30f;
            float slope = 1f;
            for (int x = 0; x < 256; x++)
            {
                if (r.NextDouble() < 0.07) slope = (float)r.NextDouble() * 3.2f - 1.6f;
                h = Mathf.Clamp(h + slope, 14f, 62f);
                if (h >= 61f || h <= 15f) slope = -slope;
                for (int y = 0; y < (int)h; y++)
                {
                    bool cap = y > h - 9f - (x % 5);
                    p.Set(x, y, cap ? C(252, 253, 255) : (x + y * 3) % 11 == 0 ? C(196, 206, 222) : C(214, 222, 236));
                }
            }
            return p.ToTexture(Ctx);
        }

        Texture2D Sky()
        {
            var p = new PixelPaint(2, 64);
            for (int y = 0; y < 64; y++)
            {
                var c = Color.Lerp(new Color(0.9f, 0.93f, 0.97f), new Color(0.6f, 0.72f, 0.88f), Mathf.Pow(y / 63f, 0.9f));
                p.Set(0, y, c);
                p.Set(1, y, c);
            }
            return p.ToTexture(Ctx, smooth: true);
        }

        Texture2D Radial()
        {
            var p = new PixelPaint(32, 32);
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float k = Mathf.Clamp01(1f - new Vector2(x - 15.5f, y - 15.5f).magnitude / 15.5f);
                    p.Set(x, y, new Color(1f, 1f, 1f, k * k));
                }
            return p.ToTexture(Ctx, smooth: true);
        }
    }
}
