using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity.V2
{
    internal sealed class CitizenRendererV2 : IDisposable
    {
        private const MeshUpdateFlags DynamicMeshFlags =
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
        private static readonly Bounds CityBounds = new Bounds(
            new Vector3(MapGenerator.Size * 2f, 224f, MapGenerator.Size * 2f),
            new Vector3(MapGenerator.Size * 4f, 576f, MapGenerator.Size * 4f));

        private readonly CitizenSimulationV2 _citizens;
        private readonly RenderSlotPool _pool;
        private readonly Material _material;
        private readonly List<Vector3> _positions = new List<Vector3>(1024);
        private readonly List<Vector3> _normals = new List<Vector3>(1024);
        private readonly List<Color32> _colors = new List<Color32>(1024);
        private readonly List<int> _triangles = new List<int>(1536);
        private readonly List<RenderSlot> _pages = new List<RenderSlot>();
        private readonly List<int> _pageVertexCounts = new List<int>();
        private Vector3[] _vertices = Array.Empty<Vector3>();

        internal CitizenRendererV2(Transform root, CitizenSimulationV2 citizens, Material material)
        {
            _citizens = citizens;
            _material = material;
            _pool = new RenderSlotPool(root, "V2 pedestrians");
        }

        internal void UpdateMesh()
        {
            ClearBuffers();
            int page = 0;
            var citizens = _citizens.Citizens;
            for (int c = 0; c < citizens.Count; c++)
            {
                var id = citizens[c];
                if (!_citizens.SampleCitizenPose(id, out var p, out var f, out float phase)) continue;
                var template = CitizenMeshFactory.GetArchetype(_citizens.GetArchetype(id));
                if (_positions.Count + template.Triangles.Length >= 65000) Flush(ref page);
                if (_vertices.Length < template.Vertices.Length) Array.Resize(ref _vertices, template.Vertices.Length);
                var position = RoadRibbonRenderer.Vector(p) + Vector3.up * .18f;
                var facing = Quaternion.LookRotation(RoadRibbonRenderer.Vector(f), Vector3.up);
                float stride = Mathf.Sin(phase);
                for (int i = 0; i < template.Vertices.Length; i++)
                {
                    byte part = template.PartIds[i];
                    float angle = part switch
                    {
                        CitizenMeshFactory.PartLeftLeg => stride * template.LegSwingDeg,
                        CitizenMeshFactory.PartRightLeg => -stride * template.LegSwingDeg,
                        CitizenMeshFactory.PartLeftArm => -stride * template.ArmSwingDeg,
                        CitizenMeshFactory.PartRightArm => stride * template.ArmSwingDeg * template.RightArmSwingScale,
                        CitizenMeshFactory.PartTorso => template.BaseTorsoPitch,
                        _ => 0
                    };
                    var pivot = template.Pivots[part];
                    _vertices[i] = position + facing *
                        ((pivot + Quaternion.Euler(angle, 0, 0) * (template.Vertices[i] - pivot)) * (1.75f / .58f));
                }
                for (int i = 0; i < template.Triangles.Length; i += 3)
                {
                    int a = template.Triangles[i], b = template.Triangles[i + 1], cIdx = template.Triangles[i + 2];
                    Vector3 va = _vertices[a], vb = _vertices[b], vc = _vertices[cIdx];
                    var normal = Vector3.Cross(vb - va, vc - va).normalized;
                    int index = _positions.Count;
                    _positions.Add(va);
                    _positions.Add(vb);
                    _positions.Add(vc);
                    _normals.Add(normal);
                    _normals.Add(normal);
                    _normals.Add(normal);
                    _colors.Add(template.Colors[a]);
                    _colors.Add(template.Colors[b]);
                    _colors.Add(template.Colors[cIdx]);
                    _triangles.Add(index);
                    _triangles.Add(index + 1);
                    _triangles.Add(index + 2);
                }
            }
            if (_positions.Count > 0) Flush(ref page);
            while (_pages.Count > page)
            {
                int last = _pages.Count - 1;
                var slot = _pages[last];
                _pool.Release(ref slot);
                _pages.RemoveAt(last);
                _pageVertexCounts.RemoveAt(last);
            }
        }

        private void ClearBuffers()
        {
            _positions.Clear();
            _normals.Clear();
            _colors.Clear();
            _triangles.Clear();
        }

        private void Flush(ref int page)
        {
            if (page == _pages.Count)
            {
                var slot = _pool.Acquire(Vector3.zero, _material, ShadowCastingMode.Off, true);
                slot.Mesh.bounds = CityBounds;
                _pages.Add(slot);
                _pageVertexCounts.Add(-1);
            }

            Mesh mesh = _pages[page].Mesh;
            int count = _positions.Count;
            bool topologyChanged = _pageVertexCounts[page] != count;
            if (topologyChanged)
            {
                mesh.Clear();
                mesh.indexFormat = count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            }
            mesh.SetVertices(_positions, 0, count, DynamicMeshFlags);
            mesh.SetNormals(_normals, 0, count, DynamicMeshFlags);
            mesh.SetColors(_colors, 0, count, DynamicMeshFlags);
            if (topologyChanged)
            {
                mesh.SetTriangles(_triangles, 0, false);
                mesh.bounds = CityBounds;
                _pageVertexCounts[page] = count;
            }
            page++;
            ClearBuffers();
        }

        public void Dispose()
        {
            foreach (var page in _pages)
            {
                var slot = page;
                _pool.Release(ref slot);
            }
            _pages.Clear();
            _pageVertexCounts.Clear();
            _pool.Dispose();
        }
    }
}
