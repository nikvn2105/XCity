using System;

namespace XCity
{
    internal static class DayNightLighting
    {
        internal static (float SunElevation, float DayFraction, float Pitch, float Yaw) Sample(float timeOfDay)
        {
            float phase = timeOfDay * (2f * MathF.PI);
            float elevation = -MathF.Cos(phase);
            float dayFraction = Math.Clamp((elevation + .08f) / (.34f + .08f), 0f, 1f);
            float dayPitch = 12f + 52f * MathF.Max(0f, elevation);
            float nightPitch = 26f + 26f * MathF.Max(0f, -elevation);
            float blend = Math.Clamp((elevation + .12f) / (.38f + .12f), 0f, 1f);
            blend = blend * blend * (3f - 2f * blend);
            float pitch = nightPitch + (dayPitch - nightPitch) * blend;
            float yaw = -34f - 29f * MathF.Sin(phase);
            return (elevation, dayFraction, pitch, yaw);
        }
    }
}
