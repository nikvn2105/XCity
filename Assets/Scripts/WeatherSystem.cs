using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed class WeatherSystem : System.IDisposable
    {
        private const float TransitionSeconds = 30f;
        private const float DryingSeconds = 7f;
        private static readonly int Wetness = Shader.PropertyToID("_XCityWetness");
        private static readonly int WaterRain = Shader.PropertyToID("_XCityWaterRain");
        private static readonly int SkyCloud = Shader.PropertyToID("_XCitySkyCloud");
        private static readonly int LowMist = Shader.PropertyToID("_XCityLowMist");
        private static readonly int CloudScale = Shader.PropertyToID("_XCityCloudScale");

        private readonly Transform _camera;
        private readonly ParticleSystem _rain;
        private readonly Material _rainMaterial;
        private long _lastDay = long.MinValue;
        private WeatherSchedule _schedule;
        private WeatherBlend _from, _transition;
        private float _progress;
        private float _roadWetness;
        private int _particleLimit;
        private bool _emitting;
        private uint _rng = 0x51A7F3C9u;
        private float _nextLightningTimer = 10f;
        private float _lightningElapsed = 1f;
        private float _lightningDuration;
        private bool _pendingStrike;
        private float _pendingThunderDelay;
        private float _pendingThunderPan;
        private bool _hasPhotoWeatherOverride;
        private WeatherKind _photoWeatherOverride;
        private float _savedRoadWetness;

        internal int RainParticles => _rain != null ? _rain.particleCount : 0;
        internal bool HasPhotoWeatherOverride => _hasPhotoWeatherOverride;
        internal WeatherKind PhotoWeatherOverride => _photoWeatherOverride;
        internal WeatherKind Kind { get; private set; }
        internal WeatherBlend Visual { get; private set; }
        internal float LightningFlash { get; private set; }

        internal bool ConsumeLightningStrike(out float thunderDelay, out float pan)
        {
            if (!_pendingStrike)
            {
                thunderDelay = 0f;
                pan = 0f;
                return false;
            }
            _pendingStrike = false;
            thunderDelay = _pendingThunderDelay;
            pan = _pendingThunderPan;
            return true;
        }

        internal WeatherSystem(Transform camera, Transform parent)
        {
            _camera = camera;
            Shader shader = Resources.Load<Shader>("XCityRainStreak");
            if (shader == null) return;

            _rainMaterial = new Material(shader);
            var emitter = new GameObject("CameraRain");
            emitter.SetActive(false);
            emitter.transform.SetParent(parent, false);
            emitter.transform.rotation = Quaternion.LookRotation(new Vector3(0.14f, -1f, 0.09f), Vector3.forward);

            _rain = emitter.AddComponent<ParticleSystem>();
            var main = _rain.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;
            main.startLifetime = 0.67f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(19f, 25f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.026f, 0.058f);
            main.startColor = new Color(0.77f, 0.86f, 1f, 0.53f);
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var shape = _rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(28f, 28f, 0.15f);
            var renderer = emitter.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 2.6f;
            renderer.velocityScale = 0.052f;
            renderer.sharedMaterial = _rainMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            emitter.SetActive(true);
        }

        internal void SetPhotoWeatherOverride(WeatherKind kind, int quality)
        {
            if (!_hasPhotoWeatherOverride)
                _savedRoadWetness = _roadWetness;
            _hasPhotoWeatherOverride = true;
            _photoWeatherOverride = kind;
            Kind = kind;
            WeatherBlend forced = WeatherBlend.For(kind);
            _roadWetness = forced.Rain;
            LightningFlash = 0f;
            _lightningDuration = 0f;
            _pendingStrike = false;
            Apply(forced, quality, visible: true);
        }

        internal void ClearPhotoWeatherOverride()
        {
            if (!_hasPhotoWeatherOverride) return;
            _hasPhotoWeatherOverride = false;
            _roadWetness = _savedRoadWetness;
        }

        internal void SetPhotoCloudScale(float? scale)
        {
            Shader.SetGlobalFloat(CloudScale, scale.HasValue ? V2.PhotoModeRulesV2.ClampCloudScale(scale.Value) : 0f);
        }

        internal void Update(int mapSeed, long day, float minute, bool automatic, int quality, float unscaledDelta, bool visible)
        {
            if (_hasPhotoWeatherOverride)
            {
                Kind = _photoWeatherOverride;
                WeatherBlend forced = WeatherBlend.For(_photoWeatherOverride);
                _roadWetness = forced.Rain;
                LightningFlash = 0f;
                _lightningDuration = 0f;
                _pendingStrike = false;
                Apply(forced, quality, visible);
                return;
            }

            bool first = _lastDay == long.MinValue;
            if (_lastDay != day)
            {
                _schedule = new WeatherSchedule(mapSeed, day);
                _lastDay = day;
            }

            WeatherKind wanted = automatic ? _schedule.At(minute) : WeatherKind.Sunny;
            if (first || wanted != Kind)
            {
                _from = _transition;
                Kind = wanted;
                _progress = first ? 1f : 0f;
            }

            _progress = Mathf.Min(1f, _progress + unscaledDelta / TransitionSeconds);
            float eased = _progress * _progress * (3f - 2f * _progress);
            _transition = WeatherBlend.Mix(_from, WeatherBlend.For(Kind), eased);
            float wetTarget = Kind == WeatherKind.Rain ? _transition.Rain :
                _transition.Rain > .005f ? _roadWetness : 0f;
            _roadWetness = first ? wetTarget : Mathf.MoveTowards(_roadWetness, wetTarget, unscaledDelta / DryingSeconds);
            WeatherBlend visual = _transition.FadeMorningMist(minute);
            StepLightning(unscaledDelta, quality, visible, visual.Rain);
            Apply(visual, quality, visible);
        }

        internal void Preview(WeatherKind kind, int quality)
        {
            Kind = kind;
            _transition = _from = WeatherBlend.For(kind);
            _progress = 1f;
            _roadWetness = _transition.Rain;
            LightningFlash = 0f;
            _lightningDuration = 0f;
            _pendingStrike = false;
            Apply(_transition, quality, visible: true);
        }

        internal void SimulateRainPreview(float seconds, bool restart)
        {
            if (_emitting)
                _rain.Simulate(seconds, withChildren: false, restart: restart, fixedTimeStep: false);
        }

        private void StepLightning(float dt, int quality, bool visible, float rain)
        {
            if (dt < 0f || !float.IsFinite(dt)) dt = 0f;
            if (!visible || quality == 0 || rain < 0.70f)
            {
                LightningFlash = 0f;
                _lightningDuration = 0f;
                if (_nextLightningTimer < 6f) _nextLightningTimer = NextRange(8f, 16f);
                return;
            }

            if (_lightningDuration > 0f && _lightningElapsed < _lightningDuration)
            {
                float u = Mathf.Clamp01(_lightningElapsed / _lightningDuration);
                float fade = 1f - u;
                LightningFlash = fade * fade;
                _lightningElapsed += dt;
            }
            else
            {
                LightningFlash = 0f;
                _lightningDuration = 0f;
            }

            if ((_nextLightningTimer -= dt) <= 0f)
            {
                _lightningDuration = NextRange(0.15f, 0.30f);
                _lightningElapsed = 0f;
                LightningFlash = 1f;
                _pendingStrike = true;
                _pendingThunderDelay = NextRange(0.6f, 2.0f);
                _pendingThunderPan = NextRange(-0.45f, 0.45f);
                _nextLightningTimer = NextRange(14f, 38f);
            }
        }

        private float NextRange(float min, float max)
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            float t = (_rng & 0x00FFFFFFu) * (1f / 16777216f);
            return min + (max - min) * t;
        }

        private void Apply(WeatherBlend weather, int quality, bool visible)
        {
            Visual = weather;
            float wet = quality == 0 ? 0f : weather.Rain;
            Shader.SetGlobalFloat(Wetness, quality == 0 ? 0f : _roadWetness);
            Shader.SetGlobalFloat(WaterRain, wet);
            Shader.SetGlobalFloat(SkyCloud, Mathf.Clamp01(weather.Cloud * 0.72f + weather.Rain));
            Shader.SetGlobalFloat(LowMist, quality == 0 ? 0f : weather.Mist);

            if (_rain == null) return;
            if (!visible || wet < 0.005f)
            {
                if (_emitting) _rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _emitting = false;
                return;
            }

            int limit = quality == 1 ? 300 : 600;
            if (_particleLimit != limit)
            {
                _rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = _rain.main;
                main.maxParticles = limit;
                _particleLimit = limit;
            }

            var emission = _rain.emission;
            emission.rateOverTime = limit * wet / 0.67f;
            Vector3 ahead = Vector3.ProjectOnPlane(_camera.forward, Vector3.up);
            _rain.transform.position = _camera.position + ahead * 11f + Vector3.up * 5f;
            if (!_rain.isPlaying) _rain.Play();
            _emitting = true;
        }

        public void Dispose()
        {
            Shader.SetGlobalFloat(Wetness, 0f);
            Shader.SetGlobalFloat(WaterRain, 0f);
            Shader.SetGlobalFloat(SkyCloud, 0f);
            Shader.SetGlobalFloat(LowMist, 0f);
            Shader.SetGlobalFloat(CloudScale, 0f);
            if (_rain != null) Object.Destroy(_rain.gameObject);
            if (_rainMaterial != null) Object.Destroy(_rainMaterial);
        }
    }
}
