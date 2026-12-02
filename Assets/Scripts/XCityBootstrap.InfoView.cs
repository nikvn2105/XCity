using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const float MinCamDistance = 7f;
        private const float MaxCamDistance = 2800f;

        private const float InfoPanelWidth = 290f;
        private const float InfoActionMargin = 12f;
        private const float InfoDemolitionSeconds = 3f;
        private const float InfoFocusDistance = 40f;
        private const float InfoFocusSeconds = 0.38f;
        private static readonly Color InfoDemolitionTint = UiTheme.HudInset;
        private RectTransform _infoPanel;
        private RectTransform _infoClip;
        private Text _infoBody;
        private Text _infoTitle;
        private Text _infoSubtitle, _infoPolicies;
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
                UiTheme.Panel);
            UiTheme.Glass(panel.GetComponent<Image>());
            _infoPanel = (RectTransform)panel.transform;
            _infoPanel.anchoredPosition += new Vector2(InfoPanelWidth, 0);

            _infoBadge = BuildDecoration(_infoPanel, "Badge", new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(14, -54), new Vector2(54, -14), UiTheme.Button);
            UiTheme.Round(_infoBadge, 10f, outline: false);
            _infoGlyph = BuildLabel(_infoBadge.transform, "", 24, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _infoGlyph.font = UiTheme.IconFont;
            _infoGlyph.resizeTextForBestFit = false;

            _infoTitle = BuildLabel(_infoPanel, UiText.InfoTitle, UiTheme.BodySize, new Vector2(0, 1), Vector2.one,
                new Vector2(64, -39), new Vector2(-58, -10), TextAnchor.MiddleLeft);
            _infoTitle.fontStyle = FontStyle.Bold;
            _infoSubtitle = BuildLabel(_infoPanel, "", UiTheme.TinySize - 1, new Vector2(0, 1), Vector2.one,
                new Vector2(64, -56), new Vector2(-58, -39), TextAnchor.MiddleLeft);
            _infoSubtitle.color = UiTheme.TextMuted;

            Button close = CreateIconButton(_infoPanel, UiIcon.Close, "CloseInfo", 20);
            var closeRect = (RectTransform)close.transform;
            closeRect.anchorMin = closeRect.anchorMax = Vector2.one;
            closeRect.offsetMin = new Vector2(-UiTheme.MinTouch - 10, -UiTheme.MinTouch - 10);
            closeRect.offsetMax = new Vector2(-10, -10);
            close.onClick.AddListener(CloseInfoView);

            var divider = BuildDecoration(_infoPanel, "Divider", new Vector2(0, 1), Vector2.one,
                new Vector2(14, -67), new Vector2(-14, -66), UiTheme.Divider);
            divider.raycastTarget = false;

            _infoPolicies = BuildLabel(_infoPanel, "", UiTheme.TinySize, new Vector2(0, 1), Vector2.one,
                new Vector2(14f, -100f), new Vector2(-14f, -69f), TextAnchor.MiddleLeft);
            _infoPolicies.color = UiTheme.TextSoft;
            _infoPolicies.gameObject.SetActive(false);

            var scrollArea = BuildDecoration(_infoPanel, "InfoScroll", Vector2.zero, Vector2.one,
                new Vector2(14, 12), new Vector2(-14, -74), Color.clear);
            scrollArea.raycastTarget = true;
            var viewport = _infoViewport = scrollArea.rectTransform;
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = _infoScroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            _infoBody = BuildLabel(viewport, "", UiTheme.TinySize + 1, new Vector2(0, 1), Vector2.one,
                Vector2.zero, Vector2.zero, TextAnchor.UpperLeft);
            _infoBody.rectTransform.pivot = new Vector2(0.5f, 1f);
            _infoBody.resizeTextForBestFit = false;
            _infoBody.lineSpacing = 1.32f;
            _infoBody.color = UiTheme.TextSoft;
            _infoBody.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = _infoBody.rectTransform;
            SetupInfoActions();
            SetupUtilityOutputControls();
            SetupFarmDeliveryAction();

            _infoPanel.gameObject.SetActive(false);
            RefreshInfoViewHUD();
        }

        private RectTransform CreateInspectorContent(string name) => CreateInspectorContent(_infoViewport, name);

        private static RectTransform CreateInspectorContent(Transform parent, string name)
        {
            var content = BuildRect(parent, name, new Vector2(0, 1), Vector2.one, Vector2.zero, Vector2.zero);
            content.pivot = new Vector2(.5f, 1f);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.spacing = 5f;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return content;
        }

        private static Text AddInspectorText(Transform content)
        {
            var text = BuildLabel(content, "", UiTheme.TinySize + 1, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, TextAnchor.UpperLeft);
            text.resizeTextForBestFit = false;
            text.color = UiTheme.TextSoft;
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
            var row = BuildRect(_infoPanel, "InfoActions", Vector2.zero, new Vector2(1, 0),
                new Vector2(InfoActionMargin, InfoActionMargin),
                new Vector2(-InfoActionMargin, InfoActionMargin + UiTheme.MinTouch));
            _infoActions = row.gameObject;
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            layout.spacing = 8f;

            var focus = AddInfoAction(row, "FocusCell", UiIcon.Eye, UiText.FocusInspectedCell, UiTheme.Button,
                out _, out _);
            var focusSize = focus.gameObject.GetComponent<LayoutElement>();
            focusSize.preferredWidth = 96f;
            focusSize.flexibleWidth = 0f;
            focus.onClick.AddListener(FocusInspectedCell);

            _infoDemolish = AddInfoAction(row, "DemolishCell", UiIcon.Delete, UiText.Bulldoze, InfoDemolitionTint,
                out _infoDemolishLabel, out _infoDemolishIcon);
            _infoDemolish.gameObject.GetComponent<LayoutElement>().flexibleWidth = 1f;
            _infoDemolishIcon.color = UiTheme.AlertText;
            _infoDemolish.onClick.AddListener(DemolishInspectedCell);

            _infoSchoolWing = AddInfoAction(row, "SchoolWing", UiIcon.ExpandMore, UiText.SchoolWingButton, UiTheme.Button,
                out _, out _);
            _infoSchoolWing.gameObject.GetComponent<LayoutElement>().preferredWidth = 104f;
            _infoSchoolWing.onClick.AddListener(BeginSchoolWingPlacement);
            _infoFarmFields = AddInfoAction(row, "FarmFields", UiIcon.ExpandMore, UiText.FarmExpand, UiTheme.Button,
                out _, out _);
            _infoFarmFields.gameObject.GetComponent<LayoutElement>().preferredWidth = 124f;
            _infoFarmFields.onClick.AddListener(BeginFarmPlacement);
            _infoBuyRailTrain = AddInfoAction(row, "BuyRailTrain", UiIcon.Layers, UiText.RailBuy, UiTheme.Button,
                out _, out _);
            _infoBuyRailTrain.gameObject.GetComponent<LayoutElement>().preferredWidth = 106f;
            _infoBuyRailTrain.onClick.AddListener(OpenRailPurchase);
            _infoOverpassLayer = AddInspectorButton(_infoPanel, "OverpassLayer", ToggleInspectedOverpassLayer,
                out _infoOverpassLayerLabel);
            float layerBottom = InfoActionMargin + UiTheme.MinTouch + 6f;
            var layerRect = (RectTransform)_infoOverpassLayer.transform;
            layerRect.anchorMax = new Vector2(1f, 0f);
            layerRect.offsetMin = new Vector2(InfoActionMargin, layerBottom);
            layerRect.offsetMax = new Vector2(-InfoActionMargin, layerBottom + UiTheme.MinTouch);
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
            float bottom = InfoActionMargin + UiTheme.MinTouch + 6f;
            var row = BuildRect(_infoPanel, "UtilityOutput", Vector2.zero, new Vector2(1, 0),
                new Vector2(InfoActionMargin, bottom), new Vector2(-InfoActionMargin, bottom + UiTheme.MinTouch + 10f));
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

            _infoUtilityModule = AddInspectorButton(_infoPanel, "UtilityModule", InstallInspectedUtilityModule,
                out _infoUtilityModuleLabel);
            var moduleRect = (RectTransform)_infoUtilityModule.transform;
            float moduleBottom = bottom + UiTheme.MinTouch + 16f;
            moduleRect.anchorMax = new Vector2(1f, 0f);
            moduleRect.offsetMin = new Vector2(InfoActionMargin, moduleBottom);
            moduleRect.offsetMax = new Vector2(-InfoActionMargin, moduleBottom + UiTheme.MinTouch);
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
            point = _inspectedCell.GetValueOrDefault();
            return ViewingMap && _inspectedCell.HasValue && IsInfoCellInBounds(point) &&
                _city.GetCell(point.x, point.y).Type != CellType.Empty;
        }

        private void RefreshInfoActions()
        {
            bool show = TryGetInfoActionCell(out Vector2Int point);
            // A bridge over water is itself a demolishable object. Bare water has no action.
            bool demolish = show && QuoteInspectedDemolition(point, out _, out _);
            if (_infoDemolition.HasValue && (!demolish || _infoDemolition.Value.Cell != point ||
                Time.unscaledTime >= _infoDemolitionUntil))
                ResetInfoDemolition();

            _infoActions.SetActive(show);
            int station = show ? _city.ResolveRailStation(CitySimulation.CellIndex(point.x, point.y)) : -1;
            _infoBuyRailTrain.gameObject.SetActive(station >= 0);
            if (_railOrderStation >= 0 && _railOrderStation != station) CloseRailPurchase();
            else RefreshRailPurchase();
            _infoDemolish.gameObject.SetActive(demolish);
            CityCell cell = show ? _city.GetCell(point.x, point.y) : default;
            _infoSchoolWing.gameObject.SetActive(show && cell.Type == CellType.School && !cell.HasSchoolWing);
            _infoSchoolWing.interactable = !_city.IsBankrupt;
            int farmAnchor = show ? _city.BuildingAnchorIndex(point.x, point.y) : 0;
            CityCell inspected = show ? _city.GetCell(farmAnchor / GridSize, farmAnchor % GridSize) : default;
            bool utility = UtilityCatalog.Kind(inspected) != UtilityKind.None;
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
            bool farm = show && CitySimulation.IsFarm(_city.GetCell(farmAnchor / GridSize, farmAnchor % GridSize).Model);
            _infoFarmFields.gameObject.SetActive(farm);
            _infoFarmFields.interactable = farm && !_city.IsBankrupt &&
                _city.FarmFieldsAt(farmAnchor).Count < CitySimulation.MaxFarmFields;
            bool deliveries = show && _city.TryGetFarmDeliveryEndpoint(farmAnchor, out _);
            _infoFarmDelivery.gameObject.SetActive(deliveries);
            float footer = InfoActionMargin + UiTheme.MinTouch + 8f;
            bool stacked = show && (_city.TryGetAvenueOverpassProfile(point.x, point.y, out _) ||
                cell.OverpassAxis != RoadConnections.None && !cell.IsBridge);
            _infoOverpassLayer.gameObject.SetActive(stacked);
            if (stacked)
                _infoOverpassLayerLabel.text = _inspectedOverpassUpper ? UiText.OverpassSelectLower : UiText.OverpassSelectUpper;
            if (deliveries || stacked) footer += UiTheme.MinTouch + 6f;
            if (utility) footer += UiTheme.MinTouch + 16f;
            if (showModule) footer += UiTheme.MinTouch + 6f;
            _infoViewport.offsetMin = new Vector2(14, show ? footer : 12f);
        }

        private void FocusInspectedCell()
        {
            if (!TryGetInfoActionCell(out Vector2Int point)) return;
            ResetInfoDemolition();
            BeginCameraFlight(point, requireInspection: true);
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
            // Give touch input a chance to cancel the flight before applying each camera step.
            while (true)
            {
                yield return null;
                if (!ViewingMap || (requireInspection && _inspectedCell != cell) || _isDragging ||
                    _cameraHeightStick.IsHeld ||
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
            if (!_buildViewOnly)
            {
                CancelSchoolWingPlacement();
                CancelFarmPlacement();
            }
            _inspectedCell = null;
            if (_cityRenderer.InfoViewEnabled || _overlays.Mode is CityOverlayMode.Traffic or CityOverlayMode.Education or
                CityOverlayMode.FarmSoil or CityOverlayMode.ResidentialGrowth)
                SetBuildBarOverlay(CityOverlayMode.None);
            else RefreshHUD();
        }

        private void RefreshInfoViewHUD()
        {
            if (_infoPanel == null) return;
            if (_farmDeliveryInspection.IsOpen && RefreshFarmDeliveryInspector()) return;
            RefreshInfoActions();
            bool traffic = _overlays != null && _overlays.Mode == CityOverlayMode.Traffic;
            bool trafficInspector = RefreshTrafficInspector(traffic);
            bool inspecting = !trafficInspector && ViewingMap && _inspectedCell.HasValue &&
                IsInfoCellInBounds(_inspectedCell.Value);
            RefreshInfoPolicies(inspecting ? _inspectedCell : null);
            bool education = _overlays != null && _overlays.Mode == CityOverlayMode.Education;
            bool soils = _overlays != null && _overlays.Mode == CityOverlayMode.FarmSoil;
            bool water = _overlays != null && _overlays.Mode == CityOverlayMode.Water;
            bool residentialGrowthMap = _overlays != null && _overlays.Mode == CityOverlayMode.ResidentialGrowth;
            bool showLegend = traffic || education || soils || water || residentialGrowthMap ||
                (_cityRenderer != null && _cityRenderer.InfoViewEnabled);
            bool show = inspecting || showLegend;
            if (trafficInspector)
            {
                _infoTitle.text = UiText.Traffic;
                _infoSubtitle.text = UiText.TrafficSelectedRoad(_trafficRoad / GridSize, _trafficRoad % GridSize);
                _infoGlyph.text = UiIcon.Road;
                _infoGlyph.color = UiTheme.MapTeal;
                _infoBadge.color = new Color(UiTheme.MapTeal.r, UiTheme.MapTeal.g, UiTheme.MapTeal.b, 0.16f);
                _infoCell = null;
            }
            else if (show)
            {
                Vector2Int? cell = inspecting ? _inspectedCell : null;
                BuildingInspection diagnosis = inspecting ? _city.InspectBuilding(cell.Value.x, cell.Value.y) : default;
                // The inspection hint is "Name · fact · fact …": the name heads the panel, each fact gets a line.
                string[] parts = inspecting
                    ? GetInspectionHint(hideGrowthStatus: diagnosis.Growth != BuildingGrowth.None).Split(" · ")
                    : new[] { traffic ? UiText.Traffic : education ? UiText.Education : soils ? UiText.FarmSoils :
                        water ? UiText.Utilities : residentialGrowthMap ? UiText.ResidentialGrowthMap : UiText.Happiness };
                string title = parts[0];
                if (_infoTitle.text != title || _infoCell != cell)
                    _infoBody.rectTransform.anchoredPosition = Vector2.zero;
                _infoCell = cell;
                _infoTitle.text = title;

                int anchor = inspecting ? _city.BuildingAnchorIndex(cell.Value.x, cell.Value.y) : 0;
                CityCell inspected = inspecting ? _city.GetCell(anchor / GridSize, anchor % GridSize) : default;
                (string icon, Color accent, string kind) = inspecting
                    ? DescribeCell(inspected)
                    : (traffic ? UiIcon.Road : education ? UiIcon.School : residentialGrowthMap ? UiIcon.Home : UiIcon.Smile,
                        UiTheme.MapTeal, "");
                _infoGlyph.text = icon;
                _infoGlyph.color = accent;
                _infoBadge.color = new Color(accent.r, accent.g, accent.b, 0.16f);
                _infoSubtitle.text = kind == title ? "" : kind;

                var body = new System.Text.StringBuilder();
                bool residential = inspected.Type == CellType.Residential;
                ResidentialGrowthStatus growth = residential && inspected.Level == 0
                    ? _city.GetResidentialGrowthStatus(anchor / GridSize, anchor % GridSize)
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
                    AppendUtilityDiagnosis(body, anchor / GridSize, anchor % GridSize, growth);
                for (int i = 1; i < parts.Length; i++)
                    body.Append(FactLine(parts[i])).Append('\n');
                if (inspecting)
                {
                    int districtId = _city.LotDistrictAt(cell.Value.x, cell.Value.y);
                    string name = _city.GetDistrict(districtId).name ?? UiText.DistrictUnassigned;
                    // The info body also contains rich text for status colors.
                    body.Append(FactLine(UiText.DistrictFact(name.Replace('<', '‹').Replace('>', '›')))).Append('\n');
                }
                if (water && inspecting && cell.HasValue)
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
                if (!inspecting || showLegend)
                {
                    if (body.Length > 0) body.Append('\n');
                    if (education)
                    {
                        for (int i = 0; i < UiText.HomeEducationLevels.Length; i++)
                        {
                            var color = i == 0 ? UiTheme.EducationNone :
                                i == 1 ? UiTheme.EducationSecondary : UiTheme.EducationUniversity;
                            body.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(color)).Append(">• ")
                                .Append(UiText.HomeEducationLevels[i]).Append("</color>\n");
                        }
                    }
                    else if (residentialGrowthMap)
                    {
                        for (var status = ResidentialGrowthStatus.NeedsRoad; status <= ResidentialGrowthStatus.Building; status++)
                        {
                            Color32 color = CityOverlaySystem.ResidentialGrowthColor(status);
                            body.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(color)).Append(">■</color> ")
                                .Append(UiText.ResidentialGrowthLabel(status)).Append('\n');
                        }
                    }
                    else if (water)
                    {
                        var power = _city.PowerNetworkTotals();
                        var waterUsage = _city.WaterNetworkTotals();
                        body.Append(UiText.UtilityWholeCity).Append('\n');
                        body.Append(UiText.UtilityNetworkSummary(power.Used, power.Capacity, waterUsage.CleanUsed,
                            waterUsage.CleanCapacity, waterUsage.SewageUsed, waterUsage.SewageCapacity));
                    }
                    else body.Append(traffic ? UiText.TrafficTapRoad + "\n\n" + UiText.TrafficLegend : soils ? UiText.FarmSoilLegend : UiText.OverlayLegend);
                }
                _infoBody.text = body.ToString().TrimEnd('\n');
            }

            if (show == _infoOpen) return;
            _infoOpen = show;
            if (_infoSlide != null) StopCoroutine(_infoSlide);
            if (show) _infoPanel.gameObject.SetActive(true);
            _infoSlide = StartCoroutine(SlideInfoView(show));
        }

        private void RefreshInfoPolicies(Vector2Int? cell)
        {
            if (_infoPolicyCell == cell && _infoPolicyVersion == _city.PolicyVersion &&
                _infoPolicyDistrictVersion == _city.DistrictVersion) return;
            _infoPolicyCell = cell;
            _infoPolicyVersion = _city.PolicyVersion;
            _infoPolicyDistrictVersion = _city.DistrictVersion;

            string label = cell.HasValue ? UiText.TilePolicies(_city.PolicyAt(cell.Value.x, cell.Value.y)) : "";
            bool visible = label.Length != 0;
            _infoPolicies.text = label;
            _infoPolicies.gameObject.SetActive(visible);
            _infoViewport.offsetMax = new Vector2(_infoViewport.offsetMax.x, visible ? -104f : -74f);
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
            float shownX = -InfoPanelWidth * _infoPanel.pivot.x;
            float target = open ? shownX : shownX + InfoPanelWidth;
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
