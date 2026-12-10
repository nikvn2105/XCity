#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using Button = UnityEngine.UIElements.Button;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private bool _panelPreviewFailed;

        private IEnumerator CaptureSettingsPreview()
        {
            yield return PreparePanelPreview();
            if (!PreviewStep(() =>
            {
                ToggleSettings();
                Expect(SettingsOpen && _settingsTab == 0, "Opening settings did not select the controls tab.");
            })) yield break;

            string[] names = { "controls", "graphics", "audio", "gameplay" };
            for (int i = 0; i < names.Length; i++)
            {
                int tab = i;
                if (!PreviewStep(() =>
                {
                    PreviewClick(_settingsTabBar[tab]);
                    VerifySettingsTab(tab);
                })) yield break;
                yield return PanelShot(_settingsScreen.Panel, "settings-" + names[i]);
                if (_panelPreviewFailed) yield break;
            }
            if (!PreviewStep(() =>
            {
                PreviewClick(_settingsScreen.Panel.Q<Button>(className: "x-close"));
                Expect(!SettingsOpen && !_settingsScreen.Shown, "The close button did not close settings.");
            })) yield break;
            Debug.Log($"XCITY_SETTINGS {Screen.width}x{Screen.height} tabs=4 layout=pass");
            Application.Quit();
        }

        private void VerifySettingsTab(int index)
        {
            Expect(_settingsTabBar.Selected == index, "The settings tab bar did not select the tab.");
            for (int i = 0; i < _settingsPages.Length; i++)
                Expect(_settingsPages[i].style.display.value == (i == index ? DisplayStyle.Flex : DisplayStyle.None),
                    "The settings tab and visible page disagree.");
            var sliders = _settingsPages[index].Query<XSlider>().ToList();
            switch (index)
            {
                case 0:
                    Expect(sliders.Count == 3 && sliders[0].Value == _cameraSensitivity &&
                        sliders[1].Value == _cameraPanSensitivity && sliders[2].Value == _cameraHeightSensitivity,
                        "Camera preferences are missing from the controls tab.");
                    break;
                case 1:
                    Expect(_graphicsChoice.Selected == _graphicsLevel &&
                        _frameRateChoice.Selected == Array.IndexOf(FrameRates, _frameRate),
                        "The display settings do not show the current values.");
                    PreviewClick(_fpsCounterChoice[1]);
                    Expect(Shown(_fpsText), "The FPS choice did not show the counter.");
                    PreviewClick(_fpsCounterChoice[0]);
                    Expect(!Shown(_fpsText) && _fpsCounterChoice.Selected == 0, "The FPS choice did not hide the counter.");
                    break;
                case 2:
                    Expect(sliders.Count == AudioVolumeLabels.Length, "A volume control is missing.");
                    for (int i = 0; i < sliders.Count; i++)
                        Expect(sliders[i].Value == _audio.Volume((AudioVolume)i), "A volume slider did not load its saved value.");
                    break;
                case 3:
                    Expect(_quickBuildChoice.Selected == (_quickBuildV2 ? 1 : 0) &&
                        _crashLogCopy.parent.parent == _settingsPages[3], "The gameplay tab is missing quick build or crash log controls.");
                    break;
            }
        }

        // The city in daylight behind the panels, like the HUD capture.
        private IEnumerator PreparePanelPreview()
        {
            Application.runInBackground = true;
            _simSpeed = 0f;
            yield return null;
            var start = _worldV2.City.Terrain.StartPosition;
            _camTarget = new Vector3(start.X, _worldV2.City.Terrain.SampleHeight(start.X, start.Z), start.Z);
            _camDistance = 65f;
            _camPitch = 62f;
            _camYaw = 35f;
            _dayNight.SetMode(LightingMode.Day);
            UpdateCameraTransform();
            DrawWorldV2();
        }

        // Runs a step of a capture; a failure quits with an error code.
        private bool PreviewStep(Action step)
        {
            try
            {
                step();
                return true;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                _panelPreviewFailed = true;
                Application.Quit(1);
                return false;
            }
        }

        // Software rendering can span a timer and its animation across several slow frames.
        private IEnumerator PanelShot(VisualElement panel, string name)
        {
            var frame = panel.parent;
            var buttons = panel.Query<Button>().ToList();
            yield return new WaitForSecondsRealtime(.35f);
            float deadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < deadline && Transitioning())
                yield return null;
            yield return new WaitForEndOfFrame();
            PreviewStep(() =>
            {
                Expect(!Transitioning(), $"{name}: the panel did not finish opening.");
                VerifyPanelLayout(panel, name);
                WriteUiKitPreviewFrame(name + ".png");
            });

            bool Transitioning() => frame.ClassListContains("x-modal--hidden") ||
                frame.resolvedStyle.opacity < .999f || buttons.Exists(HasButtonScale);
        }

        private static bool HasButtonScale(Button button) =>
            button.resolvedStyle.display != DisplayStyle.None && button.layout.width > 0f &&
            Mathf.Abs(button.worldBound.width - button.layout.width) > .01f;

        private static void Expect(bool condition, string issue)
        {
            if (!condition) throw new InvalidOperationException(issue);
        }

        // A button press as the player makes it, so the click sound and the handler both run.
        private static void PreviewClick(VisualElement button)
        {
            Expect(button != null, "A preview button is missing.");
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private void VerifyPanelLayout(VisualElement panel, string screen)
        {
            Rect safe = _ui.TopSafe.worldBound, screenRect = _ui.Top.worldBound;
            Expect(Inside(safe, screenRect), $"{screen}: the safe area {safe} leaves the screen {screenRect}.");
            Expect(Inside(panel.worldBound, safe), $"{screen}: the panel {panel.worldBound} leaves the safe area {safe}.");
            var picked = panel.panel.Pick(panel.worldBound.center);
            Expect(picked == panel || picked != null && panel.Contains(picked),
                $"The {screen} panel is behind {Describe(picked)}.");
            VerifyChildren(panel, screen);
        }

        private Vector2 MeasurePreviewText(TextElement text, float width, bool wraps)
        {
            var intrinsic = text.MeasureTextSize(text.text, float.NaN, VisualElement.MeasureMode.Undefined,
                float.NaN, VisualElement.MeasureMode.Undefined);
            float scale = _ui.PixelsPerUnit;
            // Use the intrinsic size when it fits. Constraining a single-line label to its laid-out
            // width can make Unity 6 wrap it after rounding that width down to physical pixels.
            if (!wraps || intrinsic.x <= width + 1f / scale) return intrinsic;
            float measurementWidth = (Mathf.Floor(width * scale) + 1.25f) / scale;
            return text.MeasureTextSize(text.text, measurementWidth, VisualElement.MeasureMode.AtMost,
                float.NaN, VisualElement.MeasureMode.Undefined);
        }

        // In-flow children stay inside their parent and apart from each other; text fits; buttons are touch-sized.
        private void VerifyChildren(VisualElement parent, string screen)
        {
            Rect bounds = parent.contentContainer.worldBound;
            VisualElement previous = null;
            foreach (var child in parent.Children())
            {
                if (child.resolvedStyle.display == DisplayStyle.None) continue;
                string name = $"{screen}: {Describe(child)}";
                if (child.resolvedStyle.position == Position.Relative)
                {
                    Expect(Inside(child.worldBound, bounds), $"{name} {child.worldBound} leaves its parent {bounds}.");
                    Expect(previous == null || !Overlap(previous.worldBound, child.worldBound),
                        $"{name} overlaps {Describe(previous)}.");
                    previous = child;
                }
                if (child is Button button)
                    Expect(button.worldBound.width >= 43.5f && button.worldBound.height >= 43.5f,
                        $"{name} is {button.worldBound.size}, under 44 pt.");
                if (child is TextElement text && !string.IsNullOrEmpty(text.text) && !child.ClassListContains("x-ellipsis"))
                {
                    Rect box = text.contentRect;
                    bool wraps = text.resolvedStyle.whiteSpace == WhiteSpace.Normal;
                    Vector2 need = MeasurePreviewText(text, box.width, wraps);
                    Expect(need.x <= box.width + 1f && need.y <= box.height + 1f,
                        $"{name} clips \"{text.text}\": needs {need}, has {box.size}.");
                }
                VerifyChildren(child, screen);
            }
        }

        private static string Describe(VisualElement element) =>
            element == null ? "nothing" : element is TextElement text && !string.IsNullOrEmpty(text.text) ? $"\"{text.text}\"" :
            $"{element.GetType().Name}.{string.Join(".", element.GetClasses())}";

        private static bool Inside(Rect inner, Rect outer) =>
            inner.xMin >= outer.xMin - .5f && inner.yMin >= outer.yMin - .5f &&
            inner.xMax <= outer.xMax + .5f && inner.yMax <= outer.yMax + .5f;

        private static bool Overlap(Rect a, Rect b) =>
            a.xMin < b.xMax - .5f && b.xMin < a.xMax - .5f && a.yMin < b.yMax - .5f && b.yMin < a.yMax - .5f;
    }
}
#endif
