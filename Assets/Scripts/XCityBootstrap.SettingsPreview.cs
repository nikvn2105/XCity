#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureSettingsPreview()
        {
            Application.runInBackground = true;
            _simSpeed = 0f;
            yield return null;
            int center = CitySimulation.LegacyOffset + 16;
            float position = (center + .5f) * CellSize;
            _camTarget = new Vector3(position, WorldTerrain.SurfaceY(center, center), position);
            _camDistance = 65f;
            _camPitch = 62f;
            _camYaw = 35f;
            _dayNight.SetMode(LightingMode.Day);
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
            ToggleSettings();
            if (!SettingsOpen || _settingsTab != 0)
            {
                Debug.LogError("Opening settings did not select the controls tab.");
                Application.Quit(1);
                yield break;
            }

            string[] names = { "controls", "graphics", "audio", "gameplay" };
            for (int i = 0; i < names.Length; i++)
            {
                yield return null;
                try
                {
                    _settingsTabs[i].onClick.Invoke();
                    Canvas.ForceUpdateCanvases();
                    VerifySettingsPage(i);
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                    yield break;
                }
                yield return new WaitForSecondsRealtime(.12f);
                yield return new WaitForEndOfFrame();
                try { WriteUiKitPreviewFrame("settings-" + names[i] + ".png"); }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                    yield break;
                }
            }
            ToggleSettings();
            if (SettingsOpen)
            {
                Debug.LogError("Settings did not close after switching tabs.");
                Application.Quit(1);
                yield break;
            }
            Debug.Log($"XCITY_SETTINGS {Screen.width}x{Screen.height} tabs=4 controls=3 audio=4");
            Application.Quit();
        }

        private void VerifySettingsPage(int index)
        {
            for (int i = 0; i < _settingsPages.Length; i++)
            {
                if (_settingsPages[i].gameObject.activeInHierarchy != (i == index) ||
                    _settingsTabs[i].colors.normalColor != (i == index ? UiTheme.Selected : UiTheme.Button))
                    throw new InvalidOperationException("The settings tab and visible page disagree.");
            }

            var page = _settingsPages[index];
            var bounds = BoundsOnCanvas(page);
            foreach (RectTransform row in page)
            {
                var rowBounds = BoundsOnCanvas(row);
                if (rowBounds.yMin < bounds.yMin - .5f || rowBounds.yMax > bounds.yMax + .5f)
                    throw new InvalidOperationException($"Settings row {row.name} clips on tab {index}. Page {bounds}. Row {rowBounds}.");
            }
            switch (index)
            {
                case 0:
                    var sliders = page.GetComponentsInChildren<Slider>();
                    if (sliders.Length != 3 ||
                        sliders[0].value != _cameraSensitivity || sliders[1].value != _cameraPanSensitivity ||
                        sliders[2].value != _cameraHeightSensitivity)
                        throw new InvalidOperationException("Camera preferences are missing from the controls tab.");
                    break;
                case 1:
                    if (page.GetComponentsInChildren<Button>().Length != GraphicsLabels.Length + FrameRates.Length + 3 ||
                        _graphicsButtons[_graphicsLevel].colors.normalColor != UiTheme.Selected ||
                        _frameRateButtons[Array.IndexOf(FrameRates, _frameRate)].colors.normalColor != UiTheme.Selected)
                        throw new InvalidOperationException("The display settings are incomplete.");
                    break;
                case 2:
                    var volumes = page.GetComponentsInChildren<Slider>();
                    if (volumes.Length != AudioVolumeLabels.Length)
                        throw new InvalidOperationException("A volume control is missing.");
                    for (int i = 0; i < volumes.Length; i++)
                        if (volumes[i].value != _audio.Volume((AudioVolume)i))
                            throw new InvalidOperationException("A volume slider did not load its saved value.");
                    break;
                case 3:
                    if (page.Find("QuickBuild").GetComponentInChildren<Text>().text !=
                        (_quickBuild ? UiText.QuickBuildOn : UiText.QuickBuildOff) ||
                        !_crashLogCopy.gameObject.activeInHierarchy || !_crashLogClear.gameObject.activeInHierarchy)
                        throw new InvalidOperationException("Quick build or the crash log is missing.");
                    break;
            }
        }
    }
}
#endif
