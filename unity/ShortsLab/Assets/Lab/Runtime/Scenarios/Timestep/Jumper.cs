using System.Collections.Generic;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// One jumping character. Move is the physics, Frame decides how big the steps are.
    /// Heights are meters above the floor, times are seconds.
    /// </summary>
    public sealed class Jumper
    {
        public const double Step = 1.0 / 60.0; // the only step size the fixed version ever uses
        public const float Gravity = 60f;
        public const float JumpSpeed = 16f;
        public const float FloorThickness = 0.7f;

        /// <summary>False: one step per frame, as long as the frame. True: equal steps of Step.</summary>
        public readonly bool Fixed;

        public float Height { get; private set; }
        public float Velocity { get; private set; }
        public bool Grounded { get; private set; } = true;

        double bank; // frame time that has not been simulated yet
        bool jumpQueued;

        // What the overlay shows. The rules never read these.
        public float Peak { get; private set; }
        public int StepsInFrame { get; private set; }
        public double FrameTime { get; private set; }
        public int LastSteps { get; private set; }       // the last frame that simulated anything: at 144 FPS many frames only save up
        public double LastUnspent { get; private set; }
        public double Unspent => bank;
        public int TotalSteps { get; private set; }
        public readonly List<float> Climb = new List<float>(); // height after each step on the way up
        public readonly List<float> Path = new List<float>();  // height after each step of the last frame

        public Jumper(bool isFixed) { Fixed = isFixed; }

        public void QueueJump() => jumpQueued = true;

        /// <summary>Called once per rendered frame with the time since the previous one.</summary>
        public void Frame(double frameTime)
        {
            FrameTime = frameTime;
            StepsInFrame = 0;
            Path.Clear();
            if (jumpQueued) Jump();
            if (Fixed) FixedSteps(frameTime);
            else Move((float)frameTime);
            if (StepsInFrame > 0) { LastSteps = StepsInFrame; LastUnspent = bank; }
        }

        void FixedSteps(double frameTime)
        {
            bank += frameTime;
            while (bank >= Step)
            {
                Move((float)Step);
                bank -= Step;
            }
        }

        void Move(float dt)
        {
            StepsInFrame++;
            TotalSteps++;
            if (Grounded) return;

            Velocity -= Gravity * dt;
            Height += Velocity * dt;

            if (Velocity > 0f) Climb.Add(Height);
            if (Height > Peak) Peak = Height;

            // The feet have to be inside the floor at the end of a step to be caught by it.
            bool insideFloor = Height <= 0f && Height > -FloorThickness;
            if (Velocity < 0f && insideFloor) Land();
            Path.Add(Height);
        }

        void Jump()
        {
            jumpQueued = false;
            if (Height <= -FloorThickness) Land(); // fell through earlier: start again from the floor
            if (!Grounded) return;
            Grounded = false;
            Velocity = JumpSpeed;
            Peak = 0f;
            Climb.Clear();
        }

        void Land()
        {
            Height = 0f;
            Velocity = 0f;
            Grounded = true;
        }
    }

    /// <summary>
    /// A pretend computer that renders at its own frame rate inside the fixed 60 Hz lab.
    /// Time is counted in 1/720 s so that 30, 60 and 144 FPS all land on whole numbers.
    /// </summary>
    public sealed class Machine
    {
        const int UnitsPerSecond = 720;

        public readonly int Fps;
        public readonly Jumper Game;

        int now, lastFrame;
        int frozenTicks;

        public bool Frozen => frozenTicks > 0;
        public int UnitsSinceFrame => now - lastFrame;

        public Machine(int fps, bool isFixed)
        {
            Fps = fps;
            Game = new Jumper(isFixed);
        }

        /// <summary>Renders nothing until this many lab ticks have passed. The next frame is then that much longer.</summary>
        public void Freeze(int ticks) => frozenTicks = ticks;

        /// <summary>Time passes, one lab tick (12 units) by default. Renders every frame that became due.</summary>
        public void Advance(int units = UnitsPerSecond / LabConst.Fps)
        {
            now += units;
            if (frozenTicks > 0 && --frozenTicks > 0) return;

            int perFrame = UnitsPerSecond / Fps;
            if (now - lastFrame > UnitsPerSecond / 10) RenderFrame(now - lastFrame); // the long frame after a freeze
            while (now - lastFrame >= perFrame) RenderFrame(perFrame);
        }

        void RenderFrame(int units)
        {
            lastFrame += units;
            Game.Frame(units / (double)UnitsPerSecond);
        }
    }
}
