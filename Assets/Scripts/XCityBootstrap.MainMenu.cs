using System;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // Main menu, save slots and bankruptcy notice. Dialogs cover the screen and respect the safe area.
    public partial class XCityBootstrap
    {
        private const string LastSaveSlotKey = "xcity.last-save-slot";
        private const int CityNameLimit = 36;
        private bool _creatingNewCity;

        private int _activeSaveSlot;
        private string _activeCityName;
        private int _menuBackgroundSlot;
        private VisualElement _mainMenu, _menuWindow, _menuLogo, _menuHome, _slotScreen, _menuDialog, _menuDialogPanel;
        private Button _continueButton, _newCityButton, _recentCityButton;
        private Label _menuTitle, _menuNotice, _homeNotice, _recentCityName, _recentCityFacts;
        private TextField _menuCityName;
        private float _menuKeyboardLift;
        private bool _menuBehindSettings;
        private bool _creatingCity;
        private readonly SlotCard[] _slotCards = new SlotCard[V2.CitySnapshotStoreV2.SlotCount];

        private sealed class SlotCard
        {
            public Label Name, Summary;
            public Button Choose, Rename, Delete, Export, Import;
            public VisualElement PortabilityRow;
        }

        private bool MainMenuOpen => _mainMenu != null && _mainMenu.style.display.value == DisplayStyle.Flex;

        private V2.RestoredCityV2 ReadMenuWorldV2()
        {
            int slot = FindContinueSlot();
            V2.RestoredCityV2 world = null;
            if (slot != 0 && StoreV2(slot).Exists)
            {
                var status = StoreV2(slot).Load(out world);
                if (status is V2.SnapshotLoadResult.Success or V2.SnapshotLoadResult.RecoveredBackup)
                    _menuBackgroundSlot = slot;
            }
            if (world == null)
            {
                var asset = Resources.Load<TextAsset>("XCityDemoCityV2");
                if (asset != null) V2.CitySnapshotV2.Restore(JsonUtility.FromJson<V2.CitySnapshotV2>(asset.text), out world);
            }
            return world ?? V2.RestoredCityV2.Create(MapSpec.Classic);
        }

        private void ShowMainMenu(bool intro = false)
        {
            ClearFollow();
            if (!MainMenuOpen) BeginMenuLighting();
            if (_mainMenu == null) BuildMainMenu();
            FrameMenuCamera();
            CloseMenuDialog();
            _mainMenu.BringToFront();
            _toastRoot?.BringToFront();
            _mainMenu.style.display = DisplayStyle.Flex;
            RefreshToolChipRowV2();
            ShowMenuHome();
            if (intro) PlayIntro();
            else _audio?.SetMusicAllowed(true);
        }

        private void HideMainMenu()
        {
            CloseMenuDialog();
            _mainMenu.style.display = DisplayStyle.None;
            RefreshToolChipRowV2();
            EndMenuLighting();
            _audio?.SetMusicAllowed(true);
        }

        private bool ReturnToMainMenu()
        {
            if (!SaveCity(force: true))
            {
                if (SettingsOpen)
                {
                    HideSettings();
                    ShowToast(UiText.SaveFailed, ChipKind.Danger, UiIcon.Warning);
                }
                return false;
            }

            CancelGesture();
            StopCameraInertia();
            CloseBuildPicker();
            HideSettings();
            ShowMainMenu();
            return true;
        }

        private void OpenNewCityFromBankruptcy()
        {
            if (!ReturnToMainMenu()) return;
            CloseBankruptcyV2();
            ShowSlots(creating: true);
        }

        private VisualElement _bankruptcyV2;

        private void ShowBankruptcyV2()
        {
            if (_bankruptcyV2 != null) return;
            CancelGesture();
            _simSpeed = 0;
            VisualElement panel = MenuModal(out _bankruptcyV2, UiText.BankruptcyTitle);
            AddText(panel, UiText.BankruptcySummary(CityBuildRules.BankruptcyTicks), XUi.Body, "x-dialog__message");
            DialogActions(panel).Add(XUi.Button(UiText.NewCity, OpenNewCityFromBankruptcy, ButtonKind.Primary));
        }

        private void CloseBankruptcyV2()
        {
            if (_bankruptcyV2 == null) return;
            _bankruptcyV2.RemoveFromHierarchy();
            _bankruptcyV2 = null;
        }

        private static VisualElement CreateMenuLogo()
        {
            var artwork = Resources.Load<Texture2D>("XCityTitleArtwork");
            if (artwork == null) return XUi.Text(UiText.GameTitle, XUi.ScreenTitle);
            var logo = Box("x-menu-logo");
            logo.style.backgroundImage = new StyleBackground(artwork);
            return logo;
        }

        private void BuildMainMenu()
        {
            _mainMenu = Box("x-menu");
            _mainMenu.RegisterCallback<PointerDownEvent>(SkipIntroOnTap, TrickleDown.TrickleDown);
            _ui.TopSafe.Add(_mainMenu);
            _menuWindow = Box("x-menu__window");
            _mainMenu.Add(_menuWindow);

            _menuHome = Box("x-menu-home");
            _menuWindow.Add(_menuHome);
            var nav = XUi.Panel();
            nav.AddToClassList("x-menu-nav");
            _menuHome.Add(nav);
            _menuLogo = CreateMenuLogo();
            nav.Add(_menuLogo);
            _continueButton = AddNavButton(nav, UiIcon.Play, UiText.MenuContinue, ContinueSavedCity, ButtonKind.Primary);
            _newCityButton = AddNavButton(nav, UiIcon.Add, UiText.NewCity, () => ShowSlots(true));
            AddNavButton(nav, UiIcon.FolderOpen, UiText.MenuLoadCity, () => ShowSlots(false));
            AddNavButton(nav, UiIcon.Map, UiText.SampleCity, OpenSampleCity);
            AddNavButton(nav, UiIcon.Domain, UiText.MenuScenarios, OpenScenariosDialog);
            AddNavButton(nav, UiIcon.Settings, UiText.Settings, ToggleSettings);

            var side = Box("x-menu-side");
            _menuHome.Add(side);
            VisualElement recent = AddMenuCard(side, UiText.MenuRecentCity);
            _recentCityName = AddText(recent, "", XUi.Title, "x-menu-card__name");
            _recentCityFacts = AddText(recent, "", XUi.Secondary, "x-menu-card__text");
            _recentCityButton = XUi.Button(UiText.MenuEnterCity, OpenRecentCity, ButtonKind.Secondary);
            CardFooter(recent).Add(_recentCityButton);
            VisualElement notices = AddMenuCard(side, UiText.MenuNotifications);
            _homeNotice = AddText(notices, UiText.MenuNoNotifications, XUi.Secondary, "x-menu-card__text");
            VisualElement footer = CardFooter(notices);
            footer.Add(XUi.Text(UiText.MenuVersion(
                Resources.Load<TextAsset>("XCityBuild")?.text.Trim() ?? UiText.MenuDevelopmentBuild), XUi.Caption));
            footer.Add(XUi.Button(UiText.CrashLogTitle, OpenMenuCrashLog, ButtonKind.Secondary));

            _slotScreen = Box("x-menu-slots");
            _slotScreen.style.display = DisplayStyle.None;
            _menuWindow.Add(_slotScreen);
            Glass header = XUi.Island();
            header.AddToClassList("x-menu-header");
            _slotScreen.Add(header);
            header.Add(IconTextButton(UiIcon.ArrowBack, UiText.Back, ShowMenuHome, ButtonKind.Secondary));
            var heading = Box("x-menu-header__title");
            header.Add(heading);
            _menuTitle = AddText(heading, "", XUi.ScreenTitle, "x-bold");
            _menuNotice = AddText(heading, "", XUi.Secondary, "x-menu-notice--warning");
            header.Add(IconTextButton(UiIcon.Map, UiText.SampleCity, OpenSampleCity, ButtonKind.Secondary));
            var cards = Box("x-menu-slots__cards");
            _slotScreen.Add(cards);
            for (int slot = 1; slot <= V2.CitySnapshotStoreV2.SlotCount; slot++)
                BuildSlotCard(cards, slot);
        }

        // Taps during the opening skip it, as they would on its uGUI overlay under this layer, and never reach the menu.
        private void SkipIntroOnTap(PointerDownEvent evt)
        {
            if (_introOverlay == null) return;
            _skipIntro = true;
            evt.StopPropagation();
        }

        // The opening fades the menu in and lifts it from below (Intro.cs).
        private void SetMenuReveal(float window, float logo)
        {
            _menuWindow.style.opacity = window;
            _menuLogo.style.opacity = logo;
            _menuWindow.style.translate = new Translate(0f, 18f * (1f - window), 0f);
        }

        // Layout boxes let taps through to whatever is behind them.
        private static VisualElement Box(string style)
        {
            var box = XUi.Styled(new VisualElement(), style);
            box.pickingMode = PickingMode.Ignore;
            return box;
        }

        private static Label AddText(VisualElement parent, string text, string style, string layout)
        {
            Label label = XUi.Text(text, style);
            label.AddToClassList(layout);
            parent.Add(label);
            return label;
        }

        // A button with a symbol before its caption.
        private static Button IconTextButton(string icon, string text, Action action, ButtonKind kind)
        {
            Button button = XUi.Button("", action, kind);
            button.AddToClassList("x-menu-icon-button");
            Label glyph = XUi.Icon(icon);
            glyph.pickingMode = PickingMode.Ignore;
            button.Add(glyph);
            var caption = XUi.Styled(new Label(text), "x-menu-icon-button__text");
            caption.pickingMode = PickingMode.Ignore;
            button.Add(caption);
            return button;
        }

        private static Button AddNavButton(VisualElement nav, string icon, string text, Action action,
            ButtonKind kind = ButtonKind.Secondary)
        {
            Button button = IconTextButton(icon, text, action, kind);
            button.AddToClassList("x-menu-nav__item");
            nav.Add(button);
            return button;
        }

        private static VisualElement AddMenuCard(VisualElement parent, string title)
        {
            Glass card = XUi.Panel();
            card.AddToClassList("x-menu-card");
            card.Add(XUi.Text(title, XUi.Caption));
            parent.Add(card);
            return card;
        }

        private static VisualElement CardFooter(VisualElement card)
        {
            VisualElement footer = Box("x-menu-card__footer");
            card.Add(footer);
            return footer;
        }

        private void SetMenuNotice(string notice)
        {
            _menuNotice.text = notice;
            _menuNotice.style.display = notice.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            _homeNotice.text = notice.Length == 0 ? UiText.MenuNoNotifications : notice;
            _homeNotice.EnableInClassList("x-menu-notice--warning", notice.Length != 0);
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

        private void BuildSlotCard(VisualElement row, int slot)
        {
            Glass card = XUi.Panel();
            card.AddToClassList("x-menu-slot");
            row.Add(card);
            VisualElement top = Box("x-menu-slot__top");
            card.Add(top);
            VisualElement titles = Box("x-menu-slot__titles");
            top.Add(titles);
            Label name = AddText(titles, UiText.DefaultCityName(slot), XUi.Title, "x-menu-card__name");
            titles.Add(XUi.Text(UiText.SlotLabel(slot), XUi.Caption));
            Button rename = XUi.IconButton(UiIcon.Edit, () => OpenRenameSlot(slot));
            Button delete = XUi.IconButton(UiIcon.Delete, () => ConfirmDeleteSlot(slot));
            delete.AddToClassList("x-menu-slot__delete");
            top.Add(rename);
            top.Add(delete);
            Label summary = AddText(card, "", XUi.Secondary, "x-menu-slot__summary");
            Button choose = XUi.Button(UiText.LoadCity, () => ChooseSaveSlot(slot), ButtonKind.Primary);
            card.Add(choose);
            VisualElement portabilityRow = Box("x-dialog__actions");
            portabilityRow.style.marginTop = 6;
            Button exportBtn = XUi.Button(UiText.ExportSaveShort, () => ExportSlotSave(slot), ButtonKind.Secondary);
            Button importBtn = XUi.Button(UiText.ImportSaveShort, () => OpenImportSlotDialog(slot), ButtonKind.Secondary);
            exportBtn.style.flexGrow = 1;
            importBtn.style.flexGrow = 1;
            portabilityRow.Add(exportBtn);
            portabilityRow.Add(importBtn);
            card.Add(portabilityRow);
            _slotCards[slot - 1] = new SlotCard
            {
                Name = name,
                Summary = summary,
                Choose = choose,
                Rename = rename,
                Delete = delete,
                Export = exportBtn,
                Import = importBtn,
                PortabilityRow = portabilityRow
            };
        }

        private void ShowMenuHome()
        {
            bool canContinue = FindContinueSlot() != 0;
            _continueButton.style.display = canContinue ? DisplayStyle.Flex : DisplayStyle.None;
            _newCityButton.EnableInClassList("x-button--primary", !canContinue);
            _newCityButton.EnableInClassList("x-button--secondary", canContinue);
            int recent = _activeSaveSlot != 0 ? _activeSaveSlot : _menuBackgroundSlot;
            bool hasRecent = recent != 0 && HasCitySlot(recent);
            CitySaveSummary summary = hasRecent ? CitySlotSummary(recent) : null;
            _recentCityName.text = hasRecent ? SavedSlotName(recent, summary) : UiText.MenuNoRecentCity;
            _recentCityFacts.text = summary != null ? UiText.MenuCityFacts(summary.population, summary.money, summary.day)
                : hasRecent ? UiText.SummaryUnavailable : "";
            _recentCityButton.text = hasRecent ? UiText.MenuEnterCity : UiText.NewCity;
            _menuHome.style.display = DisplayStyle.Flex;
            _slotScreen.style.display = DisplayStyle.None;
        }

        private void ShowSlots(bool creating)
        {
            _creatingCity = creating;
            _menuTitle.text = creating ? UiText.NewCity : UiText.MenuLoadCity;
            SetMenuNotice("");
            _menuHome.style.display = DisplayStyle.None;
            _slotScreen.style.display = DisplayStyle.Flex;
            RefreshSlotCards();
        }

        private void RefreshSlotCards()
        {
            for (int slot = 1; slot <= V2.CitySnapshotStoreV2.SlotCount; slot++)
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
                if (occupied && summary != null) card.Summary.text += summary.FormatVersion switch
                {
                    5 => UiText.SaveV5Suffix,
                    4 => UiText.SaveV4Suffix,
                    3 => UiText.SaveV3Suffix,
                    2 => UiText.SaveV2Suffix,
                    _ => UiText.SaveV1Suffix
                };
                card.Rename.style.display = card.Delete.style.display =
                    occupied && !_creatingCity ? DisplayStyle.Flex : DisplayStyle.None;
                card.Rename.SetEnabled(StoreV2(slot).ReadSummary() is { FormatVersion: >= V2.CitySnapshotV2.MinSupportedFormat and <= V2.CitySnapshotV2.CurrentFormat });
                card.Choose.SetEnabled(_creatingCity || occupied);
                bool overwrite = _creatingCity && occupied;
                card.Choose.EnableInClassList("x-button--danger", overwrite);
                card.Choose.EnableInClassList("x-button--primary", !overwrite);
                card.Choose.text = !_creatingCity ? UiText.LoadCity : occupied ? UiText.OverwriteCity : UiText.CreateCity;
                if (card.PortabilityRow != null)
                {
                    card.PortabilityRow.style.display = !_creatingCity ? DisplayStyle.Flex : DisplayStyle.None;
                    card.Export.SetEnabled(occupied && StoreV2(slot).Exists);
                    card.Import.SetEnabled(true);
                }
            }
        }

        private int FindContinueSlot()
        {
            int lastSlot = PlayerPrefs.GetInt(LastSaveSlotKey, 0);
            if (lastSlot >= 1 && lastSlot <= V2.CitySnapshotStoreV2.SlotCount && HasCitySlot(lastSlot)) return lastSlot;
            int newestSlot = 0;
            long newestTime = -1;
            for (int slot = 1; slot <= V2.CitySnapshotStoreV2.SlotCount; slot++)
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
            if (occupied && (!StoreV2(slot).Exists || StoreV2(slot).ReadSummary() is { FormatVersion: < V2.CitySnapshotV2.MinSupportedFormat or > V2.CitySnapshotV2.CurrentFormat }))
            {
                ConfirmDeleteSlot(slot, obsolete: true);
                return;
            }
            string title = occupied
                ? UiText.ConfirmOverwriteCity(SavedSlotName(slot, CitySlotSummary(slot))) : UiText.CityName;
            VisualElement dialog = OpenMenuDialog(title, large: true);
            VisualElement body = Box("x-new-city");
            VisualElement options = Box("x-new-city__options");
            TextField name = _menuCityName = AddCityNameField(options, UiText.RandomCityName());
            VisualElement seed = AddMapPicker(body, options);
            body.Add(options);
            dialog.Add(body);
            _newSandbox = false;
            StartingBudgetTier budgetTier = StartingBudgetTier.Normal;
            var budget = Box("x-new-city__budget");
            var budgetLabel = AddText(budget, "", XUi.Caption, "x-new-city__budget-label");
            var budgetChoices = Box("x-menu-choices");
            budget.Add(budgetChoices);
            AddBudgetChoice(UiText.StartingBudgetEasy, StartingBudgetTier.Easy);
            AddBudgetChoice(UiText.StartingBudgetNormal, StartingBudgetTier.Normal);
            AddBudgetChoice(UiText.StartingBudgetHard, StartingBudgetTier.Hard);
            RefreshBudgetChoices();

            void AddBudgetChoice(string label, StartingBudgetTier tier)
            {
                var button = XUi.Button(label, () =>
                {
                    budgetTier = tier;
                    RefreshBudgetChoices();
                }, ButtonKind.Secondary);
                button.AddToClassList("x-menu-choice");
                if (tier == StartingBudgetTier.Normal)
                    button.AddToClassList("x-new-city__budget-normal");
                button.userData = tier;
                budgetChoices.Add(button);
            }

            void RefreshBudgetChoices()
            {
                budgetLabel.text = _newSandbox ? UiText.StartingBudgetUnlimited
                    : UiText.StartingBudgetAmount(CityBuildRules.StartingBudget(budgetTier));
                budgetChoices.SetEnabled(!_newSandbox);
                foreach (var choice in budgetChoices.Children())
                    choice.EnableInClassList("x-menu-choice--selected", !_newSandbox && (StartingBudgetTier)choice.userData == budgetTier);
            }

            Button sandbox = null;
            sandbox = XUi.Button(UiText.SandboxOff, () =>
            {
                _newSandbox = !_newSandbox;
                sandbox.EnableInClassList("x-menu-choice--selected", _newSandbox);
                sandbox.text = _newSandbox ? UiText.SandboxOn : UiText.SandboxOff;
                RefreshBudgetChoices();
            }, ButtonKind.Secondary);
            sandbox.AddToClassList("x-new-city__sandbox");
            seed.Add(sandbox);
            var actions = AddDialogActions(dialog, occupied ? UiText.OverwriteCity : UiText.CreateCity,
                occupied ? ButtonKind.Danger : ButtonKind.Primary, () => StartNewCity(slot, name.value, budgetTier));
            actions.AddToClassList("x-new-city__actions");
            actions.Insert(0, budget);
        }

        private bool _newSandbox;

        private void OpenRenameSlot(int slot)
        {
            VisualElement dialog = OpenMenuDialog(UiText.RenameCity);
            string previous = SavedSlotName(slot, CitySlotSummary(slot));
            TextField field = _menuCityName = AddCityNameField(dialog, previous);
            AddDialogActions(dialog, UiText.SaveCityName, ButtonKind.Primary, () =>
            {
                string name = field.value.Trim();
                if (name.Length == 0) name = previous;
                CloseMenuDialog();
                if (name == previous) return;
                bool success;
                var store = StoreV2(slot);
                if (!store.Exists) success = false;
                else if (_worldV2 != null && _activeSaveSlot == slot) success = WriteV2(store, _worldV2.City, name);
                else
                {
                    var result = store.Load(out var city);
                    success = (result is V2.SnapshotLoadResult.Success or V2.SnapshotLoadResult.RecoveredBackup) &&
                        WriteV2(store, city, name);
                }
                if (!success) SetMenuNotice(UiText.RenameCityFailed);
                else
                {
                    if (_activeSaveSlot == slot) _activeCityName = name;
                    SetMenuNotice("");
                }
                RefreshSlotCards();
            });
        }

        private void OpenScenariosDialog()
        {
            VisualElement dialog = OpenMenuDialog(UiText.MenuScenarios, large: true);
            var list = Box("x-menu-slots__cards");
            list.style.flexDirection = FlexDirection.Column;
            dialog.Add(list);

            AddScenarioChoiceCard(list, V2.ScenarioKindV2.TrafficRescue);
            AddScenarioChoiceCard(list, V2.ScenarioKindV2.IslandMetropolis);
            AddScenarioChoiceCard(list, V2.ScenarioKindV2.DebtRecovery);

            DialogActions(dialog).Add(XUi.Button(UiText.Close, CloseMenuDialog, ButtonKind.Secondary));
        }

        private void AddScenarioChoiceCard(VisualElement parent, V2.ScenarioKindV2 kind)
        {
            var def = V2.ScenarioCatalogV2.Get(kind);
            Glass card = XUi.Panel();
            card.AddToClassList("x-menu-card");
            card.style.marginBottom = 8f;
            var top = Box("x-menu-slot__top");
            var titles = Box("x-menu-slot__titles");
            AddText(titles, UiText.ScenarioTitle(kind), XUi.Title, "x-menu-card__name");
            titles.Add(XUi.Text(UiText.ScenarioTimeLimit(def.TimeLimitDays), XUi.Caption));
            top.Add(titles);
            top.Add(XUi.Button(UiText.ScenarioStart, () => ChooseScenario(kind), ButtonKind.Primary));
            card.Add(top);
            AddText(card, UiText.ScenarioDescription(kind), XUi.Secondary, "x-menu-card__text");
            parent.Add(card);
        }

        private void ChooseScenario(V2.ScenarioKindV2 kind)
        {
            int slot = V2.CitySnapshotStoreV2.SlotCount;
            if (!HasCitySlot(slot))
            {
                StartScenarioCity(slot, kind);
                return;
            }
            VisualElement dialog = OpenMenuDialog(UiText.ConfirmOverwriteCity(SavedSlotName(slot, CitySlotSummary(slot))));
            AddDialogActions(dialog, UiText.OverwriteCity, ButtonKind.Danger, () => StartScenarioCity(slot, kind));
        }

        private void StartScenarioCity(int slot, V2.ScenarioKindV2 kind)
        {
            if (_creatingNewCity) return;
            CloseMenuDialog();
            _creatingNewCity = true;
            var city = V2.ScenarioFactoryV2.CreateCity(kind);
            _creatingNewCity = false;
            if (!TryEnterV2(city, slot, UiText.ScenarioTitle(kind), true))
                SetMenuNotice(UiText.CreateFailed);
        }

        // Open the bundled V2 sample in the last save slot.
        // It goes into the last save slot, asking first if that slot already holds a city.
        private void OpenSampleCity()
        {
            int slot = V2.CitySnapshotStoreV2.SlotCount;
            if (!HasCitySlot(slot))
            {
                LoadSampleCity(slot);
                return;
            }
            VisualElement dialog = OpenMenuDialog(UiText.ConfirmOverwriteCity(SavedSlotName(slot, CitySlotSummary(slot))));
            AddDialogActions(dialog, UiText.OverwriteCity, ButtonKind.Danger, () => LoadSampleCity(slot));
        }

        private void LoadSampleCity(int slot)
        {
            if (_creatingNewCity) return;
            CloseMenuDialog();
            var asset = Resources.Load<TextAsset>("XCityDemoCityV2");
            V2.CitySnapshotV2 snapshot = asset == null ? null : JsonUtility.FromJson<V2.CitySnapshotV2>(asset.text);
            if (V2.CitySnapshotV2.Restore(snapshot, out var city) != V2.SnapshotLoadResult.Success ||
                !TryEnterV2(city, slot, UiText.SampleCity, true))
            {
                SetMenuNotice(UiText.LoadFailed);
                return;
            }
        }

        private void ConfirmDeleteSlot(int slot, bool obsolete = false)
        {
            VisualElement dialog = OpenMenuDialog(obsolete ? UiText.ObsoleteSave : UiText.ConfirmDeleteCity(SavedSlotName(slot, CitySlotSummary(slot))));
            AddDialogActions(dialog, UiText.DeleteCity, ButtonKind.Danger, () =>
            {
                CloseMenuDialog();
                try { StoreV2(slot).Delete(); LegacyStore(slot).Delete(); }
                catch (System.IO.IOException) { SetMenuNotice(UiText.DeleteFailed); return; }
                catch (UnauthorizedAccessException) { SetMenuNotice(UiText.DeleteFailed); return; }
                if (_activeSaveSlot == slot)
                {
                    _activeSaveSlot = 0;
                }
                if (_menuBackgroundSlot == slot) _menuBackgroundSlot = 0;
                if (PlayerPrefs.GetInt(LastSaveSlotKey, 0) == slot)
                {
                    PlayerPrefs.DeleteKey(LastSaveSlotKey);
                    PlayerPrefs.Save();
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
                if (status == V2.SnapshotLoadResult.UnsupportedLot) SetMenuNotice(UiText.UnsupportedLot);
                else if (status == V2.SnapshotLoadResult.Incompatible) ConfirmDeleteSlot(slot, obsolete: true);
                else SetMenuNotice(UiText.LoadFailed);
                return;
            }
            if (LegacyStore(slot).Exists) ConfirmDeleteSlot(slot, obsolete: true);
            else SetMenuNotice(UiText.LoadFailed);
        }

        private void StartNewCity(int slot, string inputName, StartingBudgetTier budgetTier = StartingBudgetTier.Normal)
        {
            if (_creatingNewCity) return;
            CloseMenuDialog();
            _creatingNewCity = true;
            string name = string.IsNullOrWhiteSpace(inputName) ? UiText.DefaultCityName(slot) : inputName.Trim();
            int budget = _newSandbox ? CityBuildRules.StartingMoney : CityBuildRules.StartingBudget(budgetTier);
            var city = V2.RestoredCityV2.Create(NewMapSpec, budget, _newSandbox);
            city.Economy.Disasters.Enabled = _disastersDefaultSetting;
            _creatingNewCity = false;
            if (!TryEnterV2(city, slot, name, true)) SetMenuNotice(UiText.CreateFailed);
        }

        // A glass dialog centred on a full-screen scrim in the top layer; it fades in once laid out.
        private VisualElement MenuModal(out VisualElement scrim, string title, bool large = false)
        {
            scrim = XUi.Styled(new VisualElement(), "x-scrim", "x-menu-modal", "x-scrim--hidden");
            scrim.RegisterCallback<GeometryChangedEvent>(RevealModal);
            Glass panel = XUi.Panel();
            panel.AddToClassList(large ? "x-menu-dialog--large" : "x-dialog");
            AddText(panel, title, XUi.DialogTitle, "x-menu-dialog__title");
            scrim.Add(panel);
            _ui.Top.Add(scrim);
            return panel;
        }

        // The first layout used the hidden style, so dropping it now plays the fade.
        private static void RevealModal(GeometryChangedEvent evt)
        {
            var scrim = (VisualElement)evt.currentTarget;
            scrim.UnregisterCallback<GeometryChangedEvent>(RevealModal);
            scrim.RemoveFromClassList("x-scrim--hidden");
        }

        private VisualElement OpenMenuDialog(string title, bool large = false)
        {
            CloseMenuDialog();
            return _menuDialogPanel = MenuModal(out _menuDialog, title, large);
        }

        private void CloseMenuDialog()
        {
            if (_menuDialog == null) return;
            _menuDialog.RemoveFromHierarchy();
            _menuDialog = _menuDialogPanel = null;
            _menuCityName = null;
            _menuKeyboardLift = 0f;
        }

        private static VisualElement DialogActions(VisualElement dialog)
        {
            VisualElement actions = Box("x-dialog__actions");
            dialog.Add(actions);
            return actions;
        }

        private VisualElement AddDialogActions(VisualElement dialog, string confirm, ButtonKind kind, Action action)
        {
            VisualElement actions = DialogActions(dialog);
            actions.Add(XUi.Button(UiText.Cancel, CloseMenuDialog, ButtonKind.Secondary));
            actions.Add(XUi.Button(confirm, action, kind));
            return actions;
        }

        private void UpdateMainMenu()
        {
            // The settings panel is still uGUI, under this layer: the menu steps aside while it is open.
            if (SettingsOpen != _menuBehindSettings)
            {
                _menuBehindSettings = SettingsOpen;
                _mainMenu.style.visibility = _menuBehindSettings ? Visibility.Hidden : Visibility.Visible;
            }
            if (_menuCityName == null) return;
            float keyboardTop = _ui.Top.layout.height - TouchScreenKeyboard.area.height / _ui.PixelsPerUnit;
            Rect field = _menuCityName.worldBound;
            float lift = MenuLayout.KeyboardLift(field.yMin + _menuKeyboardLift, field.yMax + _menuKeyboardLift,
                keyboardTop, _ui.TopSafe.worldBound.yMin, 8f);
            if (Mathf.Abs(lift - _menuKeyboardLift) < .5f) return;
            _menuKeyboardLift = lift;
            _menuDialogPanel.style.translate = new Translate(0f, -lift, 0f);
        }


        private string SaveExportsDirectory => Path.Combine(SlotDirectory, V2.CitySavePortabilityV2.ExportFolderName);

        private void ExportSlotSave(int slot)
        {
            var store = StoreV2(slot);
            if (!store.Exists)
            {
                XCityHaptics.Alert();
                SetMenuNotice(UiText.ExportSaveFailed);
                return;
            }
            V2.RestoredCityV2 city;
            string cityName = SavedSlotName(slot, CitySlotSummary(slot));
            if (_worldV2 != null && _activeSaveSlot == slot)
            {
                city = _worldV2.City;
            }
            else
            {
                var load = store.Load(out city);
                if (load is not (V2.SnapshotLoadResult.Success or V2.SnapshotLoadResult.RecoveredBackup) || city == null)
                {
                    XCityHaptics.Alert();
                    SetMenuNotice(UiText.ExportSaveFailed);
                    return;
                }
            }
            string message = ExportCityPortable(city, cityName, out bool ok);
            if (ok) XCityHaptics.Snap();
            else XCityHaptics.Alert();
            SetMenuNotice(message);
        }

        private void ExportActiveCityFromSettings()
        {
            if (_worldV2 == null || _activeSaveSlot == 0)
            {
                ShowToast(UiText.ImportSaveNoActiveCity, ChipKind.Warning, UiIcon.Info);
                return;
            }
            string name = string.IsNullOrWhiteSpace(_activeCityName) ? UiText.DefaultCityName(_activeSaveSlot) : _activeCityName;
            string message = ExportCityPortable(_worldV2.City, name, out bool ok);
            if (ok) XCityHaptics.Snap();
            ShowToast(message, ok ? ChipKind.Good : ChipKind.Danger, ok ? UiIcon.Info : UiIcon.Warning);
        }

        private string ExportCityPortable(V2.RestoredCityV2 city, string cityName, out bool success)
        {
            success = false;
            try
            {
                if (_worldV2 != null && city == _worldV2.City)
                {
                    city.Clock = new V2.SavedGameClock { Speed = Mathf.RoundToInt(_simSpeed), TickRemainder = _worldV2.TickRemainder };
                    if (!MainMenuOpen || !city.Camera.Valid)
                        city.Camera = CaptureSavedCamera();
                }
                string json = V2.CitySavePortabilityV2.ExportToJson(city, cityName, JsonUtility.ToJson);
                GUIUtility.systemCopyBuffer = json;
                var fileStatus = V2.CitySavePortabilityV2.ExportToFile(
                    city, cityName, SaveExportsDirectory, JsonUtility.ToJson, out string writtenPath);
                success = true;
                if (fileStatus == V2.SavePortabilityStatus.Success && !string.IsNullOrEmpty(writtenPath))
                    return UiText.ExportSaveSuccess(Path.GetFileName(writtenPath));
                return UiText.ExportSaveClipboardOnly(cityName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                Debug.LogWarning(ex.Message);
                return UiText.ExportSaveFailed;
            }
        }

        private void OpenImportSlotDialog(int slot)
        {
            VisualElement dialog = OpenMenuDialog(UiText.ImportSaveDialogTitle(slot));
            AddText(dialog, UiText.ImportSaveSafeNotice, XUi.Secondary, "x-dialog__message");
            string latestFile = V2.CitySavePortabilityV2.FindLatestExportFile(SaveExportsDirectory);
            if (latestFile == null)
                AddText(dialog, UiText.ImportSaveNoFile, XUi.Caption, "x-dialog__message");

            VisualElement actions = DialogActions(dialog);
            actions.Add(XUi.Button(UiText.Cancel, CloseMenuDialog, ButtonKind.Secondary));
            Button fileBtn = XUi.Button(
                latestFile != null ? UiText.ImportSaveLatestFileLabel(Path.GetFileName(latestFile)) : UiText.ImportFromLatestFile,
                () => ImportIntoSlotFromFile(slot, latestFile),
                ButtonKind.Secondary);
            fileBtn.SetEnabled(latestFile != null);
            actions.Add(fileBtn);
            actions.Add(XUi.Button(UiText.ImportFromClipboard,
                () => ImportIntoSlotFromJson(slot, GUIUtility.systemCopyBuffer, enterAfterImport: false),
                ButtonKind.Primary));
        }

        private void ImportClipboardIntoActiveSlotFromSettings()
        {
            if (_worldV2 == null || _activeSaveSlot == 0)
            {
                ShowToast(UiText.ImportSaveNoActiveCity, ChipKind.Warning, UiIcon.Info);
                return;
            }
            ImportIntoSlotFromJson(_activeSaveSlot, GUIUtility.systemCopyBuffer, enterAfterImport: true);
        }

        private void ImportIntoSlotFromFile(int slot, string filePath)
        {
            CloseMenuDialog();
            var status = V2.CitySavePortabilityV2.ImportFromFile(filePath, JsonUtility.FromJson, out var city, out var summary);
            CommitImportedCity(slot, status, city, summary, enterAfterImport: false);
        }

        private void ImportIntoSlotFromJson(int slot, string json, bool enterAfterImport)
        {
            CloseMenuDialog();
            var status = V2.CitySavePortabilityV2.ValidateAndImport(json, JsonUtility.FromJson, out var city, out var summary);
            CommitImportedCity(slot, status, city, summary, enterAfterImport);
        }

        private void CommitImportedCity(int slot, V2.SavePortabilityStatus status, V2.RestoredCityV2 city, CitySaveSummary summary, bool enterAfterImport)
        {
            if (status != V2.SavePortabilityStatus.Success || city == null)
            {
                string err = UiText.ImportSaveError(status);
                if (enterAfterImport) ShowToast(err, ChipKind.Warning, UiIcon.Warning);
                else
                {
                    XCityHaptics.Alert();
                    SetMenuNotice(err);
                }
                return;
            }

            string cityName = string.IsNullOrWhiteSpace(summary?.name) ? UiText.DefaultCityName(slot) : summary.name.Trim();
            if (!WriteV2(StoreV2(slot), city, cityName))
            {
                string err = UiText.ImportSaveError(V2.SavePortabilityStatus.IoError);
                if (enterAfterImport) ShowToast(err, ChipKind.Danger, UiIcon.Warning);
                else
                {
                    XCityHaptics.Alert();
                    SetMenuNotice(err);
                }
                return;
            }

            if (enterAfterImport)
            {
                HideSettings();
                if (TryEnterV2(city, slot, cityName, saveFirst: false))
                {
                    XCityHaptics.Build();
                    ShowToast(UiText.ImportSaveSuccess(cityName), ChipKind.Good, UiIcon.Info);
                }
                else
                {
                    ShowToast(UiText.LoadFailed, ChipKind.Danger, UiIcon.Warning);
                }
                return;
            }

            XCityHaptics.Build();
            SetMenuNotice(UiText.ImportSaveSuccess(cityName));
            RefreshSlotCards();
        }

        private static TextField AddCityNameField(VisualElement parent, string value)
        {
            var field = new TextField { maxLength = CityNameLimit, value = value };
            field.AddToClassList("x-field");
            parent.Add(field);
            return field;
        }
    }
}
