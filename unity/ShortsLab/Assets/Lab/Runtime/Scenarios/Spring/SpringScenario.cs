using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Three wooden pull-toys on three shelves of a toy workshop, on a winter evening (HD-2D stage, side view).
    /// A yellow marker on every shelf jumps left and right; each toy follows it its own way.
    /// The rules live in SecondOrder; this file is the stage and the drawing.
    ///   before   every toy follows with a lerp: only the speed differs
    ///   after    every toy follows with the same second-order system and its own f, zeta and r
    ///   noclamp  the same three toys at a frequency too high for the tick, without the k2 clamp: they blow up
    /// In manual control, left/right/down move the marker and up switches the set of numbers.
    /// Parameters: sweep (0 three personalities, 1 frequency, 2 damping, 3 response), plot=1 (one toy and its trace over time,
    /// lane picks which), f (frequency for every toy in noclamp), clamp=1 (noclamp with the clamp on),
    /// view=1 (slow drifting camera for the opening), hud=0 (hide the numbers).
    /// The "Hitboxes" switch of the lab hides the numbers too.
    /// </summary>
    public sealed class SpringScenario : Scenario
    {
        public override string Id => "spring";
        public override string[] Variants => new[] { "before", "after", "noclamp" };
        public override float DurationSeconds => 9.5f;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        const float Reach = 0.95f;                      // the marker jumps between -Reach and +Reach
        const float CameraDistance = 14f, Fov = 40f;
        const float ShelfHalf = 3.7f, ShelfThick = 0.2f, ShelfDepth = 0.36f;
        const float WallZ = 2.6f;
        const float ToyScale = 0.68f, WheelRadius = 0.13f;
        const float TraceStep = 2.5f;                   // output pixels per tick in the trace
        const int TraceTicks = 232;

        static readonly float[] RailFromTop = { 740f, 1040f, 1340f }; // output pixels from the top of the frame
        const float BenchFromTop = 1540f;

        static readonly Color Yellow = new Color32(255, 220, 100, 255); // brand yellow #ffdc64
        static readonly Color Red = new Color32(220, 44, 52, 255);      // brand red #dc2c34
        static readonly Color Cream = new Color(0.98f, 0.94f, 0.84f);
        static readonly Color Ink = new Color(0.1f, 0.08f, 0.07f, 0.85f);

        struct Personality
        {
            public string Name;
            public float F, Zeta, R;
            public Personality(string name, float f, float zeta, float r) { Name = name; F = f; Zeta = zeta; R = r; }
        }

        // Each set changes one number between the shelves, except the first.
        static readonly Personality[][] Sets =
        {
            new[] { new Personality("BOUNCY", 2.5f, 0.25f, 0f), new Personality("HEAVY", 0.9f, 1f, 0f), new Personality("WINDS UP", 2f, 0.5f, -2f) },
            new[] { new Personality("LAZY", 0.6f, 0.5f, 0f), new Personality("NORMAL", 1.5f, 0.5f, 0f), new Personality("FAST", 4f, 0.5f, 0f) },
            new[] { new Personality("WOBBLY", 2f, 0.15f, 0f), new Personality("SOFT", 2f, 0.5f, 0f), new Personality("FIRM", 2f, 1f, 0f) },
            new[] { new Personality("WINDS UP", 2f, 0.5f, -2f), new Personality("EASES IN", 2f, 0.5f, 0f), new Personality("SNAPS", 2f, 0.5f, 2f) },
        };
        static readonly float[] LerpRates = { 0.03f, 0.08f, 0.25f };

        int ticks, sweep, view, plotLane, pressTick = -999;
        bool markers, plot, manual, clamp;
        float fast, target = -Reach;
        readonly List<SpringLane> lanes = new List<SpringLane>();
        readonly float[] traceX = new float[TraceTicks], traceY = new float[TraceTicks], traceFrom = new float[TraceTicks];

        Hd2dKit kit;
        Mascot hero;
        readonly Transform[] toys = new Transform[3];
        readonly Transform[,] wheels = new Transform[3, 2];
        readonly float[] railY = new float[3];
        Transform[] flakes;
        Vector3[] flakeSeed;
        Rect window;

        protected override void Setup()
        {
            sweep = Mathf.Clamp(Ctx.Params.GetInt("sweep", 0), 0, Sets.Length - 1);
            view = Ctx.Params.GetInt("view", 0);
            plot = Ctx.Params.GetBool("plot", false);
            plotLane = Mathf.Clamp(Ctx.Params.GetInt("lane", 0), 0, 2);
            markers = Ctx.Params.GetBool("hud", true);
            fast = Ctx.Params.GetFloat("f", 15f);
            clamp = Variant != "noclamp" || Ctx.Params.GetBool("clamp", false);

            for (int i = 0; i < 3; i++) railY[i] = WorldY(RailFromTop[i]);
            BuildLanes();

            kit = new Hd2dKit(Ctx);
            BuildLook();
            BuildRoom();
            BuildShelves();
            BuildToys();
            BuildBench();
        }

        void BuildLanes()
        {
            lanes.Clear();
            for (int i = 0; i < 3; i++)
            {
                float x0 = target;
                if (Variant == "before")
                {
                    float rate = LerpRates[i];
                    lanes.Add(new SpringLane(i == 0 ? "SLOW LERP" : i == 1 ? "LERP" : "FAST LERP", rate, x0));
                    continue;
                }
                var p = Sets[sweep][i];
                float f = Variant == "noclamp" ? fast : p.F;
                lanes.Add(new SpringLane(p.Name, f, p.Zeta, p.R, clamp, x0));
            }
        }

        // ------------------------------------------------------------------ rules

        public override void Tick(float dt)
        {
            ticks++;
            var input = Ctx.Input;
            float before = target;
            if (input.Pressed(LabButton.Left)) { manual = true; target = -Reach; }
            if (input.Pressed(LabButton.Right)) { manual = true; target = Reach; }
            if (input.Pressed(LabButton.Down)) { manual = true; target = 0f; }
            if (input.Pressed(LabButton.Up) && Variant != "before")
            {
                manual = true;
                sweep = (sweep + 1) % Sets.Length;
                SwitchSet();
            }
            if (!manual) target = AutoTarget(ticks);
            if (target != before)
            {
                pressTick = ticks;
                LogLanes(before);
            }

            foreach (var lane in lanes) lane.Step(dt, target);

            int k = ticks % TraceTicks;
            var shown = lanes[plot ? plotLane : 0];
            traceX[k] = target;
            traceY[k] = shown.BlewUp ? float.NaN : shown.Y;
            traceFrom[k] = before != target ? before : (ticks > 1 ? traceFrom[(k + TraceTicks - 1) % TraceTicks] : target);
            if (ticks == Mathf.RoundToInt(DurationSeconds * 60f) - 2) LogLanes(target); // the last full hold, before the next jump
        }

        /// <summary>The marker's path in the recording: wait, then jump every three seconds.</summary>
        static float AutoTarget(int tick)
        {
            if (tick < 30) return -Reach;
            return ((tick - 30) / 180) % 2 == 0 ? Reach : -Reach;
        }

        // New numbers, same positions: each toy keeps where it is.
        void SwitchSet()
        {
            var old = new List<SpringLane>(lanes);
            lanes.Clear();
            for (int i = 0; i < 3; i++)
            {
                var p = Sets[sweep][i];
                var lane = new SpringLane(p.Name, Variant == "noclamp" ? fast : p.F, p.Zeta, p.R, clamp, target);
                if (!old[i].BlewUp) { lane.Spring.Y = old[i].Y; lane.Spring.V = old[i].V; }
                lanes.Add(lane);
            }
        }

        void LogLanes(float from)
        {
            var parts = new List<string>();
            foreach (var lane in lanes)
                parts.Add(lane.BlewUp ? $"{lane.Name} blew up" : $"{lane.Name} overshoot {lane.Overshoot * 100f:F0}% wind-up {lane.WindUp * 100f:F0}%");
            Debug.Log($"[ShortsLab] spring {Variant} sweep {sweep}: tick {ticks}, jump ended at {from:F2}: {string.Join(", ", parts)}");
        }

        // ------------------------------------------------------------------ stage

        static float WorldY(float fromTop)
        {
            float pxPerUnit = LabConst.OutHeight / (2f * CameraDistance * Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad));
            return (LabConst.OutHeight * 0.5f - fromTop) / pxPerUnit;
        }

        void BuildLook()
        {
            var night = new Color(0.07f, 0.06f, 0.08f);
            Ctx.Background = night;
            Ctx.Look.FogColor = new Color(0.16f, 0.12f, 0.1f);
            Ctx.Look.FogStart = 30f;
            Ctx.Look.FogEnd = 80f;
            Ctx.Look.FogMax = 0.3f;
            Ctx.Look.FocusDistance = CameraDistance;
            Ctx.Look.FocusRange = 1.4f;
            Ctx.Look.FocusFalloff = 5f;
            Ctx.Look.BloomThreshold = 0.85f;
            Ctx.Look.BloomIntensity = 0.85f;
            Ctx.Look.Vignette = 0.85f;
            Ctx.Look.Contrast = 1.06f;
            Ctx.Look.Saturation = 1.08f;
            Ctx.Look.Ambient = new Color(0.44f, 0.37f, 0.32f);
            kit.Sun(new Vector3(0.3f, -0.55f, 1f), new Color(1f, 0.86f, 0.66f), 0.55f);
            kit.Point("LampLeft", new Vector3(-1.7f, 2.6f, -0.8f), new Color(1f, 0.8f, 0.5f), 1.5f, 7f);
            kit.Point("LampRight", new Vector3(1.7f, 2.6f, -0.8f), new Color(1f, 0.8f, 0.5f), 1.5f, 7f);
            kit.Point("BenchLamp", new Vector3(0.4f, -1.4f, -2.6f), new Color(1f, 0.84f, 0.6f), 1.1f, 6.5f);
            kit.Point("Window", new Vector3(-1.5f, 0.7f, 2.1f), new Color(0.55f, 0.7f, 1f), 0.7f, 4f);
        }

        void BuildRoom()
        {
            // the back wall: green wallpaper above, wooden panels below
            float wainscot = WorldY(1250f);
            kit.Box("Wallpaper", new Vector3(-9f, wainscot, WallZ), new Vector3(9f, 9f, WallZ + 0.4f), kit.Lit(Wallpaper()), false);
            kit.Box("Panels", new Vector3(-9f, -9f, WallZ - 0.06f), new Vector3(9f, wainscot, WallZ + 0.4f), kit.Lit(Panels()), false);
            kit.Box("Rail", new Vector3(-9f, wainscot - 0.06f, WallZ - 0.12f), new Vector3(9f, wainscot + 0.06f, WallZ), kit.Lit(Wood(C(120, 74, 44))), false);

            // the window, with snow falling outside
            window = new Rect(-2.75f, -0.9f, 2.2f, 3.8f);
            var glass = kit.Unlit(WindowView(), Color.white);
            kit.Card("Window", glass, window.width, window.height, new Vector3(window.center.x, window.y, WallZ - 0.02f), false);
            kit.Box("Sill", new Vector3(window.x - 0.16f, window.y - 0.12f, WallZ - 0.22f), new Vector3(window.xMax + 0.16f, window.y, WallZ), kit.Lit(Wood(C(236, 222, 196))));
            var snow = kit.Unlit(Flake(), Color.white);
            var r = new System.Random(5);
            flakes = new Transform[60];
            flakeSeed = new Vector3[flakes.Length];
            for (int i = 0; i < flakes.Length; i++)
            {
                flakes[i] = kit.Sprite("Flake", snow, Vector3.zero, false, 0.6f + (float)r.NextDouble() * 0.8f).transform;
                flakeSeed[i] = new Vector3((float)r.NextDouble(), (float)r.NextDouble(), 0.25f + (float)r.NextDouble() * 0.5f);
            }

            // toys waiting on small wall shelves, behind the big ones
            var toysOnWall = new[] { kit.Lit(Teddy(), sprite: true), kit.Lit(Blocks(), sprite: true), kit.Lit(Drum(), sprite: true), kit.Lit(Soldier(), sprite: true) };
            var plank = kit.Lit(Wood(C(150, 96, 58)));
            float[] wallShelf = { WorldY(905f), WorldY(1205f) };
            for (int s = 0; s < 2; s++)
            {
                float y = wallShelf[s];
                kit.Box("WallShelf", new Vector3(0.1f, y - 0.08f, WallZ - 0.45f), new Vector3(3.6f, y, WallZ), plank);
                for (int t = 0; t < 3; t++)
                    kit.Sprite("WallToy", toysOnWall[(s * 3 + t) % toysOnWall.Length], new Vector3(0.7f + t * 1.1f + s * 0.3f, y, WallZ - 0.25f), true, 0.9f);
            }

            // two lamps above the shelves
            var shade = kit.Lit(Shade(), sprite: true);
            var bulb = kit.Glow(Radial(), new Color(1.6f, 1.25f, 0.7f, 0.9f));
            var cord = kit.Lit(Plain(C(40, 34, 30)));
            foreach (float x in new[] { -1.7f, 1.7f })
            {
                float y = WorldY(470f);
                kit.Box("Cord", new Vector3(x - 0.015f, y + 0.4f, -0.82f), new Vector3(x + 0.015f, 9f, -0.78f), cord, false);
                kit.Sprite("Shade", shade, new Vector3(x, y, -0.8f), false, 1f);
                kit.Card("Bulb", bulb, 1.5f, 1.5f, new Vector3(x, y - 0.75f, -0.86f), false);
            }
        }

        void BuildShelves()
        {
            var wood = kit.Lit(Wood(C(168, 108, 64)));
            var dark = kit.Lit(Wood(C(110, 68, 40)));
            for (int i = 0; i < 3; i++)
            {
                float y = railY[i];
                kit.Box("Shelf", new Vector3(-ShelfHalf, y - ShelfThick, -ShelfDepth), new Vector3(ShelfHalf, y, ShelfDepth + 0.5f), wood);
                kit.Box("Groove", new Vector3(-ShelfHalf, y - 0.005f, -0.08f), new Vector3(ShelfHalf, y + 0.005f, 0.08f), dark, false);
                foreach (float x in new[] { -2.6f, 2.6f })
                    kit.Box("Bracket", new Vector3(x - 0.07f, y - 0.65f, ShelfDepth), new Vector3(x + 0.07f, y - ShelfThick, WallZ), dark);
            }
        }

        void BuildToys()
        {
            var body = kit.Lit(Duck(), sprite: true);
            var wheel = kit.Lit(Wheel(), sprite: true);
            for (int i = 0; i < 3; i++)
            {
                var root = new GameObject("Toy").transform;
                root.SetParent(Ctx.Root, false);
                toys[i] = root;
                var b = kit.Sprite("Duck", body, Vector3.zero, true, ToyScale).transform;
                b.SetParent(root, false);
                b.localPosition = new Vector3(0f, WheelRadius * 0.9f, 0f);
                for (int w = 0; w < 2; w++)
                {
                    // a wheel card centered on its axle: a holder at the axle, the card half a wheel below it
                    var holder = new GameObject("Axle").transform;
                    holder.SetParent(root, false);
                    holder.localPosition = new Vector3(w == 0 ? -0.27f : 0.27f, WheelRadius, -0.04f);
                    var card = kit.Card("Wheel", wheel, WheelRadius * 2f, WheelRadius * 2f, Vector3.zero, true).transform;
                    card.SetParent(holder, false);
                    card.localPosition = new Vector3(0f, -WheelRadius, 0f);
                    wheels[i, w] = holder;
                }
            }
        }

        void BuildBench()
        {
            float top = WorldY(BenchFromTop);
            kit.Box("Bench", new Vector3(-4.5f, top - 3f, -1.4f), new Vector3(4.5f, top, 0.6f), kit.Lit(Wood(C(136, 88, 52))));
            kit.Box("BenchEdge", new Vector3(-4.5f, top - 0.16f, -1.46f), new Vector3(4.5f, top, -1.4f), kit.Lit(Wood(C(96, 60, 36))));
            kit.Box("ButtonBase", new Vector3(1.32f, top, -0.75f), new Vector3(1.68f, top + 0.12f, -0.45f), kit.Lit(Plain(C(236, 222, 196))));
            kit.Box("Button", new Vector3(1.4f, top + 0.12f, -0.68f), new Vector3(1.6f, top + 0.2f, -0.52f), kit.Emissive(Plain(C(220, 44, 52)), new Color(0.35f, 0.05f, 0.05f)));
            kit.Sprite("Mallet", kit.Lit(Mallet(), sprite: true), new Vector3(-2.3f, top, -0.5f), true, 0.8f);
            kit.Sprite("Spool", kit.Lit(Spool(), sprite: true), new Vector3(-1.3f, top, -0.3f), true, 0.8f);
            kit.Sprite("Jar", kit.Lit(Jar(), sprite: true), new Vector3(-0.4f, top, -0.2f), true, 0.8f);

            hero = new Mascot(Ctx, "Hero", MascotLook.Hero(), 0, 0.0094f);
            var skin = kit.Emissive(kit.White, new Color(0.3f, 0.28f, 0.26f));
            skin.SetFloat("_SpriteNormal", 1f);
            hero.UseInStage(skin, -0.6f);
        }

        // ------------------------------------------------------------------ drawing

        public override void SyncVisuals()
        {
            Aim();
            for (int i = 0; i < 3; i++)
            {
                bool shown = !plot || i == 0;
                var lane = lanes[plot ? plotLane : i];
                bool visible = shown && !lane.BlewUp && Mathf.Abs(lane.Y) < 8f;
                toys[i].gameObject.SetActive(visible);
                if (!visible) continue;
                toys[i].localPosition = new Vector3(lane.Y, railY[i], 0f);
                // top-heavy toy: the body lags behind when it moves, so it leans against the motion
                toys[i].localRotation = Quaternion.Euler(0f, 0f, Mathf.Clamp(lane.V * 1.5f, -25f, 25f));
                for (int w = 0; w < 2; w++) wheels[i, w].localRotation = Quaternion.Euler(0f, 0f, -lane.Y / WheelRadius * Mathf.Rad2Deg);
            }

            float t = ticks / 60f;
            for (int i = 0; i < flakes.Length; i++)
            {
                var s = flakeSeed[i];
                float x = window.x + 0.1f + Mathf.Repeat(s.x + Mathf.Sin(t * 0.8f + i) * 0.03f + t * 0.02f, 1f) * (window.width - 0.2f);
                float y = window.yMax - 0.15f - Mathf.Repeat(s.y + t * s.z * 0.3f, 1f) * (window.height - 0.3f);
                flakes[i].localPosition = new Vector3(x, y, WallZ - 0.05f);
            }

            PoseHero();
        }

        void Aim()
        {
            var cam = Ctx.Camera;
            cam.fieldOfView = Fov;
            Vector3 pos = new Vector3(0f, 0f, -CameraDistance);
            Vector3 look = Vector3.zero;
            if (view == 1)
            {
                // the opening: a slow drift past the shelves, so the room shows its depth
                float k = Mathf.SmoothStep(0f, 1f, ticks / (DurationSeconds * 60f));
                pos = new Vector3(Mathf.Lerp(-0.9f, 0.9f, k), Mathf.Lerp(-0.5f, 0.3f, k), -CameraDistance + 0.3f);
                look = new Vector3(Mathf.Lerp(-0.3f, 0.3f, k), 0f, 0f);
            }
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(look - pos);
            Ctx.Look.FocusDistance = Vector3.Distance(pos, look);
        }

        // The mascot stands at the bench and presses the red button whenever the marker jumps.
        void PoseHero()
        {
            int since = ticks - pressTick;
            float punch = since < 20 ? Mathf.Sin(since / 20f * Mathf.PI) : -1f;
            hero.Apply(new MascotPose
            {
                X = 2.05f,
                FeetY = WorldY(BenchFromTop),
                Side = -1,
                Punch = punch,
                Frame = ticks,
            });
        }

        public override void DrawHud(DebugDraw d)
        {
            for (int i = 0; i < 60; i++) // darken the bottom, where the captions go
                d.Fill(new Rect(0f, i * 8f, LabConst.OutWidth, 8f), new Color(0.04f, 0.03f, 0.03f, 0.55f * (1f - i / 60f)));
            if (!markers || !Ctx.ShowDebug) return;

            if (plot) DrawTrace(d);
            for (int i = 0; i < 3; i++)
            {
                if (plot && i > 0) break;
                DrawLane(d, i, lanes[plot ? plotLane : i]);
            }
        }

        void DrawLane(DebugDraw d, int shelf, SpringLane lane)
        {
            Vector3 railLeft = Ctx.Camera.WorldToScreenPoint(new Vector3(-ShelfHalf, railY[shelf], -ShelfDepth));
            Vector3 mark = Ctx.Camera.WorldToScreenPoint(new Vector3(target, railY[shelf], -ShelfDepth));
            float railTop = mark.y;

            // the marker: a yellow arrow on the shelf's front edge and a dotted line up through the toy
            for (int k = 0; k < 7; k++)
                d.Fill(new Rect(mark.x - (7 - k) * 3.5f, railTop - 4f + k * 4.5f, (7 - k) * 7f, 4.5f), Yellow);
            for (int k = 0; k < 9; k++)
                d.Fill(new Rect(mark.x - 3f, railTop + 30f + k * 18f, 6f, 9f), new Color(Yellow.r, Yellow.g, Yellow.b, 0.75f));

            // numbers above the toy, on the right (the left stays free for the video's labels)
            float top = railTop + 196f;
            float left = Mathf.Max(40f, railLeft.x + 20f);
            var parts = Numbers(lane);
            float w = 0f;
            foreach (var p in parts) w += HudFont.Width(p.Key, 5f) + 20f;
            float x = LabConst.OutWidth - 40f - w + 20f;
            d.Fill(new Rect(x - 10f, top - 7f, w, 44f), Ink);
            foreach (var p in parts)
            {
                HudFont.Draw(d, p.Key, x, top + 2f, 5f, p.Value);
                x += HudFont.Width(p.Key, 5f) + 20f;
            }

            // the toy's name and what it did since the last jump, on the shelf's front
            float y = railTop - 33f;
            HudFont.Draw(d, lane.Name, left, y, 5f, lane.BlewUp ? Red : Cream);
            float after = left + HudFont.Width(lane.Name, 5f) + 30f;
            string over = lane.BlewUp ? "BLEW UP" : "OVERSHOOT " + Pct(lane.Overshoot);
            HudFont.Draw(d, over, after, y, 5f, lane.BlewUp || lane.Overshoot > 0.005f ? Yellow : Cream);
            if (lane.Spring != null && lane.R < 0f && !lane.BlewUp)
            {
                string wind = "WRONG WAY " + Pct(lane.WindUp);
                HudFont.Draw(d, wind, LabConst.OutWidth - 40f - HudFont.Width(wind, 5f), y, 5f, lane.WindUp > 0.005f ? Yellow : Cream);
            }
        }

        // Text pieces of the numbers line; the number this set changes is yellow.
        List<KeyValuePair<string, Color>> Numbers(SpringLane lane)
        {
            var list = new List<KeyValuePair<string, Color>>();
            if (lane.Lerp != null)
            {
                list.Add(new KeyValuePair<string, Color>("RATE " + Num(lane.Lerp.Rate), Yellow));
                return list;
            }
            bool noclamp = Variant == "noclamp";
            list.Add(new KeyValuePair<string, Color>(Num(lane.F) + " HZ", sweep == 1 || noclamp ? Yellow : Cream));
            list.Add(new KeyValuePair<string, Color>("DAMP " + Num(lane.Zeta), sweep == 2 ? Yellow : Cream));
            list.Add(new KeyValuePair<string, Color>("RESP " + Num(lane.R), sweep == 3 ? Yellow : Cream));
            return list;
        }

        // The last seconds of the shown toy, falling down below its shelf: newest at the top.
        void DrawTrace(DebugDraw d)
        {
            float top = LabConst.OutHeight - 830f, bottom = LabConst.OutHeight - 1450f;
            d.Fill(new Rect(30f, bottom - 10f, LabConst.OutWidth - 60f, top - bottom + 20f), Ink);
            HudFont.Draw(d, "TIME", 52f, bottom + 18f, 5f, Cream);
            for (int k = 0; k < 4; k++) d.Fill(new Rect(150f - k * 4f, bottom + 18f + k * 6f, 8f + k * 8f, 6f), Cream); // an arrow pointing down
            HudFont.Draw(d, "POSITION", LabConst.OutWidth - 52f - HudFont.Width("POSITION", 5f), top - 38f, 5f, Cream);

            int count = Mathf.Min(ticks, TraceTicks);
            for (int a = 0; a < count; a++)
            {
                int k = (ticks - a + TraceTicks * 4) % TraceTicks;
                float y = top - a * TraceStep;
                if (y < bottom) break;
                float tx = Column(traceX[k]);
                d.Fill(new Rect(tx - 10f, y - 3f, 20f, 6f), new Color(Yellow.r, Yellow.g, Yellow.b, 0.85f));
                if (float.IsNaN(traceY[k])) continue;
                float lo = Mathf.Min(traceFrom[k], traceX[k]) - 0.01f, hi = Mathf.Max(traceFrom[k], traceX[k]) + 0.01f;
                bool outside = traceY[k] < lo || traceY[k] > hi;
                float py = Column(traceY[k]);
                if (py < 40f || py > LabConst.OutWidth - 40f) continue;
                d.Fill(new Rect(py - 5f, y - 4f, 10f, 8f), outside ? Red : Color.white);
            }
        }

        float Column(float x) => Ctx.Camera.WorldToScreenPoint(new Vector3(x, railY[0], 0f)).x;

        static string Num(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        static string Pct(float v) => Mathf.RoundToInt(Mathf.Max(0f, v) * 100f).ToString(CultureInfo.InvariantCulture) + "%";

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        Texture2D Plain(Color32 c) => new PixelPaint(2, 2).Fill(c).ToTexture(Ctx);

        Texture2D Wood(Color32 body)
        {
            var p = new PixelPaint(32, 16).Fill(body);
            var r = new System.Random(body.r + body.g);
            p.Map((x, y, c) =>
            {
                float grain = Mathf.Sin(x * 0.45f + Mathf.Sin(y * 0.9f) * 1.6f);
                double n = r.NextDouble();
                if (grain > 0.82f) return PixelPaint.Shade(c, 0.86f);
                return n < 0.08 ? PixelPaint.Shade(c, 1.08f) : c;
            });
            p.Rect(0, 15, 32, 1, PixelPaint.Shade(body, 1.15f));
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Wallpaper()
        {
            var p = new PixelPaint(24, 24).Fill(C(60, 92, 70));
            p.Rect(0, 0, 2, 24, C(78, 112, 84));
            p.Rect(12, 0, 1, 24, C(52, 80, 62));
            // little cream sprigs
            p.Set(6, 6, C(206, 196, 160)); p.Set(5, 7, C(206, 196, 160)); p.Set(7, 7, C(206, 196, 160)); p.Set(6, 8, C(176, 160, 120));
            p.Set(18, 18, C(206, 196, 160)); p.Set(17, 19, C(206, 196, 160)); p.Set(19, 19, C(206, 196, 160)); p.Set(18, 20, C(176, 160, 120));
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Panels()
        {
            var p = new PixelPaint(40, 40).Fill(C(122, 78, 48));
            p.Rect(0, 0, 40, 2, C(92, 56, 34));
            p.Rect(0, 0, 2, 40, C(92, 56, 34));
            p.Rect(4, 4, 32, 32, C(132, 86, 54));
            p.Rect(4, 35, 32, 1, C(154, 104, 66));
            p.Rect(4, 4, 32, 1, C(100, 62, 38));
            return p.ToTexture(Ctx, repeat: true);
        }

        // The view through the window: a snowy village on a hill at dusk, and the window frame.
        Texture2D WindowView()
        {
            const int w = 110, h = 190;
            var p = new PixelPaint(w, h);
            for (int y = 0; y < h; y++)
            {
                float k = y / (float)h;
                var sky = Color.Lerp(new Color(0.2f, 0.26f, 0.48f), new Color(0.06f, 0.07f, 0.2f), k);
                for (int x = 0; x < w; x++) p.Set(x, y, sky);
            }
            var r = new System.Random(8);
            for (int i = 0; i < 26; i++) p.Set(r.Next(w), 110 + r.Next(80), C(230, 232, 255));
            for (int x = 0; x < w; x++)
            {
                int hill = 40 + Mathf.RoundToInt(Mathf.Sin(x * 0.05f) * 8f + Mathf.Sin(x * 0.13f) * 3f);
                for (int y = 0; y < hill; y++) p.Set(x, y, y > hill - 3 ? C(236, 240, 250) : C(170, 184, 214));
            }
            // houses with snowy roofs and warm windows
            int[] hx = { 14, 40, 70, 92 };
            for (int i = 0; i < hx.Length; i++)
            {
                int bx = hx[i], by = 34 + (i % 2) * 6, bw = 14, bh = 12;
                p.Rect(bx, by, bw, bh, C(70, 56, 66));
                for (int k = 0; k < 6; k++) p.Rect(bx - 2 + k, by + bh + k, bw + 4 - k * 2, 1, C(240, 244, 252));
                p.Rect(bx + 4, by + 4, 3, 3, C(255, 220, 100));
                p.Rect(bx + 9, by + 4, 3, 3, C(255, 220, 100));
            }
            // the frame: cream wood with a cross
            var frame = C(236, 222, 196);
            var frameDark = C(196, 176, 146);
            p.Rect(0, 0, w, 6, frame); p.Rect(0, h - 6, w, 6, frame);
            p.Rect(0, 0, 6, h, frame); p.Rect(w - 6, 0, 6, h, frame);
            p.Rect(w / 2 - 2, 0, 5, h, frame);
            p.Rect(0, h / 2 - 2, w, 5, frame);
            p.Rect(6, h - 7, w - 12, 1, frameDark);
            p.Rect(6, h / 2 - 3, w - 12, 1, frameDark);
            // snow piled in the corners of the panes
            for (int k = 0; k < 5; k++) { p.Rect(6, 6 + k, 12 - k * 2, 1, C(240, 244, 252)); p.Rect(w / 2 + 3, 6 + k, 12 - k * 2, 1, C(240, 244, 252)); }
            return p.ToTexture(Ctx);
        }

        Texture2D Flake()
        {
            var p = new PixelPaint(3, 3);
            p.Set(1, 0, C(255, 255, 255)); p.Set(0, 1, C(255, 255, 255)); p.Set(1, 1, C(255, 255, 255)); p.Set(2, 1, C(255, 255, 255)); p.Set(1, 2, C(255, 255, 255));
            return p.ToTexture(Ctx);
        }

        Texture2D Radial()
        {
            var p = new PixelPaint(32, 32);
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float dx = (x - 15.5f) / 16f, dy = (y - 15.5f) / 16f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    p.Set(x, y, new Color(1f, 1f, 1f, a * a));
                }
            return p.ToTexture(Ctx, smooth: true);
        }

        // A green enamel lamp shade, open at the bottom.
        Texture2D Shade()
        {
            var p = new PixelPaint(40, 24);
            for (int y = 0; y < 20; y++)
            {
                float k = y / 19f;
                int half = Mathf.RoundToInt(Mathf.Lerp(19f, 5f, k * k));
                p.Rect(20 - half, y + 4, half * 2, 1, y < 3 ? C(236, 222, 196) : C(58, 110, 76));
            }
            p.Rect(17, 22, 6, 2, C(196, 170, 110));
            p.Ellipse(20f, 3f, 7f, 3f, C(255, 236, 170));
            p.Outline(C(28, 44, 32));
            return p.ToTexture(Ctx);
        }

        // The pull-toy: a wooden duck on a green plank. The wheels are separate cards.
        Texture2D Duck()
        {
            var p = new PixelPaint(64, 56);
            var wood = C(240, 216, 170);
            var woodDark = C(206, 172, 120);
            p.Rect(4, 0, 56, 7, C(70, 120, 78));
            p.Rect(4, 6, 56, 1, C(104, 156, 104));
            p.Ellipse(30f, 21f, 22f, 14f, wood);           // body
            p.Ellipse(14f, 27f, 10f, 9f, wood);            // tail end, lifted
            p.Rect(6, 28, 6, 6, wood);
            p.Ellipse(45f, 40f, 9f, 9f, wood);             // head
            p.Rect(40, 26, 9, 10, wood);                   // neck
            p.Ellipse(29f, 22f, 12f, 7f, C(84, 140, 92));  // wing
            p.Line(20, 22, 38, 22, C(62, 110, 72));
            p.Rect(53, 38, 9, 4, C(220, 44, 52));          // beak
            p.Rect(53, 37, 7, 1, C(170, 30, 40));
            p.Rect(46, 42, 3, 3, C(30, 24, 22));           // eye
            p.Set(47, 44, C(255, 255, 255));
            p.Map((x, y, c) => c.Equals(wood) && y < 14 ? woodDark : c);
            p.Rect(26, 7, 3, 4, C(110, 68, 40));          // the peg that holds the duck on its plank
            p.Rect(36, 7, 3, 4, C(110, 68, 40));
            p.Outline(C(60, 38, 26));
            return p.ToTexture(Ctx);
        }

        Texture2D Wheel()
        {
            var p = new PixelPaint(16, 16);
            p.Ellipse(8f, 8f, 7.5f, 7.5f, C(220, 44, 52));
            p.Ellipse(8f, 8f, 4.5f, 4.5f, C(180, 30, 40));
            p.Ellipse(8f, 8f, 2f, 2f, C(240, 222, 186));
            p.Rect(7, 1, 2, 4, C(240, 222, 186)); // a spoke, so the turning shows
            p.Outline(C(60, 24, 24));
            return p.ToTexture(Ctx);
        }

        Texture2D Teddy()
        {
            var p = new PixelPaint(36, 44);
            var fur = C(178, 120, 74);
            p.Ellipse(18f, 12f, 11f, 11f, fur);
            p.Ellipse(18f, 30f, 9f, 8f, fur);
            p.Ellipse(10f, 37f, 3.5f, 3.5f, fur);
            p.Ellipse(26f, 37f, 3.5f, 3.5f, fur);
            p.Ellipse(18f, 27f, 4f, 3f, C(236, 206, 160));
            p.Set(15, 31, C(30, 22, 20)); p.Set(21, 31, C(30, 22, 20)); p.Rect(17, 28, 2, 1, C(30, 22, 20));
            p.Ellipse(18f, 11f, 6f, 6f, C(214, 168, 116));
            p.Rect(13, 20, 10, 2, C(220, 44, 52)); // bow tie ribbon
            p.Outline(C(64, 40, 28));
            return p.ToTexture(Ctx);
        }

        Texture2D Blocks()
        {
            var p = new PixelPaint(40, 36);
            void Block(int x, int y, Color32 c)
            {
                p.Rect(x, y, 16, 16, c);
                p.Rect(x + 3, y + 3, 10, 10, PixelPaint.Shade(c, 1.15f));
                p.Rect(x + 6, y + 5, 4, 6, PixelPaint.Shade(c, 0.6f));
            }
            Block(2, 0, C(84, 140, 92));
            Block(20, 0, C(236, 214, 160));
            Block(11, 17, C(220, 44, 52));
            p.Outline(C(60, 40, 30));
            return p.ToTexture(Ctx);
        }

        Texture2D Drum()
        {
            var p = new PixelPaint(34, 30);
            p.Rect(3, 0, 28, 24, C(220, 44, 52));
            p.Ellipse(17f, 24f, 14f, 5f, C(240, 232, 214));
            for (int x = 3; x < 31; x += 6) p.Line(x, 2, x + 3, 21, C(255, 220, 100));
            p.Rect(3, 0, 28, 3, C(236, 214, 160));
            p.Rect(3, 19, 28, 2, C(236, 214, 160));
            p.Outline(C(70, 26, 26));
            return p.ToTexture(Ctx);
        }

        Texture2D Soldier()
        {
            var p = new PixelPaint(20, 50);
            p.Rect(5, 0, 4, 14, C(40, 44, 70));
            p.Rect(11, 0, 4, 14, C(40, 44, 70));
            p.Rect(4, 14, 12, 16, C(220, 44, 52));
            p.Rect(4, 22, 12, 2, C(255, 220, 100));
            p.Ellipse(10f, 34f, 5f, 5f, C(255, 214, 170));
            p.Rect(5, 38, 10, 10, C(30, 30, 40));
            p.Set(8, 34, C(30, 22, 20)); p.Set(12, 34, C(30, 22, 20));
            p.Outline(C(40, 30, 30));
            return p.ToTexture(Ctx);
        }

        Texture2D Mallet()
        {
            var p = new PixelPaint(40, 20);
            p.Rect(2, 2, 26, 4, C(200, 160, 110));
            p.Rect(26, 0, 12, 14, C(150, 100, 60));
            p.Rect(26, 12, 12, 2, C(176, 124, 80));
            p.Outline(C(60, 40, 26));
            return p.ToTexture(Ctx);
        }

        Texture2D Spool()
        {
            var p = new PixelPaint(20, 24);
            p.Rect(2, 0, 16, 3, C(200, 160, 110));
            p.Rect(2, 21, 16, 3, C(200, 160, 110));
            p.Rect(4, 3, 12, 18, C(84, 140, 92));
            for (int y = 4; y < 21; y += 3) p.Rect(4, y, 12, 1, C(104, 160, 108));
            p.Outline(C(50, 40, 30));
            return p.ToTexture(Ctx);
        }

        Texture2D Jar()
        {
            var p = new PixelPaint(20, 36);
            p.Rect(3, 0, 14, 18, C(170, 200, 210));
            p.Rect(5, 2, 3, 14, C(214, 232, 238));
            p.Line(6, 17, 4, 33, C(200, 160, 110), 2);
            p.Line(10, 17, 10, 35, C(200, 160, 110), 2);
            p.Line(14, 17, 16, 32, C(200, 160, 110), 2);
            p.Rect(3, 32, 3, 3, C(220, 44, 52));
            p.Rect(9, 34, 3, 2, C(84, 140, 92));
            p.Rect(15, 31, 3, 3, C(255, 220, 100));
            p.Outline(C(50, 50, 60));
            return p.ToTexture(Ctx);
        }
    }
}
