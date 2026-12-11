using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Screen shake driven by "trauma" (Squirrel Eiserloh, GDC 2016).
    /// before = the naive version: a random offset of fixed size for a fixed time.
    /// after  = every impact adds trauma, trauma drains over time, and the camera offset is
    ///          trauma squared times smooth noise.
    /// Bombs and sparks are identical in both variants; only the camera code differs.
    /// Attack drops a small bomb, Jump drops a big one.
    /// </summary>
    public sealed class ScreenShakeScenario : Scenario
    {
        public override string Id => "screenshake";
        public override string[] Variants => new[] { "before", "after" };
        public override float DurationSeconds => 7.5f;
        public override int PixelScale => 15; // 72x128 screen

        // ---- Tuning ----
        const float GroundY = 48f;
        const float Gravity = 400f;      // pixels per second squared
        const float SpawnY = 112f;

        const float MaxPx = 12f;         // upper bound of the camera offset at full trauma, in pixels
        const float Decay = 0.8f;        // trauma lost per second
        const float Frequency = 14f;     // how fast the noise moves
        const float NoiseGain = 3.2f;    // Perlin noise mostly stays within 0.2..0.8, so stretch it
        const float SmallTrauma = 0.5f;
        const float BigTrauma = 0.9f;

        const float NaivePx = 4f;        // the naive shake always uses this size
        const int NaiveFrames = 18;      // ...for this long (0.3 s)

        // Screen-fixed readouts
        const int GraphColumns = 60;
        const float GraphX = 6f;
        const float GraphY = 71f;
        const int BarCells = 30;
        const float TraumaBarY = 84f;
        const float ShakeBarY = 80f;

        // Stage: a quarry at dusk. Each episode gets its own stage; only the mascot is shared.
        static readonly Color32 SkyTop = new Color32(48, 38, 84, 255);
        static readonly Color32[] SkyBands =
        {
            new Color32(214, 120, 90, 255), new Color32(160, 84, 100, 255),
            new Color32(108, 62, 104, 255), new Color32(72, 48, 98, 255),
        };
        static readonly int[] SkyBandHeights = { 10, 12, 14, 18 };
        static readonly Color32 SunColor = new Color32(255, 214, 150, 255);
        static readonly Color32 StreakColor = new Color32(236, 150, 110, 255);
        static readonly Color32 MesaFar = new Color32(96, 58, 92, 255);
        static readonly Color32 MesaNear = new Color32(58, 40, 72, 255);
        static readonly Color32 StoneTop = new Color32(168, 146, 150, 255);
        static readonly Color32 StoneEdge = new Color32(110, 94, 112, 255);
        static readonly Color32 Stone = new Color32(74, 62, 82, 255);
        static readonly Color32 StoneSpeck = new Color32(58, 48, 66, 255);
        static readonly Color32 TrackColor = new Color32(40, 30, 62, 255);
        static readonly Color32 AccentColor = new Color32(255, 220, 100, 255);
        static readonly int[] MesaFarHeights = { 0, 8, 8, 22, 22, 22, 10, 0, 0, 16, 16, 26, 26, 26, 9, 9 };
        static readonly int[] MesaNearHeights = { 14, 14, 14, 6, 6, 3, 3, 3, 3, 8, 4, 4, 12, 12, 12, 5 };
        static readonly int[] SunRowWidths = { 16, 16, 14, 12, 8 };
        static readonly float[] DropXs = { 58f, 54f, 62f, 56f, 60f, 52f }; // right of the scene label

        float trauma;
        int naiveLeft;
        Vector2 shakeOffset; // before rounding, used by the graph

        struct Bomb { public Actor A; public float Vy; public bool Big; public bool Live; }
        struct Spark { public Actor A; public Vector2 V; public int Life; }

        readonly List<Bomb> bombs = new List<Bomb>();
        readonly List<Spark> sparks = new List<Spark>();
        readonly System.Random rng = new System.Random(4321);      // sparks
        readonly System.Random shakeRng = new System.Random(99);   // naive shake only, so sparks match in both variants
        int dropIndex;

        Actor player, flash;
        Sprite bombSmall, bombBig, flashSmall, flashBig;
        int flashLeft, flinchLeft;

        Transform hud;
        readonly float[] graph = new float[GraphColumns];
        readonly Transform[] graphDots = new Transform[GraphColumns];
        readonly SpriteRenderer[] traumaCells = new SpriteRenderer[BarCells];
        readonly SpriteRenderer[] shakeCells = new SpriteRenderer[BarCells];

        bool UsesTrauma => Variant == "after";

        protected override void Setup()
        {
            // The ground and hills extend past the screen so the shake never shows an edge.
            SetupStage();

            player = Ctx.SpawnActor("Player", Ctx.SpriteFromRows(MascotIdle), 10, new Vector2(12f, GroundY));

            bombSmall = Ctx.SpriteFromRows(BombSmall);
            bombBig = Ctx.SpriteFromRows(BombBig);
            for (int i = 0; i < 8; i++)
            {
                var a = Ctx.SpawnActor("Bomb", bombSmall, 15, Vector2.zero);
                a.Visible = false;
                bombs.Add(new Bomb { A = a });
            }

            flashSmall = Ctx.SolidSprite(12, 12, LabPalette.White);
            flashBig = Ctx.SolidSprite(22, 22, LabPalette.White);
            flash = Ctx.SpawnActor("Flash", flashSmall, 25, Vector2.zero);
            flash.Visible = false;

            var sparkSprite = Ctx.SolidSprite(2, 2, LabPalette.Spark);
            for (int i = 0; i < 48; i++)
            {
                var a = Ctx.SpawnActor("Spark", sparkSprite, 30, Vector2.zero);
                a.Visible = false;
                sparks.Add(new Spark { A = a });
            }

            SetupHud();
        }


        /// <summary>
        /// Readouts that stay still while the world shakes: the hud root moves with the camera.
        /// Graph = camera x offset over the last second. Upper bar = trauma, lower bar = shake amount.
        /// </summary>
        void SetupHud()
        {
            hud = new GameObject("Hud").transform;
            hud.SetParent(Ctx.Root, false);

            HudSprite(Ctx.SolidSprite(GraphColumns, 1, TrackColor), 40, GraphX + GraphColumns / 2f, GraphY);
            var dot = Ctx.SolidSprite(1, 1, LabPalette.White);
            for (int i = 0; i < GraphColumns; i++)
                graphDots[i] = HudSprite(dot, 41, GraphX + i + 0.5f, GraphY).transform;

            HudSprite(Ctx.SolidSprite(BarCells * 2, 2, TrackColor), 40, GraphX + BarCells, ShakeBarY);
            if (UsesTrauma) HudSprite(Ctx.SolidSprite(BarCells * 2, 2, TrackColor), 40, GraphX + BarCells, TraumaBarY);

            var cell = Ctx.SolidSprite(2, 2, Color.white);
            for (int i = 0; i < BarCells; i++)
            {
                traumaCells[i] = HudSprite(cell, 41, GraphX + i * 2 + 1, TraumaBarY);
                traumaCells[i].color = LabPalette.White;
                shakeCells[i] = HudSprite(cell, 41, GraphX + i * 2 + 1, ShakeBarY);
                shakeCells[i].color = AccentColor;
            }
        }

        SpriteRenderer HudSprite(Sprite sprite, int order, float x, float y)
        {
            var sr = Ctx.SpawnSprite("Hud", sprite, order);
            sr.transform.SetParent(hud, false);
            sr.transform.localPosition = new Vector3(x, y, 0f);
            return sr;
        }

        public override void BuildScript(ScriptedInput s)
        {
            // One small bomb, one big bomb, then three small ones in a row to show trauma stacking.
            s.Tap(LabButton.Attack, 0.5f)
             .Tap(LabButton.Jump, 1.7f)
             .Tap(LabButton.Attack, 3.3f)
             .Tap(LabButton.Attack, 3.6f)
             .Tap(LabButton.Attack, 3.9f);
        }

        public override void Tick(float dt)
        {
            if (Ctx.Input.Pressed(LabButton.Attack)) Drop(false);
            if (Ctx.Input.Pressed(LabButton.Jump)) Drop(true);

            TickBombs(dt);
            TickSparks(dt);
            if (flashLeft > 0) flashLeft--;
            if (flinchLeft > 0) flinchLeft--;

            shakeOffset = UsesTrauma ? TraumaShake(dt) : NaiveShake();
            Ctx.CameraOffset = new Vector2(Mathf.Round(shakeOffset.x), Mathf.Round(shakeOffset.y));

            System.Array.Copy(graph, 1, graph, 0, GraphColumns - 1);
            graph[GraphColumns - 1] = shakeOffset.x;
        }

        Vector2 TraumaShake(float dt)
        {
            trauma -= Decay * dt;
            if (trauma < 0f) trauma = 0f;

            float shake = trauma * trauma;
            float x = MaxPx * shake * Noise(1);
            float y = MaxPx * shake * Noise(2);
            return new Vector2(x, y);
        }

        /// <summary>Smooth noise, at most -1..1. Each seed is an independent track through the same noise field.</summary>
        float Noise(int seed)
        {
            float n = Mathf.PerlinNoise(seed * 31.7f, Ctx.Frame * LabConst.Dt * Frequency);
            return Mathf.Clamp((n - 0.5f) * NoiseGain, -1f, 1f);
        }

        Vector2 NaiveShake()
        {
            if (naiveLeft <= 0) return Vector2.zero;
            naiveLeft--;
            float x = ((float)shakeRng.NextDouble() * 2f - 1f) * NaivePx;
            float y = ((float)shakeRng.NextDouble() * 2f - 1f) * NaivePx;
            return new Vector2(x, y);
        }

        void OnExplode(bool big)
        {
            if (UsesTrauma) trauma = Mathf.Min(1f, trauma + (big ? BigTrauma : SmallTrauma));
            else naiveLeft = NaiveFrames; // same shake no matter how big the bomb was

            if (Application.isBatchMode)
                Debug.Log($"[ShortsLab] event explode frame={Ctx.Frame} big={big}");
        }

        void Drop(bool big)
        {
            for (int i = 0; i < bombs.Count; i++)
            {
                if (bombs[i].Live) continue;
                var b = bombs[i];
                b.A.Sr.sprite = big ? bombBig : bombSmall;
                b.A.Pos = new Vector2(DropXs[dropIndex++ % DropXs.Length], SpawnY);
                b.A.Visible = true;
                b.Vy = 0f;
                b.Big = big;
                b.Live = true;
                bombs[i] = b;
                return;
            }
        }

        void TickBombs(float dt)
        {
            for (int i = 0; i < bombs.Count; i++)
            {
                var b = bombs[i];
                if (!b.Live) continue;
                b.Vy -= Gravity * dt;
                b.A.Pos.y += b.Vy * dt;
                if (b.A.Pos.y <= GroundY)
                {
                    b.Live = false;
                    b.A.Visible = false;
                    Explode(new Vector2(b.A.Pos.x, GroundY), b.Big);
                }
                bombs[i] = b;
            }
        }

        void Explode(Vector2 at, bool big)
        {
            flash.Sr.sprite = big ? flashBig : flashSmall;
            flash.Pos = at;
            flashLeft = big ? 5 : 3;
            flinchLeft = 8;

            int want = big ? 20 : 9;
            for (int i = 0; i < sparks.Count && want > 0; i++)
            {
                if (sparks[i].Life > 0) continue;
                float ang = Mathf.Lerp(20f, 160f, (float)rng.NextDouble()) * Mathf.Deg2Rad;
                float spd = Mathf.Lerp(60f, big ? 190f : 130f, (float)rng.NextDouble());
                var s = sparks[i];
                s.A.Pos = at + new Vector2(0f, 2f);
                s.V = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * spd;
                s.Life = 16 + rng.Next(14);
                s.A.Visible = true;
                sparks[i] = s;
                want--;
            }

            OnExplode(big);
        }

        void TickSparks(float dt)
        {
            for (int i = 0; i < sparks.Count; i++)
            {
                var s = sparks[i];
                if (s.Life <= 0) continue;
                s.V.y -= 320f * dt;
                s.V *= 0.96f;
                s.A.Pos += s.V * dt;
                s.Life--;
                if (s.A.Pos.y < GroundY) s.Life = 0;
                if (s.Life <= 0) s.A.Visible = false;
                sparks[i] = s;
            }
        }

        public override void SyncVisuals()
        {
            player.VisualOffset = new Vector2(0f, flinchLeft > 4 ? 2f : 0f);
            player.Sync();
            flash.Visible = flashLeft > 0;
            flash.Sync();
            foreach (var b in bombs) b.A.Sync();
            foreach (var s in sparks) s.A.Sync();

            // Move the readouts with the camera so they hold still on screen.
            hud.localPosition = new Vector3(Ctx.CameraOffset.x, Ctx.CameraOffset.y, 0f);

            for (int i = 0; i < GraphColumns; i++)
            {
                float y = Mathf.Clamp(Mathf.Round(graph[i] * 0.6f), -5f, 5f);
                graphDots[i].localPosition = new Vector3(GraphX + i + 0.5f, GraphY + y, 0f);
            }

            float shakeAmount = UsesTrauma ? trauma * trauma : (naiveLeft > 0 ? NaivePx / MaxPx : 0f);
            int shakeOn = Mathf.CeilToInt(shakeAmount * BarCells - 0.001f);
            int traumaOn = UsesTrauma ? Mathf.CeilToInt(trauma * BarCells - 0.001f) : 0;
            for (int i = 0; i < BarCells; i++)
            {
                shakeCells[i].enabled = i < shakeOn;
                traumaCells[i].enabled = i < traumaOn;
            }
        }

        public override void DrawDebug(DebugDraw d)
        {
            foreach (var b in bombs)
            {
                if (!b.Live) continue;
                float size = b.Big ? 10f : 6f;
                d.Box(new Rect(b.A.Pos.x - size / 2f, b.A.Pos.y, size, size), LabPalette.HitboxColor);
            }
        }

        // ---- Stage ----
        /// <summary>Everything extends past the screen edges so the shake never shows a gap.</summary>
        void SetupStage()
        {
            Ctx.Background = SkyTop;
            int wide = Ctx.Width + 24;
            float cx = Ctx.Width / 2f;

            float y = GroundY - 2f;
            for (int i = 0; i < SkyBands.Length; i++)
            {
                int h = SkyBandHeights[i] + (i == 0 ? 2 : 0);
                Place(Ctx.SolidSprite(wide, h, SkyBands[i]), -40, cx, y);
                y += h;
            }
            Place(Ctx.SolidSprite(18, 1, StreakColor), -35, 20f, 96f);
            Place(Ctx.SolidSprite(10, 1, StreakColor), -35, 26f, 98f);
            Place(Ctx.SolidSprite(14, 1, StreakColor), -35, 58f, 104f);

            for (int i = 0; i < SunRowWidths.Length; i++)
                Place(Ctx.SolidSprite(SunRowWidths[i], 2, SunColor), -30, 36f, GroundY + 3 + i * 2);

            for (int i = 0; i < MesaFarHeights.Length; i++)
                if (MesaFarHeights[i] > 0)
                    Place(Ctx.SolidSprite(6, MesaFarHeights[i], MesaFar), -20, i * 6 - 9, GroundY);
            for (int i = 0; i < MesaNearHeights.Length; i++)
                Place(Ctx.SolidSprite(6, MesaNearHeights[i], MesaNear), -10, i * 6 - 9, GroundY);

            Place(Ctx.GroundSprite(wide, (int)GroundY + 12, StoneTop, StoneEdge, Stone, StoneSpeck), 0, cx, -12f);
            Place(Ctx.SpriteFromRows(WarningSign), 1, 66f, GroundY);
        }

        void Place(Sprite sprite, int order, float x, float y) =>
            Ctx.SpawnSprite("Stage", sprite, order).transform.localPosition = new Vector3(x, y, 0f);

        // ---- Placeholder pixel art ----
        static readonly string[] WarningSign =
        {
            "yyyyyyyy",
            "ykkyykky",
            "yykkyykk",
            "yyyyyyyy",
            "...pp...",
            "...pp...",
            "...pp...",
            "...pp...",
        };

        static readonly string[] MascotIdle =
        {
            "...kkkkkk...",
            "..kbbbbbbk..",
            ".kbbbbbbbbk.",
            ".kbbbbbbbbk.",
            ".kbbbbebbek.",
            ".kbbbbebbek.",
            ".kbbbbbbbbk.",
            ".kdbbbbbbdk.",
            "..kddddddk..",
            "...kkkkkk...",
            "...kbbbbk...",
            "..kbbbbbbk..",
            "..kbbbbbbk..",
            "...kddddk...",
            "...kb..bk...",
            "...kk..kk...",
        };

        static readonly string[] BombSmall =
        {
            "...y..",
            ".rrrr.",
            "rwrrrr",
            "rrrrrr",
            "rrrrrr",
            ".rrrr.",
        };

        static readonly string[] BombBig =
        {
            ".....yy...",
            "...rrrr...",
            ".rrrrrrrr.",
            "rwwrrrrrrr",
            "rwrrrrrrrr",
            "rrrrrrrrrr",
            "rrrrrrrrrr",
            ".rrrrrrrr.",
            "...rrrr...",
        };
    }
}
