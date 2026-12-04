using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity.V2
{
    internal sealed class TerrainChunkRendererV2 : IDisposable
    {
        private readonly ContinuousHeightmap _map;
        private readonly Action<Bounds2D> _dirty;
        private static readonly Color32 Grass = new Color32(132, 152, 95, 255);
        private static readonly Color32 Sand = new Color32(183, 165, 120, 255);
        private static readonly Color32 Rock = new Color32(124, 125, 113, 255);

        internal TerrainChunkRendererV2(ContinuousHeightmap map, Action<Bounds2D> dirty)
        {
            _map = map;
            _dirty = dirty;
            _map.VertexChanged += InvalidateVertex;
        }

        public void Invalidate(Bounds2D bounds) => _dirty(bounds.Expand(_map.VertexSpacing * 2));
        public void Invalidate(IReadOnlyList<HeightEdit> edits)
        {
            foreach (var edit in edits) InvalidateVertex(edit.VertexIndex);
        }

        private void InvalidateVertex(int index)
        {
            float x = index / _map.VertexResolution * _map.VertexSpacing;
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
            for (int i = 0; i < divisions; i++)
                for (int j = 0; j < divisions; j++)
                {
                    float u = Mathf.Lerp(x0, x1, i / (float)divisions), v = Mathf.Lerp(z0, z1, j / (float)divisions);
                    float s = Mathf.Lerp(x0, x1, (i + 1f) / divisions), t = Mathf.Lerp(z0, z1, (j + 1f) / divisions);
                    var a = Point(u, v); var b = Point(u, t); var c = Point(s, t); var d = Point(s, v);
                    var mesh = pages.Reserve(4);
                    mesh.WetSurface = false;
                    mesh.AddQuadColors(a, b, c, d, Tint(a), Tint(b), Tint(c), Tint(d), Vector3.up, _map.VertexSandCoverage(Index(u, v)) > 100 ? BuildingSurface.Plain : BuildingSurface.Terrain,
                        normals: (Normal(a), Normal(b), Normal(c), Normal(d)));
                    if (Mathf.Min(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y)) < 0)
                    {
                        var kind = _map.VertexWaterKind(Index((u + s) / 2, (v + t) / 2));
                        Water(a, b, c, kind, pages);
                        Water(a, c, d, kind, pages);
                    }
                }
            Scenery(x, z, detail, pages, network);
        }

        private readonly List<EntityId> _nearby = new List<EntityId>();

        private void Scenery(int x, int z, ChunkDetail detail, RibbonChunkPages pages, RoadNetworkV2 network)
        {
            if (detail == ChunkDetail.Far) return;
            uint seed = unchecked((uint)(x * 73856093 ^ z * 19349663));
            float px = (x + .15f + .7f * ((seed >> 8) & 255) / 255f) * 32;
            float pz = (z + .15f + .7f * ((seed >> 16) & 255) / 255f) * 32;
            var p = Point(px, pz);
            if (p.y < .4f || _map.SampleSlope(px, pz) > .6f || _map.VertexSandCoverage(Index(px, pz)) > 128) return;
            var point = new Vec2(px, pz);
            network.QueryEdgesInRadius(point, 2, _nearby);
            foreach (var id in _nearby)
            {
                network.TryGetEdge(id, out var e);
                e.Curve.ClosestPoint(point, out _, out float distanceSq);
                float clearance = RoadProfile.Get(e.Kind).HalfWidth + 2;
                if (distanceSq < clearance * clearance) return;
            }
            TreeMeshFactory.AddWildTreeOverview(pages.Reserve(4000), p, 1.1f, seed, .5f);
        }

        private Vector3 Point(float x, float z) => new Vector3(x, _map.SampleHeight(x, z), z);
        private Vector3 Normal(Vector3 p) => RoadRibbonRenderer.Vector(_map.SampleNormal(p.x, p.z));
        private Color32 Tint(Vector3 p)
        {
            float sand = _map.VertexSandCoverage(Index(p.x, p.z)) / 255f;
            float slope = _map.SampleSlope(p.x, p.z);
            return Color.Lerp(Color.Lerp(Grass, Sand, sand), Rock, Mathf.InverseLerp(.25f, .9f, slope));
        }

        private static void Water(Vector3 a, Vector3 b, Vector3 c, WaterKind kind, RibbonChunkPages pages)
        {
            Span<Vector3> output = stackalloc Vector3[4];
            int count = ClipWaterTriangle(a, b, c, output);
            bool river = kind == WaterKind.River || kind == WaterKind.Land;
            var layer = kind == WaterKind.Sea ? RibbonChunkPages.Layer.Sea : RibbonChunkPages.Layer.Fresh;
            for (int i = 1; i < count - 1; i++)
            {
                var p = output[0]; var q = output[i]; var r = output[i + 1];
                pages.Reserve(3, layer).AddTriangleColors(Surface(p), Surface(q), Surface(r), Data(p), Data(q), Data(r), Vector3.up);
            }
            Vector3 Surface(Vector3 p) => new Vector3(p.x, 0, p.z);
            Color32 Data(Vector3 p) => new Color32((byte)(255 * Mathf.Clamp01(1 + p.y / 3)), 0, 128, river ? (byte)215 : (byte)128);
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
