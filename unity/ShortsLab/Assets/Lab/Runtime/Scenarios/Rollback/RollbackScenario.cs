using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab
{
    /// <summary>
    /// EP03 Rollback netcode. One player's screen of an online match, with the network drawn above it
    /// and the last few frames drawn below it.
    ///
    /// Variants
    /// - delay:          delay-based netcode. My own input waits as long as the network takes.
    /// - rollback:       my input is used at once, the opponent's is guessed, wrong guesses are rolled back.
    /// - rollback_steps: same, but every rollback is paused and shown step by step (it really takes one frame).
    ///
    /// Params: lag=N (one-way network delay in frames, default 6 = 100 ms);
    /// wrong / rewind / replay / done = how many ticks each stage of the step-by-step view is held.
    /// All the netcode lives in RollbackNet.cs; this file only feeds it and draws it.
    /// </summary>
    public sealed class RollbackScenario : Scenario
    {
        public override string Id => "rollback";
        public override string[] Variants => new[] { "delay", "rollback", "rollback_steps" };
        public override float DurationSeconds => Ctx != null ? Ctx.Params.GetFloat("seconds", 9f) : 9f;
        public override int PixelScale => 1; // full resolution: smooth shapes instead of big pixels

        // ---- Layout (output pixels, y up from the bottom) ----
        const float BandTop = 372f;
        const float ButtonY = 418f, LegendY = 486f, CellY = 553f, StatusY = 624f;
        const float ScreenX0 = 78f, ScreenX1 = 1002f, ScreenY0 = 683f, ScreenY1 = 1172f;
        const float Ground = 769f;
        const float WireY = 1300f, WireX0 = 260f, WireX1 = 820f;
        const int Cells = 14;
        const float CellPitch = 66f, CellSize = 60f;
        const float BodyW = 104f, BodyH = 176f; // the guess outline around a mascot (92 x 170 px)
        const int Loop = 540;

        // Step-by-step view: how long each stage is held, in ticks.
        int wrongTicks = 40, rewindTicks = 34, replayTicks = 14, doneTicks = 24;

        static readonly Color Paper = VectorKit.Hex(0xf3efe6);
        static readonly Color Ink = VectorKit.Hex(0x23262f);
        static readonly Color Soft = VectorKit.Hex(0x6b665b);
        static readonly Color Orange = VectorKit.Hex(0xe8743b);
        static readonly Color OrangeDark = VectorKit.Hex(0xb9531f);
        static readonly Color Teal = VectorKit.Hex(0x2a9d8f);
        static readonly Color TealDark = VectorKit.Hex(0x1c6f65);
        static readonly Color Amber = VectorKit.Hex(0xe9b949);
        static readonly Color Gray = VectorKit.Hex(0xbdb6a6);
        static readonly Color Pale = VectorKit.Hex(0xe4ddcd);
        static readonly Color Red = VectorKit.Hex(0xd64545);
        static readonly Color Green = VectorKit.Hex(0x4fa868);
        static readonly Color ScreenColor = VectorKit.Hex(0xfbf8f1);

        struct Packet { public int Frame, Sent, Arrive; public Inp Inp; }

        sealed class FighterView
        {
            public Mascot Body;
            public Shape Shadow;
            public float LastX, LastY;
            public int Landed; // ticks left of the landing squat
        }

        enum Stage { None, Wrong, Rewind, Replay, Done }

        VectorKit kit;
        RollbackNet net;
        int lag;
        bool delayMode, stepMode;

        readonly List<Packet> packets = new List<Packet>();
        readonly List<int> tokens = new List<int>(); // frames on which a local press entered the delay queue
        Inp prevLocal;
        int pressLamp, screenLamp, statusTicks;

        // What is drawn. Normally the live state; during the step-by-step view, one of the replayed states.
        GameState shown;
        Fighter ghost;
        bool ghostMoved;
        Inp wrongGuess, guessedBefore;
        int ghostTicks;
        int flashFrom = -1, flashTo = -1, flashTicks;

        // Step-by-step view
        Stage stage;
        int stageTick, replayIndex, rollFrom;
        GameState wrongState;
        readonly List<GameState> replay = new List<GameState>();
        readonly List<GameState> guessed = new List<GameState>();

        FighterView viewA, viewB;
        Shape ghostRing, hitFlash, nowRing, lampPress, lampScreen, token;
        Shape[] cells, packetDots;
        TextMesh[] cellMarks;
        TextMesh status, frameText;

        protected override void Setup()
        {
            lag = Mathf.Clamp(Ctx.Params.GetInt("lag", 6), 0, 12);
            delayMode = Variant == "delay";
            stepMode = Variant == "rollback_steps";
            wrongTicks = Mathf.Max(1, Ctx.Params.GetInt("wrong", wrongTicks));
            rewindTicks = Mathf.Max(1, Ctx.Params.GetInt("rewind", rewindTicks));
            replayTicks = Mathf.Max(1, Ctx.Params.GetInt("replay", replayTicks));
            doneTicks = Mathf.Max(1, Ctx.Params.GetInt("done", doneTicks));
            net = new RollbackNet(delayMode ? lag : 0);
            shown = net.State;
            Ctx.Background = Paper;
            kit = new VectorKit(Ctx);
            BuildStage();
        }

        public override void BuildScript(ScriptedInput s)
        {
            s.Tap(LabButton.Jump, 0.8f)
             .Hold(LabButton.Right, 1.6f, 2.3f)
             .Hold(LabButton.Left, 3.05f, 3.45f)
             .Tap(LabButton.Attack, 6.0f);
        }

        /// <summary>What the opponent presses on their own machine. A fixed script so every recording matches.</summary>
        static Inp RemoteScript(int now)
        {
            int t = now % Loop;
            Inp i = Inp.None;
            if (t >= 192 && t < 202) i |= Inp.Jump;
            if (t >= 282 && t < 342) i |= Inp.Left; // a long hold: only its first and last frame are guessed wrong
            if (t >= 408 && t < 420) i |= Inp.Left;
            if (t >= 426 && t < 429) i |= Inp.Punch;
            if (t >= 480 && t < 540) i |= Inp.Right;
            return i;
        }

        public override void Tick(float dt)
        {
            if (pressLamp > 0) pressLamp--;
            if (screenLamp > 0) screenLamp--;
            if (statusTicks > 0) statusTicks--;
            if (ghostTicks > 0) ghostTicks--;
            if (flashTicks > 0) flashTicks--;

            if (stage != Stage.None) { TickSteps(); return; } // the game is paused while a rollback is explained

            int now = net.Now;

            // 1. The opponent's machine sends what they are pressing. It takes `lag` frames to get here.
            //    Delay-based netcode also schedules it `lag` frames ahead, so it is never late.
            packets.Add(new Packet
            {
                Frame = delayMode ? now + lag : now,
                Inp = RemoteScript(now),
                Sent = now,
                Arrive = now + lag,
            });

            // 2. Hand over whatever arrives on this frame. A wrong guess is repaired inside this call.
            GameState before = net.State;
            int rollbacks = net.Rollbacks;
            if (stepMode)
            {
                // Keep the guessed timeline, so the rewind can be shown walking back through it.
                guessed.Clear();
                for (int f = Mathf.Max(0, now - lag); f < now; f++) guessed.Add(net.Saved(f));
                guessed.Add(before);
            }
            for (int i = 0; i < packets.Count; i++)
            {
                if (packets[i].Arrive != now) continue;
                guessedBefore = net.Used(packets[i].Frame);
                net.OnRemoteInput(packets[i].Frame, packets[i].Inp);
                packets.RemoveAt(i--);
            }
            if (net.Rollbacks != rollbacks) OnRollback(before, now - lag, now);

            // 3. My input, then one frame of the game.
            Inp local = ReadLocal();
            if (local != Inp.None && local != prevLocal)
            {
                pressLamp = 12;
                if (delayMode && lag > 0) tokens.Add(now);
                else screenLamp = 12;
            }
            prevLocal = local;
            for (int i = 0; i < tokens.Count; i++)
            {
                if (now - tokens[i] < lag) continue;
                screenLamp = 12;
                tokens.RemoveAt(i--);
            }

            net.Advance(local);
            if (stage == Stage.None) shown = net.State;
        }

        Inp ReadLocal()
        {
            Inp i = Inp.None;
            if (Ctx.Input.Held(LabButton.Left)) i |= Inp.Left;
            if (Ctx.Input.Held(LabButton.Right)) i |= Inp.Right;
            if (Ctx.Input.Held(LabButton.Jump)) i |= Inp.Jump;
            if (Ctx.Input.Held(LabButton.Attack)) i |= Inp.Punch;
            return i;
        }

        void OnRollback(GameState before, int from, int now)
        {
            if (Application.isBatchMode)
                Debug.Log($"[ShortsLab] event rollback tick={Ctx.Frame} frame={now} from={from} replayed={now - from}");

            // Outline where the guess had put the opponent, but only if the fix actually moved them.
            Fighter fixedB = net.State.B;
            ghostMoved = Mathf.Abs(before.B.X - fixedB.X) + Mathf.Abs(before.B.Y - fixedB.Y) > 6f;
            ghost = before.B;
            ghostTicks = ghostMoved ? 20 : 0;
            flashFrom = from;
            flashTo = now - 1;
            flashTicks = 20;
            statusTicks = 16;
            wrongGuess = guessedBefore;

            if (!stepMode) return;

            // The fix is already done. Collect the states it passed through so they can be shown one at a time.
            wrongState = before;
            rollFrom = from;
            replay.Clear();
            for (int f = from; f < now; f++) replay.Add(net.Saved(f));
            replay.Add(net.State);
            stage = Stage.Wrong;
            stageTick = 0;
            shown = wrongState;
        }

        void TickSteps()
        {
            stageTick++;
            switch (stage)
            {
                case Stage.Wrong:
                    if (stageTick >= wrongTicks) { stage = Stage.Rewind; stageTick = 0; }
                    break;
                case Stage.Rewind:
                    shown = guessed[Mathf.Clamp(guessed.Count - 1 - Rewound, 0, guessed.Count - 1)];
                    if (stageTick >= rewindTicks) { stage = Stage.Replay; stageTick = 0; replayIndex = 1; shown = replay[1]; }
                    break;
                case Stage.Replay:
                    if (stageTick >= replayTicks)
                    {
                        stageTick = 0;
                        replayIndex++;
                        if (replayIndex >= replay.Count) { stage = Stage.Done; replayIndex = replay.Count - 1; }
                        shown = replay[replayIndex];
                    }
                    break;
                case Stage.Done:
                    if (stageTick >= doneTicks)
                    {
                        stage = Stage.None;
                        ghost = wrongState.B;
                        ghostTicks = ghostMoved ? 20 : 0;
                        flashTicks = 0;
                        statusTicks = 0;
                    }
                    break;
            }
        }

        // ------------------------------------------------------------------ drawing

        public override void SyncVisuals()
        {
            DrawFighter(viewA, shown.A, shown.B.X >= shown.A.X ? 1f : -1f);
            DrawFighter(viewB, shown.B, shown.A.X > shown.B.X ? 1f : -1f);

            hitFlash.Visible = shown.HitFlash > 0;
            if (shown.HitFlash > 0)
            {
                float r = 30f + (6 - shown.HitFlash) * 14f;
                // Centered where the fist lands: on the side of whoever got hit.
                Fighter hit = shown.B.Stun >= shown.A.Stun ? shown.B : shown.A;
                Fighter by = shown.B.Stun >= shown.A.Stun ? shown.A : shown.B;
                hitFlash.Scale(r / 120f).At(hit.X + Mathf.Sign(by.X - hit.X) * 36f, Ground + 60f)
                    .Tint(new Color(1f, 1f, 1f, shown.HitFlash / 6f));
            }

            DrawGhost();
            DrawPackets();
            DrawCells();
            DrawButtonRow();
            DrawStatus();
        }

        void DrawFighter(FighterView v, Fighter f, float face)
        {
            bool air = f.Y > 0f;
            if (!air && v.LastY > 0f) v.Landed = 7;
            else if (v.Landed > 0) v.Landed--;

            v.Body.Apply(new MascotPose
            {
                X = f.X,
                FeetY = Ground + f.Y,
                Side = face > 0f ? 1 : -1,
                Walking = Mathf.Abs(f.X - v.LastX) > 0.5f && f.Stun == 0,
                WalkPhase = f.X * 0.055f, // tied to position, so stepping back in time plays the steps backwards
                Air = air,
                Vy = f.Vy,
                Punch = f.Punch > 0 ? PunchReach(f.Punch) : -1f,
                Hurt = f.Stun > 0,
                Flash = Mathf.Clamp01((f.Stun - (FightRules.StunFrames - 6)) / 6f) * 0.8f,
                Crouch = v.Landed / 7f,
                Frame = Ctx.Frame,
            });
            v.LastX = f.X;
            v.LastY = f.Y;

            float shrink = Mathf.Clamp01(1f - f.Y / 260f);
            v.Shadow.Size(40f + 70f * shrink, 14f).At(f.X, Ground - 4f);
        }

        // 0..1: out fast, held, then pulled back.
        static float PunchReach(int punchLeft)
        {
            int t = FightRules.PunchFrames - punchLeft;
            return t <= FightRules.PunchHitsAt ? t / (float)FightRules.PunchHitsAt
                : t <= 8 ? 1f : (FightRules.PunchFrames - t) / 6f;
        }
        void DrawGhost()
        {
            Fighter g = stage != Stage.None ? wrongState.B : ghost;
            bool on = ghostTicks > 0;
            if (stage == Stage.Replay || stage == Stage.Done)
            {
                // While replaying, show it as soon as the replayed opponent has left the guessed spot.
                float apart = Mathf.Abs(g.X - shown.B.X) + Mathf.Abs(g.Y - shown.B.Y);
                on = ghostMoved && apart > 6f;
            }
            ghostRing.Visible = on;
            if (!ghostRing.Visible) return;
            float alpha = stage != Stage.None ? 0.75f : Mathf.Clamp01(ghostTicks / 14f) * 0.75f;
            ghostRing.At(g.X, Ground + BodyH / 2f + g.Y).Tint(new Color(Teal.r, Teal.g, Teal.b, alpha));
        }

        void DrawPackets()
        {
            int now = net.Now;
            for (int i = 0; i < packetDots.Length; i++)
            {
                bool on = i < packets.Count && lag > 0;
                packetDots[i].Visible = on;
                if (!on) continue;
                var p = packets[i];
                float t = Mathf.Clamp01((now - p.Sent) / (float)lag);
                bool pressed = p.Inp != Inp.None;
                packetDots[i].Scale(pressed ? 1f : 0.5f).At(Mathf.Lerp(WireX1, WireX0, t), WireY).Tint(pressed ? Amber : Gray);
            }
        }

        void DrawCells()
        {
            int newest = net.Now - 1; // the frame that was just simulated
            for (int i = 0; i < Cells; i++)
            {
                int f = newest - (Cells - 1 - i);
                bool exists = f >= 0;
                cells[i].Visible = exists;
                cellMarks[i].gameObject.SetActive(false);
                if (!exists) continue;

                bool real = f <= net.Confirmed;
                Color c = real ? Teal : Amber;
                string mark = real ? "" : "?";

                if (stage == Stage.None && flashTicks > 0 && f >= flashFrom && f <= flashTo)
                    c = Color.Lerp(c, Green, Mathf.Clamp01(flashTicks / 12f));

                if (stage != Stage.None && f >= rollFrom && f < rollFrom + replay.Count - 1)
                {
                    int k = f - rollFrom; // 0 = the frame that was guessed wrong
                    switch (stage)
                    {
                        case Stage.Wrong:
                            if (k == 0) { c = (stageTick / 6) % 2 == 0 ? Red : Color.Lerp(Red, Paper, 0.45f); mark = "x"; }
                            break;
                        case Stage.Rewind:
                            if (k == 0) { c = Red; mark = "x"; }
                            if (k > replay.Count - 1 - Rewound) { c = Pale; mark = ""; }
                            break;
                        case Stage.Replay:
                            if (k < replayIndex) { c = Green; mark = ""; } else { c = Pale; mark = ""; }
                            break;
                        case Stage.Done:
                            c = Green; mark = "";
                            break;
                    }
                }

                cells[i].Tint(c);
                if (mark.Length > 0)
                {
                    cellMarks[i].gameObject.SetActive(true);
                    cellMarks[i].text = mark;
                }
            }

            // The outlined cell is the frame on screen. While rewinding it jumps back, then walks forward again.
            int cursor = Cells - 1;
            if (stage == Stage.Rewind) cursor = Cells - 1 - (newest - rollFrom) + (replay.Count - 1 - Rewound);
            if (stage == Stage.Replay || stage == Stage.Done) cursor = Cells - 1 - (newest - rollFrom) - 1 + replayIndex;
            cursor = Mathf.Clamp(cursor, 0, Cells - 1);
            nowRing.Visible = net.Now > 0;
            nowRing.At(CellX(cursor), CellY);
            frameText.text = net.Now > 0 ? "frame " + newest : "";
        }

        /// <summary>How many frames the rewind animation has walked back so far.</summary>
        int Rewound => Mathf.Min(replay.Count - 1, Mathf.CeilToInt((replay.Count - 1) * stageTick / (rewindTicks * 0.8f)));

        void DrawButtonRow()
        {
            lampPress.Tint(pressLamp > 0 ? Orange : Gray);
            lampScreen.Tint(screenLamp > 0 ? Orange : Gray);
            token.Visible = tokens.Count > 0;
            if (tokens.Count > 0)
            {
                float t = Mathf.Clamp01((net.Now - tokens[0]) / (float)Mathf.Max(1, lag));
                token.At(Mathf.Lerp(TrackX0, TrackX1, t), ButtonY);
            }
        }

        void DrawStatus()
        {
            string text;
            Color color = Soft;
            switch (stage)
            {
                case Stage.Wrong:
                    text = stageTick < wrongTicks / 3 ? "WRONG GUESS" : "guessed " + Name(wrongGuess) + ", was " + Name(net.Used(rollFrom));
                    color = Red;
                    break;
                case Stage.Rewind: text = "REWIND " + (replay.Count - 1) + " FRAMES"; color = Ink; break;
                case Stage.Replay: text = "REPLAY " + replayIndex + " / " + (replay.Count - 1); color = Green; break;
                case Stage.Done: text = "BACK TO NOW"; color = Green; break;
                default:
                    if (delayMode) text = "every input waits " + lag + " frames";
                    else if (statusTicks > 0) { text = "ROLLBACK: " + (flashTo - flashFrom + 1) + " frames redone"; color = Green; }
                    else if (net.Checked > 0) text = "guesses right: " + Mathf.FloorToInt(100f * net.GuessedRight / net.Checked) + "%";
                    else text = "";
                    break;
            }
            status.text = text;
            status.color = color;
        }

        static string Name(Inp i) =>
            i == Inp.None ? "NOTHING" : (i & Inp.Punch) != 0 ? "PUNCH" : (i & Inp.Jump) != 0 ? "JUMP" : "WALK";

        // ------------------------------------------------------------------ building the stage

        const float TrackX0 = 380f, TrackX1 = 620f;

        static float CellX(int i) => 540f - (Cells - 1) * CellPitch / 2f + i * CellPitch;

        void BuildStage()
        {
            // Dark band under the scene: the video captions sit here.
            kit.Rect("Band", 1, 1080f, BandTop, 0f, Ink).At(540f, BandTop / 2f);

            // --- Network lane ---
            kit.Rect("Wire", 10, WireX1 - WireX0 + 40f, 6f, 3f, VectorKit.Hex(0xcfc8b8)).At((WireX0 + WireX1) / 2f, WireY);
            kit.Rect("You", 12, 200f, 100f, 26f, Orange).At(160f, WireY);
            kit.Rect("Opponent", 12, 200f, 100f, 26f, Teal).At(920f, WireY);
            kit.Text("YouText", 50, 42, Color.white, "YOU", TextAnchor.MiddleCenter, true).transform.localPosition = new Vector3(160f, WireY, 0f);
            kit.Text("OppText", 50, 32, Color.white, "OPPONENT", TextAnchor.MiddleCenter, true).transform.localPosition = new Vector3(920f, WireY, 0f);
            string note = lag > 0
                ? "their inputs arrive " + lag + " frames late  (" + Mathf.RoundToInt(lag * 1000f / 60f) + " ms)"
                : "no network delay";
            kit.Text("LaneNote", 50, 36, Soft, note).transform.localPosition = new Vector3(540f, WireY - 76f, 0f);
            packetDots = new Shape[16];
            for (int i = 0; i < packetDots.Length; i++)
            {
                packetDots[i] = kit.Circle("Packet" + i, 11, 22f, Gray);
                packetDots[i].Visible = false;
            }

            // --- Monitor ---
            float sw = ScreenX1 - ScreenX0, sh = ScreenY1 - ScreenY0;
            float sx = (ScreenX0 + ScreenX1) / 2f, sy = (ScreenY0 + ScreenY1) / 2f;
            kit.Rect("Monitor", 20, sw + 36f, sh + 36f, 38f, Ink).At(sx, sy);
            kit.Rect("Screen", 21, sw, sh, 22f, ScreenColor).At(sx, sy);
            kit.Circle("Sun", 22, 120f, VectorKit.Hex(0xf7e9c8)).At(sx, Ground + 250f);
            kit.Rect("PillarL", 22, 56f, 300f, 12f, VectorKit.Hex(0xefe7d6)).At(ScreenX0 + 70f, Ground + 150f);
            kit.Rect("PillarR", 22, 56f, 300f, 12f, VectorKit.Hex(0xefe7d6)).At(ScreenX1 - 70f, Ground + 150f);
            float floorH = Ground - ScreenY0;
            kit.Rect("Floor", 23, sw, floorH, 22f, Pale).At(sx, ScreenY0 + floorH / 2f);
            kit.Rect("FloorTop", 23, sw, floorH / 2f, 0f, Pale).At(sx, Ground - floorH / 4f);
            kit.Rect("FloorLine", 24, sw, 6f, 0f, VectorKit.Hex(0xd3cab6)).At(sx, Ground - 3f);

            viewA = BuildFighter("A", MascotLook.Hero(), 0);
            viewB = BuildFighter("B", MascotLook.Rival(), 1);
            ghostRing = kit.Ring("Ghost", 26, BodyW, BodyH, 42f, 6, Teal);
            ghostRing.Visible = false;
            hitFlash = kit.Circle("HitFlash", 34, 120f, Color.white); // drawn large and scaled down, so it stays round
            hitFlash.Visible = false;

            // --- Frame strip ---
            cells = new Shape[Cells];
            cellMarks = new TextMesh[Cells];
            for (int i = 0; i < Cells; i++)
            {
                cells[i] = kit.Rect("Cell" + i, 40, CellSize, CellSize, 14f, Teal).At(CellX(i), CellY);
                cellMarks[i] = kit.Text("CellMark" + i, 50, 38, Ink, "?", TextAnchor.MiddleCenter, true);
                cellMarks[i].transform.localPosition = new Vector3(CellX(i), CellY, 0f);
            }
            nowRing = kit.Ring("Now", 41, CellSize + 16f, CellSize + 16f, 20f, 5, Ink);
            status = kit.Text("Status", 50, 40, Soft, "", TextAnchor.MiddleCenter, true);
            status.transform.localPosition = new Vector3(540f, StatusY, 0f);

            float lx = CellX(0) - CellSize / 2f;
            kit.Rect("LegendReal", 40, 34f, 34f, 9f, Teal).At(lx + 17f, LegendY);
            kit.Text("LegendRealText", 50, 36, Soft, "real input", TextAnchor.MiddleLeft).transform.localPosition = new Vector3(lx + 46f, LegendY, 0f);
            kit.Rect("LegendGuess", 40, 34f, 34f, 9f, Amber).At(lx + 257f, LegendY);
            kit.Text("LegendGuessText", 50, 36, Soft, "guess", TextAnchor.MiddleLeft).transform.localPosition = new Vector3(lx + 286f, LegendY, 0f);
            frameText = kit.Text("Frame", 50, 36, Soft, "", TextAnchor.MiddleRight);
            frameText.transform.localPosition = new Vector3(CellX(Cells - 1) + CellSize / 2f, LegendY, 0f);

            // --- Button row: when I press, and when the game uses it ---
            lampPress = kit.Circle("LampPress", 40, 34f, Gray).At(lx + 34f, ButtonY);
            kit.Text("LampPressText", 50, 40, Soft, "you press", TextAnchor.MiddleLeft, true).transform.localPosition = new Vector3(lx + 80f, ButtonY, 0f);
            kit.Rect("Track", 39, TrackX1 - TrackX0, 6f, 3f, VectorKit.Hex(0xcfc8b8)).At((TrackX0 + TrackX1) / 2f, ButtonY);
            token = kit.Circle("Token", 41, 21f, Orange);
            token.Visible = false;
            lampScreen = kit.Circle("LampScreen", 40, 34f, Gray).At(TrackX1 + 50f, ButtonY);
            kit.Text("LampScreenText", 50, 40, Soft, "game uses it", TextAnchor.MiddleLeft, true).transform.localPosition = new Vector3(TrackX1 + 96f, ButtonY, 0f);
        }

        FighterView BuildFighter(string name, MascotLook look, int seed)
        {
            var v = new FighterView();
            v.Shadow = kit.Rect(name + "Shadow", 25, 110f, 14f, 7f, new Color(0f, 0f, 0f, 0.14f));
            v.Body = new Mascot(Ctx, name, look, 27, 2f, seed);
            return v;
        }
    }
}
