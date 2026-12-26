using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity.V2
{
    internal sealed partial class CityWorldV2 : IDisposable
    {
        private readonly Transform _root;
        private readonly Material _surface, _glow, _fresh;
        private GameObject _customWaterObj;
        private Mesh _customWaterMesh;
        private readonly MeshBuilder _customWaterBuilder = new MeshBuilder();
        private int _customWaterVersion = -1;
        private readonly PropBrushSystemV2 _propBrush;
        private readonly List<SavedStandaloneQuay> _standaloneQuays = new List<SavedStandaloneQuay>();
        private readonly List<StreetlightGlowRendererV2.ExtraLamp> _quayLamps = new List<StreetlightGlowRendererV2.ExtraLamp>();
        private readonly MeshBuilder _quayBuilder = new MeshBuilder();
        private GameObject _standaloneQuayObj;
        private Mesh _standaloneQuayMesh;
        private bool _standaloneQuaysDirty;
        private readonly RoadRibbonRenderer _roads;
        internal void SetBridgePreview(IReadOnlyList<RoadEdge> replacements) => _roads.SetBridgePreview(replacements);
        private readonly StreetlightGlowRendererV2 _streetlights;
        internal CityOverlayMode Overlay { get; set; }
        private readonly CityInfoOverlayV2 _info;
        private readonly UtilityLineRendererV2 _utilityLines;
        private readonly ZoneStripOverlayV2 _zones;
        private readonly IndustrialSmokeSystem _smoke;
        private float _visualStep;
        private VehicleRendererV2 _vehicles;
        private TrafficLightRendererV2 _lights;
        private CitizenRendererV2 _citizens;
        private RailAndLogisticsRendererV2 _rail;
        private PortAnimationRendererV2 _portAnimations;
        private TrafficSignalSystemV2 _signals;
        private VehicleSimulationV2 _fleet;
        private int _vehicleBudget = int.MaxValue;
        internal int VehicleBudget
        {
            get => _vehicleBudget;
            set
            {
                _vehicleBudget = value;
                if (_fleet != null) _fleet.Budget = value;
            }
        }
        internal int GraphicsLevel { get; set; } = 2;
        private float _detailDistance = DetailDrawDistances.Default;
        internal float DetailDistance
        {
            get => _detailDistance;
            set
            {
                float meters = Mathf.Clamp(value, DetailDrawDistances.Minimum, DetailDrawDistances.Maximum);
                if (_detailDistance == meters) return;
                _detailDistance = meters;
                _roads?.SetDetailDistance(meters);
            }
        }
        private AmbientTrafficV2 _ambientTraffic;
        private CitizenSimulationV2 _walkers;
        private int _eligibleSidewalks;
        private FarmLogisticsV2 _farm;
        private float _farmDispatch;
        internal FarmLogisticsV2 Farm => _farm;
        internal LogisticsReportV2 Logistics => LogisticsReportV2.Capture(_farm, _freight, _emergency);
        private FreightLogisticsV2 _freight;
        private EmergencyDispatchV2 _emergency;
        private WasteCollectionV2 _waste;
        private DeathcareDispatchV2 _deathcare;
        internal EmergencyDispatchV2 Emergency => _emergency;
        internal DeathcareDispatchV2 Deathcare => _deathcare;
        internal WasteCollectionV2 Waste => _waste;
        private readonly CityEmergencySystem _emergencyEffects;
        private readonly FireEngineOperations _fireEngines;
        private readonly HelicopterSystem _helicopters;
        private readonly AircraftSystem _aircraft;
        private readonly AudioSamplerV2 _audio;
        private readonly List<EntityId> _hits = new List<EntityId>();
        private readonly List<EntityId> _citizenFrontage = new List<EntityId>();
        private readonly List<EntityId> _stationSnapScratch = new List<EntityId>(8);
        private readonly List<(System.Func<bool> Undo, System.Func<bool> Redo)> _undo =
            new List<(System.Func<bool>, System.Func<bool>)>();
        private readonly Stack<(System.Func<bool> Undo, System.Func<bool> Redo)> _redo =
            new Stack<(System.Func<bool>, System.Func<bool>)>();
        private float _remainder;
        private float _audioTimer;
        private float _trafficSyncTimer;
        private float _dynamicCostRefreshTimer;
        internal RestoredCityV2 City { get; }
        internal bool CanUndo => _undo.Count != 0;
        internal bool CanRedo => _redo.Count != 0;
        internal float TickRemainder => _remainder;
        internal float ClockHour => GameClock.ClockMinutes(GameClock.CycleAt(City.Economy.TickCount, _remainder)) / 60f;
        internal bool FestivalActive => City.Economy.Events.ActiveEvent == CityEventKind.Festival;
        internal bool IsBuildingUnderConstruction(EntityId id) => _roads.IsBuildingUnderConstruction(id);

        internal int FleetRevision { get; private set; }
        internal int VehicleCount => _fleet.Count;
#if XCITY_CAPTURE_PREVIEW
        private bool _trailerDetail;

        internal void EnableTrailerDetail()
        {
            _trailerDetail = true;
            _roads.EnableTrailerDetail();
        }

        internal void FlushTrailerDetail(Camera camera) => _roads.FlushTrailerDetail(camera, 0f);

        internal EntityId StageTrailerCar(LaneId lane, float distance) =>
            _fleet.Spawn(VehicleRole.Car, new[] { lane }, distance);

        internal float TrailerLaneEntryClearance(LaneId lane) => _fleet.EntryClearance(lane);
        internal void FrameTrailerRoofFire(EntityId building) => _emergencyEffects.TrailerRoofFire = building;
#endif

        internal readonly struct VehicleCounts
        {
            internal readonly int Total, Cars, Motorbikes, Freight, Buses, Other;
            internal VehicleCounts(int total, int cars, int motorbikes, int freight, int buses, int other) =>
                (Total, Cars, Motorbikes, Freight, Buses, Other) = (total, cars, motorbikes, freight, buses, other);
        }

        internal VehicleCounts GetVehicleCounts()
        {
            int total = 0, cars = 0, bikes = 0, freight = 0, buses = 0, other = 0;
            int count = _fleet.Count;
            for (int i = 0; i < count; i++)
            {
                var v = _fleet.GetVehicle(i);
                if (!v.Active || v.Parked) continue;
                total++;
                switch (v.Role)
                {
                    case VehicleRole.Car:
                        if (VehicleScaleCatalog.IsResidentScooterVariant(v.VisualVariant)) bikes++;
                        else cars++;
                        break;
                    case VehicleRole.OutsideTraffic:
                        cars++;
                        break;
                    case VehicleRole.Bus:
                    case VehicleRole.Tram:
                        buses++;
                        break;
                    case VehicleRole.Freight:
                        freight++;
                        break;
                    default:
                        other++;
                        break;
                }
            }
            return new VehicleCounts(total, cars, bikes, freight, buses, other);
        }

        internal int CountVehiclesOnEdge(EntityId edgeId)
        {
            if (!edgeId.IsValid) return 0;
            var edgeLanes = City.Lanes.EdgeLanes;
            int laneCount = edgeLanes.Count;
            int total = 0;
            int count = _fleet.Count;
            for (int i = 0; i < count; i++)
            {
                var v = _fleet.GetVehicle(i);
                if (!v.Active || v.Parked || !v.CurrentLane.IsValid || v.CurrentLane.IsConnector) continue;
                int idx = v.CurrentLane.Index;
                if ((uint)idx < (uint)laneCount && edgeLanes[idx].EdgeId == edgeId) total++;
            }
            return total;
        }
        internal bool MeasureTick { get; set; }
        internal double TickMilliseconds { get; private set; }

        internal bool TryNextVehicle(ref int cursor, out EntityId id)
        {
            int count = _fleet.Count;
            for (int i = 0; i < count; i++)
            {
                var car = _fleet.GetVehicle(cursor % count);
                cursor = (cursor + 1) % count;
                if (!car.Active) continue;
                id = car.Id;
                return true;
            }
            id = default;
            return false;
        }

        internal bool TryVehiclePose(EntityId id, out Vector3 position, out Vector3 forward)
        {
            position = forward = default;
            if (!_fleet.TryGetVehicle(id, out var vehicle) || !vehicle.Active ||
                !_fleet.SampleVehiclePose(id, out var p, out var t, out _)) return false;
            position = RoadRibbonRenderer.Vector(p);
            forward = RoadRibbonRenderer.Vector(t);
            return true;
        }

        internal void SetDriverVehicle(EntityId id, Transform camera) => _vehicles.SetDriverView(id, camera);
        internal void SetHiddenCitizen(EntityId id) => _citizens?.SetHiddenCitizen(id);

        internal bool TryGetVehicle(EntityId id, out VehicleAgent agent) => _fleet.TryGetVehicle(id, out agent);

        internal float CitizenWalkingSpeed(EntityId id) => _walkers.WalkingSpeed(id);

        internal bool TryPickVehicle(Ray ray, out EntityId id, out float score, out float rayDistance)
        {
            var origin = new Vec3(ray.origin.x, ray.origin.y, ray.origin.z);
            var direction = new Vec3(ray.direction.x, ray.direction.y, ray.direction.z);
            return _fleet.TryPickVehicle(origin, direction, 450f, out id, out score, out rayDistance);
        }

        internal bool TryPickCitizen(Ray ray, out EntityId id, out float score, out float rayDistance)
        {
            var origin = new Vec3(ray.origin.x, ray.origin.y, ray.origin.z);
            var direction = new Vec3(ray.direction.x, ray.direction.y, ray.direction.z);
            return _walkers.TryPickCitizen(origin, direction, 300f, out id, out score, out rayDistance);
        }

        internal bool TryCitizenPose(EntityId id, out Vector3 position, out Vector3 forward, out float walkPhase)
        {
            position = forward = default;
            walkPhase = 0f;
            if (!_walkers.SampleCitizenPose(id, out var p, out var f, out walkPhase)) return false;
            position = RoadRibbonRenderer.Vector(p);
            forward = RoadRibbonRenderer.Vector(f);
            return true;
        }

        private readonly Mesh _outerSea;
        private readonly TerrainChunkRendererV2.OutsideWorldSkirt _skirt;
#if XCITY_CAPTURE_PREVIEW
        internal int BackdropVertices => _skirt?.VertexCount ?? 0;
        internal int BackdropSubmeshes => _skirt?.SubmeshCount ?? 0;
        internal CitizenSimulationV2 EvidenceWalkers => _walkers;
        internal CitizenRendererV2 EvidenceCitizenRenderer => _citizens;

        internal void UseCpuCitizensForEvidence()
        {
            _citizens.Dispose();
            _citizens = new CitizenRendererV2(_root, _walkers, _surface, forceCpu: true);
        }
#endif

        internal void UpdatePlayableBoundary(bool visible) => _skirt?.Refresh(visible);
        private Mesh BuildOuterSea(Material material, float size)
        {
            var ocean = new GameObject("Ocean");
            ocean.transform.SetParent(_root, false);
            var mesh = new Mesh { name = "Sea beyond map" };
            var builder = new MeshBuilder();
            float margin = 4 * size;
            Strip(-margin,-margin,size+margin,0); Strip(-margin,size,size+margin,size+margin);
            Strip(-margin,0,0,size); Strip(size,0,size+margin,size);
            builder.ApplyTo(mesh);
            ocean.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = ocean.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return mesh;
            void Strip(float x, float z, float u, float v) => builder.AddQuad(new Vector3(x,0,z),
                new Vector3(x,0,v),new Vector3(u,0,v),new Vector3(u,0,z),Vector3.up, new Color32(0,0,128,128));
        }

        internal CityWorldV2(RestoredCityV2 city, Transform parent, Material surface, Material water)
        {
            City = city;
            _surface = surface;
            _remainder = city.Clock.TickRemainder;
            _root = new GameObject("Continuous city").transform;
            _root.SetParent(parent, false);
            if (city.Terrain.WorldSize > 0f)
                Shader.SetGlobalFloat("_XCityWorldInvSize", 1f / city.Terrain.WorldSize);
            if (city.Terrain.TerrainRevision == 0) _outerSea = BuildOuterSea(water, city.Terrain.WorldSize);
            else _skirt = new TerrainChunkRendererV2.OutsideWorldSkirt(city.Terrain, _root, surface);
            _glow = new Material(Resources.Load<Shader>("XCityGlow"));
            _fresh = new Material(water);
            _fresh.SetFloat("_XCityFreshWater", 1);
            _fresh.SetFloat("_XCityWaterTimePalette", city.Terrain.TerrainRevision == 0 ? 0 : 1);
            _streetlights = new StreetlightGlowRendererV2(_root, city.Roads, city.Terrain, _glow, city.Buildings);
            _roads = new RoadRibbonRenderer(_root, city.Roads, city.Terrain, surface, _glow, water, _fresh,
                buildings: city.Buildings, city: city, streetlights: _streetlights);
            _propBrush = new PropBrushSystemV2(_root.gameObject.layer);
            RestorePropChunks(city.PropChunks);
            city.PropChunks = Array.Empty<SavedPropChunk>();
            city.CapturePropChunks = CapturePropChunks;
            RestoreStandaloneQuays(city.StandaloneQuays);
            city.StandaloneQuays = Array.Empty<SavedStandaloneQuay>();
            city.CaptureStandaloneQuays = CaptureStandaloneQuays;
            _info = new CityInfoOverlayV2(_root, city);
            _utilityLines = new UtilityLineRendererV2(_root, city, surface);
            _zones = new ZoneStripOverlayV2(city.Zones, _root);
            _smoke = new IndustrialSmokeSystem(city.Buildings, _root);
            _emergencyEffects = new CityEmergencySystem(city.Buildings, city.Economy.Incidents, surface, _root);
            _fireEngines = new FireEngineOperations(city.Buildings, city.Economy.Incidents, _emergencyEffects, surface, _root);
            _helicopters = new HelicopterSystem(city.Buildings, _emergencyEffects, surface, _root, city.Economy.Incidents);
            _aircraft = new AircraftSystem(city.Buildings, surface, _root);
            _audio = new AudioSamplerV2(city.Roads, city.Buildings);
            _buildingInProgress = IsBuildingUnderConstruction;
            city.Rails.TrainDeparted += OnTrainDeparted;
            TransitOperations = new TransitOperationsV2(city);
            RebuildAgents();
            City.Buildings.BuildingMoved += UpdateMovedFleet;
        }

        private void UpdateMovedFleet(EntityId id)
        {
            TransitOperations.RedirectToMovedDepot(id);
            _emergency.RedirectToMovedBuilding(id);
            _waste.RedirectToMovedBuilding(id);
            _deathcare.RedirectToMovedBuilding(id);
            _farm.RedirectToMovedBuilding(id);
            _freight.RedirectToMovedBuilding(id);
        }

        private void RebuildAgents()
        {
            FleetRevision++;
            _vehicles?.Dispose();
            _citizens?.Dispose();
            _lights?.Dispose();
            _portAnimations?.Dispose();
            City.Lanes.Build(City.Roads, City.Terrain);
            _signals = new TrafficSignalSystemV2(City.Roads, City.Lanes);
            _fleet = new VehicleSimulationV2(City.Roads, City.Lanes, _signals) { Budget = _vehicleBudget };
            _ambientTraffic = new AmbientTrafficV2(City.Buildings, City.Lanes, _fleet);
            _ambientTraffic.MunicipalParkingVisit += City.Economy.RecordMunicipalParkingVisit;
            City.Economy.Traffic.BindPhysicalFleet(City.Lanes, _fleet);
            _trafficSyncTimer = 0f;
            _dynamicCostRefreshTimer = 0f;
            _walkers = new CitizenSimulationV2(City.Lanes, _signals) { SelectAppearance = SelectCitizenAppearance };
            _farm = new FarmLogisticsV2(City.Buildings, City.Lanes, _fleet);
            _freight = new FreightLogisticsV2(City.Buildings, City.Lanes, _fleet, City.Rails) { StationNode = City.StationNode };
            _fleet.BusArrived += OnBusArrived;
            _freight.FerryDeparted += p => SoundEvent?.Invoke(CitySound.FerryBell, p);
            _freight.ContainerTransferred += p => SoundEvent?.Invoke(CitySound.PortCrane, p);
            _freight.CargoDeparted += p => SoundEvent?.Invoke(CitySound.ShipHorn, p);
            City.Economy.FarmLogistics = _farm;
            City.Economy.FreightLogistics = _freight;
            TransitOperations.BindFleet(_fleet, _freight);
            TransitOperations.BindWalkers(_walkers);
            _residentWalkerTrips.Clear();
            if (_waste == null)
            {
                _waste = new WasteCollectionV2(City.Buildings, City.Lanes, _fleet);
                _waste.Collected += p => SoundEvent?.Invoke(CitySound.BinLift, p);
            }
            else _waste.Rebind(City.Lanes, _fleet);
            if (_deathcare == null) _deathcare = new DeathcareDispatchV2(City.Buildings, City.Lanes, _fleet);
            else _deathcare.Rebind(City.Lanes, _fleet);
            if (_emergency == null)
            {
                _emergency = new EmergencyDispatchV2(City.Buildings, City.Lanes, _fleet);
                City.Economy.Incidents.Bind(_emergency);
                _emergency.Restore(City.EmergencyUnits);
                City.EmergencyUnits = Array.Empty<SavedEmergencyUnit>();
                City.CaptureEmergencyUnits = _emergency.Capture;
            }
            else _emergency.Rebind(City.Lanes, _fleet);
            _vehicles = new VehicleRendererV2(_fleet, _root, _roads);
            _citizens = new CitizenRendererV2(_root, _walkers, _surface);
            _lights = new TrafficLightRendererV2(City.Roads, City.Lanes, _signals, _root);
            if (_rail == null)
                _rail = new RailAndLogisticsRendererV2(_root, City.Rails, _surface, _freight, _farm, terrain: City.Terrain);
            else
                _rail.RebindLogistics(_freight, _farm);
            _portAnimations = new PortAnimationRendererV2(_root, City.Buildings, _freight, _surface)
            { UnderConstruction = _roads.IsBuildingUnderConstruction };
            float initialHour = GameClock.ClockMinutes(GameClock.CycleAt(City.Economy.TickCount, _remainder)) / 60f;
            City.Economy.SetTimeOfDay(initialHour);
            _ambientTraffic.TimeOfDayHours = initialHour;
            _walkers.TimeOfDayHours = initialHour;
            int eligibleSidewalks = 0;
            foreach (var edge in City.Lanes.Sidewalks.Edges)
            {
                if (!edge.IsCrosswalk && !edge.IsFillet && edge.Length >= 8)
                {
                    eligibleSidewalks++;
                    if (eligibleSidewalks >= CitizenSimulationV2.DefaultRoamingTarget) break;
                }
            }
            _eligibleSidewalks = eligibleSidewalks;
            _walkers.BaseRoamingTarget = Math.Min(_eligibleSidewalks, City.Economy.Population);
            int initialRoamingTarget = _walkers.TargetRoamingCount;
            int cursor = 0;
            foreach (var edge in City.Lanes.Sidewalks.Edges)
            {
                if (edge.IsCrosswalk || edge.IsFillet || edge.Length < 8 || cursor >= initialRoamingTarget) continue;
                float walkSpeed = 2.4f + (cursor % 5) * 0.2f;
                _walkers.SpawnRoaming(edge.From, edge.To, (byte)(cursor++ % 18), walkSpeed);
            }
            if (City.Rails.Trains.Count != 0) return;
            foreach (var edgeId in City.Rails.Edges)
                if (City.Rails.TryGetEdge(edgeId, out var rail) && rail.Curve.Length > 55)
                    City.Rails.DispatchTrain(rail.Start, rail.End, 4, 12, true);
        }

        internal TransitOperationsV2 TransitOperations { get; }

        private byte SelectCitizenAppearance(Vec3 origin, EntityId id, byte legacy, bool roaming)
        {
            uint variation = unchecked((uint)id.Index * 0x9E3779B9u ^ (uint)id.Generation * 0x85EBCA6Bu);
            bool alternate = (variation & 0x40000000u) != 0;
            if (legacy is 4 or 5) return alternate ? (byte)20 : legacy;
            if (!roaming || (variation & 0x80000000u) == 0) return legacy;

            const float radius = 24f;
            City.Buildings.QueryBuildings(new Bounds2D(origin.X - radius, origin.Z - radius, origin.X + radius, origin.Z + radius),
                _citizenFrontage);
            float distanceSq = radius * radius;
            byte appearance = legacy;
            EntityId frontage = default;
            foreach (var buildingId in _citizenFrontage)
            {
                if (!City.Buildings.TryGet(buildingId, out var building) || !building.Access.IsValid ||
                    building.Collapsed || building.Abandoned) continue;
                var offset = origin - building.Access.RoadPoint;
                float candidateDistanceSq = offset.LengthSq;
                if (MathF.Abs(offset.Y) > 3f || candidateDistanceSq > distanceSq ||
                    (candidateDistanceSq == distanceSq && buildingId.CompareTo(frontage) >= 0) ||
                    !IsOnFrontageSide(origin, building.Access, City.Roads)) continue;
                byte candidate = FrontageAppearance(building, legacy, alternate);
                if (candidate == legacy) continue;
                appearance = candidate;
                frontage = buildingId;
                distanceSq = candidateDistanceSq;
            }
            return appearance;
        }

        private static bool IsOnFrontageSide(Vec3 origin, in RoadAccessPoint access, RoadNetworkV2 roads)
        {
            if (!roads.TryGetEdge(access.EdgeId, out var road)) return false;
            road.Curve.SampleAtDistance(access.Distance, out var center, out _);
            return Vec3.Dot(origin - center, access.OutwardNormal) >= 0f;
        }

        private byte FrontageAppearance(in BuildingEntity building, byte legacy, bool alternate)
        {
            // IDs follow CitizenMeshFactory.Archetypes.
            var model = building.Model;
            if (_roads.IsBuildingUnderConstruction(building.Id)) return legacy < 2 ? legacy : (byte)25;
            if (legacy < 2)
                return model switch
                {
                    BuildingModel.Preschool or BuildingModel.UrbanPreschool or BuildingModel.ModernPreschool => 18,
                    BuildingModel.MiddleSchool or BuildingModel.UrbanMiddleSchool or
                    BuildingModel.HighSchool or BuildingModel.UrbanHighSchool or BuildingModel.ModernHighSchool => 19,
                    _ => legacy
                };
            return model switch
            {
                BuildingModel.BusDepot or BuildingModel.MetroStation or BuildingModel.RailStation or BuildingModel.LargeRailStation
                    or BuildingModel.FerryTerminal or BuildingModel.RegionalAirport => alternate ? (byte)35 : (byte)23,
                BuildingModel.GasPlant or BuildingModel.WindPlant or BuildingModel.DieselPlant or BuildingModel.CoalPlant
                    or BuildingModel.FusionPlant or BuildingModel.WaterPump or BuildingModel.LargeWaterPump
                    or BuildingModel.SewagePlant or BuildingModel.WastewaterWorks => alternate ? (byte)36 : (byte)24,
                BuildingModel.NightMarket => 29,
                BuildingModel.Market or BuildingModel.VnWholesaleMarket => 30,
                BuildingModel.VnLogisticsCenter or BuildingModel.Warehouse => 31,
                BuildingModel.Office or BuildingModel.OfficeTower or BuildingModel.VnGradeATower => alternate ? (byte)38 : (byte)37,
                _ => CityBuildRules.ServiceOf(model) switch
                {
                    BudgetService.Education => alternate ? (byte)33 : (byte)21,
                    BudgetService.Health => legacy == 9 ? (byte)26 : alternate ? (byte)34 : (byte)22,
                    BudgetService.Police => 27,
                    BudgetService.Fire => 28,
                    _ => building.Type == CellType.Industrial ? (byte)32 : legacy
                }
            };
        }

#if XCITY_CAPTURE_PREVIEW
        internal void StartEvidenceFire(EntityId building) => _emergencyEffects.StartEvidenceFire(building, _emergency);

        internal bool TryEvidenceBus(out Vec3 position)
        {
            for (int i = 0; i < _fleet.Count; i++)
            {
                var vehicle = _fleet.GetVehicle(i);
                if (vehicle.Role == VehicleRole.Bus && _fleet.SampleVehiclePose(vehicle.Id, out position, out _, out _))
                    return true;
            }
            position = default;
            return false;
        }
#endif

        internal void Step(float dt)
        {
            _visualStep = dt;
            if (!_signals.IsCurrent) RebuildAgents();
            if (dt <= 0) return;
            float timeOfDayHours = GameClock.ClockMinutes(GameClock.CycleAt(City.Economy.TickCount, _remainder)) / 60f;
            City.Economy.SetTimeOfDay(timeOfDayHours);
            if (_ambientTraffic != null) _ambientTraffic.TimeOfDayHours = timeOfDayHours;
            if (_walkers != null) _walkers.TimeOfDayHours = timeOfDayHours;
            _signals.Step(dt);
            _walkers.BaseRoamingTarget = Math.Min(_eligibleSidewalks, City.Economy.Population);
            _walkers.Step(dt);
            _fleet.Step(dt);
            _ambientTraffic?.SyncTransitDemand(TransitOperations);
            _ambientTraffic?.Step(dt);
            City.Rails.StepTrains(dt);
            _farm.Step(dt);
            _waste.Step(dt);
            _deathcare.Step(dt);
            _farmDispatch += dt;
            if (_farmDispatch >= GameClock.TickSeconds * 4)
            {
                _farmDispatch = 0;
                _farm.DispatchHarvest();
                _freight.DispatchCargo();
            }
            _freight.Step(dt);
            TransitOperations.Step(dt, GameClock.ClockMinutes(GameClock.CycleAt(City.Economy.TickCount, _remainder)));
            StepResidentTrips(dt, timeOfDayHours);
            if (City.Economy.Disasters.TryConsumeFireDispatchTarget(out var disasterFire))
                _emergencyEffects.TriggerDisasterFire(disasterFire, _emergency);
            City.Economy.Incidents.Step(dt);
            _emergency.Step(dt);
            _emergencyEffects.Update(dt, _emergency);
            if (_emergencyEffects.TryConsumeExtinguishedDisasterFire(out var extinguishedFire))
                City.Economy.Disasters.NotifyFireExtinguished(extinguishedFire);
            _trafficSyncTimer -= dt;
            _dynamicCostRefreshTimer -= dt;
            if (_trafficSyncTimer <= 0f)
            {
                _trafficSyncTimer = 0.25f;
                if (City.Economy.Traffic.SyncPhysicalTraffic() && _dynamicCostRefreshTimer <= 0f)
                {
                    _dynamicCostRefreshTimer = 2.5f;
                    City.Lanes.RefreshDynamicCosts(City.Roads);
                }
            }
            _remainder += dt;
            while (_remainder >= GameClock.TickSeconds)
            {
                _remainder -= GameClock.TickSeconds;
                long start = MeasureTick ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                City.Economy.Tick();
                if (MeasureTick)
                    TickMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - start) *
                        (1000.0 / System.Diagnostics.Stopwatch.Frequency);
            }
        }

        internal void DrawPollutionBuffers(bool brush, in BuildingEntity preview, EntityId extensionOwner) =>
            _info.DrawPollutionBuffers(brush, preview, extensionOwner);

        internal void Draw(Camera camera, Vector3 target, bool zoning, bool editingPipes = false,
            ZoneCategory zoningTint = ZoneCategory.None, bool undergroundView = false)
        {
            float simStep = _visualStep;
            _visualStep = 0;
            bool showUnderground = undergroundView || Overlay == CityOverlayMode.Underground;
            _info.Draw(showUnderground && Overlay == CityOverlayMode.None ? CityOverlayMode.Underground : Overlay, target);
            _utilityLines.Refresh(editingPipes || Overlay is CityOverlayMode.Water or CityOverlayMode.Sewage);
            _smoke.Update(simStep, target);
            _helicopters.Update(simStep, target);
            _aircraft.Update(simStep);
            _fireEngines.Update(simStep);
#if XCITY_CAPTURE_PREVIEW
            if (_trailerDetail)
            {
                _fireEngines.Draw(camera, target, _fleet, _emergency, RoadRibbonRenderer.TrailerFullEnter);
                _emergencyEffects.Draw(target, _emergency, RoadRibbonRenderer.TrailerFullEnter);
                _roads.FlushTrailerDetail(camera, simStep);
            }
            else
#endif
            {
                _fireEngines.Draw(camera, target, _fleet, _emergency, DetailDistance);
                _emergencyEffects.Draw(target, _emergency, DetailDistance);
                _roads.Refresh(camera, 8, simStep);
            }
            RefreshStandaloneQuays();
            _streetlights.Refresh();
            RefreshCustomWater();
            _propBrush.Draw(camera);
            _zones.SetVisible(zoning);
            if (zoning) _zones.Update(new Bounds2D(target.x - 240, target.z - 240, target.x + 240, target.z + 240), zoningTint);
            float cameraDistance = camera != null ? Vector3.Distance(camera.transform.position, target) : 0f;
            int population = City.Economy.Population;
            float detailScale = Mathf.Clamp(DetailDistance / 106f, 0.75f, 2.2f);
#if XCITY_CAPTURE_PREVIEW
            if (_trailerDetail)
            {
                // Both overloads use AdaptiveAgentBudget.Unlimited and keep every active agent.
                _vehicles.Update();
                _lights.Update();
                _citizens.UpdateMesh();
            }
            else
#endif
            {
                _vehicles.Update(target, cameraDistance, population, GraphicsLevel, detailScale);
                _lights.Update();
                _citizens.UpdateMesh(target, cameraDistance, population, GraphicsLevel, detailScale);
            }
            _rail.Refresh(target, camera != null ? camera.transform.position : target, showUnderground);
            _portAnimations.Update(simStep, target);
            float hour = ClockHour;
            if (!showUnderground && DayRhythmV2.IsNightAt(hour) && AudioAcoustics.IsFestivalStageLive(hour, FestivalActive))
                _roads.DrawFestivalStageLights();
        }

        internal event Action<CitySound, Vec3> SoundEvent;
        private readonly List<EntityId> _audibleVehicles = new List<EntityId>(128);
        private readonly Func<EntityId, bool> _buildingInProgress;
        private AudioSourcesV2 _areaAudio;
        private float _areaTimer;
        private Vector3 _areaCenter;

        private void OnBusArrived(EntityId id)
        {
            if (_fleet.SampleVehiclePose(id, out var position, out _, out _))
                SoundEvent?.Invoke(CitySound.Brake, position);
        }

        private void OnTrainDeparted(EntityId id)
        {
            if (City.Rails.SampleCar(id, 0, out var front, out _, out _, out _))
                SoundEvent?.Invoke(CitySound.RailHorn, front);
        }

        internal AudioSourcesV2 SampleAudio(Vector3 target)
        {
            _audioTimer -= Time.unscaledDeltaTime;
            if (_audioTimer <= 0) { _audio.SyncVehicles(_fleet); _audioTimer = .25f; }
            _areaTimer -= Time.unscaledDeltaTime;
            if (_areaTimer <= 0 || (_areaCenter - target).sqrMagnitude > 100f)
            {
                _areaAudio = _audio.Sample(new Vec2(target.x, target.z), 145, City.Economy.Assignments, _buildingInProgress);
                _areaTimer = .16f;
                _areaCenter = target;
            }
            return _areaAudio;
        }

        internal void SampleMovingSounds(XCityAudioSystem audio, Vector3 listener, EntityId followed)
        {
            _audio.NearbyTraffic(new Vec2(listener.x, listener.z), _audibleVehicles);
            foreach (var id in _audibleVehicles)
            {
                if (!_fleet.TryGetVehicle(id, out var agent) || !agent.Active || agent.Parked ||
                    agent.ConcealedInParking || !_fleet.SampleVehiclePose(id, out var pos, out var forward, out _)) continue;
                var point = RoadRibbonRenderer.Vector(pos);
                float radial = Vector3.Dot((point - listener).normalized, RoadRibbonRenderer.Vector(forward)) * agent.Speed;
                if (agent.Role == VehicleRole.Emergency && _emergency?.SoundsSiren(id) == true)
                {
                    var siren = (EmergencyServiceV2)agent.VisualVariant switch
                    {
                        EmergencyServiceV2.Fire => CitySound.Fire,
                        EmergencyServiceV2.Medical => CitySound.Ambulance,
                        _ => CitySound.Police
                    };
                    audio.OfferSiren(siren, point, radial);
                }
                if (agent.Role == VehicleRole.Tram) audio.OfferRail(point, agent.Speed, radial);
                else if (id != followed) audio.OfferMotor(in agent, point, radial);
            }
            var rails = City.Rails;
            var trains = rails.Trains;
            for (int i = 0; i < trains.Count; i++)
            {
                var id = trains[i];
                float speed = rails.GetTrainSpeed(id);
                if (speed <= .1f || !rails.SampleCar(id, 0, out var front, out var rear, out _, out _)) continue;
                Vector3 point = RoadRibbonRenderer.Vector(front);
                float radial = Vector3.Dot((point - listener).normalized, RoadRibbonRenderer.Vector(front - rear).normalized) * speed;
                audio.OfferRail(point, speed, radial);
            }
        }

        internal bool TryTyrePass(Vector3 listener, Vector3 right, EntityId followed, EntityId recent,
            out EntityId vehicle, out float gain, out float pan) =>
            _audio.TryTyrePass(_fleet, new Vec3(listener.x, listener.y, listener.z), new Vec3(right.x, right.y, right.z),
                followed, recent, out vehicle, out gain, out pan);

        internal bool PickGround(Ray ray, out Vec3 hit)
        {
            hit = default;
            var terrain = City.Terrain;
            float near = 0, far = 4500;
            if (!Axis(ray.origin.x, ray.direction.x) || !Axis(ray.origin.z, ray.direction.z)) return false;
            float previous = near;
            if (Clearance(near) < 0) return false;
            float step = Mathf.Max(.5f, terrain.VertexSpacing * .45f);
            for (float distance = Mathf.Min(far, near + step);;)
            {
                if (Clearance(distance) <= 0)
                {
                    float low = previous, high = distance;
                    for (int i = 0; i < 14; i++)
                    {
                        float midpoint = (low + high) * .5f;
                        if (Clearance(midpoint) <= 0) high = midpoint;
                        else low = midpoint;
                    }
                    Vector3 point = ray.GetPoint(high);
                    hit = new Vec3(point.x, terrain.SampleHeight(point.x, point.z), point.z);
                    return true;
                }
                if (distance >= far) return false;
                previous = distance;
                distance = Mathf.Min(far, distance + step);
            }

            float Clearance(float distance)
            {
                var p = ray.GetPoint(distance);
                return p.y - terrain.SampleHeight(p.x, p.z);
            }

            bool Axis(float origin, float direction)
            {
                if (Mathf.Abs(direction) < 1e-6f) return origin >= 0 && origin <= terrain.WorldSize;
                float a = -origin / direction, b = (terrain.WorldSize - origin) / direction;
                near = Mathf.Max(near, Mathf.Min(a, b));
                far = Mathf.Min(far, Mathf.Max(a, b));
                return near <= far;
            }
        }

        internal bool FindBuilding(Vec2 point, out BuildingEntity building)
        {
            City.Buildings.QueryBuildings(new Bounds2D(point.X, point.Z, point.X, point.Z), _hits);
            foreach (var id in _hits)
                if (City.Buildings.TryGet(id, out building) && (building.CustomPolygon == null ? building.Footprint.ContainsPoint(point) :
                    Geometry2D.PointInPolygon(point, building.CustomPolygon))) return true;
            building = default;
            return false;
        }

        internal bool FindBuilding(Ray ray, out BuildingEntity building)
        {
            bool hitGround = PickGround(ray, out var ground);
            return FindBuilding(ray, BuildingPickReach(ray, hitGround, ground), out building, out _);
        }

        internal bool FindBuilding(Ray ray, float reach, out BuildingEntity building, out float distance) =>
            _roads.FindBuilding(ray, reach, out building, out distance);

        internal static float BuildingPickReach(Ray ray, bool hitGround, Vec3 ground) => hitGround
            ? Vector3.Dot(RoadRibbonRenderer.Vector(ground) - ray.origin, ray.direction) + .1f : 4500f;

        private readonly RoadSnapEngine _roadPicker = new RoadSnapEngine();

        internal bool FindRoad(Ray ray, out RoadEdge road, out Vec2 roadPoint)
        {
            road = default;
            roadPoint = default;
            bool underground = Overlay == CityOverlayMode.Underground;
            bool hitGround = PickGround(ray, out var ground);
            float reach = underground ? 4500f : BuildingPickReach(ray, hitGround, ground);
            var origin = new Vec3(ray.origin.x, ray.origin.y, ray.origin.z);
            var direction = new Vec3(ray.direction.x, ray.direction.y, ray.direction.z);
            if (!_roadPicker.TryPickRoad(City.Roads, origin, direction, reach, out var pick, tunnelsOnly: underground) ||
                !City.Roads.TryGetEdge(pick.TargetEdge, out road)) return false;
            roadPoint = Flat(Mathf.Abs(direction.Y) > 1e-5f
                ? origin + direction * ((pick.Position.Y - origin.Y) / direction.Y) : pick.Position);
            return true;
        }

        internal bool FindRoad(Vec2 point, out RoadEdge road)
        {
            road = default;
            float closest = float.PositiveInfinity;
            City.Roads.QueryEdgesInRadius(point, 10, _hits);
            foreach (var id in _hits)
            {
                if (!City.Roads.TryGetEdge(id, out var edge) || edge.Elevation == RoadElevationMode.Tunnel) continue;
                edge.Curve.ClosestPoint(point, out _, out float squared);
                float width = RoadProfile.Get(edge).HalfWidth;
                if (squared > width * width || squared >= closest) continue;
                road = edge;
                closest = squared;
            }
            return road.Id.IsValid;
        }

        internal bool FindZone(Vec2 point, out ZoneSlot zone) =>
            City.Zones.TryPickSlot(point, 0, false, out zone);

        internal static TerrainTerraformMode ToTerraformMode(BuildTool tool) => tool switch
        {
            BuildTool.RaiseTerrain => TerrainTerraformMode.Raise,
            BuildTool.LowerTerrain => TerrainTerraformMode.Lower,
            BuildTool.LevelTerrain => TerrainTerraformMode.Level,
            BuildTool.SlopeTerrain => TerrainTerraformMode.Slope,
            BuildTool.SoftenTerrain => TerrainTerraformMode.Soften,
            _ => TerrainTerraformMode.Level
        };

        internal bool Terraform(TerrainTerraformPreviewBuffer preview)
        {
            if (!City.Economy.TryTerraform(preview, out var undo, out var redo)) return false;
            RememberChange(undo, redo);
            City.Zones.ResolveOverlaps();
            return true;
        }


        private void RefreshCustomWater()
        {
            var terrain = City.Terrain;
            if (_customWaterVersion == terrain.WaterVersion) return;
            _customWaterVersion = terrain.WaterVersion;
            if (terrain.WaterSources.Count == 0)
            {
                if (_customWaterObj != null) _customWaterObj.SetActive(false);
                return;
            }
            if (_customWaterObj == null)
            {
                _customWaterObj = new GameObject("Custom elevated water");
                _customWaterObj.transform.SetParent(_root, false);
                _customWaterMesh = new Mesh { name = "Custom elevated water", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                _customWaterObj.AddComponent<MeshFilter>().sharedMesh = _customWaterMesh;
                var mr = _customWaterObj.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _fresh;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _customWaterBuilder.Clear();
            int n = terrain.VertexResolution;
            float spacing = terrain.VertexSpacing;
            for (int x = 0; x < n - 1; x++)
            for (int z = 0; z < n - 1; z++)
            {
                int i00 = x * n + z;
                int i10 = (x + 1) * n + z;
                int i01 = x * n + (z + 1);
                int i11 = (x + 1) * n + (z + 1);
                float w00 = terrain.LocalWaterHeightAtVertex(i00);
                float w10 = terrain.LocalWaterHeightAtVertex(i10);
                float w01 = terrain.LocalWaterHeightAtVertex(i01);
                float w11 = terrain.LocalWaterHeightAtVertex(i11);
                float level = Mathf.Max(Mathf.Max(w00, w10), Mathf.Max(w01, w11));
                if (!(level > 0.05f)) continue;
                float x0 = x * spacing, x1 = (x + 1) * spacing;
                float z0 = z * spacing, z1 = (z + 1) * spacing;
                // Match TerrainChunkRendererV2 fresh water vertex encoding:
                // R: shore proximity / shallow factor (1 at depth 0 -> 0 at depth >= 3m), G: rapids (0), BA: flow (128,128 = still lake).
                _customWaterBuilder.AddQuadColors(
                    new Vector3(x0, level, z0),
                    new Vector3(x0, level, z1),
                    new Vector3(x1, level, z1),
                    new Vector3(x1, level, z0),
                    WaterDepthColor(i00, level),
                    WaterDepthColor(i01, level),
                    WaterDepthColor(i11, level),
                    WaterDepthColor(i10, level),
                    Vector3.up);
            }
            _customWaterBuilder.ApplyTo(_customWaterMesh);
            _customWaterObj.SetActive(_customWaterMesh.vertexCount > 0);

            Color32 WaterDepthColor(int idx, float level)
            {
                float depth = Mathf.Max(0f, level - terrain.Height(idx));
                byte shore = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(1f - depth / 3f));
                return new Color32(shore, 0, 128, 128);
            }
        }

        internal void PlaceWaterSource(Vec2 center, float targetElevation, float radius)
        {
            var terrain = City.Terrain;
            var beforeSources = new List<WaterSourceV2>(terrain.WaterSources);
            var edits = new List<HeightEdit>();
            if (terrain.SampleHeight(center.X, center.Z) >= targetElevation - 0.6f)
            {
                float carveR = Math.Max(8f, radius * 0.6f);
                float spacing = terrain.VertexSpacing;
                int max = terrain.VertexResolution - 1;
                for (int x = Mathf.Max(0, Mathf.CeilToInt((center.X - carveR) / spacing)); x <= Mathf.Min(max, (center.X + carveR) / spacing); x++)
                for (int z = Mathf.Max(0, Mathf.CeilToInt((center.Z - carveR) / spacing)); z <= Mathf.Min(max, (center.Z + carveR) / spacing); z++)
                {
                    float dist = (new Vec2(x * spacing, z * spacing) - center).Length;
                    if (dist >= carveR) continue;
                    float falloff = 1f - dist / carveR;
                    int idx = x * terrain.VertexResolution + z;
                    float oldH = terrain.Height(idx);
                    float desired = targetElevation - 1.8f * (falloff * falloff * (3f - 2f * falloff));
                    if (desired < oldH) edits.Add(new HeightEdit(idx, oldH, desired));
                }
            }
            TerrainPatchDiff patch = edits.Count > 0 ? new TerrainPatchDiff(edits) : null;
            patch?.Apply(terrain);
            terrain.AddWaterSource(center.X, center.Z, targetElevation, radius);
            var afterSources = new List<WaterSourceV2>(terrain.WaterSources);
            RememberChange(() =>
            {
                if (patch != null && !patch.Matches(terrain, true)) return false;
                patch?.Revert(terrain);
                terrain.SetWaterSources(beforeSources);
                return true;
            }, () =>
            {
                if (patch != null && !patch.Matches(terrain, false)) return false;
                patch?.Apply(terrain);
                terrain.SetWaterSources(afterSources);
                return true;
            });
            City.Zones.ResolveOverlaps();
        }

        internal bool RemoveNearestWaterSource(Vec2 center, float maxDistance)
        {
            var terrain = City.Terrain;
            var beforeSources = new List<WaterSourceV2>(terrain.WaterSources);
            if (!terrain.RemoveNearestWaterSource(center.X, center.Z, maxDistance, out _)) return false;
            var afterSources = new List<WaterSourceV2>(terrain.WaterSources);
            RememberChange(() =>
            {
                terrain.SetWaterSources(beforeSources);
                return true;
            }, () =>
            {
                terrain.SetWaterSources(afterSources);
                return true;
            });
            return true;
        }

        internal bool RemoveBuilding(EntityId id, bool refundConstruction = false)
        {
            if (!City.Buildings.TryGet(id, out var building)) return false;
            int refund = refundConstruction ? City.Buildings.QuoteDemolitionRefund(id) : 0;
            if (!City.Economy.CanApplyDemolitionCredit(refund)) return false;
            bool removed = BuildingRules.IsRailStation(building.Model)
                ? City.RemoveStation(id, out var undo, out var redo)
                : City.Buildings.TryRemoveBuilding(id, out undo, out redo);
            if (!removed) return false;
            var transitUndo = City.Transit.DetachStationRoutes(id);
            RememberDemolition(refund, () =>
            {
                if (!undo()) return false;
                if (transitUndo == null || transitUndo()) return true;
                redo();
                return false;
            }, () =>
            {
                if (!redo()) return false;
                transitUndo = City.Transit.DetachStationRoutes(id);
                return true;
            });
            return true;
        }

        internal bool RemoveRoad(EntityId id, bool refundConstruction = false)
        {
            var roads = City.Roads;
            if (!roads.TryGetEdge(id, out var edge) || RoadBuilderV2.IsMapGateEdge(roads, id)) return false;
            int refund = refundConstruction ? City.Economy.QuoteRoadDemolitionRefund(edge) : 0;
            if (!City.Economy.CanApplyDemolitionCredit(refund)) return false;
            var paint = City.Zones.CaptureEdgePaint(id);
            object token = null;
            roads.Execute(net =>
            {
                token = net.ActiveCommand;
                net.RemoveEdge(id);
            });
            var transitUndo = City.Transit.DetachRoadStops(id);
            City.Zones.SyncWithRoadNetwork();
            RememberDemolition(refund, () =>
            {
                if (!roads.UndoCommand(token)) return false;
                City.Zones.SyncWithRoadNetwork();
                City.Zones.RestoreEdgePaint(paint);
                if (transitUndo == null || transitUndo()) return true;
                roads.RedoCommand(token);
                City.Zones.SyncWithRoadNetwork();
                return false;
            }, () =>
            {
                if (!roads.RedoCommand(token)) return false;
                transitUndo = City.Transit.DetachRoadStops(id);
                City.Zones.SyncWithRoadNetwork();
                return true;
            });
            return true;
        }

        internal bool RemoveRoadSegment(EntityId id, float distA, float distB)
        {
            var roads = City.Roads;
            if (!roads.TryGetEdge(id, out _) || RoadBuilderV2.IsMapGateEdge(roads, id)) return false;
            var paint = City.Zones.CaptureEdgePaint(id);
            if (!RoadBuilderV2.TryRemoveRoadSegment(roads, City.Terrain, id, distA, distB, out var undo))
                return false;
            var transitUndo = City.Transit.DetachRoadStops(id);
            City.Zones.SyncWithRoadNetwork();
            RememberChange(() =>
            {
                if (!undo.Undo()) return false;
                City.Zones.SyncWithRoadNetwork();
                City.Zones.RestoreEdgePaint(paint);
                return transitUndo == null || transitUndo();
            }, () =>
            {
                if (!undo.Redo()) return false;
                transitUndo = City.Transit.DetachRoadStops(id);
                City.Zones.SyncWithRoadNetwork();
                return true;
            });
            return true;
        }

        internal bool RemoveUtilityLine(int id)
        {
            if (!City.Economy.TryRemoveUtilityLine(id, out var undo, out var redo)) return false;
            RememberUtilityChange(undo, redo);
            return true;
        }

        internal void RememberUtilityChange(Func<bool> undo, Func<bool> redo)
        {
            City.Economy.RefreshZoneGrowthReport(refreshUtilities: true);
            RememberChange(() => Apply(undo), () => Apply(redo));

            bool Apply(Func<bool> action)
            {
                if (!action()) return false;
                City.Economy.RefreshZoneGrowthReport(refreshUtilities: true);
                return true;
            }
        }

        internal bool RemoveRail(EntityId id)
        {
            if (!City.Rails.TryRemoveTrack(id, out var undo, out var redo)) return false;
            RememberChange(undo, redo);
            return true;
        }

        internal bool RemoveBusStop(SavedId id, bool refundConstruction = false)
        {
            int refund = refundConstruction ? City.Economy.QuoteBusStopDemolitionRefund() : 0;
            if (!City.Economy.CanApplyDemolitionCredit(refund)) return false;
            if (!City.Transit.TryRemoveStop(id, out var undo, out var redo)) return false;
            RememberDemolition(refund, undo, redo);
            return true;
        }

        private void RememberDemolition(int refund, System.Func<bool> undo, System.Func<bool> redo)
        {
            var command = City.Economy.CreditDemolitionRefund(refund, undo, redo);
            RememberChange(command.Undo, command.Redo);
        }

        internal bool RemoveRoute(SavedId id)
        {
            if (!City.Transit.TryRemoveRoute(id, out var undo, out var redo)) return false;
            RememberChange(undo, redo);
            return true;
        }

        internal bool RemoveDistrict(EntityId id)
        {
            if (!City.Districts.TryRemoveDistrict(id, out var undo, out var redo)) return false;
            RememberChange(undo, redo);
            return true;
        }

        private float TrackLength(ref Vec3 a, ref Vec3 b, out EntityId start, out EntityId end, bool underground = false)
        {
            City.Rails.CopyNodeIds(_hits);
            start = SnapTrackEndpoint(ref a, underground);
            end = SnapTrackEndpoint(ref b, underground);
            return (b - a).Length;
        }

        internal Vec3 SnapTrackStart(Vec3 point, bool underground = false)
        {
            City.Rails.CopyNodeIds(_hits);
            SnapTrackEndpoint(ref point, underground);
            return point;
        }

        private EntityId SnapTrackEndpoint(ref Vec3 point, bool underground)
        {
            if (underground)
            {
                point = RailNetworkV2.ToUndergroundPosition(point, City.Terrain);
            }
            EntityId nearest = default;
            float distance = underground ? 36f : 4f;
            foreach (var id in _hits)
            {
                if (!City.Rails.TryGetNode(id, out var node) || node.IsUnderground != underground) continue;
                float candidate = underground
                    ? Vec2.DistanceSq(Flat(node.Position), Flat(point))
                    : Vec3.DistanceSq(node.Position, point);
                if (candidate >= distance) continue;
                distance = candidate;
                nearest = id;
            }
            if (City.Rails.TryGetNode(nearest, out var result))
            {
                point = result.Position;
                return nearest;
            }
            if (!underground && City.Terrain.Resources is MapResourcesV2 resources &&
                resources.TrySnapRailApproach(Flat(point), out var gate))
                point = new Vec3(gate.X, City.Terrain.SampleHeight(gate.X, gate.Z), gate.Z);
            if (underground)
            {
                // Snap directly to a MetroStation center at -8m so players can drag tunnels cleanly between stations.
                var flat = Flat(point);
                var bounds = new Bounds2D(flat.X - 14f, flat.Z - 14f, flat.X + 14f, flat.Z + 14f);
                var buildings = _stationSnapScratch;
                City.Buildings.QueryBuildings(bounds, buildings);
                float bestStationSq = 14f * 14f;
                for (int i = 0; i < buildings.Count; i++)
                {
                    if (!City.Buildings.TryGet(buildings[i], out var b) || b.Model != BuildingModel.MetroStation) continue;
                    float dSq = Vec2.DistanceSq(b.Footprint.Center, flat);
                    if (dSq >= bestStationSq) continue;
                    bestStationSq = dSq;
                    point = new Vec3(b.Position.X, b.Position.Y + RailNetworkV2.UndergroundDepthMeters, b.Position.Z);
                }
            }
            return default;
        }

        internal int QuoteTrack(Vec3 a, Vec3 b, bool doubleTrack, out CubicBezier3D first, out CubicBezier3D second, bool underground = false)
        {
            return QuoteTrack(a, b, doubleTrack, out first, out second, out _, out _, out _, out _, underground);
        }

        private int QuoteTrack(Vec3 a, Vec3 b, bool doubleTrack, out CubicBezier3D first, out CubicBezier3D second,
            out EntityId start, out EntityId end, out EntityId otherStart, out EntityId otherEnd, bool underground = false)
        {
            float length = TrackLength(ref a, ref b, out start, out end, underground);
            first = CubicBezier3D.Line(a, b);
            second = default;
            otherStart = otherEnd = default;
            if (length < 2) return -1;
            if (underground)
            {
                if (!City.Rails.CanPlaceTrack(first, isUnderground: true)) return -1;
                return RailNetworkV2.TrackCost(length, isDoubleTrack: true);
            }
            if (!City.Rails.CanPlaceTrack(first, false, roads: City.Roads)) return -1;
            int price = RailNetworkV2.TrackCost(length);
            if (!doubleTrack) return price;
            var axis = Flat(b - a).Normalized.PerpRight * TransportRules.ParallelRailSpacing;
            if (axis.LengthSq == 0) return -1;
            a += new Vec3(axis.X, 0, axis.Z);
            b += new Vec3(axis.X, 0, axis.Z);
            length = TrackLength(ref a, ref b, out otherStart, out otherEnd, false);
            if (length < 2 || (otherStart.IsValid && (otherStart == start || otherStart == end)) ||
                (otherEnd.IsValid && (otherEnd == end || otherEnd == start))) return -1;
            second = CubicBezier3D.Line(a, b);
            if (!City.Rails.CanPlaceTrack(second, false, roads: City.Roads)) return -1;
            return price + RailNetworkV2.TrackCost(length);
        }

        internal bool TryBuildTrack(Vec3 a, Vec3 b, bool doubleTrack = false, bool underground = false)
        {
            int price = QuoteTrack(a, b, doubleTrack, out var first, out var second,
                out var start, out var end, out var otherStart, out var otherEnd, underground);
            if (price < 0 || price > City.Economy.AvailableFunds) return false;
            var primary = TrackCommand(first, start, end, isDoubleTrack: underground, underground: underground);
            if (!primary.Redo()) return false;
            if (!doubleTrack || underground)
            {
                var command = City.Economy.Charge(price, primary.Undo, primary.Redo);
                RememberChange(command.Undo, command.Redo);
                return true;
            }
            var parallel = TrackCommand(second, otherStart, otherEnd, isDoubleTrack: false, underground: false);
            if (!parallel.Redo()) { primary.Undo(); return false; }
            var paired = City.Economy.Charge(price, () =>
            {
                if (!parallel.Undo()) return false;
                if (primary.Undo()) return true;
                parallel.Redo();
                return false;
            }, () =>
            {
                if (!primary.Redo()) return false;
                if (parallel.Redo()) return true;
                primary.Undo();
                return false;
            });
            RememberChange(paired.Undo, paired.Redo);
            return true;
        }

        private (System.Func<bool> Undo, System.Func<bool> Redo) TrackCommand(CubicBezier3D curve, EntityId start, EntityId end,
            bool isDoubleTrack = false, bool underground = false)
        {
            var rails = City.Rails;
            var a = curve.P0;
            var b = curve.P3;
            bool createStart = !start.IsValid;
            bool createEnd = !end.IsValid;
            EntityId edge = default;
            var splits = new List<EntityId>();
            var nodes = new List<EntityId>();
            bool Apply()
            {
                if (!rails.CanPlaceTrack(curve, underground, roads: City.Roads)) return false;
                if (createStart == rails.TryGetNode(start, out _) || createEnd == rails.TryGetNode(end, out _))
                    return false;
                if (createStart)
                {
                    if (start.IsValid) rails.RestoreNode(start, a, underground);
                    else start = rails.AddNode(a, isUnderground: underground);
                }
                if (createEnd)
                {
                    if (end.IsValid) rails.RestoreNode(end, b, underground);
                    else end = rails.AddNode(b, isUnderground: underground);
                }
                rails.CopyNodeIds(nodes);
                var before = new HashSet<EntityId>(nodes);
                edge = rails.AddTrackedEdge(edge, start, end, curve, isDoubleTrack, underground);
                rails.CopyNodeIds(nodes);
                splits.Clear();
                foreach (var id in nodes)
                    if (!before.Contains(id) && rails.IsPlatformSplit(id)) splits.Add(id);
                return true;
            }

            return (() =>
            {
                if (!rails.TryGetEdge(edge, out _)) return false;
                for (int i = splits.Count - 1; i >= 0; i--) rails.UndoPlatformSplit(splits[i]);
                if (!rails.RemoveEdge(edge)) return false;
                if (createStart) rails.RemoveNode(start);
                if (createEnd) rails.RemoveNode(end);
                return true;
            }, Apply);
        }

        internal bool PlaceBuilding(BuildingModel model, Vec2 point, bool freightStation = false,
            byte residentialStyleChoice = 0, bool withoutRoad = false, bool starterSewage = false)
        {
            if (withoutRoad)
            {
                if (!City.Economy.TryBuildDetachedBuilding(model, point, freightStation, out var undo, out var redo,
                    residentialStyleChoice, starterSewage)) return false;
                RememberChange(undo, redo);
                return true;
            }
            if (!City.Buildings.TryPlaceManual(model, point, 0, 1, out var command, freightStation, residentialStyleChoice, starterSewage)) return false;
            RememberChange(command.Undo, command.Redo);
            return true;
        }

        internal void RememberChange(System.Func<bool> undo, System.Func<bool> redo = null)
        {
            if (undo == null) return;
            if (_undo.Count == 32) _undo.RemoveAt(0);
            _undo.Add((undo, redo));
            _redo.Clear();
        }

        internal bool UndoTerrain()
        {
            if (_undo.Count == 0) return false;
            int last = _undo.Count - 1;
            var command = _undo[last];
            if (!command.Undo()) return false;
            _undo.RemoveAt(last);
            if (command.Redo != null) _redo.Push(command);
            else _redo.Clear();
            RefreshBuildState();
            return true;
        }

        internal bool RedoBuild()
        {
            if (_redo.Count == 0 || !_redo.Peek().Redo()) return false;
            _undo.Add(_redo.Pop());
            RefreshBuildState();
            return true;
        }

        private void RefreshBuildState()
        {
            City.Zones.SyncWithRoadNetwork();
            City.Zones.ResolveOverlaps();
        }

        internal static Vec2 Flat(Vec3 p) => new Vec2(p.X, p.Z);

        // --- GPU-Instanced Tree & Urban Prop Brush (32x32m spatial chunks) ---

        private readonly List<SavedPropInstance> _strokeAddedProps = new List<SavedPropInstance>();
        private readonly List<SavedPropInstance> _strokeRemovedProps = new List<SavedPropInstance>();
        private uint _propBrushCounter = 1u;

        internal void BeginPropBrushStroke()
        {
            _strokeAddedProps.Clear();
            _strokeRemovedProps.Clear();
        }

        internal int StampPropBrush(Vec2 center, float radius, int category, float density, bool erase)
        {
            radius = Mathf.Clamp(radius, 2f, 48f);
            if (erase)
            {
                int removed = _propBrush.EraseInRadius(center, radius, _strokeRemovedProps);
                return removed;
            }

            var terrain = City.Terrain;
            float area = Mathf.PI * radius * radius;
            float spacing = category == 0 ? 3.1f : (category == 1 ? 1.8f : 2.3f);
            int targetCount = Mathf.Clamp(Mathf.RoundToInt(area * density * (category == 0 ? 0.032f : 0.048f)), 1, 24);
            int placed = 0;

            for (int i = 0; i < targetCount; i++)
            {
                uint seed = HashPropSeed(_propBrushCounter++, center, i);
                float angle = ((seed & 0xFFFFu) / 65535f) * Mathf.PI * 2f;
                float r = Mathf.Sqrt(((seed >> 16) & 0xFFFFu) / 65535f) * radius;
                var pt = new Vec2(center.X + Mathf.Cos(angle) * r, center.Z + Mathf.Sin(angle) * r);
                if (pt.X < 2f || pt.Z < 2f || pt.X > terrain.WorldSize - 2f || pt.Z > terrain.WorldSize - 2f) continue;

                float waterDepth = terrain.WaterDepth(pt.X, pt.Z);
                if (category == 2)
                {
                    // Riverside boulders allowed on land and shallow shoreline up to 0.65m water depth.
                    if (waterDepth > 0.65f) continue;
                }
                else
                {
                    if (waterDepth > 0.05f) continue;
                }

                if (FindRoad(pt, out _) || FindBuilding(pt, out _)) continue;
                if (_propBrush.HasNeighborWithin(pt, spacing)) continue;

                float y = terrain.SampleHeight(pt.X, pt.Z);
                BrushedPropKind kind;
                float scale;
                uint s2 = HashPropSeed(seed, pt, 7);
                float uScale = (s2 & 0xFFu) / 255f;
                if (category == 1)
                {
                    kind = BrushedPropKind.Shrub;
                    scale = 0.80f + uScale * 0.55f;
                }
                else if (category == 2)
                {
                    kind = BrushedPropKind.Boulder;
                    scale = 0.75f + uScale * 0.85f;
                }
                else
                {
                    kind = (BrushedPropKind)((s2 >> 8) % 4u);
                    scale = 0.85f + uScale * 0.65f;
                }

                var inst = new SavedPropInstance
                {
                    Kind = (byte)kind,
                    X = pt.X,
                    Y = y,
                    Z = pt.Z,
                    Yaw = (((s2 >> 16) & 0xFFFFu) / 65535f) * 360f,
                    Scale = scale
                };
                _propBrush.Add(inst);
                _strokeAddedProps.Add(inst);
                placed++;
            }
            return placed;
        }

        internal void EndPropBrushStroke()
        {
            if (_strokeAddedProps.Count > 0)
            {
                var added = _strokeAddedProps.ToArray();
                _strokeAddedProps.Clear();
                RememberChange(() =>
                {
                    for (int i = 0; i < added.Length; i++) _propBrush.RemoveExact(added[i]);
                    return true;
                }, () =>
                {
                    for (int i = 0; i < added.Length; i++) _propBrush.Add(added[i]);
                    return true;
                });
            }
            else if (_strokeRemovedProps.Count > 0)
            {
                var removed = _strokeRemovedProps.ToArray();
                _strokeRemovedProps.Clear();
                RememberChange(() =>
                {
                    for (int i = 0; i < removed.Length; i++) _propBrush.Add(removed[i]);
                    return true;
                }, () =>
                {
                    for (int i = 0; i < removed.Length; i++) _propBrush.RemoveExact(removed[i]);
                    return true;
                });
            }
        }

        internal SavedPropChunk[] CapturePropChunks() => _propBrush.Capture();

        internal void RestorePropChunks(SavedPropChunk[] chunks) => _propBrush.Restore(chunks);

        private static uint HashPropSeed(uint counter, Vec2 pt, int salt)
        {
            uint h = counter * 747796405u + 2891336453u;
            h ^= (uint)Mathf.RoundToInt(pt.X * 17f) * 2654435761u;
            h ^= (uint)Mathf.RoundToInt(pt.Z * 31f) * 2246822519u;
            h ^= (uint)(salt * 374761393);
            h = ((h >> ((int)(h >> 28) + 4)) ^ h) * 277803737u;
            return (h >> 22) ^ h;
        }

        // --- Standalone Waterfront Quay / Promenade ---

        internal bool TryPlaceStandaloneQuay(Vec2 start, Vec2 end, float width = 5f)
        {
            var delta = end - start;
            float len = delta.Length;
            if (len < 4f) return false;

            var terrain = City.Terrain;
            var dir = delta / len;
            var right = dir.PerpRight;

            // Probe both sides along the quay to detect which side faces water (or lower terrain).
            float rightWaterScore = 0f, leftWaterScore = 0f;
            float maxWaterY = 0f;
            float rightLandSum = 0f, leftLandSum = 0f;
            int samples = Mathf.Clamp(Mathf.CeilToInt(len / 4f), 2, 16);
            for (int i = 0; i <= samples; i++)
            {
                var p = Vec2.Lerp(start, end, i / (float)samples);
                var pr = p + right * 2.5f;
                var pl = p - right * 2.5f;
                float dr = terrain.WaterDepth(pr.X, pr.Z);
                float dl = terrain.WaterDepth(pl.X, pl.Z);
                rightWaterScore += dr;
                leftWaterScore += dl;
                if (dr > 0.05f) maxWaterY = Mathf.Max(maxWaterY, terrain.SampleWaterElevation(pr.X, pr.Z));
                if (dl > 0.05f) maxWaterY = Mathf.Max(maxWaterY, terrain.SampleWaterElevation(pl.X, pl.Z));
                rightLandSum += terrain.SampleHeight(pr.X, pr.Z);
                leftLandSum += terrain.SampleHeight(pl.X, pl.Z);
            }

            sbyte waterSide;
            if (Mathf.Abs(rightWaterScore - leftWaterScore) > 0.1f)
                waterSide = rightWaterScore > leftWaterScore ? (sbyte)1 : (sbyte)-1;
            else
                waterSide = rightLandSum < leftLandSum ? (sbyte)1 : (sbyte)-1;

            float avgBackHeight = (waterSide > 0 ? leftLandSum : rightLandSum) / (samples + 1);
            float deckY = Mathf.Max(maxWaterY + 1.35f, avgBackHeight + 0.12f);

            var quay = new SavedStandaloneQuay
            {
                Start = new SavedPoint(new Vec3(start.X, deckY, start.Z)),
                End = new SavedPoint(new Vec3(end.X, deckY, end.Z)),
                DeckY = deckY,
                Width = Mathf.Clamp(width, 3f, 8f),
                WaterSide = waterSide
            };

            var edits = new List<HeightEdit>();
            TerrainCutAndFill.ApplyQuayBackfill(terrain, start, end, deckY, quay.Width, waterSide, 4.5f, edits, apply: true);
            TerrainPatchDiff patch = edits.Count > 0 ? new TerrainPatchDiff(edits) : null;

            _standaloneQuays.Add(quay);
            _standaloneQuaysDirty = true;

            RememberChange(() =>
            {
                if (patch != null && !patch.Matches(terrain, true)) return false;
                patch?.Revert(terrain);
                int idx = _standaloneQuays.Count - 1;
                if (idx >= 0) _standaloneQuays.RemoveAt(idx);
                _standaloneQuaysDirty = true;
                return true;
            }, () =>
            {
                if (patch != null && !patch.Matches(terrain, false)) return false;
                patch?.Apply(terrain);
                _standaloneQuays.Add(quay);
                _standaloneQuaysDirty = true;
                return true;
            });

            City.Zones.ResolveOverlaps();
            return true;
        }

        internal SavedStandaloneQuay[] CaptureStandaloneQuays() =>
            _standaloneQuays.Count == 0 ? Array.Empty<SavedStandaloneQuay>() : _standaloneQuays.ToArray();

        internal void RestoreStandaloneQuays(SavedStandaloneQuay[] quays)
        {
            _standaloneQuays.Clear();
            if (quays != null)
                for (int i = 0; i < quays.Length; i++)
                    _standaloneQuays.Add(quays[i]);
            _standaloneQuaysDirty = true;
        }

        private void RefreshStandaloneQuays()
        {
            if (!_standaloneQuaysDirty) return;
            _standaloneQuaysDirty = false;
            _quayBuilder.Clear();
            _quayLamps.Clear();

            for (int i = 0; i < _standaloneQuays.Count; i++)
                RoadRibbonRenderer.BuildStandaloneQuayMesh(_quayBuilder, City.Terrain, _standaloneQuays[i], _quayLamps);

            _streetlights.SetQuayLamps(_quayLamps);

            if (_standaloneQuays.Count == 0)
            {
                if (_standaloneQuayObj != null) _standaloneQuayObj.SetActive(false);
                return;
            }

            if (_standaloneQuayObj == null)
            {
                _standaloneQuayObj = new GameObject("Standalone waterfront quays");
                _standaloneQuayObj.transform.SetParent(_root, false);
                _standaloneQuayMesh = new Mesh { name = "Standalone waterfront quays", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                _standaloneQuayObj.AddComponent<MeshFilter>().sharedMesh = _standaloneQuayMesh;
                var mr = _standaloneQuayObj.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _surface;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            _quayBuilder.ApplyTo(_standaloneQuayMesh);
            _standaloneQuayObj.SetActive(_standaloneQuayMesh.vertexCount > 0);
        }

        public void Dispose()
        {
            City.Buildings.BuildingMoved -= UpdateMovedFleet;
            UnityEngine.Object.Destroy(_outerSea);
            if (_customWaterMesh != null) UnityEngine.Object.Destroy(_customWaterMesh);
            if (_customWaterObj != null) UnityEngine.Object.Destroy(_customWaterObj);
            if (_standaloneQuayMesh != null) UnityEngine.Object.Destroy(_standaloneQuayMesh);
            if (_standaloneQuayObj != null) UnityEngine.Object.Destroy(_standaloneQuayObj);
            _propBrush?.Dispose();
            _skirt?.Dispose();
            _vehicles?.Dispose(); _citizens?.Dispose(); _lights?.Dispose(); _rail?.Dispose(); _portAnimations?.Dispose();
            _info.Dispose();
            _utilityLines.Dispose();
            _zones.Dispose();
            _smoke.Dispose();
            _helicopters.Dispose();
            _aircraft.Dispose();
            _fireEngines.Dispose();
            _emergencyEffects.Dispose();
            _streetlights.Dispose();
            _roads.Dispose();
            City.Rails.TrainDeparted -= OnTrainDeparted;
            _audio.Dispose();
            UnityEngine.Object.Destroy(_root.gameObject);
            UnityEngine.Object.Destroy(_glow);
            UnityEngine.Object.Destroy(_fresh);
        }

        // Spatial 32x32m chunked prop brush storage + 0-alloc GPU-instanced renderer (up to 1023 instances per batch).
        private sealed class PropBrushSystemV2 : IDisposable
        {
            internal const int ChunkSize = 32;
            private const int KindCount = 6;
            private const int MaxBatchSize = 1023;
            private static bool _warnedMissingInstancedMat;

            private struct PropEntry
            {
                public SavedPropInstance Data;
                public Matrix4x4 Matrix;
            }

            private readonly Dictionary<long, List<PropEntry>> _chunks = new Dictionary<long, List<PropEntry>>();
            private readonly Mesh[] _meshes = new Mesh[KindCount];
            private readonly Matrix4x4[][] _batchBuffers = new Matrix4x4[KindCount][];
            private readonly int[] _batchCounts = new int[KindCount];
            private readonly Plane[] _frustumPlanes = new Plane[6];
            private readonly Material _instancedMat;
            private readonly int _layer;
            private int _totalCount;

            internal PropBrushSystemV2(int layer)
            {
                _layer = layer;
                var instanced = Resources.Load<Material>("XCityVertexColorInstanced");
                if (instanced != null)
                {
                    _instancedMat = new Material(instanced);
                }
                else
                {
                    if (!_warnedMissingInstancedMat)
                    {
                        Debug.LogWarning("Missing Resources/XCityVertexColorInstanced.mat for PropBrushSystemV2.");
                        _warnedMissingInstancedMat = true;
                    }
                    _instancedMat = new Material(Resources.Load<Shader>("XCityVertexColor"));
                }
                _instancedMat.enableInstancing = true;

                for (int k = 0; k < KindCount; k++)
                {
                    _meshes[k] = TreeMeshFactory.BuildInstancedPropMesh((BrushedPropKind)k);
                    _batchBuffers[k] = new Matrix4x4[MaxBatchSize];
                }
            }

            private static long ChunkKey(int cx, int cz) => ((long)cx << 32) | (uint)cz;
            private static int ChunkCoord(float v) => Mathf.FloorToInt(v / ChunkSize);

            internal void Add(in SavedPropInstance inst)
            {
                int cx = ChunkCoord(inst.X);
                int cz = ChunkCoord(inst.Z);
                long key = ChunkKey(cx, cz);
                if (!_chunks.TryGetValue(key, out var list))
                    _chunks.Add(key, list = new List<PropEntry>(16));
                list.Add(new PropEntry
                {
                    Data = inst,
                    Matrix = Matrix4x4.TRS(
                        new Vector3(inst.X, inst.Y, inst.Z),
                        Quaternion.Euler(0f, inst.Yaw, 0f),
                        new Vector3(inst.Scale, inst.Scale, inst.Scale))
                });
                _totalCount++;
            }

            internal void RemoveExact(in SavedPropInstance inst)
            {
                long key = ChunkKey(ChunkCoord(inst.X), ChunkCoord(inst.Z));
                if (!_chunks.TryGetValue(key, out var list)) return;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var d = list[i].Data;
                    if (d.Kind == inst.Kind && Mathf.Abs(d.X - inst.X) < 0.01f && Mathf.Abs(d.Z - inst.Z) < 0.01f)
                    {
                        list.RemoveAt(i);
                        _totalCount--;
                        if (list.Count == 0) _chunks.Remove(key);
                        return;
                    }
                }
            }

            internal int EraseInRadius(Vec2 center, float radius, List<SavedPropInstance> outRemoved)
            {
                float rSq = radius * radius;
                int minX = ChunkCoord(center.X - radius);
                int maxX = ChunkCoord(center.X + radius);
                int minZ = ChunkCoord(center.Z - radius);
                int maxZ = ChunkCoord(center.Z + radius);
                int removed = 0;
                for (int cx = minX; cx <= maxX; cx++)
                    for (int cz = minZ; cz <= maxZ; cz++)
                    {
                        long key = ChunkKey(cx, cz);
                        if (!_chunks.TryGetValue(key, out var list)) continue;
                        for (int i = list.Count - 1; i >= 0; i--)
                        {
                            var d = list[i].Data;
                            float dx = d.X - center.X;
                            float dz = d.Z - center.Z;
                            if (dx * dx + dz * dz > rSq) continue;
                            outRemoved?.Add(d);
                            list.RemoveAt(i);
                            _totalCount--;
                            removed++;
                        }
                        if (list.Count == 0) _chunks.Remove(key);
                    }
                return removed;
            }

            internal bool HasNeighborWithin(Vec2 pt, float spacing)
            {
                float minSq = spacing * spacing;
                int minX = ChunkCoord(pt.X - spacing);
                int maxX = ChunkCoord(pt.X + spacing);
                int minZ = ChunkCoord(pt.Z - spacing);
                int maxZ = ChunkCoord(pt.Z + spacing);
                for (int cx = minX; cx <= maxX; cx++)
                    for (int cz = minZ; cz <= maxZ; cz++)
                    {
                        if (!_chunks.TryGetValue(ChunkKey(cx, cz), out var list)) continue;
                        for (int i = 0; i < list.Count; i++)
                        {
                            float dx = list[i].Data.X - pt.X;
                            float dz = list[i].Data.Z - pt.Z;
                            if (dx * dx + dz * dz < minSq) return true;
                        }
                    }
                return false;
            }

            internal void Draw(Camera camera)
            {
                if (_totalCount == 0 || camera == null) return;
                GeometryUtility.CalculateFrustumPlanes(camera, _frustumPlanes);
                var camPos = camera.transform.position;
                bool cullShrubs = camPos.y > 260f;
                const float maxPropDistSq = 1150f * 1150f;
                var chunkExtent = new Vector3(ChunkSize + 6f, 64f, ChunkSize + 6f);

                foreach (var pair in _chunks)
                {
                    var list = pair.Value;
                    if (list.Count == 0) continue;
                    int cx = (int)(pair.Key >> 32);
                    int cz = (int)(pair.Key & 0xFFFFFFFFL);
                    float centerX = (cx + 0.5f) * ChunkSize;
                    float centerZ = (cz + 0.5f) * ChunkSize;
                    float dx = centerX - camPos.x;
                    float dz = centerZ - camPos.z;
                    if (dx * dx + dz * dz > maxPropDistSq) continue;
                    var bounds = new Bounds(
                        new Vector3(centerX, list[0].Data.Y + 4f, centerZ),
                        chunkExtent);
                    if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, bounds)) continue;

                    for (int i = 0; i < list.Count; i++)
                    {
                        int k = list[i].Data.Kind;
                        if ((uint)k >= KindCount) continue;
                        if (cullShrubs && k == (int)BrushedPropKind.Shrub) continue;
                        int count = _batchCounts[k];
                        _batchBuffers[k][count++] = list[i].Matrix;
                        _batchCounts[k] = count;
                        if (count == MaxBatchSize) Flush(k);
                    }
                }

                for (int k = 0; k < KindCount; k++)
                    if (_batchCounts[k] > 0) Flush(k);
            }

            private void Flush(int k)
            {
                int count = _batchCounts[k];
                _batchCounts[k] = 0;
                var shadows = k == (int)BrushedPropKind.Shrub
                    ? UnityEngine.Rendering.ShadowCastingMode.Off
                    : UnityEngine.Rendering.ShadowCastingMode.On;
                Graphics.DrawMeshInstanced(_meshes[k], 0, _instancedMat, _batchBuffers[k], count, null, shadows, true, _layer);
            }

            internal SavedPropChunk[] Capture()
            {
                if (_chunks.Count == 0) return Array.Empty<SavedPropChunk>();
                var result = new SavedPropChunk[_chunks.Count];
                int idx = 0;
                foreach (var pair in _chunks)
                {
                    var list = pair.Value;
                    var arr = new SavedPropInstance[list.Count];
                    for (int i = 0; i < list.Count; i++) arr[i] = list[i].Data;
                    result[idx++] = new SavedPropChunk
                    {
                        ChunkX = (int)(pair.Key >> 32),
                        ChunkZ = (int)(pair.Key & 0xFFFFFFFFL),
                        Props = arr
                    };
                }
                return result;
            }

            internal void Restore(SavedPropChunk[] chunks)
            {
                _chunks.Clear();
                _totalCount = 0;
                if (chunks == null) return;
                for (int i = 0; i < chunks.Length; i++)
                {
                    var props = chunks[i].Props;
                    if (props == null) continue;
                    for (int j = 0; j < props.Length; j++) Add(props[j]);
                }
            }

            public void Dispose()
            {
                for (int k = 0; k < KindCount; k++)
                    if (_meshes[k] != null) UnityEngine.Object.Destroy(_meshes[k]);
                if (_instancedMat != null) UnityEngine.Object.Destroy(_instancedMat);
                _chunks.Clear();
                _totalCount = 0;
            }
        }
    }
}
