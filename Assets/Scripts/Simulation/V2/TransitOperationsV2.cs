using System;
using System.Collections.Generic;

namespace XCity.V2
{
    internal enum BusDepotStatus : byte { Assigned, NoDepot, Waiting }

    internal sealed class TransitOperationsV2
    {
        private enum YardPhase : byte { None, Leaving, Returning }

        private sealed class RouteGroup
        {
            internal SavedTransitRoute Route;
            internal readonly List<Service> Units = new List<Service>();
            internal int TotalRidership, TotalRevenue;
        }

        private sealed class Service
        {
            internal RouteGroup Group;
            internal SavedTransitRoute Route;
            internal EntityId Vehicle;
            internal int Stop, Next, Payload, FareRevenue;
            internal int Direction = 1;
            internal float DepartureDelay;
            // Buses: the depot that owns the route's bus, whether the bus waits parked between legs, and where it is.
            internal EntityId Depot;
            internal bool Docked, Homebound;
            internal YardPhase Yard;
            internal Vec3 GatePoint, YardEnd, AisleGate, AisleBay;
            internal EntityId BayOwner;
            internal int BayIndex, YardLeg;
            internal bool AtDepot, MetricYard, CrossingYard;
            internal LaneId DepartureLane;
            internal float DepartureDistance;
            internal Vec3 Position, Forward = new Vec3(1, 0, 0);
        }

        private const float CatchmentRadius = 100, StopDwellSeconds = 8, StopOvershoot = 10;
        private readonly RestoredCityV2 _city;
        private readonly Dictionary<EntityId, RouteGroup> _services = new Dictionary<EntityId, RouteGroup>();
        private readonly List<EntityId> _nearby = new List<EntityId>();
        private readonly List<EntityId> _removed = new List<EntityId>();
        private readonly List<Service> _retiring = new List<Service>();
        private readonly List<EntityId> _yardModules = new List<EntityId>();
        private readonly List<EntityId> _depots = new List<EntityId>();
        private readonly List<LaneId> _path = new List<LaneId>();
        private readonly int[] _delivered = new int[5];
        private VehicleSimulationV2 _fleet;
        private int _version = -1;

        internal TransitOperationsV2(RestoredCityV2 city) => _city = city;

        internal int Delivered(TransitModeV2 mode) => _delivered[(int)mode];

        internal static int FarePerRider(TransitModeV2 mode) => mode switch
        {
            TransitModeV2.Bus => 2,
            TransitModeV2.Metro => 4,
            TransitModeV2.Ferry => 3,
            TransitModeV2.RailPassenger => 5,
            _ => 0
        };

        // A road edit rebuilds the fleet: each bus reappears parked where it was and carries on from the nearest lane.
        internal void BindFleet(VehicleSimulationV2 fleet, FreightLogisticsV2 freight)
        {
            _fleet = fleet;
            foreach (var group in _services.Values)
            {
                if (group.Route.Mode != (int)TransitModeV2.Bus) continue;
                for (int i = 0; i < group.Units.Count; i++) Respawn(group.Units[i]);
            }
            for (int i = _retiring.Count - 1; i >= 0; i--)
            {
                Respawn(_retiring[i]);
                if (!_retiring[i].Vehicle.IsValid) _retiring.RemoveAt(i);
            }
            freight.ServeFerryRoutes(_city.Transit);
            freight.LoadFerry = (from, to) => ComputePayload(TransitModeV2.Ferry, Flat(from.Land), Flat(to.Land), 60, out _);
            freight.DeliverFerry = units => _delivered[(int)TransitModeV2.Ferry] += units;
        }

        internal bool HasDepot(EntityId route)
        {
            if (!_services.TryGetValue(route, out var group)) return false;
            for (int i = 0; i < group.Units.Count; i++)
                if (_city.Buildings.TryGet(group.Units[i].Depot, out _)) return true;
            return false;
        }

        internal int ActiveVehicles(EntityId route)
        {
            if (!_services.TryGetValue(route, out var group)) return 0;
            int count = 0;
            for (int i = 0; i < group.Units.Count; i++)
                if (group.Units[i].Vehicle.IsValid) count++;
            return count;
        }

        internal int DepotRoutes(EntityId depot)
        {
            int count = 0;
            foreach (var group in _services.Values)
                for (int i = 0; i < group.Units.Count; i++)
                    if (group.Units[i].Depot == depot) count++;
            foreach (var service in _retiring) if (service.Depot == depot) count++;
            return count;
        }

        internal void Step(float dt, float clockMinutes = 720)
        {
            if (_version != _city.Transit.Version) SyncRoutes();
            for (int i = _retiring.Count - 1; i >= 0; i--)
                if (!StepRetiring(_retiring[i], dt)) _retiring.RemoveAt(i);
            bool night = clockMinutes >= 22 * 60 + 30 || clockMinutes < 5 * 60;
            foreach (var group in _services.Values)
            {
                var mode = (TransitModeV2)group.Route.Mode;
                for (int u = 0; u < group.Units.Count; u++)
                {
                    var service = group.Units[u];
                    if (mode == TransitModeV2.Bus)
                    {
                        StepBus(service, dt, night);
                        continue;
                    }
                    if (service.Vehicle.IsValid)
                    {
                        if (_city.Rails.HasTrain(service.Vehicle))
                        {
                            if (!_city.Rails.HasArrived(service.Vehicle)) continue;
                            _city.Rails.RemoveTrain(service.Vehicle);
                            _delivered[(int)mode] += service.Payload;
                            RecordDelivery(service);
                        }
                        service.Vehicle = default;
                        service.Payload = 0;
                        service.FareRevenue = 0;
                        service.Stop = service.Next;
                        service.DepartureDelay = 8;
                    }
                    service.DepartureDelay -= dt;
                    if (service.DepartureDelay <= 0) Depart(service, mode);
                }
            }
        }

        private void RecordDelivery(Service service)
        {
            if (service.Group == null || service.Payload <= 0) return;
            service.Group.TotalRidership += service.Payload;
            service.Group.TotalRevenue += service.FareRevenue;
            _city.Transit.RecordRouteStats(service.Route.Id.Value, service.Group.TotalRidership, service.Group.TotalRevenue);
        }

        private void SyncRoutes()
        {
            _version = _city.Transit.Version;
            _removed.Clear();
            foreach (var pair in _services)
            {
                bool found = false;
                foreach (var route in _city.Transit.Routes)
                    if (route.Id.Value == pair.Key) { found = true; break; }
                if (found) continue;
                // A bus finishes its leg to the next stop, then drives back to its depot.
                for (int i = 0; i < pair.Value.Units.Count; i++)
                {
                    var unit = pair.Value.Units[i];
                    if (unit.Route.Mode == (int)TransitModeV2.Bus)
                    {
                        if (unit.Vehicle.IsValid) _retiring.Add(unit);
                    }
                    else _city.Rails.RemoveTrain(unit.Vehicle);
                }
                _removed.Add(pair.Key);
            }
            foreach (var id in _removed) _services.Remove(id);
            foreach (var route in _city.Transit.Routes)
            {
                if (route.Stops?.Length < 2 || route.Mode == (int)TransitModeV2.Ferry) continue;
                if (!_services.TryGetValue(route.Id.Value, out var group))
                {
                    group = new RouteGroup { Route = route };
                    _services.Add(route.Id.Value, group);
                }
                else
                {
                    group.Route = route;
                    for (int i = 0; i < group.Units.Count; i++) group.Units[i].Route = route;
                }
                int desired = route.TargetVehicles > 0
                    ? Math.Clamp(route.TargetVehicles, 1, TransitSystemV2.MaxTargetVehicles)
                    : 1;
                while (group.Units.Count < desired)
                {
                    int idx = group.Units.Count;
                    group.Units.Add(new Service
                    {
                        Group = group,
                        Route = route,
                        DepartureDelay = idx == 0 ? 0f : idx * 4f
                    });
                }
                while (group.Units.Count > desired)
                {
                    int last = group.Units.Count - 1;
                    var unit = group.Units[last];
                    group.Units.RemoveAt(last);
                    if (unit.Route.Mode == (int)TransitModeV2.Bus)
                    {
                        if (unit.Vehicle.IsValid) _retiring.Add(unit);
                    }
                    else _city.Rails.RemoveTrain(unit.Vehicle);
                }
            }
        }

        private void Depart(Service service, TransitModeV2 mode)
        {
            service.DepartureDelay = 1;
            var stops = service.Route.Stops;
            int next = service.Stop + service.Direction;
            if (next < 0 || next >= stops.Length)
            {
                service.Direction = -service.Direction;
                next = service.Stop + service.Direction;
            }
            var from = stops[service.Stop];
            var to = stops[next];
            service.Next = next;
            if (mode == TransitModeV2.Bus)
            {
                if (!_city.Transit.TryGetStop(from, out var a) || !_city.Transit.TryGetStop(to, out var b) ||
                    !_city.Roads.TryGetEdge(a.EdgeId.Value, out var edgeA) || !_city.Roads.TryGetEdge(b.EdgeId.Value, out var edgeB))
                    return;
                if (service.AtDepot && _city.Buildings.TryGet(service.Depot, out var parkedDepot))
                {
                    LeaveDepot(service, parkedDepot, a);
                    return;
                }
                if (!service.Vehicle.IsValid)
                {
                    service.Depot = FindDepot(a, out bool reachable);
                    if (service.Depot.IsValid)
                    {
                        if (_city.Buildings.TryGet(service.Depot, out var depot) && LeaveDepot(service, depot, a))
                        {
                            service.Next = service.Stop;
                            service.Payload = 0;
                        }
                        return;
                    }
                    if (reachable) return;
                }
                LaneId start;
                float startDistance;
                if (service.Vehicle.IsValid)
                {
                    if (!Locate(service.Position, out start, out startDistance)) { Despawn(service); return; }
                }
                else if (!_city.Lanes.TryFindBusStopLane(a, out start, out startDistance)) return;
                if (!DriveBus(service, start, startDistance, b)) return;
                service.Payload = ComputePayload(mode, Flat(edgeA.Curve.Evaluate(edgeA.Curve.ParameterAtDistance(a.Distance))),
                    Flat(edgeB.Curve.Evaluate(edgeB.Curve.ParameterAtDistance(b.Distance))), 40, out service.FareRevenue);
                return;
            }
            if (!_city.Buildings.TryGet(from.Value, out var origin) || !_city.Buildings.TryGet(to.Value, out var destination)) return;
            var startNode = _city.StationNode(from.Value);
            var endNode = _city.StationNode(to.Value);
            if (!startNode.IsValid || !endNode.IsValid) return;
            bool freight = mode == TransitModeV2.RailFreight;
            int cars = freight ? _city.Transit.FreightCars(from.Value, to.Value) : mode == TransitModeV2.Metro ? 3 : 4;
            service.Vehicle = _city.Rails.DispatchTrain(startNode, endNode, cars, freight ? 10 : 14, freight);
            if (service.Vehicle.IsValid)
                service.Payload = ComputePayload(mode, Flat(origin.Position), Flat(destination.Position), cars * (freight ? 8 : 40), out service.FareRevenue);
        }

        private static Vec2 Flat(Vec3 p) => new Vec2(p.X, p.Z);

        private void StepBus(Service service, float dt, bool night)
        {
            if (service.Vehicle.IsValid && !_fleet.TryGetVehicle(service.Vehicle, out _)) service.Vehicle = default;
            if (service.AtDepot && (!_city.Buildings.TryGet(service.Depot, out _) ||
                !_city.Buildings.TryGet(service.BayOwner, out _)))
            {
                Despawn(service);
                service.AtDepot = false;
                service.BayOwner = default;
            }
            if (service.Yard != YardPhase.None)
            {
                if (!AdvanceYard(service, dt)) return;
                if (service.Yard == YardPhase.Returning) EndDepotReturn(service, keepParked: service.MetricYard);
                else if (night) service.Yard = YardPhase.None;
                else if ((service.DepartureDelay -= dt) <= 0)
                {
                    service.DepartureDelay = 2;
                    if (_city.Transit.TryGetStop(service.Route.Stops[service.Stop], out var stop) &&
                        DriveBus(service, service.DepartureLane, service.DepartureDistance, stop)) service.Yard = YardPhase.None;
                }
                return;
            }
            if (service.Vehicle.IsValid && !service.Docked)
            {
                _fleet.TryGetVehicle(service.Vehicle, out var bus);
                Track(service);
                if (bus.DwellTimer > 0 && service.Payload > 0)
                {
                    _delivered[(int)TransitModeV2.Bus] += service.Payload;
                    RecordDelivery(service);
                    service.Payload = 0;
                    service.FareRevenue = 0;
                    service.Stop = service.Next;
                }
                if (bus.Active && !bus.Parked) return;
                if (service.Homebound)
                {
                    if (!EnterYard(service)) EndDepotReturn(service);
                    return;
                }
                // End of the leg, just past the stop: wait there, parked, for the next departure.
                _fleet.ParkAtPose(service.Vehicle, service.Position, service.Forward);
                service.Docked = true;
                service.Stop = service.Next;
                service.DepartureDelay = StopDwellSeconds;
                return;
            }
            service.DepartureDelay -= dt;
            if (service.DepartureDelay > 0) return;
            if (!night)
            {
                Depart(service, TransitModeV2.Bus);
                return;
            }
            if (service.Vehicle.IsValid && !service.AtDepot)
            {
                if (!TryHeadHome(service) && !_city.Buildings.TryGet(service.Depot, out _)) Despawn(service);
                service.DepartureDelay = 2;
            }
        }

        // Routes the service's bus (spawning one if it has none) from a lane position to just past a stop.
        private bool DriveBus(Service service, LaneId start, float startDistance, SavedBusStop stop)
        {
            if (!_city.Lanes.TryFindBusStopLane(stop, out var end, out float endDistance)) return false;
            float destination = Math.Min(endDistance + StopOvershoot, _city.Lanes.EdgeLanes[end.Index].Length);
            if (!_city.Lanes.FindPath(start, end, RoadLaneAgents.Bus, _path, start == end && destination < startDistance, LanePreference.OuterLane)) return false;
            bool spawned = !service.Vehicle.IsValid;
            if (spawned) service.Vehicle = _fleet.Spawn(VehicleRole.Bus, _path, startDistance, 0, destination);
            else if (!_fleet.UnparkAndRoute(service.Vehicle, _path, startDistance, destination)) return false;
            if (!service.Vehicle.IsValid) return false;
            if (!_fleet.SetBusStop(service.Vehicle, new BusStopV2(stop.EdgeId.Value, stop.Distance, stop.Side), 4) && spawned)
            {
                Despawn(service);
                return false;
            }
            service.Docked = false;
            Track(service);
            return true;
        }

        private bool StepRetiring(Service service, float dt)
        {
            if (!_fleet.TryGetVehicle(service.Vehicle, out var bus)) return false;
            if (service.AtDepot) { Despawn(service); return false; }
            if (service.Yard != YardPhase.None)
            {
                if (!AdvanceYard(service, dt)) return true;
                if (service.Yard == YardPhase.Returning)
                {
                    EndDepotReturn(service);
                    return false;
                }
                service.Yard = YardPhase.None;
            }
            if (!service.Docked)
            {
                Track(service);
                if (bus.Active && !bus.Parked) return true;
                if (service.Homebound)
                {
                    if (EnterYard(service)) return true;
                    EndDepotReturn(service);
                    return false;
                }
            }
            service.DepartureDelay -= dt;
            if (service.DepartureDelay > 0) return true;
            if (TryHeadHome(service)) return true;
            if (_city.Buildings.TryGet(service.Depot, out _))
            {
                if (!service.Docked) _fleet.ParkAtPose(service.Vehicle, service.Position, service.Forward);
                service.Docked = true;
                service.Homebound = false;
                service.DepartureDelay = 2;
                return true;
            }
            // A route that never had a depot ends at its last stop.
            Despawn(service);
            return false;
        }

        private bool TryHeadHome(Service service)
        {
            if (!_city.Buildings.TryGet(service.Depot, out var depot) ||
                !Locate(service.Position, out var start, out float distance)) return false;
            var gate = Gate(depot, false);
            if (!PathHome(gate, false, start, distance, out float end) &&
                !PathHome(gate, true, start, distance, out end)) return false;
            if (!service.Docked) _fleet.ParkAtPose(service.Vehicle, service.Position, service.Forward);
            if (!_fleet.UnparkAndRoute(service.Vehicle, _path, distance, end)) return false;
            service.Docked = false;
            service.Homebound = true;
            return true;
        }

        private EntityId FindDepot(SavedBusStop stop, out bool reachable)
        {
            reachable = false;
            EntityId nearest = default;
            if (!_city.Lanes.TryFindBusStopLane(stop, out var stopLane, out float distance)) return nearest;
            _city.Lanes.SampleLane(stopLane, distance, out var position, out _);
            float best = float.PositiveInfinity;
            _city.Buildings.CopyIds(_depots);
            foreach (var id in _depots)
            {
                if (!_city.Buildings.TryGet(id, out var b) || b.Model != BuildingModel.BusDepot ||
                    b.ParentBuildingId.IsValid || !b.Access.IsValid) continue;
                float separation = (Flat(b.Position) - Flat(position)).LengthSq;
                if (separation >= best) continue;
                var exit = Gate(b, true);
                if (!CanLeave(exit, false, stopLane, distance) && !CanLeave(exit, true, stopLane, distance)) continue;
                var entrance = Gate(b, false);
                if (!PathHome(entrance, false, stopLane, distance, out _) &&
                    !PathHome(entrance, true, stopLane, distance, out _)) continue;
                reachable = true;
                if (DepotRoutes(id) >= _city.Buildings.MaxVehicles(id)) continue;
                best = separation;
                nearest = id;
            }
            return nearest;
        }

        internal BusDepotStatus DepotStatus(in SavedTransitRoute route)
        {
            if (HasDepot(route.Id.Value)) return BusDepotStatus.Assigned;
            if (route.Stops == null || route.Stops.Length < 2 || !_city.Transit.TryGetStop(route.Stops[0], out var first))
                return BusDepotStatus.NoDepot;
            return FindDepot(first, out bool reachable).IsValid ? BusDepotStatus.Assigned :
                reachable ? BusDepotStatus.Waiting : BusDepotStatus.NoDepot;
        }

        private bool CanLeave(RoadAccessPoint exit, bool far, LaneId stop, float distance) =>
            DepotLane(exit, far, out var start, out float s) &&
            _city.Lanes.FindPath(start, stop, RoadLaneAgents.Bus, _path, start == stop && distance < s, LanePreference.OuterLane);

        internal RoadAccessPoint Gate(in BuildingEntity depot, bool exit)
        {
            if (!CampusCatalog.TryLayout(depot, out var campus)) return depot.Access;
            var point = Flat(YardGate(depot, campus, exit));
            if (CampusCatalog.HasMetricBusYard(depot))
            {
                var road = _city.Buildings.FindNearbyRoadAccess(point, 16);
                return road.IsValid && Vec3.Dot(road.OutwardNormal, YardFront(depot)) < -.5f ? road : default;
            }
            var gate = depot.Access;
            if (!_city.Roads.TryGetEdge(gate.EdgeId, out var edge)) return gate;
            gate.Distance = edge.Curve.ClosestPoint(point, out _, out _);
            return gate;
        }

        private static Vec3 YardGate(in BuildingEntity depot, CampusDefinition campus, bool exit)
        {
            var side = exit ? campus.Exit ?? campus.Entrance : campus.Entrance;
            var point = CampusCatalog.GatePoint(depot.Footprint, side);
            return new Vec3(point.X, depot.Position.Y + .12f, point.Z);
        }

        // The depot gate's own side first; on a dead-end street without a turn the far side is the only way out or in.
        private bool DepotLane(RoadAccessPoint access, bool far, out LaneId lane, out float distance)
        {
            if (far) access.Side = (sbyte)-access.Side;
            return _city.Lanes.TryFindAccessLane(access, RoadLaneAgents.Bus, out lane, out distance);
        }

        private bool LeaveDepot(Service service, in BuildingEntity depot, SavedBusStop stop)
        {
            var access = Gate(depot, true);
            if (!_fleet.HasRoomFor(VehicleRole.Bus) || !CampusCatalog.TryLayout(depot, out var campus) ||
                !_city.Lanes.TryFindBusStopLane(stop, out var end, out float target)) return false;
            if (!SelectLane(false, out var lane, out float distance) && !SelectLane(true, out lane, out distance)) return false;
            var gate = YardGate(depot, campus, true);
            var forward = access.OutwardNormal * -1;
            var start = gate - forward * 4;
            service.MetricYard = CampusCatalog.HasMetricBusYard(depot);
            if (service.MetricYard)
            {
                if (!FindBay(service, depot, out start)) return false;
                ConfigureAisle(service, depot, gate, start);
                forward = YardFront(depot);
            }
            if (!service.Vehicle.IsValid)
                service.Vehicle = _fleet.SpawnParked(VehicleRole.Bus, 0, start, forward);
            else if (!_fleet.ParkAtPose(service.Vehicle, start, forward)) return false;
            if (!service.Vehicle.IsValid) return false;
            service.Docked = true;
            service.AtDepot = false;
            service.Position = start;
            service.Forward = forward;
            service.DepartureLane = lane;
            service.DepartureDistance = distance;
            service.DepartureDelay = 0;
            service.Yard = YardPhase.Leaving;
            service.GatePoint = gate;
            _city.Lanes.SampleLane(lane, distance, out service.YardEnd, out _);
            return true;

            bool SelectLane(bool far, out LaneId laneId, out float at) =>
                DepotLane(access, far, out laneId, out at) &&
                _city.Lanes.FindPath(laneId, end, RoadLaneAgents.Bus, _path, laneId == end && target < at, LanePreference.OuterLane);
        }

        private bool EnterYard(Service service)
        {
            if (!_city.Buildings.TryGet(service.Depot, out var depot) || !CampusCatalog.TryLayout(depot, out var campus) ||
                !_fleet.ParkAtPose(service.Vehicle, service.Position, service.Forward)) return false;
            service.Yard = YardPhase.Returning;
            service.GatePoint = YardGate(depot, campus, false);
            service.YardEnd = service.GatePoint + depot.Access.OutwardNormal * 4;
            service.MetricYard = CampusCatalog.HasMetricBusYard(depot);
            if (service.MetricYard)
            {
                if (!FindBay(service, depot, out service.YardEnd)) return false;
                ConfigureAisle(service, depot, service.GatePoint, service.YardEnd);
            }
            service.Docked = true;
            return true;
        }

        private static Vec3 YardFront(in BuildingEntity depot)
        {
            var axis = depot.Footprint.Axis.PerpLeft;
            return new Vec3(axis.X, 0, axis.Z);
        }

        private static void ConfigureAisle(Service service, in BuildingEntity depot, Vec3 gate, Vec3 bay)
        {
            var front = YardFront(depot);
            service.AisleGate = gate + front * (CampusCatalog.BusBayAisleZ - depot.Footprint.HalfDepth);
            float localBayZ = Vec3.Dot(bay - depot.Position, front);
            service.AisleBay = bay + front * (CampusCatalog.BusBayAisleZ - localBayZ);
            service.YardLeg = 0;
            service.CrossingYard = false;
        }

        private bool FindBay(Service service, in BuildingEntity depot, out Vec3 position)
        {
            if (_city.Buildings.TryGet(service.BayOwner, out var previous) &&
                (previous.Id == depot.Id || previous.ParentBuildingId == depot.Id) &&
                CampusCatalog.TryBusBay(previous, service.BayIndex, out position)) return true;
            if (FindLocalBay(depot, 10, out position)) return true;
            _city.Buildings.CopyIds(_yardModules);
            foreach (var id in _yardModules)
                if (_city.Buildings.TryGet(id, out var shed) && shed.ParentBuildingId == depot.Id &&
                    shed.ExtensionKind == BuildingExtensionKind.BusShed && FindLocalBay(shed, 6, out position))
                    return true;
            return false;

            bool FindLocalBay(in BuildingEntity owner, int count, out Vec3 point)
            {
                for (int bay = 0; bay < count; bay++)
                {
                    if (!CampusCatalog.TryBusBay(owner, bay, out point)) break;
                    if (BayInUse(owner.Id, bay, service)) continue;
                    service.BayOwner = owner.Id;
                    service.BayIndex = bay;
                    return true;
                }
                point = default;
                return false;
            }
        }

        private bool BayInUse(EntityId owner, int bay, Service self)
        {
            foreach (var group in _services.Values)
                foreach (var unit in group.Units)
                    if (unit != self && unit.BayOwner == owner && unit.BayIndex == bay) return true;
            foreach (var unit in _retiring)
                if (unit != self && unit.BayOwner == owner && unit.BayIndex == bay) return true;
            return false;
        }

        private bool YardOccupied(Service self)
        {
            foreach (var group in _services.Values)
                foreach (var unit in group.Units)
                    if (unit != self && unit.Depot == self.Depot && unit.CrossingYard && unit.Vehicle.IsValid) return true;
            foreach (var unit in _retiring)
                if (unit != self && unit.Depot == self.Depot && unit.CrossingYard && unit.Vehicle.IsValid) return true;
            return false;
        }

        private bool AdvanceYard(Service service, float dt)
        {
            if (!service.Vehicle.IsValid) { service.Yard = YardPhase.None; return false; }
            float remaining = dt * 6;
            if (service.MetricYard)
            {
                if (!service.CrossingYard)
                {
                    if (YardOccupied(service)) return false;
                    service.CrossingYard = true;
                }
                bool returning = service.Yard == YardPhase.Returning;
                while (service.YardLeg < 4)
                {
                    var target = service.YardLeg switch
                    {
                        0 => returning ? service.GatePoint : service.AisleBay,
                        1 => service.AisleGate,
                        2 => returning ? service.AisleBay : service.GatePoint,
                        _ => service.YardEnd
                    };
                    if (!MoveTowards(target, returning && service.YardLeg == 3)) return false;
                    service.YardLeg++;
                }
                service.CrossingYard = false;
                return true;
            }
            if (!MoveTowards(service.GatePoint)) return false;
            service.GatePoint = service.YardEnd;
            return MoveTowards(service.YardEnd);

            bool MoveTowards(Vec3 target, bool reverse = false)
            {
                var delta = target - service.Position;
                float distance = delta.Length;
                if (distance < .001f) return true;
                float step = Math.Min(remaining, distance);
                if (step <= 0) return false;
                var forward = delta / distance;
                if (new Vec2(forward.X, forward.Z).LengthSq > .01f) service.Forward = reverse ? forward * -1 : forward;
                service.Position += forward * step;
                remaining -= step;
                _fleet.MoveParkedPose(service.Vehicle, service.Position, service.Forward, step);
                return step == distance;
            }
        }

        private void EndDepotReturn(Service service, bool keepParked = false)
        {
            if (!keepParked) Despawn(service);
            service.AtDepot = keepParked;
            service.Yard = YardPhase.None;
            service.Homebound = false;
            service.Stop = 0;
            service.Direction = 1;
        }

        private bool PathHome(RoadAccessPoint access, bool far, LaneId start, float startDistance, out float endDistance) =>
            DepotLane(access, far, out var end, out endDistance) &&
            _city.Lanes.FindPath(start, end, RoadLaneAgents.Bus, _path, start == end && endDistance < startDistance, LanePreference.OuterLane);

        private bool Locate(Vec3 position, out LaneId lane, out float distance)
        {
            distance = 0;
            if (!_city.Lanes.FindNearestLane(Flat(position), RoadLaneAgents.Bus, out lane, out distance)) return false;
            if (lane.IsConnector) { lane = _city.Lanes.Connectors[lane.Index].Outgoing; distance = 0; }
            _city.Lanes.SampleLane(lane, distance, out var onLane, out _);
            return (Flat(onLane) - Flat(position)).LengthSq <= 64;
        }

        private void Track(Service service)
        {
            if (!_fleet.SampleVehiclePose(service.Vehicle, out var position, out var forward, out _)) return;
            service.Position = position;
            if (forward.LengthSq > 1e-6f) service.Forward = forward;
        }

        private void Respawn(Service service)
        {
            if (!service.Vehicle.IsValid) return;
            service.Vehicle = _fleet.SpawnParked(VehicleRole.Bus, 0, service.Position, service.Forward);
            if (service.Yard == YardPhase.Leaving)
            {
                if (_city.Buildings.TryGet(service.Depot, out var depot))
                {
                    var access = Gate(depot, true);
                    if (DepotLane(access, false, out service.DepartureLane, out service.DepartureDistance) ||
                         DepotLane(access, true, out service.DepartureLane, out service.DepartureDistance))
                        _city.Lanes.SampleLane(service.DepartureLane, service.DepartureDistance, out service.YardEnd, out _);
                    else service.Yard = YardPhase.None;
                }
                else service.Yard = YardPhase.None;
            }
            service.Docked = true;
            service.Homebound = false;
            service.DepartureDelay = 1;
            service.Payload = 0;
        }

        private void Despawn(Service service)
        {
            _fleet.Despawn(service.Vehicle);
            service.Vehicle = default;
            service.Docked = false;
            service.CrossingYard = false;
        }

        internal bool IsFreeTransit(Vec2 from, Vec2 to)
        {
            var districts = _city.Districts;
            if (districts == null) return false;
            if (districts.TryFindDistrictAt(from, out var d1) &&
                ((CityPolicy)districts.PolicyFlagsAt(d1) & CityPolicy.FreePublicTransit) != 0)
                return true;
            if (districts.TryFindDistrictAt(to, out var d2) &&
                ((CityPolicy)districts.PolicyFlagsAt(d2) & CityPolicy.FreePublicTransit) != 0)
                return true;
            return false;
        }

        private int ComputePayload(TransitModeV2 mode, Vec2 from, Vec2 to, int capacity, out int fareRevenue)
        {
            int riders = Payload(mode, from, to, capacity);
            if (mode == TransitModeV2.RailFreight)
            {
                fareRevenue = 0;
                return riders;
            }
            if (IsFreeTransit(from, to))
            {
                riders = (riders * 125 + 50) / 100;
                fareRevenue = 0;
                return riders;
            }
            fareRevenue = riders * FarePerRider(mode);
            return riders;
        }

        private int Payload(TransitModeV2 mode, Vec2 from, Vec2 to, int capacity)
        {
            bool freight = mode == TransitModeV2.RailFreight;
            int supply = Catchment(from, to, capacity, freight, true);
            return supply == 0 ? 0 : Catchment(to, from, supply, freight, false);
        }

        private int Catchment(Vec2 center, Vec2 other, int capacity, bool freight, bool origin)
        {
            const float radius = CatchmentRadius;
            _city.Buildings.QueryBuildings(new Bounds2D(center.X - radius, center.Z - radius, center.X + radius, center.Z + radius), _nearby);
            int amount = 0;
            foreach (var id in _nearby)
            {
                ref var b = ref _city.Buildings.GetSimulationRef(id);
                var position = Flat(b.Position);
                float distance = (position - center).LengthSq;
                if (!b.Access.IsValid || b.Level == 0 || distance > radius * radius ||
                    distance >= (position - other).LengthSq) continue;
                if (freight)
                {
                    if (b.Type == CellType.Industrial || !origin && b.Type == CellType.Commercial)
                        amount += b.Level * (origin ? 4 : 8);
                }
                else if (b.Type == CellType.Residential) amount += b.ResidentCount;
                else if (!origin && b.Type is CellType.Commercial or CellType.Industrial) amount += b.Level * 4;
                if (amount >= capacity) return capacity;
            }
            return amount;
        }
    }
}
