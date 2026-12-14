using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab
{
    /// <summary>
    /// Shared environment for scenarios: input, tuning values, camera position, and object factories.
    /// Objects and textures created here are all cleaned up when the session ends.
    /// </summary>
    public sealed class LabContext
    {
        public readonly Transform Root;
        public readonly LabInput Input = new LabInput();
        public readonly LabParams Params;

        /// <summary>Number of fixed frames simulated so far (starts at 0).</summary>
        public int Frame;

        /// <summary>Upscale factor and low-res screen size in pixels.</summary>
        public readonly int Scale;
        public readonly int Width;
        public readonly int Height;

        /// <summary>Point the camera looks at (world = low-res pixel coordinates). Defaults to the screen center.</summary>
        public Vector2 CameraCenter;

        /// <summary>Temporary camera offset, e.g. screen shake.</summary>
        public Vector2 CameraOffset;

        public Color Background = LabPalette.Background;

        /// <summary>The session camera. Only 3D stages (Scenario.Stage3D) should move it.</summary>
        public Camera Camera;

        /// <summary>Post-processing settings of a 3D stage; null otherwise.</summary>
        public Hd2dLook Look;

        /// <summary>The hitbox overlay switch. 3D stages draw their own boxes, so they read it here.</summary>
        public bool ShowDebug = true;

        readonly List<Object> owned = new List<Object>();

        public LabContext(Transform root, LabParams parameters, int scale)
        {
            Root = root;
            Params = parameters ?? new LabParams();
            Scale = scale;
            Width = LabConst.OutWidth / scale;
            Height = LabConst.OutHeight / scale;
            CameraCenter = new Vector2(Width / 2f, Height / 2f);
        }

        public Sprite SpriteFromRows(string[] rows, bool silhouette = false) =>
            Own(PixelArt.ToSprite(Own(PixelArt.TextureFromRows(rows, LabPalette.Chars, silhouette)), PixelArt.PivotFeet));

        public Sprite SolidSprite(int w, int h, Color32 color) =>
            Own(PixelArt.ToSprite(Own(PixelArt.SolidTexture(w, h, color)), PixelArt.PivotFeet));

        public Sprite GroundSprite(int w, int h) =>
            Own(PixelArt.ToSprite(Own(PixelArt.GroundTexture(w, h)), PixelArt.PivotFeet));

        public Sprite GroundSprite(int w, int h, Color32 top, Color32 edge, Color32 body, Color32 speck) =>
            Own(PixelArt.ToSprite(Own(PixelArt.GroundTexture(w, h, top, edge, body, speck)), PixelArt.PivotFeet));

        public SpriteRenderer SpawnSprite(string name, Sprite sprite, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Root, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            return sr;
        }

        public Actor SpawnActor(string name, Sprite sprite, int order, Vector2 pos) =>
            new Actor(SpawnSprite(name, sprite, order)) { Pos = pos };

        public T Own<T>(T obj) where T : Object
        {
            owned.Add(obj);
            return obj;
        }

        internal void DisposeOwned()
        {
            foreach (var o in owned) LabUtil.Destroy(o);
            owned.Clear();
        }
    }

    /// <summary>
    /// A single visible object. Logic runs on float coordinates (Pos);
    /// they are rounded to whole pixels only when drawing, so the pixel art doesn't shimmer.
    /// </summary>
    public sealed class Actor
    {
        public Vector2 Pos;
        public Vector2 VisualOffset;
        public float Angle;
        public bool FacingLeft;
        public readonly SpriteRenderer Sr;

        public Actor(SpriteRenderer sr) { Sr = sr; }

        public bool Visible
        {
            get => Sr.enabled;
            set => Sr.enabled = value;
        }

        public void Sync()
        {
            var p = Pos + VisualOffset;
            Sr.transform.localPosition = new Vector3(Mathf.Round(p.x), Mathf.Round(p.y), 0f);
            Sr.transform.localRotation = Quaternion.Euler(0f, 0f, Angle);
            Sr.flipX = FacingLeft;
        }
    }

    public static class LabUtil
    {
        public static void Destroy(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
