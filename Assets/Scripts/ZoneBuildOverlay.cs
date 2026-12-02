using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed class ZoneBuildOverlay : IDisposable
    {
        private const int Size = ChunkRenderScheduler.Size;
        private const int Count = ChunkRenderScheduler.Count;
        private const int WorkPerFrame = 2;
        private readonly CitySimulation _city;
        private readonly float _cellSize;
        private readonly List<ZonedPlot> _plots = new List<ZonedPlot>();
        private readonly Material _material;
        private readonly GameObject _root;
        private readonly MeshBuilder _builder = new MeshBuilder();
        private readonly Mesh[] _meshes = new Mesh[Count * Count];
        private readonly GameObject[] _chunks = new GameObject[Count * Count];
        private readonly bool[] _queued = new bool[Count * Count];
        private CellType _type;
        private Color32 _color;
        private int _depth;
        private Density? _density;

        internal ZoneBuildOverlay(CitySimulation city, float cellSize, Material material, Transform parent)
        {
            _city = city;
            _cellSize = cellSize;
            _material = new Material(material);
            _material.SetFloat("_UseVertexAlpha", 1);
            _material.SetFloat("_OverlayZTest", (float)CompareFunction.LessEqual);
            _root = new GameObject("ZoneBuildOverlay");
            _root.transform.SetParent(parent, false);
            _root.SetActive(false);
            _city.CellChanged += MarkTile;
            _city.TerrainChanged += MarkTile;
            _city.RoadSegmentChanged += MarkSegment;
        }

        internal void Configure(CellType type, int depth, Color color, Density? density = null)
        {
            if (type != _type || depth != _depth || density != _density)
            {
                _type = type;
                _depth = depth;
                _density = density;
                _color = color;
                // Include cached chunks (which may need to clear) and the streets which seed new tiles.
                for (int index = 0; index < _meshes.Length; index++)
                    if (_meshes[index] != null) MarkChunk(index / Count, index % Count);
                foreach (int index in _city.OccupiedIndices)
                {
                    int x = index / CitySimulation.GridSize, z = index % CitySimulation.GridSize;
                    if (_city.GetCell(x, z).Type is CellType.Road or CellType.Sidewalk) MarkTile(x, z);
                }
            }
            SetVisible(true);
        }

        internal void SetVisible(bool visible)
        {
            if (_root.activeSelf != visible) _root.SetActive(visible);
        }

        private void MarkTile(int x, int z)
        {
            if (_depth == 0) return;
            int max = CitySimulation.GridSize - 1;
            // A road edit can change the frontage behind an adjacent sidewalk.
            int reach = _depth + 2;
            for (int cx = Math.Max(0, x - reach) / Size; cx <= Math.Min(max, x + reach) / Size; cx++)
            for (int cz = Math.Max(0, z - reach) / Size; cz <= Math.Min(max, z + reach) / Size; cz++)
                MarkChunk(cx, cz);
        }

        private void MarkSegment(int id, RoadSegment segment, bool added)
        {
            foreach (var (x, z) in CitySimulation.SegmentFootprint(segment)) MarkTile(x, z);
        }

        private void MarkChunk(int cx, int cz)
        {
            _queued[cx * Count + cz] = true;
        }

        internal void Update(WorldView view)
        {
            if (!_root.activeSelf) return;
            int budget = WorkPerFrame;
            for (int cx = view.MinX / Size; cx <= view.MaxX / Size; cx++)
            for (int cz = view.MinZ / Size; cz <= view.MaxZ / Size; cz++)
            {
                int index = cx * Count + cz;
                if (!_queued[index]) continue;
                _queued[index] = false;
                Rebuild(index);
                if (--budget == 0) return;
            }
        }

        private void Rebuild(int index)
        {
            _builder.Clear();
            int startX = index / Count * Size, startZ = index % Count * Size;
            int endX = Math.Min(startX + Size, CitySimulation.GridSize);
            int endZ = Math.Min(startZ + Size, CitySimulation.GridSize);
            int margin = _depth;
            _city.PlanFrontageZone(Math.Max(0, startX - margin), Math.Max(0, startZ - margin),
                Math.Min(CitySimulation.GridSize - 1, endX + margin - 1),
                Math.Min(CitySimulation.GridSize - 1, endZ + margin - 1), _type, _depth, _density, _plots,
                checkBudget: false);
            Color32 tint = _color;
            tint.a = 96;
            foreach (var plot in _plots)
            {
                RoadsideStation pose = plot.Frontage;
                if (pose.x >= startX && pose.x < endX && pose.z >= startZ && pose.z < endZ)
                    AddFootprint(_builder, pose, _cellSize, startX, startZ, .16f, tint);
            }

            GameObject chunk = _chunks[index];
            if (_builder.VertexCount == 0)
            {
                if (chunk != null) chunk.SetActive(false);
                return;
            }
            if (chunk == null)
            {
                chunk = _chunks[index] = new GameObject("ZoneBuildChunk");
                chunk.transform.SetParent(_root.transform, false);
                chunk.transform.localPosition = new Vector3(startX * _cellSize, 0, startZ * _cellSize);
                Mesh mesh = _meshes[index] = new Mesh { name = "ZoneBuildChunk" };
                mesh.MarkDynamic();
                chunk.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = chunk.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            _builder.ApplyTo(_meshes[index]);
            if (!chunk.activeSelf) chunk.SetActive(true);
        }

        internal static void AddFootprint(MeshBuilder mesh, RoadsideStation pose, float cellSize, int originX,
            int originZ, float lift, Color32 color)
        {
            RoadPoint across = pose.Facing.Right * (pose.Span * .48f);
            RoadPoint along = pose.Facing * (pose.Length * .48f);
            int divisions = Math.Max(1, Math.Max((int)pose.width, pose.depth));
            for (int x = 0; x < divisions; x++)
            for (int z = 0; z < divisions; z++)
                mesh.AddQuad(Point(x, z), Point(x, z + 1), Point(x + 1, z + 1), Point(x + 1, z), Vector3.up, color);

            Vector3 Point(int x, int z)
            {
                RoadPoint point = pose.Center + across * (2f * x / divisions - 1f) + along * (2f * z / divisions - 1f);
                return new Vector3((point.X - originX) * cellSize,
                    WorldTerrain.SurfaceY(point.X * cellSize, point.Z * cellSize, cellSize) + lift,
                    (point.Z - originZ) * cellSize);
            }
        }

        public void Dispose()
        {
            _city.CellChanged -= MarkTile;
            _city.TerrainChanged -= MarkTile;
            _city.RoadSegmentChanged -= MarkSegment;
            foreach (Mesh mesh in _meshes)
                if (mesh != null) UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(_material);
            UnityEngine.Object.Destroy(_root);
        }
    }
}
