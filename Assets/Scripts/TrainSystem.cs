using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed class TrainSystem : IDisposable
    {
        private const int SamplesPerTrackTile = 12;

        private sealed class Consist
        {
            internal readonly RailPath Path;
            internal readonly bool Freight;
            internal readonly RailRoute Route;
            internal readonly Transform[] Containers;
            internal readonly RailEngine Engine;
            internal readonly byte Wagons, Slot;
            internal readonly bool ThroughStart, ThroughEnd;
            internal float FirstSample;
            internal float[] Distances;
            internal int CurrentStop;
            internal readonly GameObject Root;
            internal readonly Transform[] Cars;
            internal readonly List<int> Crossings = new List<int>();
            internal float Position, Dwell;
            internal bool AtStop = true, WagonContainerCarried;
            internal int VisibleLoad = -1;
            internal int NextStop = 1, Direction = 1;

            internal Consist(RailRoute route, byte slot, GameObject root, bool managed, bool throughStart, bool throughEnd)
            {
                Route = route;
                Slot = slot;
                Path = slot == 0 ? route.Path : route.SecondPath;
                Freight = route.Freight;
                Root = root;
                Engine = slot == 0 ? route.Engine : route.SecondEngine;
                Wagons = slot == 0 ? route.Wagons : route.SecondWagons;
                ThroughStart = throughStart;
                ThroughEnd = throughEnd;
                int count = Engine == RailEngine.Legacy ? route.Freight ? 5 : 4 : Wagons + 1;
                Cars = new Transform[count];
                Containers = managed ? new Transform[CitySimulation.RailTrainCapacity(Engine, Wagons, Freight)] : null;
                if (slot != 0)
                {
                    CurrentStop = Path.StopPositions.Length - 1;
                    NextStop = CurrentStop - 1;
                    Direction = -1;
                }
                Position = Path.StopPositions[CurrentStop];
                Dwell = 1f;
            }
        }

        private readonly CitySimulation _city;
        private readonly float _size;
        private readonly Material _material;
        private readonly Transform _parent;
        private readonly List<Consist> _trains = new List<Consist>();
        private readonly Dictionary<(int Route, byte Slot), Consist> _existing = new Dictionary<(int, byte), Consist>();
        private readonly Mesh[] _models = new Mesh[11];
        private readonly Mesh[] _containerModels = new Mesh[4];
        private readonly RailCargoTrucks _cargoTrucks;
        private readonly RailYardForklifts _forklifts;
        private int _version = -1;
        private Consist _crossingTrain;

        internal TrainSystem(CitySimulation city, float size, Material material, Transform parent)
        {
            _city = city;
            _size = size;
            _material = material;
            _parent = parent;
            _cargoTrucks = new RailCargoTrucks(city, size, material, parent);
            _forklifts = new RailYardForklifts(city, size, material, parent);
        }

        internal bool TryPreviewForklift(int station, bool loading, out Vector3 position) =>
            _forklifts.TryCarrying(station, loading, out position);

        internal bool TryPreviewRailPair(int route, out Vector3 center)
        {
            center = default;
            if (!_existing.TryGetValue((route, 0), out var first) ||
                !_existing.TryGetValue((route, 1), out var second) || first.AtStop || second.AtStop) return false;
            Vector3 a = first.Cars[0].position, b = second.Cars[0].position;
            if ((a - b).sqrMagnitude > 64f) return false;
            center = (a + b) * .5f;
            return true;
        }

        internal void Update(float dt)
        {
            if (_version != _city.RailRouteVersion) Sync();
            _cargoTrucks.Update(dt);
            _forklifts.Flush();
            foreach (var train in _trains)
            {
                if (dt <= 0f) continue;
                if (train.AtStop)
                {
                    train.Dwell -= dt;
                    if (train.Dwell > 0f) continue;
                    if (train.Containers != null)
                    {
                        bool done = _forklifts.Service(train.Route, train.Slot, train.CurrentStop, train.Direction,
                            train.Containers, dt, out bool carried, out bool placed);
                        if (placed || carried != train.WagonContainerCarried) RefreshLoad(train, carried);
                        if (!done) continue;
                    }
                    train.AtStop = false;
                    continue;
                }
                float target = train.Path.StopPositions[train.NextStop];
                float speed = train.Engine switch
                {
                    RailEngine.Light => train.Freight ? 4.9f : 6.7f,
                    RailEngine.Standard => train.Freight ? 5.5f : 7.5f,
                    RailEngine.Heavy => train.Freight ? 6.0f : 8.0f,
                    _ => train.Freight ? 5.5f : 7.5f
                };
                float currentDistance = DistanceAt(train, train.Position);
                float targetDistance = DistanceAt(train, target);
                float distance = Mathf.MoveTowards(currentDistance, targetDistance, speed * dt);
                float next = distance == targetDistance ? target : ProgressAt(train, distance);
                if (RailGraph.TouchesCrossing(train.Crossings, train.Position, next))
                {
                    if (_crossingTrain == null) _crossingTrain = train;
                    else if (_crossingTrain != train)
                        next = RailGraph.StopBeforeCrossing(train.Crossings, train.Position, next);
                }
                train.Position = next;
                Place(train);
                if (_crossingTrain == train && !RailGraph.TouchesCrossing(train.Crossings, next, next))
                    _crossingTrain = null;
                if (train.Position != target) continue;
                train.CurrentStop = train.NextStop;
                train.AtStop = true;
                train.Dwell = train.Freight ? 1.3f : 0.9f;
                if (train.NextStop == 0 || train.NextStop == train.Path.StopPositions.Length - 1)
                    train.Direction = -train.Direction;
                train.NextStop += train.Direction;
            }
            _forklifts.Flush();
        }

        private void Sync()
        {
            _version = _city.RailRouteVersion;
            var routes = _city.RailRoutes;
            _trains.Clear();
            foreach (var route in routes)
            {
                if (route.Active) SyncTrain(route, 0, route.Path, route.Engine, route.Wagons);
                if (route.SecondActive) SyncTrain(route, 1, route.SecondPath, route.SecondEngine, route.SecondWagons);
            }
            foreach (var orphan in _existing.Values) Retire(orphan);
            _existing.Clear();
            foreach (var train in _trains) _existing.Add((train.Route.Id, train.Slot), train);
            _crossingTrain = null;
            foreach (var train in _trains)
            {
                if (!RailGraph.TouchesCrossing(train.Crossings, train.Position, train.Position)) continue;
                if (_crossingTrain == null) _crossingTrain = train;
                else
                {
                    // An edit can create a new intersection beneath a train. Restart that service at its terminal.
                    _forklifts.Cancel(train.Route.Id, train.Slot, train.Route.Stations[train.CurrentStop]);
                    if (train.Containers != null) RefreshLoad(train);
                    train.AtStop = true;
                    train.Position = train.Path.StopPositions[0];
                    train.CurrentStop = 0;
                    train.NextStop = 1;
                    train.Direction = 1;
                    train.Dwell = 1f;
                    Place(train);
                }
            }
        }

        private void SyncTrain(RailRoute route, byte slot, RailPath path, RailEngine engine, byte wagons)
        {
            var key = (route.Id, slot);
            if (_existing.TryGetValue(key, out var old))
            {
                _existing.Remove(key);
                if (old.Path != path || old.Engine != engine || old.Wagons != wagons)
                {
                    Retire(old);
                    old = null;
                }
            }
            var train = old ?? Create(route, slot);
            train.Crossings.Clear();
            for (int i = 0; i <= path.Length; i++)
                if (_city.IsSharedRailCrossing(path.Cells[i])) train.Crossings.Add(i);
            _trains.Add(train);
        }

        private void Retire(Consist train)
        {
            _forklifts.Cancel(train.Route.Id, train.Slot, train.Route.Stations[train.CurrentStop]);
            train.Root.SetActive(false);
            UnityEngine.Object.Destroy(train.Root);
        }

        private Consist Create(RailRoute route, byte slot)
        {
            var root = new GameObject(route.Freight ? "Freight train" : "Passenger train");
            root.transform.SetParent(_parent, false);
            var train = new Consist(route, slot, root, _city.UsesManagedRailFreight(route),
                IsThroughStation(route.Stations[0]), IsThroughStation(route.Stations[route.Stations.Count - 1]));
            BuildDistanceTable(train);
            for (int i = 0; i < train.Cars.Length; i++)
            {
                int engine = (int)train.Engine - (int)RailEngine.Light;
                int model = i == 0 && engine >= 0 ? 5 + engine :
                    route.Freight ? (i == 0 ? 2 : train.Containers == null ? 3 : 4) :
                    engine >= 0 ? 8 + engine : (i == 0 || i == train.Cars.Length - 1 ? 0 : 1);
                var go = new GameObject(i == 0 ? "Locomotive" : "Car " + (i + 1));
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = _models[model] ??= BuildCar(model);
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                train.Cars[i] = go.transform;
                if (i > 0 && train.Containers != null)
                    for (int j = 0; j < CitySimulation.CargoPerRailWagon; j++)
                    {
                        int index = (i - 1) * CitySimulation.CargoPerRailWagon + j;
                        var crate = new GameObject("Container");
                        crate.transform.SetParent(go.transform, false);
                        crate.transform.localPosition = new Vector3(0f, .55f, (j - 1) * .33f);
                        int variant = (index + route.Id) % _containerModels.Length;
                        crate.AddComponent<MeshFilter>().sharedMesh = _containerModels[variant] ??= BuildTrainContainer(variant);
                        crate.AddComponent<MeshRenderer>().sharedMaterial = _material;
                        train.Containers[index] = crate.transform;
                    }
            }
            if (train.Containers != null) RefreshLoad(train);
            Place(train);
            return train;
        }

        private void RefreshLoad(Consist train, bool carried = false)
        {
            train.WagonContainerCarried = carried;
            int count = _city.RailTrainLoad(train.Route.Id, train.Slot) - (carried ? 1 : 0);
            if (count == train.VisibleLoad) return;
            train.VisibleLoad = count;
            for (int i = 0; i < train.Containers.Length; i++)
                train.Containers[i].gameObject.SetActive(i < count);
        }

        private static Mesh BuildTrainContainer(int variant)
        {
            var colors = new[]
            {
                new Color32(179, 67, 52, 255), new Color32(50, 116, 159, 255),
                new Color32(190, 141, 57, 255), new Color32(64, 137, 108, 255)
            };
            var mesh = new Mesh { name = "Rail ISO container" };
            var builder = new MeshBuilder();
            IndustrialMeshFactory.AddIsoContainer(builder, Vector3.zero, .29f, 1, colors[variant]);
            builder.ApplyTo(mesh);
            return mesh;
        }

        private bool IsThroughStation(int station) =>
            _city.GetCell(station / CitySimulation.GridSize, station % CitySimulation.GridSize).RailStationLayout != 0;

        private void BuildDistanceTable(Consist train)
        {
            train.FirstSample = train.ThroughStart ? -1f : 0f;
            float last = train.Path.Length + (train.ThroughEnd ? 1f : 0f);
            train.Distances = new float[Mathf.RoundToInt((last - train.FirstSample) * SamplesPerTrackTile) + 1];
            Sample(train.Path, train.FirstSample, out var before, out _);
            for (int i = 1; i < train.Distances.Length; i++)
            {
                Sample(train.Path, train.FirstSample + (float)i / SamplesPerTrackTile, out var point, out _);
                train.Distances[i] = train.Distances[i - 1] + Vector3.Distance(before, point);
                before = point;
            }
        }

        private static float DistanceAt(Consist train, float progress)
        {
            float sample = Mathf.Clamp((progress - train.FirstSample) * SamplesPerTrackTile, 0f, train.Distances.Length - 1);
            int lower = Mathf.Min(train.Distances.Length - 2, (int)sample);
            return Mathf.Lerp(train.Distances[lower], train.Distances[lower + 1], sample - lower);
        }

        private static float ProgressAt(Consist train, float distance)
        {
            float[] samples = train.Distances;
            distance = Mathf.Clamp(distance, 0f, samples[samples.Length - 1]);
            int found = Array.BinarySearch(samples, distance);
            if (found >= 0) return train.FirstSample + (float)found / SamplesPerTrackTile;
            int next = ~found;
            return train.FirstSample + (next - 1 + Mathf.InverseLerp(samples[next - 1], samples[next], distance)) /
                SamplesPerTrackTile;
        }

        private void Place(Consist train)
        {
            float center = (train.Cars.Length - 1) * .5f;
            float distance = DistanceAt(train, train.Position);
            for (int i = 0; i < train.Cars.Length; i++)
            {
                float car = distance + (center - i) * CitySimulation.RailCarSpacing;
                Sample(train.Path, ProgressAt(train, car), out var point, out var facing);
                Sample(train.Path, ProgressAt(train, car + .34f), out var front, out _);
                Sample(train.Path, ProgressAt(train, car - .34f), out var back, out _);
                if ((front - back).sqrMagnitude > .0001f)
                {
                    facing = (front - back).normalized;
                    point = (front + back) * .5f;
                }
                if (!train.Freight && train.Engine == RailEngine.Legacy && i == train.Cars.Length - 1) facing = -facing;
                if (facing.sqrMagnitude < .00001f) facing = Vector3.forward;
                train.Cars[i].SetPositionAndRotation(point, Quaternion.LookRotation(facing, Vector3.up));
            }
        }

        private void Sample(RailPath path, float progress, out Vector3 point, out Vector3 facing)
        {
            int step = Mathf.Clamp(Mathf.FloorToInt(progress + .5f), 0, path.Length);
            int cell = path.Cells[step];
            Vector3 enter = step > 0 ? Edge(path.Cells[step - 1] - cell) : -Edge(path.Cells[1] - cell);
            Vector3 exit = step < path.Length ? Edge(path.Cells[step + 1] - cell) : -enter;
            int x = cell / CitySimulation.GridSize, z = cell % CitySimulation.GridSize;
            Vector3 center = new Vector3((x + .5f) * _size, 0f, (z + .5f) * _size);
            if (progress < 0f || progress > path.Length)
            {
                facing = (progress < 0f ? -enter : exit).normalized;
                point = center + facing * ((progress - step) * _size);
            }
            else RailAlignment.SampleTrack(_city.GetCell(x, z).RailCurve, _size, center, enter, exit,
                progress - step + .5f, out point, out facing);
            point.y = WorldTerrain.SurfaceY(point.x, point.z, _size) + .075f;
            Vector3 ahead = point + facing * .15f, behind = point - facing * .15f;
            facing.y = (WorldTerrain.SurfaceY(ahead.x, ahead.z, _size) -
                WorldTerrain.SurfaceY(behind.x, behind.z, _size)) / .3f;
        }

        private Vector3 Edge(int delta) => (delta switch
        {
            -CitySimulation.GridSize => Vector3.left, CitySimulation.GridSize => Vector3.right,
            -1 => Vector3.back, _ => Vector3.forward
        }) * (_size * 0.5f);

        private static Mesh BuildCar(int kind)
        {
            var mesh = new Mesh { name = "Rail rolling stock " + kind };
            var builder = new MeshBuilder();
            builder.SetFrame(Vector3.zero, 0);
            Color32 dark = new Color32(46, 49, 57, 255);
            Color32 roof = new Color32(216, 224, 226, 255);
            Color32 glass = new Color32(40, 76, 93, 255);
            Color32 body = kind < 2 ? new Color32(48, 160, 214, 255) :
                kind == 2 ? new Color32(179, 106, 64, 255) : new Color32(146, 89, 65, 255);
            bool modern = kind >= 5;
            if (modern) body = StockColor((kind - 5) % 3);
            builder.AddBox(new Vector3(0, 0.20f, 0), new Vector3(0.81f, 0.15f, 1.08f), dark, dark);
            if (modern) BuildModernBody(builder, kind, body, roof, glass, dark);
            else if (kind == 3) IndustrialMeshFactory.AddIsoContainer(builder, new Vector3(0f, 0.55f, 0f), 1.02f, 1, body);
            else if (kind != 4) builder.AddBox(new Vector3(0, 0.49f, 0), new Vector3(0.86f, 0.46f, 1.02f), body, roof);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int wheel = -1; wheel <= 1; wheel += 2)
                    builder.AddBox(new Vector3(side * 0.30f, 0.15f, wheel * 0.34f), new Vector3(0.18f, 0.24f, 0.20f), dark, dark);
                if (kind >= 2) continue;
                for (int i = -1; i <= 1; i++)
                    builder.AddBox(new Vector3(side * 0.434f, 0.55f, i * 0.26f), new Vector3(0.022f, 0.16f, 0.19f), glass, glass);
            }
            if (kind == 0 || kind == 2)
                builder.AddBox(new Vector3(0, 0.57f, 0.518f), new Vector3(0.63f, 0.17f, 0.03f), glass, glass);
            if (kind == 2)
                builder.AddBox(new Vector3(0, 0.79f, -0.24f), new Vector3(0.34f, 0.15f, 0.35f), dark, dark);
            builder.ApplyTo(mesh);
            return mesh;
        }

        private static Color32 StockColor(int style) => style switch
        {
            0 => new Color32(42, 142, 142, 255),
            1 => new Color32(55, 99, 171, 255),
            _ => new Color32(178, 73, 53, 255)
        };

        private static void BuildModernBody(MeshBuilder b, int kind, Color32 color, Color32 roof, Color32 glass, Color32 dark)
        {
            if (kind >= 8)
            {
                b.AddBox(new Vector3(0f, .49f, 0f), new Vector3(.82f, .43f, 1.05f), color, roof);
                for (int side = -1; side <= 1; side += 2)
                {
                    b.AddBox(new Vector3(side * .414f, .37f, 0f), new Vector3(.015f, .045f, 1.05f), roof, roof);
                    for (int i = -1; i <= 1; i++)
                        b.AddBox(new Vector3(side * .42f, .54f, i * .25f), new Vector3(.028f, .15f, .17f), glass, glass);
                }
                return;
            }
            int style = kind - 5;
            float height = style == 0 ? .39f : style == 1 ? .51f : .61f;
            float width = style == 0 ? .71f : style == 1 ? .80f : .88f;
            b.AddBox(new Vector3(0f, .26f + height * .42f, -.10f), new Vector3(width, height * .82f, .80f), color, dark);
            float cabZ = style == 1 ? .12f : .32f;
            b.AddBox(new Vector3(0f, .27f + height * .5f, cabZ), new Vector3(width * .88f, height, style == 0 ? .35f : .42f), color, roof);
            b.AddBox(new Vector3(0f, .22f + height * .77f, cabZ + (style == 0 ? .18f : .215f)),
                new Vector3(width * .68f, .13f, .017f), glass, glass);
            b.AddBox(new Vector3(0f, .27f, .51f), new Vector3(width * .88f, .10f, .055f), color, roof);
            if (style == 2)
                for (int i = 0; i < 4; i++)
                    b.AddBox(new Vector3(0f, .58f, -.38f + .10f * i), new Vector3(width * 1.02f, .036f, .036f), dark, dark);
            for (int side = -1; side <= 1; side += 2)
                b.AddBox(new Vector3(side * width * .30f, .31f, .548f), new Vector3(.07f, .055f, .015f),
                    new Color32(250, 231, 178, 0), roof);
        }

        public void Dispose()
        {
            foreach (var train in _trains) UnityEngine.Object.Destroy(train.Root);
            foreach (var mesh in _models) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            foreach (var mesh in _containerModels) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            _cargoTrucks.Dispose();
            _forklifts.Dispose();
        }
    }
}
