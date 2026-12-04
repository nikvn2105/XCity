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

            Button close = CreateIconButton(_infoPanel, UiIcon.Close, "CloseInfo", 20);
            var closeRect = (RectTransform)close.transform;
            closeRect.anchorMin = closeRect.anchorMax = Vector2.one;
            closeRect.offsetMin = new Vector2(-UiTheme.MinTouch - 10, -UiTheme.MinTouch - 10);
            closeRect.offsetMax = new Vector2(-10, -10);
            close.onClick.AddListener(CloseInfoView);

            var divider = BuildDecoration(_infoPanel, "Divider", new Vector2(0, 1), Vector2.one,
                new Vector2(14, -67), new Vector2(-14, -66), UiTheme.Divider);
            divider.raycastTarget = false;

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

            _infoBody = BuildLabel(viewport, "", UiTheme.TinySize + 1, new Vector2(0, 1), Vector2.one,
                Vector2.zero, Vector2.zero, TextAnchor.UpperLeft);
            _infoBody.rectTransform.pivot = new Vector2(0.5f, 1f);
            _infoBody.resizeTextForBestFit = false;
            _infoBody.lineSpacing = 1.32f;
            _infoBody.color = UiTheme.TextSoft;
            _infoBody.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _infoBody.gameObject.SetActive(false);

            scroll.content = _infoBody.rectTransform;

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

        private static bool IsInfoCellInBounds(Vector2Int point) =>
            point.x >= 0 && point.y >= 0 && point.x < GridSize && point.y < GridSize;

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
            if (_worldV2 == null) return;
            _worldV2.Overlay = CityOverlayMode.None;
            _inspectBuildingV2 = _inspectRoadV2 = _inspectZoneV2 = default;
            RefreshInspectorV2();
        }

        private bool HasInfoOverlay => _overlays?.Mode is CityOverlayMode.Traffic or CityOverlayMode.Education or
            CityOverlayMode.Age or CityOverlayMode.FarmSoil or CityOverlayMode.ResidentialGrowth or
            CityOverlayMode.Power or CityOverlayMode.Water or CityOverlayMode.Garbage || _cityRenderer?.InfoViewEnabled == true;

        private bool IsRightRoutePanelOpen =>
            (_busPanel != null && _busPanel.activeSelf) ||
            (_metroPanel != null && _metroPanel.activeSelf) ||
            (_railPanel != null && _railPanel.activeSelf) ||
            (_ferryPanel != null && _ferryPanel.activeSelf) ||
            (_railOrderPanel != null && _railOrderPanel.activeSelf) ||
            (_containerYardChoicePanel != null && _containerYardChoicePanel.activeSelf);

        private void RefreshInfoViewHUD()
        {
            if (_infoPanel != null && _worldV2 != null) RefreshInspectorV2();
        }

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

        // Problems read red, healthy states green, everything else stays neutral.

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
