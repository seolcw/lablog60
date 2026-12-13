using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// A minimal side-view walker for the camera scenario: run, jump, and stand on ground that rises in steps.
    /// </summary>
    public sealed class Stroller
    {
        public const float Speed = 3f;
        public const float Gravity = 30f;
        public const float JumpVelocity = 7.6f; // 0.96 units high, 0.51 s in the air
        public const float HalfBody = 0.25f;

        /// <summary>The ground is `Top` high from `X0` to the next step.</summary>
        public readonly struct Step
        {
            public readonly float X0, Top;
            public Step(float x0, float top) { X0 = x0; Top = top; }
        }

        readonly Step[] steps;

        public float X, Y, Vy;
        public bool Grounded = true;
        public bool Walking { get; private set; }
        public bool Landed { get; private set; }
        public int Facing { get; private set; } = 1;

        public Stroller(Step[] steps, float startX)
        {
            this.steps = steps;
            X = startX;
            Y = Support(X);
        }

        float HeightAt(float x)
        {
            float top = steps[0].Top;
            foreach (var s in steps)
                if (x >= s.X0) top = s.Top;
            return top;
        }

        /// <summary>Height of the ground under the body (the higher of its two edges).</summary>
        float Support(float x) => Mathf.Max(HeightAt(x - HalfBody), HeightAt(x + HalfBody));

        public void Advance(bool left, bool right, bool jump, float dt)
        {
            Landed = false;
            float move = (right ? 1f : 0f) - (left ? 1f : 0f);
            Walking = Grounded && move != 0f;
            if (move != 0f) Facing = move > 0f ? 1 : -1;

            float nextX = X + move * Speed * dt;
            if (Support(nextX) <= Y + 0.001f) X = nextX; // a step taller than the feet is a wall

            if (jump && Grounded)
            {
                Vy = JumpVelocity;
                Grounded = false;
            }

            float ground = Support(X);
            if (Grounded && Y > ground + 0.001f) Grounded = false; // walked off a step
            if (!Grounded)
            {
                Vy -= Gravity * dt;
                Y += Vy * dt;
                if (Y <= ground && Vy <= 0f)
                {
                    Y = ground;
                    Vy = 0f;
                    Grounded = true;
                    Landed = true;
                }
            }
        }
    }
}
