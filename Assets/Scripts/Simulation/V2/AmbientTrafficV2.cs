using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum AmbientCarPhase : byte
    {
        MigratingIn,
        ParkedAtHome,
        CommutingOut,
        ParkedAtDestination,
        ReturningHome,
        OutsideThrough,
        LeavingCity,
        ConstructionDelivery,
        ParkedAtConstruction,
        SchoolBusRoute,
        ParkedAtSchool
    }

    /// <summary>
    /// Spawns real migrating vehicles from outside highway gates to residential homes,
    /// dispatches temporary construction delivery trucks to newly built sites,
    /// parks returning residents in in-compound bays, parking lots, or home driveways
    /// (reserving roadside curb stops strictly for temporary construction and initial move-in unloading),
    /// and runs daily return trips to real commercial, industrial, service, or park buildings.
    /// </summary>
    public sealed class AmbientTrafficV2
    {
        private const float ParkingLotSearchRadiusSq = 65f * 65f;
        private const float CurbSearchRadiusSq = 48f * 48f;
        private const float ExtendedCurbSearchRadiusSq = 120f * 120f;
        public const int DefaultMaxVehicles = 3000;
        public const float ShortBikeTripMaxDistanceMeters = 320f;
        public const byte BicycleVariantFlag = 0x80;
        private const int MaxPendingConstructionSites = 32;
        private const int MaxActiveSchoolBuses = 4;
        private const float SchoolBusSpawnInterval = 12f;
        private static readonly float[] EntrySpawnOffsets = { 2f, 10f, 18f, 26f };

        // Temporary curb unloading durations (seconds):
        // - Newly built construction delivery truck: 10–17s
        // - New resident move-in unloading before commuting out: 15–25s
        // - Standard home/destination dwell: 6–14s so more city vehicles stay actively moving
        private const float ConstructionDwellMin = 10f;
        private const uint ConstructionDwellRange = 8u;
        private const float MoveInDwellMin = 15f;
        private const uint MoveInDwellRange = 11u;
        private const float StandardDwellMin = 6f;
        private const uint StandardDwellRange = 9u;

        private sealed class TrackedCar
        {
            public EntityId VehicleId;
            public EntityId HomeId;
            public EntityId TargetId;
            public VehicleRole Role;
            public AmbientCarPhase Phase;
            public EntityId ParkedLotId;
            public EntityId ParkedDrivewayBuildingId;
            public int ParkedLotBay = -1;
            public int ParkedCurbSlot = -1;
            public float DwellTimer;
            public float LotProgress;
            public int LotSegment;
            public bool ApproachingLot, ExitingLot, LotMoving;
            public ParkingManeuverV2 Parking;
            public Vec3 RoadPose, RoadForward;
            public EntityId NextBuilding;
            public AmbientCarPhase NextPhase;
            public byte Variant;
        }

        private readonly BuildingManagerV2 _buildings;
        private readonly LaneGraph _lanes;
        private readonly VehicleSimulationV2 _fleet;
        private readonly int _maxVehicles;
        private readonly List<TrackedCar> _cars = new List<TrackedCar>();
        private readonly Stack<TrackedCar> _carPool = new Stack<TrackedCar>();
        private readonly List<EntityId> _buildingIds = new List<EntityId>();
        private readonly List<EntityId> _homes = new List<EntityId>();
        private readonly List<EntityId> _destinations = new List<EntityId>();
        private readonly List<EntityId> _schools = new List<EntityId>(16);
        private readonly List<EntityId> _parkingLots = new List<EntityId>();
        private readonly List<EntityId> _pendingConstructionSites = new List<EntityId>();
        private readonly List<LaneId> _entryLanes = new List<LaneId>();
        private readonly List<LaneId> _exitLanes = new List<LaneId>();
        private readonly List<LaneId> _route = new List<LaneId>();
        private readonly HashSet<EntityId> _knownBuildings = new HashSet<EntityId>();
        private readonly HashSet<EntityId> _assignedHomes = new HashSet<EntityId>();
        private readonly Dictionary<EntityId, ulong> _lotOccupancyMask;
        private readonly HashSet<EntityId> _lotsManeuvering;
        private readonly HashSet<EntityId> _occupiedDriveways = new HashSet<EntityId>();
        private bool _initializedBuildings;
        private int _lanesVersion = -1;
        private int _buildingsVersion = -1;
        private int _bikeLaneCount;
        private int _tramLaneCount;
        private float _bikeLaneCoverage;
        private int _shortCarTripsAvoidedByBikeLanes;
        private float _spawnTimer;
        private float _schoolBusTimer;
        private uint _rng = 0x5EED1234u;

        public int ActiveVehicleCount => _cars.Count;
        public int MaxVehicles => _maxVehicles;
        public float TimeOfDayHours { get; set; } = -1f;
        public event Action<EntityId> ConstructionDeliveryArrived;

        public void EnqueueConstructionTrucks(EntityId siteId, int count)
        {
            if (count <= 0 || !_buildings.TryGet(siteId, out var b) || !b.Access.IsValid || IsParkingFacility(b.Model))
                return;
            for (int t = 0; t < count && _pendingConstructionSites.Count < MaxPendingConstructionSites; t++)
                _pendingConstructionSites.Add(siteId);
        }
        public int ActiveTransitHubCount { get; set; }
        public int ActiveTransitRidership { get; set; }
        public int RegionalRailArrivals { get; set; }
        public int RegionalRailPassengers { get; set; }
        public int BikeLaneCount => _bikeLaneCount;
        public int TramLaneCount => _tramLaneCount;
        public float BikeLaneCoverage => _bikeLaneCoverage;
        public int ShortCarTripsAvoidedByBikeLanes => _shortCarTripsAvoidedByBikeLanes;
        public int DesiredVehicleCount => ComputeDesiredVehicles();

        public int ActiveBicycleCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _cars.Count; i++)
                    if (IsBicycleVariant(_cars[i].Variant)) count++;
                return count;
            }
        }

        public static bool IsBicycleVariant(byte variant) => (variant & BicycleVariantFlag) != 0;

        public static bool IsBikeLane(in LaneSpec lane) => (lane.AllowedAgents & RoadLaneAgents.Bicycle) != 0;

        public static float ComputeTransitModeShiftMultiplier(int activeHubStops, int transitRidership)
        {
            if (activeHubStops <= 0 && transitRidership <= 0) return 1f;
            float hubFactor = Math.Min(0.20f, Math.Max(0, activeHubStops) * 0.04f);
            float ridershipFactor = Math.Min(0.25f, Math.Max(0, transitRidership) * 0.001f);
            return 1f - Math.Min(0.40f, hubFactor + ridershipFactor);
        }

        public static float ComputeBikeModeShiftMultiplier(float bikeLaneCoverage)
        {
            if (!(bikeLaneCoverage > 0f) || !float.IsFinite(bikeLaneCoverage)) return 1f;
            return 1f - Math.Min(0.25f, bikeLaneCoverage * 0.30f);
        }

        internal void SyncTransitDemand(TransitOperationsV2 ops)
        {
            if (ops == null)
            {
                ActiveTransitHubCount = 0;
                ActiveTransitRidership = 0;
                RegionalRailArrivals = 0;
                RegionalRailPassengers = 0;
                return;
            }
            ActiveTransitHubCount = ops.ActiveHubStopCount;
            RegionalRailArrivals = ops.RegionalTrainArrivals;
            RegionalRailPassengers = ops.RegionalPassengersArrived;
            ActiveTransitRidership = ops.TotalWaitingRiders + ops.TotalOnboardRiders + ops.TotalHubTransfers +
                ops.Delivered(TransitModeV2.Tram) + ops.RegionalTrainCount * 30;
        }

        public bool HasConnectedBikeLaneCorridor(in RoadAccessPoint originAccess, in RoadAccessPoint destinationAccess)
        {
            RefreshCaches();
            if (_bikeLaneCount <= 0 || !originAccess.IsValid || !destinationAccess.IsValid) return false;
            if (!TryFindAccessLane(originAccess, RoadLaneAgents.Bicycle, out var startLane, out _)) return false;
            return TryFindPathToAccess(startLane, destinationAccess, RoadLaneAgents.Bicycle, out _, lanePreference: LanePreference.OuterLane);
        }

        public bool ShouldSpawnBicycle(in RoadAccessPoint originAccess, in RoadAccessPoint destinationAccess, float tripDistanceMeters)
        {
            if (!(tripDistanceMeters >= 0f) || tripDistanceMeters > ShortBikeTripMaxDistanceMeters) return false;
            return HasConnectedBikeLaneCorridor(in originAccess, in destinationAccess);
        }

        public int ParkedVehicleCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _cars.Count; i++)
                {
                    var phase = _cars[i].Phase;
                    if (phase == AmbientCarPhase.ParkedAtHome ||
                        phase == AmbientCarPhase.ParkedAtDestination ||
                        phase == AmbientCarPhase.ParkedAtConstruction ||
                        phase == AmbientCarPhase.ParkedAtSchool)
                        count++;
                }
                return count;
            }
        }

        public int CurbParkedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _cars.Count; i++)
                    if (_cars[i].ParkedCurbSlot >= 0) count++;
                return count;
            }
        }

        public int HomeCurbParkedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _cars.Count; i++)
                    if (_cars[i].ParkedCurbSlot >= 0 && _cars[i].Phase == AmbientCarPhase.ParkedAtHome) count++;
                return count;
            }
        }

        public int ConstructionCurbParkedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _cars.Count; i++)
                    if (_cars[i].ParkedCurbSlot >= 0 && _cars[i].Phase == AmbientCarPhase.ParkedAtConstruction) count++;
                return count;
            }
        }

        public int CommutingVehicleCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _cars.Count; i++)
                {
                    var phase = _cars[i].Phase;
                    if (phase == AmbientCarPhase.CommutingOut || phase == AmbientCarPhase.ReturningHome)
                        count++;
                }
                return count;
            }
        }

        public int ConstructionVehicleCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _cars.Count; i++)
                {
                    var phase = _cars[i].Phase;
                    if (phase == AmbientCarPhase.ConstructionDelivery || phase == AmbientCarPhase.ParkedAtConstruction)
                        count++;
                }
                return count;
            }
        }

        public int SchoolBusCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _cars.Count; i++)
                {
                    var phase = _cars[i].Phase;
                    if (phase == AmbientCarPhase.SchoolBusRoute || phase == AmbientCarPhase.ParkedAtSchool)
                        count++;
                }
                return count;
            }
        }

        public int LotParkedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _cars.Count; i++)
                    if (_cars[i].ParkedLotId.IsValid) count++;
                return count;
            }
        }

        public int DrivewayParkedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _cars.Count; i++)
                    if (_cars[i].ParkedDrivewayBuildingId.IsValid) count++;
                return count;
            }
        }

        public AmbientTrafficV2(BuildingManagerV2 buildings, LaneGraph lanes, VehicleSimulationV2 fleet, int maxVehicles = DefaultMaxVehicles)
        {
            _buildings = buildings ?? throw new ArgumentNullException(nameof(buildings));
            _lanes = lanes ?? throw new ArgumentNullException(nameof(lanes));
            _fleet = fleet ?? throw new ArgumentNullException(nameof(fleet));
            _maxVehicles = Math.Max(1, maxVehicles);
            _lotOccupancyMask = new Dictionary<EntityId, ulong>(_maxVehicles);
            _lotsManeuvering = new HashSet<EntityId>(_maxVehicles);
            RefreshCaches();
        }

        public void Step(float dt)
        {
            if (!(dt > 0) || !float.IsFinite(dt) || !_fleet.IsCurrent) return;
            RefreshCaches();

            for (int i = _cars.Count - 1; i >= 0; i--)
            {
                var car = _cars[i];
                if (!_fleet.TryGetVehicle(car.VehicleId, out var agent))
                {
                    ReleaseCarTracking(car);
                    _cars.RemoveAt(i);
                    ReturnCar(car);
                    continue;
                }

                if (car.Phase == AmbientCarPhase.ParkedAtHome ||
                    car.Phase == AmbientCarPhase.ParkedAtDestination ||
                    car.Phase == AmbientCarPhase.ParkedAtConstruction ||
                    car.Phase == AmbientCarPhase.ParkedAtSchool)
                {
                    if (car.ParkedLotId.IsValid && !_buildings.TryGet(car.ParkedLotId, out _))
                    {
                        _fleet.Despawn(car.VehicleId);
                        ReleaseCarTracking(car);
                        _cars.RemoveAt(i);
                        ReturnCar(car);
                        continue;
                    }
                    if (car.LotMoving)
                    {
                        AdvanceLotManeuver(car, dt);
                        continue;
                    }
                    if (car.ExitingLot)
                    {
                        CompleteLotDeparture(car);
                        continue;
                    }
                    float dwellRate = 1f;
                    if (TimeOfDayHours >= 0f && float.IsFinite(TimeOfDayHours))
                    {
                        DayPeriod period = DayRhythmV2.PeriodAt(TimeOfDayHours);
                        if (car.Phase == AmbientCarPhase.ParkedAtHome)
                        {
                            if (period == DayPeriod.MorningRush) dwellRate = 1.8f;
                            else if (period == DayPeriod.QuietNight) dwellRate = 0.35f;
                        }
                        else if (car.Phase == AmbientCarPhase.ParkedAtDestination)
                        {
                            if (period == DayPeriod.EveningRush) dwellRate = 1.8f;
                            else if (period == DayPeriod.MorningRush) dwellRate = 0.65f;
                        }
                    }
                    car.DwellTimer -= dt * dwellRate;
                    if (car.DwellTimer <= 0f)
                    {
                        if (car.Phase == AmbientCarPhase.ParkedAtConstruction ||
                            car.Phase == AmbientCarPhase.ParkedAtSchool)
                            TryDepartConstruction(car, i);
                        else
                            TryDepart(car, i);
                    }
                    continue;
                }

                if (agent.Active) continue;

                // Arrived at end of route.
                if (car.ApproachingLot)
                {
                    if (_buildings.TryGet(car.ParkedLotId, out _) &&
                        _fleet.SampleVehiclePose(car.VehicleId, out car.RoadPose, out car.RoadForward, out _) &&
                        _fleet.ParkAtPose(car.VehicleId, car.RoadPose, car.RoadForward))
                    {
                        car.ApproachingLot = false;
                        car.Phase = car.NextPhase;
                        car.LotMoving = true;
                        continue;
                    }
                    ReleaseLotBay(car);
                }
                if (car.Phase == AmbientCarPhase.OutsideThrough || car.Phase == AmbientCarPhase.LeavingCity)
                {
                    _fleet.Despawn(car.VehicleId);
                    ReleaseCarTracking(car);
                    _cars.RemoveAt(i);
                    ReturnCar(car);
                    continue;
                }

                if (car.Phase == AmbientCarPhase.ConstructionDelivery ||
                    car.Phase == AmbientCarPhase.SchoolBusRoute)
                {
                    if (car.Phase == AmbientCarPhase.ConstructionDelivery)
                        ConstructionDeliveryArrived?.Invoke(car.TargetId);
                    AmbientCarPhase parked = car.Phase == AmbientCarPhase.SchoolBusRoute
                        ? AmbientCarPhase.ParkedAtSchool
                        : AmbientCarPhase.ParkedAtConstruction;
                    float constructionDwell = ConstructionDwellMin + (NextUInt() % ConstructionDwellRange);
                    if (TryParkAtCurbSlot(car, car.TargetId, parked, CurbSearchRadiusSq, constructionDwell))
                        continue;
                    if (TryParkAtCurbSlot(car, car.TargetId, parked, ExtendedCurbSearchRadiusSq, constructionDwell))
                        continue;
                    if (TryParkInHomeDriveway(car, car.TargetId, parked, reserveDriveway: false, dwellSeconds: constructionDwell))
                        continue;
                    if (TryRouteCarToExitGate(car, agent.CurrentLane, agent.Distance))
                        continue;
                    _fleet.Despawn(car.VehicleId);
                    ReleaseCarTracking(car);
                    _cars.RemoveAt(i);
                    ReturnCar(car);
                    continue;
                }

                EntityId arrivalBuilding = car.Phase == AmbientCarPhase.CommutingOut ? car.TargetId : car.HomeId;
                AmbientCarPhase parkedPhase = car.Phase == AmbientCarPhase.CommutingOut
                    ? AmbientCarPhase.ParkedAtDestination
                    : AmbientCarPhase.ParkedAtHome;
                bool isMoveInArrival = car.Phase == AmbientCarPhase.MigratingIn;
                bool isReturningHome = car.Phase == AmbientCarPhase.ReturningHome;
                // Only initial move-in unloading and workplace/commercial stops may use roadside curb slots;
                // returning residents never default-park along the curb in front of their home.
                bool allowCurb = !isReturningHome;
                float dwellSeconds = isMoveInArrival
                    ? MoveInDwellMin + (NextUInt() % MoveInDwellRange)
                    : StandardDwellMin + (NextUInt() % StandardDwellRange);
                if (!isMoveInArrival && TimeOfDayHours >= 0f && float.IsFinite(TimeOfDayHours))
                {
                    var rhythm = DayRhythmV2.Sample(TimeOfDayHours);
                    dwellSeconds *= parkedPhase == AmbientCarPhase.ParkedAtHome
                        ? rhythm.HomeDwellMultiplier
                        : rhythm.DestinationDwellMultiplier;
                }

                if (TryParkNearBuilding(car, arrivalBuilding, parkedPhase, CurbSearchRadiusSq, allowCurb, dwellSeconds))
                    continue;
                if (allowCurb && TryParkNearBuilding(car, arrivalBuilding, parkedPhase, ExtendedCurbSearchRadiusSq, allowCurb: true, dwellSeconds))
                    continue;

                // Never vanish in the street: if commuting destination is full, drive back home;
                // if home parking/driveway is full, pull into the home's own yard/driveway rather than hogging the curb.
                if (car.Phase == AmbientCarPhase.CommutingOut && TryRouteCarToBuilding(car, agent.CurrentLane, agent.Distance, car.HomeId, AmbientCarPhase.ReturningHome))
                    continue;
                if (TryParkInHomeDriveway(car, arrivalBuilding, parkedPhase, reserveDriveway: false, dwellSeconds: dwellSeconds))
                    continue;
                if (TryRouteCarToExitGate(car, agent.CurrentLane, agent.Distance))
                    continue;
                // Last-resort hold inside home yard rather than vanishing mid-street.
                if (TryParkInHomeDriveway(car, car.HomeId, AmbientCarPhase.ParkedAtHome, reserveDriveway: false, dwellSeconds: dwellSeconds))
                    continue;
            }

            if (_schools.Count > 0 && _cars.Count < _maxVehicles && TimeOfDayHours >= 0f && float.IsFinite(TimeOfDayHours))
            {
                DayPeriod period = DayRhythmV2.PeriodAt(TimeOfDayHours);
                if (period == DayPeriod.MorningRush || period == DayPeriod.EveningRush)
                {
                    _schoolBusTimer -= dt;
                    if (_schoolBusTimer <= 0f)
                    {
                        int cap = Math.Min(MaxActiveSchoolBuses, _schools.Count);
                        _schoolBusTimer = SchoolBusCount < cap && TrySpawnSchoolBus() ? SchoolBusSpawnInterval : 4f;
                    }
                }
            }

            _spawnTimer -= dt;
            if (_spawnTimer > 0f) return;

            int desired = ComputeDesiredVehicles();
            int deficit = desired - _cars.Count;
            _spawnTimer = deficit > 24 ? 0.15f : deficit > 6 ? 0.35f : 0.65f;

            if (_pendingConstructionSites.Count > 0 && _cars.Count < _maxVehicles)
            {
                var siteId = _pendingConstructionSites[0];
                _pendingConstructionSites.RemoveAt(0);
                if (TrySpawnConstructionTruck(siteId))
                    return;
            }

            if (deficit > 0)
            {
                int batch = Math.Clamp(deficit / 8, 1, 8);
                for (int s = 0; s < batch && _cars.Count < desired; s++)
                {
                    if (_bikeLaneCount > 0 && _homes.Count > 0 && _destinations.Count > 0 &&
                        ((NextUInt() % 3u) == 0u || ActiveBicycleCount == 0) &&
                        TrySpawnUrbanBicycle())
                    {
                        continue;
                    }
                    if (!TrySpawnMigrantOrCommuter()) break;
                }
            }
        }

        private int ComputeDesiredVehicles()
        {
            int residents = 0;
            for (int i = 0; i < _homes.Count; i++)
                if (_buildings.TryGet(_homes[i], out var home))
                    residents += home.ResidentCount;

            int commercialJobs = 0;
            int industrialJobs = 0;
            for (int i = 0; i < _destinations.Count; i++)
            {
                if (!_buildings.TryGet(_destinations[i], out var dest)) continue;
                int jobs = ServiceCatalog.Jobs(UtilitiesV2.Facts(dest));
                if (dest.Type == CellType.Commercial) commercialJobs += jobs;
                else if (dest.Type == CellType.Industrial) industrialJobs += jobs;
            }

            int byHomes = _homes.Count > 0 ? Math.Max(_homes.Count * 2, (residents * 7 + 5) / 10) : 0;
            int byWorkplaces = commercialJobs / 4 + industrialJobs / 5;
            int localDemand = byHomes + byWorkplaces;
            if (ActiveTransitHubCount > 0 || ActiveTransitRidership > 0 || _bikeLaneCoverage > 0f)
            {
                float modeShift = ComputeTransitModeShiftMultiplier(ActiveTransitHubCount, ActiveTransitRidership) *
                    ComputeBikeModeShiftMultiplier(_bikeLaneCoverage);
                localDemand = (int)MathF.Round(localDemand * modeShift);
            }
            int throughTraffic = _entryLanes.Count > 0 && _exitLanes.Count > 0 ? Math.Max(8, _entryLanes.Count * 5) : 0;
            int baseDesired = Math.Max(localDemand, throughTraffic);
            if (TimeOfDayHours < 0f || !float.IsFinite(TimeOfDayHours))
                return Math.Min(_maxVehicles, baseDesired);

            float mult = DayRhythmV2.TrafficMultiplier(TimeOfDayHours);
            int scaled = (int)MathF.Round(baseDesired * mult);
            int floor = throughTraffic > 0
                ? Math.Max(2, Math.Min(throughTraffic, (int)MathF.Ceiling(throughTraffic * 0.25f)))
                : (baseDesired > 0 ? 1 : 0);
            return Math.Min(_maxVehicles, Math.Max(floor, scaled));
        }

        private TrackedCar RentCar()
        {
            var car = _carPool.Count > 0 ? _carPool.Pop() : new TrackedCar();
            car.VehicleId = default;
            car.HomeId = default;
            car.TargetId = default;
            car.Role = VehicleRole.Car;
            car.Phase = AmbientCarPhase.MigratingIn;
            car.ParkedLotId = default;
            car.ParkedDrivewayBuildingId = default;
            car.ParkedLotBay = -1;
            car.ParkedCurbSlot = -1;
            car.DwellTimer = 0f;
            car.LotProgress = 0;
            car.LotSegment = 0;
            car.ApproachingLot = car.ExitingLot = car.LotMoving = false;
            car.Variant = 0;
            return car;
        }

        private void ReturnCar(TrackedCar car)
        {
            if (_carPool.Count < 512) _carPool.Push(car);
        }

        private void RefreshCaches()
        {
            if (_lanesVersion != _lanes.BuiltNetworkVersion)
            {
                _lanesVersion = _lanes.BuiltNetworkVersion;
                _entryLanes.Clear();
                _exitLanes.Clear();
                int bikeLanes = 0;
                int tramLanes = 0;
                int carLanes = 0;
                var roads = _buildings.Roads;
                for (int i = 0; i < _lanes.EdgeLanes.Count; i++)
                {
                    var lane = _lanes.EdgeLanes[i];
                    if ((lane.AllowedAgents & RoadLaneAgents.Bicycle) != 0)
                        bikeLanes++;
                    if ((lane.AllowedAgents & RoadLaneAgents.Tram) != 0)
                        tramLanes++;
                    if ((lane.AllowedAgents & RoadLaneAgents.Car) != 0)
                        carLanes++;
                    if ((lane.AllowedAgents & (RoadLaneAgents.Car | RoadLaneAgents.Freight)) == 0) continue;
                    if (roads.TryGetNode(lane.FromNode, out var from) && from.IsMapGate)
                        _entryLanes.Add(lane.Id);
                    if (roads.TryGetNode(lane.ToNode, out var to) && to.IsMapGate)
                        _exitLanes.Add(lane.Id);
                }
                _bikeLaneCount = bikeLanes;
                _tramLaneCount = tramLanes;
                _bikeLaneCoverage = carLanes > 0 ? Math.Min(1f, (float)bikeLanes / carLanes) : 0f;
            }

            if (_buildingsVersion != _buildings.Version)
            {
                _buildingsVersion = _buildings.Version;
                _homes.Clear();
                _destinations.Clear();
                _schools.Clear();
                _parkingLots.Clear();
                _buildings.CopyIds(_buildingIds);
                for (int i = 0; i < _buildingIds.Count; i++)
                {
                    var id = _buildingIds[i];
                    if (!_buildings.TryGet(id, out var b)) continue;
                    bool isNewBuilding = _knownBuildings.Add(id);
                    if (_initializedBuildings && isNewBuilding && b.Access.IsValid &&
                        !IsParkingFacility(b.Model))
                    {
                        int trucks = BuildingRules.ConstructionTruckCount(b.Width, b.Depth, b.Height, b.CustomPolygon != null);
                        for (int t = 0; t < trucks && _pendingConstructionSites.Count < MaxPendingConstructionSites; t++)
                            _pendingConstructionSites.Add(id);
                    }
                    if (IsParkingFacility(b.Model) || HasAnnexFrontage(b))
                    {
                        _parkingLots.Add(id);
                        continue;
                    }
                    if (!b.Access.IsValid) continue;
                    if (b.Type == CellType.Residential && b.ResidentCount > 0)
                        _homes.Add(id);
                    else if (b.Type == CellType.Commercial || b.Type == CellType.Industrial ||
                        b.Type == CellType.School || b.Type == CellType.CivicService || ParkCatalog.IsPark(b.Model))
                    {
                        _destinations.Add(id);
                        if (b.Type == CellType.School) _schools.Add(id);
                    }
                }
                _initializedBuildings = true;
            }
        }

        internal static LanePreference ResolveLanePreference(VehicleRole role, byte variant)
        {
            switch (role)
            {
                case VehicleRole.Bus:
                case VehicleRole.Freight:
                case VehicleRole.Garbage:
                    return LanePreference.OuterLane;
                case VehicleRole.Car:
                    return VehicleScaleCatalog.IsResidentScooterVariant(variant)
                        ? LanePreference.OuterLane
                        : LanePreference.InnerLane;
                case VehicleRole.OutsideTraffic:
                    return variant == VehicleScaleCatalog.OutsideCoachVariant
                        ? LanePreference.OuterLane
                        : LanePreference.InnerLane;
                case VehicleRole.Emergency:
                    return LanePreference.InnerLane;
                default:
                    return LanePreference.Neutral;
            }
        }

        private static RoadLaneAgents LaneAgentsFor(VehicleRole role) => role switch
        {
            VehicleRole.Bus => RoadLaneAgents.Bus,
            VehicleRole.Freight => RoadLaneAgents.Freight,
            _ => RoadLaneAgents.Car
        };

        private static bool MatchesEntryLanePreference(EdgeLane lane, LanePreference pref)
        {
            if (pref == LanePreference.Neutral) return true;
            bool isMultiLane = lane.LeftAdjacentLane.IsValid || lane.RightAdjacentLane.IsValid;
            if (!isMultiLane) return true;
            return pref == LanePreference.InnerLane
                ? lane.RightAdjacentLane.IsValid
                : !lane.RightAdjacentLane.IsValid;
        }

        private EntityId TrySpawnStaggeredOnEntry(VehicleRole role, EdgeLane entryLane, byte variant, float destDist = float.PositiveInfinity)
        {
            float maxOffset = entryLane.Length * 0.45f;
            for (int o = 0; o < EntrySpawnOffsets.Length; o++)
            {
                float startDist = o == 0
                    ? Math.Min(EntrySpawnOffsets[0], entryLane.Length * 0.25f)
                    : EntrySpawnOffsets[o];
                if (o > 0 && startDist >= maxOffset) break;
                if (_route.Count == 1 && destDist <= startDist + 1f) continue;
                var vid = _fleet.Spawn(role, _route, startDist, variant, destDist);
                if (vid.IsValid) return vid;
            }
            return default;
        }

        private bool TrySpawnConstructionTruck(EntityId siteId)
        {
            if (!_buildings.TryGet(siteId, out var site) || !site.Access.IsValid) return false;
            const LanePreference freightPref = LanePreference.OuterLane;
            byte truck = ConstructionTruckVariant(site);

            if (_entryLanes.Count > 0)
            {
                int offset = (int)(NextUInt() % (uint)_entryLanes.Count);
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < _entryLanes.Count; i++)
                    {
                        var entry = _entryLanes[(offset + i) % _entryLanes.Count];
                        var entryLane = _lanes.EdgeLanes[entry.Index];
                        if ((entryLane.AllowedAgents & RoadLaneAgents.Freight) == 0) continue;
                        bool preferred = MatchesEntryLanePreference(entryLane, freightPref);
                        if ((pass == 0) != preferred) continue;
                        if (!TryFindPathToAccess(entry, site.Access, RoadLaneAgents.Freight, out float destDist, lanePreference: freightPref)) continue;
                        var vid = TrySpawnStaggeredOnEntry(VehicleRole.Freight, entryLane, truck, destDist);
                        if (!vid.IsValid) continue;
                        var tc = RentCar();
                        tc.VehicleId = vid;
                        tc.TargetId = siteId;
                        tc.Role = VehicleRole.Freight;
                        tc.Phase = AmbientCarPhase.ConstructionDelivery;
                        tc.Variant = truck;
                        _cars.Add(tc);
                        return true;
                    }
                }
            }

            for (int i = 0; i < _destinations.Count; i++)
            {
                var originId = _destinations[(int)((NextUInt() + (uint)i) % (uint)_destinations.Count)];
                if (originId == siteId) continue;
                if (!_buildings.TryGet(originId, out var origin) ||
                    !TryFindAccessLane(origin.Access, RoadLaneAgents.Freight, out var startLane, out float startDist))
                    continue;
                if (!TryFindPathToAccess(startLane, site.Access, RoadLaneAgents.Freight, out float destDist, lanePreference: freightPref)) continue;
                if (_route.Count == 1 && destDist <= startDist + 1f) continue;
                var vid = _fleet.Spawn(VehicleRole.Freight, _route, startDist, truck, destDist);
                if (!vid.IsValid) continue;
                var tc = RentCar();
                tc.VehicleId = vid;
                tc.TargetId = siteId;
                tc.Role = VehicleRole.Freight;
                tc.Phase = AmbientCarPhase.ConstructionDelivery;
                tc.Variant = truck;
                _cars.Add(tc);
                return true;
            }

            return false;
        }

        // Sites rotate dump truck / concrete mixer / maintenance truck; civic and utility builds dispatch maintenance trucks directly.
        private static byte ConstructionTruckVariant(in BuildingEntity site)
        {
            if (site.Type is CellType.CivicService or CellType.PowerPlant)
                return VehicleScaleCatalog.FreightVariant(VehicleModelKind.MaintenanceTruck);
            return (site.Id.Index & 3) switch
            {
                1 => VehicleScaleCatalog.FreightVariant(VehicleModelKind.ConcreteMixer),
                3 => VehicleScaleCatalog.FreightVariant(VehicleModelKind.MaintenanceTruck),
                _ => VehicleScaleCatalog.FreightVariant(VehicleModelKind.DumpTruck)
            };
        }

        // shortcut: school buses reuse the construction curb-dwell/exit-gate flow with SchoolBusRoute/ParkedAtSchool phases
        // so buses pull up near schools at rush hours without needing dedicated school-bus transit routes.
        private bool TrySpawnSchoolBus()
        {
            if (_schools.Count == 0) return false;
            int schoolOffset = (int)(NextUInt() % (uint)_schools.Count);
            EntityId schoolId = default;
            BuildingEntity school = default;
            for (int i = 0; i < _schools.Count; i++)
            {
                var candidate = _schools[(schoolOffset + i) % _schools.Count];
                if (!_buildings.TryGet(candidate, out var b) || !b.Access.IsValid) continue;
                if (!HasActiveSchoolBusFor(candidate))
                {
                    schoolId = candidate;
                    school = b;
                    break;
                }
                if (!schoolId.IsValid)
                {
                    schoolId = candidate;
                    school = b;
                }
            }
            if (!schoolId.IsValid) return false;

            const LanePreference busPref = LanePreference.OuterLane;
            const byte variant = VehicleScaleCatalog.BusVariantSchool;

            if (_entryLanes.Count > 0)
            {
                int offset = (int)(NextUInt() % (uint)_entryLanes.Count);
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < _entryLanes.Count; i++)
                    {
                        var entry = _entryLanes[(offset + i) % _entryLanes.Count];
                        var entryLane = _lanes.EdgeLanes[entry.Index];
                        if ((entryLane.AllowedAgents & RoadLaneAgents.Bus) == 0) continue;
                        if ((pass == 0) != MatchesEntryLanePreference(entryLane, busPref)) continue;
                        if (!TryFindPathToAccess(entry, school.Access, RoadLaneAgents.Bus, out float destDist, lanePreference: busPref)) continue;
                        var vid = TrySpawnStaggeredOnEntry(VehicleRole.Bus, entryLane, variant, destDist);
                        if (!vid.IsValid) continue;
                        TrackSchoolBus(vid, schoolId, variant);
                        return true;
                    }
                }
            }

            if (TrySpawnSchoolBusFromList(_homes, schoolId, school.Access, busPref, variant)) return true;
            if (TrySpawnSchoolBusFromList(_destinations, schoolId, school.Access, busPref, variant)) return true;
            return false;
        }

        private bool TrySpawnSchoolBusFromList(List<EntityId> origins, EntityId schoolId, in RoadAccessPoint destAccess,
            LanePreference busPref, byte variant)
        {
            if (origins.Count == 0) return false;
            int offset = (int)(NextUInt() % (uint)origins.Count);
            for (int i = 0; i < origins.Count; i++)
            {
                var originId = origins[(offset + i) % origins.Count];
                if (originId == schoolId || !_buildings.TryGet(originId, out var origin) ||
                    !TryFindAccessLane(origin.Access, RoadLaneAgents.Bus, out var startLane, out float startDist))
                    continue;
                if (!TryFindPathToAccess(startLane, destAccess, RoadLaneAgents.Bus, out float destDist, lanePreference: busPref)) continue;
                if (_route.Count == 1 && destDist <= startDist + 1f) continue;
                var vid = _fleet.Spawn(VehicleRole.Bus, _route, startDist, variant, destDist);
                if (!vid.IsValid) continue;
                TrackSchoolBus(vid, schoolId, variant);
                return true;
            }
            return false;
        }

        private void TrackSchoolBus(EntityId vid, EntityId schoolId, byte variant)
        {
            var tc = RentCar();
            tc.VehicleId = vid;
            tc.TargetId = schoolId;
            tc.Role = VehicleRole.Bus;
            tc.Phase = AmbientCarPhase.SchoolBusRoute;
            tc.Variant = variant;
            _cars.Add(tc);
        }

        private bool HasActiveSchoolBusFor(EntityId schoolId)
        {
            for (int i = 0; i < _cars.Count; i++)
            {
                var c = _cars[i];
                if ((c.Phase == AmbientCarPhase.SchoolBusRoute || c.Phase == AmbientCarPhase.ParkedAtSchool) &&
                    c.TargetId == schoolId)
                    return true;
            }
            return false;
        }

        private bool TrySpawnMigrantOrCommuter()
        {
            // 1. Prefer real migrating vehicles entering from outside highway gates to homes that have residents.
            if (_homes.Count > 0)
            {
                EntityId chosenHome = default;
                int startIdx = (int)(NextUInt() % (uint)_homes.Count);
                for (int step = 0; step < _homes.Count; step++)
                {
                    var candidate = _homes[(startIdx + step) % _homes.Count];
                    if (!_assignedHomes.Contains(candidate))
                    {
                        chosenHome = candidate;
                        break;
                    }
                }
                if (!chosenHome.IsValid)
                    chosenHome = _homes[startIdx];

                if (_buildings.TryGet(chosenHome, out var home) && home.Access.IsValid)
                {
                    if (TrySpawnFromHighwayGate(chosenHome, AccessForArrival(home), out bool gateReachable))
                        return true;
                    // Fallback only if no highway gate connects to the home: never fake-spawn commuters when gates are connected.
                    if (!gateReachable && TrySpawnLocalFallback(chosenHome, AccessForArrival(home)))
                        return true;
                    if (gateReachable)
                        return false;
                }
            }

            // 2. If the map has highway gates (e.g. brand-new map before homes fill), run realistic through-traffic.
            if (_entryLanes.Count > 0 && _exitLanes.Count > 0)
            {
                byte variant = (byte)(NextUInt() & 7);
                if (NextUInt() % 8u == 0u) variant = VehicleScaleCatalog.OutsideCoachVariant; // ~1 in 8 through vehicles is an intercity coach
                LanePreference lanePref = ResolveLanePreference(VehicleRole.OutsideTraffic, variant);
                int entryOffset = (int)(NextUInt() % (uint)_entryLanes.Count);
                int exitOffset = (int)(NextUInt() % (uint)_exitLanes.Count);
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < _entryLanes.Count; i++)
                    {
                        var entry = _entryLanes[(entryOffset + i) % _entryLanes.Count];
                        var entryLane = _lanes.EdgeLanes[entry.Index];
                        if ((entryLane.AllowedAgents & RoadLaneAgents.Car) == 0) continue;
                        bool preferred = MatchesEntryLanePreference(entryLane, lanePref);
                        if ((pass == 0) != preferred) continue;
                        for (int j = 0; j < _exitLanes.Count; j++)
                        {
                            var exit = _exitLanes[(exitOffset + j) % _exitLanes.Count];
                            if (entry == exit) continue;
                            if ((_lanes.EdgeLanes[exit.Index].AllowedAgents & RoadLaneAgents.Car) == 0) continue;
                            if (!_lanes.FindVehiclePath(entry, exit, RoadLaneAgents.Car, _route, lanePref)) continue;
                            var vid = TrySpawnStaggeredOnEntry(VehicleRole.OutsideTraffic, entryLane, variant);
                            if (!vid.IsValid) break;
                            var tc = RentCar();
                            tc.VehicleId = vid;
                            tc.Role = VehicleRole.OutsideTraffic;
                            tc.Phase = AmbientCarPhase.OutsideThrough;
                            tc.Variant = variant;
                            _cars.Add(tc);
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private bool TrySpawnFromHighwayGate(EntityId homeId, in RoadAccessPoint destAccess, out bool gateReachable)
        {
            gateReachable = false;
            if (_entryLanes.Count == 0) return false;
            byte variant = (byte)(NextUInt() & (VehicleScaleCatalog.ResidentVariantCount - 1));
            LanePreference lanePref = ResolveLanePreference(VehicleRole.Car, variant);
            int offset = (int)(NextUInt() % (uint)_entryLanes.Count);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < _entryLanes.Count; i++)
                {
                    var entry = _entryLanes[(offset + i) % _entryLanes.Count];
                    var entryLane = _lanes.EdgeLanes[entry.Index];
                    if ((entryLane.AllowedAgents & RoadLaneAgents.Car) == 0) continue;
                    bool preferred = MatchesEntryLanePreference(entryLane, lanePref);
                    if ((pass == 0) != preferred) continue;
                    if (!TryFindPathToAccess(entry, destAccess, RoadLaneAgents.Car, out float destDist, lanePreference: lanePref)) continue;
                    gateReachable = true;
                    var vid = TrySpawnStaggeredOnEntry(VehicleRole.Car, entryLane, variant, destDist);
                    if (!vid.IsValid) continue;
                    _assignedHomes.Add(homeId);
                    var tc = RentCar();
                    tc.VehicleId = vid;
                    tc.HomeId = homeId;
                    tc.TargetId = homeId;
                    tc.Role = VehicleRole.Car;
                    tc.Phase = AmbientCarPhase.MigratingIn;
                    tc.Variant = variant;
                    _cars.Add(tc);
                    return true;
                }
            }
            return false;
        }

        private bool TrySpawnLocalFallback(EntityId homeId, in RoadAccessPoint destAccess)
        {
            byte variant = (byte)(NextUInt() & (VehicleScaleCatalog.ResidentVariantCount - 1));
            LanePreference lanePref = ResolveLanePreference(VehicleRole.Car, variant);
            for (int i = 0; i < _destinations.Count; i++)
            {
                var originId = _destinations[(int)((NextUInt() + (uint)i) % (uint)_destinations.Count)];
                if (!_buildings.TryGet(originId, out var origin) ||
                    !TryFindAccessLane(origin.Access, RoadLaneAgents.Car, out var startLane, out float startDist))
                    continue;
                if (!TryFindPathToAccess(startLane, destAccess, RoadLaneAgents.Car, out float destDist, lanePreference: lanePref)) continue;
                if (_route.Count == 1 && destDist <= startDist + 1f) continue;
                var vid = _fleet.Spawn(VehicleRole.Car, _route, startDist, variant, destDist);
                if (!vid.IsValid) continue;
                _assignedHomes.Add(homeId);
                var tc = RentCar();
                tc.VehicleId = vid;
                tc.HomeId = homeId;
                tc.TargetId = homeId;
                tc.Role = VehicleRole.Car;
                tc.Phase = AmbientCarPhase.MigratingIn;
                tc.Variant = variant;
                _cars.Add(tc);
                return true;
            }
            return false;
        }

        private bool TrySpawnUrbanBicycle()
        {
            if (_bikeLaneCount <= 0 || _homes.Count == 0 || _destinations.Count == 0) return false;
            int homeStart = (int)(NextUInt() % (uint)_homes.Count);
            int destStart = (int)(NextUInt() % (uint)_destinations.Count);
            int maxHomeChecks = Math.Min(_homes.Count, 4);
            int maxDestChecks = Math.Min(_destinations.Count, 6);
            byte variant = (byte)(BicycleVariantFlag | (VehicleScaleCatalog.ResidentScooterVariantStart + (NextUInt() & 7u)));

            for (int h = 0; h < maxHomeChecks; h++)
            {
                var homeId = _homes[(homeStart + h) % _homes.Count];
                if (!_buildings.TryGet(homeId, out var home) || !home.Access.IsValid) continue;
                if (!TryFindAccessLane(home.Access, RoadLaneAgents.Bicycle, out var startLane, out float startDist)) continue;
                var homePos = new Vec2(home.Position.X, home.Position.Z);

                for (int d = 0; d < maxDestChecks; d++)
                {
                    var destId = _destinations[(destStart + d) % _destinations.Count];
                    if (!_buildings.TryGet(destId, out var dest) || !dest.Access.IsValid) continue;
                    float distSq = Vec2.DistanceSq(homePos, new Vec2(dest.Position.X, dest.Position.Z));
                    if (distSq > ShortBikeTripMaxDistanceMeters * ShortBikeTripMaxDistanceMeters) continue;

                    if (!TryFindPathToAccess(startLane, AccessForArrival(dest), RoadLaneAgents.Bicycle, out float destDist, startDist + 1f, LanePreference.OuterLane))
                        continue;
                    if (_route.Count == 1 && destDist <= startDist + 1f) continue;

                    var vid = _fleet.Spawn(VehicleRole.Car, _route, startDist, variant, destDist);
                    if (!vid.IsValid) continue;

                    _assignedHomes.Add(homeId);
                    var tc = RentCar();
                    tc.VehicleId = vid;
                    tc.HomeId = homeId;
                    tc.TargetId = destId;
                    tc.Role = VehicleRole.Car;
                    tc.Phase = AmbientCarPhase.CommutingOut;
                    tc.Variant = variant;
                    _cars.Add(tc);
                    _shortCarTripsAvoidedByBikeLanes++;
                    return true;
                }
            }
            return false;
        }

        private bool TryFindPathToAccess(LaneId startLane, in RoadAccessPoint access, RoadLaneAgents agents, out float destDist, float minSingleLaneDist = -1f, LanePreference lanePreference = LanePreference.Neutral)
        {
            destDist = 0f;
            if (!access.IsValid) return false;
            // Try same-side curb lane first, then same-side inner lane, then opposite side (curb first).
            // Keeping destination access on the outermost curb lane ensures inner-lane cars merge outward right before arrival.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int curbPass = 0; curbPass < 2; curbPass++)
                {
                    for (int i = 0; i < _lanes.EdgeLanes.Count; i++)
                    {
                        var lane = _lanes.EdgeLanes[i];
                        if (lane.EdgeId != access.EdgeId || (lane.AllowedAgents & agents) == 0) continue;
                        bool sameSide = Math.Sign(lane.LateralOffset) == access.Side;
                        if ((pass == 0) != sameSide) continue;
                        bool isCurbLane = !lane.RightAdjacentLane.IsValid;
                        if ((curbPass == 0) != isCurbLane) continue;
                        float s = lane.Geometry.DistanceAtReference(access.Distance);
                        if (!float.IsFinite(s)) continue;
                        float clamped = Math.Clamp(s, Math.Min(2f, lane.Length * 0.25f), Math.Max(0f, lane.Length - 2f));
                        bool loop = startLane == lane.Id && clamped <= minSingleLaneDist;
                        if (!_lanes.FindPath(startLane, lane.Id, agents, _route, loop, lanePreference)) continue;
                        destDist = clamped;
                        return true;
                    }
                }
            }
            return false;
        }

        private bool TryParkNearBuilding(TrackedCar car, EntityId buildingId, AmbientCarPhase parkedPhase,
            float curbRadiusSq, bool allowCurb, float dwellSeconds)
        {
            if (!_buildings.TryGet(buildingId, out var target)) return false;
            var targetPos = new Vec2(target.Position.X, target.Position.Z);

            if (TryReserveLot(car, target, parkedPhase, dwellSeconds)) return true;

            // Pick the nearest reachable facility within its own search radius.
            EntityId bestLot = default;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < _parkingLots.Count; i++)
            {
                var id = _parkingLots[i];
                if (id == buildingId || !_buildings.TryGet(id, out var candidate) || FindFreeBay(car, candidate) < 0) continue;
                float distance = Vec2.DistanceSq(targetPos, new Vec2(candidate.Position.X, candidate.Position.Z));
                float radiusSq = candidate.Model == BuildingModel.ParkingGarage ? CityBuildRules.ParkingGarageRadiusMeters * CityBuildRules.ParkingGarageRadiusMeters : ParkingLotSearchRadiusSq;
                if (distance <= radiusSq && distance < bestDistance)
                {
                    bestDistance = distance;
                    bestLot = id;
                }
            }
            if (_buildings.TryGet(bestLot, out var lot) && TryReserveLot(car, lot, parkedPhase, dwellSeconds)) return true;

            // Priority 2: Park in the home's own driveway if arriving at a residential building with a free driveway.
            if (target.Type == CellType.Residential && !_occupiedDriveways.Contains(buildingId) &&
                TryParkInHomeDriveway(car, buildingId, parkedPhase, reserveDriveway: true, dwellSeconds: dwellSeconds))
            {
                return true;
            }

            // Priority 3: Temporary roadside curb parking (allowed ONLY during initial move-in unloading
            // or at commercial/workplace destinations; disabled for returning residents at home).
            if (!allowCurb) return false;
            return TryParkAtCurbSlot(car, buildingId, parkedPhase, curbRadiusSq, dwellSeconds);
        }

        private bool TryParkAtCurbSlot(TrackedCar car, EntityId buildingId, AmbientCarPhase parkedPhase,
            float curbRadiusSq, float dwellSeconds)
        {
            if (!_buildings.TryGet(buildingId, out var target)) return false;
            var targetPos = new Vec2(target.Position.X, target.Position.Z);
            var accessPoint = target.Access.IsValid
                ? new Vec2(target.Access.RoadPoint.X, target.Access.RoadPoint.Z)
                : targetPos;
            int bestSlot = -1;
            float bestScore = float.PositiveInfinity;
            var slots = _fleet.ParkingSlots;
            for (int i = 0; i < slots.Count; i++)
            {
                if (!_fleet.IsParkingSlotFree(i)) continue;
                var slot = slots[i];
                var lane = _lanes.EdgeLanes[slot.Lane.Index];
                _lanes.SampleLane(slot.Lane, slot.Distance, out var p, out _);
                float dSq = Vec2.DistanceSq(accessPoint, new Vec2(p.X, p.Z));
                if (dSq > curbRadiusSq) continue;
                // Prefer curb slots on the building's own street segment.
                float score = lane.EdgeId == target.Access.EdgeId ? dSq * 0.5f : dSq + 16f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestSlot = i;
                }
            }

            if (bestSlot >= 0 && _fleet.ParkAtSlot(car.VehicleId, bestSlot))
            {
                ReleaseLotBay(car);
                ReleaseDriveway(car);
                car.ParkedCurbSlot = bestSlot;
                car.Phase = parkedPhase;
                car.DwellTimer = dwellSeconds;
                return true;
            }

            return false;
        }

        private void TryDepartConstruction(TrackedCar car, int index)
        {
            RoadLaneAgents agents = LaneAgentsFor(car.Role);
            LaneId startLane;
            float startDist;
            if (car.ParkedCurbSlot >= 0 && car.ParkedCurbSlot < _fleet.ParkingSlots.Count)
            {
                var curb = _fleet.ParkingSlots[car.ParkedCurbSlot];
                startLane = curb.Lane;
                startDist = curb.Distance;
            }
            else if (_buildings.TryGet(car.TargetId, out var site) &&
                TryFindAccessLane(site.Access, agents, out startLane, out startDist))
            {
            }
            else
            {
                _fleet.Despawn(car.VehicleId);
                ReleaseCarTracking(car);
                _cars.RemoveAt(index);
                ReturnCar(car);
                return;
            }

            if (TryRouteCarToExitGate(car, startLane, startDist))
                return;

            if (!startLane.IsConnector)
            {
                var curEdgeId = _lanes.EdgeLanes[startLane.Index].EdgeId;
                for (int i = 0; i < _lanes.EdgeLanes.Count; i++)
                {
                    var alt = _lanes.EdgeLanes[i];
                    if (alt.EdgeId != curEdgeId || alt.Id == startLane || (alt.AllowedAgents & agents) == 0) continue;
                    float altDist = Math.Clamp(alt.Length - startDist, Math.Min(2f, alt.Length * 0.25f), Math.Max(0f, alt.Length - 2f));
                    if (TryRouteCarToExitGate(car, alt.Id, altDist))
                        return;
                }
            }

            // If no highway exit gate is reachable (e.g., isolated local road), clear the temporary vehicle.
            _fleet.Despawn(car.VehicleId);
            ReleaseCarTracking(car);
            _cars.RemoveAt(index);
            ReturnCar(car);
        }

        private void TryDepart(TrackedCar car, int index)
        {
            EntityId nextBuildingId;
            AmbientCarPhase nextPhase;
            if (car.Phase == AmbientCarPhase.ParkedAtHome)
            {
                if (_destinations.Count == 0)
                {
                    // Never stay parked indefinitely on the home curb when no workplaces exist yet.
                    if (car.ParkedCurbSlot >= 0)
                    {
                        float dwell = StandardDwellMin + (NextUInt() % StandardDwellRange);
                        if (TryParkNearBuilding(car, car.HomeId, AmbientCarPhase.ParkedAtHome, CurbSearchRadiusSq, allowCurb: false, dwell))
                            return;
                        if (TryParkInHomeDriveway(car, car.HomeId, AmbientCarPhase.ParkedAtHome, reserveDriveway: false, dwellSeconds: dwell))
                            return;
                    }
                    car.DwellTimer = 10f;
                    return;
                }
                if (TimeOfDayHours >= 0f && float.IsFinite(TimeOfDayHours))
                {
                    DayPeriod period = DayRhythmV2.PeriodAt(TimeOfDayHours);
                    if (period == DayPeriod.QuietNight && (NextUInt() % 10u) < 7u)
                    {
                        car.DwellTimer = 15f + (NextUInt() % 15u);
                        return;
                    }
                    nextBuildingId = PickCommuteDestination(period);
                }
                else
                {
                    nextBuildingId = _destinations[(int)(NextUInt() % (uint)_destinations.Count)];
                }
                nextPhase = AmbientCarPhase.CommutingOut;
            }
            else
            {
                nextBuildingId = car.HomeId;
                nextPhase = AmbientCarPhase.ReturningHome;
            }

            if (!_buildings.TryGet(nextBuildingId, out var destBuilding) || !destBuilding.Access.IsValid)
            {
                car.DwellTimer = 10f;
                return;
            }

            bool isBicycle = IsBicycleVariant(car.Variant);
            if (!isBicycle && _bikeLaneCount > 0 && car.Phase == AmbientCarPhase.ParkedAtHome &&
                _buildings.TryGet(car.HomeId, out var originHome) && originHome.Access.IsValid)
            {
                float tripDist = Vec2.Distance(
                    new Vec2(originHome.Position.X, originHome.Position.Z),
                    new Vec2(destBuilding.Position.X, destBuilding.Position.Z));
                if (tripDist <= ShortBikeTripMaxDistanceMeters && (NextUInt() % 5u) < 2u &&
                    ShouldSpawnBicycle(originHome.Access, destBuilding.Access, tripDist))
                {
                    _shortCarTripsAvoidedByBikeLanes++;
                    car.DwellTimer = StandardDwellMin + (NextUInt() % StandardDwellRange);
                    return;
                }
            }

            if (car.ParkedLotId.IsValid)
            {
                if (TryBeginLotDeparture(car, nextBuildingId, nextPhase)) return;
                car.DwellTimer = 1f;
                return;
            }

            RoadLaneAgents primaryAgents = isBicycle && _bikeLaneCount > 0 ? RoadLaneAgents.Bicycle : RoadLaneAgents.Car;
            LaneId startLane;
            float startDist;
            if (car.ParkedCurbSlot >= 0 && car.ParkedCurbSlot < _fleet.ParkingSlots.Count)
            {
                var curb = _fleet.ParkingSlots[car.ParkedCurbSlot];
                startLane = curb.Lane;
                startDist = curb.Distance;
            }
            else if (car.ParkedDrivewayBuildingId.IsValid && _buildings.TryGet(car.ParkedDrivewayBuildingId, out var driveB) &&
                (TryFindAccessLane(driveB.Access, primaryAgents, out startLane, out startDist) ||
                 (primaryAgents != RoadLaneAgents.Car && TryFindAccessLane(driveB.Access, RoadLaneAgents.Car, out startLane, out startDist))))
            {
            }
            else if (_buildings.TryGet(car.HomeId, out var homeB) &&
                (TryFindAccessLane(homeB.Access, primaryAgents, out startLane, out startDist) ||
                 (primaryAgents != RoadLaneAgents.Car && TryFindAccessLane(homeB.Access, RoadLaneAgents.Car, out startLane, out startDist))))
            {
            }
            else
            {
                car.DwellTimer = 15f;
                return;
            }

            LanePreference lanePref = ResolveLanePreference(car.Role, car.Variant);
            bool foundPath = TryFindPathToAccess(startLane, AccessForArrival(destBuilding), primaryAgents, out float destDist, startDist + 1f, lanePref);
            if (!foundPath && primaryAgents != RoadLaneAgents.Car)
                foundPath = TryFindPathToAccess(startLane, AccessForArrival(destBuilding), RoadLaneAgents.Car, out destDist, startDist + 1f, lanePref);
            if (!foundPath && !startLane.IsConnector)
            {
                // Allow pulling out across a two-way street into the opposite direction lane when leaving a curb/driveway/lot.
                var curEdgeId = _lanes.EdgeLanes[startLane.Index].EdgeId;
                for (int i = 0; i < _lanes.EdgeLanes.Count; i++)
                {
                    var alt = _lanes.EdgeLanes[i];
                    if (alt.EdgeId != curEdgeId || alt.Id == startLane || (alt.AllowedAgents & RoadLaneAgents.Car) == 0) continue;
                    float altDist = Math.Clamp(alt.Length - startDist, Math.Min(2f, alt.Length * 0.25f), Math.Max(0f, alt.Length - 2f));
                    if (TryFindPathToAccess(alt.Id, AccessForArrival(destBuilding), RoadLaneAgents.Car, out destDist, altDist + 1f, lanePref))
                    {
                        startLane = alt.Id;
                        startDist = altDist;
                        foundPath = true;
                        break;
                    }
                }
            }
            if (!foundPath)
            {
                car.DwellTimer = 12f;
                return;
            }
            if (_route.Count == 1 && destDist <= startDist + 1f)
            {
                car.DwellTimer = 12f;
                return;
            }

            if (!_fleet.UnparkAndRoute(car.VehicleId, _route, startDist, destDist))
            {
                // Passing traffic nearby — wait briefly before pulling out.
                car.DwellTimer = 0.75f;
                return;
            }

            ReleaseLotBay(car);
            ReleaseDriveway(car);
            car.ParkedCurbSlot = -1;
            car.TargetId = nextBuildingId;
            car.Phase = nextPhase;
        }

        private bool TryParkInHomeDriveway(TrackedCar car, EntityId buildingId, AmbientCarPhase parkedPhase,
            bool reserveDriveway = false, float dwellSeconds = 0f)
        {
            if (!_buildings.TryGet(buildingId, out var b)) return false;
            var pos = b.Access.IsValid
                ? new Vec3((b.Position.X + b.Access.RoadPoint.X) * 0.5f, b.Position.Y, (b.Position.Z + b.Access.RoadPoint.Z) * 0.5f)
                : b.Position;
            var fwd = b.Access.IsValid && b.Access.OutwardNormal.LengthSq > 1e-6f
                ? new Vec3(-b.Access.OutwardNormal.Z, 0f, b.Access.OutwardNormal.X)
                : new Vec3(MathF.Cos(b.YawRadians), 0f, MathF.Sin(b.YawRadians));
            if (!_fleet.ParkAtPose(car.VehicleId, pos, fwd)) return false;
            ReleaseLotBay(car);
            ReleaseDriveway(car);
            if (reserveDriveway)
            {
                _occupiedDriveways.Add(buildingId);
                car.ParkedDrivewayBuildingId = buildingId;
            }
            car.ParkedCurbSlot = -1;
            car.Phase = parkedPhase;
            car.DwellTimer = dwellSeconds > 0f ? dwellSeconds : StandardDwellMin + (NextUInt() % StandardDwellRange);
            return true;
        }

        private bool TryRouteCarToBuilding(TrackedCar car, LaneId fromLane, float fromDist, EntityId destBuildingId, AmbientCarPhase nextPhase)
        {
            if (!_buildings.TryGet(destBuildingId, out var dest) || !dest.Access.IsValid) return false;
            RoadLaneAgents agents = LaneAgentsFor(car.Role);
            LanePreference lanePref = ResolveLanePreference(car.Role, car.Variant);
            if (!TryFindPathToAccess(fromLane, AccessForArrival(dest), agents, out float destDist, fromDist + 1f, lanePref)) return false;
            if (_route.Count == 1 && destDist <= fromDist + 1f) return false;
            if (!_fleet.UnparkAndRoute(car.VehicleId, _route, fromDist, destDist)) return false;
            ReleaseLotBay(car);
            ReleaseDriveway(car);
            car.ParkedCurbSlot = -1;
            car.TargetId = destBuildingId;
            car.Phase = nextPhase;
            return true;
        }

        private bool TryRouteCarToExitGate(TrackedCar car, LaneId fromLane, float fromDist)
        {
            if (_exitLanes.Count == 0) return false;
            RoadLaneAgents agents = LaneAgentsFor(car.Role);
            LanePreference lanePref = ResolveLanePreference(car.Role, car.Variant);
            int offset = (int)(NextUInt() % (uint)_exitLanes.Count);
            for (int i = 0; i < _exitLanes.Count; i++)
            {
                var exit = _exitLanes[(offset + i) % _exitLanes.Count];
                if ((_lanes.EdgeLanes[exit.Index].AllowedAgents & agents) == 0) continue;
                if (!_lanes.FindVehiclePath(fromLane, exit, agents, _route, lanePref)) continue;
                if (_route.Count == 1 && _lanes.EdgeLanes[exit.Index].Length <= fromDist + 2f) continue;
                if (!_fleet.UnparkAndRoute(car.VehicleId, _route, fromDist)) continue;
                ReleaseLotBay(car);
                ReleaseDriveway(car);
                car.ParkedCurbSlot = -1;
                car.Phase = AmbientCarPhase.LeavingCity;
                return true;
            }
            return false;
        }

        private bool TryFindAccessLane(in RoadAccessPoint access, RoadLaneAgents agents, out LaneId laneId, out float distance)
        {
            laneId = default;
            distance = 0f;
            if (!access.IsValid) return false;
            float bestDiff = float.PositiveInfinity;
            for (int i = 0; i < _lanes.EdgeLanes.Count; i++)
            {
                var lane = _lanes.EdgeLanes[i];
                if (lane.EdgeId != access.EdgeId || (lane.AllowedAgents & agents) == 0) continue;
                float s = lane.Geometry.DistanceAtReference(access.Distance);
                s = Math.Clamp(s, Math.Min(2f, lane.Length * 0.25f), Math.Max(0f, lane.Length - 2f));
                float sideBonus = Math.Sign(lane.LateralOffset) == access.Side ? 0f : 10f;
                if (sideBonus < bestDiff)
                {
                    bestDiff = sideBonus;
                    laneId = lane.Id;
                    distance = s;
                }
            }
            return laneId.IsValid;
        }

        private RoadAccessPoint AccessForArrival(in BuildingEntity building)
        {
            var access = building.Access;
            if (ParkingGeometryV2.TryGet(building, 0, out var plan) &&
                _buildings.Roads.TryGetEdge(access.EdgeId, out var edge))
                access.Distance = edge.Curve.ClosestPoint(new Vec2(plan.GateIn.X, plan.GateIn.Z), out _, out _);
            return access;
        }

        private bool HasAnnexFrontage(in BuildingEntity annex)
        {
            if (annex.ExtensionKind != BuildingExtensionKind.ParkingTowerAnnex ||
                !annex.Access.IsValid || !_buildings.TryGet(annex.ParentBuildingId, out var parent) ||
                !_buildings.Roads.TryGetEdge(annex.Access.EdgeId, out var road) ||
                !ParkingGeometryV2.TryGet(annex, 0, out var plan))
                return false;
            return ClearGate(plan.GateIn) && ClearGate(plan.GateOut);

            bool ClearGate(Vec3 position)
            {
                var gate = new Vec2(position.X, position.Z);
                float distance = road.Curve.ClosestPoint(gate, out _, out float squared);
                float reach = RoadProfile.Get(road).HalfWidth + 8f;
                if (squared > reach * reach) return false;
                road.Curve.SampleAtDistance(distance, out var point, out _);
                return !Geometry2D.OverlapsSegment(parent.Footprint, gate, new Vec2(point.X, point.Z));
            }
        }

        private static bool IsParkingFacility(BuildingModel model) =>
            model == BuildingModel.ParkingLot || model == BuildingModel.ParkingGarage;

        private int FindFreeBay(TrackedCar car, in BuildingEntity lot)
        {
            if (_lotsManeuvering.Contains(lot.Id)) return -1;
            int capacity = ParkingGeometryV2.Capacity(lot);
            int carCapacity = ParkingGeometryV2.CarCapacity(lot);
            int first = 0, end = capacity;
            if (carCapacity < capacity)
            {
                bool motorcycle = VehicleScaleCatalog.IsResidentScooterVariant(car.Variant);
                first = motorcycle ? carCapacity : 0;
                end = motorcycle ? capacity : carCapacity;
            }
            _lotOccupancyMask.TryGetValue(lot.Id, out ulong mask);
            if (lot.Model == BuildingModel.ParkingGarage)
            {
                int roofStart = capacity - ParkingGeometryV2.GarageBaysPerLevel;
                for (int bay = roofStart; bay < capacity; bay++)
                    if ((mask & (1UL << bay)) == 0) return bay;
                end = roofStart;
            }
            for (int bay = first; bay < end; bay++)
                if ((mask & (1UL << bay)) == 0) return bay;
            return -1;
        }

        private bool TryReserveLot(TrackedCar car, in BuildingEntity lot, AmbientCarPhase parkedPhase, float dwell)
        {
            int bay = FindFreeBay(car, lot);
            if (bay < 0 || !ParkingGeometryV2.TryGet(lot, bay, out var layout) ||
                !TryFindGateLane(lot.Access, layout.GateIn, out var lane, out float distance) ||
                !_fleet.TryGetVehicle(car.VehicleId, out var agent) || !agent.CurrentLane.IsValid) return false;

            bool aligned = agent.CurrentLane == lane && Math.Abs(agent.Distance - distance) <= .2f && !agent.Parked;
            if (aligned)
            {
                if (!_fleet.SampleVehiclePose(car.VehicleId, out var start, out var forward, out _) ||
                    !_fleet.ParkAtPose(car.VehicleId, start, forward)) return false;
                car.RoadPose = start;
                car.RoadForward = forward;
            }
            else
            {
                bool loop = agent.CurrentLane == lane && agent.Distance >= distance;
                LanePreference lanePref = ResolveLanePreference(car.Role, car.Variant);
                bool routed = _lanes.FindPath(agent.CurrentLane, lane, RoadLaneAgents.Car, _route, loop, lanePref) &&
                    _fleet.UnparkAndRoute(car.VehicleId, _route, agent.Distance, distance);
                if (!routed && !agent.CurrentLane.IsConnector && !lane.IsConnector)
                {
                    // Allow turning across an undivided two-way street into a nearby parking lot on the same segment
                    // when no downstream turnaround exists (e.g. dead-end residential street).
                    var curLane = _lanes.EdgeLanes[agent.CurrentLane.Index];
                    var targetLane = _lanes.EdgeLanes[lane.Index];
                    if (curLane.EdgeId == targetLane.EdgeId && curLane.Forward != targetLane.Forward &&
                        _buildings.Roads.TryGetEdge(curLane.EdgeId, out var roadEdge) &&
                        (roadEdge.OpenMedian || (roadEdge.Kind != RoadKind.Highway && roadEdge.Kind != RoadKind.Avenue)))
                    {
                        float altDist = Math.Clamp(targetLane.Length - agent.Distance, Math.Min(2f, targetLane.Length * 0.25f), Math.Max(0f, targetLane.Length - 2f));
                        if (altDist < distance - 0.2f)
                        {
                            _route.Clear();
                            _route.Add(lane);
                            routed = _fleet.UnparkAndRoute(car.VehicleId, _route, altDist, distance);
                        }
                    }
                }
                if (!routed) return false;
            }

            ReleaseLotBay(car);
            ReleaseDriveway(car);
            _lotOccupancyMask.TryGetValue(lot.Id, out var mask);
            _lotOccupancyMask[lot.Id] = mask | (1UL << bay);
            _lotsManeuvering.Add(lot.Id);
            car.ParkedLotId = lot.Id;
            car.ParkedLotBay = bay;
            car.ParkedCurbSlot = -1;
            car.Parking = layout;
            car.LotProgress = 0f;
            car.LotSegment = 0;
            car.NextPhase = parkedPhase;
            car.DwellTimer = dwell;
            car.ApproachingLot = !aligned;
            car.LotMoving = aligned;
            if (aligned) car.Phase = parkedPhase;
            return true;
        }

        private bool TryFindGateLane(in RoadAccessPoint access, Vec3 gate, out LaneId id, out float distance)
        {
            id = default;
            distance = 0;
            if (!access.IsValid || !_buildings.Roads.TryGetEdge(access.EdgeId, out var edge)) return false;
            float reference = edge.Curve.ClosestPoint(new Vec2(gate.X, gate.Z), out _, out _);
            float best = float.NegativeInfinity;
            for (int i = 0; i < _lanes.EdgeLanes.Count; i++)
            {
                var lane = _lanes.EdgeLanes[i];
                if (lane.EdgeId != access.EdgeId || (lane.AllowedAgents & RoadLaneAgents.Car) == 0) continue;
                // Only use curb-side lanes to avoid crossing live opposing traffic.
                if (Math.Sign(lane.LateralOffset) != access.Side) continue;
                float at = lane.Geometry.DistanceAtReference(reference);
                if (!(at >= .2f && at <= lane.Length - .2f)) continue;
                float offset = Math.Abs(lane.LateralOffset);
                if (id.IsValid && offset <= best) continue;
                best = offset;
                id = lane.Id;
                distance = at;
            }
            return id.IsValid;
        }

        private bool TryBeginLotDeparture(TrackedCar car, EntityId destination, AmbientCarPhase nextPhase)
        {
            if (!_buildings.TryGet(car.ParkedLotId, out var lot) ||
                !_buildings.TryGet(destination, out var target) ||
                _lotsManeuvering.Contains(lot.Id) ||
                !TryFindGateLane(lot.Access, car.Parking.GateOut, out var lane, out float distance) ||
                !TryFindPathToAccess(lane, AccessForArrival(target), RoadLaneAgents.Car, out _, distance + .1f, ResolveLanePreference(car.Role, car.Variant))) return false;
            _lanes.SampleLane(lane, distance, out car.RoadPose, out car.RoadForward);
            _lotsManeuvering.Add(lot.Id);
            if (car.Parking.Sheltered)
            {
                // The enclosed ramp is the handoff between the ground and visible rooftop.
                _fleet.SetParkingVisibility(car.VehicleId, false);
                _fleet.MoveParkedPose(car.VehicleId, car.Parking.Bay, car.Parking.BayForward, 0);
                _fleet.SetParkingVisibility(car.VehicleId, true);
            }
            car.ExitingLot = true;
            car.LotMoving = true;
            car.LotSegment = 0;
            car.LotProgress = 0;
            car.NextBuilding = destination;
            car.NextPhase = nextPhase;
            return true;
        }

        private void CompleteLotDeparture(TrackedCar car)
        {
            if (!_buildings.TryGet(car.ParkedLotId, out var lot)) return;
            // A road edit can invalidate the original lane while the car is inside the facility.
            // Wait at the gate until the lane and destination are reachable again.
            if (!TryFindGateLane(lot.Access, car.Parking.GateOut, out var lane, out float distance)) return;
            if (!_buildings.TryGet(car.NextBuilding, out var target))
            {
                TryRouteCarToExitGate(car, lane, distance);
                return;
            }
            if (!TryFindPathToAccess(lane, AccessForArrival(target), RoadLaneAgents.Car, out float end, distance + .1f, ResolveLanePreference(car.Role, car.Variant)) ||
                !_fleet.UnparkAndRoute(car.VehicleId, _route, distance, end)) return;
            car.TargetId = car.NextBuilding;
            car.Phase = car.NextPhase;
            ReleaseLotBay(car);
        }

        private void AdvanceLotManeuver(TrackedCar car, float dt)
        {
            var parking = car.Parking;
            Span<Vec3> points = stackalloc Vec3[5];
            if (car.ExitingLot)
            {
                points[0] = parking.Bay;
                points[1] = parking.AisleBay;
                points[2] = parking.AisleOut;
                points[3] = parking.GateOut;
                points[4] = car.RoadPose;
            }
            else
            {
                points[0] = car.RoadPose;
                points[1] = parking.GateIn;
                points[2] = parking.AisleIn;
                points[3] = parking.AisleBay;
                points[4] = parking.Bay;
            }

            float remaining = dt * 3f;
            while (car.LotSegment < points.Length - 1)
            {
                int index = car.LotSegment;
                if (car.ExitingLot && index == points.Length - 2 &&
                    (!TryGetMergeLane(car, out var lane, out float distance) ||
                    !_fleet.CanMergeFromParking(car.VehicleId, lane, distance))) return;
                Vec3 start = points[index];
                Vec3 delta = points[index + 1] - start;
                float length = delta.Length;
                if (length < .001f)
                {
                    car.LotSegment++;
                    continue;
                }
                float step = Math.Min(remaining, length - car.LotProgress);
                car.LotProgress += step;
                float t = car.LotProgress / length;
                Vec3 forward = LotDirection(points, index, car.ExitingLot, parking.BayForward);
                Vec3 from = index > 0 ? JoinHeading(LotDirection(points, index - 1, car.ExitingLot, parking.BayForward), forward) :
                    car.ExitingLot ? parking.BayForward : car.RoadForward;
                Vec3 to = index < points.Length - 2 ? JoinHeading(forward, LotDirection(points, index + 1, car.ExitingLot, parking.BayForward)) :
                    car.ExitingLot ? car.RoadForward : parking.BayForward;
                float endBlend = Math.Min(.42f, .75f / length);
                if (!car.ExitingLot || index != 0)
                {
                    if (t < endBlend) forward = JoinHeading(from, forward, t / endBlend);
                    if (t > 1 - endBlend) forward = JoinHeading(forward, to, (t - 1 + endBlend) / endBlend);
                }
                Vec3 pos = start + delta * t;
                _fleet.MoveParkedPose(car.VehicleId, pos, forward, step);
                remaining -= step;
                if (car.LotProgress < length) return;
                car.LotProgress = 0;
                car.LotSegment++;
                if (remaining <= 0) return;
            }
            car.LotMoving = false;
            if (car.ExitingLot) return;
            _fleet.MoveParkedPose(car.VehicleId, parking.Bay, parking.BayForward, 0);
            if (parking.Sheltered)
            {
                _fleet.SetParkingVisibility(car.VehicleId, false);
                int roofStart = ParkingGeometryV2.GarageCapacity - ParkingGeometryV2.GarageBaysPerLevel;
                if (car.ParkedLotBay >= roofStart && _buildings.TryGet(car.ParkedLotId, out var garage) &&
                    garage.Model == BuildingModel.ParkingGarage)
                {
                    int roofBay = car.ParkedLotBay - roofStart;
                    Vec3 forward = roofBay < ParkingGeometryV2.GarageBaysPerLevel / 2
                        ? parking.BayForward : parking.BayForward * -1f;
                    _fleet.MoveParkedPose(car.VehicleId, ParkingGeometryV2.RoofBayWorld(garage, roofBay), forward, 0);
                    _fleet.SetParkingVisibility(car.VehicleId, true);
                }
            }
            _lotsManeuvering.Remove(car.ParkedLotId);
        }

        private static Vec3 LotDirection(ReadOnlySpan<Vec3> points, int index, bool exiting, Vec3 bayForward)
        {
            if (exiting && index == 0) return bayForward;
            var direction = points[index + 1] - points[index];
            return direction.LengthSq > 1e-6f ? direction.Normalized : bayForward;
        }

        private static Vec3 JoinHeading(Vec3 from, Vec3 to, float weight = .5f)
        {
            Vec3 blend = from + (to - from) * weight;
            return blend.LengthSq > 1e-6f ? blend.Normalized : to;
        }

        private bool TryGetMergeLane(TrackedCar car, out LaneId lane, out float distance)
        {
            lane = default;
            distance = 0;
            return _buildings.TryGet(car.ParkedLotId, out var lot) &&
                TryFindGateLane(lot.Access, car.Parking.GateOut, out lane, out distance);
        }

        private void ReleaseLotBay(TrackedCar car)
        {
            if (car.ParkedLotId.IsValid && car.ParkedLotBay >= 0 &&
                _lotOccupancyMask.TryGetValue(car.ParkedLotId, out ulong mask))
            {
                ulong updated = mask & ~(1UL << car.ParkedLotBay);
                if (updated == 0) _lotOccupancyMask.Remove(car.ParkedLotId);
                else _lotOccupancyMask[car.ParkedLotId] = updated;
                if (car.ApproachingLot || car.ExitingLot || car.LotMoving)
                    _lotsManeuvering.Remove(car.ParkedLotId);
            }
            car.ParkedLotId = default;
            car.ParkedLotBay = -1;
            car.ApproachingLot = car.ExitingLot = car.LotMoving = false;
        }

        private void ReleaseDriveway(TrackedCar car)
        {
            if (car.ParkedDrivewayBuildingId.IsValid)
            {
                _occupiedDriveways.Remove(car.ParkedDrivewayBuildingId);
                car.ParkedDrivewayBuildingId = default;
            }
        }

        private void ReleaseCarTracking(TrackedCar car)
        {
            ReleaseLotBay(car);
            ReleaseDriveway(car);
            car.ParkedCurbSlot = -1;
            if (car.HomeId.IsValid) _assignedHomes.Remove(car.HomeId);
        }

        private EntityId PickCommuteDestination(DayPeriod period)
        {
            int count = _destinations.Count;
            int start = (int)(NextUInt() % (uint)count);
            if (period == DayPeriod.MorningRush && (NextUInt() % 10u) < 8u)
            {
                for (int i = 0; i < count; i++)
                {
                    var id = _destinations[(start + i) % count];
                    if (_buildings.TryGet(id, out var b) &&
                        (b.Type == CellType.Industrial || b.Type == CellType.School ||
                         b.Type == CellType.Commercial || b.Type == CellType.CivicService) &&
                        !ParkCatalog.IsPark(b.Model))
                    {
                        return id;
                    }
                }
            }
            else if (period == DayPeriod.Evening && (NextUInt() % 10u) < 7u)
            {
                for (int i = 0; i < count; i++)
                {
                    var id = _destinations[(start + i) % count];
                    if (_buildings.TryGet(id, out var b) &&
                        (b.Type == CellType.Commercial || ParkCatalog.IsPark(b.Model)))
                    {
                        return id;
                    }
                }
            }
            return _destinations[start];
        }

        private uint NextUInt()
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return _rng;
        }
    }
}
