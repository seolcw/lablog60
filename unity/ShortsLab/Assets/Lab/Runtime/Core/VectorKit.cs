using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab
{
    /// <summary>
    /// Smooth flat shapes and text for scenarios that render at full resolution (PixelScale 1).
    /// Shapes are 9-sliced sprites cut from a small anti-aliased rounded square, so any size keeps crisp round corners.
    /// Everything created here is owned by the LabContext and cleaned up with the session.
    /// </summary>
    public sealed class VectorKit
    {
        readonly LabContext ctx;
        readonly Dictionary<int, Sprite> filled = new Dictionary<int, Sprite>();
        readonly Dictionary<long, Sprite> rings = new Dictionary<long, Sprite>();
        Font font;

        public VectorKit(LabContext ctx) { this.ctx = ctx; }

        public static Color32 Hex(uint rgb, byte a = 255) =>
            new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, a);

        /// <summary>Filled rounded rectangle centered on its transform. Radius 0 gives a plain rectangle.</summary>
        public Shape Rect(string name, int order, float w, float h, float radius, Color color, Transform parent = null)
        {
            int r = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(radius, Mathf.Min(w, h) / 2f)));
            if (!filled.TryGetValue(r, out var sprite))
                filled[r] = sprite = MakeSprite(r, 0);
            return Spawn(name, order, sprite, w, h, color, parent);
        }

        public Shape Circle(string name, int order, float radius, Color color, Transform parent = null) =>
            Rect(name, order, radius * 2f, radius * 2f, radius, color, parent);

        /// <summary>Outline only, drawn inside the given size.</summary>
        public Shape Ring(string name, int order, float w, float h, float radius, int thickness, Color color, Transform parent = null)
        {
            int r = Mathf.Max(thickness + 1, Mathf.FloorToInt(Mathf.Min(radius, Mathf.Min(w, h) / 2f)));
            long key = ((long)r << 16) | (uint)thickness;
            if (!rings.TryGetValue(key, out var sprite))
                rings[key] = sprite = MakeSprite(r, thickness);
            return Spawn(name, order, sprite, w, h, color, parent);
        }

        public TextMesh Text(string name, int order, int size, Color color, string text,
            TextAnchor anchor = TextAnchor.MiddleCenter, bool bold = false, Transform parent = null)
        {
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : ctx.Root, false);
            var tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.fontSize = size;
            tm.characterSize = 10f; // 1 world unit = 1 output pixel, so glyphs are drawn 1:1
            tm.anchor = anchor;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            tm.color = color;
            tm.text = text;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = font.material;
            mr.sortingOrder = order;
            return tm;
        }

        Shape Spawn(string name, int order, Sprite sprite, float w, float h, Color color, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : ctx.Root, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = new Vector2(w, h);
            sr.color = color;
            sr.sortingOrder = order;
            return new Shape(sr);
        }

        Sprite MakeSprite(int r, int thickness)
        {
            int size = 2 * r + 2;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var px = new Color32[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Signed distance to a rounded square: negative inside, positive outside.
                    float qx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - (half - r), 0f);
                    float qy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - (half - r), 0f);
                    float inner = Mathf.Max(Mathf.Abs(x + 0.5f - half), Mathf.Abs(y + 0.5f - half)) - half;
                    float d = r > 0 ? Mathf.Sqrt(qx * qx + qy * qy) - r : inner;
                    if (r > 0 && qx == 0f && qy == 0f) d = inner;
                    float a = Mathf.Clamp01(0.5f - d);
                    if (thickness > 0) a *= Mathf.Clamp01(0.5f + d + thickness);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            ctx.Own(tex);
            float b = Mathf.Max(r, thickness);
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 1f, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return ctx.Own(sprite);
        }
    }

    /// <summary>One flat shape. Position is its center, in output pixels from the bottom-left corner.</summary>
    public sealed class Shape
    {
        public readonly SpriteRenderer Sr;
        public Shape(SpriteRenderer sr) { Sr = sr; }

        public Shape At(float x, float y)
        {
            Sr.transform.localPosition = new Vector3(Mathf.Round(x), Mathf.Round(y), 0f);
            return this;
        }

        public Shape Size(float w, float h)
        {
            Sr.size = new Vector2(Mathf.Max(w, 2f), Mathf.Max(h, 2f));
            return this;
        }

        public Shape Scale(float s) { Sr.transform.localScale = new Vector3(s, s, 1f); return this; }
        public Shape Tint(Color c) { Sr.color = c; return this; }
        public Shape Turn(float degrees) { Sr.transform.localRotation = Quaternion.Euler(0f, 0f, degrees); return this; }
        public bool Visible { get => Sr.enabled; set => Sr.enabled = value; }
    }
}
