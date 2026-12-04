#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureHudPreview()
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

            Button[] warnings = { _powerWarning, _waterWarning, _trafficWarning };
            try { VerifyHudPreview(warnings); }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }

            foreach (Button warning in warnings) SetHudWarning(warning, false);
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("hud.png");
            foreach (Button warning in warnings) SetHudWarning(warning, true);
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("hud-warnings.png");

            Debug.Log($"XCITY_HUD {Screen.width}x{Screen.height} budget=pass growth=pass overlays=pass warnings=pass");
            Application.Quit();
        }

        private void VerifyHudPreview(Button[] warnings)
        {
            _moneyText.transform.parent.GetComponent<Button>().onClick.Invoke();
            if (!BudgetOpen) throw new InvalidOperationException("The money stat did not open the budget.");
            ToggleBudget();
            _peopleText.transform.parent.GetComponent<Button>().onClick.Invoke();
            if (_growthOutlook == null || !_growthOutlook.activeSelf)
                throw new InvalidOperationException("The population stat did not open the growth outlook.");
            ToggleGrowthOutlook();

            _hudOverlayButton.onClick.Invoke();
            if (_openBuildCategory != _overlayCategory || !_buildPicker.gameObject.activeInHierarchy)
                throw new InvalidOperationException("The HUD overlay button did not open the overlay picker.");

            var utilities = _worldV2.City.Economy.Utilities;
            bool[] expected = { utilities.UnpoweredZones > 0, utilities.UnwateredZones > 0, _worldV2.City.Economy.Traffic.HasTrafficJam };
            CityOverlayMode[] modes = { CityOverlayMode.Power, CityOverlayMode.Water, CityOverlayMode.Traffic };
            for (int i = 0; i < warnings.Length; i++) SetHudWarning(warnings[i], !expected[i]);
            RefreshTopBar();
            for (int i = 0; i < warnings.Length; i++)
                if (warnings[i].gameObject.activeSelf != expected[i])
                    throw new InvalidOperationException($"The HUD warning for {modes[i]} disagrees with the city.");

            for (int i = 0; i < warnings.Length; i++)
            {
                SetHudWarning(warnings[i], true);
                warnings[i].onClick.Invoke();
                if (SelectedOverlay != modes[i] || _openBuildCategory != null)
                    throw new InvalidOperationException($"The HUD warning for {modes[i]} did not activate its overlay.");
            }
            SetBuildBarOverlay(CityOverlayMode.None);

            foreach (Button warning in warnings) SetHudWarning(warning, true);
            Canvas.ForceUpdateCanvases();
            var safe = BoundsOnCanvas(_safeAreaRoot);
            var toolbar = BoundsOnCanvas((RectTransform)_topButtons);
            var hint = BoundsOnCanvas(_hudStatusText.rectTransform);
            if (toolbar.xMax > safe.xMax || Array.Exists(warnings, button =>
                BoundsOnCanvas((RectTransform)button.transform).Overlaps(hint)))
                throw new InvalidOperationException("The HUD toolbar or alerts overflow their allotted space.");
        }
    }
}
#endif
