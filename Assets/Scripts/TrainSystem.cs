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
        private readonly Mesh[] _models = new Mesh[(int)RailStockModel.Count];
        private readonly Mesh[] _distantModels = new Mesh[(int)RailStockModel.Count];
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
            _forklifts = new RailYardForklifts(city, size, material, parent);
            _cargoTrucks = new RailCargoTrucks(city, size, material, parent, _forklifts.Busy);
        }

#if XCITY_CAPTURE_PREVIEW
        internal Vector3 PreviewTruckUnloadingPhase(int station, RailContainerHolder holder)
        {
            Vector3 focus = _cargoTrucks.PreviewUnloadingPhase(station, holder);
            _forklifts.Flush();
            if (holder == RailContainerHolder.Yard) _forklifts.VerifyPreviewStockSize(station);
            return focus;
        }

        internal Vector3 PreviewLoadedWagon(int station)
        {
            for (int frame = 0; frame < 1800; frame++)
            {
                Update(.05f);
                foreach (var train in _trains)
                {
                    if (train.Route.Stations[0] != station || train.VisibleLoad == 0 || train.Containers == null) continue;
                    Transform cargo = train.Containers[0];
                    int cell = CitySimulation.CellIndex(Mathf.FloorToInt(cargo.position.x / _size),
                        Mathf.FloorToInt(cargo.position.z / _size));
                    if (_city.ResolveRailStation(cell) >= 0) continue;
                    IntermodalContainerMesh.VerifySize(cargo, "loaded rail wagon");
                    return cargo.position;
                }
            }
            throw new InvalidOperationException("The preview container did not leave the station on a wagon.");
        }
#endif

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
                        if (_cargoTrucks.IsUnloadingAt(train.Route.Stations[train.CurrentStop])) continue;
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
                RailStockModel model = RailStockMeshes.Select(train.Engine, route.Freight, i, train.Cars.Length,
                    train.Containers != null);
                var go = new GameObject(i == 0 ? "Locomotive" : "Car " + (i + 1));
                go.transform.SetParent(root.transform, false);
                AttachStockMesh(go, model);
                train.Cars[i] = go.transform;
                if (i > 0 && train.Containers != null)
                    for (int j = 0; j < CitySimulation.CargoPerRailWagon; j++)
                    {
                        int index = (i - 1) * CitySimulation.CargoPerRailWagon + j;
                        train.Containers[index] = AttachContainer(go.transform, j, (index + route.Id) % _containerModels.Length);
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

        private void AttachStockMesh(GameObject car, RailStockModel model)
        {
            int index = (int)model;
            var near = AddRenderer("Detail", _models[index] ??= RailStockMeshes.Build(model, detail: true));
            var far = AddRenderer("Distance", _distantModels[index] ??= RailStockMeshes.Build(model, detail: false));
            var lod = car.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.065f, new Renderer[] { near }), new LOD(0f, new Renderer[] { far }) });
            lod.RecalculateBounds();

            MeshRenderer AddRenderer(string name, Mesh mesh)
            {
                var child = new GameObject(name);
                child.transform.SetParent(car.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = child.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                return renderer;
            }
        }

        private Transform AttachContainer(Transform wagon, int slot, int variant)
        {
            var crate = new GameObject("Container");
            crate.transform.SetParent(wagon, false);
            crate.transform.localPosition = RailStockMeshes.ContainerPosition(slot);
            crate.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            crate.AddComponent<MeshFilter>().sharedMesh = _containerModels[variant] ??= BuildTrainContainer(variant);
            crate.AddComponent<MeshRenderer>().sharedMaterial = _material;
            return crate.transform;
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
            IntermodalContainerMesh.Add(builder, Vector3.zero, colors[variant]);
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

        internal void CreateRailStockPreview(Vector3 firstTrack, bool freight)
        {
            var fleet = new GameObject(freight ? "Freight stock preview" : "Passenger stock preview");
            fleet.transform.SetParent(_parent, false);
            for (int line = 0; line < 3; line++)
            {
                var engine = (RailEngine)((int)RailEngine.Light + line);
                Vector3 head = firstTrack + Vector3.right * (_size * line) + Vector3.forward * (line * .2f);
                int count = CitySimulation.RailWagonLimit(engine) + 1;
                for (int i = 0; i < count; i++)
                {
                    Vector3 at = head - Vector3.forward * (i * CitySimulation.RailCarSpacing);
                    at.y = WorldTerrain.SurfaceY(at.x, at.z, _size) + .075f;
                    var car = new GameObject(i == 0 ? "Preview locomotive" : "Preview car");
                    car.transform.SetParent(fleet.transform, false);
                    car.transform.position = at;
                    bool managed = freight && i != 2;
                    AttachStockMesh(car, RailStockMeshes.Select(engine, freight, i, count, managed));
                    if (managed && i > 0 && i < count - 1)
                        for (int box = 0; box < CitySimulation.CargoPerRailWagon; box++)
                            AttachContainer(car.transform, box, (i + box + line) % _containerModels.Length);
                }
            }
        }

        internal void VerifyRailStockMeshes()
        {
            int nearMaximum = 0, farMaximum = 0;
            for (int i = 0; i < (int)RailStockModel.Count; i++)
            {
                var model = (RailStockModel)i;
                var near = _models[i] ??= RailStockMeshes.Build(model, detail: true);
                var far = _distantModels[i] ??= RailStockMeshes.Build(model, detail: false);
                nearMaximum = Math.Max(nearMaximum, near.vertexCount);
                farMaximum = Math.Max(farMaximum, far.vertexCount);
                if (near.vertexCount <= far.vertexCount || near.vertexCount > 5500 || far.vertexCount > 1800 ||
                    near.bounds.size.z > CitySimulation.RailCarSpacing + .01f || near.bounds.size.x > .85f ||
                    (near.bounds.center - far.bounds.center).sqrMagnitude > .003f)
                    throw new InvalidOperationException($"Rail stock {model} exceeds its mesh envelope or budget " +
                        $"near={near.vertexCount} far={far.vertexCount} bounds={near.bounds.size}.");
            }
            Debug.Log($"XCITY_RAIL_STOCK models={(int)RailStockModel.Count} nearMax={nearMaximum} farMax={farMaximum}");
        }

        public void Dispose()
        {
            foreach (var train in _trains) UnityEngine.Object.Destroy(train.Root);
            foreach (var mesh in _models) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            foreach (var mesh in _distantModels) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            foreach (var mesh in _containerModels) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            _cargoTrucks.Dispose();
            _forklifts.Dispose();
        }
    }
}
