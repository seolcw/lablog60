namespace ShortsLab.Scenarios
{
    /// <summary>
    /// A tiny platformer with the two "forgiveness" windows around a jump:
    ///   coyote time  - a jump still works for a few ticks after the feet left the ledge
    ///   jump buffer  - a jump pressed a few ticks before landing fires on the landing tick
    /// Rules only (no drawing), stepped at a fixed 60 ticks per second. Distances are in world units.
    /// With both windows set to 0 the jump is strict: grounded and pressed on the very same tick.
    /// </summary>
    public sealed class JumpForgiveness
    {
        public struct Platform
        {
            public float X0, X1; // the walkable top is at y = 0
            public Platform(float x0, float x1) { X0 = x0; X1 = x1; }
        }

        // ---- Tuning ----
        public const float RunSpeed = 3.2f;
        public const float Gravity = 30f;
        public const float JumpVelocity = 7.6f;  // apex 0.96, 30 ticks in the air, 1.6 units of distance
        public const float FootHalf = 0.14f;     // half width of the feet: how far past the edge still counts as standing
        public const float BodyHalf = 0.28f;     // half width of the body: stops the fall from clipping into a pillar
        public const float FallLimit = -7f;
        public const int RespawnTicks = 75;
        const int Never = 9999;

        public readonly Platform[] Platforms;
        public readonly float StartX;
        public int CoyoteFrames;
        public int BufferFrames;

        // ---- State ----
        public float X, Y, Vy;
        public bool Grounded = true;
        public bool Walking;
        public bool Fell;
        int airTicks;             // ticks since the feet were last on the ground
        int pressAge = Never;   // ticks since jump was last pressed
        bool jumped;              // already jumped since the last time on the ground
        int fellTicks;

        // ---- What happened this tick (for the HUD and the effects) ----
        public bool Pressed, Jumped, Landed, Dropped, Respawned;
        public int JumpLate;      // how many ticks after leaving the ground this jump fired (0 = on the ground)
        public int JumpEarly;     // how many ticks before this jump the button was pressed (0 = same tick)

        public JumpForgiveness(Platform[] platforms, float startX, int coyoteFrames, int bufferFrames)
        {
            Platforms = platforms;
            StartX = startX;
            X = startX;
            CoyoteFrames = coyoteFrames;
            BufferFrames = bufferFrames;
        }

        /// <summary>Off the ledge, but a jump would still be accepted on the next tick.</summary>
        public bool InCoyoteWindow => !Grounded && !jumped && !Fell && airTicks < CoyoteFrames;

        /// <summary>A press is being remembered and would still fire on the next tick.</summary>
        public bool InBufferWindow => pressAge < BufferFrames;

        public void Step(bool left, bool right, bool jumpPressed, float dt)
        {
            Pressed = jumpPressed;
            Jumped = Landed = Dropped = Respawned = false;

            if (Fell)
            {
                if (++fellTicks >= RespawnTicks) Respawn();
                return;
            }

            if (Grounded) airTicks = 0;
            else airTicks++;
            if (jumpPressed) pressAge = 0;
            else if (pressAge < Never) pressAge++;

            if (!TryJump() && pressAge == BufferFrames + 1) Dropped = true; // the press expired unused

            Move((right ? 1f : 0f) - (left ? 1f : 0f), dt);
            if (Landed) TryJump(); // a remembered press fires on the landing tick itself
        }

        /// <summary>The whole technique: both checks ask "recently?" instead of "right now?".</summary>
        bool TryJump()
        {
            if (jumped) return false;
            if (airTicks > CoyoteFrames) return false;
            if (pressAge > BufferFrames) return false;
            Jump();
            return true;
        }

        void Jump()
        {
            Jumped = true;
            JumpLate = airTicks;
            JumpEarly = pressAge;
            Vy = JumpVelocity;
            Grounded = false;
            jumped = true;
            pressAge = Never; // the press is used up
        }

        void Move(float dir, float dt)
        {
            float nx = X + dir * RunSpeed * dt;
            if (Y < -0.02f && InsidePillar(nx)) nx = X; // below deck level: slide down the side
            Walking = nx != X && Grounded;
            X = nx;

            if (!Grounded)
            {
                float before = Y;
                Vy -= Gravity * dt;
                Y += Vy * dt;
                if (Vy <= 0f && before >= 0f && Y <= 0f && OverPlatform(X))
                {
                    Y = 0f;
                    Vy = 0f;
                    Grounded = true;
                    jumped = false;
                    Landed = true;
                    airTicks = 0;
                }
            }
            else if (!OverPlatform(X))
            {
                Grounded = false; // walked off the ledge
            }

            if (Y < FallLimit) { Fell = true; fellTicks = 0; }
        }

        void Respawn()
        {
            Fell = false;
            Respawned = true;
            X = StartX;
            Y = Vy = 0f;
            Grounded = true;
            jumped = false;
            airTicks = 0;
            pressAge = Never;
        }

        public bool OverPlatform(float x)
        {
            foreach (var p in Platforms)
                if (x >= p.X0 - FootHalf && x <= p.X1 + FootHalf) return true;
            return false;
        }

        bool InsidePillar(float x)
        {
            foreach (var p in Platforms)
                if (x + BodyHalf > p.X0 && x - BodyHalf < p.X1) return true;
            return false;
        }
    }
}
