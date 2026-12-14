using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>One sword thrust, counted in ticks. The blade is drawn for far longer than its hitbox is on.</summary>
    public sealed class Thrust
    {
        public const int Startup = 8;        // winding up: no hitbox yet
        public const int BladeOutUntil = 28; // the blade stays stretched out up to and including this tick
        public const int Length = 34;

        /// <summary>Ticks the hitbox is on, right after Startup. This is the number the demo changes.</summary>
        public readonly int Active;

        /// <summary>1 on the tick the button went down, 0 when not attacking.</summary>
        public int Tick { get; private set; }
        public bool Landed;

        public Thrust(int active) { Active = Mathf.Clamp(active, 1, BladeOutUntil - Startup); }

        public bool Busy => Tick > 0;
        public bool BladeOut => Tick > Startup && Tick <= BladeOutUntil;
        public bool HitboxOn => Tick > Startup && Tick <= Startup + Active;

        public void Begin() { Tick = 1; Landed = false; }
        public void Advance() { if (Tick > 0 && ++Tick > Length) Tick = 0; }
    }

    /// <summary>
    /// The rules of the demo: a fighter who stands still and thrusts, and a mushroom that walks at them.
    /// Everything is decided by boxes on the ground plane (Rect x = left/right, Rect y = depth). No picture is consulted.
    /// </summary>
    public sealed class Duel
    {
        public const float HeroX = -1.35f;
        public const float WalkSpeed = 0.075f; // units per tick
        public const int HurtTicks = 30;
        const int DyingTicks = 34, WaitTicks = 14;

        public enum Walker { Gone, Walking, Dying, Leaving }

        public readonly Thrust Sword;
        public Walker Shroom { get; private set; }
        public float ShroomX { get; private set; }
        public int ShroomTicks { get; private set; } // ticks since the mushroom's state last changed
        public int HurtLeft { get; private set; }

        /// <summary>Attack tick on which the blade's box area first met the hurtbox, on or off. 0 = not yet.</summary>
        public int FirstTouch { get; private set; }
        /// <summary>Attack tick of the hit. 0 = no hit.</summary>
        public int HitTick { get; private set; }

        float knock, stopX;
        int waited;

        public Duel(int active) { Sword = new Thrust(active); }

        // The area the blade can hit. It only counts while Sword.HitboxOn.
        public Rect Hitbox => new Rect(HeroX + 0.5f, -0.16f, 1.5f, 0.32f);

        // The mushroom's hurtbox and the hero's. Both are narrower than the drawings (1.2 and 0.92 units wide).
        public Rect HeroHurtbox => new Rect(HeroX - 0.25f, -0.15f, 0.5f, 0.3f);
        public Rect Hurtbox => new Rect(ShroomX - 0.31f, -0.18f, 0.62f, 0.36f);

        /// <summary>Puts a mushroom on the path so that its hurtbox first meets the blade's box area on the `advances`-th Advance from now.
        /// At `stopAt` it waits for a moment and goes back (by default it never gets to stop).</summary>
        public void SendShroom(int advances, float stopAt = -4f)
        {
            // Half a step past the edge on that tick, so rounding can never move the contact by a tick.
            ShroomX = Hitbox.xMax + 0.31f + WalkSpeed * (advances - 0.5f);
            stopX = stopAt;
            waited = 0;
            SetShroom(Walker.Walking);
        }

        public void Advance(bool attackPressed)
        {
            if (HurtLeft > 0) HurtLeft--;
            Sword.Advance();
            if (attackPressed && !Sword.Busy && HurtLeft == 0)
            {
                Sword.Begin();
                FirstTouch = HitTick = 0;
            }
            MoveShroom();
            if (Shroom != Walker.Walking) return;

            if (Sword.BladeOut && FirstTouch == 0 && Hitbox.Overlaps(Hurtbox)) FirstTouch = Sword.Tick;

            if (Sword.HitboxOn
                && !Sword.Landed
                && Hitbox.Overlaps(Hurtbox))
                Land();

            // Contact damage: the mushroom's one box both takes hits and deals them.
            if (Shroom == Walker.Walking && HurtLeft == 0 && Hurtbox.Overlaps(HeroHurtbox))
            {
                HurtLeft = HurtTicks;
                SetShroom(Walker.Leaving);
            }
        }

        void Land()
        {
            Sword.Landed = true;
            HitTick = Sword.Tick;
            knock = 0.11f;
            SetShroom(Walker.Dying);
        }

        void MoveShroom()
        {
            ShroomTicks++;
            switch (Shroom)
            {
                case Walker.Walking:
                    if (ShroomX > stopX) ShroomX -= WalkSpeed;
                    else if (++waited > WaitTicks) SetShroom(Walker.Leaving);
                    break;
                case Walker.Dying:
                    ShroomX += knock;
                    knock *= 0.9f;
                    if (ShroomTicks > DyingTicks) SetShroom(Walker.Gone);
                    break;
                case Walker.Leaving:
                    ShroomX += WalkSpeed;
                    if (ShroomX > 4.5f) SetShroom(Walker.Gone);
                    break;
            }
        }

        void SetShroom(Walker state) { Shroom = state; ShroomTicks = 0; }
    }
}
