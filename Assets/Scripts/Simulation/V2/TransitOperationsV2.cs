using System;
using System.Collections.Generic;

namespace XCity.V2
{
    internal sealed class TransitOperationsV2
    {
        private sealed class Service
        {
            internal SavedTransitRoute Route;
            internal EntityId Vehicle;
            internal int Stop, Next, Payload;
            internal int Direction = 1;
            internal float DepartureDelay;
            // Buses: the depot that owns the route's bus, whether the bus waits parked between legs, and where it is.
            internal EntityId Depot;
            internal bool Docked, Homebound;
            internal Vec3 Position, Forward = new Vec3(1, 0, 0);
        }

        private const float CatchmentRadius = 100, StopDwellSeconds = 8, StopOvershoot = 10;
        private readonly RestoredCityV2 _city;
        private readonly Dictionary<EntityId, Service> _services = new Dictionary<EntityId, Service>();
        private readonly List<EntityId> _nearby = new List<EntityId>();
        private readonly List<EntityId> _removed = new List<EntityId>();
        private readonly List<Service> _retiring = new List<Service>();
        private readonly List<EntityId> _depots = new List<EntityId>();
        private readonly List<LaneId> _path = new List<LaneId>();
        private readonly int[] _delivered = new int[5];
        private VehicleSimulationV2 _fleet;
        private int _version = -1;

        internal TransitOperationsV2(RestoredCityV2 city) => _city = city;

        internal int Delivered(TransitModeV2 mode) => _delivered[(int)mode];

        // A road edit rebuilds the fleet: each bus reappears parked where it was and carries on from the nearest lane.
        internal void BindFleet(VehicleSimulationV2 fleet, FreightLogisticsV2 freight)
        {
            _fleet = fleet;
            foreach (var service in _services.Values)
                if (service.Route.Mode == (int)TransitModeV2.Bus) Respawn(service);
            for (int i = _retiring.Count - 1; i >= 0; i--)
            {
                Respawn(_retiring[i]);
                if (!_retiring[i].Vehicle.IsValid) _retiring.RemoveAt(i);
            }
            freight.ServeFerryRoutes(_city.Transit);
            freight.LoadFerry = (from, to) => Payload(TransitModeV2.Ferry, Flat(from.Land), Flat(to.Land), 60);
            freight.DeliverFerry = units => _delivered[(int)TransitModeV2.Ferry] += units;
        }

        internal bool HasDepot(EntityId route) => _services.TryGetValue(route, out var service) && service.Depot.IsValid;

        internal int DepotRoutes(EntityId depot)
        {
            int count = 0;
            foreach (var service in _services.Values) if (service.Depot == depot) count++;
            return count;
        }

        internal void Step(float dt)
        {
            if (_version != _city.Transit.Version) SyncRoutes();
            for (int i = _retiring.Count - 1; i >= 0; i--)
                if (!StepRetiring(_retiring[i])) _retiring.RemoveAt(i);
            foreach (var service in _services.Values)
            {
                var mode = (TransitModeV2)service.Route.Mode;
                if (mode == TransitModeV2.Bus)
                {
                    StepBus(service, dt);
                    continue;
                }
                if (service.Vehicle.IsValid)
                {
                    if (_city.Rails.HasTrain(service.Vehicle))
                    {
                        if (!_city.Rails.HasArrived(service.Vehicle)) continue;
                        _city.Rails.RemoveTrain(service.Vehicle);
                        _delivered[(int)mode] += service.Payload;
                    }
                    service.Vehicle = default;
                    service.Stop = service.Next;
                    service.DepartureDelay = 8;
                }
                service.DepartureDelay -= dt;
                if (service.DepartureDelay <= 0) Depart(service, mode);
            }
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
                if (pair.Value.Route.Mode == (int)TransitModeV2.Bus)
                {
                    if (pair.Value.Vehicle.IsValid) _retiring.Add(pair.Value);
                }
                else _city.Rails.RemoveTrain(pair.Value.Vehicle);
                _removed.Add(pair.Key);
            }
            foreach (var id in _removed) _services.Remove(id);
            foreach (var route in _city.Transit.Routes)
                if (route.Stops?.Length >= 2 && route.Mode != (int)TransitModeV2.Ferry &&
                    !_services.ContainsKey(route.Id.Value))
                    _services.Add(route.Id.Value, new Service { Route = route });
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
                // A new bus leaves its depot for the route's current stop first; without a depot it starts at the stop.
                if (!service.Vehicle.IsValid && AssignDepot(service) && _city.Buildings.TryGet(service.Depot, out var depot) &&
                    LeaveDepot(service, depot.Access, a))
                {
                    service.Next = service.Stop;
                    service.Payload = 0;
                    return;
                }
                LaneId start;
                float startDistance;
                if (service.Vehicle.IsValid)
                {
                    if (!Locate(service.Position, out start, out startDistance)) { Despawn(service); return; }
                }
                else if (!_city.Lanes.TryFindBusStopLane(a, out start, out startDistance)) return;
                if (!DriveBus(service, start, startDistance, b)) return;
                service.Payload = Payload(mode, Flat(edgeA.Curve.Evaluate(edgeA.Curve.ParameterAtDistance(a.Distance))),
                    Flat(edgeB.Curve.Evaluate(edgeB.Curve.ParameterAtDistance(b.Distance))), 40);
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
                service.Payload = Payload(mode, Flat(origin.Position), Flat(destination.Position), cars * (freight ? 8 : 40));
        }

        private static Vec2 Flat(Vec3 p) => new Vec2(p.X, p.Z);

        private void StepBus(Service service, float dt)
        {
            if (service.Vehicle.IsValid && !_fleet.TryGetVehicle(service.Vehicle, out _)) service.Vehicle = default;
            if (service.Vehicle.IsValid && !service.Docked)
            {
                _fleet.TryGetVehicle(service.Vehicle, out var bus);
                Track(service);
                if (bus.DwellTimer > 0 && service.Payload > 0)
                {
                    _delivered[(int)TransitModeV2.Bus] += service.Payload;
                    service.Payload = 0;
                    service.Stop = service.Next;
                }
                if (bus.Active && !bus.Parked) return;
                // End of the leg, just past the stop: wait there, parked, for the next departure.
                _fleet.ParkAtPose(service.Vehicle, service.Position, service.Forward);
                service.Docked = true;
                service.Stop = service.Next;
                service.DepartureDelay = StopDwellSeconds;
                return;
            }
            service.DepartureDelay -= dt;
            if (service.DepartureDelay <= 0) Depart(service, TransitModeV2.Bus);
        }

        // Routes the service's bus (spawning one if it has none) from a lane position to just past a stop.
        private bool DriveBus(Service service, LaneId start, float startDistance, SavedBusStop stop)
        {
            if (!_city.Lanes.TryFindBusStopLane(stop, out var end, out float endDistance)) return false;
            float destination = Math.Min(endDistance + StopOvershoot, _city.Lanes.EdgeLanes[end.Index].Length);
            if (!_city.Lanes.FindPath(start, end, RoadLaneAgents.Bus, _path, start == end && destination < startDistance)) return false;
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

        private bool StepRetiring(Service service)
        {
            if (!_fleet.TryGetVehicle(service.Vehicle, out var bus)) return false;
            if (!service.Docked)
            {
                Track(service);
                if (bus.Active && !bus.Parked) return true;
                if (service.Homebound) { Despawn(service); return false; }
            }
            if (!_city.Buildings.TryGet(service.Depot, out _)) AssignDepot(service, ignoreRoom: true);
            if (_city.Buildings.TryGet(service.Depot, out var depot) && Locate(service.Position, out var start, out float s) &&
                (PathHome(depot.Access, false, start, s, out float endDistance) || PathHome(depot.Access, true, start, s, out endDistance)) &&
                (service.Docked ? _fleet.UnparkAndRoute(service.Vehicle, _path, s, endDistance) : Reroute(service, s, endDistance)))
            {
                service.Docked = false;
                service.Homebound = true;
                return true;
            }
            // shortcut: no depot or no route to one, so the bus ends its service where it stands.
            Despawn(service);
            return false;
        }

        private bool Reroute(Service service, float start, float end)
        {
            _fleet.ParkAtPose(service.Vehicle, service.Position, service.Forward);
            return _fleet.UnparkAndRoute(service.Vehicle, _path, start, end);
        }

        // The nearest depot with room for one more route; with ignoreRoom, any depot (a bus going home).
        private bool AssignDepot(Service service, bool ignoreRoom = false)
        {
            if (_city.Buildings.TryGet(service.Depot, out _)) return true;
            service.Depot = default;
            if (!_city.Transit.TryGetStop(service.Route.Stops[0], out var first) ||
                !_city.Roads.TryGetEdge(first.EdgeId.Value, out var edge)) return false;
            service.Depot = NearestDepot(Flat(edge.Curve.Evaluate(edge.Curve.ParameterAtDistance(first.Distance))), ignoreRoom);
            return service.Depot.IsValid;
        }

        // False when a new bus route would have no depot with a free bay; its buses then start and end at the stops.
        internal bool DepotHasRoom() => NearestDepot(default, false).IsValid;

        private EntityId NearestDepot(Vec2 origin, bool ignoreRoom)
        {
            EntityId nearest = default;
            float best = float.PositiveInfinity;
            _city.Buildings.CopyIds(_depots);
            foreach (var id in _depots)
            {
                if (!_city.Buildings.TryGet(id, out var b) || b.Model != BuildingModel.BusDepot || b.ParentBuildingId.IsValid ||
                    !b.Access.IsValid || !ignoreRoom && DepotRoutes(id) >= _city.Buildings.MaxVehicles(id)) continue;
                float d = (Flat(b.Position) - origin).LengthSq;
                if (d < best) { best = d; nearest = id; }
            }
            return nearest;
        }

        // The depot gate's own side first; on a dead-end street without a turn the far side is the only way out or in.
        private bool DepotLane(RoadAccessPoint access, bool far, out LaneId lane, out float distance)
        {
            if (far) access.Side = (sbyte)-access.Side;
            return _city.Lanes.TryFindAccessLane(access, RoadLaneAgents.Bus, out lane, out distance);
        }

        private bool LeaveDepot(Service service, RoadAccessPoint access, SavedBusStop stop) =>
            DepotLane(access, false, out var lane, out float distance) && DriveBus(service, lane, distance, stop) ||
            DepotLane(access, true, out lane, out distance) && DriveBus(service, lane, distance, stop);

        private bool PathHome(RoadAccessPoint access, bool far, LaneId start, float startDistance, out float endDistance) =>
            DepotLane(access, far, out var end, out endDistance) &&
            _city.Lanes.FindPath(start, end, RoadLaneAgents.Bus, _path, start == end && endDistance < startDistance);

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
            service.Docked = true;
            service.DepartureDelay = 1;
            service.Payload = 0;
        }

        private void Despawn(Service service)
        {
            _fleet.Despawn(service.Vehicle);
            service.Vehicle = default;
            service.Docked = false;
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
