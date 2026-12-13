using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// Camera window (dead zone) from Itay Keren's "Scroll Back" (GDC 2015).
    /// The camera keeps still while its target stays inside a box around the middle of the view,
    /// and moves only as far as needed when the target pushes one of the box's edges.
    /// A window of size zero is a position-locked camera.
    /// </summary>
    public sealed class CameraWindow
    {
        public float X, Y;                  // the point the camera looks at
        public readonly float HalfW, HalfH; // half the window's size, in world units

        /// <summary>Which edge the target pushed this tick: -1 left/bottom, +1 right/top, 0 none.</summary>
        public int PushX { get; private set; }
        public int PushY { get; private set; }
        /// <summary>How far the camera has moved in total (horizontal plus vertical).</summary>
        public float Travel { get; private set; }

        public CameraWindow(float x, float y, float halfW, float halfH)
        {
            X = x;
            Y = y;
            HalfW = halfW;
            HalfH = halfH;
        }

        public void Follow(float tx, float ty)
        {
            float oldX = X, oldY = Y;

            float dx = tx - X;
            if (dx > HalfW) X = tx - HalfW;
            if (dx < -HalfW) X = tx + HalfW;

            float dy = ty - Y;
            if (dy > HalfH) Y = ty - HalfH;
            if (dy < -HalfH) Y = ty + HalfH;

            PushX = System.Math.Sign(X - oldX);
            PushY = System.Math.Sign(Y - oldY);
            Travel += Mathf.Abs(X - oldX) + Mathf.Abs(Y - oldY);
        }
    }
}
