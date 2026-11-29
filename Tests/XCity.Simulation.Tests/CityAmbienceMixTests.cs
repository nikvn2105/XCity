using System;
using Xunit;

namespace XCity.Tests
{
    public sealed class CityAmbienceMixTests
    {
        private static AmbienceSample Scene(float hour) => new AmbienceSample
        {
            Active = true, Hour = hour, Height = 20f, Traffic = 1f, Commercial = 1f,
            Greenery = 1f, Residential = 1f, RiverMeters = 500f, SeaMeters = 500f
        };

        [Fact]
        public void LocalTrafficCommercialAndMorningAnimalsFollowTimeAndCamera()
        {
            var day = Scene(12f);
            var night = Scene(22f);
            var morning = Scene(8f);
            Assert.True(Gain(day, AmbienceLayer.TrafficBusy) > Gain(day, AmbienceLayer.TrafficLight));
            Assert.True(Gain(night, AmbienceLayer.TrafficLight) > Gain(night, AmbienceLayer.TrafficBusy));
            Assert.True(Gain(day, AmbienceLayer.City) > 0f);
            Assert.Equal(0f, Gain(night, AmbienceLayer.City));
            Assert.True(Gain(morning, AmbienceLayer.Birds) > 0f);
            Assert.Equal(0f, Gain(day, AmbienceLayer.Birds));
            Assert.True(Gain(night, AmbienceLayer.Crickets) > 0f);
            Assert.Equal(0f, Gain(day, AmbienceLayer.Crickets));

            day.Height = 100f;
            Assert.True(Gain(day, AmbienceLayer.City) < Gain(Scene(12f), AmbienceLayer.City));
            day.Height = 320f;
            Span<float> gains = stackalloc float[(int)AmbienceLayer.Count];
            CityAmbienceMix.Evaluate(day, gains);
            for (int i = 0; i < gains.Length; i++)
                if (i == (int)AmbienceLayer.Wind) Assert.True(gains[i] > 0f);
                else Assert.Equal(0f, gains[i]);
        }

        [Fact]
        public void WaterRainAndConstructionFadeWithDistanceAndWeather()
        {
            var s = Scene(15f);
            Assert.Equal(0f, Gain(s, AmbienceLayer.River));
            Assert.Equal(0f, Gain(s, AmbienceLayer.Sea));
            Assert.Equal(0f, Gain(s, AmbienceLayer.RainLight));
            Assert.Equal(0f, Gain(s, AmbienceLayer.RainHeavy));
            Assert.Equal(0f, Gain(s, AmbienceLayer.Construction));

            s.RiverMeters = 12f;
            s.SeaMeters = 20f;
            s.Construction = .8f;
            s.Rain = .4f;
            Assert.True(Gain(s, AmbienceLayer.River) > 0f);
            Assert.True(Gain(s, AmbienceLayer.Sea) > 0f);
            Assert.True(Gain(s, AmbienceLayer.Construction) > 0f);
            Assert.True(Gain(s, AmbienceLayer.RainLight) > 0f);
            Assert.Equal(0f, Gain(s, AmbienceLayer.RainHeavy));
            float lastGain = 0f;
            for (int i = 1; i <= 20; i++)
            {
                s.Rain = i / 20f;
                float light = Gain(s, AmbienceLayer.RainLight), heavy = Gain(s, AmbienceLayer.RainHeavy);
                Assert.True((light > 0f) ^ (heavy > 0f));
                Assert.True(light + heavy > lastGain);
                lastGain = light + heavy;
            }
            s.Rain = 0f;
            Assert.Equal(0f, Gain(s, AmbienceLayer.RainLight) + Gain(s, AmbienceLayer.RainHeavy));
        }

        [Fact]
        public void MixerGainsStayNormalizedAndClearWhenLeavingCity()
        {
            Span<float> gains = stackalloc float[(int)AmbienceLayer.Count];
            var s = Scene(12f);
            s.Traffic = 8f;
            s.Construction = 5f;
            s.Rain = 4f;
            s.RiverMeters = s.SeaMeters = 0f;
            for (int hour = 0; hour < 24; hour++)
            {
                s.Hour = hour;
                CityAmbienceMix.Evaluate(s, gains);
                foreach (float value in gains) Assert.InRange(value, 0f, 1f);
            }
            s.Active = false;
            CityAmbienceMix.Evaluate(s, gains);
            foreach (float value in gains) Assert.Equal(0f, value);
        }

        private static float Gain(AmbienceSample sample, AmbienceLayer layer)
        {
            Span<float> gains = stackalloc float[(int)AmbienceLayer.Count];
            CityAmbienceMix.Evaluate(sample, gains);
            return gains[(int)layer];
        }
    }
}
