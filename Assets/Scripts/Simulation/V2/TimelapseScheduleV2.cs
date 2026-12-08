using System;

namespace XCity.V2
{
    /// <summary>
    /// Pure C# rules for Cinematic Photo Mode overrides (sun hour, FOV, cloud altitude/scale).
    /// Unity-free so it can be verified directly by XCity.Simulation.Tests.
    /// </summary>
    public static class PhotoModeRulesV2
    {
        public const float MinFov = 35f;
        public const float MaxFov = 65f;
        public const float DefaultFov = 60f;

        public const float MinCloudScale = 0.5f;
        public const float MaxCloudScale = 2.0f;
        public const float DefaultCloudScale = 1.0f;

        public static float ClampFov(float fov)
        {
            if (!float.IsFinite(fov)) return DefaultFov;
            return Math.Clamp(fov, MinFov, MaxFov);
        }

        public static float ClampCloudScale(float scale)
        {
            if (!float.IsFinite(scale)) return DefaultCloudScale;
            return Math.Clamp(scale, MinCloudScale, MaxCloudScale);
        }

        public static float NormalizeHour(float hour24)
        {
            if (!float.IsFinite(hour24)) return GameClock.StartTime * 24f;
            float wrapped = hour24 % 24f;
            if (wrapped < 0f) wrapped += 24f;
            return wrapped;
        }

        public static float HourToDaylightFraction(float hour24)
        {
            float normalized = NormalizeHour(hour24);
            return GameClock.DaylightFraction(normalized / 24f);
        }

        public static float HourToClockMinutes(float hour24) => NormalizeHour(hour24) * 60f;

        public static string FormatHour(float hour24)
        {
            float normalized = NormalizeHour(hour24);
            int totalMinutes = (int)Math.Floor(normalized * 60f);
            int hh = (totalMinutes / 60) % 24;
            int mm = totalMinutes % 60;
            return $"{hh:00}:{mm:00}";
        }
    }

    [Serializable]
    public struct SavedTimelapseConfig
    {
        public bool Enabled;
        public int IntervalDays;
        public int MaxFrames;
        public long LastCapturedDay;
        public SavedCamera PinnedCamera;

        public bool HasData => Enabled || PinnedCamera.Valid || LastCapturedDay > 0;

        public SavedTimelapseConfig Sanitize()
        {
            var cam = PinnedCamera.Sanitize();
            if (!Enabled && !cam.Valid && LastCapturedDay <= 0)
                return default;
            return new SavedTimelapseConfig
            {
                Enabled = Enabled && cam.Valid,
                IntervalDays = TimelapseScheduleV2.ClampIntervalDays(
                    IntervalDays <= 0 ? TimelapseScheduleV2.DefaultIntervalDays : IntervalDays),
                MaxFrames = TimelapseScheduleV2.ClampMaxFrames(
                    MaxFrames <= 0 ? TimelapseScheduleV2.DefaultMaxFrames : MaxFrames),
                LastCapturedDay = LastCapturedDay > 0 ? LastCapturedDay : 0,
                PinnedCamera = cam
            };
        }
    }

    [Serializable]
    public struct TimelapseFrameMeta
    {
        public long Day;
        public int Population;
        public int Money;
    }

    /// <summary>
    /// Fixed-capacity ring buffer and day-interval schedule for City Time-lapse capture.
    /// Zero allocations on hot-path ShouldCapture / TryRecordFrame / GetFrame calls.
    /// </summary>
    public sealed class TimelapseScheduleV2
    {
        public const int DefaultIntervalDays = 3;
        public const int MinIntervalDays = 1;
        public const int MaxIntervalDays = 30;

        public const int DefaultMaxFrames = 45;
        public const int MinMaxFrames = 30;
        public const int MaxMaxFrames = 60;

        public static readonly int[] IntervalPresets = { 3, 10 };
        public static readonly int[] PlaybackFpsPresets = { 2, 4, 8 };

        private readonly TimelapseFrameMeta[] _frames = new TimelapseFrameMeta[MaxMaxFrames];
        private int _head;
        private int _count;

        public bool Enabled { get; private set; }
        public int IntervalDays { get; private set; } = DefaultIntervalDays;
        public int MaxFrames { get; private set; } = DefaultMaxFrames;
        public long LastCapturedDay { get; private set; }
        public SavedCamera PinnedCamera { get; private set; }
        public int FrameCount => _count;
        public bool HasPinnedCamera => PinnedCamera.Valid;

        public static int ClampIntervalDays(int days) => Math.Clamp(days, MinIntervalDays, MaxIntervalDays);
        public static int ClampMaxFrames(int maxFrames) => Math.Clamp(maxFrames, MinMaxFrames, MaxMaxFrames);

        public static int NormalizePlaybackFps(int fps)
        {
            if (fps <= 2) return 2;
            if (fps <= 4) return 4;
            return 8;
        }

        public void PinCamera(SavedCamera camera)
        {
            var sanitized = camera.Sanitize();
            if (!sanitized.Valid) return;
            PinnedCamera = sanitized;
        }

        public void ClearPin()
        {
            PinnedCamera = default;
            Enabled = false;
        }

        public void SetEnabled(bool enabled)
        {
            Enabled = enabled && PinnedCamera.Valid;
        }

        public void SetIntervalDays(int days)
        {
            IntervalDays = ClampIntervalDays(days);
        }

        public void SetMaxFrames(int maxFrames)
        {
            int clamped = ClampMaxFrames(maxFrames);
            if (clamped == MaxFrames) return;
            if (_count > 0)
            {
                int keep = Math.Min(_count, clamped);
                int skip = _count - keep;
                var temp = new TimelapseFrameMeta[keep];
                for (int i = 0; i < keep; i++)
                    temp[i] = _frames[(_head + skip + i) % MaxFrames];
                for (int i = 0; i < keep; i++)
                    _frames[i] = temp[i];
                _head = 0;
                _count = keep;
            }
            else
            {
                _head = 0;
            }
            MaxFrames = clamped;
        }

        public void ClearFrames()
        {
            _head = 0;
            _count = 0;
            LastCapturedDay = 0;
        }

        public bool ShouldCapture(long currentDay)
        {
            if (!Enabled || !PinnedCamera.Valid || currentDay <= 0) return false;
            if (LastCapturedDay <= 0) return true;
            return currentDay - LastCapturedDay >= IntervalDays;
        }

        public bool TryRecordFrame(long currentDay, int population, int money, out int writeSlot, out int evictedSlot)
        {
            if (!ShouldCapture(currentDay))
            {
                writeSlot = -1;
                evictedSlot = -1;
                return false;
            }

            if (_count < MaxFrames)
            {
                writeSlot = (_head + _count) % MaxFrames;
                evictedSlot = -1;
                _count++;
            }
            else
            {
                evictedSlot = _head;
                writeSlot = _head;
                _head = (_head + 1) % MaxFrames;
            }

            _frames[writeSlot] = new TimelapseFrameMeta
            {
                Day = currentDay,
                Population = population,
                Money = money
            };
            LastCapturedDay = currentDay;
            return true;
        }

        public int GetStorageSlot(int logicalIndex)
        {
            if ((uint)logicalIndex >= (uint)_count) return -1;
            return (_head + logicalIndex) % MaxFrames;
        }

        public TimelapseFrameMeta GetFrame(int logicalIndex)
        {
            if ((uint)logicalIndex >= (uint)_count) return default;
            return _frames[(_head + logicalIndex) % MaxFrames];
        }

        public SavedTimelapseConfig CaptureConfig()
        {
            if (!Enabled && !PinnedCamera.Valid && LastCapturedDay <= 0)
                return default;
            return new SavedTimelapseConfig
            {
                Enabled = Enabled && PinnedCamera.Valid,
                IntervalDays = IntervalDays,
                MaxFrames = MaxFrames,
                LastCapturedDay = LastCapturedDay,
                PinnedCamera = PinnedCamera
            }.Sanitize();
        }

        public void RestoreConfig(SavedTimelapseConfig config)
        {
            var sanitized = config.Sanitize();
            ClearFrames();
            if (!sanitized.HasData)
            {
                PinnedCamera = default;
                Enabled = false;
                IntervalDays = DefaultIntervalDays;
                MaxFrames = DefaultMaxFrames;
                LastCapturedDay = 0;
                return;
            }

            MaxFrames = sanitized.MaxFrames;
            IntervalDays = sanitized.IntervalDays;
            PinnedCamera = sanitized.PinnedCamera;
            Enabled = sanitized.Enabled;
            LastCapturedDay = sanitized.LastCapturedDay;
        }
    }
}
