using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace XCity.V2
{
    internal sealed class TrafficLightRendererV2 : IDisposable
    {
        private readonly GameObject _root;
        private readonly MeshBuilder _geometry = new MeshBuilder(), _halos = new MeshBuilder();
        private readonly Mesh _mesh, _glow;
        private readonly Material _paint, _emission;
        private readonly TrafficSignalSystemV2 _signals;
        private readonly List<Head> _heads = new List<Head>();
        private static readonly Color32 Pole = new Color32(54, 63, 69, 255);
        private static readonly Color32[] Lit = { new Color32(255, 58, 45, 3), new Color32(255, 188, 50, 3), new Color32(77, 246, 125, 3) };
        private static readonly Color32[] Dark = { new Color32(88, 35, 31, 255), new Color32(76, 60, 26, 255), new Color32(29, 73, 48, 255) };
        private sealed class Head
        {
            internal readonly List<LaneId> Lanes = new List<LaneId>();
            internal int Vertex, GlowVertex, Lamp = -1;
        }
        internal TrafficLightRendererV2(RoadNetworkV2 network, LaneGraph graph, TrafficSignalSystemV2 signals, Transform parent)
        {
            _signals = signals;
            _root = new GameObject("V2 traffic signals");
            _root.transform.SetParent(parent, false);
            _paint = new Material(Resources.Load<Shader>("XCityVertexColor"));
            _emission = new Material(Resources.Load<Shader>("XCityGlow"));
            _mesh = Layer("Signal heads", _paint);
            _glow = Layer("Signal glow", _emission);
            var incoming = new Dictionary<(EntityId, EntityId), Head>();
            foreach (var lane in graph.EdgeLanes)
            {
                if (!network.TryGetNode(lane.ToNode, out var node) || !node.HasTrafficLight) continue;
                var key = (lane.ToNode, lane.EdgeId);
                if (!incoming.TryGetValue(key, out var head)) incoming.Add(key, head = new Head());
                head.Lanes.Add(lane.Id);
            }
            var nodes = new List<EntityId>();
            network.CopyNodeIds(nodes);
            foreach (var id in nodes)
            {
                if (signals.GetPhaseCount(id) == 0) continue;
                foreach (var arm in JunctionSolver.Solve(network, id).Arms)
                    if (incoming.TryGetValue((id, arm.EdgeId), out var head)) AddHead(head, arm);
            }
            _geometry.ApplyTo(_mesh); _halos.ApplyTo(_glow);
            Update();
        }
        private Mesh Layer(string name, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return mesh;
        }
        private void AddHead(Head head, JunctionArm arm)
        {
            var foot = RoadRibbonRenderer.Vector(arm.RightOuterEdge);
            var face = RoadRibbonRenderer.Vector(arm.OutwardTangent);
            face.y = 0; face.Normalize();
            var side = Vector3.Cross(Vector3.up, face);
            _geometry.AddBox(foot + Vector3.up * 1.5f, new Vector3(.14f, 3, .14f), Pole, Pole);
            var body = foot + Vector3.up * 2.8f;
            _geometry.AddBox(body, new Vector3(.35f, .9f, .35f), Pole, Pole);
            head.Vertex = _geometry.VertexCount; head.GlowVertex = _halos.VertexCount;
            for (int i = 0; i < 3; i++)
            {
                var lens = body + Vector3.up * ((1 - i) * .27f) + face * .26f;
                var w = side * .1f; var h = Vector3.up * .1f;
                _geometry.AddQuad(lens - w - h, lens - w + h, lens + w + h, lens + w - h, face, Dark[i]);
                w *= 2; h *= 2; lens += face * .01f;
                // Each triangle has one bright centre and two transparent rim vertices.
                _halos.AddTriangle(lens, lens - w - h, lens - w + h, face, default);
                _halos.AddTriangle(lens, lens - w + h, lens + w + h, face, default);
                _halos.AddTriangle(lens, lens + w + h, lens + w - h, face, default);
                _halos.AddTriangle(lens, lens + w - h, lens - w - h, face, default);
            }
            _heads.Add(head);
        }
        internal void Update()
        {
            if (!_signals.IsCurrent) { _root.SetActive(false); return; }
            bool changed = false;
            foreach (var head in _heads)
            {
                int lamp = 0;
                foreach (var lane in head.Lanes)
                {
                    var a = _signals.GetIncomingLaneAspect(lane);
                    if (a == SignalAspect.Green) { lamp = 2; break; }
                    if (a == SignalAspect.Yellow) lamp = 1;
                }
                if (lamp == head.Lamp) continue;
                head.Lamp = lamp; changed = true;
                for (int i = 0; i < 3; i++)
                {
                    _geometry.SetVertexColor(head.Vertex + 4 * i, 4, i == lamp ? Lit[i] : Dark[i]);
                    Color32 color = i == lamp ? Lit[i] : default;
                    if (i == lamp) color.a = 255;
                    for (int j = 0; j < 4; j++) _halos.SetVertexColor(head.GlowVertex + 12 * i + 3 * j, 1, color);
                }
            }
            if (changed) { _geometry.ApplyColors(_mesh); _halos.ApplyColors(_glow); }
        }
        public void Dispose()
        {
            Object.Destroy(_mesh); Object.Destroy(_glow); Object.Destroy(_emission); Object.Destroy(_paint); Object.Destroy(_root);
        }
    }
}
