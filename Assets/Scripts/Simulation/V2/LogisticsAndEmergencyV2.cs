using System;
using System.Collections.Generic;

namespace XCity.V2
{
    internal sealed class AccessTrips
    {
        private readonly LaneGraph _graph;
        private readonly VehicleSimulationV2 _vehicles;
        private readonly List<LaneId> _candidate = new List<LaneId>(), _best = new List<LaneId>();
        internal AccessTrips(LaneGraph graph, VehicleSimulationV2 vehicles) => (_graph, _vehicles) = (graph, vehicles);

        internal float Plan(RoadAccessPoint from, RoadAccessPoint to, VehicleRole role, out float start, out float end)
        {
            start = end = 0;
            _best.Clear();
            float best = float.PositiveInfinity;
            if (!_vehicles.IsCurrent || !from.IsValid || !to.IsValid) return best;
            var mask = role == VehicleRole.Freight ? RoadLaneAgents.Freight : RoadLaneAgents.Service;
            foreach (var a in _graph.EdgeLanes)
            {
                if (a.EdgeId != from.EdgeId || (a.AllowedAgents & mask) == 0) continue;
                float s = a.Geometry.DistanceAtReference(from.Distance);
                if (s < 0) continue;
                foreach (var b in _graph.EdgeLanes)
                {
                    if (b.EdgeId != to.EdgeId || (b.AllowedAgents & mask) == 0) continue;
                    float t = b.Geometry.DistanceAtReference(to.Distance);
                    if (t < 0) continue;
                    if (!_graph.FindPath(a.Id, b.Id, mask, _candidate, a.Id == b.Id && t < s)) continue;
                    float length = t - s;
                    for (int i = 0; i < _candidate.Count - 1; i++)
                    {
                        var lane = _candidate[i];
                        length += lane.IsConnector ? _graph.Connectors[lane.Index].Curve.Length : _graph.EdgeLanes[lane.Index].Length;
                    }
                    if (length >= best) continue;
                    best = length;
                    start = s;
                    end = t;
                    _best.Clear();
                    _best.AddRange(_candidate);
                }
            }
            return best;
        }

        internal EntityId Depart(RoadAccessPoint from, RoadAccessPoint to, VehicleRole role, byte variant = 0)
        {
            return float.IsFinite(Plan(from, to, role, out float start, out float end))
                ? _vehicles.Spawn(role, _best, start, variant, end) : default;
        }

        internal bool Arrived(ref EntityId vehicle)
        {
            if (!vehicle.IsValid || !_vehicles.TryGetVehicle(vehicle, out var agent) || agent.Active) return false;
            _vehicles.Despawn(vehicle);
            vehicle = default;
            return true;
        }
    }

    public sealed class FarmShipment
    {
        public EntityId Id { get; internal set; }
        public int Units { get; internal set; }
        public int CompletedLegs { get; internal set; }
        public EntityId Truck { get; internal set; }
        public bool Delivered => CompletedLegs == 3;
        internal EntityId[] Sites;
    }

    public sealed class FarmLogisticsV2
    {
        private readonly BuildingManagerV2 _buildings;
        private readonly AccessTrips _trips;
        private readonly EntityPool<FarmShipment> _pool = new EntityPool<FarmShipment>();
        private readonly List<FarmShipment> _pending = new List<FarmShipment>();
        private readonly List<EntityId> _scan = new List<EntityId>();
        /// <summary>iPhone 11 budget for simultaneous freight trucks.</summary>
        public const int MaxTrucks = 16;
        public const int UnitsPerHarvest = 10;
        public int PendingCount => _pending.Count;
        public int DeliveredShipments { get; private set; }
        public int DeliveredUnits { get; private set; }
        public FarmLogisticsV2(BuildingManagerV2 buildings, LaneGraph graph, VehicleSimulationV2 vehicles)
        { _buildings = buildings; _trips = new AccessTrips(graph, vehicles); }

        public FarmShipment Ship(EntityId farm, EntityId warehouse, EntityId mill, EntityId market, int units)
        {
            if (units <= 0 || !Site(farm, BuildingModel.RiceFarm) || !Site(warehouse, BuildingModel.FarmWarehouse) ||
                !Site(mill, BuildingModel.RiceMill) || !Site(market, BuildingModel.Market)) return null;
            var shipment = new FarmShipment { Sites = new[] { farm, warehouse, mill, market }, Units = units };
            shipment.Id = _pool.Allocate(shipment);
            _pending.Add(shipment);
            return shipment;
        }

        /// <summary>
        /// Starts one harvest delivery (farm, warehouse, mill, market) for every rice farm that has no truck on the road yet.
        /// Uses the first reachable warehouse, mill and market. Returns how many deliveries started.
        /// </summary>
        public int DispatchHarvest()
        {
            _scan.Clear();
            _buildings.CopyIds(_scan);
            EntityId warehouse = default, mill = default, market = default;
            foreach (var id in _scan)
            {
                if (!_buildings.TryGet(id, out var b) || b.ParentBuildingId.IsValid) continue;
                if (!warehouse.IsValid && b.Model == BuildingModel.FarmWarehouse && Access(b).IsValid) warehouse = id;
                else if (!mill.IsValid && b.Model == BuildingModel.RiceMill && Access(b).IsValid) mill = id;
                else if (!market.IsValid && b.Model == BuildingModel.Market && Access(b).IsValid) market = id;
            }
            if (!warehouse.IsValid || !mill.IsValid || !market.IsValid) return 0;
            int started = 0;
            foreach (var id in _scan)
            {
                if (_pending.Count >= MaxTrucks) break;
                if (!_buildings.TryGet(id, out var b) || b.Model != BuildingModel.RiceFarm || b.Type == CellType.FarmField ||
                    b.ParentBuildingId.IsValid || HasPending(id)) continue;
                if (Ship(id, warehouse, mill, market, UnitsPerHarvest) != null) started++;
            }
            return started;
        }

        private bool HasPending(EntityId farm)
        {
            for (int i = 0; i < _pending.Count; i++)
                if (_pending[i].Sites[0] == farm) return true;
            return false;
        }

        private bool Site(EntityId id, BuildingModel model) => _buildings.TryGet(id, out var b) && b.Model == model && Access(b).IsValid;

        private RoadAccessPoint Access(in BuildingEntity b) => b.Access.IsValid ? b.Access :
            _buildings.FindNearbyRoadAccess(new Vec2(b.Position.X, b.Position.Z), 32);

        public void Step()
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                var shipment = _pending[i];
                var truck = shipment.Truck;
                if (_trips.Arrived(ref truck))
                {
                    shipment.Truck = truck;
                    if (++shipment.CompletedLegs == 3)
                    {
                        DeliveredShipments++;
                        DeliveredUnits += shipment.Units;
                        _pending.RemoveAt(i);
                        _pool.Release(shipment.Id);
                        continue;
                    }
                }
                int leg = shipment.CompletedLegs;
                if (!shipment.Truck.IsValid && _buildings.TryGet(shipment.Sites[leg], out var from) &&
                    _buildings.TryGet(shipment.Sites[leg + 1], out var to))
                    shipment.Truck = _trips.Depart(Access(from), Access(to), VehicleRole.Freight);
            }
        }
    }

    public sealed class HarborDockV2
    {
        public RoadAccessPoint Road { get; }
        public Vec3 Land { get; }
        public Vec3 Berth { get; }
        public Vec3 Offshore { get; }
        private HarborDockV2(RoadAccessPoint road, Vec3 land, Vec3 berth, Vec3 offshore) =>
            (Road, Land, Berth, Offshore) = (road, land, berth, offshore);

        public static HarborDockV2 Place(ContinuousHeightmap terrain, RoadAccessPoint road, Vec2 land, Vec2 berth, Vec2 offshore)
        {
            if (!road.IsValid || !float.IsFinite(land.LengthSq + berth.LengthSq + offshore.LengthSq) ||
                !Inside(land) || !Inside(berth) || !Inside(offshore) ||
                !terrain.IsLand(land.X, land.Z) || terrain.WaterDepth(berth.X, berth.Z) <= 0 ||
                !Navigable(terrain, berth, offshore)) return null;
            return new HarborDockV2(road, new Vec3(land.X, terrain.SampleHeight(land.X, land.Z), land.Z),
                new Vec3(berth.X, 0, berth.Z), new Vec3(offshore.X, 0, offshore.Z));

            bool Inside(Vec2 p) => p.X >= 0 && p.Z >= 0 && p.X <= terrain.WorldSize && p.Z <= terrain.WorldSize;
        }

        internal static HarborDockV2 FromTerminal(BuildingManagerV2 buildings, EntityId terminal)
        {
            if (!buildings.TryGet(terminal, out var b) || !b.Access.IsValid || !buildings.Roads.TryGetEdge(b.Access.EdgeId, out _) ||
                b.Model is not (BuildingModel.FerryTerminal or BuildingModel.Harbor or BuildingModel.Marina)) return null;
            var land = new Vec2(b.Position.X, b.Position.Z);
            var waterward = new Vec2(b.Access.OutwardNormal.X, b.Access.OutwardNormal.Z).Normalized;
            if (waterward.LengthSq == 0) return null;
            float reach = Math.Max(b.Width, b.Depth) + 20;
            for (float distance = 2; distance <= reach; distance += 2)
            {
                var berth = land + waterward * distance;
                var dock = Place(buildings.Terrain, b.Access, land, berth, berth + waterward * 6);
                if (dock != null) return dock;
            }
            return null;
        }

        internal static bool TryPlanFerry(BuildingManagerV2 buildings, IReadOnlyList<SavedId> stops, List<HarborDockV2> berths)
        {
            berths.Clear();
            if (stops == null || stops.Count < 2) return false;
            foreach (var stop in stops)
            {
                var dock = FromTerminal(buildings, stop.Value);
                if (dock == null) return false;
                if (berths.Count > 0)
                {
                    var previous = berths[berths.Count - 1].Berth;
                    if (!Navigable(buildings.Terrain, new Vec2(previous.X, previous.Z),
                        new Vec2(dock.Berth.X, dock.Berth.Z))) return false;
                }
                berths.Add(dock);
            }
            return true;
        }

        internal static bool Navigable(ContinuousHeightmap terrain, Vec2 from, Vec2 to)
        {
            float length = (to - from).Length;
            if (length <= 0) return false;
            int steps = Math.Max(1, (int)Math.Ceiling(length / (terrain.VertexSpacing * .5f)));
            for (int i = 0; i <= steps; i++)
            {
                var p = Vec2.Lerp(from, to, i / (float)steps);
                if (terrain.WaterDepth(p.X, p.Z) <= 0) return false;
            }
            return true;
        }
    }

    public sealed class FreightLogisticsV2
    {
        public sealed class Export
        {
            public int Units { get; internal set; }
            public bool Loaded { get; internal set; }
            public bool Exported { get; internal set; }
            public EntityId Train { get; internal set; }
            public Vec3 VesselPosition { get; internal set; }
            internal EntityId Factory, Truck, RailExit;
            internal RailStationAccess Station;
            internal HarborDockV2 Dock;
            public bool IsFerry { get; internal set; }
            public bool IsOnWater => Dock != null && Loaded && !Exported;
            public Vec3 VesselForward => (Destination - VesselPosition).Normalized;
            internal Vec3 Destination;
        }

        private sealed class FerryService
        {
            internal readonly List<HarborDockV2> Berths = new List<HarborDockV2>();
            internal Export Voyage;
            internal int Stop;
            internal int Direction = 1;
            internal bool Seen;
        }

        private readonly Dictionary<EntityId, FerryService> _ferries = new Dictionary<EntityId, FerryService>();
        private readonly List<HarborDockV2> _candidateBerths = new List<HarborDockV2>();
        private readonly List<EntityId> _staleFerries = new List<EntityId>();
        private TransitSystemV2 _transit;
        internal Func<HarborDockV2, HarborDockV2, int> LoadFerry;
        internal Action<int> DeliverFerry;
        private (int Routes, int Buildings, int Terrain, int Roads) _ferryVersion = (-1, -1, -1, -1);

        internal void ServeFerryRoutes(TransitSystemV2 transit) => _transit = transit;

        private void UpdateFerryRoutes()
        {
            if (_transit == null) return;
            var version = (_transit.Version, _buildings.Version, _buildings.Terrain.Version, _buildings.Roads.Version);
            if (version != _ferryVersion)
            {
                _ferryVersion = version;
                foreach (var service in _ferries.Values) service.Seen = false;
                foreach (var route in _transit.Routes)
                {
                    if (route.Mode != (int)TransitModeV2.Ferry ||
                        !HarborDockV2.TryPlanFerry(_buildings, route.Stops, _candidateBerths)) continue;
                    if (!_ferries.TryGetValue(route.Id.Value, out var service))
                    {
                        service = new FerryService();
                        _ferries.Add(route.Id.Value, service);
                    }
                    service.Seen = true;
                    bool unchanged = service.Berths.Count == _candidateBerths.Count;
                    for (int i = 0; unchanged && i < _candidateBerths.Count; i++)
                        unchanged = Vec3.DistanceSq(service.Berths[i].Berth, _candidateBerths[i].Berth) == 0;
                    if (unchanged) continue;
                    _active.Remove(service.Voyage);
                    service.Voyage = null;
                    service.Stop = 0;
                    service.Direction = 1;
                    service.Berths.Clear();
                    service.Berths.AddRange(_candidateBerths);
                }
                _staleFerries.Clear();
                foreach (var pair in _ferries)
                {
                    if (pair.Value.Seen) continue;
                    _active.Remove(pair.Value.Voyage);
                    _staleFerries.Add(pair.Key);
                }
                foreach (var id in _staleFerries) _ferries.Remove(id);
            }

            foreach (var service in _ferries.Values)
            {
                if (service.Voyage != null && !service.Voyage.Exported) continue;
                int next = service.Stop + service.Direction;
                if (next < 0 || next >= service.Berths.Count)
                {
                    service.Direction = -service.Direction;
                    next = service.Stop + service.Direction;
                }
                service.Voyage ??= new Export { IsFerry = true, Loaded = true };
                var from = service.Berths[service.Stop];
                var to = service.Berths[next];
                service.Voyage.Units = LoadFerry?.Invoke(from, to) ?? 0;
                LaunchFerry(service.Voyage, from, to);
                service.Stop = next;
            }
        }

        private readonly AccessTrips _trips;
        private readonly RailNetworkV2 _rail;
        private readonly BuildingManagerV2 _buildings;
        private readonly List<Export> _active = new List<Export>();
        public IReadOnlyList<Export> Active => _active;
        public int ExportedUnits { get; private set; }
        public FreightLogisticsV2(BuildingManagerV2 buildings, LaneGraph graph, VehicleSimulationV2 vehicles, RailNetworkV2 rail)
        { _buildings = buildings; _trips = new AccessTrips(graph, vehicles); _rail = rail; }

        public Export Ship(EntityId factory, RailStationAccess station, EntityId exit, int units)
        {
            if (!_buildings.TryGet(station.BuildingId, out var b) || b.Model != BuildingModel.RailStation || !station.Road.IsValid)
                return null;
            return Add(factory, units, new Export { Station = station, RailExit = exit });
        }

        public Export Ship(EntityId factory, HarborDockV2 dock, int units) =>
            dock == null ? null : Add(factory, units, new Export { Dock = dock, VesselPosition = dock.Berth, Destination = dock.Offshore });

        public Export SailFerry(HarborDockV2 from, HarborDockV2 to)
        {
            if (from == null || to == null || !HarborDockV2.Navigable(_buildings.Terrain,
                new Vec2(from.Berth.X, from.Berth.Z), new Vec2(to.Berth.X, to.Berth.Z))) return null;
            var ferry = new Export { IsFerry = true, Loaded = true };
            LaunchFerry(ferry, from, to);
            return ferry;
        }

        private void LaunchFerry(Export ferry, HarborDockV2 from, HarborDockV2 to)
        {
            ferry.Dock = from;
            ferry.VesselPosition = from.Berth;
            ferry.Destination = to.Berth;
            ferry.Exported = false;
            _active.Add(ferry);
        }

        private Export Add(EntityId factory, int units, Export job)
        {
            if (units <= 0 || !_buildings.TryGet(factory, out var b) || b.Type != CellType.Industrial || !b.Access.IsValid) return null;
            job.Factory = factory;
            job.Units = units;
            _active.Add(job);
            return job;
        }

        public void Step(float dt)
        {
            if (!float.IsFinite(dt) || dt <= 0) return;
            UpdateFerryRoutes();
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var job = _active[i];
                if (!job.Loaded)
                {
                    job.Loaded = _trips.Arrived(ref job.Truck);
                    if (!job.Loaded && !job.Truck.IsValid && _buildings.TryGet(job.Factory, out var b))
                        job.Truck = _trips.Depart(b.Access, job.Dock?.Road ?? job.Station.Road, VehicleRole.Freight);
                    continue;
                }
                if (job.Dock != null)
                {
                    var delta = job.Destination - job.VesselPosition;
                    float length = delta.Length, move = (job.IsFerry ? 5 : 7) * dt;
                    job.Exported = length <= move;
                    job.VesselPosition = job.Exported ? job.Destination : job.VesselPosition + delta * (move / length);
                }
                else
                {
                    if (!job.Train.IsValid) job.Train = _rail.DispatchTrain(job.Station.RailNodeId, job.RailExit, 3, 16, true);
                    job.Exported = _rail.HasArrived(job.Train);
                    if (job.Exported) _rail.RemoveTrain(job.Train);
                }
                if (job.Exported)
                {
                    if (job.IsFerry) DeliverFerry?.Invoke(job.Units);
                    else ExportedUnits += job.Units;
                    _active.RemoveAt(i);
                }
            }
        }
    }

    public enum EmergencyServiceV2 : byte { Fire, Medical, Police }

    public readonly struct HelicopterTargetV2
    {
        public readonly EntityId BuildingId;
        public readonly Vec3 Position;
        public readonly float Height;
        public Vec3 Roof => Position + new Vec3(0, Height, 0);
        public HelicopterTargetV2(in BuildingEntity building) =>
            (BuildingId, Position, Height) = (building.Id, building.Position, building.Height);
    }

    public sealed class EmergencyDispatchV2
    {
        public sealed class Response
        {
            public EntityId Station { get; internal set; }
            public EntityId Incident { get; internal set; }
            public EntityId Vehicle { get; internal set; }
            public bool OnScene => !Vehicle.IsValid && !Resolved;
            public bool Resolved { get; internal set; }
            public bool Returned { get; internal set; }
            internal float ServiceTime;
            internal EmergencyServiceV2 Service;
        }

        private readonly BuildingManagerV2 _buildings;
        private readonly AccessTrips _trips;
        private readonly List<EntityId> _ids = new List<EntityId>();
        private readonly List<Response> _active = new List<Response>();
        private readonly HashSet<EntityId> _busy = new HashSet<EntityId>();
        public int ActiveResponses => _active.Count;
        public EmergencyDispatchV2(BuildingManagerV2 buildings, LaneGraph graph, VehicleSimulationV2 vehicles)
        { _buildings = buildings; _trips = new AccessTrips(graph, vehicles); }

        public bool TryGetHelicopterTarget(EntityId id, out HelicopterTargetV2 target)
        {
            target = default;
            if (!_buildings.TryGet(id, out var b)) return false;
            target = new HelicopterTargetV2(b);
            return true;
        }

        public Response Dispatch(EmergencyServiceV2 service, EntityId incident)
        {
            if (!_buildings.TryGet(incident, out var site) || !site.Access.IsValid) return null;
            EntityId nearest = default;
            RoadAccessPoint access = default;
            float best = float.PositiveInfinity;
            _buildings.CopyIds(_ids);
            foreach (var id in _ids)
            {
                if (_busy.Contains(id) || !_buildings.TryGet(id, out var b) || !Serves(b.Model, service)) continue;
                float distance = _trips.Plan(b.Access, site.Access, VehicleRole.Emergency, out _, out _);
                if (distance >= best || !float.IsFinite(_trips.Plan(site.Access, b.Access, VehicleRole.Emergency, out _, out _))) continue;
                best = distance;
                nearest = id;
                access = b.Access;
            }
            if (!nearest.IsValid) return null;
            var vehicle = _trips.Depart(access, site.Access, VehicleRole.Emergency, (byte)service);
            if (!vehicle.IsValid) return null;
            var response = new Response { Station = nearest, Incident = incident, Vehicle = vehicle, Service = service, ServiceTime = 4 };
            _busy.Add(nearest);
            _active.Add(response);
            return response;
        }

        public void Step(float dt)
        {
            if (!float.IsFinite(dt) || dt <= 0) return;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var response = _active[i];
                var id = response.Vehicle;
                if (_trips.Arrived(ref id))
                {
                    response.Vehicle = id;
                    if (response.Resolved)
                    {
                        response.Returned = true;
                        _busy.Remove(response.Station);
                        _active.RemoveAt(i);
                        continue;
                    }
                }
                if (response.Vehicle.IsValid) continue;
                response.ServiceTime -= dt;
                if (response.ServiceTime > 0) continue;
                response.Resolved = true;
                if (_buildings.TryGet(response.Incident, out var a) && _buildings.TryGet(response.Station, out var b))
                    response.Vehicle = _trips.Depart(a.Access, b.Access, VehicleRole.Emergency, (byte)response.Service);
            }
        }

        private static bool Serves(BuildingModel model, EmergencyServiceV2 service) => service switch
        {
            EmergencyServiceV2.Fire => model is BuildingModel.FireStation or BuildingModel.FireStationSmall or BuildingModel.ProvincialFireStation,
            EmergencyServiceV2.Medical => model is BuildingModel.Clinic or BuildingModel.Hospital or BuildingModel.ProvincialHospital,
            EmergencyServiceV2.Police => model is BuildingModel.PolicePost or BuildingModel.PoliceStation or BuildingModel.ProvincialPolice,
            _ => false
        };
    }

    public struct AudioSourcesV2
    {
        public float Roads, Traffic, Industrial, Commercial, Greenery, Residential, RiverMeters, SeaMeters;
        internal AmbienceSample ForMix(float hour, float height, float rain) => new AmbienceSample
        {
            Active = true,
            Hour = hour,
            Height = height,
            Rain = rain,
            Traffic = Math.Min(1, Traffic + Roads * .15f),
            Commercial = Math.Min(1, Commercial + Industrial * .5f),
            Greenery = Greenery,
            Residential = Residential,
            RiverMeters = RiverMeters,
            SeaMeters = SeaMeters
        };
    }

    public sealed class AudioSamplerV2 : IDisposable
    {
        private readonly RoadNetworkV2 _roads;
        private readonly BuildingManagerV2 _buildings;
        private readonly SpatialHash2D _sites, _traffic;
        private readonly List<EntityId> _hits = new List<EntityId>(), _vehicles = new List<EntityId>();

        public AudioSamplerV2(RoadNetworkV2 roads, BuildingManagerV2 buildings)
        {
            _roads = roads;
            _buildings = buildings;
            _sites = new SpatialHash2D(roads.WorldSize, 16);
            _traffic = new SpatialHash2D(roads.WorldSize, 16);
            buildings.CopyIds(_hits);
            foreach (var id in _hits) BuildingChanged(id);
            buildings.BuildingChanged += BuildingChanged;
        }

        private static Bounds2D Point(Vec3 p) => new Bounds2D(p.X, p.Z, p.X, p.Z);
        private void BuildingChanged(EntityId id)
        {
            _sites.Remove(id);
            if (_buildings.TryGetAudioSource(id, out var position, out _, out _)) _sites.Insert(id, Point(position));
        }

        public void SyncVehicles(VehicleSimulationV2 vehicles)
        {
            foreach (var id in _vehicles) _traffic.Remove(id);
            _vehicles.Clear();
            for (int i = 0; i < vehicles.Count; i++)
            {
                var agent = vehicles.GetVehicle(i);
                if (agent.Active && vehicles.SampleVehiclePose(agent.Id, out var p, out _, out _))
                {
                    _traffic.Insert(agent.Id, Point(p));
                    _vehicles.Add(agent.Id);
                }
            }
        }

        public AudioSourcesV2 Sample(Vec2 camTarget, float radius)
        {
            var sample = new AudioSourcesV2 { RiverMeters = 200, SeaMeters = 200 };
            if (!float.IsFinite(camTarget.LengthSq) || !float.IsFinite(radius) || radius <= 0) return sample;
            _roads.QueryEdgesInRadius(camTarget, radius, _hits);
            foreach (var id in _hits)
            {
                if (!_roads.TryGetEdge(id, out var edge) || edge.Elevation == RoadElevationMode.Tunnel) continue;
                edge.Curve.ClosestPoint(camTarget, out _, out float d);
                sample.Roads += Weight(d, radius);
            }
            _traffic.QueryRadius(camTarget, radius, _hits);
            sample.Traffic = Math.Min(1, _hits.Count * .15f);
            _sites.QueryRadius(camTarget, radius, _hits);
            foreach (var id in _hits)
            {
                if (!_buildings.TryGetAudioSource(id, out var position, out var type, out bool park)) continue;
                float w = Weight(Vec2.DistanceSq(camTarget, new Vec2(position.X, position.Z)), radius);
                if (type == CellType.Industrial) sample.Industrial += w;
                if (type == CellType.Commercial) sample.Commercial += w;
                if (type == CellType.Residential) sample.Residential += w;
                if (park) sample.Greenery += w;
            }
            var terrain = _buildings.Terrain;
            float spacing = terrain.VertexSpacing;
            int max = terrain.VertexResolution - 1;
            int x0 = Math.Max(0, (int)Math.Ceiling((camTarget.X - radius) / spacing));
            int x1 = Math.Min(max, (int)Math.Floor((camTarget.X + radius) / spacing));
            int z0 = Math.Max(0, (int)Math.Ceiling((camTarget.Z - radius) / spacing));
            int z1 = Math.Min(max, (int)Math.Floor((camTarget.Z + radius) / spacing));
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    float d = Vec2.DistanceSq(camTarget, new Vec2(x * spacing, z * spacing));
                    if (d > radius * radius || terrain.WaterDepth(x * spacing, z * spacing) <= 0) continue;
                    if (terrain.VertexWaterKind(x * terrain.VertexResolution + z) == WaterKind.Sea)
                        sample.SeaMeters = Math.Min(sample.SeaMeters, MathF.Sqrt(d));
                    else sample.RiverMeters = Math.Min(sample.RiverMeters, MathF.Sqrt(d));
                }
            return sample;
        }

        private static float Weight(float distanceSq, float radius) => Math.Max(0, 1 - MathF.Sqrt(distanceSq) / radius);
        public void Dispose() => _buildings.BuildingChanged -= BuildingChanged;
    }
}
