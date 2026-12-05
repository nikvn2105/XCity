using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity.V2
{
    internal sealed class CitizenRendererV2 : IDisposable
    {
        private readonly CitizenSimulationV2 _citizens;
        private readonly RenderSlotPool _pool;
        private readonly Material _material;
        private readonly MeshBuilder _mesh = new MeshBuilder();
        private readonly System.Collections.Generic.List<RenderSlot> _pages = new System.Collections.Generic.List<RenderSlot>();
        private Vector3[] _vertices = Array.Empty<Vector3>();

        internal CitizenRendererV2(Transform root, CitizenSimulationV2 citizens, Material material)
        {
            _citizens = citizens;
            _material = material;
            _pool = new RenderSlotPool(root, "V2 pedestrians");
        }

        internal void UpdateMesh()
        {
            _mesh.Clear();
            int page = 0;
            foreach (var id in _citizens.Citizens)
            {
                if (!_citizens.SampleCitizenPose(id, out var p, out var f, out float phase)) continue;
                var template = CitizenMeshFactory.GetArchetype(_citizens.GetArchetype(id));
                if (_mesh.VertexCount + template.Triangles.Length >= 65000) Flush(ref page);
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
                    int a = template.Triangles[i], b = template.Triangles[i + 1], c = template.Triangles[i + 2];
                    var normal = Vector3.Cross(_vertices[b] - _vertices[a], _vertices[c] - _vertices[a]).normalized;
                    _mesh.AddTriangleColors(_vertices[a], _vertices[b], _vertices[c], template.Colors[a], template.Colors[b],
                        template.Colors[c], normal);
                }
            }
            if (_mesh.VertexCount > 0) Flush(ref page);
            while (_pages.Count > page)
            {
                int last = _pages.Count - 1;
                var slot = _pages[last];
                _pool.Release(ref slot);
                _pages.RemoveAt(last);
            }
        }

        private void Flush(ref int page)
        {
            if (page == _pages.Count) _pages.Add(_pool.Acquire(Vector3.zero, _material, ShadowCastingMode.Off, true));
            _mesh.ApplyTo(_pages[page++].Mesh);
            _mesh.Clear();
        }

        public void Dispose()
        {
            foreach (var page in _pages)
            {
                var slot = page;
                _pool.Release(ref slot);
            }
            _pages.Clear();
            _pool.Dispose();
        }
    }
}
