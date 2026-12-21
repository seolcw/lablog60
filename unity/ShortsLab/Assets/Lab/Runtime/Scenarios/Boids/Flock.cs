using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Boids after Craig Reynolds: every bird steers by three local rules and nothing else.
    ///   separation  steer away from neighbors that are too close (each push weighted by 1/distance)
    ///   alignment   steer toward the average velocity of the neighbors
    ///   cohesion    steer toward the average position of the neighbors
    /// A neighbor is a bird within Radius that is not hidden behind the bird's back (ViewCos).
    /// There is no leader and no global plan. Two helpers act on every bird alike, with or without the rules:
    /// a small random wander, and a soft fence that turns birds back toward the sky over the sea.
    /// Neighbors are found with a uniform grid (BirdGrid). Fixed tick, fixed seed.
    /// </summary>
    public sealed class Flock
    {
        public readonly int Count;
        public readonly Vector3[] Pos, Vel;
        public readonly float[] Flap; // wing beat phase, radians

        public bool Separation, Alignment, Cohesion;

        public float Radius = 4f;       // neighborhood distance, meters
        public float ViewCos = -0.5f;   // neighbors more than 120 degrees off the flight direction are ignored
        public float Sep = 1f;          // separation weight (the push is a sum of 1/r vectors)
        public float Ali = 4f;          // alignment weight, per second
        public float Coh = 4f;          // cohesion weight, per second squared
        public float MinSpeed = 4.5f, MaxSpeed = 7.5f, MaxForce = 14f;
        public float Wander = 1.6f;     // strength of the random wander, m/s^2
        public float GroupLink = 2f;    // birds closer than this count as one group (only measured, never steered by)

        public Vector3 FenceCenter = new Vector3(0f, 18f, 30f);
        public Vector3 FenceHalf = new Vector3(18f, 7f, 14f);

        /// <summary>Distance tests done in the last tick (grid), and what testing every bird against every other would cost.</summary>
        public int Checks { get; private set; }
        public int AllPairs => Count * (Count - 1);

        /// <summary>Size of the largest group of birds linked by GroupLink, updated every few ticks.</summary>
        public int Biggest { get; private set; }

        // What bird 0 saw in the last tick, for the close-up drawing.
        public const int Watched = 0;
        public int WatchedSeen { get; private set; }
        public int WatchedLooked { get; private set; }
        public readonly int[] WatchedNear;
        public Vector3 WatchedSep, WatchedAli, WatchedCoh;

        public readonly BirdGrid Grid = new BirdGrid();
        readonly BirdGrid groupGrid = new BirdGrid();
        readonly Vector3[] force;
        readonly float[] wanderAngle;
        readonly int[] found, near, parent, size;
        readonly System.Random rng;
        int ticks;

        public Flock(int count, int seed)
        {
            Count = count;
            Pos = new Vector3[count];
            Vel = new Vector3[count];
            Flap = new float[count];
            force = new Vector3[count];
            wanderAngle = new float[count];
            found = new int[count];
            near = new int[count];
            WatchedNear = new int[count];
            parent = new int[count];
            size = new int[count];
            rng = new System.Random(seed);

            // Scattered over the whole fence, flying in random directions.
            for (int i = 0; i < count; i++)
            {
                var r = new Vector3(Rand() * 2f - 1f, Rand() * 2f - 1f, Rand() * 2f - 1f);
                Pos[i] = FenceCenter + Vector3.Scale(r, FenceHalf);
                float a = Rand() * Mathf.PI * 2f;
                Vel[i] = new Vector3(Mathf.Cos(a), (Rand() - 0.5f) * 0.4f, Mathf.Sin(a)) * MinSpeed;
                Flap[i] = Rand() * Mathf.PI * 2f;
                wanderAngle[i] = Rand() * Mathf.PI * 2f;
            }
        }

        float Rand() => (float)rng.NextDouble();

        public void Tick(float dt)
        {
            ticks++;
            Vector3 margin = Vector3.one * 6f;
            Grid.Build(Pos, Count, FenceCenter - FenceHalf - margin, FenceCenter + FenceHalf + margin, Radius);

            Checks = 0;
            for (int i = 0; i < Count; i++)
            {
                Vector3 s = Steer(i);
                s = Vector3.ClampMagnitude(s + WanderForce(i), MaxForce);
                force[i] = s + FenceForce(i);
            }

            // Move everyone only after all birds have decided, so the order of the loop doesn't matter.
            for (int i = 0; i < Count; i++)
            {
                Vector3 v = Vel[i] + force[i] * dt;
                float speed = Mathf.Clamp(v.magnitude, MinSpeed, MaxSpeed);
                Vel[i] = v.normalized * speed;
                Pos[i] += Vel[i] * dt;
                Flap[i] += dt * (9f + (MaxSpeed - speed) * 2.2f); // slower birds beat their wings faster
            }

            if (ticks % 6 == 1) Biggest = MeasureBiggest();
        }

        // The three rules, for one bird.
        Vector3 Steer(int i)
        {
            Vector3 p = Pos[i], v = Vel[i];
            Vector3 push = Vector3.zero, heading = Vector3.zero, middle = Vector3.zero;
            int seen = Neighbors(i);
            for (int k = 0; k < seen; k++)
            {
                int j = near[k];
                Vector3 away = p - Pos[j];
                push += away / away.sqrMagnitude;
                heading += Vel[j];
                middle += Pos[j];
            }

            Vector3 steer = Vector3.zero;
            if (seen > 0)
            {
                Vector3 avgVel = heading / seen;
                Vector3 avgPos = middle / seen;
                if (Separation)
                    steer += Sep * push;
                if (Alignment)
                    steer += Ali * (avgVel - v);
                if (Cohesion)
                    steer += Coh * (avgPos - p);

                if (i == Watched)
                {
                    WatchedSep = Separation ? Sep * push : Vector3.zero;
                    WatchedAli = Alignment ? Ali * (avgVel - v) : Vector3.zero;
                    WatchedCoh = Cohesion ? Coh * (avgPos - p) : Vector3.zero;
                }
            }
            else if (i == Watched) WatchedSep = WatchedAli = WatchedCoh = Vector3.zero;
            return steer;
        }

        /// <summary>Fills near[] with the birds bird i can see. Only the 27 grid cells around it are tested.</summary>
        int Neighbors(int i)
        {
            Vector3 p = Pos[i], forward = Vel[i].normalized;
            float r2 = Radius * Radius;
            int looked = Grid.Gather(p, found), seen = 0;
            Checks += looked - 1; // the bird itself is always in its own cell
            for (int k = 0; k < looked; k++)
            {
                int j = found[k];
                if (j == i) continue;
                Vector3 d = Pos[j] - p;
                float d2 = d.sqrMagnitude;
                if (d2 >= r2 || d2 < 1e-6f) continue;
                if (Vector3.Dot(forward, d) < ViewCos * Mathf.Sqrt(d2)) continue; // behind its back
                near[seen++] = j;
            }
            if (i == Watched)
            {
                WatchedLooked = looked;
                WatchedSeen = seen;
                System.Array.Copy(near, WatchedNear, seen);
            }
            return seen;
        }

        // Each bird drifts on its own: a sideways push whose direction takes a small random step every tick.
        Vector3 WanderForce(int i)
        {
            wanderAngle[i] += (Rand() - 0.5f) * 0.9f;
            Vector3 forward = Vel[i].normalized;
            Vector3 side = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 up = Vector3.Cross(forward, side);
            return (side * Mathf.Cos(wanderAngle[i]) + up * (0.35f * Mathf.Sin(wanderAngle[i]))) * Wander;
        }

        // Outside the fence (an ellipsoid), turn back toward its middle; the farther out, the harder.
        Vector3 FenceForce(int i)
        {
            Vector3 e = Pos[i] - FenceCenter;
            float m = new Vector3(e.x / FenceHalf.x, e.y / FenceHalf.y, e.z / FenceHalf.z).magnitude;
            if (m <= 1f) return Vector3.zero;
            Vector3 desired = -e.normalized * MaxSpeed;
            return (desired - Vel[i]) * Mathf.Clamp01((m - 1f) * 1.5f) * 2.2f;
        }

        // Union-find over all pairs closer than GroupLink (found through a second grid).
        int MeasureBiggest()
        {
            Vector3 margin = Vector3.one * 6f;
            groupGrid.Build(Pos, Count, FenceCenter - FenceHalf - margin, FenceCenter + FenceHalf + margin, GroupLink);
            for (int i = 0; i < Count; i++) { parent[i] = i; size[i] = 0; }
            float l2 = GroupLink * GroupLink;
            for (int i = 0; i < Count; i++)
            {
                int n = groupGrid.Gather(Pos[i], found);
                for (int k = 0; k < n; k++)
                {
                    int j = found[k];
                    if (j > i && (Pos[j] - Pos[i]).sqrMagnitude < l2) Join(i, j);
                }
            }
            int best = 0;
            for (int i = 0; i < Count; i++) best = Mathf.Max(best, ++size[Root(i)]);
            return best;
        }

        int Root(int i)
        {
            while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; }
            return i;
        }

        void Join(int a, int b)
        {
            a = Root(a);
            b = Root(b);
            if (a != b) parent[Mathf.Max(a, b)] = Mathf.Min(a, b);
        }

        public Vector3 Centroid()
        {
            Vector3 c = Vector3.zero;
            for (int i = 0; i < Count; i++) c += Pos[i];
            return c / Count;
        }
    }
}
