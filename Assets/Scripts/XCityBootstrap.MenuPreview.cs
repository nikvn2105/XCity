#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // Walks the main menu, save slots, their dialogs, the world map and the bankruptcy notice through their buttons,
    // checking the layout of each screen before saving it.
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureMenuPreview()
        {
            Application.runInBackground = true;
            QuitOnPreviewException();
            _simSpeed = 0f;
            yield return null;
            // A notched phone or a tablet's home bar, which the desktop player does not report.
            bool phone = Screen.width > 1.6f * Screen.height;
            _ui.TopSafe.style.left = _ui.TopSafe.style.right = phone ? 47f : 0f;
            _ui.TopSafe.style.bottom = phone ? 21f : 20f;
            Directory.CreateDirectory(SlotDirectory);
            if (!WriteV2(StoreV2(1), _worldV2.City, "Bến Thành")) throw new InvalidOperationException("Fixture save failed.");
            _menuBackgroundSlot = 1;

            ShowMainMenu();
            yield return MenuShot("menu-home");
            if (_continueButton.style.display.value != DisplayStyle.Flex || _recentCityName.text != "Bến Thành")
                throw new InvalidOperationException("The home screen did not offer the saved city.");
            PreviewClick(_menuHome, UiText.Settings);
            yield return null;
            if (!SettingsOpen || _mainMenu.style.visibility.value != Visibility.Hidden)
                throw new InvalidOperationException("The menu stayed over the settings panel.");
            ToggleSettings();
            yield return null;
            if (_mainMenu.style.visibility.value != Visibility.Visible)
                throw new InvalidOperationException("The menu did not come back after settings.");

            PreviewClick(_menuHome, UiText.MenuLoadCity);
            yield return MenuShot("menu-load");
            PreviewClick(_slotCards[0].Rename);
            yield return MenuShot("menu-rename");
            _menuCityName.value = "Long Phát";
            PreviewClick(_menuDialogPanel, UiText.SaveCityName);
            if (_menuDialog != null || _slotCards[0].Name.text != "Long Phát")
                throw new InvalidOperationException("Renaming the city failed.");
            PreviewClick(_slotCards[0].Delete);
            yield return MenuShot("menu-delete");
            PreviewClick(_menuDialogPanel, UiText.Cancel);
            if (_menuDialog != null || !HasCitySlot(1)) throw new InvalidOperationException("Cancel did not keep the city.");

            PreviewClick(_slotScreen, UiText.Back);
            PreviewClick(_menuHome, UiText.NewCity);
            yield return MenuShot("menu-new");
            if (!_creatingCity || _slotCards[1].Choose.text != UiText.CreateCity || _slotCards[0].Choose.text != UiText.OverwriteCity)
                throw new InvalidOperationException("The new city screen did not offer the right slot actions.");
            PreviewClick(_slotCards[1].Choose);
            PreviewClick(_mapStyleButtons[1]);
            if (_newMapStyle != MapStyle.CoastalBay || _renderedPreviewMap?.Style != MapStyle.CoastalBay ||
                _mapPreview.style.backgroundImage.value.texture == null)
                throw new InvalidOperationException("The map preview did not follow the chosen style.");
            var preview = _mapPreview.style.backgroundImage.value.texture;
            if (preview.width != PreviewSize || preview.height != PreviewSize ||
                !_mapStatsText.text.StartsWith(UiText.MapDimensions(MapGenerator.Size * CellSize),
                    StringComparison.Ordinal))
                throw new InvalidOperationException("The map picker did not show the full map dimensions.");
            int seed = _newMapSeed;
            PreviewClick(_mapRandomButton);
            var budgetLabel = _menuDialogPanel.Q<Label>(className: "x-new-city__budget-label");
            if (budgetLabel.text != UiText.StartingBudgetAmount(80_000))
                throw new InvalidOperationException("A new city did not default to the normal budget.");
            PreviewClick(_menuDialogPanel, UiText.StartingBudgetEasy);
            if (budgetLabel.text != UiText.StartingBudgetAmount(120_000))
                throw new InvalidOperationException("The budget preview did not follow the easy difficulty.");
            PreviewClick(_menuDialogPanel, UiText.StartingBudgetHard);
            PreviewClick(_menuDialogPanel, UiText.SandboxOff);
            if (_newMapSeed == seed || _renderedPreviewMap?.Seed != _newMapSeed || !_newSandbox ||
                budgetLabel.text != UiText.StartingBudgetUnlimited ||
                _menuDialogPanel.Q<Button>(className: "x-new-city__budget-normal").enabledInHierarchy)
                throw new InvalidOperationException("The seed or sandbox choice did not change.");
            PreviewClick(_menuDialogPanel, UiText.SandboxOn);
            if (budgetLabel.text != UiText.StartingBudgetAmount(40_000))
                throw new InvalidOperationException("Leaving sandbox lost the selected budget.");
            yield return MenuShot("menu-new-city");
            PreviewClick(_menuDialogPanel, UiText.CreateCity);
            if (_activeSaveSlot != 2 || _worldV2.City.Economy.Money != 40_000)
                throw new InvalidOperationException("New city creation did not use the selected budget.");

            ShowMainMenu();
            PreviewClick(_menuHome, UiText.SampleCity);
            if (MainMenuOpen || _activeSaveSlot != V2.CitySnapshotStoreV2.SlotCount)
                throw new InvalidOperationException("The sample city did not open.");

            OpenWorldMap();
            yield return MenuShot("world-map");
            Rect map = _worldMapImage.contentRect;
            if (Mathf.Abs(map.width - map.height) > 1f) throw new InvalidOperationException("The world map is not square.");
            GoToWorldMapPoint(new Vector2(map.xMin + .85f * map.width, map.yMin + .20f * map.height));
            float span = WorldMapSpan;
            if (WorldMapOpen || Mathf.Abs(_camTarget.x - .85f * span) > 2f || Mathf.Abs(_camTarget.z - .80f * span) > 2f)
                throw new InvalidOperationException("Tapping the world map did not move the camera there.");

            ShowBankruptcyV2();
            yield return MenuShot("bankruptcy");
            PreviewClick(_bankruptcyV2, UiText.NewCity);
            if (_bankruptcyV2 != null || !MainMenuOpen || !_creatingCity || _slotScreen.style.display.value != DisplayStyle.Flex)
                throw new InvalidOperationException("Bankruptcy did not lead to a new city.");

            Debug.Log($"XCITY_MENUS {Screen.width}x{Screen.height} home=pass slots=pass dialogs=pass map=pass bankruptcy=pass");
            Application.Quit();
        }

        // A failed check stops the player at once instead of leaving it running until the job times out.
        private static void QuitOnPreviewException() => Application.logMessageReceived += (_, _, type) =>
        {
            if (type == LogType.Exception) Application.Quit(1);
        };

        private IEnumerator MenuShot(string name)
        {
            var buttons = _ui.Top.Query<Button>().ToList();
            yield return new WaitForSecondsRealtime(.35f);
            float deadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < deadline && Transitioning())
                yield return null;
            yield return new WaitForEndOfFrame();
            Expect(!Transitioning(), $"{name}: the menu did not finish opening.");
            CheckMenuLayout(_ui.Top, _ui.TopSafe.worldBound);
            WriteUiKitPreviewFrame(name + ".png");

            bool Transitioning() => IsOpening(_menuDialog) || IsOpening(_bankruptcyV2) || buttons.Exists(HasButtonScale);

            static bool IsOpening(VisualElement scrim) => scrim != null &&
                (scrim.ClassListContains("x-scrim--hidden") || scrim.resolvedStyle.opacity < .999f);
        }

        // Shown parts stay inside the safe area, laid-out siblings never overlap, text fits and buttons are touch size.
        private static void CheckMenuLayout(VisualElement element, Rect safe)
        {
            if (element.resolvedStyle.display == DisplayStyle.None || element.resolvedStyle.visibility == Visibility.Hidden ||
                element.resolvedStyle.opacity < .01f) return;
            Rect box = element.worldBound;
            string name = element is TextElement text && text.text.Length > 0 ? text.text : string.Join(".", element.GetClasses());
            if (element is TextElement or TextField)
            {
                if (box.xMin < safe.xMin - .5f || box.yMin < safe.yMin - .5f || box.xMax > safe.xMax + .5f || box.yMax > safe.yMax + .5f)
                    throw new InvalidOperationException($"'{name}' leaves the safe area: {box} outside {safe}.");
            }
            // Layout size: a button just pressed is still scaled down by its :active style.
            if (element is Button && (element.layout.width < 43.5f || element.layout.height < 43.5f))
                throw new InvalidOperationException($"'{name}' is smaller than a touch target: {element.layout.size}.");
            if (element is TextElement label && label.text.Length > 0 && !label.ClassListContains("x-menu-card__name"))
            {
                Rect content = label.contentRect;
                bool wraps = label.resolvedStyle.whiteSpace == WhiteSpace.Normal;
                Vector2 need = label.MeasureTextSize(label.text, wraps ? content.width : 0f,
                    wraps ? VisualElement.MeasureMode.Exactly : VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                if (need.x > content.width + 1f || need.y > content.height + 1f)
                    throw new InvalidOperationException($"'{name}' does not fit: needs {need}, has {content.size}.");
            }

            VisualElement previous = null;
            foreach (VisualElement child in element.Children())
            {
                CheckMenuLayout(child, safe);
                if (child.resolvedStyle.position == Position.Absolute || child.resolvedStyle.display == DisplayStyle.None) continue;
                if (previous != null)
                {
                    Rect a = previous.worldBound, b = child.worldBound;
                    float overlap = Mathf.Max(0f, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin)) *
                        Mathf.Max(0f, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));
                    if (overlap > 1f) throw new InvalidOperationException($"'{name}' has overlapping children: {a} and {b}.");
                }
                previous = child;
            }
        }

        private static void PreviewClick(VisualElement root, string caption)
        {
            foreach (Button button in root.Query<Button>().ToList())
                if (PreviewShown(button) && (button.text == caption || button.Q<Label>(className: "x-menu-icon-button__text")?.text == caption))
                {
                    PreviewClick(button);
                    return;
                }
            throw new InvalidOperationException($"Missing button: {caption}");
        }

        private static void PreviewClick(Button button)
        {
            if (!button.enabledInHierarchy || !PreviewShown(button))
                throw new InvalidOperationException($"Button '{button.text}' cannot be pressed.");
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private static bool PreviewShown(VisualElement element)
        {
            for (; element != null; element = element.parent)
                if (element.style.display.value == DisplayStyle.None) return false;
            return true;
        }
    }
}
#endif
