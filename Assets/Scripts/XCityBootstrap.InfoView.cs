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
        private XButton _infoExpandHandle, _infoCollapseHandle;
        private Label _infoTitle, _infoSubtitle, _infoBody, _infoCapacity, _infoFleet, _infoLivingStats;
        private Label _infoWater, _infoPower, _infoSewage, _infoGarbage, _infoRoad;
        private VisualElement _infoServices, _infoCoverageBox, _infoCoverageChips, _infoRoadFeatures;
        private Label _covHealth, _covEducation, _covFire, _covPolice, _covPark;
        private Label _roadChipParking, _roadChipBusLane, _roadChipBusBay, _roadChipOpenMedian, _roadChipNoLeftTurn, _roadChipSignal;
        private VisualElement _overviewRoot;
        private UtilityOverviewRow _ovPower, _ovWater, _ovSewage, _ovGarbage;
        private Label _ovTrafficFlow, _ovVehicles, _ovCongested, _ovTransit;
        private Label _ovHousing, _ovJobs, _ovHappiness, _ovDemographics, _ovTopNeed;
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

            // Collapsed right-edge toggle handle (<)
            _infoExpandHandle = XUi.IconButton(UiIcon.ChevronLeft, OpenCityOverviewPanel);
            _infoExpandHandle.AddToClassList("x-inspector-tab");
            _infoExpandHandle.AddToClassList("x-inspector-tab--open");
            _infoExpandHandle.tooltip = UiText.OverviewOpenTooltip;
            _hud.Add(_infoExpandHandle);

            // Left-edge collapse handle (>) attached to the expanded panel
            _infoCollapseHandle = XUi.IconButton(UiIcon.ChevronRight, CloseInfoView);
            _infoCollapseHandle.AddToClassList("x-inspector-tab");
            _infoCollapseHandle.AddToClassList("x-inspector-tab--close");
            _infoCollapseHandle.tooltip = UiText.OverviewCloseTooltip;
            SetShown(_infoCollapseHandle, false);
            _hud.Add(_infoCollapseHandle);
#if XCITY_CAPTURE_PREVIEW
            _infoClose = _infoCollapseHandle;
#endif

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
            _infoPanel.Add(header);

            var content = new ScrollView(ScrollViewMode.Vertical);
            content.AddToClassList("x-inspector__scroll");
            content.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            content.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            _infoPanel.Add(content);

            // City Overview Mode root
            SetupOverviewSection(content);

            // Entity Inspector Mode widgets
            content.Add(_infoCapacity = HudText("", XUi.Caption, "x-inspector__wrap"));
            content.Add(_infoUsage = new Progress(0f) { pickingMode = PickingMode.Ignore });
            content.Add(_infoLivingStats = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));

            content.Add(_infoServices = HudBox("x-inspector__status"));
            _infoServices.Add(_infoPower = XUi.Chip(UiText.InspectorElectricity, ChipKind.Good));
            _infoServices.Add(_infoWater = XUi.Chip(UiText.InspectorWater, ChipKind.Good));
            _infoServices.Add(_infoSewage = XUi.Chip(UiText.InspectorSewage, ChipKind.Good));
            _infoServices.Add(_infoGarbage = XUi.Chip(UiText.InspectorGarbage, ChipKind.Good));
            _infoServices.Add(_infoRoad = XUi.Chip(UiText.InspectorRoad, ChipKind.Good));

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

            content.Add(_infoFleet = HudText("", XUi.Body, "x-inspector__wrap"));
            content.Add(_infoBody = HudText("", XUi.Body, "x-inspector__wrap"));
            _entityActionV2 = XUi.Button(UiText.UiKitApply, BeginEntityActionV2, ButtonKind.Primary);
            content.Add(_entityActionV2);
            SetupEntityControlsV2(content);
            SetShown(_infoPanel, false);
            _hud.Add(_infoPanel);
            RefreshInfoViewHUD();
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
            _overviewRoot.Add(trafficBox);

            // 3. Population & Jobs
            var popBox = HudBox("x-inspector__section");
            popBox.Add(HudText(UiText.OverviewPopulationSection, XUi.Caption, "x-inspector__section-title"));
            popBox.Add(_ovHousing = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            popBox.Add(_ovJobs = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            popBox.Add(_ovHappiness = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            popBox.Add(_ovDemographics = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            popBox.Add(_ovTopNeed = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            _overviewRoot.Add(popBox);

            // 4. Quick Economy
            var econBox = HudBox("x-inspector__section");
            econBox.Add(HudText(UiText.OverviewEconomySection, XUi.Caption, "x-inspector__section-title"));
            econBox.Add(_ovEconomy = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            econBox.Add(_ovTourism = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            econBox.Add(_ovTopExpense = HudText("", XUi.Secondary, "x-inspector__wrap", "x-inspector__kv"));
            _overviewRoot.Add(econBox);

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
            _overviewRoot.Add(atmBox);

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
            _overviewOpen = true;
            RefreshInspectorV2();
        }

        private void SyncInfoHandleVisibility()
        {
            if (_infoExpandHandle == null) return;
            bool canShowExpand = !_infoOpen && ViewingMap && _openBuildCategory == null &&
                !MainMenuOpen && !WorldMapOpen && !_photoMode && !BuildingStylePickerVisible && !BuildActionPanelOpen;
            SetShown(_infoExpandHandle, canShowExpand);
            SetShown(_infoCollapseHandle, _infoOpen && !MainMenuOpen && !WorldMapOpen && !_photoMode);
        }

        private void RefreshCityOverview()
        {
            if (_worldV2 == null || _overviewRoot == null) return;
            var city = _worldV2.City;
            var economy = city.Economy;
            var util = economy.Utilities;
            var services = economy.Services;

            // Utilities
            UpdateUtilityRow(_ovPower, util.PowerCapacityKw, util.PowerDemandKw, " kW");
            UpdateUtilityRow(_ovWater, util.WaterCapacityM3h, util.WaterDemandM3h, " m³/h");
            UpdateUtilityRow(_ovSewage, util.SewageCapacityM3h, util.SewageLoadM3h, " m³/h");
            UpdateUtilityRow(_ovGarbage, services.GarbageCollected, services.GarbageProduced, "");
            RefreshOverviewUtilityHighlights();

            // Traffic & Transit
            int flow = economy.Traffic.TrafficFlowPercent;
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
            var routes = city.Transit.Routes;
            for (int i = 0; i < routes.Count; i++)
                totalRiders += routes[i].LastRidership;
            _ovTransit.text = UiText.OverviewTransitRidership(totalRiders);

            // Population & Jobs
            int housingCap = 0;
            int totalJobs = 0;
            _inspectorScratchIds.Clear();
            city.Buildings.CopyIds(_inspectorScratchIds);
            for (int i = 0; i < _inspectorScratchIds.Count; i++)
            {
                if (!city.Buildings.TryGet(_inspectorScratchIds[i], out var b)) continue;
                var facts = UtilitiesV2.Facts(b);
                if (b.Type == CellType.Residential)
                {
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
            else if (economy.WaitingForHearse > 0) topNeed = UiText.OverviewWaitingForHearse(economy.WaitingForHearse);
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

        private static void UpdateUtilityRow(UtilityOverviewRow row, long supply, long demand, string unit)
        {
            row.Ratio.text = UiText.OverviewUtilityRatio(supply, demand, unit);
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
            bool hasBuilding = building.Id.IsValid;
            bool isOverview = !hasBuilding && !isRoad && _overviewOpen &&
                !_inspectZoneV2.IsValid && !_inspectDistrictV2.IsValid && !_inspectBusStopV2.Value.IsValid;

            SetShown(_overviewRoot, isOverview);

            if (isOverview)
            {
                default(CardArt).Show(_infoBadge);
                _infoGlyph.text = UiIcon.Layers;
                SetShown(_infoGlyph, true);
                SetShown(_infoServices, false);
                SetShown(_infoCoverageBox, false);
                SetShown(_infoRoadFeatures, false);
                SetShown(_infoLivingStats, false);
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
                SetShown(_infoLivingStats, false);
                SetShown(_infoFleet, false);

                int loadPct = Mathf.RoundToInt(roadEdge.TrafficLoad * 100f);
                int vehOnEdge = _worldV2.CountVehiclesOnEdge(roadEdge.Id);
                SetShown(_infoCapacity, true);
                SetShown(_infoUsage, true);
                _infoCapacity.text = UiText.RoadTrafficLoad(loadPct) + " · " + UiText.RoadActiveVehicles(vehOnEdge);
                _infoUsage.Value = Mathf.Clamp01(roadEdge.TrafficLoad);
                int severity = loadPct >= 85 ? 2 : loadPct >= 50 ? 1 : 0;
                SetProgressSeverity(_infoUsage, severity);

                var profile = RoadProfile.Get(roadEdge);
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
                bool garbageOk = (building.Coverage & CoverageV2.Garbage) != 0 || ParkCatalog.IsPark(building.Model) || building.Type == CellType.FarmField;
                bool roadOk = building.ParentBuildingId.IsValid || !BuildingManagerV2.NeedsRoad(building.Model) || building.NetworkId != 0;

                RefreshChip(_infoPower, powerOk, UiText.InspectorElectricity, UiText.InspectionMissingPower);
                RefreshChip(_infoWater, waterOk, UiText.InspectorWater,
                    building.DirtyWater ? UiText.UtilityDiagnosis(UtilityIssue.PollutedWater) : UiText.InspectionMissingWater);
                RefreshChip(_infoSewage, sewageOk, UiText.InspectorSewage, UiText.InspectionMissingSewage);
                RefreshChip(_infoGarbage, garbageOk, UiText.InspectorGarbage, UiText.InspectorMissingGarbage);
                RefreshChip(_infoRoad, roadOk, UiText.InspectorRoad, UiText.InspectionMissingRoad);

                // Nearby service coverage chips
                RefreshCoverageChip(_covHealth, (building.Coverage & CoverageV2.Health) != 0);
                RefreshCoverageChip(_covEducation, (building.Coverage & CoverageV2.Education) != 0);
                RefreshCoverageChip(_covFire, (building.Coverage & CoverageV2.Fire) != 0);
                RefreshCoverageChip(_covPolice, (building.Coverage & CoverageV2.Police) != 0);
                RefreshCoverageChip(_covPark, (building.Coverage & CoverageV2.Park) != 0);

                // Living stats
                _inspectorSb.Clear();
                int jobs = ServiceCatalog.Jobs(facts);
                if (building.Type != CellType.Residential && jobs > 0)
                    AppendStat(_inspectorSb, UiText.BuildCardJobs(jobs));
                if (building.Type == CellType.Residential)
                {
                    int happy = economy.HomeHappiness(building);
                    AppendStat(_inspectorSb, UiText.InspectorHappinessValue(happy));
                    if (building.HousingStress > 0)
                        AppendStat(_inspectorSb, UiText.InspectorStressWarning(building.HousingStress));
                    if (building.PendingDeceased > 0)
                        AppendStat(_inspectorSb, UiText.InspectorWaitingForHearse(building.PendingDeceased));
                }
                int landVal = Mathf.RoundToInt(economy.EffectiveLandValue(building));
                if (landVal > 0)
                    AppendStat(_inspectorSb, UiText.InspectorLandValue(landVal));

                if (UtilitiesV2.IsZone(building.Type))
                {
                    int taxZone = building.Type == CellType.Residential ? 0 : building.Type == CellType.Commercial ? 1 : 2;
                    int rate = economy.GetTaxRate((TaxZone)taxZone);
                    int taxable = building.Type == CellType.Residential
                        ? building.ResidentCount * Math.Max(1, landVal / 20)
                        : Math.Max(1, jobs) * Math.Max(1, (int)building.Level);
                    int estTax = taxable * TaxRules.EffectiveTaxRate(rate) / 20;
                    if (estTax > 0) AppendStat(_inspectorSb, UiText.InspectorTaxPerCycle(estTax));
                }
                else
                {
                    int baseUpkeep = facts.Type == CellType.PowerPlant
                        ? BuildingRules.PowerUpkeep(building.Model)
                        : BuildingCatalog.ServiceUpkeep(building.Model);
                    int upkeep = UtilityCatalog.Kind(facts) != UtilityKind.None
                        ? UtilityCatalog.Upkeep(facts, baseUpkeep)
                        : building.ExtensionKind != BuildingExtensionKind.None
                            ? CampusCatalog.Upkeep(building.ExtensionKind)
                            : baseUpkeep;
                    if (upkeep > 0) AppendStat(_inspectorSb, UiText.InspectorUpkeepPerCycle(upkeep));
                }

                string statsText = _inspectorSb.ToString();
                _infoLivingStats.text = statsText;
                SetShown(_infoLivingStats, statsText.Length > 0);
            }
            else
            {
                SetShown(_infoLivingStats, false);
            }

            SetShown(_infoCapacity, capacity > 0);
            SetShown(_infoUsage, capacity > 0);
            if (capacity > 0)
            {
                _infoCapacity.text = UiText.InspectorCapacity(metric, occupied, capacity);
                _infoUsage.Value = (float)occupied / capacity;
                SetProgressSeverity(_infoUsage, 0);
            }

            int fleet = hasBuilding ? (_worldV2.Emergency?.FleetSize(building.Id) ?? 0) : 0;
            SetShown(_infoFleet, fleet > 0);
            if (fleet > 0)
                _infoFleet.text = UiText.EmergencyFleet(fleet, _worldV2.Emergency.Deployed(building.Id), _worldV2.Emergency.Notice(building.Id));

            static void AppendStat(StringBuilder sb, string line)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(line);
            }

            static void RefreshChip(Label chip, bool good, string present, string missing)
            {
                chip.text = good ? present : missing;
                chip.EnableInClassList("x-chip--good", good);
                chip.EnableInClassList("x-chip--warning", !good);
            }

            static void RefreshCoverageChip(Label chip, bool covered)
            {
                chip.EnableInClassList("x-chip--good", covered);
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

        private void CloseInfoView()
        {
            if (_worldV2 == null) return;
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
