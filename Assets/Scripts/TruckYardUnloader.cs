using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal sealed class TruckYardUnloader : IDisposable
    {
        internal sealed class Job
        {
            internal Transform Body, Forks, Cargo;
            internal readonly RailForkliftTransfer Transfer = new RailForkliftTransfer();
            internal Vector3 Pickup, Drop, Staging, Side, TrailerHeading;
            internal int Yard;
        }

        private readonly Dictionary<int, Job> _active = new Dictionary<int, Job>();
        private readonly Stack<Job> _pool = new Stack<Job>();
        private readonly float _cellSize;
        private readonly Material _material;
        private readonly Transform _root;
        private Mesh _body, _forks, _load;

        internal TruckYardUnloader(float cellSize, Material material, Transform parent)
        {
            _cellSize = cellSize;
            _material = material;
            var root = new GameObject("Truck yard unloading");
            _root = root.transform;
            _root.SetParent(parent, false);
        }

        internal static Vector3 YardPosition(RailYardSlot slot, float cellSize, bool port)
        {
            int x = slot.Cell / CitySimulation.GridSize, z = slot.Cell % CitySimulation.GridSize;
            float side = port && (slot.Layer & 1) != 0 ? .88f : -.88f;
            int level = port ? slot.Layer / 2 : slot.Layer;
            return new Vector3((x + .5f) * cellSize + side, WorldTerrain.SurfaceY(x, z) + .32f + .56f * level,
                (z + .5f) * cellSize);
        }

        internal bool Busy(int yard) => _active.ContainsKey(yard);

        internal Job Start(int yard, Transform truck, Vector3 drop)
        {
            var job = _pool.Count == 0 ? Create() : _pool.Pop();
            job.Yard = yard;
            job.Pickup = truck.TransformPoint(VehicleMeshFactory.ContainerTruckLoadCenter);
            job.Drop = drop;
            job.TrailerHeading = Vector3.ProjectOnPlane(truck.forward, Vector3.up).normalized;
            if (job.TrailerHeading == Vector3.zero) job.TrailerHeading = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, job.TrailerHeading);
            job.Side = Vector3.Dot(right, drop - job.Pickup) < 0f ? -right : right;
            job.Staging = job.Pickup + job.Side * 1.85f;
            job.Transfer.StartTruckUnload(1.1f, Vector3.Distance(job.Pickup + job.Side * 1.1f, drop));
            job.Body.gameObject.SetActive(true);
            _active.Add(yard, job);
            Sample(job, visible: true);
            return job;
        }

        internal void Update(Job job, float dt, bool visible)
        {
            job.Transfer.Advance(dt);
            Sample(job, visible);
        }

        private void Sample(Job job, bool visible)
        {
            float t = Mathf.Clamp01(job.Transfer.Progress);
            Vector3 load = job.Pickup;
            Vector3 face = -job.Side;
            Vector3 stand = job.Pickup + job.Side * ForkliftMeshFactory.Reach;
            Vector3 departure = job.Pickup + job.Side * 1.1f;
            departure.y += .20f;
            Vector3 liftedDrop = job.Drop + Vector3.up * .20f;
            switch (job.Transfer.Stage)
            {
                case RailForkliftStage.Approach:
                    stand = Vector3.Lerp(job.Staging, stand, t);
                    break;
                case RailForkliftStage.Lift:
                    load.y += .20f * t;
                    break;
                case RailForkliftStage.Carry:
                    // Back away from the trailer before turning into the yard.
                    if (t < .28f) load = Vector3.Lerp(job.Pickup + Vector3.up * .20f, departure, t / .28f);
                    else
                    {
                        load = Vector3.Lerp(departure, liftedDrop, (t - .28f) / .72f);
                        face = HorizontalDirection(departure, liftedDrop, face);
                    }
                    stand = load - face * ForkliftMeshFactory.Reach;
                    break;
                case RailForkliftStage.Lower:
                case RailForkliftStage.Place:
                    load = Vector3.Lerp(liftedDrop, job.Drop, job.Transfer.Stage == RailForkliftStage.Place ? 1f : t);
                    face = HorizontalDirection(departure, liftedDrop, face);
                    stand = load - face * ForkliftMeshFactory.Reach;
                    break;
            }

            stand.y = WorldTerrain.SurfaceY(stand.x, stand.z, _cellSize) + .055f;
            job.Body.SetPositionAndRotation(stand, Quaternion.LookRotation(face));
            job.Forks.localPosition = Vector3.up * Mathf.Max(.05f, load.y - stand.y - .40f);
            Vector3 cargoHeading = job.Transfer.Stage == RailForkliftStage.Lift ||
                job.Transfer.Stage == RailForkliftStage.Carry && t < .28f
                ? job.TrailerHeading : Vector3.Cross(face, Vector3.up);
            job.Cargo.SetPositionAndRotation(load, Quaternion.LookRotation(cargoHeading));
            SetVisible(job, visible);
        }

        internal static void SetVisible(Job job, bool visible)
        {
            if (job.Body.gameObject.activeSelf != visible) job.Body.gameObject.SetActive(visible);
            bool carry = visible && job.Transfer.Holder == RailContainerHolder.Forklift;
            if (job.Cargo.gameObject.activeSelf != carry) job.Cargo.gameObject.SetActive(carry);
        }

        private static Vector3 HorizontalDirection(Vector3 from, Vector3 to, Vector3 fallback)
        {
            Vector3 delta = Vector3.ProjectOnPlane(to - from, Vector3.up);
            return delta.sqrMagnitude < 1e-5f ? fallback : delta.normalized;
        }

        internal void Finish(Job job, bool applied)
        {
            _active.Remove(job.Yard);
            if (applied) job.Transfer.Place(true);
            else job.Transfer.Cancel();
            job.Body.gameObject.SetActive(false);
            job.Cargo.gameObject.SetActive(false);
            _pool.Push(job);
        }

        private Job Create()
        {
            if (_body == null)
            {
                var builder = new MeshBuilder();
                ForkliftMeshFactory.Build(builder, out _body, out _forks);
                builder.Clear();
                VehicleMeshFactory.AddFreightTruckLoad(builder);
                _load = new Mesh { name = "Truck ISO container" };
                builder.ApplyTo(_load);
            }
            var body = Add("Truck unloading forklift", _root, _body);
            return new Job
            {
                Body = body, Forks = Add("Fork carriage", body, _forks),
                Cargo = Add("Container on the forks", _root, _load)
            };
        }

        private Transform Add(string name, Transform parent, Mesh mesh)
        {
            var item = new GameObject(name);
            item.transform.SetParent(parent, false);
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            item.AddComponent<MeshRenderer>().sharedMaterial = _material;
            return item.transform;
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_root.gameObject);
            if (_body != null) UnityEngine.Object.Destroy(_body);
            if (_forks != null) UnityEngine.Object.Destroy(_forks);
            if (_load != null) UnityEngine.Object.Destroy(_load);
        }
    }
}
