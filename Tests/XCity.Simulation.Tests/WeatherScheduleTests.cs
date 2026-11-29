using System.Collections.Generic;
using Xunit;

namespace XCity.Tests
{
    public sealed class WeatherScheduleTests
    {
        [Fact]
        public void TheSameMapAndDayReconstructTheSameWeather()
        {
            var states = new HashSet<WeatherKind>();
            int differing = 0;
            for (long day = 0; day < 100; day++)
            {
                var weather = new WeatherSchedule(8323, day);
                var reopened = new WeatherSchedule(8323, day);
                var otherMap = new WeatherSchedule(8324, day);
                for (int minute = 0; minute < 1440; minute += 13)
                {
                    var state = weather.At(minute);
                    Assert.Equal(state, reopened.At(minute));
                    states.Add(state);
                    if (state != otherMap.At(minute)) differing++;
                }
            }
            Assert.Equal(4, states.Count);
            Assert.True(differing > 0);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-421)]
        [InlineData(82742)]
        public void MistIsMorningOnlyAndEachDayChangesAtMostTwice(int seed)
        {
            WeatherKind previous = new WeatherSchedule(seed, -1).At(1439);
            for (long day = 0; day < 365; day++)
            {
                var weather = new WeatherSchedule(seed, day);
                Assert.Equal(previous, weather.At(0));
                int changes = 0;
                for (int minute = 1; minute < 1440; minute++)
                {
                    var state = weather.At(minute);
                    if (state == WeatherKind.MorningMist)
                        Assert.InRange(minute, WeatherSchedule.MistStart, WeatherSchedule.MistEnd - 1);
                    if (state != previous) changes++;
                    previous = state;
                }
                Assert.InRange(changes, 0, 2);
            }
        }

        [Theory]
        [InlineData(299, 0f)]
        [InlineData(300, 1f)]
        [InlineData(450, 1f)]
        [InlineData(465, .5f)]
        [InlineData(480, 0f)]
        public void MistFadesBeforeEightEvenDuringAWeatherTransition(int minute, float expected)
        {
            var mist = WeatherBlend.For(WeatherKind.MorningMist);
            Assert.Equal(expected, mist.FadeMorningMist(minute).Mist);
        }
    }
}
