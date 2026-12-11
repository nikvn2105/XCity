using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal enum BuildingSurface
    {
        Plain,
        Masonry,
        Roof,
        Glazing,
        Panel,
        Terrain,
        NightSignage = Terrain // Architecture and terrain use separate shader variants.
    }

    internal sealed class MeshBuilder
    {
        private readonly List<Vector3> _vertices = new List<Vector3>(1024);
        private readonly List<Vector3> _normals = new List<Vector3>(1024);
        private readonly List<Color32> _colors = new List<Color32>(1024);
        private readonly List<int> _triangles = new List<int>(1536);

        private readonly List<Vector2> _surfaceTypes;

        public MeshBuilder(bool buildingSurfaces = false, bool wetSurfaces = false)
        {
            if (buildingSurfaces || wetSurfaces) _surfaceTypes = new List<Vector2>(1024);
        }

        private void AddSurfaceVertices(BuildingSurface surface, int count)
        {
            if (_surfaceTypes == null) return;
            var uv = new Vector2((int)surface, WetSurface ? 1f : 0f);
            for (int i = 0; i < count; i++) _surfaceTypes.Add(uv);
        }

        private Vector3 _origin;
        private int _quarterTurns;

        public int VertexCount => _vertices.Count;
        internal int TriangleCount => _triangles.Count / 3;
        internal bool WetSurface { get; set; }

        internal Vector3 VertexAt(int index) => _vertices[index];
        internal Vector3 NormalAt(int index) => _normals[index];
        internal Color32 VertexColorAt(int index) => _colors[index];
        internal void SetVertexColor(int index, Color32 color) => _colors[index] = color;
        internal BuildingSurface SurfaceAt(int index) =>
            _surfaceTypes == null ? BuildingSurface.Plain : (BuildingSurface)_surfaceTypes[index].x;

        internal void GetTriangle(int triangle, out Vector3 a, out Vector3 b, out Vector3 c)
        {
            int corner = triangle * 3;
            a = _vertices[_triangles[corner]];
            b = _vertices[_triangles[corner + 1]];
            c = _vertices[_triangles[corner + 2]];
        }

        internal bool TryPickSurface(Ray ray, ref float reach)
        {
            bool hit = false;
            for (int i = 0; i < TriangleCount; i++)
            {
                GetTriangle(i, out var a, out var b, out var c);
                var ab = b - a;
                var ac = c - a;
                var p = Vector3.Cross(ray.direction, ac);
                float determinant = Vector3.Dot(ab, p);
                if (determinant <= 1e-6f) continue;
                var offset = ray.origin - a;
                float u = Vector3.Dot(offset, p) / determinant;
                if (u < -1e-5f || u > 1f + 1e-5f) continue;
                var q = Vector3.Cross(offset, ab);
                float v = Vector3.Dot(ray.direction, q) / determinant;
                if (v < -1e-5f || u + v > 1f + 1e-5f) continue;
                float distance = Vector3.Dot(ac, q) / determinant;
                if (distance < 0f || distance > reach) continue;
                reach = distance;
                hit = true;
            }
            return hit;
        }

        public static Color32 WithSway(Color32 c, float sway)
        {
            if (sway <= 0.001f)
                return new Color32(c.r, c.g, c.b, 255);

            float clamped = Mathf.Clamp(sway, 0.02f, 0.85f);
            byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt((1f - clamped) * 255f), 30, 250);
            return new Color32(c.r, c.g, c.b, alpha);
        }

        public void Clear()
        {
            _vertices.Clear();
            _normals.Clear();
            _colors.Clear();
            _surfaceTypes?.Clear();
            _triangles.Clear();
            _origin = Vector3.zero;
            _quarterTurns = 0;
            WetSurface = false;
        }

        internal void ConformToTerrain(V2.ContinuousHeightmap terrain, Vector3 origin)
        {
            for (int i = 0; i < _vertices.Count; i++)
            {
                var vertex = _vertices[i];
                vertex.y += terrain.SampleHeight(origin.x + vertex.x, origin.z + vertex.z) - origin.y;
                _vertices[i] = vertex;
            }
        }

        internal void OffsetVertices(int first, Vector3 offset)
        {
            for (int i = first; i < _vertices.Count; i++) _vertices[i] += offset;
        }

        public void SetFrame(Vector3 origin, int quarterTurns)
        {
            _origin = origin;
            _quarterTurns = ((quarterTurns % 4) + 4) % 4;
        }

        public void AddQuad(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Vector3 outward, Color32 color,
            BuildingSurface surface = BuildingSurface.Plain) =>
            AddQuadColors(v0, v1, v2, v3, color, color, color, color, outward, surface);

        internal void AddSmoothStrip(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3,
            Vector3 startNormal, Vector3 endNormal, Color32 color) =>
            AddQuadColors(v0, v1, v2, v3, color, color, color, color, Vector3.up,
                startNormal: startNormal, endNormal: endNormal);

        public void AddQuadColors(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Color32 c0, Color32 c1, Color32 c2, Color32 c3, Vector3 outward,
            BuildingSurface surface = BuildingSurface.Plain, Vector3? startNormal = null, Vector3? endNormal = null,
            (Vector3 A, Vector3 B, Vector3 C, Vector3 D)? normals = null)
        {
            Vector3 p0 = TransformPoint(v0);
            Vector3 p1 = TransformPoint(v1);
            Vector3 p2 = TransformPoint(v2);
            Vector3 p3 = TransformPoint(v3);
            Vector3 outW = Rotate(outward);

            Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
            bool reverse = Vector3.Dot(n, outW) < 0f;
            if (reverse)
            {
                Vector3 tmp = p1;
                p1 = p3;
                p3 = tmp;
                Color32 tc = c1;
                c1 = c3;
                c3 = tc;
                n = -n;
            }

            Vector3 normal = n.sqrMagnitude > 1e-10f ? n.normalized : outW.normalized;
            int index = _vertices.Count;
            _vertices.Add(p0);
            _vertices.Add(p1);
            _vertices.Add(p2);
            _vertices.Add(p3);
            Vector3 firstNormal = startNormal.HasValue ? Rotate(startNormal.Value).normalized : normal;
            Vector3 lastNormal = endNormal.HasValue ? Rotate(endNormal.Value).normalized : normal;
            _normals.Add(normals.HasValue ? Rotate(normals.Value.A) : firstNormal);
            _normals.Add(normals.HasValue ? Rotate(reverse ? normals.Value.D : normals.Value.B) : reverse ? firstNormal : lastNormal);
            _normals.Add(normals.HasValue ? Rotate(normals.Value.C) : lastNormal);
            _normals.Add(normals.HasValue ? Rotate(reverse ? normals.Value.B : normals.Value.D) : reverse ? lastNormal : firstNormal);
            _colors.Add(c0);
            _colors.Add(c1);
            _colors.Add(c2);
            _colors.Add(c3);
            AddSurfaceVertices(surface, 4);
            _triangles.Add(index);
            _triangles.Add(index + 1);
            _triangles.Add(index + 2);
            _triangles.Add(index);
            _triangles.Add(index + 2);
            _triangles.Add(index + 3);
        }

        public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color32 color,
            BuildingSurface surface = BuildingSurface.Plain) =>
            AddTriangleColors(a, b, c, color, color, color, outward, surface);

        internal void AddTriangleColors(Vector3 a, Vector3 b, Vector3 c, Color32 ca, Color32 cb, Color32 cc,
            Vector3 outward, BuildingSurface surface = BuildingSurface.Plain,
            (Vector3 A, Vector3 B, Vector3 C)? normals = null)
        {
            Vector3 pa = TransformPoint(a);
            Vector3 pb = TransformPoint(b);
            Vector3 pc = TransformPoint(c);
            Vector3 outW = Rotate(outward);

            Vector3 n = Vector3.Cross(pb - pa, pc - pa);
            if (Vector3.Dot(n, outW) < 0f)
            {
                Vector3 tmp = pb;
                pb = pc;
                pc = tmp;
                Color32 swapped = cb;
                cb = cc;
                cc = swapped;
                n = -n;
                if (normals.HasValue)
                {
                    var smooth = normals.Value;
                    normals = (smooth.A, smooth.C, smooth.B);
                }
            }

            Vector3 normal = n.sqrMagnitude > 1e-10f ? n.normalized : outW.normalized;
            int index = _vertices.Count;
            _vertices.Add(pa);
            _vertices.Add(pb);
            _vertices.Add(pc);
            _normals.Add(normals.HasValue ? Rotate(normals.Value.A) : normal);
            _normals.Add(normals.HasValue ? Rotate(normals.Value.B) : normal);
            _normals.Add(normals.HasValue ? Rotate(normals.Value.C) : normal);
            _colors.Add(ca);
            _colors.Add(cb);
            _colors.Add(cc);
            AddSurfaceVertices(surface, 3);
            _triangles.Add(index);
            _triangles.Add(index + 1);
            _triangles.Add(index + 2);
        }

        public void AddBox(Vector3 center, Vector3 size, Color32 side, Color32 top, bool bottom = false,
            BuildingSurface wallSurface = BuildingSurface.Plain, BuildingSurface topSurface = BuildingSurface.Plain)
        {
            float hx = size.x * 0.5f;
            float hy = size.y * 0.5f;
            float hz = size.z * 0.5f;

            float x0 = center.x - hx;
            float x1 = center.x + hx;
            float y0 = center.y - hy;
            float y1 = center.y + hy;
            float z0 = center.z - hz;
            float z1 = center.z + hz;

            // +Z
            AddQuad(new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), Vector3.forward, side, wallSurface);
            // -Z
            AddQuad(new Vector3(x1, y0, z0), new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), Vector3.back, side, wallSurface);
            // +X
            AddQuad(new Vector3(x1, y0, z1), new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), Vector3.right, side, wallSurface);
            // -X
            AddQuad(new Vector3(x0, y0, z0), new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0), Vector3.left, side, wallSurface);
            // +Y
            AddQuad(new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), new Vector3(x0, y1, z0), Vector3.up, top, topSurface);

            if (bottom)
                AddQuad(new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x0, y0, z1), Vector3.down, side, wallSurface);
        }

        /// <summary>
        /// Emits a decal quad offset 0.02 units outward on a box face.
        /// sideIndex: 0=+Z, 1=-Z, 2=+X, 3=-X. u0..u1 is relative to boxCenter along the face's horizontal axis; y0..y1 is local Y.
        /// </summary>
        public void AddFacadeRect(Vector3 boxCenter, Vector3 boxSize, int sideIndex, float u0, float u1, float y0, float y1, Color32 color,
            BuildingSurface surface = BuildingSurface.Plain)
        {
            const float offset = 0.02f;
            float hx = boxSize.x * 0.5f;
            float hz = boxSize.z * 0.5f;

            switch (sideIndex)
            {
                case 0: // +Z
                {
                    float z = boxCenter.z + hz + offset;
                    AddQuad(
                        new Vector3(boxCenter.x + u0, y0, z),
                        new Vector3(boxCenter.x + u1, y0, z),
                        new Vector3(boxCenter.x + u1, y1, z),
                        new Vector3(boxCenter.x + u0, y1, z),
                        Vector3.forward, color, surface);
                    break;
                }
                case 1: // -Z
                {
                    float z = boxCenter.z - hz - offset;
                    AddQuad(
                        new Vector3(boxCenter.x + u1, y0, z),
                        new Vector3(boxCenter.x + u0, y0, z),
                        new Vector3(boxCenter.x + u0, y1, z),
                        new Vector3(boxCenter.x + u1, y1, z),
                        Vector3.back, color, surface);
                    break;
                }
                case 2: // +X
                {
                    float x = boxCenter.x + hx + offset;
                    AddQuad(
                        new Vector3(x, y0, boxCenter.z + u1),
                        new Vector3(x, y0, boxCenter.z + u0),
                        new Vector3(x, y1, boxCenter.z + u0),
                        new Vector3(x, y1, boxCenter.z + u1),
                        Vector3.right, color, surface);
                    break;
                }
                default: // -X
                {
                    float x = boxCenter.x - hx - offset;
                    AddQuad(
                        new Vector3(x, y0, boxCenter.z + u0),
                        new Vector3(x, y0, boxCenter.z + u1),
                        new Vector3(x, y1, boxCenter.z + u1),
                        new Vector3(x, y1, boxCenter.z + u0),
                        Vector3.left, color, surface);
                    break;
                }
            }
        }

        public void AddGableRoof(Vector3 baseCenter, float width, float depth, float height, float overhang, Color32 roof, Color32 gable,
            BuildingSurface roofSurface = BuildingSurface.Roof)
        {
            float hx = width * 0.5f;
            float hz = depth * 0.5f;
            float x0 = baseCenter.x - hx - overhang;
            float x1 = baseCenter.x + hx + overhang;
            float z0 = baseCenter.z - hz - overhang;
            float z1 = baseCenter.z + hz + overhang;
            float yBase = baseCenter.y;
            float yTop = baseCenter.y + height;

            // Two roof slopes (ridge along X)
            AddQuad(
                new Vector3(x0, yBase, z1),
                new Vector3(x1, yBase, z1),
                new Vector3(x1, yTop, baseCenter.z),
                new Vector3(x0, yTop, baseCenter.z),
                new Vector3(0f, 1f, 1f), roof, roofSurface);

            AddQuad(
                new Vector3(x1, yBase, z0),
                new Vector3(x0, yBase, z0),
                new Vector3(x0, yTop, baseCenter.z),
                new Vector3(x1, yTop, baseCenter.z),
                new Vector3(0f, 1f, -1f), roof, roofSurface);

            // Two gable triangles flush with the wall ends
            float gx0 = baseCenter.x - hx;
            float gx1 = baseCenter.x + hx;
            float gz0 = baseCenter.z - hz;
            float gz1 = baseCenter.z + hz;
            AddTriangle(
                new Vector3(gx1, yBase, gz1),
                new Vector3(gx1, yBase, gz0),
                new Vector3(gx1, yTop, baseCenter.z),
                Vector3.right, gable, BuildingSurface.Masonry);
            AddTriangle(
                new Vector3(gx0, yBase, gz0),
                new Vector3(gx0, yBase, gz1),
                new Vector3(gx0, yTop, baseCenter.z),
                Vector3.left, gable, BuildingSurface.Masonry);
        }

        public void AddCylinder(Vector3 baseCenter, float rBottom, float rTop, float height, int segments, Color32 color, bool capTop, Color32 capColor) =>
            AddCylinder(baseCenter, rBottom, rTop, height, segments, color, color, capTop, capColor);

        public void AddCylinder(Vector3 baseCenter, float rBottom, float rTop, float height, int segments, Color32 bottomColor, Color32 topColor, bool capTop, Color32 capColor)
        {
            float step = Mathf.PI * 2f / segments;
            float y0 = baseCenter.y;
            float y1 = baseCenter.y + height;
            Vector3 topCenter = new Vector3(baseCenter.x, y1, baseCenter.z);

            for (int i = 0; i < segments; i++)
            {
                float a0 = i * step;
                float a1 = (i + 1) * step;
                float mid = (a0 + a1) * 0.5f;

                float c0 = Mathf.Cos(a0);
                float s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1);
                float s1 = Mathf.Sin(a1);

                Vector3 p00 = new Vector3(baseCenter.x + c0 * rBottom, y0, baseCenter.z + s0 * rBottom);
                Vector3 p10 = new Vector3(baseCenter.x + c1 * rBottom, y0, baseCenter.z + s1 * rBottom);
                Vector3 p11 = new Vector3(baseCenter.x + c1 * rTop, y1, baseCenter.z + s1 * rTop);
                Vector3 p01 = new Vector3(baseCenter.x + c0 * rTop, y1, baseCenter.z + s0 * rTop);

                Vector3 outward = new Vector3(Mathf.Cos(mid), 0f, Mathf.Sin(mid));
                AddQuadColors(p10, p00, p01, p11, bottomColor, bottomColor, topColor, topColor, outward);

                if (capTop)
                    AddTriangle(topCenter, p11, p01, Vector3.up, capColor);
            }
        }

        public void AddWheelCylinder(Vector3 center, float radius, float width, int segments, Color32 tireColor, Color32 hubColor)
        {
            float step = Mathf.PI * 2f / segments;
            float x0 = center.x - width * 0.5f;
            float x1 = center.x + width * 0.5f;
            Vector3 leftCenter = new Vector3(x0, center.y, center.z);
            Vector3 rightCenter = new Vector3(x1, center.y, center.z);

            for (int i = 0; i < segments; i++)
            {
                float a0 = i * step;
                float a1 = (i + 1) * step;
                float mid = (a0 + a1) * 0.5f;

                float c0 = Mathf.Cos(a0) * radius;
                float s0 = Mathf.Sin(a0) * radius;
                float c1 = Mathf.Cos(a1) * radius;
                float s1 = Mathf.Sin(a1) * radius;

                Vector3 l0 = new Vector3(x0, center.y + s0, center.z + c0);
                Vector3 l1 = new Vector3(x0, center.y + s1, center.z + c1);
                Vector3 r0 = new Vector3(x1, center.y + s0, center.z + c0);
                Vector3 r1 = new Vector3(x1, center.y + s1, center.z + c1);

                Vector3 outward = new Vector3(0f, Mathf.Sin(mid), Mathf.Cos(mid));
                AddQuad(l0, r0, r1, l1, outward, tireColor);

                Color32 spokeTint = (i & 1) == 0 ? hubColor : tireColor;
                AddTriangle(rightCenter, r0, r1, Vector3.right, spokeTint);
                AddTriangle(leftCenter, l1, l0, Vector3.left, spokeTint);
            }
        }

        public void AddFlatQuad(float x0, float z0, float x1, float z1, float y, Color32 color)
        {
            AddQuad(new Vector3(x0, y, z0), new Vector3(x0, y, z1),
                new Vector3(x1, y, z1), new Vector3(x1, y, z0), Vector3.up, color);
        }

        public void AddSimpleBox(Vector3 center, Vector3 size, Color32 wallColor, Color32 topColor)
        {
            Vector3 half = size * 0.5f;
            Vector3 b00 = new Vector3(center.x - half.x, center.y - half.y, center.z - half.z);
            Vector3 b01 = new Vector3(center.x - half.x, center.y - half.y, center.z + half.z);
            Vector3 b11 = new Vector3(center.x + half.x, center.y - half.y, center.z + half.z);
            Vector3 b10 = new Vector3(center.x + half.x, center.y - half.y, center.z - half.z);
            Vector3 t00 = new Vector3(center.x - half.x, center.y + half.y, center.z - half.z);
            Vector3 t01 = new Vector3(center.x - half.x, center.y + half.y, center.z + half.z);
            Vector3 t11 = new Vector3(center.x + half.x, center.y + half.y, center.z + half.z);
            Vector3 t10 = new Vector3(center.x + half.x, center.y + half.y, center.z - half.z);

            AddQuad(t00, t01, t11, t10, Vector3.up, topColor);
            AddQuad(b01, b11, t11, t01, Vector3.forward, wallColor);
            AddQuad(b10, b00, t00, t10, Vector3.back, wallColor);
            AddQuad(b00, b01, t01, t00, Vector3.left, wallColor);
            AddQuad(b11, b10, t10, t11, Vector3.right, wallColor);
        }

        internal void SetVertexColor(int start, int count, Color32 color)
        {
            for (int i = start; i < start + count; i++) _colors[i] = color;
        }

        internal void TintVertexColors(Color32 tint)
        {
            for (int i = 0; i < _colors.Count; i++)
            {
                Color32 color = Color32.Lerp(_colors[i], tint, .48f);
                color.a = tint.a;
                _colors[i] = color;
            }
        }

        internal void ApplyColors(Mesh mesh) => mesh.SetColors(_colors);

        public void ApplyTo(Mesh mesh)
        {
            mesh.Clear();
            if (_vertices.Count == 0) return;

            mesh.indexFormat = _vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(_vertices);
            mesh.SetNormals(_normals);
            mesh.SetColors(_colors);
            if (_surfaceTypes != null) mesh.SetUVs(1, _surfaceTypes);
            mesh.SetTriangles(_triangles, 0);
            mesh.RecalculateBounds();
        }

        // Both builders carry building surface data. Rotate the source around its local origin first.
        internal void AppendTranslated(MeshBuilder source, Vector3 translation)
        {
            if (_surfaceTypes == null || source._surfaceTypes == null) throw new InvalidOperationException("Both builders need building surface data.");
            int offset = _vertices.Count;
            foreach (var vertex in source._vertices) _vertices.Add(vertex + translation);
            _normals.AddRange(source._normals);
            _colors.AddRange(source._colors);
            _surfaceTypes.AddRange(source._surfaceTypes);
            foreach (int index in source._triangles) _triangles.Add(offset + index);
        }

        internal void AppendTriangleTranslated(MeshBuilder source, int triangle, Vector3 translation)
        {
            if (_surfaceTypes == null || source._surfaceTypes == null) throw new InvalidOperationException("Both builders need building surface data.");
            for (int corner = 0; corner < 3; corner++)
            {
                int index = source._triangles[triangle * 3 + corner];
                _triangles.Add(_vertices.Count);
                _vertices.Add(source._vertices[index] + translation);
                _normals.Add(source._normals[index]);
                _colors.Add(source._colors[index]);
                _surfaceTypes.Add(source._surfaceTypes[index]);
            }
        }

        internal void ScaleVertices(int start, Vector3 origin, Vector3 scale)
        {
            var inverse = new Vector3(1 / scale.x, 1 / scale.y, 1 / scale.z);
            for (int i = start; i < _vertices.Count; i++)
            {
                _vertices[i] = origin + Vector3.Scale(_vertices[i] - origin, scale);
                _normals[i] = Vector3.Scale(_normals[i], inverse).normalized;
            }
        }

        internal void RotateHorizontal(int start, Vector3 center, RoadPoint forward)
        {
            for (int i = start; i < _vertices.Count; i++)
            {
                _vertices[i] = center + Rotate(_vertices[i] - center);
                _normals[i] = Rotate(_normals[i]);
            }

            Vector3 Rotate(Vector3 v) => new Vector3(forward.Z * v.x + forward.X * v.z,
                v.y, forward.Z * v.z - forward.X * v.x);
        }

        internal bool TryComputeLocalBounds(int startVertex, Vector3 origin, int quarterTurns, float minBodyY,
            out Vector3 bodyMin, out Vector3 bodyMax, out float maxY)
        {
            bodyMin = Vector3.zero;
            bodyMax = Vector3.zero;
            maxY = 0f;
            if (startVertex >= _vertices.Count) return false;

            int inverseTurns = ((4 - (quarterTurns & 3)) & 3);
            bool hasBody = false;
            Vector3 allMin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            Vector3 allMax = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
            Vector3 bMin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            Vector3 bMax = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

            for (int i = startVertex; i < _vertices.Count; i++)
            {
                Vector3 local = RotateTurns(_vertices[i] - origin, inverseTurns);
                if (local.x < allMin.x) allMin.x = local.x;
                if (local.y < allMin.y) allMin.y = local.y;
                if (local.z < allMin.z) allMin.z = local.z;
                if (local.x > allMax.x) allMax.x = local.x;
                if (local.y > allMax.y) allMax.y = local.y;
                if (local.z > allMax.z) allMax.z = local.z;

                if (local.y >= minBodyY)
                {
                    hasBody = true;
                    if (local.x < bMin.x) bMin.x = local.x;
                    if (local.y < bMin.y) bMin.y = local.y;
                    if (local.z < bMin.z) bMin.z = local.z;
                    if (local.x > bMax.x) bMax.x = local.x;
                    if (local.y > bMax.y) bMax.y = local.y;
                    if (local.z > bMax.z) bMax.z = local.z;
                }
            }

            maxY = allMax.y;
            bodyMin = hasBody ? bMin : allMin;
            bodyMax = hasBody ? bMax : allMax;
            return true;
        }

        private static Vector3 RotateTurns(Vector3 v, int quarterTurns)
        {
            switch (quarterTurns & 3)
            {
                case 1: return new Vector3(v.z, v.y, -v.x);
                case 2: return new Vector3(-v.x, v.y, -v.z);
                case 3: return new Vector3(-v.z, v.y, v.x);
                default: return v;
            }
        }

        private Vector3 Rotate(Vector3 v)
        {
            switch (_quarterTurns)
            {
                case 1: return new Vector3(v.z, v.y, -v.x);
                case 2: return new Vector3(-v.x, v.y, -v.z);
                case 3: return new Vector3(-v.z, v.y, v.x);
                default: return v;
            }
        }

        private Vector3 TransformPoint(Vector3 v) => Rotate(v) + _origin;
    }
}
