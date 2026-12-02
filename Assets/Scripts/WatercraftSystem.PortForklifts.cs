using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed partial class WatercraftSystem
    {
        private sealed class PortForklift
        {
            internal Transform Body, Forks;
            internal PortStackerPath Path;
            internal PortPoint Standby, Pad;
            internal bool Busy, SawTransfer;
            internal int Yard, Gate, Entrance;
        }

        private readonly Dictionary<int, HarborTrade> _pendingForkliftHandoffs = new Dictionary<int, HarborTrade>();
        private readonly Dictionary<int, PortForklift> _portForklifts = new Dictionary<int, PortForklift>();
        private readonly Stack<PortForklift> _forkliftPool = new Stack<PortForklift>();
        private readonly List<int> _outOfViewForklifts = new List<int>();
        private int _forkliftLayout = -1;
        private bool _forkliftViewDirty = true;
        private Material _forkliftMaterial;
        private Mesh _forkliftBody, _forkliftForks;

        private void QueueForkliftHandoff(int port, HarborTrade handoff) =>
            _pendingForkliftHandoffs[port] = handoff;

        private void SyncPortForklifts()
        {
            bool layoutChanged = _forkliftLayout != _city.PortYardLayoutVersion;
            if (!layoutChanged && !_forkliftViewDirty) return;
            _forkliftLayout = _city.PortYardLayoutVersion;
            _forkliftViewDirty = false;
            _outOfViewForklifts.Clear();
            foreach (var item in _portForklifts)
                if (!ShowForklift(item.Key) || !_city.HasPortYards(item.Key)) _outOfViewForklifts.Add(item.Key);
            foreach (int port in _outOfViewForklifts)
            {
                var worker = _portForklifts[port];
                _portForklifts.Remove(port);
                worker.Body.gameObject.SetActive(false);
                _forkliftPool.Push(worker);
            }

            if (layoutChanged)
            {
                _outOfViewForklifts.Clear();
                foreach (int port in _pendingForkliftHandoffs.Keys)
                    if (!_city.HasPortYards(port)) _outOfViewForklifts.Add(port);
                foreach (int port in _outOfViewForklifts) _pendingForkliftHandoffs.Remove(port);
            }

            foreach (int port in _city.PortYardPorts)
            {
                if (!ShowForklift(port)) continue;
                bool exists = _portForklifts.TryGetValue(port, out var worker);
                if (exists && !layoutChanged) continue;
                if (!_city.TryPortForkliftYard(port, out int yard, out int gate, out int entrance)) continue;
                if (exists && worker.Yard == yard && worker.Gate == gate && worker.Entrance == entrance) continue;
                if (!exists)
                {
                    worker = _forkliftPool.Count != 0 ? _forkliftPool.Pop() : CreateForklift();
                    _portForklifts.Add(port, worker);
                    worker.Body.gameObject.SetActive(true);
                }
                worker.Yard = yard;
                worker.Gate = gate;
                worker.Entrance = entrance;
                PlanForklift(worker, port, yard, gate, entrance);
                ParkForklift(worker);
            }
        }

        private bool ShowForklift(int port) => NearView(port / CitySimulation.GridSize, port % CitySimulation.GridSize);

        private void PlanForklift(PortForklift worker, int port, int yard, int gate, int entrance)
        {
            int x = port / CitySimulation.GridSize, z = port % CitySimulation.GridSize;
            var cell = _city.GetCell(x, z);
            var lot = _city.GetBuildingLot(x, z);
            var (dx, dz) = CitySimulation.PortFacing(cell.LotTurns);
            Vector3 sea = new Vector3(dx, 0f, dz), quay = new Vector3(dz, 0f, -dx);
            var footprint = BuildingCatalog.Footprint(cell.Model);
            float halfWidth = footprint.Width * _cellSize * .5f;
            float halfDepth = footprint.Depth * _cellSize * .5f;
            Vector3 center = new Vector3((lot.MinX + lot.Width * .5f) * _cellSize,
                lot.SurfaceTop() + .18f + IntermodalContainerMesh.HalfHeight,
                (lot.MinZ + lot.Depth * .5f) * _cellSize);

            Vector3 yardCenter = GroundPoint(yard + CitySimulation.GridSize + 1);
            Vector3 gateCenter = GroundPoint(gate), dockTile = GroundPoint(entrance);
            Vector3 axis = dockTile - gateCenter;
            axis.y = 0f;
            axis.Normalize();
            Vector3 yardTurn = Mathf.Abs(axis.x) > .5f
                ? new Vector3(yardCenter.x, yardCenter.y, gateCenter.z)
                : new Vector3(gateCenter.x, yardCenter.y, yardCenter.z);
            Vector3 dockGate = (gateCenter + dockTile) * .5f + axis * .58f;
            Vector3 local = dockGate - center;
            float side = Vector3.Dot(local, quay), forward = Vector3.Dot(local, sea);
            float aisle = side >= 0f ? halfWidth - .65f : -halfWidth + .75f;
            float back = -halfDepth + .65f, front = halfDepth - 2.30f;
            bool rearGate = forward < -halfDepth + 1.0f;
            Vector3 apronEntry = At(aisle, rearGate ? back : Mathf.Clamp(forward, back, front));
            Vector3 craneLane = At(aisle, front);
            Vector3 pad = At(halfWidth * .34f, front);

            var points = new List<PortPoint>(7);
            Add(yardCenter);
            Add(yardTurn);
            Add(Vector3.Lerp(gateCenter, dockGate, .72f));
            Add(dockGate);
            Add(apronEntry);
            Add(craneLane);
            Add(pad);
            worker.Standby = points[0];
            worker.Pad = Point(pad);
            worker.Path = new PortStackerPath(points.ToArray());

            Vector3 At(float u, float v) => center + quay * u + sea * v;
            void Add(Vector3 point)
            {
                var sample = Point(point);
                if (points.Count == 0 || points[points.Count - 1].DistanceTo(sample) > .05f) points.Add(sample);
            }
        }

        // Heights for the path represent the centre of the container on a paved surface.
        private Vector3 GroundPoint(int cell)
        {
            int x = cell / CitySimulation.GridSize, z = cell % CitySimulation.GridSize;
            return new Vector3((x + .5f) * _cellSize,
                WorldTerrain.SurfaceY(x, z) + IntermodalContainerMesh.YardCenterHeight(0), (z + .5f) * _cellSize);
        }

        private static PortPoint Point(Vector3 p) => new PortPoint(p.x, p.y, p.z);
        private static Vector3 Vector(PortPoint p) => new Vector3(p.X, p.Y, p.Z);

        private PortForklift CreateForklift()
        {
            if (_forkliftBody == null) ForkliftMeshFactory.Build(new MeshBuilder(), out _forkliftBody, out _forkliftForks);
            var body = Create("Port yard forklift", _go.transform, _forkliftBody);
            return new PortForklift { Body = body, Forks = Create("Fork carriage", body, _forkliftForks) };

            Transform Create(string name, Transform parent, Mesh mesh)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _forkliftMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                return go.transform;
            }
        }

        private void ParkForklift(PortForklift worker)
        {
            worker.Path.Sample(0f, out var bearing);
            PositionForklift(worker, worker.Standby, bearing, worker.Standby.Y);
            worker.Busy = false;
        }

        private static void PositionForklift(PortForklift worker, PortPoint position, PortPoint direction, float loadHeight)
        {
            Vector3 facing = Vector(direction).normalized;
            if (facing.sqrMagnitude < .01f) facing = Vector3.forward;
            Vector3 center = Vector(position) - facing * ForkliftMeshFactory.Reach;
            center.y -= IntermodalContainerMesh.HalfHeight + .01f;
            worker.Body.SetPositionAndRotation(center, Quaternion.LookRotation(facing));
            worker.Forks.localPosition = Vector3.up * Mathf.Max(.01f,
                loadHeight - center.y - ForkliftMeshFactory.CargoCenterHeight);
        }

        private bool ForkliftStillConnected(Vessel vessel) => vessel.ForkliftPath == null ||
            _portForklifts.TryGetValue(vessel.MarineAnchor, out var worker) && worker.Path == vessel.ForkliftPath;

        private void UpdatePortForklift(Vessel vessel, PortCargoTransfer transfer)
        {
            if (vessel.ForkliftPath == null || !_portForklifts.TryGetValue(vessel.MarineAnchor, out var worker) ||
                worker.Path != vessel.ForkliftPath) return;
            if (transfer.Stage is not (PortTransferStage.StackerApproach or PortTransferStage.StackerAlignAndLock or
                PortTransferStage.StackerTransport or PortTransferStage.StackerRelease or PortTransferStage.StackerReturn)) return;
            worker.SawTransfer = true;
            worker.Busy = true;
            float lift = transfer.Holder == ContainerHolder.ReachStacker
                ? transfer.ContainerPosition.Y : transfer.StackerPosition.Y;
            PositionForklift(worker, transfer.StackerPosition, transfer.StackerBearing, lift);
        }

        private void FinishPortForklifts()
        {
            foreach (var worker in _portForklifts.Values)
            {
                if (worker.Busy && !worker.SawTransfer) ParkForklift(worker);
                worker.SawTransfer = false;
            }
        }
    }
}
