using Xunit;

namespace XCity.Tests
{
    public sealed class AudioMusicMoodTests
    {
        [Theory]
        [InlineData(17.49f, MusicMood.Day)]
        [InlineData(17.5f, MusicMood.Evening)]
        [InlineData(19.49f, MusicMood.Evening)]
        [InlineData(19.5f, MusicMood.Night)]
        [InlineData(41.5f, MusicMood.Evening)]
        [InlineData(-6.5f, MusicMood.Evening)]
        [InlineData(float.NaN, MusicMood.Day)]
        public void EveningRunsFromHalfPastFiveUntilHalfPastSeven(float hour, MusicMood expected)
        {
            Assert.Equal(expected, AudioAcoustics.SelectMusicMood(hour));
        }

        [Fact]
        public void MenuAndMilestoneOverrideCityMusicSelection()
        {
            Assert.Equal(MusicMood.Evening, AudioAcoustics.SelectMusicMood(18f, morningMist: true));
            Assert.Equal(MusicMood.Rain, AudioAcoustics.SelectMusicMood(18f, raining: true));
            Assert.Equal(MusicMood.Menu, AudioAcoustics.SelectMusicMood(18f, raining: true, menu: true));
            Assert.Equal(MusicMood.Stinger, AudioAcoustics.SelectMusicMood(18f, raining: true, menu: true, stinger: true));
        }

        [Fact]
        public void MissingEveningAndMenuUseDayAndMissingStingerUsesUiCue()
        {
            var available = new bool[(int)MusicMood.Stinger + 1];
            available[(int)MusicMood.Day] = true;
            Assert.Equal((int)MusicMood.Day, AudioAcoustics.ResolveMusicPoolIndex(MusicMood.Evening, available));
            Assert.Equal((int)MusicMood.Day, AudioAcoustics.ResolveMusicPoolIndex(MusicMood.Menu, available));
            Assert.Equal(-1, AudioAcoustics.ResolveMusicPoolIndex(MusicMood.Stinger, available));

            available[(int)MusicMood.Evening] = true;
            available[(int)MusicMood.Menu] = true;
            available[(int)MusicMood.Stinger] = true;
            Assert.Equal((int)MusicMood.Evening, AudioAcoustics.ResolveMusicPoolIndex(MusicMood.Evening, available));
            Assert.Equal((int)MusicMood.Menu, AudioAcoustics.ResolveMusicPoolIndex(MusicMood.Menu, available));
            Assert.Equal((int)MusicMood.Stinger, AudioAcoustics.ResolveMusicPoolIndex(MusicMood.Stinger, available));
        }

        [Fact]
        public void ReservedCuePoolsAreExcludedFromBackgroundFallback()
        {
            var available = new bool[(int)MusicMood.Stinger + 1];
            available[(int)MusicMood.Menu] = true;
            available[(int)MusicMood.Stinger] = true;
            Assert.Equal(-1, AudioAcoustics.ResolveMusicPoolIndex(MusicMood.Rain, available));

            available[(int)MusicMood.Night] = true;
            Assert.Equal((int)MusicMood.Night, AudioAcoustics.ResolveMusicPoolIndex(MusicMood.Evening, available));
        }

        [Fact]
        public void NowPlayingShowsActualTrackNumberAndNewMoodLabels()
        {
            Assert.Equal("Nhạc · Chiều tối (1/3)", UiText.AudioNowPlaying(MusicMood.Evening, 1, 3));
            Assert.Equal("Nhạc · Menu chính", UiText.AudioNowPlaying(MusicMood.Menu, 0, 2));
            Assert.Equal("Nhạc mốc", UiText.AudioMusicMood(MusicMood.Stinger));
        }
    }
}
