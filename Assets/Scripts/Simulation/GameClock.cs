using System;

namespace XCity
{
    internal static class GameClock
    {
        internal const float TickSeconds = 1.5f;
        internal const float CycleSeconds = 1440f; // 24 real minutes per game day at 1x (1 real minute = 1 game hour)
        private const decimal StartFraction = 0.43m;
        internal const int TicksPerDay = (int)(CycleSeconds / TickSeconds);
        private const int StartTicks = (int)(StartFraction * TicksPerDay);
        internal const float StartTime = (float)StartTicks / TicksPerDay;
        internal const int FirstMidnightTick = TicksPerDay - StartTicks;

        internal static long DayAt(long tick) => tick / TicksPerDay + (tick % TicksPerDay + StartTicks) / TicksPerDay + 1;
        internal const float DaylightShare = 0.7f;

        internal static double TimeAt(long tick, float remainder) =>
            ((double)tick + StartTicks + remainder / TickSeconds) / TicksPerDay;

        internal static float DaylightFraction(float cycle)
        {
            float f = cycle - (float)Math.Floor(cycle);
            const float dawn = (1f - DaylightShare) * 0.5f;
            if (f >= dawn && f < 1f - dawn) return 0.25f + (f - dawn) / DaylightShare * 0.5f;
            float night = f < dawn ? f + 1f : f;
            float wrapped = 0.75f + (night - (1f - dawn)) / (1f - DaylightShare) * 0.5f;
            return wrapped - (float)Math.Floor(wrapped);
        }

        internal static double CycleAt(long tick, float remainder) =>
            (tick % TicksPerDay + StartTicks + remainder / (double)TickSeconds) / TicksPerDay;

        internal static float ClockMinutes(double cycle) =>
            Math.Min(1439.9999f, (float)((cycle - Math.Floor(cycle)) * 1440));

        internal static int ClockHourAt(long tick) =>
            (int)((tick % TicksPerDay + StartTicks) % TicksPerDay) / (TicksPerDay / 24);

    }

    internal struct SimulationTickTimer
    {
        internal float Remainder { get; private set; }

        internal bool Advance(float elapsed, float speed, bool trafficReady)
        {
            if (speed <= 0f) return false;
            Remainder += elapsed * speed;
            if (!trafficReady)
            {
                Remainder = Math.Min(Remainder, GameClock.TickSeconds);
                return false;
            }
            if (Remainder < GameClock.TickSeconds) return false;
            Remainder -= GameClock.TickSeconds;
            return true;
        }
    }
}
