using System;

namespace XCity
{
    // Pure math helpers for the road curvature slider detent, haptic edge trigger,
    // double-tap reset detection, and normalized percentage conversion.
    internal static class RoadCurveSnapHelper
    {
        // ±6% of max bend (±0.021 at MaxBendV2 = 0.35) feels tactile on iPhone without being sticky.
        internal const float CenterSnapFraction = 0.06f;
        internal const float DoubleTapMaxIntervalSeconds = 0.35f;
        internal const float DoubleTapMaxDistancePx = 28f;

        internal static float ApplyCenterSnap(float rawValue, float maxBend, out bool snappedToCenter)
        {
            if (maxBend <= 0f)
            {
                snappedToCenter = true;
                return 0f;
            }

            float clamped = rawValue < -maxBend ? -maxBend : rawValue > maxBend ? maxBend : rawValue;
            float threshold = maxBend * CenterSnapFraction;
            if (Math.Abs(clamped) <= threshold)
            {
                snappedToCenter = true;
                return 0f;
            }

            snappedToCenter = false;
            return clamped;
        }

        internal static bool ShouldTriggerCenterHaptic(bool wasCentered, bool isCentered) =>
            !wasCentered && isCentered;

        internal static int ToPercent(float bend, float maxBend)
        {
            if (maxBend <= 0f) return 0;
            double ratio = bend / (double)maxBend;
            if (ratio < -1d) ratio = -1d;
            else if (ratio > 1d) ratio = 1d;
            int percent = (int)Math.Round(ratio * 100d, MidpointRounding.AwayFromZero);
            if (percent < -100) return -100;
            if (percent > 100) return 100;
            return percent;
        }

        internal static bool IsDoubleTap(float previousTapTime, float currentTapTime, float deltaX, float deltaY)
        {
            if (previousTapTime < 0f) return false;
            float interval = currentTapTime - previousTapTime;
            if (interval < 0f || interval > DoubleTapMaxIntervalSeconds) return false;
            return deltaX * deltaX + deltaY * deltaY <= DoubleTapMaxDistancePx * DoubleTapMaxDistancePx;
        }
    }
}
