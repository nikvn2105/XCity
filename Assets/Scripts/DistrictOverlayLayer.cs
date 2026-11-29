using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed class DistrictOverlayLayer : IDisposable
    {
        internal static Color32 DistrictColor(int index) => Palette[index];
        private static readonly Color32[] Palette =
        {
            new Color32(57, 183, 244, 255), new Color32(245, 158, 52, 255),
            new Color32(54, 202, 111, 255), new Color32(225, 87, 159, 255),
            new Color32(151, 119, 242, 255), new Color32(239, 221, 78, 255),
            new Color32(35, 201, 195, 255), new Color32(233, 82, 71, 255),
            new Color32(106, 151, 235, 255), new Color32(185, 124, 74, 255),
            new Color32(162, 209, 77, 255), new Color32(238, 133, 214, 255),
            new Color32(171, 170, 191, 255), new Color32(255, 181, 151, 255),
            new Color32(30, 150, 137, 255), new Color32(143, 78, 184, 255)
        };

        private const int ChunkSize = ChunkRenderScheduler.Size;
        private const int ChunkCount = ChunkRenderScheduler.Count;
        private const int RebuildsPerFrame = 12;

        private readonly CitySimulation _city;
        private readonly float _cellSize;
        private readonly Material _material;
        private readonly GameObject _root;
        private readonly MeshBuilder _builder = new MeshBuilder();
        private readonly GameObject[] _chunks = new GameObject[ChunkCount * ChunkCount];
        private readonly Mesh[] _meshes = new Mesh[ChunkCount * ChunkCount];
        private readonly bool[] _queued = new bool[ChunkCount * ChunkCount];
        private readonly Queue<int> _dirty = new Queue<int>(ChunkCount * ChunkCount);
        private bool[] _preview;
        private int _previewDistrict;

        internal DistrictOverlayLayer(CitySimulation city, float cellSize, Material material, Transform parent)
        {
            _city = city;
            _cellSize = cellSize;
            _material = new Material(material);
            _material.SetFloat("_UseVertexAlpha", 1f);
            _root = new GameObject("DistrictOverlay");
            _root.transform.SetParent(parent, false);
            _city.DistrictTileChanged += MarkTile;
            _city.TerrainChanged += MarkTerrainTile;
            for (int id = 1; id <= CitySimulation.MaxDistricts; id++)
            {
                if (_city.GetDistrict(id).id == 0) continue;
                var cells = _city.DistrictCells(id);
                while (cells.MoveNext())
                    MarkTile(cells.Current / CitySimulation.GridSize, cells.Current % CitySimulation.GridSize);
            }
        }

        internal void SetVisible(bool visible) => _root.SetActive(visible);

        internal void BeginPreview(bool[] cells, int id)
        {
            _preview = cells;
            _previewDistrict = id;
        }

        internal void EndPreview(List<int> cells)
        {
            if (_preview == null) return;
            foreach (int index in cells)
                MarkTile(index / CitySimulation.GridSize, index % CitySimulation.GridSize);
            _preview = null;
        }

        internal void MarkTile(int x, int z)
        {
            int cx = x / ChunkSize, cz = z / ChunkSize;
            MarkChunk(cx, cz);
            if (x % ChunkSize == 0) MarkChunk(cx - 1, cz);
            if (z % ChunkSize == 0) MarkChunk(cx, cz - 1);
            if (x % ChunkSize == ChunkSize - 1) MarkChunk(cx + 1, cz);
            if (z % ChunkSize == ChunkSize - 1) MarkChunk(cx, cz + 1);
        }

        private void MarkTerrainTile(int x, int z)
        {
            if (_city.DistrictAt(x, z) != 0) MarkTile(x, z);
        }

        private void MarkChunk(int cx, int cz)
        {
            if ((uint)cx >= ChunkCount || (uint)cz >= ChunkCount) return;
            int index = cx * ChunkCount + cz;
            if (_queued[index]) return;
            _queued[index] = true;
            _dirty.Enqueue(index);
        }

        internal void Update()
        {
            for (int i = 0; i < RebuildsPerFrame && _dirty.Count != 0; i++)
            {
                int index = _dirty.Dequeue();
                _queued[index] = false;
                Rebuild(index);
            }
        }

        private int PaintedAt(int x, int z)
        {
            if ((uint)x >= CitySimulation.GridSize || (uint)z >= CitySimulation.GridSize) return 0;
            return _preview != null && _preview[CitySimulation.CellIndex(x, z)] ?
                _previewDistrict : _city.DistrictAt(x, z);
        }

        private void Rebuild(int chunk)
        {
            _builder.Clear();
            int startX = chunk / ChunkCount * ChunkSize, startZ = chunk % ChunkCount * ChunkSize;
            float half = _cellSize * 0.5f;
            const float border = 0.031f;
            bool hasTiles = false;
            for (int x = startX; x < Math.Min(startX + ChunkSize, CitySimulation.GridSize); x++)
            for (int z = startZ; z < Math.Min(startZ + ChunkSize, CitySimulation.GridSize); z++)
            {
                int id = PaintedAt(x, z);
                if (id == 0) continue;
                hasTiles = true;
                var fill = DistrictColor(_city.GetDistrict(id).color);
                fill.a = 92;
                var edge = Color32.Lerp(fill, new Color32(255, 255, 255, 255), 0.42f);
                edge.a = 235;
                var center = new Vector3((x + 0.5f) * _cellSize, 0, (z + 0.5f) * _cellSize);
                _builder.SetFrame(center, 0);
                bool land = WorldTerrain.IsLand(x, z);
                bool river = !land && WorldTerrain.IsFreshWater(x, z);
                TerrainPatch terrain = land ? WorldTerrain.GetSurface(x, z) : default;
                FreshWaterPatch water = river ? FreshWaterProfile.At(x, z) : default;
                Quad(0f, 0f, 1f, 1f, fill);
                if (PaintedAt(x - 1, z) != id) Quad(0f, 0f, border, 1f, edge);
                if (PaintedAt(x + 1, z) != id) Quad(1f - border, 0f, 1f, 1f, edge);
                if (PaintedAt(x, z - 1) != id) Quad(0f, 0f, 1f, border, edge);
                if (PaintedAt(x, z + 1) != id) Quad(0f, 1f - border, 1f, 1f, edge);

                Vector3 Point(float u, float v) => new Vector3(u * _cellSize - half,
                    (land ? terrain.Sample(u, v) : river ? water.Sample(u, v) : BridgeProfile.WaterSurface) + 0.17f,
                    v * _cellSize - half);
                void Quad(float x0, float z0, float x1, float z1, Color32 color) =>
                    _builder.AddQuad(Point(x0, z0), Point(x0, z1), Point(x1, z1), Point(x1, z0), Vector3.up, color);
            }

            var go = _chunks[chunk];
            if (!hasTiles)
            {
                if (go != null)
                {
                    _meshes[chunk].Clear();
                    go.SetActive(false);
                }
                return;
            }

            if (go == null)
            {
                go = _chunks[chunk] = new GameObject("DistrictChunk");
                go.transform.SetParent(_root.transform, false);
                var mesh = _meshes[chunk] = new Mesh { name = "DistrictChunk" };
                mesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            _builder.ApplyTo(_meshes[chunk]);
            if (!go.activeSelf) go.SetActive(true);
        }

        internal static float LabelSurface(int x, int z) =>
            WorldTerrain.IsLand(x, z) ? WorldTerrain.SurfaceY(x, z) : WorldTerrain.IsFreshWater(x, z) ?
                FreshWaterProfile.At(x, z).Sample(0.5f, 0.5f) : BridgeProfile.WaterSurface;

        public void Dispose()
        {
            _city.DistrictTileChanged -= MarkTile;
            _city.TerrainChanged -= MarkTerrainTile;
            foreach (var mesh in _meshes)
                if (mesh != null) UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(_material);
            UnityEngine.Object.Destroy(_root);
        }
    }
}
