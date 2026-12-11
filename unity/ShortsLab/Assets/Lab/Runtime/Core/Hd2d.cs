using UnityEngine;

namespace ShortsLab
{
    /// <summary>Post-processing and ambient settings of an HD-2D stage. Distances are world units from the camera.</summary>
    public sealed class Hd2dLook
    {
        public float FocusDistance = 12.7f; // what is this far away is sharp
        public float FocusRange = 1.2f;     // stays sharp this far in front of and behind the focus
        public float FocusFalloff = 7f;     // distance over which the blur grows to full
        public float BlurStrength = 1f;

        public float BloomThreshold = 0.82f;
        public float BloomIntensity = 0.9f;

        public Color FogColor = new Color(0.22f, 0.25f, 0.45f);
        public float FogStart = 16f, FogEnd = 70f, FogMax = 0.6f;

        public float Vignette = 0.9f;
        public float Contrast = 1.06f;
        public float Saturation = 1.1f;
        public float Exposure = 1f;
        public Color Tint = Color.white;

        public Color Ambient = new Color(0.2f, 0.22f, 0.36f);
    }

    /// <summary>
    /// Builds an HD-2D stage: textured boxes, upright pixel-art cards, glows and lights.
    /// One texel of every texture covers Dot world units, so sprites and scenery share the same pixel size.
    /// </summary>
    public sealed class Hd2dKit
    {
        public const float Dot = 0.02f;

        readonly LabContext ctx;
        readonly Shader lit, unlit, glow;
        Texture2D white;

        public Hd2dKit(LabContext ctx)
        {
            this.ctx = ctx;
            lit = Resources.Load<Shader>("Hd2d/Hd2dLit");
            unlit = Resources.Load<Shader>("Hd2d/Hd2dUnlit");
            glow = Resources.Load<Shader>("Hd2d/Hd2dGlow");
        }

        public Texture2D White => white != null ? white : white = new PixelPaint(2, 2).Fill(new Color32(255, 255, 255, 255)).ToTexture(ctx);

        public Material Lit(Texture2D tex, bool sprite = false)
        {
            var m = ctx.Own(new Material(lit) { hideFlags = HideFlags.HideAndDontSave });
            m.mainTexture = tex;
            m.SetFloat("_SpriteNormal", sprite ? 1f : 0f);
            return m;
        }

        public Material Emissive(Texture2D tex, Color emission)
        {
            var m = Lit(tex);
            m.SetColor("_Emission", emission);
            return m;
        }

        public Material Unlit(Texture2D tex, Color color)
        {
            var m = ctx.Own(new Material(unlit) { hideFlags = HideFlags.HideAndDontSave });
            m.mainTexture = tex;
            m.SetColor("_Color", color);
            return m;
        }

        public Material Glow(Texture2D tex, Color color)
        {
            var m = ctx.Own(new Material(glow) { hideFlags = HideFlags.HideAndDontSave });
            m.mainTexture = tex;
            m.SetColor("_Color", color);
            return m;
        }

        /// <summary>Axis-aligned box. The texture repeats at the shared texel size on every face.</summary>
        public MeshRenderer Box(string name, Vector3 min, Vector3 max, Material mat, bool shadows = true)
        {
            var tex = mat.mainTexture;
            float su = 1f / (tex.width * Dot), sv = 1f / (tex.height * Dot);
            var v = new Vector3[20];
            var n = new Vector3[20];
            var uv = new Vector2[20];
            var tri = new int[30];
            int vi = 0, ti = 0;

            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, System.Func<Vector3, Vector2> map)
            {
                v[vi] = a; v[vi + 1] = b; v[vi + 2] = c; v[vi + 3] = d;
                for (int k = 0; k < 4; k++) { n[vi + k] = normal; uv[vi + k] = map(v[vi + k]); }
                tri[ti++] = vi; tri[ti++] = vi + 1; tri[ti++] = vi + 2;
                tri[ti++] = vi; tri[ti++] = vi + 2; tri[ti++] = vi + 3;
                vi += 4;
            }

            Vector2 Front(Vector3 p) => new Vector2(p.x * su, p.y * sv);
            Vector2 Side(Vector3 p) => new Vector2(p.z * su, p.y * sv);
            Vector2 Top(Vector3 p) => new Vector2(p.x * su, p.z * sv);

            // front (-z), back (+z), left, right, top. The bottom is never seen.
            Face(new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z), Vector3.back, Front);
            Face(new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.forward, Front);
            Face(new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z), new Vector3(min.x, min.y, min.z), Vector3.left, Side);
            Face(new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z), Vector3.right, Side);
            Face(new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.up, Top);

            var mesh = ctx.Own(new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave });
            mesh.vertices = v;
            mesh.normals = n;
            mesh.uv = uv;
            mesh.triangles = tri;
            mesh.RecalculateBounds();
            return Spawn(name, mesh, mat, Vector3.zero, shadows);
        }

        /// <summary>Upright card facing the camera side (-z). Position is its bottom center.</summary>
        public MeshRenderer Card(string name, Material mat, float width, float height, Vector3 bottomCenter, bool shadows = true)
        {
            var mesh = ctx.Own(new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave });
            float hw = width / 2f;
            mesh.vertices = new[] { new Vector3(-hw, 0f, 0f), new Vector3(-hw, height, 0f), new Vector3(hw, height, 0f), new Vector3(hw, 0f, 0f) };
            mesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            return Spawn(name, mesh, mat, bottomCenter, shadows);
        }

        /// <summary>Card sized from its texture at the shared texel size.</summary>
        public MeshRenderer Sprite(string name, Material mat, Vector3 bottomCenter, bool shadows = true, float scale = 1f)
        {
            var tex = mat.mainTexture;
            return Card(name, mat, tex.width * Dot * scale, tex.height * Dot * scale, bottomCenter, shadows);
        }

        MeshRenderer Spawn(string name, Mesh mesh, Material mat, Vector3 pos, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(ctx.Root, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.TwoSided : UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            return mr;
        }

        public Light Sun(Vector3 direction, Color color, float intensity)
        {
            var l = NewLight("Sun", LightType.Directional, color, intensity);
            l.transform.rotation = Quaternion.LookRotation(direction.normalized);
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.85f;
            l.shadowBias = 0.03f;
            l.shadowNormalBias = 0.2f;
            return l;
        }

        public Light Point(string name, Vector3 pos, Color color, float intensity, float range, bool shadows = false)
        {
            var l = NewLight(name, LightType.Point, color, intensity);
            l.transform.localPosition = pos;
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowBias = 0.03f;
            return l;
        }

        Light NewLight(string name, LightType type, Color color, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(ctx.Root, false);
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = color;
            l.intensity = intensity;
            l.renderMode = LightRenderMode.ForcePixel;
            return l;
        }
    }

    /// <summary>Tiny pixel painter for textures made in code. Row 0 is the bottom row.</summary>
    public sealed class PixelPaint
    {
        public readonly int W, H;
        public readonly Color32[] Px;

        public PixelPaint(int w, int h)
        {
            W = w;
            H = h;
            Px = new Color32[w * h];
        }

        public static Color32 Rgb(int r, int g, int b) => new Color32((byte)r, (byte)g, (byte)b, 255);

        public static Color32 Shade(Color32 c, float k) => new Color32(
            (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * k), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * k), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * k), 0, 255), c.a);

        public bool Inside(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
        public bool Solid(int x, int y) => Inside(x, y) && Px[y * W + x].a > 0;
        public Color32 Get(int x, int y) => Px[y * W + x];

        public void Set(int x, int y, Color32 c)
        {
            if (Inside(x, y)) Px[y * W + x] = c;
        }

        /// <summary>Like Set, but the coordinates wrap around (for tiling textures).</summary>
        public void SetWrap(int x, int y, Color32 c) => Px[((y % H + H) % H) * W + ((x % W + W) % W)] = c;

        public PixelPaint Fill(Color32 c)
        {
            for (int i = 0; i < Px.Length; i++) Px[i] = c;
            return this;
        }

        public void Rect(int x, int y, int w, int h, Color32 c)
        {
            for (int yy = y; yy < y + h; yy++)
                for (int xx = x; xx < x + w; xx++)
                    Set(xx, yy, c);
        }

        public void Ellipse(float cx, float cy, float rx, float ry, Color32 c)
        {
            for (int y = Mathf.FloorToInt(cy - ry); y <= Mathf.CeilToInt(cy + ry); y++)
                for (int x = Mathf.FloorToInt(cx - rx); x <= Mathf.CeilToInt(cx + rx); x++)
                {
                    float dx = (x + 0.5f - cx) / rx, dy = (y + 0.5f - cy) / ry;
                    if (dx * dx + dy * dy <= 1f) Set(x, y, c);
                }
        }

        public void Line(int x0, int y0, int x1, int y1, Color32 c, int thickness = 1)
        {
            int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), 1);
            for (int i = 0; i <= steps; i++)
            {
                int x = Mathf.RoundToInt(Mathf.Lerp(x0, x1, i / (float)steps));
                int y = Mathf.RoundToInt(Mathf.Lerp(y0, y1, i / (float)steps));
                Rect(x, y, thickness, 1, c);
            }
        }

        /// <summary>Recolors every solid texel through a function of its position and color.</summary>
        public void Map(System.Func<int, int, Color32, Color32> f)
        {
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (Px[y * W + x].a > 0) Px[y * W + x] = f(x, y, Px[y * W + x]);
        }

        /// <summary>Draws a one-texel outline around everything painted so far.</summary>
        public void Outline(Color32 c)
        {
            var edge = new System.Collections.Generic.List<int>();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (!Solid(x, y) && (Solid(x - 1, y) || Solid(x + 1, y) || Solid(x, y - 1) || Solid(x, y + 1)))
                        edge.Add(y * W + x);
            foreach (int i in edge) Px[i] = c;
        }

        public Texture2D ToTexture(LabContext ctx, bool smooth = false, bool repeat = false)
        {
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false)
            {
                filterMode = smooth ? FilterMode.Bilinear : FilterMode.Point,
                wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixels32(Px);
            tex.Apply(false, false);
            return ctx.Own(tex);
        }
    }
}
