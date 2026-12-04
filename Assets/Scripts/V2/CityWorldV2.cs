using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity.V2
{
    internal sealed class CityWorldV2 : IDisposable
    {
        private readonly Transform _root;
        private readonly Material _surface, _glow, _fresh;
        private readonly RoadRibbonRenderer _roads;
        internal CityOverlayMode Overlay { get; set; }
        private readonly CityInfoOverlayV2 _info;
        private readonly ZoneStripOverlayV2 _zones;
        private readonly IndustrialSmokeSystem _smoke;
        private float _visualStep;
        private VehicleRendererV2 _vehicles;
        private TrafficLightRendererV2 _lights;
        private CitizenRendererV2 _citizens;
        private RailAndLogisticsRendererV2 _rail;
        private TrafficSignalSystemV2 _signals;
        private VehicleSimulationV2 _fleet;
        private CitizenSimulationV2 _walkers;
        private FarmLogisticsV2 _farm;
        private float _farmDispatch;
        internal FarmLogisticsV2 Farm => _farm;
        internal LogisticsReportV2 Logistics => LogisticsReportV2.Capture(_farm, _freight, _emergency);
        private FreightLogisticsV2 _freight;
        private EmergencyDispatchV2 _emergency;
        private readonly AudioSamplerV2 _audio;
        private readonly List<EntityId> _hits = new List<EntityId>();
        private readonly Stack<System.Func<bool>> _terrainUndo = new Stack<System.Func<bool>>();
        private float _remainder;
        private float _audioTimer;
        internal RestoredCityV2 City { get; }
        internal bool CanUndoTerrain => _terrainUndo.Count != 0;
        internal float TickRemainder => _remainder;

        internal int FleetRevision { get; private set; }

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

        internal CityWorldV2(RestoredCityV2 city, Transform parent, Material surface, Material water)
        {
            City = city;
            _surface = surface;
            _remainder = city.Clock.TickRemainder;
            _root = new GameObject("Continuous city").transform;
            _root.SetParent(parent, false);
            _glow = new Material(Resources.Load<Shader>("XCityGlow"));
            _fresh = new Material(water);
            _fresh.SetFloat("_XCityFreshWater", 1);
            _roads = new RoadRibbonRenderer(_root, city.Roads, city.Terrain, surface, _glow, water, _fresh, buildings: city.Buildings);
            _info = new CityInfoOverlayV2(_root, city);
            _zones = new ZoneStripOverlayV2(city.Zones, _root);
            _smoke = new IndustrialSmokeSystem(city.Buildings, _root);
            _audio = new AudioSamplerV2(city.Roads, city.Buildings);
            RebuildAgents();
        }

        private void RebuildAgents()
        {
            FleetRevision++;
            _vehicles?.Dispose();
            _citizens?.Dispose();
            _lights?.Dispose();
            _rail?.Dispose();
            City.Lanes.Build(City.Roads, City.Terrain);
            _signals = new TrafficSignalSystemV2(City.Roads, City.Lanes);
            _fleet = new VehicleSimulationV2(City.Roads, City.Lanes, _signals);
            _walkers = new CitizenSimulationV2(City.Lanes, _signals);
            _farm = new FarmLogisticsV2(City.Buildings, City.Lanes, _fleet);
            _freight = new FreightLogisticsV2(City.Buildings, City.Lanes, _fleet, City.Rails);
            _freight.ServeFerryRoutes(City.Transit);
            _emergency = new EmergencyDispatchV2(City.Buildings, City.Lanes, _fleet);
            _vehicles = new VehicleRendererV2(_fleet, _root);
            _citizens = new CitizenRendererV2(_root, _walkers, _surface);
            _lights = new TrafficLightRendererV2(City.Roads, City.Lanes, _signals, _root);
            _rail = new RailAndLogisticsRendererV2(_root, City.Rails, _surface, _freight);
            int cursor = 0;
            _transitVersion = City.Transit.Version;
            SpawnTransitV2();
            foreach (var edge in City.Lanes.Sidewalks.Edges)
            {
                if (edge.IsCrosswalk || edge.IsFillet || edge.Length < 8 || cursor >= 48) continue;
                _walkers.Spawn(edge.From, edge.To, (byte)(cursor++ % 18));
            }
            if (City.Rails.Trains.Count != 0) return;
            foreach (var edgeId in City.Rails.Edges)
                if (City.Rails.TryGetEdge(edgeId, out var rail) && rail.Curve.Length > 55)
                    City.Rails.DispatchTrain(rail.Start, rail.End, 4, 12, true);
        }

        private const int BusesPerRoute = 2, MaxTransitTrains = 16;
        private int _transitVersion = -1;
        private readonly List<LaneId> _transitPath = new List<LaneId>();
        private readonly Dictionary<int, EntityId> _routeTrains = new Dictionary<int, EntityId>();
        private readonly List<int> _staleRouteTrains = new List<int>();

        // Buses follow road lanes between consecutive stops; rail modes dispatch one train between the end stations.
        private void SpawnTransitV2()
        {
            var transit = City.Transit;
            _staleRouteTrains.Clear();
            foreach (var pair in _routeTrains)
            {
                bool live = false;
                foreach (var route in transit.Routes) live |= route.Id.Index == pair.Key;
                if (!live) { City.Rails.RemoveTrain(pair.Value); _staleRouteTrains.Add(pair.Key); }
            }
            foreach (int key in _staleRouteTrains) _routeTrains.Remove(key);
            int trains = _routeTrains.Count;
            foreach (var route in transit.Routes)
            {
                if (route.Stops == null || route.Stops.Length < 2) continue;
                var mode = (TransitModeV2)route.Mode;
                if (mode == TransitModeV2.Bus)
                {
                    for (int i = 0; i < BusesPerRoute && i < route.Stops.Length - 1; i++)
                    {
                        if (!transit.TryGetStop(route.Stops[i], out var from) ||
                            !transit.TryGetStop(route.Stops[i + 1], out var stop) ||
                            !City.Lanes.TryFindBusStopLane(from, out var start, out float startDistance) ||
                            !City.Lanes.TryFindBusStopLane(stop, out var end, out float endDistance) ||
                            !City.Lanes.FindPath(start, end, RoadLaneAgents.Bus, _transitPath,
                                start == end && endDistance < startDistance)) continue;
                        var bus = _fleet.Spawn(VehicleRole.Bus, _transitPath, startDistance);
                        if (bus.IsValid) _fleet.SetBusStop(bus, new BusStopV2(stop.EdgeId.Value, stop.Distance, stop.Side), 4);
                    }
                }
                else if (mode != TransitModeV2.Ferry && trains < MaxTransitTrains)
                {
                    var first = route.Stops[0].Value;
                    var last = route.Stops[route.Stops.Length - 1].Value;
                    var a = City.StationNode(first);
                    var b = City.StationNode(last);
                    if (!a.IsValid || !b.IsValid) continue;
                    bool freight = mode == TransitModeV2.RailFreight;
                    int cars = freight ? transit.FreightCars(first, last) : mode == TransitModeV2.Metro ? 3 : 4;
                    if (_routeTrains.TryGetValue(route.Id.Index, out var running) && Contains(City.Rails.Trains, running)) continue;
                    var train = City.Rails.DispatchTrain(a, b, cars, freight ? 10 : 14, freight);
                    if (!train.IsValid) continue;
                    _routeTrains[route.Id.Index] = train;
                    trains++;
                }
            }
        }

        private static bool Contains(IReadOnlyList<EntityId> ids, EntityId id)
        {
            for (int i = 0; i < ids.Count; i++) if (ids[i] == id) return true;
            return false;
        }

        internal void Step(float dt)
        {
            _visualStep = dt;
            if (!_signals.IsCurrent || _transitVersion != City.Transit.Version) RebuildAgents();
            if (dt <= 0) return;
            _signals.Step(dt);
            _walkers.Step(dt);
            _fleet.Step(dt);
            City.Rails.StepTrains(dt);
            _farm.Step();
            _farmDispatch += dt;
            if (_farmDispatch >= GameClock.TickSeconds * 4)
            {
                _farmDispatch = 0;
                _farm.DispatchHarvest();
            }
            _freight.Step(dt);
            _emergency.Step(dt);
            _remainder += dt;
            while (_remainder >= GameClock.TickSeconds)
            {
                _remainder -= GameClock.TickSeconds;
                City.Economy.Tick();
            }
        }

        internal void Draw(Camera camera, Vector3 target, bool zoning)
        {
            _info.Draw(Overlay, target);
            _smoke.Update(_visualStep, target);
            _visualStep = 0;
            _roads.Refresh(camera, 8);
            _zones.SetVisible(zoning);
            if (zoning) _zones.Update(new Bounds2D(target.x - 240, target.z - 240, target.x + 240, target.z + 240));
            _vehicles.Update();
            _lights.Update();
            _citizens.UpdateMesh();
            _rail.Refresh();
        }

        internal AudioSourcesV2 SampleAudio(Vector3 target)
        {
            _audioTimer -= Time.unscaledDeltaTime;
            if (_audioTimer <= 0) { _audio.SyncVehicles(_fleet); _audioTimer = .25f; }
            return _audio.Sample(new Vec2(target.x, target.z), 145);
        }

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

        internal bool FindRoad(Vec2 point, out RoadEdge road)
        {
            road = default;
            float closest = float.PositiveInfinity;
            City.Roads.QueryEdgesInRadius(point, 10, _hits);
            foreach (var id in _hits)
            {
                if (!City.Roads.TryGetEdge(id, out var edge) || edge.Elevation == RoadElevationMode.Tunnel) continue;
                edge.Curve.ClosestPoint(point, out _, out float squared);
                float width = RoadProfile.Get(edge.Kind).HalfWidth;
                if (squared > width * width || squared >= closest) continue;
                road = edge;
                closest = squared;
            }
            return road.Id.IsValid;
        }

        internal bool FindZone(Vec2 point, out ZoneSlot zone)
        {
            City.Zones.QuerySlots(new Bounds2D(point.X, point.Z, point.X, point.Z), _hits);
            foreach (var id in _hits)
                if (City.Zones.TryGetSlot(id, out zone) && !zone.Blocked && zone.Footprint.ContainsPoint(point)) return true;
            zone = default;
            return false;
        }

        internal void Terraform(Vec2 center, float radius, BuildTool tool, float target) =>
            Terraform(new[] { center }, radius, tool, target);

        internal void Terraform(IReadOnlyList<Vec2> centers, float radius, BuildTool tool, float target)
        {
            var terrain = City.Terrain;
            var edits = new List<HeightEdit>();
            float spacing = terrain.VertexSpacing;
            int max = terrain.VertexResolution - 1;
            var weights = new Dictionary<int, float>();
            foreach (var center in centers)
            {
                for (int x = Mathf.Max(0, Mathf.CeilToInt((center.X - radius) / spacing)); x <= Mathf.Min(max, (center.X + radius) / spacing); x++)
                for (int z = Mathf.Max(0, Mathf.CeilToInt((center.Z - radius) / spacing)); z <= Mathf.Min(max, (center.Z + radius) / spacing); z++)
                {
                    int index = x * terrain.VertexResolution + z;
                    float strength = 1 - (new Vec2(x * spacing, z * spacing) - center).Length / radius;
                    if (strength > 0 && (!weights.TryGetValue(index, out float previous) || strength > previous))
                        weights[index] = strength;
                }
            }

            foreach (var pair in weights)
            {
                var p = new Vec2(pair.Key / terrain.VertexResolution * spacing, pair.Key % terrain.VertexResolution * spacing);
                float strength = pair.Value;
                float old = terrain.SampleHeight(p.X, p.Z);
                float height = tool switch
                {
                    BuildTool.RaiseTerrain => old + strength,
                    BuildTool.LowerTerrain => old - strength,
                    BuildTool.SoftenTerrain => Mathf.Lerp(old, .25f * (terrain.SampleHeight(p.X - spacing, p.Z) +
                        terrain.SampleHeight(p.X + spacing, p.Z) + terrain.SampleHeight(p.X, p.Z - spacing) +
                        terrain.SampleHeight(p.X, p.Z + spacing)), strength),
                    _ => Mathf.Lerp(old, target, strength)
                };
                if (height != old) edits.Add(new HeightEdit(pair.Key, old, height));
            }
            if (edits.Count == 0) return;
            var patch = new TerrainPatchDiff(edits);
            patch.Apply(terrain);
            _terrainUndo.Push(() => { patch.Revert(terrain); return true; });
            City.Zones.ResolveOverlaps();
        }

        internal bool RemoveBuilding(EntityId id)
        {
            if (!City.Buildings.TryGet(id, out var building)) return false;
            if (building.Model != BuildingModel.RailStation) return City.Buildings.RemoveBuilding(id);
            if (!City.RemoveStation(id, out var undo)) return false;
            _terrainUndo.Push(undo);
            return true;
        }

        internal bool PlaceBuilding(BuildingModel model, Vec2 point)
        {
            if (!City.Buildings.TryPlaceManual(model, point, 0, 1, out var command)) return false;
            if (model == BuildingModel.RailStation) _terrainUndo.Push(command.Undo);
            return true;
        }

        internal bool UndoTerrain()
        {
            if (_terrainUndo.Count == 0) return false;
            if (!_terrainUndo.Pop()()) return false;
            City.Zones.ResolveOverlaps();
            return true;
        }

        internal static Vec2 Flat(Vec3 p) => new Vec2(p.X, p.Z);

        public void Dispose()
        {
            _vehicles?.Dispose(); _citizens?.Dispose(); _lights?.Dispose(); _rail?.Dispose();
            _info.Dispose();
            _zones.Dispose();
            _smoke.Dispose();
            _roads.Dispose();
            _audio.Dispose();
            UnityEngine.Object.Destroy(_root.gameObject);
            UnityEngine.Object.Destroy(_glow);
            UnityEngine.Object.Destroy(_fresh);
        }
    }
}
