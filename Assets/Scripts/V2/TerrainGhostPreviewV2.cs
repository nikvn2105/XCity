using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity.V2
{
    internal sealed class TerrainGhostPreviewV2 : IDisposable
    {
        private const float SurfaceLift = .035f;
        private const float RimLift = .08f;
        private const int WarmPatchVertices = 64 * 64;

        private static readonly int Opacity = Shader.PropertyToID("_XCityOpacity");
        private static readonly Color32 FillRim = new Color32(73, 223, 145, 220);
        private static readonly Color32 CutRim = new Color32(255, 157, 76, 220);
        private static readonly Vector2 TerrainSurface = new Vector2((int)BuildingSurface.Terrain, 0f);

        private readonly GameObject _root;
        private readonly Mesh _surfaceMesh, _rimMesh;
        private readonly MeshRenderer _surfaceRenderer;
        private readonly Material _fillMaterial, _cutMaterial, _rimMaterial;
        private readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();

        private readonly List<Vector3> _positions = new List<Vector3>(WarmPatchVertices);
        private readonly List<Vector3> _normals = new List<Vector3>(WarmPatchVertices);
        private readonly List<Color32> _colors = new List<Color32>(WarmPatchVertices);
        private readonly List<Vector2> _surfaces = new List<Vector2>(WarmPatchVertices);
        private readonly List<int> _fillTriangles = new List<int>(WarmPatchVertices * 6);
        private readonly List<int> _cutTriangles = new List<int>(WarmPatchVertices * 6);
        private int[] _vertexIndices = new int[WarmPatchVertices];

        private readonly List<Vector3> _rimPositions = new List<Vector3>(512);
        private readonly List<Color32> _rimColors = new List<Color32>(512);
        private readonly List<int> _rimIndices = new List<int>(512);

        internal TerrainTerraformPreviewBuffer Buffer { get; } = new TerrainTerraformPreviewBuffer();

        internal TerrainGhostPreviewV2(Transform parent, Material terrainMaterial)
        {
            Buffer.EnsureCapacity(WarmPatchVertices);
            _fillMaterial = CreateSurfaceMaterial(terrainMaterial, CompareFunction.LessEqual);
            // The excavation lies below today's ground. Give only triangles with a cut a view through that ground.
            _cutMaterial = CreateSurfaceMaterial(terrainMaterial, CompareFunction.Always);
            _rimMaterial = new Material(Resources.Load<Shader>("XCityOverlay"));
            _rimMaterial.SetFloat("_UseVertexAlpha", 1f);
            _rimMaterial.SetFloat("_OverlayZTest", (float)CompareFunction.Always);

            _root = new GameObject("TerrainGhostPreviewV2");
            _root.transform.SetParent(parent, false);
            _surfaceRenderer = CreateMesh(_root, "Predicted terrain", out _surfaceMesh);
            _surfaceRenderer.sharedMaterials = new[] { _fillMaterial, _cutMaterial };
            _surfaceRenderer.receiveShadows = true;
            var rim = new GameObject("Terrain brush outline");
            rim.transform.SetParent(_root.transform, false);
            CreateMesh(rim, "Terrain brush outline", out _rimMesh).sharedMaterial = _rimMaterial;
            _root.SetActive(false);
        }

        private static Material CreateSurfaceMaterial(Material terrain, CompareFunction depthTest)
        {
            var material = new Material(terrain) { renderQueue = (int)RenderQueue.Transparent };
            material.SetInt("_XCitySrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_XCityDstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_XCityZWrite", 0);
            material.SetInt("_XCityZTest", (int)depthTest);
            return material;
        }

        private static MeshRenderer CreateMesh(GameObject obj, string name, out Mesh mesh)
        {
            mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        internal void UpdatePreview(ContinuousHeightmap terrain, IReadOnlyList<Vec2> centers,
            float radius, TerrainTerraformMode mode, float targetHeight, float strengthScale)
        {
            Buffer.ComputePreview(terrain, centers, radius, mode, targetHeight, strengthScale);
            if (Buffer.HasChanges)
            {
                BuildMesh(terrain);
                _root.SetActive(true);
                Animate(Time.unscaledTime);
            }
            else if (_root.activeSelf)
            {
                _root.SetActive(false);
            }
        }

        internal void Animate(float time)
        {
            if (!_root.activeSelf) return;
            _properties.SetFloat(Opacity, .78f + .06f * Mathf.Sin(time * (2f * Mathf.PI)));
            _surfaceRenderer.SetPropertyBlock(_properties);
        }

        internal void Clear()
        {
            Buffer.Clear();
            if (_root.activeSelf) _root.SetActive(false);
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_root);
            UnityEngine.Object.Destroy(_surfaceMesh);
            UnityEngine.Object.Destroy(_rimMesh);
            UnityEngine.Object.Destroy(_fillMaterial);
            UnityEngine.Object.Destroy(_cutMaterial);
            UnityEngine.Object.Destroy(_rimMaterial);
        }

        private void BuildMesh(ContinuousHeightmap terrain)
        {
            _positions.Clear();
            _normals.Clear();
            _colors.Clear();
            _surfaces.Clear();
            _fillTriangles.Clear();
            _cutTriangles.Clear();
            _rimPositions.Clear();
            _rimColors.Clear();
            _rimIndices.Clear();

            int count = Buffer.Width * Buffer.Depth;
            if (_vertexIndices.Length < count)
                Array.Resize(ref _vertexIndices, Math.Max(count, _vertexIndices.Length * 2));
            Array.Fill(_vertexIndices, -1, 0, count);

            for (int x = 0; x < Buffer.Width - 1; x++)
            for (int z = 0; z < Buffer.Depth - 1; z++)
            {
                if (!HasEditedCorner(x, z)) continue;
                int a = AddVertex(terrain, x, z), b = AddVertex(terrain, x, z + 1);
                int c = AddVertex(terrain, x + 1, z + 1), d = AddVertex(terrain, x + 1, z);
                float da = Delta(x, z), db = Delta(x, z + 1), dc = Delta(x + 1, z + 1), dd = Delta(x + 1, z);
                AddTriangle(a, b, c, da < 0f || db < 0f || dc < 0f);
                AddTriangle(a, c, d, da < 0f || dc < 0f || dd < 0f);

                Color32 rim = da + db + dc + dd < 0f ? CutRim : FillRim;
                if (!HasEditedCorner(x - 1, z)) AddRim(a, b, rim);
                if (!HasEditedCorner(x, z + 1)) AddRim(b, c, rim);
                if (!HasEditedCorner(x + 1, z)) AddRim(c, d, rim);
                if (!HasEditedCorner(x, z - 1)) AddRim(d, a, rim);
            }

            _surfaceMesh.Clear();
            _surfaceMesh.SetVertices(_positions);
            _surfaceMesh.SetNormals(_normals);
            _surfaceMesh.SetColors(_colors);
            _surfaceMesh.SetUVs(1, _surfaces);
            _surfaceMesh.subMeshCount = 2;
            _surfaceMesh.SetTriangles(_fillTriangles, 0, false);
            _surfaceMesh.SetTriangles(_cutTriangles, 1, false);
            _surfaceMesh.RecalculateBounds();

            _rimMesh.Clear();
            _rimMesh.SetVertices(_rimPositions);
            _rimMesh.SetColors(_rimColors);
            _rimMesh.SetIndices(_rimIndices, MeshTopology.Lines, 0);
        }

        private float Delta(int x, int z) => Buffer.Deltas[Buffer.LocalIndex(x, z)];

        private bool HasEditedCorner(int x, int z) =>
            x >= 0 && x < Buffer.Width - 1 && z >= 0 && z < Buffer.Depth - 1 &&
            (Delta(x, z) != 0f || Delta(x, z + 1) != 0f || Delta(x + 1, z) != 0f || Delta(x + 1, z + 1) != 0f);

        private int AddVertex(ContinuousHeightmap terrain, int x, int z)
        {
            int local = Buffer.LocalIndex(x, z);
            int index = _vertexIndices[local];
            if (index >= 0) return index;

            var sample = TerrainChunkRendererV2.SampleGround(terrain,
                (Buffer.MinX + x) * Buffer.Spacing, (Buffer.MinZ + z) * Buffer.Spacing, Buffer);
            index = _positions.Count;
            _vertexIndices[local] = index;
            _positions.Add(sample.Position + Vector3.up * SurfaceLift);
            _normals.Add(sample.Normal);
            _colors.Add(sample.Tint);
            _surfaces.Add(TerrainSurface);
            return index;
        }

        private void AddTriangle(int a, int b, int c, bool cut)
        {
            var indices = cut ? _cutTriangles : _fillTriangles;
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }

        private void AddRim(int a, int b, Color32 color)
        {
            var lift = Vector3.up * RimLift;
            _rimIndices.Add(_rimPositions.Count);
            _rimIndices.Add(_rimPositions.Count + 1);
            _rimPositions.Add(_positions[a] + lift);
            _rimPositions.Add(_positions[b] + lift);
            _rimColors.Add(color);
            _rimColors.Add(color);
        }
    }
}
