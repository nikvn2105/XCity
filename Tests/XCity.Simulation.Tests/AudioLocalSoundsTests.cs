using System;
using Xunit;

namespace XCity.Tests
{
    public sealed class AudioLocalSoundsTests
    {
        [Fact]
        public void CarBlendsFromIdleToDriveAndRaisesPitchAndLevelWithSpeed()
        {
            EngineMix idle = AudioAcoustics.GetEngineMix(FollowEngine.Car, 0f);
            EngineMix rolling = AudioAcoustics.GetEngineMix(FollowEngine.Car, 8f);
            EngineMix fast = AudioAcoustics.GetEngineMix(FollowEngine.Car, 25f);

            Assert.True(idle.IdleGain > 0f);
            Assert.Equal(0f, idle.DriveGain);
            Assert.InRange(rolling.IdleGain, 0.01f, idle.IdleGain);
            Assert.True(rolling.DriveGain > 0f);
            Assert.Equal(0f, fast.IdleGain);
            Assert.True(fast.DriveGain > rolling.DriveGain + rolling.IdleGain);
            Assert.True(rolling.IdlePitch > idle.IdlePitch);
            Assert.True(fast.DrivePitch > rolling.DrivePitch);
            Assert.Equal(idle.DriveGain, AudioAcoustics.GetEngineMix(FollowEngine.Car, float.NaN).DriveGain);
            Assert.Equal(fast.DrivePitch, AudioAcoustics.GetEngineMix(FollowEngine.Car, 100f).DrivePitch);
        }

        [Fact]
        public void BusUsesItsOwnLoopAndOtherTargetsAreSilent()
        {
            EngineMix stopped = AudioAcoustics.GetEngineMix(FollowEngine.Bus, -1f);
            EngineMix moving = AudioAcoustics.GetEngineMix(FollowEngine.Bus, 18f);
            EngineMix none = AudioAcoustics.GetEngineMix(FollowEngine.None, 18f);

            Assert.Equal(0f, moving.IdleGain + moving.DriveGain);
            Assert.True(moving.BusGain > stopped.BusGain);
            Assert.True(moving.BusPitch > stopped.BusPitch);
            Assert.Equal(0f, none.IdleGain + none.DriveGain + none.BusGain);
        }

        [Fact]
        public void WalkingCadenceStopsAtRestAndVariesEightPercentAroundItsBaseRate()
        {
            Assert.Equal(0f, AudioAcoustics.FootstepsPerSecond(0f));
            Assert.Equal(0f, AudioAcoustics.FootstepsPerSecond(float.PositiveInfinity));
            Assert.Equal(1.8f, AudioAcoustics.FootstepsPerSecond(1.2f));
            Assert.Equal(2.2f, AudioAcoustics.FootstepsPerSecond(5f));
            float cadence = AudioAcoustics.FootstepsPerSecond(2.2f);

            Assert.Equal(2f, cadence, 4);
            Assert.Equal(cadence * .92f, 1f / AudioAcoustics.FootstepInterval(cadence, -1f), 4);
            Assert.Equal(cadence * 1.08f, 1f / AudioAcoustics.FootstepInterval(cadence, 1f), 4);
            Assert.Equal(.5f, AudioAcoustics.FootstepInterval(cadence, 0f), 4);
        }

        [Theory]
        [InlineData(false, 6, 8, (int)FootstepPool.Dry)]
        [InlineData(false, 6, 0, (int)FootstepPool.Dry)]
        [InlineData(false, 0, 8, (int)FootstepPool.PavementLoop)]
        [InlineData(false, 0, 0, (int)FootstepPool.PavementLoop)]
        [InlineData(true, 6, 8, (int)FootstepPool.Wet)]
        [InlineData(true, 6, 1, (int)FootstepPool.Wet)]
        [InlineData(true, 0, 8, (int)FootstepPool.Wet)]
        [InlineData(true, 6, 0, (int)FootstepPool.Dry)]
        [InlineData(true, 0, 0, (int)FootstepPool.PavementLoop)]
        public void FootstepPoolDependsOnWeatherAndAvailableClips(bool raining, int dryCount, int wetCount, int expected)
        {
            Assert.Equal((FootstepPool)expected, AudioAcoustics.SelectFootstepPool(raining, dryCount, wetCount));
        }

        [Fact]
        public void VariantSelectionSkipsPreviousWheneverAnAlternativeExists()
        {
            Assert.Equal(-1, AudioAcoustics.FootstepVariant(0, -1, 0));
            Assert.Equal(0, AudioAcoustics.FootstepVariant(1, 0, 0));
            Assert.Equal(2, AudioAcoustics.FootstepVariant(3, -1, 2));
            for (int previous = 0; previous < 8; previous++)
            {
                int seen = 0;
                for (int roll = 0; roll < 7; roll++)
                    seen |= 1 << AudioAcoustics.FootstepVariant(8, previous, roll);
                Assert.Equal(255 ^ (1 << previous), seen);
            }
        }

        [Fact]
        public void TyrePassNeedsAnAudibleListeningModeAndExpiredCooldown()
        {
            Assert.True(AudioAcoustics.CanCheckTyrePass(ListeningMode.Street, 0f));
            Assert.True(AudioAcoustics.CanCheckTyrePass(ListeningMode.Pedestrian, -.1f));
            Assert.True(AudioAcoustics.CanCheckTyrePass(ListeningMode.FollowOutside, 0f));
            Assert.False(AudioAcoustics.CanCheckTyrePass(ListeningMode.Street, .1f));
            Assert.False(AudioAcoustics.CanCheckTyrePass(ListeningMode.DriverCabin, 0f));
            Assert.False(AudioAcoustics.CanCheckTyrePass(ListeningMode.Overview, 0f));
            Assert.False(AudioAcoustics.CanCheckTyrePass(ListeningMode.Menu, 0f));
        }

        [Fact]
        public void TyrePassRejectsDistantStoppedAndDepartingVehicles()
        {
            float range = AudioAcoustics.TyrePassRangeMeters;
            float near = AudioAcoustics.TyrePassGain(25f, 4f, 15f);
            Assert.True(near > 0f);
            Assert.True(AudioAcoustics.TyrePassGain(25f, 4f, 22f) > near);
            Assert.True(AudioAcoustics.TyrePassGain(100f, 4f, 15f) < near);
            Assert.Equal(0f, AudioAcoustics.TyrePassGain(range * range, 0f, 15f));
            Assert.Equal(0f, AudioAcoustics.TyrePassGain(25f, -3f, 15f));
            Assert.Equal(0f, AudioAcoustics.TyrePassGain(25f, 4f, 0f));
            Assert.Equal(0f, AudioAcoustics.TyrePassGain(25f, 4f, float.NaN));
        }

        [Fact]
        public void LocalSoundCalculationsDoNotAllocate()
        {
            float sum = 0f;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                sum += AudioAcoustics.GetEngineMix(FollowEngine.Car, i % 25).DriveGain;
                sum += AudioAcoustics.FootstepInterval(AudioAcoustics.FootstepsPerSecond(2.8f), .5f);
                sum += (int)AudioAcoustics.SelectFootstepPool(i % 2 == 0, 6, i % 8);
                sum += AudioAcoustics.FootstepVariant(8, i % 8, i % 7);
                sum += AudioAcoustics.TyrePassGain(i % 300, 2f, 14f);
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, bytes);
            Assert.True(sum > 0f);
        }
    }
}
