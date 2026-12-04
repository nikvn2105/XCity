#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static bool LightingEvidencePreview =>
            Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityLightingEvidence") >= 0;

        private IEnumerator RunLightingEvidence()
        {
            IEnumerator steps = CaptureLightingEvidence();
            while (true)
            {
                try
                {
                    if (!steps.MoveNext()) yield break;
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                    yield break;
                }
                yield return steps.Current;
            }
        }

        private IEnumerator CaptureLightingEvidence()
        {
            Application.runInBackground = true;
            _simSpeed = 0f;
            Time.timeScale = 0f;
            _graphicsLevel = DefaultGraphics;
            ApplyDisplaySettings();
            yield return null;

            var terrain = _worldV2.City.Terrain;
            var start = terrain.StartPosition;
            Vector3 city = Ground(start.X, start.Z);
            Vector3 near = city + new Vector3(-10f, 0f, -10f);
            string folder = _previewOutput;
            using (var capture = new StarterPreviewCapture(_cam))
            {
                Shot("terrain-day", Hill(), 42f, 32f, 218f, LightingMode.Day);
                Shot("city-day", city, 235f, 66f, 315f, LightingMode.Day);
                Shot("street-day", near, 26f, 28f, 315f, LightingMode.Day);
                Shot("street-night", near, 26f, 28f, 315f, LightingMode.Night);
                Shot("street-rain", near, 26f, 28f, 315f, LightingMode.Day, WeatherKind.Rain);
                Shot("city-cloudy", city, 92f, 42f, 315f, LightingMode.Day, WeatherKind.Cloudy);
                Shot("city-sunset", city, 92f, 42f, 315f, LightingMode.Sunset);
                Shot("city-dawn", city, 92f, 42f, 315f, LightingMode.AutoCycle);
                Shot("city-day-close", city, 92f, 42f, 315f, LightingMode.Day);

                void Shot(string name, Vector3 focus, float distance, float pitch, float yaw,
                    LightingMode time, WeatherKind weather = WeatherKind.Sunny)
                {
                    _dayNight.SetMode(time);
                    _weatherPreview = weather;
                    Frame(focus, distance, pitch, yaw);
                    SyncWeatherAndClock();
                    if (time == LightingMode.AutoCycle) _dayNight.SyncClock(.1703, _weather.Visual);
                    Shader.SetGlobalFloat("_XCityTime", 12.5f);
                    if (weather == WeatherKind.Rain) _weather.SimulateRainPreview(.9f, restart: true);
                    capture.Write(Path.Combine(folder, name + ".png"));
                }
            }

            Debug.Log("XCITY_LIGHTING photos=complete");
            // Use the same handlers as the buttons, with the live UI visible.
            _dayNight.SetMode(LightingMode.Night);
            CycleLightingMode();
            CheckReview(_dayNight.Mode == LightingMode.AutoCycle, "night did not return to the automatic clock");
            _dayNight.SyncClock(0d);
            float maxAngle = 0f, maxIntensity = 0f, maxNight = 0f;
            for (int minute = 1; minute <= 1440; minute++)
            {
                Quaternion previousRotation = _sunLight.transform.rotation;
                float previousIntensity = _sunLight.intensity, previousNight = _dayNight.NightFactor;
                _dayNight.SyncClock(minute / 1440d);
                maxAngle = Mathf.Max(maxAngle, Quaternion.Angle(previousRotation, _sunLight.transform.rotation));
                maxIntensity = Mathf.Max(maxIntensity, Mathf.Abs(_sunLight.intensity - previousIntensity));
                maxNight = Mathf.Max(maxNight, Mathf.Abs(_dayNight.NightFactor - previousNight));
            }
            File.WriteAllText(Path.Combine(folder, "transition.txt"), FormattableString.Invariant(
                $"Largest change per game minute: rotation={maxAngle:F3} degrees; intensity={maxIntensity:F4}; night={maxNight:F4}\n"));
            _dayNight.SetMode(LightingMode.Day);
            SetGraphicsLevel(0);
            CheckReview(_sunLight.shadows == LightShadows.None, "Low still casts shadows");
            SetGraphicsLevel(1);
            CheckReview(_sunLight.shadows != LightShadows.None, "Medium lacks shadows");
            SetGraphicsLevel(3);
            CheckReview(QualitySettings.shadowCascades > 0, "Ultra lacks cascades");
            SetGraphicsLevel(DefaultGraphics);
            CheckReview(_graphicsLevel == 2 && QualitySettings.antiAliasing == 4, "High was not restored");
            _buildGroups[0].Button.onClick.Invoke();
            CheckReview(_openBuildCategory != null, "could not open the road-building menu");
            Frame(near, 43f, 42f, 315f);
            yield return new WaitForEndOfFrame();
            var hud = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, "build-ui.png"), hud.EncodeToPNG());
            Destroy(hud);
            _buildViewButton.onClick.Invoke();
            Debug.Log("XCITY_LIGHTING_CHECKS modes=pass presets=pass build=pass");

            var configured = (_sunLight.shadows, QualitySettings.shadowResolution,
                QualitySettings.shadowDistance, QualitySettings.shadowCascades);
            const int frames = 90;
            var timing = new FrameTiming[1];
            foreach (string setting in new[] { "configured", "legacy" })
            {
                ShadowSetting(setting);
                string name = setting == "configured" ? "live.csv" : "live-legacy.csv";
                using var live = new StreamWriter(Path.Combine(folder, name));
                live.WriteLine("frame,elapsed_ms,gpu_ms");
                for (int frame = -20; frame < frames; frame++)
                {
                    Move(Mathf.Max(0, frame) / (float)(frames - 1));
                    FrameTimingManager.CaptureFrameTimings();
                    yield return null;
                    if (frame < 0) continue;
                    uint seen = FrameTimingManager.GetLatestTimings(1, timing);
                    double gpu = seen > 0 ? timing[0].gpuFrameTime : 0d;
                    live.WriteLine(FormattableString.Invariant($"{frame},{Time.unscaledDeltaTime * 1000f:F3},{gpu:F3}"));
                }
            }

            Debug.Log("XCITY_LIGHTING live-timing=complete");

            // As in the weather benchmark, a one-pixel readback waits for the fixed-size render.
            // Both shadow budgets run twice in opposite order on this runner.
            File.WriteAllText(Path.Combine(folder, "config.txt"), FormattableString.Invariant(
                $"Unity={Application.unityVersion}\nDevice={SystemInfo.graphicsDeviceName}\nAPI={SystemInfo.graphicsDeviceType}\nCPU={SystemInfo.processorType}\nViewport={Screen.width}x{Screen.height}\nFPS cap={Application.targetFrameRate}\nMap={_worldV2.City.Map.Style}/{_worldV2.City.Map.Seed}\nPreset={_graphicsLevel}\nMSAA={QualitySettings.antiAliasing}\nConfigured shadows={configured}\n"));
            var target = new RenderTexture(Screen.width, Screen.height, 24)
                { antiAliasing = Mathf.Max(1, QualitySettings.antiAliasing) };
            var pixel = new Texture2D(1, 1, TextureFormat.RGB24, false);
            _cam.targetTexture = target;
            using (var raw = new StreamWriter(Path.Combine(folder, "shadow-probe.csv")))
            {
                raw.WriteLine("setting,frame,render_wait_ms");
                foreach (string setting in new[] { "configured", "legacy", "legacy", "configured" })
                {
                    ShadowSetting(setting);
                    for (int i = -8; i < 48; i++)
                    {
                        Move(Mathf.Max(0, i) / 47f);
                        _worldV2.Draw(_cam, _camTarget, false);
                        double startTime = Time.realtimeSinceStartupAsDouble;
                        _cam.Render();
                        var active = RenderTexture.active;
                        RenderTexture.active = target;
                        pixel.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                        RenderTexture.active = active;
                        if (i >= 0) raw.WriteLine(FormattableString.Invariant(
                            $"{setting},{i},{(Time.realtimeSinceStartupAsDouble - startTime) * 1000d:F3}"));
                    }
                }
            }
            _cam.targetTexture = null;
            Destroy(pixel);
            Destroy(target);
            Debug.Log("XCITY_LIGHTING_EVIDENCE pass");
            Application.Quit();

            Vector3 Ground(float x, float z) => new Vector3(x, terrain.SampleHeight(x, z), z);

            Vector3 Hill()
            {
                Vector3 peak = city;
                for (int dx = -80; dx <= 80; dx += 8)
                for (int dz = -80; dz <= 80; dz += 8)
                {
                    Vector3 point = Ground(city.x + dx, city.z + dz);
                    if (point.y > peak.y) peak = point;
                }
                return peak;
            }

            void Frame(Vector3 center, float distance, float pitch, float yaw)
            {
                _camTarget = center;
                _camDistance = distance;
                _camPitch = pitch;
                _camYaw = yaw;
                UpdateCameraTransform();
                _worldV2.Draw(_cam, center, false);
            }

            void ShadowSetting(string setting)
            {
                bool legacy = setting == "legacy";
                _sunLight.shadows = configured.Item1;
                QualitySettings.shadowResolution = legacy ? ShadowResolution.High : configured.Item2;
                QualitySettings.shadowDistance = legacy ? 220f : configured.Item3;
                QualitySettings.shadowCascades = legacy ? 2 : configured.Item4;
            }

            void Move(float t)
            {
                float zoom = Mathf.Sin(Mathf.PI * t);
                _camTarget = city + new Vector3(Mathf.Lerp(-30f, 22f, t), 0f, zoom * 18f);
                _camTarget.y = FocusSurfaceY(_camTarget.x, _camTarget.z);
                _camPitch = Mathf.Lerp(48f, 31f, zoom);
                _camYaw = Mathf.Lerp(290f, 355f, t);
                _camDistance = Mathf.Lerp(100f, 28f, zoom);
                UpdateCameraTransform();
            }
        }
    }
}
#endif
