using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>One leg: a foot that stays where it is until it is told to step, and the joints that reach for it.</summary>
    public sealed class Leg
    {
        public int Side;         // -1 left, +1 right
        public int Group;        // 0 or 1: the two groups take turns
        public Vector3 MountPoint; // where the leg is bolted to the hull, in body space
        public Vector3 Rest;     // where the foot would like to be, in body space (height ignored)

        public Vector3 Foot;     // world position
        public Vector3 LastHome; // home one tick ago, to see how fast it moves
        public Vector3 From, To; // the step in progress
        public int AirTick = -1; // ticks since the step began, -1 while planted
        public Vector3 Mount;    // where the leg meets the hull
        public readonly Vector3[] Joints = new Vector3[3]; // hip, knee, foot

        public bool InAir => AirTick >= 0;

        public void StepTo(Vector3 target)
        {
            From = Foot;
            To = target;
            AirTick = 0;
        }
    }

    /// <summary>
    /// An eight-legged walker without animation clips. Each foot is planted on the ground in world space;
    /// when the body has carried its home too far away, the foot takes one step back to it.
    /// Set Loop for the opposite: a fixed walk cycle that plays relative to the body and never looks at the ground.
    /// </summary>
    public sealed class LegWalker
    {
        public const int LegCount = 8;
        public const int AirTicks = 13;          // length of one step
        public const float Lift = 0.55f;         // how high a foot swings
        public const float Overshoot = 0.6f;     // lands past home by this share of StepDistance
        public const float RideHeight = 1.75f;   // hull above the average foot
        public const float Sag = 0.05f;          // the hull sinks this much per lifted foot
        public const float CycleLength = 1.8f;   // distance covered by one walk cycle of the loop
        public const float MountLength = 0.75f;  // rigid piece between hull and hip, points up and out
        public static readonly float[] Bones = { 1.6f, 2.95f }; // thigh and shin, solved by FABRIK

        // Rules, switched on one by one in the video
        public bool Loop, Stepping = true, TakeTurns = true, BodyFollows = true;
        public float StepDistance = 0.9f;

        public Vector3 Position;                 // center of the hull
        public float Heading;                    // radians, 0 = +z
        public Quaternion Rotation = Quaternion.identity;
        public readonly Leg[] Legs = new Leg[LegCount];
        public float Distance { get; private set; } // traveled so far

        readonly StoneField ground;
        int turn;          // the leg group whose turn it is
        bool mayLift;      // that group may lift feet this tick

        public Vector3 Forward => new Vector3(Mathf.Sin(Heading), 0f, Mathf.Cos(Heading));

        public LegWalker(StoneField ground, Vector3 start, float heading)
        {
            this.ground = ground;
            Heading = heading;
            for (int i = 0; i < LegCount; i++)
            {
                int side = i < 4 ? -1 : 1, row = i % 4; // row 0 is the front pair
                float angle = (32f + row * 38.7f) * Mathf.Deg2Rad;
                Legs[i] = new Leg
                {
                    Side = side,
                    Group = (row + (side > 0 ? 1 : 0)) % 2,
                    MountPoint = new Vector3(side * 0.8f, 0f, 0.96f - row * 0.64f),
                    Rest = new Vector3(side * Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * 2.9f,
                };
            }
            Position = start;
            Rotation = Quaternion.Euler(0f, Heading * Mathf.Rad2Deg, 0f);
            foreach (var leg in Legs) leg.Foot = leg.LastHome = Home(leg);
            Position.y = TargetHeight();
            foreach (var leg in Legs) Reach(leg);
        }

        /// <summary>The spot on the ground this foot belongs to. It moves with the body.</summary>
        public Vector3 Home(Leg leg) => ground.OnGround(Position + Quaternion.Euler(0f, Heading * Mathf.Rad2Deg, 0f) * leg.Rest);

        /// <summary>How far the foot is from home, seen from above.</summary>
        public float Away(Leg leg) => Flat(Home(leg) - leg.Foot);

        static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

        /// <summary>How far a foot is above (+) or inside (-) the stone under it.</summary>
        public float Gap(Leg leg) => leg.Foot.y - ground.HeightAt(leg.Foot);

        public int FeetInAir
        {
            get
            {
                int n = 0;
                foreach (var leg in Legs) if (leg.InAir) n++;
                return n;
            }
        }

        public void Tick(float dt, float speed, float turn)
        {
            if (!Stepping && Stretched()) speed = turn = 0f; // planted feet hold the body back
            Heading += turn * dt;
            Position += Forward * (speed * dt);
            Distance += Mathf.Abs(speed) * dt;

            if (Loop) PlayLoop();
            else MoveFeet();
            MoveBody();
            foreach (var leg in Legs) Reach(leg);
        }

        // ------------------------------------------------------------------ feet

        void MoveFeet()
        {
            PassTurn();
            foreach (var leg in Legs)
            {
                if (leg.InAir) Swing(leg);
                else if (Stepping) MaybeStep(leg);
                leg.LastHome = Home(leg);
            }
        }

        void MaybeStep(Leg leg)
        {
            Vector3 home = Home(leg);
            float away = Flat(home - leg.Foot);

            if (away > StepDistance
                && MayStep(leg))
                leg.StepTo(Ahead(leg, home));
        }

        bool MayStep(Leg leg) => !TakeTurns || (leg.Group == turn && mayLift);

        // Only one group may have feet in the air. As soon as a foot of the other group waits,
        // nobody else joins, and when the last foot is down, the turn passes.
        void PassTurn()
        {
            bool waiting = false;
            foreach (var leg in Legs)
                if (leg.Group != turn && !leg.InAir && Away(leg) > StepDistance) waiting = true;

            bool allDown = FeetInAir == 0;
            if (allDown && waiting) turn = 1 - turn;
            mayLift = allDown || !waiting;
        }

        // Aim at where home will be when the foot lands, and a bit farther.
        Vector3 Ahead(Leg leg, Vector3 home)
        {
            Vector3 drift = home - leg.LastHome; // per tick
            drift.y = 0f;
            return ground.OnGround(home + drift * AirTicks + drift.normalized * (StepDistance * Overshoot));
        }

        static void Swing(Leg leg)
        {
            leg.AirTick++;
            float t = leg.AirTick / (float)AirTicks;
            leg.Foot = Vector3.Lerp(leg.From, leg.To, Mathf.SmoothStep(0f, 1f, t));
            leg.Foot.y += Mathf.Sin(t * Mathf.PI) * Lift;
            if (leg.AirTick < AirTicks) return;
            leg.Foot = leg.To;
            leg.AirTick = -1;
        }

        // The classic walk cycle: half of it the foot slides back under the body, half of it swings forward.
        // The speed matches the walk, so it is perfect on a flat floor.
        void PlayLoop()
        {
            Quaternion yaw = Quaternion.Euler(0f, Heading * Mathf.Rad2Deg, 0f);
            foreach (var leg in Legs)
            {
                float phase = Mathf.Repeat(Distance / CycleLength + leg.Group * 0.5f, 1f);
                bool stance = phase < 0.5f;
                float k = stance ? phase * 2f : phase * 2f - 1f;
                float along = Mathf.Lerp(CycleLength / 4f, -CycleLength / 4f, stance ? k : 1f - k);
                leg.AirTick = stance ? -1 : Mathf.RoundToInt(k * AirTicks);
                leg.Foot = Position + yaw * (leg.Rest + Vector3.forward * along);
                leg.Foot.y = Position.y - RideHeight + (stance ? 0f : Mathf.Sin(k * Mathf.PI) * Lift);
            }
        }

        // ------------------------------------------------------------------ body

        float TargetHeight()
        {
            float sum = 0f;
            foreach (var leg in Legs) sum += Loop ? Home(leg).y : leg.InAir ? leg.To.y : leg.Foot.y;
            return sum / LegCount + RideHeight - (Loop ? 0f : Sag * FeetInAir);
        }

        void MoveBody()
        {
            Quaternion yaw = Quaternion.Euler(0f, Heading * Mathf.Rad2Deg, 0f), target = yaw;
            if (BodyFollows)
            {
                Position.y = Mathf.Lerp(Position.y, TargetHeight(), 0.12f);
                if (!Loop) target = Tilt() * yaw;
            }
            Rotation = Quaternion.Slerp(Rotation, target, 0.12f);
        }

        // Lean the hull so that it is parallel to the ground the feet found.
        Quaternion Tilt()
        {
            Vector3 front = Vector3.zero, back = Vector3.zero, left = Vector3.zero, right = Vector3.zero;
            for (int i = 0; i < LegCount; i++)
            {
                Vector3 f = Legs[i].InAir ? Legs[i].To : Legs[i].Foot;
                if (i % 4 < 2) front += f; else back += f;
                if (Legs[i].Side < 0) left += f; else right += f;
            }
            Vector3 up = Vector3.Cross(front - back, right - left).normalized;
            return Quaternion.FromToRotation(Vector3.up, up);
        }

        // ------------------------------------------------------------------ joints

        bool Stretched()
        {
            foreach (var leg in Legs)
                if ((leg.Foot - leg.Joints[0]).magnitude > (Bones[0] + Bones[1]) * 0.97f) return true;
            return false;
        }

        /// <summary>Start from a raised-knee pose, then let FABRIK pull the chain onto the foot.</summary>
        void Reach(Leg leg)
        {
            leg.Mount = Position + Rotation * leg.MountPoint;
            Vector3 outward = leg.Foot - leg.Mount;
            outward.y = 0f;
            outward.Normalize();
            leg.Joints[0] = leg.Mount + (outward * 0.85f + Vector3.up * 0.5f).normalized * MountLength;
            leg.Joints[1] = leg.Joints[0] + outward * 0.9f + Vector3.up * 1.3f;
            leg.Joints[2] = leg.Foot;
            Fabrik(leg.Joints, Bones, leg.Foot, 10);
        }

        /// <summary>
        /// FABRIK (Aristidou and Lasenby, 2011): walk the chain from the foot to the hip, then from the hip to the foot,
        /// each time putting a joint back at bone length from its neighbor. No angles involved.
        /// </summary>
        public static void Fabrik(Vector3[] joint, float[] bone, Vector3 target, int passes)
        {
            int last = joint.Length - 1;
            Vector3 root = joint[0];
            for (int pass = 0; pass < passes; pass++)
            {
                joint[last] = target;
                for (int i = last - 1; i >= 0; i--)
                    joint[i] = joint[i + 1] + (joint[i] - joint[i + 1]).normalized * bone[i];
                joint[0] = root;
                for (int i = 1; i <= last; i++)
                    joint[i] = joint[i - 1] + (joint[i] - joint[i - 1]).normalized * bone[i - 1];
            }
        }
    }
}
