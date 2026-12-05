using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity.V2
{
    internal sealed class RailAndLogisticsRendererV2 : IDisposable
    {
        private static readonly Color32 Steel = new Color32(137, 142, 145, 255), Timber = new Color32(96, 82, 71, 255);
        private readonly RailNetworkV2 _rail;
        private readonly FreightLogisticsV2 _freight;
        private readonly FarmLogisticsV2 _farm;
        private readonly List<Transform> _forklifts = new List<Transform>();
        private Mesh _forklift;
        private readonly List<(MeshFilter Filter, MeshRenderer Renderer)> _vessels =
            new List<(MeshFilter, MeshRenderer)>();
        private readonly MaterialPropertyBlock _vesselProperties = new MaterialPropertyBlock();
        private static readonly int FadeProperty = Shader.PropertyToID("_XCityFade");
        private readonly Mesh[] _watercraft = new Mesh[2];
        private readonly Dictionary<int, Mesh> _cargoShipsByLoad = new Dictionary<int, Mesh>(16);
        private readonly Material _material;
        private readonly Transform _root;
        private readonly RenderSlotPool _trackPool;
        private readonly List<RenderSlot> _track = new List<RenderSlot>();
        private readonly List<MeshFilter> _cars = new List<MeshFilter>();
        private readonly Mesh[] _stock = new Mesh[(int)RailStockModel.Count];
        private readonly MeshBuilder _builder = new MeshBuilder();
        private int _built;

        internal RailAndLogisticsRendererV2(Transform root, RailNetworkV2 rail, Material material, FreightLogisticsV2 freight = null, FarmLogisticsV2 farm = null)
        {
            _rail = rail;
            _freight = freight;
            _farm = farm;
            _material = material;
            _root = root;
            _trackPool = new RenderSlotPool(root, "V2 curved rail");
        }

        internal void Refresh(Vector3 view = default)
        {
            while (_built < _rail.Edges.Count)
            {
                if (_rail.TryGetEdge(_rail.Edges[_built], out var edge)) BuildTrack(edge.Curve);
                _built++;
            }
            int visible = 0;
            foreach (var train in _rail.Trains)
            {
                int count = _rail.CarCount(train);
                bool freight = _rail.IsFreight(train);
                for (int i = 0; i < count; i++)
                {
                    if (!_rail.SampleCar(train, i, out var front, out var rear, out _, out _)) continue;
                    if (visible == _cars.Count)
                    {
                        var go = new GameObject("V2 rail car");
                        go.transform.SetParent(_root, false);
                        go.AddComponent<MeshRenderer>().sharedMaterial = _material;
                        _cars.Add(go.AddComponent<MeshFilter>());
                    }
                    var filter = _cars[visible++];
                    var model = RailStockMeshes.Select(_rail.EngineOf(train), freight, i, count, false);
                    filter.sharedMesh = _stock[(int)model] ??= RailStockMeshes.Build(model, true);
                    var facing = RoadRibbonRenderer.Vector(front - rear);
                    if (!freight && _rail.EngineOf(train) == RailEngine.Legacy && i == count - 1 && i != 0) facing = -facing;
                    filter.transform.localPosition = RoadRibbonRenderer.Vector((front + rear) * .5f);
                    filter.transform.localRotation = Quaternion.LookRotation(facing, Vector3.up);
                    filter.transform.localScale = Vector3.one * (RailNetworkV2.CarSpacing / TransportRules.RailCarSpacing);
                    filter.gameObject.SetActive(true);
                }
            }
            for (int i = visible; i < _cars.Count; i++) _cars[i].gameObject.SetActive(false);
            RefreshVessels();
            int lifts = 0;
            var exports = _freight?.Active;
            for (int i = 0; i < exports?.Count; i++)
            {
                var job = exports[i];
                if (job.Unloading) ShowForklift(view, job.LoadingPosition, job.LoadingForward, job.LoadingSeconds, ref lifts);
            }
            var shipments = _farm?.Active;
            for (int i = 0; i < shipments?.Count; i++)
            {
                var job = shipments[i];
                if (job.Loading) ShowForklift(view, job.LoadingPosition, job.LoadingForward, job.LoadingSeconds, ref lifts);
            }
            for (int i = lifts; i < _forklifts.Count; i++) _forklifts[i].gameObject.SetActive(false);
        }

        private void ShowForklift(Vector3 view, Vec3 position, Vec3 heading, float time, ref int visible)
        {
            var truck = RoadRibbonRenderer.Vector(position);
            if ((truck - view).sqrMagnitude > 100 * 100 || heading.LengthSq < .01f) return;
            if (visible == _forklifts.Count)
            {
                var go = new GameObject("Cargo forklift");
                go.transform.SetParent(_root, false);
                go.AddComponent<MeshFilter>().sharedMesh = _forklift ??= BuildForklift();
                go.AddComponent<MeshRenderer>().sharedMaterial = _material;
                _forklifts.Add(go.transform);
            }
            var lift = _forklifts[visible++];
            var side = Vector3.Cross(Vector3.up, RoadRibbonRenderer.Vector(heading)).normalized;
            float t = Mathf.PingPong(time / 1.5f, 1);
            lift.localPosition = truck + side * Mathf.Lerp(4.5f, 7, t);
            lift.localRotation = Quaternion.LookRotation(time > 1.5f ? -side : side);
            if (!lift.gameObject.activeSelf) lift.gameObject.SetActive(true);
        }

        private Mesh BuildForklift()
        {
            // 1:1 standardized forklift: 2.60m (L) x 1.15m (W) x 2.10m (H)
            VehicleDimensions dim = VehicleScaleCatalog.Get(VehicleModelKind.Forklift);
            _builder.Clear();
            _builder.SetFrame(Vector3.zero, 0);
            var yellow = new Color32(219, 163, 49, 255);
            var tire = new Color32(52, 51, 51, 255);
            float halfW = dim.Width * 0.5f;
            float wheelW = 0.16f;
            float wheelX = halfW - wheelW * 0.5f;
            float bodyL = dim.Length * 0.64f;
            float rearZ = -dim.Length * 0.415f;
            float bodyCenterZ = rearZ + bodyL * 0.5f;
            float mastTopY = dim.Height;
            float forkL = dim.Length - bodyL;
            float forkStartZ = rearZ + bodyL;

            _builder.AddBox(new Vector3(0f, 0.48f, bodyCenterZ), new Vector3(dim.Width - 0.19f, 0.72f, bodyL), yellow, yellow);
            _builder.AddBox(new Vector3(0f, mastTopY - 0.12f, bodyCenterZ - 0.03f), new Vector3(dim.Width - 0.23f, 0.10f, 1.12f), yellow, yellow);
            _builder.AddBox(new Vector3(0f, 0.36f, forkStartZ + 0.02f), new Vector3(dim.Width - 0.39f, 0.16f, 0.08f), Steel, Steel);
            for (int side = -1; side <= 1; side += 2)
            {
                _builder.AddBox(new Vector3(side * 0.41f, 1.38f, rearZ + 0.30f), new Vector3(0.08f, 1.12f, 0.08f), Steel, Steel);
                _builder.AddBox(new Vector3(side * 0.36f, 0.26f + (mastTopY - 0.26f) * 0.5f, forkStartZ - 0.08f),
                    new Vector3(0.10f, mastTopY - 0.26f, 0.11f), Steel, Steel);
                _builder.AddBox(new Vector3(side * 0.26f, 0.14f, forkStartZ + forkL * 0.5f),
                    new Vector3(0.11f, 0.06f, forkL), Steel, Steel);
                for (int wheel = -1; wheel <= 1; wheel += 2)
                    _builder.AddBox(new Vector3(side * wheelX, 0.26f, bodyCenterZ + wheel * 0.54f),
                        new Vector3(wheelW, 0.52f, 0.52f), tire, tire);
            }
            var mesh = new Mesh { name = "Cargo forklift" };
            _builder.ApplyTo(mesh);
            return mesh;
        }

        private void RefreshVessels()
        {
            if (_freight == null) return;
            int visible = 0;
            var voyages = _freight.Active;
            for (int i = 0; i < voyages.Count; i++)
            {
                var voyage = voyages[i];
                if (!voyage.IsOnWater) continue;
                if (visible == _vessels.Count)
                {
                    var go = new GameObject("V2 watercraft");
                    go.transform.SetParent(_root, false);
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = _material;
                    _vessels.Add((go.AddComponent<MeshFilter>(), renderer));
                }
                var (filter, vesselRenderer) = _vessels[visible++];
                if (voyage.IsFerry)
                {
                    filter.sharedMesh = _watercraft[1] ??= WatercraftSystem.BuildLogisticsMesh(true);
                }
                else
                {
                    int load = Mathf.Clamp(voyage.DeckContainers, 0, 64);
                    if (!_cargoShipsByLoad.TryGetValue(load, out var cargoMesh))
                    {
                        cargoMesh = WatercraftSystem.BuildCargoShipMesh(load);
                        _cargoShipsByLoad.Add(load, cargoMesh);
                    }
                    filter.sharedMesh = cargoMesh;
                }
                filter.transform.localPosition = RoadRibbonRenderer.Vector(voyage.VesselPosition);
                var fwd = RoadRibbonRenderer.Vector(voyage.VesselForward);
                if (fwd.sqrMagnitude > 1e-4f)
                    filter.transform.localRotation = Quaternion.LookRotation(fwd, Vector3.up);
                filter.transform.localScale = Vector3.one * 4;
                _vesselProperties.SetFloat(FadeProperty, Mathf.SmoothStep(0, 1, voyage.HorizonFade));
                vesselRenderer.SetPropertyBlock(_vesselProperties);
                filter.gameObject.SetActive(true);
            }
            for (int i = visible; i < _vessels.Count; i++) _vessels[i].Filter.gameObject.SetActive(false);
        }

        private void BuildTrack(CubicBezier3D curve)
        {
            AddTrackMesh(_builder, curve, Flush);
            if (_builder.VertexCount > 0) Flush();
        }

        internal static void AddTrackMesh(MeshBuilder builder, CubicBezier3D curve, Action flush = null)
        {
            curve.SampleAtDistance(0, out var previous, out var direction);
            for (float s = 0; s < curve.Length;)
            {
                float next = Math.Min(curve.Length, s + 1.5f);
                curve.SampleAtDistance(next, out var position, out var tangent);
                var a = RoadRibbonRenderer.Vector(previous);
                var b = RoadRibbonRenderer.Vector(position);
                var rightA = new Vector3(direction.Z, 0, -direction.X).normalized;
                var rightB = new Vector3(tangent.Z, 0, -tangent.X).normalized;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float offset = sign * .72f;
                    builder.AddQuad(a + rightA * (offset - .05f), b + rightB * (offset - .05f),
                        b + rightB * (offset + .05f), a + rightA * (offset + .05f), Vector3.up, Steel);
                }
                var cross = rightA * 1.17f;
                var half = RoadRibbonRenderer.Vector(direction) * .14f;
                a -= Vector3.up * .04f;
                builder.AddQuad(a - cross - half, a + cross - half, a + cross + half, a - cross + half, Vector3.up, Timber);
                if (builder.VertexCount >= 60000) flush?.Invoke();
                s = next;
                previous = position;
                direction = tangent;
            }
        }

        private void Flush()
        {
            var slot = _trackPool.Acquire(Vector3.zero, _material, ShadowCastingMode.Off, true);
            _builder.ApplyTo(slot.Mesh);
            _track.Add(slot);
            _builder.Clear();
        }

        public void Dispose()
        {
            foreach (var lift in _forklifts) UnityEngine.Object.Destroy(lift.gameObject);
            if (_forklift != null) UnityEngine.Object.Destroy(_forklift);
            foreach (var vessel in _vessels) UnityEngine.Object.Destroy(vessel.Filter.gameObject);
            foreach (var mesh in _watercraft) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            foreach (var mesh in _cargoShipsByLoad.Values) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            _cargoShipsByLoad.Clear();
            foreach (var car in _cars) UnityEngine.Object.Destroy(car.gameObject);
            foreach (var mesh in _stock) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            foreach (var page in _track)
            {
                var slot = page;
                _trackPool.Release(ref slot);
            }
            _trackPool.Dispose();
        }
    }
}
