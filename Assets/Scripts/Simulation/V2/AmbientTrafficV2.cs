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
        ParkedAtConstruction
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
        public const int DefaultMaxVehicles = 2400;
        private const int ParkingLotCapacity = 12;
        private const int MaxPendingConstructionSites = 32;

        // Temporary curb unloading durations (seconds):
        // - Newly built construction delivery truck: 10–17s
        // - New resident move-in unloading before commuting out: 15–25s
        private const float ConstructionDwellMin = 10f;
        private const uint ConstructionDwellRange = 8u;
        private const float MoveInDwellMin = 15f;
        private const uint MoveInDwellRange = 11u;
        private const float StandardDwellMin = 10f;
        private const uint StandardDwellRange = 12u;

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
            public float LotAnimT, LotAnimDuration, LotAnimTravelled;
            public Vec3 LotP0, LotP1, LotP2, LotP3, LotFinalForward;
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
        private readonly List<EntityId> _parkingLots = new List<EntityId>();
        private readonly List<EntityId> _pendingConstructionSites = new List<EntityId>();
        private readonly List<LaneId> _entryLanes = new List<LaneId>();
        private readonly List<LaneId> _exitLanes = new List<LaneId>();
        private readonly List<LaneId> _route = new List<LaneId>();
        private readonly HashSet<EntityId> _knownBuildings = new HashSet<EntityId>();
        private readonly HashSet<EntityId> _assignedHomes = new HashSet<EntityId>();
        private readonly Dictionary<EntityId, int> _lotOccupancyMask = new Dictionary<EntityId, int>();
        private readonly HashSet<EntityId> _occupiedDriveways = new HashSet<EntityId>();
        private bool _initializedBuildings;
        private int _lanesVersion = -1;
        private int _buildingsVersion = -1;
        private float _spawnTimer;
        private uint _rng = 0x5EED1234u;

        public int ActiveVehicleCount => _cars.Count;
        public int MaxVehicles => _maxVehicles;
        public int DesiredVehicleCount => ComputeDesiredVehicles();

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
                        phase == AmbientCarPhase.ParkedAtConstruction)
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
                    car.Phase == AmbientCarPhase.ParkedAtConstruction)
                {
                    if (car.LotAnimDuration > 0f && car.LotAnimT < car.LotAnimDuration)
                    {
                        car.LotAnimT = Math.Min(car.LotAnimDuration, car.LotAnimT + dt);
                        float u = car.LotAnimT / car.LotAnimDuration;
                        SampleLotManeuver(car, u, out var p, out var f, out float stepDist);
                        car.LotAnimTravelled += stepDist;
                        _fleet.MoveParkedPose(car.VehicleId, p, f, car.LotAnimTravelled);
                        continue;
                    }
                    car.DwellTimer -= dt;
                    if (car.DwellTimer <= 0f)
                    {
                        if (car.Phase == AmbientCarPhase.ParkedAtConstruction)
                            TryDepartConstruction(car, i);
                        else
                            TryDepart(car, i);
                    }
                    continue;
                }

                if (agent.Active) continue;

                // Arrived at end of route.
                if (car.Phase == AmbientCarPhase.OutsideThrough || car.Phase == AmbientCarPhase.LeavingCity)
                {
                    _fleet.Despawn(car.VehicleId);
                    ReleaseCarTracking(car);
                    _cars.RemoveAt(i);
                    ReturnCar(car);
                    continue;
                }

                if (car.Phase == AmbientCarPhase.ConstructionDelivery)
                {
                    float constructionDwell = ConstructionDwellMin + (NextUInt() % ConstructionDwellRange);
                    if (TryParkAtCurbSlot(car, car.TargetId, AmbientCarPhase.ParkedAtConstruction, CurbSearchRadiusSq, constructionDwell))
                        continue;
                    if (TryParkAtCurbSlot(car, car.TargetId, AmbientCarPhase.ParkedAtConstruction, ExtendedCurbSearchRadiusSq, constructionDwell))
                        continue;
                    if (TryParkInHomeDriveway(car, car.TargetId, AmbientCarPhase.ParkedAtConstruction, reserveDriveway: false, dwellSeconds: constructionDwell))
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
                int batch = Math.Clamp(deficit / 12, 1, 6);
                for (int s = 0; s < batch && _cars.Count < desired; s++)
                {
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

            int byHomes = _homes.Count > 0 ? Math.Max(_homes.Count * 2, residents / 3) : 0;
            int byWorkplaces = commercialJobs / 6 + industrialJobs / 8;
            int throughTraffic = _entryLanes.Count > 0 && _exitLanes.Count > 0 ? Math.Max(6, _entryLanes.Count * 4) : 0;
            return Math.Min(_maxVehicles, Math.Max(byHomes + byWorkplaces, throughTraffic));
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
            car.LotAnimT = 0f;
            car.LotAnimDuration = 0f;
            car.LotAnimTravelled = 0f;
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
                var roads = _buildings.Roads;
                for (int i = 0; i < _lanes.EdgeLanes.Count; i++)
                {
                    var lane = _lanes.EdgeLanes[i];
                    if ((lane.AllowedAgents & (RoadLaneAgents.Car | RoadLaneAgents.Freight)) == 0) continue;
                    if (roads.TryGetNode(lane.FromNode, out var from) && from.IsMapGate)
                        _entryLanes.Add(lane.Id);
                    if (roads.TryGetNode(lane.ToNode, out var to) && to.IsMapGate)
                        _exitLanes.Add(lane.Id);
                }
            }

            if (_buildingsVersion != _buildings.Version)
            {
                _buildingsVersion = _buildings.Version;
                _homes.Clear();
                _destinations.Clear();
                _parkingLots.Clear();
                _buildings.CopyIds(_buildingIds);
                for (int i = 0; i < _buildingIds.Count; i++)
                {
                    var id = _buildingIds[i];
                    if (!_buildings.TryGet(id, out var b)) continue;
                    bool isNewBuilding = _knownBuildings.Add(id);
                    if (_initializedBuildings && isNewBuilding && b.Access.IsValid &&
                        b.Model != BuildingModel.ParkingLot &&
                        _pendingConstructionSites.Count < MaxPendingConstructionSites)
                    {
                        _pendingConstructionSites.Add(id);
                    }
                    if (b.Model == BuildingModel.ParkingLot)
                    {
                        _parkingLots.Add(id);
                        continue;
                    }
                    if (!b.Access.IsValid) continue;
                    if (b.Type == CellType.Residential && b.ResidentCount > 0)
                        _homes.Add(id);
                    else if (b.Type == CellType.Commercial || b.Type == CellType.Industrial ||
                        b.Type == CellType.School || b.Type == CellType.CivicService || ParkCatalog.IsPark(b.Model))
                        _destinations.Add(id);
                }
                _initializedBuildings = true;
            }
        }

        private bool TrySpawnConstructionTruck(EntityId siteId)
        {
            if (!_buildings.TryGet(siteId, out var site) || !site.Access.IsValid) return false;

            if (_entryLanes.Count > 0)
            {
                int offset = (int)(NextUInt() % (uint)_entryLanes.Count);
                for (int i = 0; i < _entryLanes.Count; i++)
                {
                    var entry = _entryLanes[(offset + i) % _entryLanes.Count];
                    if ((_lanes.EdgeLanes[entry.Index].AllowedAgents & RoadLaneAgents.Freight) == 0) continue;
                    if (!TryFindPathToAccess(entry, site.Access, RoadLaneAgents.Freight, out float destDist)) continue;
                    float startDist = Math.Min(2f, _lanes.EdgeLanes[entry.Index].Length * 0.25f);
                    if (_route.Count == 1 && destDist <= startDist + 1f) continue;
                    var vid = _fleet.Spawn(VehicleRole.Freight, _route, startDist, 0, destDist);
                    if (!vid.IsValid) continue;
                    var tc = RentCar();
                    tc.VehicleId = vid;
                    tc.TargetId = siteId;
                    tc.Role = VehicleRole.Freight;
                    tc.Phase = AmbientCarPhase.ConstructionDelivery;
                    tc.Variant = 0;
                    _cars.Add(tc);
                    return true;
                }
            }

            for (int i = 0; i < _destinations.Count; i++)
            {
                var originId = _destinations[(int)((NextUInt() + (uint)i) % (uint)_destinations.Count)];
                if (originId == siteId) continue;
                if (!_buildings.TryGet(originId, out var origin) ||
                    !TryFindAccessLane(origin.Access, RoadLaneAgents.Freight, out var startLane, out float startDist))
                    continue;
                if (!TryFindPathToAccess(startLane, site.Access, RoadLaneAgents.Freight, out float destDist)) continue;
                if (_route.Count == 1 && destDist <= startDist + 1f) continue;
                var vid = _fleet.Spawn(VehicleRole.Freight, _route, startDist, 0, destDist);
                if (!vid.IsValid) continue;
                var tc = RentCar();
                tc.VehicleId = vid;
                tc.TargetId = siteId;
                tc.Role = VehicleRole.Freight;
                tc.Phase = AmbientCarPhase.ConstructionDelivery;
                tc.Variant = 0;
                _cars.Add(tc);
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
                    if (TrySpawnFromHighwayGate(chosenHome, home.Access))
                        return true;
                    // Fallback only if no highway gate connects to the home: spawn from another real building/road.
                    if (TrySpawnLocalFallback(chosenHome, home.Access))
                        return true;
                }
            }

            // 2. If the map has highway gates (e.g. brand-new map before homes fill), run realistic through-traffic.
            if (_entryLanes.Count > 0 && _exitLanes.Count > 0)
            {
                int entryIdx = (int)(NextUInt() % (uint)_entryLanes.Count);
                int exitIdx = (int)(NextUInt() % (uint)_exitLanes.Count);
                var entry = _entryLanes[entryIdx];
                var exit = _exitLanes[exitIdx];
                if (entry != exit &&
                    (_lanes.EdgeLanes[entry.Index].AllowedAgents & RoadLaneAgents.Car) != 0 &&
                    (_lanes.EdgeLanes[exit.Index].AllowedAgents & RoadLaneAgents.Car) != 0 &&
                    _lanes.FindVehiclePath(entry, exit, RoadLaneAgents.Car, _route))
                {
                    byte variant = (byte)(NextUInt() & 7);
                    var vid = _fleet.Spawn(VehicleRole.OutsideTraffic, _route, 2f, variant);
                    if (vid.IsValid)
                    {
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
            return false;
        }

        private bool TrySpawnFromHighwayGate(EntityId homeId, in RoadAccessPoint destAccess)
        {
            if (_entryLanes.Count == 0) return false;
            int offset = (int)(NextUInt() % (uint)_entryLanes.Count);
            for (int i = 0; i < _entryLanes.Count; i++)
            {
                var entry = _entryLanes[(offset + i) % _entryLanes.Count];
                if ((_lanes.EdgeLanes[entry.Index].AllowedAgents & RoadLaneAgents.Car) == 0) continue;
                if (!TryFindPathToAccess(entry, destAccess, RoadLaneAgents.Car, out float destDist)) continue;
                float startDist = Math.Min(2f, _lanes.EdgeLanes[entry.Index].Length * 0.25f);
                if (_route.Count == 1 && destDist <= startDist + 1f) continue;
                byte variant = (byte)(NextUInt() & (VehicleScaleCatalog.ResidentVariantCount - 1));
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

        private bool TrySpawnLocalFallback(EntityId homeId, in RoadAccessPoint destAccess)
        {
            for (int i = 0; i < _destinations.Count; i++)
            {
                var originId = _destinations[(int)((NextUInt() + (uint)i) % (uint)_destinations.Count)];
                if (!_buildings.TryGet(originId, out var origin) ||
                    !TryFindAccessLane(origin.Access, RoadLaneAgents.Car, out var startLane, out float startDist))
                    continue;
                if (!TryFindPathToAccess(startLane, destAccess, RoadLaneAgents.Car, out float destDist)) continue;
                if (_route.Count == 1 && destDist <= startDist + 1f) continue;
                byte variant = (byte)(NextUInt() & (VehicleScaleCatalog.ResidentVariantCount - 1));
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

        private bool TryFindPathToAccess(LaneId startLane, in RoadAccessPoint access, RoadLaneAgents agents, out float destDist, float minSingleLaneDist = -1f)
        {
            destDist = 0f;
            if (!access.IsValid) return false;
            // Try same-side lane first, then opposite lane on the same street segment.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < _lanes.EdgeLanes.Count; i++)
                {
                    var lane = _lanes.EdgeLanes[i];
                    if (lane.EdgeId != access.EdgeId || (lane.AllowedAgents & agents) == 0) continue;
                    bool sameSide = Math.Sign(lane.LateralOffset) == access.Side;
                    if ((pass == 0) != sameSide) continue;
                    if (!_lanes.FindVehiclePath(startLane, lane.Id, agents, _route)) continue;
                    float s = lane.Geometry.DistanceAtReference(access.Distance);
                    float clamped = Math.Clamp(s, Math.Min(2f, lane.Length * 0.25f), Math.Max(0f, lane.Length - 2f));
                    if (_route.Count == 1 && clamped <= minSingleLaneDist) continue;
                    destDist = clamped;
                    return true;
                }
            }
            return false;
        }

        private bool TryParkNearBuilding(TrackedCar car, EntityId buildingId, AmbientCarPhase parkedPhase,
            float curbRadiusSq, bool allowCurb, float dwellSeconds)
        {
            if (!_buildings.TryGet(buildingId, out var target)) return false;
            var targetPos = new Vec2(target.Position.X, target.Position.Z);

            // Priority 0: Vietnam residential compounds, commercial centers, and industrial factories have dedicated in-compound parking bays or basement ramps.
            bool isVnResidential = BuildingRules.IsVietnamResidential(target.Model);
            bool isVnCommercial = !isVnResidential && BuildingRules.IsVietnamCommercial(target.Model);
            bool isVnIndustrial = !isVnResidential && !isVnCommercial && BuildingRules.IsVietnamIndustrial(target.Model);
            if (isVnResidential || isVnCommercial || isVnIndustrial)
            {
                int capacity = isVnResidential
                    ? VietnamResidentialLayout.EffectiveParkingBayCount(target)
                    : isVnCommercial
                        ? VietnamCommercialLayout.EffectiveParkingBayCount(target)
                        : VietnamIndustrialLayout.EffectiveParkingBayCount(target);
                int parkingAnnexes = _buildings.CountExtensions(buildingId, BuildingExtensionKind.ParkingTowerAnnex);
                if (parkingAnnexes > 0) capacity += parkingAnnexes * 8;
                capacity = Math.Min(30, capacity);
                int mask = _lotOccupancyMask.TryGetValue(buildingId, out int m) ? m : 0;
                int bay = -1;
                for (int b = 0; b < capacity; b++)
                    if ((mask & (1 << b)) == 0) { bay = b; break; }
                if (bay >= 0)
                {
                    Vec3 gatePos, aislePos, bayPos, bayForward;
                    if (isVnResidential)
                        VietnamResidentialLayout.ComputeParkingManeuver(target, bay,
                            out gatePos, out aislePos, out bayPos, out bayForward);
                    else if (isVnCommercial)
                        VietnamCommercialLayout.ComputeParkingManeuver(target, bay,
                            out gatePos, out aislePos, out bayPos, out bayForward);
                    else
                        VietnamIndustrialLayout.ComputeParkingManeuver(target, bay,
                            out gatePos, out aislePos, out bayPos, out bayForward);
                    _fleet.SampleVehiclePose(car.VehicleId, out var startPos, out var startFwd, out _);
                    if (_fleet.ParkAtPose(car.VehicleId, startPos, startFwd))
                    {
                        ReleaseLotBay(car);
                        ReleaseDriveway(car);
                        _lotOccupancyMask[buildingId] = mask | (1 << bay);
                        car.ParkedLotId = buildingId;
                        car.ParkedLotBay = bay;
                        car.ParkedCurbSlot = -1;
                        car.LotP0 = startPos;
                        car.LotP1 = gatePos;
                        car.LotP2 = aislePos;
                        car.LotP3 = bayPos;
                        car.LotFinalForward = bayForward;
                        car.LotAnimT = 0f;
                        car.LotAnimDuration = isVnResidential ? 2.0f : 2.1f;
                        car.LotAnimTravelled = 0f;
                        car.Phase = parkedPhase;
                        car.DwellTimer = dwellSeconds;
                        return true;
                    }
                }
            }

            // Priority 1: Park in a nearby ParkingLot building if one exists with free bays.
            EntityId bestLot = default;
            float bestLotDistSq = ParkingLotSearchRadiusSq;
            for (int i = 0; i < _parkingLots.Count; i++)
            {
                var lotId = _parkingLots[i];
                if (!_buildings.TryGet(lotId, out var lot)) continue;
                int mask = _lotOccupancyMask.TryGetValue(lotId, out int m) ? m : 0;
                if (mask == (1 << ParkingLotCapacity) - 1) continue;
                float dSq = Vec2.DistanceSq(targetPos, new Vec2(lot.Position.X, lot.Position.Z));
                if (dSq < bestLotDistSq)
                {
                    bestLotDistSq = dSq;
                    bestLot = lotId;
                }
            }

            if (bestLot.IsValid && _buildings.TryGet(bestLot, out var lotBuilding))
            {
                int mask = _lotOccupancyMask.TryGetValue(bestLot, out int m) ? m : 0;
                int bay = -1;
                for (int b = 0; b < ParkingLotCapacity; b++)
                    if ((mask & (1 << b)) == 0) { bay = b; break; }
                if (bay >= 0)
                {
                    ComputeParkingLotManeuver(lotBuilding, bay, out var entrancePos, out var aislePos, out var bayPos, out var bayForward);
                    _fleet.SampleVehiclePose(car.VehicleId, out var startPos, out var startFwd, out _);
                    if (_fleet.ParkAtPose(car.VehicleId, startPos, startFwd))
                    {
                        ReleaseLotBay(car);
                        ReleaseDriveway(car);
                        _lotOccupancyMask[bestLot] = mask | (1 << bay);
                        car.ParkedLotId = bestLot;
                        car.ParkedLotBay = bay;
                        car.ParkedCurbSlot = -1;
                        car.LotP0 = startPos;
                        car.LotP1 = entrancePos;
                        car.LotP2 = aislePos;
                        car.LotP3 = bayPos;
                        car.LotFinalForward = bayForward;
                        car.LotAnimT = 0f;
                        car.LotAnimDuration = 1.8f;
                        car.LotAnimTravelled = 0f;
                        car.Phase = parkedPhase;
                        car.DwellTimer = dwellSeconds;
                        return true;
                    }
                }
            }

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
            LaneId startLane;
            float startDist;
            if (car.ParkedCurbSlot >= 0 && car.ParkedCurbSlot < _fleet.ParkingSlots.Count)
            {
                var curb = _fleet.ParkingSlots[car.ParkedCurbSlot];
                startLane = curb.Lane;
                startDist = curb.Distance;
            }
            else if (_buildings.TryGet(car.TargetId, out var site) &&
                TryFindAccessLane(site.Access, RoadLaneAgents.Freight, out startLane, out startDist))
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
                    if (alt.EdgeId != curEdgeId || alt.Id == startLane || (alt.AllowedAgents & RoadLaneAgents.Freight) == 0) continue;
                    float altDist = Math.Clamp(alt.Length - startDist, Math.Min(2f, alt.Length * 0.25f), Math.Max(0f, alt.Length - 2f));
                    if (TryRouteCarToExitGate(car, alt.Id, altDist))
                        return;
                }
            }

            // If no highway exit gate is reachable (e.g., isolated local road), clear the temporary construction truck.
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
                nextBuildingId = _destinations[(int)(NextUInt() % (uint)_destinations.Count)];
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

            LaneId startLane;
            float startDist;
            if (car.ParkedCurbSlot >= 0 && car.ParkedCurbSlot < _fleet.ParkingSlots.Count)
            {
                var curb = _fleet.ParkingSlots[car.ParkedCurbSlot];
                startLane = curb.Lane;
                startDist = curb.Distance;
            }
            else if (car.ParkedLotId.IsValid && _buildings.TryGet(car.ParkedLotId, out var lot) &&
                TryFindAccessLane(lot.Access, RoadLaneAgents.Car, out startLane, out startDist))
            {
            }
            else if (car.ParkedDrivewayBuildingId.IsValid && _buildings.TryGet(car.ParkedDrivewayBuildingId, out var driveB) &&
                TryFindAccessLane(driveB.Access, RoadLaneAgents.Car, out startLane, out startDist))
            {
            }
            else if (_buildings.TryGet(car.HomeId, out var homeB) && TryFindAccessLane(homeB.Access, RoadLaneAgents.Car, out startLane, out startDist))
            {
            }
            else
            {
                car.DwellTimer = 15f;
                return;
            }

            bool foundPath = TryFindPathToAccess(startLane, destBuilding.Access, RoadLaneAgents.Car, out float destDist, startDist + 1f);
            if (!foundPath && !startLane.IsConnector)
            {
                // Allow pulling out across a two-way street into the opposite direction lane when leaving a curb/driveway/lot.
                var curEdgeId = _lanes.EdgeLanes[startLane.Index].EdgeId;
                for (int i = 0; i < _lanes.EdgeLanes.Count; i++)
                {
                    var alt = _lanes.EdgeLanes[i];
                    if (alt.EdgeId != curEdgeId || alt.Id == startLane || (alt.AllowedAgents & RoadLaneAgents.Car) == 0) continue;
                    float altDist = Math.Clamp(alt.Length - startDist, Math.Min(2f, alt.Length * 0.25f), Math.Max(0f, alt.Length - 2f));
                    if (TryFindPathToAccess(alt.Id, destBuilding.Access, RoadLaneAgents.Car, out destDist, altDist + 1f))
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
            RoadLaneAgents agents = car.Role == VehicleRole.Freight ? RoadLaneAgents.Freight : RoadLaneAgents.Car;
            if (!TryFindPathToAccess(fromLane, dest.Access, agents, out float destDist, fromDist + 1f)) return false;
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
            RoadLaneAgents agents = car.Role == VehicleRole.Freight ? RoadLaneAgents.Freight : RoadLaneAgents.Car;
            int offset = (int)(NextUInt() % (uint)_exitLanes.Count);
            for (int i = 0; i < _exitLanes.Count; i++)
            {
                var exit = _exitLanes[(offset + i) % _exitLanes.Count];
                if ((_lanes.EdgeLanes[exit.Index].AllowedAgents & agents) == 0) continue;
                if (!_lanes.FindVehiclePath(fromLane, exit, agents, _route)) continue;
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

        private static void ComputeParkingLotManeuver(in BuildingEntity lot, int bay,
            out Vec3 entrancePos, out Vec3 aislePos, out Vec3 bayPos, out Vec3 bayForward)
        {
            int row = bay / 6;
            int col = bay % 6;
            if (row == 0 && (col == 2 || col == 3)) row = 1;
            float cos = MathF.Cos(lot.YawRadians);
            float sin = MathF.Sin(lot.YawRadians);
            var right = new Vec2(cos, sin);
            var fwd = new Vec2(-sin, cos);
            float w = Math.Max(16f, lot.Width);
            float d = Math.Max(10f, lot.Depth);
            float lx = (col - 2.5f) * ((w - 2.4f) / 6f);
            float lz = (row == 0 ? -0.30f : 0.30f) * d;
            float entZ = -0.52f * d;
            entrancePos = new Vec3(lot.Position.X + fwd.X * entZ, lot.Position.Y, lot.Position.Z + fwd.Z * entZ);
            aislePos = new Vec3(lot.Position.X + right.X * lx, lot.Position.Y, lot.Position.Z + right.Z * lx);
            bayPos = new Vec3(lot.Position.X + right.X * lx + fwd.X * lz, lot.Position.Y, lot.Position.Z + right.Z * lx + fwd.Z * lz);
            float faceSign = row == 0 ? -1f : 1f;
            bayForward = new Vec3(fwd.X * faceSign, 0f, fwd.Z * faceSign);
        }

        private static void SampleLotManeuver(TrackedCar car, float u, out Vec3 pos, out Vec3 forward, out float stepDist)
        {
            if (u >= 0.999f)
            {
                pos = car.LotP3;
                forward = car.LotFinalForward;
                stepDist = 0f;
                return;
            }
            Vec3 a, b;
            float t;
            if (u < 0.33f) { a = car.LotP0; b = car.LotP1; t = u / 0.33f; }
            else if (u < 0.70f) { a = car.LotP1; b = car.LotP2; t = (u - 0.33f) / 0.37f; }
            else { a = car.LotP2; b = car.LotP3; t = (u - 0.70f) / 0.30f; }
            t = t * t * (3f - 2f * t);
            pos = a + (b - a) * t;
            var dir = b - a;
            stepDist = dir.Length * 0.05f;
            forward = dir.LengthSq > 1e-4f ? dir.Normalized : car.LotFinalForward;
        }

        private void ReleaseLotBay(TrackedCar car)
        {
            if (car.ParkedLotId.IsValid && car.ParkedLotBay >= 0 &&
                _lotOccupancyMask.TryGetValue(car.ParkedLotId, out int mask))
            {
                _lotOccupancyMask[car.ParkedLotId] = mask & ~(1 << car.ParkedLotBay);
            }
            car.ParkedLotId = default;
            car.ParkedLotBay = -1;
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

        private uint NextUInt()
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return _rng;
        }
    }
}
