using System;

namespace ShortsLab
{
    /// <summary>Buttons held on one frame. This is all that travels over the network.</summary>
    [Flags]
    public enum Inp : byte { None = 0, Left = 1, Right = 2, Jump = 4, Punch = 8 }

    public struct Fighter
    {
        public float X, Y, Vy, Knock;
        public int Punch, Stun;
    }

    /// <summary>The whole game. It is a plain value, so saving a frame is one assignment.</summary>
    public struct GameState
    {
        public Fighter A, B;
        public int HitFlash;
    }

    /// <summary>
    /// The game rules: same state + same inputs always gives the same next state.
    /// No clock, no random numbers, nothing read from outside. Rollback only works because of this.
    /// </summary>
    public static class FightRules
    {
        public const float Walk = 4f, JumpSpeed = 24f, Gravity = 1.6f;
        public const float MinX = 150f, MaxX = 930f;
        public const int PunchFrames = 14, PunchHitsAt = 4, StunFrames = 14;
        public const float Reach = 200f, KnockSpeed = 10f;

        public static GameState Start => new GameState
        {
            A = new Fighter { X = 300f },
            B = new Fighter { X = 780f },
        };

        public static GameState Step(GameState s, Inp a, Inp b)
        {
            Move(ref s.A, a);
            Move(ref s.B, b);
            if (s.HitFlash > 0) s.HitFlash--;
            if (Lands(s.A, s.B)) Hurt(ref s.B, s.B.X < s.A.X ? -1f : 1f, ref s.HitFlash);
            if (Lands(s.B, s.A)) Hurt(ref s.A, s.A.X < s.B.X ? -1f : 1f, ref s.HitFlash);
            return s;
        }

        static void Move(ref Fighter f, Inp inp)
        {
            if (f.Stun > 0)
            {
                f.Stun--;
                f.X += f.Knock;
                f.Knock *= 0.8f;
            }
            else if (f.Punch > 0)
            {
                f.Punch--;
            }
            else
            {
                if ((inp & Inp.Left) != 0) f.X -= Walk;
                if ((inp & Inp.Right) != 0) f.X += Walk;
                if ((inp & Inp.Jump) != 0 && f.Y <= 0f) f.Vy = JumpSpeed;
                if ((inp & Inp.Punch) != 0 && f.Y <= 0f && f.Vy <= 0f) f.Punch = PunchFrames;
            }

            f.Y += f.Vy;
            f.Vy -= Gravity;
            if (f.Y <= 0f) { f.Y = 0f; f.Vy = 0f; }
            f.X = Math.Min(Math.Max(f.X, MinX), MaxX);
        }

        static bool Lands(Fighter attacker, Fighter victim) =>
            attacker.Punch == PunchFrames - PunchHitsAt
            && Math.Abs(attacker.X - victim.X) <= Reach
            && victim.Y < 60f && victim.Stun == 0;

        static void Hurt(ref Fighter f, float direction, ref int flash)
        {
            f.Stun = StunFrames;
            f.Knock = KnockSpeed * direction;
            f.Punch = 0;
            flash = 6;
        }
    }

    /// <summary>
    /// One player's copy of the match. The opponent's inputs arrive late, so it has two ways to cope:
    /// - localDelay &gt; 0 (delay-based): hold my own input back by the same number of frames. Nothing is ever guessed.
    /// - localDelay = 0 (rollback): use my input now, guess theirs, and fix the past when the guess was wrong.
    /// </summary>
    public sealed class RollbackNet
    {
        const int Size = 256, Mask = Size - 1; // ring buffers: only the last few frames are ever needed

        public int Now;                // the frame about to be simulated
        public GameState State;        // the game at the start of frame Now
        public int Confirmed = -1;     // newest frame whose real remote input has arrived
        public int Rollbacks, Checked, GuessedRight;

        readonly Inp[] mine = new Inp[Size];
        readonly Inp[] theirs = new Inp[Size];
        readonly Inp[] used = new Inp[Size];          // what frame f was actually simulated with
        readonly GameState[] saved = new GameState[Size];
        readonly int localDelay;
        Inp lastKnown;

        public RollbackNet(int localDelay)
        {
            this.localDelay = localDelay;
            State = FightRules.Start;
            if (localDelay > 0) Confirmed = localDelay - 1; // nobody can act before the delay has passed
        }

        public GameState Saved(int frame) => saved[frame & Mask];
        public Inp Used(int frame) => used[frame & Mask];

        /// <summary>Simulate one frame with my input from this tick.</summary>
        public void Advance(Inp pressed)
        {
            mine[(Now + localDelay) & Mask] = pressed;
            saved[Now & Mask] = State;                     // keep a copy in case this frame turns out wrong
            used[Now & Mask] = Theirs(Now);
            State = FightRules.Step(State, mine[Now & Mask], used[Now & Mask]);
            Now++;
        }

        /// <summary>The opponent's real input for a frame has arrived.</summary>
        public void OnRemoteInput(int frame, Inp real)
        {
            theirs[frame & Mask] = real;
            Confirmed = frame;
            lastKnown = real;
            if (frame >= Now) return;                      // arrived in time, nothing was guessed

            Checked++;
            if (used[frame & Mask] == real) { GuessedRight++; return; }

            Rollbacks++;
            Rollback(frame);
        }

        /// <summary>Rewind to the frame we got wrong, then replay every frame up to the present.</summary>
        void Rollback(int from)
        {
            State = saved[from & Mask];
            for (int f = from; f < Now; f++)
            {
                int i = f & Mask;
                saved[i] = State;
                used[i] = Theirs(f);
                State = FightRules.Step(State,
                    mine[i], used[i]);
            }
        }

        /// <summary>Their real input if we have it, otherwise the guess: they keep doing what they did last.</summary>
        Inp Theirs(int f) => f <= Confirmed ? theirs[f & Mask] : lastKnown;
    }
}
