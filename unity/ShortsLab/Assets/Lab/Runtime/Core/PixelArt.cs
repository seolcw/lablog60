using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab
{
    /// <summary>
    /// Placeholder pixel-art helper. Builds sprites from string arrays ('.' is transparent).
    /// Once the mascot is finished in Aseprite, these are replaced by exported PNGs.
    /// The pivot defaults to bottom-center (0.5, 0); keep widths even so pixels don't end up half a pixel off.
    /// </summary>
    public static class PixelArt
    {
        public static readonly Vector2 PivotFeet = new Vector2(0.5f, 0f);

        public static Texture2D TextureFromRows(string[] rows, IReadOnlyDictionary<char, Color32> palette, bool silhouette = false)
        {
            int h = rows.Length;
            int w = rows[0].Length;
            var tex = NewTexture(w, h);
            var pixels = new Color32[w * h];
            var white = new Color32(255, 255, 255, 255);
            for (int y = 0; y < h; y++)
            {
                string row = rows[h - 1 - y]; // the first string is the top row of the image
                if (row.Length != w) Debug.LogError($"PixelArt: row {y} is {row.Length} wide, expected {w}");
                for (int x = 0; x < w && x < row.Length; x++)
                {
                    char c = row[x];
                    if (c != '.' && palette.TryGetValue(c, out var col))
                        pixels[y * w + x] = silhouette ? white : col;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        public static Texture2D SolidTexture(int w, int h, Color32 color)
        {
            var tex = NewTexture(w, h);
            var pixels = new Color32[w * h];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = color;
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>Ground strip: grass on top, dirt below.</summary>
        public static Texture2D GroundTexture(int w, int h) =>
            GroundTexture(w, h, LabPalette.GrassLight, LabPalette.Grass, LabPalette.Dirt, LabPalette.DirtDark);

        /// <summary>Ground strip with a custom look: 1 px top line, 2 px edge, then body with specks.</summary>
        public static Texture2D GroundTexture(int w, int h, Color32 top, Color32 edge, Color32 body, Color32 speck)
        {
            var tex = NewTexture(w, h);
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                int fromTop = h - 1 - y;
                for (int x = 0; x < w; x++)
                {
                    Color32 c;
                    if (fromTop == 0) c = top;
                    else if (fromTop <= 2) c = edge;
                    else if ((x * 7 + y * 13) % 11 == 0) c = speck;
                    else c = body;
                    pixels[y * w + x] = c;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        public static Sprite ToSprite(Texture2D tex, Vector2 pivot) =>
            Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, 1f, 0, SpriteMeshType.FullRect);

        static Texture2D NewTexture(int w, int h) =>
            new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
    }

    /// <summary>Placeholder palette. Once the channel's brand colors are decided, this is the only place to change.</summary>
    public static class LabPalette
    {
        public static readonly Color32 Background = new Color32(0x1d, 0x23, 0x33, 255);
        public static readonly Color32 Outline = new Color32(0x1a, 0x1c, 0x2c, 255);
        public static readonly Color32 Mascot = new Color32(0xf4, 0xa2, 0x61, 255);
        public static readonly Color32 MascotShade = new Color32(0xc8, 0x76, 0x3c, 255);
        public static readonly Color32 Eye = new Color32(0x1a, 0x1c, 0x2c, 255);
        public static readonly Color32 White = new Color32(0xf4, 0xf4, 0xf4, 255);
        public static readonly Color32 Sand = new Color32(0xd9, 0xb9, 0x7c, 255);
        public static readonly Color32 Rope = new Color32(0x8a, 0x5a, 0x34, 255);
        public static readonly Color32 Post = new Color32(0x5d, 0x40, 0x37, 255);
        public static readonly Color32 Grass = new Color32(0x3e, 0x7a, 0x3a, 255);
        public static readonly Color32 GrassLight = new Color32(0x6f, 0xb0, 0x52, 255);
        public static readonly Color32 Dirt = new Color32(0x6b, 0x4a, 0x2f, 255);
        public static readonly Color32 DirtDark = new Color32(0x55, 0x3a, 0x25, 255);
        public static readonly Color32 Spark = new Color32(0xff, 0xe0, 0x7a, 255);

        public static readonly Color HitboxColor = new Color(1f, 0.25f, 0.3f, 1f);
        public static readonly Color HurtboxColor = new Color(0.3f, 1f, 0.45f, 1f);

        /// <summary>Characters shared by the sprite strings.</summary>
        public static readonly Dictionary<char, Color32> Chars = new Dictionary<char, Color32>
        {
            { 'k', Outline },
            { 'b', Mascot },
            { 'd', MascotShade },
            { 'e', Eye },
            { 'w', White },
            { 's', Sand },
            { 'r', Rope },
            { 'p', Post },
            { 'y', Spark },
        };
    }
}
