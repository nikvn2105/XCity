#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;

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

            HudAlert[] warnings = { _powerAlert, _waterAlert, _trafficAlert };
            try { VerifyHudPreview(warnings); }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }

            foreach (HudAlert warning in warnings) SetHudWarning(warning, false);
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("hud.png");
            foreach (HudAlert warning in warnings) SetHudWarning(warning, true);
            _hudWarningsPinned = true;
            SetHint(UiText.PanHintV2);
            yield return null;
            yield return new WaitForEndOfFrame();
            try { VerifyHudLayout(warnings); }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }
            WriteUiKitPreviewFrame("hud-warnings.png");
            _hudWarningsPinned = false;

            Debug.Log($"XCITY_HUD {Screen.width}x{Screen.height} budget=pass growth=pass overlays=pass warnings=pass layout=pass");
            Application.Quit();
        }

        // UI Toolkit buttons take no synthetic clicks here, so this calls what each button is wired to.
        private void VerifyHudPreview(HudAlert[] warnings)
        {
            ToggleBudget();
            if (!BudgetOpen) throw new InvalidOperationException("The money stat did not open the budget.");
            ToggleBudget();
            ToggleGrowthOutlook();
            if (!GrowthOutlookOpen) throw new InvalidOperationException("The population stat did not open the growth outlook.");
            ToggleGrowthOutlook();
            if (GrowthOutlookOpen) throw new InvalidOperationException("The growth outlook did not close.");

            ToggleBuildPicker(_overlayCategory);
            if (_openBuildCategory != _overlayCategory || !Shown(_buildPicker))
                throw new InvalidOperationException("The HUD overlay button did not open the overlay picker.");
            ToggleBuildPicker(_overlayCategory);
            SetBuildBarOverlay(CityOverlayMode.Power);
            ToggleBuildPicker(_overlayCategory);
            int powerCard = Array.FindIndex(_overlayCategory.Options, option => option.Overlay == CityOverlayMode.Power);
            if (SelectedOverlay != CityOverlayMode.Power || !Shown(_overlayOffButton) || !_overlayOffButton.enabledSelf ||
                powerCard < 0 || !_overlayCategory.Cards[powerCard].Root.ClassListContains("x-build-card--selected"))
                throw new InvalidOperationException("Reopening the picker lost the selected overlay or its off control.");
            TurnOverlayOff();
            if (SelectedOverlay != CityOverlayMode.None || _overlayOffButton.enabledSelf)
                throw new InvalidOperationException("The overlay off control did not clear the overlay.");

            var economy = _worldV2.City.Economy;
            bool[] expected =
            {
                economy.Utilities.UnpoweredZones > 0 || economy.WaitingZones(ZoneGrowthReason.NoPower) > 0,
                economy.Utilities.UnwateredZones > 0 || economy.WaitingZones(ZoneGrowthReason.NoWater) > 0,
                economy.Traffic.HasTrafficJam
            };
            for (int i = 0; i < warnings.Length; i++) SetHudWarning(warnings[i], !expected[i]);
            RefreshTopBar();
            for (int i = 0; i < warnings.Length; i++)
                if (AlertShown(warnings[i]) != expected[i])
                    throw new InvalidOperationException($"The HUD warning for {warnings[i].Mode} disagrees with the city.");

            foreach (HudAlert warning in warnings)
            {
                SetHudWarning(warning, true);
                ShowAlertOverlay(warning.Mode);
                if (SelectedOverlay != warning.Mode || _openBuildCategory != null)
                    throw new InvalidOperationException($"The HUD warning for {warning.Mode} did not activate its overlay.");
            }
            SetBuildBarOverlay(CityOverlayMode.None);

            SelectTool(BuildTool.Bulldoze);
            SetBuildBarOverlay(CityOverlayMode.Power);
            SelectBulldozeFilterV2(BulldozeFilterMode.UtilitiesAndUnderground);
            if (SelectedOverlay != CityOverlayMode.Underground || BulldozeAllows(BulldozeFilterMode.Roads))
                throw new InvalidOperationException("The underground demolition filter did not switch targets and overlay.");
            SelectBulldozeFilterV2(BulldozeFilterMode.All);
            if (SelectedOverlay != CityOverlayMode.Power)
                throw new InvalidOperationException("Switching demolition filters did not restore the prior overlay.");

            SelectTool(BuildTool.Residential);
            if (!Shown(_buildingStylePicker) || !Shown(_toolExitChipV2) || _toolExitChipV2.parent != _buildingStyleHeader)
                throw new InvalidOperationException("The exit button did not move inside the zoning panel.");
            ExitActiveToolV2();
        }

        // Every HUD part stays inside the safe area, and no two overlap.
        private void VerifyHudLayout(HudAlert[] warnings)
        {
            Rect safe = _ui.Safe.worldBound;
            var parts = new System.Collections.Generic.List<(string Name, Rect Bounds)>();
            foreach (VisualElement island in _hud.Q(className: "x-topbar").Children())
                if (!island.ClassListContains("x-topbar__spacer")) parts.Add(("top bar", island.worldBound));
            foreach (HudAlert warning in warnings) parts.Add(($"{warning.Mode} alert", warning.Button.worldBound));
            parts.Add(("hint", _hint.worldBound));
            parts.Add(("dock", _dockRow[0].worldBound));
            parts.Add(("camera", _cameraCluster.worldBound));
            for (int i = 0; i < parts.Count; i++)
            {
                Rect a = parts[i].Bounds;
                if (a.width <= 0f || a.height <= 0f)
                    throw new InvalidOperationException($"The HUD {parts[i].Name} has no size.");
                if (a.xMin < safe.xMin - .5f || a.xMax > safe.xMax + .5f || a.yMin < safe.yMin - .5f || a.yMax > safe.yMax + .5f)
                    throw new InvalidOperationException($"The HUD {parts[i].Name} leaves the safe area: {a} outside {safe}.");
                for (int j = i + 1; j < parts.Count; j++)
                    if (a.Overlaps(parts[j].Bounds))
                        throw new InvalidOperationException($"The HUD {parts[i].Name} overlaps the {parts[j].Name}.");
            }
        }
    }
}
#endif
