using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static readonly string[] GraphicsLabels =
            { UiText.GraphicsLow, UiText.GraphicsMedium, UiText.GraphicsHigh, UiText.GraphicsUltra };
        private static readonly string[] SettingsTabs =
            { UiText.SettingsControls, UiText.SettingsGraphics, UiText.SettingsAudio, UiText.SettingsGameplay };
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
        private bool _cameraSettingsDirty, _audioSettingsDirty;
        private float CameraPanScale => _cameraPanSensitivity / 100f;
        private GameObject _settingsPanel;
        private Button _returnToMenuButton;
        private readonly Button[] _graphicsButtons = new Button[GraphicsLabels.Length];
        private readonly Button[] _settingsTabs = new Button[SettingsTabs.Length];
        private readonly RectTransform[] _settingsPages = new RectTransform[SettingsTabs.Length];
        private int _settingsTab = -1;
        private readonly Button[] _frameRateButtons = new Button[FrameRates.Length];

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
            if (SettingsOpen)
            {
                _settingsPanel.transform.SetAsLastSibling();
                RefreshCrashLogCount();
            }
            else
            {
                SaveSettings();
                if (_crashLogPanel != null) _crashLogPanel.SetActive(false);
            }
            if (MainMenuOpen) _menuControls.interactable = !SettingsOpen;
            RefreshSettingsButtons();
        }

        private void BuildSettingsPanel()
        {
            const float inset = UiTheme.SpaceLarge, rowHeight = UiTheme.MinTouch;
            const float titleHeight = UiTheme.TitleSize + 2f * UiTheme.SpaceSmall;
            const float tabTop = inset + titleHeight + UiTheme.SpaceMedium;
            const float halfHeight = 205f;
            _settingsPanel = CreatePanel(_safeAreaRoot, "Settings", new Vector2(.20f, .5f), new Vector2(.80f, .5f),
                new Vector2(0f, -halfHeight), new Vector2(0f, halfHeight), UiTheme.PanelSolid);
            UiTheme.Float(_settingsPanel.GetComponent<Image>());
            BuildLabel(_settingsPanel.transform, UiText.Settings, UiTheme.TitleSize, Vector2.up, Vector2.one,
                new Vector2(inset, -inset - titleHeight), new Vector2(-inset, -inset), TextAnchor.MiddleLeft);
            var tabs = AddSettingsRow(_settingsPanel.transform, "Tabs");
            Place(tabs, Vector2.up, Vector2.one, new Vector2(inset, -tabTop - rowHeight), new Vector2(-inset, -tabTop));
            var body = BuildRect(_settingsPanel.transform, "Pages", Vector2.zero, Vector2.one,
                new Vector2(inset, inset + rowHeight + UiTheme.SpaceMedium),
                new Vector2(-inset, -tabTop - rowHeight - UiTheme.SpaceMedium));
            for (int i = 0; i < SettingsTabs.Length; i++)
            {
                int index = i;
                _settingsTabs[i] = CreateUiSecondaryButton(tabs, SettingsTabs[i], () => SelectSettingsTab(index));
                var page = BuildRect(body, "Page" + i, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var rows = page.gameObject.AddComponent<VerticalLayoutGroup>();
                rows.spacing = UiTheme.SpaceMedium;
                rows.childControlWidth = rows.childControlHeight = true;
                rows.childForceExpandWidth = true;
                rows.childForceExpandHeight = false;
                _settingsPages[i] = page;
                page.gameObject.SetActive(false);
            }

            var controls = _settingsPages[0];
            BuildCameraSlider(controls, "TurnSensitivity", UiText.CameraLookSensitivity, MinCameraSensitivity, MaxCameraSensitivity,
                _cameraSensitivity, value => _cameraSensitivity = value);
            BuildCameraSlider(controls, "PanSensitivity", UiText.CameraPanSensitivity, MinCameraPan, MaxCameraPan,
                _cameraPanSensitivity, value => _cameraPanSensitivity = value);
            BuildCameraSlider(controls, "HeightSensitivity", UiText.CameraHeightSensitivity, MinCameraHeight, MaxCameraHeight,
                _cameraHeightSensitivity, value => _cameraHeightSensitivity = value);

            var graphics = _settingsPages[1];
            AddSettingsLabel(graphics, UiText.GraphicsQuality);
            var graphicsRow = AddSettingsRow(graphics, "GraphicsQuality");
            for (int i = 0; i < GraphicsLabels.Length; i++)
            {
                int level = i;
                _graphicsButtons[i] = CreateUiSecondaryButton(graphicsRow, GraphicsLabels[i], () => SetGraphicsLevel(level));
            }

            AddSettingsLabel(graphics, UiText.SettingsFpsHint);
            var fpsRow = AddSettingsRow(graphics, "FrameRates");
            for (int i = 0; i < FrameRates.Length; i++)
            {
                int fps = FrameRates[i];
                _frameRateButtons[i] = CreateUiSecondaryButton(fpsRow, UiText.SettingsFps(fps), () => SetFrameRate(fps));
            }

            var environment = AddSettingsRow(graphics, "DisplayToggles");
            _fpsCounterButton = CreateUiSecondaryButton(environment, "", () => SetFpsCounter(_fpsText == null || !_fpsText.gameObject.activeSelf));
            _weatherButton = CreateUiSecondaryButton(environment, "", ToggleWeather);
            _nightParkingButton = CreateUiSecondaryButton(environment, "", ToggleNightParking);

            BuildAudioSettings(_settingsPages[2]);

            var gameplay = _settingsPages[3];
            var quickRow = AddSettingsRow(gameplay, "QuickBuild");
            Text quickLabel = null;
            Button quick = null;
            quick = CreateUiSecondaryButton(quickRow, _quickBuild ? UiText.QuickBuildOn : UiText.QuickBuildOff, () =>
            {
                _quickBuild = !_quickBuild;
                quickLabel.text = _quickBuild ? UiText.QuickBuildOn : UiText.QuickBuildOff;
                StyleUiButton(quick, _quickBuild ? UiTheme.Selected : UiTheme.Button);
                PlayerPrefs.SetInt(QuickBuildKey, _quickBuild ? 1 : 0);
                PlayerPrefs.Save();
            });
            quickLabel = quick.GetComponentInChildren<Text>();
            StyleUiButton(quick, _quickBuild ? UiTheme.Selected : UiTheme.Button);
            BuildCrashLogRow(AddSettingsRow(gameplay, "CrashLogActions"));

            var actions = AddSettingsRow(_settingsPanel.transform, "Actions");
            Place(actions, Vector2.zero, Vector2.right, new Vector2(inset, inset), new Vector2(-inset, inset + rowHeight));
            actions.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.LowerRight;
            _returnToMenuButton = CreateUiIconButton(actions, UiIcon.Home, UiText.ReturnToMenu,
                () => { SaveSettings(); ReturnToMainMenu(); });
            Button close = CreateUiPrimaryButton(actions, UiText.Close, ToggleSettings);
            foreach (var action in new[] { _returnToMenuButton, close })
            {
                var size = action.GetComponent<LayoutElement>();
                size.preferredWidth = 3.5f * UiTheme.MinTouch;
                size.flexibleWidth = 0f;
            }
            SelectSettingsTab(0);
        }

        private void SelectSettingsTab(int index)
        {
            if (index == _settingsTab) return;
            if (_settingsTab >= 0)
            {
                if (_settingsTab == 2 && _audioSettingsDirty) SaveSettings();
                _settingsPages[_settingsTab].gameObject.SetActive(false);
                StyleUiButton(_settingsTabs[_settingsTab], UiTheme.Button);
            }
            _settingsTab = index;
            _settingsPages[index].gameObject.SetActive(true);
            StyleUiButton(_settingsTabs[index], UiTheme.Selected);
        }

        private static RectTransform AddSettingsRow(Transform parent, string name)
        {
            var row = BuildRect(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = UiTheme.SpaceMedium;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            var size = row.gameObject.AddComponent<LayoutElement>();
            size.minHeight = size.preferredHeight = UiTheme.MinTouch;
            size.flexibleHeight = 0f;
            return row;
        }

        private static void AddSettingsLabel(Transform parent, string caption, int fontSize = UiTheme.SmallSize)
        {
            var label = CreateLabel(parent, UiTheme.Font, fontSize, UiTheme.TextSoft, TextAnchor.MiddleLeft);
            label.text = caption;
            label.raycastTarget = false;
            label.gameObject.AddComponent<LayoutElement>().minHeight = fontSize + 2f * UiTheme.SpaceSmall;
        }

        private void BuildCameraSlider(Transform parent, string name, string caption, int min, int max, int current,
            Action<int> setValue)
        {
            var row = BuildRect(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Slider slider = CreateUiLabeledSlider(row, UiText.CameraSensitivityValue(caption, current), min, max, current,
                null, wholeNumbers: true);
            Text label = row.GetComponentInChildren<Text>();
            slider.onValueChanged.AddListener(value =>
            {
                setValue((int)value);
                label.text = UiText.CameraSensitivityValue(caption, (int)value);
                _cameraSettingsDirty = true;
            });
        }

        private void SaveSettings()
        {
            if (!_cameraSettingsDirty && !_audioSettingsDirty) return;
            if (_cameraSettingsDirty)
            {
                PlayerPrefs.SetInt(CameraSensitivityKey, _cameraSensitivity);
                PlayerPrefs.SetInt(CameraPanKey, _cameraPanSensitivity);
                PlayerPrefs.SetInt(CameraHeightKey, _cameraHeightSensitivity);
                _cameraSettingsDirty = false;
            }
            PlayerPrefs.Save();
            _audioSettingsDirty = false;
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
                _fpsText.fontSize = UiTheme.BodySize;
                _fpsText.color = UiTheme.Warning;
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
            _fpsText.text = UiText.FpsReadout(_fpsFrames / _fpsWindow, _fpsWindow * 1000f / _fpsFrames, _fpsWorst * 1000f);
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
                if (_graphicsButtons[i] != null) StyleUiButton(_graphicsButtons[i], i == _graphicsLevel ? active : idle);
            for (int i = 0; i < _frameRateButtons.Length; i++)
                if (_frameRateButtons[i] != null) StyleUiButton(_frameRateButtons[i], FrameRates[i] == _frameRate ? active : idle);
            if (_weatherButton != null)
            {
                _weatherButton.GetComponentInChildren<Text>().text = _weatherAutomatic ? UiText.WeatherAutomatic : UiText.WeatherAlwaysSunny;
                StyleUiButton(_weatherButton, _weatherAutomatic ? active : idle);
            }
            if (_nightParkingButton != null)
            {
                _nightParkingButton.interactable = _graphicsLevel > 0;
                _nightParkingButton.GetComponentInChildren<Text>().text = _graphicsLevel == 0 ? UiText.NightParkingLow :
                    NightParkingEnabled ? UiText.NightParkingOn : UiText.NightParkingOff;
                StyleUiButton(_nightParkingButton, NightParkingEnabled ? active : idle);
            }
            if (_fpsCounterButton != null)
            {
                bool on = _fpsText != null && _fpsText.gameObject.activeSelf;
                _fpsCounterButton.GetComponentInChildren<Text>().text = on ? UiText.SettingsFpsOn : UiText.SettingsFpsOff;
                StyleUiButton(_fpsCounterButton, on ? active : idle);
            }
        }
    }
}
