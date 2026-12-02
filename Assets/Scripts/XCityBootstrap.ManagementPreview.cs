#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureManagementPreview()
        {
            Application.runInBackground = true;
            _simSpeed = 0f;
            _dayNight.SetMode(LightingMode.Day);
            string directory = Path.Combine(_previewOutput, "management-save-" + Guid.NewGuid().ToString("N"));
            _save = new CitySave(directory, JsonUtility.ToJson, JsonUtility.FromJson,
                tick => (int)GameClock.DayAt(tick), Debug.LogWarning, deferTraffic: true);
            if (!_save.Write(2, UiText.DefaultCityName(2), _city) || !_save.Write(3, UiText.SampleCity, _city))
                throw new InvalidOperationException("Could not prepare management preview saves.");
            File.WriteAllText(Path.Combine(directory, "slot-1.json"), "{}");

            _menuBackgroundSlot = 2;
            _menuBackgroundName = UiText.DefaultCityName(2);
            ShowMainMenu();
            RefreshSceneDetail(int.MaxValue);
            yield return new WaitForSecondsRealtime(.35f);
            if (_hudOverlayButton.gameObject.activeInHierarchy)
                throw new InvalidOperationException("The gameplay HUD is visible behind the main menu.");
            if (_recentCityName.text != UiText.DefaultCityName(2) || _recentCityAction.text != UiText.MenuEnterCity)
                throw new InvalidOperationException("The recent city did not show the background save.");
            foreach (var (mode, shot) in new[] { (LightingMode.Day, "home-day"), (LightingMode.Sunset, "home-sunset"),
                (LightingMode.Night, "home-night") })
            {
                _dayNight.SetMode(mode);
                yield return ManagementFrame(shot, _menuWindow, _menuActions.GetComponentsInChildren<Button>());
            }
            _dayNight.SetMode(LightingMode.Day);
            MenuPreviewButton(_menuActions.transform, UiText.CrashLogTitle).onClick.Invoke();
            if (!_crashLogPanel.activeInHierarchy || !_crashLogCopy.gameObject.activeInHierarchy)
                throw new InvalidOperationException("The crash log viewer or copy action was lost.");
            ToggleSettings();
            MenuPreviewButton(_menuActions.transform, UiText.MenuLoadCity).onClick.Invoke();
            _slotCards[0].Choose.onClick.Invoke();
            if (!MainMenuOpen || _menuNotice.text != UiText.LoadFailed)
                throw new InvalidOperationException("Loading a corrupt slot changed the existing error flow.");
            _slotCards[1].Rename.onClick.Invoke();
            yield return ManagementFrame("rename", _menuDialogPanel, _menuDialog.GetComponentsInChildren<Button>());
            _menuCityName.text = UiText.SampleCity + " 2";
            MenuPreviewButton(_menuDialog.transform, UiText.SaveCityName).onClick.Invoke();
            if (_save.ReadSummary(2)?.name != UiText.SampleCity + " 2")
                throw new InvalidOperationException("Renaming did not update the save.");
            _slotCards[0].Delete.onClick.Invoke();
            yield return ManagementFrame("delete", _menuDialogPanel, _menuDialog.GetComponentsInChildren<Button>());
            MenuPreviewButton(_menuDialog.transform, UiText.Cancel).onClick.Invoke();
            if (!_save.HasSave(1)) throw new InvalidOperationException("Cancel deleted a save.");
            _slotCards[0].Delete.onClick.Invoke();
            MenuPreviewButton(_menuDialog.transform, UiText.DeleteCity).onClick.Invoke();
            if (_save.HasSave(1)) throw new InvalidOperationException("Confirmed deletion did not clear the slot.");
            yield return ManagementFrame("slots", _menuWindow, _slotScreen.GetComponentsInChildren<Button>());

            OpenSampleCity();
            MenuPreviewButton(_menuDialog.transform, UiText.OverwriteCity);
            CloseMenuDialog();
            if (!TryReadSampleCity(out _)) throw new InvalidOperationException("The bundled sample city did not load.");
            _city.ActivateTerrain();

            ShowSlots(creating: true);
            _slotCards[0].Choose.onClick.Invoke();
            MenuPreviewButton(_menuDialog.transform, UiText.SandboxOff).onClick.Invoke();
            if (!_newSandbox) throw new InvalidOperationException("The sandbox toggle did not change the new city options.");
            MenuPreviewButton(_menuDialog.transform, UiText.SandboxOn);
            Canvas.ForceUpdateCanvases();
            Rect safe = Screen.safeArea;
            var nameRect = (RectTransform)_menuCityName.transform;
            var keyboard = new Rect(safe.xMin, 0f, safe.width, safe.yMax - safe.height * .14f);
            LayoutCityNameForKeyboard(keyboard);
            Vector2 lower = RectTransformUtility.WorldToScreenPoint(null, nameRect.TransformPoint(nameRect.rect.min));
            if (_menuKeyboardLift <= 0f || lower.y < keyboard.yMax)
                throw new InvalidOperationException("The city name was clipped by the simulated keyboard.");
            LayoutCityNameForKeyboard(Rect.zero);
            yield return ManagementFrame("new-city", _menuDialogPanel, _menuDialog.GetComponentsInChildren<Button>());
            CloseMenuDialog();

            ShowBankruptcy();
            _bankruptPanel.transform.Find("Dialog/DialogActions/NewCity").GetComponent<Button>().onClick.Invoke();
            if (!MainMenuOpen || !_slotScreen.activeSelf || !_creatingCity)
                throw new InvalidOperationException("Bankruptcy did not lead to new-city slot selection.");
            _bankruptPanel.SetActive(false);
            _dayNight.SetMode(LightingMode.Night);
            HideMainMenu();
            if (_dayNight.Mode != LightingMode.Day)
                throw new InvalidOperationException("Leaving the menu did not restore the player's lighting.");
            if (!_hudOverlayButton.gameObject.activeInHierarchy)
                throw new InvalidOperationException("The gameplay HUD did not return after leaving the menu.");
            FrameManagementPreview();
            if (_hudOverlayButton.transform.GetSiblingIndex() != _topButtons.childCount - 1)
                throw new InvalidOperationException("The overlay button was not at the right end of the toolbar.");
            yield return ManagementFrame("hud", _safeAreaRoot, _hudOverlayButton);
            SelectTool(BuildTool.Pan);
            foreach (int index in _city.OccupiedIndices)
            {
                int x = index / GridSize, z = index % GridSize;
                if (_city.GetCell(x, z).Type != CellType.Residential) continue;
                _inspectedCell = new Vector2Int(x, z);
                break;
            }
            RefreshInfoViewHUD();
            yield return new WaitForSecondsRealtime(.35f);
            if (!_infoPanel.gameObject.activeInHierarchy || _infoBody.text.Length == 0)
                throw new InvalidOperationException("Building inspection did not show the selected lot.");
            yield return ManagementFrame("building", _infoPanel, _infoActions.GetComponentsInChildren<Button>());
            CloseInfoView();
            var closeInfo = _infoPanel.Find("CloseInfo").GetComponent<Button>();
            foreach (var mode in new[] { CityOverlayMode.Power, CityOverlayMode.Water, CityOverlayMode.Garbage })
            {
                SetBuildBarOverlay(mode);
                yield return CheckClose(mode);
            }
            _powerWarning.onClick.Invoke();
            yield return CheckClose(CityOverlayMode.Power);
            _waterWarning.onClick.Invoke();
            yield return CheckClose(CityOverlayMode.Water);

            IEnumerator CheckClose(CityOverlayMode expected)
            {
                if (_overlays.Mode != expected || !_infoPanel.gameObject.activeInHierarchy)
                    throw new InvalidOperationException($"Missing {expected} legend.");
                yield return WaitForLegendSlide();
                closeInfo.onClick.Invoke();
                if (_overlays.Mode != CityOverlayMode.None || _hudOverlayMark.enabled ||
                    Shader.GetGlobalFloat("_XCityInfoView") != 0f)
                    throw new InvalidOperationException($"Closing {expected} left the map overlay active.");
                yield return WaitForLegendSlide();
                if (_infoPanel.gameObject.activeInHierarchy)
                    throw new InvalidOperationException($"Closing {expected} left the legend active.");
            }

            IEnumerator WaitForLegendSlide()
            {
                float deadline = Time.realtimeSinceStartup + 3f;
                while (_infoSlide != null && Time.realtimeSinceStartup < deadline) yield return null;
                if (_infoSlide != null) throw new InvalidOperationException("The info panel slide did not finish.");
            }
            yield return CaptureInspectorActions();

            SelectTool(BuildTool.BusRoute);
            yield return ManagementFrame("bus", (RectTransform)_busPanel.transform, _confirmBus, _deleteBus);
            SelectTool(BuildTool.MetroRoute);
            yield return ManagementFrame("metro", (RectTransform)_metroPanel.transform, _metroBuild, _metroDelete);
            SelectTool(BuildTool.RailPassengerRoute);
            yield return ManagementFrame("rail", (RectTransform)_railPanel.transform, _railConfirm, _railDelete);
            SelectTool(BuildTool.FerryRoute);
            yield return ManagementFrame("ferry", (RectTransform)_ferryPanel.transform, _ferryConfirm, _ferryDelete);
            SelectTool(BuildTool.Pan);
            SetBuildBarOverlay(CityOverlayMode.PublicTransit);
            if (!_metroToRail.gameObject.activeInHierarchy)
                throw new InvalidOperationException("The public transit overlay did not open the metro overview.");
            _metroToRail.onClick.Invoke();
            if (!_railToMetro.gameObject.activeInHierarchy)
                throw new InvalidOperationException("Metro could not switch to the rail overview.");
            _railToMetro.onClick.Invoke();
            if (!_metroToRail.gameObject.activeInHierarchy)
                throw new InvalidOperationException("Rail could not switch back to the metro overview.");

            Debug.Log($"XCITY_MANAGEMENT {Screen.width}x{Screen.height} slots=pass dialogs=pass inspection=pass routes=4 crashlog=pass");
            Application.Quit();
        }

        private IEnumerator CaptureInspectorActions()
        {
            Vector2Int home = default;
            for (int x = CitySimulation.LegacyOffset + 18; x < GridSize - 3 && home == default; x++)
            for (int z = CitySimulation.LegacyOffset + 16; z < GridSize - 3 && home == default; z++)
            {
                bool clear = true;
                float height = WorldTerrain.SurfaceY(x, z);
                for (int dx = -2; dx <= 2 && clear; dx++)
                for (int dz = -2; dz <= 2 && clear; dz++)
                    clear = _city.GetCell(x + dx, z + dz).Type == CellType.Empty &&
                        WorldTerrain.IsLand(x + dx, z + dz) && !WorldTerrain.IsSlope(x + dx, z + dz) &&
                        WorldTerrain.SurfaceY(x + dx, z + dz) == height;
                if (clear) home = new Vector2Int(x, z);
            }
            Vector2Int road = home + Vector2Int.right, plant = road + Vector2Int.right;
            if (home == default || !_city.TrySetCell(home.x, home.y, CellType.Residential) ||
                !_city.TrySetCell(road.x, road.y, CellType.Road))
                throw new InvalidOperationException("Could not prepare the inspector preview neighborhood.");

            FocusCamera(new Vector3((home.x + .5f) * CellSize, 0f, (home.y + .5f) * CellSize));
            RefreshSceneDetail(int.MaxValue);
            _inspectedCell = home;
            RefreshHUD();
            if (_infoDiagnosisText.text != UiText.UtilityNetworkShortage(UtilityKind.Power, false) || !_infoDiagnosisButton.gameObject.activeSelf)
                throw new InvalidOperationException("The disconnected home did not identify the missing power supply.");

            PreviewDeliveryClick(_infoPinButton);
            yield return new WaitForSecondsRealtime(.3f);
            yield return ManagementFrame("inspector-pinned", _infoPanel, _infoPinButton, _infoMoreButton, _infoPrimaryButton,
                _infoDiagnosisButton);

            var infrastructure = _infoDynamicSection.Find(nameof(InspectorGroup.Infrastructure));
            var infrastructureBody = infrastructure.Find("AccordionBody").gameObject;
            if (infrastructureBody.activeSelf)
                throw new InvalidOperationException("Inspector details must start collapsed.");
            PreviewDeliveryClick(infrastructure.GetComponentInChildren<Button>());
            Canvas.ForceUpdateCanvases();
            if (!infrastructureBody.activeSelf)
                throw new InvalidOperationException("The infrastructure details did not expand.");

            float overflow = _infoScroll.content.rect.height - _infoViewport.rect.height;
            if (overflow > 1f)
            {
                Vector2 startInPanel = RectTransformUtility.WorldToScreenPoint(null,
                    _infoViewport.TransformPoint(_infoViewport.rect.center));
                var swipe = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                {
                    position = startInPanel,
                    button = UnityEngine.EventSystems.PointerEventData.InputButton.Left
                };
                _infoScroll.OnBeginDrag(swipe);
                swipe.position += Vector2.up * Mathf.Min(overflow * 2f, Screen.height * .25f);
                _infoScroll.OnDrag(swipe);
                _infoScroll.OnEndDrag(swipe);
                _infoScroll.StopMovement();
                Canvas.ForceUpdateCanvases();
                if (_infoScroll.content.anchoredPosition.y <= 0f)
                    throw new InvalidOperationException("Dragging inside the right panel did not scroll the details.");
            }

            float scrollOffset = _infoScroll.content.anchoredPosition.y;
            _infoModularSignature = null;
            RefreshInfoViewHUD();
            yield return null;
            Canvas.ForceUpdateCanvases();
            infrastructure = _infoDynamicSection.Find(nameof(InspectorGroup.Infrastructure));
            if (!infrastructure.Find("AccordionBody").gameObject.activeInHierarchy ||
                Mathf.Abs(_infoScroll.content.anchoredPosition.y - scrollOffset) > .5f)
                throw new InvalidOperationException("A refreshed inspector reset the open section or scroll position.");
            yield return ManagementFrame("inspector-scrolled", _infoPanel, _infoPinButton, _infoMoreButton, _infoPrimaryButton);

            PreviewDeliveryClick(infrastructure.GetComponentInChildren<Button>());
            Canvas.ForceUpdateCanvases();

            var start = new Vector2(Screen.width * .31f, Screen.height * .53f);
            var end = start + Vector2.right * (Screen.width * .06f);
            Vector3 center = _camTarget;
            float distance = _camDistance;
            BeginGesture(start);
            EndGesture(start);
            BeginGesture(start);
            ContinueGesture(end);
            EndGesture(end);
            var first = new Touch { position = start };
            var second = new Touch { position = end };
            BeginTwoFingerGesture(first, second);
            first.position -= Vector2.right * 16f;
            second.position += Vector2.right * 16f;
            ContinueTwoFingerGesture(first, second);
            if (_infoPin?.Point != home || _inspectedCell != home || _inspectionOutline?.enabled != true ||
                Vector3.Distance(center, _camTarget) < .1f || Mathf.Abs(distance - _camDistance) < .1f)
                throw new InvalidOperationException("Pinning did not preserve the home during tap, pan and zoom.");

            center = _camTarget;
            distance = _camDistance;
            PreviewDeliveryClick(_infoDiagnosisButton);
            if (_overlays.Mode != CityOverlayMode.Power || _inspectedCell != home ||
                _infoPinCaption.text != UiText.InspectorBack)
                throw new InvalidOperationException("The network view lost the home or the return action.");
            yield return ManagementFrame("inspector-network", _infoPanel, _infoPinButton, _infoPrimaryButton);

            if (!_city.TrySetCell(plant.x, plant.y, CellType.PowerPlant))
                throw new InvalidOperationException("Could not connect the inspector preview generator.");
            FocusCamera(new Vector3((plant.x + .5f) * CellSize, 0f, (plant.y + .5f) * CellSize));
            Vector2 tap = _cam.WorldToScreenPoint(_camTarget);
            BeginGesture(tap);
            EndGesture(tap);
            if (_inspectedCell != plant || _infoPrimaryAction != InspectorAction.Output)
                throw new InvalidOperationException("The generator did not offer its output control.");
            PreviewDeliveryClick(_infoPrimaryButton);
            if (!_infoUpgradeSection.gameObject.activeInHierarchy || !_infoUtilitySlider.gameObject.activeInHierarchy)
                throw new InvalidOperationException("Adjusting output did not expand the utility controls.");
            PreviewDeliveryClick(_infoPanel.Find("CloseInfo").GetComponent<Button>());
            if (_overlays.Mode != CityOverlayMode.None || _inspectedCell != home ||
                _camTarget != center || _camDistance != distance || _infoDiagnosisText.text != UiText.UtilityNetworkShortage(UtilityKind.Water, false))
                throw new InvalidOperationException("Returning did not restore the home and refresh the cause after connecting power.");

            long money = _city.Money;
            PreviewDeliveryClick(_infoMoreButton);
            PreviewDeliveryClick(_infoDemolish);
            if (_city.Money != money || _city.GetCell(home.x, home.y).Type != CellType.Residential || !_infoDemolition.HasValue)
                throw new InvalidOperationException("The first demolition press must only stage the quote.");
            yield return ManagementFrame("inspector-actions", _infoPanel, _infoDemolish);
            PreviewDeliveryClick(_infoMoreButton);
            if (_infoDemolition.HasValue || _infoMoreActions.gameObject.activeSelf)
                throw new InvalidOperationException("Closing more actions did not cancel the demolition quote.");

            if (!_city.TrySetCell(home.x, home.y, CellType.Empty))
                throw new InvalidOperationException("Could not remove the pinned preview home.");
            RefreshHUD();
            if (_infoPin.HasValue || _inspectedCell.HasValue)
                throw new InvalidOperationException("The removed home stayed pinned.");
            _inspectedCell = road;
            RefreshHUD();
            OpenOverlayFromInspector(CityOverlayMode.Traffic);
            if (_trafficRoad != CitySimulation.CellIndex(road.x, road.y))
                throw new InvalidOperationException("Opening traffic from a road did not select its flow.");
            PreviewDeliveryClick(_infoPinButton);
            if (_trafficRoad >= 0 || _inspectedCell != road || _overlays.Mode != CityOverlayMode.None)
                throw new InvalidOperationException("Returning from traffic did not restore the road inspector.");
            PreviewDeliveryClick(_infoPrimaryButton);
            if (_activeTool != BuildTool.RoadEdit || _roadEditSelection.Targets.Count != 1 ||
                !_roadEditPanel.gameObject.activeInHierarchy)
                throw new InvalidOperationException("The road action did not open the existing editor for the selected segment.");
            CloseRoadEditPanel();
            if (!ViewingMap || _inspectedCell != road)
                throw new InvalidOperationException("Closing the editor did not return to the selected road.");
            CloseInfoView();
            Debug.Log($"XCITY_INSPECTOR_ACTIONS {Screen.width}x{Screen.height} pin=pass navigation=pass utility=pass demolition=pass road=pass scroll=pass");
        }

        private void FrameManagementPreview()
        {
            int center = CitySimulation.LegacyOffset + 16;
            float position = (center + .5f) * CellSize;
            _camTarget = new Vector3(position, WorldTerrain.SurfaceY(center, center), position);
            _camDistance = 65f;
            _camPitch = 62f;
            _camYaw = 35f;
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
        }

        private static Button MenuPreviewButton(Transform parent, string caption)
        {
            foreach (Button button in parent.GetComponentsInChildren<Button>())
                if (UiButtonCaption(button).text == caption) return button;
            throw new InvalidOperationException($"Missing menu action: {caption}");
        }

        private IEnumerator ManagementFrame(string name, RectTransform panel, params Button[] buttons)
        {
            yield return new WaitForEndOfFrame();
            var bounds = BoundsOnCanvas(panel);
            if (!panel.gameObject.activeInHierarchy) throw new InvalidOperationException($"Panel is hidden in {name}.");
            foreach (Button button in buttons)
            {
                var area = BoundsOnCanvas((RectTransform)button.transform);
                if (!button.gameObject.activeInHierarchy || area.xMin < bounds.xMin - .5f || area.xMax > bounds.xMax + .5f ||
                    area.yMin < bounds.yMin - .5f || area.yMax > bounds.yMax + .5f)
                    throw new InvalidOperationException($"Button {UiButtonCaption(button).text} is clipped in {name}. Panel {bounds}, button {area}.");
            }
            WriteUiKitPreviewFrame("management-" + name + ".png");
        }
    }
}
#endif
