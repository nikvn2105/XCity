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
        private const int WorkPerFrame = 8;
        private readonly CitySimulation _city;
        private readonly float _cellSize;
        private readonly Func<int, int, bool> _open, _frontage;
        private readonly Material _material;
        private readonly GameObject _root;
        private readonly MeshBuilder _builder = new MeshBuilder();
        private readonly Mesh[] _meshes = new Mesh[Count * Count];
        private readonly GameObject[] _chunks = new GameObject[Count * Count];
        private readonly bool[] _queued = new bool[Count * Count];
        private readonly Queue<int> _dirty = new Queue<int>(Count * Count);
        private CellType _type;
        private Color32 _color;
        private int _depth;

        internal ZoneBuildOverlay(CitySimulation city, float cellSize, Material material, Transform parent)
        {
            _city = city;
            _cellSize = cellSize;
            _open = city.IsOpenZoneTile;
            _frontage = city.HasZoneRoadAccess;
            _material = new Material(material);
            _material.SetFloat("_UseVertexAlpha", 1);
            _material.SetFloat("_OverlayZTest", (float)CompareFunction.LessEqual);
            _root = new GameObject("ZoneBuildOverlay");
            _root.transform.SetParent(parent, false);
            _root.SetActive(false);
            _city.CellChanged += MarkTile;
            _city.TerrainChanged += MarkTile;
        }

        internal void Configure(CellType type, int depth, Color color)
        {
            if (type != _type || depth != _depth)
            {
                _type = type;
                _depth = depth;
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
            int reach = _city.Roads.HasSidewalks ? _depth + 1 : _depth;
            for (int cx = Math.Max(0, x - reach) / Size; cx <= Math.Min(max, x + reach) / Size; cx++)
            for (int cz = Math.Max(0, z - reach) / Size; cz <= Math.Min(max, z + reach) / Size; cz++)
                MarkChunk(cx, cz);
        }

        private void MarkChunk(int cx, int cz)
        {
            int index = cx * Count + cz;
            if (_queued[index]) return;
            _queued[index] = true;
            _dirty.Enqueue(index);
        }

        internal void Update()
        {
            if (!_root.activeSelf) return;
            for (int i = 0; i < WorkPerFrame && _dirty.Count != 0; i++)
            {
                int index = _dirty.Dequeue();
                _queued[index] = false;
                Rebuild(index);
            }
        }

        private void Rebuild(int index)
        {
            _builder.Clear();
            int startX = index / Count * Size, startZ = index % Count * Size;
            int endX = Math.Min(startX + Size, CitySimulation.GridSize);
            int endZ = Math.Min(startZ + Size, CitySimulation.GridSize);
            for (int x = startX; x < endX; x++)
            for (int z = startZ; z < endZ; z++)
            {
                int distance = _type == CellType.Residential ? _city.ResidentialBuildDistance(x, z) :
                    ZoneBuildCoverage.Distance(x, z, _depth, _open, _frontage);
                if (distance == 0) continue;
                var road = distance == 1 ? _city.Roads.GetFrontageAccess(x, z) : RoadConnections.None;
                float left = (x - startX + .04f) * _cellSize, right = left + .92f * _cellSize;
                float bottom = (z - startZ + .04f) * _cellSize, top = bottom + .92f * _cellSize;
                TerrainPatch surface = WorldTerrain.GetSurface(x, z);
                const float lift = .14f;
                _builder.AddQuadColors(new Vector3(left, surface.Sample(.04f, .04f) + lift, bottom),
                    new Vector3(left, surface.Sample(.04f, .96f) + lift, top),
                    new Vector3(right, surface.Sample(.96f, .96f) + lift, top),
                    new Vector3(right, surface.Sample(.96f, .04f) + lift, bottom),
                    Tint(RoadConnections.West | RoadConnections.South), Tint(RoadConnections.West | RoadConnections.North),
                    Tint(RoadConnections.East | RoadConnections.North), Tint(RoadConnections.East | RoadConnections.South),
                    Vector3.up);

                Color32 Tint(RoadConnections corner)
                {
                    var tint = _color;
                    tint.a = (byte)(distance == 1 ? (road & corner) != 0 ? 127 : 67 : Math.Max(24, 92 - 20 * distance));
                    return tint;
                }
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

        public void Dispose()
        {
            _city.CellChanged -= MarkTile;
            _city.TerrainChanged -= MarkTile;
            foreach (Mesh mesh in _meshes)
                if (mesh != null) UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(_material);
            UnityEngine.Object.Destroy(_root);
        }
    }
}
