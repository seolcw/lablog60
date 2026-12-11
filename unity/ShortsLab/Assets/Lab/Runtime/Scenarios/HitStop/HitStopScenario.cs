using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Hitstop: freeze the world for a few frames at the moment an attack connects.
    /// before = no freeze, after = freeze for `hitstop` frames (default 6, override with hitstop=N).
    /// Flash, knockback and sparks are identical in both variants; the freeze is the only difference.
    /// </summary>
    public sealed class HitStopScenario : Scenario
    {
        public override string Id => "hitstop";
        public override string[] Variants => new[] { "before", "after" };
        public override float DurationSeconds => 4.5f;
        public override int PixelScale => 15; // 72x128 screen

        // ---- Tuning ----
        const float GroundY = 48f;
        const float WalkSpeed = 45f;     // pixels per second
        const int StartupFrames = 5;     // wind-up before the hitbox appears
        const int ActiveFrames = 3;      // frames the hitbox is out
        const int RecoveryFrames = 12;   // cooldown after the swing
        const int FlashFrames = 5;       // victim turns white on hit
        const float DummySpring = 300f;  // pulls the sandbag back upright
        const float DummyDamping = 9f;
        const float HitImpulse = -280f;  // sandbag tilt speed in deg/s; negative tips it to the right

        // Tick strip: one cell per simulation tick, newest on the right.
        // Frozen ticks are drawn in orange so the length of the freeze can be counted on screen.
        const int StripCells = 30;
        const float StripX = 6f;
        const float StripY = 70f;
        enum Cell : byte { Empty, Normal, NormalAlt, Frozen, Hit }

        static readonly Color32 HillColor = new Color32(40, 48, 74, 255);
        static readonly Color32 CloudColor = new Color32(52, 62, 94, 255);
        static readonly int[] HillHeights = { 5, 8, 11, 13, 11, 8, 6, 9, 13, 16, 13, 9 };

        enum PlayerState { Free, Attack }

        readonly Cell[] strip = new Cell[StripCells];
        readonly SpriteRenderer[] stripCells = new SpriteRenderer[StripCells];
        int stripTick;

        int hitstopFrames;
        int hitstopLeft;
        int flashLeft;

        Actor player, dummy, slash;
        Sprite playerIdle, playerWalk, playerAttack, dummyNormal, dummyWhite;
        PlayerState state;
        int attackFrame;
        bool attackConnected;
        float dummyAngVel;

        struct Spark { public Actor A; public Vector2 V; public int Life; }
        readonly List<Spark> sparks = new List<Spark>();
        readonly System.Random rng = new System.Random(1234);

        protected override void Setup()
        {
            hitstopFrames = Variant == "after" ? Ctx.Params.GetInt("hitstop", 6) : 0;

            Ctx.SpawnSprite("Ground", Ctx.GroundSprite(Ctx.Width + (Ctx.Width % 2), (int)GroundY), 0)
                .transform.localPosition = new Vector3(Mathf.Ceil(Ctx.Width / 2f), 0f, 0f);

            playerIdle = Ctx.SpriteFromRows(MascotIdle);
            playerWalk = Ctx.SpriteFromRows(MascotWalk);
            playerAttack = Ctx.SpriteFromRows(MascotAttack);
            dummyNormal = Ctx.SpriteFromRows(Sandbag);
            dummyWhite = Ctx.SpriteFromRows(Sandbag, silhouette: true);

            player = Ctx.SpawnActor("Player", playerIdle, 10, new Vector2(12f, GroundY));
            dummy = Ctx.SpawnActor("Dummy", dummyNormal, 5, new Vector2(54f, GroundY));
            slash = Ctx.SpawnActor("Slash", Ctx.SpriteFromRows(SlashArc), 20, Vector2.zero);
            slash.Visible = false;

            var sparkSprite = Ctx.SolidSprite(2, 2, LabPalette.Spark);
            for (int i = 0; i < 16; i++)
            {
                var a = Ctx.SpawnActor("Spark", sparkSprite, 30, Vector2.zero);
                a.Visible = false;
                sparks.Add(new Spark { A = a });
            }

            SetupBackdrop();
        }

        void SetupBackdrop()
        {
            for (int i = 0; i < HillHeights.Length; i++)
                Ctx.SpawnSprite("Hill", Ctx.SolidSprite(6, HillHeights[i], HillColor), -10)
                    .transform.localPosition = new Vector3(i * 6 + 3, GroundY, 0f);

            SpawnCloud(15f, 92f);
            SpawnCloud(52f, 84f);

            var cell = Ctx.SolidSprite(2, 3, Color.white);
            for (int i = 0; i < StripCells; i++)
            {
                stripCells[i] = Ctx.SpawnSprite("Tick", cell, 2);
                stripCells[i].transform.localPosition = new Vector3(StripX + i * 2 + 1, StripY, 0f);
                stripCells[i].enabled = false;
            }
        }

        void SpawnCloud(float x, float y)
        {
            Ctx.SpawnSprite("Cloud", Ctx.SolidSprite(14, 3, CloudColor), -20).transform.localPosition = new Vector3(x, y, 0f);
            Ctx.SpawnSprite("Cloud", Ctx.SolidSprite(8, 2, CloudColor), -20).transform.localPosition = new Vector3(x - 1f, y + 3f, 0f);
        }

        public override void BuildScript(ScriptedInput s)
        {
            // Walking from x=12 to x=32 (22 px short of the sandbag) takes about 0.45 s.
            // Hold a little longer, stop, then attack three times.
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
                Shake(dummy); // victim only
                return;
            }
            dummy.VisualOffset = Vector2.zero;

            if (flashLeft > 0) flashLeft--; // before the hit check, so a new flash lasts its full length
            TickPlayer(dt);
            TickDummy(dt);
            TickSparks(dt);
        }

        void Shake(Actor target) =>
            target.VisualOffset = new Vector2(hitstopLeft % 2 == 0 ? 1f : -1f, 0f);

        void PushStrip(Cell cell)
        {
            System.Array.Copy(strip, 1, strip, 0, StripCells - 1);
            strip[StripCells - 1] = cell;
            stripTick++;
        }

        static Color32 CellColor(Cell cell)
        {
            switch (cell)
            {
                case Cell.Frozen: return new Color32(255, 220, 100, 255);
                case Cell.Hit: return new Color32(255, 255, 255, 255);
                case Cell.NormalAlt: return new Color32(84, 96, 134, 255);
                default: return new Color32(62, 72, 104, 255);
            }
        }

        void TickPlayer(float dt)
        {
            var input = Ctx.Input;
            if (state == PlayerState.Free)
            {
                float dir = (input.Held(LabButton.Right) ? 1f : 0f) - (input.Held(LabButton.Left) ? 1f : 0f);
                player.Pos.x = Mathf.Clamp(player.Pos.x + dir * WalkSpeed * dt, 6f, dummy.Pos.x - 22f);
                if (dir != 0f) player.FacingLeft = dir < 0f;
                bool walking = dir != 0f;
                player.Sr.sprite = walking && (Ctx.Frame / 8) % 2 == 0 ? playerWalk : playerIdle;
                player.VisualOffset = Vector2.zero;

                if (input.Pressed(LabButton.Attack))
                {
                    state = PlayerState.Attack;
                    attackFrame = 0;
                    attackConnected = false;
                }
                return;
            }

            attackFrame++;
            bool active = IsActive;
            player.Sr.sprite = attackFrame > StartupFrames ? playerAttack : playerIdle;
            player.VisualOffset = attackFrame <= StartupFrames ? new Vector2(-1f, 0f) : new Vector2(2f, 0f);
            slash.Visible = active;

            if (active && !attackConnected && Hitbox.Overlaps(DummyHurtbox)) OnHit();

            if (attackFrame >= StartupFrames + ActiveFrames + RecoveryFrames)
            {
                state = PlayerState.Free;
                slash.Visible = false;
            }
        }

        void OnHit()
        {
            attackConnected = true;
            strip[StripCells - 1] = Cell.Hit;
            hitstopLeft = hitstopFrames;
            flashLeft = FlashFrames;
            dummyAngVel += HitImpulse;
            SpawnSparks(new Vector2(DummyHurtbox.xMin + 1f, GroundY + 12f));
        }

        void TickDummy(float dt)
        {
            // Damped angular spring: a hit tips the sandbag over and it wobbles back upright.
            dummyAngVel += (-DummySpring * dummy.Angle - DummyDamping * dummyAngVel) * dt;
            dummy.Angle += dummyAngVel * dt;
        }

        void SpawnSparks(Vector2 at)
        {
            int spawned = 0;
            for (int i = 0; i < sparks.Count && spawned < 7; i++)
            {
                if (sparks[i].Life > 0) continue;
                float ang = Mathf.Lerp(100f, 260f, (float)rng.NextDouble()) * Mathf.Deg2Rad; // spray to the left
                float spd = Mathf.Lerp(70f, 140f, (float)rng.NextDouble());
                var s = sparks[i];
                s.A.Pos = at;
                s.V = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * spd;
                s.Life = 10 + rng.Next(8);
                s.A.Visible = true;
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
                s.A.Pos += s.V * dt;
                s.Life--;
                if (s.A.Pos.y < GroundY) s.Life = 0; // dies when it reaches the ground
                if (s.Life <= 0) s.A.Visible = false;
                sparks[i] = s;
            }
        }

        bool IsActive => state == PlayerState.Attack
                         && attackFrame > StartupFrames
                         && attackFrame <= StartupFrames + ActiveFrames;

        Rect Hitbox => new Rect(player.Pos.x + 4f, player.Pos.y + 3f, 16f, 10f);
        Rect PlayerHurtbox => new Rect(player.Pos.x - 5f, player.Pos.y, 10f, 15f);
        Rect DummyHurtbox => new Rect(dummy.Pos.x - 5f, GroundY + 6f, 10f, 12f);

        public override void SyncVisuals()
        {
            dummy.Sr.sprite = flashLeft > 0 ? dummyWhite : dummyNormal;
            slash.Pos = player.Pos + new Vector2(12f, 2f);
            player.Sync();
            dummy.Sync();
            slash.Sync();
            foreach (var s in sparks) s.A.Sync();

            for (int i = 0; i < StripCells; i++)
            {
                stripCells[i].enabled = strip[i] != Cell.Empty;
                stripCells[i].color = CellColor(strip[i]);
            }
        }

        public override void DrawDebug(DebugDraw d)
        {
            d.Box(PlayerHurtbox, LabPalette.HurtboxColor);
            d.Box(DummyHurtbox, LabPalette.HurtboxColor);
            if (IsActive) d.Zone(Hitbox, LabPalette.HitboxColor);
        }

        // ---- Placeholder pixel art (12 px wide; replaced once the real mascot is drawn) ----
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

        static readonly string[] MascotWalk =
        {
            "............",
            "...kkkkkk...",
            "..kbbbbbbk..",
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
            "..kb....bk..",
            "..kk....kk..",
        };

        static readonly string[] MascotAttack =
        {
            "...kkkkkk...",
            "..kbbbbbbk..",
            ".kbbbbbbbbk.",
            ".kbbbbbbbbk.",
            ".kbbbbbebek.",
            ".kbbbbbebek.",
            ".kbbbbbbbbk.",
            ".kdbbbbbbdk.",
            "..kddddddk..",
            "...kkkkkkkkk",
            "...kbbbbbbbk",
            "..kbbbbbkkkk",
            "..kbbbbbbk..",
            "...kddddk...",
            "..kb...bk...",
            "..kk...kk...",
        };

        static readonly string[] Sandbag =
        {
            "....kkkk....",
            "...kssssk...",
            "..kssssssk..",
            ".kssssssssk.",
            ".ksksssskskk",
            ".kssssssssk.",
            ".ksssskkssk.",
            ".kssssssssk.",
            ".krrrrrrrrk.",
            ".kssssssssk.",
            ".kssssssssk.",
            "..kssssssk..",
            "...kkkkkk...",
            ".....kk.....",
            ".....pp.....",
            ".....pp.....",
            "...kkkkkk...",
            "..kppppppk..",
        };

        static readonly string[] SlashArc =
        {
            "....wwww....",
            "......www...",
            ".......ww...",
            "........ww..",
            "........ww..",
            "........ww..",
            "........ww..",
            ".......ww...",
            "......www...",
            "....wwww....",
        };
    }
}
