using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UIElements;
using LegacyButton = UnityEngine.UI.Button;
using XButton = UnityEngine.UIElements.Button;
using XImage = UnityEngine.UIElements.Image;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const float MinCamDistance = 7f;
        private const float MaxCamDistance = 2800f;

        private const float InfoFocusDistance = 40f;
        private Glass _infoPanel;
        private Label _infoTitle, _infoSubtitle, _infoBody, _infoCapacity, _infoFleet;
        private Label _infoWater, _infoPower, _infoRoad;
        private VisualElement _infoServices;
        private XImage _infoBadge;
#if XCITY_CAPTURE_PREVIEW
        private XButton _infoClose;
#endif
        private Label _infoGlyph;
        private Progress _infoUsage;
        private bool _infoOpen;
        private LineRenderer _inspectedOutline, _inspectedHalo;

        private void UpdateAtmosphereRanges()
        {
            float distance = _driverView ? MinCamDistance : _camDistance + Mathf.Max(0, _appliedCameraHeight);
            float extent = _worldV2?.City.Terrain.WorldSize ?? 2048;
            float horizon = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(70, extent * .5f, distance));
            float farClip = Mathf.Lerp(Mathf.Max(320, distance * 2 + 220), distance + extent * 1.45f, horizon);
            float fogEnd = Mathf.Lerp(Mathf.Max(265, distance * 2.5f), distance + extent, horizon);
            float fogStart = Mathf.Lerp(Mathf.Max(120, distance * 1.48f), distance * .8f, horizon);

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

            _infoPanel = XUi.Panel();
            _infoPanel.AddToClassList("x-inspector");
            var header = HudBox("x-inspector__header");
            var artwork = HudBox("x-inspector__art");
            _infoBadge = new XImage { pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.ScaleToFit };
            _infoBadge.AddToClassList("x-inspector__picture");
            _infoGlyph = HudIcon(UiIcon.Info, "x-inspector__glyph");
            artwork.Add(_infoBadge);
            artwork.Add(_infoGlyph);
            header.Add(artwork);
            var heading = HudBox("x-inspector__heading");
            heading.Add(_infoTitle = HudText("", XUi.Title, "x-inspector__wrap"));
            heading.Add(_infoSubtitle = HudText("", XUi.Secondary, "x-inspector__wrap"));
            header.Add(heading);
            var close = XUi.IconButton(UiIcon.Close, CloseInfoView);
            close.tooltip = UiText.Cancel;
            close.AddToClassList("x-inspector__close");
            header.Add(close);
#if XCITY_CAPTURE_PREVIEW
            _infoClose = close;
#endif
            _infoPanel.Add(header);

            var content = new ScrollView(ScrollViewMode.Vertical);
            content.AddToClassList("x-inspector__scroll");
            content.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            content.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            _infoPanel.Add(content);
            content.Add(_infoCapacity = HudText("", XUi.Caption, "x-inspector__wrap"));
            content.Add(_infoUsage = new Progress(0f) { pickingMode = PickingMode.Ignore });
            content.Add(_infoServices = HudBox("x-inspector__status"));
            _infoServices.Add(_infoPower = XUi.Chip(UiText.InspectorElectricity, ChipKind.Good));
            _infoServices.Add(_infoWater = XUi.Chip(UiText.InspectorWater, ChipKind.Good));
            _infoServices.Add(_infoRoad = XUi.Chip(UiText.InspectorRoad, ChipKind.Good));
            content.Add(_infoFleet = HudText("", XUi.Body, "x-inspector__wrap"));
            content.Add(_infoBody = HudText("", XUi.Body, "x-inspector__wrap"));
            _entityActionV2 = XUi.Button(UiText.UiKitApply, BeginEntityActionV2, ButtonKind.Primary);
            content.Add(_entityActionV2);
            SetupEntityControlsV2(content);
            SetShown(_infoPanel, false);
            _hud.Add(_infoPanel);
            RefreshInfoViewHUD();
        }

        private void RefreshInspectorBuilding(BuildingEntity building, int occupied, int capacity, string metric)
        {
            var image = building.Id.IsValid ? FindBuildArt("model/" + (int)building.Model) : default;
            image.Show(_infoBadge);
            SetShown(_infoGlyph, image.Texture == null);
            SetShown(_infoServices, building.Id.IsValid);
            RefreshChip(_infoPower, building.Powered, UiText.InspectorElectricity, UiText.InspectionMissingPower);
            RefreshChip(_infoWater, building.Watered && !building.DirtyWater, UiText.InspectorWater,
                building.DirtyWater ? UiText.UtilityDiagnosis(UtilityIssue.PollutedWater) : UiText.InspectionMissingWater);
            bool road = building.ParentBuildingId.IsValid || !BuildingManagerV2.NeedsRoad(building.Model) || building.NetworkId != 0;
            RefreshChip(_infoRoad, road, UiText.InspectorRoad, UiText.InspectionMissingRoad);
            SetShown(_infoCapacity, capacity > 0);
            SetShown(_infoUsage, capacity > 0);
            if (capacity > 0)
            {
                _infoCapacity.text = UiText.InspectorCapacity(metric, occupied, capacity);
                _infoUsage.Value = (float)occupied / capacity;
            }

            int fleet = _worldV2.Emergency?.FleetSize(building.Id) ?? 0;
            SetShown(_infoFleet, fleet > 0);
            if (fleet > 0)
                _infoFleet.text = UiText.EmergencyFleet(fleet, _worldV2.Emergency.Deployed(building.Id), _worldV2.Emergency.Notice(building.Id));

            static void RefreshChip(Label chip, bool good, string present, string missing)
            {
                chip.text = good ? present : missing;
                chip.EnableInClassList("x-chip--good", good);
                chip.EnableInClassList("x-chip--warning", !good);
            }
        }

        private void UpdateInspectedOutline(bool visible, BuildingEntity building)
        {
            if (!visible || !building.Id.IsValid)
            {
                if (_inspectedOutline != null) _inspectedOutline.enabled = _inspectedHalo.enabled = false;
                return;
            }
            if (_inspectedOutline == null)
            {
                _inspectedHalo = MakeOutline("Selected building halo", new Color(.235f, .812f, .753f, .22f));
                _inspectedOutline = MakeOutline("Selected building", new Color(.235f, .812f, .753f));
            }
            System.Span<Vec2> corners = stackalloc Vec2[4];
            building.Footprint.GetCorners(corners);
            for (int i = 0; i < 4; i++)
            {
                Vec2 point = corners[i];
                float y = _worldV2.City.Terrain.SampleHeight(point.X, point.Z) + .12f;
                _inspectedOutline.SetPosition(i, new Vector3(point.X, y + .02f, point.Z));
                _inspectedHalo.SetPosition(i, new Vector3(point.X, y, point.Z));
            }
            _inspectedOutline.enabled = _inspectedHalo.enabled = true;
        }

        private LineRenderer MakeOutline(string label, Color tint)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = ReviewGuideMaterialV2;
            line.startColor = line.endColor = tint;
            line.loop = true;
            line.positionCount = 4;
            line.numCornerVertices = 2;
            return line;
        }

        private void SyncInspectedOutlineWidth()
        {
            if (_inspectedOutline == null || !_inspectedOutline.enabled) return;
            float distance = Mathf.Max(1f, Vector3.Dot(_inspectedOutline.GetPosition(0) - _cam.transform.position, _cam.transform.forward));
            float unitsPerPoint = 2f * distance * Mathf.Tan(_cam.fieldOfView * Mathf.Deg2Rad * .5f) * _ui.PixelsPerUnit / Screen.height;
            _inspectedOutline.widthMultiplier = 2f * unitsPerPoint;
            _inspectedHalo.widthMultiplier = 7f * unitsPerPoint;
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

        private static LegacyButton AddInspectorButton(Transform content, string name, System.Action action, out Text text)
        {
            var button = CreateUiSecondaryButton(content, "", () => action());
            button.name = name;
            text = UiButtonCaption(button);
            text.alignment = TextAnchor.MiddleLeft;
            text.supportRichText = false;
            return button;
        }

        private void CloseInfoView()
        {
            if (_worldV2 == null) return;
            _pinnedV2 = default;
            ApplyMapOverlay(CityOverlayMode.None);
            _inspectBuildingV2 = _inspectRoadV2 = _inspectZoneV2 = _inspectDistrictV2 = _inspectSignalNodeV2 = default;
            _inspectBusStopV2 = default;
            RefreshInspectorV2();
        }

        private void RefreshInfoViewHUD()
        {
            if (_infoPanel != null && _worldV2 != null) RefreshInspectorV2();
        }

    }
}
