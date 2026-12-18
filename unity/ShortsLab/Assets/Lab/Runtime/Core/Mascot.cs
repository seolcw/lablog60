using UnityEngine;

namespace ShortsLab
{
    /// <summary>Colors for the palette characters used in MascotData.</summary>
    public sealed class MascotLook
    {
        public Color32 Outline = VectorKit.Hex(0x161622);
        public Color32 Skin = VectorKit.Hex(0xffd6aa);
        public Color32 SkinShade = VectorKit.Hex(0xe2ac84);
        public Color32 Hair = VectorKit.Hex(0x3a3042);
        public Color32 LensLight = VectorKit.Hex(0xe2f0f8);
        public Color32 Lens = VectorKit.Hex(0xa0bed6);
        public Color32 White = VectorKit.Hex(0xf6f6f6);
        public Color32 Jacket = VectorKit.Hex(0xdc2f34);
        public Color32 Stripe = VectorKit.Hex(0x20245f);
        public Color32 Pants = VectorKit.Hex(0x2e3140);

        /// <summary>The channel mascot: red track jacket, as in the profile picture.</summary>
        public static MascotLook Hero() => new MascotLook();

        /// <summary>Same body with other colors, for an opponent.</summary>
        public static MascotLook Rival() => new MascotLook
        {
            Jacket = VectorKit.Hex(0x2a9d8f),
            Stripe = VectorKit.Hex(0xe9b949),
            Hair = VectorKit.Hex(0xb8742e),
        };

        public Color32 Of(char c)
        {
            switch (c)
            {
                case 'k': return Outline;
                case 's': return Skin;
                case 'd': return SkinShade;
                case 'h': return Hair;
                case 'g': return LensLight;
                case 'b': return Lens;
                case 'w': return White;
                case 'r': return Jacket;
                case 'n': return Stripe;
                case 'p': return Pants;
                default: return new Color32(0, 0, 0, 0);
            }
        }
    }

    /// <summary>What the mascot is doing this frame. Fill it from the game state; Mascot.Apply turns it into limb angles.</summary>
    public struct MascotPose
    {
        public float X, FeetY;     // output pixels
        public int Side;           // +1 or -1: which way the punch goes
        public bool Walking;
        public float WalkPhase;    // radians; one step cycle per 2*pi
        public bool Air;
        public float Vy;
        public float Punch;        // 0..1 arm extension, negative when not punching
        public bool Hurt;
        public float Flash;        // 0..1 white flash on top
        public float Crouch;       // 0..1 landing squat
        public int Frame;          // for breathing and blinking
    }

    /// <summary>
    /// The channel mascot as separate pixel-art parts (head, torso, arms, legs) that are posed every frame.
    /// One dot of the art covers Cell x Cell output pixels. Use it in scenarios that render at PixelScale 1.
    /// </summary>
    public sealed class Mascot
    {
        public const float WidthDots = 46f, HeightDots = 85f;

        readonly Transform root;
        readonly Transform legL, legR, torso, armL, armR, head, sleeve, fist;
        readonly SpriteRenderer blink, flashHead, flashTorso, armLSr, armRSr, sleeveSr, fistSr;
        readonly float cell;
        readonly int seed;
        float snap = 1f;   // root position is rounded to this step (1 output pixel in 2D stages)
        float zStep;       // 3D stages: each layer sits this far in front of the one below

        public float Width => WidthDots * cell;
        public float Height => HeightDots * cell;

        public Mascot(LabContext ctx, string name, MascotLook look, int order, float cell = 2f, int seed = 0)
        {
            this.cell = cell;
            this.seed = seed;
            root = new GameObject(name).transform;
            root.SetParent(ctx.Root, false);
            root.localScale = new Vector3(cell, cell, 1f);

            Sprite legSprite = Make(ctx, MascotData.Leg, look, new Vector2(0.5f, 1f));
            legL = Part(name + "LegL", legSprite, order).transform;
            var legRSr = Part(name + "LegR", legSprite, order);
            legRSr.flipX = true;
            legR = legRSr.transform;

            torso = Part(name + "Torso", Make(ctx, MascotData.Torso, look, new Vector2(0.5f, 0f)), order + 1).transform;

            Sprite armSprite = Make(ctx, MascotData.Arm, look, new Vector2(0.5f, 1f - 3f / MascotData.Arm.Length));
            armLSr = Part(name + "ArmL", armSprite, order + 2);
            armRSr = Part(name + "ArmR", armSprite, order + 2);
            armRSr.flipX = true;
            armL = armLSr.transform;
            armR = armRSr.transform;

            head = Part(name + "Head", Make(ctx, MascotData.Head, look, new Vector2(0.5f, 0f)), order + 3).transform;
            blink = Part(name + "Blink", Make(ctx, MascotData.Blink, look, new Vector2(0.5f, 0f)), order + 4, head);

            sleeveSr = Part(name + "Sleeve", Make(ctx, MascotData.Sleeve, look, new Vector2(0f, 0.5f)), order + 4);
            fistSr = Part(name + "Fist", Make(ctx, MascotData.Fist, look, new Vector2(0f, 0.5f)), order + 5);
            sleeve = sleeveSr.transform;
            fist = fistSr.transform;

            flashHead = Part(name + "FlashHead", Make(ctx, MascotData.Head, null, new Vector2(0.5f, 0f)), order + 5, head);
            flashTorso = Part(name + "FlashTorso", Make(ctx, MascotData.Torso, null, new Vector2(0.5f, 0f)), order + 5, torso);
        }

        /// <summary>
        /// For an HD-2D stage: every part uses the given lit material, casts and receives shadows,
        /// and the layers are spread slightly in depth so they sort correctly with depth testing.
        /// </summary>
        public void UseInStage(Material lit, float z)
        {
            snap = cell;
            zStep = 0.004f;
            rootZ = z;
            foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                sr.sharedMaterial = lit;
                sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
                sr.receiveShadows = false; // the layers sit almost on top of each other and would shadow one another
            }
            blink.transform.localPosition = new Vector3(0f, 0f, -zStep * 0.5f);
            flashHead.transform.localPosition = flashTorso.transform.localPosition = new Vector3(0f, 0f, -zStep * 0.5f);
        }

        float rootZ;

        /// <summary>Depth of the figure in an HD-2D stage, for characters that also walk toward and away from the camera.</summary>
        public float StageZ { set => rootZ = value; }

        /// <summary>Leans the flat figure back by this many degrees, for stages seen from above.</summary>
        public float Tilt;

        /// <summary>Turns the flat figure around the vertical axis by this many degrees, for cameras that circle the stage.</summary>
        public float Yaw;

        public void Apply(MascotPose p)
        {
            root.localPosition = new Vector3(Mathf.Round(p.X / snap) * snap, Mathf.Round(p.FeetY / snap) * snap, rootZ);
            root.localRotation = Quaternion.Euler(Tilt, Yaw, p.Hurt ? p.Side * 9f : 0f);

            bool punching = p.Punch >= 0f;
            float swing = p.Walking && !p.Air ? Mathf.Sin(p.WalkPhase) : 0f;

            // Body height: breathing when idle, a bounce per step, a squat on landing.
            float bob = 0f;
            if (p.Air) bob = 0f;
            else if (p.Walking) bob = Mathf.Abs(Mathf.Cos(p.WalkPhase)) > 0.75f ? 1f : 0f;
            else if (!p.Hurt && !punching) bob = ((p.Frame + seed * 23) / 40) % 2 == 0 ? 0f : -1f;
            bob -= Mathf.Round(p.Crouch * 3f);

            float legLRot = 30f * swing, legRRot = -30f * swing;
            float armLRot = -26f * swing, armRRot = 26f * swing;
            float lean = 0f;

            if (p.Air)
            {
                legLRot = -16f; legRRot = 16f;
                float up = p.Vy > 0f ? 150f : 75f;
                armLRot = -up; armRRot = up;
            }
            else if (p.Crouch > 0f)
            {
                legLRot = -14f * p.Crouch; legRRot = 14f * p.Crouch;
                armLRot = -30f * p.Crouch; armRRot = 30f * p.Crouch;
            }
            if (p.Hurt)
            {
                armLRot = -125f; armRRot = 125f;
                legLRot = -10f; legRRot = 10f;
            }
            if (punching)
            {
                lean = p.Side * (1f + Mathf.Round(p.Punch * 2f));
                if (p.Side > 0) armLRot = -35f; else armRRot = 35f; // the other arm pulls back
            }

            legL.localPosition = new Vector3(-6f, 12f, 0f);
            legR.localPosition = new Vector3(6f, 12f, 0f);
            legL.localRotation = Quaternion.Euler(0f, 0f, legLRot);
            legR.localRotation = Quaternion.Euler(0f, 0f, legRRot);

            torso.localPosition = new Vector3(Mathf.Round(lean * 0.5f), 10f + bob, -zStep);
            head.localPosition = new Vector3(lean, 37f + bob, -3f * zStep);
            head.localRotation = Quaternion.Euler(0f, 0f, p.Hurt ? p.Side * 6f : -4f * swing);

            float shoulderY = 31f + bob;
            armL.localPosition = new Vector3(-14f + lean * 0.5f, shoulderY, -2f * zStep);
            armR.localPosition = new Vector3(14f + lean * 0.5f, shoulderY, -2f * zStep);
            armL.localRotation = Quaternion.Euler(0f, 0f, armLRot);
            armR.localRotation = Quaternion.Euler(0f, 0f, armRRot);

            // The punch is a stretchy sleeve with a fist at the end; it replaces the arm on that side.
            armLSr.enabled = !(punching && p.Side < 0);
            armRSr.enabled = !(punching && p.Side > 0);
            sleeveSr.enabled = fistSr.enabled = punching;
            if (punching)
            {
                float len = Mathf.Round(8f + 53f * Mathf.Clamp01(p.Punch));
                float x0 = p.Side * 10f + lean * 0.5f, y = 30f + bob;
                sleeve.localPosition = new Vector3(x0, y, -4f * zStep);
                sleeve.localScale = new Vector3(p.Side * len / MascotData.Sleeve[0].Length, 1f, 1f);
                fist.localPosition = new Vector3(x0 + p.Side * len, y, -5f * zStep);
                fist.localScale = new Vector3(p.Side, 1f, 1f);
            }

            int t = (p.Frame + seed * 67) % 170;
            blink.enabled = !p.Hurt && t < 7;

            var flash = new Color(1f, 1f, 1f, Mathf.Clamp01(p.Flash));
            flashHead.enabled = flashTorso.enabled = p.Flash > 0f;
            flashHead.color = flashTorso.color = flash;
        }

        SpriteRenderer Part(string name, Sprite sprite, int order, Transform parent = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : root, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            return sr;
        }

        /// <summary>Builds a sprite from palette rows. A null look gives a white silhouette (used for the hit flash).</summary>
        static Sprite Make(LabContext ctx, string[] rows, MascotLook look, Vector2 pivot)
        {
            int h = rows.Length, w = rows[0].Length;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                string row = rows[h - 1 - y]; // rows are written top to bottom
                for (int x = 0; x < w; x++)
                {
                    char c = row[x];
                    px[y * w + x] = c == '.' ? new Color32(0, 0, 0, 0)
                        : look != null ? look.Of(c) : new Color32(255, 255, 255, 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            ctx.Own(tex);
            var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), pivot, 1f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return ctx.Own(sprite);
        }
    }
}
