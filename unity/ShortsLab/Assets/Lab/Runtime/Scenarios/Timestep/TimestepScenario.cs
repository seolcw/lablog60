using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// The same jump on computers with different frame rates, inside a clock tower (HD-2D stage). The rules live in Jumper.
    ///   before   one physics step per frame: at 30 FPS the jump is too low to reach the bell
    ///   after    fixed steps of 1/60 s: 30, 60 and 144 FPS all jump equally high
    ///   freeze   both versions skip 250 ms in mid-air: one giant step falls through the floor, 15 small ones land on it
    /// Parameters: hud (0 hides the step marks and numbers, like debug=0), view (1 moves in: on the 30 and 60 FPS bells,
    /// or on the fixed version in freeze), bank (1 runs at 1/12 speed and shows how each computer saves up and spends its time).
    /// </summary>
    public sealed class TimestepScenario : Scenario
    {
        public override string Id => "timestep";
        public override string[] Variants => new[] { "before", "after", "freeze" };
        public override float DurationSeconds => showBank ? 10f : Variant == "freeze" ? 5.2f : 4.6f;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        const float BodyHeight = Mascot.HeightDots * Hd2dKit.Dot;
        const float BellReach = 1.98f;                 // how high the feet must get for the head to hit the bell
        const float BellLip = BodyHeight + BellReach;
        const float BellH = 40 * Hd2dKit.Dot;
        const int FirstPress = 40, Period = 80, FreezePeriod = 150;
        const int FreezeAfter = 19, FreezeTicks = 15;  // the freeze starts just past the top of the jump
        const int LandTicks = 9, RingTicks = 14, SwingTicks = 70;

        sealed class Lane
        {
            public Machine Pc;
            public string Name;
            public float X;
            public Mascot Body;
            public Transform Bell, Ring;
            public Light Light;
            public int RangAt = -999, LandedAt = -999;
            public bool WasGrounded = true, Rung;
            public double LongFrame; // the frame after a freeze, kept on screen until the next jump
            public int LongSteps, LongAt;
            public float FrozenHeight;
            public readonly List<float> Path = new List<float>(); // feet after each step of the long frame
        }

        struct Spinner { public Transform T; public Vector3 Center; public float Half, DegreesPerTick, Start; }
        struct Mote { public Transform T; public Vector3 P; public float Phase; }

        readonly List<Lane> lanes = new List<Lane>();
        readonly List<Spinner> spinners = new List<Spinner>();
        readonly List<Mote> motes = new List<Mote>();
        Transform secondHand;
        Hd2dKit kit;
        bool freeze, hud, close, showBank;
        int ticks, pressedAt = -999;

        protected override void Setup()
        {
            freeze = Variant == "freeze";
            hud = Ctx.Params.GetBool("hud", true);
            close = Ctx.Params.GetInt("view", 0) == 1;
            showBank = Ctx.Params.GetBool("bank", false);
            kit = new Hd2dKit(Ctx);

            // A long lens pointed at the wall: the lanes stay parallel, so heights can be compared across them.
            const float fov = 26f;
            float unitsHigh = freeze ? (close ? 8.4f : 13f) : close ? 7.2f : 11.6f;
            float dist = unitsHigh / 2f / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            var target = freeze ? (close ? new Vector3(1.75f, 1.85f, 0f) : new Vector3(0f, 0.85f, 0f))
                : close ? new Vector3(-0.85f, 3.1f, 0f) : new Vector3(0f, 2.05f, 0f);
            var rot = Quaternion.Euler(4f, 0f, 0f);
            Ctx.Camera.fieldOfView = fov;
            Ctx.Camera.transform.rotation = rot;
            Ctx.Camera.transform.position = target - rot * Vector3.forward * dist;
            Ctx.Background = new Color(0.07f, 0.03f, 0.05f);
            Ctx.Look.FocusDistance = dist;
            Ctx.Look.FocusRange = 1.4f;
            Ctx.Look.FocusFalloff = 9f;
            Ctx.Look.BloomThreshold = 0.95f;
            Ctx.Look.BloomIntensity = 0.45f;
            Ctx.Look.FogColor = new Color(0.3f, 0.16f, 0.2f);
            Ctx.Look.FogStart = dist + 2f;
            Ctx.Look.FogEnd = dist + 22f;
            Ctx.Look.FogMax = 0.35f;
            Ctx.Look.Vignette = 0.8f;
            Ctx.Look.Ambient = new Color(0.44f, 0.4f, 0.44f);

            if (freeze)
            {
                AddLane(new Machine(60, false), "1 STEP/FRAME", -1.6f);
                AddLane(new Machine(60, true), "FIXED STEPS", 1.6f);
            }
            else
            {
                bool isFixed = Variant == "after";
                AddLane(new Machine(30, isFixed), "30 FPS", -2.2f); // off center, to leave room for the step marks
                AddLane(new Machine(60, isFixed), "60 FPS", -0.2f);
                AddLane(new Machine(144, isFixed), "144 FPS", 1.8f);
            }
            BuildStage();
        }

        // ------------------------------------------------------------------ script and rules

        public override void BuildScript(ScriptedInput s)
        {
            int period = freeze ? FreezePeriod : Period;
            for (int t = FirstPress; t < DurationSeconds * LabConst.Fps - 40f; t += period)
                s.Tap(LabButton.Jump, t * LabConst.Dt);
        }

        public override void Tick(float dt)
        {
            bool ready = lanes.TrueForAll(l => l.Pc.Game.Grounded || l.Pc.Game.Height < -Jumper.FloorThickness);
            if (Ctx.Input.Pressed(LabButton.Jump) && ready)
            {
                pressedAt = ticks;
                foreach (var l in lanes) { l.Pc.Game.QueueJump(); l.Rung = false; l.LongFrame = 0.0; }
            }
            if (freeze && ticks == pressedAt + FreezeAfter)
                foreach (var l in lanes) { l.Pc.Freeze(FreezeTicks); l.FrozenHeight = l.Pc.Game.Height; }

            foreach (var l in lanes)
            {
                if (showBank) l.Pc.Advance(1);
                else l.Pc.Advance();
                var g = l.Pc.Game;
                if (freeze && g.FrameTime > 0.1) KeepLongFrame(l);
                if (!g.Grounded && !l.Rung && g.Peak >= BellReach) { l.Rung = true; l.RangAt = ticks; }
                if (g.Grounded && !l.WasGrounded) l.LandedAt = ticks;
                l.WasGrounded = g.Grounded;
            }
            ticks++;
        }

        void KeepLongFrame(Lane l)
        {
            l.LongFrame = l.Pc.Game.FrameTime;
            l.LongSteps = l.Pc.Game.StepsInFrame;
            l.LongAt = ticks;
            l.Path.Clear();
            l.Path.AddRange(l.Pc.Game.Path);
        }

        // ------------------------------------------------------------------ actors

        void AddLane(Machine pc, string name, float x)
        {
            var lane = new Lane { Pc = pc, Name = name, X = x };
            lane.Body = new Mascot(Ctx, "Hero" + lanes.Count, MascotLook.Hero(), 0, Hd2dKit.Dot, lanes.Count);
            lane.Body.UseInStage(kit.Lit(kit.White, sprite: true), 0f);
            lanes.Add(lane);
            if (freeze) return; // no bells: this one is about the floor
            lane.Bell = kit.Sprite("Bell", kit.Lit(BellTexture(), sprite: true), Vector3.zero).transform;
            lane.Ring = kit.Card("Ring", kit.Glow(RingTexture(), new Color(1.5f, 1.25f, 0.6f)), 1f, 1f, Vector3.zero, false).transform;
            lane.Light = kit.Point("BellLight", new Vector3(x, BellLip + 0.2f, -1.2f), new Color(1f, 0.9f, 0.6f), 0f, 3.5f);
        }

        public override void SyncVisuals()
        {
            foreach (var l in lanes)
            {
                var g = l.Pc.Game;
                int sinceLand = ticks - 1 - l.LandedAt;
                l.Body.Apply(new MascotPose
                {
                    X = l.X,
                    FeetY = Mathf.Max(g.Height, -20f),
                    Side = 1,
                    Punch = -1f,
                    Air = !g.Grounded,
                    Vy = g.Velocity,
                    Crouch = g.Grounded && sinceLand < LandTicks ? 1f - sinceLand / (float)LandTicks : 0f,
                    Frame = ticks,
                });
                if (l.Bell != null) SyncBell(l, ticks - 1 - l.RangAt);
            }

            foreach (var s in spinners)
            {
                var rot = Quaternion.Euler(0f, 0f, s.Start + ticks * s.DegreesPerTick);
                s.T.localRotation = rot;
                s.T.localPosition = s.Center - rot * new Vector3(0f, s.Half, 0f);
            }

            // The second hand moves once per second and shakes a little when it stops.
            int part = ticks % 60;
            float jolt = part < 8 ? Mathf.Sin(part * 0.8f) * (1f - part / 8f) * 2f : 0f;
            secondHand.localRotation = Quaternion.Euler(0f, 0f, 130f - ticks / 60 * 6f + jolt);

            float t = ticks * LabConst.Dt;
            foreach (var m in motes)
                m.T.localPosition = new Vector3(m.P.x + 0.2f * Mathf.Sin(t * 0.7f + m.Phase), Mathf.Repeat(m.P.y - t * 0.12f, 6f) - 0.2f, m.P.z);
        }

        /// <summary>The bell hangs from its top. `since` is the number of ticks since the head hit it.</summary>
        void SyncBell(Lane l, int since)
        {
            float swing = since >= 0 && since < SwingTicks ? 22f * Mathf.Sin(since * 0.32f) * (1f - since / (float)SwingTicks) : 0f;
            var rot = Quaternion.Euler(0f, 0f, swing);
            l.Bell.localRotation = rot;
            l.Bell.localPosition = new Vector3(l.X, BellLip + BellH, 0.12f) - rot * new Vector3(0f, BellH, 0f);

            bool ring = since >= 0 && since < RingTicks;
            l.Ring.gameObject.SetActive(ring);
            l.Light.intensity = ring ? 1.3f * (1f - since / (float)RingTicks) : 0f;
            float size = 0.9f + Mathf.Max(since, 0) * 0.09f;
            l.Ring.localPosition = new Vector3(l.X, BellLip + BellH * 0.45f - size / 2f, -0.1f);
            l.Ring.localScale = new Vector3(size, size, 1f);
        }

        // ------------------------------------------------------------------ HUD

        static readonly Color Yellow = new Color32(255, 220, 100, 255); // brand yellow #ffdc64
        static readonly Color Red = new Color32(220, 44, 52, 255);      // brand red #dc2c34
        static readonly Color Ink = new Color(0.07f, 0.04f, 0.07f, 0.88f);
        static readonly Color Pale = new Color(0.95f, 0.93f, 0.9f);
        static readonly Color Dim = new Color(0.52f, 0.46f, 0.5f);

        public override void DrawHud(DebugDraw d)
        {
            // Darken the bottom of the frame, where the captions go.
            for (int i = 0; i < 10; i++)
                d.Fill(new Rect(0f, i * 44f, LabConst.OutWidth, 44f), new Color(0.05f, 0.02f, 0.04f, 0.7f * (1f - i / 10f)));

            bool marks = hud && Ctx.ShowDebug;
            foreach (var l in lanes)
            {
                // Name on the front of the floor beam.
                var sign = ToScreen(l.X, -Jumper.FloorThickness * 0.5f, -0.6f);
                if (!close || freeze) Plate(d, l.Name, new Vector2(sign.x, sign.y - 18f), freeze ? 6f : 7f, freeze && !l.Pc.Game.Fixed ? Red : Yellow);
                if (marks && !freeze && !showBank) DrawClimb(d, l);
                if (marks && !close && !showBank) DrawFrameTime(d, l);
                if (marks && close && freeze && l.Pc.Game.Fixed) DrawFall(d, l);
                if (l.Pc.Frozen) Plate(d, "FROZEN", ToScreen(l.X, l.Pc.Game.Height - 0.36f), 6f, Pale);
            }
            if (showBank) DrawBanks(d);
        }

        /// <summary>Where the feet were after each small step of the long frame. The marks appear one after the other.</summary>
        void DrawFall(DebugDraw d, Lane l)
        {
            if (l.LongFrame <= 0.0) return;
            float x0 = ToScreen(l.X + 0.7f, 0f).x, x1 = ToScreen(l.X + 1.3f, 0f).x;
            float top = ToScreen(l.X, l.FrozenHeight + 0.12f).y, bottom = ToScreen(l.X, 0f).y;
            d.Fill(new Rect(x0, bottom - 6f, x1 - x0, top - bottom + 6f), Ink);
            int shown = Mathf.Min(ticks - l.LongAt, l.Path.Count);
            for (int i = 0; i < shown; i++)
                d.Fill(new Rect(x0 + 8f, ToScreen(l.X, l.Path[i]).y - 3f, x1 - x0 - 16f, 6f), Yellow);
            Plate(d, "STEP " + shown + "/" + l.LongSteps, new Vector2((x0 + x1) / 2f, top + 18f), 7f, Yellow); // it stands for the last few
        }

        /// <summary>The bank of each computer: full steps in yellow, what is still being saved in grey, and a count of all steps so far.</summary>
        void DrawBanks(DebugDraw d)
        {
            const float left = 60f, barX = 330f, barW = 480f, barH = 84f, full = 0.04f; // seconds across the bar
            d.Fill(new Rect(30f, 690f, 1020f, 500f), new Color(Ink.r, Ink.g, Ink.b, 0.96f));
            for (int n = 0; n < lanes.Count; n++)
            {
                var l = lanes[n];
                var g = l.Pc.Game;
                float y = 1060f - n * 150f;
                HudFont.Draw(d, l.Name, left, y + 22f, 8f, Pale);
                d.Fill(new Rect(barX, y, barW, barH), new Color(0.2f, 0.15f, 0.19f));
                float stepW = (float)Jumper.Step / full * barW;
                bool justSaved = l.Pc.UnitsSinceFrame < 2; // the frame time goes in grey first, then the steps are spent
                for (int i = 0; i < g.StepsInFrame; i++)
                    d.Fill(new Rect(barX + i * stepW, y, stepW - (justSaved ? 0f : 5f), barH), justSaved ? Dim : Yellow);
                if (g.Unspent > 0.0005)
                    d.Fill(new Rect(barX + g.StepsInFrame * stepW, y, (float)g.Unspent / full * barW, barH), Dim);
                for (int i = 1; i <= 2; i++) d.Fill(new Rect(barX + i * stepW - 3f, y - 8f, 4f, barH + 16f), Pale);
                string count = g.TotalSteps.ToString();
                HudFont.Draw(d, count, 1020f - HudFont.Width(count, 14f), y + 7f, 14f, Yellow);
            }
            HudFont.Draw(d, "STEPS", 1020f - HudFont.Width("STEPS", 6f), 1154f, 6f, Pale);
            HudFont.Draw(d, "1/12 SPEED", left, 1156f, 5f, Pale);
            d.Fill(new Rect(barX, 1156f, 25f, 25f), Dim);
            HudFont.Draw(d, "SAVED", barX + 36f, 1156f, 5f, Pale);
            d.Fill(new Rect(barX + 190f, 1156f, 25f, 25f), Yellow);
            HudFont.Draw(d, "SPENT", barX + 226f, 1156f, 5f, Pale);
        }

        /// <summary>A mark for every physics step on the way up, level with the top of the head.</summary>
        void DrawClimb(DebugDraw d, Lane l)
        {
            var g = l.Pc.Game;
            var a = ToScreen(l.X + 0.56f, BodyHeight - 0.1f);
            var b = ToScreen(l.X + 1f, BellLip + 0.2f);
            d.Fill(new Rect(a.x, a.y, b.x - a.x, b.y - a.y), Ink);

            bool climbed = g.Climb.Count > 0 && (g.Velocity <= 0f || g.Grounded);
            var color = climbed && !l.Rung ? Red : Yellow;
            float h = close ? 5f : 3f;
            foreach (float y in g.Climb)
                d.Fill(new Rect(a.x + 6f, ToScreen(l.X, BodyHeight + y).y - h, b.x - a.x - 12f, h), color);

            // The rim of the bell, as a line across the marks.
            d.Fill(new Rect(a.x - 8f, ToScreen(l.X, BellLip).y, b.x - a.x + 16f, 4f), Pale);

            float px = close ? 8f : 6f;
            float x = ToScreen(l.X + 0.95f, 0f).x;
            if (close) // the speed that every step takes away before it moves
                Plate(d, "-" + (Jumper.Gravity * (g.Fixed ? Jumper.Step : g.FrameTime)).ToString("0.0", CultureInfo.InvariantCulture) + " SPEED", new Vector2(x - 34f, a.y - 178f), 6f, Pale);
            if (!climbed) return;
            Plate(d, g.Peak.ToString("0.00", CultureInfo.InvariantCulture) + "M", new Vector2(x, b.y + 14f), px, color);
            Plate(d, g.Climb.Count.ToString(), new Vector2(x, a.y - px * 7.5f - 14f), px * 1.5f, color);
            Plate(d, "STEPS", new Vector2(x, a.y - px * 7.5f - 14f - px * 5f - 4f), px * 0.75f, Pale);
        }

        /// <summary>The time that was simulated last, cut into physics steps. Fixed: what came out of the bank (yellow) and what stayed in it (grey).</summary>
        void DrawFrameTime(DebugDraw d, Lane l)
        {
            const float w = 272f, barH = 34f;
            var g = l.Pc.Game;
            double full = freeze ? 0.27 : 0.05; // seconds across the whole bar
            double frame = g.FrameTime, unspent = g.LastUnspent;
            int steps = g.LastSteps;
            float x0, y0;
            if (freeze)
            {
                // Both bars sit between the lanes, under the floor.
                x0 = LabConst.OutWidth / 2f - w / 2f;
                y0 = ToScreen(0f, -Jumper.FloorThickness, -0.6f).y - (g.Fixed ? 186f : 84f);
                if (l.LongFrame > 0.0) { frame = l.LongFrame; steps = l.LongSteps; }
                if (l.Pc.Frozen) { frame = unspent = (ticks - pressedAt - FreezeAfter) * LabConst.Dt; steps = 0; }
            }
            else
            {
                x0 = ToScreen(l.X, 0f).x - w / 2f + 34f;
                y0 = ToScreen(l.X, -Jumper.FloorThickness, -0.6f).y - 60f;
            }
            d.Fill(new Rect(x0 - 10f, y0 - 48f, w + 20f, barH + 60f), Ink);
            d.Fill(new Rect(x0, y0, w, barH), new Color(0.2f, 0.15f, 0.19f));

            float stepW = (float)((g.Fixed ? Jumper.Step : frame) / full) * w;
            var color = g.Fixed ? Yellow : Red;
            for (int i = 0; i < steps; i++)
                d.Fill(new Rect(x0 + i * stepW, y0, Mathf.Max(stepW - 3f, 2f), barH), color);
            if (unspent > 0.0005) // not simulated yet
                d.Fill(new Rect(x0 + steps * stepW, y0, (float)(unspent / full) * w, barH), Dim);

            HudFont.Draw(d, steps == 1 ? "1 STEP" : steps + " STEPS", x0, y0 - 38f, 5f, steps == 0 ? Dim : color);
            double size = g.Fixed && steps > 0 ? Jumper.Step : frame; // how long one step is
            string ms = Mathf.RoundToInt((float)(size * 1000.0)) + "MS";
            HudFont.Draw(d, ms, x0 + w - HudFont.Width(ms, 5f), y0 - 38f, 5f, Pale);
        }

        Vector2 ToScreen(float x, float y, float z = 0f)
        {
            Vector3 v = Ctx.Camera.WorldToViewportPoint(new Vector3(x, y, z));
            return new Vector2(v.x * LabConst.OutWidth, v.y * LabConst.OutHeight);
        }

        /// <summary>Text centred on `at.x` over a dark plate; `at.y` is the bottom of the letters.</summary>
        static void Plate(DebugDraw d, string text, Vector2 at, float px, Color color)
        {
            float w = HudFont.Width(text, px);
            d.Fill(new Rect(at.x - w / 2f - 10f, at.y - 8f, w + 20f, px * 5f + 16f), Ink);
            HudFont.Draw(d, text, at.x - w / 2f, at.y, px, color);
        }

        // ------------------------------------------------------------------ stage

        const int ClockSize = 344;
        const float ClockY = 2.45f, ClockZ = 2.4f;

        void BuildStage()
        {
            kit.Sun(new Vector3(0.45f, -0.75f, 0.6f), new Color(1f, 0.95f, 0.88f), 0.75f);
            kit.Box("Wall", new Vector3(-9f, -14f, 3f), new Vector3(9f, 12f, 3.4f), kit.Lit(Bricks()), false);

            // The clock face, seen from inside the tower with the morning behind it.
            kit.Sprite("Clock", kit.Emissive(ClockFace(), new Color(0.4f, 0.39f, 0.37f)), new Vector3(0f, ClockY - ClockSize * 0.5f * Hd2dKit.Dot, ClockZ), false);
            var iron = kit.Lit(Iron(), sprite: true);
            Hand(iron, 0.2f, 1.7f, -52f, 0.1f);
            Hand(iron, 0.14f, 2.5f, 38f, 0.14f);
            secondHand = Hand(kit.Unlit(kit.White, new Color(0.62f, 0.1f, 0.14f)), 0.06f, 2.9f, 0f, 0.18f);

            // The floor the lanes stand on, and the machinery above and below it.
            kit.Box("Floor", new Vector3(-9f, -Jumper.FloorThickness, -0.6f), new Vector3(9f, 0f, 1.5f), kit.Lit(Planks()));
            AddGear(16, 1.15f, new Vector3(-2.75f, -2f, 1.9f), 0.5f);
            AddGear(24, 1.75f, new Vector3(-0.15f, -3.3f, 2.1f), -0.333f);
            AddGear(12, 0.85f, new Vector3(2.35f, -1.75f, 1.9f), 0.667f);
            AddGear(16, 1.15f, new Vector3(3.1f, -3.6f, 2f), -0.5f);
            AddGear(24, 1.75f, new Vector3(-3.5f, 6.1f, 2.2f), 0.333f);
            AddGear(16, 1.15f, new Vector3(3.35f, 5.9f, 2.2f), -0.5f);

            var rope = kit.Lit(Rope(), sprite: true);
            foreach (var l in lanes)
                if (l.Bell != null) kit.Sprite("Rope", rope, new Vector3(l.X, BellLip + BellH - 0.04f, 0.14f));

            kit.Point("ShaftLight", new Vector3(0f, -3f, -1.5f), new Color(1f, 0.85f, 0.7f), 0.8f, 7f);
            kit.Point("WarmLeft", new Vector3(-3.4f, 3.5f, -2f), new Color(1f, 0.9f, 0.75f), 0.35f, 6f);

            var r = new System.Random(8);
            var dust = kit.Glow(Radial(), new Color(1f, 0.95f, 0.8f, 0.5f));
            for (int i = 0; i < 30; i++)
            {
                var p = new Vector3(Mathf.Lerp(-3.2f, 3.2f, (float)r.NextDouble()), (float)r.NextDouble() * 6f, Mathf.Lerp(-2.5f, 2f, (float)r.NextDouble()));
                motes.Add(new Mote { T = kit.Card("Dust", dust, 0.07f, 0.07f, p, false).transform, P = p, Phase = (float)r.NextDouble() * 6.28f });
            }
        }

        Transform Hand(Material mat, float width, float length, float degrees, float toward)
        {
            var t = kit.Card("Hand", mat, width, length, new Vector3(0f, ClockY, ClockZ - toward), false).transform;
            t.localRotation = Quaternion.Euler(0f, 0f, degrees);
            return t;
        }

        void AddGear(int teeth, float radius, Vector3 center, float degreesPerTick)
        {
            var tex = Gear(teeth, Mathf.RoundToInt(radius / Hd2dKit.Dot));
            var t = kit.Sprite("Gear", kit.Lit(tex, sprite: true), center).transform;
            spinners.Add(new Spinner { T = t, Center = center, Half = tex.height * Hd2dKit.Dot / 2f, DegreesPerTick = degreesPerTick, Start = teeth });
        }

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        /// <summary>Distance in texels from the nearest of `count` evenly spaced spokes.</summary>
        static float ToSpoke(float turn, float count, float rad) =>
            Mathf.Abs(turn * count - Mathf.Round(turn * count)) / count * 2f * Mathf.PI * rad;

        Texture2D ClockFace()
        {
            var p = new PixelPaint(ClockSize, ClockSize);
            var rnd = new System.Random(5);
            const float mid = ClockSize / 2f;
            for (int y = 0; y < ClockSize; y++)
                for (int x = 0; x < ClockSize; x++)
                {
                    float dx = x - mid + 0.5f, dy = y - mid + 0.5f, rad = Mathf.Sqrt(dx * dx + dy * dy);
                    if (rad > 171f) continue;
                    float turn = Mathf.Atan2(dx, dy) / (2f * Mathf.PI) + 0.5f;
                    Color32 c;
                    if (rad > 158f) c = rad > 168f ? C(92, 66, 46) : rad > 161f ? C(196, 164, 92) : C(112, 82, 54); // brass rim
                    else
                    {
                        // Milk glass in panes, a little brighter toward the top.
                        float k = 0.9f + 0.1f * (dy / mid) + ((int)(turn * 12f) * 5 + (rad > 78f ? 2 : 0)) % 4 * 0.012f;
                        c = PixelPaint.Shade(C(226, 218, 196), k);
                        if (rnd.NextDouble() < 0.02) c = PixelPaint.Shade(c, 0.96f);
                        float spoke = ToSpoke(turn, 12f, rad);
                        if ((spoke < 1.1f && rad > 20f && rad < 120f) || Mathf.Abs(rad - 78f) < 1.2f) c = C(170, 152, 130);
                        if (spoke < 5f && rad > 124f && rad < 148f) c = C(84, 58, 66);                            // hours
                        if (ToSpoke(turn, 60f, rad) < 1.2f && rad > 150f && rad < 155f) c = C(84, 58, 66);        // minutes
                    }
                    if (rad < 9f) c = C(84, 58, 66);
                    p.Set(x, y, c);
                }
            return p.ToTexture(Ctx);
        }

        Texture2D Bricks()
        {
            var p = new PixelPaint(96, 96);
            var r = new System.Random(12);
            p.Fill(C(48, 26, 36));
            for (int row = 0; row < 8; row++)
                for (int i = 0; i < 4; i++)
                {
                    var c = PixelPaint.Shade(C(98, 48, 60), 0.82f + (float)r.NextDouble() * 0.32f);
                    int x0 = i * 24 + row % 2 * 12;
                    for (int y = 0; y < 11; y++)
                        for (int x = 0; x < 23; x++)
                        {
                            float k = y == 10 ? 1.16f : y == 0 ? 0.78f : r.NextDouble() < 0.06 ? 0.88f : 1f;
                            p.SetWrap(x0 + x, row * 12 + y, PixelPaint.Shade(c, k));
                        }
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Planks()
        {
            var p = new PixelPaint(128, 35); // one texture height is the thickness of the floor
            var r = new System.Random(6);
            p.Fill(C(112, 78, 74));
            p.Map((x, y, c) => PixelPaint.Shade(c, 0.94f + 0.06f * Mathf.Sin(y * 0.9f + Mathf.Sin(x * 0.0982f) * 1.6f) + (float)r.NextDouble() * 0.05f));
            p.Rect(0, 33, 128, 2, C(160, 120, 106));
            p.Rect(0, 0, 128, 3, C(66, 42, 48));
            for (int x = 0; x < 128; x += 64)
            {
                p.Rect(x, 0, 2, 35, C(66, 42, 48));
                p.Rect(x + 6, 8, 4, 4, C(196, 164, 92)); // brass bolts
                p.Rect(x + 6, 24, 4, 4, C(196, 164, 92));
            }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Gear(int teeth, int radius)
        {
            int n = radius * 2 + 8;
            var p = new PixelPaint(n, n);
            float mid = n / 2f, body = radius - 8f, holeR = body * 0.25f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x - mid + 0.5f, dy = y - mid + 0.5f, rad = Mathf.Sqrt(dx * dx + dy * dy);
                    float turn = Mathf.Atan2(dy, dx) / (2f * Mathf.PI) + 0.5f;
                    float tooth = turn * teeth - Mathf.Floor(turn * teeth);
                    if (rad > (tooth > 0.25f && tooth < 0.75f ? radius : body)) continue;
                    // Five round windows between hub and rim.
                    float a = (Mathf.Floor(turn * 5f) + 0.5f) / 5f * 2f * Mathf.PI - Mathf.PI;
                    float hx = dx - Mathf.Cos(a) * body * 0.56f, hy = dy - Mathf.Sin(a) * body * 0.56f;
                    float hole = Mathf.Sqrt(hx * hx + hy * hy);
                    if (hole < holeR) continue;
                    var c = C(176, 144, 84);
                    if (rad > body - 4f) c = C(206, 176, 106);
                    else if (hole < holeR + 2f || rad < body * 0.2f) c = C(140, 108, 66);
                    if (rad < 4f) c = C(70, 48, 50);
                    p.Set(x, y, c);
                }
            p.Outline(C(62, 40, 46));
            return p.ToTexture(Ctx);
        }

        Texture2D BellTexture()
        {
            var p = new PixelPaint(44, 40);
            for (int y = 2; y < 36; y++)
            {
                float k = (y - 2) / 33f;
                float half = k < 0.14f ? 19f - k * 22f : Mathf.Lerp(16f, 8f, Mathf.Pow((k - 0.14f) / 0.86f, 1.8f));
                if (k > 0.9f) half -= (k - 0.9f) * 40f;
                for (int x = Mathf.CeilToInt(22f - half); x < 22f + half; x++)
                {
                    float side = (x - 22f) / half;
                    p.Set(x, y, side < -0.55f ? C(226, 190, 96) : side < -0.2f ? C(255, 240, 176) : side < 0.5f ? C(244, 206, 98) : C(190, 148, 70));
                }
            }
            p.Rect(4, 2, 36, 2, C(190, 148, 70));
            p.Rect(8, 10, 28, 1, C(190, 148, 70));
            p.Rect(20, 35, 4, 4, C(120, 84, 60));
            p.Outline(C(62, 40, 46));
            return p.ToTexture(Ctx);
        }

        Texture2D Rope()
        {
            var p = new PixelPaint(4, 300);
            for (int y = 0; y < 300; y++)
                for (int x = 0; x < 4; x++)
                    p.Set(x, y, x == 0 || x == 3 ? C(62, 40, 46) : (y + x * 2) % 6 < 3 ? C(150, 112, 88) : C(112, 78, 66));
            return p.ToTexture(Ctx);
        }

        Texture2D Iron()
        {
            var p = new PixelPaint(8, 64).Fill(C(84, 58, 66));
            p.Rect(0, 0, 2, 64, C(112, 82, 88));
            return p.ToTexture(Ctx);
        }

        Texture2D RingTexture()
        {
            var p = new PixelPaint(64, 64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float rad = new Vector2(x - 31.5f, y - 31.5f).magnitude;
                    p.Set(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - Mathf.Abs(rad - 26f) / 4f)));
                }
            return p.ToTexture(Ctx);
        }

        Texture2D Radial()
        {
            var p = new PixelPaint(16, 16);
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    float k = Mathf.Clamp01(1f - new Vector2(x - 7.5f, y - 7.5f).magnitude / 7.5f);
                    p.Set(x, y, new Color(1f, 1f, 1f, k * k));
                }
            return p.ToTexture(Ctx, smooth: true);
        }
    }
}
