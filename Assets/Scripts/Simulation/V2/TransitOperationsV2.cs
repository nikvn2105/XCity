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
        }

        private const float CatchmentRadius = 100;
        private readonly RestoredCityV2 _city;
        private readonly Dictionary<EntityId, Service> _services = new Dictionary<EntityId, Service>();
        private readonly List<EntityId> _nearby = new List<EntityId>();
        private readonly List<EntityId> _removed = new List<EntityId>();
        private readonly List<LaneId> _path = new List<LaneId>();
        private readonly int[] _delivered = new int[5];
        private VehicleSimulationV2 _fleet;
        private int _version = -1;

        internal TransitOperationsV2(RestoredCityV2 city) => _city = city;

        internal int Delivered(TransitModeV2 mode) => _delivered[(int)mode];

        internal void BindFleet(VehicleSimulationV2 fleet, FreightLogisticsV2 freight)
        {
            _fleet = fleet;
            foreach (var service in _services.Values)
                if (service.Route.Mode == (int)TransitModeV2.Bus) service.Vehicle = default;
            freight.ServeFerryRoutes(_city.Transit);
            freight.LoadFerry = (from, to) => Payload(TransitModeV2.Ferry, Flat(from.Land), Flat(to.Land), 60);
            freight.DeliverFerry = units => _delivered[(int)TransitModeV2.Ferry] += units;
        }

        internal void Step(float dt)
        {
            if (_version != _city.Transit.Version) SyncRoutes();
            foreach (var service in _services.Values)
            {
                var mode = (TransitModeV2)service.Route.Mode;
                if (service.Vehicle.IsValid)
                {
                    if (mode == TransitModeV2.Bus)
                    {
                        if (_fleet.TryGetVehicle(service.Vehicle, out var bus))
                        {
                            if (bus.DwellTimer <= 0 && bus.Active) continue;
                            if (bus.DwellTimer > 0 && service.Payload > 0)
                            {
                                _delivered[(int)mode] += service.Payload;
                                service.Payload = 0;
                                service.Stop = service.Next;
                            }
                            if (bus.Active) continue;
                            _fleet.Despawn(service.Vehicle);
                        }
                    }
                    else
                    {
                        if (_city.Rails.HasTrain(service.Vehicle))
                        {
                            if (!_city.Rails.HasArrived(service.Vehicle)) continue;
                            _city.Rails.RemoveTrain(service.Vehicle);
                            _delivered[(int)mode] += service.Payload;
                        }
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
                if (pair.Value.Route.Mode == (int)TransitModeV2.Bus) _fleet.Despawn(pair.Value.Vehicle);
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
                    !_city.Lanes.TryFindBusStopLane(a, out var start, out float startDistance) ||
                    !_city.Lanes.TryFindBusStopLane(b, out var end, out float endDistance) ||
                    !_city.Roads.TryGetEdge(a.EdgeId.Value, out var edgeA) ||
                    !_city.Roads.TryGetEdge(b.EdgeId.Value, out var edgeB) ||
                    !_city.Lanes.FindPath(start, end, RoadLaneAgents.Bus, _path, start == end && endDistance < startDistance)) return;
                var id = _fleet.Spawn(VehicleRole.Bus, _path, startDistance);
                if (!id.IsValid) return;
                if (!_fleet.SetBusStop(id, new BusStopV2(b.EdgeId.Value, b.Distance, b.Side), 4))
                {
                    _fleet.Despawn(id);
                    return;
                }
                service.Vehicle = id;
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
