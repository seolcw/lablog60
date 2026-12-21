using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// A second-order system that follows a target x:  y + k1*y' + k2*y'' = x + k3*x'.
    /// Three numbers give it a personality (after t3ssel8r, "Giving Personality to Procedural Animations using Math", 2022):
    ///   f     frequency in Hz: how fast it answers
    ///   zeta  damping: below 1 it wobbles, at 1 it settles without overshoot, above 1 it creeps
    ///   r     response: 0 eases in, 1 starts at once, above 1 overshoots at the start, below 0 winds up the wrong way first
    /// It is stepped with semi-implicit Euler at the lab's fixed tick: position first, then velocity.
    /// </summary>
    public sealed class SecondOrder
    {
        public float Y, V;          // position and velocity
        public bool Clamp = true;   // keep k2 large enough for the tick, so a high frequency can't blow up

        float k1, k2, k3, xPrev;

        public SecondOrder(float f, float zeta, float r, float x0)
        {
            Tune(f, zeta, r);
            Reset(x0);
        }

        public void Reset(float x0)
        {
            Y = xPrev = x0;
            V = 0f;
        }

        public void Tune(float f, float z, float r)
        {
            float w = 2f * Mathf.PI * f;
            k1 = 2f * z / w;
            k2 = 1f / (w * w);
            k3 = r * z / w;
        }

        public void Step(float dt, float x)
        {
            float xd = (x - xPrev) / dt;
            xPrev = x;
            Y += dt * V;
            V += dt * (x + k3 * xd - Y - k1 * V) / K2(dt);
        }

        // A lower bound on k2 that keeps semi-implicit Euler stable (and free of jitter) at this dt (t3ssel8r's bound).
        float K2(float dt) =>
            Clamp ? Mathf.Max(k2, dt * dt / 2f + dt * k1 / 2f, dt * k1) : k2;
    }

    /// <summary>The usual way: move a fixed share of the remaining distance every tick. One number, one shape.</summary>
    public sealed class LerpFollower
    {
        public float Y;
        public readonly float Rate; // share of the gap closed per tick (0..1)

        public LerpFollower(float rate, float x0)
        {
            Rate = rate;
            Y = x0;
        }

        public void Step(float x) => Y += (x - Y) * Rate;
    }

    /// <summary>One shelf of the demo: a follower, its numbers, and what it did after the last jump of the target.</summary>
    public sealed class SpringLane
    {
        public readonly string Name;
        public readonly float F, Zeta, R;
        public readonly SecondOrder Spring;   // null for a lerp lane
        public readonly LerpFollower Lerp;    // null for a spring lane

        public float Overshoot;   // farthest it went past the new target, as a share of the jump
        public float WindUp;      // farthest it went the wrong way first, as a share of the jump
        public bool BlewUp;
        float from, to;

        public SpringLane(string name, float f, float zeta, float r, bool clamp, float x0)
        {
            Name = name;
            F = f;
            Zeta = zeta;
            R = r;
            Spring = new SecondOrder(f, zeta, r, x0) { Clamp = clamp };
            from = to = x0;
        }

        public SpringLane(string name, float rate, float x0)
        {
            Name = name;
            Lerp = new LerpFollower(rate, x0);
            from = to = x0;
        }

        public float Y => Spring != null ? Spring.Y : Lerp.Y;
        public float V => Spring != null ? Spring.V : 0f;

        public void Step(float dt, float x)
        {
            if (x != to)
            {
                // a new jump: measure against it from here on
                from = to;
                to = x;
                Overshoot = WindUp = 0f;
                if (BlewUp) { Spring.Reset(from); BlewUp = false; }
            }
            if (BlewUp) return;

            if (Spring != null) Spring.Step(dt, x);
            else Lerp.Step(x);

            if (Spring != null && (float.IsNaN(Y) || Mathf.Abs(Y) > 50f)) { BlewUp = true; return; }
            float jump = to - from;
            if (Mathf.Abs(jump) < 1e-4f) return;
            float done = (Y - from) / jump; // 0 at the old spot, 1 at the target
            Overshoot = Mathf.Max(Overshoot, done - 1f);
            WindUp = Mathf.Max(WindUp, -done);
        }
    }
}
