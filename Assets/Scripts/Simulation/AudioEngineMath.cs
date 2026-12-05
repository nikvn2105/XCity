using System;

namespace XCity
{
    public enum BuildMaterialKind : byte
    {
        Default,
        Nature,
        RoadAsphalt,
        SteelIndustrial,
        PortConcrete,
        UpgradeChime
    }

    public enum MusicMood : byte
    {
        Morning,
        Day,
        Night,
        Rain
    }

    public static class AudioAcoustics
    {
        private const float MinLowPassHeightMeters = 25f;
        private const float MaxLowPassHeightMeters = 300f;
        private const float MaxLowPassCutoffHz = 20000f;
        private const float MinLowPassCutoffHz = 2200f;
        private const float MaxStereoPan = 0.85f;

        public static float ZoomLowPassCutoffHz(float cameraHeight)
        {
            if (!float.IsFinite(cameraHeight) || cameraHeight <= MinLowPassHeightMeters)
                return MaxLowPassCutoffHz;
            if (cameraHeight >= MaxLowPassHeightMeters)
                return MinLowPassCutoffHz;

            float t = (cameraHeight - MinLowPassHeightMeters) / (MaxLowPassHeightMeters - MinLowPassHeightMeters);
            return MaxLowPassCutoffHz * MathF.Pow(MinLowPassCutoffHz / MaxLowPassCutoffHz, t);
        }

        public static bool SpatialPanAndGain(
            float listenerX, float listenerZ,
            float rightX, float rightZ,
            float sourceX, float sourceZ,
            float maxRange,
            out float pan, out float gain)
        {
            pan = 0f;
            gain = 0f;
            if (!float.IsFinite(listenerX + listenerZ + rightX + rightZ + sourceX + sourceZ + maxRange) || maxRange <= 0f)
                return false;

            float dx = sourceX - listenerX;
            float dz = sourceZ - listenerZ;
            float distSq = dx * dx + dz * dz;
            float maxRangeSq = maxRange * maxRange;
            if (distSq >= maxRangeSq)
                return false;

            float dist = MathF.Sqrt(distSq);
            float norm = 1f - dist / maxRange;
            gain = norm * norm;

            if (dist > 1e-4f)
            {
                float rightLenSq = rightX * rightX + rightZ * rightZ;
                if (rightLenSq > 1e-8f)
                {
                    float dot = (dx * rightX + dz * rightZ) / (dist * MathF.Sqrt(rightLenSq));
                    pan = Math.Clamp(dot * MaxStereoPan, -MaxStereoPan, MaxStereoPan);
                }
            }

            return true;
        }

        public static MusicMood SelectMusicMood(float hour, bool raining, bool morningMist)
        {
            if (raining) return MusicMood.Rain;
            float h = float.IsFinite(hour) ? ((hour % 24f) + 24f) % 24f : 12f;
            if (h < 5.5f || h >= 19.5f) return MusicMood.Night;
            if (morningMist || h < 10.5f) return MusicMood.Morning;
            return MusicMood.Day;
        }
    }

    public struct SmartDuckingEnvelope
    {
        public const float MinGain = 0.4f;
        public const float AttackSeconds = 0.08f;
        public const float ReleaseSeconds = 0.60f;

        // Stored as attenuation (1 - gain) so default(SmartDuckingEnvelope) starts at CurrentGain == 1f.
        private float _duckAmount;
        private float _targetDuck;
        private float _holdRemaining;

        public float CurrentGain => 1f - _duckAmount;
        public bool IsDucking => _duckAmount > 0f || _targetDuck > 0f || _holdRemaining > 0f;

        public void Trigger(float targetGain, float holdSeconds)
        {
            float clampedGain = float.IsFinite(targetGain) ? Math.Clamp(targetGain, MinGain, 1f) : 1f;
            float desiredDuck = 1f - clampedGain;
            if (desiredDuck > _targetDuck) _targetDuck = desiredDuck;

            float clampedHold = float.IsFinite(holdSeconds) && holdSeconds > 0f ? holdSeconds : 0f;
            if (clampedHold > _holdRemaining) _holdRemaining = clampedHold;
        }

        public float Step(float dt)
        {
            if (!float.IsFinite(dt) || dt <= 0f)
                return CurrentGain;

            if (_duckAmount < _targetDuck)
            {
                float attackStep = dt / AttackSeconds;
                _duckAmount = Math.Min(_targetDuck, _duckAmount + attackStep);
                if (_holdRemaining > 0f)
                    _holdRemaining = Math.Max(0f, _holdRemaining - dt);
                else if (_duckAmount >= _targetDuck)
                    _targetDuck = 0f;
            }
            else if (_holdRemaining > 0f)
            {
                _holdRemaining = Math.Max(0f, _holdRemaining - dt);
                if (_holdRemaining <= 0f)
                    _targetDuck = 0f;
            }
            else if (_duckAmount > 0f)
            {
                float releaseStep = dt / ReleaseSeconds;
                _duckAmount = Math.Max(0f, _duckAmount - releaseStep);
            }

            return CurrentGain;
        }

        public void Reset()
        {
            _duckAmount = 0f;
            _targetDuck = 0f;
            _holdRemaining = 0f;
        }
    }

    public sealed class MusicShuffleBag
    {
        private readonly int[] _order;
        private int _cursor;
        private int _lastReturned = -1;

        public int Count => _order.Length;

        public MusicShuffleBag(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count), "Count cannot be negative.");
            _order = new int[count];
            for (int i = 0; i < count; i++) _order[i] = i;
            _cursor = count;
        }

        public int Next(Random rng)
        {
            if (rng == null) throw new ArgumentNullException(nameof(rng));
            int count = _order.Length;
            if (count == 0) return -1;
            if (count == 1)
            {
                _lastReturned = 0;
                return 0;
            }

            if (_cursor >= count)
            {
                for (int i = count - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    int tmp = _order[i];
                    _order[i] = _order[j];
                    _order[j] = tmp;
                }

                if (_lastReturned >= 0 && _order[0] == _lastReturned)
                {
                    int swapIdx = 1 + rng.Next(count - 1);
                    int tmp = _order[0];
                    _order[0] = _order[swapIdx];
                    _order[swapIdx] = tmp;
                }

                _cursor = 0;
            }

            int pick = _order[_cursor++];
            _lastReturned = pick;
            return pick;
        }

        public void Reset()
        {
            _cursor = _order.Length;
            _lastReturned = -1;
        }

        public static float NextBreathingGapSeconds(Random rng)
        {
            if (rng == null) throw new ArgumentNullException(nameof(rng));
            return 18f + (float)rng.NextDouble() * (45f - 18f);
        }
    }
}
