using System;

namespace XCity
{
    // Pixels per UI unit for the UI Toolkit panel: one unit is one iPhone 12 point on any phone or tablet.
    internal static class UiScale
    {
        internal const float PointsPerInch = 460f / 3f;
        internal const float DesignWidth = 844f, DesignHeight = 390f, MinWidth = 800f, MinHeight = 360f;
        private const float MinDpi = 90f, MaxDpi = 800f;

        // width/height are the current render size; graphics levels lower it below nativeLongSide.
        internal static float PixelsPerUnit(int width, int height, int nativeLongSide, float dpi, bool handheld)
        {
            if (width <= 0 || height <= 0) return 1f;
            float fit = Math.Min(width / DesignWidth, height / DesignHeight);
            if (!handheld || dpi < MinDpi || dpi > MaxDpi || nativeLongSide <= 0) return fit;
            float physical = dpi / PointsPerInch * Math.Max(width, height) / nativeLongSide;
            // Small phones would lose the layout width at true size, so they shrink a little instead.
            return Math.Min(physical, Math.Min(width / MinWidth, height / MinHeight));
        }

        // x, y, w, h: Screen.safeArea in pixels, origin at the bottom left.
        internal static (float Left, float Top, float Right, float Bottom) SafeInsets(
            float x, float y, float w, float h, int width, int height, float pixelsPerUnit) =>
            (Math.Max(0f, x / pixelsPerUnit),
                Math.Max(0f, (height - y - h) / pixelsPerUnit),
                Math.Max(0f, (width - x - w) / pixelsPerUnit),
                Math.Max(0f, y / pixelsPerUnit));
    }
}
