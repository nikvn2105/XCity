using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const float MinCamDistance = 7f;
        private const float MaxCamDistance = 2800f;

        private const float InfoPanelWidth = 296f;
        private const float InfoPanelTabletWidth = 328f;
        private const float InfoActionMargin = 12f;
        private const float InfoFooterTop = InfoActionMargin + UiTheme.MinTouch + UiTheme.SpaceMedium;
        private const float InfoDemolitionSeconds = 3f;
        private const float InfoFocusDistance = 40f;
        private const float InfoFocusSeconds = 0.38f;
        private static readonly Color InfoDemolitionTint = UiTheme.HudInset;

        private RectTransform _infoPanel;
        private RectTransform _infoClip;
        private Text _infoBody;
        private RectTransform _infoModularContent;
        private RectTransform _infoDynamicSection;
        private RectTransform _infoUpgradeSection;
        private RectTransform _infoUpgradeGroup;
        private Button _infoUpgradeToggle;
        private Text _infoTitle;
        private Text _infoSubtitle, _infoPolicies;
        private Button _infoDistrictButton;
        private int _infoDistrictId;
        private readonly Image[] _infoLevelPips = new Image[3];
        private GameObject _infoLevelPipRow;
        private Vector2Int? _infoPolicyCell;
        private int _infoPolicyVersion = -1, _infoPolicyDistrictVersion = -1;
        private Image _infoBadge;
        private Text _infoGlyph;
        private Coroutine _infoSlide;
        private bool _infoOpen;
        private Vector2Int? _infoCell;
        private RectTransform _infoViewport;
        private Button _infoOverpassLayer;
        private Text _infoOverpassLayerLabel;
        private Slider _infoUtilitySlider;
        private Text _infoUtilityPercent;
        private GameObject _infoUtilityControls;
        private Button _infoUtilityModule;
        private Text _infoUtilityModuleLabel;
        private float _nextUtilityInspectorRefresh;
        private GameObject _infoActions;
        private Button _infoDemolish;
        private Text _infoDemolishLabel;
        private Text _infoDemolishIcon;
        private Coroutine _infoFocus;
        private Coroutine _infoDemolitionTimeout;
        private (Vector2Int Cell, CellType Type, BuildingModel Model, int Cost, int BridgeGroup)? _infoDemolition;
        private float _infoDemolitionUntil;
        private float _activeInfoPanelWidth = InfoPanelWidth;
        private string _infoModularSignature;
        [System.Flags]
        private enum InspectorGroup { Infrastructure = 1, Services = 2, Growth = 4, People = 8, Details = 16, Overlays = 32 }

        private InspectorGroup _infoExpandedGroups;

        private void UpdateAtmosphereRanges()
        {
            float lowHorizon = _driverView ? 1f : Mathf.InverseLerp(30f, OrbitFloorPitch, _camPitch);
            float distance = _driverView ? MinCamDistance : _camDistance + Mathf.Max(0f, _appliedCameraHeight);
            bool lowQuality = _graphicsLevel <= 0;
            float normalStart = distance <= 55f ? 120f : Mathf.Max(120f, distance * 1.48f);
            float normalEnd = distance <= 55f ? 265f : Mathf.Max(265f, distance * 2.50f);
            float normalFar = Mathf.Max(320f, distance * 1.85f + 220f);

            // At low pitch looking toward the horizon, tighten far clip and fog so distant chunk draw calls stay bounded.
            float horizonFar = Mathf.Clamp(
                distance * (lowQuality ? 1.35f : 1.65f) + (lowQuality ? 135f : 190f),
                lowQuality ? 235f : 310f,
                lowQuality ? 380f : 500f);
            float farClip = Mathf.Lerp(normalFar, Mathf.Min(normalFar, horizonFar), lowHorizon);
            float fogEnd = Mathf.Lerp(normalEnd, Mathf.Min(normalEnd, farClip * 0.88f), lowHorizon);
            float fogStart = Mathf.Lerp(normalStart, Mathf.Min(normalStart, fogEnd * 0.42f), lowHorizon);

            float mist = _graphicsLevel > 0 && _weather != null ? _weather.Visual.Mist : 0f;
            RenderSettings.fogStartDistance = Mathf.Lerp(fogStart, 8f, mist);
            RenderSettings.fogEndDistance = Mathf.Lerp(fogEnd, 65f, mist);
            if (_cam == null) return;
            _cam.nearClipPlane = _driverView ? 0.2f : _camDistance <= 55f ? 0.5f : _camDistance * 0.015f;
            _cam.farClipPlane = farClip;
        }

        private void SetupInfoView()
        {
            Transform ocean = transform.Find("Ocean");
            if (ocean != null)
                ocean.localScale = new Vector3(GridSize * CellSize + 16000f, 0.2f, GridSize * CellSize + 16000f);

            // Clip keeps a 16-unit margin from the right edge; the panel slides in from behind it.
            _infoClip = BuildRect(_safeAreaRoot, "InfoClip", Vector2.zero, Vector2.one,
                new Vector2(0, BuildBarTop + 6), new Vector2(-16, -HudSecondaryTop));
            _infoClip.gameObject.AddComponent<RectMask2D>();
            var panel = CreatePanel(_infoClip, "InfoPanel", new Vector2(1, 0), Vector2.one,
                new Vector2(-InfoPanelWidth, 0), Vector2.zero,
                UiTheme.PanelSolid);
            UiTheme.Round(panel.GetComponent<Image>());
            _infoPanel = (RectTransform)panel.transform;
            _infoPanel.anchoredPosition += new Vector2(InfoPanelWidth, 0);

            _infoBadge = BuildDecoration(_infoPanel, "Badge", new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(14, -54), new Vector2(54, -14), UiTheme.Button);
            UiTheme.Round(_infoBadge, 10f, outline: false);
            _infoGlyph = BuildLabel(_infoBadge.transform, "", 24, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _infoGlyph.font = UiTheme.IconFont;
            _infoGlyph.resizeTextForBestFit = false;

            _infoTitle = BuildLabel(_infoPanel, UiText.InfoTitle, UiTheme.BodySize, new Vector2(0, 1), Vector2.one,
                new Vector2(64, -37), new Vector2(-58, -10), TextAnchor.MiddleLeft);
            _infoTitle.fontStyle = FontStyle.Bold;
            _infoSubtitle = BuildLabel(_infoPanel, "", UiTheme.TinySize - 1, new Vector2(0, 1), Vector2.one,
                new Vector2(64, -55), new Vector2(-58, -37), TextAnchor.MiddleLeft);
            _infoSubtitle.color = UiTheme.TextMuted;

            // Level pips sit cleanly next to the subtitle for residential buildings.
            var pipRow = BuildRect(_infoPanel, "LevelPips", new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(64, -56), new Vector2(126, -48));
            _infoLevelPipRow = pipRow.gameObject;
            var pipLayout = pipRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            pipLayout.spacing = 4f;
            pipLayout.childControlWidth = pipLayout.childControlHeight = true;
            pipLayout.childForceExpandWidth = pipLayout.childForceExpandHeight = true;
            for (int i = 0; i < _infoLevelPips.Length; i++)
            {
                _infoLevelPips[i] = BuildDecoration(pipRow, "Pip_" + i, Vector2.zero, Vector2.one,
                    Vector2.zero, Vector2.zero, UiTheme.Inset);
                UiTheme.Round(_infoLevelPips[i], 3f, outline: false);
                _infoLevelPips[i].raycastTarget = false;
            }
            _infoLevelPipRow.SetActive(false);

            Button close = CreateIconButton(_infoPanel, UiIcon.Close, "CloseInfo", 20);
            var closeRect = (RectTransform)close.transform;
            closeRect.anchorMin = closeRect.anchorMax = Vector2.one;
            closeRect.offsetMin = new Vector2(-UiTheme.MinTouch - 10, -UiTheme.MinTouch - 10);
            closeRect.offsetMax = new Vector2(-10, -10);
            close.onClick.AddListener(CloseInfoView);

            var divider = BuildDecoration(_infoPanel, "Divider", new Vector2(0, 1), Vector2.one,
                new Vector2(14, -67), new Vector2(-14, -66), UiTheme.Divider);
            divider.raycastTarget = false;

            // Interactive district & policy strip directly beneath the header divider.
            _infoDistrictButton = BuildButton(_infoPanel, "DistrictPolicyStrip", new Vector2(0, 1), Vector2.one,
                new Vector2(14f, -100f), new Vector2(-14f, -70f));
            UiTheme.Round(_infoDistrictButton.image, 8f, outline: false);
            StyleUiButton(_infoDistrictButton, UiTheme.Button);
            _infoDistrictButton.onClick.AddListener(() =>
            {
                if (_infoDistrictId > 0) OpenDistrictPolicies(_infoDistrictId);
            });
            _infoPolicies = BuildLabel(_infoDistrictButton.transform, "", UiTheme.TinySize, Vector2.zero, Vector2.one,
                new Vector2(8f, 0f), new Vector2(-24f, 0f), TextAnchor.MiddleLeft);
            _infoPolicies.color = UiTheme.TextSoft;
            _infoPolicies.resizeTextForBestFit = false;
            var policyChevron = BuildLabel(_infoDistrictButton.transform, UiIcon.ChevronRight, 16,
                new Vector2(1f, 0f), Vector2.one, new Vector2(-22f, 0f), new Vector2(-4f, 0f));
            policyChevron.font = UiTheme.IconFont;
            policyChevron.color = UiTheme.TextMuted;
            policyChevron.resizeTextForBestFit = false;
            _infoDistrictButton.gameObject.SetActive(false);

            var scrollArea = BuildDecoration(_infoPanel, "InfoScroll", Vector2.zero, Vector2.one,
                new Vector2(14, 12), new Vector2(-14, -74), Color.clear);
            scrollArea.raycastTarget = true;
            var viewport = _infoViewport = scrollArea.rectTransform;
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = _infoScroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            SetupInspectorScrollIndicator(viewport, scroll);

            // Keep _infoBody as a plain-text mirror (compat with ManagementPreview checks) while modular content drives visuals.
            _infoBody = BuildLabel(viewport, "", UiTheme.TinySize + 1, new Vector2(0, 1), Vector2.one,
                Vector2.zero, Vector2.zero, TextAnchor.UpperLeft);
            _infoBody.rectTransform.pivot = new Vector2(0.5f, 1f);
            _infoBody.resizeTextForBestFit = false;
            _infoBody.lineSpacing = 1.32f;
            _infoBody.color = UiTheme.TextSoft;
            _infoBody.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _infoBody.gameObject.SetActive(false);

            _infoModularContent = CreateInspectorContent("ModularInfoContent");
            SetupInspectorDiagnosis();
            _infoDynamicSection = CreateInspectorContent(_infoModularContent, "DynamicSection");
            _infoUpgradeGroup = CreateUiAccordion(_infoModularContent, UiText.InspectorUpgrades, false, UiTheme.Active,
                out _infoUpgradeSection, null);
            _infoUpgradeToggle = _infoUpgradeGroup.GetComponentInChildren<Button>();
            scroll.content = _infoModularContent;

            SetupInfoActions();
            SetupUtilityOutputControls();

            _infoPanel.gameObject.SetActive(false);
            RefreshInfoViewHUD();
        }

        private void FitInfoPanel()
        {
            if (_infoPanel == null || _safeAreaRoot == null) return;
            float targetWidth = _safeAreaRoot.rect.width >= 960f ? InfoPanelTabletWidth : InfoPanelWidth;
            if (Mathf.Approximately(targetWidth, _activeInfoPanelWidth)) return;
            _activeInfoPanelWidth = targetWidth;
            _infoPanel.offsetMin = new Vector2(-targetWidth, 0f);
            _infoPanel.offsetMax = Vector2.zero;
            if (_infoSlide == null)
            {
                float shownX = -targetWidth * _infoPanel.pivot.x;
                _infoPanel.anchoredPosition = new Vector2(_infoOpen ? shownX : shownX + targetWidth, _infoPanel.anchoredPosition.y);
            }
        }

        private RectTransform CreateInspectorContent(string name)
        {
            var root = CreateInspectorContent(_infoViewport, name);
            var layout = root.GetComponent<VerticalLayoutGroup>();
            layout.spacing = UiTheme.SpaceLarge;
            layout.padding = new RectOffset(0, UiTheme.SpaceLarge, UiTheme.SpaceSmall, UiTheme.SpaceMedium);
            return root;
        }

        private static void SetupInspectorScrollIndicator(RectTransform viewport, ScrollRect scroll)
        {
            var track = BuildDecoration(viewport, "ScrollIndicator", Vector2.right, Vector2.one,
                new Vector2(-5f, UiTheme.SpaceSmall), new Vector2(-1f, -UiTheme.SpaceSmall), UiTheme.Divider);
            track.raycastTarget = false;
            var handle = BuildDecoration(track.transform, "Handle", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, UiTheme.TextMuted);
            handle.raycastTarget = false;
            UiTheme.Round(handle, 2f, outline: false);
            var indicator = track.gameObject.AddComponent<Scrollbar>();
            indicator.handleRect = handle.rectTransform;
            indicator.direction = Scrollbar.Direction.BottomToTop;
            indicator.interactable = false;
            indicator.transition = Selectable.Transition.None;
            scroll.verticalScrollbar = indicator;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        private RectTransform CreateInspectorGroup(Transform parent, InspectorGroup group, string title, Color accent)
        {
            bool expanded = (_infoExpandedGroups & group) != 0;
            var container = CreateUiAccordion(parent, title, expanded, accent, out RectTransform body, open =>
            {
                if (open) _infoExpandedGroups |= group;
                else _infoExpandedGroups &= ~group;
            });
            container.name = group.ToString();
            return body;
        }

        private static RectTransform CreateInspectorContent(Transform parent, string name)
        {
            var content = BuildRect(parent, name, new Vector2(0, 1), Vector2.one, Vector2.zero, Vector2.zero);
            content.pivot = new Vector2(.5f, 1f);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.spacing = UiTheme.SpaceMedium;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return content;
        }

        private static Text AddInspectorText(Transform content)
        {
            var text = BuildLabel(content, "", UiTheme.TinySize + 1, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, TextAnchor.UpperLeft);
            text.resizeTextForBestFit = false;
            text.color = UiTheme.TextSoft;
            text.lineSpacing = 1.22f;
            return text;
        }

        private static Button AddInspectorButton(Transform content, string name, System.Action action, out Text text)
        {
            var button = CreateUiSecondaryButton(content, "", () => action());
            button.name = name;
            text = UiButtonCaption(button);
            text.alignment = TextAnchor.MiddleLeft;
            text.supportRichText = false;
            return button;
        }

        private void SetupInfoActions()
        {
            // Actions remain visible while the inspection details scroll.
            var row = BuildRect(_infoPanel, "InfoActions", Vector2.zero, new Vector2(1, 0),
                new Vector2(InfoActionMargin, InfoActionMargin),
                new Vector2(-InfoActionMargin, InfoActionMargin + UiTheme.MinTouch));
            _infoActions = row.gameObject;
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            layout.spacing = 8f;

            SetupInspectorFooter(row);

            // Contextual upgrade & action cards sit inside _infoUpgradeSection (scrollable, never squeezing footer).
            _infoSchoolWing = AddInfoAction(_infoUpgradeSection, "SchoolWing", UiIcon.ExpandMore, UiText.SchoolWingButton,
                UiTheme.Active, out _, out _);
            _infoSchoolWing.onClick.AddListener(BeginSchoolWingPlacement);

            _infoFarmFields = AddInfoAction(_infoUpgradeSection, "FarmFields", UiIcon.ExpandMore, UiText.FarmExpand,
                UiTheme.Active, out _, out _);
            _infoFarmFields.onClick.AddListener(BeginFarmPlacement);

            _infoBuyRailTrain = AddInfoAction(_infoUpgradeSection, "BuyRailTrain", UiIcon.Layers, UiText.RailBuy,
                UiTheme.Active, out _, out _);
            _infoBuyRailTrain.onClick.AddListener(OpenRailPurchase);

            _infoOverpassLayer = AddInspectorButton(_infoUpgradeSection, "OverpassLayer", ToggleInspectedOverpassLayer,
                out _infoOverpassLayerLabel);
        }

        private static Button AddInfoAction(Transform parent, string name, string glyph, string text, Color color,
            out Text label, out Text icon)
        {
            var button = CreateUiIconButton(parent, glyph, text, null);
            button.name = name;
            StyleUiButton(button, color);
            icon = button.transform.Find("IconAndLabel").GetChild(0).GetComponent<Text>();
            label = UiButtonCaption(button);
            label.resizeTextMaxSize = UiTheme.TinySize;
            label.supportRichText = false;
            return button;
        }

        private static bool IsInfoCellInBounds(Vector2Int point) =>
            point.x >= 0 && point.y >= 0 && point.x < GridSize && point.y < GridSize;

        private void SetupUtilityOutputControls()
        {
            var row = BuildRect(_infoUpgradeSection, "UtilityOutput", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var rowSize = row.gameObject.AddComponent<LayoutElement>();
            rowSize.minHeight = rowSize.preferredHeight = UiTheme.MinTouch + 16f;
            _infoUtilityControls = row.gameObject;
            _infoUtilityPercent = BuildLabel(row, "", UiTheme.TinySize + 1, new Vector2(0f, 1f), Vector2.one,
                new Vector2(2f, -21f), new Vector2(-2f, 0f), TextAnchor.MiddleLeft);
            var track = BuildRect(row, "Control", Vector2.zero, Vector2.one, new Vector2(0f, 0f), new Vector2(0f, -20f));
            _infoUtilitySlider = CreateSettingsSlider(track);
            _infoUtilitySlider.wholeNumbers = true;
            _infoUtilitySlider.minValue = UtilityCatalog.MinOutput / UtilityCatalog.OutputStep;
            _infoUtilitySlider.maxValue = UtilityCatalog.MaxOutput / UtilityCatalog.OutputStep;
            _infoUtilitySlider.onValueChanged.AddListener(value =>
            {
                if (!TryGetInfoActionCell(out var point) ||
                    !_city.TrySetUtilityOutput(point.x, point.y, (int)value * UtilityCatalog.OutputStep)) return;
                _cityDirty = true;
                RefreshHUD();
            });
            _infoUtilityControls.SetActive(false);

            _infoUtilityModule = AddInspectorButton(_infoUpgradeSection, "UtilityModule", InstallInspectedUtilityModule,
                out _infoUtilityModuleLabel);
            _infoUtilityModule.gameObject.SetActive(false);
        }

        private void InstallInspectedUtilityModule()
        {
            if (!TryGetInfoActionCell(out var point) || !_city.TryInstallUtilityModule(point.x, point.y)) return;
            _cityDirty = true;
            _audio?.PlayBuild();
            RefreshHUD();
        }

        private void RefreshLiveUtilityInspector()
        {
            if (Time.unscaledTime < _nextUtilityInspectorRefresh ||
                !TryGetInfoActionCell(out var point)) return;
            _nextUtilityInspectorRefresh = Time.unscaledTime + 0.5f;
            int anchor = _city.BuildingAnchorIndex(point.x, point.y);
            if (UtilityCatalog.Kind(_city.GetCell(anchor / GridSize, anchor % GridSize)) == UtilityKind.Garbage)
                RefreshInfoViewHUD();
        }

        private bool TryGetInfoActionCell(out Vector2Int point)
        {
            point = _trafficRoad >= 0
                ? new Vector2Int(_trafficRoad / GridSize, _trafficRoad % GridSize)
                : _inspectedCell.GetValueOrDefault();
            return ViewingMap && (_trafficRoad >= 0 || _inspectedCell.HasValue) &&
                IsInfoCellInBounds(point) && _city.GetCell(point.x, point.y).Type != CellType.Empty;
        }

        private void RefreshInfoActions()
        {
            bool show = TryGetInfoActionCell(out Vector2Int point);
            bool demolish = show && QuoteInspectedDemolition(point, out _, out _);
            if (_infoDemolition.HasValue && (!demolish || _infoDemolition.Value.Cell != point ||
                Time.unscaledTime >= _infoDemolitionUntil))
                ResetInfoDemolition();

            int station = show ? _city.ResolveRailStation(CitySimulation.CellIndex(point.x, point.y)) : -1;
            bool showRailBuy = station >= 0;
            _infoBuyRailTrain.gameObject.SetActive(showRailBuy);
            if (_railOrderStation >= 0 && _railOrderStation != station) CloseRailPurchase();
            else RefreshRailPurchase();

            CityCell cell = show ? _city.GetCell(point.x, point.y) : default;
            bool showSchoolWing = show && cell.Type == CellType.School && !cell.HasSchoolWing;
            _infoSchoolWing.gameObject.SetActive(showSchoolWing);
            _infoSchoolWing.interactable = !_city.IsBankrupt;

            int farmAnchor = show ? _city.BuildingAnchorIndex(point.x, point.y) : 0;
            CityCell inspected = show ? _city.GetCell(farmAnchor / GridSize, farmAnchor % GridSize) : default;
            bool utility = show && UtilityCatalog.Kind(inspected) != UtilityKind.None;
            _infoUtilityControls.SetActive(utility);
            if (utility)
            {
                int output = UtilityCatalog.Output(inspected);
                int baseUpkeep = inspected.Type == CellType.PowerPlant ? CitySimulation.PowerUpkeep(inspected.Model) :
                    BuildingCatalog.ServiceUpkeep(inspected.Model);
                int upkeep = UtilityCatalog.Upkeep(inspected, baseUpkeep);
                int ratedUpkeep = baseUpkeep + (inspected.HasUtilityModule ? UtilityCatalog.ModuleUpkeep : 0);
                _infoUtilityPercent.text = UiText.UtilityOperatingCost(output, upkeep, upkeep - ratedUpkeep);
                _infoUtilitySlider.SetValueWithoutNotify(output / UtilityCatalog.OutputStep);
                _infoUtilitySlider.interactable = !_city.IsBankrupt;
            }
            int moduleCost = UtilityCatalog.ModuleCost(inspected.Model);
            bool showModule = utility && moduleCost > 0 && !inspected.HasUtilityModule;
            _infoUtilityModule.gameObject.SetActive(showModule);
            if (showModule)
            {
                _infoUtilityModuleLabel.text = UiText.UtilityModulePurchase(inspected.Model, moduleCost);
                _infoUtilityModule.interactable = !_city.IsBankrupt && _city.Money >= moduleCost;
            }

            bool farm = show && CitySimulation.IsFarm(inspected.Model);
            _infoFarmFields.gameObject.SetActive(farm);
            _infoFarmFields.interactable = farm && !_city.IsBankrupt &&
                _city.FarmFieldsAt(farmAnchor).Count < CitySimulation.MaxFarmFields;

            bool deliveries = show && _city.TryGetFarmDeliveryEndpoint(farmAnchor, out _);
            RefreshInspectorFooter(show, point, inspected, utility, deliveries, demolish);

            bool stacked = show && (_city.TryGetAvenueOverpassProfile(point.x, point.y, out _) ||
                cell.OverpassAxis != RoadConnections.None && !cell.IsBridge);
            _infoOverpassLayer.gameObject.SetActive(stacked);
            if (stacked)
                _infoOverpassLayerLabel.text = _inspectedOverpassUpper ? UiText.OverpassSelectLower : UiText.OverpassSelectUpper;

            bool anyUpgrade = showRailBuy || showSchoolWing || utility || showModule || farm || stacked;
            _infoUpgradeGroup.gameObject.SetActive(anyUpgrade);

            // Fixed, predictable footer height: upgrades stay inside the scroll area.
            _infoViewport.offsetMin = new Vector2(14f, _infoActions.activeSelf ? InfoFooterTop : 12f);
        }

        private void FocusInspectedCell()
        {
            if (!TryGetInfoActionCell(out Vector2Int point)) return;
            ResetInfoDemolition();
            BeginCameraFlight(point, requireInspection: _trafficRoad < 0);
        }

        private void BeginCameraFlight(Vector2Int point, bool requireInspection)
        {
            if (_infoFocus != null) StopCoroutine(_infoFocus);
            Vector3 start = _camTarget;
            FocusCamera(start);
            _infoFocus = StartCoroutine(FlyToCell(point, start, _camDistance, requireInspection));
        }

        private IEnumerator FlyToCell(Vector2Int cell, Vector3 start, float startDistance, bool requireInspection)
        {
            float x = (cell.x + 0.5f) * CellSize, z = (cell.y + 0.5f) * CellSize;
            var target = new Vector3(x, FocusSurfaceY(x, z), z);
            Vector3 expectedTarget = _camTarget;
            float expectedDistance = _camDistance;
            float startTime = Time.unscaledTime;
            while (true)
            {
                yield return null;
                if (!ViewingMap || (requireInspection && _inspectedCell != cell) || _isDragging ||
                    CameraVerticalStickHeld ||
                    _camTarget != expectedTarget || !Mathf.Approximately(_camDistance, expectedDistance))
                    break;

                float progress = Mathf.Clamp01((Time.unscaledTime - startTime) / InfoFocusSeconds);
                float eased = Mathf.SmoothStep(0f, 1f, progress);
                if (progress >= 1f)
                {
                    FocusCamera(target);
                    _camDistance = InfoFocusDistance;
                    UpdateCameraTransform();
                    break;
                }
                _camTarget = expectedTarget = Vector3.Lerp(start, target, eased);
                _camDistance = expectedDistance = Mathf.Lerp(startDistance, InfoFocusDistance, eased);
                UpdateCameraTransform();
            }
            _infoFocus = null;
        }

        private void ToggleInspectedOverpassLayer()
        {
            if (!TryGetInfoActionCell(out var point) ||
                (_city.Roads.OverpassCrossing(point.x, point.y) == RoadConnections.None &&
                    !_city.TryGetAvenueOverpassProfile(point.x, point.y, out _))) return;
            ResetInfoDemolition();
            _inspectedOverpassUpper = !_inspectedOverpassUpper;
            if (_infoPin.HasValue && !_infoReturn.HasValue) _infoPin = ReadInspectorTarget(point);
            RefreshHUD();
        }

        private bool QuoteInspectedDemolition(Vector2Int point, out int cost, out int group)
        {
            CityCell cell = _city.GetCell(point.x, point.y);
            if (cell.AvenueOverpassStep != 0 && _inspectedOverpassUpper)
            {
                group = -1;
                return _city.QuoteAvenueOverpassRemoval(point.x, point.y, out cost);
            }
            if (cell.OverpassAxis == RoadConnections.None)
                return _city.TryQuoteCell(point.x, point.y, CellType.Empty, BuildingModel.Default, out cost, out group);
            group = -1;
            return _city.QuoteOverpassRemoval(point.x, point.y, cell.IsBridge || _inspectedOverpassUpper, out cost);
        }

        private void DemolishInspectedCell()
        {
            if (!TryGetInfoActionCell(out Vector2Int point) ||
                !QuoteInspectedDemolition(point, out int cost, out int bridgeGroup))
            {
                ResetInfoDemolition();
                RefreshInfoActions();
                return;
            }

            CityCell cell = _city.GetCell(point.x, point.y);
            var quote = (point, cell.Type, cell.Model, cost, bridgeGroup);
            if (_infoDemolition != quote || Time.unscaledTime >= _infoDemolitionUntil)
            {
                ResetInfoDemolition();
                _infoDemolition = quote;
                _infoDemolitionUntil = Time.unscaledTime + InfoDemolitionSeconds;
                StyleUiButton(_infoDemolish, UiTheme.Danger);
                _infoDemolishIcon.gameObject.SetActive(false);
                _infoDemolishLabel.text = UiText.ConfirmInspectedDemolition(cost);
                _infoDemolitionTimeout = StartCoroutine(ExpireInfoDemolition());
                return;
            }

            ResetInfoDemolition();
            bool removed = cell.AvenueOverpassStep != 0 && _inspectedOverpassUpper
                ? _city.TryRemoveAvenueOverpass(point.x, point.y)
                : cell.OverpassAxis != RoadConnections.None
                ? _city.TryRemoveOverpass(point.x, point.y, cell.IsBridge || _inspectedOverpassUpper)
                : _city.TrySetCell(point.x, point.y, CellType.Empty);
            if (!removed) return;
            _cityDirty = true;
            _audio?.PlayBulldoze();
            if (_infoPin?.Point == point)
            {
                _infoPin = null;
                ShowToast(UiText.InspectorPinRemoved, UiTheme.Warning, UiIcon.Info);
            }
            CloseInfoView();
        }

        private IEnumerator ExpireInfoDemolition()
        {
            yield return new WaitForSecondsRealtime(InfoDemolitionSeconds);
            _infoDemolitionTimeout = null;
            ResetInfoDemolition();
        }

        private void ResetInfoDemolition()
        {
            if (!_infoDemolition.HasValue) return;
            _infoDemolition = null;
            if (_infoDemolitionTimeout != null)
            {
                StopCoroutine(_infoDemolitionTimeout);
                _infoDemolitionTimeout = null;
            }
            StyleUiButton(_infoDemolish, InfoDemolitionTint);
            _infoDemolishIcon.gameObject.SetActive(true);
            _infoDemolishLabel.text = UiText.Bulldoze;
        }

        private void CloseInfoView()
        {
            CloseRailPurchase();
            if (_farmDeliveryInspection.IsOpen)
            {
                int anchor = _farmDeliveryInspection.Anchor;
                CloseFarmDeliveryInspector();
                if (!ViewingMap) SelectTool(BuildTool.Pan);
                _inspectedCell = new Vector2Int(anchor / GridSize, anchor % GridSize);
                RefreshInfoViewHUD();
                return;
            }
            if (_infoReturn.HasValue)
            {
                ReturnToInspectorTarget();
                return;
            }
            _infoPin = null;
            CloseInspectorMore();
            if (!_buildViewOnly)
            {
                CancelSchoolWingPlacement();
                CancelFarmPlacement();
            }
            _inspectedCell = null;
            if (OverlayShowsInfoLegend)
                SetBuildBarOverlay(CityOverlayMode.None);
            else RefreshHUD();
        }

        private bool OverlayShowsInfoLegend => (_cityRenderer != null && _cityRenderer.InfoViewEnabled) ||
            _overlays != null && _overlays.Mode is CityOverlayMode.Traffic or CityOverlayMode.Education or
                CityOverlayMode.Age or CityOverlayMode.FarmSoil or CityOverlayMode.ResidentialGrowth or
                CityOverlayMode.Power or CityOverlayMode.Water or CityOverlayMode.Garbage;

        private bool IsRightRoutePanelOpen =>
            (_busPanel != null && _busPanel.activeSelf) ||
            (_metroPanel != null && _metroPanel.activeSelf) ||
            (_railPanel != null && _railPanel.activeSelf) ||
            (_ferryPanel != null && _ferryPanel.activeSelf) ||
            (_railOrderPanel != null && _railOrderPanel.activeSelf) ||
            (_containerYardChoicePanel != null && _containerYardChoicePanel.activeSelf);

        private void RefreshInfoViewHUD()
        {
            if (_infoPanel == null) return;
            RestorePinnedInspectorTarget();
            if (_farmDeliveryInspection.IsOpen && RefreshFarmDeliveryInspector()) return;
            bool traffic = ViewingMap && _overlays != null && _overlays.Mode == CityOverlayMode.Traffic;
            bool trafficInspector = RefreshTrafficInspector(traffic);
            RefreshInfoActions();
            bool inspecting = !trafficInspector && ViewingMap && _inspectedCell.HasValue &&
                IsInfoCellInBounds(_inspectedCell.Value) &&
                _city.GetCell(_inspectedCell.Value.x, _inspectedCell.Value.y).Type != CellType.Empty;
            RefreshInfoPolicies(inspecting ? _inspectedCell : null);
            bool education = _overlays != null && _overlays.Mode == CityOverlayMode.Education;
            bool ageOverlay = _overlays != null && _overlays.Mode == CityOverlayMode.Age;
            bool soils = _overlays != null && _overlays.Mode == CityOverlayMode.FarmSoil;
            bool water = _overlays != null && _overlays.Mode == CityOverlayMode.Water;
            bool powerOverlay = _overlays != null && _overlays.Mode == CityOverlayMode.Power;
            bool garbageOverlay = _overlays != null && _overlays.Mode == CityOverlayMode.Garbage;
            bool residentialGrowthMap = _overlays != null && _overlays.Mode == CityOverlayMode.ResidentialGrowth;
            bool showLegend = OverlayShowsInfoLegend;

            // Prevent right-edge overlap when a route editor or rail purchase modal occupies the right dock.
            bool suppressedByRouteDock = !inspecting && !trafficInspector && IsRightRoutePanelOpen;
            bool show = (inspecting || showLegend || _infoReturn.HasValue && ViewingMap) && !suppressedByRouteDock;

            if (trafficInspector)
            {
                _infoTitle.text = UiText.Traffic;
                int x = _trafficRoad / GridSize, z = _trafficRoad % GridSize;
                _infoSubtitle.text = UiText.TrafficSelectedRoad(x, z);
                _infoLevelPipRow.SetActive(false);
                _infoGlyph.text = UiIcon.Road;
                _infoGlyph.color = UiTheme.MapTeal;
                _infoBadge.color = new Color(UiTheme.MapTeal.r, UiTheme.MapTeal.g, UiTheme.MapTeal.b, 0.16f);
                _infoCell = null;
                _infoModularContent.gameObject.SetActive(false);
            }
            else if (show)
            {
                if (!_infoModularContent.gameObject.activeSelf)
                {
                    _infoModularContent.gameObject.SetActive(true);
                    _infoScroll.content = _infoModularContent;
                }
                _infoBody.gameObject.SetActive(false);

                Vector2Int? cell = inspecting ? _inspectedCell : null;
                BuildingInspection diagnosis = inspecting ? _city.InspectBuilding(cell.Value.x, cell.Value.y) : default;
                string[] parts = inspecting
                    ? GetInspectionHint(hideGrowthStatus: diagnosis.Growth != BuildingGrowth.None).Split(" · ")
                    : new[] { OverlayPanelTitle(_overlays != null ? _overlays.Mode : CityOverlayMode.None) };
                string title = parts[0];
                if (_infoCell != cell || !cell.HasValue && _infoTitle.text != title)
                {
                    _infoModularContent.anchoredPosition = Vector2.zero;
                    _infoScroll.StopMovement();
                    _infoExpandedGroups = 0;
                    if (_infoUpgradeSection.gameObject.activeSelf) _infoUpgradeToggle.onClick.Invoke();
                }
                _infoCell = cell;
                _infoTitle.text = title;

                int anchor = inspecting ? _city.BuildingAnchorIndex(cell.Value.x, cell.Value.y) : 0;
                int ax = anchor / GridSize, az = anchor % GridSize;
                CityCell inspected = inspecting ? _city.GetCell(ax, az) : default;
                (string icon, Color accent, string kind) = inspecting
                    ? DescribeCell(inspected)
                    : DescribeOverlay(_overlays != null ? _overlays.Mode : CityOverlayMode.None);
                _infoGlyph.text = icon;
                _infoGlyph.color = accent;
                _infoBadge.color = new Color(accent.r, accent.g, accent.b, 0.16f);

                bool showPips = inspecting && inspected.Type == CellType.Residential && inspected.Level > 0;
                _infoLevelPipRow.SetActive(showPips);
                if (showPips)
                {
                    for (int i = 0; i < _infoLevelPips.Length; i++)
                        _infoLevelPips[i].color = i < inspected.Level ? UiTheme.Residential : UiTheme.Inset;
                    _infoSubtitle.text = "";
                }
                else
                {
                    _infoSubtitle.text = kind == title ? "" : kind;
                }

                // Build plain-text mirror for _infoBody (preserves ManagementPreview & text diagnostics).
                var body = new System.Text.StringBuilder();
                RefreshInspectorDiagnosis(inspecting, ax, az, anchor, inspected, diagnosis);
                bool residential = inspected.Type == CellType.Residential;
                ResidentialGrowthStatus growth = residential && inspected.Level == 0
                    ? _city.GetResidentialGrowthStatus(ax, az)
                    : ResidentialGrowthStatus.None;
                if (inspecting) AppendBuildingDiagnosis(body, diagnosis, residential, growth);
                if (inspecting && (inspected.Model == BuildingModel.CargoPort ||
                    inspected.Type is CellType.Industrial or CellType.Commercial || _city.IsFreightRailStation(anchor)))
                {
                    RailDispatchReport dispatch = _city.ReadRailDispatch(anchor);
                    if (dispatch.Offered != 0 || dispatch.Waiting != 0 || dispatch.Moving != 0 || dispatch.Delivered != 0)
                        body.Append(FactLine(UiText.RailDispatchLine(dispatch))).Append('\n');
                }
                if (inspected.Type is CellType.Residential or CellType.Commercial or CellType.Industrial)
                    AppendUtilityDiagnosis(body, ax, az, growth);
                for (int i = 1; i < parts.Length; i++)
                    body.Append(FactLine(parts[i])).Append('\n');
                if (inspecting)
                {
                    int districtId = _city.LotDistrictAt(cell.Value.x, cell.Value.y);
                    string dName = _city.GetDistrict(districtId).name ?? UiText.DistrictUnassigned;
                    body.Append(FactLine(UiText.DistrictFact(dName.Replace('<', '‹').Replace('>', '›')))).Append('\n');
                }
                if ((water || powerOverlay) && inspecting && cell.HasValue)
                {
                    var local = _city.UtilityNetworkAt(cell.Value.x, cell.Value.y);
                    body.Append('\n').Append(UiText.UtilityLocalNetwork).Append('\n');
                    if (local.Connected)
                    {
                        body.Append(UiText.UtilityNetworkSummary(local.Power - local.PowerSpare, local.Power,
                            local.Water - local.WaterSpare, local.Water, local.Sewage - local.SewageSpare, local.Sewage)).Append('\n');
                        if (local.PollutedSource) body.Append(UiText.UtilityDiagnosis(UtilityIssue.PollutedWater)).Append('\n');
                    }
                    else body.Append(UiText.UtilityLocalDisconnected).Append('\n');
                }
                string plainSummary = body.ToString().TrimEnd('\n');
                _infoBody.text = plainSummary.Length > 0 ? plainSummary : title;

                // Rebuild modular visual widgets only when state signature changes.
                CityOverlayMode overlayMode = _overlays != null ? _overlays.Mode : CityOverlayMode.None;
                string signature = $"{inspecting}|{cell}|{overlayMode}|{_infoBody.text}|{_city.TickCount}";
                if (_infoModularSignature != signature)
                {
                    _infoModularSignature = signature;
                    RebuildModularInfoContent(inspecting, ax, az, anchor, inspected, diagnosis, growth, parts, overlayMode);
                }
            }

            if (show == _infoOpen) return;
            _infoOpen = show;
            if (_infoSlide != null) StopCoroutine(_infoSlide);
            if (show) _infoPanel.gameObject.SetActive(true);
            _infoSlide = StartCoroutine(SlideInfoView(show));
        }

        private void RebuildModularInfoContent(bool inspecting, int ax, int az, int anchor, CityCell inspected,
            BuildingInspection diagnosis, ResidentialGrowthStatus growth, string[] parts, CityOverlayMode overlayMode)
        {
            float scrollOffset = _infoModularContent.anchoredPosition.y;
            for (int i = _infoDynamicSection.childCount - 1; i >= 0; i--)
            {
                GameObject child = _infoDynamicSection.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }

            if (inspecting)
            {
                if (overlayMode is CityOverlayMode.Water or CityOverlayMode.Power)
                {
                    var local = _city.UtilityNetworkAt(ax, az);
                    CreateUiSectionHeader(_infoDynamicSection, UiText.UtilityLocalNetwork);
                    if (local.Connected)
                    {
                        long pUsed = local.Power - local.PowerSpare;
                        long wUsed = local.Water - local.WaterSpare;
                        long sUsed = local.Sewage - local.SewageSpare;
                        CreateUiMetricBar(_infoDynamicSection, UiText.InspectorChipPower,
                            UiText.FormatUtilityPair(UtilityKind.Power, pUsed, local.Power),
                            local.Power > 0 ? (float)pUsed / local.Power : 0f, UiTheme.Utilities);
                        CreateUiMetricBar(_infoDynamicSection, UiText.InspectorChipWater,
                            UiText.FormatUtilityPair(UtilityKind.Water, wUsed, local.Water),
                            local.Water > 0 ? (float)wUsed / local.Water : 0f, UiTheme.Sky);
                        CreateUiMetricBar(_infoDynamicSection, UiText.InspectorChipSewage,
                            UiText.FormatUtilityPair(UtilityKind.Sewage, sUsed, local.Sewage),
                            local.Sewage > 0 ? (float)sUsed / local.Sewage : 0f, UiTheme.MapTeal);
                        if (local.PollutedSource) AddRichFactLine(_infoDynamicSection, UiText.UtilityDiagnosis(UtilityIssue.PollutedWater));
                    }
                    else AddRichFactLine(_infoDynamicSection, UiText.UtilityLocalDisconnected);
                }
                if (inspected.Type == CellType.Residential)
                    BuildResidentialModularView(ax, az, inspected, diagnosis, growth);
                else if (inspected.Type is CellType.Commercial or CellType.Industrial)
                    BuildWorkplaceModularView(ax, az, anchor, inspected, diagnosis);
                else if (UtilityCatalog.Kind(inspected) != UtilityKind.None)
                    BuildUtilityModularView(ax, az, anchor, inspected);
                else if (inspected.Type == CellType.School)
                    BuildSchoolModularView(ax, az, inspected);
                else if (inspected.Model == BuildingModel.CargoPort || inspected.Type == CellType.PortYard ||
                    inspected.Type == CellType.RailYard || inspected.RailStationLayout == 2 ||
                    CitySimulation.IsFarm(inspected.Model) || inspected.Model is BuildingModel.FarmWarehouse or BuildingModel.RiceMill ||
                    CitySimulation.IsProduceMarket(inspected))
                    BuildLogisticsOrFarmModularView(ax, az, anchor, inspected, parts);
                else
                    BuildGenericModularView(ax, az, inspected, parts);

                if (inspected.Type is not (CellType.Residential or CellType.Commercial or CellType.Industrial))
                    BuildInspectorInfrastructure(ax, az, includeCoverage: false);
            }
            else
            {
                BuildOverlayInfoView(overlayMode);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(_infoModularContent);
            RestoreInspectorScrollOffset(scrollOffset);
        }

        private void RestoreInspectorScrollOffset(float offset)
        {
            var content = _infoScroll.content;
            float overflow = Mathf.Max(0f, content.rect.height - _infoViewport.rect.height);
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Clamp(offset, 0f, overflow));
        }

        private void BuildResidentialModularView(int ax, int az, CityCell cell, BuildingInspection diagnosis,
            ResidentialGrowthStatus growth)
        {
            if (cell.Level > 0)
            {
                var housing = _city.HousingAt(ax, az);
                float occRatio = housing.Capacity > 0 ? (float)housing.Residents / housing.Capacity : 0f;
                CreateUiMetricBar(_infoDynamicSection, UiText.InspectorResidents,
                    $"{housing.Residents:N0}/{housing.Capacity:N0}", occRatio, UiTheme.Residential);

                int happiness = _city.GetHappiness(ax, az);
                Color happyColor = happiness >= 70 ? UiTheme.Positive : happiness >= 45 ? UiTheme.Warning : UiTheme.AlertText;
                CreateUiMetricBar(_infoDynamicSection, UiText.Happiness, $"{happiness}%", happiness / 100f, happyColor);

                int landVal = _city.GetLandValue(ax, az);
                CreateUiMetricBar(_infoDynamicSection, UiText.InspectorLandValue, $"{landVal}/100", landVal / 100f, UiTheme.Sky);
            }

            BuildInspectorInfrastructure(ax, az, includeCoverage: true);

            if (cell.Level > 0)
            {
                var services = CreateInspectorGroup(_infoDynamicSection, InspectorGroup.Services, UiText.InspectorServices, UiTheme.Services);
                ServiceCoverage cov = _city.GetCoverage(ax, az);
                var row1 = CreateUiChipRow(services, "ServiceChips1", UiTheme.MinTouch);
                CreateUiStatusChip(row1, UiIcon.School, UiText.InspectorChipEducation, UiTheme.Education,
                    (cov & ServiceCoverage.Education) != 0, () => OpenOverlayFromInspector(CityOverlayMode.Education));
                CreateUiStatusChip(row1, UiIcon.Hospital, UiText.InspectorChipHealth, UiTheme.MapTeal,
                    (cov & ServiceCoverage.Health) != 0, () => OpenOverlayFromInspector(CityOverlayMode.Services));
                var row2 = CreateUiChipRow(services, "ServiceChips2", UiTheme.MinTouch);
                CreateUiStatusChip(row2, UiIcon.Police, UiText.InspectorChipPolice, UiTheme.Commercial,
                    (cov & ServiceCoverage.Police) != 0, () => OpenOverlayFromInspector(CityOverlayMode.Services));
                CreateUiStatusChip(row2, UiIcon.Fire, UiText.InspectorChipFire, UiTheme.Services,
                    (cov & ServiceCoverage.Fire) != 0, () => OpenOverlayFromInspector(CityOverlayMode.Services));
            }

            var issues = CollectBuildingIssues(ax, az, cell, diagnosis, true, growth);
            if (issues.Count > 0)
            {
                bool hasProblem = diagnosis.Blocker != GrowthBlocker.None ||
                    (growth != ResidentialGrowthStatus.None && growth != ResidentialGrowthStatus.Ready && growth != ResidentialGrowthStatus.Building) ||
                    _city.HousingIssueAt(ax, az) != HousingIssue.None ||
                    _city.GetTrafficLoad(ax, az) > CitySimulation.JammedRoadLoad;
                var blockBody = CreateInspectorGroup(_infoDynamicSection, InspectorGroup.Growth, UiText.InspectorBlockers,
                    hasProblem ? UiTheme.Danger : UiTheme.Positive);
                foreach (string line in issues) AddRichFactLine(blockBody, line);
            }

            if (cell.Level > 0)
            {
                var demoBody = CreateInspectorGroup(_infoDynamicSection, InspectorGroup.People, UiText.InspectorDemographics, UiTheme.MapTeal);
                AgeGroups ages = _city.HomeAges(ax, az);
                int totalAges = ages.Children + ages.Workers + ages.Seniors;
                if (totalAges > 0)
                {
                    CreateUiSegmentedBar(demoBody, UiText.InspectorAges,
                        $"{ages.Children}/{ages.Workers}/{ages.Seniors}",
                        new (float, Color)[]
                        {
                            (ages.Children, UiTheme.Sky),
                            (ages.Workers, UiTheme.Positive),
                            (ages.Seniors, UiTheme.Gold)
                        });
                }
                AddRichFactLine(demoBody, UiText.HomeEducationFact(_city.EducationAt(ax, az)));
                BuildTransitChips(demoBody, diagnosis, true);
            }
        }

        private void BuildWorkplaceModularView(int ax, int az, int anchor, CityCell cell, BuildingInspection diagnosis)
        {
            if (cell.Level > 0 && diagnosis.JobCapacity > 0)
            {
                int filled = diagnosis.EstimatedStaff;
                int qualGap = Mathf.Max(0, diagnosis.MatchedJobs - filled);
                int commuteGap = Mathf.Max(0, diagnosis.JobCapacity - diagnosis.MatchedJobs);
                CreateUiSegmentedBar(_infoDynamicSection, UiText.InspectorWorkforce,
                    $"{filled:N0}/{diagnosis.JobCapacity:N0}",
                    new (float, Color)[]
                    {
                        (filled, UiTheme.Positive),
                        (qualGap, UiTheme.Warning),
                        (commuteGap, UiTheme.Danger)
                    });
            }

            if (cell.Type == CellType.Commercial)
            {
                int landVal = _city.GetLandValue(ax, az);
                CreateUiMetricBar(_infoDynamicSection, UiText.InspectorLandValue, $"{landVal}/100", landVal / 100f, UiTheme.Commercial);
            }

            // Cargo & Logistics 1-tap status chip.
            bool cargoMissing = _city.NeedsCargoDelivery(ax, az);
            bool cargoBlocked = _city.CannotShipCargo(ax, az);
            bool gateExporting = cell.Type == CellType.Industrial && cargoBlocked && _city.IndustrialGateExports > 0;
            bool cargoIssue = cargoMissing || (cargoBlocked && !gateExporting);
            if (gateExporting) AddRichFactLine(_infoDynamicSection, UiText.IndustrialGateExportActive);
            var cargoRow = CreateUiChipRow(_infoDynamicSection, "CargoStatus", 36f);
            CreateUiStatusChip(cargoRow, cargoIssue ? UiIcon.Warning : UiIcon.Warehouse,
                cargoIssue ? UiText.InspectorCargoIssue : UiText.InspectorCargoOk,
                cargoIssue ? UiTheme.Danger : UiTheme.Positive, true, OpenLogisticsReport);

            BuildInspectorInfrastructure(ax, az, includeCoverage: true);

            RailDispatchReport dispatch = _city.ReadRailDispatch(anchor);
            if (dispatch.Offered != 0 || dispatch.Waiting != 0 || dispatch.Moving != 0 || dispatch.Delivered != 0)
                AddRichFactLine(_infoDynamicSection, UiText.RailDispatchLine(dispatch));

            var issues = CollectBuildingIssues(ax, az, cell, diagnosis, false, ResidentialGrowthStatus.None);
            if (issues.Count > 0)
            {
                var blockBody = CreateInspectorGroup(_infoDynamicSection, InspectorGroup.Growth, UiText.InspectorBlockers, UiTheme.Warning);
                foreach (string line in issues) AddRichFactLine(blockBody, line);
            }

            if (diagnosis.Stops != NearbyTransit.None)
            {
                var transitBody = CreateInspectorGroup(_infoDynamicSection, InspectorGroup.People, UiText.InspectorDemographics, UiTheme.MapTeal);
                BuildTransitChips(transitBody, diagnosis, false);
            }
        }

        private void BuildUtilityModularView(int ax, int az, int anchor, CityCell cell)
        {
            UtilityReport report = _city.GetUtilityReport(ax, az);
            float load = report.Capacity > 0 ? (float)report.Used / report.Capacity : 0f;
            Color loadColor = load >= 0.95f ? UiTheme.Danger : load >= 0.80f ? UiTheme.Warning : UiTheme.Positive;
            CreateUiMetricBar(_infoDynamicSection, UiText.InspectorCapacity,
                UiText.FormatUtilityPair(report.Kind, report.Used, report.Capacity), load, loadColor);

            var details = CreateInspectorGroup(_infoDynamicSection, InspectorGroup.Details, UiText.InspectorDetails, UiTheme.RoadGray);
            if (report.Issue is UtilityIssue.None or UtilityIssue.Capacity)
                AddRichFactLine(details, UiText.UtilityReserve(report.Kind, report.Capacity, report.Used));
            AddRichFactLine(details, UiText.Upkeep(report.Upkeep));

            if (report.Kind == UtilityKind.Garbage)
            {
                int activeTrucks = _vehicles.ActiveGarbageTrucks(anchor);
                int fleet = _city.GarbageFleetSize(anchor);
                var route = _city.GarbageRouteReport(anchor);
                CreateUiMetricBar(details, UiText.InspectorFleet,
                    $"{activeTrucks}/{fleet}", fleet > 0 ? (float)activeTrucks / fleet : 0f, UiTheme.MapTeal);
                AddRichFactLine(details, UiText.GarbagePendingAmount(route.Pending));
                if (route.Blocked) AddRichFactLine(details, UiText.GarbageRouteBlocked);
            }

            if (cell.HasUtilityModule)
                AddRichFactLine(details, UiText.UtilityModuleInstalled);
            else if (UtilityCatalog.ModuleCost(cell.Model) > 0)
                AddRichFactLine(details, UiText.UtilityModuleBenefit(UtilityCatalog.ModuleCapacity, UtilityCatalog.ModuleUpkeep));
        }

        private void BuildSchoolModularView(int ax, int az, CityCell cell)
        {
            int students = _city.GetSchoolStudents(ax, az);
            int seats = CitySimulation.SchoolSeats(cell);
            float ratio = seats > 0 ? (float)students / seats : 0f;
            Color barColor = ratio >= 0.95f ? UiTheme.Warning : UiTheme.Education;
            CreateUiMetricBar(_infoDynamicSection, UiText.InspectorStudents, $"{students:N0}/{seats:N0}", ratio, barColor);

            var details = CreateInspectorGroup(_infoDynamicSection, InspectorGroup.Details, UiText.InspectorDetails, UiTheme.Education);
            int unplaced = _city.GetSchoolUnplacedStudents(ax, az);
            if (unplaced > 0) AddRichFactLine(details, UiText.SchoolUnplaced(unplaced));

            var service = ServiceCatalog.Get(cell.Model);
            int radius = _city.FundedRadius(cell.Model, service.Radius);
            AddRichFactLine(details, UiText.Radius(radius));
            AddRichFactLine(details, UiText.SchoolUpkeep(_city.BuildingServiceUpkeep(cell)));
            if (cell.HasSchoolWing) AddRichFactLine(details, UiText.SchoolWingBuilt);
        }

        private void BuildLogisticsOrFarmModularView(int ax, int az, int anchor, CityCell cell, string[] parts)
        {
            if (cell.Model == BuildingModel.CargoPort || cell.Type == CellType.PortYard)
            {
                int portOwner = cell.Type == CellType.PortYard ? cell.PortOwner - 1 : anchor;
                var (imports, exports, capacity) = _city.PortYardInventory(portOwner);
                if (capacity > 0)
                {
                    float fill = (float)(imports + exports) / capacity;
                    string statusTag = fill >= 0.9f ? UiText.InspectorStatusDeficit : fill <= 0.3f ? UiText.InspectorStatusSurplus : UiText.InspectorStatusBalanced;
                    CreateUiSegmentedBar(_infoDynamicSection, $"{UiText.InspectorStorage} ({statusTag})",
                        $"{imports + exports}/{capacity}",
                        new (float, Color)[]
                        {
                            (imports, UiTheme.Commercial),
                            (exports, UiTheme.Industrial),
                            (Mathf.Max(0, capacity - imports - exports), UiTheme.Inset)
                        });
                }
                if (_city.FarmPortExports > 0)
                    AddRichFactLine(_infoDynamicSection, UiText.ExportByPort(_city.FarmPortExports));
                var logRow = CreateUiChipRow(_infoDynamicSection, "PortLogisticsChip", 36f);
                CreateUiStatusChip(logRow, UiIcon.Warehouse, UiText.InspectorCargoOk, UiTheme.MapTeal, true, OpenLogisticsReport);
            }
            else if (cell.Type == CellType.RailYard || cell.RailStationLayout == 2)
            {
                int station = cell.Type == CellType.RailYard ? cell.RailStationOwner - 1 : anchor;
                var (stock, capacity) = _city.RailYardInventory(station);
                float fill = capacity > 0 ? (float)stock / capacity : 0f;
                Color c = fill >= 0.9f ? UiTheme.Danger : fill >= 0.7f ? UiTheme.Warning : UiTheme.Positive;
                CreateUiMetricBar(_infoDynamicSection, UiText.InspectorStorage, $"{stock}/{capacity}", fill, c);
            }
            else if (CitySimulation.IsFarm(cell.Model))
            {
                FarmReport farm = _city.GetFarmReport(ax, az);
                float prodRatio = farm.Potential > 0 ? (float)farm.Produced / farm.Potential : 0f;
                CreateUiMetricBar(_infoDynamicSection, UiText.FarmArea(farm.Fields),
                    $"{farm.Produced}/{farm.Potential}", prodRatio, UiTheme.Residential);
                if (farm.Issue != FarmDeliveryIssue.None)
                    AddRichFactLine(_infoDynamicSection, UiText.FarmIntakeStatus(farm.Issue));
            }
            else if (cell.Model is BuildingModel.FarmWarehouse or BuildingModel.RiceMill)
            {
                FarmWarehouseReport wh = _city.GetFarmWarehouseReport(anchor);
                int refCap = Mathf.Max(100, wh.Stock + wh.Delivered + wh.ExportedPort + wh.ExportedGate);
                CreateUiMetricBar(_infoDynamicSection, UiText.InspectorStorage, $"{wh.Stock:N0}", (float)wh.Stock / refCap, UiTheme.Gold);
                if (wh.ExportedPort > 0) AddRichFactLine(_infoDynamicSection, UiText.ExportByPort(wh.ExportedPort));
                if (wh.ExportedGate > 0) AddRichFactLine(_infoDynamicSection, UiText.ExportByGate(wh.ExportedGate));
            }

            AddInspectorDetails(parts);
        }

        private void BuildGenericModularView(int ax, int az, CityCell cell, string[] parts)
        {
            if (cell.Type == CellType.Road)
            {
                if (!_city.TrafficResultsPending)
                {
                    int load = _city.GetTrafficLoad(ax, az);
                    Color loadColor = load > CitySimulation.JammedRoadLoad ? UiTheme.Danger :
                        load >= CitySimulation.BusyRoadLoad ? UiTheme.Warning : UiTheme.Positive;
                    CreateUiMetricBar(_infoDynamicSection, UiText.Traffic, $"{load}%", load / 100f, loadColor);
                }

                var trafficChipRow = CreateUiChipRow(_infoDynamicSection, "RoadTrafficOverlayChip", 36f);
                CreateUiStatusChip(trafficChipRow, UiIcon.Road, UiText.Traffic, UiTheme.MapTeal, true,
                    () => OpenOverlayFromInspector(CityOverlayMode.Traffic));
            }

            AddInspectorDetails(parts);
        }

        private void AddInspectorDetails(string[] parts)
        {
            if (parts.Length <= 1) return;
            var details = CreateInspectorGroup(_infoDynamicSection, InspectorGroup.Details, UiText.InspectorDetails, UiTheme.RoadGray);
            for (int i = 1; i < parts.Length; i++) AddRichFactLine(details, parts[i]);
        }

        private void BuildInspectorInfrastructure(int ax, int az, bool includeCoverage)
        {
            var demand = _city.GetCellUtilityDemand(ax, az);
            if (!includeCoverage && demand == default) return;
            var infrastructure = CreateInspectorGroup(_infoDynamicSection, InspectorGroup.Infrastructure, UiText.InspectorInfrastructure, UiTheme.Utilities);
            if (demand != default)
            {
                if (demand.PowerKw > 0)
                    AddRichFactLine(infrastructure, UiText.InspectorDemand(UiText.InspectorChipPower, UiText.FormatPower(demand.PowerKw)));
                if (demand.WaterM3h > 0)
                    AddRichFactLine(infrastructure, UiText.InspectorDemand(UiText.InspectorChipWater, UiText.FormatWater(demand.WaterM3h)));
                if (demand.SewageM3h > 0)
                    AddRichFactLine(infrastructure, UiText.InspectorDemand(UiText.InspectorChipSewage, UiText.FormatWater(demand.SewageM3h)));
                AddRichFactLine(infrastructure, UiText.UtilityHourLoadBadge(_city.CurrentUtilityHour));
            }
            if (!includeCoverage) return;
            bool hasPower = _city.HasPowerSupply(ax, az);
            bool hasWater = _city.HasWater(ax, az) && !_city.HasDirtyWater(ax, az);
            bool hasSewage = _city.HasSewage(ax, az);
            bool hasGarbage = !_city.ProducesGarbage(ax, az) || _city.HasGarbageService(ax, az);

            var row1 = CreateUiChipRow(infrastructure, "InfraRow1", UiTheme.MinTouch);
            CreateUiStatusChip(row1, UiIcon.Bolt, UiText.InspectorChipPower,
                hasPower ? UiTheme.Positive : UiTheme.Danger, true, () => OpenOverlayFromInspector(CityOverlayMode.Power));
            CreateUiStatusChip(row1, UiIcon.Water, UiText.InspectorChipWater,
                hasWater ? UiTheme.Positive : UiTheme.Danger, true, () => OpenOverlayFromInspector(CityOverlayMode.Water));

            var row2 = CreateUiChipRow(infrastructure, "InfraRow2", UiTheme.MinTouch);
            CreateUiStatusChip(row2, UiIcon.Water, UiText.InspectorChipSewage,
                hasSewage ? UiTheme.Positive : UiTheme.Danger, true, () => OpenOverlayFromInspector(CityOverlayMode.Water));
            CreateUiStatusChip(row2, UiIcon.Recycling, UiText.InspectorChipGarbage,
                hasGarbage ? UiTheme.Positive : UiTheme.Danger, true, () => OpenOverlayFromInspector(CityOverlayMode.Garbage));
        }

        private void BuildTransitChips(Transform parent, BuildingInspection diagnosis, bool residential)
        {
            if (diagnosis.Stops == NearbyTransit.None) return;
            var row = CreateUiChipRow(parent, "TransitChips", 32f);
            AddMode(NearbyTransit.Bus, UiText.TransitModeBus);
            AddMode(NearbyTransit.Metro, UiText.TransitModeMetro);
            AddMode(NearbyTransit.PassengerRail, UiText.TransitModeRail);

            void AddMode(NearbyTransit mode, string label)
            {
                if ((diagnosis.Stops & mode) == 0) return;
                bool active = (diagnosis.ActiveService & mode) != 0;
                CreateUiStatusChip(row, UiIcon.Road, label, active ? UiTheme.MapTeal : UiTheme.Warning, active,
                    () => OpenOverlayFromInspector(CityOverlayMode.PublicTransit));
            }

            if ((diagnosis.Stops & NearbyTransit.Bus) != 0)
                AddRichFactLine(parent, UiText.InspectionTransitService(NearbyTransit.Bus,
                    (diagnosis.ActiveService & NearbyTransit.Bus) != 0, residential, (diagnosis.DirectServiceToJobs & NearbyTransit.Bus) != 0));
            if ((diagnosis.Stops & NearbyTransit.Metro) != 0)
                AddRichFactLine(parent, UiText.InspectionTransitService(NearbyTransit.Metro,
                    (diagnosis.ActiveService & NearbyTransit.Metro) != 0, residential, (diagnosis.DirectServiceToJobs & NearbyTransit.Metro) != 0));
            if ((diagnosis.Stops & NearbyTransit.PassengerRail) != 0)
                AddRichFactLine(parent, UiText.InspectionTransitService(NearbyTransit.PassengerRail,
                    (diagnosis.ActiveService & NearbyTransit.PassengerRail) != 0, residential, (diagnosis.DirectServiceToJobs & NearbyTransit.PassengerRail) != 0));
        }

        private List<string> CollectBuildingIssues(int ax, int az, CityCell cell, BuildingInspection facts,
            bool residential, ResidentialGrowthStatus growth)
        {
            var list = new List<string>(6);
            if (facts.Growth == BuildingGrowth.Upgrade)
                list.Add(UiText.InspectionUpgrade(facts.Level + 1, facts.Blocker == GrowthBlocker.None));
            else if (facts.Growth == BuildingGrowth.Construction)
                list.Add(UiText.InspectionConstruction(facts.ConstructionStep, CitySimulation.ZoneConstructionDuration,
                    facts.Blocker != GrowthBlocker.None));
            else if (growth == ResidentialGrowthStatus.None && facts.Growth == BuildingGrowth.Development &&
                facts.Blocker == GrowthBlocker.None)
                list.Add(UiText.InspectionWaitingForBuilding);

            string issue = growth == ResidentialGrowthStatus.Building ? null :
                growth != ResidentialGrowthStatus.None ? UiText.ResidentialGrowthLabel(growth) : facts.Blocker switch
            {
                GrowthBlocker.Road => UiText.InspectionMissingRoad,
                GrowthBlocker.Power => UiText.InspectionMissingPower,
                GrowthBlocker.Water => UiText.InspectionMissingWater,
                GrowthBlocker.Sewage => UiText.InspectionMissingSewage,
                GrowthBlocker.Garbage => UiText.InspectionMissingGarbage,
                GrowthBlocker.Demand => UiText.InspectionMissingDemand,
                GrowthBlocker.Qualifications => UiText.OfficeNeedsGraduates,
                GrowthBlocker.Services => UiText.InspectionServices(facts.Services, facts.Level),
                GrowthBlocker.LandValue => UiText.InspectionLandValue(facts.LandValue, facts.RequiredLandValue),
                _ => null
            };
            if (issue != null) list.Add(issue);

            if (residential && cell.Level > 0)
            {
                HousingIssue hIssue = _city.HousingIssueAt(ax, az);
                if (hIssue != HousingIssue.None) list.Add(UiText.HousingReason(hIssue));
                if (_city.GetTrafficLoad(ax, az) > CitySimulation.JammedRoadLoad) list.Add(UiText.TrafficJam);
            }
            if (!residential && facts.JobCapacity > 0)
            {
                if (facts.StaffingPending) list.Add(UiText.InspectionStaffPending);
                else
                {
                    if (facts.MatchedJobs < facts.JobCapacity)
                        list.Add(UiText.InspectionUnmatchedJobs(facts.JobCapacity - facts.MatchedJobs));
                    if (facts.EstimatedStaff < facts.MatchedJobs)
                        list.Add(UiText.InspectionQualificationShortage(facts.MatchedJobs - facts.EstimatedStaff, facts.Education));
                }
            }
            return list;
        }

        private void BuildOverlayInfoView(CityOverlayMode mode)
        {
            // Citywide KPI bars for utility / key overlays (CS2 Info View pattern).
            if (mode is CityOverlayMode.Power or CityOverlayMode.Water)
            {
                CreateUiSectionHeader(_infoDynamicSection, UiText.InspectorNetworkOverview);
                var power = _city.PowerNetworkTotals();
                float pRatio = power.Capacity > 0 ? (float)power.Used / power.Capacity : 0f;
                CreateUiMetricBar(_infoDynamicSection, UiText.InspectorChipPower,
                    UiText.FormatUtilityPair(UtilityKind.Power, power.Used, power.Capacity), pRatio,
                    pRatio >= 0.95f ? UiTheme.Danger : pRatio >= 0.8f ? UiTheme.Warning : UiTheme.Utilities);

                var water = _city.WaterNetworkTotals();
                float wRatio = water.CleanCapacity > 0 ? (float)water.CleanUsed / water.CleanCapacity : 0f;
                CreateUiMetricBar(_infoDynamicSection, UiText.InspectorChipWater,
                    UiText.FormatUtilityPair(UtilityKind.Water, water.CleanUsed, water.CleanCapacity), wRatio,
                    wRatio >= 0.95f ? UiTheme.Danger : wRatio >= 0.8f ? UiTheme.Warning : UiTheme.Sky);

                float sRatio = water.SewageCapacity > 0 ? (float)water.SewageUsed / water.SewageCapacity : 0f;
                CreateUiMetricBar(_infoDynamicSection, UiText.InspectorChipSewage,
                    UiText.FormatUtilityPair(UtilityKind.Sewage, water.SewageUsed, water.SewageCapacity), sRatio,
                    sRatio >= 0.95f ? UiTheme.Danger : sRatio >= 0.8f ? UiTheme.Warning : UiTheme.MapTeal);

                AddRichFactLine(_infoDynamicSection, UiText.UtilityHourLoadBadge(_city.CurrentUtilityHour));
            }
            else if (mode == CityOverlayMode.Age)
            {
                CreateUiSectionHeader(_infoDynamicSection, UiText.InspectorNetworkOverview);
                int children = _city.Children;
                int workers = _city.Workers;
                int seniors = _city.Seniors;
                int total = children + workers + seniors;
                CreateUiSegmentedBar(_infoDynamicSection, UiText.StatsAgeTitle, $"{total:N0}",
                    new (float, Color)[]
                    {
                        (children, UiTheme.Sky),
                        (workers, UiTheme.Positive),
                        (seniors, UiTheme.Gold)
                    });
                AddRichFactLine(_infoDynamicSection, UiText.AgeCityBreakdown(children, workers, seniors));
            }
            else if (mode == CityOverlayMode.Happiness || (_cityRenderer != null && _cityRenderer.InfoViewEnabled && mode == CityOverlayMode.None))
            {
                CreateUiSectionHeader(_infoDynamicSection, UiText.InspectorNetworkOverview);
                int avg = _city.AverageHappiness;
                CreateUiMetricBar(_infoDynamicSection, UiText.Happiness, $"{avg}%", avg / 100f,
                    avg >= 70 ? UiTheme.Positive : avg >= 45 ? UiTheme.Warning : UiTheme.Danger);
            }

            // Visual color swatches legend.
            CreateUiSectionHeader(_infoDynamicSection, UiText.InspectorLegend);
            if (mode == CityOverlayMode.Age)
            {
                CreateUiSwatchRow(_infoDynamicSection, UiTheme.Sky, UiText.AgeLegendChildren);
                CreateUiSwatchRow(_infoDynamicSection, UiTheme.Positive, UiText.AgeLegendWorkers);
                CreateUiSwatchRow(_infoDynamicSection, UiTheme.Gold, UiText.AgeLegendSeniors);
            }
            else if (mode == CityOverlayMode.Education)
            {
                for (int i = 0; i < UiText.HomeEducationLevels.Length; i++)
                {
                    Color c = i == 0 ? UiTheme.EducationNone : i == 1 ? UiTheme.EducationSecondary : UiTheme.EducationUniversity;
                    CreateUiSwatchRow(_infoDynamicSection, c, UiText.HomeEducationLevels[i]);
                }
            }
            else if (mode == CityOverlayMode.ResidentialGrowth)
            {
                for (var st = ResidentialGrowthStatus.NeedsRoad; st <= ResidentialGrowthStatus.Building; st++)
                    CreateUiSwatchRow(_infoDynamicSection, CityOverlaySystem.ResidentialGrowthColor(st), UiText.ResidentialGrowthLabel(st));
            }
            else if (mode == CityOverlayMode.Traffic)
            {
                AddRichFactLine(_infoDynamicSection, UiText.TrafficTapRoad);
                CreateUiSwatchRow(_infoDynamicSection, UiTheme.Positive, $"Dưới {CitySimulation.BusyRoadLoad}%");
                CreateUiSwatchRow(_infoDynamicSection, UiTheme.Warning, $"{CitySimulation.BusyRoadLoad}–{CitySimulation.JammedRoadLoad}%");
                CreateUiSwatchRow(_infoDynamicSection, UiTheme.Danger, $"Trên {CitySimulation.JammedRoadLoad}%");
            }
            else if (mode == CityOverlayMode.FarmSoil)
            {
                CreateUiSwatchRow(_infoDynamicSection, UiTheme.Residential, "Đất phù sa (năng suất cao)");
                CreateUiSwatchRow(_infoDynamicSection, UiTheme.Gold, "Đất thịt (trung bình)");
                CreateUiSwatchRow(_infoDynamicSection, new Color(0.58f, 0.42f, 0.28f), "Đất bạc màu (thấp)");
            }
            else
            {
                CreateUiSwatchRow(_infoDynamicSection, UiTheme.Positive, "Tốt / Đủ vùng phủ");
                CreateUiSwatchRow(_infoDynamicSection, UiTheme.Warning, "Trung bình / Sắp quá tải");
                CreateUiSwatchRow(_infoDynamicSection, UiTheme.Danger, "Thiếu / Quá tải");
            }

            var quickOverlays = CreateInspectorGroup(_infoDynamicSection, InspectorGroup.Overlays, UiText.InspectorQuickOverlays, UiTheme.MapTeal);
            var q1 = CreateUiChipRow(quickOverlays, "QuickOverlay1", UiTheme.MinTouch);
            AddQuickOverlay(q1, UiIcon.Bolt, UiText.InspectorOverlayPower, CityOverlayMode.Power, UiTheme.Utilities, mode);
            AddQuickOverlay(q1, UiIcon.Water, UiText.InspectorOverlayWater, CityOverlayMode.Water, UiTheme.Sky, mode);
            var q2 = CreateUiChipRow(quickOverlays, "QuickOverlay2", UiTheme.MinTouch);
            AddQuickOverlay(q2, UiIcon.Road, UiText.InspectorOverlayTraffic, CityOverlayMode.Traffic, UiTheme.MapTeal, mode);
            AddQuickOverlay(q2, UiIcon.Recycling, UiText.InspectorOverlayGarbage, CityOverlayMode.Garbage, UiTheme.Industrial, mode);
            var q3 = CreateUiChipRow(quickOverlays, "QuickOverlay3", UiTheme.MinTouch);
            AddQuickOverlay(q3, UiIcon.School, UiText.InspectorOverlayEducation, CityOverlayMode.Education, UiTheme.Education, mode);
            AddQuickOverlay(q3, UiIcon.Home, UiText.InspectorOverlayGrowth, CityOverlayMode.ResidentialGrowth, UiTheme.Residential, mode);
            var q4 = CreateUiChipRow(quickOverlays, "QuickOverlay4", UiTheme.MinTouch);
            AddQuickOverlay(q4, UiIcon.People, UiText.AgeOverlay, CityOverlayMode.Age, UiTheme.Sky, mode);
            AddQuickOverlay(q4, UiIcon.Smile, UiText.InspectorOverlayHappiness, CityOverlayMode.Happiness, UiTheme.Positive, mode);
        }

        private void AddQuickOverlay(Transform row, string icon, string label, CityOverlayMode target, Color accent, CityOverlayMode current)
        {
            CreateUiStatusChip(row, icon, label, accent, current == target, () => SetBuildBarOverlay(target));
        }

        private static void AddRichFactLine(Transform parent, string fact)
        {
            var text = AddInspectorText(parent);
            text.text = FactLine(fact);
            text.lineSpacing = 1.25f;
        }

        private static string OverlayPanelTitle(CityOverlayMode mode) => mode switch
        {
            CityOverlayMode.Traffic => UiText.Traffic,
            CityOverlayMode.Education => UiText.Education,
            CityOverlayMode.Age => UiText.AgeOverlay,
            CityOverlayMode.FarmSoil => UiText.FarmSoils,
            CityOverlayMode.Water => UiText.WaterSupply,
            CityOverlayMode.Power => UiText.Power,
            CityOverlayMode.Garbage => UiText.Garbage,
            CityOverlayMode.ResidentialGrowth => UiText.ResidentialGrowthMap,
            _ => UiText.Happiness
        };

        private static (string Icon, Color Accent, string Kind) DescribeOverlay(CityOverlayMode mode) => mode switch
        {
            CityOverlayMode.Traffic => (UiIcon.Road, UiTheme.MapTeal, ""),
            CityOverlayMode.Education => (UiIcon.School, UiTheme.Education, ""),
            CityOverlayMode.Age => (UiIcon.People, UiTheme.Sky, ""),
            CityOverlayMode.Power => (UiIcon.Bolt, UiTheme.Utilities, ""),
            CityOverlayMode.Water => (UiIcon.Water, UiTheme.Sky, ""),
            CityOverlayMode.Garbage => (UiIcon.Recycling, UiTheme.Industrial, ""),
            CityOverlayMode.ResidentialGrowth => (UiIcon.Home, UiTheme.Residential, ""),
            _ => (UiIcon.Smile, UiTheme.MapTeal, "")
        };

        private void RefreshInfoPolicies(Vector2Int? cell)
        {
            if (_infoPolicyCell == cell && _infoPolicyVersion == _city.PolicyVersion &&
                _infoPolicyDistrictVersion == _city.DistrictVersion) return;
            _infoPolicyCell = cell;
            _infoPolicyVersion = _city.PolicyVersion;
            _infoPolicyDistrictVersion = _city.DistrictVersion;

            _infoDistrictId = cell.HasValue ? _city.LotDistrictAt(cell.Value.x, cell.Value.y) : 0;
            string districtName = _infoDistrictId > 0 ? _city.GetDistrict(_infoDistrictId).name : null;
            string policyLabel = cell.HasValue ? UiText.TilePolicies(_city.PolicyAt(cell.Value.x, cell.Value.y)) : "";
            bool hasDistrict = !string.IsNullOrEmpty(districtName);
            bool visible = hasDistrict || policyLabel.Length != 0;

            if (visible)
            {
                _infoPolicies.text = hasDistrict && policyLabel.Length > 0
                    ? $"{districtName} · {policyLabel}"
                    : hasDistrict ? $"{districtName} · {UiText.InspectorDistrictTap}" : policyLabel;
            }
            _infoDistrictButton.interactable = _infoDistrictId > 0;
            _infoDistrictButton.gameObject.SetActive(visible);
            _infoViewport.offsetMax = new Vector2(_infoViewport.offsetMax.x, visible ? -106f : -74f);
        }

        private static (string Icon, Color Accent, string Kind) DescribeCell(CityCell cell)
        {
            string icon = cell.Type != CellType.PowerPlant && cell.Model != BuildingModel.Default
                ? OptionIcon(new BuildOption("", BuildTool.CivicService, cell.Model))
                : cell.Type switch
                {
                    CellType.Road => UiIcon.Road,
                    CellType.Residential => UiIcon.Home,
                    CellType.Commercial => UiIcon.Store,
                    CellType.Industrial => UiIcon.Factory,
                    CellType.PowerPlant => UiIcon.Bolt,
                    _ => UiIcon.Info
                };
            return cell.Type switch
            {
                CellType.Road => (icon, UiTheme.RoadGray, UiText.Road),
                CellType.Residential => (icon, UiTheme.Residential, UiText.Residential),
                CellType.Commercial => (icon, UiTheme.Commercial, UiText.Commercial),
                CellType.Industrial => (icon, UiTheme.Industrial, UiText.Industrial),
                CellType.School => (icon, UiTheme.Education, UiText.Education),
                CellType.CivicService when cell.Model == BuildingModel.BusStop => (icon, UiTheme.MapTeal, UiText.BusTransit),
                CellType.CivicService => (icon, UiTheme.Services, UiText.Services),
                CellType.PowerPlant => (icon, UiTheme.Utilities, UiText.Utilities),
                _ => (icon, UiTheme.TextSoft, "")
            };
        }

        private void AppendUtilityDiagnosis(System.Text.StringBuilder body, int x, int z, ResidentialGrowthStatus growth)
        {
            ZoneStatus status = _city.GetZoneStatus(x, z);
            if (status is ZoneStatus.NotZoned or ZoneStatus.NeedsRoad or ZoneStatus.DevelopedWithoutRoad) return;
            if (growth is not (ResidentialGrowthStatus.NoPowerSource or ResidentialGrowthStatus.PowerCapacity) &&
                !_city.HasPowerSupply(x, z)) Add(UtilityKind.Power);
            if (growth != ResidentialGrowthStatus.NeedsWater && !_city.HasWater(x, z)) Add(UtilityKind.Water);
            if (!_city.HasSewage(x, z)) Add(UtilityKind.Sewage);

            void Add(UtilityKind kind) => body.Append(FactLine(
                UiText.UtilityNetworkShortage(kind, _city.HasSupplierOnNetwork(x, z, kind)))).Append('\n');
        }

        private static void AppendBuildingDiagnosis(System.Text.StringBuilder body, BuildingInspection facts, bool residential,
            ResidentialGrowthStatus growth)
        {
            if (facts.Growth == BuildingGrowth.Upgrade)
                Add(UiText.InspectionUpgrade(facts.Level + 1, facts.Blocker == GrowthBlocker.None));
            else if (facts.Growth == BuildingGrowth.Construction)
                Add(UiText.InspectionConstruction(facts.ConstructionStep, CitySimulation.ZoneConstructionDuration,
                    facts.Blocker != GrowthBlocker.None));
            else if (growth == ResidentialGrowthStatus.None && facts.Growth == BuildingGrowth.Development &&
                facts.Blocker == GrowthBlocker.None)
                Add(UiText.InspectionWaitingForBuilding);

            string issue = growth == ResidentialGrowthStatus.Building ? null :
                growth != ResidentialGrowthStatus.None ? UiText.ResidentialGrowthLabel(growth) : facts.Blocker switch
            {
                GrowthBlocker.Road => UiText.InspectionMissingRoad,
                GrowthBlocker.Power => UiText.InspectionMissingPower,
                GrowthBlocker.Water => UiText.InspectionMissingWater,
                GrowthBlocker.Sewage => UiText.InspectionMissingSewage,
                GrowthBlocker.Garbage => UiText.InspectionMissingGarbage,
                GrowthBlocker.Demand => UiText.InspectionMissingDemand,
                GrowthBlocker.Qualifications => UiText.OfficeNeedsGraduates,
                GrowthBlocker.Services => UiText.InspectionServices(facts.Services, facts.Level),
                GrowthBlocker.LandValue => UiText.InspectionLandValue(facts.LandValue, facts.RequiredLandValue),
                _ => null
            };
            if (issue != null) Add(issue);

            if (facts.StaffingPending) Add(UiText.InspectionStaffPending);
            else if (facts.JobCapacity > 0)
            {
                Add(UiText.InspectionStaff(facts.EstimatedStaff, facts.JobCapacity));
                if (facts.MatchedJobs < facts.JobCapacity)
                    Add(UiText.InspectionUnmatchedJobs(facts.JobCapacity - facts.MatchedJobs));
                if (facts.EstimatedStaff < facts.MatchedJobs)
                    Add(UiText.InspectionQualificationShortage(facts.MatchedJobs - facts.EstimatedStaff, facts.Education));
            }

            AddTransit(NearbyTransit.Bus);
            AddTransit(NearbyTransit.Metro);
            AddTransit(NearbyTransit.PassengerRail);

            void AddTransit(NearbyTransit mode)
            {
                if ((facts.Stops & mode) != 0)
                    Add(UiText.InspectionTransitService(mode, (facts.ActiveService & mode) != 0,
                        residential, (facts.DirectServiceToJobs & mode) != 0));
            }

            void Add(string text) => body.Append(FactLine(text)).Append('\n');
        }

        // Problems read red, healthy states green, everything else stays neutral.
        private static string FactLine(string fact)
        {
            if (fact.StartsWith("Thiếu") || fact.StartsWith("Cần") || fact.StartsWith("Mất") ||
                fact.StartsWith("Kẹt") || fact.StartsWith("Chưa") || fact == UiText.CannotShipCargo)
                return $"<color=#{ColorUtility.ToHtmlStringRGB(UiTheme.AlertText)}>• {fact}</color>";
            if (fact.StartsWith("Đang hoạt động") || fact.StartsWith("Đã phát triển"))
                return $"<color=#7fe0a0>• {fact}</color>";
            return "• " + fact;
        }

        private IEnumerator SlideInfoView(bool open)
        {
            float width = _activeInfoPanelWidth;
            float shownX = -width * _infoPanel.pivot.x;
            float target = open ? shownX : shownX + width;
            while (_infoPanel.anchoredPosition.x != target)
            {
                Vector2 position = _infoPanel.anchoredPosition;
                position.x = Mathf.MoveTowards(position.x, target, 1600f * Time.unscaledDeltaTime);
                _infoPanel.anchoredPosition = position;
                yield return null;
            }
            if (!open) _infoPanel.gameObject.SetActive(false);
            _infoSlide = null;
        }
    }
}
