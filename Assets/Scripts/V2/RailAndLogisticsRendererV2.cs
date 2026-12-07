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
        private FreightLogisticsV2 _freight;
        private FarmLogisticsV2 _farm;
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
        private const int StockBatchSize = 128;
        private static readonly int NightProperty = Shader.PropertyToID("_XCityNight");
        private readonly Material _railBodyMaterial;
        private readonly Material _railGlowMaterial;
        private readonly (Mesh Body, Mesh Glow)[] _stock = new (Mesh, Mesh)[RailStockCatalog.ModelCount + 3];
        private readonly Matrix4x4[][] _stockMatrices;
        private readonly int[] _stockCounts;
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
            for (int i = 0; i < RailStockCatalog.ModelCount; i++)
                _stock[i] = RailStockMeshes.Build((RailStockId)i);
            _stock[RailStockCatalog.ModelCount] = RailStockMeshes.Build(RailStockId.LocomotiveDiesel, RailNetworkV2.CarSpacing);
            _stock[RailStockCatalog.ModelCount + 1] = RailStockMeshes.Build(RailStockId.PassengerHardSeat, RailNetworkV2.CarSpacing);
            _stock[RailStockCatalog.ModelCount + 2] = RailStockMeshes.Build(RailStockId.FreightOpen, RailNetworkV2.CarSpacing);

            if (SystemInfo.supportsInstancing)
            {
                // Use the ship-ready VertexColor instancing variant already retained by the fleet.
                var instanced = Resources.Load<Material>("XCityVertexColorInstanced");
                if (instanced != null)
                {
                    _railBodyMaterial = new Material(instanced) { enableInstancing = true };
                    _stockMatrices = new Matrix4x4[_stock.Length][];
                    _stockCounts = new int[_stock.Length];
                    for (int i = 0; i < _stock.Length; i++) _stockMatrices[i] = new Matrix4x4[StockBatchSize];
                }
            }

            var glow = Resources.Load<Shader>("XCityGlow");
            if (glow != null) _railGlowMaterial = new Material(glow);
        }

        internal void RebindLogistics(FreightLogisticsV2 freight, FarmLogisticsV2 farm)
        {
            _freight = freight;
            _farm = farm;
            ClearTrack();
        }

        internal void Refresh(Vector3 view = default)
        {
            while (_built < _rail.Edges.Count)
            {
                if (_rail.TryGetEdge(_rail.Edges[_built], out var edge)) BuildTrack(edge.Curve);
                _built++;
            }
            DrawRailStock();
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

        private void DrawRailStock()
        {
            var trains = _rail.Trains;
            if (trains.Count == 0) return;
            Matrix4x4 world = _root.localToWorldMatrix;
            int layer = _root.gameObject.layer;
            bool night = _railGlowMaterial != null && Shader.GetGlobalFloat(NightProperty) > .001f;
            for (int t = 0; t < trains.Count; t++)
            {
                var train = trains[t];
                int count = _rail.CarCount(train);
                bool freight = _rail.IsFreight(train);
                for (int i = 0; i < count; i++)
                {
                    if (!_rail.SampleCar(train, i, out var front, out var rear, out _, out _)) continue;
                    var facing = RoadRibbonRenderer.Vector(front - rear);
                    if (facing.sqrMagnitude < 1e-6f) continue;
                    int stock = _rail.TryGetUnitStockId(train, i, out var id) ? (int)id :
                        RailStockCatalog.ModelCount + (i == 0 ? 0 : freight ? 2 : 1);
                    var unit = _stock[stock];
                    Matrix4x4 pose = world * Matrix4x4.TRS(RoadRibbonRenderer.Vector((front + rear) * .5f),
                        Quaternion.LookRotation(facing, Vector3.up), Vector3.one);
                    if (_stockMatrices == null)
                        Graphics.DrawMesh(unit.Body, pose, _material, layer);
                    else
                    {
                        int slot = _stockCounts[stock]++;
                        _stockMatrices[stock][slot] = pose;
                        if (slot + 1 == StockBatchSize) DrawStockBatch(stock, layer);
                    }
                    if (night && unit.Glow != null)
                        Graphics.DrawMesh(unit.Glow, pose, _railGlowMaterial, layer, null, 0, null,
                            ShadowCastingMode.Off, false, null, LightProbeUsage.Off, null);
                }
            }
            if (_stockMatrices == null) return;
            for (int i = 0; i < _stock.Length; i++)
                if (_stockCounts[i] != 0) DrawStockBatch(i, layer);
        }

        private void DrawStockBatch(int stock, int layer)
        {
            Graphics.DrawMeshInstanced(_stock[stock].Body, 0, _railBodyMaterial, _stockMatrices[stock], _stockCounts[stock],
                null, ShadowCastingMode.On, true, layer, null, LightProbeUsage.Off);
            _stockCounts[stock] = 0;
        }

        private void ShowForklift(Vector3 view, Vec3 position, Vec3 heading, float time, ref int visible)
        {
            var truck = RoadRibbonRenderer.Vector(position);
            if ((truck - view).sqrMagnitude > 100 * 100 || heading.LengthSq < .01f) return;
            if (visible == _forklifts.Count)
            {
                var go = new GameObject("Cargo forklift");
                go.transform.SetParent(_root, false);
                go.AddComponent<MeshFilter>().sharedMesh = _forklift ??= ForkliftMeshFactory.Build(_builder);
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

        private void RefreshVessels()
        {
            int visible = 0;
            var voyages = _freight?.Active;
            for (int i = 0; i < voyages?.Count; i++)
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

        private void ClearTrack()
        {
            for (int i = 0; i < _track.Count; i++)
            {
                var slot = _track[i];
                _trackPool.Release(ref slot);
            }
            _track.Clear();
            _built = 0;
        }

        public void Dispose()
        {
            foreach (var lift in _forklifts) UnityEngine.Object.Destroy(lift.gameObject);
            if (_forklift != null) UnityEngine.Object.Destroy(_forklift);
            foreach (var vessel in _vessels) UnityEngine.Object.Destroy(vessel.Filter.gameObject);
            foreach (var mesh in _watercraft) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            foreach (var mesh in _cargoShipsByLoad.Values) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            _cargoShipsByLoad.Clear();
            foreach (var (body, glow) in _stock)
            {
                UnityEngine.Object.Destroy(body);
                if (glow != null) UnityEngine.Object.Destroy(glow);
            }
            if (_railBodyMaterial != null) UnityEngine.Object.Destroy(_railBodyMaterial);
            if (_railGlowMaterial != null) UnityEngine.Object.Destroy(_railGlowMaterial);
            ClearTrack();
            _trackPool.Dispose();
        }
    }
}
