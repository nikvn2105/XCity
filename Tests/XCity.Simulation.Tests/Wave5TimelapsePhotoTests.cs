using System;
using System.IO;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class Wave5TimelapsePhotoTests
    {
        private static SavedCamera SampleCamera() =>
            SavedCamera.Create(new Vec3(512f, 12f, 480f), 45f, 48f, 64f);

        [Fact]
        public void ScheduleRequiresPinAndEnabledBeforeCapturing()
        {
            var schedule = new TimelapseScheduleV2();
            Assert.False(schedule.Enabled);
            Assert.False(schedule.HasPinnedCamera);
            Assert.False(schedule.ShouldCapture(1));

            // Enabling without a pinned camera must remain disabled.
            schedule.SetEnabled(true);
            Assert.False(schedule.Enabled);
            Assert.False(schedule.ShouldCapture(1));

            schedule.PinCamera(SampleCamera());
            Assert.True(schedule.HasPinnedCamera);
            Assert.False(schedule.ShouldCapture(1)); // still disabled

            schedule.SetEnabled(true);
            Assert.True(schedule.Enabled);
            Assert.True(schedule.ShouldCapture(1));
        }

        [Theory]
        [InlineData(3)]
        [InlineData(10)]
        public void ScheduleCapturesEveryNDaysAndSkipsIntermediateDays(int intervalDays)
        {
            var schedule = new TimelapseScheduleV2();
            schedule.PinCamera(SampleCamera());
            schedule.SetEnabled(true);
            schedule.SetIntervalDays(intervalDays);

            Assert.True(schedule.TryRecordFrame(1, 500, 20000, out int slot0, out int ev0));
            Assert.Equal(0, slot0);
            Assert.Equal(-1, ev0);
            Assert.Equal(1, schedule.FrameCount);

            // Same day and intermediate days must not trigger capture.
            for (long d = 1; d < 1 + intervalDays; d++)
            {
                Assert.False(schedule.ShouldCapture(d));
                Assert.False(schedule.TryRecordFrame(d, 510, 20500, out _, out _));
            }

            // Exact next interval day captures.
            long nextDay = 1 + intervalDays;
            Assert.True(schedule.ShouldCapture(nextDay));
            Assert.True(schedule.TryRecordFrame(nextDay, 650, 22000, out int slot1, out int ev1));
            Assert.Equal(1, slot1);
            Assert.Equal(-1, ev1);
            Assert.Equal(2, schedule.FrameCount);
            Assert.Equal(nextDay, schedule.GetFrame(1).Day);
            Assert.Equal(650, schedule.GetFrame(1).Population);
        }

        [Fact]
        public void RingBufferEnforcesBounds30To60AndEvictsOldestInOrder()
        {
            var schedule = new TimelapseScheduleV2();
            schedule.PinCamera(SampleCamera());
            schedule.SetEnabled(true);
            schedule.SetIntervalDays(1);

            // Clamp below 30 -> 30, above 60 -> 60.
            schedule.SetMaxFrames(5);
            Assert.Equal(TimelapseScheduleV2.MinMaxFrames, schedule.MaxFrames);
            schedule.SetMaxFrames(200);
            Assert.Equal(TimelapseScheduleV2.MaxMaxFrames, schedule.MaxFrames);

            // Use 30-frame cap and push 45 frames to verify FIFO eviction and slot reuse.
            schedule.SetMaxFrames(30);
            for (int day = 1; day <= 45; day++)
            {
                bool recorded = schedule.TryRecordFrame(day, day * 100, day * 1000, out int writeSlot, out int evictedSlot);
                Assert.True(recorded);
                Assert.InRange(writeSlot, 0, 29);
                if (day <= 30) Assert.Equal(-1, evictedSlot);
                else Assert.Equal(writeSlot, evictedSlot);
            }

            Assert.Equal(30, schedule.FrameCount);
            Assert.Equal(16, schedule.GetFrame(0).Day);
            Assert.Equal(45, schedule.GetFrame(29).Day);
            for (int i = 0; i < 30; i++)
                Assert.Equal(16 + i, schedule.GetFrame(i).Day);

            // ClearFrames resets count and LastCapturedDay while preserving pin.
            schedule.ClearFrames();
            Assert.Equal(0, schedule.FrameCount);
            Assert.Equal(0, schedule.LastCapturedDay);
            Assert.True(schedule.HasPinnedCamera);
        }

        [Fact]
        public void HotPathShouldCaptureAllocatesZeroBytes()
        {
            var schedule = new TimelapseScheduleV2();
            schedule.PinCamera(SampleCamera());
            schedule.SetEnabled(true);
            schedule.SetIntervalDays(3);
            schedule.TryRecordFrame(1, 1000, 50000, out _, out _);

            // Warm up JIT.
            bool check = schedule.ShouldCapture(2);
            Assert.False(check);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                schedule.ShouldCapture(2);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.Equal(0, after - before);
        }

        [Theory]
        [InlineData(20f, 35f)]
        [InlineData(35f, 35f)]
        [InlineData(50f, 50f)]
        [InlineData(65f, 65f)]
        [InlineData(95f, 65f)]
        [InlineData(float.NaN, 60f)]
        [InlineData(float.PositiveInfinity, 60f)]
        public void PhotoModeFovClampsTo35Through65(float input, float expected)
        {
            Assert.Equal(expected, PhotoModeRulesV2.ClampFov(input));
        }

        [Fact]
        public void PhotoModeSunHourOverrideWrapsAndMapsDaylightFraction()
        {
            Assert.Equal(0f, PhotoModeRulesV2.NormalizeHour(24f), 4);
            Assert.Equal(22f, PhotoModeRulesV2.NormalizeHour(-2f), 4);
            Assert.Equal("06:30", PhotoModeRulesV2.FormatHour(6.5f));
            Assert.Equal("18:00", PhotoModeRulesV2.FormatHour(18f));
            Assert.Equal("00:00", PhotoModeRulesV2.FormatHour(24f));

            // Noon (12h) must map to 0.50 daylight fraction; midnight (0h) near 0.0.
            float noon = PhotoModeRulesV2.HourToDaylightFraction(12f);
            float dawn = PhotoModeRulesV2.HourToDaylightFraction(6f);
            float dusk = PhotoModeRulesV2.HourToDaylightFraction(18f);
            Assert.Equal(0.5f, noon, 3);
            Assert.True(dawn < noon);
            Assert.True(dusk > noon);

            Assert.Equal(0.5f, PhotoModeRulesV2.ClampCloudScale(0.1f));
            Assert.Equal(2.0f, PhotoModeRulesV2.ClampCloudScale(5.0f));
            Assert.Equal(1.0f, PhotoModeRulesV2.ClampCloudScale(float.NaN));
        }

        [Fact]
        public void CitySnapshotV2RoundTripsTimelapseAndKeepsLegacyDemoCompatible()
        {
            // 1. Default/legacy city snapshot produces empty SavedTimelapseConfig (matches XCityDemoCityV2.json).
            var demoCity = XCityPreviewCityV2.BuildDemoCity();
            var demoSnap = CitySnapshotV2.Capture(demoCity);
            Assert.False(demoSnap.Timelapse.HasData);
            Assert.False(demoSnap.Timelapse.Enabled);
            Assert.Equal(0, demoSnap.Timelapse.IntervalDays);
            Assert.Equal(0, demoSnap.Timelapse.MaxFrames);
            Assert.Equal(0, demoSnap.Timelapse.LastCapturedDay);
            Assert.False(demoSnap.Timelapse.PinnedCamera.Valid);

            // 2. Active timelapse config persists cleanly across Capture -> Restore.
            var schedule = new TimelapseScheduleV2();
            schedule.PinCamera(SampleCamera());
            schedule.SetEnabled(true);
            schedule.SetIntervalDays(10);
            schedule.SetMaxFrames(48);
            schedule.TryRecordFrame(12, 2400, 90000, out _, out _);

            demoCity.Timelapse = schedule.CaptureConfig();
            var saved = CitySnapshotV2.Capture(demoCity);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var restored));

            var restoredSchedule = new TimelapseScheduleV2();
            restoredSchedule.RestoreConfig(restored.Timelapse);
            Assert.True(restoredSchedule.Enabled);
            Assert.True(restoredSchedule.HasPinnedCamera);
            Assert.Equal(10, restoredSchedule.IntervalDays);
            Assert.Equal(48, restoredSchedule.MaxFrames);
            Assert.Equal(12, restoredSchedule.LastCapturedDay);
            Assert.Equal(512f, restoredSchedule.PinnedCamera.Target.X, 2);

            // 3. Legacy snapshot with default Timelapse restores cleanly without errors.
            saved.Timelapse = default;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var legacyRestored));
            Assert.False(legacyRestored.Timelapse.HasData);
            restoredSchedule.RestoreConfig(legacyRestored.Timelapse);
            Assert.False(restoredSchedule.Enabled);
            Assert.Equal(TimelapseScheduleV2.DefaultIntervalDays, restoredSchedule.IntervalDays);
            Assert.Equal(TimelapseScheduleV2.DefaultMaxFrames, restoredSchedule.MaxFrames);
        }
    }
}
