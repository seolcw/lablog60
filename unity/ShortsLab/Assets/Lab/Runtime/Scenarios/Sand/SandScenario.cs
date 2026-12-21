using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// An alchemy lab at night: a big glass tank on a wooden desk, and inside it a falling-sand world (HD-2D stage).
    /// The rules live in SandWorld; this file sets up each scene, draws the grid into a texture on a card and builds the room.
    ///   before   the grid is scanned from the top down, and a cell may move again after it moved
    ///   after    scanned from the bottom up, the side flips every tick, and a cell moves at most once per tick
    ///   ltr      bottom up, but always left to right, and a cell may move again after it moved
    /// Parameters:
    ///   scene   mix (sand, water and fire together, default), pour (two spouts), flood (one block of water in the middle),
    ///           scan (a block of sand in a chute; the scan is shown row by row)
    ///   spread  how many cells water may flow sideways in one tick (default 5)
    ///   view    0 the whole tank, 1 close up around the cell (cx, cy)
    ///   hud=0   hide the counters; seconds overrides the length; warm = ticks simulated before the first frame
    /// In manual control: left/right move the spout, Space pours sand, Z pours water, Up drops fire, Down drops wood.
    /// </summary>
    public sealed class SandScenario : Scenario
    {
        public override string Id => "sand";
        public override string[] Variants => new[] { "before", "after", "ltr" };
        public override float DurationSeconds => seconds;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        // The grid: one cell is one texel of the shared HD-2D pixel size (2 cm).
        const int GridW = 128, GridH = 150;
        const float CellSize = Hd2dKit.Dot;
        const float TankX0 = -1.75f, TankY0 = 1.08f, DeskTop = 1.0f;
        const float TankW = GridW * CellSize, TankH = GridH * CellSize;
        const float CenterX = -0.25f;
        const int BurnerTop = 12;

        static readonly Color32 Yellow = new Color32(255, 220, 100, 255); // brand yellow #ffdc64
        static readonly Color32 Red = new Color32(220, 44, 52, 255);      // brand red #dc2c34
        static readonly Color32 PaleYellow = new Color32(255, 244, 196, 255);
        static readonly Color White = new Color(0.95f, 0.96f, 1f);
        static readonly Color Ink = new Color(0.04f, 0.04f, 0.1f, 0.82f);

        struct Spout { public int X, Width; public Cell Kind; public float Rate, From, To; }

        SandWorld world;
        System.Random pourRng;
        Spout[] spouts = new Spout[0];
        string scene;
        int view, warm, ticks, cursor = GridW / 2;
        float seconds, focusX, focusY;
        bool hud, manual;

        // Row-by-row scan (scene scan)
        const int RowsPerFrame = 2, PauseFrames = 24;
        int scanOrder = -1, pause;
        int shownFall, shownSlide;
        readonly int[] recentFalls = new int[30], recentSlides = new int[30];

        Hd2dKit kit;
        Mascot hero;
        Texture2D cellTex, glowTex;
        Color32[] cellPx, glowPx;
        Light fireLight;

        protected override void Setup()
        {
            scene = SceneName(Ctx.Params);
            view = Ctx.Params.GetInt("view", 0);
            focusX = Ctx.Params.GetFloat("cx", 64f);
            focusY = Ctx.Params.GetFloat("cy", 34f);
            hud = Ctx.Params.GetBool("hud", true);
            seconds = Ctx.Params.GetFloat("seconds", scene == "mix" ? 14f : scene == "pour" ? 8f : scene == "flood" ? 6f : 5.4f);
            warm = Ctx.Params.GetInt("warm", scene == "mix" ? 150 : 0);

            world = new SandWorld(GridW, GridH, 7)
            {
                BottomUp = Variant != "before",
                MarkMoved = Variant == "after",
                FlipSides = Variant != "ltr",
                Spread = Ctx.Params.GetInt("spread", 5),
            };
            pourRng = new System.Random(11);
            BuildScene();

            kit = new Hd2dKit(Ctx);
            BuildLook();
            BuildRoom();
            BuildTank();

            hero = new Mascot(Ctx, "Hero", MascotLook.Hero(), 0, 0.012f);
            var skin = kit.Emissive(kit.White, new Color(0.28f, 0.24f, 0.3f));
            skin.SetFloat("_SpriteNormal", 1f);
            hero.UseInStage(skin, -0.45f);

            if (scene != "scan")
                for (int i = 0; i < warm; i++) { ticks++; Pour(); world.Step(); }

            Debug.Log($"[ShortsLab] sand {Variant} scene={scene}: grid {GridW}x{GridH}, bottomUp={world.BottomUp}, flipSides={world.FlipSides}, markMoved={world.MarkMoved}, spread={world.Spread}");
        }

        static string SceneName(LabParams p)
        {
            // LabParams only reads numbers and flags, so the scene name is parsed from its text form.
            foreach (var pair in p.ToString().Split(','))
                if (pair.StartsWith("scene=")) return pair.Substring(6);
            return "mix";
        }

        // ------------------------------------------------------------------ scenes

        void BuildScene()
        {
            switch (scene)
            {
                case "pour":
                    spouts = new[]
                    {
                        new Spout { X = 38, Width = 4, Kind = Cell.Sand, Rate = 0.7f, From = 0f, To = 99f },
                        new Spout { X = 94, Width = 3, Kind = Cell.Water, Rate = 0.9f, From = 0.8f, To = 99f },
                    };
                    break;

                case "flood":
                    for (int y = 70; y < 120; y++) // a block of water in the middle, let go at once
                        for (int x = 44; x < 84; x++)
                            world.Set(x, y, Cell.Water);
                    break;

                case "scan":
                    for (int y = 0; y < 136; y++) { world.Set(39, y, Cell.Stone); world.Set(88, y, Cell.Stone); } // a chute
                    for (int y = 120; y < 125; y++)
                        for (int x = 40; x < 88; x++)
                            world.Set(x, y, Cell.Sand);
                    break;

                default: // mix
                    // a stone ramp that sends the sand down to the left wall
                    for (int x = 10; x < 52; x++)
                        for (int t = 0; t < 3; t++) world.Set(x, 75 + (x - 10) / 2 - t, Cell.Stone);
                    // a burner on the floor, and a wooden beam with a crate above it
                    for (int y = 0; y < BurnerTop; y++)
                        for (int x = 62; x < 79; x++) world.Set(x, y, Cell.Stone);
                    for (int y = 30; y < 34; y++)
                        for (int x = 48; x < 92; x++) world.Set(x, y, Cell.Wood);
                    for (int y = 34; y < 48; y++)
                        for (int x = 80; x < 92; x++) world.Set(x, y, Cell.Wood);
                    // a stone wall that holds a pool on the right until it spills over
                    for (int y = 0; y < 30; y++)
                        for (int x = 100; x < 103; x++) world.Set(x, y, Cell.Stone);
                    spouts = new[]
                    {
                        new Spout { X = 22, Width = 3, Kind = Cell.Sand, Rate = 0.5f, From = 0f, To = 99f },
                        new Spout { X = 112, Width = 3, Kind = Cell.Water, Rate = 0.6f, From = 0f, To = 11.5f },
                        new Spout { X = 63, Width = 15, Kind = Cell.Fire, Rate = 0.7f, From = 0f, To = 99f },
                    };
                    break;
            }
        }

        void Pour()
        {
            if (manual) return;
            float t = ticks / 60f;
            foreach (var s in spouts)
            {
                if (t < s.From || t >= s.To) continue;
                int y = s.Kind == Cell.Fire ? BurnerTop : GridH - 1; // fire comes out of the burner, the rest from the lid
                for (int x = s.X; x < s.X + s.Width; x++)
                    if (pourRng.NextDouble() < s.Rate) world.Pour(x, y, s.Kind);
            }
        }

        // ------------------------------------------------------------------ rules

        public override void Tick(float dt)
        {
            ticks++;
            if (scene == "scan") { TickScan(); return; }

            ReadManual();
            Pour();
            world.Step();
            // show the largest value of the last half second, so the number can be read
            recentFalls[ticks % recentFalls.Length] = world.LongestFall;
            recentSlides[ticks % recentSlides.Length] = world.LongestSlide;
            shownFall = shownSlide = 0;
            foreach (int f in recentFalls) shownFall = Mathf.Max(shownFall, f);
            foreach (int f in recentSlides) shownSlide = Mathf.Max(shownSlide, f);
        }

        // The scan of one tick spread over many frames, so the order can be seen.
        void TickScan()
        {
            if (pause > 0) { pause--; return; }
            if (scanOrder < 0) { world.BeginTick(); scanOrder = 0; }
            for (int k = 0; k < RowsPerFrame && scanOrder < GridH; k++) world.StepRow(scanOrder++);
            shownFall = world.LongestFall;
            if (scanOrder >= GridH) { scanOrder = -1; pause = PauseFrames; }
        }

        void ReadManual()
        {
            var input = Ctx.Input;
            bool any = input.Held(LabButton.Left) || input.Held(LabButton.Right) || input.Held(LabButton.Jump)
                || input.Held(LabButton.Attack) || input.Held(LabButton.Up) || input.Held(LabButton.Down);
            if (!any && !manual) return;
            manual = true;
            if (input.Held(LabButton.Left) && ticks % 2 == 0) cursor = Mathf.Max(2, cursor - 1);
            if (input.Held(LabButton.Right) && ticks % 2 == 0) cursor = Mathf.Min(GridW - 3, cursor + 1);
            for (int x = cursor - 2; x <= cursor + 2; x++)
            {
                if (input.Held(LabButton.Jump) && pourRng.NextDouble() < 0.7) world.Pour(x, GridH - 1, Cell.Sand);
                if (input.Held(LabButton.Attack) && pourRng.NextDouble() < 0.8) world.Pour(x, GridH - 1, Cell.Water);
            }
            if (input.Pressed(LabButton.Up) || input.Pressed(LabButton.Down))
            {
                int top = Surface(cursor);
                Cell kind = input.Pressed(LabButton.Up) ? Cell.Fire : Cell.Wood;
                for (int y = top; y < top + (kind == Cell.Wood ? 4 : 3); y++)
                    for (int x = cursor - 4; x <= cursor + 4; x++)
                        if (kind == Cell.Wood) world.Pour(x, y, Cell.Wood);
                        else world.Pour(x, y, Cell.Fire);
            }
        }

        /// <summary>The first empty row above everything in this column.</summary>
        int Surface(int x)
        {
            int y = GridH - 1;
            while (y > 0 && world.At(x, y - 1) == Cell.Empty) y--;
            return Mathf.Min(y, GridH - 5);
        }

        // ------------------------------------------------------------------ drawing the grid

        public override void SyncVisuals()
        {
            PaintCells();
            PlaceCamera();
            hero.Apply(new MascotPose
            {
                X = view == 1 ? 6f : 1.08f, // close-ups leave the mascot out of the shot
                FeetY = DeskTop,
                Side = -1,
                Punch = -1f,
                Frame = ticks,
            });
        }

        void PaintCells()
        {
            int fire = 0;
            float fx = 0f, fy = 0f;
            bool showMoved = scene == "scan";
            for (int i = 0; i < cellPx.Length; i++)
            {
                Cell k = world.Kind[i];
                int tone = world.Tone[i];
                Color32 c = CellColor(k, tone, world.Life[i], i);
                if (showMoved && k == Cell.Sand && world.MovedThisTick(i)) c = Red;
                cellPx[i] = c;
                bool hot = k == Cell.Fire || k == Cell.Ember;
                glowPx[i] = hot ? new Color32(c.r, c.g, c.b, (byte)(k == Cell.Fire ? 255 : 150)) : new Color32(0, 0, 0, 0);
                if (hot) { fire++; fx += i % GridW; fy += i / GridW; }
            }
            cellTex.SetPixels32(cellPx);
            cellTex.Apply(false, false);
            glowTex.SetPixels32(glowPx);
            glowTex.Apply(false, false);

            if (fire > 0)
            {
                fireLight.transform.localPosition = CellWorld(fx / fire, fy / fire) + new Vector3(0f, 0f, -0.6f);
                fireLight.intensity = Mathf.Min(2.4f, 0.4f + fire / 260f) * (0.92f + 0.08f * Mathf.Sin(ticks * 0.9f));
            }
            else fireLight.intensity = 0f;
        }

        Color32 CellColor(Cell k, int tone, int life, int i)
        {
            float v = (tone - 128) / 128f; // -1..1
            switch (k)
            {
                case Cell.Sand: return PixelPaint.Shade(PixelPaint.Rgb(226, 194, 128), 0.94f + 0.08f * v);
                case Cell.Water:
                {
                    // a lighter line where the water meets the air
                    int y = i / GridW, x = i % GridW;
                    bool surface = world.At(x, y + 1) == Cell.Empty || world.At(x, y + 1) == Cell.Smoke;
                    var w = surface ? PixelPaint.Rgb(128, 190, 240) : PixelPaint.Rgb(52, 112, 206);
                    return PixelPaint.Shade(w, 0.95f + 0.06f * v);
                }
                case Cell.Stone: return PixelPaint.Shade(PixelPaint.Rgb(104, 100, 124), 0.9f + 0.1f * v);
                case Cell.Wood: return (i / GridW) % 3 == 0 ? PixelPaint.Rgb(106, 66, 46) : PixelPaint.Shade(PixelPaint.Rgb(140, 92, 60), 0.95f + 0.05f * v);
                case Cell.Ember: return ((tone + ticks / 4) % 3) == 0 ? Yellow : Red; // flickers between the two brand colors, never in between
                case Cell.Fire: return life > 22 ? PaleYellow : life > 10 ? Yellow : Red;
                case Cell.Smoke: return PixelPaint.Shade(PixelPaint.Rgb(84, 80, 116), 0.9f + 0.1f * v);
                default: return new Color32(0, 0, 0, 0);
            }
        }

        Vector3 CellWorld(float x, float y) => new Vector3(TankX0 + (x + 0.5f) * CellSize, TankY0 + (y + 0.5f) * CellSize, 0f);

        void PlaceCamera()
        {
            float t = ticks / 60f;
            Vector3 pos, look;
            if (view == 1)
            {
                var c = CellWorld(focusX, focusY);
                pos = new Vector3(c.x + 0.05f * Mathf.Sin(t * 0.4f), c.y + 0.17f, -3.5f);
                look = c;
            }
            else
            {
                pos = new Vector3(CenterX + 0.04f * Mathf.Sin(t * 0.35f), 2.75f, -8.6f);
                look = new Vector3(CenterX, 2.12f, 0f);
            }
            var cam = Ctx.Camera;
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(look - pos);
            cam.fieldOfView = 40f;
            Ctx.Look.FocusDistance = Vector3.Distance(pos, look);
            Ctx.Look.FocusRange = view == 1 ? 0.6f : 1.2f;
        }

        // ------------------------------------------------------------------ HUD

        public override void DrawHud(DebugDraw d)
        {
            for (int i = 0; i < 60; i++) // darken the bottom, where the captions go
                d.Fill(new Rect(0f, i * 8f, LabConst.OutWidth, 8f), new Color(0.03f, 0.03f, 0.08f, 0.6f * (1f - i / 60f)));

            if (manual) DrawCursor(d);
            if (!hud || !Ctx.ShowDebug) return;
            if (scene == "scan" && scanOrder >= 0) DrawScanLine(d);
            if (view == 1) return;

            string order = Variant == "before" ? "SCAN: TOP DOWN" : Variant == "ltr" ? "SCAN: LEFT TO RIGHT" : "SCAN: BOTTOM UP";
            bool slides = scene != "scan" && (Variant == "ltr" || scene == "flood"); // sideways runs are what differ in the flood
            string fall = scene == "scan" ? $"FELL THIS TICK: {shownFall}"
                : slides ? $"LONGEST SLIDE IN 1 TICK: {shownSlide}" : $"LONGEST FALL IN 1 TICK: {shownFall}";
            int shown = slides ? shownSlide : shownFall;
            int fair = slides ? world.Spread : 1;
            const float px = 6f, y0 = 520f;
            float w = Mathf.Max(HudFont.Width(order, px), HudFont.Width(fall, px)) + 48f;
            float x0 = (LabConst.OutWidth - w) / 2f;
            d.Fill(new Rect(x0, y0, w, 104f), Ink);
            HudFont.Draw(d, order, x0 + 24f, y0 + 62f, px, White);
            Color fallColor = shown > fair ? (Color)Red : (Color)Yellow;
            HudFont.Draw(d, fall, x0 + 24f, y0 + 16f, px, fallColor);
        }

        void DrawScanLine(DebugDraw d)
        {
            int row = world.RowAt(Mathf.Clamp(scanOrder, 0, GridH - 1));
            Vector3 a = Ctx.Camera.WorldToScreenPoint(new Vector3(TankX0, TankY0 + row * CellSize, 0f));
            Vector3 b = Ctx.Camera.WorldToScreenPoint(new Vector3(TankX0 + TankW, TankY0 + (row + RowsPerFrame) * CellSize, 0f));
            float h = Mathf.Max(6f, Mathf.Abs(b.y - a.y));
            // two solid lines around the rows being scanned (no tint over the cells, so red stays red)
            float y0 = Mathf.Min(a.y, b.y);
            d.Fill(new Rect(a.x, y0 - 8f, b.x - a.x, 5f), Yellow);
            d.Fill(new Rect(a.x, y0 + h + 3f, b.x - a.x, 5f), Yellow);
            // an arrow at the right edge that points the way the scan goes
            float ax = b.x + 18f, ay = Mathf.Min(a.y, b.y) + h / 2f;
            int dir = world.BottomUp ? 1 : -1;
            for (int k = 0; k < 6; k++)
                d.Fill(new Rect(ax - k * 4f, ay + dir * (k * 6f - 18f), 8f + k * 8f, 6f), Yellow);
        }

        void DrawCursor(DebugDraw d)
        {
            Vector3 s = Ctx.Camera.WorldToScreenPoint(CellWorld(cursor, GridH - 1));
            for (int k = 0; k < 6; k++)
                d.Fill(new Rect(s.x - 4f - k * 4f, s.y + 12f + k * 6f, 8f + k * 8f, 6f), Yellow);
        }

        // ------------------------------------------------------------------ stage

        void BuildLook()
        {
            Ctx.Background = new Color(0.05f, 0.05f, 0.12f);
            Ctx.Look.FogColor = new Color(0.1f, 0.09f, 0.22f);
            Ctx.Look.FogStart = 10f;
            Ctx.Look.FogEnd = 40f;
            Ctx.Look.FogMax = 0.5f;
            Ctx.Look.FocusFalloff = 6f;
            Ctx.Look.BloomThreshold = 0.8f;
            Ctx.Look.BloomIntensity = 1.0f;
            Ctx.Look.Vignette = 0.85f;
            Ctx.Look.Contrast = 1.06f;
            Ctx.Look.Saturation = 1.08f;
            Ctx.Look.Ambient = new Color(0.2f, 0.18f, 0.34f);
            kit.Sun(new Vector3(0.5f, -0.6f, 0.6f), new Color(0.62f, 0.62f, 1f), 0.35f); // moonlight through a window
        }

        void BuildRoom()
        {
            var wall = kit.Lit(StoneWall());
            var wood = kit.Lit(Planks(C(120, 78, 52), C(84, 52, 38)));
            var dark = kit.Lit(Plain(C(60, 40, 34)));
            kit.Box("Floor", new Vector3(-12f, -1f, -12f), new Vector3(12f, 0f, 8f), kit.Lit(Planks(C(70, 54, 64), C(52, 40, 50))), false);
            kit.Box("BackWall", new Vector3(-12f, 0f, 2.6f), new Vector3(12f, 9f, 2.9f), wall);

            // the desk
            kit.Box("DeskTop", new Vector3(-2.6f, DeskTop - 0.08f, -0.95f), new Vector3(2.3f, DeskTop, 0.8f), wood);
            kit.Box("DeskFront", new Vector3(-2.5f, 0f, -0.9f), new Vector3(2.2f, DeskTop - 0.08f, 0.7f), kit.Lit(Planks(C(98, 62, 44), C(70, 44, 32))));
            for (int k = 0; k < 3; k++)
            {
                float x = -1.9f + k * 1.4f;
                kit.Box("Drawer", new Vector3(x, 0.45f, -0.93f), new Vector3(x + 1.1f, 0.85f, -0.9f), dark);
                kit.Box("Knob", new Vector3(x + 0.5f, 0.62f, -0.97f), new Vector3(x + 0.6f, 0.7f, -0.93f), kit.Emissive(Plain(Yellow), new Color(0.25f, 0.2f, 0.06f)));
            }

            // shelves with glowing bottles on the back wall
            var bottleColors = new[] { new Color(0.6f, 0.3f, 1.2f), new Color(0.2f, 0.9f, 0.8f), new Color(1.3f, 1.1f, 0.4f), new Color(1.2f, 0.25f, 0.3f) };
            var r = new System.Random(5);
            for (int s = 0; s < 3; s++)
            {
                float y = 1.9f + s * 1.25f;
                kit.Box("Shelf", new Vector3(-4.2f, y - 0.06f, 2.2f), new Vector3(3.6f, y, 2.6f), wood);
                for (float x = -4f; x < 3.4f; x += 0.3f + (float)r.NextDouble() * 0.3f)
                {
                    float h = 0.2f + (float)r.NextDouble() * 0.25f;
                    var col = bottleColors[r.Next(bottleColors.Length)];
                    kit.Box("Bottle", new Vector3(x, y, 2.3f), new Vector3(x + 0.12f, y + h, 2.42f), kit.Emissive(Plain(C(200, 200, 220)), col * 0.6f));
                }
            }
            // a round window with the moon
            kit.Card("Window", kit.Glow(Disc(), new Color(0.3f, 0.32f, 0.6f)), 2.2f, 2.2f, new Vector3(3.2f, 5.2f, 2.55f), false);
            kit.Card("Moon", kit.Glow(Disc(), new Color(1.1f, 1.1f, 1.3f)), 0.5f, 0.5f, new Vector3(3.5f, 6.4f, 2.5f), false);

            // candles on the desk
            Candle(new Vector3(-2.0f, DeskTop, -0.4f), 0.34f);
            Candle(new Vector3(-2.18f, DeskTop, -0.1f), 0.22f);
            Candle(new Vector3(1.55f, DeskTop, 0.1f), 0.3f);
            // a pile of books under the mascot's elbow
            kit.Box("Book", new Vector3(1.38f, DeskTop, -0.1f), new Vector3(1.95f, DeskTop + 0.1f, 0.3f), kit.Lit(Plain(Red)));
            kit.Box("Book", new Vector3(1.42f, DeskTop + 0.1f, -0.05f), new Vector3(1.9f, DeskTop + 0.18f, 0.28f), kit.Lit(Plain(C(60, 70, 140))));

            fireLight = kit.Point("FireLight", new Vector3(0f, 1.5f, -0.6f), new Color(1f, 0.86f, 0.5f), 0f, 4.5f);
        }

        void Candle(Vector3 at, float height)
        {
            kit.Box("Candle", at + new Vector3(-0.05f, 0f, -0.05f), at + new Vector3(0.05f, height, 0.05f), kit.Lit(Plain(C(236, 226, 200))));
            kit.Card("Flame", kit.Glow(Flame(), new Color(1.6f, 1.35f, 0.6f)), 0.12f, 0.2f, at + new Vector3(0f, height, -0.06f), false);
            kit.Point("CandleLight", at + new Vector3(0f, height + 0.15f, -0.25f), new Color(1f, 0.82f, 0.52f), 1.3f, 3.2f);
        }

        void BuildTank()
        {
            var brass = kit.Lit(Brass());
            float x0 = TankX0, x1 = TankX0 + TankW, y1 = TankY0 + TankH;
            // base, lid and the four corner posts
            kit.Box("TankBase", new Vector3(x0 - 0.12f, DeskTop, -0.26f), new Vector3(x1 + 0.12f, TankY0, 0.2f), brass);
            kit.Box("TankLid", new Vector3(x0 - 0.1f, y1, -0.24f), new Vector3(x1 + 0.1f, y1 + 0.08f, 0.18f), brass);
            foreach (float x in new[] { x0 - 0.08f, x1 })
            {
                kit.Box("Post", new Vector3(x, TankY0, -0.22f), new Vector3(x + 0.08f, y1, -0.14f), brass);
                kit.Box("Post", new Vector3(x, TankY0, 0.08f), new Vector3(x + 0.08f, y1, 0.16f), brass);
            }

            // funnels on the lid above the spouts
            foreach (var s in spouts)
            {
                if (s.Kind == Cell.Fire) continue;
                float cx = TankX0 + (s.X + s.Width / 2f) * CellSize;
                kit.Box("Funnel", new Vector3(cx - 0.14f, y1 + 0.08f, -0.1f), new Vector3(cx + 0.14f, y1 + 0.26f, 0.06f), brass);
                kit.Box("FunnelTube", new Vector3(cx - 0.05f, y1 - 0.06f, -0.05f), new Vector3(cx + 0.05f, y1 + 0.08f, 0.02f), brass);
            }

            // the dark back glass with faint lines every 10 cells
            kit.Card("TankBack", kit.Unlit(GridLines(), new Color(1f, 1f, 1f)), TankW, TankH, new Vector3(x0 + TankW / 2f, TankY0, 0.06f), false);

            // the cells, and their glow on top
            cellTex = Ctx.Own(new Texture2D(GridW, GridH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave });
            glowTex = Ctx.Own(new Texture2D(GridW, GridH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave });
            cellPx = new Color32[GridW * GridH];
            glowPx = new Color32[GridW * GridH];
            kit.Card("Cells", kit.Unlit(cellTex, new Color(1f, 1f, 1f)), TankW, TankH, new Vector3(x0 + TankW / 2f, TankY0, 0f), false);
            kit.Card("CellGlow", kit.Glow(glowTex, new Color(1.5f, 1.4f, 1.2f)), TankW, TankH, new Vector3(x0 + TankW / 2f, TankY0, -0.01f), false);

            // reflections on the front glass
            kit.Card("Glass", kit.Glow(Streaks(), new Color(0.08f, 0.08f, 0.13f)), TankW, TankH, new Vector3(x0 + TankW / 2f, TankY0, -0.18f), false);
        }

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        Texture2D Plain(Color32 c) => new PixelPaint(2, 2).Fill(c).ToTexture(Ctx);

        Texture2D GridLines()
        {
            var p = new PixelPaint(GridW, GridH).Fill(C(16, 18, 40));
            for (int y = 0; y < GridH; y++)
                for (int x = 0; x < GridW; x++)
                    if (x % 10 == 0 || y % 10 == 0) p.Set(x, y, C(28, 32, 64));
            return p.ToTexture(Ctx);
        }

        Texture2D Streaks()
        {
            var p = new PixelPaint(64, 75).Fill(new Color32(0, 0, 0, 0));
            for (int k = 0; k < 3; k++)
            {
                int x0 = 8 + k * 9, w = k == 1 ? 6 : 3;
                for (int y = 0; y < 75; y++)
                    for (int x = 0; x < w; x++)
                        p.Set(x0 + x + y / 3, y, new Color32(255, 255, 255, (byte)(k == 1 ? 120 : 200)));
            }
            return p.ToTexture(Ctx, smooth: true);
        }

        Texture2D Brass()
        {
            var p = new PixelPaint(16, 16).Fill(C(178, 140, 70));
            var r = new System.Random(4);
            p.Map((x, y, c) => r.NextDouble() < 0.12 ? C(150, 112, 56) : y > 13 ? C(220, 186, 110) : c);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D StoneWall()
        {
            var p = new PixelPaint(40, 24).Fill(C(46, 44, 82));
            for (int x = 0; x < 40; x++) { p.Set(x, 0, C(30, 28, 58)); p.Set(x, 12, C(30, 28, 58)); }
            for (int y = 0; y < 12; y++) { p.Set(0, y, C(30, 28, 58)); p.Set(20, y + 12, C(30, 28, 58)); }
            var r = new System.Random(6);
            p.Map((x, y, c) => r.NextDouble() < 0.08 ? C(58, 54, 98) : c);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Planks(Color32 body, Color32 seam)
        {
            var p = new PixelPaint(40, 40).Fill(body);
            var r = new System.Random(3);
            for (int y = 0; y < 40; y++)
                for (int x = 0; x < 40; x++)
                {
                    if (y % 10 == 0) p.Set(x, y, seam);
                    else if (r.NextDouble() < 0.1) p.Set(x, y, PixelPaint.Shade(body, 0.9f));
                    else if (y % 10 == 9) p.Set(x, y, PixelPaint.Shade(body, 1.12f));
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Disc()
        {
            var p = new PixelPaint(40, 40);
            p.Ellipse(20f, 20f, 19f, 19f, C(200, 200, 200));
            p.Ellipse(20f, 20f, 15f, 15f, C(255, 255, 255));
            return p.ToTexture(Ctx, smooth: true);
        }

        Texture2D Flame()
        {
            var p = new PixelPaint(12, 20);
            p.Ellipse(6f, 7f, 5f, 7f, C(220, 44, 52));
            p.Ellipse(6f, 7f, 3.5f, 5.5f, C(255, 220, 100));
            p.Ellipse(6f, 6f, 2f, 3.5f, C(255, 250, 230));
            return p.ToTexture(Ctx, smooth: true);
        }
    }
}
