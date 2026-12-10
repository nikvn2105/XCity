using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using Button = UnityEngine.UIElements.Button;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static readonly string[] GraphicsLabels =
            { UiText.GraphicsLow, UiText.GraphicsMedium, UiText.GraphicsHigh, UiText.GraphicsUltra };
        private static readonly string[] SettingsTabs =
            { UiText.SettingsControls, UiText.SettingsGraphics, UiText.SettingsAudio, UiText.SettingsGameplay };
        private static readonly int[] FrameRates = { 30, 60, 120 };
        private static readonly string[] FrameRateLabels = Array.ConvertAll(FrameRates, UiText.SettingsFps);
        private const string QuickBuildKey = "xcity.quickBuild";
        private const string DisastersDefaultKey = "xcity.disasters.default";
        private const string HapticsKey = "xcity.haptics";
        private bool _quickBuildV2;
        private bool _disastersDefaultSetting;
        private bool _hapticsEnabled = true;

        private const string DetailDistanceKey = "xcity.detailDistance";
        private const string GraphicsKey = "xcity.graphics";
        private const string FrameRateKey = "xcity.fps";
        private const string NightParkingKey = "xcity.nightparking";
        private const string FpsCounterKey = "xcity.fpscounter";
        private const string CameraSensitivityKey = "xcity.cameraSensitivity";
        private const string CameraPanKey = "xcity.cameraPanSensitivity";
        private const string CameraHeightKey = "xcity.cameraHeightSensitivity";
        private const float FpsSampleSeconds = 0.5f;
        private const int MinDetailDistance = V2.DetailDrawDistances.Minimum;
        private const int DefaultDetailDistance = V2.DetailDrawDistances.Default;
        private const int MaxDetailDistance = V2.DetailDrawDistances.Maximum;
        private const int DetailDistanceStep = 20;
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

        private int _detailDistance = DefaultDetailDistance;
        private int _graphicsLevel = DefaultGraphics;
        private int _frameRate = DefaultFrameRate;
        private int _cameraSensitivity = DefaultCameraSensitivity;
        private int _cameraPanSensitivity = DefaultCameraPan;
        private int _cameraHeightSensitivity = DefaultCameraHeight;
        private bool _cameraSettingsDirty, _audioSettingsDirty, _detailSettingsDirty;
        private float CameraPanScale => _cameraPanSensitivity / 100f;
        private ModalScreen _settingsScreen;
        private bool _settingsOpen;
        private Button _returnToMenuButton;
        private Segmented _settingsTabBar;
        private readonly VisualElement[] _settingsPages = new VisualElement[SettingsTabs.Length];
        private int _settingsTab = -1;
        private Segmented _graphicsChoice, _frameRateChoice, _fpsCounterChoice, _nightParkingChoice;
        private Segmented _quickBuildChoice, _weatherChoice, _disastersChoice, _hapticsChoice;
        private Label _nightParkingNote;
        private Label _crashLogCount;
        private Button _crashLogCopy, _crashLogClear;
        private Button _exportSaveButton, _importSaveButton;
        private int _shownCrashLogCount = -1;

        private bool _nightParkingSetting = true;
        private bool NightParkingEnabled => _nightParkingSetting && _graphicsLevel > 0;
        private Label _fpsText;
        private float _fpsWindow;
        private int _fpsFrames;
        private int _displayedFps = -1;

        private bool SettingsOpen => _settingsOpen;

        private void LoadDisplaySettings()
        {
            if (_previewOutput == null)
            {
                _graphicsLevel = Mathf.Clamp(PlayerPrefs.GetInt(GraphicsKey, DefaultGraphics), 0, GraphicsLabels.Length - 1);
                int detailMeters = Mathf.Clamp(PlayerPrefs.GetInt(DetailDistanceKey, DefaultDetailDistance),
                    MinDetailDistance, MaxDetailDistance);
                _detailDistance = Mathf.RoundToInt(detailMeters / (float)DetailDistanceStep) * DetailDistanceStep;
                _nightParkingSetting = PlayerPrefs.GetInt(NightParkingKey, 1) != 0;
                int saved = PlayerPrefs.GetInt(FrameRateKey, DefaultFrameRate);
                _frameRate = Array.IndexOf(FrameRates, saved) >= 0 ? saved : DefaultFrameRate;
                _cameraSensitivity = Mathf.Clamp(PlayerPrefs.GetInt(CameraSensitivityKey, DefaultCameraSensitivity),
                    MinCameraSensitivity, MaxCameraSensitivity);
                _cameraPanSensitivity = Mathf.Clamp(PlayerPrefs.GetInt(CameraPanKey, DefaultCameraPan), MinCameraPan, MaxCameraPan);
                _cameraHeightSensitivity = Mathf.Clamp(PlayerPrefs.GetInt(CameraHeightKey, DefaultCameraHeight),
                    MinCameraHeight, MaxCameraHeight);
            }
            _quickBuildV2 = _previewOutput == null && PlayerPrefs.GetInt(QuickBuildKey, 0) == 1;
            _disastersDefaultSetting = _previewOutput == null && PlayerPrefs.GetInt(DisastersDefaultKey, 0) == 1;
            _weatherAutomatic = _previewOutput != null || PlayerPrefs.GetInt(WeatherSettingKey, 1) != 0;
            _hapticsEnabled = _previewOutput == null && PlayerPrefs.GetInt(HapticsKey, 1) != 0;
            XCityHaptics.Enabled = _hapticsEnabled;
            ApplyDisplaySettings();
        }

        partial void ApplyPostProcessing(int level);
        partial void SetPhotoModePostProcessing(bool active);

        private void ApplyDisplaySettings()
        {
            if (_worldV2 != null)
            {
                _worldV2.VehicleBudget = int.MaxValue;
                _worldV2.GraphicsLevel = _graphicsLevel;
                _worldV2.DetailDistance = _detailDistance;
            }
            Application.targetFrameRate = _frameRate;
            QualitySettings.vSyncCount = 0;

            // shadows trimmed to cut GPU load and heat.
            var (shadows, resolution, distance, cascades, msaa, renderScale) = _graphicsLevel switch
            {
                0 => (LightShadows.None, ShadowResolution.Low, 0f, 1, 0, 0.6f),
                1 => (LightShadows.Soft, ShadowResolution.Low, 70f, 1, 0, 0.8f),
                2 => (LightShadows.Soft, ShadowResolution.Medium, 150f, 2, 4, 1f),
                _ => (LightShadows.Soft, ShadowResolution.High, 300f, 4, 4, 1f)
            };
            if (_sunLight != null) _sunLight.shadows = shadows;
            QualitySettings.shadows = shadows == LightShadows.None ? ShadowQuality.Disable : ShadowQuality.All;
            QualitySettings.shadowResolution = resolution;
            QualitySettings.shadowDistance = distance;
            QualitySettings.shadowCascades = cascades;
            QualitySettings.antiAliasing = msaa;
            Shader.SetGlobalFloat("_XCityQuality", _graphicsLevel);
            ApplyPostProcessing(_graphicsLevel);
            if (_ui != null) _ui.SetBlur(_graphicsLevel >= 2);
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

        private void SetDetailDistance(int meters)
        {
            _detailDistance = meters;
            _detailSettingsDirty = true;
            if (_worldV2 != null) _worldV2.DetailDistance = meters;
            UpdateAtmosphereRanges();
        }

        private void SetFrameRate(int fps)
        {
            _frameRate = fps;
            PlayerPrefs.SetInt(FrameRateKey, fps);
            PlayerPrefs.Save();
            ApplyDisplaySettings();
            RefreshSettingsButtons();
        }

        private void SetQuickBuild(bool enabled)
        {
            _quickBuildV2 = enabled;
            PlayerPrefs.SetInt(QuickBuildKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        private void SetDisastersEnabled(bool enabled)
        {
            _disastersDefaultSetting = enabled;
            PlayerPrefs.SetInt(DisastersDefaultKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            if (_worldV2 != null)
                _worldV2.City.Economy.Disasters.Enabled = enabled;
            RefreshSettingsButtons();
        }

        private void SetHaptics(bool enabled)
        {
            _hapticsEnabled = enabled;
            XCityHaptics.Enabled = enabled;
            PlayerPrefs.SetInt(HapticsKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            if (enabled) XCityHaptics.Snap();
            RefreshSettingsButtons();
        }

        private void ToggleSettings()
        {
            CancelGesture();
            if (_settingsScreen == null) BuildSettingsPanel();
            _settingsOpen = !_settingsOpen;
            if (_settingsOpen) _settingsScreen.Show();
            else _settingsScreen.Hide();
            PanelKit.Show(_returnToMenuButton, !MainMenuOpen && _activeSaveSlot != 0);
            _audio?.PlayPanel(SettingsOpen);
            if (SettingsOpen)
            {
                RefreshCrashLogCount();
                if (_settingsTab == 2) RefreshAudioMoodLabel();
            }
            else
            {
                SaveSettings();
                _crashLogScreen?.Hide();
            }
            RefreshSettingsButtons();
            _toastRoot?.BringToFront();
        }

        // Closes settings without saving or a sound, for leaving the city.
        private void HideSettings()
        {
            _settingsOpen = false;
            _settingsScreen?.Hide();
            _crashLogScreen?.Hide();
            _toastRoot?.BringToFront();
        }

        private void BuildSettingsPanel()
        {
            _settingsScreen = new ModalScreen(_ui, "x-settings", ToggleSettings);
            var panel = _settingsScreen.Panel;
            _returnToMenuButton = XUi.Button(UiText.ReturnToMenu, () => { SaveSettings(); ReturnToMainMenu(); },
                ButtonKind.Secondary);
            panel.Add(PanelKit.Header(XUi.Text(UiText.Settings, XUi.DialogTitle), ToggleSettings, _returnToMenuButton));
            var body = PanelKit.Box("x-settings__body");
            panel.Add(body);
            _settingsTabBar = PanelKit.Choices(SettingsTabs, SelectSettingsTab, "x-tabs--vertical");
            body.Add(_settingsTabBar);
            var pages = PanelKit.Box("x-settings__pages");
            body.Add(pages);
            for (int i = 0; i < SettingsTabs.Length; i++)
            {
                _settingsPages[i] = PanelKit.Scroll("x-page");
                PanelKit.Show(_settingsPages[i], false);
                pages.Add(_settingsPages[i]);
            }

            var controls = _settingsPages[0];
            AddCameraSlider(controls, UiText.CameraLookSensitivity, MinCameraSensitivity, MaxCameraSensitivity,
                _cameraSensitivity, value => _cameraSensitivity = value);
            AddCameraSlider(controls, UiText.CameraPanSensitivity, MinCameraPan, MaxCameraPan,
                _cameraPanSensitivity, value => _cameraPanSensitivity = value);
            AddCameraSlider(controls, UiText.CameraHeightSensitivity, MinCameraHeight, MaxCameraHeight,
                _cameraHeightSensitivity, value => _cameraHeightSensitivity = value);
            _hapticsChoice = AddChoiceRow(controls, UiText.SettingsHaptics, UiText.OffOn,
                index => SetHaptics(index == 1));

            var graphics = _settingsPages[1];
            _graphicsChoice = AddChoiceRow(graphics, UiText.GraphicsQuality, GraphicsLabels, SetGraphicsLevel);
            // The slider stores whole step indices so the thumb also snaps to 20 m intervals.
            AddSliderRow(graphics, UiText.SettingsDetailDistance, MinDetailDistance / DetailDistanceStep,
                MaxDetailDistance / DetailDistanceStep, _detailDistance / DetailDistanceStep, true,
                step => UiText.SettingsMeters((int)step * DetailDistanceStep),
                step => SetDetailDistance((int)step * DetailDistanceStep));
            PanelKit.Line(graphics, UiText.SettingsDetailDistanceHint, XUi.Secondary).AddToClassList("x-setting__hint");
            _frameRateChoice = AddChoiceRow(graphics, UiText.SettingsFrameRate, FrameRateLabels,
                index => SetFrameRate(FrameRates[index]));
            PanelKit.Line(graphics, UiText.SettingsFrameRateHint, XUi.Secondary).AddToClassList("x-setting__hint");
            _fpsCounterChoice = AddChoiceRow(graphics, UiText.SettingsFpsCounter, UiText.OffOn,
                index => SetFpsCounter(index == 1));
            _nightParkingChoice = AddChoiceRow(graphics, UiText.SettingsNightParking, UiText.OffOn, index =>
            {
                if ((index == 1) != _nightParkingSetting) ToggleNightParking();
            });
            _nightParkingNote = XUi.Text(UiText.SettingsNightParkingLow, XUi.Caption);
            _nightParkingChoice.parent[0].Add(_nightParkingNote);

            BuildAudioSettings(_settingsPages[2]);

            var gameplay = _settingsPages[3];
            _quickBuildChoice = AddChoiceRow(gameplay, UiText.SettingsQuickBuild, UiText.OffOn,
                index => SetQuickBuild(index == 1));
            _weatherChoice = AddChoiceRow(gameplay, UiText.SettingsWeather, UiText.SettingsWeatherModes, index =>
            {
                if ((index == 0) != _weatherAutomatic) ToggleWeather();
            });
            BuildTutorialReplayRow(gameplay);
            _disastersChoice = AddChoiceRow(gameplay, UiText.SettingsDisasters, UiText.OffOn,
                index => SetDisastersEnabled(index == 1));
            BuildSavePortabilityRow(gameplay);
            BuildCrashLogRow(gameplay);
            SelectSettingsTab(0);
        }

        private void SelectSettingsTab(int index)
        {
            if (index == _settingsTab) return;
            if (_settingsTab >= 0)
            {
                if (_settingsTab == 2 && _audioSettingsDirty) SaveSettings();
                PanelKit.Show(_settingsPages[_settingsTab], false);
            }
            _settingsTab = index;
            PanelKit.Show(_settingsPages[index], true);
            _settingsTabBar.Selected = index;
            if (index == 2) RefreshAudioMoodLabel();
        }

        // A label on the left (with room for a note under it) and text choices on the right.
        private static Segmented AddChoiceRow(VisualElement page, string caption, string[] options, Action<int> select)
        {
            var row = PanelKit.Box("x-setting");
            var label = PanelKit.Box("x-setting__label");
            label.Add(XUi.Text(caption, XUi.Body));
            row.Add(label);
            var choices = PanelKit.Choices(options, select, "x-setting__control");
            row.Add(choices);
            page.Add(row);
            return choices;
        }

        // A label, the slider and its value in a fixed-width box.
        private static void AddSliderRow(VisualElement page, string caption, float min, float max, float value, bool whole,
            Func<float, string> format, Action<float> changed)
        {
            var row = PanelKit.Box("x-setting");
            var label = XUi.Text(caption, XUi.Body);
            label.AddToClassList("x-setting__label");
            var shown = XUi.Text(format(value), XUi.Body);
            shown.AddToClassList("x-setting__value");
            row.Add(label);
            row.Add(new XSlider(min, max, value, whole, current =>
            {
                shown.text = format(current);
                changed(current);
            }));
            row.Add(shown);
            page.Add(row);
        }

        private void AddCameraSlider(VisualElement page, string caption, int min, int max, int current, Action<int> setValue) =>
            AddSliderRow(page, caption, min, max, current, true, value => HudFormat.Percent((int)value), value =>
            {
                setValue((int)value);
                _cameraSettingsDirty = true;
            });

        private void BuildTutorialReplayRow(VisualElement page)
        {
            var row = PanelKit.Box("x-setting");
            var label = XUi.Text(UiText.SettingsTutorial, XUi.Body);
            label.AddToClassList("x-setting__grow");
            row.Add(label);
            row.Add(XUi.Button(UiText.SettingsReplayTutorial, ReplayTutorialFromSettings, ButtonKind.Secondary));
            page.Add(row);
        }

        private void ReplayTutorialFromSettings()
        {
            if (SettingsOpen) ToggleSettings();
            RestartTutorial();
        }

        private void BuildSavePortabilityRow(VisualElement page)
        {
            var row = PanelKit.Box("x-setting");
            var label = XUi.Text(UiText.SavePortabilityTitle, XUi.Body);
            label.AddToClassList("x-setting__grow");
            row.Add(label);
            row.Add(_exportSaveButton = XUi.Button(UiText.ExportSave, ExportActiveCityFromSettings, ButtonKind.Secondary));
            row.Add(_importSaveButton = XUi.Button(UiText.ImportSave, ImportClipboardIntoActiveSlotFromSettings, ButtonKind.Secondary));
            page.Add(row);
        }

        private void BuildCrashLogRow(VisualElement page)
        {
            var row = PanelKit.Box("x-setting");
            _crashLogCount = XUi.Text("", XUi.Body);
            _crashLogCount.AddToClassList("x-setting__grow");
            row.Add(_crashLogCount);
            row.Add(XUi.Button(UiText.View, OpenCrashLog, ButtonKind.Secondary));
            row.Add(_crashLogCopy = XUi.Button(UiText.CrashLogCopy, CopyCrashLog, ButtonKind.Secondary));
            row.Add(_crashLogClear = XUi.Button(UiText.DeleteCity, ClearCrashLog, ButtonKind.Danger));
            page.Add(row);
            RefreshCrashLogCount();
        }

        private void RefreshCrashLogCount()
        {
            if (_crashLogCount == null) return;
            int count = CrashLog.Count;
            if (_shownCrashLogCount == count) return;
            _shownCrashLogCount = count;
            _crashLogCount.text = UiText.CrashLogCount(count);
            _crashLogCopy.SetEnabled(count > 0);
            _crashLogClear.SetEnabled(count > 0);
        }

        private void SaveSettings()
        {
            if (!_cameraSettingsDirty && !_audioSettingsDirty && !_detailSettingsDirty) return;
            if (_detailSettingsDirty)
            {
                PlayerPrefs.SetInt(DetailDistanceKey, _detailDistance);
                _detailSettingsDirty = false;
            }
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

        // Called after SetupHUD: the counter needs the safe-area root.
        private void RestoreFpsCounter()
        {
            if (_previewOutput == null && PlayerPrefs.GetInt(FpsCounterKey, 0) == 1) SetFpsCounter(true);
        }

        private void SetFpsCounter(bool visible)
        {
            if (_fpsText == null)
            {
                _fpsText = HudText("", XUi.Caption, "x-fps");
                _hud.Add(_fpsText);
            }
            SetShown(_fpsText, visible);
            _fpsWindow = _fpsFrames = 0;
            PlayerPrefs.SetInt(FpsCounterKey, visible ? 1 : 0);
            PlayerPrefs.Save();
            RefreshSettingsButtons();
        }

        private void UpdateFpsCounter()
        {
            if (!Shown(_fpsText)) return;
            _fpsWindow += Time.unscaledDeltaTime;
            _fpsFrames++;
            if (_fpsWindow < FpsSampleSeconds) return;
            int fps = Mathf.RoundToInt(_fpsFrames / _fpsWindow);
            if (fps != _displayedFps)
            {
                _displayedFps = fps;
                _fpsText.text = UiText.SettingsFps(fps);
            }
            _fpsWindow = _fpsFrames = 0;
        }

        private void ToggleNightParking()
        {
            _nightParkingSetting = !_nightParkingSetting;
            PlayerPrefs.SetInt(NightParkingKey, _nightParkingSetting ? 1 : 0);
            PlayerPrefs.Save();
            RefreshSettingsButtons();
        }

        private void RefreshSettingsButtons()
        {
            if (_settingsScreen == null) return;
            _graphicsChoice.Selected = _graphicsLevel;
            _frameRateChoice.Selected = Array.IndexOf(FrameRates, _frameRate);
            _fpsCounterChoice.Selected = Shown(_fpsText) ? 1 : 0;
            _nightParkingChoice.Selected = NightParkingEnabled ? 1 : 0;
            _nightParkingChoice.SetEnabled(_graphicsLevel > 0);
            PanelKit.Show(_nightParkingNote, _graphicsLevel == 0);
            _quickBuildChoice.Selected = _quickBuildV2 ? 1 : 0;
            _weatherChoice.Selected = _weatherAutomatic ? 0 : 1;
            if (_disastersChoice != null)
            {
                bool disastersOn = _worldV2 != null ? _worldV2.City.Economy.Disasters.Enabled : _disastersDefaultSetting;
                _disastersChoice.Selected = disastersOn ? 1 : 0;
            }
            if (_hapticsChoice != null) _hapticsChoice.Selected = _hapticsEnabled ? 1 : 0;
            bool hasActiveCity = !MainMenuOpen && _worldV2 != null && _activeSaveSlot != 0;
            _exportSaveButton?.SetEnabled(hasActiveCity);
            _importSaveButton?.SetEnabled(hasActiveCity);
        }
    }
}
