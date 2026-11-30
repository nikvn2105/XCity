using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed class TrainSystem : IDisposable
    {
        private const float CarSpacing = 1.16f;

        private sealed class Consist
        {
            internal readonly RailPath Path;
            internal readonly bool Freight;
            internal readonly RailRoute Route;
            internal readonly Transform[] Containers;
            internal int CurrentStop;
            internal readonly GameObject Root;
            internal readonly Transform[] Cars;
            internal readonly List<int> Crossings = new List<int>();
            internal float Position, Dwell;
            internal int NextStop = 1, Direction = 1;

            internal Consist(RailRoute route, GameObject root, bool managed)
            {
                Route = route;
                Path = route.Path;
                Freight = route.Freight;
                Root = root;
                Cars = new Transform[route.Freight ? 5 : 4];
                Containers = managed ? new Transform[CitySimulation.RailFreightCapacity] : null;
                Position = Path.StopPositions[0];
                Dwell = 1f;
            }
        }

        private readonly CitySimulation _city;
        private readonly float _size;
        private readonly Material _material;
        private readonly Transform _parent;
        private readonly List<Consist> _trains = new List<Consist>();
        private readonly Dictionary<int, Consist> _existing = new Dictionary<int, Consist>();
        private readonly Mesh[] _models = new Mesh[5];
        private readonly Mesh[] _containerModels = new Mesh[4];
        private readonly RailCargoTrucks _cargoTrucks;
        private int _version = -1;
        private Consist _crossingTrain;

        internal TrainSystem(CitySimulation city, float size, Material material, Transform parent)
        {
            _city = city;
            _size = size;
            _material = material;
            _parent = parent;
            _cargoTrucks = new RailCargoTrucks(city, size, material, parent);
        }

        internal void Update(float dt)
        {
            if (_version != _city.RailRouteVersion) Sync();
            _cargoTrucks.Update(dt);
            foreach (var train in _trains)
            {
                if (dt <= 0f) continue;
                if (train.Dwell > 0f)
                {
                    train.Dwell -= dt;
                    if (train.Dwell <= 0f && train.Containers != null)
                    {
                        _city.RailTrainDeparted(train.Route.Id, train.CurrentStop, train.Direction, train.Containers.Length);
                        RefreshLoad(train);
                    }
                    continue;
                }
                float target = train.Path.StopPositions[train.NextStop];
                float speed = (train.Freight ? 5.5f : 7.5f) / _size;
                float next = Mathf.MoveTowards(train.Position, target, speed * dt);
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
                if (train.Containers != null)
                {
                    _city.RailTrainArrived(train.Route.Id, train.Route.Stations[train.CurrentStop]);
                    RefreshLoad(train);
                }
                train.Dwell = train.Freight ? 1.3f : 0.9f;
                if (train.NextStop == 0 || train.NextStop == train.Path.StopPositions.Length - 1)
                    train.Direction = -train.Direction;
                train.NextStop += train.Direction;
            }
        }

        private void Sync()
        {
            _version = _city.RailRouteVersion;
            var routes = _city.RailRoutes;
            _trains.Clear();
            foreach (var route in routes)
            {
                _existing.TryGetValue(route.Id, out var old);
                if (old != null) _existing.Remove(route.Id);
                if (route.Path == null)
                {
                    if (old != null) UnityEngine.Object.Destroy(old.Root);
                    continue;
                }
                if (old != null && old.Path != route.Path)
                {
                    UnityEngine.Object.Destroy(old.Root);
                    old = null;
                }
                var train = old ?? Create(route);
                train.Crossings.Clear();
                for (int i = 0; i <= train.Path.Length; i++)
                    if (_city.IsSharedRailCrossing(train.Path.Cells[i])) train.Crossings.Add(i);
                _trains.Add(train);
            }
            foreach (var orphan in _existing.Values) UnityEngine.Object.Destroy(orphan.Root);
            _existing.Clear();
            int active = 0;
            foreach (var route in routes)
                if (route.Path != null) _existing.Add(route.Id, _trains[active++]);
            _crossingTrain = null;
            foreach (var train in _trains)
            {
                if (!RailGraph.TouchesCrossing(train.Crossings, train.Position, train.Position)) continue;
                if (_crossingTrain == null) _crossingTrain = train;
                else
                {
                    // An edit can create a new intersection beneath a train. Restart that service at its terminal.
                    train.Position = train.Path.StopPositions[0];
                    train.CurrentStop = 0;
                    train.NextStop = 1;
                    train.Direction = 1;
                    train.Dwell = 1f;
                    Place(train);
                }
            }
        }

        private Consist Create(RailRoute route)
        {
            var root = new GameObject(route.Freight ? "Freight train" : "Passenger train");
            root.transform.SetParent(_parent, false);
            var train = new Consist(route, root, _city.UsesManagedRailFreight(route));
            for (int i = 0; i < train.Cars.Length; i++)
            {
                int model = route.Freight ? (i == 0 ? 2 : train.Containers == null ? 3 : 4) : (i == 0 || i == train.Cars.Length - 1 ? 0 : 1);
                var go = new GameObject(model == 2 ? "Locomotive" : "Car " + (i + 1));
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = _models[model] ??= BuildCar(model);
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                train.Cars[i] = go.transform;
                if (i > 0 && train.Containers != null)
                    for (int j = 0; j < 3; j++)
                    {
                        int index = (i - 1) * 3 + j;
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

        private void RefreshLoad(Consist train)
        {
            int count = _city.RailTrainLoad(train.Route.Id);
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

        private void Place(Consist train)
        {
            float center = (train.Cars.Length - 1) * 0.5f;
            for (int i = 0; i < train.Cars.Length; i++)
            {
                float progress = Mathf.Clamp(train.Position + (center - i) * CarSpacing / _size, 0f, train.Path.Length);
                Sample(train.Path, progress, out var point, out var facing);
                if (!train.Freight && i == train.Cars.Length - 1) facing = -facing;
                train.Cars[i].SetPositionAndRotation(point, Quaternion.LookRotation(facing, Vector3.up));
            }
        }

        private void Sample(RailPath path, float progress, out Vector3 point, out Vector3 facing)
        {
            int step = Mathf.Min(path.Length, Mathf.FloorToInt(progress + 0.5f));
            int cell = path.Cells[step];
            Vector3 enter = step > 0 ? Edge(path.Cells[step - 1] - cell) : -Edge(path.Cells[1] - cell);
            Vector3 exit = step < path.Length ? Edge(path.Cells[step + 1] - cell) : -enter;
            int x = cell / CitySimulation.GridSize, z = cell % CitySimulation.GridSize;
            Vector3 center = new Vector3((x + 0.5f) * _size, 0f, (z + 0.5f) * _size);
            RailAlignment.SampleTrack(_city.GetCell(x, z).RailCurve, _size, center, enter, exit,
                progress - step + 0.5f, out point, out facing);
            point.y = WorldTerrain.SurfaceY(point.x, point.z, _size) + 0.075f;
            Vector3 ahead = point + facing * 0.15f, behind = point - facing * 0.15f;
            facing.y = (WorldTerrain.SurfaceY(ahead.x, ahead.z, _size) -
                WorldTerrain.SurfaceY(behind.x, behind.z, _size)) / 0.3f;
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
            builder.AddBox(new Vector3(0, 0.20f, 0), new Vector3(0.81f, 0.15f, 1.08f), dark, dark);
            if (kind == 3) IndustrialMeshFactory.AddIsoContainer(builder, new Vector3(0f, 0.55f, 0f), 1.02f, 1, body);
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

        public void Dispose()
        {
            foreach (var train in _trains) UnityEngine.Object.Destroy(train.Root);
            foreach (var mesh in _models) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            foreach (var mesh in _containerModels) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            _cargoTrucks.Dispose();
        }
    }
}
