using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static readonly string[] GraphicsLabels = { "Thấp", "Trung bình", "Cao", "Cực cao" };
        private static readonly int[] FrameRates = { 30, 60, 120 };
        private const string GraphicsKey = "xcity.graphics";
        private const string FrameRateKey = "xcity.fps";
        private const string NightParkingKey = "xcity.nightparking";
        private const string FpsCounterKey = "xcity.fpscounter";
        private const string CameraSensitivityKey = "xcity.cameraSensitivity";
        private const string CameraPanKey = "xcity.cameraPanSensitivity";
        private const string CameraHeightKey = "xcity.cameraHeightSensitivity";
        private const float FpsSampleSeconds = 0.5f;
        private const int DefaultGraphics = 2;
        private const int DefaultFrameRate = 30;
        private const int MinCameraSensitivity = 125;
        private const int DefaultCameraSensitivity = CameraLookSpeed.DefaultSensitivity;
        private const int MaxCameraSensitivity = 225;
        private const int MinCameraPan = 60;
        private const int DefaultCameraPan = 90;
        private const int MaxCameraPan = 120;
        private const int MinCameraHeight = 50;
        private const int DefaultCameraHeight = 100;
        private const int MaxCameraHeight = 150;

        private int _graphicsLevel = DefaultGraphics;
        private int _frameRate = DefaultFrameRate;
        private int _cameraSensitivity = DefaultCameraSensitivity;
        private int _cameraPanSensitivity = DefaultCameraPan;
        private int _cameraHeightSensitivity = DefaultCameraHeight;
        private const string QuickBuildKey = "xcity.quickBuild";
        private bool _quickBuild;
        private bool _cameraSettingsDirty;
        private float CameraPanScale => _cameraPanSensitivity / 100f;
        private GameObject _settingsPanel;
        private Button _returnToMenuButton;
        private readonly Image[] _graphicsButtons = new Image[GraphicsLabels.Length];
        private readonly Image[] _frameRateButtons = new Image[FrameRates.Length];

        private Button _fpsCounterButton;
        private Button _nightParkingButton;
        private bool _nightParkingSetting = true;
        private bool NightParkingEnabled => _nightParkingSetting && _graphicsLevel > 0;
        private Text _fpsText;
        private float _fpsWindow;
        private int _fpsFrames;
        private float _fpsWorst;

        private bool SettingsOpen => _settingsPanel != null && _settingsPanel.activeSelf;

        private void LoadDisplaySettings()
        {
            if (_previewOutput == null)
            {
                _graphicsLevel = Mathf.Clamp(PlayerPrefs.GetInt(GraphicsKey, DefaultGraphics), 0, GraphicsLabels.Length - 1);
                _quickBuild = PlayerPrefs.GetInt(QuickBuildKey, 0) != 0;
                _nightParkingSetting = PlayerPrefs.GetInt(NightParkingKey, 1) != 0;
                int saved = PlayerPrefs.GetInt(FrameRateKey, DefaultFrameRate);
                _frameRate = Array.IndexOf(FrameRates, saved) >= 0 ? saved : DefaultFrameRate;
                _cameraSensitivity = Mathf.Clamp(PlayerPrefs.GetInt(CameraSensitivityKey, DefaultCameraSensitivity),
                    MinCameraSensitivity, MaxCameraSensitivity);
                _cameraPanSensitivity = Mathf.Clamp(PlayerPrefs.GetInt(CameraPanKey, DefaultCameraPan), MinCameraPan, MaxCameraPan);
                _cameraHeightSensitivity = Mathf.Clamp(PlayerPrefs.GetInt(CameraHeightKey, DefaultCameraHeight),
                    MinCameraHeight, MaxCameraHeight);
            }
            _weatherAutomatic = _previewOutput != null || PlayerPrefs.GetInt(WeatherSettingKey, 1) != 0;
            ApplyDisplaySettings();
        }

        partial void ApplyPostProcessing(int level);

        private void ApplyDisplaySettings()
        {
            Application.targetFrameRate = _frameRate;
            QualitySettings.vSyncCount = 0;

            // Retuned after an iPhone 14 Pro Max held 120 FPS at the old Ultra: High and Ultra now spend that headroom.
            var (shadows, resolution, distance, cascades, msaa, renderScale, detail) = _graphicsLevel switch
            {
                0 => (LightShadows.None, ShadowResolution.Low, 0f, 1, 0, 0.6f, 1f),
                1 => (LightShadows.Soft, ShadowResolution.Low, 100f, 2, 0, 0.8f, 1f),
                2 => (LightShadows.Soft, ShadowResolution.High, 220f, 2, 4, 1f, 1.25f),
                _ => (LightShadows.Soft, ShadowResolution.VeryHigh, 400f, 4, 4, 1f, 1.6f)
            };
            if (_chunkScheduler != null) _chunkScheduler.DetailScale = detail;
            if (_sunLight != null) _sunLight.shadows = shadows;
            QualitySettings.shadows = shadows == LightShadows.None ? ShadowQuality.Disable : ShadowQuality.All;
            QualitySettings.shadowResolution = resolution;
            QualitySettings.shadowDistance = distance;
            QualitySettings.shadowCascades = cascades;
            QualitySettings.antiAliasing = msaa;
            Shader.SetGlobalFloat("_XCityQuality", _graphicsLevel);
            ApplyPostProcessing(_graphicsLevel);
            _vehicles?.SetNightParking(NightParkingEnabled);
            _vehicles?.SetFarmTruckQuality(_graphicsLevel);
            _citizens?.SetParkVisitorQuality(_graphicsLevel);
            UpdateAtmosphereRanges();

            // Rendering fewer pixels is the biggest GPU saving on a 2796x1290 panel. Preview captures keep their size.
            if (_previewOutput == null && !Application.isEditor)
            {
                int longSide = Mathf.Max(Display.main.systemWidth, Display.main.systemHeight);
                int shortSide = Mathf.Min(Display.main.systemWidth, Display.main.systemHeight);
                Screen.SetResolution(Mathf.RoundToInt(longSide * renderScale), Mathf.RoundToInt(shortSide * renderScale), true);
            }
        }

        private void SetGraphicsLevel(int level)
        {
            _graphicsLevel = level;
            PlayerPrefs.SetInt(GraphicsKey, level);
            PlayerPrefs.Save();
            ApplyDisplaySettings();
            RefreshSettingsButtons();
        }

        private void SetFrameRate(int fps)
        {
            _frameRate = fps;
            PlayerPrefs.SetInt(FrameRateKey, fps);
            PlayerPrefs.Save();
            ApplyDisplaySettings();
            RefreshSettingsButtons();
        }

        private void ToggleSettings()
        {
            CancelGesture();
            if (_settingsPanel == null) BuildSettingsPanel();
            else _settingsPanel.SetActive(!_settingsPanel.activeSelf);
            _returnToMenuButton.gameObject.SetActive(!MainMenuOpen && _activeSaveSlot != 0);
            _audio?.PlayPanel(SettingsOpen);
            if (!SettingsOpen && _audioSettingsPanel != null && _audioSettingsPanel.activeSelf) ToggleAudioSettings();
            if (SettingsOpen)
            {
                _settingsPanel.transform.SetAsLastSibling();
                RefreshCrashLogCount();
            }
            else
            {
                SaveCameraSettings();
                if (_crashLogPanel != null) _crashLogPanel.SetActive(false);
            }
            if (MainMenuOpen) _menuControls.interactable = !SettingsOpen;
            RefreshSettingsButtons();
        }

        private void BuildSettingsPanel()
        {
            Font font = UiTheme.Font;
            _settingsPanel = CreatePanel(_safeAreaRoot, "Settings", new Vector2(0.2f, 0.08f), new Vector2(0.8f, 0.92f),
                Vector2.zero, Vector2.zero, UiTheme.PanelSolid);
            var layout = _settingsPanel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(18, 18, 14, 14);
            layout.spacing = 10;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            AddSettingsLabel(font, "Đồ họa");
            Transform graphicsRow = AddSettingsRow();
            for (int i = 0; i < GraphicsLabels.Length; i++)
            {
                int level = i;
                Button button = CreateHudButton(graphicsRow, font, GraphicsLabels[i], "Graphics_" + i);
                button.onClick.AddListener(() => SetGraphicsLevel(level));
                _graphicsButtons[i] = button.image;
            }

            AddSettingsLabel(font, "Tốc độ khung hình (FPS) · cao hơn thì mượt hơn nhưng nóng máy và tốn pin hơn");
            Transform fpsRow = AddSettingsRow();
            for (int i = 0; i < FrameRates.Length; i++)
            {
                int fps = FrameRates[i];
                Button button = CreateHudButton(fpsRow, font, fps + " FPS", "Fps_" + fps);
                button.onClick.AddListener(() => SetFrameRate(fps));
                _frameRateButtons[i] = button.image;
            }

            _fpsCounterButton = CreateHudButton(_settingsPanel.transform, font, "", "FpsCounter");
            KeepTall(_fpsCounterButton.transform);
            _fpsCounterButton.onClick.AddListener(() => SetFpsCounter(_fpsText == null || !_fpsText.gameObject.activeSelf));

            BuildCameraSettingsRow(_settingsPanel.transform);

            Transform environmentRow = AddSettingsRow();
            _nightParkingButton = CreateHudButton(environmentRow, font, "", "NightParking");
            Button audioSettings = CreateHudButton(environmentRow, font, UiText.AudioSettings, "SoundSettings");
            audioSettings.onClick.AddListener(ToggleAudioSettings);
            _nightParkingButton.onClick.AddListener(ToggleNightParking);
            _weatherButton = CreateHudButton(environmentRow, font, "", "Weather");
            _weatherButton.onClick.AddListener(ToggleWeather);
            var quick = CreateHudButton(environmentRow, font, _quickBuild ? UiText.QuickBuildOn : UiText.QuickBuildOff,
                "QuickBuild");
            Text quickLabel = quick.GetComponentInChildren<Text>();
            quickLabel.resizeTextForBestFit = true;
            quickLabel.resizeTextMinSize = UiTheme.TinySize;
            quickLabel.resizeTextMaxSize = UiTheme.BodySize;
            quick.onClick.AddListener(() =>
            {
                _quickBuild = !_quickBuild;
                quickLabel.text = _quickBuild ? UiText.QuickBuildOn : UiText.QuickBuildOff;
                PlayerPrefs.SetInt(QuickBuildKey, _quickBuild ? 1 : 0);
                PlayerPrefs.Save();
            });

            BuildCrashLogRow(AddSettingsRow());

            _returnToMenuButton = AddMenuButton(_settingsPanel.transform, UiText.ReturnToMenu, UiIcon.Home,
                () => { SaveCameraSettings(); ReturnToMainMenu(); }, UiTheme.Button);
            Button close = CreateHudButton(_settingsPanel.transform, font, UiText.Close, "CloseSettings");
            KeepTall(close.transform);
            close.onClick.AddListener(ToggleSettings);

            void AddSettingsLabel(Font labelFont, string label)
            {
                var go = new GameObject("Label", typeof(RectTransform));
                go.transform.SetParent(_settingsPanel.transform, false);
                var text = go.AddComponent<Text>();
                text.font = labelFont;
                text.fontSize = 18;
                text.color = UiTheme.TextSoft;
                text.alignment = TextAnchor.LowerLeft;
                text.text = label;
            }

            // Unity hides a Text that does not fit its rect, so rows keep enough height for the 20pt button labels.
            void KeepTall(Transform item) => item.gameObject.AddComponent<LayoutElement>().minHeight = UiTheme.MinTouch;

            Transform AddSettingsRow()
            {
                var row = new GameObject("Row", typeof(RectTransform));
                row.transform.SetParent(_settingsPanel.transform, false);
                var rowLayout = row.AddComponent<HorizontalLayoutGroup>();
                rowLayout.spacing = 8;
                rowLayout.childForceExpandWidth = true;
                rowLayout.childForceExpandHeight = true;
                KeepTall(row.transform);
                return row.transform;
            }
        }

        private void BuildCameraSettingsRow(Transform parent)
        {
            RectTransform row = BuildRect(parent, "CameraSettings", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            row.gameObject.AddComponent<LayoutElement>().minHeight = UiTheme.MinTouch + 24f;
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 12f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;

            BuildCameraSlider(row, "TurnSensitivity", UiText.CameraLookSensitivity, MinCameraSensitivity, MaxCameraSensitivity,
                _cameraSensitivity, value => _cameraSensitivity = value);
            BuildCameraSlider(row, "PanSensitivity", UiText.CameraPanSensitivity, MinCameraPan, MaxCameraPan,
                _cameraPanSensitivity, value => _cameraPanSensitivity = value);
            BuildCameraSlider(row, "HeightSensitivity", UiText.CameraHeightSensitivity, MinCameraHeight, MaxCameraHeight,
                _cameraHeightSensitivity, value => _cameraHeightSensitivity = value);
        }

        private void BuildCameraSlider(Transform parent, string name, string caption, int min, int max, int current,
            Action<int> setValue)
        {
            RectTransform column = BuildRect(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Text label = BuildLabel(column, UiText.CameraSensitivityValue(caption, current), UiTheme.SmallSize,
                new Vector2(0f, .64f), Vector2.one, Vector2.zero, Vector2.zero);
            RectTransform control = BuildRect(column, "Slider", Vector2.zero, new Vector2(1f, .64f),
                new Vector2(4f, 0f), new Vector2(-4f, 0f));
            Slider slider = CreateSettingsSlider(control);
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = true;
            slider.value = current;
            slider.onValueChanged.AddListener(value =>
            {
                setValue((int)value);
                label.text = UiText.CameraSensitivityValue(caption, (int)value);
                _cameraSettingsDirty = true;
            });
        }

        private void SaveCameraSettings()
        {
            if (!_cameraSettingsDirty) return;
            PlayerPrefs.SetInt(CameraSensitivityKey, _cameraSensitivity);
            PlayerPrefs.SetInt(CameraPanKey, _cameraPanSensitivity);
            PlayerPrefs.SetInt(CameraHeightKey, _cameraHeightSensitivity);
            PlayerPrefs.Save();
            _cameraSettingsDirty = false;
        }

        private static Slider CreateSettingsSlider(RectTransform root)
        {
            root.gameObject.AddComponent<Image>().color = Color.clear;
            Image track = Track(root, "Track", 0, 1, 6f, UiTheme.Button);
            Image fill = Track(track.rectTransform, "Fill", 0, 1, 6f, UiTheme.Active);
            RectTransform handleArea = BuildRect(root, "HandleArea", new Vector2(0, .5f), new Vector2(1, .5f),
                new Vector2(10, -10), new Vector2(-10, 10));
            Image handle = Track(handleArea, "Handle", 0, 0, 20f, UiTheme.Text);
            handle.rectTransform.sizeDelta = new Vector2(20f, 0f);
            Slider slider = root.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            return slider;

            static Image Track(Transform parent, string name, float left, float right, float height, Color color)
            {
                var rect = BuildRect(parent, name, new Vector2(left, .5f), new Vector2(right, .5f),
                    new Vector2(0, -height / 2), new Vector2(0, height / 2));
                var image = rect.gameObject.AddComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
                return image;
            }
        }

        // Called after SetupHUD: the counter needs the safe-area root.
        private void RestoreFpsCounter()
        {
            if (_previewOutput == null && PlayerPrefs.GetInt(FpsCounterKey, 0) == 1) SetFpsCounter(true);
        }

        private void SetFpsCounter(bool visible)
        {
            if (_fpsText == null)
            {
                var go = new GameObject("FpsCounter", typeof(RectTransform));
                go.transform.SetParent(_safeAreaRoot, false);
                var rect = (RectTransform)go.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 0f);
                rect.anchoredPosition = new Vector2(12f, 108f);
                rect.sizeDelta = new Vector2(420f, 28f);
                _fpsText = go.AddComponent<Text>();
                _fpsText.font = UiTheme.Font;
                _fpsText.fontSize = 18;
                _fpsText.color = new Color(1f, 0.95f, 0.55f);
                _fpsText.raycastTarget = false;
            }
            _fpsText.gameObject.SetActive(visible);
            _fpsWindow = _fpsFrames = 0;
            _fpsWorst = 0f;
            PlayerPrefs.SetInt(FpsCounterKey, visible ? 1 : 0);
            PlayerPrefs.Save();
            RefreshSettingsButtons();
        }

        // Average FPS hides hitches, so the slowest frame of each half second is shown too.
        private void UpdateFpsCounter()
        {
            if (_fpsText == null || !_fpsText.gameObject.activeSelf) return;
            float dt = Time.unscaledDeltaTime;
            _fpsWindow += dt;
            _fpsFrames++;
            _fpsWorst = Mathf.Max(_fpsWorst, dt);
            if (_fpsWindow < FpsSampleSeconds) return;
            _fpsText.text = $"FPS {_fpsFrames / _fpsWindow:0} · {_fpsWindow * 1000f / _fpsFrames:0.0} ms · chậm nhất {_fpsWorst * 1000f:0} ms";
            _fpsWindow = _fpsFrames = 0;
            _fpsWorst = 0f;
        }

        private void ToggleNightParking()
        {
            _nightParkingSetting = !_nightParkingSetting;
            PlayerPrefs.SetInt(NightParkingKey, _nightParkingSetting ? 1 : 0);
            PlayerPrefs.Save();
            _vehicles?.SetNightParking(NightParkingEnabled);
            RefreshSettingsButtons();
        }

        private void RefreshSettingsButtons()
        {
            var active = UiTheme.Active;
            var idle = UiTheme.Button;
            for (int i = 0; i < _graphicsButtons.Length; i++)
                if (_graphicsButtons[i] != null) _graphicsButtons[i].color = i == _graphicsLevel ? active : idle;
            for (int i = 0; i < _frameRateButtons.Length; i++)
                if (_frameRateButtons[i] != null) _frameRateButtons[i].color = FrameRates[i] == _frameRate ? active : idle;
            if (_weatherButton != null)
            {
                _weatherButton.GetComponentInChildren<Text>().text = _weatherAutomatic ? UiText.WeatherAutomatic : UiText.WeatherAlwaysSunny;
                _weatherButton.image.color = _weatherAutomatic ? active : idle;
            }
            if (_nightParkingButton != null)
            {
                _nightParkingButton.interactable = _graphicsLevel > 0;
                _nightParkingButton.GetComponentInChildren<Text>().text = _graphicsLevel == 0 ? UiText.NightParkingLow :
                    NightParkingEnabled ? UiText.NightParkingOn : UiText.NightParkingOff;
                _nightParkingButton.image.color = NightParkingEnabled ? active : idle;
            }
            if (_fpsCounterButton != null)
            {
                bool on = _fpsText != null && _fpsText.gameObject.activeSelf;
                _fpsCounterButton.GetComponentInChildren<Text>().text = on ? "Hiện FPS: Bật" : "Hiện FPS: Tắt";
                _fpsCounterButton.image.color = on ? active : idle;
            }
        }
    }
}
