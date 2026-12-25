using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;
using XButton = UnityEngine.UIElements.Button;
using XImage = UnityEngine.UIElements.Image;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const float MinCamDistance = 7f;
        private float CameraWorldSpan => _worldV2?.City.Terrain.WorldSize ?? GridSize * CellSize;
        private float MaxCamDistance => Mathf.Max(2800f, CameraWorldSpan * .86f);

        private const float InfoFocusDistance = 40f;
        private Glass _infoPanel;
        private XButton _infoExpandHandle, _infoCollapseHandle, _infoMore, _infoRemove, _infoCleanupV2;
        private Label _infoTitle, _infoSubtitle, _infoBody, _infoCapacity, _infoFleet, _infoStatusHelp, _infoNoUpgrades;
        private Label _homeHappinessServices, _homeHappinessPenalties;
        private XButton _infoMove, _infoDuplicate;
        private Label _infoTransferReason;
        private VisualElement _infoMenu, _infoTabs, _infoMetrics, _infoRoadConfiguration;
        private ScrollView _infoScroll;
        private readonly VisualElement[] _infoPages = new VisualElement[3];
        private readonly XButton[] _infoTabButtons = new XButton[3];
        private readonly (Label Name, Label Value)[] _infoMetricRows = new (Label, Label)[6];
        private readonly XButton[] _infoStatusButtons = new XButton[5];
        private readonly string[] _infoWarnings = new string[5];
        private int _infoTab, _infoStatusFocus = -1;
        private bool _infoCollapsed;
        private (V2.EntityId Building, V2.EntityId Road, V2.EntityId Zone, V2.EntityId District, V2.EntityId Stop) _infoSelection;
        private VisualElement _infoServices, _infoCoverageBox, _infoCoverageChips, _infoRoadFeatures;
        private Label _covHealth, _covEducation, _covFire, _covPolice, _covPark;
        private Label _roadChipParking, _roadChipBusLane, _roadChipBusBay, _roadChipOpenMedian, _roadChipNoLeftTurn, _roadChipSignal;
        private VisualElement _overviewRoot, _overviewTraffic, _overviewCity;
        private UtilityOverviewRow _ovPower, _ovWater, _ovSewage, _ovGarbage;
        private Label _ovTrafficFlow, _ovVehicles, _ovCongested, _ovTransit;
        private Label _ovHousing, _ovJobs, _ovHappiness, _ovHappinessServices, _ovHappinessPenalties, _ovDemographics, _ovTopNeed;
        private Label _ovEconomy, _ovTourism, _ovTopExpense;
        private Label _ovWeather, _ovMusic;
        private XImage _infoBadge;
#if XCITY_CAPTURE_PREVIEW
        private XButton _infoClose;
#endif
        private Label _infoGlyph;
        private Progress _infoUsage;
        private bool _infoOpen;
        private bool _overviewOpen;
        private LineRenderer _inspectedOutline, _inspectedHalo;
        private readonly List<V2.EntityId> _inspectorScratchIds = new List<V2.EntityId>(128);
        private readonly StringBuilder _inspectorSb = new StringBuilder(192);
        private int _infoMetricCount;

        private sealed class UtilityOverviewRow
        {
            public XButton Button;
            public Label Ratio;
            public Progress Bar;
            public CityOverlayMode Mode;
        }

        private void UpdateAtmosphereRanges()
        {
            float distance = _driverView ? MinCamDistance : _camDistance + Mathf.Max(0, _appliedCameraHeight);
            float extent = CameraWorldSpan;
            float horizon = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(70, extent * .5f, distance));
            float farClip = Mathf.Lerp(Mathf.Max(320, distance * 2 + 220), distance + extent * 1.42f + 1200f, horizon);
            float fogEnd = Mathf.Lerp(Mathf.Max(265, distance * 2.5f), distance + extent * 1.23f, horizon);
            float fogStart = Mathf.Lerp(Mathf.Max(120, distance * 1.48f), distance + extent * .38f, horizon);

            // Keep fully detailed chunks inside the camera's far plane even at close zoom.
            float detailClip = _detailDistance + V2.RoadRibbonRenderer.ChunkSize;
            farClip = Mathf.Max(farClip, detailClip);
            fogEnd = Mathf.Max(fogEnd, detailClip);
#if XCITY_CAPTURE_PREVIEW
            if (_demoTrailerStep > 0f)
            {
                farClip = Mathf.Max(farClip, V2.RoadRibbonRenderer.TrailerOverviewExit + V2.RoadRibbonRenderer.ChunkSize);
                fogStart = Mathf.Max(fogStart, 1750f);
                fogEnd = Mathf.Max(fogEnd, farClip);
            }
#endif
            float mist = _graphicsLevel > 0 && _weather != null ? _weather.Visual.Mist : 0f;
            RenderSettings.fogStartDistance = Mathf.Lerp(Mathf.Min(fogStart, fogEnd - 20f), 8f, mist);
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

            _infoExpandHandle = XUi.IconButton(UiIcon.ChevronLeft, OpenCityOverviewPanel);
            _infoExpandHandle.name = "inspector-expand";
            _infoExpandHandle.AddToClassList("x-inspector-tab");
            _infoExpandHandle.AddToClassList("x-inspector-tab--open");
            _infoExpandHandle.tooltip = UiText.OverviewOpenTooltip;
            _hud.Add(_infoExpandHandle);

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
            _infoMore = InspectorIconButton(UiIcon.More, UiText.InspectorMoreActions, "inspector-more", () =>
            {
                CloseInspectorDemolitionV2();
                SetShown(_infoMenu, !Shown(_infoMenu));
            });
            header.Add(_infoMore);
            _infoCollapseHandle = InspectorIconButton(UiIcon.ChevronRight, UiText.OverviewCloseTooltip,
                "inspector-collapse", () =>
                {
                    _infoCollapsed = true;
                    RefreshInspectorV2();
                });
            header.Add(_infoCollapseHandle);
#if XCITY_CAPTURE_PREVIEW
            _infoClose = _infoCollapseHandle;
#endif
            _infoPanel.Add(header);
            _infoMenu = HudBox("x-inspector__menu");
            var actionRow = HudBox("x-inspector__menu-actions");
            _infoMenu.Add(actionRow);
            _infoMove = XUi.Button(UiText.InspectorMoveBuilding, () => StartBuildingTransferV2(move: true), ButtonKind.Secondary);
            _infoMove.name = "inspector-move";
            _infoDuplicate = XUi.Button(UiText.InspectorDuplicateBuilding, () => StartBuildingTransferV2(move: false), ButtonKind.Secondary);
            _infoDuplicate.name = "inspector-duplicate";
            _infoTransferReason = HudText("", XUi.Caption, "x-inspector__wrap");
            actionRow.Add(_infoMove);
            actionRow.Add(_infoDuplicate);
            _infoRemove = XUi.Button(UiText.InspectorDemolish, () =>
            {
                SetShown(_infoMenu, false);
                RemoveInspectedV2();
            }, ButtonKind.Secondary);
            _infoRemove.name = "inspector-demolition-open";
            actionRow.Add(_infoRemove);
            _infoMenu.Add(_infoTransferReason);
            SetShown(_infoMenu, false);
            _infoPanel.Add(_infoMenu);
            SetupInspectorDemolitionV2(_infoPanel);

            _infoServices = HudBox("x-inspector__status");
            AddInspectorStatus(0, UiIcon.Bolt, UiText.InspectorElectricity);
            AddInspectorStatus(1, UiIcon.Water, UiText.InspectorWater);
            AddInspectorStatus(2, UiIcon.Water, UiText.InspectorSewage);
            AddInspectorStatus(3, UiIcon.Delete, UiText.InspectorGarbage);
            AddInspectorStatus(4, UiIcon.Road, UiText.InspectorRoad);
            _infoPanel.Add(_infoServices);
            _infoStatusHelp = HudText("", XUi.Caption, "x-inspector__status-help", "x-inspector__wrap");
            _infoPanel.Add(_infoStatusHelp);

            _infoTabs = HudBox("x-inspector__tabs");
            _infoScroll = CreateHudVerticalScroll("x-inspector__scroll");
            for (int i = 0; i < _infoPages.Length; i++)
            {
                int tab = i;
                _infoTabButtons[i] = XUi.Styled(new XButton(() =>
                {
                    _infoTab = tab;
                    _infoScroll.scrollOffset = Vector2.zero;
                    ShowInspectorPage();
                }) { name = $"inspector-tab-{i}" }, "x-inspector__tab");
                _infoTabs.Add(_infoTabButtons[i]);
                _infoPages[i] = HudBox("x-inspector__page");
                _infoScroll.Add(_infoPages[i]);
            }
            _infoPanel.Add(_infoTabs);
            _infoPanel.Add(_infoScroll);
            var content = _infoPages[0];
            _infoRoadConfiguration = HudBox("x-inspector__configuration");
            _infoPages[1].Add(_infoRoadConfiguration);
            SetupRoadEditV2(_infoRoadConfiguration, content);

            // City Overview Mode root
            SetupOverviewSection(content);

            // Entity Inspector Mode widgets
            _infoCleanupV2 = XUi.Button(UiText.CleanCollapsedBuilding, CleanupCollapsedBuildingV2, ButtonKind.Danger);
            _infoCleanupV2.name = "inspector-cleanup-ruins";
            SetShown(_infoCleanupV2, false);
            content.Add(_infoCleanupV2);
            content.Add(_infoCapacity = HudText("", XUi.Caption, "x-inspector__wrap"));
            content.Add(_infoUsage = XUi.Styled(new Progress(0f) { pickingMode = PickingMode.Ignore }, "x-inspector__meter"));
            _infoMetrics = HudBox("x-inspector__metrics");
            for (int i = 0; i < _infoMetricRows.Length; i++)
            {
                var row = HudBox("x-inspector__metric");
                var name = HudText("", XUi.Caption, "x-inspector__metric-name");
                var value = HudText("", XUi.Caption, "x-inspector__metric-value");
                row.Add(name);
                row.Add(value);
                _infoMetricRows[i] = (name, value);
                _infoMetrics.Add(row);
            }
            content.Add(_infoMetrics);
            content.Add(_homeHappinessServices = CreateHappinessDetail());
            content.Add(_homeHappinessPenalties = CreateHappinessDetail());

            _infoCoverageBox = HudBox("x-inspector__coverage");
            _infoCoverageBox.Add(HudText(UiText.InspectorCoverageHeader, XUi.Caption, "x-inspector__section-title"));
            _infoCoverageChips = HudBox("x-inspector__status");
            _infoCoverageChips.Add(_covHealth = XUi.Chip(UiText.CoverageHealth, ChipKind.Neutral));
            _infoCoverageChips.Add(_covEducation = XUi.Chip(UiText.CoverageEducation, ChipKind.Neutral));
            _infoCoverageChips.Add(_covFire = XUi.Chip(UiText.CoverageFire, ChipKind.Neutral));
            _infoCoverageChips.Add(_covPolice = XUi.Chip(UiText.CoveragePolice, ChipKind.Neutral));
            _infoCoverageChips.Add(_covPark = XUi.Chip(UiText.CoveragePark, ChipKind.Neutral));
            _infoCoverageBox.Add(_infoCoverageChips);
            content.Add(_infoCoverageBox);

            _infoRoadFeatures = HudBox("x-inspector__status");
            _infoRoadFeatures.Add(_roadChipParking = XUi.Chip(UiText.RoadChipCurbParking, ChipKind.Good));
            _infoRoadFeatures.Add(_roadChipBusLane = XUi.Chip(UiText.RoadChipBusLane, ChipKind.Good));
            _infoRoadFeatures.Add(_roadChipBusBay = XUi.Chip(UiText.RoadChipBusBay, ChipKind.Good));
            _infoRoadFeatures.Add(_roadChipOpenMedian = XUi.Chip(UiText.RoadChipOpenMedian, ChipKind.Good));
            _infoRoadFeatures.Add(_roadChipNoLeftTurn = XUi.Chip(UiText.RoadChipNoLeftTurn, ChipKind.Warning));
            _infoRoadFeatures.Add(_roadChipSignal = XUi.Chip(UiText.RoadChipTrafficLight, ChipKind.Good));
            content.Add(_infoRoadFeatures);

            _infoPages[2].Add(_infoFleet = HudText("", XUi.Body, "x-inspector__wrap"));
            content.Add(_infoBody = HudText("", XUi.Body, "x-inspector__wrap"));
            _entityActionV2 = XUi.Button(UiText.UiKitApply, BeginEntityActionV2, ButtonKind.Primary);
            content.Add(_entityActionV2);
            SetupEntityControlsV2(content);
            _infoPages[1].Add(_inspectorUpgradesV2);
            _infoPages[1].Add(_infoNoUpgrades = HudText(UiText.InspectorNoUpgrades, XUi.Secondary, "x-inspector__wrap"));
            SetShown(_infoPanel, false);
            _hud.Add(_infoPanel);
            RefreshInfoViewHUD();
        }

        private static XButton InspectorIconButton(string icon, string tooltip, string name, Action action)
        {
            var button = XUi.Styled(new XButton(action) { name = name, tooltip = tooltip }, "x-inspector__icon-button");
            button.Add(HudIcon(icon, "x-inspector__icon-face"));
            return button;
        }

        private void AddInspectorStatus(int index, string icon, string name)
        {
            var button = XUi.Styled(new XButton(() =>
            {
                _infoStatusFocus = _infoStatusFocus == index ? -1 : index;
                RefreshInspectorStatusHelp();
            }) { tooltip = name }, "x-inspector__status-button");
            var tile = HudBox("x-inspector__status-face");
            tile.Add(HudIcon(icon, "x-inspector__status-icon"));
            tile.Add(HudBox("x-inspector__status-dot"));
            button.Add(tile);
            _infoStatusButtons[index] = button;
            _infoServices.Add(button);
        }

        private void SetInspectorStatus(int index, bool good, string warning)
        {
            _infoWarnings[index] = good ? null : warning;
            _infoStatusButtons[index].EnableInClassList("x-inspector__status-button--warning", !good);
        }

        private void RefreshInspectorStatusHelp()
        {
            if (!Shown(_infoServices))
            {
                SetShown(_infoStatusHelp, false);
                return;
            }
            _inspectorSb.Clear();
            foreach (string warning in _infoWarnings)
            {
                if (warning == null) continue;
                if (_inspectorSb.Length > 0) _inspectorSb.Append(" · ");
                _inspectorSb.Append(warning);
            }
            bool warningVisible = _inspectorSb.Length > 0;
            if (_infoStatusFocus >= 0 && _infoWarnings[_infoStatusFocus] == null)
            {
                if (_inspectorSb.Length > 0) _inspectorSb.Append(" · ");
                _inspectorSb.Append(_infoStatusButtons[_infoStatusFocus].tooltip);
            }
            _infoStatusHelp.text = _inspectorSb.ToString();
            SetShown(_infoStatusHelp, _inspectorSb.Length > 0);
            _infoStatusHelp.EnableInClassList("x-inspector__status-help--warning", warningVisible);
        }

        private void AddInspectorMetric(string label, string value)
        {
            var row = _infoMetricRows[_infoMetricCount++];
            row.Name.text = label;
            row.Value.text = value;
        }

        private void AddInspectorMetric(string text)
        {
            int separator = text.IndexOf(": ", StringComparison.Ordinal);
            if (separator < 0) AddInspectorMetric(text, "");
            else AddInspectorMetric(text.Substring(0, separator), text.Substring(separator + 2));
        }

        private static Label CreateHappinessDetail()
        {
            var label = HudText("", XUi.Secondary, "x-inspector__happiness-detail");
            label.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                if (evt.newRect.width != evt.oldRect.width) FitHappinessDetail(label);
            });
            SetShown(label, false);
            return label;
        }

        private static void SetHappinessDetail(Label label, string text)
        {
            SetShown(label, !string.IsNullOrEmpty(text));
            if (label.text == text) return;
            label.text = text;
            FitHappinessDetail(label);
        }

        private static void FitHappinessDetail(Label label)
        {
            float width = label.contentRect.width;
            if (!(width > 0f) || string.IsNullOrEmpty(label.text)) return;
            var size = label.MeasureTextSize(label.text, width, VisualElement.MeasureMode.AtMost,
                0f, VisualElement.MeasureMode.Undefined);
            label.style.minHeight = Mathf.Ceil(size.y + 2f);
        }

        private void CleanupCollapsedBuildingV2()
        {
            if (_worldV2 == null || !_worldV2.City.Buildings.TryGet(_inspectBuildingV2, out var b) ||
                !b.Collapsed || !_worldV2.RemoveBuilding(b.Id)) return;
            _inspectBuildingV2 = default;
            RefreshInspectorV2();
        }

        private void ConfigureInspectorTabs(bool hasBuilding, bool road, BuildingEntity building)
        {
            var selection = (_inspectBuildingV2, _inspectRoadV2, _inspectZoneV2, _inspectDistrictV2, _inspectBusStopV2.Value);
            if (selection != _infoSelection)
            {
                _infoSelection = selection;
                _infoTab = 0;
                _infoStatusFocus = -1;
                _infoScroll.scrollOffset = Vector2.zero;
                SetShown(_infoMenu, false);
            }
            bool home = hasBuilding && building.Type == CellType.Residential;
            bool cityOverview = Shown(_overviewRoot);
            bool upgrades = hasBuilding && Shown(_inspectorUpgradesV2);
            bool secondary = road || home || upgrades || (hasBuilding && (BuildingRules.IsRailStation(building.Model) ||
                !UtilitiesV2.IsZone(building.Type)));
            bool fleet = hasBuilding && Shown(_infoFleet);
            _infoTabButtons[0].text = cityOverview ? UiText.OverviewUtilitiesSection :
                road ? UiText.InspectorInformationTab : UiText.InspectorOverviewTab;
            _infoTabButtons[1].text = cityOverview ? UiText.Traffic :
                road ? UiText.InspectorRoadConfigTab :
                home && !upgrades ? UiText.InspectorCoverageHeader : UiText.InspectorUpgradesTab;
            _infoTabButtons[2].text = cityOverview ? UiText.InspectorCityTab : UiText.InspectorFleetTab;
            SetShown(_infoTabs, cityOverview || secondary || fleet);
            SetShown(_infoTabButtons[1], cityOverview || secondary);
            SetShown(_infoTabButtons[2], cityOverview || fleet);
            SetShown(_overviewTraffic, cityOverview);
            SetShown(_overviewCity, cityOverview);
            SetShown(_infoRoadConfiguration, road);
            SetShown(_infoNoUpgrades, secondary && !road && !home && !upgrades);
            var coverageParent = home ? _infoPages[1] : _infoPages[0];
            if (_infoCoverageBox.parent != coverageParent) coverageParent.Insert(0, _infoCoverageBox);
            if (!Shown(_infoTabButtons[_infoTab])) _infoTab = 0;
            ShowInspectorPage();
            bool removable = CanRemoveInspectedV2();
            bool canTransfer = hasBuilding && !building.Collapsed && _worldV2.City.Buildings.SupportsTransfer(building.Id);
            bool canDuplicate = canTransfer && !BuildingCatalog.IsUnique(building.Model);
            _infoMove.SetEnabled(canTransfer);
            _infoDuplicate.SetEnabled(canDuplicate);
            _infoTransferReason.text = canTransfer ? UiText.LandmarkAlreadyBuilt :
                road ? UiText.InspectorTransferRoad : building.ParentBuildingId.IsValid ? UiText.InspectorTransferChild :
                building.CustomPolygon != null ? UiText.InspectorTransferPolygon : building.OwnerParcel.IsValid ?
                UiText.InspectorTransferZoned : UiText.InspectorTransferUnavailable;
            SetShown(_infoTransferReason, !canTransfer || !canDuplicate);
            SetShown(_infoRemove, removable);
            SetShown(_infoMore, removable || road);
            if (!removable && !road) SetShown(_infoMenu, false);
            RefreshInspectorDemolitionV2();
            RefreshInspectorStatusHelp();
        }

        private void ShowInspectorPage()
        {
            for (int i = 0; i < _infoPages.Length; i++)
            {
                SetShown(_infoPages[i], i == _infoTab);
                _infoTabButtons[i].EnableInClassList("x-inspector__tab--active", i == _infoTab);
            }
        }

        private void SetupOverviewSection(VisualElement parent)
        {
            _overviewRoot = HudBox("x-inspector__overview");

            // 1. Utilities
            var utilBox = HudBox("x-inspector__section");
            utilBox.Add(HudText(UiText.OverviewUtilitiesSection, XUi.Caption, "x-inspector__section-title"));
            _ovPower = CreateUtilityRow(utilBox, UiText.OverviewPower, CityOverlayMode.Power);
            _ovWater = CreateUtilityRow(utilBox, UiText.OverviewWater, CityOverlayMode.Water);
            _ovSewage = CreateUtilityRow(utilBox, UiText.OverviewSewage, CityOverlayMode.Sewage);
            _ovGarbage = CreateUtilityRow(utilBox, UiText.OverviewGarbage, CityOverlayMode.Garbage);
            _overviewRoot.Add(utilBox);

            // 2. Traffic & Transit
            var trafficBox = HudBox("x-inspector__section");
            trafficBox.Add(HudText(UiText.OverviewTrafficSection, XUi.Caption, "x-inspector__section-title"));
            trafficBox.Add(_ovTrafficFlow = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            trafficBox.Add(_ovVehicles = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            trafficBox.Add(_ovCongested = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            trafficBox.Add(_ovTransit = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            _overviewTraffic = trafficBox;
            _infoPages[1].Add(_overviewTraffic);
            _overviewCity = HudBox("x-inspector__overview");
            _infoPages[2].Add(_overviewCity);

            // 3. Population & Jobs
            var popBox = HudBox("x-inspector__section");
            popBox.Add(HudText(UiText.OverviewPopulationSection, XUi.Caption, "x-inspector__section-title"));
            popBox.Add(_ovHousing = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            popBox.Add(_ovJobs = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            popBox.Add(_ovHappiness = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            popBox.Add(_ovHappinessServices = CreateHappinessDetail());
            popBox.Add(_ovHappinessPenalties = CreateHappinessDetail());
            popBox.Add(_ovDemographics = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            popBox.Add(_ovTopNeed = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            _overviewCity.Add(popBox);

            // 4. Quick Economy
            var econBox = HudBox("x-inspector__section");
            econBox.Add(HudText(UiText.OverviewEconomySection, XUi.Caption, "x-inspector__section-title"));
            econBox.Add(_ovEconomy = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            econBox.Add(_ovTourism = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            econBox.Add(_ovTopExpense = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            _overviewCity.Add(econBox);

            // 5. Weather & Music Quick Bar
            var atmBox = HudBox("x-inspector__section");
            atmBox.Add(HudText(UiText.OverviewAtmosphereSection, XUi.Caption, "x-inspector__section-title"));
            atmBox.Add(_ovWeather = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            var musicRow = HudBox("x-inspector__weather-row");
            _ovMusic = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__music-label");
            var nextTrack = XUi.Button(UiText.AudioNextTrack, () =>
            {
                _audio?.SkipMusicTrack();
                RefreshOverviewMusic();
            }, ButtonKind.Secondary);
            nextTrack.AddToClassList("x-inspector__music-btn");
            musicRow.Add(_ovMusic);
            musicRow.Add(nextTrack);
            atmBox.Add(musicRow);
            _overviewCity.Add(atmBox);

            SetShown(_overviewRoot, false);
            parent.Add(_overviewRoot);
        }

        private UtilityOverviewRow CreateUtilityRow(VisualElement parent, string name, CityOverlayMode mode)
        {
            var btn = XUi.Styled(new XButton(() =>
            {
                _audio?.PlayClick();
                SetBuildBarOverlay(SelectedOverlay == mode ? CityOverlayMode.None : mode);
                RefreshOverviewUtilityHighlights();
            }), "x-inspector__util-row");
            var top = HudBox("x-inspector__util-head");
            top.Add(HudText(name, XUi.Caption, "x-inspector__util-name"));
            var ratio = HudText("", XUi.Secondary, "x-inspector__util-ratio");
            top.Add(ratio);
            var bar = new Progress(0f) { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("x-inspector__util-bar");
            btn.Add(top);
            btn.Add(bar);
            parent.Add(btn);
            return new UtilityOverviewRow { Button = btn, Ratio = ratio, Bar = bar, Mode = mode };
        }

        private void OpenCityOverviewPanel()
        {
            if (_worldV2 == null) return;
            _audio?.PlayClick();
            if (_infoCollapsed) _infoCollapsed = false;
            else _overviewOpen = true;
            RefreshInspectorV2();
        }

        private void SyncInfoHandleVisibility()
        {
            if (_infoExpandHandle == null) return;
            bool canShowExpand = !_infoOpen && ViewingMap && _activeTool != BuildTool.Bulldoze && _openBuildCategory == null &&
                !MainMenuOpen && !WorldMapOpen && !_photoMode && !BuildingStylePickerVisible && !BuildActionPanelOpen;
            SetShown(_infoExpandHandle, canShowExpand);
        }

        private void RefreshCityOverview()
        {
            if (_worldV2 == null || _overviewRoot == null) return;
            var city = _worldV2.City;
            var economy = city.Economy;
            var util = economy.Utilities;
            var services = economy.Services;

            // Utilities
            UpdateUtilityRow(_ovPower, util.PowerCapacityKw, util.PowerDemandKw, " kW", util.ImportedPowerKw);
            UpdateUtilityRow(_ovWater, util.WaterCapacityM3h, util.WaterDemandM3h, " m³/h", util.ImportedWaterM3h);
            UpdateUtilityRow(_ovSewage, util.SewageCapacityM3h, util.SewageLoadM3h, " m³/h", util.ExportedSewageM3h, sewage: true);
            UpdateUtilityRow(_ovGarbage, services.GarbageCollected, services.GarbageProduced, "");
            RefreshOverviewUtilityHighlights();

            // Traffic & Transit
            int flow = economy.EffectiveTrafficFlowPercent;
            _ovTrafficFlow.text = UiText.OverviewTrafficFlow(flow);
            var veh = _worldV2.GetVehicleCounts();
            _ovVehicles.text = UiText.OverviewActiveVehicles(veh.Total, veh.Cars, veh.Motorbikes, veh.Freight, veh.Buses);

            int congested = 0;
            _inspectorScratchIds.Clear();
            city.Roads.CopyEdgeIds(_inspectorScratchIds);
            for (int i = 0; i < _inspectorScratchIds.Count; i++)
            {
                if (economy.Traffic.IsEdgeJammed(_inspectorScratchIds[i]))
                    congested++;
            }
            _ovCongested.text = UiText.OverviewCongestedRoads(congested);

            int totalRiders = 0;
            int carTripsShifted = 0;
            var routes = city.Transit.Routes;
            for (int i = 0; i < routes.Count; i++)
            {
                totalRiders += routes[i].LastRidership;
                carTripsShifted += _worldV2.TransitOperations.RouteCarTripsShiftedToBus(routes[i].Id.Value);
            }
            _ovTransit.text = UiText.OverviewTransitRidership(totalRiders) + "\n" + UiText.CarTripsShiftedToBus(carTripsShifted);

            // Population & Jobs
            int housingCap = 0;
            int totalJobs = 0;
            var activePenalties = HomeHappinessPenalty.None;
            _inspectorScratchIds.Clear();
            city.Buildings.CopyIds(_inspectorScratchIds);
            for (int i = 0; i < _inspectorScratchIds.Count; i++)
            {
                if (!city.Buildings.TryGet(_inspectorScratchIds[i], out var b)) continue;
                var facts = UtilitiesV2.Facts(b);
                if (b.Type == CellType.Residential)
                {
                    if (b.ResidentCount > 0)
                    {
                        economy.HomeHappiness(b, out var penalties);
                        activePenalties |= penalties;
                    }
                    int cap = HousingRules.Capacity(facts);
                    int annexes = city.Buildings.CountExtensions(b.Id, BuildingExtensionKind.ResidentialTowerAnnex);
                    if (cap > 0 && annexes > 0) cap = (cap * (100 + 35 * annexes) + 50) / 100;
                    housingCap += cap;
                }
                else
                {
                    totalJobs += ServiceCatalog.Jobs(facts);
                }
            }
            int filledJobs = Math.Min(economy.Workers, totalJobs);
            _ovHousing.text = UiText.OverviewHousingOccupancy(economy.Population, housingCap);
            _ovJobs.text = UiText.OverviewJobsRatio(filledJobs, totalJobs);
            _ovHappiness.text = UiText.OverviewHappiness(economy.Happiness);
            var missingServices = CoverageV2.None;
            foreach (var alert in _residentialServiceAlerts)
                if (CityEconomyV2.ResidentialServiceWarningCount(economy.Population, _occupiedAlertHomes,
                    alert.UncoveredHomes) > 0) missingServices |= alert.Service;
            SetHappinessDetail(_ovHappinessServices, missingServices != CoverageV2.None ? UiText.HomeMissingServices(missingServices) : "");
            SetHappinessDetail(_ovHappinessPenalties, activePenalties != HomeHappinessPenalty.None ? UiText.HomeHappinessPenalties(activePenalties) : "");
            bool useYesterday = economy.HasPreviousMigrationDay &&
                economy.TodayBirths == 0 && economy.TodayDeaths == 0 && economy.TodayArrivals == 0;
            _ovDemographics.text = UiText.OverviewDemographics(
                useYesterday ? economy.YesterdayBirths : economy.TodayBirths,
                useYesterday ? economy.YesterdayDeaths : economy.TodayDeaths,
                useYesterday ? economy.YesterdayArrivals : economy.TodayArrivals);

            string topNeed = UiText.OverviewNeedNone;
            if (util.UnpoweredZones > 0 || economy.WaitingZones(ZoneGrowthReason.NoPower) > 0) topNeed = UiText.InspectionMissingPower;
            else if (util.UnwateredZones > 0 || economy.WaitingZones(ZoneGrowthReason.NoWater) > 0) topNeed = UiText.InspectionMissingWater;
            else if (economy.WaitingZones(ZoneGrowthReason.NoSewage) > 0) topNeed = UiText.InspectionMissingSewage;
            else if (economy.OverdueForHearse > 0) topNeed = UiText.OverviewWaitingForHearse(economy.OverdueForHearse);
            else if (economy.Traffic.HasTrafficJam) topNeed = UiText.HudTrafficWarning;
            else if (economy.Workers > totalJobs + 10) topNeed = UiText.OverviewNeedJobs;
            else if (housingCap > 0 && economy.Population >= housingCap * 95 / 100) topNeed = UiText.OverviewNeedHousing;
            _ovTopNeed.text = UiText.OverviewTopNeed(topNeed);

            // Quick Economy
            var budget = economy.Budget;
            _ovEconomy.text = UiText.OverviewEconomyLine(budget.Income, budget.Spending, budget.Net);
            _ovTourism.text = UiText.OverviewTourismLine(economy.DailyTourists, economy.TouristAttractiveness, budget.TourismIncome);
            string topCat = ResolveTopExpenseCategory(budget, out int topAmt);
            SetShown(_ovTopExpense, topAmt > 0);
            if (topAmt > 0) _ovTopExpense.text = UiText.OverviewTopExpense(topCat, topAmt);

            // Weather & Music
            _ovWeather.text = _weather != null ? UiText.WeatherName(_weather.Kind) : "";
            RefreshOverviewMusic();
        }

        private void RefreshOverviewMusic()
        {
            if (_ovMusic == null || _audio == null) return;
            _ovMusic.text = UiText.AudioNowPlaying(_audio.CurrentMusicMood, _audio.CurrentTrackIndex, _audio.CurrentMoodPoolCount);
        }

        private void RefreshOverviewUtilityHighlights()
        {
            if (_worldV2 == null || _ovPower == null) return;
            CityOverlayMode current = SelectedOverlay;
            _ovPower.Button.EnableInClassList("x-inspector__util-row--active", current == _ovPower.Mode);
            _ovWater.Button.EnableInClassList("x-inspector__util-row--active", current == _ovWater.Mode);
            _ovSewage.Button.EnableInClassList("x-inspector__util-row--active", current == _ovSewage.Mode);
            _ovGarbage.Button.EnableInClassList("x-inspector__util-row--active", current == _ovGarbage.Mode);
        }

        private static void UpdateUtilityRow(UtilityOverviewRow row, long supply, long demand, string unit,
            long outside = 0, bool sewage = false)
        {
            supply += outside;
            string totals = UiText.OverviewUtilityRatio(supply, demand, unit);
            row.Ratio.text = outside == 0 ? totals : UiText.OverviewUtilityImport(totals,
                unit == " kW" ? UiText.FormatPower(outside) : UiText.FormatWater(outside), sewage);
            float fill;
            int status; // 0 = good, 1 = warning, 2 = danger
            if (demand <= 0)
            {
                fill = supply > 0 ? 1f : 0f;
                status = 0;
            }
            else
            {
                float ratio = (float)supply / demand;
                fill = Mathf.Clamp01(ratio);
                status = ratio >= 1.0f ? 0 : ratio >= 0.8f ? 1 : 2;
            }
            row.Bar.Value = fill;
            SetProgressSeverity(row.Bar, status);
        }

        private static void SetProgressSeverity(Progress bar, int severity)
        {
            bar.EnableInClassList("x-progress--good", severity == 0);
            bar.EnableInClassList("x-progress--warning", severity == 1);
            bar.EnableInClassList("x-progress--danger", severity == 2);
        }

        private static string ResolveTopExpenseCategory(in BudgetReport b, out int amount)
        {
            amount = 0;
            string name = "";
            Consider(UiText.Traffic, b.Roads, ref name, ref amount);
            Consider(UiText.Power, b.Power, ref name, ref amount);
            Consider(UiText.WaterSupply, b.WaterAndSewage, ref name, ref amount);
            Consider(UiText.Education, b.Education, ref name, ref amount);
            Consider(UiText.CoverageHealth, b.Health, ref name, ref amount);
            Consider(UiText.CoveragePolice, b.Police, ref name, ref amount);
            Consider(UiText.CoverageFire, b.Fire, ref name, ref amount);
            Consider(UiText.Garbage, b.Garbage, ref name, ref amount);
            Consider(UiText.OverviewExpenseTransit, b.BusOperations + b.MetroOperations + b.RailOperations + b.FerryOperations, ref name, ref amount);
            Consider(UiText.OverviewExpenseLoan, b.Loan, ref name, ref amount);
            Consider(UiText.TradeImportCost, b.TradeImportCost, ref name, ref amount);
            Consider(UiText.OverviewExpenseOther, b.Other + b.Admin + b.Policies, ref name, ref amount);
            return name;

            static void Consider(string label, int val, ref string bestName, ref int bestVal)
            {
                if (val > bestVal) { bestVal = val; bestName = label; }
            }
        }

        private void RefreshInspectorBuilding(BuildingEntity building, int occupied, int capacity, string metric, bool isRoad, in RoadEdge roadEdge)
        {
            _infoMetricCount = 0;
            bool hasBuilding = building.Id.IsValid;
            bool isOverview = !hasBuilding && !isRoad && _overviewOpen &&
                !_inspectZoneV2.IsValid && !_inspectDistrictV2.IsValid && !_inspectBusStopV2.Value.IsValid;

            SetShown(_overviewRoot, isOverview);
            if (!hasBuilding || building.Type != CellType.Residential)
            {
                SetHappinessDetail(_homeHappinessServices, "");
                SetHappinessDetail(_homeHappinessPenalties, "");
            }

            if (isOverview)
            {
                default(CardArt).Show(_infoBadge);
                _infoGlyph.text = UiIcon.Layers;
                SetShown(_infoGlyph, true);
                SetShown(_infoServices, false);
                SetShown(_infoCoverageBox, false);
                SetShown(_infoRoadFeatures, false);
                SetShown(_infoMetrics, false);
                SetShown(_infoCapacity, false);
                SetShown(_infoUsage, false);
                SetShown(_infoFleet, false);
                RefreshCityOverview();
                return;
            }

            if (isRoad)
            {
                default(CardArt).Show(_infoBadge);
                _infoGlyph.text = UiIcon.Road;
                SetShown(_infoGlyph, true);
                SetShown(_infoServices, false);
                SetShown(_infoCoverageBox, false);
                SetShown(_infoFleet, false);

                int loadPct = Mathf.RoundToInt(roadEdge.TrafficLoad * 100f);
                int vehOnEdge = _worldV2.CountVehiclesOnEdge(roadEdge.Id);
                SetShown(_infoCapacity, true);
                SetShown(_infoUsage, true);
                _infoCapacity.text = UiText.RoadTrafficLoad(loadPct);
                _infoUsage.Value = Mathf.Clamp01(roadEdge.TrafficLoad);
                int severity = loadPct >= 85 ? 2 : loadPct >= 50 ? 1 : 0;
                SetProgressSeverity(_infoUsage, severity);

                var profile = RoadProfile.Get(roadEdge);
                ProbeLaneCountV2("inspect", roadEdge.Kind, roadEdge.LaneFlags, roadEdge.EditFlags);
                AddInspectorMetric(UiText.InspectorLanes, profile.Lanes.Length.ToString());
                AddInspectorMetric(UiText.InspectorSpeedLimit, UiText.InspectorSpeedValue(profile.SpeedLimit));
                AddInspectorMetric(UiText.InspectorVehicles, vehOnEdge.ToString("N0"));
                int delayPct = Mathf.RoundToInt(TrafficCalculationV2.DelayRatio(roadEdge.TrafficLoad) * 100f);
                AddInspectorMetric(UiText.InspectorTrafficDelay, UiText.InspectorTrafficDelayValue(delayPct));
                AddInspectorMetric(UiText.InspectorRoadLevel, UiText.Elevation(roadEdge.Elevation));
                ShowInspectorMetrics();
                bool hasParking = profile.CurbParkingAllowed;
                bool hasBusLane = (roadEdge.EditFlags & RoadEditFlags.BusLane) != 0;
                bool hasBusBay = (roadEdge.EditFlags & (RoadEditFlags.BusBayLeft | RoadEditFlags.BusBayRight)) != 0;
                bool hasOpenMedian = roadEdge.OpenMedian;
                bool hasNoLeft = (roadEdge.EditFlags & (RoadEditFlags.NoLeftTurnStart | RoadEditFlags.NoLeftTurnEnd)) != 0;
                bool hasSignal = (roadEdge.EditFlags & (RoadEditFlags.ForceTrafficLightStart | RoadEditFlags.ForceTrafficLightEnd)) != 0 ||
                    (_worldV2.City.Roads.TryGetNode(roadEdge.StartNode, out var sn) && sn.HasTrafficLight) ||
                    (_worldV2.City.Roads.TryGetNode(roadEdge.EndNode, out var en) && en.HasTrafficLight);

                SetShown(_roadChipParking, hasParking);
                SetShown(_roadChipBusLane, hasBusLane);
                SetShown(_roadChipBusBay, hasBusBay);
                SetShown(_roadChipOpenMedian, hasOpenMedian);
                SetShown(_roadChipNoLeftTurn, hasNoLeft);
                SetShown(_roadChipSignal, hasSignal);
                SetShown(_infoRoadFeatures, hasParking || hasBusLane || hasBusBay || hasOpenMedian || hasNoLeft || hasSignal);
                return;
            }

            SetShown(_infoRoadFeatures, false);
            _infoGlyph.text = UiIcon.Info;
            var image = hasBuilding ? FindBuildArt("model/" + (int)building.Model) : default;
            image.Show(_infoBadge);
            SetShown(_infoGlyph, image.Texture == null);
            SetShown(_infoServices, hasBuilding);
            SetShown(_infoCoverageBox, hasBuilding && !building.ParentBuildingId.IsValid);

            if (hasBuilding)
            {
                var city = _worldV2.City;
                var economy = city.Economy;
                var facts = UtilitiesV2.Facts(building);
                int hour = economy.Hour;
                int powerDemand = UtilityCatalog.PowerDemandKw(facts, hour);
                int waterDemand = UtilityCatalog.WaterDemandM3h(facts, hour);
                int sewageDemand = UtilityCatalog.SewageDemandM3h(facts, waterDemand);

                bool powerOk = powerDemand <= 0 || building.Powered;
                bool waterOk = waterDemand <= 0 || (building.Watered && !building.DirtyWater);
                bool sewageOk = sewageDemand <= 0 || building.Sewered;
                bool garbageOk = economy.UnlockPopulation < BuildingCatalog.UnlockPopulation(BuildingModel.Landfill) ||
                    ServiceCoverageV2.HasGarbageService(in building);
                bool roadOk = building.ParentBuildingId.IsValid || !BuildingManagerV2.NeedsRoad(building.Model) || building.NetworkId != 0;

                SetInspectorStatus(0, powerOk, UiText.InspectionMissingPower);
                SetInspectorStatus(1, waterOk,
                    building.DirtyWater ? UiText.UtilityDiagnosis(UtilityIssue.PollutedWater) : UiText.InspectionMissingWater);
                SetInspectorStatus(2, sewageOk, UiText.InspectionMissingSewage);
                SetInspectorStatus(3, garbageOk, UiText.InspectorMissingGarbage);
                SetInspectorStatus(4, roadOk, UiText.InspectionMissingRoad);

                // Nearby service coverage chips
                RefreshCoverageChip(_covHealth, (building.Coverage & CoverageV2.Health) != 0);
                RefreshCoverageChip(_covEducation, building.MissingSchoolMask == 0 && (building.Coverage & CoverageV2.Education) != 0);
                if (building.MissingSchoolMask != 0)
                    AddInspectorMetric(UiText.MissingSchoolNames(building.MissingSchoolMask));
                RefreshCoverageChip(_covFire, (building.Coverage & CoverageV2.Fire) != 0);
                RefreshCoverageChip(_covPolice, (building.Coverage & CoverageV2.Police) != 0);
                RefreshCoverageChip(_covPark, (building.Coverage & CoverageV2.Park) != 0);

                // Living stats
                int jobs = ServiceCatalog.Jobs(facts);
                if (building.Type != CellType.Residential && jobs > 0)
                    AddInspectorMetric(UiText.InspectorJobs, jobs.ToString("N0"));
                if (building.Model == BuildingModel.MetroStation || BuildingRules.IsRailStation(building.Model))
                    AddInspectorMetric(UiText.TransitStopWaiting(_worldV2.TransitOperations.WaitingAtStop(building.Id)));
                if (building.Type == CellType.Residential)
                {
                    int happy = economy.HomeHappiness(building, out var penalties);
                    AddInspectorMetric(UiText.InspectorHappinessValue(happy));
                    var missing = CityEconomyV2.MissingResidentialServices(in building, economy.UnlockPopulation);
                    SetHappinessDetail(_homeHappinessServices, missing != CoverageV2.None ? UiText.HomeMissingServices(missing) : "");
                    SetHappinessDetail(_homeHappinessPenalties, penalties != HomeHappinessPenalty.None ? UiText.HomeHappinessPenalties(penalties) : "");
                    if (building.HousingStress > 0)
                        AddInspectorMetric(UiText.InspectorStressWarning(building.HousingStress));
                    if (building.PendingDeceased > 0)
                        AddInspectorMetric(UiText.InspectorWaitingForHearse(building.PendingDeceased));
                }
                int landVal = Mathf.RoundToInt(economy.EffectiveLandValue(building));
                if (landVal > 0)
                    AddInspectorMetric(UiText.InspectorLandValue(landVal));
                float serviceRadius = ServiceCoverageV2.EffectiveRadius(city.Buildings, in building, out var serviceKind);
                if (serviceRadius > 0)
                    AddInspectorMetric(UiText.RadiusMeters(serviceRadius));
                int serviceCapacity = ServiceCoverageV2.Capacity(city.Buildings, in building, serviceKind);
                if (serviceCapacity > 0)
                {
                    bool school = SchoolCatalog.TryGet(building.Model, out var spec);
                    if (school) AddInspectorMetric(UiText.SchoolAges(spec.Tier));
                    int used = school ? economy.Assignments.Enrollment(building.Id) : economy.Services.ServedBy(building.Id);
                    AddInspectorMetric(UiText.InspectorServiceUsage(serviceKind, used, serviceCapacity));
                }

                if (UtilitiesV2.IsZone(building.Type))
                {
                    int taxZone = building.Type == CellType.Residential ? 0 : building.Type == CellType.Commercial ? 1 : 2;
                    int rate = economy.GetTaxRate((TaxZone)taxZone);
                    int taxable = building.Type == CellType.Residential
                        ? building.ResidentCount * Math.Max(1, landVal / 20)
                        : Math.Max(1, jobs) * Math.Max(1, (int)building.Level);
                    int estTax = taxable * TaxRules.EffectiveTaxRate(rate) / 20;
                    if (estTax > 0) AddInspectorMetric(UiText.InspectorTaxPerCycle(estTax));
                }
                else
                {
                    int baseUpkeep = facts.Type == CellType.PowerPlant
                        ? BuildingRules.PowerUpkeep(building.Model)
                        : BuildingCatalog.ServiceUpkeep(building.Model);
                    int upkeep = UtilityCatalog.Kind(facts) != UtilityKind.None
                        ? UtilityCatalog.Upkeep(facts, baseUpkeep)
                        : building.ExtensionKind != BuildingExtensionKind.None
                            ? building.ExtensionKind == BuildingExtensionKind.SchoolWing
                                ? BuildingRules.SchoolWing(building.Model).Upkeep
                                : CampusCatalog.Upkeep(building.ExtensionKind)
                            : baseUpkeep;
                    if (upkeep > 0) AddInspectorMetric(UiText.InspectorUpkeepPerCycle(upkeep));
                }
            }
            ShowInspectorMetrics();

            SetShown(_infoCapacity, capacity > 0);
            SetShown(_infoUsage, capacity > 0);
            if (capacity > 0)
            {
                _infoCapacity.text = UiText.InspectorCapacity(metric, occupied, capacity);
                _infoUsage.Value = (float)occupied / capacity;
                SetProgressSeverity(_infoUsage, 0);
            }

            int fleet = hasBuilding ? (_worldV2.Emergency?.FleetSize(building.Id) ?? 0) : 0;
            int limit = hasBuilding ? _worldV2.City.Buildings.FleetLimits.MaxVehicles(building.Id) : 0;
            SetShown(_infoFleet, fleet > 0 || limit > 0);
            if (fleet > 0)
                _infoFleet.text = UiText.EmergencyFleet(fleet, _worldV2.Emergency.Deployed(building.Id), _worldV2.Emergency.Notice(building.Id));
            else if (limit > 0)
                _infoFleet.text = GarbageCatalog.IsFacility(building.Model)
                    ? UiText.InspectorWasteFleet(_worldV2.Waste?.Deployed(building.Id) ?? 0, limit)
                    : UiText.InspectorFleetCapacity(limit);

            static void RefreshCoverageChip(Label chip, bool covered)
            {
                chip.EnableInClassList("x-chip--good", covered);
            }
        }

        private void ShowInspectorMetrics()
        {
            SetShown(_infoMetrics, _infoMetricCount > 0);
            for (int i = 0; i < _infoMetricRows.Length; i++)
                SetShown(_infoMetricRows[i].Name.parent, i < _infoMetricCount);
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

        private void CloseInfoView()
        {
            if (_worldV2 == null) return;
            _infoCollapsed = false;
            _overviewOpen = false;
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
