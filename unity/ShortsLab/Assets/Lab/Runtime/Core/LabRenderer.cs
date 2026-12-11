using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab
{
    /// <summary>
    /// List of debug overlays (hitboxes etc.). Add them in world coordinates and they are drawn as thin lines over the high-res image.
    /// Unlike the pixel art, the lines are drawn at 1080×1920 so they stay crisp.
    /// </summary>
    public sealed class DebugDraw
    {
        public struct Item
        {
            public Rect Rect;
            public Color Color;
            public bool Fill;
        }

        public readonly List<Item> Items = new List<Item>();

        public void Box(Rect r, Color c) => Items.Add(new Item { Rect = r, Color = c, Fill = false });

        public void Fill(Rect r, Color c) => Items.Add(new Item { Rect = r, Color = c, Fill = true });

        /// <summary>Translucent fill + outline.</summary>
        public void Zone(Rect r, Color c, float fillAlpha = 0.35f)
        {
            Fill(r, new Color(c.r, c.g, c.b, fillAlpha));
            Box(r, c);
        }

        public void Clear() => Items.Clear();
    }

    /// <summary>
    /// 1) The game camera renders to a low-res texture (e.g. 72×128).
    /// 2) It is point-filtered up by an integer factor into a 1080×1920 texture (pixel-perfect).
    /// 3) Debug overlays are drawn on top at high resolution.
    /// Both recording and on-screen display use the final High texture.
    /// </summary>
    public sealed class LabRenderer : IDisposable
    {
        const float OverlayLineWidth = 4f; // high-res pixels

        public readonly RenderTexture Low;
        public readonly RenderTexture High;
        readonly Camera camera;
        readonly Material lineMaterial;
        readonly int scale, lowWidth, lowHeight;
        readonly bool stage3D;
        readonly Material post;
        readonly Shader depthShader;
        readonly RenderTexture depth;

        /// <summary>Post settings of a 3D stage (null for the 2D pixel pipeline).</summary>
        public readonly Hd2dLook Look;

        public LabRenderer(Camera cam, int pixelScale, bool stage3D = false)
        {
            camera = cam;
            this.stage3D = stage3D;
            lineMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
            lineMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            lineMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            lineMaterial.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            lineMaterial.SetInt("_ZWrite", 0);
            lineMaterial.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);

            if (stage3D)
            {
                // HD-2D: render the 3D scene once at full size into an HDR target (alpha = depth), then post-process.
                scale = 1;
                lowWidth = LabConst.OutWidth;
                lowHeight = LabConst.OutHeight;
                Look = new Hd2dLook();
                Low = new RenderTexture(lowWidth, lowHeight, 24, RenderTextureFormat.ARGBHalf)
                {
                    filterMode = FilterMode.Bilinear,
                    antiAliasing = 4,
                    name = "LabScene",
                };
                High = new RenderTexture(LabConst.OutWidth, LabConst.OutHeight, 0, RenderTextureFormat.ARGB32)
                {
                    filterMode = FilterMode.Bilinear,
                    name = "LabHigh",
                };
                Low.Create();
                High.Create();
                post = new Material(Resources.Load<Shader>("Hd2d/Hd2dPost")) { hideFlags = HideFlags.HideAndDontSave };
                depthShader = Resources.Load<Shader>("Hd2d/Hd2dDepth");
                depth = new RenderTexture(lowWidth, lowHeight, 24, RenderTextureFormat.RFloat)
                {
                    filterMode = FilterMode.Bilinear,
                    name = "LabDepth",
                };
                depth.Create();

                camera.enabled = false;
                camera.orthographic = false;
                camera.fieldOfView = 40f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.nearClipPlane = 0.3f;
                camera.farClipPlane = 200f;
                camera.allowHDR = true;
                camera.allowMSAA = true;
                camera.targetTexture = Low;

                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
                QualitySettings.shadowDistance = 45f;
                QualitySettings.shadowCascades = 2;
                QualitySettings.shadowProjection = ShadowProjection.StableFit;
                QualitySettings.pixelLightCount = 6;
                return;
            }

            scale = pixelScale;
            lowWidth = LabConst.OutWidth / scale;
            lowHeight = LabConst.OutHeight / scale;
            Low = new RenderTexture(lowWidth, lowHeight, 24, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Point,
                name = "LabLow",
            };
            High = new RenderTexture(LabConst.OutWidth, LabConst.OutHeight, 0, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Point,
                name = "LabHigh",
            };
            Low.Create();
            High.Create();

            camera.enabled = false; // no auto-rendering; we call Render() ourselves
            camera.orthographic = true;
            camera.orthographicSize = lowHeight / 2f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 1000f;
            camera.targetTexture = Low;
        }

        void Render3D(Color background, DebugDraw overlay)
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Look.Ambient;
            RenderSettings.fog = false; // fog is added in the post pass from the stored depth

            // Depth pass first, then the lit scene.
            camera.targetTexture = depth;
            camera.backgroundColor = Color.white; // 1 = far away
            camera.RenderWithShader(depthShader, "RenderType");

            camera.targetTexture = Low;
            camera.backgroundColor = background;
            camera.Render();
            post.SetTexture("_DepthTex", depth);

            int hw = LabConst.OutWidth / 2, hh = LabConst.OutHeight / 2;
            var fmt = RenderTextureFormat.ARGBHalf;
            var half = RenderTexture.GetTemporary(hw, hh, 0, fmt);
            var tmp = RenderTexture.GetTemporary(hw, hh, 0, fmt);
            var small = RenderTexture.GetTemporary(hw, hh, 0, fmt);
            var qtmp = RenderTexture.GetTemporary(hw / 2, hh / 2, 0, fmt);
            var big = RenderTexture.GetTemporary(hw / 2, hh / 2, 0, fmt);
            var bloomA = RenderTexture.GetTemporary(hw / 2, hh / 2, 0, fmt);
            var bloomB = RenderTexture.GetTemporary(hw / 2, hh / 2, 0, fmt);
            foreach (var rt in new[] { half, tmp, small, qtmp, big, bloomA, bloomB }) rt.filterMode = FilterMode.Bilinear;

            post.SetVector("_Dof", new Vector4(Look.FocusDistance, Look.FocusRange, Look.FocusFalloff, Look.BlurStrength));
            post.SetVector("_BloomParams", new Vector4(Look.BloomThreshold, Look.BloomIntensity, 0f, 0f));
            post.SetColor("_FogColor", Look.FogColor);
            post.SetVector("_FogParams", new Vector4(Look.FogStart, Look.FogEnd, Look.FogMax, 0f));
            post.SetVector("_Grade", new Vector4(Look.Vignette, Look.Contrast, Look.Saturation, Look.Exposure));
            post.SetColor("_Tint", Look.Tint);

            // Depth of field: a small blur at half size and a wide one at quarter size.
            Graphics.Blit(Low, half, post, 0);
            Blur(half, tmp, small, 1.3f);
            Blur(small, qtmp, big, 1.6f);
            Blur(big, qtmp, big, 2.4f);

            // Bloom at quarter size.
            Graphics.Blit(Low, bloomA, post, 2);
            Blur(bloomA, bloomB, bloomA, 1.5f);
            Blur(bloomA, bloomB, bloomA, 3f);

            post.SetTexture("_BlurSmall", small);
            post.SetTexture("_BlurBig", big);
            post.SetTexture("_Bloom", bloomA);
            Graphics.Blit(Low, High, post, 3);

            foreach (var rt in new[] { half, tmp, small, qtmp, big, bloomA, bloomB }) RenderTexture.ReleaseTemporary(rt);

            if (overlay != null && overlay.Items.Count > 0) DrawItems(overlay, 1f, 0f, 0f);
        }

        // Separable blur: src -> tmp (horizontal) -> dst (vertical). tmp and dst must have the same size.
        void Blur(RenderTexture src, RenderTexture tmp, RenderTexture dst, float spread)
        {
            post.SetVector("_Dir", new Vector4(spread / tmp.width, 0f, 0f, 0f));
            Graphics.Blit(src, tmp, post, 1);
            post.SetVector("_Dir", new Vector4(0f, spread / dst.height, 0f, 0f));
            Graphics.Blit(tmp, dst, post, 1);
        }

        public void Render(Vector2 center, Color background, DebugDraw overlay)
        {
            if (stage3D) { Render3D(background, overlay); return; }

            // Snap the camera so the bottom-left corner of the view lands on a whole pixel.
            float halfW = lowWidth / 2f;
            float halfH = lowHeight / 2f;
            float originX = Mathf.Round(center.x - halfW);
            float originY = Mathf.Round(center.y - halfH);
            camera.transform.position = new Vector3(originX + halfW, originY + halfH, -100f);
            camera.backgroundColor = background;
            camera.Render();

            Graphics.Blit(Low, High);

            if (overlay == null || overlay.Items.Count == 0) return;
            DrawItems(overlay, scale, originX, originY);
        }

        void DrawItems(DebugDraw overlay, float s, float originX, float originY)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = High;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, LabConst.OutWidth, 0, LabConst.OutHeight);
            lineMaterial.SetPass(0);
            GL.Begin(GL.QUADS);
            foreach (var item in overlay.Items)
            {
                float x0 = (item.Rect.xMin - originX) * s;
                float y0 = (item.Rect.yMin - originY) * s;
                float x1 = (item.Rect.xMax - originX) * s;
                float y1 = (item.Rect.yMax - originY) * s;
                GL.Color(item.Color);
                if (item.Fill)
                {
                    Quad(x0, y0, x1, y1);
                }
                else
                {
                    float t = OverlayLineWidth;
                    Quad(x0, y0, x1, y0 + t);         // bottom
                    Quad(x0, y1 - t, x1, y1);         // top
                    Quad(x0, y0 + t, x0 + t, y1 - t); // left
                    Quad(x1 - t, y0 + t, x1, y1 - t); // right
                }
            }
            GL.End();
            GL.PopMatrix();
            RenderTexture.active = prev;
        }

        static void Quad(float x0, float y0, float x1, float y1)
        {
            GL.Vertex3(x0, y0, 0);
            GL.Vertex3(x0, y1, 0);
            GL.Vertex3(x1, y1, 0);
            GL.Vertex3(x1, y0, 0);
        }

        public void Dispose()
        {
            camera.targetTexture = null;
            Low.Release();
            High.Release();
            LabUtil.Destroy(Low);
            LabUtil.Destroy(High);
            LabUtil.Destroy(lineMaterial);
            LabUtil.Destroy(post);
            if (depth != null) { depth.Release(); LabUtil.Destroy(depth); }
        }
    }
}
