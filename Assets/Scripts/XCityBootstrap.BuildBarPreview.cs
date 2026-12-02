#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureBuildBarPreview()
        {
            Application.runInBackground = true;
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
            try
            {
                WriteUiKitPreviewFrame("build-bar.png");
                VerifyBuildCardArtwork(_openBuildCategory);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }
            yield return null;
            yield return new WaitForEndOfFrame();
            try
            {
                WriteUiKitPreviewFrame("build-cards-zone.png");
                OpenBuildPicker(_buildGroups[2].Categories[0]);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }
            yield return null;
            yield return new WaitForEndOfFrame();
            try
            {
                WriteUiKitPreviewFrame("build-cards-locked.png");
                Debug.Log("XCITY_BUILD_CARDS artwork=pass fallback=pass locked=pass rotation=pass");
                CloseBuildPicker();
                VerifySuspendedRampPreview();
                VerifyOverlayCloseAndRampToolSwitch();
                Debug.Log($"XCITY_BUILD_BAR {Screen.width}x{Screen.height} inventory={options} scroll=restored preview=retained");
                Application.Quit();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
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

            int options = 2; // View and demolition have their own dock buttons.
            foreach (BuildCategory category in _buildCategories) options += category.Options.Length;
            var pin = (RectTransform)_buildViewButton.transform;
            var pinnedBefore = BoundsOnCanvas(pin);

            _hudOverlayButton.onClick.Invoke();
            if (_openBuildCategory != _overlayCategory)
                throw new InvalidOperationException("The HUD button did not open the overlay menu.");
            int overlay = Array.FindIndex(_overlayCategory.Options, option => option.Overlay == CityOverlayMode.Traffic);
            _overlayCategory.Cards[overlay].Button.onClick.Invoke();
            if (_openBuildCategory != null || _overlays.Mode != CityOverlayMode.Traffic)
                throw new InvalidOperationException("Selecting the traffic overlay did not apply it.");
            _buildViewButton.onClick.Invoke();
            if (_overlays.Mode != CityOverlayMode.Traffic)
                throw new InvalidOperationException("View / Move cleared the traffic overlay.");

            _hudOverlayButton.onClick.Invoke();
            if (_openBuildCategory != _overlayCategory || _overlays.Mode != CityOverlayMode.None)
                throw new InvalidOperationException("Opening the overlay picker retained the previous overlay.");
            _overlayCategory.Cards[overlay].Button.onClick.Invoke();

            var traffic = _buildGroups[0];
            traffic.Button.onClick.Invoke();
            if (_overlays.Mode != CityOverlayMode.None || _hudOverlayMark.enabled)
                throw new InvalidOperationException("Opening a build group retained the traffic overlay.");
            var road = traffic.Current;
            const float offset = 240f;
            road.Content.anchoredPosition = new Vector2(-offset, 0f);
            road.Cards[2].Button.onClick.Invoke();
            if (_openBuildCategory != null || _activeRoadType != RoadType.OneWay)
                throw new InvalidOperationException("Choosing a road did not collapse the picker.");
            var anchor = new Vector2Int(center, center);
            var point = new RoadPoint(center + .5f, center + .5f);
            SetRoadAnchor(anchor, point);
            traffic.Button.onClick.Invoke();
            CheckRoadAnchorCleared();
            if (_openBuildCategory != road || Mathf.Abs(road.Content.anchoredPosition.x + offset) > .5f)
                throw new InvalidOperationException($"The picker reopened at {road.Content.anchoredPosition.x}, expected {-offset}.");
            SetBuildBarOverlay(CityOverlayMode.Power);
            var rail = traffic.Categories[2];
            SetRoadAnchor(anchor, point);
            rail.Tab.onClick.Invoke();
            CheckRoadAnchorCleared();
            if (_overlays.Mode != CityOverlayMode.None || Shader.GetGlobalFloat("_XCityInfoView") != 0f ||
                _hudOverlayMark.enabled)
                throw new InvalidOperationException("Switching build tabs retained the power overlay.");
            if (_openBuildCategory != rail || rail.Options[0].Tool != BuildTool.Rail ||
                rail.Options[1].Model != BuildingModel.RailStation ||
                rail.Options[2].Tool != BuildTool.RailFreightStation || rail.Options[3].Tool != BuildTool.RailYard)
                throw new InvalidOperationException("The rail cards are not in the expected order.");
            Canvas.ForceUpdateCanvases();
            if (pinnedBefore != BoundsOnCanvas(pin) || pin.IsChildOf(_buildBarContent))
                throw new InvalidOperationException("Switching tabs moved the pinned view button.");
            var tabBounds = BoundsOnCanvas(traffic.Tabs);
            var viewportBounds = BoundsOnCanvas(_buildPicker.viewport);
            var dockBounds = BoundsOnCanvas(_buildBarRect);
            if (viewportBounds.yMin <= tabBounds.yMax || tabBounds.yMin <= dockBounds.yMax ||
                tabBounds.yMin - dockBounds.yMax > UiTheme.SpaceLarge)
                throw new InvalidOperationException("The tabs should sit just above the dock and below the cards.");
            rail.Cards[2].Button.onClick.Invoke();
            OpenBuildPicker(rail);
            VerifyPinnedDemolition();
            OpenBuildPicker(rail);
            rail.Cards[2].Button.onClick.Invoke();
            OpenBuildPicker(rail);
            if (rail.Cards[2].Ring.color != rail.Swatch || rail.Cards[2].Button.image.color == UiTheme.Button)
                throw new InvalidOperationException("The selected rail tool did not show its border and background.");
            return options;

            void CheckRoadAnchorCleared()
            {
                if (_roadAnchor.HasValue || _streetAnchor.HasValue || _roadAnchorMarker.gameObject.activeSelf)
                    throw new InvalidOperationException("Opening a build tab retained the road start marker.");
            }
        }

        private void VerifyPinnedDemolition()
        {
            var button = (RectTransform)_buildDemolishButton.transform;
            var viewport = (RectTransform)_buildBarContent.parent;
            var before = BoundsOnCanvas(button);
            var position = _buildBarContent.anchoredPosition;
            _buildBarContent.anchoredPosition = position + Vector2.left * BuildSlotWidth;
            if (before != BoundsOnCanvas(button) || before.xMin < BoundsOnCanvas(viewport).xMax - .5f ||
                button.IsChildOf(viewport))
                throw new InvalidOperationException("The demolition button is not pinned to the right of the scroller.");
            _buildBarContent.anchoredPosition = position;

            int money = _city.Money;
            SetBuildBarOverlay(CityOverlayMode.Water);
            _buildDemolishButton.onClick.Invoke();
            if (_overlays.Mode != CityOverlayMode.None)
                throw new InvalidOperationException("Selecting demolition retained the water overlay.");
            if (_activeTool != BuildTool.Bulldoze || _activeBuildingModel != BuildingModel.Default ||
                _openBuildCategory != null || _buildDemolishButton.image.color != UiTheme.Danger || _city.Money != money)
                throw new InvalidOperationException("The pinned demolition button did not select the tool directly.");
        }

        private void VerifyBuildCardArtwork(BuildCategory rail)
        {
            if (!rail.Cards[1].Picture.enabled || !rail.Cards[2].Picture.enabled ||
                rail.Cards[1].Picture.uvRect == rail.Cards[2].Picture.uvRect ||
                !rail.Cards[2].Summary.StartsWith(UiText.BuildingCardSize(3, 2), StringComparison.Ordinal) ||
                rail.Cards[0].Picture.enabled || !rail.Cards[0].Glyph.enabled)
                throw new InvalidOperationException("Rail artwork or missing-art fallback is incorrect.");

            var power = _buildGroups[2].Categories[0];
            OpenBuildPicker(power);
            var locked = power.Cards[Array.FindIndex(power.Options, option => option.Model == BuildingModel.FusionPlant)];
            if (locked.Button.interactable || !locked.Picture.enabled || string.IsNullOrEmpty(locked.Lock.text))
                throw new InvalidOperationException("The locked model did not retain its artwork and unlock condition.");

            _residentialDensity = Density.Low;
            OpenBuildPicker(_buildGroups[1].Categories[0]);
            var card = _openBuildCategory.Cards[0];
            RotateBuildCardArtwork(10f);
            var first = card.Picture.uvRect;
            RotateBuildCardArtwork(10.5f);
            if (first != card.Picture.uvRect)
                throw new InvalidOperationException("The gallery advanced before one second elapsed.");
            RotateBuildCardArtwork(11f);
            if (first == card.Picture.uvRect || card.Frames.Count < 2 || card.GalleryMask != 1)
                throw new InvalidOperationException("The gallery did not rotate among unlocked residential styles.");
            int frame = card.Frame;
            var position = _openBuildCategory.Content.anchoredPosition;
            _openBuildCategory.Content.anchoredPosition = position + Vector2.left * 10000f;
            RotateBuildCardArtwork(14f);
            if (card.Frame != frame)
                throw new InvalidOperationException("The gallery advanced outside the viewport.");
            _openBuildCategory.Content.anchoredPosition = position;
            CloseBuildPicker();
            RotateBuildCardArtwork(15f);
            if (card.Frame != frame)
                throw new InvalidOperationException("The gallery advanced while hidden.");
            OpenBuildPicker(_buildGroups[1].Categories[0]);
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
            SetBuildBarOverlay(CityOverlayMode.Power);
            Vector2 start = new Vector2(Screen.width * .48f, Screen.height * .64f);
            Vector2 end = start + Vector2.right * (Screen.width * .06f);
            BeginGesture(start);
            ContinueGesture(end);
            EndGesture(end);
            if (!_buildViewOnly || (camera - _camTarget).sqrMagnitude < .01f)
                throw new InvalidOperationException("The pinned button did not enable camera movement.");
            _buildViewButton.onClick.Invoke();
            EndGesture(end); // The release of the camera button is not a map gesture.
            if (_overlays.Mode != CityOverlayMode.Power)
                throw new InvalidOperationException("Returning through View / Move cleared the power overlay.");
            if (_buildViewOnly || _activeTool != BuildTool.UnifiedRamp || first != _freeRampStart || last != _freeRampEnd ||
                !_freeRampConfirm.interactable || _city.HighwayRamps.Count != ramps || _city.Money != money)
                throw new InvalidOperationException("Returning to construction changed the ramp preview or placed it.");
        }

        private void VerifyOverlayCloseAndRampToolSwitch()
        {
            OpenBuildPicker(_buildGroups[1].Categories[0]);
            CheckReview(!_freeRampStart.HasValue && !_freeRampEnd.HasValue && !_freeRampVisual.activeSelf &&
                !_freeRampPanel.activeSelf && _pendingBuild == PendingBuild.None,
                "Opening a different build category retained the ramp draft.");
            CloseBuildPicker();
            SelectTool(BuildTool.BusRoute);
            CheckReview(_busPanel.activeSelf, "Selecting the bus tool did not show its panel.");
            SelectTool(BuildTool.Pan);
            CheckReview(!_busPanel.activeSelf, "Switching away from the bus tool retained its panel.");

            var close = _infoPanel.Find("CloseInfo").GetComponent<UnityEngine.UI.Button>();
            foreach (CityOverlayMode mode in new[] { CityOverlayMode.Power, CityOverlayMode.Water, CityOverlayMode.Garbage })
            {
                SetBuildBarOverlay(mode);
                CheckReview(_infoPanel.gameObject.activeSelf, $"The {mode} overlay did not show its panel.");
                close.onClick.Invoke();
                CheckReview(_overlays.Mode == CityOverlayMode.None && !_infoPanel.gameObject.activeSelf &&
                    !_hudOverlayMark.enabled && Shader.GetGlobalFloat("_XCityInfoView") == 0f,
                    $"Closing the {mode} overlay retained its mode or panel.");
            }
        }
    }
}
#endif
