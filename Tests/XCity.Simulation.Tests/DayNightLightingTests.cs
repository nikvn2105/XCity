using System;
using Xunit;

namespace XCity.Tests
{
    public sealed class DayNightLightingTests
    {
        [Fact]
        public void LightDirectionDoesNotJumpDuringTheGameDay()
        {
            var previous = DayNightLighting.Sample(GameClock.DaylightFraction(-1f / 1440f));
            for (int minute = 0; minute < 1440; minute++)
            {
                var current = DayNightLighting.Sample(GameClock.DaylightFraction(minute / 1440f));
                Assert.InRange(MathF.Abs(current.Pitch - previous.Pitch), 0f, 1f);
                Assert.InRange(MathF.Abs(current.Yaw - previous.Yaw), 0f, 1f);
                previous = current;
            }
        }

        [Theory]
        [InlineData(0f, -1f, 0f, 52f)]
        [InlineData(.5f, 1f, 1f, 64f)]
        public void NoonAndMidnightKeepTheirElevationAndPitch(float phase, float elevation, float dayFraction, float pitch)
        {
            var sample = DayNightLighting.Sample(phase);
            Assert.Equal(elevation, sample.SunElevation);
            Assert.Equal(dayFraction, sample.DayFraction);
            Assert.Equal(pitch, sample.Pitch);
        }
    }
}
