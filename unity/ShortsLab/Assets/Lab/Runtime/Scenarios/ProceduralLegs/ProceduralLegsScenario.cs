using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// A giant eight-legged robot walks over rough stones without a single animation clip (HD-2D stage, autumn valley).
    /// The rules live in LegWalker; this file is the stage and the drawing.
    ///   before    a fixed walk cycle that never looks at the ground
    ///   after     procedural legs: plant, step when too far, take turns, body follows the feet
    ///   together  the same without taking turns
    /// In manual control, up/down walk and left/right turn.
    /// Parameters: rules (1..4, how many of the four rules are on), step (meters a foot may fall behind),
    /// view (0 follow, 1 low and close, 2 one leg, 3 from above, 4 front, 5 the knee, 6 one foot from above), hud=0 (hide the markers).
    /// The "Hitboxes" switch of the lab hides the markers too.
    /// </summary>
    public sealed class ProceduralLegsScenario : Scenario
    {
        public override string Id => "legs";
        public override string[] Variants => new[] { "before", "after", "together" };
        public override float DurationSeconds => 9f;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        const float WalkSpeed = 1.7f;
        const float TurnSpeed = 0.9f;
        const float PathRadius = 14f;
        const float Edge = 21f;          // manual control stays inside this
        const float MissLimit = 0.1f;    // a planted foot this far from the stone counts as a miss

        static readonly Color Yellow = new Color32(255, 220, 100, 255); // brand yellow #ffdc64
        static readonly Color Red = new Color32(220, 44, 52, 255);      // brand red #dc2c34
        static readonly Color White = new Color(0.95f, 0.97f, 1f);

        StoneField ground;
        LegWalker walker;
        int ticks, view, planted, missed, mostInAir;
        float farthest, lookHeight;
        bool markers, manual;
        float shownYaw;

        Hd2dKit kit;
        Mascot hero;
        Transform hull;
        Transform[,] bones;
        Transform[] knees, feet;
        readonly List<Transform> cards = new List<Transform>(); // flat scenery, always turned to the camera
        Transform[] leaves;
        Vector3[] leafSeed;

        protected override void Setup()
        {
            view = Ctx.Params.GetInt("view", 0);
            markers = Ctx.Params.GetBool("hud", true);
            int rules = Ctx.Params.GetInt("rules", 4);

            ground = new StoneField(11);
            walker = new LegWalker(ground, new Vector3(-PathRadius, 0f, 0f), 0f)
            {
                Loop = Variant == "before",
                Stepping = rules >= 2,
                TakeTurns = rules >= 3 && Variant != "together",
                BodyFollows = rules >= 4,
                StepDistance = Ctx.Params.GetFloat("step", 0.9f),
            };

            kit = new Hd2dKit(Ctx);
            BuildLook();
            BuildGround();
            BuildScenery();
            BuildRobot();
            shownYaw = walker.Heading;
            lookHeight = LookPoint().y;
        }

        // ------------------------------------------------------------------ rules

        public override void Tick(float dt)
        {
            ticks++;
            float walk = (Ctx.Input.Held(LabButton.Up) ? 1f : 0f) - (Ctx.Input.Held(LabButton.Down) ? 1f : 0f);
            float turn = (Ctx.Input.Held(LabButton.Right) ? 1f : 0f) - (Ctx.Input.Held(LabButton.Left) ? 1f : 0f);
            if (walk != 0f || turn != 0f) manual = true;

            if (!manual) walker.Tick(dt, WalkSpeed, WalkSpeed / PathRadius); // a wide circle
            else
            {
                Vector3 next = walker.Position + walker.Forward * walk;
                if (Mathf.Abs(next.x) > Edge || Mathf.Abs(next.z) > Edge) walk = 0f;
                walker.Tick(dt, walk * WalkSpeed, turn * TurnSpeed);
            }
            Measure();

            // the camera follows smoothly
            shownYaw = Mathf.Lerp(shownYaw, walker.Heading, 0.08f);
            lookHeight = Mathf.Lerp(lookHeight, LookPoint().y, 0.06f);
        }

        void Measure()
        {
            foreach (var leg in walker.Legs)
            {
                if (!walker.Loop) farthest = Mathf.Max(farthest, walker.Away(leg));
                if (leg.InAir) continue;
                planted++;
                if (Misses(leg)) missed++;
            }
            mostInAir = Mathf.Max(mostInAir, walker.FeetInAir);
            if (ticks % 270 == 0)
                Debug.Log($"[ShortsLab] legs {Variant}: tick {ticks}, walked {walker.Distance:F1} m, planted feet off the stone {100f * missed / Mathf.Max(1, planted):F0}%, most feet in the air {mostInAir}, farthest foot so far {farthest:F2} m");
        }

        bool Misses(Leg leg) => !leg.InAir && Mathf.Abs(walker.Gap(leg)) > MissLimit;

        // ------------------------------------------------------------------ stage

        void BuildLook()
        {
            var sky = new Color(0.6f, 0.82f, 0.88f);
            Ctx.Background = sky;
            Ctx.Look.FogColor = sky;
            Ctx.Look.FogStart = 24f;
            Ctx.Look.FogEnd = 85f;
            Ctx.Look.FogMax = 0.6f;
            Ctx.Look.FocusFalloff = 14f;
            Ctx.Look.BloomThreshold = 0.95f;
            Ctx.Look.BloomIntensity = 0.5f;
            Ctx.Look.Vignette = 0.55f;
            Ctx.Look.Contrast = 1.08f;
            Ctx.Look.Saturation = 1.12f;
            Ctx.Look.Ambient = new Color(0.42f, 0.46f, 0.56f);
            kit.Sun(new Vector3(0.55f, -0.85f, 0.35f), new Color(1f, 0.93f, 0.78f), 1.05f);
        }

        /// <summary>The camera circles the robot. Angles are measured from the robot's heading, toward the outside of its path.</summary>
        void Aim()
        {
            float time = ticks / 60f, side, up, distance, fov, lift = 0f;
            switch (view)
            {
                case 1: // low and head-on, between the front legs
                    side = Mathf.Lerp(-7f, 13f, Mathf.SmoothStep(0f, 1f, time / 9f));
                    up = 7f; distance = 8.6f; fov = 56f; lift = 0.15f;
                    break;
                case 2: // the second leg on the outside
                    side = 62f; up = 30f; distance = 8.2f; fov = 40f; lift = 0.1f;
                    break;
                case 3: // from above, to compare the two groups
                    side = 20f; up = 58f; distance = 15f; fov = 40f; lift = -2f;
                    break;
                case 4: // straight from the front, feet included
                    side = 0f; up = 7f; distance = 20.5f; fov = 42f; lift = -0.1f;
                    break;
                case 5: // the first leg from the side, to see the knee bend
                    side = -24f; up = 12f; distance = 10f; fov = 40f; lift = 1.2f;
                    break;
                case 6: // the second foot from above
                    side = 75f; up = 60f; distance = 8f; fov = 36f;
                    break;
                default: // between the first and the second leg, so neither hides the mascot
                    side = Mathf.Lerp(56f, 47f, time / 9f);
                    up = 21f; distance = 16.4f; fov = 42f; lift = -1f;
                    break;
            }
            var around = Quaternion.Euler(-up, shownYaw * Mathf.Rad2Deg - side, 0f);
            Vector3 look = LookPoint();
            look.y = lookHeight + lift;
            var cam = Ctx.Camera;
            cam.fieldOfView = fov;
            cam.transform.position = look + around * Vector3.forward * distance;
            cam.transform.rotation = Quaternion.LookRotation(look - cam.transform.position);
            Ctx.Look.FocusDistance = distance;
            Ctx.Look.FocusRange = 4.5f;
        }

        Vector3 LookPoint()
        {
            if (view == 2) return Vector3.Lerp(walker.Home(walker.Legs[1]), walker.Position, 0.18f);
            if (view == 5) return Vector3.Lerp(walker.Home(walker.Legs[0]), walker.Position, 0.3f);
            if (view == 6) return walker.Home(walker.Legs[1]);
            return walker.Position;
        }

        void BuildGround()
        {
            const float half = StoneField.Size * StoneField.Cell / 2f;
            kit.Box("Meadow", new Vector3(-120f, -2f, -120f), new Vector3(120f, 0.3f, 120f), kit.Lit(Grass()), false);

            // One top per column, and only the parts of the sides that stick out above the neighbor.
            var tops = new Quads();
            var sides = new Quads();
            var r = new System.Random(3);
            for (int z = 0; z < StoneField.Size; z++)
                for (int x = 0; x < StoneField.Size; x++)
                {
                    float h = ground.Column(x, z), x0 = x * StoneField.Cell - half, z0 = z * StoneField.Cell - half;
                    float x1 = x0 + StoneField.Cell, z1 = z0 + StoneField.Cell;
                    float patch = Mathf.PerlinNoise(x * 0.11f + 30f, z * 0.11f) + (float)r.NextDouble() * 0.28f;
                    Color moss = patch > 0.86f ? new Color(0.7f, 0.56f, 0.62f) : patch > 0.72f ? new Color(0.96f, 0.8f, 0.42f) : patch > 0.58f ? new Color(0.6f, 0.68f, 0.46f) : new Color(0.74f, 0.74f, 0.78f);
                    moss *= 0.9f + (float)r.NextDouble() * 0.2f;
                    var stone = Color.white * (0.86f + (float)r.NextDouble() * 0.22f);
                    tops.Add(new Vector3(x0, h, z0), new Vector3(x0, h, z1), new Vector3(x1, h, z1), new Vector3(x1, h, z0), Vector3.up, moss, 1f);
                    Wall(ground.Column(x, z - 1), new Vector3(x0, h, z0), new Vector3(x1, h, z0), Vector3.back);
                    Wall(ground.Column(x, z + 1), new Vector3(x1, h, z1), new Vector3(x0, h, z1), Vector3.forward);
                    Wall(ground.Column(x - 1, z), new Vector3(x0, h, z1), new Vector3(x0, h, z0), Vector3.left);
                    Wall(ground.Column(x + 1, z), new Vector3(x1, h, z0), new Vector3(x1, h, z1), Vector3.right);

                    void Wall(float neighbor, Vector3 a, Vector3 b, Vector3 normal)
                    {
                        if (neighbor >= h) return;
                        var down = Vector3.up * (h - neighbor);
                        sides.Add(a - down, a, b, b - down, normal, stone, (h - neighbor) / StoneField.Cell);
                    }
                }
            Spawn("Tops", tops.Build(Ctx), kit.Lit(Moss()), null);
            Spawn("Sides", sides.Build(Ctx), kit.Lit(Stone()), null);
        }

        // Trees stand inside and outside the robot's circle, never on it.
        void BuildScenery()
        {
            var r = new System.Random(21);
            Material[] trees =
            {
                kit.Lit(Tree(1, C(206, 44, 54), C(240, 96, 88)), sprite: true),
                kit.Lit(Tree(2, C(236, 182, 62), C(255, 226, 120)), sprite: true),
                kit.Lit(Tree(3, C(168, 36, 62), C(214, 70, 84)), sprite: true),
                kit.Lit(Tree(4, C(92, 142, 84), C(146, 186, 104)), sprite: true),
            };
            for (int i = 0; i < 9; i++) Plant(2f + (float)r.NextDouble() * 3.6f, 1.4f + (float)r.NextDouble() * 0.5f);
            for (int i = 0; i < 90; i++) Plant(31f + (float)r.NextDouble() * 26f, 2f + (float)r.NextDouble() * 1.4f);

            void Plant(float radius, float scale)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2f;
                var foot = new Vector3(Mathf.Sin(a) * radius, 0f, Mathf.Cos(a) * radius);
                foot.y = radius < 28f ? ground.HeightAt(foot) - 0.05f : 0.25f;
                cards.Add(kit.Sprite("Tree", trees[r.Next(trees.Length)], foot, true, scale).transform);
            }

            // Far mountains and clouds
            var far = kit.Unlit(Ridge(5, C(120, 166, 190), C(232, 242, 246)), Color.white);
            var near = kit.Unlit(Ridge(9, C(104, 140, 156), C(150, 178, 180)), Color.white);
            var cloud = kit.Unlit(Cloud(), Color.white);
            for (int i = 0; i < 12; i++)
            {
                float a = i / 12f * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                cards.Add(kit.Card("Far", far, 62f, 27f + i % 3 * 5f, dir * 104f, false).transform);
                cards.Add(kit.Card("Near", near, 48f, 12f + i % 4 * 2f, Quaternion.Euler(0f, 15f, 0f) * dir * 84f, false).transform);
                cards.Add(kit.Card("Cloud", cloud, 26f, 9f, Quaternion.Euler(0f, 8f, 0f) * dir * 98f + Vector3.up * (36f + i % 3 * 8f), false).transform);
            }

            // Falling leaves
            leaves = new Transform[70];
            leafSeed = new Vector3[leaves.Length];
            var redLeaf = kit.Lit(Leaf(C(220, 52, 58)), sprite: true);
            var goldLeaf = kit.Lit(Leaf(C(255, 214, 96)), sprite: true);
            for (int i = 0; i < leaves.Length; i++)
            {
                leaves[i] = kit.Sprite("Leaf", i % 2 == 0 ? redLeaf : goldLeaf, Vector3.zero, false).transform;
                leafSeed[i] = new Vector3((float)r.NextDouble() * 16f, (float)r.NextDouble() * 9f, (float)r.NextDouble() * 16f);
            }
        }

        // ------------------------------------------------------------------ robot

        void BuildRobot()
        {
            hull = new GameObject("Hull").transform;
            hull.SetParent(Ctx.Root, false);
            var plate = kit.Lit(Plate(C(226, 232, 238), C(150, 162, 178)));
            var dark = kit.Lit(Plate(C(70, 80, 104), C(44, 50, 70)));
            var accent = kit.Lit(Plate(C(220, 44, 52), C(150, 24, 36)));
            var lamp = kit.Emissive(Plain(C(255, 206, 70)), new Color(0.75f, 0.75f, 0.6f));

            Block(hull, dark, new Vector3(-0.78f, -0.3f, -1.2f), new Vector3(0.78f, 0.1f, 1.2f));
            Block(hull, plate, new Vector3(-0.95f, 0f, -1.35f), new Vector3(0.95f, 0.45f, 1.3f));
            Block(hull, accent, new Vector3(-0.97f, 0.16f, -1.37f), new Vector3(0.97f, 0.26f, 1.32f));
            Block(hull, plate, new Vector3(-0.7f, 0.45f, -1.15f), new Vector3(0.7f, 0.6f, 0.75f));
            Block(hull, dark, new Vector3(-0.55f, -0.12f, 1.3f), new Vector3(0.55f, 0.36f, 1.62f)); // face
            Block(hull, lamp, new Vector3(-0.42f, 0.04f, 1.6f), new Vector3(-0.14f, 0.26f, 1.66f));
            Block(hull, lamp, new Vector3(0.14f, 0.04f, 1.6f), new Vector3(0.42f, 0.26f, 1.66f));
            Block(hull, accent, new Vector3(-0.6f, 0.6f, -1.1f), new Vector3(0.6f, 0.95f, -0.85f)); // seat back
            Block(hull, dark, new Vector3(0.5f, 0.6f, -0.8f), new Vector3(0.56f, 1.9f, -0.74f));    // antenna
            Block(hull, lamp, new Vector3(0.46f, 1.9f, -0.84f), new Vector3(0.6f, 2.04f, -0.7f));

            bones = new Transform[LegWalker.LegCount, 3];
            knees = new Transform[LegWalker.LegCount * 2];
            feet = new Transform[LegWalker.LegCount];
            float[] thick = { 0.15f, 0.13f, 0.09f };
            var groupA = kit.Lit(Plate(C(248, 214, 104), C(190, 148, 58)));
            var groupB = kit.Lit(Plate(C(112, 196, 206), C(60, 128, 146)));
            for (int i = 0; i < LegWalker.LegCount; i++)
            {
                var leg = walker.Legs[i];
                for (int b = 0; b < 3; b++)
                {
                    float w = thick[b];
                    bones[i, b] = Block(Ctx.Root, b == 0 ? dark : plate, new Vector3(-w, -w, 0f), new Vector3(w, w, b == 0 ? LegWalker.MountLength : LegWalker.Bones[b - 1]));
                }
                var mark = leg.Group == 0 ? groupA : groupB;
                for (int k = 0; k < 2; k++) knees[i * 2 + k] = Block(Ctx.Root, k == 0 ? dark : mark, Vector3.one * -0.2f, Vector3.one * 0.2f);
                feet[i] = Block(Ctx.Root, mark, new Vector3(-0.2f, 0f, -0.2f), new Vector3(0.2f, 0.16f, 0.2f));
            }

            hero = new Mascot(Ctx, "Hero", MascotLook.Hero(), 0, 0.0155f);
            var skin = kit.Emissive(kit.White, new Color(0.42f, 0.42f, 0.42f)); // the sun is often behind it
            skin.SetFloat("_SpriteNormal", 1f);
            hero.UseInStage(skin, 0f);
        }

        Transform Block(Transform parent, Material mat, Vector3 min, Vector3 max)
        {
            var q = new Quads();
            Vector3 P(int x, int y, int z) => new Vector3(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z);
            q.Add(P(0, 0, 0), P(0, 1, 0), P(1, 1, 0), P(1, 0, 0), Vector3.back, Color.white, 1f);
            q.Add(P(1, 0, 1), P(1, 1, 1), P(0, 1, 1), P(0, 0, 1), Vector3.forward, Color.white, 1f);
            q.Add(P(0, 0, 1), P(0, 1, 1), P(0, 1, 0), P(0, 0, 0), Vector3.left, Color.white, 1f);
            q.Add(P(1, 0, 0), P(1, 1, 0), P(1, 1, 1), P(1, 0, 1), Vector3.right, Color.white, 1f);
            q.Add(P(0, 1, 0), P(0, 1, 1), P(1, 1, 1), P(1, 1, 0), Vector3.up, Color.white, 1f);
            q.Add(P(0, 0, 1), P(0, 0, 0), P(1, 0, 0), P(1, 0, 1), Vector3.down, Color.white, 1f);
            return Spawn("Block", q.Build(Ctx), mat, parent);
        }

        Transform Spawn(string name, Mesh mesh, Material mat, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : Ctx.Root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
            mr.receiveShadows = true;
            return go.transform;
        }

        // ------------------------------------------------------------------ drawing

        public override void SyncVisuals()
        {
            Aim();
            float yaw = Ctx.Camera.transform.eulerAngles.y;
            foreach (var card in cards) card.localRotation = Quaternion.Euler(0f, yaw, 0f);

            hull.localPosition = walker.Position;
            hull.localRotation = walker.Rotation;
            for (int i = 0; i < LegWalker.LegCount; i++)
            {
                var leg = walker.Legs[i];
                var j = leg.Joints;
                for (int b = 0; b < 3; b++)
                {
                    Vector3 from = b == 0 ? leg.Mount : j[b - 1];
                    bones[i, b].localPosition = from;
                    bones[i, b].localRotation = Quaternion.LookRotation(j[b] - from, Vector3.up);
                }
                for (int k = 0; k < 2; k++)
                {
                    knees[i * 2 + k].localPosition = j[k];
                    knees[i * 2 + k].localRotation = bones[i, k + 1].localRotation;
                }
                feet[i].localPosition = leg.Foot;
                feet[i].localRotation = Quaternion.Euler(0f, yaw, 0f);
            }

            PoseHero(yaw);

            for (int i = 0; i < leaves.Length; i++)
            {
                var s = leafSeed[i];
                float t = ticks / 60f;
                Vector3 p = walker.Position;
                leaves[i].localPosition = new Vector3(
                    p.x - 8f + Mathf.Repeat(s.x + t * 0.7f - p.x, 16f),
                    ground.HeightAt(p) + 9f - Mathf.Repeat(s.y + t * (0.7f + i % 4 * 0.12f), 9f),
                    p.z - 8f + Mathf.Repeat(s.z + Mathf.Sin(t + i) * 0.4f - p.z, 16f));
                // keep the space between the camera and the robot clear
                bool near = Ctx.Camera.WorldToScreenPoint(leaves[i].position).z < Ctx.Look.FocusDistance * 0.9f;
                leaves[i].localScale = near ? Vector3.zero : Vector3.one;
                leaves[i].localRotation = Quaternion.Euler(0f, yaw, ticks * 2f + i * 40f);
            }
        }

        // The mascot rides on the deck and waves its arms now and then.
        void PoseHero(float yaw)
        {
            Vector3 deck = walker.Position + walker.Rotation * new Vector3(0f, 0.6f, -0.1f);
            bool cheer = view == 1 || ticks % 260 < 70;
            hero.StageZ = deck.z;
            hero.Yaw = yaw;
            hero.Apply(new MascotPose
            {
                X = deck.x,
                FeetY = deck.y + (cheer ? Mathf.Abs(Mathf.Sin(ticks * 0.16f)) * 0.12f : 0f),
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
                d.Fill(new Rect(0f, i * 8f, LabConst.OutWidth, 8f), new Color(0.05f, 0.06f, 0.12f, 0.6f * (1f - i / 60f)));
            if (!markers || !Ctx.ShowDebug) return;

            if (view == 5) { DrawKnee(d); return; }
            if (walker.Loop) DrawMisses(d);
            else DrawHomes(d);
            DrawCount(d);
        }

        // Fixed loop: a red square on every foot that stands in the air or inside a stone.
        void DrawMisses(DebugDraw d)
        {
            foreach (var leg in walker.Legs)
            {
                if (!Misses(leg)) continue;
                Vector3 foot = leg.Foot, stone = ground.OnGround(foot);
                Dots(d, foot, stone, 12, 10f, Red);
                Vector3 s = Ctx.Camera.WorldToScreenPoint(foot + Vector3.up * 0.08f);
                for (int k = 0; k < 3; k++) d.Box(new Rect(s.x - 40f - k * 3f, s.y - 40f - k * 3f, 80f + k * 6f, 80f + k * 6f), Red);
            }
        }

        bool OneFoot => view == 2 || view == 6;

        // The first leg as points and lines: hip and foot are given, the knee is solved.
        void DrawKnee(DebugDraw d)
        {
            var j = walker.Legs[0].Joints;
            Dots(d, j[0], j[1], 16, 12f, White);
            Dots(d, j[1], j[2], 22, 12f, White);
            Mark("HIP", j[0], Yellow);
            Mark("KNEE", j[1], Red);
            Mark("FOOT", j[2], Yellow);

            void Mark(string name, Vector3 at, Color c)
            {
                Vector3 s = Ctx.Camera.WorldToScreenPoint(at);
                d.Fill(new Rect(s.x - 24f, s.y - 24f, 48f, 48f), White);
                d.Fill(new Rect(s.x - 18f, s.y - 18f, 36f, 36f), c);
                float w = HudFont.Width(name, 8f);
                d.Fill(new Rect(s.x - 60f - w, s.y - 30f, w + 24f, 60f), new Color(0.06f, 0.07f, 0.14f, 0.85f));
                HudFont.Draw(d, name, s.x - 48f - w, s.y - 20f, 8f, White);
            }
        }

        // Procedural: the circle a foot may stay in, and the line from home to the foot.
        void DrawHomes(DebugDraw d)
        {
            for (int i = 0; i < LegWalker.LegCount; i++)
            {
                if (OneFoot ? i != 1 : walker.Legs[i].Side > 0) continue; // the near side is enough
                var leg = walker.Legs[i];
                Vector3 home = walker.Home(leg);
                float used = walker.Away(leg) / walker.StepDistance;
                Color c = leg.InAir ? White : used > 0.9f ? Red : Yellow;
                int dots = OneFoot ? 44 : 26;
                float size = OneFoot ? 13f : 11f;
                for (int k = 0; k < dots; k++)
                {
                    float a = k / (float)dots * Mathf.PI * 2f;
                    Dot(d, home + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * walker.StepDistance, size, c);
                }
                Dot(d, home, size * 2f, c);
                Dots(d, home, leg.Foot, OneFoot ? 14 : 8, size, c);
            }
        }

        void DrawCount(DebugDraw d)
        {
            int misses = 0;
            foreach (var leg in walker.Legs) if (Misses(leg)) misses++;
            bool loop = walker.Loop;
            string label = loop ? "FEET MISSING THE STONE" : OneFoot ? "DISTANCE FROM HOME" : "FEET IN THE AIR";
            string value = loop ? misses.ToString() : OneFoot ? $"{walker.Away(walker.Legs[1]).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)} / {walker.StepDistance.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)} M" : walker.FeetInAir.ToString();
            Color c = loop ? (misses > 0 ? Red : White) : !OneFoot && walker.FeetInAir > 4 ? Red : Yellow;
            d.Fill(new Rect(270f, 440f, 540f, 142f), new Color(0.06f, 0.07f, 0.14f, 0.82f));
            Centered(label, 536f, 5f, White);
            Centered(value, 458f, OneFoot && !loop ? 10f : 13f, c);

            void Centered(string text, float y, float px, Color color) =>
                HudFont.Draw(d, text, (LabConst.OutWidth - HudFont.Width(text, px)) / 2f, y, px, color);
        }

        void Dots(DebugDraw d, Vector3 a, Vector3 b, int count, float size, Color c)
        {
            for (int i = 0; i <= count; i++) Dot(d, Vector3.Lerp(a, b, i / (float)count), size, c);
        }

        void Dot(DebugDraw d, Vector3 world, float size, Color c)
        {
            Vector3 s = Ctx.Camera.WorldToScreenPoint(world + Vector3.up * 0.05f);
            if (s.z > 0f) d.Fill(new Rect(s.x - size / 2f, s.y - size / 2f, size, size), c);
        }

        // ------------------------------------------------------------------ meshes

        /// <summary>Collects colored quads into one mesh.</summary>
        sealed class Quads
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int> tri = new List<int>();
            readonly List<Color32> colors = new List<Color32>();

            public void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color color, float tall)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                uv.Add(new Vector2(0f, 1f - tall)); uv.Add(new Vector2(0f, 1f)); uv.Add(new Vector2(1f, 1f)); uv.Add(new Vector2(1f, 1f - tall));
                color.a = 1f;
                for (int k = 0; k < 4; k++) { n.Add(normal); colors.Add(color); }
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }

            public Mesh Build(LabContext ctx)
            {
                var mesh = ctx.Own(new Mesh { name = "Quads", hideFlags = HideFlags.HideAndDontSave });
                mesh.indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetUVs(0, uv);
                mesh.SetColors(colors);
                mesh.SetTriangles(tri, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        Texture2D Plain(Color32 c) => new PixelPaint(2, 2).Fill(c).ToTexture(Ctx);

        Texture2D Moss()
        {
            var p = new PixelPaint(25, 25).Fill(C(214, 220, 206));
            var r = new System.Random(4);
            p.Map((x, y, c) =>
            {
                if (x == 0 || y == 0 || x == 24 || y == 24) return C(150, 160, 150);
                if (y == 23 || x == 1) return C(244, 248, 236);
                double n = r.NextDouble();
                return n < 0.12 ? C(184, 192, 178) : n < 0.2 ? C(240, 244, 228) : c;
            });
            return p.ToTexture(Ctx);
        }

        Texture2D Stone()
        {
            var p = new PixelPaint(25, 25).Fill(C(126, 130, 146));
            var r = new System.Random(6);
            p.Map((x, y, c) =>
            {
                if (y > 22) return C(176, 178, 192);
                if (x == 0 || x == 24) return C(84, 86, 106);
                double n = r.NextDouble();
                return n < 0.14 ? C(104, 108, 126) : n < 0.22 ? C(148, 152, 166) : c;
            });
            p.Rect(6, 12, 7, 1, C(88, 90, 110));
            p.Rect(13, 6, 6, 1, C(88, 90, 110));
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Grass()
        {
            var p = new PixelPaint(48, 48);
            var r = new System.Random(9);
            for (int y = 0; y < 48; y++)
                for (int x = 0; x < 48; x++)
                {
                    double n = r.NextDouble();
                    p.Set(x, y, n < 0.1 ? C(196, 176, 84) : n < 0.3 ? C(112, 148, 82) : C(132, 164, 92));
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        /// <summary>Metal plate: light edge on top, dark edge below, rivets.</summary>
        Texture2D Plate(Color32 body, Color32 shade)
        {
            var p = new PixelPaint(20, 20).Fill(body);
            p.Rect(0, 0, 20, 2, shade);
            p.Rect(18, 0, 2, 20, shade);
            p.Rect(0, 18, 20, 2, PixelPaint.Shade(body, 1.12f));
            p.Rect(3, 3, 2, 2, shade);
            p.Rect(14, 14, 2, 2, shade);
            p.Rect(0, 9, 20, 1, PixelPaint.Shade(body, 0.9f));
            return p.ToTexture(Ctx);
        }

        Texture2D Tree(int seed, Color32 body, Color32 light)
        {
            var p = new PixelPaint(110, 130);
            var r = new System.Random(seed);
            p.Rect(50, 0, 9, 60, C(94, 66, 62));
            p.Rect(50, 0, 3, 60, C(126, 92, 80));
            p.Line(54, 44, 32, 66, C(94, 66, 62), 5);
            p.Line(54, 40, 78, 62, C(94, 66, 62), 5);
            for (int i = 0; i < 16; i++)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2f, d = (float)r.NextDouble() * 30f;
                float cx = 55f + Mathf.Cos(a) * d * 1.1f, cy = 84f + Mathf.Sin(a) * d * 0.8f, s = 12f + (float)r.NextDouble() * 9f;
                p.Ellipse(cx, cy, s, s * 0.85f, i % 3 == 0 ? PixelPaint.Shade(body, 0.8f) : body);
                p.Ellipse(cx - s * 0.2f, cy + s * 0.3f, s * 0.6f, s * 0.4f, light);
            }
            p.Map((x, y, c) => y > 40 && r.NextDouble() < 0.2 ? PixelPaint.Shade(c, 0.86f) : c);
            p.Outline(PixelPaint.Shade(body, 0.35f));
            return p.ToTexture(Ctx);
        }

        Texture2D Leaf(Color32 body)
        {
            var p = new PixelPaint(7, 7);
            p.Ellipse(3.5f, 3.5f, 3f, 2.2f, body);
            p.Line(0, 3, 6, 3, PixelPaint.Shade(body, 0.7f));
            return p.ToTexture(Ctx);
        }

        Texture2D Ridge(int seed, Color32 body, Color32 cap)
        {
            var p = new PixelPaint(220, 90);
            for (int x = 0; x < 220; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.035f + seed * 13f, seed) * 0.75f + Mathf.PerlinNoise(x * 0.13f, seed * 3f) * 0.25f;
                int h = Mathf.RoundToInt(Mathf.Sin(x / 219f * Mathf.PI) * n * 112f);
                for (int y = 0; y < Mathf.Min(h, 89); y++) p.Set(x, y, h - y < 9 + (x * 7 % 5) && h > 44 ? cap : body);
            }
            return p.ToTexture(Ctx);
        }

        Texture2D Cloud()
        {
            var p = new PixelPaint(96, 34);
            int[] xs = { 18, 34, 52, 70, 82 };
            float[] rs = { 9f, 14f, 17f, 12f, 8f };
            for (int i = 0; i < xs.Length; i++) p.Ellipse(xs[i], 10f + rs[i] * 0.35f, rs[i] * 1.2f, rs[i], C(255, 255, 255));
            p.Map((x, y, c) => y < 7 ? C(214, 232, 240) : c);
            return p.ToTexture(Ctx);
        }
    }
}
