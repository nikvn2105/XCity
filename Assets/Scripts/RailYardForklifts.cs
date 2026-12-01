using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed class RailYardForklifts : IDisposable
    {
        private const float ForkReach = .80f;
        private const float CarryClearance = .46f;

        private sealed class Worker
        {
            internal readonly Transform Body, Forks, Container;
            internal readonly Mesh Yard;
            internal readonly GameObject Stock;
            internal readonly RailForkliftTransfer Transfer = new RailForkliftTransfer();
            internal readonly List<Vector3> Approach = new List<Vector3>(), Carry = new List<Vector3>();
            internal RailForkliftJob Job;
            internal Vector3 Pickup, Drop, PickupFacing, DropFacing;
            internal float ApproachDistance, CarryDistance;
            internal int Route, Park;
            internal byte Consist;

            internal Worker(Transform body, Transform forks, Transform container, Mesh yard, GameObject stock)
            {
                Body = body; Forks = forks; Container = container; Yard = yard; Stock = stock;
            }
        }

        private readonly CitySimulation _city;
        private readonly float _size;
        private readonly Transform _parent;
        private readonly Material _material;
        private readonly Dictionary<int, Worker> _workers = new Dictionary<int, Worker>();
        private readonly Stack<Worker> _pool = new Stack<Worker>();
        private readonly HashSet<int> _dirty = new HashSet<int>();
        private readonly List<int> _cells = new List<int>();
        private readonly Dictionary<int, int> _steps = new Dictionary<int, int>();
        private readonly Queue<int> _frontier = new Queue<int>();
        private readonly MeshBuilder _builder = new MeshBuilder();
        private readonly Mesh[] _loads = new Mesh[2];
        private Mesh _body, _forks;

        internal RailYardForklifts(CitySimulation city, float size, Material material, Transform parent)
        {
            _city = city; _size = size; _material = material; _parent = parent;
            _city.RailYardChanged += Mark;
            _city.RailYardLayoutChanged += LayoutChanged;
            foreach (int station in city.RailYardStations) Mark(station);
        }

        private void Mark(int station) => _dirty.Add(station);

        private void LayoutChanged(int station)
        {
            if (_workers.TryGetValue(station, out var worker)) Stop(worker);
            Mark(station);
        }

        internal bool TryCarrying(int station, bool loading, out Vector3 position)
        {
            if (_workers.TryGetValue(station, out var worker) && worker.Job.Loading == loading &&
                worker.Transfer.Stage == RailForkliftStage.Carry)
            {
                position = worker.Container.position;
                return true;
            }
            position = default;
            return false;
        }

        internal void Flush()
        {
            foreach (int station in _dirty)
            {
                int park = _city.FirstRailYard(station);
                if (park < 0)
                {
                    if (!_workers.TryGetValue(station, out var unused)) continue;
                    Stop(unused);
                    unused.Body.gameObject.SetActive(false);
                    unused.Stock.SetActive(false);
                    _workers.Remove(station);
                    _pool.Push(unused);
                    continue;
                }
                var worker = GetWorker(station, park);
                if (worker.Transfer.Active && !_city.RailYardOwnsSlot(station, worker.Job.Slot)) Stop(worker);
                if (!worker.Transfer.Active && worker.Park != park) Park(worker, park);
                RebuildStock(station, worker);
            }
            _dirty.Clear();
        }

        // Called only for stopped freight trains. A second train waits if the station
        // is already using its one forklift.
        internal bool Service(RailRoute route, byte consist, int stop, int direction, Transform[] containers, float dt,
            out bool hideWagonContainer, out bool placed)
        {
            hideWagonContainer = false;
            placed = false;
            int station = route.Stations[stop];
            if (!_workers.TryGetValue(station, out var worker)) return true;
            var transfer = worker.Transfer;
            if (transfer.Active && (worker.Route != route.Id || worker.Consist != consist)) return false;
            if (!transfer.Active)
            {
                if (!_city.TryPlanRailForklift(route, stop, direction, containers.Length, out var job, consist)) return true;
                int load = _city.RailTrainLoad(route.Id, consist);
                int index = job.Loading ? load : load - 1;
                if ((uint)index >= containers.Length || !Start(worker, job, route.Id, containers[index]))
                    return true;
            }

            var before = transfer.Holder;
            transfer.Advance(dt);
            if (transfer.Stage == RailForkliftStage.Place)
            {
                placed = _city.TryPlaceRailForklift(worker.Job);
                transfer.Place(placed);
                Position(worker);
                Stop(worker);
                Mark(station);
                return false; // Select the next shipment on the following update.
            }

            hideWagonContainer = !worker.Job.Loading && transfer.Holder == RailContainerHolder.Forklift;
            if (transfer.Holder != before) Mark(station);
            Position(worker);
            return false;
        }

        internal void Cancel(int route, byte consist, int station)
        {
            if (!_workers.TryGetValue(station, out var worker) || worker.Route != route || worker.Consist != consist) return;
            Stop(worker);
            Mark(station);
        }

        private bool Start(Worker worker, RailForkliftJob job, int route, Transform crate)
        {
            Vector3 wagon = crate.position;
            Vector3 yard = SlotPosition(job.Slot);
            // Both yard slots leave an aisle on the approach side of the container stack.
            Vector3 yardFacing = Vector3.forward;
            Vector3 trackSide = crate.right;
            trackSide.y = 0f;
            Vector3 trainFacing = trackSide.normalized * Mathf.Sign(Vector3.Dot(trackSide, wagon - yard));
            Vector3 yardBody = OnGround(yard - yardFacing * ForkReach);
            Vector3 trainBody = OnGround(wagon - trainFacing * ForkReach);
            Vector3 pickup = job.Loading ? yard : wagon, drop = job.Loading ? wagon : yard;
            Vector3 pickupBody = job.Loading ? yardBody : trainBody, dropBody = job.Loading ? trainBody : yardBody;
            int trainCell = CellOf(wagon);
            if (_city.ResolveRailStation(trainCell) != job.Station) trainCell = job.Station;
            int source = job.Loading ? job.Slot.Cell : trainCell, destination = job.Loading ? trainCell : job.Slot.Cell;
            int current = CellOf(worker.Body.position);
            if (!_city.RailYardOwnsSlot(job.Station, new RailYardSlot(current, 0)) &&
                _city.ResolveRailStation(current) != job.Station)
            {
                Park(worker, worker.Park);
                current = worker.Park;
            }
            if (!BuildPath(job.Station, current, source, worker.Body.position, pickupBody, worker.Approach,
                    out worker.ApproachDistance) ||
                !BuildPath(job.Station, source, destination, pickupBody, dropBody, worker.Carry,
                    out worker.CarryDistance)) return false;
            worker.Job = job;
            worker.Route = route;
            worker.Consist = job.Consist;
            worker.Pickup = pickup;
            worker.Drop = drop;
            worker.PickupFacing = job.Loading ? yardFacing : trainFacing;
            worker.DropFacing = job.Loading ? trainFacing : yardFacing;
            worker.Transfer.Start(job.Loading, worker.ApproachDistance, worker.CarryDistance);
            worker.Container.GetComponent<MeshFilter>().sharedMesh = LoadMesh((job.Slot.Cell / CitySimulation.GridSize +
                job.Slot.Cell % CitySimulation.GridSize + job.Slot.Layer) & 1);
            Mark(job.Station);
            return true;
        }

        private bool BuildPath(int station, int start, int end, Vector3 from, Vector3 to, List<Vector3> points,
            out float distance)
        {
            distance = 0f;
            points.Clear();
            if (!_city.FindRailForkliftPath(station, start, end, _cells, _steps, _frontier)) return false;
            points.Add(from);
            // Avoid driving down a track centre. Offset each platform waypoint toward
            // the connected yard whenever that platform is part of the route.
            Vector3 towardsYard = CellCenter(_city.FirstRailYard(station)) - CellCenter(station);
            towardsYard.y = 0f;
            towardsYard = Mathf.Abs(towardsYard.x) > Mathf.Abs(towardsYard.z)
                ? new Vector3(Mathf.Sign(towardsYard.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(towardsYard.z));
            for (int i = 0; i < _cells.Count; i++)
            {
                int cell = _cells[i];
                if (_cells.Count == 1 || i == _cells.Count - 1 && _city.ResolveRailStation(cell) == station) continue;
                Vector3 point = CellCenter(cell);
                if (_city.ResolveRailStation(cell) == station) point += towardsYard * .95f;
                points.Add(OnGround(point));
            }
            points.Add(to);
            for (int i = 1; i < points.Count; i++) distance += Vector3.Distance(points[i - 1], points[i]);
            return true;
        }

        private void Position(Worker worker)
        {
            var transfer = worker.Transfer;
            float t = transfer.Progress;
            var stage = transfer.Stage;
            Vector3 position, facing;
            Vector3 container;
            float size = worker.Job.Loading ? 1f : .29f / 1.36f;
            if (stage == RailForkliftStage.Approach)
            {
                PathPosition(worker.Approach, worker.ApproachDistance * t, out position, out facing);
                if (t > .78f) facing = Vector3.Slerp(facing, worker.PickupFacing, (t - .78f) / .22f);
                container = worker.Pickup;
            }
            else if (stage == RailForkliftStage.Lift)
            {
                position = worker.Carry[0];
                facing = worker.PickupFacing;
                container = worker.Pickup + Vector3.up * (CarryClearance * t);
            }
            else if (stage == RailForkliftStage.Carry)
            {
                PathPosition(worker.Carry, worker.CarryDistance * t, out position, out facing);
                if (t < .17f) facing = Vector3.Slerp(worker.PickupFacing, facing, t / .17f);
                else if (t > .83f) facing = Vector3.Slerp(facing, worker.DropFacing, (t - .83f) / .17f);
                float groundOffset = Mathf.Lerp(worker.Pickup.y - worker.Carry[0].y,
                    worker.Drop.y - worker.Carry[worker.Carry.Count - 1].y, t);
                container = position + facing * ForkReach + Vector3.up * (groundOffset + CarryClearance);
                size = Mathf.Lerp(size, worker.Job.Loading ? .29f / 1.36f : 1f, t);
            }
            else
            {
                position = worker.Carry[worker.Carry.Count - 1];
                facing = worker.DropFacing;
                container = worker.Drop + Vector3.up * (CarryClearance * (1f - Mathf.Clamp01(t)));
                size = worker.Job.Loading ? .29f / 1.36f : 1f;
            }
            worker.Body.SetPositionAndRotation(position, Quaternion.LookRotation(facing));
            worker.Forks.localPosition = Vector3.up * Mathf.Max(.06f, container.y - position.y - .29f);
            worker.Container.gameObject.SetActive(transfer.Holder == RailContainerHolder.Forklift);
            worker.Container.SetPositionAndRotation(container, worker.Body.rotation);
            worker.Container.localScale = new Vector3(1f, 1f, size);
        }

        private static void PathPosition(List<Vector3> points, float distance, out Vector3 point, out Vector3 heading)
        {
            for (int i = 1; i < points.Count; i++)
            {
                Vector3 step = points[i] - points[i - 1];
                float length = step.magnitude;
                if (length < .001f) continue;
                if (distance > length && i < points.Count - 1) { distance -= length; continue; }
                point = Vector3.Lerp(points[i - 1], points[i], distance / length);
                step.y = 0f;
                heading = step.sqrMagnitude > .001f ? step.normalized : Vector3.forward;
                return;
            }
            point = points[points.Count - 1];
            heading = Vector3.forward;
        }

        private void RebuildStock(int station, Worker worker)
        {
            _builder.Clear();
            int count = _city.RailYardInventory(station).Stock;
            if (worker.Transfer.Active && worker.Job.Loading)
            {
                // Keep the picked slot stable even when a truck changes the stock.
                if (worker.Transfer.Holder == RailContainerHolder.Yard) AddSlot(worker.Job.Slot);
                count--;
            }
            foreach (int anchor in _city.RailYardAnchors(station))
            {
                for (int i = 0; i < CitySimulation.RailYardCapacity && count > 0; i++)
                {
                    var slot = CitySimulation.RailYardSlotAt(anchor, i);
                    if (worker.Transfer.Active && slot.Equals(worker.Job.Slot)) continue;
                    AddSlot(slot);
                    count--;
                }
                if (count <= 0) break;
            }
            _builder.ApplyTo(worker.Yard);

            void AddSlot(RailYardSlot slot)
            {
                Vector3 center = SlotPosition(slot);
                int color = (slot.Cell / CitySimulation.GridSize + slot.Cell % CitySimulation.GridSize + slot.Layer) & 1;
                _builder.SetFrame(center, 0);
                IndustrialMeshFactory.AddIsoContainer(_builder, Vector3.zero, 1.36f, 1, ContainerColor(color));
            }
        }

        private Vector3 SlotPosition(RailYardSlot slot)
        {
            Vector3 center = CellCenter(slot.Cell);
            center.x -= .88f;
            center.y += .32f + .56f * slot.Layer;
            return center;
        }

        private Vector3 CellCenter(int cell)
        {
            int x = cell / CitySimulation.GridSize, z = cell % CitySimulation.GridSize;
            return new Vector3((x + .5f) * _size, WorldTerrain.SurfaceY(x, z), (z + .5f) * _size);
        }

        private Vector3 OnGround(Vector3 point)
        {
            point.y = WorldTerrain.SurfaceY(point.x, point.z, _size) + .04f;
            return point;
        }

        private int CellOf(Vector3 point) => CitySimulation.CellIndex(Mathf.Clamp((int)(point.x / _size), 0,
            CitySimulation.GridSize - 1), Mathf.Clamp((int)(point.z / _size), 0, CitySimulation.GridSize - 1));

        private Worker GetWorker(int station, int park)
        {
            if (_workers.TryGetValue(station, out var worker)) return worker;
            if (_pool.Count > 0) worker = _pool.Pop();
            else
            {
                EnsureMeshes();
                var body = CreateVisual("Freight yard forklift", _body, _parent);
                var forks = CreateVisual("Fork carriage", _forks, body.transform);
                var container = CreateVisual("Forklift container", LoadMesh(0), _parent);
                var stockMesh = new Mesh { name = "Rail yard stock" };
                stockMesh.MarkDynamic();
                var stock = CreateVisual("Rail yard stock", stockMesh, _parent);
                worker = new Worker(body.transform, forks.transform, container.transform, stockMesh, stock);
                worker.Container.gameObject.SetActive(false);
            }
            Park(worker, park);
            worker.Body.gameObject.SetActive(true);
            worker.Stock.SetActive(true);
            _workers.Add(station, worker);
            return worker;
        }

        private void Park(Worker worker, int park)
        {
            worker.Park = park;
            worker.Body.SetPositionAndRotation(CellCenter(park) + new Vector3(0f, .04f, -1.15f), Quaternion.identity);
            worker.Forks.localPosition = Vector3.up * .06f;
        }

        private static void Stop(Worker worker)
        {
            worker.Transfer.Cancel();
            worker.Container.gameObject.SetActive(false);
            worker.Forks.localPosition = Vector3.up * .06f;
            worker.Route = 0;
            worker.Job = default;
        }

        private GameObject CreateVisual(string name, Mesh mesh, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        private static Color32 ContainerColor(int color) =>
            color == 0 ? new Color32(175, 76, 60, 255) : new Color32(56, 114, 151, 255);

        private Mesh LoadMesh(int color)
        {
            if (_loads[color] != null) return _loads[color];
            _builder.Clear();
            _builder.SetFrame(Vector3.zero, 0);
            IndustrialMeshFactory.AddIsoContainer(_builder, Vector3.zero, 1.36f, 1, ContainerColor(color));
            var mesh = new Mesh { name = "Forklift cargo" };
            _builder.ApplyTo(mesh);
            return _loads[color] = mesh;
        }

        private void EnsureMeshes()
        {
            if (_body != null) return;
            var yellow = new Color32(234, 175, 39, 255);
            var steel = new Color32(62, 67, 74, 255);
            var glass = new Color32(78, 116, 132, 255);
            _builder.Clear();
            _builder.SetFrame(Vector3.zero, 0);
            _builder.AddBox(new Vector3(0f, .24f, -.13f), new Vector3(.62f, .27f, .92f), yellow, yellow);
            _builder.AddBox(new Vector3(0f, .56f, -.17f), new Vector3(.43f, .38f, .40f), glass, steel);
            _builder.AddBox(new Vector3(0f, .78f, -.17f), new Vector3(.54f, .07f, .47f), yellow, yellow);
            for (int side = -1; side <= 1; side += 2)
            {
                _builder.AddBox(new Vector3(.29f * side, .16f, -.42f), new Vector3(.12f, .30f, .25f), steel, steel);
                _builder.AddBox(new Vector3(.30f * side, .16f, .22f), new Vector3(.14f, .30f, .26f), steel, steel);
                _builder.AddBox(new Vector3(.19f * side, .53f, .34f), new Vector3(.058f, .93f, .058f), steel, steel);
            }
            _body = new Mesh { name = "Freight yard forklift" };
            _builder.ApplyTo(_body);

            _builder.Clear();
            _builder.SetFrame(Vector3.zero, 0);
            _builder.AddBox(new Vector3(0f, .04f, .40f), new Vector3(.48f, .12f, .08f), steel, steel);
            for (int side = -1; side <= 1; side += 2)
                _builder.AddBox(new Vector3(.17f * side, .01f, .64f), new Vector3(.075f, .045f, .54f), steel, steel);
            _forks = new Mesh { name = "Forklift carriage" };
            _builder.ApplyTo(_forks);
        }

        public void Dispose()
        {
            _city.RailYardChanged -= Mark;
            _city.RailYardLayoutChanged -= LayoutChanged;
            foreach (var worker in _workers.Values) Destroy(worker);
            foreach (var worker in _pool) Destroy(worker);
            foreach (var mesh in _loads) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            if (_body != null) UnityEngine.Object.Destroy(_body);
            if (_forks != null) UnityEngine.Object.Destroy(_forks);

            static void Destroy(Worker worker)
            {
                UnityEngine.Object.Destroy(worker.Body.gameObject);
                UnityEngine.Object.Destroy(worker.Container.gameObject);
                UnityEngine.Object.Destroy(worker.Stock);
                UnityEngine.Object.Destroy(worker.Yard);
            }
        }
    }
}
