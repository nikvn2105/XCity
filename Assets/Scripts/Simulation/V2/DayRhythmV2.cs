using System;

namespace XCity.V2
{
    public enum DayPeriod : byte
    {
        QuietNight = 0,
        Dawn = 1,
        MorningRush = 2,
        Midday = 3,
        EveningRush = 4,
        Evening = 5
    }

    public readonly struct DayRhythmSample
    {
        public readonly DayPeriod Period;
        public readonly float TrafficMultiplier;
        public readonly float PedestrianMultiplier;
        public readonly float HomeDwellMultiplier;
        public readonly float DestinationDwellMultiplier;

        public DayRhythmSample(
            DayPeriod period,
            float trafficMultiplier,
            float pedestrianMultiplier,
            float homeDwellMultiplier,
            float destinationDwellMultiplier)
        {
            Period = period;
            TrafficMultiplier = trafficMultiplier;
            PedestrianMultiplier = pedestrianMultiplier;
            HomeDwellMultiplier = homeDwellMultiplier;
            DestinationDwellMultiplier = destinationDwellMultiplier;
        }
    }

    /// <summary>
    /// Deterministic time-of-day rhythm synced with GameClock.
    /// Provides exact DayPeriod classification and C1-smoothly interpolated traffic,
    /// pedestrian, and commuter dwell multipliers across all 6 hour bands.
    /// </summary>
    public static class DayRhythmV2
    {
        public const float DawnStartHour = 5f;
        public const float MorningRushStartHour = 7f;
        public const float MiddayStartHour = 9f;
        public const float EveningRushStartHour = 17f;
        public const float EveningStartHour = 19f;
        public const float QuietNightStartHour = 23f;

        private const float TransitionHalfWidth = 0.5f;

        public static float NormalizeHours(float hours)
        {
            if (!float.IsFinite(hours)) return 12f;
            float wrapped = hours % 24f;
            if (wrapped < 0f) wrapped += 24f;
            return wrapped >= 24f ? 0f : wrapped;
        }

        public static DayPeriod PeriodAt(float hours)
        {
            float h = NormalizeHours(hours);
            if (h >= QuietNightStartHour || h < DawnStartHour) return DayPeriod.QuietNight;
            if (h < MorningRushStartHour) return DayPeriod.Dawn;
            if (h < MiddayStartHour) return DayPeriod.MorningRush;
            if (h < EveningRushStartHour) return DayPeriod.Midday;
            if (h < EveningStartHour) return DayPeriod.EveningRush;
            return DayPeriod.Evening;
        }

        public static bool IsNightPeriod(DayPeriod period) =>
            period == DayPeriod.QuietNight || period == DayPeriod.Evening;

        public static bool IsNightAt(float hours) =>
            hours >= 0f && float.IsFinite(hours) && IsNightPeriod(PeriodAt(hours));

        public static float BaseTrafficMultiplier(DayPeriod period) => period switch
        {
            DayPeriod.QuietNight => 0.30f,
            DayPeriod.Dawn => 0.65f,
            DayPeriod.MorningRush => 1.35f,
            DayPeriod.Midday => 1.00f,
            DayPeriod.EveningRush => 1.40f,
            DayPeriod.Evening => 0.70f,
            _ => 1.00f
        };

        public static float BasePedestrianMultiplier(DayPeriod period) => period switch
        {
            DayPeriod.QuietNight => 0.25f,
            DayPeriod.Dawn => 0.60f,
            DayPeriod.MorningRush => 1.25f,
            DayPeriod.Midday => 1.00f,
            DayPeriod.EveningRush => 1.30f,
            DayPeriod.Evening => 0.75f,
            _ => 1.00f
        };

        public static float BaseHomeDwellMultiplier(DayPeriod period) => period switch
        {
            DayPeriod.QuietNight => 3.50f,
            DayPeriod.Dawn => 0.90f,
            DayPeriod.MorningRush => 0.45f,
            DayPeriod.Midday => 1.00f,
            DayPeriod.EveningRush => 1.65f,
            DayPeriod.Evening => 1.45f,
            _ => 1.00f
        };

        public static float BaseDestinationDwellMultiplier(DayPeriod period) => period switch
        {
            DayPeriod.QuietNight => 0.65f,
            DayPeriod.Dawn => 1.15f,
            DayPeriod.MorningRush => 1.60f,
            DayPeriod.Midday => 1.00f,
            DayPeriod.EveningRush => 0.45f,
            DayPeriod.Evening => 0.90f,
            _ => 1.00f
        };

        public static float TrafficMultiplier(float timeOfDayHours)
        {
            if (timeOfDayHours < 0f || !float.IsFinite(timeOfDayHours)) return 1.0f;
            return Sample(timeOfDayHours).TrafficMultiplier;
        }

        public static float PedestrianMultiplier(float timeOfDayHours)
        {
            if (timeOfDayHours < 0f || !float.IsFinite(timeOfDayHours)) return 1.0f;
            return Sample(timeOfDayHours).PedestrianMultiplier;
        }

        public static DayRhythmSample Sample(float timeOfDayHours)
        {
            if (timeOfDayHours < 0f || !float.IsFinite(timeOfDayHours))
                return new DayRhythmSample(DayPeriod.Midday, 1.0f, 1.0f, 1.0f, 1.0f);

            float h = NormalizeHours(timeOfDayHours);
            DayPeriod period = PeriodAt(h);

            if (TryResolveTransition(h, out DayPeriod from, out DayPeriod to, out float t))
            {
                float s = SmoothStep(t);
                return new DayRhythmSample(
                    period,
                    Lerp(BaseTrafficMultiplier(from), BaseTrafficMultiplier(to), s),
                    Lerp(BasePedestrianMultiplier(from), BasePedestrianMultiplier(to), s),
                    Lerp(BaseHomeDwellMultiplier(from), BaseHomeDwellMultiplier(to), s),
                    Lerp(BaseDestinationDwellMultiplier(from), BaseDestinationDwellMultiplier(to), s));
            }

            return new DayRhythmSample(
                period,
                BaseTrafficMultiplier(period),
                BasePedestrianMultiplier(period),
                BaseHomeDwellMultiplier(period),
                BaseDestinationDwellMultiplier(period));
        }

        private static bool TryResolveTransition(float h, out DayPeriod from, out DayPeriod to, out float t)
        {
            if (InWindow(h, DawnStartHour, out t))
            {
                from = DayPeriod.QuietNight;
                to = DayPeriod.Dawn;
                return true;
            }
            if (InWindow(h, MorningRushStartHour, out t))
            {
                from = DayPeriod.Dawn;
                to = DayPeriod.MorningRush;
                return true;
            }
            if (InWindow(h, MiddayStartHour, out t))
            {
                from = DayPeriod.MorningRush;
                to = DayPeriod.Midday;
                return true;
            }
            if (InWindow(h, EveningRushStartHour, out t))
            {
                from = DayPeriod.Midday;
                to = DayPeriod.EveningRush;
                return true;
            }
            if (InWindow(h, EveningStartHour, out t))
            {
                from = DayPeriod.EveningRush;
                to = DayPeriod.Evening;
                return true;
            }
            if (InWindow(h, QuietNightStartHour, out t))
            {
                from = DayPeriod.Evening;
                to = DayPeriod.QuietNight;
                return true;
            }
            from = to = DayPeriod.Midday;
            t = 0f;
            return false;
        }

        private static bool InWindow(float h, float boundary, out float t)
        {
            float start = boundary - TransitionHalfWidth;
            float end = boundary + TransitionHalfWidth;
            if (h >= start && h < end)
            {
                t = (h - start) / (2f * TransitionHalfWidth);
                return true;
            }
            t = 0f;
            return false;
        }

        private static float SmoothStep(float t)
        {
            float c = Math.Clamp(t, 0f, 1f);
            return c * c * (3f - 2f * c);
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
