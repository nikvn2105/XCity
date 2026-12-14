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
        Rain,
        Evening,
        Menu,
        Stinger
    }

    internal enum FollowKind : byte { None, Vehicle, Citizen }

    internal enum ListeningMode : byte { Overview, Street, FollowOutside, DriverCabin, Pedestrian, Menu }

    internal enum FollowEngine : byte { None, Car, Bus }

    internal enum FootstepPool : byte { PavementLoop, Dry, Wet }

    internal readonly struct EngineMix
    {
        public readonly float IdleGain, DriveGain, BusGain, IdlePitch, DrivePitch, BusPitch;

        public EngineMix(float idleGain, float driveGain, float busGain, float idlePitch, float drivePitch, float busPitch)
        {
            IdleGain = idleGain;
            DriveGain = driveGain;
            BusGain = busGain;
            IdlePitch = idlePitch;
            DrivePitch = drivePitch;
            BusPitch = busPitch;
        }
    }

    internal readonly struct ListeningMix
    {
        public readonly float AmbienceGain, EffectsGain, MusicGain, LowPassHz;
        public readonly float EffectRangeMeters, StereoWidth, WindGain, TrafficGain, MarketGain;
        public readonly float ReverbWetGain, ReverbDecaySeconds, RadioBlend;

        public ListeningMix(float ambienceGain, float effectsGain, float musicGain, float lowPassHz,
            float effectRangeMeters, float stereoWidth, float windGain = 1f, float trafficGain = 1f, float marketGain = 1f,
            float reverbWetGain = 0f, float reverbDecaySeconds = .1f, float radioBlend = 0f)
        {
            AmbienceGain = ambienceGain;
            EffectsGain = effectsGain;
            MusicGain = musicGain;
            LowPassHz = lowPassHz;
            EffectRangeMeters = effectRangeMeters;
            StereoWidth = stereoWidth;
            WindGain = windGain;
            TrafficGain = trafficGain;
            MarketGain = marketGain;
            ReverbWetGain = reverbWetGain;
            ReverbDecaySeconds = reverbDecaySeconds;
            RadioBlend = radioBlend;
        }
    }

    public static class AudioAcoustics
    {
        private const float MinLowPassHeightMeters = 25f;
        private const float MaxLowPassHeightMeters = 300f;
        private const float MaxLowPassCutoffHz = 20000f;
        private const float MinLowPassCutoffHz = 2200f;
        private const float MaxStereoPan = 0.85f;
        internal const float ListeningTransitionSeconds = 0.5f;
        internal const float CabinLowPassHz = 1000f;
        internal const float TyrePassRangeMeters = 24f;
        internal const float TyrePassMinSpeedMps = 5f;

        internal static ListeningMode SelectListeningMode(float cameraHeight, FollowKind followKind, bool driverView, bool menu)
        {
            if (menu) return ListeningMode.Menu;
            return followKind switch
            {
                FollowKind.Vehicle => driverView ? ListeningMode.DriverCabin : ListeningMode.FollowOutside,
                FollowKind.Citizen => ListeningMode.Pedestrian,
                _ => float.IsFinite(cameraHeight) && cameraHeight > 150f ? ListeningMode.Overview : ListeningMode.Street
            };
        }

        internal static ListeningMix GetListeningMix(ListeningMode mode, float cameraHeight, float followedSpeedMps)
        {
            float cutoff = ZoomLowPassCutoffHz(cameraHeight);
            float speed = float.IsFinite(followedSpeedMps) ? Math.Clamp(followedSpeedMps / 25f, 0f, 1f) : 0f;
            return mode switch
            {
                ListeningMode.Overview => new ListeningMix(.65f, .07f, 1f, Math.Min(cutoff, 6000f), 90f, .45f, windGain: 1.35f),
                ListeningMode.FollowOutside => new ListeningMix(1f, 1.12f, .7f, cutoff, 150f, 1f, trafficGain: 1f + .4f * speed),
                ListeningMode.DriverCabin => new ListeningMix(.55f, .55f, .7f, CabinLowPassHz, 120f, .55f,
                    trafficGain: 1f + .25f * speed, reverbWetGain: .28f, reverbDecaySeconds: .22f, radioBlend: 1f),
                ListeningMode.Pedestrian => new ListeningMix(1f, 1f, .35f, cutoff, 80f, 1f, marketGain: 1.25f),
                ListeningMode.Menu => new ListeningMix(0f, 0f, 1f, MaxLowPassCutoffHz, 0f, 0f),
                _ => new ListeningMix(1f, 1f, .7f, cutoff, 180f, 1f)
            };
        }

        internal static ListeningMix InterpolateListeningMix(in ListeningMix from, in ListeningMix to, float elapsedSeconds)
        {
            if (!(elapsedSeconds > 0f)) return from;
            if (elapsedSeconds >= ListeningTransitionSeconds) return to;
            float t = elapsedSeconds / ListeningTransitionSeconds;
            return new ListeningMix(
                Lerp(from.AmbienceGain, to.AmbienceGain, t), Lerp(from.EffectsGain, to.EffectsGain, t),
                Lerp(from.MusicGain, to.MusicGain, t), Lerp(from.LowPassHz, to.LowPassHz, t),
                Lerp(from.EffectRangeMeters, to.EffectRangeMeters, t), Lerp(from.StereoWidth, to.StereoWidth, t),
                Lerp(from.WindGain, to.WindGain, t), Lerp(from.TrafficGain, to.TrafficGain, t),
                Lerp(from.MarketGain, to.MarketGain, t), Lerp(from.ReverbWetGain, to.ReverbWetGain, t),
                Lerp(from.ReverbDecaySeconds, to.ReverbDecaySeconds, t), Lerp(from.RadioBlend, to.RadioBlend, t));
        }

        private static float Lerp(float from, float to, float t) => from + (to - from) * t;

        internal static EngineMix GetEngineMix(FollowEngine engine, float speedMps)
        {
            float speed = float.IsFinite(speedMps) ? Math.Max(0f, speedMps) : 0f;
            float load = Math.Clamp(speed / 25f, 0f, 1f);
            float drive = Math.Clamp((speed - .5f) / 15.5f, 0f, 1f);
            drive = drive * drive * (3f - 2f * drive);
            float level = Lerp(.32f, .82f, load);
            return new EngineMix(
                engine == FollowEngine.Car ? level * (1f - drive) : 0f,
                engine == FollowEngine.Car ? level * drive : 0f,
                engine == FollowEngine.Bus ? level : 0f,
                Lerp(.9f, 1.18f, load), Lerp(.82f, 1.38f, load), Lerp(.85f, 1.27f, load));
        }

        internal static float FootstepsPerSecond(float speedMps)
        {
            if (!float.IsFinite(speedMps) || speedMps <= .05f) return 0f;
            return Lerp(1.8f, 2.2f, Math.Clamp((speedMps - 1.2f) / 2f, 0f, 1f));
        }

        internal static FootstepPool SelectFootstepPool(bool raining, int dryCount, int wetCount)
        {
            if (raining && wetCount > 0) return FootstepPool.Wet;
            return dryCount > 0 ? FootstepPool.Dry : FootstepPool.PavementLoop;
        }

        internal static float FootstepInterval(float stepsPerSecond, float jitter)
        {
            if (!(stepsPerSecond > 0f) || !float.IsFinite(stepsPerSecond)) return 0f;
            float variation = float.IsFinite(jitter) ? Math.Clamp(jitter, -1f, 1f) : 0f;
            return 1f / (stepsPerSecond * (1f + .08f * variation));
        }

        // A roll in [0, count - 1) skips the previous clip when it is still in the pool.
        internal static int FootstepVariant(int count, int previous, int roll)
        {
            if (count <= 0) return -1;
            if (count == 1) return 0;
            if ((uint)previous >= (uint)count) return Math.Clamp(roll, 0, count - 1);
            int pick = Math.Clamp(roll, 0, count - 2);
            return pick >= previous ? pick + 1 : pick;
        }

        internal static bool CanCheckTyrePass(ListeningMode mode, float cooldownSeconds) =>
            cooldownSeconds <= 0f && mode is ListeningMode.Street or ListeningMode.Pedestrian or ListeningMode.FollowOutside;

        internal static float TyrePassGain(float distanceSq, float metersAhead, float speedMps)
        {
            if (!float.IsFinite(distanceSq) || distanceSq < 0f || distanceSq >= TyrePassRangeMeters * TyrePassRangeMeters ||
                !float.IsFinite(metersAhead) || metersAhead < -2f || !float.IsFinite(speedMps) || speedMps < TyrePassMinSpeedMps)
                return 0f;
            float proximity = 1f - MathF.Sqrt(distanceSq) / TyrePassRangeMeters;
            return proximity * Lerp(.35f, .8f, Math.Clamp((speedMps - TyrePassMinSpeedMps) / 20f, 0f, 1f));
        }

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

        public static MusicMood SelectMusicMood(float hour = 12f, bool raining = false, bool morningMist = false,
            bool menu = false, bool stinger = false)
        {
            if (stinger) return MusicMood.Stinger;
            if (menu) return MusicMood.Menu;
            if (raining) return MusicMood.Rain;
            float h = float.IsFinite(hour) ? ((hour % 24f) + 24f) % 24f : 12f;
            if (h < 5.5f || h >= 19.5f) return MusicMood.Night;
            if (h >= 17.5f) return MusicMood.Evening;
            if (morningMist || h < 10.5f) return MusicMood.Morning;
            return MusicMood.Day;
        }

        public static bool IsFestivalStageLive(float hour, bool festivalActive)
        {
            if (festivalActive) return true;
            if (!float.IsFinite(hour)) return false;
            float h = hour % 24f;
            if (h < 0f) h += 24f;
            return h >= 19f || h < 2f;
        }

        internal const float FestivalStageRange = 600f;

        public static (float Volume, float LowPassHz, float CityMusicGain) FestivalStageMix(float distanceMeters)
        {
            const float clearRange = 150f;
            if (!float.IsFinite(distanceMeters)) return (0f, 320f, 1f);
            float t = Math.Clamp((distanceMeters - clearRange) / (FestivalStageRange - clearRange), 0f, 1f);
            float fade = t * t * (3f - 2f * t);
            float volume = 1f - fade;
            float lowPass = 320f * MathF.Pow(18000f / 320f, 1f - t);
            return (volume, lowPass, 1f - .9f * volume);
        }

        internal static int ResolveMusicPoolIndex(MusicMood mood, ReadOnlySpan<bool> available)
        {
            int index = (int)mood;
            if (index < available.Length && available[index]) return index;
            // A missing stinger uses the milestone UI cue. Stingers and menu themes stay out of the city playlist.
            if (mood == MusicMood.Stinger) return -1;
            int day = (int)MusicMood.Day;
            if (day < available.Length && available[day]) return day;
            for (int i = 0; i < available.Length && i < (int)MusicMood.Menu; i++)
                if (available[i]) return i;
            return -1;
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
