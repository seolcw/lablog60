using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Client-side prediction on a bare hilltop under a radio mast, seen from low down (HD-2D stage).
    /// The rules live in PredictionNet; this file is the stage, the scripted player and the drawing.
    ///   before   no prediction: the screen shows only what the server last said (a round trip late)
    ///   after    prediction + reconciliation: the input shows at once and the server's replies agree
    ///   norecon  prediction without reconciliation: each change of input is undone by the server's old replies
    ///            for one round trip, and a steady walk loses its head start
    ///   shove    prediction + reconciliation, and the server pushes the runner once: the one visible correction
    /// Parameters: lag (one-way delay in ticks, default 6 = 100 ms), send (server sends every N ticks, default 3),
    /// show (2 everything, 1 keys only, 0 nothing), keys (1 draws the key caps just above the runner),
    /// zoom (1 moves in on the runner and hides the key caps and the two panels).
    /// The runner takes a short step right, one left, a long walk right and back, then zigzags.
    /// </summary>
    public sealed class PredictionScenario : Scenario
    {
        public override string Id => "prediction";
        public override string[] Variants => new[] { "before", "after", "norecon", "shove" };
        public override float DurationSeconds => 7.6f;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        const float StartX = -1.1f;
        const float ZFront = -14.5f, ZBack = 48f;
        const int ShoveTick = 155;
        const float ShoveDx = -0.8f;

        // Scripted keys: { first tick, last tick + 1, direction }. With the default lag and send interval each press
        // reaches the server on a tick it sends a state, so the round trip is exactly 2 x lag.
        static readonly int[,] Keys =
        {
            { 29, 41, 1 }, { 77, 89, -1 }, { 131, 182, 1 }, { 227, 278, -1 },
            { 317, 329, 1 }, { 335, 347, -1 }, { 353, 365, 1 }, { 371, 383, -1 },
        };

        PredictionNet net;
        bool configured, lowKeys, zoom;
        int show;

        Hd2dKit kit;
        Mascot hero;
        int ticks, dir, movedAgo = 99, correctedAgo = 99, shovedAgo = 999;
        int pressTick = -1, pressSeq, delayTicks = -1;
        bool waiting;

        struct Cloud { public Transform T; public Vector3 P; public float Speed; }
        readonly List<Cloud> clouds = new List<Cloud>();
        MeshRenderer beacon;

        void Configure()
        {
            if (configured) return;
            configured = true;
            int lag = Mathf.Max(1, Ctx.Params.GetInt("lag", 6));
            int send = Mathf.Max(1, Ctx.Params.GetInt("send", 3));
            show = Ctx.Params.GetInt("show", 2);
            lowKeys = Ctx.Params.GetInt("keys", 0) == 1;
            zoom = Ctx.Params.GetBool("zoom", false);
            net = new PredictionNet(StartX, lag, send, predict: Variant != "before", reconcile: Variant != "norecon");
        }

        protected override void Setup()
        {
            Configure();
            kit = new Hd2dKit(Ctx);

            // A low camera tilted up: the horizon sits below the runner's waist and the sky fills the frame.
            Ctx.Camera.transform.rotation = Quaternion.Euler(zoom ? 0f : -4f, 0f, 0f);
            Ctx.Camera.fieldOfView = zoom ? 24f : 40f;
            Ctx.Camera.transform.position = new Vector3(0f, 0.9f, -15f);
            Ctx.Background = new Color(0.55f, 0.78f, 0.95f);
            Ctx.Look.FocusDistance = 15.1f;
            Ctx.Look.FocusRange = 2.2f;
            Ctx.Look.FocusFalloff = 7f;
            Ctx.Look.BloomThreshold = 1.05f;
            Ctx.Look.BloomIntensity = 0.35f;
            Ctx.Look.FogColor = new Color(0.72f, 0.86f, 0.96f);
            Ctx.Look.FogStart = 16f;
            Ctx.Look.FogEnd = 80f;
            Ctx.Look.FogMax = 0.7f;
            Ctx.Look.Vignette = 0.45f;
            Ctx.Look.Saturation = 1.14f;
            Ctx.Look.Ambient = new Color(0.5f, 0.56f, 0.6f);

            BuildStage();
            hero = new Mascot(Ctx, "Hero", MascotLook.Hero(), 0, Hd2dKit.Dot);
            hero.UseInStage(kit.Lit(kit.White, sprite: true), 0f);
        }

        // ------------------------------------------------------------------ scripted player

        public override void BuildScript(ScriptedInput s)
        {
            for (int i = 0; i < Keys.GetLength(0); i++)
                s.Hold(Keys[i, 2] > 0 ? LabButton.Right : LabButton.Left, Keys[i, 0] / 60f, Keys[i, 1] / 60f);
        }

        // ------------------------------------------------------------------ rules

        public override void Tick(float dt)
        {
            var input = Ctx.Input;
            int newDir = (input.Held(LabButton.Right) ? 1 : 0) - (input.Held(LabButton.Left) ? 1 : 0);
            // A press is counted when a key goes down from neutral (not on a direct left-to-right switch),
            // and not while the previous press is still being timed.
            if (newDir != 0 && dir == 0 && !waiting)
            {
                pressTick = ticks;
                pressSeq = net.SentSeq + 1; // the number this tick's input is about to get
                waiting = true;
            }
            dir = newDir;

            if (Variant == "shove" && ticks == ShoveTick) { net.ShoveOnServer(ShoveDx); shovedAgo = 0; }
            else shovedAgo++;

            float before = net.ClientX;
            net.Advance(dir);

            bool moved = Mathf.Abs(net.ClientX - before) > 1e-5f;
            movedAgo = moved ? 0 : movedAgo + 1;
            correctedAgo = Mathf.Abs(net.Correction) > 1e-4f ? 0 : correctedAgo + 1;
            // Press -> screen: at once with prediction, otherwise when a server state that includes the press arrives.
            if (waiting && (net.Predict || net.AckedSeq >= pressSeq)) { delayTicks = ticks - pressTick; waiting = false; }
            ticks++;
        }

        // ------------------------------------------------------------------ stage

        void BuildStage()
        {
            kit.Sun(new Vector3(0.42f, -0.8f, 0.42f), new Color(1f, 0.97f, 0.88f), 1.0f); // afternoon sun from the upper left

            // A bare hilltop: grass right up to the camera, nothing but sky behind.
            kit.Box("Hill", new Vector3(-40f, -4f, ZFront), new Vector3(40f, 0f, ZBack), kit.Lit(Grass()));

            // Survey stakes one unit apart: a ruler for how far the runner is from the server's copy.
            var stake = kit.Lit(Stake());
            for (int x = -6; x <= 6; x++)
                kit.Box("Stake", new Vector3(x - 0.05f, 0f, 0.6f), new Vector3(x + 0.05f, 0.32f, 0.7f), stake);

            // The radio mast towers right behind the runner, with a blinking beacon in brand red.
            kit.Sprite("Mast", kit.Lit(Mast()), new Vector3(-2.7f, 0f, 2.4f), true, 1.8f);
            beacon = kit.Card("Beacon", kit.Glow(Radial(), new Color(2.2f, 0.35f, 0.4f, 1f)), 0.9f, 0.9f, new Vector3(-2.7f, 5.3f, 2.3f), false);

            // The relay cabinet the mast is wired to.
            kit.Sprite("Cabinet", kit.Lit(Cabinet()), new Vector3(2.9f, 0f, 1.8f), true, 1.4f);
            kit.Box("Cable", new Vector3(-2.7f, 0f, 2.0f), new Vector3(2.9f, 0.06f, 2.06f), kit.Lit(Steel()), false);

            // Wildflowers behind and in front of the runner, in the brand colours and white.
            var fr = new System.Random(11);
            Material[] flowers =
            {
                kit.Lit(Flower(C(255, 220, 100))), kit.Lit(Flower(C(220, 44, 52))), kit.Lit(Flower(C(246, 246, 250))),
            };
            for (int i = 0; i < 70; i++)
            {
                float x = Mathf.Lerp(-7f, 7f, (float)fr.NextDouble());
                float z = Mathf.Lerp(0.9f, 5f, (float)fr.NextDouble());
                kit.Sprite("Flower", flowers[fr.Next(3)], new Vector3(x, 0f, z), false, 1f);
            }
            for (int i = 0; i < 50; i++)
            {
                float x = Mathf.Lerp(-5f, 5f, (float)fr.NextDouble());
                float z = Mathf.Lerp(-8f, -0.8f, (float)fr.NextDouble());
                kit.Sprite("Flower", flowers[fr.Next(3)], new Vector3(x, 0f, z), false, 1f);
            }

            // Trees and bushes only far away, small on the horizon.
            var tree = kit.Lit(Tree());
            var bush = kit.Lit(Bush());
            var r = new System.Random(23);
            for (int i = 0; i < 18; i++)
            {
                float x = Mathf.Lerp(-22f, 22f, (float)r.NextDouble());
                float z = Mathf.Lerp(14f, 40f, (float)r.NextDouble());
                if (r.NextDouble() < 0.6)
                    kit.Sprite("Tree", tree, new Vector3(x, 0f, z), true, Mathf.Lerp(2.2f, 3.2f, (float)r.NextDouble()));
                else
                    kit.Sprite("Bush", bush, new Vector3(x, 0f, z), true, Mathf.Lerp(1.4f, 2.2f, (float)r.NextDouble()));
            }

            // Low hills on the horizon, sky, and drifting clouds that fill the upper frame.
            kit.Card("Hills", kit.Unlit(Hills(5), new Color(0.5f, 0.76f, 0.5f)), 170f, 8f, new Vector3(8f, -2f, 62f), false);
            kit.Card("Hills", kit.Unlit(Hills(17), new Color(0.62f, 0.83f, 0.68f)), 230f, 13f, new Vector3(-14f, -3f, 84f), false);
            kit.Card("Sky", kit.Unlit(Sky(), Color.white), 340f, 170f, new Vector3(0f, -50f, 98f), false);
            var cloud = kit.Unlit(CloudTex(), Color.white);
            var cr = new System.Random(41);
            for (int i = 0; i < 11; i++)
            {
                var p = new Vector3(Mathf.Lerp(-50f, 50f, (float)cr.NextDouble()), Mathf.Lerp(7f, 44f, (float)cr.NextDouble()), 90f + i * 0.5f);
                float w = Mathf.Lerp(16f, 30f, (float)cr.NextDouble());
                var card = kit.Card("Cloud", cloud, w, w * 0.38f, p, false);
                clouds.Add(new Cloud { T = card.transform, P = p, Speed = Mathf.Lerp(0.5f, 1.1f, (float)cr.NextDouble()) });
            }

            // Out-of-focus bushes close to the camera, at the edges of the frame.
            kit.Sprite("NearBush", bush, new Vector3(-3.3f, -0.2f, -7.5f), false, 1.5f);
            kit.Sprite("NearBush", bush, new Vector3(3.4f, -0.25f, -7.8f), false, 1.6f);
        }

        // ------------------------------------------------------------------ drawing

        public override void SyncVisuals()
        {
            hero.Apply(new MascotPose
            {
                X = net.ClientX,
                FeetY = 0.015f,
                Side = 1,
                Walking = movedAgo < 4,
                WalkPhase = net.ClientX * 3.9f,
                Punch = -1f,
                Frame = ticks,
            });

            float t = ticks * LabConst.Dt;
            foreach (var c in clouds)
            {
                float x = c.P.x + t * c.Speed;
                c.T.localPosition = new Vector3(-50f + (x + 50f) % 100f, c.P.y, c.P.z);
            }
            beacon.enabled = (ticks / 30) % 2 == 0;
        }

        static readonly Color Yellow = new Color32(255, 220, 100, 255); // brand yellow #ffdc64
        static readonly Color Red = new Color32(220, 44, 52, 255);      // brand red #dc2c34
        static readonly Color Ink = new Color(0.04f, 0.06f, 0.1f, 0.82f);
        static readonly Color Pale = new Color(0.9f, 0.93f, 0.96f);
        static readonly Color Dim = new Color(0.45f, 0.5f, 0.58f);

        Vector2 ToScreen(float x, float y)
        {
            Vector3 v = Ctx.Camera.WorldToViewportPoint(new Vector3(x, y, 0f));
            return new Vector2(v.x * LabConst.OutWidth, v.y * LabConst.OutHeight);
        }

        public override void DrawHud(DebugDraw d)
        {
            // Darken the bottom of the frame, where the captions go.
            for (int i = 0; i < 10; i++)
                d.Fill(new Rect(0f, i * 44f, LabConst.OutWidth, 44f), new Color(0.02f, 0.05f, 0.04f, 0.6f * (1f - i / 10f)));
            if (show <= 0) return;

            if (!zoom) DrawKeys(d); // zoomed in, the caps would sit on the runner's label
            if (show < 2) return;

            if (!zoom)
            {
                DrawDelay(d);
                DrawLane(d);
            }

            // The server's copy of the runner: yellow corner brackets at the true position.
            Vector2 lo = ToScreen(net.ServerX - 0.44f, 0f), hi = ToScreen(net.ServerX + 0.44f, 1.68f);
            Brackets(d, lo, hi, 34f, 7f, Yellow);
            Plate(d, "SERVER", (lo.x + hi.x) / 2f, lo.y - 52f, 5f, Yellow);

            // What the player's screen shows. Red brackets on the ticks a server message moved it.
            Vector2 clo = ToScreen(net.ClientX - 0.44f, 0f), chi = ToScreen(net.ClientX + 0.44f, 1.68f);
            bool corrected = correctedAgo < 8;
            if (corrected) Brackets(d, clo - new Vector2(10f, 10f), chi + new Vector2(10f, 10f), 34f, 7f, Red);
            Plate(d, corrected ? "CORRECTED" : "YOUR SCREEN", (clo.x + chi.x) / 2f, chi.y + 22f, 5f, corrected ? Red : Pale);
        }

        /// <summary>Two key caps that light up while held.</summary>
        void DrawKeys(DebugDraw d)
        {
            for (int k = 0; k < 2; k++)
            {
                bool held = k == 0 ? dir < 0 : dir > 0;
                float x = (lowKeys ? 824f : 70f) + k * 126f, y = lowKeys ? 968f : 1236f;
                d.Fill(new Rect(x - 6f, y - 6f, 122f, 112f), new Color(0.04f, 0.06f, 0.1f, 0.9f));
                d.Fill(new Rect(x, y, 110f, 100f), held ? Yellow : new Color(0.2f, 0.24f, 0.3f, 1f));
                var ink = held ? new Color(0.08f, 0.08f, 0.12f) : Dim;
                // Arrow: a triangle made of columns, pointing left (k = 0) or right (k = 1).
                for (int i = 0; i < 7; i++)
                {
                    float h = 8f + i * 8f;
                    float cx = k == 0 ? x + 28f + i * 8f : x + 82f - i * 8f - 8f;
                    d.Fill(new Rect(cx, y + 50f - h / 2f, 8f, h), ink);
                }
            }
        }

        /// <summary>How long the last key press took to change the picture.</summary>
        void DrawDelay(DebugDraw d)
        {
            const float x = 350f, y = 1230f;
            d.Fill(new Rect(x - 24f, y, 694f, 112f), Ink);
            HudFont.Draw(d, "ON SCREEN AFTER", x, y + 70f, 5f, Pale);
            if (delayTicks < 0) { HudFont.Draw(d, "-", x, y + 14f, 9f, Dim); return; }
            int ms = Mathf.RoundToInt(delayTicks * 1000f / LabConst.Fps);
            HudFont.Draw(d, ms + " MS", x, y + 14f, 9f, ms > 0 ? Red : Yellow);
            string frames = delayTicks == 1 ? "1 TICK" : delayTicks + " TICKS";
            HudFont.Draw(d, frames, x + 646f - HudFont.Width(frames, 5f), y + 14f, 5f, Dim);
        }

        /// <summary>The wire: inputs travel right to the server on the upper track, states come back on the lower.</summary>
        void DrawLane(DebugDraw d)
        {
            const float x0 = 46f, y0 = 996f, w = 988f, h = 190f;
            const float xa = 236f, xb = 800f, yUp = y0 + 130f, yDown = y0 + 56f;
            d.Fill(new Rect(x0, y0, w, h), Ink);

            HudFont.Draw(d, "YOU", x0 + 36f, y0 + 76f, 8f, Pale);
            bool pushed = shovedAgo < 40;
            string server = pushed ? "PUSH" : "SERVER";
            HudFont.Draw(d, server, x0 + w - 30f - HudFont.Width(server, 6f), y0 + 80f, 6f, pushed ? Red : Yellow);

            d.Fill(new Rect(xa, yUp - 2f, xb - xa, 4f), new Color(1f, 1f, 1f, 0.16f));
            d.Fill(new Rect(xa, yDown - 2f, xb - xa, 4f), new Color(1f, 1f, 1f, 0.16f));
            HudFont.Draw(d, "INPUT", (xa + xb) / 2f - HudFont.Width("INPUT", 4f) / 2f, yUp + 18f, 4f, Dim);
            HudFont.Draw(d, "STATE", (xa + xb) / 2f - HudFont.Width("STATE", 4f) / 2f, yDown - 38f, 4f, Dim);
            // Arrow heads: inputs go right, states go left.
            for (int i = 0; i < 4; i++)
            {
                d.Fill(new Rect(xb + 6f + i * 5f, yUp - 10f + i * 2.5f, 5f, 20f - i * 5f), Dim);
                d.Fill(new Rect(xa - 11f - i * 5f, yDown - 10f + i * 2.5f, 5f, 20f - i * 5f), Dim);
            }

            foreach (var (progress, moveDir) in net.InputsInFlight())
            {
                float x = Mathf.Lerp(xa, xb, progress), s = moveDir != 0 ? 20f : 8f;
                d.Fill(new Rect(x - s / 2f, yUp - s / 2f, s, s), moveDir != 0 ? Yellow : Dim);
            }
            foreach (float progress in net.StatesInFlight())
            {
                float x = Mathf.Lerp(xb, xa, progress);
                d.Fill(new Rect(x - 8f, yDown - 8f, 16f, 16f), Pale);
            }
        }

        /// <summary>Text centred on `cx` over a dark plate; `y` is the bottom of the letters.</summary>
        static void Plate(DebugDraw d, string text, float cx, float y, float px, Color color)
        {
            float w = HudFont.Width(text, px);
            d.Fill(new Rect(cx - w / 2f - 12f, y - 10f, w + 24f, px * 5f + 20f), Ink);
            HudFont.Draw(d, text, cx - w / 2f, y, px, color);
        }

        /// <summary>Four corner brackets of a box from `lo` to `hi`.</summary>
        static void Brackets(DebugDraw d, Vector2 lo, Vector2 hi, float len, float t, Color c)
        {
            for (int ix = 0; ix < 2; ix++)
                for (int iy = 0; iy < 2; iy++)
                {
                    float x = ix == 0 ? lo.x : hi.x - len, y = iy == 0 ? lo.y : hi.y - t;
                    d.Fill(new Rect(x, y, len, t), c);
                    float vx = ix == 0 ? lo.x : hi.x - t, vy = iy == 0 ? lo.y : hi.y - len;
                    d.Fill(new Rect(vx, vy, t, len), c);
                }
        }

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        Texture2D Grass()
        {
            var p = new PixelPaint(64, 64).Fill(C(112, 176, 84));
            var r = new System.Random(3);
            p.Map((x, y, c) =>
            {
                double n = r.NextDouble();
                return n < 0.08 ? C(92, 156, 76) : n < 0.14 ? C(138, 196, 96) : n < 0.155 ? C(168, 214, 110) : c;
            });
            return p.ToTexture(Ctx, repeat: true);
        }

        /// <summary>A lattice mast in red and white bands with two dishes.</summary>
        Texture2D Mast()
        {
            const int H = 150;
            var p = new PixelPaint(48, H + 10);
            Color32 Band(int y) => (y / 22) % 2 == 0 ? C(220, 44, 52) : C(240, 240, 240);
            int Left(int y) => Mathf.RoundToInt(Mathf.Lerp(5f, 21f, y / (float)H));
            int Right(int y) => Mathf.RoundToInt(Mathf.Lerp(42f, 26f, y / (float)H));
            for (int y = 0; y < H; y += 11)
            {
                int y1 = Mathf.Min(y + 11, H - 1);
                p.Line(Left(y), y, Right(y1), y1, PixelPaint.Shade(Band(y), 0.8f));
                p.Line(Right(y), y, Left(y1), y1, PixelPaint.Shade(Band(y), 0.8f));
                p.Line(Left(y), y, Right(y), y, PixelPaint.Shade(Band(y), 0.9f));
            }
            for (int y = 0; y < H; y++)
            {
                p.Rect(Left(y), y, 2, 1, Band(y));
                p.Rect(Right(y) - 1, y, 2, 1, Band(y));
            }
            p.Rect(23, H, 2, 10, C(210, 214, 222));              // top antenna
            p.Ellipse(13f, 104f, 6f, 6f, C(226, 230, 236));       // dishes
            p.Ellipse(12f, 104f, 3f, 3f, C(170, 180, 196));
            p.Ellipse(35f, 82f, 5f, 5f, C(226, 230, 236));
            p.Ellipse(36f, 82f, 2.5f, 2.5f, C(170, 180, 196));
            p.Outline(C(60, 34, 48));
            return p.ToTexture(Ctx);
        }

        /// <summary>A white stake with a yellow cap.</summary>
        Texture2D Stake()
        {
            var p = new PixelPaint(8, 16).Fill(C(240, 240, 236));
            p.Rect(0, 12, 8, 4, C(255, 220, 100));
            p.Rect(0, 0, 1, 16, C(206, 208, 212));
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Steel()
        {
            var p = new PixelPaint(8, 8).Fill(C(70, 78, 96));
            p.Rect(0, 7, 8, 1, C(104, 114, 134));
            return p.ToTexture(Ctx, repeat: true);
        }

        /// <summary>A grey equipment cabinet with vents, status lights and a small dish on top.</summary>
        Texture2D Cabinet()
        {
            var p = new PixelPaint(44, 62);
            p.Rect(6, 0, 32, 44, C(150, 160, 178));
            p.Rect(6, 0, 3, 44, C(120, 130, 150));
            p.Rect(6, 42, 32, 2, C(188, 196, 210));
            for (int y = 6; y < 20; y += 3) p.Rect(12, y, 20, 1, C(96, 106, 126));   // vents
            p.Rect(12, 26, 20, 12, C(56, 64, 84));                                   // panel
            p.Rect(14, 33, 3, 3, C(255, 220, 100));                                  // status lights
            p.Rect(19, 33, 3, 3, C(255, 220, 100));
            p.Rect(24, 33, 3, 3, C(220, 44, 52));
            p.Rect(14, 28, 16, 2, C(120, 200, 150));
            p.Rect(21, 44, 2, 8, C(180, 186, 196));                                  // dish on a pole
            p.Ellipse(22f, 55f, 8f, 6f, C(226, 230, 236));
            p.Ellipse(23f, 55f, 4f, 3f, C(170, 180, 196));
            p.Outline(C(44, 48, 66));
            return p.ToTexture(Ctx);
        }

        Texture2D Flower(Color32 petal)
        {
            var p = new PixelPaint(7, 12);
            p.Rect(3, 0, 1, 8, C(70, 140, 70));
            p.Rect(2, 3, 1, 1, C(90, 160, 80));
            p.Rect(2, 8, 3, 3, petal);
            p.Rect(1, 9, 5, 1, petal);
            p.Rect(3, 9, 1, 1, C(246, 200, 80));
            return p.ToTexture(Ctx);
        }

        Texture2D Tree()
        {
            var p = new PixelPaint(64, 84);
            p.Rect(29, 0, 6, 30, C(110, 80, 64));
            p.Rect(31, 0, 2, 30, C(134, 100, 78));
            p.Ellipse(32f, 52f, 28f, 26f, C(64, 138, 78));
            p.Ellipse(24f, 60f, 16f, 14f, C(96, 170, 88));
            p.Ellipse(40f, 44f, 14f, 10f, C(52, 120, 76));
            p.Ellipse(20f, 64f, 7f, 5f, C(140, 200, 104));
            var r = new System.Random(19);
            p.Map((x, y, c) => y > 28 && r.NextDouble() < 0.06 ? PixelPaint.Shade(c, 1.14f) : c);
            p.Outline(C(30, 66, 60));
            return p.ToTexture(Ctx);
        }

        Texture2D Bush()
        {
            var p = new PixelPaint(56, 30);
            p.Ellipse(16f, 11f, 15f, 11f, C(70, 146, 80));
            p.Ellipse(36f, 13f, 18f, 13f, C(82, 158, 84));
            p.Ellipse(30f, 18f, 10f, 7f, C(120, 188, 96));
            p.Ellipse(14f, 14f, 6f, 4f, C(112, 180, 94));
            p.Outline(C(34, 76, 62));
            return p.ToTexture(Ctx);
        }

        /// <summary>Soft rolling ridge; near-white so the material tint sets the layer's colour.</summary>
        Texture2D Hills(int seed)
        {
            var p = new PixelPaint(256, 64);
            for (int x = 0; x < 256; x++)
            {
                float h = 34f + 12f * Mathf.Sin(x * 0.031f + seed) + 7f * Mathf.Sin(x * 0.083f + seed * 2.3f) + 3f * Mathf.Sin(x * 0.21f + seed);
                for (int y = 0; y < (int)h; y++)
                    p.Set(x, y, y > h - 4f ? C(255, 255, 255) : (x * 3 + y * 5) % 13 == 0 ? C(226, 232, 226) : C(240, 244, 240));
            }
            return p.ToTexture(Ctx);
        }

        Texture2D Sky()
        {
            var p = new PixelPaint(2, 64);
            for (int y = 0; y < 64; y++)
            {
                var c = Color.Lerp(new Color(0.8f, 0.92f, 0.98f), new Color(0.36f, 0.64f, 0.93f), Mathf.Pow(y / 63f, 0.8f));
                p.Set(0, y, c);
                p.Set(1, y, c);
            }
            return p.ToTexture(Ctx, smooth: true);
        }

        Texture2D CloudTex()
        {
            var p = new PixelPaint(64, 24);
            p.Ellipse(18f, 9f, 14f, 8f, C(255, 255, 255));
            p.Ellipse(34f, 12f, 16f, 11f, C(255, 255, 255));
            p.Ellipse(50f, 8f, 12f, 7f, C(255, 255, 255));
            p.Rect(8, 2, 50, 6, C(255, 255, 255));
            p.Map((x, y, c) => y < 6 ? C(226, 236, 248) : c);
            return p.ToTexture(Ctx);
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
