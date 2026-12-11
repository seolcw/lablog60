using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Coyote time and jump buffering on a broken stone bridge above the morning mist (HD-2D stage).
    /// The rules live in JumpForgiveness; this file is the stage, the scripted player and the drawing.
    ///   before / after          both presses are slightly off (late at the ledge, early before landing)
    ///   coyote_off / coyote_on  only the first press is late
    ///   buffer_off / buffer_on  only the second press is early
    /// Parameters: coyote, buffer (window sizes in frames, default 6), late, early (how far off the presses are, default 4).
    /// </summary>
    public sealed class CoyoteScenario : Scenario
    {
        public override string Id => "coyote";
        public override string[] Variants => new[] { "before", "after", "coyote_off", "coyote_on", "buffer_off", "buffer_on" };
        public override float DurationSeconds => 4.5f;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        const float StartX = -3.6f;
        const float GoalX = 4.2f;
        const int RunStartTick = 30;
        const float DeckBack = 0.9f, DeckFront = -0.8f;

        static readonly JumpForgiveness.Platform[] Bridge =
        {
            new JumpForgiveness.Platform(-9f, -1f),
            new JumpForgiveness.Platform(0.5f, 1.7f),
            new JumpForgiveness.Platform(2.3f, 10f),
        };

        // Input timeline on the HUD: one cell per tick, newest on the right.
        const int StripCells = 60;
        enum Feet : byte { Empty, Ground, Air, Coyote, Jump }
        enum Button : byte { Empty, Idle, Press, Buffered }
        readonly Feet[] feetStrip = new Feet[StripCells];
        readonly Button[] buttonStrip = new Button[StripCells];

        JumpForgiveness sim;
        int coyoteFrames, bufferFrames, lateFrames, earlyFrames;
        bool lateFirst, earlySecond, configured;

        Hd2dKit kit;
        Mascot hero;
        float camX;
        int landedAgo = 99, droppedAgo = 99, assistAgo = 99, simTicks;
        Vector3 assistAt;
        bool goalReached;

        readonly List<Material> ghostMats = new List<Material>();
        Transform pip, cross, ring;
        Material ringMat;
        struct Mist { public Transform T; public Vector3 P; public float Phase, Drift; }
        readonly List<Mist> mists = new List<Mist>();
        struct Spark { public Transform T; public Vector2 P, V; public int Life; }
        readonly List<Spark> sparks = new List<Spark>();
        readonly System.Random rng = new System.Random(2024);

        void Configure()
        {
            if (configured) return;
            configured = true;
            int c = Ctx.Params.GetInt("coyote", 6), b = Ctx.Params.GetInt("buffer", 6);
            lateFrames = Ctx.Params.GetInt("late", 4);
            earlyFrames = Ctx.Params.GetInt("early", 4);
            switch (Variant)
            {
                case "after": coyoteFrames = c; bufferFrames = b; lateFirst = earlySecond = true; break;
                case "coyote_off": lateFirst = true; break;
                case "coyote_on": coyoteFrames = c; lateFirst = true; break;
                case "buffer_off": earlySecond = true; break;
                case "buffer_on": bufferFrames = b; earlySecond = true; break;
                default: lateFirst = earlySecond = true; break; // before: strict jump, sloppy presses
            }
        }

        protected override void Setup()
        {
            Configure();
            sim = new JumpForgiveness(Bridge, StartX, coyoteFrames, bufferFrames);
            kit = new Hd2dKit(Ctx);

            // Camera: side view that follows the runner. Deck level sits about 40% up the frame,
            // which leaves the drop visible below and room for the input timeline above.
            camX = CameraTarget();
            Ctx.Camera.transform.rotation = Quaternion.Euler(8f, 0f, 0f);
            Ctx.Camera.fieldOfView = 40f;
            PlaceCamera();
            Ctx.Background = new Color(0.8f, 0.87f, 0.86f);
            Ctx.Look.FocusDistance = 15.15f;
            Ctx.Look.FocusRange = 1.5f;
            Ctx.Look.FocusFalloff = 5f;
            Ctx.Look.BloomThreshold = 0.93f;
            Ctx.Look.BloomIntensity = 0.55f;
            Ctx.Look.FogColor = new Color(0.8f, 0.87f, 0.86f);
            Ctx.Look.FogStart = 14f;
            Ctx.Look.FogEnd = 62f;
            Ctx.Look.FogMax = 0.9f;
            Ctx.Look.Vignette = 0.7f;
            Ctx.Look.Saturation = 1.06f;
            Ctx.Look.Ambient = new Color(0.46f, 0.52f, 0.56f);

            BuildStage();
            BuildActors();
        }

        float CameraTarget() => Mathf.Clamp(sim.X + 0.7f, -1.7f, 2.7f);
        void PlaceCamera() => Ctx.Camera.transform.position = new Vector3(camX, 3.2f, -15f);

        // ------------------------------------------------------------------ scripted player

        /// <summary>
        /// The presses are placed by dry-running the rules: first find the tick the feet leave the first ledge,
        /// then the tick of the landing on the middle pillar, and press `late` ticks after / `early` ticks before them.
        /// </summary>
        public override void BuildScript(ScriptedInput s)
        {
            Configure();
            int leave = DryRun(-1, -1, sm => !sm.Grounded);
            int press1 = lateFirst ? leave + lateFrames : leave - 1;
            int land = DryRun(press1, -1, sm => sm.Landed);
            int press2 = earlySecond ? land - earlyFrames : land + 2;
            int stop = DryRun(press1, press2, sm => sm.Grounded && sm.X >= GoalX);

            s.Hold(LabButton.Right, RunStartTick / 60f, stop / 60f)
             .Tap(LabButton.Jump, press1 / 60f, 2)
             .Tap(LabButton.Jump, press2 / 60f, 2);
        }

        /// <summary>Runs a fully forgiving copy of the rules and returns the first tick where `until` holds.</summary>
        static int DryRun(int press1, int press2, System.Func<JumpForgiveness, bool> until)
        {
            var sm = new JumpForgiveness(Bridge, StartX, 99, 99);
            for (int f = 0; f < 600; f++)
            {
                sm.Step(false, f >= RunStartTick, f == press1 || f == press2, LabConst.Dt);
                if (f > press2 && f > press1 && until(sm)) return f;
            }
            return 600;
        }

        // ------------------------------------------------------------------ rules

        public override void Tick(float dt)
        {
            var input = Ctx.Input;
            sim.Step(input.Held(LabButton.Left), input.Held(LabButton.Right), input.Pressed(LabButton.Jump), dt);
            simTicks++;

            PushStrip();
            landedAgo = sim.Landed ? 0 : landedAgo + 1;
            droppedAgo = sim.Dropped ? 0 : droppedAgo + 1;
            if (sim.Jumped && (sim.JumpLate > 0 || sim.JumpEarly > 0))
            {
                assistAgo = 0;
                assistAt = new Vector3(sim.X, Mathf.Min(sim.Y, 0f), 0f);
            }
            else assistAgo++;

            if (sim.Respawned) goalReached = false;
            if (!goalReached && sim.Grounded && sim.X >= GoalX)
            {
                goalReached = true;
                SpawnSparks(new Vector2(4.75f, 2.1f));
            }
            TickSparks(dt);

            if (!sim.Fell && sim.Y > -1.5f) camX += (CameraTarget() - camX) * 0.1f; // hold still while the runner drops out of sight
        }

        void PushStrip()
        {
            System.Array.Copy(feetStrip, 1, feetStrip, 0, StripCells - 1);
            System.Array.Copy(buttonStrip, 1, buttonStrip, 0, StripCells - 1);
            feetStrip[StripCells - 1] = sim.Fell ? Feet.Empty
                : sim.Jumped ? Feet.Jump
                : sim.Grounded ? Feet.Ground
                : sim.InCoyoteWindow ? Feet.Coyote
                : Feet.Air;
            buttonStrip[StripCells - 1] = sim.Pressed ? Button.Press
                : sim.InBufferWindow && !sim.Fell ? Button.Buffered
                : Button.Idle;
        }

        void SpawnSparks(Vector2 at)
        {
            for (int i = 0; i < sparks.Count; i++)
            {
                float ang = (float)rng.NextDouble() * 6.283f;
                float spd = Mathf.Lerp(1.2f, 3.4f, (float)rng.NextDouble());
                var s = sparks[i];
                s.P = at;
                s.V = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang) + 0.6f) * spd;
                s.Life = 22 + rng.Next(14);
                sparks[i] = s;
            }
        }

        void TickSparks(float dt)
        {
            for (int i = 0; i < sparks.Count; i++)
            {
                var s = sparks[i];
                if (s.Life <= 0) continue;
                s.V.y -= 7f * dt;
                s.V *= 0.96f;
                s.P += s.V * dt;
                s.Life--;
                sparks[i] = s;
            }
        }

        // ------------------------------------------------------------------ stage

        void BuildStage()
        {
            kit.Sun(new Vector3(0.42f, -0.72f, 0.55f), new Color(1f, 0.95f, 0.84f), 1.15f); // morning sun from the upper left

            var brick = kit.Lit(Bricks());
            var rock = kit.Lit(Rock());
            var wood = kit.Lit(Wood());

            foreach (var p in Bridge)
                kit.Box("Deck", new Vector3(p.X0, -0.55f, DeckFront), new Vector3(p.X1, 0f, DeckBack), brick);

            // Piers going down into the mist.
            kit.Box("PierA", new Vector3(-3.3f, -30f, -0.55f), new Vector3(-2.1f, -0.55f, 0.7f), brick);
            kit.Box("PierB", new Vector3(0.62f, -30f, -0.6f), new Vector3(1.58f, -0.55f, 0.72f), brick);
            kit.Box("PierC", new Vector3(3.5f, -30f, -0.55f), new Vector3(4.7f, -0.55f, 0.7f), brick);
            kit.Box("PierD", new Vector3(8.6f, -30f, -0.55f), new Vector3(9.8f, -0.55f, 0.7f), brick);

            // Low wall on the far side, broken off where the deck is broken.
            kit.Box("WallA", new Vector3(-9f, 0f, DeckBack - 0.2f), new Vector3(-1.9f, 0.52f, DeckBack), brick);
            kit.Box("WallA2", new Vector3(-1.9f, 0f, DeckBack - 0.2f), new Vector3(-1.45f, 0.3f, DeckBack), brick);
            kit.Box("WallB", new Vector3(0.85f, 0f, DeckBack - 0.2f), new Vector3(1.35f, 0.4f, DeckBack), brick);
            kit.Box("WallC", new Vector3(3.2f, 0f, DeckBack - 0.2f), new Vector3(10f, 0.52f, DeckBack), brick);
            kit.Box("WallC2", new Vector3(2.8f, 0f, DeckBack - 0.2f), new Vector3(3.2f, 0.26f, DeckBack), brick);

            // Rubble at the broken ends.
            kit.Box("RubbleA", new Vector3(-1.5f, 0f, 0.35f), new Vector3(-1.22f, 0.18f, 0.62f), rock);
            kit.Box("RubbleB", new Vector3(0.62f, 0f, 0.4f), new Vector3(0.8f, 0.13f, 0.6f), rock);
            kit.Box("RubbleC", new Vector3(2.62f, 0f, 0.3f), new Vector3(2.95f, 0.2f, 0.6f), rock);

            // Goal flag in brand red.
            kit.Box("Pole", new Vector3(4.7f, 0f, 0.42f), new Vector3(4.78f, 2.5f, 0.5f), wood);
            kit.Card("Flag", kit.Lit(Flag()), 0.84f, 0.56f, new Vector3(5.2f, 1.86f, 0.46f));

            // Far side of the gorge and rock pillars standing in the haze.
            kit.Box("CliffL", new Vector3(-40f, -30f, 1.4f), new Vector3(-9f, 2.2f, 9f), rock);
            kit.Box("CliffR", new Vector3(10f, -30f, 1.4f), new Vector3(40f, 1.6f, 9f), rock);
            float[] px = { -7.5f, 6.5f, -0.5f, 13f, -15f, 4.5f, -10f, 17f, -4.5f, 10f };
            float[] pz = { 11f, 14f, 22f, 20f, 24f, 34f, 38f, 36f, 52f, 50f };
            float[] ph = { 11f, 13f, 17f, 13f, 15f, 21f, 18f, 20f, 24f, 22f };
            for (int i = 0; i < px.Length; i++)
            {
                float k = Mathf.InverseLerp(11f, 52f, pz[i]);
                var tint = Color.Lerp(new Color(0.66f, 0.76f, 0.76f), new Color(0.88f, 0.94f, 0.92f), k);
                kit.Card("Pillar", kit.Unlit(Pillar(40 + i), tint), ph[i] * 0.42f, ph[i], new Vector3(px[i], -9f - i * 0.4f, pz[i]), false);
            }
            kit.Card("Sky", kit.Unlit(Sky(), Color.white), 300f, 120f, new Vector3(0f, -40f, 95f), false);
            kit.Card("SunGlow", kit.Glow(Radial(), new Color(1f, 0.9f, 0.66f, 0.5f)), 46f, 46f, new Vector3(-16f, -2f, 90f), false);

            // Mist banks: additive soft cards that drift slowly. Thickest below the deck.
            var mistTex = Cloud();
            var mr = new System.Random(5);
            for (int i = 0; i < 16; i++)
            {
                float z = i < 5 ? Mathf.Lerp(-3.5f, -1.2f, (float)mr.NextDouble()) : Mathf.Lerp(2f, 30f, (float)mr.NextDouble());
                float y = i < 5 ? Mathf.Lerp(-7.5f, -5.2f, (float)mr.NextDouble()) : Mathf.Lerp(-8f, -3.4f, (float)mr.NextDouble());
                float w = Mathf.Lerp(9f, 17f, (float)mr.NextDouble());
                var pos = new Vector3(Mathf.Lerp(-12f, 14f, (float)mr.NextDouble()), y, z);
                var card = kit.Card("Mist", kit.Glow(mistTex, new Color(0.15f, 0.17f, 0.17f, 1f)), w, w * 0.36f, pos, false);
                mists.Add(new Mist { T = card.transform, P = pos, Phase = (float)mr.NextDouble() * 6.28f, Drift = Mathf.Lerp(0.2f, 0.6f, (float)mr.NextDouble()) });
            }

            // Out-of-focus rock and pine close to the camera.
            kit.Box("NearRockL", new Vector3(-7.5f, -30f, -6.5f), new Vector3(-3.4f, -1.5f, -4.2f), rock, false);
            kit.Box("NearRockR", new Vector3(3.6f, -30f, -6.8f), new Vector3(8f, -1.9f, -4.6f), rock, false);
            var pine = kit.Lit(Pine());
            kit.Sprite("Pine", pine, new Vector3(-4.6f, -1.5f, -5f), false, 1.5f);
            kit.Sprite("Pine", pine, new Vector3(4.7f, -1.9f, -5.4f), false, 1.3f);
            kit.Sprite("Pine", pine, new Vector3(6.6f, -1.9f, -5.2f), false, 1.6f);
        }

        void BuildActors()
        {
            hero = new Mascot(Ctx, "Hero", MascotLook.Hero(), 0, Hd2dKit.Dot);
            hero.UseInStage(kit.Lit(kit.White, sprite: true), 0f);

            // Coyote time drawn as a ghost extension of each ledge: as long as the window, at running speed.
            if (coyoteFrames > 0)
            {
                float len = JumpForgiveness.FootHalf + coyoteFrames * JumpForgiveness.RunSpeed * LabConst.Dt;
                foreach (var p in Bridge)
                {
                    if (p.X1 > 9f) continue;
                    var mat = kit.Glow(kit.White, Color.black);
                    ghostMats.Add(mat);
                    kit.Box("GhostLedge", new Vector3(p.X1, -0.16f, DeckFront), new Vector3(p.X1 + len, 0.02f, DeckBack), mat, false);
                }
            }

            pip = kit.Card("BufferPip", kit.Glow(Diamond(), new Color(2.2f, 1.9f, 0.86f)), 0.3f, 0.3f, Vector3.zero, false).transform;
            cross = kit.Card("Dropped", kit.Unlit(Cross(), new Color(1.5f, 0.3f, 0.34f)), 0.44f, 0.44f, Vector3.zero, false).transform;
            ringMat = kit.Glow(Ring(), Color.black);
            ring = kit.Card("AssistRing", ringMat, 1f, 1f, Vector3.zero, false).transform;

            var sparkMat = kit.Glow(kit.White, new Color(2.6f, 2.2f, 1f));
            for (int i = 0; i < 18; i++)
            {
                var card = kit.Card("Spark", sparkMat, 0.07f, 0.07f, Vector3.zero, false);
                sparks.Add(new Spark { T = card.transform });
            }
        }

        // ------------------------------------------------------------------ drawing

        public override void SyncVisuals()
        {
            PlaceCamera();

            hero.Apply(new MascotPose
            {
                X = sim.X,
                FeetY = sim.Y,
                Side = 1,
                Walking = sim.Walking,
                WalkPhase = sim.X * 3.75f,
                Air = !sim.Grounded,
                Vy = sim.Vy,
                Punch = -1f,
                Crouch = sim.Grounded && landedAgo < 6 ? 1f - landedAgo / 6f : 0f,
                Frame = simTicks,
            });

            // Ghost ledges glow faintly all the time and brightly while a late jump is still possible.
            float pulse = sim.InCoyoteWindow ? 1.05f : assistAgo < 8 && sim.JumpLate > 0 ? 1.2f * (1f - assistAgo / 8f) + 0.3f : 0.3f;
            foreach (var m in ghostMats) m.SetColor("_Color", new Color(1f, 0.86f, 0.39f) * pulse);

            var head = new Vector3(sim.X, sim.Y + 1.86f, -0.05f);
            bool remembering = bufferFrames > 0 && (sim.InBufferWindow || sim.Pressed) && !sim.Fell;
            pip.gameObject.SetActive(remembering);
            if (remembering) pip.localPosition = head;

            bool dropped = droppedAgo < 26 && !sim.Fell && sim.Y > -1.2f;
            cross.gameObject.SetActive(dropped);
            if (dropped) cross.localPosition = head + new Vector3(0f, droppedAgo * 0.008f, 0f);

            bool assisted = assistAgo < 14;
            ring.gameObject.SetActive(assisted);
            if (assisted)
            {
                float k = assistAgo / 14f, size = 0.5f + k * 1.3f;
                ring.localPosition = new Vector3(assistAt.x, assistAt.y - size * 0.25f, -0.06f);
                ring.localScale = new Vector3(size, size * 0.5f, 1f);
                ringMat.SetColor("_Color", new Color(2.4f, 2f, 0.9f) * (1f - k));
            }

            foreach (var s in sparks)
            {
                bool on = s.Life > 0;
                if (s.T.gameObject.activeSelf != on) s.T.gameObject.SetActive(on);
                if (on) s.T.localPosition = new Vector3(s.P.x, s.P.y, 0.3f);
            }

            float t = simTicks;
            foreach (var m in mists)
                m.T.localPosition = m.P + new Vector3(Mathf.Sin(t * 0.004f + m.Phase) * 1.4f + t * 0.002f * m.Drift, Mathf.Sin(t * 0.007f + m.Phase * 2f) * 0.15f, 0f);
        }

        static readonly Color Yellow = new Color32(255, 220, 100, 255); // brand yellow #ffdc64
        static readonly Color Red = new Color32(220, 44, 52, 255);      // brand red #dc2c34

        static Color FeetColor(Feet c)
        {
            switch (c)
            {
                case Feet.Ground: return new Color32(104, 128, 150, 255);
                case Feet.Coyote: return Yellow;
                case Feet.Jump: return Red;
                default: return new Color32(74, 88, 112, 255);
            }
        }

        static Color ButtonColor(Button c)
        {
            switch (c)
            {
                case Button.Press: return Color.white;
                case Button.Buffered: return Yellow;
                default: return new Color32(44, 54, 72, 255);
            }
        }

        public override void DrawHud(DebugDraw d)
        {
            // Darken the bottom of the frame, where the captions go.
            for (int i = 0; i < 10; i++)
                d.Fill(new Rect(0f, i * 44f, LabConst.OutWidth, 44f), new Color(0.02f, 0.04f, 0.07f, 0.62f * (1f - i / 10f)));

            // Input timeline above the runner: top row = jump button, bottom row = feet on the ground.
            const float pitch = 14f, cellW = 12f, rowH = 34f, labelW = 138f;
            float width = labelW + StripCells * pitch;
            float x0 = (LabConst.OutWidth - width) / 2f, yFeet = 1262f, yButton = yFeet + rowH + 12f;
            d.Fill(new Rect(x0 - 18f, yFeet - 16f, width + 34f, rowH * 2f + 44f), new Color(0.03f, 0.05f, 0.09f, 0.78f));
            Text(d, "JUMP", x0, yButton + 5f, 5f, new Color(0.9f, 0.93f, 0.96f));
            Text(d, "GROUND", x0, yFeet + 5f, 5f, new Color(0.9f, 0.93f, 0.96f));
            for (int i = 0; i < StripCells; i++)
            {
                float x = x0 + labelW + i * pitch;
                if (buttonStrip[i] != Button.Empty)
                {
                    bool press = buttonStrip[i] == Button.Press;
                    d.Fill(new Rect(x, yButton + (press ? 0f : 10f), cellW, press ? rowH : rowH - 20f), ButtonColor(buttonStrip[i]));
                }
                if (feetStrip[i] != Feet.Empty)
                {
                    bool up = feetStrip[i] == Feet.Air;
                    d.Fill(new Rect(x, yFeet + (up ? 10f : 0f), cellW, up ? rowH - 20f : rowH), FeetColor(feetStrip[i]));
                }
            }
        }

        // 3x5 block letters for the two timeline labels.
        static readonly Dictionary<char, string> Font = new Dictionary<char, string>
        {
            { 'G', "111100101101111" }, { 'R', "110101110101101" }, { 'O', "111101101101111" },
            { 'U', "101101101101111" }, { 'N', "111101101101101" }, { 'D', "110101101101110" },
            { 'J', "001001001101111" }, { 'M', "101111111101101" }, { 'P', "111101111100100" },
        };

        static void Text(DebugDraw d, string text, float x, float y, float px, Color color)
        {
            foreach (char ch in text)
            {
                if (Font.TryGetValue(ch, out var bits))
                    for (int r = 0; r < 5; r++)
                        for (int c = 0; c < 3; c++)
                            if (bits[r * 3 + c] == '1')
                                d.Fill(new Rect(x + c * px, y + (4 - r) * px, px, px), color);
                x += px * 4f;
            }
        }

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        Texture2D Bricks()
        {
            var p = new PixelPaint(128, 64);
            var r = new System.Random(11);
            var mortar = C(92, 96, 98);
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < 4; col++)
                {
                    int x0 = col * 32 + (row % 2) * 16, y0 = row * 16;
                    var slab = PixelPaint.Shade(C(176 + r.Next(10), 172 + r.Next(6), 158 - r.Next(10)), 0.86f + (float)r.NextDouble() * 0.2f);
                    for (int y = 0; y < 16; y++)
                        for (int x = 0; x < 32; x++)
                        {
                            Color32 c = slab;
                            if (x == 0 || y == 0) c = mortar;
                            else if (x == 1 || y == 15) c = PixelPaint.Shade(slab, 1.1f);
                            else if (x == 31 || y == 1) c = PixelPaint.Shade(slab, 0.84f);
                            else
                            {
                                double n = r.NextDouble();
                                if (n < 0.08) c = PixelPaint.Shade(slab, 0.9f);
                                else if (n < 0.11) c = PixelPaint.Shade(slab, 1.07f);
                            }
                            p.SetWrap(x0 + x, y0 + y, c);
                        }
                    if (r.NextDouble() < 0.4) // moss creeping along the joint
                        for (int s = 0; s < 12; s++)
                            p.SetWrap(x0 + 1 + r.Next(14), y0 + 1 + r.Next(4), C(96 + r.Next(24), 136 + r.Next(20), 92));
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Rock()
        {
            var p = new PixelPaint(64, 64).Fill(C(128, 138, 134));
            var r = new System.Random(13);
            for (int i = 0; i < 26; i++) // long vertical strata
            {
                int x = r.Next(64), y = r.Next(64), len = 8 + r.Next(22);
                var c = i % 2 == 0 ? C(106, 116, 116) : C(148, 158, 150);
                for (int s = 0; s < len; s++) { p.SetWrap(x, y + s, c); if (r.NextDouble() < 0.25) x += r.Next(3) - 1; }
            }
            p.Map((x, y, c) => r.NextDouble() < 0.05 ? PixelPaint.Shade(c, 0.86f) : c);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Wood()
        {
            var p = new PixelPaint(16, 16).Fill(C(118, 84, 60));
            var r = new System.Random(5);
            p.Map((x, y, c) => x % 4 == 0 ? PixelPaint.Shade(c, 0.8f) : r.NextDouble() < 0.12 ? PixelPaint.Shade(c, 0.9f) : c);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Flag()
        {
            var p = new PixelPaint(42, 28);
            for (int x = 0; x < 42; x++)
            {
                int wave = Mathf.RoundToInt(Mathf.Sin(x * 0.3f) * 1.6f);
                int tail = x > 30 ? (x - 30) / 2 : 0; // swallow tail
                for (int y = 2 + tail; y < 26 - tail; y++)
                    p.Set(x, y + wave, (x / 7) % 2 == 0 ? C(220, 44, 52) : C(196, 36, 46));
            }
            p.Rect(4, 12, 20, 4, C(255, 220, 100));
            p.Outline(C(96, 20, 32));
            return p.ToTexture(Ctx);
        }

        /// <summary>A tall karst pillar with shrubs on its ledges. White-ish, tinted per layer by the material.</summary>
        Texture2D Pillar(int seed)
        {
            var p = new PixelPaint(64, 152);
            var r = new System.Random(seed);
            float lean = (float)r.NextDouble() * 6f - 3f;
            for (int y = 0; y < 152; y++)
            {
                float k = y / 151f;
                float half = Mathf.Lerp(24f, 10f, Mathf.Pow(k, 0.8f)) + 2f * Mathf.Sin(y * 0.07f + seed) + Mathf.Sin(y * 0.19f);
                if (k > 0.95f) half *= (1f - k) / 0.05f;
                float cx = 32f + lean * k + 2f * Mathf.Sin(y * 0.09f + seed);
                for (int x = Mathf.RoundToInt(cx - half); x <= Mathf.RoundToInt(cx + half); x++)
                {
                    float side = (x - cx) / Mathf.Max(half, 1f);
                    var c = side > 0.35f ? C(168, 178, 178) : side < -0.5f ? C(236, 240, 232) : C(206, 214, 208);
                    if ((x * 5 + y * 3 + seed) % 13 == 0) c = PixelPaint.Shade(c, 0.9f);
                    p.Set(x, y, c);
                }
            }
            for (int i = 0; i < 16; i++) // shrubs
            {
                int y = 30 + r.Next(118), x = 14 + r.Next(36);
                if (!p.Solid(x, y)) continue;
                p.Ellipse(x, y, 4f + r.Next(4), 2f + r.Next(2), C(126, 168, 136));
                p.Ellipse(x - 1, y + 1, 2f, 1f, C(156, 194, 158));
            }
            return p.ToTexture(Ctx);
        }

        Texture2D Sky()
        {
            var p = new PixelPaint(2, 64);
            for (int y = 0; y < 64; y++)
            {
                float k = y / 63f;
                var c = Color.Lerp(new Color(0.98f, 0.94f, 0.82f), new Color(0.56f, 0.76f, 0.84f), Mathf.Pow(k, 0.8f));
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
                    float d = Mathf.Clamp01(1f - new Vector2(x - 15.5f, y - 15.5f).magnitude / 15.5f);
                    p.Set(x, y, new Color(1f, 1f, 1f, d * d));
                }
            return p.ToTexture(Ctx, smooth: true);
        }

        /// <summary>Soft elongated blob for the mist banks (several overlapping falloffs).</summary>
        Texture2D Cloud()
        {
            var p = new PixelPaint(96, 32);
            var r = new System.Random(21);
            var blobs = new List<Vector3>();
            for (int i = 0; i < 9; i++)
                blobs.Add(new Vector3(14f + (float)r.NextDouble() * 68f, 10f + (float)r.NextDouble() * 12f, 9f + (float)r.NextDouble() * 7f));
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 96; x++)
                {
                    float a = 0f;
                    foreach (var b in blobs)
                    {
                        float dx = (x - b.x) / (b.z * 1.9f), dy = (y - b.y) / b.z;
                        a += Mathf.Clamp01(1f - (dx * dx + dy * dy));
                    }
                    a = Mathf.Clamp01(a * 0.5f);
                    p.Set(x, y, new Color(a, a, a, a));
                }
            return p.ToTexture(Ctx, smooth: true);
        }

        Texture2D Pine()
        {
            var p = new PixelPaint(64, 84);
            p.Rect(30, 0, 4, 30, C(74, 56, 48));
            for (int tier = 0; tier < 5; tier++)
            {
                float y = 22f + tier * 12f, w = 28f - tier * 5f;
                p.Ellipse(32f, y, w, 7f, C(46, 86, 78));
                p.Ellipse(30f, y + 2f, w - 5f, 4f, C(70, 118, 96));
            }
            p.Outline(C(26, 48, 50));
            return p.ToTexture(Ctx);
        }

        Texture2D Diamond()
        {
            var p = new PixelPaint(15, 15);
            for (int y = 0; y < 15; y++)
                for (int x = 0; x < 15; x++)
                    if (Mathf.Abs(x - 7) + Mathf.Abs(y - 7) <= 6) p.Set(x, y, new Color32(255, 255, 255, 255));
            return p.ToTexture(Ctx);
        }

        Texture2D Cross()
        {
            var p = new PixelPaint(22, 22);
            p.Line(3, 3, 18, 18, new Color32(255, 255, 255, 255), 4);
            p.Line(3, 18, 18, 3, new Color32(255, 255, 255, 255), 4);
            return p.ToTexture(Ctx);
        }

        Texture2D Ring()
        {
            var p = new PixelPaint(48, 48);
            for (int y = 0; y < 48; y++)
                for (int x = 0; x < 48; x++)
                {
                    float rad = new Vector2(x - 23.5f, y - 23.5f).magnitude;
                    if (rad > 17f && rad < 22f) p.Set(x, y, new Color32(255, 255, 255, 255));
                }
            return p.ToTexture(Ctx);
        }
    }
}
