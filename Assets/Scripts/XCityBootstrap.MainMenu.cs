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
            public LightingMode Lighting;
        }

        private static SaveSession _nextSaveSession;
        private LightingMode? _loadedCityLighting;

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
        private Text _menuNotice, _homeNotice, _recentCityName, _recentCityFacts, _recentCityAction;
        private Button _recentCityButton;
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
                if (HasTerrainArg("-xcityDiamondRoadEvidence"))
                {
                    WorldTerrain.Use(new MapSpec(MapStyle.CoastalBay, 611068, wideBeaches: true));
                    return new CitySimulation { Sandbox = true };
                }
                if (DemoCityPreview)
                {
                    if (TryReadSampleCity(out var sample)) return sample;
                    throw new InvalidOperationException("The bundled sample city could not be restored.");
                }
                if (!StarterHighwayPreview && !TerrainEvidencePreview) return XCityPreviewCity.Create(startingMoney: 900000);
                bool coastProfiles = TerrainEvidencePreview && HasTerrainArg("-xcityCoastProfiles");
                _newMapStyle = MapStyle.Continent;
                _newMapSeed = 9;
                WorldTerrain.Use(coastProfiles ? NewMapSpec : new MapSpec(MapStyle.Continent, 9));
                var preview = new CitySimulation();
                if (!preview.TryGenerateStarterHighway()) throw new InvalidOperationException("Starter highway preview could not generate its route.");
                if (coastProfiles) return preview;
                if (TerrainEvidencePreview) return PrepareTerrainEvidenceCity(preview);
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
                _loadedCityLighting = session.Lighting;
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
            ClearFollow();
            ClearCustomParkSelection();
            ClearSidewalkSelection();
            if (!MainMenuOpen) BeginMenuLighting();
            if (_mainMenu == null) BuildMainMenu();
            FrameMenuCamera();
            CloseMenuDialog();
            HideHudForMenu();
            _mainMenu.transform.SetAsLastSibling();
            _mainMenu.SetActive(true);
            _menuControls.interactable = true;
            ShowMenuHome();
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
            EndMenuLighting();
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
            _mainMenu = CreatePanel(_safeAreaRoot, "MainMenu", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, UiTheme.MenuScrim);
            _menuControls = _mainMenu.AddComponent<CanvasGroup>();
            _menuWindow = BuildRect(_mainMenu.transform, "MenuWindow", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _menuWindowGroup = _menuWindow.gameObject.AddComponent<CanvasGroup>();

            _menuLogo = CreateTitleArtwork(_mainMenu.transform, 110f, 52f, 32);
            var logo = (RectTransform)_menuLogo.transform;
            logo.anchorMin = new Vector2(.30f, .57f);
            logo.anchorMax = new Vector2(.70f, .87f);
            logo.offsetMin = logo.offsetMax = Vector2.zero;
            _menuLogoGroup = _menuLogo.AddComponent<CanvasGroup>();

            Text version = BuildLabel(_mainMenu.transform, UiText.MenuVersion(
                Resources.Load<TextAsset>("XCityBuild")?.text.Trim() ?? UiText.MenuDevelopmentBuild),
                UiTheme.TinySize, Vector2.zero, Vector2.zero, new Vector2(16f, 4f), new Vector2(240f, 28f),
                TextAnchor.MiddleLeft);
            version.color = UiTheme.TextSoft;
            version.gameObject.AddComponent<Shadow>().effectColor = UiTheme.MenuScrim * 8f;

            _menuActions = AddMenuGroup(_menuWindow, "MainActions", horizontal: true);
            FillMenuGroup((RectTransform)_menuActions.transform);
            var nav = AddMenuGroup(_menuActions.transform, "Navigation", horizontal: false);
            AddMenuColumn(nav.transform, 0, 5);
            SetMenuColumnWidth(nav);
            _continueButton = AddHomeCommand(nav.transform, UiText.MenuContinue, UiIcon.Play, ContinueSavedCity, primary: true);
            _newCityButton = AddHomeCommand(nav.transform, UiText.MenuNewCity, UiIcon.Construction, () => ShowSlots(true));
            AddHomeCommand(nav.transform, UiText.MenuLoadCity, UiIcon.Home, () => ShowSlots(false));
            AddHomeCommand(nav.transform, UiText.MenuSampleCity, UiIcon.Map, OpenSampleCity);
            AddHomeCommand(nav.transform, UiText.MenuSettings, UiIcon.Settings, ToggleSettings);

            var cardsColumn = AddMenuGroup(_menuActions.transform, "CityAndNotifications", horizontal: false);
            AddMenuColumn(cardsColumn.transform, 0, 5);
            SetMenuColumnWidth(cardsColumn);
            Transform recent = AddHomeCard(cardsColumn.transform, UiText.MenuRecentCity, 135f);
            _recentCityName = AddMenuLabel(recent, "", UiTheme.SmallSize, 23f, UiTheme.Text);
            _recentCityName.alignment = TextAnchor.MiddleLeft;
            _recentCityName.fontStyle = FontStyle.Bold;
            _recentCityFacts = AddMenuLabel(recent, "", UiTheme.TinySize, 35f, UiTheme.TextSoft);
            _recentCityFacts.alignment = TextAnchor.UpperLeft;
            _recentCityButton = AddHomeCardAction(recent, UiText.MenuEnterCity, OpenRecentCity);
            _recentCityAction = UiButtonCaption(_recentCityButton);

            Transform notices = AddHomeCard(cardsColumn.transform, UiText.MenuNotifications, 100f);
            _homeNotice = AddMenuLabel(notices, UiText.MenuNoNotifications, UiTheme.TinySize, 20f, UiTheme.TextSoft);
            _homeNotice.alignment = TextAnchor.MiddleLeft;
            _homeNotice.resizeTextForBestFit = true;
            _homeNotice.resizeTextMinSize = 11;
            _homeNotice.resizeTextMaxSize = UiTheme.TinySize;
            AddHomeCardAction(notices, UiText.CrashLogTitle, OpenMenuCrashLog);

            _slotScreen = AddMenuGroup(_menuWindow, "Slots", horizontal: false);
            FillMenuGroup((RectTransform)_slotScreen.transform);
            AddMenuColumn(_slotScreen.transform, 0, UiTheme.SpaceMedium);
            _menuTitle = AddMenuLabel(_slotScreen.transform, UiText.GameTitle, UiTheme.TitleSize, 32f, UiTheme.Text);
            _menuTitle.fontStyle = FontStyle.Bold;
            _menuNotice = AddMenuLabel(_slotScreen.transform, "", UiTheme.SmallSize, 28f, UiTheme.Warning);
            GameObject cards = AddMenuGroup(_slotScreen.transform, "SlotCards", horizontal: true);
            Flexible(cards);
            for (int slot = 1; slot <= CitySave.SlotCount; slot++)
                BuildSlotCard(cards.transform, slot);
            GameObject bottom = AddMenuActionRow(_slotScreen.transform, "SlotBottom");
            AddMenuButton(bottom.transform, UiText.Back, UiIcon.Close, ShowMenuHome, UiTheme.Panel);
            AddMenuButton(bottom.transform, UiText.SampleCity, UiIcon.Map, OpenSampleCity, UiTheme.Panel);
        }

        private static void FillMenuGroup(RectTransform rect) =>
            Place(rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        private static void SetMenuColumnWidth(GameObject column)
        {
            var size = column.AddComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = 0f;
            size.flexibleWidth = 1f;
        }

        private static Button AddHomeCommand(Transform parent, string caption, string icon, Action action, bool primary = false)
        {
            Button button = AddMenuButton(parent, caption, icon, action, UiTheme.Panel);
            UiTheme.Glass(button.image, UiTheme.MenuItemRadius);
            var content = button.transform.Find("IconAndLabel");
            content.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            ((RectTransform)content).offsetMin = new Vector2(UiTheme.SpaceLarge, 0f);
            UiButtonCaption(button).fontStyle = FontStyle.Bold;
            if (primary)
                BuildDecoration(button.transform, "Accent", Vector2.zero, Vector2.up,
                    new Vector2(0f, 5f), new Vector2(3f, -5f), UiTheme.HudAccentText).raycastTarget = false;
            return button;
        }

        private static Transform AddHomeCard(Transform parent, string title, float height)
        {
            var card = AddMenuGroup(parent, "MenuCard", horizontal: false);
            var background = card.AddComponent<Image>();
            background.color = UiTheme.Panel;
            UiTheme.Glass(background, UiTheme.MenuItemRadius);
            AddMenuColumn(card.transform, UiTheme.SpaceSmall, 1);
            var size = card.AddComponent<LayoutElement>();
            size.minHeight = size.preferredHeight = height;
            size.flexibleHeight = 0f;
            Text heading = AddMenuLabel(card.transform, title, UiTheme.TinySize, 18f, UiTheme.HudAccentText);
            heading.alignment = TextAnchor.MiddleLeft;
            heading.fontStyle = FontStyle.Bold;
            var rule = BuildDecoration(card.transform, "Rule", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, UiTheme.Divider);
            rule.raycastTarget = false;
            rule.gameObject.AddComponent<LayoutElement>().minHeight = 1f;
            return card.transform;
        }

        private static Button AddHomeCardAction(Transform card, string text, UnityEngine.Events.UnityAction action)
        {
            var row = AddMenuActionRow(card, "MenuCardAction");
            var spacer = AddMenuGroup(row.transform, "Spacer", horizontal: false);
            spacer.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var button = CreateUiSecondaryButton(row.transform, text, action);
            var size = button.GetComponent<LayoutElement>();
            size.preferredWidth = 160f;
            size.flexibleWidth = 0f;
            return button;
        }

        private void SetMenuNotice(string notice)
        {
            _menuNotice.text = notice;
            _homeNotice.text = notice.Length == 0 ? UiText.MenuNoNotifications : notice;
            _homeNotice.color = notice.Length == 0 ? UiTheme.TextSoft : UiTheme.Warning;
        }

        private void OpenMenuCrashLog()
        {
            if (!SettingsOpen) ToggleSettings();
            SelectSettingsTab(3);
            OpenCrashLog();
        }

        private void OpenRecentCity()
        {
            int slot = _activeSaveSlot != 0 ? _activeSaveSlot : _menuBackgroundSlot;
            if (slot != 0 && HasCitySlot(slot)) LoadSavedCity(slot);
            else ShowSlots(true);
        }

        private void BuildSlotCard(Transform row, int slot)
        {
            GameObject panel = AddMenuGroup(row, "SlotCard", horizontal: false);
            var width = panel.AddComponent<LayoutElement>();
            width.minWidth = width.preferredWidth = 0f;
            width.flexibleWidth = 1f;
            Image background = panel.AddComponent<Image>();
            background.color = UiTheme.Panel;
            UiTheme.Glass(background, UiTheme.MenuItemRadius);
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
            FitMenuWindow(home: true);
            _menuLogo.SetActive(true);
            _menuTitle.gameObject.SetActive(false);
            _menuTitle.text = UiText.GameTitle;
            if (_saveMigrationFailed && _menuNotice.text.Length == 0) SetMenuNotice(UiText.MigrationFailed);
            bool canContinue = FindContinueSlot() != 0;
            _continueButton.gameObject.SetActive(canContinue);
            StyleUiButton(_newCityButton, canContinue ? UiTheme.Panel : UiTheme.Selected);
            int recent = _activeSaveSlot != 0 ? _activeSaveSlot : _menuBackgroundSlot;
            bool hasRecent = recent != 0 && _save.HasSave(recent);
            CitySaveSummary summary = hasRecent ? CitySlotSummary(recent) : null;
            _recentCityName.text = hasRecent ? SavedSlotName(recent, summary) : UiText.MenuNoRecentCity;
            _recentCityFacts.text = summary != null ? UiText.MenuCityFacts(summary.population, summary.money, summary.day)
                : hasRecent ? UiText.SummaryUnavailable : "";
            _recentCityAction.text = hasRecent ? UiText.MenuEnterCity : UiText.NewCity;
            _menuActions.SetActive(true);
            _slotScreen.SetActive(false);
        }

        private void ShowSlots(bool creating)
        {
            _creatingCity = creating;
            FitMenuWindow(home: false);
            _menuLogo.SetActive(false);
            _menuTitle.gameObject.SetActive(true);
            _menuTitle.text = creating ? UiText.MenuNewCity : UiText.MenuLoadCity;
            SetMenuNotice("");
            _menuActions.SetActive(false);
            _slotScreen.SetActive(true);
            RefreshSlotCards();
        }

        private void FitMenuWindow(bool home)
        {
            float available = _lastSafeArea.height * HudReferenceWidth / Mathf.Max(1f, Screen.width);
            float height = Mathf.Min(.86f, (home ? 240f : 466f) / Mathf.Max(1f, available));
            float aspect = Screen.width / (float)Mathf.Max(1, Screen.height);
            float width = home ? Mathf.Lerp(.48f, .57f, Mathf.InverseLerp(1.33f, 2.17f, aspect)) : .82f;
            float left = (1f - width) * .5f;
            float bottom = home ? .085f : (1f - height) * .5f;
            _menuWindow.anchorMin = new Vector2(left, bottom);
            _menuWindow.anchorMax = new Vector2(1f - left, bottom + height);
        }

        private void RefreshSlotCards()
        {
            for (int slot = 1; slot <= CitySave.SlotCount; slot++)
            {
                SlotCard card = _slotCards[slot - 1];
                CitySaveSummary summary = CitySlotSummary(slot);
                bool occupied = HasCitySlot(slot);
                card.Name.text = SavedSlotName(slot, summary);
                card.Summary.text = summary == null || summary.savedUtcTicks <= 0 ||
                    summary.savedUtcTicks > DateTime.MaxValue.Ticks
                    ? occupied ? UiText.SummaryUnavailable : UiText.EmptySlot
                    : UiText.CitySummary(summary.population, summary.money, summary.day,
                        new DateTime(summary.savedUtcTicks, DateTimeKind.Utc).ToLocalTime());
                if (occupied && summary != null) card.Summary.text += summary.FormatVersion == 2 ? " · V2" : " · V1";
                card.Delete.transform.parent.gameObject.SetActive(occupied && !_creatingCity);
                card.Choose.interactable = _creatingCity || occupied;
                StyleUiButton(card.Choose, _creatingCity && occupied ? UiTheme.Danger : UiTheme.Selected);
                card.ChooseLabel.text = !_creatingCity ? UiText.LoadCity : occupied ? UiText.OverwriteCity : UiText.CreateCity;
            }
        }

        private int FindContinueSlot()
        {
            int lastSlot = PlayerPrefs.GetInt(LastSaveSlotKey, 0);
            if (lastSlot >= 1 && lastSlot <= CitySave.SlotCount && HasCitySlot(lastSlot)) return lastSlot;
            int newestSlot = 0;
            long newestTime = -1;
            for (int slot = 1; slot <= CitySave.SlotCount; slot++)
            {
                CitySaveSummary summary = CitySlotSummary(slot);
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

            bool occupied = HasCitySlot(slot);
            string title = occupied
                ? UiText.ConfirmOverwriteCity(SavedSlotName(slot, CitySlotSummary(slot))) : UiText.CityName;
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
            string previous = SavedSlotName(slot, CitySlotSummary(slot));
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
                    var store = StoreV2(slot);
                    if (!store.Exists) success = _save.TryRenameSlot(slot, name);
                    else if (_worldV2 != null && _activeSaveSlot == slot) success = WriteV2(store, _worldV2.City, name);
                    else
                    {
                        var result = store.Load(out var city);
                        success = (result is V2.SnapshotLoadResult.Success or V2.SnapshotLoadResult.RecoveredBackup) &&
                            WriteV2(store, city, name);
                    }
                }
                finally
                {
                    _city.ActivateTerrain();
                }
                if (!success) SetMenuNotice(UiText.RenameCityFailed);
                else
                {
                    if (_activeSaveSlot == slot) _activeCityName = name;
                    if (_menuBackgroundSlot == slot) _menuBackgroundName = name;
                    SetMenuNotice("");
                }
                RefreshSlotCards();
            });
        }

        // Open the bundled V2 sample in the last save slot.
        // It goes into the last save slot, asking first if that slot already holds a city.
        private void OpenSampleCity()
        {
            int slot = CitySave.SlotCount;
            if (!HasCitySlot(slot))
            {
                LoadSampleCity(slot);
                return;
            }
            Transform dialog = OpenMenuDialog(UiText.ConfirmOverwriteCity(SavedSlotName(slot, CitySlotSummary(slot))));
            AddDialogActions(dialog, UiText.OverwriteCity, UiTheme.Danger, () => LoadSampleCity(slot));
        }

        private void LoadSampleCity(int slot)
        {
            if (_creatingNewCity) return;
            CloseMenuDialog();
            var asset = Resources.Load<TextAsset>("XCityDemoCity");
            V2.CitySnapshotV2 snapshot = asset == null ? null : JsonUtility.FromJson<V2.CitySnapshotV2>(asset.text);
            if (V2.CitySnapshotV2.Restore(snapshot, out var city) != V2.SnapshotLoadResult.Success ||
                !TryEnterV2(city, slot, UiText.SampleCity, true))
            {
                SetMenuNotice(UiText.LoadFailed);
                return;
            }
        }

        private static bool TryReadSampleCity(out CitySimulation city)
        {
            var asset = Resources.Load<TextAsset>("XCityDemoCityLegacy");
            CitySnapshot snapshot = asset != null ? JsonUtility.FromJson<CitySnapshot>(asset.text) : null;
            return CitySimulation.TryRestore(snapshot, out city);
        }

        private void ConfirmDeleteSlot(int slot)
        {
            Transform dialog = OpenMenuDialog(UiText.ConfirmDeleteCity(SavedSlotName(slot, CitySlotSummary(slot))));
            AddDialogActions(dialog, UiText.DeleteCity, UiTheme.Danger, () =>
            {
                CloseMenuDialog();
                try { StoreV2(slot).Delete(); }
                catch (System.IO.IOException) { SetMenuNotice(UiText.DeleteFailed); return; }
                catch (UnauthorizedAccessException) { SetMenuNotice(UiText.DeleteFailed); return; }
                if (_save.HasSave(slot) && !_save.DeleteConfirmedSlot(slot))
                {
                    SetMenuNotice(UiText.DeleteFailed);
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
            if (StoreV2(slot).Exists)
            {
                var status = StoreV2(slot).Load(out var restored);
                if (status is V2.SnapshotLoadResult.Success or V2.SnapshotLoadResult.RecoveredBackup)
                {
                    if (!TryEnterV2(restored, slot, SavedSlotName(slot, CitySlotSummary(slot)), false)) SetMenuNotice(UiText.LoadFailed);
                    return;
                }
                SetMenuNotice(status == V2.SnapshotLoadResult.Incompatible ? "Phiên bản lưu này không tương thích với V2." : UiText.LoadFailed);
                return;
            }
            if (HasCitySlot(slot))
            {
                var dialog = OpenMenuDialog("Bản lưu V1 dùng bản đồ dạng ô. Mở bằng chế độ V1?");
                AddDialogActions(dialog, UiText.LoadCity, UiTheme.Selected, () => { CloseMenuDialog(); LoadLegacyCity(slot); });
                return;
            }
            SetMenuNotice(UiText.LoadFailed);
        }

        private void LoadLegacyCity(int slot)
        {
            // The city behind the menu is already this slot: start playing it without reloading.
            if (_worldV2 == null && _activeSaveSlot == 0 && slot == _menuBackgroundSlot)
            {
                _activeSaveSlot = slot;
                _activeCityName = _menuBackgroundName;
                PlayerPrefs.SetInt(LastSaveSlotKey, slot);
                PlayerPrefs.Save();
            }
            if (_worldV2 == null && _activeSaveSlot == slot)
            {
                _nextAutosave = Time.unscaledTime + 15f;
                HideMainMenu();
                return;
            }
            if (!_save.TryLoad(slot, out var city, out var summary))
            {
                SetMenuNotice(UiText.LoadFailed);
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
            var city = V2.RestoredCityV2.Create(NewMapSpec, _newSandbox ? CitySimulation.SandboxMoney : CitySimulation.StartingMoney);
            _creatingNewCity = false;
            if (!TryEnterV2(city, slot, name, true)) SetMenuNotice(UiText.CreateFailed);
        }

        private void EnterSavedCity(int slot, string name, CitySimulation city)
        {
            PlayerPrefs.SetInt(LastSaveSlotKey, slot);
            PlayerPrefs.Save();
            _nextSaveSession = new SaveSession
            {
                Save = _save, City = city, Slot = slot, Name = name,
                Lighting = MainMenuOpen ? _lightingBeforeMenu : _dayNight.Mode
            };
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
