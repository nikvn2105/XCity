using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity.V2
{
    internal sealed class TerrainChunkRendererV2 : IDisposable
    {
        private readonly ContinuousHeightmap _map;
        private readonly Action<Bounds2D> _dirty;
        private readonly byte[] _seaRim;
        // Midpoint of the grass tones in XCityVertexColor.shader, also used by the map preview.
        private static readonly Color32 Grass = new Color32(99, 125, 69, 255);
        private static readonly Color32 Sand = new Color32(183, 165, 120, 255);
        private static readonly Color32 WetSand = new Color32(152, 141, 108, 255);
        private static readonly Color32 Rock = new Color32(124, 125, 113, 255);
        private static readonly Color32 LowGrass = new Color32(104, 139, 72, 255);
        private static readonly Color32 HillGrass = new Color32(72, 102, 63, 255);
        private static readonly Color32 Alluvium = new Color32(135, 123, 75, 255);
        private static readonly Color32 Summit = new Color32(163, 164, 153, 255);
        private static readonly Color32 Riverbed = new Color32(45, 69, 69, 255);
        private static readonly Color32 Shoal = new Color32(83, 134, 113, 255);

        internal TerrainChunkRendererV2(ContinuousHeightmap map, Action<Bounds2D> dirty)
        {
            _map = map;
            _dirty = dirty;
            _seaRim = new byte[map.VertexResolution * map.VertexResolution];
            _map.VertexChanged += InvalidateVertex;
        }

        public void Invalidate(Bounds2D bounds) => _dirty(bounds.Expand(_map.VertexSpacing * 2));
        public void Invalidate(IReadOnlyList<HeightEdit> edits)
        {
            foreach (var edit in edits) InvalidateVertex(edit.VertexIndex);
        }

        private void InvalidateVertex(int index)
        {
            int n = _map.VertexResolution;
            int ix = index / n, iz = index % n;
            for (int i = Mathf.Max(0, ix - 1); i <= Mathf.Min(n - 1, ix + 1); i++)
                for (int j = Mathf.Max(0, iz - 1); j <= Mathf.Min(n - 1, iz + 1); j++)
                    _seaRim[i * n + j] = 0;
            float x = ix * _map.VertexSpacing;
            float z = index % _map.VertexResolution * _map.VertexSpacing;
            Invalidate(new Bounds2D(x, z, x, z));
        }

        private int Index(float x, float z)
        {
            int max = _map.VertexResolution - 1;
            return Mathf.Clamp(Mathf.RoundToInt(x / _map.VertexSpacing), 0, max) * _map.VertexResolution
                + Mathf.Clamp(Mathf.RoundToInt(z / _map.VertexSpacing), 0, max);
        }

        internal void Build(int x, int z, ChunkDetail detail, RibbonChunkPages pages, RoadNetworkV2 network)
        {
            // Keep boundary samples identical across levels. Terrain triangles and water clipping
            // share a diagonal, so shorelines meet the height field even after undo or grading.
            float x0 = x * 32, z0 = z * 32;
            float x1 = Mathf.Min(x0 + 32, _map.WorldSize), z1 = Mathf.Min(z0 + 32, _map.WorldSize);
            int divisions = Mathf.Max(1, Mathf.CeilToInt(32 / _map.VertexSpacing));
            if (detail == ChunkDetail.Far && TryBuildFar(x0, z0, x1, z1, divisions, pages)) return;
            for (int i = 0; i < divisions; i++)
                for (int j = 0; j < divisions; j++)
                {
                    float u = Mathf.Lerp(x0, x1, i / (float)divisions), v = Mathf.Lerp(z0, z1, j / (float)divisions);
                    float s = Mathf.Lerp(x0, x1, (i + 1f) / divisions), t = Mathf.Lerp(z0, z1, (j + 1f) / divisions);
                    var a = Point(u, v); var b = Point(u, t); var c = Point(s, t); var d = Point(s, v);
                    var mesh = pages.Reserve(4);
                    mesh.WetSurface = false;
                    mesh.AddQuadColors(a, b, c, d, Tint(a), Tint(b), Tint(c), Tint(d), Vector3.up, BuildingSurface.Terrain,
                        normals: (Normal(a), Normal(b), Normal(c), Normal(d)));
                    if (Mathf.Min(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y)) < 0)
                    {
                        Water(a, b, c, pages);
                        Water(a, c, d, pages);
                    }
                }
            Scenery(x, z, detail, pages, network);
        }

        // Keep the full-resolution rim so coarse tiles share their seams with near tiles.
        // Mixed land/water tiles retain the exact near-shore triangles.
        private bool TryBuildFar(float x0, float z0, float x1, float z1, int divisions, RibbonChunkPages pages)
        {
            bool land = _map.SampleHeight(x0,z0) >= 0;
            for (int i = 0; i <= divisions; i++)
                for (int j = 0; j <= divisions; j++)
                {
                    int index = Index(Mathf.Lerp(x0,x1,i/(float)divisions), Mathf.Lerp(z0,z1,j/(float)divisions));
                    if ((_map.Height(index) >= 0) != land || _map.VertexSandCoverage(index) != 0)
                        return false;
                }
            var center = Point((x0+x1)*.5f,(z0+z1)*.5f);
            var tint = Tint(center);
            for (int i = 0; i < divisions; i++)
            {
                float t = i/(float)divisions, next = (i+1)/(float)divisions;
                float x = Mathf.Lerp(x0,x1,t), u = Mathf.Lerp(x0,x1,next);
                float z = Mathf.Lerp(z0,z1,t), v = Mathf.Lerp(z0,z1,next);
                Face(Point(x,z0),Point(u,z0)); Face(Point(x,z1),Point(u,z1));
                Face(Point(x0,z),Point(x0,v)); Face(Point(x1,z),Point(x1,v));
            }
            return true;
            void Face(Vector3 a, Vector3 b)
            {
                if (!land) { Water(a,b,center,pages); return; }
                pages.Reserve(3).AddTriangleColors(a,b,center,Tint(a),Tint(b),tint,Vector3.up,BuildingSurface.Terrain);
            }
        }

        private readonly List<EntityId> _nearby = new List<EntityId>();

        private void Scenery(int x, int z, ChunkDetail detail, RibbonChunkPages pages, RoadNetworkV2 network)
        {
            if (detail == ChunkDetail.Far) return;
            uint seed = unchecked((uint)(x * 73856093 ^ z * 19349663));
            int count = 1;
            if (_map.TerrainRevision != 0)
            {
                float cx = x * 32 + 16, cz = z * 32 + 16;
                float moist = _map.FloodplainMoisture(Index(cx, cz));
                float basin = MapGenerator.Noise(cx, cz, 124) * .68f + MapGenerator.Noise(cx + 69, cz + 117, 54) * .32f;
                float density = basin + moist * .14f + Mathf.InverseLerp(9, 28, _map.SampleHeight(cx, cz)) * .10f;
                if (density < .48f) return;
                if (detail == ChunkDetail.Full) count = density > .68f ? 3 : density > .55f ? 2 : 1;
            }

            for (int i = 0; i < count; i++)
            {
                uint tree = unchecked(seed + (uint)i * 2654435761u);
                float px = (x + .15f + .7f * ((tree >> 8) & 255) / 255f) * 32;
                float pz = (z + .15f + .7f * ((tree >> 16) & 255) / 255f) * 32;
                var p = Point(px, pz);
                int vertex = Index(px, pz);
                if (p.y < .4f || _map.SampleSlope(px, pz) > .6f || _map.VertexSandCoverage(vertex) > 80) continue;
                var point = new Vec2(px, pz);
                if (_map.TerrainRevision != 0 && Vec2.DistanceSq(point, _map.StartPosition) < 110 * 110) continue;
                network.QueryEdgesInRadius(point, 2, _nearby);
                bool obstructed = false;
                foreach (var id in _nearby)
                {
                    network.TryGetEdge(id, out var e);
                    e.Curve.ClosestPoint(point, out _, out float distanceSq);
                    float clearance = RoadProfile.Get(e.Kind).HalfWidth + 2;
                    if (distanceSq >= clearance * clearance) continue;
                    obstructed = true;
                    break;
                }
                if (obstructed) continue;
                if (_map.TerrainRevision == 0)
                {
                    TreeMeshFactory.AddWildTreeOverview(pages.Reserve(4000), p, 1.1f, tree, .5f);
                    continue;
                }
                float roll = MapGenerator.Hash((int)px, (int)pz);
                TreeSpecies species = p.y > 14 && roll < .73f ? TreeSpecies.Spruce :
                    _map.FloodplainMoisture(vertex) > .4f && roll < .50f ? TreeSpecies.Poplar :
                    roll < .36f ? TreeSpecies.Birch : TreeSpecies.Oak;
                TreeMeshFactory.AddWildTreeOverview(pages.Reserve(4000), p, 1.35f + .63f * roll, tree, species);
            }
        }

        private Vector3 Point(float x, float z) => new Vector3(x, _map.SampleHeight(x, z), z);
        private Vector3 Normal(Vector3 p) => RoadRibbonRenderer.Vector(_map.SampleNormal(p.x, p.z));
        private Color32 Tint(Vector3 p) => SampleGroundColor(_map, Index(p.x, p.z), p.y, _map.SampleSlope(p.x, p.z));

        internal static Color32 SampleGroundColor(ContinuousHeightmap map, int index, float height, float slope)
        {
            float sand = height >= 0 && slope <= ContinuousHeightmap.MaximumBeachGrade
                ? map.VertexSandCoverage(index) / 255f : 0;
            float wetness = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, 1.4f, height));
            bool continuous = map.TerrainRevision != 0;
            float rock = continuous ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.49f, .75f, slope)) :
                Mathf.InverseLerp(.25f, .9f, slope);
            Color beach = Color.Lerp(Sand, WetSand, wetness);
            float alluvium = continuous ? map.FarmlandSuitability(index, height, slope) *
                map.FloodplainMoisture(index) : 0;
            Color grass = continuous ? Color.Lerp(LowGrass, HillGrass, Mathf.InverseLerp(4, 24, height)) : Grass;
            grass = Color.Lerp(grass, Alluvium, alluvium);
            float peak = continuous ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(31, 49, height)) : 0;
            Color color = Color.Lerp(Color.Lerp(grass, beach, sand), Color.Lerp(Rock, Summit, peak), Mathf.Max(rock, peak));
            // Alpha is procedural grass coverage on terrain vertices.
            color.a = (1f - sand) * (1f - Mathf.Max(rock, peak)) * (1f - alluvium * .85f);
            if (continuous && height < 0)
            {
                color = Color.Lerp(Riverbed, Shoal, Mathf.InverseLerp(-6, 0, height));
                color.a = 0;
            }
            return color;
        }

        private void Water(Vector3 a, Vector3 b, Vector3 c, RibbonChunkPages pages)
        {
            Span<Vector3> output = stackalloc Vector3[4];
            int count = ClipWaterTriangle(a, b, c, output);
            var deepest = a.y <= b.y ? a : b;
            if (c.y < deepest.y) deepest = c;
            var kind = _map.VertexWaterKind(Index(deepest.x, deepest.z));
            bool river = kind == WaterKind.River || kind == WaterKind.Land;
            var layer = kind == WaterKind.Sea ? RibbonChunkPages.Layer.Sea : RibbonChunkPages.Layer.Fresh;
            for (int i = 1; i < count - 1; i++)
            {
                var p = output[0]; var q = output[i]; var r = output[i + 1];
                pages.Reserve(3, layer).AddTriangleColors(Surface(p), Surface(q), Surface(r), Data(p), Data(q), Data(r), Vector3.up);
            }
            Vector3 Surface(Vector3 p) => new Vector3(p.x, 0, p.z);
            Color32 Data(Vector3 p) => new Color32(kind == WaterKind.Sea ? SeaRim(p) :
                (byte)(255 * Mathf.Clamp01(1 + p.y / 3)), 0, 128, river ? (byte)215 : (byte)128);
        }

        private byte SeaRim(Vector3 point)
        {
            // Clipped vertices lie on the contour. Other water vertices are original map samples.
            if (point.y >= -.00001f) return 255;
            int index = Index(point.x, point.z);
            if (_seaRim[index] != 0) return (byte)(_seaRim[index] - 1);
            int n = _map.VertexResolution;
            int x = index / n, z = index % n;
            float spacing = _map.VertexSpacing;
            float closest = spacing;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if ((dx == 0 && dz == 0) || dx * dz < 0) continue;
                    int nx = x + dx, nz = z + dz;
                    if ((uint)nx >= n || (uint)nz >= n) continue;
                    float h = _map.Height(nx * n + nz);
                    if (h < 0) continue;
                    float edgeLength = dx * dz == 0 ? spacing : spacing * 1.41421356f;
                    closest = Mathf.Min(closest, edgeLength * point.y / (point.y - h));
                }
            byte rim = (byte)Mathf.RoundToInt(254 * (1 - closest / spacing));
            _seaRim[index] = (byte)(rim + 1);
            return rim;
        }

        internal static int ClipWaterTriangle(Vector3 a, Vector3 b, Vector3 c, Span<Vector3> output)
        {
            Span<Vector3> input = stackalloc Vector3[] { a, b, c };
            int count = 0;
            var previous = c;
            foreach (var current in input)
            {
                if ((previous.y < 0) != (current.y < 0))
                    output[count++] = Vector3.Lerp(previous, current, previous.y / (previous.y - current.y));
                if (current.y < 0) output[count++] = current;
                previous = current;
            }
            return count;
        }

        public void Dispose() => _map.VertexChanged -= InvalidateVertex;
    }
}
