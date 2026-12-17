using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace XCity.V2
{
    internal sealed class CitizenRendererV2 : IDisposable
    {
        private const int MaxBatchSize = 1023;
        private const int MaxPageVertices = 65000;
        private const float CitizenScale = 1.75f / .58f;
        internal const float SidewalkOffset = RoadRibbonRenderer.SidewalkSurfaceLift;
        private const float TwoPi = Mathf.PI * 2f;
        private const MeshUpdateFlags DynamicMeshFlags =
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
        private static readonly int InstancePhasePropId = Shader.PropertyToID("_InstancePhase");

        private sealed class Archetype
        {
            internal readonly CitizenTemplate Template;
            internal readonly Vector3[] Vertices, Normals;
            internal readonly Vector2[] Stride;
            internal readonly Mesh Mesh;
            internal readonly List<Matrix4x4> Matrices;
            internal readonly List<float> Phases;

            internal Archetype(CitizenTemplate template, int index, bool instancing)
            {
                Template = template;
                int count = template.Vertices.Length;
                Vertices = new Vector3[count];
                Normals = new Vector3[count];
                Stride = new Vector2[count];
                float sole = float.PositiveInfinity;
                for (int i = 0; i < count; i++)
                    if (template.PartIds[i] is CitizenMeshFactory.PartLeftLeg or CitizenMeshFactory.PartRightLeg)
                        sole = Mathf.Min(sole, template.Vertices[i].y);

                var torsoPitch = Quaternion.Euler(template.BaseTorsoPitch, 0f, 0f);
                var torsoPivot = template.Pivots[CitizenMeshFactory.PartTorso];
                float maxSwing = 0f, maxLift = 0f;
                for (int i = 0; i < count; i++)
                {
                    byte part = template.PartIds[i];
                    var vertex = template.Vertices[i];
                    var normal = template.Normals[i];
                    if (part == CitizenMeshFactory.PartTorso)
                    {
                        vertex = torsoPivot + torsoPitch * (vertex - torsoPivot);
                        normal = torsoPitch * normal;
                    }
                    vertex = (vertex - Vector3.up * sole) * CitizenScale;
                    if (part == CitizenMeshFactory.PartShadow) vertex.y = .012f;
                    Vertices[i] = vertex;
                    Normals[i] = normal;

                    float angle = part switch
                    {
                        CitizenMeshFactory.PartLeftLeg => template.LegSwingDeg,
                        CitizenMeshFactory.PartRightLeg => -template.LegSwingDeg,
                        CitizenMeshFactory.PartLeftArm => -template.ArmSwingDeg,
                        CitizenMeshFactory.PartRightArm => template.ArmSwingDeg * template.RightArmSwingScale,
                        _ => 0f
                    };
                    float swing = (template.Pivots[part].y - template.Vertices[i].y) * CitizenScale
                        * Mathf.Sin(angle * Mathf.Deg2Rad);
                    // Keep the heel of the planted leg down while the other leg moves forward.
                    float lift = part is CitizenMeshFactory.PartLeftLeg or CitizenMeshFactory.PartRightLeg ? swing * .16f : 0f;
                    Stride[i] = new Vector2(swing, lift);
                    maxSwing = Mathf.Max(maxSwing, Mathf.Abs(swing));
                    maxLift = Mathf.Max(maxLift, Mathf.Abs(lift));
                }

                if (!instancing) return;
                Matrices = new List<Matrix4x4>(32);
                Phases = new List<float>(32);
                Mesh = new Mesh
                {
                    name = "V2 citizen archetype " + index,
                    vertices = Vertices,
                    normals = Normals,
                    uv = Stride,
                    colors32 = template.Colors,
                    triangles = template.Triangles
                };
                var bounds = Mesh.bounds;
                bounds.Expand(new Vector3(0f, maxLift * 2f, maxSwing * 2f));
                Mesh.bounds = bounds;
                Mesh.UploadMeshData(true);
            }
        }

        private readonly CitizenSimulationV2 _citizens;
        private readonly RenderSlotPool _pool;
        private readonly Material _material;
        private readonly Material _instancedMaterial;
        private readonly Archetype[] _archetypes = new Archetype[CitizenMeshFactory.ArchetypeCount];
        private readonly Matrix4x4[] _drawMatrices = new Matrix4x4[MaxBatchSize];
        private readonly float[] _drawPhases = new float[MaxBatchSize];
        private readonly MaterialPropertyBlock _instanceProps = new MaterialPropertyBlock();
        private readonly List<Vector3> _positions = new List<Vector3>(1024);
        private readonly List<Vector3> _normals = new List<Vector3>(1024);
        private readonly List<Color32> _colors = new List<Color32>(1024);
        private readonly List<int> _triangles = new List<int>(1536);
        private readonly List<RenderSlot> _pages = new List<RenderSlot>();
        private EntityId _hiddenCitizen;

        internal bool UsesInstancing => _instancedMaterial != null;
        internal int LastRenderedCount { get; private set; }
        internal int LastDrawCount { get; private set; }
        internal int LastTriangleCount { get; private set; }

        internal void SetHiddenCitizen(EntityId id) => _hiddenCitizen = id;

        internal CitizenRendererV2(Transform root, CitizenSimulationV2 citizens, Material material, bool forceCpu = false)
        {
            _citizens = citizens;
            _material = material;
            _pool = new RenderSlotPool(root, "V2 pedestrians");
            // XCityVertexColorInstanced.mat retains the keyword-free INSTANCING_ON variant under Strip Unused.
            if (!forceCpu && SystemInfo.supportsInstancing)
                _instancedMaterial = new Material(material) { enableInstancing = true };
            for (int a = 0; a < _archetypes.Length; a++)
                _archetypes[a] = new Archetype(CitizenMeshFactory.GetArchetype(a), a, UsesInstancing);
        }

        internal void UpdateMesh() => UpdateMesh(Vector3.zero, 0f, 0, 3);

        internal void UpdateMesh(Vector3 focusPoint, float cameraDistance, int population, int graphicsLevel = 2, float detailScale = 1f)
        {
            var citizens = _citizens.Citizens;
            var budget = AdaptiveAgentBudget.Evaluate(cameraDistance, population, 0, citizens.Count, graphicsLevel, detailScale);
            bool useBudget = cameraDistance > 0f;
            BeginFrame();
            if (!useBudget || budget.MaxVisibleCitizens > 0)
            {
                for (int c = 0; c < citizens.Count; c++)
                {
                    var id = citizens[c];
                    if (id == _hiddenCitizen || !_citizens.SampleCitizenPose(id, out var p, out var f, out float phase)) continue;
                    if (useBudget && !AdaptiveAgentBudget.ShouldRenderAgent(
                        id.Index,
                        p.X - focusPoint.x,
                        p.Z - focusPoint.z,
                        budget.CitizenCullDistanceSq,
                        budget.CitizenSampleStride,
                        LastRenderedCount,
                        budget.MaxVisibleCitizens))
                        continue;

                    int archetype = _citizens.GetArchetype(id);
                    AddCitizen(archetype, RoadRibbonRenderer.Vector(p) + Vector3.up * SidewalkOffset,
                        RoadRibbonRenderer.Vector(f), _citizens.WalkingSpeed(id) > 0f ? phase : 0f);
                }
            }
            DrawFrame();
        }

        internal void BeginFrame()
        {
            LastRenderedCount = LastDrawCount = LastTriangleCount = 0;
            if (!UsesInstancing) return;
            foreach (var archetype in _archetypes)
            {
                archetype.Matrices.Clear();
                archetype.Phases.Clear();
            }
        }

        internal void AddCitizen(int id, Vector3 position, Vector3 forward, float phase)
        {
            int index = id % _archetypes.Length;
            var archetype = _archetypes[index < 0 ? index + _archetypes.Length : index];
            forward.y = 0f;
            var facing = forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward) : Quaternion.identity;
            LastRenderedCount++;
            LastTriangleCount += archetype.Template.Triangles.Length / 3;
            if (UsesInstancing)
            {
                archetype.Matrices.Add(Matrix4x4.TRS(position, facing, Vector3.one));
                // The shader treats a zero phase as disabled.
                archetype.Phases.Add(phase == 0f ? 0f : Mathf.Repeat(phase, TwoPi) + TwoPi);
                return;
            }

            int count = archetype.Vertices.Length;
            if (_positions.Count + count > MaxPageVertices && _positions.Count > 0) FlushPage();
            int start = _positions.Count;
            float stride = Mathf.Sin(phase);
            for (int i = 0; i < count; i++)
            {
                Vector3 vertex = archetype.Vertices[i];
                vertex.z += archetype.Stride[i].x * stride;
                vertex.y += Mathf.Max(0f, archetype.Stride[i].y * stride);
                _positions.Add(position + facing * vertex);
                _normals.Add(facing * archetype.Normals[i]);
            }
            _colors.AddRange(archetype.Template.Colors);
            foreach (int triangleIndex in archetype.Template.Triangles) _triangles.Add(start + triangleIndex);
        }

        internal void DrawFrame()
        {
            if (UsesInstancing)
            {
                foreach (var archetype in _archetypes)
                {
                    int total = archetype.Matrices.Count;
                    for (int offset = 0; offset < total; offset += MaxBatchSize)
                    {
                        int count = Math.Min(MaxBatchSize, total - offset);
                        archetype.Matrices.CopyTo(offset, _drawMatrices, 0, count);
                        archetype.Phases.CopyTo(offset, _drawPhases, 0, count);
                        _instanceProps.SetFloatArray(InstancePhasePropId, _drawPhases);
                        Graphics.DrawMeshInstanced(archetype.Mesh, 0, _instancedMaterial, _drawMatrices, count,
                            _instanceProps, ShadowCastingMode.Off, false);
                        LastDrawCount++;
                    }
                }
                return;
            }

            if (_positions.Count > 0) FlushPage();
            ReleasePages(LastDrawCount);
        }

        private void ReleasePages(int keep)
        {
            for (int i = _pages.Count - 1; i >= keep; i--)
            {
                var slot = _pages[i];
                _pool.Release(ref slot);
                _pages.RemoveAt(i);
            }
        }

        private void FlushPage()
        {
            if (LastDrawCount == _pages.Count)
                _pages.Add(_pool.Acquire(Vector3.zero, _material, ShadowCastingMode.Off, false));

            Mesh mesh = _pages[LastDrawCount++].Mesh;
            int count = _positions.Count;
            mesh.indexFormat = count > MaxPageVertices ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(_positions, 0, count, DynamicMeshFlags);
            mesh.SetNormals(_normals, 0, count, DynamicMeshFlags);
            mesh.SetColors(_colors, 0, count, DynamicMeshFlags);
            mesh.SetTriangles(_triangles, 0);
            _positions.Clear();
            _normals.Clear();
            _colors.Clear();
            _triangles.Clear();
        }

        public void Dispose()
        {
            foreach (var archetype in _archetypes)
                if (archetype.Mesh != null) Object.Destroy(archetype.Mesh);
            if (_instancedMaterial != null) Object.Destroy(_instancedMaterial);
            ReleasePages(0);
            _pool.Dispose();
        }
    }
}
