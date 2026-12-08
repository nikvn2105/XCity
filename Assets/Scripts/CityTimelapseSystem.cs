using System;
using UnityEngine;

namespace XCity
{
    /// <summary>
    /// Captures lightweight off-screen City Time-lapse frames from a pinned camera pose
    /// into a bounded ring buffer (30–60 frames) and drives playback inside Photo Mode.
    /// Zero allocations on hot-path TryAutoCapture (when not due) and StepPlayback.
    /// </summary>
    internal sealed class CityTimelapseSystem : IDisposable
    {
        private const int FrameWidth = 480;
        private const int FrameHeight = 270;
        private const float OrbitFloorPitch = 8f;
        private const float GroundClearance = 1.8f;

        private readonly Texture2D[] _textures = new Texture2D[V2.TimelapseScheduleV2.MaxMaxFrames];
        private readonly Rect _readRect = new Rect(0f, 0f, FrameWidth, FrameHeight);
        private RenderTexture _scratchRt;
        private float _playbackTimer;

        internal V2.TimelapseScheduleV2 Schedule { get; } = new V2.TimelapseScheduleV2();
        internal bool IsPlaying { get; private set; }
        internal int PlaybackFps { get; private set; } = 4;
        internal int CurrentFrameIndex { get; private set; }
        internal int FrameCount => Schedule.FrameCount;
        internal bool HasFrames => Schedule.FrameCount > 0;

        internal Texture2D CurrentTexture => GetFrameTexture(CurrentFrameIndex);
        internal V2.TimelapseFrameMeta CurrentMeta => Schedule.GetFrame(CurrentFrameIndex);

        internal void PinCamera(V2.SavedCamera camera, bool enableAutoCapture = true)
        {
            Schedule.PinCamera(camera);
            if (enableAutoCapture && Schedule.HasPinnedCamera)
                Schedule.SetEnabled(true);
        }

        internal void SetEnabled(bool enabled) => Schedule.SetEnabled(enabled);

        internal void SetIntervalDays(int days) => Schedule.SetIntervalDays(days);

        internal void SetPlaying(bool playing)
        {
            if (Schedule.FrameCount <= 0)
            {
                IsPlaying = false;
                return;
            }
            IsPlaying = playing;
            _playbackTimer = 0f;
        }

        internal void TogglePlayback() => SetPlaying(!IsPlaying);

        internal void SetPlaybackFps(int fps)
        {
            PlaybackFps = V2.TimelapseScheduleV2.NormalizePlaybackFps(fps);
        }

        internal void SeekFrame(int logicalIndex)
        {
            int count = Schedule.FrameCount;
            if (count <= 0)
            {
                CurrentFrameIndex = 0;
                return;
            }
            CurrentFrameIndex = Mathf.Clamp(logicalIndex, 0, count - 1);
            _playbackTimer = 0f;
        }

        internal Texture2D GetFrameTexture(int logicalIndex)
        {
            int slot = Schedule.GetStorageSlot(logicalIndex);
            return slot >= 0 && slot < _textures.Length ? _textures[slot] : null;
        }

        internal bool StepPlayback(float unscaledDelta)
        {
            if (!IsPlaying || Schedule.FrameCount <= 1) return false;
            if (unscaledDelta <= 0f || !float.IsFinite(unscaledDelta)) return false;
            float frameStep = 1f / PlaybackFps;
            _playbackTimer += unscaledDelta;
            if (_playbackTimer < frameStep) return false;
            int advance = (int)(_playbackTimer / frameStep);
            _playbackTimer -= advance * frameStep;
            CurrentFrameIndex = (CurrentFrameIndex + advance) % Schedule.FrameCount;
            return true;
        }

        internal bool TryAutoCapture(Camera cam, V2.RestoredCityV2 city, long currentDay)
        {
            if (cam == null || city == null || !Schedule.ShouldCapture(currentDay))
                return false;
            return CaptureNow(cam, city, currentDay);
        }

        internal bool CaptureNow(Camera cam, V2.RestoredCityV2 city, long currentDay)
        {
            if (cam == null || city == null || !Schedule.HasPinnedCamera) return false;
            if (!Schedule.TryRecordFrame(currentDay, city.Economy.Population, city.Economy.Money,
                out int writeSlot, out _))
                return false;

            EnsureScratchTarget();
            Texture2D target = _textures[writeSlot];
            if (target == null)
            {
                target = new Texture2D(FrameWidth, FrameHeight, TextureFormat.RGB24, mipChain: false)
                {
                    hideFlags = HideFlags.DontSave,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                _textures[writeSlot] = target;
            }

            Transform camTransform = cam.transform;
            Vector3 savedPos = camTransform.position;
            Quaternion savedRot = camTransform.rotation;
            float savedFov = cam.fieldOfView;
            RenderTexture savedCamTarget = cam.targetTexture;
            RenderTexture savedActive = RenderTexture.active;

            try
            {
                PositionCameraForPin(camTransform, Schedule.PinnedCamera, city.Terrain);
                cam.fieldOfView = V2.PhotoModeRulesV2.DefaultFov;
                cam.targetTexture = _scratchRt;
                cam.Render();

                RenderTexture.active = _scratchRt;
                target.ReadPixels(_readRect, 0, 0, recalculateMipMaps: false);
                target.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            }
            finally
            {
                cam.targetTexture = savedCamTarget;
                RenderTexture.active = savedActive;
                cam.fieldOfView = savedFov;
                camTransform.SetPositionAndRotation(savedPos, savedRot);
            }

            if (!IsPlaying)
                CurrentFrameIndex = Mathf.Max(0, Schedule.FrameCount - 1);
            return true;
        }

        private static void PositionCameraForPin(Transform camTransform, V2.SavedCamera pin, V2.ContinuousHeightmap terrain)
        {
            float maxBound = terrain.WorldSize;
            float tx = Mathf.Clamp(pin.Target.X, 0f, maxBound);
            float tz = Mathf.Clamp(pin.Target.Z, 0f, maxBound);
            float ty = Mathf.Max(pin.Target.Y, terrain.SampleHeight(tx, tz));
            var target = new Vector3(tx, ty, tz);

            float orbitPitch = Mathf.Max(pin.Pitch, OrbitFloorPitch);
            Quaternion rot = Quaternion.Euler(orbitPitch, pin.Yaw, 0f);
            Vector3 pos = target + rot * new Vector3(0f, 0f, -Mathf.Max(6f, pin.Distance));
            float floorY = Mathf.Max(0f, terrain.SampleHeight(
                Mathf.Clamp(pos.x, 0f, maxBound), Mathf.Clamp(pos.z, 0f, maxBound))) + GroundClearance;
            if (pos.y < floorY) pos.y = floorY;

            camTransform.position = pos;
            camTransform.LookAt(target);
            if (pin.Pitch < orbitPitch)
                camTransform.Rotate(pin.Pitch - orbitPitch, 0f, 0f, Space.Self);
        }

        private void EnsureScratchTarget()
        {
            if (_scratchRt != null) return;
            _scratchRt = new RenderTexture(FrameWidth, FrameHeight, 16, RenderTextureFormat.ARGB32)
            {
                hideFlags = HideFlags.DontSave,
                antiAliasing = 1
            };
            _scratchRt.Create();
        }

        internal void ClearFrames()
        {
            Schedule.ClearFrames();
            IsPlaying = false;
            CurrentFrameIndex = 0;
            _playbackTimer = 0f;
            DestroyTextures();
        }

        internal void RestoreFromCity(V2.RestoredCityV2 city)
        {
            IsPlaying = false;
            CurrentFrameIndex = 0;
            _playbackTimer = 0f;
            DestroyTextures();
            if (city != null) Schedule.RestoreConfig(city.Timelapse);
            else Schedule.RestoreConfig(default);
        }

        internal void SyncToCity(V2.RestoredCityV2 city)
        {
            if (city != null)
                city.Timelapse = Schedule.CaptureConfig();
        }

        private void DestroyTextures()
        {
            for (int i = 0; i < _textures.Length; i++)
            {
                if (_textures[i] != null)
                {
                    UnityEngine.Object.Destroy(_textures[i]);
                    _textures[i] = null;
                }
            }
        }

        public void Dispose()
        {
            IsPlaying = false;
            DestroyTextures();
            if (_scratchRt != null)
            {
                _scratchRt.Release();
                UnityEngine.Object.Destroy(_scratchRt);
                _scratchRt = null;
            }
        }
    }
}
