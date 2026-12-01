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
