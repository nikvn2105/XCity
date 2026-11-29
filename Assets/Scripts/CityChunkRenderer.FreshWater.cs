using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed partial class CityChunkRenderer
    {
        private readonly Mesh[,] _freshWaterMeshes = new Mesh[ChunkCount, ChunkCount];
        private readonly GameObject[,] _freshWaterLayers = new GameObject[ChunkCount, ChunkCount];
        private readonly MeshBuilder _freshWater = new MeshBuilder();
        private readonly MaterialPropertyBlock _freshWaterProperties = new MaterialPropertyBlock();
        private readonly Material _waterMaterial;

        private void BuildFreshWaterLayer(int cx, int cz)
        {
            if (WorldTerrain.Current.Style == MapStyle.Classic) return;
            _freshWater.Clear();
            int startX = cx * ChunkSize, startZ = cz * ChunkSize;
            for (int x = startX; x < Math.Min(startX + ChunkSize, CitySimulation.GridSize); x++)
            for (int z = startZ; z < Math.Min(startZ + ChunkSize, CitySimulation.GridSize); z++)
            {
                if (!WorldTerrain.IsFreshWater(x, z)) continue;
                _freshWater.SetFrame(new Vector3((x - startX + 0.5f) * _cellSize, 0f,
                    (z - startZ + 0.5f) * _cellSize), 0);
                FreshWaterMesh.AddSurface(_freshWater, x, z, _cellSize);
            }
            if (_freshWater.VertexCount == 0) return;

            var origin = new Vector3(startX * _cellSize, 0f, startZ * _cellSize);
            ApplyLayer(_freshWater, ref _freshWaterMeshes[cx, cz], ref _freshWaterLayers[cx, cz],
                $"FreshWater_{cx}_{cz}", origin, ShadowCastingMode.Off, _waterMaterial);
            var renderer = _freshWaterLayers[cx, cz].GetComponent<MeshRenderer>();
            renderer.receiveShadows = true;
            renderer.SetPropertyBlock(_freshWaterProperties);
        }

        // Put each bank in a neighboring land tile's existing ground batch, including
        // when the water tile lies in a chunk that would otherwise have no ground mesh.
        private void AddFreshWaterBanks(MeshBuilder ground, int x, int z, Vector3 landCenter)
        {
            if (WorldTerrain.Current.Style == MapStyle.Classic) return;
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                int wx = x + dx, wz = z + dz;
                if (!WorldTerrain.IsFreshWater(wx, wz) || !TryGetBankOwner(wx, wz, out int lx, out int lz) ||
                    lx != x || lz != z) continue;
                ground.SetFrame(new Vector3(landCenter.x + dx * _cellSize, 0f, landCenter.z + dz * _cellSize), 0);
                AddFreshWaterBank(ground, wx, wz);
            }
            ground.SetFrame(landCenter, 0);
        }

        private static bool TryGetBankOwner(int x, int z, out int ownerX, out int ownerZ)
        {
            for (ownerX = x - 1; ownerX <= x + 1; ownerX++)
            for (ownerZ = z - 1; ownerZ <= z + 1; ownerZ++)
                if (WorldTerrain.IsLand(ownerX, ownerZ)) return true;
            ownerZ = 0;
            return false;
        }

        private void AddFreshWaterBank(MeshBuilder ground, int x, int z)
        {
            FreshWaterOutline outline = FreshWaterOutline.At(x, z);
            if (outline.PatchCount == 1) return;

            Color32 lip = Color32.Lerp(BankEarth, GrassDark, 0.65f);
            var wetEarth = new Color32(76, 93, 65, 255);
            Span<BankVertex> vertices = stackalloc BankVertex[8 * 3 * 3];
            int count = BuildBank(x, z, outline, vertices);
            vertices = vertices.Slice(0, count);
            for (int i = 0; i < count; i++)
            {
                var point = vertices[i].Point;
                for (int j = 0; j < count; j++)
                    if (point.U == vertices[j].Point.U && point.V == vertices[j].Point.V)
                        vertices[i].Normal += vertices[j].Face;
            }

            // Bank shoulders can straddle water tiles (and chunk boundaries).
            // Include those faces when computing normals at shared vertices.
            Span<BankVertex> neighbor = stackalloc BankVertex[8 * 3 * 3];
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (dx == 0 && dz == 0 || !WorldTerrain.IsFreshWater(x + dx, z + dz)) continue;
                var other = FreshWaterOutline.At(x + dx, z + dz);
                if (other.PatchCount == 1) continue;
                int otherCount = BuildBank(x + dx, z + dz, other, neighbor);
                for (int i = 0; i < count; i++)
                {
                    float u = vertices[i].Point.U - dx, v = vertices[i].Point.V - dz;
                    if (u < 0f || u > 1f || v < 0f || v > 1f) continue;
                    for (int j = 0; j < otherCount; j++)
                        if (u == neighbor[j].Point.U && v == neighbor[j].Point.V &&
                            vertices[i].Position.y == neighbor[j].Position.y)
                            vertices[i].Normal += neighbor[j].Face;
                }
            }

            for (int i = 0; i < count; i += 3)
            {
                var a = vertices[i];
                var b = vertices[i + 1];
                var c = vertices[i + 2];
                ground.AddTriangleColors(a.Position, b.Position, c.Position, Color(a), Color(b), Color(c),
                    Vector3.up, normals: (a.Normal.normalized, b.Normal.normalized, c.Normal.normalized));
            }

            Color32 Color(BankVertex vertex) => vertex.Point.Waterline ? wetEarth : lip;
        }

        private struct BankVertex
        {
            internal FreshWaterOutline.Point Point;
            internal Vector3 Position, Face, Normal;
        }

        private int BuildBank(int x, int z, FreshWaterOutline outline, Span<BankVertex> vertices)
        {
            FreshWaterPatch water = FreshWaterProfile.At(x, z);
            TerrainPatch land = FreshWaterProfile.LandLipAt(x, z);
            Span<FreshWaterOutline.Point> wet = stackalloc FreshWaterOutline.Point[FreshWaterOutline.MaxPolygonPoints];
            Span<FreshWaterOutline.Point> bank = stackalloc FreshWaterOutline.Point[FreshWaterOutline.MaxPolygonPoints];
            int count = 0;
            for (int i = 0; i < outline.PatchCount; i++)
            {
                outline.Patch(i, wet, bank, out _, out int bankCount);
                for (int j = 2; j < bankCount; j++)
                {
                    BankVertex a = Vertex(bank[0]), b = Vertex(bank[j - 1]), c = Vertex(bank[j]);
                    a.Face = b.Face = c.Face = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
                    vertices[count++] = a;
                    vertices[count++] = b;
                    vertices[count++] = c;
                }
            }
            return count;

            BankVertex Vertex(FreshWaterOutline.Point p) => new BankVertex
            {
                Point = p,
                Position = new Vector3((p.U - 0.5f) * _cellSize, FreshWaterProfile.BankY(water, land, p),
                    (p.V - 0.5f) * _cellSize)
            };
        }
    }

    internal static class FreshWaterMesh
    {
        internal static void AddSurface(MeshBuilder mesh, int x, int z, float cellSize, Color32? pollution = null)
        {
            FreshWaterPatch water = FreshWaterProfile.At(x, z);
            FreshWaterOutline outline = FreshWaterOutline.SurfaceAt(x, z, water);
            Span<FreshWaterOutline.Point> wet = stackalloc FreshWaterOutline.Point[FreshWaterOutline.MaxPolygonPoints];
            Span<FreshWaterOutline.Point> bank = stackalloc FreshWaterOutline.Point[FreshWaterOutline.MaxPolygonPoints];
            float offset = pollution.HasValue ? 0.012f : 0f;
            var flow = FreshWaterVertexData.FlowAt(x, z);
            for (int i = 0; i < outline.PatchCount; i++)
            {
                outline.Patch(i, wet, bank, out int count, out _);
                if (count < 3) continue;
                Vector3 a = Position(wet[0]);
                for (int j = 2; j < count; j++)
                    mesh.AddTriangleColors(a, Position(wet[j - 1]), Position(wet[j]),
                        Color(wet[0]), Color(wet[j - 1]), Color(wet[j]), Vector3.up);
            }

            Vector3 Position(FreshWaterOutline.Point p) =>
                new Vector3((p.U - 0.5f) * cellSize, water.Sample(p.U, p.V) + offset, (p.V - 0.5f) * cellSize);

            Color32 Color(FreshWaterOutline.Point p)
            {
                if (pollution.HasValue) return pollution.Value;
                var data = FreshWaterVertexData.Pack(water, p, cellSize, flow);
                return new Color32(data.Edge, data.Rapid, data.X, data.Z);
            }
        }
    }
}
