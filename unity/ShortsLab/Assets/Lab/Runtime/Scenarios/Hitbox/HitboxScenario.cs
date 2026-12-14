using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Hitboxes and hurtboxes in a crystal cave seen from above (HD-2D stage). The rules live in Duel.
    /// Every variant plays the same thrust; only the number of ticks the hitbox is on changes.
    ///   before   4 ticks: the first mushroom arrives one tick late, walks through the blade and hurts the hero
    ///   after    5 ticks: the same mushroom, the same thrust, a hit
    ///   long     20 ticks, as long as the blade is out: a late mushroom dies on a blade that stopped moving long ago
    ///   graze    no attack: a mushroom walks right up to the hero and turns back; the drawings overlap, the hurtboxes do not
    /// Parameters: active (ticks), touch (attack tick on which the first mushroom meets the blade),
    /// show (2 boxes and tick strip, 1 boxes only, 0 nothing; debug=0 also hides the boxes), zoom (1 moves the camera in).
    /// </summary>
    public sealed class HitboxScenario : Scenario
    {
        public override string Id => "hitbox";
        public override string[] Variants => new[] { "before", "after", "long", "graze" };
        public override float DurationSeconds => 5.2f;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        // Mushroom n meets the blade `touch` ticks into the thrust that the script starts at FirstPress + n * Period.
        const int FirstPress = 70, Period = 140, WalkIn = 46;
        const int EasyTouch = 10;        // every second mushroom arrives while the hitbox is on in all variants
        const float GrazeStop = Duel.HeroX + 0.7f; // close enough for the cap to cover part of the hero
        const float Tilt = 20f;          // the flat figures lean back toward the high camera
        const float FigureZ = -0.12f;

        const int StruckTicks = 8;       // after a hit both boxes stay on screen this long, as they were on that tick

        Duel duel;
        Rect struckBox;
        int ticks, touch, show;
        bool graze, zoom;

        Hd2dKit kit;
        Mascot hero;
        Transform sword, shroom, streak, burst;
        MeshRenderer shroomRenderer, streakRenderer;
        MaterialPropertyBlock shroomProps;
        Light hitLight;
        Cage hitCage, heroCage, shroomCage;

        struct Spore { public Transform T; public Vector3 P; public float Phase, Speed; }
        readonly List<Spore> spores = new List<Spore>();

        protected override void Setup()
        {
            int active = Variant == "after" ? 5 : Variant == "long" ? Thrust.BladeOutUntil - Thrust.Startup : 4;
            duel = new Duel(Ctx.Params.GetInt("active", active));
            touch = Ctx.Params.GetInt("touch", Variant == "long" ? 24 : 13);
            show = Ctx.Params.GetInt("show", 2);
            zoom = Ctx.Params.GetBool("zoom", false);
            graze = Variant == "graze";
            kit = new Hd2dKit(Ctx);

            // High camera: the floor fills the frame, so the boxes read as areas on the ground.
            float dist = zoom ? 8.2f : 11f, pitch = 38f;
            var target = zoom ? new Vector3(graze ? -0.75f : -0.3f, 0.45f, 0f) : new Vector3(-0.14f, 0.35f, 0.1f);
            var rot = Quaternion.Euler(pitch, 0f, 0f);
            Ctx.Camera.fieldOfView = 40f;
            Ctx.Camera.transform.rotation = rot;
            Ctx.Camera.transform.position = target - rot * Vector3.forward * dist;
            Ctx.Background = new Color(0.02f, 0.05f, 0.05f);
            Ctx.Look.FocusDistance = dist;
            Ctx.Look.FocusRange = 1.8f;
            Ctx.Look.FocusFalloff = 6f;
            Ctx.Look.BloomThreshold = 0.95f;
            Ctx.Look.BloomIntensity = 0.6f;
            Ctx.Look.FogColor = new Color(0.04f, 0.16f, 0.14f);
            Ctx.Look.FogStart = dist + 1f;
            Ctx.Look.FogEnd = dist + 14f;
            Ctx.Look.FogMax = 0.6f;
            Ctx.Look.Vignette = 0.9f;
            Ctx.Look.Ambient = new Color(0.36f, 0.4f, 0.44f);

            BuildStage();
            BuildActors();
        }

        // ------------------------------------------------------------------ script and rules

        public override void BuildScript(ScriptedInput s)
        {
            if (graze) return;
            s.Tap(LabButton.Attack, FirstPress / 60f);
            s.Tap(LabButton.Attack, (FirstPress + Period) / 60f);
        }

        public override void Tick(float dt)
        {
            // The press tick is attack tick 1, so attack tick `touch` comes touch - 1 ticks after it.
            int n = (ticks + WalkIn) / Period;
            int contact = FirstPress + n * Period + (n % 2 == 0 ? touch : EasyTouch) - 1;
            if (ticks == contact - WalkIn)
            {
                if (graze) duel.SendShroom(WalkIn + 1, GrazeStop);
                else duel.SendShroom(WalkIn + 1);
            }

            duel.Advance(Ctx.Input.Pressed(LabButton.Attack));
            if (duel.Shroom == Duel.Walker.Walking || duel.ShroomTicks == 0) struckBox = duel.Hurtbox;
            ticks++;
        }

        // ------------------------------------------------------------------ actors

        void BuildActors()
        {
            hero = new Mascot(Ctx, "Hero", MascotLook.Hero(), 0, Hd2dKit.Dot) { Tilt = Tilt };
            hero.UseInStage(kit.Lit(kit.White, sprite: true), FigureZ);

            sword = kit.Sprite("Sword", kit.Lit(Sword(), sprite: true), Vector3.zero).transform;
            streakRenderer = kit.Card("Streak", kit.Glow(Streak(), new Color(0.9f, 1f, 0.95f, 0.8f)), 0.34f, 1.3f, Vector3.zero, false);
            streak = streakRenderer.transform;

            shroomRenderer = kit.Sprite("Shroom", kit.Lit(Shroom(), sprite: true), Vector3.zero);
            shroom = shroomRenderer.transform;
            shroomProps = new MaterialPropertyBlock();

            burst = kit.Card("Burst", kit.Glow(Burst(), new Color(2.4f, 2.1f, 1.2f)), 1f, 1f, Vector3.zero, false).transform;
            hitLight = kit.Point("HitLight", Vector3.zero, new Color(1f, 0.92f, 0.65f), 0f, 5f);

            hitCage = new Cage(kit, Red, 0.42f, 0.9f);
            heroCage = new Cage(kit, Yellow, 0f, 1.25f, 0.1f);
            shroomCage = new Cage(kit, Yellow, 0f, 1.0f);
        }

        /// <summary>How far the sword arm is stretched, 0 (pulled back) to 1, or -1 when the sword is at rest.</summary>
        float Reach()
        {
            int t = duel.Sword.Tick;
            if (t == 0) return -1f;
            if (t <= 6) return 0f;
            if (t <= Thrust.Startup) return (t - 6) * 0.35f;
            if (t <= Thrust.BladeOutUntil) return 1f;
            return 1f - (t - Thrust.BladeOutUntil) / (float)(Thrust.Length - Thrust.BladeOutUntil);
        }

        bool JustStruck => duel.Shroom == Duel.Walker.Dying && duel.ShroomTicks < StruckTicks;
        bool BoxesShown => show > 0 && Ctx.ShowDebug;

        public override void SyncVisuals()
        {
            var lean = Quaternion.Euler(Tilt, 0f, 0f);
            float reach = Reach();
            bool hurt = duel.HurtLeft > 0;
            float pushed = hurt ? -0.22f * Mathf.Sin(Mathf.PI * duel.HurtLeft / Duel.HurtTicks) : 0f;
            var heroPos = new Vector3(Duel.HeroX + pushed, 0f, FigureZ);

            hero.Apply(new MascotPose
            {
                X = heroPos.x,
                Side = 1,
                Punch = reach > 0f ? reach * 0.35f : -1f,
                Crouch = reach == 0f ? 0.6f : 0f,
                Hurt = hurt,
                Flash = duel.HurtLeft > Duel.HurtTicks - 5 ? 0.9f : 0f,
                Frame = ticks,
            });

            // The sword card stands on its grip with the blade up; rotate it toward the right for the thrust.
            Vector3 grip;
            float angle;
            if (reach < 0f) { grip = new Vector3(0.33f, 0.3f, -0.08f); angle = -22f; }
            else { grip = new Vector3(Mathf.Lerp(-0.1f, 0.66f, reach), 0.6f, -0.08f); angle = -90f; }
            sword.localPosition = heroPos + lean * grip;
            sword.localRotation = lean * Quaternion.Euler(0f, 0f, angle);

            int since = duel.Sword.Tick - Thrust.Startup;
            streakRenderer.enabled = since >= 0 && since <= 3;
            streak.localPosition = heroPos + lean * new Vector3(0.75f + since * 0.05f, 0.6f, -0.1f);
            streak.localRotation = lean * Quaternion.Euler(0f, 0f, -90f);
            streak.localScale = new Vector3(1f - since * 0.22f, 1f, 1f);

            SyncShroom(lean);

            bool boxes = BoxesShown;
            hitCage.Set(duel.Hitbox, boxes && (duel.Sword.HitboxOn || JustStruck));
            heroCage.Set(duel.HeroHurtbox, boxes && !hurt); // no box while recovering from a hit
            shroomCage.Set(struckBox, boxes && (duel.Shroom == Duel.Walker.Walking || JustStruck));

            float t = ticks * LabConst.Dt;
            foreach (var s in spores)
                s.T.localPosition = new Vector3(s.P.x + 0.25f * Mathf.Sin(t * 0.8f + s.Phase), Mathf.Repeat(s.P.y + t * s.Speed, 3.2f), s.P.z);
        }

        void SyncShroom(Quaternion lean)
        {
            var state = duel.Shroom;
            int since = duel.ShroomTicks;
            shroomRenderer.enabled = state != Duel.Walker.Gone;
            float hop = state == Duel.Walker.Dying ? 0f : Mathf.Abs(Mathf.Sin(ticks * 0.2f));
            float k = state == Duel.Walker.Dying ? Mathf.Clamp01((since - 12) / 20f) : 0f;
            shroom.localPosition = new Vector3(duel.ShroomX, hop * 0.09f, FigureZ - 0.02f);
            shroom.localRotation = lean * Quaternion.Euler(0f, 0f, state == Duel.Walker.Dying ? -14f : 4f * Mathf.Sin(ticks * 0.2f));
            shroom.localScale = new Vector3((1.05f - hop * 0.07f) * (1f - k), (0.95f + hop * 0.07f) * (1f - k), 1f);
            bool struck = state == Duel.Walker.Dying && since >= 1 && since < 8; // the tick of the hit itself stays clear
            shroomProps.SetFloat("_Flash", struck && since < 6 ? 1f : 0f);
            shroomRenderer.SetPropertyBlock(shroomProps);

            burst.gameObject.SetActive(struck);
            hitLight.intensity = struck ? 1.6f * (1f - since / 8f) : 0f;
            if (!struck) return;
            float size = 0.7f + since * 0.13f;
            var at = new Vector3(duel.Hitbox.xMax - 0.1f, 0.62f, -0.2f);
            burst.localPosition = at - new Vector3(0f, size / 2f, 0f);
            burst.localScale = new Vector3(size, size, 1f);
            hitLight.transform.localPosition = at + new Vector3(0f, 0.4f, -0.6f);
        }

        // ------------------------------------------------------------------ boxes and HUD

        static readonly Color Yellow = new Color32(255, 220, 100, 255); // brand yellow #ffdc64
        static readonly Color Red = new Color32(220, 44, 52, 255);      // brand red #dc2c34
        static readonly Color Ink = new Color(0.03f, 0.06f, 0.07f, 0.84f);
        static readonly Color Pale = new Color(0.9f, 0.95f, 0.94f);
        static readonly Color Dim = new Color(0.5f, 0.6f, 0.6f);

        /// <summary>A box of the rules drawn as twelve thin bars and a faint front face.</summary>
        sealed class Cage
        {
            const float Bar = 0.026f;
            readonly Transform[] bars = new Transform[12];
            readonly Transform face;
            readonly float y0, y1;

            public Cage(Hd2dKit kit, Color color, float y0, float y1, float faceAlpha = 0.22f)
            {
                this.y0 = y0;
                this.y1 = y1;
                var mat = kit.Unlit(kit.White, color);
                for (int i = 0; i < bars.Length; i++)
                    bars[i] = kit.Box("BoxBar", Vector3.zero, Vector3.one, mat, false).transform;
                face = kit.Card("BoxFace", kit.Glow(kit.White, new Color(color.r, color.g, color.b, faceAlpha)), 1f, 1f, Vector3.zero, false).transform;
            }

            /// <summary>`r` is on the ground plane: x = left/right, y = depth.</summary>
            public void Set(Rect r, bool on)
            {
                foreach (var b in bars) b.gameObject.SetActive(on);
                face.gameObject.SetActive(on);
                if (!on) return;
                // The bars run just inside the box, so two boxes look apart whenever they are apart.
                r = new Rect(r.x + Bar / 2f, r.y + Bar / 2f, r.width - Bar, r.height - Bar);
                for (int i = 0; i < 4; i++)
                {
                    bool far = i % 2 == 1, high = i / 2 == 1;
                    Put(bars[i], new Vector3(r.xMin, high ? y1 : y0, far ? r.yMax : r.yMin), new Vector3(r.width, 0f, 0f));
                    Put(bars[4 + i], new Vector3(far ? r.xMax : r.xMin, high ? y1 : y0, r.yMin), new Vector3(0f, 0f, r.height));
                    Put(bars[8 + i], new Vector3(far ? r.xMax : r.xMin, y0, high ? r.yMax : r.yMin), new Vector3(0f, y1 - y0, 0f));
                }
                face.localPosition = new Vector3(r.center.x, y0, r.yMin);
                face.localScale = new Vector3(r.width, y1 - y0, 1f);
            }

            static void Put(Transform bar, Vector3 from, Vector3 along)
            {
                bar.localPosition = from - Vector3.one * (Bar / 2f);
                bar.localScale = along + Vector3.one * Bar;
            }
        }

        public override void DrawHud(DebugDraw d)
        {
            // Darken the bottom of the frame, where the captions go.
            for (int i = 0; i < 10; i++)
                d.Fill(new Rect(0f, i * 44f, LabConst.OutWidth, 44f), new Color(0.01f, 0.04f, 0.04f, 0.6f * (1f - i / 10f)));
            if (BoxesShown) DrawLabels(d);
            if (show >= 2 && !graze) DrawStrip(d);
        }

        void DrawLabels(DebugDraw d)
        {
            if (duel.Sword.BladeOut && !JustStruck)
            {
                bool on = duel.Sword.HitboxOn;
                Plate(d, on ? "HITBOX ON" : "HITBOX OFF", ToScreen(duel.Hitbox.center.x - 0.05f, zoom ? 1.55f : 1.85f), 6f, on ? Red : Dim);
            }
            if (duel.Shroom == Duel.Walker.Walking && duel.ShroomX < (zoom ? 1.1f : 1.6f))
                Plate(d, "HURTBOX", ToScreen(duel.ShroomX, -0.42f), 6f, Yellow);
            if (JustStruck) Plate(d, "OVERLAP: HIT", ToScreen(struckBox.center.x - 0.15f, -0.42f), 6f, Yellow);
            if (graze) Plate(d, "HURTBOX", ToScreen(Duel.HeroX, 2.05f), 6f, Yellow);
        }

        Vector2 ToScreen(float x, float y)
        {
            Vector3 v = Ctx.Camera.WorldToViewportPoint(new Vector3(x, y, FigureZ));
            return new Vector2(v.x * LabConst.OutWidth, v.y * LabConst.OutHeight);
        }

        /// <summary>The thrust as a row of ticks: when the hitbox is on, and when blade and hurtbox actually touch.</summary>
        void DrawStrip(DebugDraw d)
        {
            const float x0 = 178f, pitch = 25f, cell = 21f, yBox = 590f, yTouch = 528f, h = 44f;
            d.Fill(new Rect(36f, 508f, 1008f, 186f), Ink);
            HudFont.Draw(d, "BOX", 60f, yBox + 10f, 5f, Red);
            HudFont.Draw(d, "TOUCH", 60f, yTouch + 10f, 5f, Yellow);

            int now = duel.Sword.Tick, on0 = Thrust.Startup + 1, on1 = Thrust.Startup + duel.Sword.Active;
            for (int t = 1; t <= Thrust.Length; t++)
            {
                float x = x0 + (t - 1) * pitch;
                bool active = t >= on0 && t <= on1;
                bool reached = now == 0 || t <= now;
                d.Fill(new Rect(x, yBox, cell, h), active ? reached ? Red : new Color(0.42f, 0.12f, 0.15f) : new Color(0.2f, 0.27f, 0.28f));
                // The touch row fills in as it happens and ends with the hit or with the blade being pulled back.
                int last = duel.HitTick > 0 ? duel.HitTick : Thrust.BladeOutUntil;
                bool touched = duel.FirstTouch > 0 && t >= duel.FirstTouch && t <= last && reached;
                d.Fill(new Rect(x, yTouch, cell, h), touched ? Yellow : new Color(0.14f, 0.19f, 0.2f));
                if (t == now) d.Fill(new Rect(x - 2f, yTouch - 8f, cell + 4f, 6f), Pale);
            }
            HudFont.Draw(d, duel.Sword.Active + " TICKS", x0 + (on0 - 1) * pitch, 650f, 6f, Red);

            int late = duel.FirstTouch - on1;
            if (duel.HitTick > 0) Plate(d, "HIT", new Vector2(930f, 650f), 6f, Yellow);
            else if (late > 0) Plate(d, late == 1 ? "1 TICK LATE" : late + " TICKS LATE", new Vector2(890f, 650f), 6f, Pale);
        }

        /// <summary>Text centred on `at.x` over a dark plate; `at.y` is the bottom of the letters.</summary>
        static void Plate(DebugDraw d, string text, Vector2 at, float px, Color color)
        {
            float w = HudFont.Width(text, px);
            d.Fill(new Rect(at.x - w / 2f - 12f, at.y - 10f, w + 24f, px * 5f + 20f), Ink);
            HudFont.Draw(d, text, at.x - w / 2f, at.y, px, color);
        }

        // ------------------------------------------------------------------ stage

        void BuildStage()
        {
            kit.Sun(new Vector3(0.35f, -0.85f, 0.3f), new Color(1f, 0.95f, 0.86f), 0.8f); // pale light from a gap in the roof

            kit.Box("Floor", new Vector3(-9f, -0.5f, -7f), new Vector3(9f, 0f, 4.4f), kit.Lit(CaveFloor()), false);
            Flat("Dais", kit.Lit(Dais()), 6.4f, 6.4f, new Vector3(0f, 0.012f, -3.2f));
            kit.Box("Wall", new Vector3(-9f, 0f, 4.4f), new Vector3(9f, 6f, 5f), kit.Lit(Rock()));

            // Pools of glowing water at the edges of the floor.
            var pool = kit.Emissive(Pool(), new Color(0.2f, 0.42f, 0.38f));
            Flat("Pool", pool, 2.6f, 1.6f, new Vector3(-2.3f, 0.02f, 2.5f));
            Flat("Pool", pool, 3f, 1.9f, new Vector3(2.4f, 0.02f, -4.9f));

            // Boulders along the wall and crystals growing out of them.
            var r = new System.Random(31);
            var boulder = kit.Lit(Boulder(), sprite: true);
            for (int i = 0; i < 13; i++)
            {
                float x = -4.2f + i * 0.7f + (float)r.NextDouble() * 0.3f;
                kit.Sprite("Boulder", boulder, new Vector3(x, -0.05f, 3.7f + (float)r.NextDouble() * 0.5f), true, 1.1f + (float)r.NextDouble() * 1.1f);
            }
            Material[] crystals = { Crystal(5), Crystal(12), Crystal(27) };
            float[,] spots =
            {
                { -1.5f, 3.5f, 1.9f }, { 0.35f, 3.9f, 1.5f }, { 1.9f, 3.4f, 2.1f }, { -3.1f, 1.6f, 1.6f },
                { 3.0f, 1.2f, 1.5f }, { -2.5f, -2.3f, 1.1f }, { 2.6f, -2.5f, 1.2f }, { 3.2f, 3.2f, 1.6f }, { -3.2f, 3.7f, 1.7f },
            };
            for (int i = 0; i < spots.GetLength(0); i++)
                kit.Sprite("Crystal", crystals[i % 3], new Vector3(spots[i, 0], -0.04f, spots[i, 1]), true, spots[i, 2])
                    .transform.localRotation = Quaternion.Euler(Tilt * 0.6f, 0f, 0f);
            var green = new Color(0.3f, 1f, 0.72f);
            kit.Point("CrystalLight", new Vector3(-1.6f, 1.2f, 2.4f), green, 0.8f, 4.5f);
            kit.Point("CrystalLight", new Vector3(1.9f, 1.2f, 2.3f), green, 0.8f, 4.5f);
            kit.Point("CrystalLight", new Vector3(-2.9f, 0.7f, -2.4f), green, 0.7f, 2.8f);

            // Small glowing caps on the floor, outside the fighters' lane.
            var cap = kit.Emissive(TinyCap(), new Color(0.9f, 0.55f, 1f));
            for (int i = 0; i < 26; i++)
            {
                float x = Mathf.Lerp(-3.4f, 3.4f, (float)r.NextDouble());
                float z = i % 2 == 0 ? Mathf.Lerp(1.6f, 3.3f, (float)r.NextDouble()) : Mathf.Lerp(-4.6f, -2.2f, (float)r.NextDouble());
                kit.Sprite("TinyCap", cap, new Vector3(x, 0f, z), false, 0.9f + (float)r.NextDouble() * 0.6f);
            }

            var sporeMat = kit.Glow(Radial(), new Color(0.7f, 1.4f, 1.1f, 0.8f));
            for (int i = 0; i < 40; i++)
            {
                var p = new Vector3(Mathf.Lerp(-3.2f, 3.2f, (float)r.NextDouble()), (float)r.NextDouble() * 3.2f, Mathf.Lerp(-3.5f, 3.5f, (float)r.NextDouble()));
                var card = kit.Card("Spore", sporeMat, 0.09f, 0.09f, p, false);
                spores.Add(new Spore { T = card.transform, P = p, Phase = (float)r.NextDouble() * 6.28f, Speed = Mathf.Lerp(0.05f, 0.16f, (float)r.NextDouble()) });
            }
        }

        /// <summary>A card lying on the floor; `front` is the middle of its near edge.</summary>
        void Flat(string name, Material mat, float width, float depth, Vector3 front) =>
            kit.Card(name, mat, width, depth, front, false).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        /// <summary>Irregular dark slabs: every texel belongs to the nearest of a set of wrapped points.</summary>
        Texture2D CaveFloor()
        {
            const int N = 128;
            var r = new System.Random(9);
            var pts = new Vector3[26];
            for (int i = 0; i < pts.Length; i++) pts[i] = new Vector3(r.Next(N), r.Next(N), 0.85f + (float)r.NextDouble() * 0.3f);
            var p = new PixelPaint(N, N);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float a = 1e9f, b = 1e9f, shade = 1f;
                    foreach (var q in pts)
                    {
                        float dx = Mathf.Abs(x - q.x), dy = Mathf.Abs(y - q.y);
                        dx = Mathf.Min(dx, N - dx);
                        dy = Mathf.Min(dy, N - dy);
                        float dist = Mathf.Sqrt(dx * dx + dy * dy);
                        if (dist < a) { b = a; a = dist; shade = q.z; }
                        else if (dist < b) b = dist;
                    }
                    var c = PixelPaint.Shade(C(84, 98, 108), shade);
                    if (b - a < 1.6f) c = C(38, 48, 58);
                    else if (b - a < 3f) c = PixelPaint.Shade(c, 1.14f);
                    else if (r.NextDouble() < 0.07) c = PixelPaint.Shade(c, 0.86f);
                    p.Set(x, y, c);
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        /// <summary>A worn round stone platform with a carved ring.</summary>
        Texture2D Dais()
        {
            const int N = 320;
            var p = new PixelPaint(N, N);
            var r = new System.Random(14);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = x - N / 2f + 0.5f, dy = y - N / 2f + 0.5f, rad = Mathf.Sqrt(dx * dx + dy * dy);
                    if (rad > 158f) continue;
                    float ang = Mathf.Atan2(dy, dx) / (2f * Mathf.PI) + 0.5f;
                    int ring = rad < 56f ? 0 : rad < 108f ? 1 : 2;
                    float count = ring == 0 ? 6f : ring == 1 ? 12f : 20f;
                    float slot = ang * count + ring * 0.5f;
                    float toEdge = Mathf.Min(slot - Mathf.Floor(slot), Mathf.Ceil(slot) - slot) * 2f * Mathf.PI * rad / count;
                    float k = 0.94f + ((int)slot * 37 + ring * 11) % 5 * 0.03f;
                    var c = PixelPaint.Shade(C(142, 152, 156), k);
                    bool joint = toEdge < 1f || Mathf.Abs(rad - 56f) < 1f || Mathf.Abs(rad - 108f) < 1f;
                    if (rad > 155f) c = C(62, 76, 82);
                    else if (joint) c = C(84, 98, 104);
                    else if (rad > 128f && rad < 133f) c = C(70, 158, 134); // carved ring, catching the crystals' colour
                    else if (r.NextDouble() < 0.06) c = PixelPaint.Shade(c, 0.9f);
                    p.Set(x, y, c);
                }
            return p.ToTexture(Ctx);
        }

        Texture2D Rock()
        {
            var p = new PixelPaint(128, 128);
            var r = new System.Random(21);
            p.Fill(C(58, 70, 82));
            for (int i = 0; i < 70; i++)
            {
                int x = r.Next(128), y = r.Next(128), w = 8 + r.Next(20), h = 5 + r.Next(12);
                var c = PixelPaint.Shade(C(70, 84, 96), 0.75f + (float)r.NextDouble() * 0.5f);
                for (int yy = 0; yy < h; yy++)
                    for (int xx = yy / 2; xx < w - yy / 3; xx++)
                        p.SetWrap(x + xx, y + yy, yy == h - 1 ? PixelPaint.Shade(c, 1.2f) : yy == 0 ? PixelPaint.Shade(c, 0.6f) : c);
            }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Boulder()
        {
            var p = new PixelPaint(56, 44);
            p.Ellipse(28f, 16f, 26f, 22f, C(70, 84, 98));
            p.Ellipse(22f, 24f, 16f, 13f, C(94, 110, 122));
            p.Ellipse(18f, 29f, 8f, 5f, C(122, 140, 148));
            p.Rect(0, 0, 56, 5, C(52, 64, 78));
            var r = new System.Random(4);
            p.Map((x, y, c) => r.NextDouble() < 0.08 ? PixelPaint.Shade(c, 0.85f) : c);
            p.Outline(C(26, 34, 44));
            return p.ToTexture(Ctx);
        }

        /// <summary>A fan of faceted green shards that light themselves.</summary>
        Material Crystal(int seed)
        {
            var p = new PixelPaint(60, 64);
            var r = new System.Random(seed);
            for (int i = 0; i < 6; i++)
            {
                float lean = (i - 2.5f) * 0.22f + (float)(r.NextDouble() - 0.5) * 0.12f;
                int h = 30 + r.Next(26) - (int)(Mathf.Abs(lean) * 18f), w = 4 + r.Next(3);
                for (int y = 0; y < h; y++)
                {
                    float half = y > h - 9 ? w * (h - y) / 9f : w;
                    int cx = Mathf.RoundToInt(30f + (i - 2.5f) * 4f + lean * y);
                    for (int x = Mathf.CeilToInt(cx - half); x <= cx + half; x++)
                        p.Set(x, y, x < cx - 1 ? C(170, 255, 214) : x <= cx ? C(232, 255, 244) : y < 8 ? C(22, 110, 96) : C(46, 178, 140));
                }
            }
            p.Outline(C(12, 70, 66));
            return kit.Emissive(p.ToTexture(Ctx), new Color(0.2f, 0.34f, 0.28f));
        }

        Texture2D Pool()
        {
            var p = new PixelPaint(130, 80);
            p.Ellipse(65f, 40f, 63f, 38f, C(34, 64, 72));
            p.Ellipse(65f, 40f, 59f, 35f, C(44, 150, 138));
            p.Ellipse(60f, 43f, 44f, 24f, C(70, 190, 168));
            p.Ellipse(52f, 48f, 22f, 9f, C(130, 230, 200));
            for (int i = 0; i < 7; i++) p.Rect(22 + i * 12, 20 + i * 23 % 40, 12, 1, C(190, 250, 226));
            return p.ToTexture(Ctx);
        }

        Texture2D TinyCap()
        {
            var p = new PixelPaint(11, 12);
            for (int y = 5; y < 11; y++)
                for (int x = 0; x < 11; x++)
                    if (Mathf.Abs(x - 5) <= (y < 8 ? 5 : 11 - y + 1)) p.Set(x, y, C(180, 110, 220));
            p.Rect(4, 0, 3, 5, C(206, 200, 224));
            p.Set(3, 8, C(250, 226, 255));
            p.Set(7, 7, C(250, 226, 255));
            return p.ToTexture(Ctx);
        }

        /// <summary>The walker: a wide violet cap over a much narrower body.</summary>
        Texture2D Shroom()
        {
            var cream = C(240, 226, 206);
            var ink = C(44, 30, 56);
            var cap = new PixelPaint(60, 62);
            cap.Ellipse(30f, 34f, 28f, 25f, C(142, 84, 190));
            cap.Ellipse(22f, 46f, 12f, 8f, C(172, 112, 216));
            cap.Ellipse(18f, 49f, 5f, 3f, C(212, 164, 240));
            cap.Ellipse(40f, 42f, 5f, 4f, C(224, 200, 244)); // spots
            cap.Ellipse(12f, 36f, 4f, 3f, C(224, 200, 244));
            cap.Ellipse(29f, 37f, 3f, 2.5f, C(224, 200, 244));

            var p = new PixelPaint(60, 62);
            p.Rect(20, 0, 7, 5, C(120, 92, 110));            // feet
            p.Rect(33, 0, 7, 5, C(120, 92, 110));
            p.Ellipse(30f, 17f, 14f, 14f, cream);            // body
            p.Map((x, y, c) => x > 36 && y > 4 ? C(220, 200, 186) : c);
            for (int y = 27; y < 62; y++)                    // the cap, cut flat underneath
                for (int x = 0; x < 60; x++)
                    if (cap.Solid(x, y)) p.Set(x, y, y < 30 ? C(96, 52, 140) : cap.Get(x, y));
            p.Rect(20, 15, 4, 6, ink);                       // eyes, looking left
            p.Rect(30, 15, 4, 6, ink);
            p.Rect(20, 19, 2, 2, C(255, 255, 255));
            p.Rect(30, 19, 2, 2, C(255, 255, 255));
            p.Line(18, 25, 24, 22, ink, 2);                  // angry brows
            p.Line(30, 22, 36, 25, ink, 2);
            p.Rect(25, 10, 4, 2, C(120, 60, 80));
            p.Outline(C(48, 28, 66));
            return p.ToTexture(Ctx);
        }

        /// <summary>Sword standing on its grip, blade up. 67 dots long, so the tip reaches the end of the hitbox when thrust.</summary>
        Texture2D Sword()
        {
            var p = new PixelPaint(15, 68);
            p.Rect(6, 0, 3, 9, C(92, 58, 52));               // grip
            p.Rect(5, 0, 5, 2, C(255, 220, 100));
            p.Rect(2, 9, 11, 3, C(255, 220, 100));           // guard
            p.Rect(2, 9, 11, 1, C(206, 166, 66));
            for (int y = 12; y < 67; y++)
            {
                int half = y > 61 ? (67 - y) / 2 : 3;
                p.Rect(7 - half, y, half, 1, C(246, 252, 255));
                p.Set(7, y, C(206, 220, 230));
                p.Rect(8, y, half, 1, C(164, 184, 204));
            }
            p.Outline(C(36, 44, 62));
            return p.ToTexture(Ctx);
        }

        Texture2D Streak()
        {
            var p = new PixelPaint(16, 64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 16; x++)
                    p.Set(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - Mathf.Abs(x - 7.5f) / 7.5f) * y / 63f));
            return p.ToTexture(Ctx, smooth: true);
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

        Texture2D Burst()
        {
            var p = new PixelPaint(48, 48);
            for (int y = 0; y < 48; y++)
                for (int x = 0; x < 48; x++)
                {
                    float dx = x - 23.5f, dy = y - 23.5f, rad = Mathf.Sqrt(dx * dx + dy * dy);
                    float spike = Mathf.Pow(Mathf.Abs(Mathf.Cos(Mathf.Atan2(dy, dx) * 3f)), 5f);
                    if (rad < 5f + 18f * spike) p.Set(x, y, new Color32(255, 255, 255, 255));
                }
            return p.ToTexture(Ctx);
        }
    }
}
