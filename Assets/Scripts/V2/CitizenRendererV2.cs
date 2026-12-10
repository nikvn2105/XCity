using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace XCity.V2
{
    internal sealed class CitizenRendererV2 : IDisposable
    {
        private const int ArchetypeCount = 18;
        private const int MaxBatchSize = 1023;
        private const float CitizenScale = 1.75f / .58f;
        private const MeshUpdateFlags DynamicMeshFlags =
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
        private static readonly Bounds CityBounds = new Bounds(
            new Vector3(MapGenerator.Size * 2f, 224f, MapGenerator.Size * 2f),
            new Vector3(MapGenerator.Size * 4f, 576f, MapGenerator.Size * 4f));
        private static readonly int InstancePhasePropId = Shader.PropertyToID("_InstancePhase");

        private readonly CitizenSimulationV2 _citizens;
        private readonly RenderSlotPool _pool;
        private readonly Material _material;
        private readonly Material _instancedMaterial;
        private readonly Mesh[] _archetypeMeshes = new Mesh[ArchetypeCount];
        private readonly List<Matrix4x4>[] _archetypeMatrices = new List<Matrix4x4>[ArchetypeCount];
        private readonly List<float>[] _archetypePhases = new List<float>[ArchetypeCount];
        private readonly Matrix4x4[] _drawMatrices = new Matrix4x4[MaxBatchSize];
        private readonly float[] _drawPhases = new float[MaxBatchSize];
        private readonly MaterialPropertyBlock _instanceProps = new MaterialPropertyBlock();
        private readonly List<Vector3> _positions = new List<Vector3>(1024);
        private readonly List<Vector3> _normals = new List<Vector3>(1024);
        private readonly List<Color32> _colors = new List<Color32>(1024);
        private readonly List<int> _triangles = new List<int>(1536);
        private readonly List<RenderSlot> _pages = new List<RenderSlot>();
        private readonly List<int> _pageVertexCounts = new List<int>();
        private Vector3[] _vertices = Array.Empty<Vector3>();
        private EntityId _hiddenCitizen;
        internal int LastRenderedCount { get; private set; }

        internal void SetHiddenCitizen(EntityId id) => _hiddenCitizen = id;

        internal CitizenRendererV2(Transform root, CitizenSimulationV2 citizens, Material material)
        {
            _citizens = citizens;
            _material = material;
            _pool = new RenderSlotPool(root, "V2 pedestrians");
            // XCityVertexColorInstanced.mat retains the keyword-free INSTANCING_ON variant under Strip Unused.
            // shortcut: If the source uses a shader keyword, add a second Resources material with that keyword and instancing enabled.
            _instancedMaterial = new Material(material) { enableInstancing = true };
            for (int a = 0; a < ArchetypeCount; a++)
            {
                _archetypeMeshes[a] = BuildArchetypeMesh(CitizenMeshFactory.GetArchetype(a), a);
                _archetypeMatrices[a] = new List<Matrix4x4>(32);
                _archetypePhases[a] = new List<float>(32);
            }
        }

        private static Mesh BuildArchetypeMesh(CitizenTemplate template, int index)
        {
            int count = template.Vertices.Length;
            var verts = new Vector3[count];
            var norms = new Vector3[count];
            var uvs = new Vector2[count];
            Quaternion torsoPitch = Quaternion.Euler(template.BaseTorsoPitch, 0f, 0f);
            Vector3 torsoPivot = template.Pivots[CitizenMeshFactory.PartTorso];
            float legSwingRad = template.LegSwingDeg * Mathf.Deg2Rad;
            float armSwingRad = template.ArmSwingDeg * Mathf.Deg2Rad;
            for (int i = 0; i < count; i++)
            {
                Vector3 v = template.Vertices[i];
                Vector3 n = template.Normals[i];
                byte part = template.PartIds[i];
                if (part == CitizenMeshFactory.PartTorso && template.BaseTorsoPitch != 0f)
                {
                    v = torsoPivot + torsoPitch * (v - torsoPivot);
                    n = torsoPitch * n;
                }
                verts[i] = v * CitizenScale;
                norms[i] = n;

                // UV0.x = signed fore/aft stride swing amplitude (meters), UV0.y = vertical bounce mask (0 for ground shadow).
                float distBelowPivot = Mathf.Max(0f, (template.Pivots[part].y - template.Vertices[i].y) * CitizenScale);
                float swingAmp = part switch
                {
                    CitizenMeshFactory.PartLeftLeg => distBelowPivot * legSwingRad,
                    CitizenMeshFactory.PartRightLeg => -distBelowPivot * legSwingRad,
                    CitizenMeshFactory.PartLeftArm => -distBelowPivot * armSwingRad,
                    CitizenMeshFactory.PartRightArm => distBelowPivot * armSwingRad * template.RightArmSwingScale,
                    _ => 0f
                };
                uvs[i] = new Vector2(swingAmp, part == CitizenMeshFactory.PartShadow ? 0f : 1f);
            }
            var mesh = new Mesh { name = "V2 citizen archetype " + index };
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.colors32 = template.Colors;
            mesh.triangles = template.Triangles;
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        internal void UpdateMesh() => UpdateMesh(Vector3.zero, 0f, 0, 3);

        internal void UpdateMesh(Vector3 focusPoint, float cameraDistance, int population, int graphicsLevel = 2, float detailScale = 1f)
        {
            var citizens = _citizens.Citizens;
            bool useBudget = cameraDistance > 0f;
            var budget = AdaptiveAgentBudget.Evaluate(cameraDistance, population, 0, citizens.Count, graphicsLevel, detailScale);
            if (useBudget && budget.MaxVisibleCitizens <= 0)
            {
                if (_pages.Count > 0) ReleasePages();
                LastRenderedCount = 0;
                return;
            }
            if (SystemInfo.supportsInstancing)
            {
                if (_pages.Count > 0) ReleasePages();
                for (int a = 0; a < ArchetypeCount; a++)
                {
                    _archetypeMatrices[a].Clear();
                    _archetypePhases[a].Clear();
                }

                const float twoPi = Mathf.PI * 2f;
                int drawn = 0;
                int totalCitizens = citizens.Count;
                for (int c = 0; c < totalCitizens; c++)
                {
                    var id = citizens[c];
                    if (id == _hiddenCitizen || !_citizens.SampleCitizenPose(id, out var p, out var f, out float phase)) continue;
                    if (useBudget && !AdaptiveAgentBudget.ShouldRenderAgent(
                        id.Index,
                        p.X - focusPoint.x,
                        p.Z - focusPoint.z,
                        budget.CitizenCullDistanceSq,
                        budget.CitizenSampleStride,
                        drawn,
                        budget.MaxVisibleCitizens))
                        continue;
                    int archetype = _citizens.GetArchetype(id);
                    if ((uint)archetype >= ArchetypeCount)
                        archetype = ((archetype % ArchetypeCount) + ArchetypeCount) % ArchetypeCount;
                    float roll = Mathf.Sin(phase) * 1.4f;
                    var position = RoadRibbonRenderer.Vector(p) + Vector3.up * 0.18f;
                    var facing = Quaternion.LookRotation(RoadRibbonRenderer.Vector(f), Vector3.up)
                        * Quaternion.Euler(0f, 0f, roll);
                    _archetypeMatrices[archetype].Add(Matrix4x4.TRS(position, facing, Vector3.one));
                    // Offset by +2*PI so _InstancePhase is strictly > 0.001 while sin(_InstancePhase) == sin(phase).
                    _archetypePhases[archetype].Add(Mathf.Repeat(phase, twoPi) + twoPi);
                    drawn++;
                }
                LastRenderedCount = drawn;

                for (int a = 0; a < ArchetypeCount; a++)
                {
                    var list = _archetypeMatrices[a];
                    var phases = _archetypePhases[a];
                    int total = list.Count;
                    if (total == 0) continue;
                    Mesh mesh = _archetypeMeshes[a];
                    int offset = 0;
                    while (offset < total)
                    {
                        int count = Math.Min(MaxBatchSize, total - offset);
                        list.CopyTo(offset, _drawMatrices, 0, count);
                        phases.CopyTo(offset, _drawPhases, 0, count);
                        _instanceProps.SetFloatArray(InstancePhasePropId, _drawPhases);
                        Graphics.DrawMeshInstanced(mesh, 0, _instancedMaterial, _drawMatrices, count, _instanceProps, ShadowCastingMode.Off, false);
                        offset += count;
                    }
                }
                return;
            }

            ClearBuffers();
            int page = 0;
            int cpuDrawn = 0;
            int cpuTotal = citizens.Count;
            for (int c = 0; c < cpuTotal; c++)
            {
                var id = citizens[c];
                if (id == _hiddenCitizen || !_citizens.SampleCitizenPose(id, out var p, out var f, out float phase)) continue;
                if (useBudget && !AdaptiveAgentBudget.ShouldRenderAgent(
                    id.Index,
                    p.X - focusPoint.x,
                    p.Z - focusPoint.z,
                    budget.CitizenCullDistanceSq,
                    budget.CitizenSampleStride,
                    cpuDrawn,
                    budget.MaxVisibleCitizens))
                    continue;
                cpuDrawn++;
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
                        ((pivot + Quaternion.Euler(angle, 0, 0) * (template.Vertices[i] - pivot)) * CitizenScale);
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
            LastRenderedCount = cpuDrawn;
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

        private void ReleasePages()
        {
            for (int i = 0; i < _pages.Count; i++)
            {
                var slot = _pages[i];
                _pool.Release(ref slot);
            }
            _pages.Clear();
            _pageVertexCounts.Clear();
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
            for (int a = 0; a < ArchetypeCount; a++)
            {
                if (_archetypeMeshes[a] != null) Object.Destroy(_archetypeMeshes[a]);
                _archetypeMeshes[a] = null;
            }
            if (_instancedMaterial != null) Object.Destroy(_instancedMaterial);
            ReleasePages();
            _pool.Dispose();
        }
    }
}
