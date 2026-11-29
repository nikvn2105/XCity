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

            FreshWaterPatch water = FreshWaterProfile.At(x, z);
            TerrainPatch land = FreshWaterProfile.LandLipAt(x, z);
            Color32 lip = Color32.Lerp(BankEarth, GrassDark, 0.65f);
            var wetEarth = new Color32(76, 93, 65, 255);
            Span<FreshWaterOutline.Point> wet = stackalloc FreshWaterOutline.Point[4];
            Span<FreshWaterOutline.Point> bank = stackalloc FreshWaterOutline.Point[4];
            for (int i = 0; i < outline.PatchCount; i++)
            {
                outline.Patch(i, wet, bank, out _, out int count);
                if (count < 3) continue;
                Vector3 a = Position(bank[0]);
                for (int j = 2; j < count; j++)
                    ground.AddTriangleColors(a, Position(bank[j - 1]), Position(bank[j]),
                        Color(bank[0]), Color(bank[j - 1]), Color(bank[j]), Vector3.up);
            }

            Vector3 Position(FreshWaterOutline.Point p)
            {
                float y = FreshWaterProfile.BankY(water, land, p);
                return new Vector3((p.U - 0.5f) * _cellSize, y, (p.V - 0.5f) * _cellSize);
            }

            Color32 Color(FreshWaterOutline.Point p) => p.Waterline ? wetEarth : lip;
        }
    }

    internal static class FreshWaterMesh
    {
        internal static void AddSurface(MeshBuilder mesh, int x, int z, float cellSize, Color32? pollution = null)
        {
            FreshWaterPatch water = FreshWaterProfile.At(x, z);
            FreshWaterOutline outline = FreshWaterOutline.At(x, z, water.IsSlope);
            Span<FreshWaterOutline.Point> wet = stackalloc FreshWaterOutline.Point[4];
            Span<FreshWaterOutline.Point> bank = stackalloc FreshWaterOutline.Point[4];
            float offset = pollution.HasValue ? 0.012f : 0f;
            // Flow direction two cells downstream (smooths bends), packed into blue/alpha; lakes stay still at 128.
            byte flowX = 128, flowZ = 128;
            int next = WorldTerrain.Downstream(x, z);
            if (next >= 0)
            {
                int after = WorldTerrain.Downstream(next / CitySimulation.GridSize, next % CitySimulation.GridSize);
                int target = after >= 0 ? after : next;
                var dir = new Vector2(target / CitySimulation.GridSize - x, target % CitySimulation.GridSize - z).normalized;
                flowX = (byte)Mathf.RoundToInt(128f + dir.x * 127f);
                flowZ = (byte)Mathf.RoundToInt(128f + dir.y * 127f);
            }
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
                float grade = water.IsSlope ? water.Grade(p.U, p.V) : 0f;
                byte rapid = (byte)Mathf.RoundToInt(Mathf.Clamp01((grade / cellSize - 0.04f) * 3.4f) * 255f);
                return new Color32(p.Waterline ? (byte)255 : (byte)0, rapid, flowX, flowZ);
            }
        }
    }
}
