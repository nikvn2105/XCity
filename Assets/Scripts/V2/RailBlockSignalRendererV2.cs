using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity.V2
{
    internal sealed class RailBlockSignalRendererV2 : IDisposable
    {
        private const float DrawDistanceSq = 320f * 320f;
        private readonly RailNetworkV2 _rail;
        private readonly ContinuousHeightmap _terrain;
        private readonly Transform _root;
        private readonly Material _surface, _glow;
        private readonly Mesh _post, _green, _red;
        private readonly List<(Vector3 Position, Matrix4x4 Pose)> _locations =
            new List<(Vector3, Matrix4x4)>();
        private int _layoutVersion = -1, _terrainVersion = -1;

        internal RailBlockSignalRendererV2(RailNetworkV2 rail, Transform root, Material surface, Shader glow,
            ContinuousHeightmap terrain)
        {
            _rail = rail;
            _root = root;
            _surface = surface;
            _terrain = terrain;
            if (glow == null) return;

            _glow = new Material(glow);
            _glow.SetFloat("_XCityRailSignal", 1f);
            var builder = new MeshBuilder();
            var concrete = new Color32(126, 127, 122, 255);
            var post = new Color32(86, 92, 93, 255);
            var housing = new Color32(37, 43, 46, 255);
            var glass = new Color32(22, 28, 28, 255);

            builder.AddBox(new Vector3(0f, -.02f, 0f), new Vector3(.34f, .34f, .34f), concrete, concrete);
            builder.AddBox(new Vector3(0f, 1.16f, 0f), new Vector3(.11f, 2.26f, .11f), post, post);
            builder.AddBox(new Vector3(0f, 2.42f, 0f), new Vector3(.34f, .59f, .22f), housing, post);
            AddLens(builder, 2.55f, -.112f, .105f, glass);
            AddLens(builder, 2.30f, -.112f, .105f, glass);
            builder.AddBox(new Vector3(0f, 2.665f, -.16f), new Vector3(.29f, .045f, .21f), housing, post);
            builder.AddBox(new Vector3(0f, 2.415f, -.16f), new Vector3(.29f, .045f, .21f), housing, post);
            _post = Finish(builder, "Rail signal post");

            AddLens(builder, 2.55f, -.119f, .091f, new Color32(255, 42, 34, 246));
            _red = Finish(builder, "Rail signal red");
            AddLens(builder, 2.30f, -.119f, .091f, new Color32(40, 242, 113, 246));
            _green = Finish(builder, "Rail signal green");
        }

        private static void AddLens(MeshBuilder builder, float y, float z, float radius, Color32 color)
        {
            var center = new Vector3(0f, y, z);
            var a = center + Vector3.right * radius;
            for (int i = 1; i <= 8; i++)
            {
                float radians = i * (Mathf.PI / 4f);
                var b = center + new Vector3(Mathf.Cos(radians), Mathf.Sin(radians), 0f) * radius;
                builder.AddTriangle(center, a, b, -Vector3.forward, color);
                a = b;
            }
        }

        private static Mesh Finish(MeshBuilder builder, string name)
        {
            var mesh = new Mesh { name = name };
            builder.ApplyTo(mesh);
            builder.Clear();
            return mesh;
        }

        private void RebuildLocations(IReadOnlyList<RailBlockSignal> signals)
        {
            _layoutVersion = _rail.BlockSignalLayoutVersion;
            _terrainVersion = _terrain?.Version ?? 0;
            _locations.Clear();
            for (int i = 0; i < signals.Count; i++)
            {
                var signal = signals[i];
                _rail.TryGetEdge(signal.EdgeId, out var edge);
                float station = Math.Min(edge.Curve.Length * .25f, 2f);
                edge.Curve.SampleAtDistance(signal.Forward ? station : edge.Curve.Length - station, out var p, out var t);
                var facing = RoadRibbonRenderer.Vector(signal.Forward ? t : t * -1f);
                facing.y = 0f;
                if (facing.sqrMagnitude < 1e-6f) facing = Vector3.forward;
                var right = Vector3.Cross(Vector3.up, facing).normalized;
                var position = RoadRibbonRenderer.Vector(p) + right * 1.95f;
                if (_terrain != null)
                    position.y = Mathf.Max(position.y - .25f, _terrain.SampleHeight(position.x, position.z));
                _locations.Add((position, Matrix4x4.TRS(position, Quaternion.LookRotation(facing), Vector3.one)));
            }
        }

        internal void Refresh(Vector3 view)
        {
            if (_glow == null) return;
            var signals = _rail.BlockSignals;
            if (_layoutVersion != _rail.BlockSignalLayoutVersion || _terrainVersion != (_terrain?.Version ?? 0))
                RebuildLocations(signals);
            int layer = _root.gameObject.layer;
            Matrix4x4 world = _root.localToWorldMatrix;
            for (int i = 0; i < signals.Count; i++)
            {
                var location = _locations[i];
                if ((location.Position - view).sqrMagnitude > DrawDistanceSq) continue;
                Matrix4x4 pose = world * location.Pose;
                Graphics.DrawMesh(_post, pose, _surface, layer, null, 0, null, ShadowCastingMode.Off,
                    false, null, LightProbeUsage.Off, null);
                Graphics.DrawMesh(signals[i].IsOccupied ? _red : _green, pose, _glow, layer, null, 0, null,
                    ShadowCastingMode.Off, false, null, LightProbeUsage.Off, null);
            }
        }

        public void Dispose()
        {
            if (_glow == null) return;
            UnityEngine.Object.Destroy(_post);
            UnityEngine.Object.Destroy(_red);
            UnityEngine.Object.Destroy(_green);
            UnityEngine.Object.Destroy(_glow);
        }
    }
}
