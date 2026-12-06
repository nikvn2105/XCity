using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity.V2
{
    /// <summary>
    /// Renders a 3D translucent ghost surface mesh and predicted-elevation perimeter ring
    /// showing the exact terrain modification (Raise, Lower, Level, Slope, Soften) before confirmation.
    /// Never mutates the live <see cref="ContinuousHeightmap"/>.
    /// </summary>
    public sealed class TerrainGhostPreviewV2 : IDisposable
    {
        public const float SurfaceLift = 0.12f;
        private const float PerimeterLift = 0.16f;
        private const int CircleSegments = 32;
        private const int CapSegments = 12;

        private static readonly Color RaiseColor = new Color(0.20f, 0.85f, 0.62f, 0.48f);
        private static readonly Color LowerColor = new Color(0.96f, 0.56f, 0.22f, 0.48f);
        private static readonly Color NeutralColor = new Color(0.32f, 0.72f, 1.00f, 0.44f);
        private static readonly Color InvalidColor = new Color(1.00f, 0.28f, 0.28f, 0.52f);

        private static readonly Color RaiseRimColor = new Color(0.28f, 0.96f, 0.72f, 0.94f);
        private static readonly Color LowerRimColor = new Color(1.00f, 0.66f, 0.30f, 0.94f);
        private static readonly Color NeutralRimColor = new Color(0.45f, 0.82f, 1.00f, 0.94f);
        private static readonly Color InvalidRimColor = new Color(1.00f, 0.36f, 0.34f, 0.95f);

        private static readonly Vector3 SunDir = new Vector3(0.42f, 0.82f, 0.39f).normalized;

        private readonly TerrainTerraformPreviewBuffer _buffer = new TerrainTerraformPreviewBuffer();
        private readonly List<Vector3> _vertices = new List<Vector3>(256);
        private readonly List<Color32> _colors = new List<Color32>(256);
        private readonly List<int> _triangles = new List<int>(1024);
        private readonly List<Vector3> _ringPoints = new List<Vector3>(64);
        private int[] _vertexRemap = Array.Empty<int>();

        private readonly GameObject _root;
        private readonly Mesh _mesh;
        private readonly Material _surfaceMaterial;
        private readonly LineRenderer _perimeterLine;
        private readonly Material _perimeterMaterial;

        private bool _hasCache;
        private int _cachedTerrainVersion;
        private TerrainTerraformMode _cachedMode;
        private float _cachedRadius;
        private float _cachedTargetHeight;
        private float _cachedStrengthScale;
        private bool _cachedValid;
        private int _cachedCenterCount;
        private int _cachedCentersHash;

        public bool IsVisible => _root != null && _root.activeSelf;
        public TerrainTerraformPreviewBuffer Buffer => _buffer;

        public TerrainGhostPreviewV2(Transform parent)
        {
            var shader = Resources.Load<Shader>("XCityOverlay");
            if (shader == null)
                throw new InvalidOperationException("Missing XCityOverlay shader.");

            _surfaceMaterial = new Material(shader);
            _surfaceMaterial.SetFloat("_UseVertexAlpha", 1f);
            _surfaceMaterial.SetFloat("_OverlayCull", 0f);
            _surfaceMaterial.SetFloat("_OverlayDepthWrite", 0f);
            _surfaceMaterial.SetFloat("_OverlayZTest", (float)CompareFunction.LessEqual);

            _perimeterMaterial = new Material(shader);
            _perimeterMaterial.SetFloat("_UseVertexAlpha", 1f);
            _perimeterMaterial.SetFloat("_OverlayCull", 0f);
            _perimeterMaterial.SetFloat("_OverlayDepthWrite", 0f);
            _perimeterMaterial.SetFloat("_OverlayZTest", (float)CompareFunction.Always);

            _root = new GameObject("TerrainGhostPreviewV2");
            _root.transform.SetParent(parent, false);

            _mesh = new Mesh { name = "Terrain 3D Ghost Preview" };
            _mesh.indexFormat = IndexFormat.UInt32;
            _mesh.MarkDynamic();

            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _surfaceMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var rimObject = new GameObject("TerrainGhostPerimeter");
            rimObject.transform.SetParent(_root.transform, false);
            _perimeterLine = rimObject.AddComponent<LineRenderer>();
            _perimeterLine.sharedMaterial = _perimeterMaterial;
            _perimeterLine.useWorldSpace = true;
            _perimeterLine.loop = true;
            _perimeterLine.widthMultiplier = 0.30f;
            _perimeterLine.numCornerVertices = 2;
            _perimeterLine.shadowCastingMode = ShadowCastingMode.Off;
            _perimeterLine.receiveShadows = false;
            _perimeterLine.positionCount = 0;

            _root.SetActive(false);
        }

        public void UpdatePreview(
            ContinuousHeightmap terrain,
            IReadOnlyList<Vec2> centers,
            float radius,
            TerrainTerraformMode mode,
            float targetHeight,
            bool valid = true,
            float strengthScale = 1f)
        {
            if (terrain == null || centers == null || centers.Count == 0 || !(radius > 0f))
            {
                Clear();
                return;
            }

            int centersHash = ComputeCentersHash(centers);
            if (_hasCache &&
                _cachedTerrainVersion == terrain.Version &&
                _cachedMode == mode &&
                Mathf.Approximately(_cachedRadius, radius) &&
                Mathf.Approximately(_cachedTargetHeight, targetHeight) &&
                Mathf.Approximately(_cachedStrengthScale, strengthScale) &&
                _cachedValid == valid &&
                _cachedCenterCount == centers.Count &&
                _cachedCentersHash == centersHash)
            {
                return;
            }

            if (!_buffer.ComputePreview(terrain, centers, radius, mode, targetHeight, strengthScale))
            {
                Clear();
                return;
            }

            _hasCache = true;
            _cachedTerrainVersion = terrain.Version;
            _cachedMode = mode;
            _cachedRadius = radius;
            _cachedTargetHeight = targetHeight;
            _cachedStrengthScale = strengthScale;
            _cachedValid = valid;
            _cachedCenterCount = centers.Count;
            _cachedCentersHash = centersHash;

            BuildSurfaceMesh(mode, valid);
            BuildPerimeterRing(terrain, centers, radius, mode, valid);

            // When excavating/lowering below the existing terrain surface, use ZTest Always
            // so the 3D pit/cut ghost remains clearly visible through the un-edited ground.
            bool needsThroughGround = !valid || mode == TerrainTerraformMode.Lower || _buffer.HasLowered;
            _surfaceMaterial.SetFloat("_OverlayZTest",
                needsThroughGround ? (float)CompareFunction.Always : (float)CompareFunction.LessEqual);

            _root.SetActive(_vertices.Count > 0 || _perimeterLine.positionCount > 0);
        }

        public void Clear()
        {
            _hasCache = false;
            _buffer.Clear();
            _vertices.Clear();
            _colors.Clear();
            _triangles.Clear();
            _ringPoints.Clear();
            if (_mesh != null) _mesh.Clear();
            if (_perimeterLine != null) _perimeterLine.positionCount = 0;
            if (_root != null) _root.SetActive(false);
        }

        public void Dispose()
        {
            Clear();
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_surfaceMaterial != null) UnityEngine.Object.Destroy(_surfaceMaterial);
            if (_perimeterMaterial != null) UnityEngine.Object.Destroy(_perimeterMaterial);
            if (_root != null) UnityEngine.Object.Destroy(_root);
        }

        private void BuildSurfaceMesh(TerrainTerraformMode mode, bool valid)
        {
            _vertices.Clear();
            _colors.Clear();
            _triangles.Clear();

            int width = _buffer.Width;
            int depth = _buffer.Depth;
            int total = width * depth;
            if (width < 2 || depth < 2)
            {
                _mesh.Clear();
                return;
            }

            if (_vertexRemap.Length < total)
                _vertexRemap = new int[Math.Max(total, _vertexRemap.Length == 0 ? 256 : _vertexRemap.Length * 2)];
            for (int i = 0; i < total; i++) _vertexRemap[i] = -1;

            float[] weights = _buffer.Weights;
            float[] predicted = _buffer.PredictedHeights;
            float[] deltas = _buffer.Deltas;
            float spacing = _buffer.Spacing;
            int minX = _buffer.MinX;
            int minZ = _buffer.MinZ;
            float maxDelta = Mathf.Max(0.25f, _buffer.MaxAbsDelta);

            for (int lx = 0; lx < width - 1; lx++)
            {
                int row0 = lx * depth;
                int row1 = row0 + depth;
                for (int lz = 0; lz < depth - 1; lz++)
                {
                    int i00 = row0 + lz;
                    int i01 = i00 + 1;
                    int i10 = row1 + lz;
                    int i11 = i10 + 1;

                    // Skip quads completely outside the brush footprint.
                    if (weights[i00] <= 0f && weights[i01] <= 0f && weights[i10] <= 0f && weights[i11] <= 0f)
                        continue;

                    int v00 = EmitVertex(lx, lz, i00, minX, minZ, width, depth, spacing, predicted, deltas, weights, maxDelta, mode, valid);
                    int v01 = EmitVertex(lx, lz + 1, i01, minX, minZ, width, depth, spacing, predicted, deltas, weights, maxDelta, mode, valid);
                    int v11 = EmitVertex(lx + 1, lz + 1, i11, minX, minZ, width, depth, spacing, predicted, deltas, weights, maxDelta, mode, valid);
                    int v10 = EmitVertex(lx + 1, lz, i10, minX, minZ, width, depth, spacing, predicted, deltas, weights, maxDelta, mode, valid);

                    _triangles.Add(v00);
                    _triangles.Add(v01);
                    _triangles.Add(v11);

                    _triangles.Add(v00);
                    _triangles.Add(v11);
                    _triangles.Add(v10);
                }
            }

            _mesh.Clear();
            if (_vertices.Count == 0) return;

            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_triangles, 0, true);
            _mesh.RecalculateBounds();
        }

        private int EmitVertex(
            int lx, int lz, int localIndex,
            int minX, int minZ, int width, int depth, float spacing,
            float[] predicted, float[] deltas, float[] weights,
            float maxDelta, TerrainTerraformMode mode, bool valid)
        {
            int existing = _vertexRemap[localIndex];
            if (existing >= 0) return existing;

            int newIdx = _vertices.Count;
            _vertexRemap[localIndex] = newIdx;

            float wx = (minX + lx) * spacing;
            float wz = (minZ + lz) * spacing;
            float wy = predicted[localIndex] + SurfaceLift;
            _vertices.Add(new Vector3(wx, wy, wz));

            // Approximate 3D surface normal from predicted neighbors for clear 3D relief shading.
            int lxPrev = lx > 0 ? lx - 1 : lx;
            int lxNext = lx < width - 1 ? lx + 1 : lx;
            int lzPrev = lz > 0 ? lz - 1 : lz;
            int lzNext = lz < depth - 1 ? lz + 1 : lz;

            float hx = predicted[lxNext * depth + lz] - predicted[lxPrev * depth + lz];
            float hz = predicted[lx * depth + lzNext] - predicted[lx * depth + lzPrev];
            float dxSpan = (lxNext - lxPrev) * spacing;
            float dzSpan = (lzNext - lzPrev) * spacing;
            Vector3 normal = new Vector3(
                dxSpan > 0f ? -hx / dxSpan : 0f,
                1f,
                dzSpan > 0f ? -hz / dzSpan : 0f).normalized;
            float shade = 0.84f + 0.26f * Mathf.Clamp01(Vector3.Dot(normal, SunDir));

            float weight = weights[localIndex];
            float delta = deltas[localIndex];
            float deltaStrength = Mathf.Clamp01(Mathf.Abs(delta) / maxDelta);

            Color col = EvaluateVertexColor(mode, valid, weight, delta, deltaStrength);
            col.r = Mathf.Clamp01(col.r * shade);
            col.g = Mathf.Clamp01(col.g * shade);
            col.b = Mathf.Clamp01(col.b * shade);
            _colors.Add((Color32)col);

            return newIdx;
        }

        private static Color EvaluateVertexColor(
            TerrainTerraformMode mode,
            bool valid,
            float weight,
            float delta,
            float deltaStrength)
        {
            if (!valid)
            {
                float a = Mathf.Lerp(0.16f, InvalidColor.a + 0.12f, Mathf.Max(weight * 0.7f, deltaStrength));
                return new Color(InvalidColor.r, InvalidColor.g, InvalidColor.b, a);
            }

            // Outer skirt vertex (weight == 0): softly feather alpha to zero at the brush edge.
            if (weight <= 0f)
            {
                Color edgeBase = mode == TerrainTerraformMode.Raise ? RaiseColor :
                    mode == TerrainTerraformMode.Lower ? LowerColor : NeutralColor;
                return new Color(edgeBase.r, edgeBase.g, edgeBase.b, 0.08f);
            }

            if (mode == TerrainTerraformMode.Raise)
            {
                float alpha = Mathf.Lerp(0.18f, RaiseColor.a + 0.18f, Mathf.Max(weight * 0.35f, deltaStrength));
                return new Color(RaiseColor.r, RaiseColor.g, RaiseColor.b, alpha);
            }

            if (mode == TerrainTerraformMode.Lower)
            {
                float alpha = Mathf.Lerp(0.18f, LowerColor.a + 0.18f, Mathf.Max(weight * 0.35f, deltaStrength));
                return new Color(LowerColor.r, LowerColor.g, LowerColor.b, alpha);
            }

            // Flatten (Level), Slope, and Smooth (Soften): sky-blue base tinted green on fill & amber on cut.
            Color mixed = NeutralColor;
            if (delta > 0.02f)
            {
                float tint = Mathf.Clamp01(0.35f + 0.65f * deltaStrength);
                mixed = Color.Lerp(NeutralColor, RaiseColor, tint);
            }
            else if (delta < -0.02f)
            {
                float tint = Mathf.Clamp01(0.35f + 0.65f * deltaStrength);
                mixed = Color.Lerp(NeutralColor, LowerColor, tint);
            }

            float neutralAlpha = Mathf.Lerp(0.18f, NeutralColor.a + 0.16f, Mathf.Max(weight * 0.45f, deltaStrength));
            return new Color(mixed.r, mixed.g, mixed.b, neutralAlpha);
        }

        private void BuildPerimeterRing(
            ContinuousHeightmap terrain,
            IReadOnlyList<Vec2> centers,
            float radius,
            TerrainTerraformMode mode,
            bool valid)
        {
            _ringPoints.Clear();

            Color rim = !valid ? InvalidRimColor :
                mode == TerrainTerraformMode.Raise ? RaiseRimColor :
                mode == TerrainTerraformMode.Lower ? LowerRimColor : NeutralRimColor;
            _perimeterLine.startColor = _perimeterLine.endColor = rim;

            Vec2 start = centers[0];
            Vec2 end = centers[centers.Count - 1];
            Vec2 span = end - start;
            float spanLen = span.Length;

            if (centers.Count == 1 || spanLen < 0.5f)
            {
                for (int i = 0; i < CircleSegments; i++)
                {
                    float angle = i * (Mathf.PI * 2f / CircleSegments);
                    float x = start.X + Mathf.Cos(angle) * radius;
                    float z = start.Z + Mathf.Sin(angle) * radius;
                    float y = _buffer.SamplePredictedHeight(terrain, x, z) + PerimeterLift;
                    _ringPoints.Add(new Vector3(x, y, z));
                }
            }
            else if (mode == TerrainTerraformMode.Slope || centers.Count == 2)
            {
                // Crisp stadium/capsule outline following the slope ramp corridor.
                float baseAngle = Mathf.Atan2(span.Z, span.X);
                float halfPi = Mathf.PI * 0.5f;

                // End semicircle from (baseAngle - pi/2) to (baseAngle + pi/2).
                for (int i = 0; i <= CapSegments; i++)
                {
                    float angle = (baseAngle - halfPi) + Mathf.PI * (i / (float)CapSegments);
                    float x = end.X + Mathf.Cos(angle) * radius;
                    float z = end.Z + Mathf.Sin(angle) * radius;
                    float y = _buffer.SamplePredictedHeight(terrain, x, z) + PerimeterLift;
                    _ringPoints.Add(new Vector3(x, y, z));
                }

                // Start semicircle from (baseAngle + pi/2) to (baseAngle + 3*pi/2).
                for (int i = 0; i <= CapSegments; i++)
                {
                    float angle = (baseAngle + halfPi) + Mathf.PI * (i / (float)CapSegments);
                    float x = start.X + Mathf.Cos(angle) * radius;
                    float z = start.Z + Mathf.Sin(angle) * radius;
                    float y = _buffer.SamplePredictedHeight(terrain, x, z) + PerimeterLift;
                    _ringPoints.Add(new Vector3(x, y, z));
                }
            }
            else
            {
                // Multi-point drag stroke: closed perimeter around active brush head + stroke bounds.
                float halfPi = Mathf.PI * 0.5f;

                // Left rail along stroke.
                for (int i = 0; i < centers.Count; i++)
                {
                    Vec2 tangent = StrokeTangent(centers, i);
                    Vec2 left = new Vec2(-tangent.Z, tangent.X);
                    float x = centers[i].X + left.X * radius;
                    float z = centers[i].Z + left.Z * radius;
                    float y = _buffer.SamplePredictedHeight(terrain, x, z) + PerimeterLift;
                    _ringPoints.Add(new Vector3(x, y, z));
                }

                // End cap semicircle around last stroke point.
                Vec2 endTan = StrokeTangent(centers, centers.Count - 1);
                float endAngle = Mathf.Atan2(endTan.Z, endTan.X);
                for (int i = 1; i < CapSegments; i++)
                {
                    float angle = (endAngle + halfPi) - Mathf.PI * (i / (float)CapSegments);
                    float x = end.X + Mathf.Cos(angle) * radius;
                    float z = end.Z + Mathf.Sin(angle) * radius;
                    float y = _buffer.SamplePredictedHeight(terrain, x, z) + PerimeterLift;
                    _ringPoints.Add(new Vector3(x, y, z));
                }

                // Right rail back along stroke.
                for (int i = centers.Count - 1; i >= 0; i--)
                {
                    Vec2 tangent = StrokeTangent(centers, i);
                    Vec2 right = new Vec2(tangent.Z, -tangent.X);
                    float x = centers[i].X + right.X * radius;
                    float z = centers[i].Z + right.Z * radius;
                    float y = _buffer.SamplePredictedHeight(terrain, x, z) + PerimeterLift;
                    _ringPoints.Add(new Vector3(x, y, z));
                }

                // Start cap semicircle around first stroke point.
                Vec2 startTan = StrokeTangent(centers, 0);
                float startAngle = Mathf.Atan2(startTan.Z, startTan.X);
                for (int i = 1; i < CapSegments; i++)
                {
                    float angle = (startAngle - halfPi) - Mathf.PI * (i / (float)CapSegments);
                    float x = start.X + Mathf.Cos(angle) * radius;
                    float z = start.Z + Mathf.Sin(angle) * radius;
                    float y = _buffer.SamplePredictedHeight(terrain, x, z) + PerimeterLift;
                    _ringPoints.Add(new Vector3(x, y, z));
                }

            }

            _perimeterLine.positionCount = _ringPoints.Count;
            for (int i = 0; i < _ringPoints.Count; i++)
                _perimeterLine.SetPosition(i, _ringPoints[i]);
        }

        private static Vec2 StrokeTangent(IReadOnlyList<Vec2> centers, int index)
        {
            Vec2 dir;
            if (index == 0)
                dir = centers[1] - centers[0];
            else if (index == centers.Count - 1)
                dir = centers[index] - centers[index - 1];
            else
                dir = centers[index + 1] - centers[index - 1];

            float lenSq = dir.LengthSq;
            return lenSq > 1e-6f ? dir / Mathf.Sqrt(lenSq) : new Vec2(1f, 0f);
        }

        private static int ComputeCentersHash(IReadOnlyList<Vec2> centers)
        {
            unchecked
            {
                int hash = 17;
                for (int i = 0; i < centers.Count; i++)
                {
                    Vec2 c = centers[i];
                    hash = hash * 31 + c.X.GetHashCode();
                    hash = hash * 31 + c.Z.GetHashCode();
                }
                return hash;
            }
        }
    }
}
