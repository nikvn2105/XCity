using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static readonly int WetnessAudioId = Shader.PropertyToID("_XCityWetness");
        private static readonly string[] AudioVolumeLabels = {
            UiText.AudioMaster, UiText.AudioEffects, UiText.AudioAmbience, UiText.AudioMusic
        };
        private AmbienceSample _ambienceSample;
        private bool _audioMetroNearby;
        private float _audioSampleTime, _sirenCooldown, _trafficPan, _busDoorDelay;
        private Vector3 _busDoorPosition;
        private GameObject _audioSettingsPanel;

        private void UpdateCityAudio(bool cityActive, bool streetVisible)
        {
            if (_audio == null || !_audio.Enabled) return;
            float dt = Time.unscaledDeltaTime;
            _ambienceSample.Active = cityActive;
            _ambienceSample.Height = Mathf.Max(0f, _cam.transform.position.y - _camTarget.y);
            _ambienceSample.Hour = _dayNight.ClockMinutes / 60f;
            _ambienceSample.Rain = Mathf.Clamp01(Shader.GetGlobalFloat(WetnessAudioId));
            _sirenCooldown -= dt;

            if (_busDoorDelay > 0 && (_busDoorDelay -= dt) <= 0 && cityActive && streetVisible)
                PlayAtCameraTarget(CitySound.Door, _busDoorPosition, .75f);

            if ((_audioSampleTime -= dt) <= 0 && cityActive)
            {
                _audioSampleTime = .35f;
                SampleCityAmbience();
                int cars = 0;
                if (streetVisible)
                {
                    cars = _vehicles.SampleAudio(_camTarget, out var closest, out var siren, out var emergency);
                    _trafficPan = cars == 0 ? 0f : PanFromTarget(closest);
                    if (emergency && _sirenCooldown <= 0)
                    {
                        PlayAtCameraTarget(siren, closest, .60f);
                        _sirenCooldown = 6f;
                    }
                }
                _ambienceSample.Traffic = Mathf.Clamp01(cars / 28f);
            }
            if (!streetVisible) _ambienceSample.Traffic = 0f;

            _audio.Update(dt, _ambienceSample, _audioMetroNearby, _trafficPan);
        }

        private void SampleCityAmbience()
        {
            const int radius = 44;
            int cx = Mathf.FloorToInt(_camTarget.x / CellSize), cz = Mathf.FloorToInt(_camTarget.z / CellSize);
            int river = radius * radius + 1, sea = river;
            float commercial = 0f, greenery = 0f, residential = 0f, construction = 0f;
            _audioMetroNearby = false;
            for (int dx = -radius; dx <= radius; dx++)
            for (int dz = -radius; dz <= radius; dz++)
            {
                int x = cx + dx, z = cz + dz;
                int distance = dx * dx + dz * dz;
                switch (WorldTerrain.WaterKind(x, z))
                {
                    case WaterKind.River:
                    case WaterKind.Lake: river = Mathf.Min(river, distance); break;
                    case WaterKind.Sea: sea = Mathf.Min(sea, distance); break;
                }
                if (((dx | dz) & 1) != 0 || distance > 100 || !((uint)x < GridSize && (uint)z < GridSize)) continue;
                CityCell cell = _city.GetCell(x, z);
                if (cell.Type == CellType.Commercial && cell.Level > 0) commercial++;
                if (cell.Type == CellType.Residential && cell.Level > 0 && cell.Model != BuildingModel.Apartment) residential++;
                if (ParkCatalog.IsPark(cell.Model)) greenery += 2f;
                else if (cell.Type == CellType.Empty && WorldTerrain.IsLand(x, z))
                    greenery += WorldTerrain.Vegetation(x, z);
            }
            // Sample each nearby cell for sparse features such as a metro entrance or a single active site.
            for (int dx = -9; dx <= 9; dx++)
            for (int dz = -9; dz <= 9; dz++)
            {
                int x = cx + dx, z = cz + dz;
                if (dx * dx + dz * dz > 81 || !((uint)x < GridSize && (uint)z < GridSize)) continue;
                if (_construction.IsSiteActive(x, z)) construction++;
                if (_city.GetCell(x, z).Model == BuildingModel.MetroStation &&
                    _city.MetroStationUsage(CitySimulation.CellIndex(x, z)) > 0) _audioMetroNearby = true;
            }
            _ambienceSample.Commercial = Mathf.Clamp01(commercial / 14f);
            _ambienceSample.Greenery = Mathf.Clamp01(greenery / 16f);
            _ambienceSample.Residential = Mathf.Clamp01(residential / 14f);
            _ambienceSample.Construction = Mathf.Clamp01(construction / 3f);
            _ambienceSample.RiverMeters = Mathf.Sqrt(river) * CellSize;
            _ambienceSample.SeaMeters = Mathf.Sqrt(sea) * CellSize;
        }

        private float PanFromTarget(Vector3 position) =>
            Vector3.Dot(_cam.transform.right, position - _camTarget) / 65f;

        private void PlayAtCameraTarget(CitySound sound, Vector3 position, float gain)
        {
            float height = _cam.transform.position.y - _camTarget.y;
            Vector3 offset = position - _camTarget;
            offset.y = 0f;
            float attenuation = 1f - Mathf.Clamp01(offset.magnitude / 65f);
            attenuation *= 1f - Mathf.InverseLerp(35f, 135f, height);
            _audio?.PlayStreet(sound, gain * attenuation, PanFromTarget(position));
        }

        private void PlayBusStop(Vector3 position)
        {
            if (MainMenuOpen || !_chunkScheduler.ShowEffects ||
                (position - _camTarget).sqrMagnitude > 65f * 65f) return;
            PlayAtCameraTarget(CitySound.Brake, position, .68f);
            _busDoorPosition = position;
            _busDoorDelay = .22f;
        }

        private void ToggleAudioSettings()
        {
            if (_audioSettingsPanel == null) BuildAudioSettings();
            else _audioSettingsPanel.SetActive(!_audioSettingsPanel.activeSelf);
            bool open = _audioSettingsPanel.activeSelf;
            _audio.PlayPanel(open);
            if (open) _audioSettingsPanel.transform.SetAsLastSibling();
            else PlayerPrefs.Save();
        }

        private void BuildAudioSettings()
        {
            _audioSettingsPanel = CreatePanel(_safeAreaRoot, "AudioSettings", new Vector2(.25f, .18f),
                new Vector2(.75f, .82f), Vector2.zero, Vector2.zero, UiTheme.PanelSolid);
            Transform panel = _audioSettingsPanel.transform;
            BuildLabel(panel, UiText.AudioSettings, UiTheme.BodySize, new Vector2(0, .82f), Vector2.one,
                new Vector2(22, 0), new Vector2(-60, 0), TextAnchor.MiddleLeft);
            var close = CreateIconButton(panel, UiIcon.Close, "CloseAudio");
            ((RectTransform)close.transform).anchorMin = ((RectTransform)close.transform).anchorMax = Vector2.one;
            ((RectTransform)close.transform).anchoredPosition = new Vector2(-34f, -32f);
            ((RectTransform)close.transform).sizeDelta = new Vector2(UiTheme.MinTouch, UiTheme.MinTouch);
            close.onClick.AddListener(ToggleAudioSettings);

            for (int i = 0; i < AudioVolumeLabels.Length; i++)
            {
                var channel = (AudioVolume)i;
                float y = .73f - i * .18f;
                BuildLabel(panel, AudioVolumeLabels[i], UiTheme.SmallSize, new Vector2(0, y - .07f),
                    new Vector2(.37f, y + .07f), new Vector2(22, 0), Vector2.zero, TextAnchor.MiddleLeft);
                var root = BuildRect(panel, "Volume", new Vector2(.38f, y), new Vector2(1, y),
                    new Vector2(0, -UiTheme.MinTouch / 2), new Vector2(-24, UiTheme.MinTouch / 2));
                var target = root.gameObject.AddComponent<Image>();
                target.color = Color.clear;
                var track = Track(root, "Track", 0, 1, 6f, UiTheme.Button);
                var fill = Track(track.rectTransform, "Fill", 0, 1, 6f, UiTheme.Active);
                var handleArea = BuildRect(root, "HandleArea", new Vector2(0, .5f), new Vector2(1, .5f),
                    new Vector2(10, -10), new Vector2(-10, 10));
                var handle = Track(handleArea, "Handle", 0, 0, 20f, UiTheme.Text);
                handle.rectTransform.sizeDelta = new Vector2(20f, 0f);
                var slider = root.gameObject.AddComponent<Slider>();
                slider.fillRect = fill.rectTransform;
                slider.handleRect = handle.rectTransform;
                slider.targetGraphic = handle;
                slider.value = _audio.Volume(channel);
                slider.onValueChanged.AddListener(value => _audio.SetVolume(channel, value));
            }

            Image Track(Transform parent, string name, float left, float right, float height, Color color)
            {
                var rect = BuildRect(parent, name, new Vector2(left, .5f), new Vector2(right, .5f),
                    new Vector2(0, -height / 2), new Vector2(0, height / 2));
                var image = rect.gameObject.AddComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
                return image;
            }
        }
    }
}
