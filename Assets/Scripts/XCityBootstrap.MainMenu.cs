using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const string LastSaveSlotKey = "xcity.last-save-slot";
        private const int CityNameLimit = 36;
        private bool _creatingNewCity;

        private sealed class SaveSession
        {
            public CitySave Save;
            public CitySimulation City;
            public int Slot;
            public string Name;
        }

        private static SaveSession _nextSaveSession;

        private int _activeSaveSlot;
        private string _activeCityName;
        private bool _saveMigrationFailed;
        private int _menuBackgroundSlot;
        private string _menuBackgroundName;
        private GameObject _menuLogo;
        private GameObject _mainMenu;
        private RectTransform _menuHiddenHud;
        private readonly List<(Transform Item, int Index)> _menuHudOrder = new List<(Transform, int)>();
        private CanvasGroup _menuControls;
        private GameObject _menuActions;
        private GameObject _slotScreen;
        private GameObject _menuDialog;
        private RectTransform _menuDialogPanel;
        private InputField _menuCityName;
        private float _menuKeyboardLift;
        private Text _menuTitle;
        private Text _menuNotice;
        private Button _continueButton;
        private Button _newCityButton;
        private bool _creatingCity;
        private readonly SlotCard[] _slotCards = new SlotCard[CitySave.SlotCount];

        private sealed class SlotCard
        {
            public Text Name;
            public Text Summary;
            public Button Choose;
            public Text ChooseLabel;
            public Button Delete;
            public Button Rename;
        }

        private bool MainMenuOpen => _mainMenu != null && _mainMenu.activeSelf;

        private CitySimulation OpenStartupCity()
        {
#if XCITY_CAPTURE_PREVIEW
            // The screenshot city funds every fixture and several simulation ticks.
            if (_previewOutput != null)
            {
                if (DemoCityPreview)
                {
                    if (TryReadSampleCity(out var sample)) return sample;
                    throw new InvalidOperationException("The bundled sample city could not be restored.");
                }
                if (!StarterHighwayPreview) return XCityPreviewCity.Create(startingMoney: 900000);
                WorldTerrain.Use(new MapSpec(MapStyle.Continent, 9));
                var preview = new CitySimulation();
                if (!preview.TryGenerateStarterHighway()) throw new InvalidOperationException("Starter highway preview could not generate its route.");
                return PrepareOutsidePreview(preview);
            }
#endif
            SaveSession session = _nextSaveSession;
            _nextSaveSession = null;
            if (session != null)
            {
                _save = session.Save;
                _activeSaveSlot = session.Slot;
                _activeCityName = session.Name;
                return session.City;
            }

            _save = new CitySave(Application.persistentDataPath, JsonUtility.ToJson, JsonUtility.FromJson,
                tick => (int)GameClock.DayAt(tick),
                message => Debug.LogWarning(message), deferTraffic: true);
            _saveMigrationFailed = !_save.MigrateLegacy(UiText.DefaultCityName(1));
            // The menu shows the last played city behind it, read-only (no slot is active, nothing saves).
            int slot = FindContinueSlot();
            if (slot != 0 && _save.TryLoad(slot, out var city, out var summary))
            {
                _menuBackgroundSlot = slot;
                _menuBackgroundName = SavedSlotName(slot, summary);
                return city;
            }
            return XCityPreviewCity.Create();
        }

        private void ShowMainMenu(bool intro = false)
        {
            if (_followKind == FollowKind.Vehicle) ClearFollow();
            ClearCustomParkSelection();
            ClearSidewalkSelection();
            if (_mainMenu == null) BuildMainMenu();
            FrameMenuCamera();
            CloseMenuDialog();
            HideHudForMenu();
            _mainMenu.transform.SetAsLastSibling();
            _mainMenu.SetActive(true);
            _menuControls.interactable = true;
            ShowMenuHome();
            if (_saveMigrationFailed) _menuNotice.text = UiText.MigrationFailed;
            if (intro) PlayIntro();
        }

        private void HideHudForMenu()
        {
            if (_menuHudOrder.Count != 0) return;
            _menuHiddenHud ??= BuildRect(_safeAreaRoot, "HudBehindMenu", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero);
            _menuHiddenHud.gameObject.SetActive(false);
            for (int i = 0; i < _safeAreaRoot.childCount; i++)
            {
                Transform child = _safeAreaRoot.GetChild(i);
                if (child == _mainMenu.transform || child == _menuHiddenHud || child == _toastRoot ||
                    child.gameObject == _settingsPanel) continue;
                _menuHudOrder.Add((child, i));
            }
            foreach (var item in _menuHudOrder) item.Item.SetParent(_menuHiddenHud, false);
        }

        private void HideMainMenu()
        {
            _mainMenu.SetActive(false);
            foreach (var item in _menuHudOrder)
            {
                if (item.Item == null) continue;
                item.Item.SetParent(_safeAreaRoot, false);
                item.Item.SetSiblingIndex(item.Index);
            }
            _menuHudOrder.Clear();
        }

        private bool ReturnToMainMenu()
        {
            if (!SaveCity(force: true))
            {
                if (SettingsOpen)
                {
                    _settingsPanel.SetActive(false);
                    ShowToast(UiText.SaveFailed, UiTheme.Danger, UiIcon.Warning);
                }
                return false;
            }

            CancelGesture();
            StopCameraInertia();
            CloseBuildPicker();
            if (_settingsPanel != null) _settingsPanel.SetActive(false);
            ShowMainMenu();
            return true;
        }

        private void OpenNewCityFromBankruptcy()
        {
            if (ReturnToMainMenu()) ShowSlots(creating: true);
        }

        private void BuildMainMenu()
        {
            // Light scrim only: the circling city behind the menu stays visible.
            _mainMenu = CreatePanel(_safeAreaRoot, "MainMenu", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, UiTheme.MenuScrim);
            _menuControls = _mainMenu.AddComponent<CanvasGroup>();
            GameObject window = CreatePanel(_mainMenu.transform, "MenuWindow",
                new Vector2(0.08f, 0.10f), new Vector2(0.92f, 0.90f),
                Vector2.zero, Vector2.zero, UiTheme.HudPanel);
            UiTheme.Float(window.GetComponent<Image>(), UiTheme.HudPanelRadius);
            _menuWindow = (RectTransform)window.transform;
            _menuWindowGroup = window.AddComponent<CanvasGroup>();
            AddMenuColumn(window.transform, 24, UiTheme.SpaceMedium);
            _menuLogo = CreateTitleArtwork(window.transform, 64f, 52f, 32);
            _menuTitle = AddMenuLabel(window.transform, UiText.GameTitle, UiTheme.TitleSize, 34f, UiTheme.Text);
            _menuNotice = AddMenuLabel(window.transform, "", UiTheme.SmallSize, 28f, UiTheme.Warning);

            _menuActions = AddMenuGroup(window.transform, "MainActions", horizontal: false);
            var actions = AddMenuColumn(_menuActions.transform, 0, UiTheme.SpaceMedium);
            actions.childAlignment = TextAnchor.UpperLeft;
            Flexible(_menuActions);
            _continueButton = AddMenuButton(_menuActions.transform, UiText.ContinueCity, UiIcon.Play,
                ContinueSavedCity, UiTheme.HudAccent);
            _newCityButton = AddMenuButton(_menuActions.transform, UiText.NewCity, UiIcon.Construction,
                () => ShowSlots(true), UiTheme.Button);
            AddMenuButton(_menuActions.transform, UiText.LoadCity, UiIcon.Home, () => ShowSlots(false), UiTheme.Button);
            Flexible(AddMenuGroup(_menuActions.transform, "NavigationSpace", horizontal: false));
            var shortcuts = AddMenuActionRow(_menuActions.transform, "Shortcuts");
            AddMenuButton(shortcuts.transform, UiText.SampleCity, UiIcon.Map, OpenSampleCity, UiTheme.HudInset);
            AddMenuButton(shortcuts.transform, UiText.Settings, UiIcon.Settings, ToggleSettings, UiTheme.HudInset);

            _slotScreen = AddMenuGroup(window.transform, "Slots", horizontal: false);
            AddMenuColumn(_slotScreen.transform, 0, 10);
            Flexible(_slotScreen);
            GameObject cards = AddMenuGroup(_slotScreen.transform, "SlotCards", horizontal: true);
            Flexible(cards);
            for (int slot = 1; slot <= CitySave.SlotCount; slot++)
                BuildSlotCard(cards.transform, slot);
            // The home column can be too short on a landscape phone, so the sample city is also offered here.
            GameObject bottom = AddMenuActionRow(_slotScreen.transform, "SlotBottom");
            AddMenuButton(bottom.transform, UiText.Back, UiIcon.Close, ShowMenuHome, UiTheme.Button);
            AddMenuButton(bottom.transform, UiText.SampleCity, UiIcon.Map, OpenSampleCity, UiTheme.Button);
        }

        private void BuildSlotCard(Transform row, int slot)
        {
            GameObject panel = AddMenuGroup(row, "SlotCard", horizontal: false);
            var width = panel.AddComponent<LayoutElement>();
            width.minWidth = width.preferredWidth = 0f;
            width.flexibleWidth = 1f;
            Image background = panel.AddComponent<Image>();
            background.color = UiTheme.Inset;
            UiTheme.Round(background, UiTheme.PanelRadius);
            AddMenuColumn(panel.transform, UiTheme.SpaceMedium, UiTheme.SpaceSmall);
            Text name = AddMenuLabel(panel.transform, UiText.DefaultCityName(slot), UiTheme.BodySize, 36f, UiTheme.Text);
            name.fontStyle = FontStyle.Bold;
            AddMenuLabel(panel.transform, UiText.SlotLabel(slot), UiTheme.SmallSize, 24f, UiTheme.TextMuted);
            Text summary = AddMenuLabel(panel.transform, "", UiTheme.SmallSize, 84f, UiTheme.TextSoft);
            summary.alignment = TextAnchor.UpperCenter;
            Flexible(summary.gameObject);
            GameObject buttons = AddMenuActionRow(panel.transform, "SlotActions");
            Button rename = AddMenuButton(buttons.transform, UiText.RenameCity, null,
                () => OpenRenameSlot(slot), UiTheme.Button);
            Button delete = AddMenuButton(buttons.transform, UiText.DeleteCity, UiIcon.Delete,
                () => ConfirmDeleteSlot(slot), UiTheme.Danger);
            Button choose = CreateUiPrimaryButton(panel.transform, UiText.LoadCity, () => ChooseSaveSlot(slot));
            _slotCards[slot - 1] = new SlotCard
            {
                Name = name,
                Summary = summary,
                Choose = choose,
                ChooseLabel = UiButtonCaption(choose),
                Delete = delete,
                Rename = rename
            };
        }

        private void ShowMenuHome()
        {
            // Home is a narrow column on the left so the city shows; the slot screen uses the wide window.
            FitMenuWindow(home: true);
            _menuLogo.SetActive(true);
            _menuTitle.gameObject.SetActive(false);
            _menuTitle.text = UiText.GameTitle;
            _menuNotice.text = "";
            bool canContinue = FindContinueSlot() != 0;
            _continueButton.gameObject.SetActive(canContinue);
            StyleUiButton(_newCityButton, canContinue ? UiTheme.Button : UiTheme.HudAccent);
            _menuActions.SetActive(true);
            _slotScreen.SetActive(false);
        }

        private void ShowSlots(bool creating)
        {
            _creatingCity = creating;
            FitMenuWindow(home: false);
            _menuLogo.SetActive(false);
            _menuTitle.gameObject.SetActive(true);
            _menuTitle.text = creating ? UiText.NewCity : UiText.LoadCity;
            _menuNotice.text = "";
            _menuActions.SetActive(false);
            _slotScreen.SetActive(true);
            RefreshSlotCards();
        }

        private void FitMenuWindow(bool home)
        {
            float available = _lastSafeArea.height * HudReferenceWidth / Mathf.Max(1f, Screen.width);
            float fraction = Mathf.Min(.86f, (home ? 348f : 466f) / Mathf.Max(1f, available));
            float margin = (1f - fraction) * .5f;
            _menuWindow.anchorMin = new Vector2(home ? .045f : .09f, margin);
            _menuWindow.anchorMax = new Vector2(home ? .34f : .91f, 1f - margin);
        }

        private void RefreshSlotCards()
        {
            for (int slot = 1; slot <= CitySave.SlotCount; slot++)
            {
                SlotCard card = _slotCards[slot - 1];
                CitySaveSummary summary = _save.ReadSummary(slot);
                bool occupied = _save.HasSave(slot);
                card.Name.text = SavedSlotName(slot, summary);
                card.Summary.text = summary == null || summary.savedUtcTicks <= 0 ||
                    summary.savedUtcTicks > DateTime.MaxValue.Ticks
                    ? occupied ? UiText.SummaryUnavailable : UiText.EmptySlot
                    : UiText.CitySummary(summary.population, summary.money, summary.day,
                        new DateTime(summary.savedUtcTicks, DateTimeKind.Utc).ToLocalTime());
                card.Delete.transform.parent.gameObject.SetActive(occupied && !_creatingCity);
                card.Choose.interactable = _creatingCity || occupied;
                StyleUiButton(card.Choose, _creatingCity && occupied ? UiTheme.Danger : UiTheme.Selected);
                card.ChooseLabel.text = !_creatingCity ? UiText.LoadCity : occupied ? UiText.OverwriteCity : UiText.CreateCity;
            }
        }

        private int FindContinueSlot()
        {
            int lastSlot = PlayerPrefs.GetInt(LastSaveSlotKey, 0);
            if (lastSlot >= 1 && lastSlot <= CitySave.SlotCount && _save.HasSave(lastSlot)) return lastSlot;
            int newestSlot = 0;
            long newestTime = -1;
            for (int slot = 1; slot <= CitySave.SlotCount; slot++)
            {
                CitySaveSummary summary = _save.ReadSummary(slot);
                if (summary != null && summary.savedUtcTicks > newestTime)
                {
                    newestSlot = slot;
                    newestTime = summary.savedUtcTicks;
                }
            }
            return newestSlot;
        }

        private static string SavedSlotName(int slot, CitySaveSummary summary) =>
            string.IsNullOrWhiteSpace(summary?.name) ? UiText.DefaultCityName(slot) : summary.name;

        private void ContinueSavedCity()
        {
            int slot = FindContinueSlot();
            if (slot != 0) LoadSavedCity(slot);
        }

        private void ChooseSaveSlot(int slot)
        {
            if (!_creatingCity)
            {
                LoadSavedCity(slot);
                return;
            }

            bool occupied = _save.HasSave(slot);
            string title = occupied
                ? UiText.ConfirmOverwriteCity(SavedSlotName(slot, _save.ReadSummary(slot))) : UiText.CityName;
            Transform dialog = OpenMenuDialog(title, large: true);
            InputField name = _menuCityName = AddCityNameField(dialog, slot);
            AddMapPicker(dialog);
            AddDialogActions(dialog, occupied ? UiText.OverwriteCity : UiText.CreateCity,
                occupied ? UiTheme.Danger : UiTheme.Active, () => StartNewCity(slot, name.text));
            // Sits between Cancel and Create: the map picker fills the dialog, so its own row got squeezed out.
            _newSandbox = false;
            Button sandbox = null;
            sandbox = AddMenuButton(dialog.Find("DialogActions"), UiText.SandboxOff, UiIcon.Settings, () =>
            {
                _newSandbox = !_newSandbox;
                StyleUiButton(sandbox, _newSandbox ? UiTheme.Selected : UiTheme.Button);
                UiButtonCaption(sandbox).text = _newSandbox ? UiText.SandboxOn : UiText.SandboxOff;
            }, UiTheme.Button);
            sandbox.transform.SetSiblingIndex(1);
        }

        private bool _newSandbox;

        private void OpenRenameSlot(int slot)
        {
            Transform dialog = OpenMenuDialog(UiText.RenameCity);
            InputField field = _menuCityName = AddCityNameField(dialog, slot);
            string previous = SavedSlotName(slot, _save.ReadSummary(slot));
            field.text = previous;
            AddDialogActions(dialog, UiText.SaveCityName, UiTheme.Selected, () =>
            {
                string name = field.text.Trim();
                if (name.Length == 0) name = previous;
                CloseMenuDialog();
                if (name == previous) return;
                bool success;
                try
                {
                    success = _save.TryRenameSlot(slot, name);
                }
                finally
                {
                    _city.ActivateTerrain();
                }
                if (!success) _menuNotice.text = UiText.RenameCityFailed;
                else
                {
                    if (_activeSaveSlot == slot) _activeCityName = name;
                    if (_menuBackgroundSlot == slot) _menuBackgroundName = name;
                    _menuNotice.text = "";
                }
                RefreshSlotCards();
            });
        }

        // A ready-made 10,000-person sandbox city (Resources/XCityDemoCity.json) for quick testing.
        // It goes into the last save slot, asking first if that slot already holds a city.
        private void OpenSampleCity()
        {
            int slot = CitySave.SlotCount;
            if (!_save.HasSave(slot))
            {
                LoadSampleCity(slot);
                return;
            }
            Transform dialog = OpenMenuDialog(UiText.ConfirmOverwriteCity(SavedSlotName(slot, _save.ReadSummary(slot))));
            AddDialogActions(dialog, UiText.OverwriteCity, UiTheme.Danger, () => LoadSampleCity(slot));
        }

        private void LoadSampleCity(int slot)
        {
            if (_creatingNewCity) return;
            CloseMenuDialog();
            if (!TryReadSampleCity(out var city) || !_save.Write(slot, UiText.SampleCity, city))
            {
                _menuNotice.text = UiText.LoadFailed;
                return;
            }
            EnterSavedCity(slot, UiText.SampleCity, city);
        }

        private static bool TryReadSampleCity(out CitySimulation city)
        {
            var asset = Resources.Load<TextAsset>("XCityDemoCity");
            CitySnapshot snapshot = asset != null ? JsonUtility.FromJson<CitySnapshot>(asset.text) : null;
            return CitySimulation.TryRestore(snapshot, out city);
        }

        private void ConfirmDeleteSlot(int slot)
        {
            Transform dialog = OpenMenuDialog(UiText.ConfirmDeleteCity(SavedSlotName(slot, _save.ReadSummary(slot))));
            AddDialogActions(dialog, UiText.DeleteCity, UiTheme.Danger, () =>
            {
                CloseMenuDialog();
                if (!_save.DeleteConfirmedSlot(slot))
                {
                    _menuNotice.text = UiText.DeleteFailed;
                }
                else
                {
                    if (_activeSaveSlot == slot)
                    {
                        _activeSaveSlot = 0;
                        _cityDirty = false;
                    }
                    if (_menuBackgroundSlot == slot) _menuBackgroundSlot = 0;
                    if (PlayerPrefs.GetInt(LastSaveSlotKey, 0) == slot)
                    {
                        PlayerPrefs.DeleteKey(LastSaveSlotKey);
                        PlayerPrefs.Save();
                    }
                }
                RefreshSlotCards();
            });
        }

        private void LoadSavedCity(int slot)
        {
            if (_creatingNewCity) return;
            // The city behind the menu is already this slot: start playing it without reloading.
            if (_activeSaveSlot == 0 && slot == _menuBackgroundSlot)
            {
                _activeSaveSlot = slot;
                _activeCityName = _menuBackgroundName;
                PlayerPrefs.SetInt(LastSaveSlotKey, slot);
                PlayerPrefs.Save();
            }
            if (_activeSaveSlot == slot)
            {
                _nextAutosave = Time.unscaledTime + 15f;
                HideMainMenu();
                return;
            }
            if (!_save.TryLoad(slot, out var city, out var summary))
            {
                _menuNotice.text = UiText.LoadFailed;
                return;
            }
            EnterSavedCity(slot, SavedSlotName(slot, summary), city);
        }

        private void StartNewCity(int slot, string inputName)
        {
            if (_creatingNewCity) return;
            CloseMenuDialog();
            _creatingNewCity = true;
            string name = string.IsNullOrWhiteSpace(inputName) ? UiText.DefaultCityName(slot) : inputName.Trim();
            // Preserve a valid previous primary as the backup when overwriting a slot.
            if (_save.HasSave(slot)) _save.TryLoad(slot, out _, out _);
            // The new city lives on the chosen map; the scene reload that follows builds that terrain.
            WorldTerrain.Use(NewMapSpec);
            var city = new CitySimulation { Sandbox = _newSandbox };
            var start = WorldTerrain.Start;
            var flat = new bool[GridSize * GridSize];
            for (int x = 0; x < GridSize; x++) StarterHighwayPlanner.CaptureFlatLand(flat, x);
            _city.ActivateTerrain();
            _menuNotice.text = UiText.PlanningStarterHighway;
            StartCoroutine(CompleteNewCity(slot, name, city, start, flat));
        }

        private IEnumerator CompleteNewCity(int slot, string name, CitySimulation city, (int X, int Z) start, bool[] flat)
        {
            Task<RoadSegment[]> planning = Task.Run(() => StarterHighwayPlanner.Select(flat, start, city.Map.Seed));
            while (!planning.IsCompleted) yield return null;
            _creatingNewCity = false;
            if (!planning.IsCompletedSuccessfully)
            {
                _menuNotice.text = UiText.StarterHighwayFailed;
                yield break;
            }

            city.ActivateTerrain();
            if (!city.TryInstallStarterHighway(planning.Result))
            {
                _city.ActivateTerrain();
                _menuNotice.text = UiText.StarterHighwayFailed;
                yield break;
            }
            if (!_save.Write(slot, name, city))
            {
                _city.ActivateTerrain();
                _menuNotice.text = UiText.CreateFailed;
                yield break;
            }
            EnterSavedCity(slot, name, city);
        }

        private void EnterSavedCity(int slot, string name, CitySimulation city)
        {
            PlayerPrefs.SetInt(LastSaveSlotKey, slot);
            PlayerPrefs.Save();
            _nextSaveSession = new SaveSession { Save = _save, City = city, Slot = slot, Name = name };
            _activeSaveSlot = 0;
            _cityDirty = false;
            SceneManager.sceneLoaded += RestartAfterLoad;
            gameObject.SetActive(false);
            Destroy(gameObject);
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        private Transform OpenMenuDialog(string title, bool large = false)
        {
            CloseMenuDialog();
            _menuDialog = CreateUiModal(_mainMenu.transform,
                large ? new Vector2(0.14f, 0.08f) : new Vector2(0.22f, 0.25f),
                large ? new Vector2(0.86f, 0.92f) : new Vector2(0.78f, 0.75f),
                out Transform panel);
            _menuDialogPanel = (RectTransform)panel;
            AddMenuColumn(panel, UiTheme.SpaceLarge, UiTheme.SpaceMedium);
            AddMenuLabel(panel, title, UiTheme.TitleSize, 60f, UiTheme.Text).fontStyle = FontStyle.Bold;
            return panel;
        }

        private void CloseMenuDialog()
        {
            if (_menuDialog == null) return;
            _menuDialog.SetActive(false);
            Destroy(_menuDialog);
            _menuDialog = null;
            _menuDialogPanel = null;
            _menuCityName = null;
            _menuKeyboardLift = 0f;
        }

        private void AddDialogActions(Transform dialog, string confirm, Color color, Action action)
        {
            Flexible(AddMenuGroup(dialog, "DialogSpace", horizontal: false));
            GameObject buttons = AddMenuActionRow(dialog, "DialogActions");
            CreateUiSecondaryButton(buttons.transform, UiText.Cancel, CloseMenuDialog);
            StyleUiButton(CreateUiPrimaryButton(buttons.transform, confirm, () => action()), color);
        }

        private void UpdateCityNameKeyboardLayout()
        {
            if (_menuCityName == null) return;
            LayoutCityNameForKeyboard(_menuCityName.isFocused ? TouchScreenKeyboard.area : Rect.zero);
        }

        private void LayoutCityNameForKeyboard(Rect keyboard)
        {
            float lift = 0f;
            if (keyboard.height > 0f && _lastSafeArea.height > 0f)
            {
                Rect safe = _safeAreaRoot.rect;
                var field = (RectTransform)_menuCityName.transform;
                float scale = safe.height / _lastSafeArea.height;
                float keyboardTop = safe.yMin + (keyboard.yMax - _lastSafeArea.yMin) * scale;
                float bottom = _safeAreaRoot.InverseTransformPoint(field.TransformPoint(field.rect.min)).y - _menuKeyboardLift;
                float top = bottom + field.rect.height;
                lift = Mathf.Clamp(keyboardTop + UiTheme.SpaceSmall - bottom, 0f, Mathf.Max(0f, safe.yMax - top));
            }
            if (Mathf.Abs(lift - _menuKeyboardLift) < .5f) return;
            _menuDialogPanel.anchoredPosition += new Vector2(0f, lift - _menuKeyboardLift);
            _menuKeyboardLift = lift;
        }

        private static InputField AddCityNameField(Transform parent, int slot)
        {
            var go = new GameObject("CityName", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var layout = go.AddComponent<LayoutElement>();
            layout.minHeight = layout.minWidth = UiTheme.MinTouch;
            var image = go.AddComponent<Image>();
            image.color = UiTheme.Inset;
            UiTheme.Round(image);
            Text label = AddMenuLabel(go.transform, "", UiTheme.BodySize, UiTheme.MinTouch, UiTheme.Text);
            RectTransform rect = label.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(12f, 0);
            rect.offsetMax = new Vector2(-12f, 0);
            label.alignment = TextAnchor.MiddleLeft;
            var input = go.AddComponent<InputField>();
            input.targetGraphic = image;
            input.textComponent = label;
            input.characterLimit = CityNameLimit;
            input.lineType = InputField.LineType.SingleLine;
            input.text = UiText.RandomCityName();
            return input;
        }

        private static Button AddMenuButton(Transform parent, string text, string icon, Action action, Color color)
        {
            Button button = CreateUiIconButton(parent, icon, text, () => action());
            StyleUiButton(button, color);
            return button;
        }

        private static Text AddMenuLabel(Transform parent, string value, int size, float height, Color color)
        {
            var go = new GameObject("MenuText", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.AddComponent<LayoutElement>().minHeight = height;
            var label = go.AddComponent<Text>();
            label.font = UiTheme.Font;
            label.fontSize = size;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = color;
            label.raycastTarget = false;
            label.supportRichText = false;
            label.text = value;
            return label;
        }

        private static GameObject AddMenuGroup(Transform parent, string name, bool horizontal)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            if (horizontal)
            {
                var layout = go.AddComponent<HorizontalLayoutGroup>();
                layout.spacing = 8f;
                layout.childControlHeight = layout.childControlWidth = true;
                layout.childForceExpandHeight = layout.childForceExpandWidth = true;
            }
            return go;
        }

        private static GameObject AddMenuActionRow(Transform parent, string name)
        {
            var row = AddMenuGroup(parent, name, horizontal: true);
            var size = row.AddComponent<LayoutElement>();
            size.minHeight = size.preferredHeight = UiTheme.MinTouch;
            size.flexibleHeight = 0f;
            return row;
        }

        private static VerticalLayoutGroup AddMenuColumn(Transform parent, int padding, int spacing)
        {
            var layout = parent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.spacing = spacing;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return layout;
        }

        private static void Flexible(GameObject go) => go.AddComponent<LayoutElement>().flexibleHeight = 1f;
    }
}
