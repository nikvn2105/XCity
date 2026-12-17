using UnityEngine;

namespace XCity
{
    public enum LightingMode
    {
        AutoCycle,
        Day,
        Sunset,
        Night
    }

    internal sealed class DayNightSystem
    {
        // One full day and night takes 24 minutes at 1x speed (1 real minute = 1 game hour).
        public const float CycleDurationSeconds = GameClock.CycleSeconds;
        public const float StartTimeOfDay = GameClock.StartTime; // 10:19 AM

        private readonly Light _sun;
        private readonly Camera _cam;
        private readonly Material _waterMat;
        private float _timeOfDay = StartTimeOfDay;
        private WeatherBlend _weather;
        private bool _skyOnly;
        private float _lightningFlash;
        private bool _hasPhotoTimeOverride;
        private float _photoTimeOverrideHour;

        public LightingMode Mode { get; private set; } = LightingMode.AutoCycle;
        public bool HasPhotoTimeOverride => _hasPhotoTimeOverride;
        public float PhotoTimeOverrideHour => _photoTimeOverrideHour;
        public float NightFactor { get; private set; }
        public float StreetlightFactor { get; private set; }
        internal float ClockMinutes { get; private set; } = GameClock.ClockMinutes(StartTimeOfDay);

        public DayNightSystem(Light sun, Camera cam, Material waterMat)
        {
            _sun = sun;
            _cam = cam;
            _waterMat = waterMat;
            ApplyAtmosphere();
        }

        public void SetMode(LightingMode mode)
        {
            Mode = mode;
            if (mode == LightingMode.Day) _timeOfDay = 0.44f;
            else if (mode == LightingMode.Sunset) _timeOfDay = 0.737f;
            else if (mode == LightingMode.Night) _timeOfDay = 0.92f;
            ApplyAtmosphere();
        }

        public void CycleMode()
        {
            LightingMode next = Mode switch
            {
                LightingMode.AutoCycle => LightingMode.Day,
                LightingMode.Day => LightingMode.Sunset,
                LightingMode.Sunset => LightingMode.Night,
                _ => LightingMode.AutoCycle
            };
            SetMode(next);
        }

        public string GetModeLabel() => Mode switch
        {
            LightingMode.AutoCycle => $"Tự động {FormatClock()}",
            LightingMode.Day => "Ngày",
            LightingMode.Sunset => "Hoàng hôn",
            _ => "Đêm"
        };

        public string FormatClock()
        {
            int totalMinutes = Mathf.FloorToInt(ClockMinutes);
            int hh = (totalMinutes / 60) % 24;
            int mm = (totalMinutes % 60 / 10) * 10;
            return $"{hh:00}:{mm:00}";
        }

        public void SetPhotoTimeOverride(float hour24)
        {
            _hasPhotoTimeOverride = true;
            _photoTimeOverrideHour = V2.PhotoModeRulesV2.NormalizeHour(hour24);
            ClockMinutes = V2.PhotoModeRulesV2.HourToClockMinutes(_photoTimeOverrideHour);
            _timeOfDay = V2.PhotoModeRulesV2.HourToDaylightFraction(_photoTimeOverrideHour);
            ApplyAtmosphere();
        }

        public void ClearPhotoTimeOverride()
        {
            if (!_hasPhotoTimeOverride) return;
            _hasPhotoTimeOverride = false;
            if (Mode == LightingMode.Day) _timeOfDay = 0.44f;
            else if (Mode == LightingMode.Sunset) _timeOfDay = 0.737f;
            else if (Mode == LightingMode.Night) _timeOfDay = 0.92f;
            ApplyAtmosphere();
        }

        // The clock follows simulation ticks. Lighting uses the longer daylight curve independently.
        public void SyncClock(double timeOfDay, WeatherBlend weather = default, bool skyOnly = false, float lightningFlash = 0f)
        {
            _weather = weather;
            _skyOnly = skyOnly;
            _lightningFlash = Mathf.Clamp01(lightningFlash);
            if (_hasPhotoTimeOverride)
            {
                ClockMinutes = V2.PhotoModeRulesV2.HourToClockMinutes(_photoTimeOverrideHour);
                _timeOfDay = V2.PhotoModeRulesV2.HourToDaylightFraction(_photoTimeOverrideHour);
            }
            else
            {
                ClockMinutes = GameClock.ClockMinutes(timeOfDay);
                if (Mode == LightingMode.AutoCycle) _timeOfDay = GameClock.DaylightFraction((float)timeOfDay);
            }
            ApplyAtmosphere();
        }

        private void ApplyAtmosphere()
        {
            var (sunElev, dayFrac, pitchDeg, yawDeg) = DayNightLighting.Sample(_timeOfDay);
            float twilight = (sunElev - 0.08f) / 0.18f;
            float sunsetBand = Mathf.Exp(-twilight * twilight);
            NightFactor = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.18f, 0.16f, sunElev));
            float overhead = _weather.Cloud * 0.60f + _weather.Rain;
            float mist = _weather.Mist;
            float diffuseCloud = _skyOnly ? 0f : overhead;

            float flash = _skyOnly ? 0f : _lightningFlash;

            if (_sun != null)
            {
                _sun.transform.rotation = Quaternion.Euler(pitchDeg, yawDeg, 0f);
                Color noonLight = new Color(1f, 0.975f, 0.93f);
                Color sunsetLight = new Color(1f, 0.80f, 0.65f);
                Color moonLight = new Color(0.60f, 0.70f, 0.87f);
                Color clearLight = Color.Lerp(Color.Lerp(moonLight, noonLight, dayFrac), sunsetLight, sunsetBand * 0.72f);
                Color lightColor = Color.Lerp(clearLight, new Color(0.91f, 0.94f, 0.98f), diffuseCloud * dayFrac * 0.65f);
                if (flash > 0.001f)
                    lightColor = Color.Lerp(lightColor, new Color(0.84f, 0.92f, 1.00f), flash * 0.75f);
                _sun.color = lightColor;
                float intensity = Mathf.Lerp(0.52f, 0.90f, dayFrac) + sunsetBand * 0.14f;
                _sun.intensity = intensity * (1f - diffuseCloud * 0.41f) + flash * 1.45f;
                _sun.shadowStrength = Mathf.Lerp(0.30f, 0.68f, dayFrac) * (1f - diffuseCloud * 0.56f);
            }

            // Sky gradient, ambient, fog and water palette matched so fog equals horizon in every direction.
            float overcastFill = diffuseCloud * dayFrac;
            Color daySky = new Color(0.60f, 0.66f, 0.74f);
            Color sunsetSky = new Color(0.54f, 0.55f, 0.62f);
            Color nightSky = new Color(0.25f, 0.29f, 0.38f);
            Color clearSky = Color.Lerp(Color.Lerp(nightSky, daySky, dayFrac), sunsetSky, sunsetBand * 0.62f);
            RenderSettings.ambientSkyColor = Color.Lerp(clearSky, new Color(0.66f, 0.70f, 0.75f), overcastFill);

            Color dayEq = new Color(0.43f, 0.47f, 0.51f);
            Color sunsetEq = new Color(0.44f, 0.40f, 0.43f);
            Color nightEq = new Color(0.19f, 0.23f, 0.31f);
            Color clearEq = Color.Lerp(Color.Lerp(nightEq, dayEq, dayFrac), sunsetEq, sunsetBand * 0.58f);
            RenderSettings.ambientEquatorColor = Color.Lerp(clearEq, new Color(0.49f, 0.53f, 0.58f), overcastFill);

            Color dayGr = new Color(0.27f, 0.30f, 0.33f);
            Color nightGr = new Color(0.11f, 0.14f, 0.21f);
            RenderSettings.ambientGroundColor = Color.Lerp(nightGr, dayGr, dayFrac);

            Color dayFog = new Color(0.73f, 0.82f, 0.88f);
            Color sunsetFog = new Color(0.80f, 0.64f, 0.55f);
            Color nightFog = new Color(0.085f, 0.12f, 0.19f);
            Color horizon = Color.Lerp(Color.Lerp(nightFog, dayFog, dayFrac), sunsetFog, sunsetBand * 0.54f);

            Color dayZenith = new Color(0.24f, 0.50f, 0.82f);
            Color sunsetZenith = new Color(0.25f, 0.31f, 0.53f);
            Color nightZenith = new Color(0.025f, 0.048f, 0.10f);
            Color zenith = Color.Lerp(Color.Lerp(nightZenith, dayZenith, dayFrac), sunsetZenith, sunsetBand * 0.42f);

            Color greyHorizon = Color.Lerp(new Color(0.09f, 0.12f, 0.18f), new Color(0.53f, 0.60f, 0.65f), dayFrac);
            Color greyZenith = Color.Lerp(new Color(0.045f, 0.066f, 0.10f), new Color(0.36f, 0.42f, 0.49f), dayFrac);
            Color paleMist = new Color(0.79f, 0.84f, 0.83f);
            Color skyHorizon = Color.Lerp(Color.Lerp(horizon, greyHorizon, overhead), paleMist, mist * 0.82f);
            zenith = Color.Lerp(Color.Lerp(zenith, greyZenith, overhead), paleMist, mist * 0.32f);
            if (flash > 0.001f)
            {
                Color flashSky = new Color(0.78f, 0.86f, 0.98f);
                skyHorizon = Color.Lerp(skyHorizon, flashSky, flash * 0.38f);
                zenith = Color.Lerp(zenith, flashSky, flash * 0.34f);
            }
            RenderSettings.fogColor = _skyOnly ? horizon : skyHorizon;
            if (_cam != null) _cam.backgroundColor = skyHorizon;

            Color sunTint = Color.Lerp(new Color(1f, 0.94f, 0.83f), new Color(1f, 0.75f, 0.57f), sunsetBand);
            sunTint.a = dayFrac * (0.12f + sunsetBand * 0.37f) * (1f - overhead * 0.82f);
            if (flash > 0.001f)
            {
                sunTint = Color.Lerp(sunTint, new Color(0.84f, 0.92f, 1.00f, 1f), flash * 0.85f);
                sunTint.a = Mathf.Clamp01(sunTint.a + flash * 0.92f);
            }
            Vector3 sunDir = _sun != null ? -_sun.transform.forward : new Vector3(0.3f, 0.6f, 0.7f);

            Shader.SetGlobalColor("_XCitySkyHorizon", skyHorizon);
            Shader.SetGlobalColor("_XCitySkyZenith", zenith);
            Shader.SetGlobalColor("_XCitySkyGlow", sunTint);
            Shader.SetGlobalVector("_XCitySunDir", new Vector4(sunDir.x, sunDir.y, sunDir.z, 0f));

            if (_waterMat != null)
            {
                Color dayWater = new Color(0.14f, 0.34f, 0.48f);
                Color sunsetWater = new Color(0.24f, 0.29f, 0.40f);
                Color nightWater = new Color(0.05f, 0.12f, 0.22f);
                var tint = Color.Lerp(nightWater, Color.Lerp(dayWater, sunsetWater, sunsetBand * 0.55f), dayFrac);
                _waterMat.color = tint;
                Shader.SetGlobalColor("_XCityWaterDeep", tint);
            }

            Color dayShallow = new Color(0.20f, 0.50f, 0.54f);
            Color sunsetShallow = new Color(0.36f, 0.40f, 0.46f);
            Color nightShallow = new Color(0.08f, 0.18f, 0.28f);
            Shader.SetGlobalColor("_XCityWaterShallow", Color.Lerp(nightShallow, Color.Lerp(dayShallow, sunsetShallow, sunsetBand * 0.55f), dayFrac));

            float lampFade = _hasPhotoTimeOverride
                ? ComputeClockStreetlightFactor(ClockMinutes, NightFactor)
                : Mode switch
                {
                    LightingMode.Day => 0f,
                    LightingMode.Sunset => 0.65f,
                    LightingMode.Night => 1f,
                    _ => ComputeClockStreetlightFactor(ClockMinutes, NightFactor)
                };
            StreetlightFactor = lampFade;
            Shader.SetGlobalFloat("_XCityNight", NightFactor);
            Shader.SetGlobalFloat("_XCityStreetlight", StreetlightFactor);
        }

        private static float ComputeClockStreetlightFactor(float clockMinutes, float nightFactor)
        {
            // Smooth fade-in at dusk (18:00-19:30 -> 1080-1170 min), full all night, smooth fade-out at dawn (05:30-06:30 -> 330-390 min).
            float clockLamp;
            if (clockMinutes >= 1080f)
                clockLamp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1080f, 1170f, clockMinutes));
            else if (clockMinutes < 330f)
                clockLamp = 1f;
            else if (clockMinutes < 390f)
                clockLamp = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(330f, 390f, clockMinutes));
            else
                clockLamp = 0f;
            return Mathf.Max(nightFactor, clockLamp);
        }
    }
}
