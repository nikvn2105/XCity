using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using ToolButton = UnityEngine.UIElements.Button;
using ToolSlider = UnityEngine.UIElements.Slider;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private int BuildUnlockPopulation => _worldV2.City.Economy.UnlockPopulation;
        private CityWorldV2 _worldV2;
        private readonly RoadSnapEngine _snapV2 = new RoadSnapEngine();
        private readonly List<Vec2> _districtPointsV2 = new List<Vec2>();
        private LineRenderer _guideV2;
        private Material _reviewGuideMaterialV2;
        private V2.EntityId _inspectBuildingV2, _inspectRoadV2, _inspectZoneV2;
        private Vec3? _startV2, _endV2;
        private RoadSnapResult _endRoadSnapV2;
        private RoadSnapResult _startSnapV2;
        private static bool IsTerraformAction(BuildTool tool) =>
            tool is BuildTool.RaiseTerrain or BuildTool.LowerTerrain or BuildTool.LevelTerrain or BuildTool.SlopeTerrain or BuildTool.SoftenTerrain;

        private static bool IsCustomParkTool(BuildTool tool) => tool is BuildTool.CustomPark or BuildTool.CustomPlaza;

        private Density? FrontageZoneDensity => _zoneDensityV2[ZoneToolIndexV2];
        private Vec2? _anchorTangentV2;
        private BuildTool _gestureToolV2;
        private RoadBuildPlan _roadPlanV2;
        private float _liftV2, _bendV2;
        private bool _elevationAdjustedV2;
        private float _quotedLiftV2;
        private const float MaxBendV2 = .35f;
        private ToolSlider _bendSliderV2;
        private VisualElement _bendCenterDotV2;
        private Label _bendPercentLabelV2;
        private bool _bendWasCenteredV2 = true;
        private int _bendDisplayedPercentV2 = int.MinValue;
        private float _bendLastTapTimeV2 = -1f;
        private Vector2 _bendLastTapPosV2;
        private ToolReview _reviewV2;
        private ToolButton _raiseRoadV2;
        private Material _ghostMaterialV2;
        private RoadRibbonRenderer _ghostV2;
        private Transform _ghostRootV2;
        private CitySnapshotStoreV2 _storeV2;

        private string SlotDirectory => _previewOutput == null ? Application.persistentDataPath : Path.Combine(_previewOutput, "fixture-slots");

        private CitySnapshotStoreV2 StoreV2(int slot) => new CitySnapshotStoreV2(
            Path.Combine(SlotDirectory, $"slot-{slot}.v2.json"), JsonUtility.ToJson, JsonUtility.FromJson);

        private V2.CitySnapshotStoreV2 LegacyStore(int slot) => new V2.CitySnapshotStoreV2(
            Path.Combine(SlotDirectory, $"slot-{slot}.json"), JsonUtility.ToJson, JsonUtility.FromJson);

        private bool HasCitySlot(int slot) => StoreV2(slot).Exists || LegacyStore(slot).Exists;
        private CitySaveSummary CitySlotSummary(int slot) => StoreV2(slot).ReadSummary();

        private bool TryEnterV2(RestoredCityV2 city, int slot, string name, bool saveFirst)
        {
            var store = StoreV2(slot);
            if (saveFirst && !WriteV2(store, city, name)) return false;
            DeactivateExtraBuildTool();
            CancelGesture();
            CloseBankruptcyV2();
            ClearFollow();
            _zonePreviewV2?.Dispose();
            _zonePreviewV2 = null;
            _terrainGhostV2?.Dispose();
            _terrainGhostV2 = null;
            _terrainLevelTargetV2 = null;
            UpdateTerrainLevelLabelV2();
            _zoneFirstHintShownV2 = false;
            _worldV2?.Dispose();
            _inspectBuildingV2 = _inspectRoadV2 = _inspectZoneV2 = _inspectDistrictV2 = default;
            _inspectBusStopV2 = default;
            _shownBalanceV2 = null;
            _shownScenarioHud = null;
            _shownPeopleV2 = null;
            _pinnedV2 = default;
            ClearCityFeed();
            ResetAlertHotspotCacheV2();
            _coverageSiteV2 = default;
            _worldV2 = new CityWorldV2(city, transform, _vertexColorMat, _waterMat);
            _audio?.SetFestivalWorld(_worldV2);
            _lastTimelapseCheckedDay = -1;
            _timelapse?.RestoreFromCity(city);
            _worldV2.VehicleBudget = int.MaxValue;
            _worldV2.GraphicsLevel = _graphicsLevel;
            _worldV2.DetailDistance = _detailDistance;
            Shader.SetGlobalFloat("_XCityInfoView", 0);
            _storeV2 = store;
            RecordStatisticsV2();
            _activeSaveSlot = slot;
            _activeCityName = name;
            _simSpeed = Mathf.Clamp(city.Clock.Speed, 0, 3);
            _nextAutosave = Time.unscaledTime + 15;
            if (slot > 0)
            {
                PlayerPrefs.SetInt(LastSaveSlotKey, slot);
                PlayerPrefs.Save();
            }
            if (_mainMenu != null) HideMainMenu();
            _activeTool = BuildTool.Pan;
            if (city.Camera.Valid && city.Camera.IsFinite)
            {
                RestoreSavedCamera(city.Camera, city.Terrain);
            }
            else
            {
                Vec2 center = city.Terrain.StartPosition;
                if (center.LengthSq == 0) center = new Vec2(595, 500);
                FocusCamera(new Vector3(center.X, city.Terrain.SampleHeight(center.X, center.Z), center.Z));
            }
            RefreshHUD();
            return true;
        }

        private void RestoreSavedCamera(SavedCamera saved, ContinuousHeightmap terrain)
        {
            CancelGesture();
            ClearFollow();
            StopCameraInertia();
            _cameraHeightOffset = 0f;
            float maxBound = terrain.WorldSize;
            float x = Mathf.Clamp(saved.Target.X, 0f, maxBound);
            float z = Mathf.Clamp(saved.Target.Z, 0f, maxBound);
            float surfaceY = terrain.SampleHeight(x, z);
            float y = Mathf.Max(saved.Target.Y, surfaceY);
            _camTarget = new Vector3(x, y, z);
            _camYaw = Mathf.Repeat(saved.Yaw, 360f);
            _camPitch = Mathf.Clamp(saved.Pitch, MinCamPitch, MaxCamPitch);
            _camDistance = Mathf.Clamp(saved.Distance, MinCamDistance, MaxCamDistance);
            UpdateCameraTransform();
        }

        private static System.Threading.Tasks.Task _pendingSaveV2;

        private static bool WriteV2(CitySnapshotStoreV2 store, RestoredCityV2 city, string name)
        {
            _pendingSaveV2?.Wait(); // never write a slot while an autosave is still replacing it
            try { store.Write(city, name); return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            { Debug.LogWarning(ex.Message); return false; }
        }

        // Autosave: snapshot now, encode and write on a worker so the frame does not stall.
        private static void WriteV2InBackground(CitySnapshotStoreV2 store, RestoredCityV2 city, string name)
        {
            if (_pendingSaveV2 != null && !_pendingSaveV2.IsCompleted) return; // the next autosave catches up
            CitySnapshotStoreV2.Document document;
            try { document = store.Capture(city, name); }
            catch (InvalidOperationException ex) { Debug.LogWarning(ex.Message); return; }
            _pendingSaveV2 = System.Threading.Tasks.Task.Run(() =>
            {
                try { store.Persist(document); }
                catch (Exception ex) { Debug.LogWarning(ex.Message); }
            });
        }

        private void UpdateWorldV2()
        {
            var economy = _worldV2.City.Economy;
            if (economy.IsBankrupt) { ShowBankruptcyV2(); return; }
            int debtBefore = economy.TicksInDebt;
            if (_gestureToolV2 != _activeTool) CancelWorldGestureV2();
            if (!WorldInputModalOpen && !IsTextFieldFocused())
            {
                if (RoadToolV2 && Input.GetKeyDown(KeyCode.PageUp)) AdjustV2Elevation(2);
                if (RoadToolV2 && Input.GetKeyDown(KeyCode.PageDown)) AdjustV2Elevation(-2);
                if (Input.GetKey(KeyCode.LeftControl))
                {
                    bool undoKey = Input.GetKeyDown(KeyCode.Z);
                    bool redoKey = Input.GetKeyDown(KeyCode.Y) || (Input.GetKey(KeyCode.LeftShift) && undoKey);
                    if (redoKey || undoKey)
                    {
                        CancelWorldGestureV2();
                        if (redoKey) RedoWorldV2();
                        else UndoWorldV2();
                    }
                }
            }
            long previousTick = _worldV2.City.Economy.TickCount;
            float step = Mathf.Min(Time.deltaTime, .1f);
#if XCITY_CAPTURE_PREVIEW
            if (_demoTrailerStep > 0f) step = _demoTrailerStep;
#endif
            _worldV2.Step(step * _simSpeed);
            UpdateLongPressEyedropperV2();
            if (economy.IsBankrupt) { ShowBankruptcyV2(); return; }
            if (debtBefore == 0 && economy.TicksInDebt > 0)
                ShowToast(UiText.BudgetDebtCountdown(CityBuildRules.BankruptcyTicks - economy.TicksInDebt), ChipKind.Danger, UiIcon.Warning, FindCityCenterFocusV2());
            if (economy.Scenario.TryConsumeOutcome(out var scenarioOutcome))
            {
                if (scenarioOutcome == ScenarioStatusV2.Won)
                {
                    XCityHaptics.Milestone();
                    ShowToast(UiText.ScenarioWonToast(economy.Scenario.Kind), ChipKind.Good, UiIcon.Check, FindCityCenterFocusV2());
                }
                else if (scenarioOutcome == ScenarioStatusV2.Lost)
                {
                    ShowToast(UiText.ScenarioLostToast(economy.Scenario.Kind), ChipKind.Danger, UiIcon.Warning, FindCityCenterFocusV2());
                }
            }
            if (economy.TryConsumePendingMilestone(out var reachedMilestone, out int milestoneReward))
            {
                _audio?.PlayMilestone();
                XCityHaptics.Milestone();
                ShowToast(UiText.MilestoneReachedToast(reachedMilestone.Tier, milestoneReward), ChipKind.Good, UiIcon.Domain, FindCityCenterFocusV2());
            }
            if (economy.Events.TryConsumeNotification(out var startedEvent, out var endedEvent))
            {
                if (startedEvent != CityEventKind.None)
                {
                    bool positive = startedEvent == CityEventKind.Festival;
                    ShowToast(FormatCityEventStartedV2(startedEvent),
                        positive ? ChipKind.Good : ChipKind.Warning,
                        positive ? UiIcon.Domain : UiIcon.Warning,
                        FindCityCenterFocusV2());
                }
                else if (endedEvent != CityEventKind.None)
                {
                    ShowToast(FormatCityEventEndedV2(endedEvent), ChipKind.Neutral, UiIcon.Info);
                }
            }
            var medicalDeath = economy.Incidents.ConsumeMedicalDeath();
            if (medicalDeath.IsValid && _worldV2.City.Buildings.TryGet(medicalDeath, out var household))
                ShowToast(UiText.IncidentMedicalDeath, ChipKind.Warning, UiIcon.Hospital,
                    RoadRibbonRenderer.Vector(household.Position));
            if (economy.Disasters.TryConsumeNotification(out var startedDisaster, out var endedDisaster, out var disasterFocus))
            {
                float focusY = _worldV2.City.Terrain.SampleHeight(disasterFocus.X, disasterFocus.Z);
                var focusWorld = new Vector3(disasterFocus.X, focusY, disasterFocus.Z);
                if (startedDisaster != CityDisasterKind.None)
                {
                    ShowToast(FormatDisasterStartedV2(startedDisaster), ChipKind.Danger,
                        startedDisaster == CityDisasterKind.IndustrialWildfire ? UiIcon.Fire : UiIcon.Warning,
                        focusWorld);
                }
                else if (endedDisaster != CityDisasterKind.None)
                {
                    ShowToast(FormatDisasterEndedV2(endedDisaster), ChipKind.Good, UiIcon.Shield, focusWorld);
                }
            }
            if (_worldV2.City.Economy.TickCount != previousTick)
            {
                if (_infoOpen) RefreshInspectorV2();
                RecordStatisticsV2();
                UpdateFirstHints();
                UpdateTutorialProgress();
            }
            UpdateTutorial();
            RefreshBudgetPanel();
            HandleInput();
            UpdateTerrainToolV2();
            UpdateCameraInertia();
            RefreshTopBarV2();
            RefreshUndoButtons();
            RotateBuildCardArtwork(Time.unscaledTime);
            TickTimelapseV2();
            UpdateToasts();
            UpdateFpsCounter();
            if (Time.unscaledTime >= _nextAutosave) SaveCity(background: true);
        }

        private void DrawWorldV2()
        {
            bool boundary = false;
            float size = _worldV2.City.Terrain.WorldSize;
            if (_isDragging && !MainMenuOpen && !PanToolV2 && !_buildViewOnly &&
                Mathf.Min(Mathf.Min(_camTarget.x, size - _camTarget.x), Mathf.Min(_camTarget.z, size - _camTarget.z)) < _camDistance + 180)
            {
                var ray = _cam.ScreenPointToRay(_lastPointerPos);
                if (new Plane(Vector3.up, _camTarget).Raycast(ray, out float distance))
                {
                    var p = ray.GetPoint(distance);
                    float dx = Mathf.Min(Mathf.Abs(p.x), Mathf.Abs(size - p.x));
                    float dz = Mathf.Min(Mathf.Abs(p.z), Mathf.Abs(size - p.z));
                    boundary = Mathf.Min(dx, dz) < 120;
                }
            }
            _worldV2.UpdatePlayableBoundary(boundary);
            bool undergroundView = !MainMenuOpen &&
                (_worldV2.Overlay == CityOverlayMode.Underground || _activeTool is BuildTool.MetroTunnel or BuildTool.MetroRoute);
            bool pollutionBrush = !MainMenuOpen && !PanToolV2 && UsingDeepZoning && PaintCategoryV2 == ZoneCategory.Residential;
            bool pollutionPreview = !MainMenuOpen && _buildingGhostV2 != null && _buildingGhostV2.activeSelf &&
                (ManualPlacementToolV2 || _transferSourceV2.IsValid);
            _worldV2.DrawPollutionBuffers(pollutionBrush, pollutionPreview ? _pollutionPreviewV2 : default, _transferSourceV2);
            _worldV2.Draw(_cam, _camTarget, !MainMenuOpen && !PanToolV2 &&
                (UsingDeepZoning || ManualPlacementToolV2 && BuildingManagerV2.NeedsRoad(_activeBuildingModel)),
                !MainMenuOpen && !_buildViewOnly && (_activeTool is BuildTool.WaterPipe or BuildTool.Bulldoze),
                UsingDeepZoning ? PaintCategoryV2 : ZoneCategory.None,
                undergroundView);
            _terrainGhostV2?.Animate(Time.unscaledTime);
            _ghostV2?.Refresh(_cam, int.MaxValue);
            SyncWeatherAndClock();
            UpdateAudioMixV2();
        }

        private (int Residential, int Commercial, int Industrial, int Office)? _shownDemandV2;
        private (int Money, int Net)? _shownBalanceV2;
        private (int Population, int Happiness, int MilestoneTier)? _shownPeopleV2;

        private void RefreshHudV2()
        {
            RefreshBuildBar();
            RefreshTerrainControlsV2();
            RefreshInfoViewHUD();
            RefreshCurvatureControls();
            RefreshUndoButtons();
            RefreshTopBarV2();
            RefreshBudgetPanel();
            UpdateTutorialProgress();
            string hint = _buildViewOnly ? UiText.BuildViewHint : _activeTool switch
            {
                BuildTool.Road or BuildTool.Bridge => _startV2.HasValue ? UiText.RoadTapEnd : UiText.RoadTapStart,
                BuildTool.WaterPipe or BuildTool.PowerLine => _startV2.HasValue ? UiText.UtilityLineTapEnd : UiText.UtilityLineTapStart,
                BuildTool.Sidewalk => _startV2.HasValue ? UiText.RoadTapEnd : UiText.RoadTapStart,
                BuildTool.BusRoute => UiText.BusRouteHint,
                BuildTool.MetroTunnel => UiText.MetroTunnelHint,
                BuildTool.MetroRoute => UiText.MetroRouteHint,
                BuildTool.FerryRoute => UiText.FerryHint,
                BuildTool.RailPassengerRoute or BuildTool.RailFreightRoute => UiText.RailRouteHint,
                BuildTool.Overpass => UiText.OverpassHint,
                BuildTool.AvenueOverpass => UiText.AvenueOverpassHint,
                BuildTool.Rail => UiText.RailTrackHint,
                BuildTool.DoubleRail => UiText.DoubleRailHint,
                BuildTool.TrafficLight => UiText.TrafficLightHint,
                BuildTool.Roundabout => UiText.RoundaboutHint,
                BuildTool.TrumpetInterchange => UiText.TrumpetInterchangeHint,
                BuildTool.CloverleafInterchange => UiText.CloverleafInterchangeHint,
                BuildTool.District => UiText.DistrictHint,
                BuildTool.CustomPark or BuildTool.CustomPlaza => UiText.ParkPlacementHint,
                BuildTool.RaiseTerrain or BuildTool.LowerTerrain => UiText.TerraformHint,
                BuildTool.LevelTerrain => UiText.LevelTerrainHint,
                BuildTool.SlopeTerrain => UiText.SlopeTerrainHint,
                BuildTool.SoftenTerrain => UiText.SoftenTerrainHint,
                BuildTool.WaterSource => UiText.WaterSourceHint,
                BuildTool.Bulldoze => UiText.BulldozeHintV2,
                _ when UsingDeepZoning => UiText.DeepZoneHint,
                _ when _activeBuildingModel != BuildingModel.Default => UiText.PlaceBuildingHintV2,
                _ => UiText.PanHintV2
            };
            SetHint(hint);
        }

        private void RefreshTopBarV2()
        {
            if (_moneyValue == null) return;
            var economy = _worldV2.City.Economy;
            var money = (economy.Money, economy.Budget.Net);
            if (_shownBalanceV2 != money)
            {
                _shownBalanceV2 = money;
                _moneyValue.text = economy.Sandbox ? UiText.SandboxMoney : HudFormat.Money(economy.Money);
                _moneyNet.text = economy.Sandbox ? UiText.SandboxMode : HudFormat.Net(economy.Budget.Net, UiText.PerTick);
                _moneyNet.EnableInClassList("x-stat__sub--good", !economy.Sandbox && economy.Budget.Net > 0);
                _moneyNet.EnableInClassList("x-stat__sub--danger", !economy.Sandbox && economy.Budget.Net < 0);
            }
            var people = (economy.Population, economy.Happiness, economy.HighestMilestoneReached);
            if (_shownPeopleV2 != people)
            {
                _shownPeopleV2 = people;
                _peopleValue.text = HudFormat.Count(economy.Population);
                _peopleHappiness.text = UiText.TopBarPeopleSub(economy.Happiness, economy.HighestMilestoneReached);
                _peopleHappiness.tooltip = UiText.CityMilestoneTierLabelEn(economy.HighestMilestoneReached);
            }
            var demand = (economy.ResidentialDemand, economy.CommercialDemand, economy.IndustrialDemand, economy.OfficeDemand);
            if (_shownDemandV2 != demand)
            {
                _shownDemandV2 = demand;
                RefreshRciBars();
            }
            economy.RefreshZoneGrowthAfterEdit();
            RefreshAlertHotspotsV2(economy);
            RefreshCityFeedButton();
            RefreshSpeedButtons();
            RefreshClock();
            RefreshScenarioHud();
        }

        private readonly List<V2.EntityId> _alertBuildingIds = new List<V2.EntityId>(128);
        private readonly List<V2.EntityId> _alertEdgeIds = new List<V2.EntityId>(128);
        private long _alertHotspotTick = -1;
        private int _alertRoadVersion = -1, _alertBuildingVersion = -1, _alertZoneVersion = -1;
        private float _alertLastTrafficScan = -1f;
        private int _sewageAlertCount, _trafficAlertCount, _wasteAlertCount, _deathcareAlertCount;
        private int _occupiedAlertHomes;
        private readonly int[] _incidentAlertCounts = new int[4];

        private void ResetAlertHotspotCacheV2()
        {
            _alertHotspotTick = -1;
            _alertRoadVersion = -1;
            _alertBuildingVersion = -1;
            _alertZoneVersion = -1;
            _alertLastTrafficScan = -1f;
            _sewageAlertCount = _trafficAlertCount = _wasteAlertCount = _deathcareAlertCount = 0;
            ClearAlertHotspots(_powerAlert);
            ClearAlertHotspots(_waterAlert);
            ClearAlertHotspots(_sewageAlert);
            ClearAlertHotspots(_trafficAlert);
            ClearAlertHotspots(_wasteAlert);
            ClearAlertHotspots(_deathcareAlert);
            if (_incidentAlerts != null)
                foreach (var alert in _incidentAlerts) ClearAlertHotspots(alert);
            _occupiedAlertHomes = 0;
            if (_residentialServiceAlerts != null)
                foreach (var alert in _residentialServiceAlerts)
                {
                    ClearAlertHotspots(alert);
                    alert.UncoveredHomes = 0;
                    alert.MissingSchools = 0;
                }
        }

        private static void ClearAlertHotspots(HudAlert alert)
        {
            if (alert == null) return;
            alert.Hotspots.Clear();
            alert.CycleIndex = 0;
        }

        private void AddIncidentHotspot(int index, Vector3 position)
        {
            _incidentAlertCounts[index]++;
            var hotspots = _incidentAlerts[index].Hotspots;
            if (hotspots.Count < MaxAlertHotspots) hotspots.Add(position);
        }

        private void RefreshAlertHotspotsV2(CityEconomyV2 economy)
        {
            var city = _worldV2.City;
            float now = Time.unscaledTime;
            bool buildingsChanged = economy.TickCount != _alertHotspotTick ||
                city.Roads.Version != _alertRoadVersion ||
                city.Buildings.Version != _alertBuildingVersion ||
                city.Zones.Version != _alertZoneVersion;
            bool trafficDue = now - _alertLastTrafficScan >= 0.5f;

            if (buildingsChanged)
            {
                _alertHotspotTick = economy.TickCount;
                _alertRoadVersion = city.Roads.Version;
                _alertBuildingVersion = city.Buildings.Version;
                _alertZoneVersion = city.Zones.Version;

                _powerAlert.Hotspots.Clear();
                _waterAlert.Hotspots.Clear();
                _sewageAlert.Hotspots.Clear();
                _wasteAlert.Hotspots.Clear();
                _deathcareAlert.Hotspots.Clear();
                Array.Clear(_incidentAlertCounts, 0, _incidentAlertCounts.Length);
                foreach (var alert in _incidentAlerts) alert.Hotspots.Clear();
                _occupiedAlertHomes = 0;
                foreach (var alert in _residentialServiceAlerts)
                {
                    alert.Hotspots.Clear();
                    alert.UncoveredHomes = 0;
                    alert.MissingSchools = 0;
                }
                int unlockPopulation = economy.UnlockPopulation;
                _sewageAlertCount = _wasteAlertCount = _deathcareAlertCount = 0;

                bool wasteBacklog = economy.UnlockPopulation >= BuildingCatalog.UnlockPopulation(BuildingModel.Landfill) &&
                    economy.Services.GarbageProduced > economy.Services.GarbageCollected &&
                    economy.Services.GarbageProduced > 0;

                city.Buildings.CopyIds(_alertBuildingIds);
                for (int i = 0; i < _alertBuildingIds.Count; i++)
                {
                    ref var b = ref city.Buildings.GetSimulationRef(_alertBuildingIds[i]);
                    if (b.Type == CellType.BuildingPart) continue;
                    var pos = RoadRibbonRenderer.Vector(b.Position);
                    if (b.Collapsed)
                    {
                        AddIncidentHotspot(1, pos);
                        continue;
                    }
                    if (b.FireRemaining > 0) AddIncidentHotspot(0, pos);
                    if (b.SevereIllnessCount > 0 &&
                        !economy.Incidents.AirOnScene(EmergencyServiceV2.Medical, b.Id) &&
                        (_worldV2.Emergency?.Responders(EmergencyServiceV2.Medical, b.Id, true) ?? 0) == 0)
                        AddIncidentHotspot(2, pos);
                    if (b.ActiveCrime || b.CrimeRisk >= CityIncidentsV2.SeriousCrime) AddIncidentHotspot(3, pos);

                    if (economy.Population > 0 && b.Type == CellType.Residential && b.ResidentCount > 0)
                    {
                        _occupiedAlertHomes++;
                        var missing = CityEconomyV2.MissingResidentialServices(in b, unlockPopulation);
                        foreach (var alert in _residentialServiceAlerts)
                        {
                            if ((missing & alert.Service) == 0) continue;
                            alert.UncoveredHomes++;
                            if (alert.Service == CoverageV2.Education)
                                foreach (var spec in SchoolCatalog.All)
                                    if (spec.Rank == 1 && unlockPopulation >= spec.UnlockPopulation)
                                        alert.MissingSchools |= b.MissingSchoolMask & (1 << (int)spec.Tier);
                            if (alert.Hotspots.Count < MaxAlertHotspots) alert.Hotspots.Add(pos);
                        }
                    }

                    if (UtilitiesV2.IsZone(b.Type))
                    {
                        if (!b.Powered && _powerAlert.Hotspots.Count < MaxAlertHotspots)
                            _powerAlert.Hotspots.Add(pos);
                        if (!b.Watered && _waterAlert.Hotspots.Count < MaxAlertHotspots)
                            _waterAlert.Hotspots.Add(pos);
                        if (!b.Sewered)
                        {
                            _sewageAlertCount++;
                            if (_sewageAlert.Hotspots.Count < MaxAlertHotspots) _sewageAlert.Hotspots.Add(pos);
                        }
                        if (wasteBacklog && !ServiceCoverageV2.HasGarbageService(in b) &&
                            ((b.Type == CellType.Residential && b.ResidentCount > 0) ||
                             (b.Type != CellType.Residential && b.Powered)))
                        {
                            _wasteAlertCount++;
                            if (_wasteAlert.Hotspots.Count < MaxAlertHotspots) _wasteAlert.Hotspots.Add(pos);
                        }
                    }

                    if (b.Type == CellType.Residential && b.HasDeathcareWarning)
                    {
                        _deathcareAlertCount++;
                        if (_deathcareAlert.Hotspots.Count < MaxAlertHotspots) _deathcareAlert.Hotspots.Add(pos);
                    }
                }
            }

            if (buildingsChanged || trafficDue)
            {
                _alertLastTrafficScan = now;
                _trafficAlert.Hotspots.Clear();
                _trafficAlertCount = 0;
                if (economy.Traffic.HasTrafficJam)
                {
                    city.Roads.CopyEdgeIds(_alertEdgeIds);
                    for (int i = 0; i < _alertEdgeIds.Count; i++)
                    {
                        var edgeId = _alertEdgeIds[i];
                        if (!economy.Traffic.IsEdgeJammed(edgeId)) continue;
                        _trafficAlertCount++;
                        if (_trafficAlert.Hotspots.Count < MaxAlertHotspots && city.Roads.TryGetEdge(edgeId, out var edge))
                        {
                            var mid = edge.Curve.Evaluate(0.5f);
                            _trafficAlert.Hotspots.Add(new Vector3(mid.X, mid.Y, mid.Z));
                        }
                    }
                    if (_trafficAlertCount == 0) _trafficAlertCount = Math.Max(1, economy.Traffic.CongestedRoadCount);
                }
            }

            int powerCount = economy.Utilities.UnpoweredZones + economy.WaitingZones(ZoneGrowthReason.NoPower);
            int waterCount = economy.Utilities.UnwateredZones + economy.WaitingZones(ZoneGrowthReason.NoWater);
            int sewageCount = _sewageAlertCount + economy.WaitingZones(ZoneGrowthReason.NoSewage);
            int trafficCount = economy.Traffic.HasTrafficJam ? Math.Max(1, _trafficAlertCount) : 0;

            SetHudWarning(_powerAlert, powerCount);
            SetHudWarning(_waterAlert, waterCount);
            SetHudWarning(_sewageAlert, sewageCount);
            SetHudWarning(_trafficAlert, trafficCount);
            SetHudWarning(_wasteAlert, _wasteAlertCount);
            SetHudWarning(_deathcareAlert, _deathcareAlertCount);
            for (int i = 0; i < _incidentAlerts.Length; i++) SetHudWarning(_incidentAlerts[i], _incidentAlertCounts[i]);
            foreach (var alert in _residentialServiceAlerts)
                SetHudWarning(alert, CityEconomyV2.ResidentialServiceWarningCount(economy.Population,
                    _occupiedAlertHomes, alert.UncoveredHomes));
        }

        private Vector3 FindCityCenterFocusV2()
        {
            var city = _worldV2.City;
            city.Buildings.CopyIds(_alertBuildingIds);
            float sumX = 0f, sumZ = 0f;
            int count = 0;
            for (int i = 0; i < _alertBuildingIds.Count; i++)
            {
                ref var b = ref city.Buildings.GetSimulationRef(_alertBuildingIds[i]);
                if (b.Type != CellType.Residential) continue;
                sumX += b.Position.X;
                sumZ += b.Position.Z;
                count++;
            }
            if (count == 0)
            {
                for (int i = 0; i < _alertBuildingIds.Count; i++)
                {
                    ref var b = ref city.Buildings.GetSimulationRef(_alertBuildingIds[i]);
                    if (b.Type == CellType.BuildingPart) continue;
                    sumX += b.Position.X;
                    sumZ += b.Position.Z;
                    count++;
                }
            }
            if (count > 0)
            {
                float x = sumX / count;
                float z = sumZ / count;
                return new Vector3(x, city.Terrain.SampleHeight(x, z), z);
            }
            Vec2 start = city.Terrain.StartPosition;
            if (start.LengthSq == 0) start = new Vec2(595f, 500f);
            return new Vector3(start.X, city.Terrain.SampleHeight(start.X, start.Z), start.Z);
        }

        private bool GroundV2(Vector2 position, out Vec3 point) => _worldV2.PickGround(_cam.ScreenPointToRay(position), out point);
        private bool RoadToolV2 => _activeTool is BuildTool.Road or BuildTool.Bridge or BuildTool.Overpass or BuildTool.AvenueOverpass or
            BuildTool.Sidewalk;
        private float EffectiveLiftV2 => _liftV2 == 0 && _activeTool is not (BuildTool.Road or BuildTool.Bridge) &&
            !_startSnapV2.IsDeck ? 6 : _liftV2;
        private bool ParkToolV2 => _activeTool is BuildTool.CustomPark or BuildTool.CustomPlaza;
        private bool PolygonToolV2 => _activeTool == BuildTool.District && !_eraseDistrictV2 ||
            _activeTool is BuildTool.CustomPark or BuildTool.CustomPlaza or BuildTool.FarmExtensionV2;
        private bool InspectorToolV2 => _activeTool is BuildTool.SchoolExtensionV2 or BuildTool.FarmExtensionV2;
        private V2.EntityId _actionOwnerV2;
        private Vec2 _actionPointV2;
        private ToolButton _entityActionV2;
        private ToolReview _entityReviewV2;

        private void BeginEntityActionV2()
        {
            if (!_worldV2.City.Buildings.TryGet(_inspectBuildingV2, out var b)) return;
            var tool = b.Type == CellType.School ? BuildTool.SchoolExtensionV2 : BuildTool.FarmExtensionV2;
            CloseInfoView();
            SelectTool(tool);
            _actionOwnerV2 = b.Id;
            ShowToast(UiText.EntityActionHint(tool == BuildTool.FarmExtensionV2), ChipKind.Neutral, UiIcon.Info);
        }

        private void ReviewEntityActionV2(Vec2 point)
        {
            var city = _worldV2.City;
            _actionPointV2 = point;
            bool ready = city.Buildings.TryGet(_actionOwnerV2, out var owner);
            if (_activeTool == BuildTool.FarmExtensionV2)
            {
                ready &= _districtPointsV2.Count >= 3;
                UpdateDistrictGuideV2();
            }
            else if (ready)
            {
                var box = Obb2D.FromAngle(point, 2, 2 * BuildingRules.SchoolWing(owner.Model).Length, -owner.YawRadians);
                Span<Vec2> corners = stackalloc Vec2[4];
                box.GetCorners(corners);
                _districtPointsV2.Clear();
                for (int i = 0; i < 4; i++) _districtPointsV2.Add(corners[i]);
                UpdateDistrictGuideV2();
            }
            _entityReviewV2 ??= new ToolReview(_hud, UiText.UiKitApply, ConfirmEntityActionV2, () => SelectTool(BuildTool.Pan));
            _entityReviewV2.Show("", ready);
        }

        private void ConfirmEntityActionV2()
        {
            var city = _worldV2.City;
            if (!city.Buildings.TryGet(_actionOwnerV2, out var owner)) { SelectTool(BuildTool.Pan); return; }
            BuildingPlacementUndo placement = null;
            bool ok = _activeTool switch
            {
                BuildTool.SchoolExtensionV2 => city.Buildings.TryAttachSchoolWing(owner.Id, _actionPointV2, owner.YawRadians, out placement),
                BuildTool.FarmExtensionV2 => city.Buildings.TryAttachFarmField(owner.Id, _districtPointsV2.ToArray(), out placement),
                _ => false
            };
            if (placement != null) _worldV2.RememberChange(placement.Undo, placement.Redo);
            if (!ok) { ShowToast(UiText.InvalidBuildingSite, ChipKind.Warning, UiIcon.Info); return; }
            _audio?.PlayUpgrade();
            XCityHaptics.Build();
            SelectTool(BuildTool.Pan);
            InspectV2(owner.Footprint.Center);
        }
        private bool PanToolV2 => _buildViewOnly || (_activeTool == BuildTool.Pan && !_transferSourceV2.IsValid);

        private readonly List<V2.EntityId> _anchorEdgesV2 = new List<V2.EntityId>();
        private bool _waitingForEndV2;
        private const float RoadAnchorRadiusV2 = .9f;
        private ToolButton _cancelAnchorV2;

        private void ShowAnchorV2()
        {
            var center = RoadRibbonRenderer.Vector(_startV2.Value) + Vector3.up * .3f;
            var line = ReviewGuideV2(MapPresentationColors.Selected);
            line.loop = true;
            line.positionCount = 16;
            for (int i = 0; i < 16; i++)
            {
                float angle = i * Mathf.PI / 8;
                line.SetPosition(i, center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * RoadAnchorRadiusV2);
            }
            if (RoadToolV2)
            {
                if (_waitingForEndV2) ShowRoadReviewV2();
                return;
            }
            if (_cancelAnchorV2 == null)
            {
                _cancelAnchorV2 = XUi.Button(UiText.Cancel, CancelWorldGestureV2, ButtonKind.Secondary);
                _cancelAnchorV2.AddToClassList("x-anchor-cancel");
                _hud.Add(_cancelAnchorV2);
            }
            SetShown(_cancelAnchorV2, true);
        }

        private void BeginWorldGestureV2(Vector2 position)
        {
            if (IsPointerOverUI(position)) return;
            if (_transferSourceV2.IsValid)
            {
                StopCameraInertia();
                _isDragging = true;
                _transferPinnedV2 = false;
                PreviewTransferAtScreenV2(position);
                return;
            }
            _consumedCampusTap = ManualPlacementToolV2 && InspectPreviewSlotV2(position);
            if (_consumedCampusTap) return;
            if (UsingDeepZoning && _zoneAddingV2)
            {
                _zoneBrushLastV2 = null;
            _pollutionBrushWarnedV2 = false;
            }
            else if (ParkToolV2 && _gestureToolV2 == _activeTool && _districtPointsV2.Count > 0 && !PanToolV2)
            {
                _buildPlacementV2?.Hide();
                _buildingGhostV2?.SetActive(false);
                _siteReviewV2?.Hide();
            }
            else if (!_waitingForEndV2 && !TransitRouteToolV2) CancelWorldGestureV2();
            _gestureToolV2 = _activeTool;
            StopCameraInertia();
            CloseBuildPicker();
            _isDragging = true;
            _gestureStart = _lastPointerPos = position;
            _panMoved = false;
            _gestureBeginTime = Time.unscaledTime;
            _longPressFired = false;
            if (PanToolV2) TryBeginRoadSpanDragV2(position);
            if (PanToolV2 || _waitingForEndV2 || TransitRouteToolV2) return;
            var ray = _cam.ScreenPointToRay(position);
            bool groundHit = _worldV2.PickGround(ray, out var point);
            if (UtilityLineToolV2)
            {
                if (groundHit && SnapUtilityLineV2(point, out _utilityStartV2, out var start))
                {
                    _startV2 = start;
                    ShowAnchorV2();
                }
                return;
            }
            var picked = default(RoadSnapResult);
            bool roadHit = false;
            if (RoadToolV2 && (RoadSnapEnabledV2 || OneWayRoadToolV2))
            {
                var origin = new Vec3(ray.origin.x, ray.origin.y, ray.origin.z);
                var direction = new Vec3(ray.direction.x, ray.direction.y, ray.direction.z);
                float reach = groundHit ? Vec3.Dot(point - origin, direction) + .1f : 4500;
                roadHit = _snapV2.TryPickRoad(_worldV2.City.Roads, origin, direction, reach, out picked) &&
                    (RoadSnapEnabledV2 || IsPickedHighwayV2(picked));
            }
            if (!groundHit && !roadHit) return;
            _startV2 = point;
            if (RoadToolV2)
            {
                _snapV2.Reset();
                _startSnapV2 = roadHit ? picked : SnapRoadV2(point, groundOnly: true);
                _startV2 = ResolveSnapV2(_startSnapV2);
                var roads = _worldV2.City.Roads;
                if (roads.TryGetEdge(_startSnapV2.TargetEdge, out var edge))
                    _anchorTangentV2 = CityWorldV2.Flat(edge.Curve.Tangent(_startSnapV2.EdgeT));
                else if (_startSnapV2.Direction.LengthSq > 0)
                    _anchorTangentV2 = _startSnapV2.Direction;
                else if (_startSnapV2.TargetNode.IsValid)
                {
                    var connected = _anchorEdgesV2;
                    roads.GetConnectedEdges(_startSnapV2.TargetNode, connected);
                    if (connected.Count > 0 && roads.TryGetEdge(connected[0], out edge))
                        _anchorTangentV2 = CityWorldV2.Flat(edge.Curve.Tangent(edge.StartNode == _startSnapV2.TargetNode ? 0 : 1));
                }
                _snapV2.Reset();
            }
            if (RailToolV2) _startV2 = _worldV2.SnapTrackStart(point, _activeTool == BuildTool.MetroTunnel);
            if (RoadToolV2 || RailToolV2) ShowAnchorV2();
            else if (PolygonToolV2) _districtPointsV2.Add(CityWorldV2.Flat(point));
            else if (UsingDeepZoning) PaintZoneV2(CityWorldV2.Flat(point));
            else if (IsTerraformAction(_activeTool)) BeginTerrainStrokeV2(point, position);
            else if (ManualPlacementToolV2) PreviewBuildingV2(point);
            else if (_activeTool == BuildTool.Bulldoze) BeginBulldozeRoadDragV2(CityWorldV2.Flat(point));
        }

        private Vec3 ResolveSnapV2(RoadSnapResult snap)
        {
            var p = snap.Position;
            return snap.Kind is RoadSnapKind.Node or RoadSnapKind.Edge ? p :
                new Vec3(p.X, _worldV2.City.Terrain.SampleHeight(p.X, p.Z), p.Z);
        }

        private void ContinueWorldGestureV2(Vector2 position)
        {
            if (!_isDragging) return;
            if (_terrainPointsV2.Count != 0 && !PanToolV2 && IsTerraformAction(_activeTool))
            {
                ContinueTerrainStrokeV2(position);
                return;
            }
            if (IsPointerOverUI(position)) return;
            if (_transferSourceV2.IsValid)
            {
                PreviewTransferAtScreenV2(position);
                return;
            }
            if (PanToolV2 && _spanDraggingV2)
            {
                UpdateRoadSpanDragV2(position);
                _lastPointerPos = position;
                return;
            }
            if (PanToolV2)
            {
                PanMapGesture(position);
                _lastPointerPos = position;
                return;
            }
            if (!_startV2.HasValue) return;
            if (UtilityLineToolV2)
            {
                if (!GroundV2(position, out var utilityPoint)) return;
                if (_waitingForEndV2 || IsPanMovement(position)) PreviewUtilityLineV2(utilityPoint);
                _lastPointerPos = position;
                return;
            }
            var previousSnap = _endRoadSnapV2;
            if (!PickGestureEndV2(position, out var p)) return;
            if (!_waitingForEndV2 && (RoadToolV2 || RailToolV2) && !IsPanMovement(position)) return;
            if (RoadToolV2)
            {
                if (!_endV2.HasValue || Vec3.DistanceSq(_endV2.Value, p) > 0 ||
                    previousSnap.TargetNode != _endRoadSnapV2.TargetNode || previousSnap.TargetEdge != _endRoadSnapV2.TargetEdge)
                {
                    _endV2 = p;
                    RequoteRoadV2();
                }
            }
            else if (RailToolV2) ShowTrackGuidesV2(_startV2.Value, p, out _, out _);
            else if (UsingDeepZoning) PaintZoneV2(CityWorldV2.Flat(p));
            else if (PolygonToolV2 &&
                (_districtPointsV2.Count == 0 || (_districtPointsV2[_districtPointsV2.Count - 1] - CityWorldV2.Flat(p)).Length >= 4))
            {
                _districtPointsV2.Add(CityWorldV2.Flat(p));
                UpdateDistrictGuideV2();
            }
            else if (ManualPlacementToolV2) PreviewBuildingV2(p);
            else if (_activeTool == BuildTool.Bulldoze && _bulldozeEdgeV2.IsValid && IsPanMovement(position))
                UpdateBulldozeRoadDragV2(CityWorldV2.Flat(p));
            _lastPointerPos = position;
        }

        private void EndWorldGestureV2(Vector2 position)
        {
            if (_consumedCampusTap) { _consumedCampusTap = false; return; }
            if (!_isDragging) return;
            _isDragging = false;
            if (_transferSourceV2.IsValid)
            {
                if (!IsPointerOverUI(position)) PreviewTransferAtScreenV2(position);
                _transferPinnedV2 = true;
                return;
            }
            if (_longPressFired) { _longPressFired = false; return; }
            if (IsPointerOverUI(position)) { CancelWorldGestureV2(); return; }
            if (!PanToolV2 && IsTerraformAction(_activeTool))
            {
                EndTerrainStrokeV2(position);
                return;
            }
            if (!PanToolV2 && UtilityLineToolV2)
            {
                EndUtilityLineGestureV2(position);
                return;
            }
            if (!PanToolV2 && TransitRouteToolV2)
            {
                TapRouteStopV2(_cam.ScreenPointToRay(position));
                return;
            }
            bool placingRoute = !PanToolV2 && (RoadToolV2 || RailToolV2) && _startV2.HasValue;
            if (placingRoute && !_waitingForEndV2 && !IsPanMovement(position))
            {
                _waitingForEndV2 = true;
                ShowAnchorV2();
                return;
            }
            if (PanToolV2 && _spanDraggingV2 && FinishRoadSpanDragV2(position)) return;
            if (PanToolV2)
            {
                if (!_panMoved)
                {
                    if (_driverView) return;
                    var ray = _cam.ScreenPointToRay(position);
                    bool hitGround = _worldV2.PickGround(ray, out var ground);
                    float reach = CityWorldV2.BuildingPickReach(ray, hitGround, ground);
                    if (_worldV2.FindBuilding(ray, reach, out var building, out float buildingDistance))
                    {
                        if (TryInspectBridgeDeckV2(ray, buildingDistance)) return;
                        InspectV2(building.Footprint.Center, buildingHit: building.Id);
                    }
                    else if (TryTapFollowAgentV2(ray)) return;
                    else if (TryInspectBridgeDeckV2(ray, reach)) return;
                    else if (hitGround) InspectV2(CityWorldV2.Flat(ground));
                }
                CancelWorldGestureV2();
                return;
            }
            if (_activeTool == BuildTool.Bulldoze && !_bulldozeDraggingRoadV2 && BulldozeAllows(BulldozeFilterMode.Buildings) &&
                _worldV2.FindBuilding(_cam.ScreenPointToRay(position), out var buildingToRemove))
            {
                ClearBulldozeRoadDragV2();
                ReviewBuildingRemovalV2(buildingToRemove);
                return;
            }
            if (!PickGestureEndV2(position, out var p)) { CancelWorldGestureV2(); return; }
            if (RoadToolV2 && _waitingForEndV2 && !IsPanMovement(position) && _startV2 is Vec3 anchor &&
                Vec3.DistanceSq(p, anchor) <= RoadAnchorRadiusV2 * RoadAnchorRadiusV2)
            {
                CancelWorldGestureV2();
                return;
            }
            var point = CityWorldV2.Flat(p);
            var city = _worldV2.City;
            if (placingRoute)
            {
                _waitingForEndV2 = false;
                SetShown(_cancelAnchorV2, false);
                if (_guideV2 != null) { _guideV2.loop = false; _guideV2.positionCount = 0; }
            }
            if (_activeTool == BuildTool.CampusExtensionV2) { PickCampusSlotV2(point); return; }
            else if (InspectorToolV2) { ReviewEntityActionV2(point); return; }
            else if (RoadToolV2 && _startV2.HasValue)
            {
                _endV2 = p;
                RequoteRoadV2();
                ShowRoadReviewV2();
                if (_quickBuildV2 && _roadPlanV2?.IsValid == true && !_roadLengthConflictV2 &&
                    _roadPlanV2.BridgeLength <= 0) ConfirmRoadV2();
                return;
            }
            else if (RailToolV2 && _startV2.HasValue)
            {
                _endV2 = p;
                ShowRailReviewV2();
                return;
            }
            else if (UsingDeepZoning)
            {
                PaintZoneV2(point);
                FinishZoneStrokeV2();
                return;
            }
            else if (PolygonToolV2)
            {
                if (ParkToolV2 && _districtPointsV2.Count == 1 && !IsPanMovement(position))
                {
                    PreviewBuildingV2(p);
                    SetShown(_buildPlacementV2.Root, true);
                    return;
                }
                UpdateDistrictGuideV2();
                bool ready = _districtPointsV2.Count >= 3;
                bool missingRoad = ready && ParkToolV2 &&
                    !_worldV2.City.Buildings.FindPolygonAccess(_districtPointsV2).IsValid;
                ShowSiteReviewV2(_activeTool == BuildTool.District ? UiText.DistrictHint :
                    missingRoad ? UiText.BuildingNeedsRoad : UiText.ParkPlacementHint, ready && !missingRoad, ConfirmPolygonV2);
                return;
            }
            else if (_activeTool == BuildTool.Bulldoze)
            {
                if (_bulldozeDraggingRoadV2 && _bulldozeEdgeV2.IsValid) FinishBulldozeRoadDragV2(point);
                else
                {
                    ClearBulldozeRoadDragV2();
                    PickDemolitionV2(point);
                }
                return;
            }
            else if (_activeTool == BuildTool.District && _eraseDistrictV2)
            {
                if (_worldV2.City.Districts.TryFindDistrictAt(point, out var district) && _worldV2.RemoveDistrict(district))
                    RefreshInspectorV2();
                return;
            }
            else if (_activeTool == BuildTool.TrafficLight) { ReviewTrafficLightV2(point); return; }
            else if (_activeTool == BuildTool.Roundabout) { ReviewRoundaboutV2(point); return; }
            else if (_activeTool is BuildTool.TrumpetInterchange or BuildTool.CloverleafInterchange) { ReviewInterchangeV2(point); return; }
            else if (_activeTool == BuildTool.WaterSource) { ReviewWaterSourceV2(point); return; }
            else if (ManualPlacementToolV2)
            {
                PreviewBuildingV2(p, showCoverage: true);
                SetShown(_buildPlacementV2.Root, true);
                return;
            }
            CancelWorldGestureV2();
        }

        private bool PickGestureEndV2(Vector2 screen, out Vec3 point)
        {
            _endRoadSnapV2 = default;
            if (!RoadToolV2 || !_startV2.HasValue || (!RoadSnapEnabledV2 && !OneWayRoadToolV2))
                return GroundV2(screen, out point);
            var ray = _cam.ScreenPointToRay(screen);
            bool ground = _worldV2.PickGround(ray, out point);
            var origin = new Vec3(ray.origin.x, ray.origin.y, ray.origin.z);
            var direction = new Vec3(ray.direction.x, ray.direction.y, ray.direction.z);
            float reach = ground ? Vec3.Dot(point - origin, direction) + .1f : 4500;
            if (!_snapV2.TryPickRoad(_worldV2.City.Roads, origin, direction, reach, out var pick) ||
                !(RoadSnapEnabledV2 || IsPickedHighwayV2(pick))) return ground;
            _endRoadSnapV2 = pick;
            point = pick.Position;
            return true;
        }

        private bool IsPickedHighwayV2(RoadSnapResult pick) =>
            _worldV2.City.Roads.TryGetEdge(pick.TargetEdge, out var edge) && edge.Kind == RoadKind.Highway;

        private ToolReview _siteReviewV2;
        private Action _siteActionV2;

        private void ShowSiteReviewV2(string label, bool allowed, Action confirm, string button = UiText.UiKitApply)
        {
            _siteReviewV2 ??= new ToolReview(_hud, button, () => _siteActionV2?.Invoke(), CancelWorldGestureV2);
            _siteActionV2 = confirm;
            _siteReviewV2.Confirm.text = button;
            _siteReviewV2.Show(label, allowed);
        }

        private void ConfirmPolygonV2()
        {
            var city = _worldV2.City;
            var ring = _districtPointsV2.ToArray();
            if (_activeTool == BuildTool.District)
            {
                var id = city.Districts.CreateDistrict(UiText.NewDistrictName(city.Districts.Version + 1), 2, ring);
                if (!city.Districts.TryGetSnapshot(id, out var district))
                {
                    ShowToast(UiText.DistrictNeedsBoundary, ChipKind.Warning, UiIcon.Info);
                    return;
                }
                _worldV2.RememberChange(() => city.Districts.RemoveDistrict(id), () =>
                {
                    city.Districts.RestoreAt(district);
                    return true;
                });
            }
            else
            {
                bool built = _activeTool == BuildTool.CustomPlaza
                    ? city.Buildings.TryPlaceCustomPlaza(ring, out var placement)
                    : city.Buildings.TryPlaceCustomPark(ring, out placement);
                if (!built)
                {
                    bool missingRoad = !city.Buildings.FindPolygonAccess(ring).IsValid;
                    if (missingRoad) ShowSiteReviewV2(UiText.BuildingNeedsRoad, false, ConfirmPolygonV2);
                    ShowToast(missingRoad ? UiText.BuildingNeedsRoad : UiText.InvalidBuildingSite, ChipKind.Warning, UiIcon.Info);
                    return;
                }
                _worldV2.RememberChange(placement.Undo, placement.Redo);
            }
            _audio?.PlayBuild(_activeTool == BuildTool.CustomPark ? BuildMaterialKind.Nature : BuildMaterialKind.Default);
            XCityHaptics.Build();
            CancelWorldGestureV2();
        }

        private bool ManualPlacementToolV2 => _activeBuildingModel != BuildingModel.Default &&
            !PanToolV2 && !UsingDeepZoning && !PolygonToolV2 && !TransitRouteToolV2 &&
            _activeTool != BuildTool.Bulldoze;

        private GameObject _buildingGhostV2;
        private ToolReview _buildPlacementV2;
        private Mesh _buildingGhostMeshV2;
        private Material _buildingGhostMaterialV2;
        private Vec2 _placementPointV2;

        private void EnsureBuildingGhostV2()
        {
            if (_buildingGhostV2 == null)
            {
                _buildingGhostV2 = new GameObject("V2 building preview");
                _buildingGhostV2.transform.SetParent(transform, false);
                _buildingGhostMeshV2 = new Mesh { name = "Building preview" };
                _buildingGhostV2.AddComponent<MeshFilter>().sharedMesh = _buildingGhostMeshV2;
                _buildingGhostMaterialV2 = new Material(_vertexColorMat) { renderQueue = 3000 };
                _buildingGhostMaterialV2.SetFloat("_XCityOpacity", .78f);
                _buildingGhostMaterialV2.SetInt("_XCitySrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _buildingGhostMaterialV2.SetInt("_XCityDstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                var renderer = _buildingGhostV2.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _buildingGhostMaterialV2;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _buildPlacementV2 = new ToolReview(_hud, UiText.UiKitApply, ConfirmManualPlacementV2, CancelWorldGestureV2);
            }
        }

        private BuildingEntity _pollutionPreviewV2;
        private (CityEconomyV2 City, BuildingModel Model, EntityId Edge, sbyte Side, long Tick,
            int Roads, int Buildings, int Funding, int Lines, int Districts, CityPolicy Policies) _coverageSiteV2;
        private float _coverageDistanceV2;
        private int _coverageResidentsV2;

        private void PreviewBuildingV2(Vec3 point, bool showCoverage = false)
        {
            EnsureBuildingGhostV2();
            _placementPointV2 = CityWorldV2.Flat(point);
            var model = _activeBuildingModel;
            bool valid = _worldV2.City.Buildings.TryQuoteManualPlacement(model, _placementPointV2, 0, 1,
                out var building, out var failure, _activeTool == BuildTool.RailFreightStation, _activeBuildingStyle, _starterSewage);
            ClearRoadGhostV2();
            bool tubeHouse = model == BuildingModel.TubeHouse;
            // A cached TubeHouse ghost also contains the apron for its previous road access.
            bool station = CampusCatalog.RoadsideStation(building);
            bool apronChanged = (tubeHouse || station) && (!building.Access.Equals(_campusPreview.Access) ||
                (building.Access.IsValid && (building.YawRadians != _campusPreview.YawRadians ||
                 Vec3.DistanceSq(building.Position, _campusPreview.Position) > 0f)));
            bool wallsChanged = TubeSite.Applies(model) && (_previewNeighbourVersion != _worldV2.City.Buildings.Version ||
                building.YawRadians != _campusPreview.YawRadians || Vec3.DistanceSq(building.Position, _campusPreview.Position) > 0f);
            bool sizeChanged = building.Width != _campusPreview.Width || building.Depth != _campusPreview.Depth;
            _campusPreview = building;
            _pollutionPreviewV2 = building;
            if (!building.Access.IsValid && !valid)
                _pollutionPreviewV2.Footprint = new Obb2D(_placementPointV2, building.Width / 2, building.Depth / 2, 1, 0);
            DrawCampusSlotsV2(building, BuildingExtensionKind.None);
            bool platformChanged = station && (_previewRailVersion != _worldV2.City.Rails.Version ||
                building.FreightStation != _previewFreight);
            if (_lastBuildingGhostModel != model || _lastBuildingGhostStyle != building.Style || apronChanged || wallsChanged || platformChanged || sizeChanged)
            {
                if (_lastBuildingGhostModel != model || _buildingPlacementPriceV2 == null || sizeChanged)
                {
                    _buildingPlacementPriceV2 = UiText.Price(BuildingCatalog.Get(model).Cost, false);
                    if (model == BuildingModel.SewagePlant)
                        _buildingPlacementPriceV2 += " · " + (_starterSewage ? UiText.StarterSewageSize : UiText.StandardSewageSize);
                }
                _lastBuildingGhostModel = model;
                _lastBuildingGhostStyle = building.Style;
                if (building.Type == CellType.Residential) _buildingGhostMaterialV2.EnableKeyword("XCITY_ARCHITECTURE");
                else _buildingGhostMaterialV2.DisableKeyword("XCITY_ARCHITECTURE");
                _buildingPreviewMeshBuilder.Clear();
                _previewNeighbourVersion = _worldV2.City.Buildings.Version;
                _previewRailVersion = _worldV2.City.Rails.Version;
                _previewFreight = building.FreightStation;
                BuildingRendererV2.BuildAtSite(_buildingPreviewMeshBuilder, building, true, _worldV2.City.Buildings, _previewNeighbours,
                    roads: tubeHouse ? _worldV2.City.Roads : null, terrain: _worldV2.City.Terrain);
                _buildingPreviewMeshBuilder.ApplyTo(_buildingGhostMeshV2);
            }
            _buildingGhostV2.SetActive(true);
            _buildingGhostV2.transform.position = RoadRibbonRenderer.Vector(valid || building.Access.IsValid ? building.Position : point);
            _buildingGhostV2.transform.rotation = Quaternion.Euler(0, building.YawRadians * Mathf.Rad2Deg, 0);
            TintBuildingGhostV2(valid);
            _buildPlacementV2.Confirm.SetEnabled(valid);
            string validQuote = valid && CampusCatalog.TryLayout(building, out var previewCampus) && previewCampus.Slots.Length > 0
                ? UiText.CampusPlacementHint(_buildingPlacementPriceV2, previewCampus.Slots.Length)
                : _buildingPlacementPriceV2;
            if (valid && _worldV2.City.Terrain.Resources != null)
            {
                var terrain = _worldV2.City.Terrain;
                if (model == BuildingModel.WindPlant)
                    validQuote += $" · {UiText.NaturalWindCapacity} {UiText.FormatPower(UtilitiesV2.WindCapacityAt(terrain, building.Footprint.Center))}";
                else if (BuildingRules.IsFarm(model))
                    validQuote += $" · {UiText.FarmSoilQuality} {Mathf.RoundToInt(terrain.FarmSuitability(building.Footprint, building.CustomPolygon) * 100)}%";
            }
            string quote = valid ? validQuote : PollutionPlacementFeedbackV2(failure, building);
            if (!valid && !showCoverage && !_buildPlacementV2.Open)
            {
                EnsureLiveMeasureV2();
                _lastRoadMeasureV2 = (-1, -1, -1, 0);
                _roadLiveMeasureV2.text = quote;
                _roadLiveMeasureV2.style.left = 12f;
                _roadLiveMeasureV2.style.top = _hud.resolvedStyle.height * .45f;
                SetShown(_roadLiveMeasureV2, true);
            }
            else if (_roadLiveMeasureV2 != null) SetShown(_roadLiveMeasureV2, false);
            // The review opens on release. Keep the full allocation out of the drag updates.
            _buildPlacementV2.Quote = showCoverage && valid && ServiceCoverageV2.PlacementForecastKind(model) != CoverageV2.None
                ? WithCoverageForecastV2(quote, in building) : quote;
        }

        private string WithCoverageForecastV2(string quote, in BuildingEntity building)
        {
            var city = _worldV2.City.Economy;
            var access = building.Access;
            if (!access.IsValid) return UiText.ServicePlacementForecast(quote, 0);
            var site = (city, building.Model, access.EdgeId, access.Side, city.TickCount, city.Buildings.Roads.Version,
                city.Buildings.Version, city.Buildings.FundingVersion, city.Utilities.LineVersion,
                city.Districts?.Version ?? 0, city.GlobalPolicies);
            if (site != _coverageSiteV2 || Mathf.Abs(access.Distance - _coverageDistanceV2) >= 1f)
            {
                _coverageResidentsV2 = ServiceCoverageV2.ForecastAdditionalResidents(city, building);
                _coverageSiteV2 = site;
                _coverageDistanceV2 = access.Distance;
            }
            return UiText.ServicePlacementForecast(quote, _coverageResidentsV2);
        }

        private void TintBuildingGhostV2(bool valid)
        {
            _buildingGhostMaterialV2.color = valid ? Color.white : new Color(1f, .45f, .45f);
            _buildingGhostMaterialV2.SetFloat("_XCityInvalidPlacement", valid ? 0f : 1f);
            _buildingGhostMaterialV2.SetColor("_XCityGhostTint",
                valid ? new Color(0.18f, 0.92f, 0.76f, 0.85f) : new Color(1.0f, 0.22f, 0.20f, 0.90f));
        }

        private static bool IsPollutionFailure(BuildingPlacementFailure failure) =>
            failure is BuildingPlacementFailure.TooCloseToResidential or BuildingPlacementFailure.TooCloseToWaterSource or BuildingPlacementFailure.PollutedSite;

        private string PollutionPlacementFeedbackV2(BuildingPlacementFailure failure, in BuildingEntity building,
            EntityId ignore = default, EntityId extensionOwner = default)
        {
            string label = TransferPlacementFailureV2(failure);
            var buildings = _worldV2.City.Buildings;
            return IsPollutionFailure(failure) && buildings.PollutionViolation(building, out var blocker, out float distance,
                out _, ignore, extensionOwner) && buildings.TryGet(blocker, out var source)
                ? UiText.PollutionClearance(label, UiText.InspectorBuildingName(source), distance) : label;
        }

        private static string TransferPlacementFailureV2(BuildingPlacementFailure failure) => failure switch
        {
            BuildingPlacementFailure.Road => UiText.CampusIssue(CampusIssue.Road),
            BuildingPlacementFailure.Slope => UiText.CampusIssue(CampusIssue.Slope),
            BuildingPlacementFailure.Water => UiText.CampusIssue(CampusIssue.Water),
            BuildingPlacementFailure.Blocked => UiText.CampusIssue(CampusIssue.Blocked),
            BuildingPlacementFailure.OutsideMap => UiText.CampusIssue(CampusIssue.OutsideMap),
            BuildingPlacementFailure.Rail => UiText.CampusIssue(CampusIssue.Rail),
            BuildingPlacementFailure.Gate => UiText.BuildingNeedsRoad,
            BuildingPlacementFailure.NeedsForest => UiText.BuildingNeedsForest,
            BuildingPlacementFailure.TooCloseToResidential => UiText.PollutionNearHomes,
            BuildingPlacementFailure.TooCloseToWaterSource => UiText.PollutionNearWater,
            BuildingPlacementFailure.PollutedSite => UiText.PollutionSensitiveSite,
            BuildingPlacementFailure.NeedsShore => UiText.BuildingNeedsShore,
            BuildingPlacementFailure.NeedsRoad => UiText.BuildingNeedsRoad,
            BuildingPlacementFailure.InsufficientFunds => UiText.CampusFunds,
            BuildingPlacementFailure.AlreadyBuilt => UiText.LandmarkAlreadyBuilt,
            BuildingPlacementFailure.Unsupported => UiText.InspectorTransferUnavailable,
            _ => UiText.InvalidBuildingSite
        };

        private readonly MeshBuilder _buildingPreviewMeshBuilder = new MeshBuilder(true);
        private readonly List<EntityId> _previewNeighbours = new List<EntityId>(16);
        private int _previewNeighbourVersion = -1;
        private int _previewRailVersion = -1;
        private bool _previewFreight;
        private BuildingModel _lastBuildingGhostModel;
        private byte _lastBuildingGhostStyle;
        private string _buildingPlacementPriceV2;

        private void ConfirmManualPlacementV2()
        {
            BuildingModel placedModel = _activeBuildingModel;
            if (!_worldV2.PlaceBuilding(placedModel, _placementPointV2, _activeTool == BuildTool.RailFreightStation,
                _activeBuildingStyle, starterSewage: _starterSewage))
            {
                // The road or available budget may have changed while the review was open.
                PreviewBuildingV2(new Vec3(_placementPointV2.X, _campusPreview.Position.Y, _placementPointV2.Z));
                ShowToast(_buildPlacementV2.Quote, ChipKind.Warning, UiIcon.Info);
                return;
            }
            CancelWorldGestureV2();
            _audio?.PlayBuild(ClassifyBuildMaterial(placedModel));
            XCityHaptics.Build();
        }

        private const float LongPressSeconds = 0.4f;
        private float _gestureBeginTime;
        private bool _longPressFired;

        private void UpdateLongPressEyedropperV2()
        {
            if (!_isDragging || _longPressFired || _panMoved || _activeTool != BuildTool.Pan || _buildViewOnly ||
                _spanDraggingV2 || _driverView || _waitForTouchRelease || _photoMode || WorldInputModalOpen) return;
            if (Time.unscaledTime - _gestureBeginTime < LongPressSeconds) return;
            float limit = 12f * Screen.height / 720f;
            if ((_lastPointerPos - _gestureStart).sqrMagnitude > limit * limit) return;
            _longPressFired = true;
            if (_worldV2.FindBuilding(_cam.ScreenPointToRay(_gestureStart), out var building))
            {
                PickEyedropperV2(building.Footprint.Center, building.Id);
                return;
            }
            if (!PickGestureEndV2(_gestureStart, out var p)) return;
            PickEyedropperV2(CityWorldV2.Flat(p));
        }

        private void PickEyedropperV2(Vec2 point, EntityId buildingHit = default)
        {
            string label;
            if (_worldV2.City.Buildings.TryGet(buildingHit, out var building) || _worldV2.FindBuilding(point, out building))
            {
                if (!TryPickBuildingToolV2(building)) return;
                label = UiText.InspectorBuildingName(building);
            }
            else if (_worldV2.FindRoad(point, out var road))
            {
                if (!TryPickRoadToolV2(road)) return;
                label = UiText.RoadKind(road.Kind);
            }
            else return;
            XCityHaptics.Build();
            ShowToast(UiText.EyedropperPicked(label), ChipKind.Good, UiIcon.Check);
        }

        private bool TryPickRoadToolV2(RoadEdge road)
        {
            RoadType type = road.Kind switch
            {
                RoadKind.OneWay => RoadType.OneWay,
                RoadKind.Pedestrian => RoadType.Pedestrian,
                RoadKind.Highway => RoadType.Highway,
                // The build picker uses the street option for avenues and boulevards too.
                _ => RoadType.Street
            };
            if (!FindBuildOptionV2(o => o.Tool == BuildTool.Road && o.RoadType == type && !o.IsFolder, out var category, out var option))
                return false;
            if (option.UnlockPopulation > BuildUnlockPopulation) return false;
            PickBuildOption(category, option);
            _roadLanesV2 = RoadProfile.LaneCountOf(road.Kind, road.LaneFlags);
            _roadTreesV2 = RoadProfile.HasTrees(road.Kind, road.LaneFlags);
            _roadWidePedV2 = RoadProfile.IsWidePedestrian(road.Kind, road.LaneFlags);
            RefreshRoadQuickToolbarV2();
            return true;
        }

        private bool TryPickBuildingToolV2(BuildingEntity building)
        {
            if (building.ExtensionKind != BuildingExtensionKind.None || building.Type == CellType.BuildingPart) return false;
            var model = building.Model;
            if (model != BuildingModel.Default &&
                FindBuildOptionV2(o => !o.IsFolder && o.Model == model && o.ExtraTool == ExtraBuildBarTool.None &&
                    IsCustomParkTool(o.Tool) == (building.CustomPolygon != null), out var category, out var option))
            {
                if (option.UnlockPopulation > BuildUnlockPopulation) return false;
                PickBuildOption(category, option);
                if (model == BuildingModel.SewagePlant)
                    PickSewageSize(BuildingCatalog.IsStarterSewage(model, building.Width, building.Depth));
                return true;
            }
            BuildTool tool = building.Type switch
            {
                CellType.Residential => BuildTool.Residential,
                CellType.Commercial => BuildTool.Commercial,
                CellType.Industrial => BuildTool.Industrial,
                _ => BuildTool.Pan
            };
            if (tool == BuildTool.Pan) return false;
            if (FindBuildOptionV2(o => !o.IsFolder && o.Tool == tool && o.Model == BuildingModel.Default, out var cat, out var opt))
                PickBuildOption(cat, opt);
            else SelectTool(tool);
            return true;
        }

        private bool FindBuildOptionV2(Func<BuildOption, bool> match, out BuildCategory category, out BuildOption option)
        {
            category = null; option = null;
            if (_buildCategories == null) return false;
            for (int c = 0; c < _buildCategories.Length; c++)
                if (FindBuildOptionV2(_buildCategories[c], match, out category, out option)) return true;
            return false;
        }

        private static bool FindBuildOptionV2(BuildCategory root, Func<BuildOption, bool> match, out BuildCategory category, out BuildOption option)
        {
            category = null; option = null;
            if (root.IsMap) return false;
            for (int i = 0; i < root.Options.Length; i++)
            {
                var o = root.Options[i];
                if (o.IsFolder)
                {
                    if (FindBuildOptionV2(o.SubCategory, match, out category, out option)) return true;
                    continue;
                }
                if (!match(o)) continue;
                category = root; option = o;
                return true;
            }
            return false;
        }

        private bool TryInspectBridgeDeckV2(Ray ray, float reach)
        {
            var origin = new Vec3(ray.origin.x, ray.origin.y, ray.origin.z);
            var direction = new Vec3(ray.direction.x, ray.direction.y, ray.direction.z);
            if (!_snapV2.TryPickRoad(_worldV2.City.Roads, origin, direction, reach, out var hit) ||
                hit.Elevation != RoadElevationMode.Bridge) return false;
            InspectV2(CityWorldV2.Flat(hit.Position), hit.TargetEdge);
            return true;
        }

        private void InspectV2(Vec2 point, EntityId bridgeDeck = default, EntityId buildingHit = default)
        {
            _infoCollapsed = false;
            _inspectBuildingV2 = bridgeDeck.IsValid ? default : buildingHit.IsValid ? buildingHit :
                _worldV2.FindBuilding(point, out var b) ? b.Id : default;
            _inspectBusStopV2 = !bridgeDeck.IsValid && !_inspectBuildingV2.IsValid &&
                FindBusStopV2(point, out var stop) ? stop.Id : default;
            _inspectRoadV2 = bridgeDeck;
            if (!bridgeDeck.IsValid && !_inspectBuildingV2.IsValid && !_inspectBusStopV2.Value.IsValid &&
                _worldV2.FindRoad(point, out var road)) _inspectRoadV2 = road.Id;
            _inspectSignalNodeV2 = default;
            if (_worldV2.City.Roads.TryGetEdge(_inspectRoadV2, out var hit))
            {
                float toStart = (point - CityWorldV2.Flat(hit.Curve.P0)).LengthSq;
                float toEnd = (point - CityWorldV2.Flat(hit.Curve.P3)).LengthSq;
                if (Mathf.Min(toStart, toEnd) <= 36) _inspectSignalNodeV2 = toStart <= toEnd ? hit.StartNode : hit.EndNode;
            }
            _inspectDistrictV2 = default;
            if (SelectedOverlay == CityOverlayMode.District)
                _worldV2.City.Districts.TryFindDistrictAt(point, out _inspectDistrictV2);
            _inspectZoneV2 = !_inspectBuildingV2.IsValid && !_inspectRoadV2.IsValid &&
                _worldV2.FindZone(point, out var zone) ? zone.Id : default;
            if (SelectedTargetV2 == default && _pinnedV2 != default) SelectedTargetV2 = _pinnedV2;
            RefreshInspectorV2();
        }

        private void RefreshInspectorV2()
        {
            if (_entityActionV2 == null) return;
            var city = _worldV2.City;
            string title = null, subtitle = "", body = "", capacityMetric = "";
            int occupied = 0, capacity = 0;
            bool hasBuilding = city.Buildings.TryGet(_inspectBuildingV2, out var building);
            if (city.Districts.TryGetSummary(_inspectDistrictV2, out var selectedDistrict))
            {
                title = selectedDistrict.Name;
                subtitle = UiText.DistrictArea(selectedDistrict.Area);
            }
            else if (hasBuilding)
            {
                title = UiText.InspectorBuildingName(building);
                if (building.Collapsed) AddDetail(UiText.CollapseCountdown(building.CollapseCleanupDays));
                else
                {
                    if (building.FireRemaining > 0)
                        AddDetail(UiText.FireCountdown(building.FireRemaining,
                            city.Economy.Incidents.AirOnScene(EmergencyServiceV2.Fire, building.Id) ||
                            (_worldV2.Emergency?.Responders(EmergencyServiceV2.Fire, building.Id, true) ?? 0) > 0,
                            CityIncidentsV2.HasProtectedUtilityEquipment(in building)));
                    if (building.MildIllnessCount + building.SevereIllnessCount > 0)
                    {
                        AddDetail(UiText.IllnessStatus(in building));
                        if (building.IllnessKindMask != 0)
                            AddDetail(UiText.IllnessCause((IllnessKindV2)building.IllnessKindMask));
                    }
                    if (building.ActiveCrime || building.CrimeRisk > 0 || building.CrimeLossTicks > 0 ||
                        (CityIncidentsV2.CrimeSite(in building) && city.Economy.Population >= CityIncidentsV2.SafetyPopulation))
                        AddDetail(UiText.CrimeStatus(in building));
                    int detention = CityIncidentsV2.DetentionCapacity(city.Buildings, in building);
                    if (detention > 0) AddDetail(UiText.DetentionStatus(building.DetainedCount, detention));
                }
                if (building.Type == CellType.Residential &&
                    (city.Economy.Fields.SampleAirPollution(building.Footprint.Center) >= 12f ||
                     city.Economy.Fields.SampleNoisePollution(building.Footprint.Center) >= 20f) &&
                    PollutionSeparationRules.FindNearestSource(building.Footprint.Center, city.Buildings, out var polluter, out float polluterDistance))
                    AddDetail(UiText.PollutionNearestSource(UiText.InspectorBuildingName(polluter), polluterDistance));
                if (city.Terrain.Resources is MapResourcesV2 resources)
                {
                    if (building.Model == BuildingModel.WindPlant)
                        AddDetail($"{UiText.NaturalWindCapacity} {UiText.FormatPower(UtilitiesV2.WindCapacityAt(city.Terrain, building.Footprint.Center))}");
                    else if (BuildingRules.IsFarm(building.Model))
                        AddDetail($"{UiText.FarmSoilQuality} {Mathf.RoundToInt(city.Terrain.FarmSuitability(building.Footprint, building.CustomPolygon) * 100)}%");
                    else if (building.Model == BuildingModel.ForestryDepot)
                        AddDetail($"{UiText.ForestStockLabel} {resources.Stock(resources.ForestNear(building.Footprint.Center))} / {MapResourcesV2.ForestCapacity}");
                }
                if (building.IsSmallIndustrialWorkshop)
                    AddDetail(UiText.IndustrialJobs(ServiceCatalog.Jobs(UtilitiesV2.Facts(building))));
                string kind = building.ExtensionKind == BuildingExtensionKind.None ? UiText.InspectorBuildingType(building.Type) : UiText.CampusSlots;
                subtitle = UiText.InspectorLevel(kind, building.Level);
                occupied = building.ResidentCount;
                capacity = HousingRules.Capacity(UtilitiesV2.Facts(building));
                int resAnnexes = city.Buildings.CountExtensions(building.Id, BuildingExtensionKind.ResidentialTowerAnnex);
                if (capacity > 0 && resAnnexes > 0) capacity = (capacity * (100 + 35 * resAnnexes) + 50) / 100;
                capacityMetric = UiText.InspectorResidents;
                if (!building.ParentBuildingId.IsValid && CampusCatalog.TryLayout(building, out var campus))
                {
                    int extensions = city.Buildings.CountExtensions(building.Id);
                    int fleetLimit = city.Buildings.FleetLimits.MaxVehicles(building.Id);
                    if (capacity == 0)
                    {
                        occupied = extensions;
                        capacity = campus.Slots.Length;
                        capacityMetric = UiText.CampusSlots;
                    }
                    else if (campus.Slots.Length > 0)
                    {
                        AddDetail(UiText.CampusExtensionProgress(extensions, campus.Slots.Length));
                    }
                    if (building.Model == BuildingModel.FarmWarehouse)
                        AddDetail(UiText.CampusStorage(CityBuildRules.FarmWarehouseCapacity *
                            city.Buildings.CapacityPercent(building.Id, BuildingExtensionKind.Silo) / 100));
                    if (building.Model == BuildingModel.CargoPort || BuildingRules.IsRailStation(building.Model))
                    {
                        int builtContainers = (city.Buildings.CountExtensions(building.Id, BuildingExtensionKind.ContainerYard) +
                            city.Buildings.CountExtensions(building.Id, BuildingExtensionKind.FreightPlatformWing)) *
                            CampusCatalog.ContainersPerYard;
                        int containerSlots = 0;
                        foreach (var slot in campus.Slots)
                            if (slot.Allows(BuildingExtensionKind.ContainerYard) || slot.Allows(BuildingExtensionKind.FreightPlatformWing))
                                containerSlots++;
                        AddDetail(UiText.CampusContainers(builtContainers, Math.Max(1, containerSlots) * CampusCatalog.ContainersPerYard));
                    }
                    if (building.Model == BuildingModel.Cemetery)
                    {
                        occupied = building.BuriedCount;
                        capacity = DeathcareDispatchV2.CemeteryCapacity(city.Buildings, building.Id);
                        capacityMetric = UiText.InspectorCemeteryPlots;
                        body = UiText.InspectorCemeteryOccupancy(occupied, capacity);
                        AddDetail(UiText.InspectorActiveHearses(_worldV2.Deathcare?.Deployed(building.Id) ?? 0, fleetLimit));
                    }
                    else if (building.Model == BuildingModel.Crematorium)
                    {
                        occupied = building.DailyProcessed;
                        capacity = DeathcareDispatchV2.CrematoriumCapacity(city.Buildings, building.Id);
                        capacityMetric = UiText.InspectorCrematoriumMetric;
                        body = UiText.InspectorCrematoriumDaily(occupied, capacity);
                        AddDetail(UiText.InspectorActiveHearses(_worldV2.Deathcare?.Deployed(building.Id) ?? 0, fleetLimit));
                    }
                }
                if (building.UpgradeFlags != BuildingUpgradeFlags.None)
                    AddDetail(UiText.InPlaceUpgradeSummary(building.UpgradeFlags));
                if (city.Districts.TryGetSummary(building.DistrictId, out var district)) AddDetail(district.Name);
            }
            else if (city.Transit.TryGetStop(_inspectBusStopV2, out var inspectedStop))
            {
                title = UiText.BusStop;
                AddDetail(UiText.TransitStopWaiting(_worldV2.TransitOperations.WaitingAtStop(inspectedStop.Id.Value)));
            }
            bool hasRoad = false;
            RoadEdge inspectedRoadEdge = default;
            if (title == null)
            {
                if (city.Roads.TryGetEdge(_inspectRoadV2, out inspectedRoadEdge))
                {
                    hasRoad = true;
                    title = UiText.InspectorRoadTitle(inspectedRoadEdge);
                    subtitle = UiText.RoadSpeedSubtitle(inspectedRoadEdge.Length, RoadProfile.Get(inspectedRoadEdge).SpeedLimit);
                    if (inspectedRoadEdge.Elevation == RoadElevationMode.Bridge)
                        body = UiText.RoadBridgeQuote(inspectedRoadEdge.Bridge.Style,
                            inspectedRoadEdge.Bridge.Style == RoadBridgeStyle.Legacy ? inspectedRoadEdge.Length : inspectedRoadEdge.Bridge.SpanLength,
                            float.PositiveInfinity);
                }
                else if (city.Zones.TryGetSlot(_inspectZoneV2, out var slot))
                {
                    title = UiText.ZoneCategory(slot.Category);
                    body = UiText.Density(slot.Density);
                    if (slot.Category != ZoneCategory.None && !slot.OccupyingBuilding.IsValid)
                        body += "\n" + (slot.Row > 0 ? UiText.ZoneInteriorRow :
                            UiText.ZoneGrowth(city.Economy.GrowthReason(slot), slot.Category));
                }
                else if (_overviewOpen)
                {
                    title = UiText.OverviewTitle;
                    subtitle = UiText.MapStyleName((int)city.Map.Style);
                }
            }

            bool open = !_infoCollapsed && title != null && ViewingMap && _openBuildCategory == null && !MainMenuOpen;
            if (open)
            {
                _infoTitle.text = title;
                _infoSubtitle.text = subtitle;
                SetShown(_infoSubtitle, subtitle.Length > 0);
                _infoBody.text = body;
                SetShown(_infoBody, body.Length > 0);
                RefreshInspectorBuilding(hasBuilding ? building : default, capacity > 0 ? occupied : 0, capacity, capacityMetric, hasRoad, inspectedRoadEdge);
                RefreshEntityControlsV2(building);
                ConfigureInspectorTabs(hasBuilding, hasRoad, building);
            }
            else
            {
                SetShown(_infoMenu, false);
                CloseInspectorDemolitionV2();
            }
            bool action = open && hasBuilding && !building.ParentBuildingId.IsValid &&
                building.Type != CellType.FarmField && (building.Model == BuildingModel.RiceFarm || building.Model == BuildingModel.VegetableFarm);
            SetShown(_infoCleanupV2, open && hasBuilding && building.Collapsed);
            SetShown(_entityActionV2, action);
            if (action) _entityActionV2.text = UiText.FarmExpand;
            _infoOpen = open;
            _hud.EnableInClassList("x-hud--inspecting", open);
            SetShown(_infoPanel, open);
            if (!open) CloseRoadEditV2();
            SyncInfoHandleVisibility();
            UpdateInspectedOutline(open, hasBuilding ? building : default);

            void AddDetail(string detail) => body = body.Length == 0 ? detail : body + "\n" + detail;
        }

        private LineRenderer GuideV2()
        {
            if (_guideV2 != null) return _guideV2;
            var root = new GameObject("V2 placement guide");
            root.transform.SetParent(transform, false);
            _guideV2 = root.AddComponent<LineRenderer>();
            _guideV2.sharedMaterial = _roadMat;
            _guideV2.widthMultiplier = .28f;
            return _guideV2;
        }

        private Material ReviewGuideMaterialV2
        {
            get
            {
                if (_reviewGuideMaterialV2 == null)
                {
                    _reviewGuideMaterialV2 = new Material(Resources.Load<Shader>("XCityOverlay"));
                    _reviewGuideMaterialV2.SetFloat("_UseVertexAlpha", 1);
                }
                return _reviewGuideMaterialV2;
            }
        }

        private LineRenderer ReviewGuideV2(Color color)
        {
            var line = GuideV2();
            line.sharedMaterial = ReviewGuideMaterialV2;
            line.startColor = line.endColor = color;
            return line;
        }

        private void UpdateDistrictGuideV2()
        {
            var line = GuideV2();
            line.loop = _districtPointsV2.Count > 2;
            line.positionCount = _districtPointsV2.Count;
            for (int i = 0; i < _districtPointsV2.Count; i++)
            {
                var p = _districtPointsV2[i];
                line.SetPosition(i, new Vector3(p.X, _worldV2.City.Terrain.SampleHeight(p.X, p.Z) + .25f, p.Z));
            }
        }

        private readonly HashSet<V2.EntityId> _zoneSelectionV2 = new HashSet<V2.EntityId>();
        private readonly HashSet<V2.EntityId> _zonePreviewValidIdsV2 = new HashSet<V2.EntityId>();
        private ZoneStripOverlayV2 _zonePreviewV2;
        private ToolReview _zoneReviewV2;
        private Vec2? _zoneBrushLastV2;
        private bool _zoneAddingV2, _zoneFirstHintShownV2;
        private int _zoneValidV2;
        private ZoneCategory PaintCategoryV2 => _activeTool == BuildTool.Residential ? ZoneCategory.Residential :
            _activeTool == BuildTool.Commercial ? ZoneCategory.Commercial : ZoneCategory.Industrial;
        private ZoneDensity PaintDensityV2 => (ZoneDensity)(FrontageZoneDensity ?? Density.Low);

        private void CommitZoneStrokeV2()
        {
            var city = _worldV2.City;
            var zones = city.Zones;
            zones.SyncWithRoadNetwork();
            var before = new Dictionary<V2.EntityId, ZoneSlot>(_zoneValidV2);
            var after = new Dictionary<V2.EntityId, ZoneSlot>(_zoneValidV2);
            var category = PaintCategoryV2;
            var density = PaintDensityV2;
            foreach (var id in _zonePreviewValidIdsV2)
            {
                if (!zones.TryGetSlot(id, out var slot) || !ZoneStripSystem.CanPaint(slot, category, density) ||
                    category == ZoneCategory.Residential && city.Economy.ResidentialZoneViolation(slot, out _, out _)) continue;
                before.Add(id, slot);
                slot.Category = category;
                slot.Density = density;
                after.Add(id, slot);
            }
            if (before.Count == 0 || before.Count != _zoneValidV2 || !zones.ApplyPaintHistory(before, after, true))
            {
                RefreshZonePreviewV2();
                ShowToast(UiText.ZoneSelectionChanged, ChipKind.Warning, UiIcon.Info);
                return;
            }
            _worldV2.RememberChange(() => Apply(after, before), () => Apply(before, after));
            city.Economy.RefreshZoneGrowthReport(refreshUtilities: true);
            if (!_zoneFirstHintShownV2 && (city.Economy.WaitingZones(ZoneGrowthReason.NoPower) > 0 ||
                city.Economy.WaitingZones(ZoneGrowthReason.NoWater) > 0 || city.Economy.WaitingZones(ZoneGrowthReason.NoSewage) > 0))
            {
                _zoneFirstHintShownV2 = true;
                ShowToast(UiText.ZoneFirstUtilities, ChipKind.Warning, UiIcon.Info);
            }
            CancelWorldGestureV2();
            RefreshTopBarV2();

            bool Apply(IReadOnlyDictionary<V2.EntityId, ZoneSlot> from, IReadOnlyDictionary<V2.EntityId, ZoneSlot> to)
            {
                if (!zones.ApplyPaintHistory(from, to)) return false;
                city.Economy.RefreshZoneGrowthReport();
                return true;
            }
        }

        private void PaintZoneV2(Vec2 p)
        {
            var zones = _worldV2.City.Zones;
            var last = _zoneBrushLastV2 ?? p;
            float length = (p - last).Length;
            if (_zoneBrushLastV2.HasValue && length < .25f) return;
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / 2));
            int count = _zoneSelectionV2.Count;
            for (int i = 1; i <= steps; i++)
            {
                var point = Vec2.Lerp(last, p, i / (float)steps);
                if (PaintDensityV2 == ZoneDensity.AutomaticResidential)
                    zones.CollectAutomaticResidentialSlots(point, FillZoneSideV2, _zoneSelectionV2);
                else if (PaintCategoryV2 == ZoneCategory.Residential && PaintDensityV2 == ZoneDensity.High)
                    zones.CollectUrbanApartmentSlots(point, FillZoneSideV2, _zoneSelectionV2);
                else if (ZoneStripSystem.UsesSmallIndustrialLots(PaintCategoryV2, PaintDensityV2))
                    zones.CollectWorkshopPaintSlots(point, FillZoneSideV2, _zoneSelectionV2);
                else if (PaintCategoryV2 == ZoneCategory.Industrial)
                    zones.CollectIndustrialPaintSlots(point, PaintDensityV2, FillZoneSideV2, _zoneSelectionV2);
                else if (PaintCategoryV2 == ZoneCategory.Commercial)
                    zones.CollectCommercialPaintSlots(point, PaintDensityV2, FillZoneSideV2, _zoneSelectionV2);
                else
                    zones.CollectPaintSlots(point, FillZoneSideV2, _zoneSelectionV2);
            }
            _zoneBrushLastV2 = p;
            if (count != _zoneSelectionV2.Count)
            {
                FilterPollutedPaintV2(showWarning: true);
                RefreshZonePreviewV2();
            }
        }

        private readonly List<EntityId> _pollutedPaintV2 = new List<EntityId>();
        private bool _pollutionBrushWarnedV2;

        private void FilterPollutedPaintV2(bool showWarning)
        {
            if (PaintCategoryV2 != ZoneCategory.Residential) return;
            var city = _worldV2.City;
            EntityId blocker = default;
            float required = 0;
            _pollutedPaintV2.Clear();
            foreach (var id in _zoneSelectionV2)
            {
                if (!city.Zones.TryGetSlot(id, out var slot) ||
                    !city.Economy.ResidentialZoneViolation(slot, out var source, out float radius)) continue;
                _pollutedPaintV2.Add(id);
                blocker = source;
                required = radius;
            }
            foreach (var id in _pollutedPaintV2) _zoneSelectionV2.Remove(id);
            if (showWarning && !_pollutionBrushWarnedV2 && city.Buildings.TryGet(blocker, out var polluter))
            {
                _pollutionBrushWarnedV2 = true;
                ShowToast(UiText.PollutionClearance(UiText.PollutionResidentialZone,
                    UiText.InspectorBuildingName(polluter), required), ChipKind.Warning, UiIcon.Info);
            }
        }

        private void RefreshZonePreviewV2()
        {
            FilterPollutedPaintV2(showWarning: false);
            _zonePreviewV2 ??= new ZoneStripOverlayV2(_worldV2.City.Zones, transform);
            _zonePreviewV2.ShowPaintPreview(_zoneSelectionV2, PaintCategoryV2, PaintDensityV2, _zonePreviewValidIdsV2);
            _zoneValidV2 = _zonePreviewValidIdsV2.Count;
            if (_zoneReviewV2?.Open == true) _zoneReviewV2.Show(UiText.ZoneReview(_zoneValidV2), _zoneValidV2 > 0);
        }

        private void FinishZoneStrokeV2()
        {
            if (_zoneSelectionV2.Count == 0) { CancelWorldGestureV2(); return; }
            RefreshZonePreviewV2();
            if (_quickBuildV2 && _zoneValidV2 > 0) { CommitZoneStrokeV2(); return; }
            if (_zoneReviewV2 == null)
            {
                _zoneReviewV2 = new ToolReview(_hud, UiText.ZoneConfirm, CommitZoneStrokeV2, CancelWorldGestureV2);
                _zoneReviewV2.AddAction(UiText.ZoneAddMore, AddZoneStrokeV2);
            }
            _zoneAddingV2 = false;
            _zoneReviewV2.Show(UiText.ZoneReview(_zoneValidV2), _zoneValidV2 > 0);
            RefreshBuildingStylePicker();
        }

        private void AddZoneStrokeV2()
        {
            _zoneAddingV2 = true;
            _zoneReviewV2.Hide();
            RefreshBuildingStylePicker();
        }

        private void AdjustV2Elevation(float delta)
        {
            float current = EffectiveLiftV2;
            if (!_elevationAdjustedV2 && _startSnapV2.IsDeck)
                current = _endV2.HasValue ? _quotedLiftV2 :
                    _startSnapV2.Position.Y - _worldV2.City.Terrain.SampleHeight(_startSnapV2.Position.X, _startSnapV2.Position.Z);
            _liftV2 = Mathf.Clamp(Mathf.Round(current / 2) * 2 + delta, -30, 30);
            _elevationAdjustedV2 = true;
            if (_endV2.HasValue) RequoteRoadV2();
            if (_startV2.HasValue) ShowRoadReviewV2();
        }

        private void RequoteRoadV2()
        {
            if (!_startV2.HasValue || !_endV2.HasValue) return;
            if (_bridgeAlignmentAppliedV2) ClearBridgeAlignmentGuidesV2();
            _bridgeAlignmentAppliedV2 = false;
            _bridgeAlignmentIssueV2 = "";
            var city = _worldV2.City;
            var start = _startV2.Value;
            float lift = EffectiveLiftV2;
            var end = HasRoadAnchorV2(_endRoadSnapV2)
                ? _endRoadSnapV2 : SnapRoadV2(_endV2.Value, start, _anchorTangentV2, groundOnly: true);
            bool highwayEnd = OneWayRoadToolV2 && IsPickedHighwayV2(end);
            bool keepEnd = HasRoadAnchorV2(end) && (lift == 0 || highwayEnd);
            Vec3 target = ResolveSnapV2(end);
            if (!keepEnd)
            {
                float groundY = city.Terrain.SampleHeight(target.X, target.Z);
                if (_startSnapV2.IsDeck && !_elevationAdjustedV2 && lift == 0)
                    lift = start.Y - groundY;
                target = new Vec3(target.X, groundY, target.Z);
            }
            if (_lockedRoadLengthV2 > 0f && !keepEnd)
            {
                var locked = RoadBuilderV2.PointAtLockedLength(city.Terrain, start, CityWorldV2.Flat(target), lift, _lockedRoadLengthV2);
                target = new Vec3(locked.X, city.Terrain.SampleHeight(locked.X, locked.Z), locked.Z);
            }
            _quotedLiftV2 = keepEnd ? target.Y - city.Terrain.SampleHeight(target.X, target.Z) : lift;
            var displacement = target - start;
            float horizontalLength = CityWorldV2.Flat(displacement).Length;
            if (horizontalLength < 1)
            {
                _roadPlanV2 = null;
                if (_roadLiveMeasureV2 != null) SetShown(_roadLiveMeasureV2, false);
                ClearRoadGhostV2();
                return;
            }
            var right = new Vec3(displacement.Z, 0, -displacement.X).Normalized * _bendV2 * horizontalLength;
            var kind = ToolRoadKindV2(_activeTool == BuildTool.AvenueOverpass ? RoadKind.Avenue : _activeRoadType switch
            {
                RoadType.Avenue => RoadKind.Avenue, RoadType.OneWay => RoadKind.OneWay, RoadType.Boulevard => RoadKind.Boulevard,
                RoadType.Pedestrian => RoadKind.Pedestrian, RoadType.Highway => RoadKind.Highway, _ => RoadKind.Street
            });
            var request = new RoadBuildRequest
            {
                Curve = new CubicBezier3D(start, start + displacement / 3 + right, target - displacement / 3 + right, target),
                ElevationOffset = keepEnd ? 0 : lift, Kind = kind, LaneFlags = CurrentRoadLaneFlagsV2(kind), Budget = city.Economy.AvailableFunds,
                BridgeStyle = _roadBridgeStyleV2,
                StartNode = _startSnapV2.Kind == RoadSnapKind.Node ? _startSnapV2.TargetNode : default,
                StartSplitEdge = _startSnapV2.Kind == RoadSnapKind.Edge ? _startSnapV2.TargetEdge : default,
                EndNode = keepEnd && end.Kind == RoadSnapKind.Node ? end.TargetNode : default,
                EndSplitEdge = keepEnd && end.Kind == RoadSnapKind.Edge ? end.TargetEdge : default,
                IsBlocked = RoadBuildingObstacleV2
            };
            _bridgeAlignmentEndV2 = end;
            RoadBuilderV2.QuoteRoad(city.Roads, city.Terrain, request, out _roadPlanV2);
            ProbeLaneCountV2("quote", kind, request.LaneFlags, RoadEditFlags.None, _roadPlanV2.EstimatedCost);
            _roadLengthConflictV2 = _lockedRoadLengthV2 > 0f && _roadPlanV2.IsValid &&
                Mathf.Abs(_roadPlanV2.MeasuredLength - _lockedRoadLengthV2) > .15f;
            UpdateLiveRoadMeasureV2(city.Roads, _startSnapV2, keepEnd ? end : default);
            if (end.Kind != RoadSnapKind.None &&
                (end.Kind != _lastSnapKindV2 || end.TargetNode != _lastSnapNodeV2 || end.TargetEdge != _lastSnapEdgeV2))
                XCityHaptics.Snap();
            _lastSnapKindV2 = end.Kind;
            _lastSnapNodeV2 = end.TargetNode;
            _lastSnapEdgeV2 = end.TargetEdge;
            if (end.HasGuideline && end.Direction.LengthSq > 0)
            {
                var line = GuideV2();
                var dir = end.Direction.Normalized;
                var origin = end.GuidelineOrigin;
                line.loop = false;
                line.positionCount = 2;
                line.SetPosition(0, new Vector3(origin.X - dir.X * 28, target.Y + (keepEnd ? 0 : lift) + .2f, origin.Z - dir.Z * 28));
                line.SetPosition(1, new Vector3(origin.X + dir.X * 28, target.Y + (keepEnd ? 0 : lift) + .2f, origin.Z + dir.Z * 28));
            }
            else if (_guideV2 != null)
            {
                _guideV2.positionCount = 0;
                _guideV2.sharedMaterial = _roadMat;
                _guideV2.startColor = _guideV2.endColor = Color.white;
            }
            DrawRoadGhostV2(lift);
        }

        private Label _roadLiveMeasureV2;
        private TextField _roadLengthInputV2;
        private BridgeStylePickerV2 _roadBridgePickerV2;
        private Button _bridgeAlignButtonV2, _bridgeAutoButtonV2;
        private bool _bridgeAlignmentAppliedV2;
        private string _bridgeAlignmentIssueV2 = "";
        private float _bridgeMoveStartV2, _bridgeMoveEndV2;
        private int _bridgeBendBeforeV2, _bridgeBendAfterV2;
        private RoadSnapResult _bridgeAlignmentEndV2;
        private RoadBuildPlan _bridgeOptionPlanV2;
        private readonly string[] _bridgeOptionDetailsV2 = new string[4];
        private readonly LineRenderer[] _bridgeAlignmentGuidesV2 = new LineRenderer[2];
        private bool RoadBuildingObstacleV2(Vec3 p, float _) =>
            _worldV2.FindBuilding(CityWorldV2.Flat(p), out var lot) &&
            p.Y >= lot.Position.Y - 1 && p.Y < lot.Position.Y + lot.Height + 1;

        private RoadBridgeStyle _roadBridgeStyleV2 = RoadBridgeStyle.Automatic;
        private float _lockedRoadLengthV2;
        private bool _roadLengthConflictV2;
        private (int Length, int Start, int End, int Bridge) _lastRoadMeasureV2 = (-1, -1, -1, 0);

        private void EnsureLiveMeasureV2()
        {
            if (_roadLiveMeasureV2 == null)
            {
                _roadLiveMeasureV2 = HudText("", XUi.Caption, "x-tool-review__quote", "x-road-live-measure");
                _roadLiveMeasureV2.pickingMode = PickingMode.Ignore;
                _roadLiveMeasureV2.style.position = UnityEngine.UIElements.Position.Absolute;
                _roadLiveMeasureV2.style.backgroundColor = new Color(.08f, .12f, .17f, .94f);
                _roadLiveMeasureV2.style.paddingLeft = 7;
                _roadLiveMeasureV2.style.paddingRight = 7;
                _hud.Add(_roadLiveMeasureV2);
            }
        }

        private void UpdateLiveRoadMeasureV2(RoadNetworkV2 roads, RoadSnapResult start, RoadSnapResult end)
        {
            var plan = _roadPlanV2;
            var first = plan.IsValid ? plan.NewEdges[0] : plan.Request.Curve;
            var last = plan.IsValid ? plan.NewEdges[plan.NewEdges.Count - 1] : plan.Request.Curve;
            EnsureLiveMeasureV2();
            var reading = (Mathf.RoundToInt(plan.MeasuredLength * 10f),
                Angle(start, CityWorldV2.Flat(first.Tangent(0))),
                Angle(end, CityWorldV2.Flat(last.Tangent(1)) * -1f), Mathf.RoundToInt(plan.BridgeLength * 10f));
            if (reading != _lastRoadMeasureV2)
            {
                _lastRoadMeasureV2 = reading;
                _roadLiveMeasureV2.text = UiText.LiveRoadMeasure(reading.Item1, reading.Item2, reading.Item3, reading.Item4);
            }
            var screen = _cam.WorldToScreenPoint(RoadRibbonRenderer.Vector(last.P3));
            float width = _hud.resolvedStyle.width, height = _hud.resolvedStyle.height;
            if (!(width > 0 && height > 0) || screen.z <= 0)
            {
                SetShown(_roadLiveMeasureV2, false);
                return;
            }
            float badgeWidth = _roadLiveMeasureV2.resolvedStyle.width;
            if (!(badgeWidth > 0)) badgeWidth = 175f;
            _roadLiveMeasureV2.style.left = Mathf.Clamp(screen.x * width / Screen.width + 12f, 4f, Mathf.Max(4f, width - badgeWidth - 4f));
            _roadLiveMeasureV2.style.top = Mathf.Clamp((1f - screen.y / Screen.height) * height - 28f, 4f, Mathf.Max(4f, height - 32f));
            SetShown(_roadLiveMeasureV2, true);

            int Angle(RoadSnapResult snap, Vec2 newDirection)
            {
                if (!HasRoadAnchorV2(snap) || newDirection.LengthSq <= .0001f) return -1;
                if (roads.TryGetEdge(snap.TargetEdge, out var edge)) return Mathf.RoundToInt(Measure(edge));
                if (!snap.TargetNode.IsValid) return -1;
                roads.GetConnectedEdges(snap.TargetNode, _anchorEdgesV2);
                float best = 181;
                foreach (var id in _anchorEdgesV2)
                    if (roads.TryGetEdge(id, out edge)) best = Mathf.Min(best, Measure(edge));
                return best > 180 ? -1 : Mathf.RoundToInt(best);

                float Measure(RoadEdge incoming)
                {
                    if (snap.Kind == RoadSnapKind.Edge)
                        return RoadBuilderV2.ConnectionAngle(newDirection, CityWorldV2.Flat(incoming.Curve.Tangent(snap.EdgeT)), true);
                    var existing = snap.TargetNode == incoming.StartNode
                        ? CityWorldV2.Flat(incoming.Curve.Tangent(0)) : CityWorldV2.Flat(incoming.Curve.Tangent(1)) * -1f;
                    return RoadBuilderV2.ConnectionAngle(newDirection, existing, false);
                }
            }
        }

        private static bool HasRoadAnchorV2(RoadSnapResult snap) => snap.Kind is RoadSnapKind.Node or RoadSnapKind.Edge;

        private RoadSnapKind _lastSnapKindV2;
        private V2.EntityId _lastSnapNodeV2, _lastSnapEdgeV2;

        private void DrawRoadGhostV2(float lift, RoadBuildPlan preview = null)
        {
            ClearRoadGhostV2();
            var plan = preview ?? _roadPlanV2;
            if (plan?.IsValid != true) return;
            var ghost = RoadBuilderV2.MakePreview(plan, out var contextEdges);
            if (ghost == null) return;
            var roads = _worldV2.City.Roads;
            bool replacesCaps = plan.Request.StartNode.IsValid && plan.Request.EndNode.IsValid &&
                roads.ConnectedEdges(plan.Request.StartNode).Count == 1 && roads.ConnectedEdges(plan.Request.EndNode).Count == 1;
            ShowRoadGhostV2(ghost, preview != null ? new Color(.49f, .93f, .74f) :
                _roadLengthConflictV2 ? new Color(1f, .43f, .43f) : new Color(.62f, .84f, 1), lift < 0, contextEdges, replacesCaps);
        }

        private void ShowRoadGhostV2(RoadNetworkV2 ghost, Color tint, bool underground,
            HashSet<V2.EntityId> contextEdges = null, bool replacesCaps = false)
        {
            _ghostRootV2 = new GameObject("V2 road quote").transform;
            _ghostRootV2.SetParent(transform, false);
            // Both roundabouts and terminal joins replace raised curbs that remain live until confirmation.
            _ghostRootV2.localPosition = Vector3.up * (contextEdges != null || replacesCaps ? RoadRibbonRenderer.CurbPreviewLift : .07f);
            _ghostMaterialV2 ??= new Material(_vertexColorMat);
            _ghostMaterialV2.color = tint;
            _ghostV2 = new RoadRibbonRenderer(_ghostRootV2, ghost, _worldV2.City.Terrain, _ghostMaterialV2, _ghostMaterialV2,
                _waterMat, _waterMat, roadsOnly: true, contextEdges: contextEdges) { UndergroundOverlay = underground };
        }

        private int _roadLanesV2;
        private bool _roadTreesV2, _roadWidePedV2;
        private Button _roadLanesButtonV2, _roadTreesButtonV2;

        private RoadKind CurrentSelectedRoadKindV2() => RoadKindOf(_activeRoadType);

        private static RoadKind RoadKindOf(RoadType type) => type switch
        {
            RoadType.Avenue => RoadKind.Avenue,
            RoadType.OneWay => RoadKind.OneWay,
            RoadType.Boulevard => RoadKind.Boulevard,
            RoadType.Pedestrian => RoadKind.Pedestrian,
            RoadType.Highway => RoadKind.Highway,
            _ => RoadKind.Street
        };

        private byte CurrentRoadLaneFlagsV2(RoadKind kind)
        {
            if (kind == RoadKind.Pedestrian)
                return RoadProfile.EncodeLaneFlags(0, 2, false, _roadWidePedV2);
            int lanes = _roadLanesV2 > 0 ? RoadProfile.LaneCountOf(kind, (byte)_roadLanesV2) : RoadProfile.DefaultLaneCount(kind);
            bool trees = (kind == RoadKind.Street || kind == RoadKind.OneWay) && _roadTreesV2;
            return RoadProfile.EncodeLaneFlags(0, lanes, trees, false);
        }

        // shortcut: temporary probe for "6 lanes builds as 4" seen on device; delete once the cause is known.
        private string _laneProbeLastV2;
        private void ProbeLaneCountV2(string where, RoadKind kind, byte laneFlags, RoadEditFlags editFlags, int cost = -1)
        {
            int expected = RoadProfile.LaneCountOf(kind, laneFlags);
            int actual = RoadProfile.Get(kind, laneFlags, editFlags).Lanes.Length;
            if (expected == actual) return;
            string message = $"[LaneProbe] {where} {kind} lane=0x{laneFlags:X2} edit=0x{(uint)editFlags:X} tool={_roadLanesV2} " +
                $"expect={expected} profile={actual} cost={cost} | {RoadProfile.LastLaneTrace}";
            Debug.LogWarning(message);
            if (message == _laneProbeLastV2) return;
            _laneProbeLastV2 = message;
            ShowToast(message, ChipKind.Warning, UiIcon.Info);
        }

        private void CycleBuildRoadLanesV2()
        {
            var kind = CurrentSelectedRoadKindV2();
            if (kind == RoadKind.Pedestrian)
            {
                _roadWidePedV2 = !_roadWidePedV2;
            }
            else if (kind == RoadKind.Highway)
            {
                int cur = _roadLanesV2 >= 6 ? 6 : 4;
                _roadLanesV2 = cur == 4 ? 6 : 4;
            }
            else if (kind == RoadKind.OneWay)
            {
                int cur = _roadLanesV2 > 0 ? Math.Clamp(_roadLanesV2, 1, 3) : 2;
                _roadLanesV2 = cur == 1 ? 2 : cur == 2 ? 3 : 1;
            }
            else
            {
                int cur = _roadLanesV2 >= 6 ? 6 : _roadLanesV2 >= 4 ? 4 : 2;
                _roadLanesV2 = cur == 2 ? 4 : cur == 4 ? 6 : 2;
            }
            if (_endV2.HasValue) RequoteRoadV2();
            ShowRoadReviewV2();
        }

        private void ToggleBuildRoadTreesV2()
        {
            _roadTreesV2 = !_roadTreesV2;
            if (_endV2.HasValue) RequoteRoadV2();
            ShowRoadReviewV2();
        }

        private void OnBendSliderPointerDownV2(PointerDownEvent evt)
        {
            float now = Time.unscaledTime;
            var pos = new Vector2(evt.position.x, evt.position.y);
            if (RoadCurveSnapHelper.IsDoubleTap(_bendLastTapTimeV2, now, pos.x - _bendLastTapPosV2.x, pos.y - _bendLastTapPosV2.y))
            {
                _bendLastTapTimeV2 = -1f;
                evt.StopPropagation();
#if UNITY_6000_0_OR_NEWER
                (evt.target as VisualElement)?.focusController?.IgnoreEvent(evt);
#else
                evt.PreventDefault();
#endif
                ResetBendToCenterV2();
                return;
            }
            _bendLastTapTimeV2 = now;
            _bendLastTapPosV2 = pos;
        }

        private void ResetBendToCenterV2()
        {
            _bendV2 = 0f;
            _bendWasCenteredV2 = true;
            _bendSliderV2?.SetValueWithoutNotify(0f);
            XCityHaptics.Snap();
            UpdateBendSliderVisualsV2();
            if (_endV2.HasValue) RequoteRoadV2();
            ShowRoadReviewV2();
        }

        private void UpdateBendSliderVisualsV2()
        {
            if (_bendSliderV2 == null) return;
            int percent = RoadCurveSnapHelper.ToPercent(_bendV2, MaxBendV2);
            bool centered = percent == 0;
            if (_bendPercentLabelV2 != null && _bendDisplayedPercentV2 != percent)
            {
                _bendDisplayedPercentV2 = percent;
                _bendPercentLabelV2.text = UiText.RoadCurvePercent(percent);
            }
            _bendPercentLabelV2?.EnableInClassList("x-tool-review__curve-percent--centered", centered);
            _bendCenterDotV2?.EnableInClassList("x-tool-review__curve-center-dot--active", centered);
            _bendSliderV2.EnableInClassList("x-tool-review__curve--centered", centered);
        }

        private void ResetV2Elevation()
        {
            _liftV2 = 0;
            _elevationAdjustedV2 = true;
            if (_endV2.HasValue) RequoteRoadV2();
            ShowRoadReviewV2();
        }

        private void ShowRoadReviewV2()
        {
            if (_reviewV2 == null)
            {
                _reviewV2 = new ToolReview(_hud, UiText.InspectorBuildRoad, ConfirmRoadV2, CancelWorldGestureV2,
                    preferredHeight: 340f);
                _reviewV2.AddAction("− " + UiText.ElevationStep, () => AdjustV2Elevation(-2));
                _raiseRoadV2 = _reviewV2.AddAction("+ " + UiText.ElevationStep, () => AdjustV2Elevation(2));
                _reviewV2.AddAction(UiText.RoadZeroElevation, ResetV2Elevation);
                _roadLanesButtonV2 = _reviewV2.AddAction(UiText.RoadLanesButton(2), CycleBuildRoadLanesV2);
                _roadTreesButtonV2 = _reviewV2.AddAction(UiText.RoadEditTreesOff, ToggleBuildRoadTreesV2);
                _roadBridgePickerV2 = new BridgeStylePickerV2(this, _reviewV2, true, SelectRoadBridgeStyleV2, DescribeRoadBridgeStyleV2);
                var bridgeActions = _reviewV2.AddOptionRow();
                _bridgeAlignButtonV2 = XUi.Button(UiText.BridgeAlignRoute, AlignRoadBridgeV2, ButtonKind.Secondary);
                _bridgeAutoButtonV2 = XUi.Button(UiText.BridgeChooseAutomatically,
                    () => SelectRoadBridgeStyleV2(RoadBridgeStyle.Automatic), ButtonKind.Secondary);
                bridgeActions.Add(_bridgeAlignButtonV2);
                bridgeActions.Add(_bridgeAutoButtonV2);
                _roadLengthInputV2 = new TextField(UiText.RoadLockLength) { isDelayed = true };
                var lengthInput = _roadLengthInputV2.Q(className: TextField.inputUssClassName);
                var lengthText = lengthInput?.Q<TextElement>() ?? lengthInput;
                if (lengthText != null) lengthText.style.color = Color.black;
                _reviewV2.AddOptionRow().Add(_roadLengthInputV2);
                _roadLengthInputV2.RegisterValueChangedCallback(change =>
                {
                    string value = change.newValue.Replace(',', '.');
                    _lockedRoadLengthV2 = float.TryParse(value, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float metres) && float.IsFinite(metres) && metres >= 1f
                        ? Mathf.Min(metres, _worldV2.City.Roads.WorldSize * 2f) : 0f;
                    if (_lockedRoadLengthV2 > 0f) _bendV2 = 0f;
                    if (_endV2.HasValue) RequoteRoadV2();
                    ShowRoadReviewV2();
                });
                _bendSliderV2 = new ToolSlider(UiText.RoadCurve, -MaxBendV2, MaxBendV2);
                _bendSliderV2.AddToClassList("x-tool-review__curve");
                _bendCenterDotV2 = new VisualElement { name = "bend-center-dot", pickingMode = PickingMode.Ignore };
                _bendCenterDotV2.AddToClassList("x-tool-review__curve-center-dot");
                var dragContainer = _bendSliderV2.Q("unity-drag-container") ?? _bendSliderV2.Q("unity-tracker");
                if (dragContainer != null)
                {
                    var tracker = dragContainer.Q("unity-tracker");
                    int insertIndex = tracker != null ? dragContainer.IndexOf(tracker) + 1 : 0;
                    dragContainer.Insert(insertIndex, _bendCenterDotV2);
                }
                _bendSliderV2.RegisterCallback<PointerDownEvent>(OnBendSliderPointerDownV2, TrickleDown.TrickleDown);
                _bendSliderV2.RegisterValueChangedCallback(change =>
                {
                    float snapped = RoadCurveSnapHelper.ApplyCenterSnap(change.newValue, MaxBendV2, out bool isCentered);
                    if (RoadCurveSnapHelper.ShouldTriggerCenterHaptic(_bendWasCenteredV2, isCentered))
                        XCityHaptics.Snap();
                    _bendWasCenteredV2 = isCentered;
                    _bendV2 = snapped;
                    if (isCentered)
                        _bendSliderV2.SetValueWithoutNotify(0f);
                    UpdateBendSliderVisualsV2();
                    if (_endV2.HasValue) RequoteRoadV2();
                    ShowRoadReviewV2();
                });
                var curveWrap = HudBox("x-tool-review__curve-wrap");
                curveWrap.Add(_bendSliderV2);
                _bendPercentLabelV2 = HudText(UiText.RoadCurvePercent(0), XUi.Caption, "x-tool-review__curve-percent", "x-tool-review__curve-percent--centered");
                curveWrap.Add(_bendPercentLabelV2);
                _reviewV2.AddOptionRow().Add(curveWrap);
            }
            var selectedKind = CurrentSelectedRoadKindV2();
            int displayLanes = _roadLanesV2 > 0 ? RoadProfile.LaneCountOf(selectedKind, (byte)_roadLanesV2) : RoadProfile.DefaultLaneCount(selectedKind);
            _roadLanesButtonV2.text = selectedKind == RoadKind.Pedestrian ? UiText.RoadPedSizeButton(_roadWidePedV2) : UiText.RoadLanesButton(displayLanes);
            SetShown(_roadTreesButtonV2, selectedKind == RoadKind.Street || selectedKind == RoadKind.OneWay);
            _roadTreesButtonV2.text = _roadTreesV2 ? UiText.RoadEditTreesOn : UiText.RoadEditTreesOff;
            bool crossesRiver = _roadPlanV2 != null &&
                (_roadPlanV2.BridgeLength > 0 || _roadPlanV2.Failure == RoadBuildFailure.BridgeNeedsLanding);
            _roadBridgePickerV2.Update(_roadBridgeStyleV2, crossesRiver);
            bool manualBridge = crossesRiver && RoadBridgeDesign.IsSelectable(_roadBridgeStyleV2);
            SetShown(_bridgeAlignButtonV2, manualBridge);
            SetShown(_bridgeAutoButtonV2, manualBridge && !_roadPlanV2.IsValid);
            _bridgeAlignButtonV2.text = _bridgeAlignmentAppliedV2 ? UiText.BridgeUndoAlignment : UiText.BridgeAlignRoute;
            _bendSliderV2.SetValueWithoutNotify(_bendV2);
            _bendSliderV2.SetEnabled(_lockedRoadLengthV2 <= 0f);
            _bendWasCenteredV2 = Mathf.Abs(_bendV2) <= MaxBendV2 * RoadCurveSnapHelper.CenterSnapFraction;
            UpdateBendSliderVisualsV2();
            bool valid = _roadPlanV2?.IsValid == true;
            float length = valid ? _roadPlanV2.MeasuredLength : 0f;
            string quote = _roadPlanV2 == null ? UiText.RoadAnchorHeight(_liftV2, !_elevationAdjustedV2 && _startSnapV2.IsDeck) :
                valid ? UiText.RoadReviewV2(_roadPlanV2.EstimatedCost, length, _quotedLiftV2, _lastSnapKindV2,
                    _roadPlanV2.HighwayExit) :
                UiText.RoadFailure(_roadPlanV2.Failure, _roadPlanV2.MinimumGradeLength);
            if (valid && _roadPlanV2.BridgeLength > 0)
                quote += "\n" + UiText.RoadBridgeQuote(_roadPlanV2.BridgeStyle, _roadPlanV2.BridgeLength, _roadPlanV2.BridgeClearance);
            if (_roadPlanV2 != null && float.IsFinite(_roadPlanV2.BridgeDeckTarget))
                quote += "\n" + UiText.RoadBridgeGradeQuote(_roadPlanV2.BridgeDeckTarget,
                    valid && _roadPlanV2.BridgeGradeAdjusted, _roadPlanV2.BridgeStartAdjustment, _roadPlanV2.BridgeEndAdjustment);
            if (!valid && crossesRiver && RoadBridgeDesign.IsSelectable(_roadBridgeStyleV2))
            {
                string fit = BridgeGeometryReasonV2(_roadPlanV2.Request);
                if (fit.Length > 0) quote += "\n" + fit;
            }
            if (_bridgeAlignmentAppliedV2)
            {
                quote += "\n" + UiText.BridgeAlignmentPreview + " · " + UiText.BridgeAlignmentMoves(_bridgeMoveStartV2, _bridgeMoveEndV2);
                if (_bridgeBendBeforeV2 != _bridgeBendAfterV2)
                    quote += " · " + UiText.BridgeAlignmentBend(_bridgeBendBeforeV2, _bridgeBendAfterV2);
            }
            if (_bridgeAlignmentIssueV2.Length > 0) quote += "\n" + _bridgeAlignmentIssueV2;
            _reviewV2.Show(_roadLengthConflictV2 ? UiText.RoadLengthConflict + "\n" + quote : quote,
                valid && !_roadLengthConflictV2);
        }

        private void SelectRoadBridgeStyleV2(RoadBridgeStyle style)
        {
            _roadBridgeStyleV2 = style;
            RequoteRoadV2();
            ShowRoadReviewV2();
        }

        private string DescribeRoadBridgeStyleV2(RoadBridgeStyle style)
        {
            if (_roadPlanV2 == null || !RoadBridgeDesign.IsSelectable(style)) return "";
            if (_bridgeOptionPlanV2 != _roadPlanV2)
            {
                _bridgeOptionPlanV2 = _roadPlanV2;
                Array.Clear(_bridgeOptionDetailsV2, 0, _bridgeOptionDetailsV2.Length);
            }
            int index = Array.IndexOf(BridgeChangeStyles, style);
            if (_bridgeOptionDetailsV2[index] != null) return _bridgeOptionDetailsV2[index];
            var request = _roadPlanV2.Request;
            var city = _worldV2.City;
            request.BridgeStyle = style;
            string detail = BridgeGeometryReasonV2(request);
            if (detail.Length == 0)
            {
                var plan = _roadPlanV2;
                if (plan.Request.BridgeStyle != style) RoadBuilderV2.QuoteRoad(city.Roads, city.Terrain, request, out plan);
                if (!plan.IsValid) detail = UiText.RoadFailure(plan.Failure, plan.MinimumGradeLength);
            }
            return _bridgeOptionDetailsV2[index] = detail;
        }

        private string BridgeGeometryReasonV2(in RoadBuildRequest request) =>
            UiText.BridgeFitReason(request.BridgeStyle, RoadBuilderV2.InspectBridgeAlignment(_worldV2.City.Terrain, request));

        private void AlignRoadBridgeV2()
        {
            if (_roadPlanV2 == null || !RoadBridgeDesign.IsSelectable(_roadBridgeStyleV2)) return;
            if (_bridgeAlignmentAppliedV2)
            {
                RequoteRoadV2();
                ShowRoadReviewV2();
                return;
            }
            var city = _worldV2.City;
            var request = _roadPlanV2.Request;
            if (HasRoadAnchorV2(_bridgeAlignmentEndV2) && !request.EndNode.IsValid && !request.EndSplitEdge.IsValid)
            {
                var curve = request.Curve;
                var connected = _bridgeAlignmentEndV2.Position;
                request.Curve = new CubicBezier3D(curve.P0, curve.P1, curve.P2 + connected - curve.P3, connected);
                request.EndNode = _bridgeAlignmentEndV2.Kind == RoadSnapKind.Node ? _bridgeAlignmentEndV2.TargetNode : default;
                request.EndSplitEdge = _bridgeAlignmentEndV2.Kind == RoadSnapKind.Edge ? _bridgeAlignmentEndV2.TargetEdge : default;
                request.ElevationOffset = 0;
            }
            if (!RoadBuilderV2.TryAlignRiverBridge(city.Roads, city.Terrain, request, _lockedRoadLengthV2, out var aligned, out var issue))
            {
                _bridgeAlignmentIssueV2 = UiText.BridgeAlignmentNoRoute;
                if (_lockedRoadLengthV2 > 0) _bridgeAlignmentIssueV2 += " · " + UiText.BridgeAlignmentLengthLock;
                else if (issue != RoadBuildFailure.BridgeStyleDoesNotFit && issue != _roadPlanV2.Failure)
                    _bridgeAlignmentIssueV2 += " · " + UiText.RoadFailure(issue, 0);
                ShowRoadReviewV2();
                return;
            }

            var old = _roadPlanV2.Request.Curve;
            _roadPlanV2 = aligned;
            _roadLengthConflictV2 = false;
            _bridgeAlignmentIssueV2 = "";
            _bridgeAlignmentAppliedV2 = true;
            _bridgeBendBeforeV2 = BendPercent(old);
            _bridgeBendAfterV2 = BendPercent(aligned.Request.Curve);
            var first = aligned.NewEdges[0].P0;
            var last = aligned.NewEdges[aligned.NewEdges.Count - 1].P3;
            _bridgeMoveStartV2 = MarkMovedEnd(0, old.P0, first);
            _bridgeMoveEndV2 = MarkMovedEnd(1, old.P3, last);
            if (_guideV2 != null) _guideV2.positionCount = 0;
            _quotedLiftV2 = last.Y - city.Terrain.SampleHeight(last.X, last.Z);
            UpdateLiveRoadMeasureV2(city.Roads, _startSnapV2, _bridgeAlignmentEndV2);
            DrawRoadGhostV2(aligned.Request.ElevationOffset);
            ShowRoadReviewV2();

            static int BendPercent(CubicBezier3D curve)
            {
                var chord = CityWorldV2.Flat(curve.P3 - curve.P0);
                var offset = CityWorldV2.Flat(curve.P1 - curve.P0) - chord / 3f;
                return chord.LengthSq <= .001f ? 0 : Mathf.Abs(RoadCurveSnapHelper.ToPercent(
                    Vec2.Dot(offset, chord.PerpRight) / chord.LengthSq, MaxBendV2));
            }

            float MarkMovedEnd(int index, Vec3 from, Vec3 to)
            {
                float distance = CityWorldV2.Flat(to - from).Length;
                if (distance <= .05f) return distance;
                var line = _bridgeAlignmentGuidesV2[index];
                if (line == null)
                {
                    var root = new GameObject("V2 bridge alignment marker");
                    root.transform.SetParent(transform, false);
                    line = _bridgeAlignmentGuidesV2[index] = root.AddComponent<LineRenderer>();
                    line.sharedMaterial = ReviewGuideMaterialV2;
                    line.widthMultiplier = .38f;
                    line.startColor = line.endColor = MapPresentationColors.Selected;
                }
                line.positionCount = 3;
                line.SetPosition(0, RoadRibbonRenderer.Vector(from) + Vector3.up * .45f);
                var tip = RoadRibbonRenderer.Vector(to);
                line.SetPosition(1, tip + Vector3.up * .45f);
                line.SetPosition(2, tip + Vector3.up * 3f);
                return distance;
            }
        }

        private void ClearBridgeAlignmentGuidesV2()
        {
            foreach (var line in _bridgeAlignmentGuidesV2)
                if (line != null) line.positionCount = 0;
        }

        private void ConfirmRoadV2()
        {
            if (_roadPlanV2?.IsValid != true || _roadLengthConflictV2) return;
            if (_worldV2.City.Economy.TryBuildRoad(_roadPlanV2, out var undo, out var redo))
            {
                _worldV2.RememberChange(undo, redo);
                _worldV2.City.Zones.SyncWithRoadNetwork();
                _elevationAdjustedV2 = false;
                _liftV2 = 0;
                _audio?.PlayBuild(_activeTool == BuildTool.Bridge ? BuildMaterialKind.PortConcrete : BuildMaterialKind.RoadAsphalt);
                XCityHaptics.Build();
                CancelWorldGestureV2();
            }
            else
            {
                RequoteRoadV2();
                ShowRoadReviewV2();
            }
        }

        private void ClearRoadGhostV2()
        {
            if (_bridgeChangeEdgeV2.IsValid) _worldV2?.SetBridgePreview(null);
            _ghostV2?.Dispose();
            _ghostV2 = null;
            if (_ghostRootV2 != null) { _ghostRootV2.gameObject.SetActive(false); Destroy(_ghostRootV2.gameObject); }
            _ghostRootV2 = null;
        }

        // True while a finger or the mouse is held and moving to paint a road, track, zone, terrain, polygon,
        // bulldoze drag or brush stroke. Reads state only, so it costs nothing per frame.
        private bool CanvasDragActive()
        {
            if (_extraBuildTool != ExtraBuildBarTool.None)
                return _extraToolPointerId != PointerId.invalidPointerId;
            if (!_isDragging || _activeTool == BuildTool.Pan || !IsPanMovement(_lastPointerPos)) return false;
            return RoadToolV2 || RailToolV2 || UtilityLineToolV2 || PolygonToolV2 || UsingDeepZoning ||
                IsTerraformAction(_activeTool) || (_activeTool == BuildTool.Bulldoze && _bulldozeDraggingRoadV2);
        }

        private void CancelWorldGestureV2()
        {
            ClearBuildingTransferV2();
            HideCampusSlotsV2();
            _waitingForEndV2 = false;
            SetShown(_cancelAnchorV2, false);
            _zoneSelectionV2.Clear();
            _zonePreviewValidIdsV2.Clear();
            _zoneBrushLastV2 = null;
            _zoneAddingV2 = false;
            _zoneValidV2 = 0;
            _zonePreviewV2?.SetVisible(false);
            if (_zoneReviewV2?.Open == true)
            {
                _zoneReviewV2.Hide();
                RefreshBuildingStylePicker();
            }
            _railReviewV2?.Hide();
            _waterSourceReviewV2?.Hide();
            CloseDemolitionPickerV2();
            ClearBulldozeRoadDragV2();
            _siteReviewV2?.Hide();
            _siteActionV2 = null;
            if (_bridgeChangeEdgeV2.IsValid) ClearRoadGhostV2();
            _bridgeChangeReviewV2?.Hide();
            _bridgeChangePickerV2?.Close();
            _bridgeChangeEdgeV2 = default;
            _roadBridgePickerV2?.Close();
            ClearBridgeAlignmentGuidesV2();
            _bridgeAlignmentAppliedV2 = false;
            _bridgeAlignmentIssueV2 = "";
            foreach (var guide in _roadGuidesV2) guide.positionCount = 0;
            _buildPlacementV2?.Hide();
            if (_roadLiveMeasureV2 != null) SetShown(_roadLiveMeasureV2, false);
            _roadLengthInputV2?.SetValueWithoutNotify("");
            _roadBridgeStyleV2 = RoadBridgeStyle.Automatic;
            _lockedRoadLengthV2 = 0f;
            _roadLengthConflictV2 = false;
            if (_buildingGhostV2 != null) _buildingGhostV2.SetActive(false);
            _startV2 = _endV2 = null;
            _endRoadSnapV2 = default;
            _utilityStartV2 = _utilityEndV2 = default;
            _startSnapV2 = default;
            _anchorTangentV2 = null;
            _roadPlanV2 = null;
            _bridgeOptionPlanV2 = null;
            _districtPointsV2.Clear();
            ClearTerrainStrokeV2();
            if (_guideV2 != null)
            {
                _guideV2.positionCount = 0;
                _guideV2.widthMultiplier = .28f;
                _guideV2.sharedMaterial = _roadMat;
                _guideV2.startColor = _guideV2.endColor = Color.white;
            }
            _snapV2.Reset();
            _entityReviewV2?.Hide();
            _reviewV2?.Hide();
            _interchangeReviewV2?.Hide();
            _interchangeSnappedToRoadV2 = false;
            _roundaboutReviewV2?.Hide();
            _roundaboutNodeV2 = default;
            _lastSnapKindV2 = RoadSnapKind.None;
            _lastSnapNodeV2 = _lastSnapEdgeV2 = default;
            ClearRoadGhostV2();
            CloseRoadEditV2();
            CancelRouteV2();
        }
    }
}
