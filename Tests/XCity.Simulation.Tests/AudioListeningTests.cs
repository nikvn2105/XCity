using System;
using Xunit;

namespace XCity.Tests
{
    public sealed class AudioListeningTests
    {
        [Theory]
        [InlineData(40f, false, false, false, false, (int)ListeningMode.Street)]
        [InlineData(150f, false, false, false, false, (int)ListeningMode.Street)]
        [InlineData(151f, false, false, false, false, (int)ListeningMode.Overview)]
        [InlineData(float.NaN, false, false, false, false, (int)ListeningMode.Street)]
        [InlineData(200f, true, false, false, false, (int)ListeningMode.FollowOutside)]
        [InlineData(200f, true, false, true, false, (int)ListeningMode.DriverCabin)]
        [InlineData(40f, false, true, false, false, (int)ListeningMode.Pedestrian)]
        [InlineData(40f, false, true, true, false, (int)ListeningMode.Pedestrian)]
        [InlineData(40f, true, false, true, true, (int)ListeningMode.Menu)]
        [InlineData(40f, false, false, true, false, (int)ListeningMode.Street)]
        public void ListeningModeFollowsCameraAndMenu(float height, bool vehicle, bool citizen, bool firstPerson,
            bool menu, int expected)
        {
            FollowKind follow = vehicle ? FollowKind.Vehicle : citizen ? FollowKind.Citizen : FollowKind.None;
            Assert.Equal((ListeningMode)expected, AudioAcoustics.SelectListeningMode(height, follow, firstPerson, menu));
        }

        [Fact]
        public void ProfilesBalanceCityLayersAndMusicByListeningPosition()
        {
            ListeningMix street = AudioAcoustics.GetListeningMix(ListeningMode.Street, 40f, 0f);
            ListeningMix overview = AudioAcoustics.GetListeningMix(ListeningMode.Overview, 160f, 0f);
            ListeningMix pedestrian = AudioAcoustics.GetListeningMix(ListeningMode.Pedestrian, 5f, 0f);
            ListeningMix menu = AudioAcoustics.GetListeningMix(ListeningMode.Menu, 160f, 0f);

            Assert.Equal(.7f * overview.MusicGain, street.MusicGain);
            Assert.True(overview.WindGain > street.WindGain);
            Assert.True(overview.EffectsGain < .1f);
            Assert.True(overview.LowPassHz < street.LowPassHz);
            Assert.True(pedestrian.EffectRangeMeters < street.EffectRangeMeters);
            Assert.True(pedestrian.MusicGain < street.MusicGain);
            Assert.True(pedestrian.MarketGain > street.MarketGain);
            Assert.Equal(0f, menu.AmbienceGain);
            Assert.Equal(0f, menu.EffectsGain);
            Assert.True(menu.MusicGain > 0f);
        }

        [Fact]
        public void FollowedVehicleSpeedRaisesTrafficBedAndClampsInvalidSpeeds()
        {
            ListeningMix stopped = AudioAcoustics.GetListeningMix(ListeningMode.FollowOutside, 40f, 0f);
            ListeningMix moving = AudioAcoustics.GetListeningMix(ListeningMode.FollowOutside, 40f, 12f);
            ListeningMix fast = AudioAcoustics.GetListeningMix(ListeningMode.FollowOutside, 40f, 25f);

            Assert.True(moving.TrafficGain > stopped.TrafficGain);
            Assert.True(fast.TrafficGain > moving.TrafficGain);
            Assert.Equal(fast.TrafficGain, AudioAcoustics.GetListeningMix(ListeningMode.FollowOutside, 40f, 60f).TrafficGain);
            Assert.Equal(stopped.TrafficGain, AudioAcoustics.GetListeningMix(ListeningMode.FollowOutside, 40f, float.NaN).TrafficGain);
            Assert.Equal(stopped.TrafficGain, AudioAcoustics.GetListeningMix(ListeningMode.FollowOutside, 40f, -1f).TrafficGain);
        }

        [Fact]
        public void ListeningTransitionInterpolatesEverySettingAndClampsItsEndpoints()
        {
            var from = new ListeningMix(0f, .1f, .2f, 1000f, 20f, .2f, .4f, .6f, .8f);
            var to = new ListeningMix(1f, .9f, .8f, 9000f, 180f, .8f, 1.6f, 1.4f, 1.2f);
            float duration = AudioAcoustics.ListeningTransitionSeconds;
            ListeningMix halfway = AudioAcoustics.InterpolateListeningMix(in from, in to, duration / 2f);

            Assert.Equal(.5f, halfway.AmbienceGain, 4);
            Assert.Equal(.5f, halfway.EffectsGain, 4);
            Assert.Equal(.5f, halfway.MusicGain, 4);
            Assert.Equal(5000f, halfway.LowPassHz);
            Assert.Equal(100f, halfway.EffectRangeMeters);
            Assert.Equal(.5f, halfway.StereoWidth, 4);
            Assert.Equal(1f, halfway.WindGain, 4);
            Assert.Equal(1f, halfway.TrafficGain, 4);
            Assert.Equal(1f, halfway.MarketGain, 4);
            Assert.Equal(from, AudioAcoustics.InterpolateListeningMix(in from, in to, -1f));
            Assert.Equal(from, AudioAcoustics.InterpolateListeningMix(in from, in to, float.NaN));
            Assert.Equal(to, AudioAcoustics.InterpolateListeningMix(in from, in to, duration));
            Assert.Equal(to, AudioAcoustics.InterpolateListeningMix(in from, in to, duration * 2f));
            Assert.Equal(halfway, AudioAcoustics.InterpolateListeningMix(in halfway, in from, 0f));
        }

        [Fact]
        public void CabinFilteringBlendsBackToStreetInHalfASecond()
        {
            ListeningMix cabin = AudioAcoustics.GetListeningMix(ListeningMode.DriverCabin, 2f, 5f);
            ListeningMix street = AudioAcoustics.GetListeningMix(ListeningMode.Street, 2f, 0f);
            ListeningMix halfway = AudioAcoustics.InterpolateListeningMix(in cabin, in street, .25f);

            Assert.InRange(cabin.LowPassHz, 800f, 1200f);
            Assert.Equal(1f, cabin.RadioBlend);
            Assert.Equal(.5f, halfway.RadioBlend);
            Assert.Equal(cabin.ReverbWetGain / 2f, halfway.ReverbWetGain, 4);
            Assert.InRange(halfway.ReverbDecaySeconds, street.ReverbDecaySeconds, cabin.ReverbDecaySeconds);
            Assert.Equal(street, AudioAcoustics.InterpolateListeningMix(in cabin, in street, .5f));
            Assert.Equal(0f, street.RadioBlend);
            Assert.Equal(0f, street.ReverbWetGain);
        }

        [Fact]
        public void ListeningMixUpdatesAllocateZeroBytes()
        {
            ListeningMix mix = AudioAcoustics.GetListeningMix(ListeningMode.Street, 40f, 0f);
            ListeningMix target = AudioAcoustics.GetListeningMix(ListeningMode.FollowOutside, 40f, 20f);
            mix = AudioAcoustics.InterpolateListeningMix(in mix, in target, .25f);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                ListeningMode mode = AudioAcoustics.SelectListeningMode(40f, FollowKind.Vehicle, false, false);
                target = AudioAcoustics.GetListeningMix(mode, 40f, i % 25);
                mix = AudioAcoustics.InterpolateListeningMix(in mix, in target, .25f);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(0, allocated);
            Assert.Equal(.7f, mix.MusicGain);
        }
    }
}
