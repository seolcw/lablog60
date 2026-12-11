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

        public LabRenderer(Camera cam, int pixelScale)
        {
            camera = cam;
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

            lineMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
            lineMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            lineMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            lineMaterial.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            lineMaterial.SetInt("_ZWrite", 0);
            lineMaterial.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
        }

        public void Render(Vector2 center, Color background, DebugDraw overlay)
        {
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

            var prev = RenderTexture.active;
            RenderTexture.active = High;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, LabConst.OutWidth, 0, LabConst.OutHeight);
            lineMaterial.SetPass(0);
            GL.Begin(GL.QUADS);
            float s = scale;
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
        }
    }
}
