using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureBuildBarPreview()
        {
            _simSpeed = 0f;
            yield return null;
            int options;
            try { options = PrepareBuildBarPreview(); }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }

            yield return new WaitForEndOfFrame();
            Texture2D image = null;
            try
            {
                image = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(_previewOutput, "build-bar.png"), image.EncodeToPNG());
                CloseBuildPicker();
                VerifySuspendedRampPreview();
                Debug.Log($"XCITY_BUILD_BAR {image.width}x{image.height} inventory={options} scroll=restored preview=retained");
                Application.Quit();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
            }
            finally
            {
                if (image != null) Destroy(image);
            }
        }

        private int PrepareBuildBarPreview()
        {
            int center = CitySimulation.LegacyOffset + 16;
            float position = (center + .5f) * CellSize;
            _camTarget = new Vector3(position, WorldTerrain.SurfaceY(center, center), position);
            _camDistance = 65f;
            _camPitch = 62f;
            _camYaw = 35f;
            _weatherPreview = WeatherKind.Sunny;
            _dayNight.SetMode(LightingMode.Day);
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
            RefreshHUD();
            Canvas.ForceUpdateCanvases();
            FitBuildBar();

            int options = 1; // The pinned view button replaced its former menu entry.
            foreach (BuildCategory category in _buildCategories) options += category.Options.Length;
            var pin = (RectTransform)_buildViewButton.transform;
            var pinnedBefore = BoundsOnCanvas(pin);

            _buildOverlayButton.onClick.Invoke();
            if (_openBuildCategory != _overlayCategory)
                throw new InvalidOperationException("The HUD button did not open the overlay menu.");
            int overlay = Array.FindIndex(_overlayCategory.Options, option => option.Overlay == CityOverlayMode.Traffic);
            _overlayCategory.Cards[overlay].Button.onClick.Invoke();
            if (_openBuildCategory != null || _overlays.Mode != CityOverlayMode.Traffic)
                throw new InvalidOperationException("Selecting the traffic overlay did not apply it.");
            SetBuildBarOverlay(CityOverlayMode.None);

            var traffic = _buildGroups[0];
            traffic.Button.onClick.Invoke();
            var road = traffic.Current;
            const float offset = 240f;
            road.Content.anchoredPosition = new Vector2(-offset, 0f);
            road.Cards[2].Button.onClick.Invoke();
            if (_openBuildCategory != null || _activeRoadType != RoadType.OneWay)
                throw new InvalidOperationException("Choosing a road did not collapse the picker.");
            traffic.Button.onClick.Invoke();
            if (_openBuildCategory != road || Mathf.Abs(road.Content.anchoredPosition.x + offset) > .5f)
                throw new InvalidOperationException($"The picker reopened at {road.Content.anchoredPosition.x}, expected {-offset}.");
            var rail = traffic.Categories[2];
            rail.Tab.onClick.Invoke();
            if (_openBuildCategory != rail || rail.Options[0].Tool != BuildTool.Rail ||
                rail.Options[1].Model != BuildingModel.RailStation ||
                rail.Options[2].Tool != BuildTool.RailFreightStation || rail.Options[3].Tool != BuildTool.RailYard)
                throw new InvalidOperationException("The rail cards are not in the expected order.");
            Canvas.ForceUpdateCanvases();
            if (pinnedBefore != BoundsOnCanvas(pin) || pin.IsChildOf(_buildBarContent))
                throw new InvalidOperationException("Switching tabs moved the pinned view button.");
            return options;
        }

        private void VerifySuspendedRampPreview()
        {
            PrepareUnifiedRampPreview();
            var first = _freeRampStart;
            var last = _freeRampEnd;
            int ramps = _city.HighwayRamps.Count;
            int money = _city.Money;
            Vector3 camera = _camTarget;
            _buildViewButton.onClick.Invoke();
            Vector2 start = new Vector2(Screen.width * .48f, Screen.height * .64f);
            Vector2 end = start + Vector2.right * (Screen.width * .06f);
            BeginGesture(start);
            ContinueGesture(end);
            EndGesture(end);
            if (!_buildViewOnly || (camera - _camTarget).sqrMagnitude < .01f)
                throw new InvalidOperationException("The pinned button did not enable camera movement.");
            _buildViewButton.onClick.Invoke();
            EndGesture(end); // The release of the camera button is not a map gesture.
            if (_buildViewOnly || _activeTool != BuildTool.UnifiedRamp || first != _freeRampStart || last != _freeRampEnd ||
                !_freeRampConfirm.interactable || _city.HighwayRamps.Count != ramps || _city.Money != money)
                throw new InvalidOperationException("Returning to construction changed the ramp preview or placed it.");
        }
    }
}
