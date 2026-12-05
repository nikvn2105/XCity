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
        LeavingCity
    }

    /// <summary>
    /// Spawns real migrating vehicles from outside highway gates to residential homes,
    /// parks them in nearby parking lots or along the curb in front of their destination,
    /// and runs daily return trips to real commercial, industrial, service, or park buildings.
    /// </summary>
    public sealed class AmbientTrafficV2
    {
        private const float ParkingLotSearchRadiusSq = 65f * 65f;
        private const float CurbSearchRadiusSq = 48f * 48f;
        private const float ExtendedCurbSearchRadiusSq = 120f * 120f;
        private const int ParkingLotCapacity = 12;

        private sealed class TrackedCar
        {
            public EntityId VehicleId;
            public EntityId HomeId;
            public EntityId TargetId;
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
        private readonly List<EntityId> _buildingIds = new List<EntityId>();
        private readonly List<EntityId> _homes = new List<EntityId>();
        private readonly List<EntityId> _destinations = new List<EntityId>();
        private readonly List<EntityId> _parkingLots = new List<EntityId>();
        private readonly List<LaneId> _entryLanes = new List<LaneId>();
        private readonly List<LaneId> _exitLanes = new List<LaneId>();
        private readonly List<LaneId> _route = new List<LaneId>();
        private readonly HashSet<EntityId> _assignedHomes = new HashSet<EntityId>();
        private readonly Dictionary<EntityId, int> _lotOccupancyMask = new Dictionary<EntityId, int>();
        private readonly HashSet<EntityId> _occupiedDriveways = new HashSet<EntityId>();
        private int _lanesVersion = -1;
        private int _buildingsVersion = -1;
        private float _spawnTimer;
        private uint _rng = 0x5EED1234u;

        public int ActiveVehicleCount => _cars.Count;

        public int ParkedVehicleCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _cars.Count; i++)
                    if (_cars[i].Phase == AmbientCarPhase.ParkedAtHome || _cars[i].Phase == AmbientCarPhase.ParkedAtDestination)
                        count++;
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

        public AmbientTrafficV2(BuildingManagerV2 buildings, LaneGraph lanes, VehicleSimulationV2 fleet, int maxVehicles = 96)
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
                    continue;
                }

                if (car.Phase == AmbientCarPhase.ParkedAtHome || car.Phase == AmbientCarPhase.ParkedAtDestination)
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
                        TryDepart(car, i);
                    continue;
                }

                if (agent.Active) continue;

                // Arrived at end of route.
                if (car.Phase == AmbientCarPhase.OutsideThrough || car.Phase == AmbientCarPhase.LeavingCity)
                {
                    _fleet.Despawn(car.VehicleId);
                    ReleaseCarTracking(car);
                    _cars.RemoveAt(i);
                    continue;
                }

                EntityId arrivalBuilding = car.Phase == AmbientCarPhase.CommutingOut ? car.TargetId : car.HomeId;
                AmbientCarPhase parkedPhase = car.Phase == AmbientCarPhase.CommutingOut
                    ? AmbientCarPhase.ParkedAtDestination
                    : AmbientCarPhase.ParkedAtHome;

                if (TryParkNearBuilding(car, arrivalBuilding, parkedPhase, CurbSearchRadiusSq))
                    continue;
                if (TryParkNearBuilding(car, arrivalBuilding, parkedPhase, ExtendedCurbSearchRadiusSq))
                    continue;

                // Never vanish in the street: if commuting destination is full, drive back home;
                // if home curb is completely full, pull into the home's own driveway or leave via highway gate.
                if (car.Phase == AmbientCarPhase.CommutingOut && TryRouteCarToBuilding(car, agent.CurrentLane, agent.Distance, car.HomeId, AmbientCarPhase.ReturningHome))
                    continue;
                if (TryParkInHomeDriveway(car, arrivalBuilding, parkedPhase))
                    continue;
                if (TryRouteCarToExitGate(car, agent.CurrentLane, agent.Distance))
                    continue;
                // Last-resort hold at curb/driveway rather than vanishing mid-street.
                if (TryParkInHomeDriveway(car, car.HomeId, AmbientCarPhase.ParkedAtHome))
                    continue;
            }

            _spawnTimer -= dt;
            if (_spawnTimer > 0f) return;
            _spawnTimer = 0.85f;

            int desired = ComputeDesiredVehicles();
            if (_cars.Count < desired)
                TrySpawnMigrantOrCommuter();
        }

        private int ComputeDesiredVehicles()
        {
            int residents = 0;
            for (int i = 0; i < _homes.Count; i++)
                if (_buildings.TryGet(_homes[i], out var home))
                    residents += home.ResidentCount;
            int byHomes = Math.Min(_maxVehicles, Math.Max(_homes.Count, residents / 14));
            int throughTraffic = _entryLanes.Count > 0 && _exitLanes.Count > 0 ? 4 : 0;
            return Math.Min(_maxVehicles, Math.Max(byHomes, throughTraffic));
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
                    if ((lane.AllowedAgents & RoadLaneAgents.Car) == 0) continue;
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
            }
        }

        private void TrySpawnMigrantOrCommuter()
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
                        return;
                    // Fallback only if no highway gate connects to the home: spawn from another real building/road.
                    if (TrySpawnLocalFallback(chosenHome, home.Access))
                        return;
                }
            }

            // 2. If the map has highway gates (e.g. brand-new map before homes fill), run realistic through-traffic.
            if (_entryLanes.Count > 0 && _exitLanes.Count > 0)
            {
                int entryIdx = (int)(NextUInt() % (uint)_entryLanes.Count);
                int exitIdx = (int)(NextUInt() % (uint)_exitLanes.Count);
                var entry = _entryLanes[entryIdx];
                var exit = _exitLanes[exitIdx];
                if (entry != exit && _lanes.FindVehiclePath(entry, exit, RoadLaneAgents.Car, _route))
                {
                    byte variant = (byte)(NextUInt() & 7);
                    var vid = _fleet.Spawn(VehicleRole.OutsideTraffic, _route, 2f, variant);
                    if (vid.IsValid)
                    {
                        _cars.Add(new TrackedCar
                        {
                            VehicleId = vid,
                            Phase = AmbientCarPhase.OutsideThrough,
                            Variant = variant
                        });
                    }
                }
            }
        }

        private bool TrySpawnFromHighwayGate(EntityId homeId, in RoadAccessPoint destAccess)
        {
            if (_entryLanes.Count == 0) return false;
            int offset = (int)(NextUInt() % (uint)_entryLanes.Count);
            for (int i = 0; i < _entryLanes.Count; i++)
            {
                var entry = _entryLanes[(offset + i) % _entryLanes.Count];
                if (!TryFindPathToAccess(entry, destAccess, out float destDist)) continue;
                float startDist = Math.Min(2f, _lanes.EdgeLanes[entry.Index].Length * 0.25f);
                if (_route.Count == 1 && destDist <= startDist + 1f) continue;
                byte variant = (byte)(NextUInt() & 7);
                var vid = _fleet.Spawn(VehicleRole.Car, _route, startDist, variant, destDist);
                if (!vid.IsValid) continue;
                _assignedHomes.Add(homeId);
                _cars.Add(new TrackedCar
                {
                    VehicleId = vid,
                    HomeId = homeId,
                    TargetId = homeId,
                    Phase = AmbientCarPhase.MigratingIn,
                    Variant = variant
                });
                return true;
            }
            return false;
        }

        private bool TrySpawnLocalFallback(EntityId homeId, in RoadAccessPoint destAccess)
        {
            for (int i = 0; i < _destinations.Count; i++)
            {
                var originId = _destinations[(int)((NextUInt() + (uint)i) % (uint)_destinations.Count)];
                if (!_buildings.TryGet(originId, out var origin) || !TryFindAccessLane(origin.Access, out var startLane, out float startDist))
                    continue;
                if (!TryFindPathToAccess(startLane, destAccess, out float destDist)) continue;
                if (_route.Count == 1 && destDist <= startDist + 1f) continue;
                byte variant = (byte)(NextUInt() & 7);
                var vid = _fleet.Spawn(VehicleRole.Car, _route, startDist, variant, destDist);
                if (!vid.IsValid) continue;
                _assignedHomes.Add(homeId);
                _cars.Add(new TrackedCar
                {
                    VehicleId = vid,
                    HomeId = homeId,
                    TargetId = homeId,
                    Phase = AmbientCarPhase.MigratingIn,
                    Variant = variant
                });
                return true;
            }
            return false;
        }

        private bool TryFindPathToAccess(LaneId startLane, in RoadAccessPoint access, out float destDist)
        {
            destDist = 0f;
            if (!access.IsValid) return false;
            // Try same-side lane first, then opposite lane on the same street segment.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < _lanes.EdgeLanes.Count; i++)
                {
                    var lane = _lanes.EdgeLanes[i];
                    if (lane.EdgeId != access.EdgeId || (lane.AllowedAgents & RoadLaneAgents.Car) == 0) continue;
                    bool sameSide = Math.Sign(lane.LateralOffset) == access.Side;
                    if ((pass == 0) != sameSide) continue;
                    if (!_lanes.FindVehiclePath(startLane, lane.Id, RoadLaneAgents.Car, _route)) continue;
                    float s = lane.Geometry.DistanceAtReference(access.Distance);
                    destDist = Math.Clamp(s, Math.Min(2f, lane.Length * 0.25f), Math.Max(0f, lane.Length - 2f));
                    return true;
                }
            }
            return false;
        }

        private bool TryParkNearBuilding(TrackedCar car, EntityId buildingId, AmbientCarPhase parkedPhase, float curbRadiusSq)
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
                        car.LotAnimDuration = isVnResidential ? 3.4f : 3.5f;
                        car.LotAnimTravelled = 0f;
                        car.Phase = parkedPhase;
                        car.DwellTimer = 14f + (NextUInt() % 18u);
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
                        car.LotAnimDuration = 3.0f;
                        car.LotAnimTravelled = 0f;
                        car.Phase = parkedPhase;
                        car.DwellTimer = 14f + (NextUInt() % 18u);
                        return true;
                    }
                }
            }

            // Priority 2: Park in the home's own driveway if arriving at a residential building with a free driveway.
            if (target.Type == CellType.Residential && !_occupiedDriveways.Contains(buildingId) &&
                TryParkInHomeDriveway(car, buildingId, parkedPhase, reserveDriveway: true))
            {
                return true;
            }

            // Priority 3: Park along the dedicated 1.8m curb parking shoulder in front of the destination building.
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
                car.DwellTimer = 14f + (NextUInt() % 18u);
                return true;
            }

            return false;
        }

        private void TryDepart(TrackedCar car, int index)
        {
            EntityId nextBuildingId;
            AmbientCarPhase nextPhase;
            if (car.Phase == AmbientCarPhase.ParkedAtHome)
            {
                if (_destinations.Count == 0)
                {
                    car.DwellTimer = 15f;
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
                TryFindAccessLane(lot.Access, out startLane, out startDist))
            {
            }
            else if (car.ParkedDrivewayBuildingId.IsValid && _buildings.TryGet(car.ParkedDrivewayBuildingId, out var driveB) &&
                TryFindAccessLane(driveB.Access, out startLane, out startDist))
            {
            }
            else if (_buildings.TryGet(car.HomeId, out var homeB) && TryFindAccessLane(homeB.Access, out startLane, out startDist))
            {
            }
            else
            {
                car.DwellTimer = 15f;
                return;
            }

            if (!TryFindPathToAccess(startLane, destBuilding.Access, out float destDist))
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
                car.DwellTimer = 1.5f;
                return;
            }

            ReleaseLotBay(car);
            ReleaseDriveway(car);
            car.ParkedCurbSlot = -1;
            car.TargetId = nextBuildingId;
            car.Phase = nextPhase;
        }

        private bool TryParkInHomeDriveway(TrackedCar car, EntityId buildingId, AmbientCarPhase parkedPhase, bool reserveDriveway = false)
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
            car.DwellTimer = 14f + (NextUInt() % 18u);
            return true;
        }

        private bool TryRouteCarToBuilding(TrackedCar car, LaneId fromLane, float fromDist, EntityId destBuildingId, AmbientCarPhase nextPhase)
        {
            if (!_buildings.TryGet(destBuildingId, out var dest) || !dest.Access.IsValid) return false;
            if (!TryFindPathToAccess(fromLane, dest.Access, out float destDist)) return false;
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
            int offset = (int)(NextUInt() % (uint)_exitLanes.Count);
            for (int i = 0; i < _exitLanes.Count; i++)
            {
                var exit = _exitLanes[(offset + i) % _exitLanes.Count];
                if (!_lanes.FindVehiclePath(fromLane, exit, RoadLaneAgents.Car, _route)) continue;
                if (_route.Count == 1) continue;
                if (!_fleet.UnparkAndRoute(car.VehicleId, _route, fromDist)) continue;
                ReleaseLotBay(car);
                ReleaseDriveway(car);
                car.ParkedCurbSlot = -1;
                car.Phase = AmbientCarPhase.LeavingCity;
                return true;
            }
            return false;
        }

        private bool TryFindAccessLane(in RoadAccessPoint access, out LaneId laneId, out float distance)
        {
            laneId = default;
            distance = 0f;
            if (!access.IsValid) return false;
            float bestDiff = float.PositiveInfinity;
            for (int i = 0; i < _lanes.EdgeLanes.Count; i++)
            {
                var lane = _lanes.EdgeLanes[i];
                if (lane.EdgeId != access.EdgeId || (lane.AllowedAgents & RoadLaneAgents.Car) == 0) continue;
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
