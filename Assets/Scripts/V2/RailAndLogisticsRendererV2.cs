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
        private readonly List<(MeshFilter Filter, MeshRenderer Renderer)> _vessels =
            new List<(MeshFilter, MeshRenderer)>();
        private readonly MaterialPropertyBlock _vesselProperties = new MaterialPropertyBlock();
        private static readonly int FadeProperty = Shader.PropertyToID("_XCityFade");
        private readonly Mesh[] _watercraft = new Mesh[2];
        private readonly Material _material;
        private readonly Transform _root;
        private readonly RenderSlotPool _trackPool;
        private readonly List<RenderSlot> _track = new List<RenderSlot>();
        private readonly List<MeshFilter> _cars = new List<MeshFilter>();
        private readonly Mesh[] _stock = new Mesh[(int)RailStockModel.Count];
        private readonly MeshBuilder _builder = new MeshBuilder();
        private int _built;

        internal RailAndLogisticsRendererV2(Transform root, RailNetworkV2 rail, Material material, FreightLogisticsV2 freight = null)
        {
            _rail = rail;
            _freight = freight;
            _material = material;
            _root = root;
            _trackPool = new RenderSlotPool(root, "V2 curved rail");
        }

        internal void Refresh()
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
        }

        private void RefreshVessels()
        {
            if (_freight == null) return;
            int visible = 0;
            foreach (var voyage in _freight.Active)
            {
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
                int model = voyage.IsFerry ? 1 : 0;
                filter.sharedMesh = _watercraft[model] ??= WatercraftSystem.BuildLogisticsMesh(voyage.IsFerry);
                filter.transform.localPosition = RoadRibbonRenderer.Vector(voyage.VesselPosition);
                filter.transform.localRotation = Quaternion.LookRotation(RoadRibbonRenderer.Vector(voyage.VesselForward), Vector3.up);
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
            foreach (var vessel in _vessels) UnityEngine.Object.Destroy(vessel.Filter.gameObject);
            foreach (var mesh in _watercraft) if (mesh != null) UnityEngine.Object.Destroy(mesh);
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
