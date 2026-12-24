using System;
using System.Collections.Generic;

namespace XCity.V2
{
    internal sealed class WasteCollectionV2
    {
        internal const int TruckCapacity = 4;
        private const float DispatchInterval = 15, RetryInterval = 2;

        private struct Round
        {
            internal EntityId Depot, Vehicle, Target;
            internal Vec3 Position, Forward;
            internal float Retry;
            internal int Load;
        }

        private readonly BuildingManagerV2 _buildings;
        private readonly List<EntityId> _depots = new List<EntityId>(), _nearby = new List<EntityId>(), _stopIds = new List<EntityId>();
        private readonly List<(float Distance, EntityId Id)> _rankedStops = new List<(float, EntityId)>();
        private readonly SpatialHash2D _stopGates;
        private readonly ServiceRoadDistanceV2 _roadDistance = new ServiceRoadDistanceV2();
        private int _stopBuildingVersion = -1, _stopRoadVersion = -1;
        private readonly List<Round> _rounds = new List<Round>();
        private readonly HashSet<EntityId> _collected = new HashSet<EntityId>();
        private AccessTrips _trips;
        private float _dispatchClock;
        internal event Action<Vec3> Collected;
        internal int DeliveredLoads { get; private set; }
        internal int ActiveTrucks => _rounds.Count;

        internal WasteCollectionV2(BuildingManagerV2 buildings, LaneGraph graph, VehicleSimulationV2 fleet)
        {
            _buildings = buildings;
            _stopGates = new SpatialHash2D(buildings.Roads.WorldSize, bucketSize: 64f);
            _trips = new AccessTrips(graph, fleet);
        }

        internal void Rebind(LaneGraph graph, VehicleSimulationV2 fleet)
        {
            _stopRoadVersion = -1;
            _trips = new AccessTrips(graph, fleet);
            for (int i = 0; i < _rounds.Count; i++)
            {
                var round = _rounds[i];
                round.Vehicle = fleet.SpawnParked(VehicleRole.Garbage, 0, round.Position, round.Forward);
                round.Retry = 0;
                _rounds[i] = round;
            }
        }

        internal void RedirectToMovedBuilding(EntityId id)
        {
            if (!_buildings.TryGet(id, out var building)) return;
            for (int i = 0; i < _rounds.Count; i++)
            {
                var round = _rounds[i];
                if (round.Target != id) continue;
                if (_trips.Vehicles.SampleVehiclePose(round.Vehicle, out var position, out var forward, out _))
                    (round.Position, round.Forward) = (position, forward);
                _trips.Vehicles.ParkAtPose(round.Vehicle, round.Position, round.Forward);
                if (!Head(round, building.Access)) round.Retry = RetryInterval;
                _rounds[i] = round;
            }
        }

        internal void Step(float dt)
        {
            for (int i = _rounds.Count - 1; i >= 0; i--)
            {
                var round = _rounds[i];
                if (!_trips.Vehicles.TryGetVehicle(round.Vehicle, out var truck))
                {
                    RemoveRound(i);
                    continue;
                }
                if (_trips.Vehicles.SampleVehiclePose(round.Vehicle, out var position, out var forward, out _))
                    (round.Position, round.Forward) = (position, forward);
                if (truck.Active && !truck.Parked)
                {
                    _rounds[i] = round;
                    continue;
                }
                if (truck.Parked)
                {
                    if ((round.Retry -= dt) <= 0)
                    {
                        round.Retry = RetryInterval;
                        if (_buildings.TryGet(round.Target, out var target)) Head(round, target.Access);
                        else if (_buildings.TryGet(round.Depot, out var home))
                        {
                            if (Head(round, home.Access)) round.Target = round.Depot;
                        }
                        else
                        {
                            RemoveRound(i);
                            continue;
                        }
                    }
                    _rounds[i] = round;
                    continue;
                }

                if (round.Target == round.Depot || !_buildings.TryGet(round.Depot, out var depot))
                {
                    if (_buildings.TryGet(round.Depot, out _)) DeliveredLoads += round.Load;
                    RemoveRound(i);
                    continue;
                }

                if (_buildings.TryGet(round.Target, out _) && _collected.Add(round.Target))
                {
                    round.Load++;
                    Collected?.Invoke(round.Position);
                }
                _trips.Vehicles.ParkAtPose(round.Vehicle, round.Position, round.Forward);
                if (round.Load < TruckCapacity &&
                    FindStop(depot, round, out var next) && Head(round, next.Access))
                    round.Target = next.Id;
                else
                {
                    round.Target = round.Depot;
                    Head(round, depot.Access);
                }
                _rounds[i] = round;
            }

            if ((_dispatchClock -= dt) > 0) return;
            _dispatchClock = DispatchInterval;
            _collected.Clear();
            _buildings.CopyIds(_depots);
            foreach (var id in _depots)
            {
                if (!_trips.Vehicles.HasRoomFor(VehicleRole.Garbage)) break;
                if (!_buildings.TryGet(id, out var depot) || !ServiceCoverageV2.CanOperateGarbageFacility(in depot))
                    continue;
                int capacity = _buildings.MaxVehicles(id);
                for (int active = Deployed(id); active < capacity; active++)
                {
                    if (!FindStop(depot, default, out var next)) break;
                    var truck = _trips.Depart(depot.Access, next.Access, VehicleRole.Garbage);
                    if (!truck.IsValid) break;
                    var round = new Round { Depot = id, Vehicle = truck, Target = next.Id };
                    _trips.Vehicles.SampleVehiclePose(truck, out round.Position, out round.Forward, out _);
                    _rounds.Add(round);
                }
            }
        }

        internal int Deployed(EntityId depot)
        {
            int count = 0;
            foreach (var round in _rounds) if (round.Depot == depot) count++;
            return count;
        }

        private bool FindStop(in BuildingEntity depot, in Round round, out BuildingEntity next)
        {
            next = default;
            RefreshStopGates();
            var gate = ServiceRoadDistanceV2.Gate(in depot.Access);
            float radius = ServiceCoverageV2.EffectiveRadius(_buildings, in depot, out _);
            _stopGates.QueryRadius(gate, radius, _nearby);

            bool onRound = round.Vehicle.IsValid;
            var current = new Vec2(round.Position.X, round.Position.Z);
            _rankedStops.Clear();
            foreach (var id in _nearby)
            {
                if (!_buildings.TryGet(id, out var candidate) || candidate.Level == 0 ||
                    _collected.Contains(id) || Reserved(id)) continue;
                float distance = _roadDistance.GateDistance(_buildings.Roads, depot.Access, candidate.Access, radius);
                if (!float.IsFinite(distance)) continue;
                _rankedStops.Add((onRound ? Vec2.DistanceSq(current, ServiceRoadDistanceV2.Gate(in candidate.Access)) : distance, id));
            }

            // Prefer close gates; build lane routes only until a stop can be reached and returned from.
            _rankedStops.Sort();
            foreach (var (_, id) in _rankedStops)
            {
                ref var candidate = ref _buildings.GetSimulationRef(id);
                float length = onRound
                    ? _trips.PlanFrom(round.Position, candidate.Access, VehicleRole.Garbage, out _, out _)
                    : _trips.Plan(depot.Access, candidate.Access, VehicleRole.Garbage, out _, out _);
                if (!float.IsFinite(length) || !float.IsFinite(_trips.Plan(candidate.Access, depot.Access, VehicleRole.Garbage, out _, out _)))
                    continue;
                next = candidate;
                return true;
            }
            return false;
        }

        private void RefreshStopGates()
        {
            int roadVersion = _buildings.Roads.Version;
            if (_stopBuildingVersion == _buildings.Version && _stopRoadVersion == roadVersion) return;
            _stopGates.Clear();
            _buildings.CopyIds(_stopIds);
            foreach (var id in _stopIds)
            {
                ref var building = ref _buildings.GetSimulationRef(id);
                if (!building.Access.IsValid || !ServiceCoverageV2.NeedsGarbageService(in building) ||
                    (!BuildingRules.IsZoneBuildingType(building.Type) && ServiceCatalog.Jobs(UtilitiesV2.Facts(building)) <= 0))
                    continue;
                var gate = ServiceRoadDistanceV2.Gate(in building.Access);
                _stopGates.Insert(id, new Bounds2D(gate.X, gate.Z, gate.X, gate.Z));
            }
            _stopBuildingVersion = _buildings.Version;
            _stopRoadVersion = roadVersion;
        }

        private bool Reserved(EntityId id)
        {
            foreach (var round in _rounds) if (round.Target == id) return true;
            return false;
        }

        private bool Head(in Round round, RoadAccessPoint access) =>
            float.IsFinite(_trips.PlanFrom(round.Position, access, VehicleRole.Garbage, out float start, out float end)) &&
            _trips.Vehicles.UnparkAndRoute(round.Vehicle, _trips.Route, start, end);

        private void RemoveRound(int index)
        {
            _trips.Vehicles.Despawn(_rounds[index].Vehicle);
            _rounds.RemoveAt(index);
        }
    }
}
