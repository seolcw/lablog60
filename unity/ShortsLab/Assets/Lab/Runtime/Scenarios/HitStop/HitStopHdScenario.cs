using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Hitstop again, staged in HD-2D: pixel-art characters in a lit 3D courtyard with shadows,
    /// depth of field, bloom and fog. The rules and timings are the same as HitStopScenario
    /// (positions are still counted in its 72-wide pixel units; 1 unit there = 0.1 world units here).
    /// before = no freeze, after = freeze for `hitstop` frames (default 6).
    /// </summary>
    public sealed class HitStopHdScenario : Scenario
    {
        public override string Id => "hitstophd";
        public override string[] Variants => new[] { "before", "after" };
        public override float DurationSeconds => 4.5f;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        // ---- Tuning (same values as HitStopScenario) ----
        const float WalkSpeed = 45f;
        const int StartupFrames = 5;
        const int ActiveFrames = 3;
        const int RecoveryFrames = 12;
        const int FlashFrames = 5;
        const float DummySpring = 300f;
        const float DummyDamping = 9f;
        const float HitImpulse = -280f;
        const float DummyX = 54f;

        // Tick strip on the HUD: one cell per simulation tick, newest on the right.
        const int StripCells = 30;
        enum Cell : byte { Empty, Normal, NormalAlt, Frozen, Hit }

        enum PlayerState { Free, Attack }

        readonly Cell[] strip = new Cell[StripCells];
        int stripTick;

        int hitstopFrames, hitstopLeft, flashLeft;
        int simTicks; // ticks that actually advanced the world (frozen ticks are not counted)

        float playerX = 12f;
        bool walking;
        PlayerState state;
        int attackFrame;
        bool attackConnected;
        float dummyAngle, dummyAngVel, dummyShake;

        Hd2dKit kit;
        Mascot hero;
        Transform dummy, burst;
        MeshRenderer dummyRenderer;
        MaterialPropertyBlock dummyProps;
        Light hitLight;

        struct Spark { public Transform T; public Vector2 P, V; public int Life; }
        readonly List<Spark> sparks = new List<Spark>();
        readonly System.Random rng = new System.Random(1234);

        struct Petal { public Transform T; public float X, Z, Phase, Speed, Offset; }
        readonly List<Petal> petals = new List<Petal>();

        static float WorldX(float px) => (px - 36f) * 0.1f;

        protected override void Setup()
        {
            hitstopFrames = Variant == "after" ? Ctx.Params.GetInt("hitstop", 6) : 0;
            kit = new Hd2dKit(Ctx);

            // Camera: looks slightly down at the fighters; the focus plane is where they stand (z = 0).
            Ctx.Camera.transform.position = new Vector3(0.6f, 3.99f, -12.54f);
            Ctx.Camera.transform.rotation = Quaternion.Euler(9f, 0f, 0f);
            Ctx.Camera.fieldOfView = 40f;
            Ctx.Background = new Color(0.05f, 0.06f, 0.14f);
            Ctx.Look.FocusDistance = 12.9f;
            Ctx.Look.FocusRange = 1.1f;
            Ctx.Look.FocusFalloff = 3.6f;
            Ctx.Look.Vignette = 1.25f;

            BuildStage();
            BuildActors();
        }

        // ------------------------------------------------------------------ stage

        void BuildStage()
        {
            kit.Sun(new Vector3(0.58f, -0.52f, 0.62f), new Color(0.62f, 0.72f, 1f), 1.1f); // low moon: long shadows to the back right

            var stone = kit.Lit(StoneFloor());
            var plain = kit.Lit(PlainStone());
            var wood = kit.Lit(Wood());
            kit.Box("Floor", new Vector3(-10f, -0.5f, -9f), new Vector3(11f, 0f, 3.2f), stone, false);
            kit.Box("FarGround", new Vector3(-60f, -0.6f, 3.2f), new Vector3(60f, -0.02f, 70f), kit.Lit(Grass()), false);

            kit.Box("Wall", new Vector3(-10f, 0f, 3.2f), new Vector3(11f, 2.4f, 3.5f), kit.Lit(Plaster()));
            kit.Box("WallCap", new Vector3(-10.2f, 2.4f, 3f), new Vector3(11.2f, 2.64f, 3.7f), kit.Lit(RoofTiles()));

            Lantern(-2.05f, 1.9f, plain, wood);
            Lantern(3.2f, 1.5f, plain, wood);

            kit.Box("CrateA", new Vector3(-3.3f, 0f, 2.3f), new Vector3(-2.6f, 0.7f, 3f), wood);
            kit.Box("CrateB", new Vector3(-3.15f, 0.7f, 2.4f), new Vector3(-2.7f, 1.15f, 2.85f), wood);
            kit.Box("Post", new Vector3(3.9f, 0f, 2.6f), new Vector3(4.05f, 1.5f, 2.75f), wood);

            Tree(-3.4f, 5.6f, wood, 11);
            Tree(4.6f, 6.4f, wood, 23);

            // Far backdrop: mountains, sky, stars and the moon. They are unlit; the fog pass hazes them.
            kit.Card("Mountains", kit.Unlit(Mountains(), Color.white), 170f, 26f, new Vector3(0f, -7f, 46f), false);
            kit.Card("Sky", kit.Unlit(Sky(), Color.white), 260f, 90f, new Vector3(0f, -20f, 90f), false);
            kit.Card("Stars", kit.Glow(Stars(), new Color(1.3f, 1.3f, 1.5f)), 120f, 60f, new Vector3(0f, 2f, 88f), false);
            kit.Card("Moon", kit.Unlit(Moon(), new Color(1.5f, 1.45f, 1.25f)), 3.6f, 3.6f, new Vector3(7.5f, 10.2f, 75f), false);
            kit.Card("MoonGlow", kit.Glow(Radial(), new Color(0.5f, 0.55f, 0.8f, 0.5f)), 16f, 16f, new Vector3(7.5f, 4f, 74f), false);

            // Out-of-focus grass close to the camera.
            var tuft = kit.Lit(GrassTuft());
            float[] tx = { -1.25f, -0.75f, 2.05f, 2.5f, -0.2f, 1.5f };
            float[] tz = { -4.2f, -5f, -4.3f, -5.1f, -6.2f, -6.4f };
            for (int i = 0; i < tx.Length; i++)
                kit.Sprite("Tuft", tuft, new Vector3(tx[i], 0f, tz[i]), true, 1.2f);

            // Warm fill from the camera side, so the lantern light reaches the faces of the sprites.
            kit.Point("Fill", new Vector3(-1.9f, 1.7f, -1.6f), new Color(1f, 0.66f, 0.36f), 0.9f, 7f);

            // Falling petals. They move with the simulation, so they hang in the air during a freeze.
            var petalMat = kit.Unlit(kit.White, new Color(0.95f, 0.66f, 0.76f));
            var pr = new System.Random(77);
            for (int i = 0; i < 46; i++)
            {
                var card = kit.Card("Petal", petalMat, 0.07f, 0.045f, Vector3.zero, false);
                petals.Add(new Petal
                {
                    T = card.transform,
                    X = Mathf.Lerp(-4.5f, 5.5f, (float)pr.NextDouble()),
                    Z = Mathf.Lerp(-5f, 3f, (float)pr.NextDouble()),
                    Phase = (float)pr.NextDouble() * 6.28f,
                    Speed = Mathf.Lerp(0.012f, 0.022f, (float)pr.NextDouble()),
                    Offset = (float)pr.NextDouble() * 6f,
                });
            }
        }

        void Lantern(float x, float z, Material stone, Material wood)
        {
            kit.Box("LanternBase", new Vector3(x - 0.24f, 0f, z - 0.24f), new Vector3(x + 0.24f, 0.12f, z + 0.24f), stone);
            kit.Box("LanternPost", new Vector3(x - 0.09f, 0.12f, z - 0.09f), new Vector3(x + 0.09f, 0.95f, z + 0.09f), stone);
            kit.Box("LanternShelf", new Vector3(x - 0.27f, 0.95f, z - 0.27f), new Vector3(x + 0.27f, 1.05f, z + 0.27f), stone);
            kit.Box("LanternLight", new Vector3(x - 0.18f, 1.05f, z - 0.18f), new Vector3(x + 0.18f, 1.42f, z + 0.18f),
                kit.Emissive(Paper(), new Color(2.4f, 1.5f, 0.7f)), false);
            for (int i = 0; i < 4; i++)
            {
                float cx = x + (i % 2 == 0 ? -0.19f : 0.19f), cz = z + (i < 2 ? -0.19f : 0.19f);
                kit.Box("LanternFrame", new Vector3(cx - 0.025f, 1.05f, cz - 0.025f), new Vector3(cx + 0.025f, 1.42f, cz + 0.025f), wood, false);
            }
            kit.Box("LanternRoof", new Vector3(x - 0.36f, 1.42f, z - 0.36f), new Vector3(x + 0.36f, 1.52f, z + 0.36f), stone);
            kit.Box("LanternTop", new Vector3(x - 0.18f, 1.52f, z - 0.18f), new Vector3(x + 0.18f, 1.62f, z + 0.18f), stone);

            kit.Point("LanternGlow", new Vector3(x, 1.25f, z - 0.45f), new Color(1f, 0.62f, 0.3f), 1.7f, 6.5f);
            kit.Card("LanternHalo", kit.Glow(Radial(), new Color(1f, 0.58f, 0.24f, 0.55f)), 2.2f, 2.2f, new Vector3(x, 0.15f, z - 0.3f), false);
        }

        void Tree(float x, float z, Material wood, int seed)
        {
            kit.Box("Trunk", new Vector3(x - 0.22f, 0f, z - 0.22f), new Vector3(x + 0.22f, 3.6f, z + 0.22f), wood);
            var r = new System.Random(seed);
            for (int i = 0; i < 10; i++)
            {
                var leaves = kit.Lit(Foliage(seed * 10 + i));
                float ox = Mathf.Lerp(-2.1f, 2.1f, (float)r.NextDouble());
                float oy = Mathf.Lerp(2.3f, 4.6f, (float)r.NextDouble()) - Mathf.Abs(ox) * 0.4f;
                kit.Sprite("Leaves", leaves, new Vector3(x + ox, oy, z - 0.4f + i * 0.12f), true, 1.7f);
            }
        }

        void BuildActors()
        {
            hero = new Mascot(Ctx, "Hero", MascotLook.Hero(), 0, Hd2dKit.Dot);
            hero.UseInStage(kit.Lit(kit.White, sprite: true), 0f);

            dummyRenderer = kit.Sprite("Dummy", kit.Lit(Dummy()), new Vector3(WorldX(DummyX), 0f, 0.02f));
            dummy = dummyRenderer.transform;
            dummyProps = new MaterialPropertyBlock();

            var sparkMat = kit.Glow(kit.White, new Color(3f, 2.1f, 0.6f));
            for (int i = 0; i < 16; i++)
            {
                var card = kit.Card("Spark", sparkMat, 0.07f, 0.07f, Vector3.zero, false);
                card.enabled = false;
                sparks.Add(new Spark { T = card.transform });
            }

            burst = kit.Card("Burst", kit.Glow(Burst(), new Color(2.6f, 2.2f, 1.2f)), 1f, 1f, Vector3.zero, false).transform;
            burst.gameObject.SetActive(false);

            hitLight = kit.Point("HitLight", new Vector3(WorldX(DummyX) - 0.6f, 1.2f, -0.7f), new Color(1f, 0.9f, 0.6f), 0f, 6f);
        }

        // ------------------------------------------------------------------ rules (unchanged from HitStopScenario)

        public override void BuildScript(ScriptedInput s)
        {
            s.Hold(LabButton.Right, 0.3f, 1.0f)
             .Tap(LabButton.Attack, 1.3f)
             .Tap(LabButton.Attack, 2.3f)
             .Tap(LabButton.Attack, 3.3f);
        }

        public override void Tick(float dt)
        {
            PushStrip(hitstopLeft > 0 ? Cell.Frozen : stripTick % 2 == 0 ? Cell.Normal : Cell.NormalAlt);

            if (hitstopLeft > 0)
            {
                // Frozen: skip the update
                hitstopLeft--;
                dummyShake = hitstopLeft % 2 == 0 ? 0.04f : -0.04f; // victim only
                return;
            }
            dummyShake = 0f;
            simTicks++;

            if (flashLeft > 0) flashLeft--;
            TickPlayer(dt);
            TickDummy(dt);
            TickSparks(dt);
        }

        void PushStrip(Cell cell)
        {
            System.Array.Copy(strip, 1, strip, 0, StripCells - 1);
            strip[StripCells - 1] = cell;
            stripTick++;
        }

        void TickPlayer(float dt)
        {
            var input = Ctx.Input;
            if (state == PlayerState.Free)
            {
                float dir = (input.Held(LabButton.Right) ? 1f : 0f) - (input.Held(LabButton.Left) ? 1f : 0f);
                float before = playerX;
                playerX = Mathf.Clamp(playerX + dir * WalkSpeed * dt, 6f, DummyX - 22f);
                walking = playerX != before;

                if (input.Pressed(LabButton.Attack))
                {
                    state = PlayerState.Attack;
                    attackFrame = 0;
                    attackConnected = false;
                    walking = false;
                }
                return;
            }

            attackFrame++;
            if (IsActive && !attackConnected && Hitbox.Overlaps(DummyHurtbox)) OnHit();
            if (attackFrame >= StartupFrames + ActiveFrames + RecoveryFrames) state = PlayerState.Free;
        }

        void OnHit()
        {
            attackConnected = true;
            strip[StripCells - 1] = Cell.Hit;
            hitstopLeft = hitstopFrames;
            flashLeft = FlashFrames;
            dummyAngVel += HitImpulse;
            SpawnSparks(new Vector2(DummyHurtbox.xMin + 1f, 12f));
        }

        void TickDummy(float dt)
        {
            // Damped angular spring: a hit tips the sandbag over and it wobbles back upright.
            dummyAngVel += (-DummySpring * dummyAngle - DummyDamping * dummyAngVel) * dt;
            dummyAngle += dummyAngVel * dt;
        }

        void SpawnSparks(Vector2 at)
        {
            int spawned = 0;
            for (int i = 0; i < sparks.Count && spawned < 9; i++)
            {
                if (sparks[i].Life > 0) continue;
                float ang = Mathf.Lerp(100f, 260f, (float)rng.NextDouble()) * Mathf.Deg2Rad; // spray to the left
                float spd = Mathf.Lerp(70f, 140f, (float)rng.NextDouble());
                var s = sparks[i];
                s.P = at;
                s.V = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * spd;
                s.Life = 10 + rng.Next(8);
                sparks[i] = s;
                spawned++;
            }
        }

        void TickSparks(float dt)
        {
            for (int i = 0; i < sparks.Count; i++)
            {
                var s = sparks[i];
                if (s.Life <= 0) continue;
                s.V.y -= 300f * dt;
                s.V *= 0.94f;
                s.P += s.V * dt;
                s.Life--;
                if (s.P.y < 0f) s.Life = 0;
                sparks[i] = s;
            }
        }

        bool IsActive => state == PlayerState.Attack
                         && attackFrame > StartupFrames
                         && attackFrame <= StartupFrames + ActiveFrames;

        // Heights are measured from the ground here.
        Rect Hitbox => new Rect(playerX + 4f, 3f, 16f, 10f);
        Rect DummyHurtbox => new Rect(DummyX - 5f, 6f, 10f, 12f);

        // ------------------------------------------------------------------ drawing

        public override void SyncVisuals()
        {
            // Arm: pulled in during the wind-up, out for the active frames, then drawn back.
            float punch = -1f;
            float crouch = 0f;
            if (state == PlayerState.Attack)
            {
                int end = StartupFrames + ActiveFrames;
                if (attackFrame <= 3) crouch = 0.6f;
                else if (attackFrame <= StartupFrames) punch = (attackFrame - 3) / 3f;
                else if (attackFrame <= end) punch = 1f;
                else if (attackFrame <= end + 6) punch = 1f - (attackFrame - end) / 6f;
            }

            hero.Apply(new MascotPose
            {
                X = WorldX(playerX),
                FeetY = 0f,
                Side = 1,
                Walking = walking,
                WalkPhase = playerX * 5f * 0.075f, // 5 dots per logic pixel
                Punch = punch,
                Crouch = crouch,
                Frame = simTicks,
            });

            dummy.localPosition = new Vector3(WorldX(DummyX) + dummyShake, 0f, 0.02f);
            dummy.localRotation = Quaternion.Euler(0f, 0f, dummyAngle);
            dummyProps.SetFloat("_Flash", flashLeft > 0 ? 1f : 0f);
            dummyRenderer.SetPropertyBlock(dummyProps);

            float glow = flashLeft / (float)FlashFrames;
            hitLight.intensity = glow * 1.6f;
            burst.gameObject.SetActive(flashLeft > 0);
            if (flashLeft > 0)
            {
                float size = 0.7f + (1f - glow) * 1.1f;
                burst.localPosition = new Vector3(WorldX(DummyHurtbox.xMin) - 0.05f, 1.2f - size / 2f, -0.06f);
                burst.localScale = new Vector3(size, size, 1f);
            }

            foreach (var s in sparks)
            {
                bool on = s.Life > 0;
                if (s.T.gameObject.activeSelf != on) s.T.gameObject.SetActive(on);
                s.T.GetComponent<MeshRenderer>().enabled = on;
                if (on) s.T.localPosition = new Vector3(WorldX(s.P.x), s.P.y * 0.1f, -0.05f);
            }

            float t = simTicks;
            foreach (var p in petals)
            {
                float y = 5.6f - Mathf.Repeat(t * p.Speed + p.Offset, 6f);
                float x = p.X + 0.35f * Mathf.Sin(t * 0.03f + p.Phase) + Mathf.Repeat(t * 0.004f, 1f);
                p.T.localPosition = new Vector3(x, y, p.Z);
                p.T.localRotation = Quaternion.Euler(0f, 0f, t * 2.5f + p.Phase * 57f);
            }
        }

        static Color32 CellColor(Cell cell)
        {
            switch (cell)
            {
                case Cell.Frozen: return new Color32(255, 220, 100, 255); // brand yellow #ffdc64
                case Cell.Hit: return new Color32(255, 255, 255, 255);
                case Cell.NormalAlt: return new Color32(120, 136, 190, 255);
                default: return new Color32(86, 100, 150, 255);
            }
        }

        public override void DrawHud(DebugDraw d)
        {
            // Darken the bottom of the frame, where the captions go.
            for (int i = 0; i < 10; i++)
                d.Fill(new Rect(0f, i * 44f, LabConst.OutWidth, 44f), new Color(0.02f, 0.02f, 0.06f, 0.6f * (1f - i / 10f)));

            // Tick strip under the fighters.
            const float cellW = 28f, pitch = 32f, y = 500f, h = 34f;
            float x0 = (LabConst.OutWidth - StripCells * pitch) / 2f;
            d.Fill(new Rect(x0 - 12f, y - 10f, StripCells * pitch + 20f, h + 20f), new Color(0.03f, 0.04f, 0.1f, 0.72f));
            for (int i = 0; i < StripCells; i++)
            {
                if (strip[i] == Cell.Empty) continue;
                d.Fill(new Rect(x0 + i * pitch, y, cellW, h), CellColor(strip[i]));
            }
        }

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        Texture2D StoneFloor()
        {
            var p = new PixelPaint(128, 128);
            var r = new System.Random(7);
            var mortar = C(62, 60, 66);
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < 4; col++)
                {
                    int x0 = col * 32 + (row % 2) * 16, y0 = row * 32;
                    float k = 0.84f + (float)r.NextDouble() * 0.24f;
                    var slab = PixelPaint.Shade(C(152 + r.Next(8), 148, 140 - r.Next(8)), k);
                    for (int y = 0; y < 32; y++)
                        for (int x = 0; x < 32; x++)
                        {
                            Color32 c = slab;
                            if (x == 0 || y == 0) c = mortar;
                            else if (x == 1 || y == 31) c = PixelPaint.Shade(slab, 1.12f);
                            else if (x == 31 || y == 1) c = PixelPaint.Shade(slab, 0.84f);
                            else
                            {
                                double n = r.NextDouble();
                                if (n < 0.07) c = PixelPaint.Shade(slab, 0.88f);
                                else if (n < 0.1) c = PixelPaint.Shade(slab, 1.08f);
                            }
                            p.SetWrap(x0 + x, y0 + y, c);
                        }
                    if (r.NextDouble() < 0.45) // a crack
                    {
                        int cx = x0 + 4 + r.Next(22), cy = y0 + 4 + r.Next(22);
                        for (int s = 0; s < 7 + r.Next(8); s++)
                        {
                            p.SetWrap(cx, cy, PixelPaint.Shade(slab, 0.6f));
                            cx += r.Next(3) - 1;
                            cy += r.Next(2);
                            if (cx <= x0 + 1 || cx >= x0 + 30 || cy >= y0 + 30) break;
                        }
                    }
                    if (r.NextDouble() < 0.35) // moss in a corner
                        for (int s = 0; s < 9; s++)
                            p.SetWrap(x0 + 2 + r.Next(7), y0 + 2 + r.Next(5), C(86 + r.Next(20), 122 + r.Next(20), 78));
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D PlainStone()
        {
            var p = new PixelPaint(32, 32).Fill(C(150, 148, 144));
            var r = new System.Random(3);
            p.Map((x, y, c) => PixelPaint.Shade(c, 0.9f + (float)r.NextDouble() * 0.2f));
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Wood()
        {
            var p = new PixelPaint(32, 32);
            var r = new System.Random(5);
            for (int y = 0; y < 32; y++)
            {
                int plank = y / 8;
                var wood = PixelPaint.Shade(C(124, 86, 58), 0.88f + (plank * 37 % 5) * 0.05f);
                for (int x = 0; x < 32; x++)
                {
                    Color32 c = wood;
                    if (y % 8 == 0) c = PixelPaint.Shade(wood, 0.55f);
                    else if (y % 8 == 7) c = PixelPaint.Shade(wood, 1.12f);
                    else if (r.NextDouble() < 0.12) c = PixelPaint.Shade(wood, 0.84f);
                    p.Set(x, y, c);
                }
            }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Plaster()
        {
            var p = new PixelPaint(64, 128);
            var r = new System.Random(9);
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 64; x++)
                {
                    Color32 c;
                    if (y < 40)
                    {
                        var plank = PixelPaint.Shade(C(96, 66, 48), 0.9f + ((x / 16) * 53 % 4) * 0.06f);
                        c = x % 16 == 0 ? PixelPaint.Shade(plank, 0.55f) : r.NextDouble() < 0.1 ? PixelPaint.Shade(plank, 0.85f) : plank;
                    }
                    else if (y < 45 || y >= 114)
                        c = y == 44 || y == 127 ? C(108, 76, 54) : C(74, 50, 38);
                    else
                    {
                        c = PixelPaint.Shade(C(216, 204, 180), 0.96f + (float)r.NextDouble() * 0.07f);
                        if (y < 52) c = PixelPaint.Shade(c, 0.9f + (y - 45) * 0.014f); // grime above the beam
                    }
                    p.Set(x, y, c);
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D RoofTiles()
        {
            var p = new PixelPaint(32, 16);
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 32; x++)
                {
                    int tx = x % 8;
                    var c = C(64, 72, 98);
                    if (tx == 0) c = C(34, 38, 56);
                    else if (tx <= 2) c = C(92, 102, 132);
                    else if (tx >= 6) c = C(50, 56, 80);
                    if (y % 8 == 0) c = PixelPaint.Shade(c, 0.7f);
                    p.Set(x, y, c);
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Paper()
        {
            var p = new PixelPaint(16, 16).Fill(C(255, 226, 164));
            var r = new System.Random(2);
            p.Map((x, y, c) => r.NextDouble() < 0.15 ? PixelPaint.Shade(c, 0.93f) : c);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Grass()
        {
            var p = new PixelPaint(64, 64).Fill(C(58, 96, 66));
            var r = new System.Random(4);
            p.Map((x, y, c) =>
            {
                double n = r.NextDouble();
                return n < 0.12 ? C(80, 126, 78) : n < 0.24 ? C(44, 78, 58) : c;
            });
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Foliage(int seed)
        {
            var p = new PixelPaint(72, 56);
            var r = new System.Random(seed);
            var blobs = new List<Vector3>();
            for (int i = 0; i < 13; i++)
            {
                float a = (float)r.NextDouble() * 6.28f, d = (float)r.NextDouble();
                blobs.Add(new Vector3(36f + Mathf.Cos(a) * d * 22f, 28f + Mathf.Sin(a) * d * 14f, 7f + (float)r.NextDouble() * 6f));
            }
            foreach (var b in blobs) p.Ellipse(b.x, b.y, b.z, b.z, C(176, 86, 124));
            foreach (var b in blobs) p.Ellipse(b.x - 1f, b.y + 2f, b.z - 2f, b.z - 2f, C(224, 130, 164));
            foreach (var b in blobs) p.Ellipse(b.x - 3f, b.y + 4f, b.z - 5f, b.z - 5f, C(248, 188, 206));
            p.Map((x, y, c) => r.NextDouble() < 0.06 ? C(255, 220, 230) : r.NextDouble() < 0.05 ? C(150, 70, 110) : c);
            p.Outline(C(98, 46, 80));
            return p.ToTexture(Ctx);
        }

        Texture2D Mountains()
        {
            var p = new PixelPaint(256, 72);
            for (int x = 0; x < 256; x++)
            {
                float far = 34f + 16f * Mathf.Sin(x * 0.045f) + 9f * Mathf.Sin(x * 0.11f + 1.7f) + 4f * Mathf.Sin(x * 0.31f);
                float near = 18f + 10f * Mathf.Sin(x * 0.06f + 2.4f) + 5f * Mathf.Sin(x * 0.17f) + 2f * Mathf.Sin(x * 0.43f);
                for (int y = 0; y < 72; y++)
                {
                    if (y < near) p.Set(x, y, y > near - 2f ? C(70, 84, 132) : C(40, 50, 92));
                    else if (y < far) p.Set(x, y, y > far - 3f ? C(132, 146, 198) : C(84, 98, 156));
                }
            }
            return p.ToTexture(Ctx);
        }

        Texture2D Sky()
        {
            var p = new PixelPaint(2, 64);
            for (int y = 0; y < 64; y++)
            {
                float k = y / 63f;
                var c = Color.Lerp(new Color(0.36f, 0.3f, 0.5f), new Color(0.05f, 0.07f, 0.18f), Mathf.Sqrt(k));
                p.Set(0, y, c);
                p.Set(1, y, c);
            }
            return p.ToTexture(Ctx, smooth: true);
        }

        Texture2D Stars()
        {
            var p = new PixelPaint(480, 240);
            var r = new System.Random(8);
            for (int i = 0; i < 260; i++)
            {
                byte a = (byte)(90 + r.Next(165));
                p.Set(r.Next(480), 40 + r.Next(200), new Color32(255, 255, 255, a));
            }
            return p.ToTexture(Ctx);
        }

        Texture2D Moon()
        {
            var p = new PixelPaint(40, 40);
            p.Ellipse(20f, 20f, 18f, 18f, C(250, 244, 214));
            p.Ellipse(14f, 25f, 4f, 4f, C(228, 218, 184));
            p.Ellipse(25f, 14f, 5f, 4f, C(228, 218, 184));
            p.Ellipse(27f, 27f, 2.5f, 2.5f, C(228, 218, 184));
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

        Texture2D Burst()
        {
            var p = new PixelPaint(48, 48);
            for (int y = 0; y < 48; y++)
                for (int x = 0; x < 48; x++)
                {
                    float dx = x - 23.5f, dy = y - 23.5f;
                    float rad = Mathf.Sqrt(dx * dx + dy * dy);
                    float spike = Mathf.Pow(Mathf.Abs(Mathf.Cos(Mathf.Atan2(dy, dx) * 4f)), 6f);
                    if (rad < 5f + 18f * spike) p.Set(x, y, new Color32(255, 255, 255, 255));
                }
            return p.ToTexture(Ctx);
        }

        Texture2D GrassTuft()
        {
            var p = new PixelPaint(44, 40);
            var r = new System.Random(6);
            for (int i = 0; i < 16; i++)
            {
                int bx = 6 + r.Next(32), h = 14 + r.Next(24), lean = r.Next(13) - 6;
                var c = i % 3 == 0 ? C(92, 140, 84) : i % 3 == 1 ? C(60, 104, 70) : C(44, 80, 60);
                p.Line(bx, 0, bx + lean, h, c, 3);
                p.Line(bx + 1, 0, bx + lean + 1, h - 3, c, 1);
            }
            p.Outline(C(24, 44, 40));
            return p.ToTexture(Ctx);
        }

        /// <summary>Training dummy: a stuffed sack on a post. 46 x 92 dots, about as tall as the hero.</summary>
        Texture2D Dummy()
        {
            var p = new PixelPaint(46, 92);
            var sack = C(202, 168, 116);
            p.Rect(8, 0, 30, 5, C(104, 72, 50));       // foot
            p.Rect(20, 5, 6, 28, C(124, 86, 58));      // post
            p.Rect(20, 5, 2, 28, C(150, 108, 72));
            p.Ellipse(23f, 60f, 19f, 30f, sack);       // body
            p.Rect(19, 87, 8, 4, sack);                // tied top
            p.Map((x, y, c) =>
            {
                if (y < 33) return c;
                if (x > 31) return PixelPaint.Shade(c, 0.8f);
                if (x < 12) return PixelPaint.Shade(c, 1.1f);
                return ((x * 7 + y * 13) % 11 == 0) ? PixelPaint.Shade(c, 0.92f) : c; // weave
            });
            for (int x = 5; x < 42; x++)               // red band
                for (int y = 72; y < 78; y++)
                    if (p.Solid(x, y)) p.Set(x, y, x > 31 ? C(150, 44, 44) : C(196, 60, 54));
            for (int x = 6; x < 41; x += 4)            // seam
                if (p.Solid(x, 44)) p.Rect(x, 44, 2, 1, C(120, 92, 62));
            p.Rect(26, 36, 8, 7, C(176, 140, 96));     // patch
            p.Rect(26, 42, 8, 1, C(120, 92, 62));
            p.Rect(26, 36, 1, 7, C(120, 92, 62));
            var ink = C(60, 42, 34);
            p.Rect(14, 60, 3, 5, ink);                 // eyes
            p.Rect(29, 60, 3, 5, ink);
            for (int x = 16; x <= 30; x++) p.Set(x, 52 + (x / 2 % 2), ink); // stitched mouth
            p.Outline(ink);
            return p.ToTexture(Ctx);
        }
    }
}
