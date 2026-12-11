namespace ShortsLab
{
    /// <summary>
    /// Constants shared across the whole shorts lab.
    /// The game is rendered at low resolution, then upscaled by an integer factor (PixelScale) to 1080×1920 (9:16).
    /// Each scenario picks its own scale (e.g. 15× → 72×128, 12× → 90×160, 8× → 135×240).
    /// 1 world unit = 1 low-res pixel.
    /// </summary>
    public static class LabConst
    {
        public const int OutWidth = 1080;
        public const int OutHeight = 1920;

        /// <summary>Only scales that divide both 1080 and 1920 evenly are pixel-perfect.</summary>
        public static bool IsValidScale(int scale) => scale > 0 && OutWidth % scale == 0 && OutHeight % scale == 0;

        public const int Fps = 60;
        public const float Dt = 1f / Fps;
    }
}
