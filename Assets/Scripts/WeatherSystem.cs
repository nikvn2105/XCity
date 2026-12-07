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

        internal int RainParticles => _rain != null ? _rain.particleCount : 0;
        internal WeatherKind Kind { get; private set; }
        internal WeatherBlend Visual { get; private set; }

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

        internal void Update(int mapSeed, long day, float minute, bool automatic, int quality, float unscaledDelta, bool visible)
        {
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
            Apply(_transition.FadeMorningMist(minute), quality, visible);
        }

        internal void Preview(WeatherKind kind, int quality)
        {
            Kind = kind;
            _transition = _from = WeatherBlend.For(kind);
            _progress = 1f;
            _roadWetness = _transition.Rain;
            Apply(_transition, quality, visible: true);
        }

        internal void SimulateRainPreview(float seconds, bool restart)
        {
            if (_emitting)
                _rain.Simulate(seconds, withChildren: false, restart: restart, fixedTimeStep: false);
        }

        private void Apply(WeatherBlend weather, int quality, bool visible)
        {
            Visual = weather;
            float wet = quality == 0 ? 0f : weather.Rain;
            Shader.SetGlobalFloat(Wetness, quality == 0 ? 0f : _roadWetness);
            Shader.SetGlobalFloat(WaterRain, wet);
            Shader.SetGlobalFloat(SkyCloud, Mathf.Clamp01(weather.Cloud * 0.72f + weather.Rain));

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
            if (_rain != null) Object.Destroy(_rain.gameObject);
            if (_rainMaterial != null) Object.Destroy(_rainMaterial);
        }
    }
}
