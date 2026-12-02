using System;
using UnityEngine;

namespace XCity
{
    internal sealed partial class CityChunkRenderer
    {
        private const float GroundLift = 0.007f;
        private const int CoarseGroundDivisions = 2;
        private const float WetlandRange = 8f;
        private readonly Texture2D _terrainField;
        private byte[] _wetland;

        private static int GroundDivisions(TerrainPatch patch, bool detailed) =>
            !patch.IsSlope ? 1 : detailed ? TerrainPatch.GroundSubdivisions : CoarseGroundDivisions;

        private void AddNaturalGround(MeshBuilder mesh, TerrainPatch patch, int x, int z, CityCell cell, bool detailed)
        {
            var color = _infoView ? GetInfoGroundColor(cell, x, z) : GrassLight;
            var material = _infoView ? BuildingSurface.Plain : BuildingSurface.Terrain;
            bool wet = mesh.WetSurface;
            mesh.WetSurface = false;

            int divisions = GroundDivisions(patch, detailed);
            int stride = divisions + 1;
            float center = patch.Sample(0.5f, 0.5f);
            Span<Vector3> vertices = stackalloc Vector3[stride * stride];
            Span<Vector3> normals = stackalloc Vector3[stride * stride];
            for (int i = 0; i <= divisions; i++)
            for (int j = 0; j <= divisions; j++)
            {
                float u = (float)i / divisions, v = (float)j / divisions;
                int index = i * stride + j;
                vertices[index] = new Vector3((u - 0.5f) * _cellSize, patch.Sample(u, v) - center + GroundLift,
                    (v - 0.5f) * _cellSize);
                normals[index] = NaturalGroundNormal(x, z, u, v);
            }

            for (int i = 0; i < divisions; i++)
            for (int j = 0; j < divisions; j++)
            {
                int a = i * stride + j, b = a + 1, d = a + stride, c = d + 1;
                mesh.AddQuadColors(vertices[a], vertices[b], vertices[c], vertices[d], color, color, color, color,
                    Vector3.up, material, normals: (normals[a], normals[b], normals[c], normals[d]));
            }
            mesh.WetSurface = wet;
        }

        private Vector3 NaturalGroundNormal(int x, int z, float u, float v)
        {
            var gradient = WorldTerrain.GroundGradient(x, z, u, v);
            return new Vector3(-gradient.X, _cellSize, -gradient.Z).normalized;
        }

        private Texture2D CreateTerrainField()
        {
            const int size = CitySimulation.GridSize;
            var distanceToWater = DistanceField(WetlandRange, kind => kind != WaterKind.Land);
            var distanceToSea = DistanceField(WetlandRange, kind => kind == WaterKind.Sea);
            var pixels = new Color32[size * size];
            _wetland = new byte[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
            {
                _wetland[i] = Encode(distanceToWater[i]);
                byte sand = WorldTerrain.SandCoverage(i % size, i / size);
                pixels[i] = new Color32(_wetland[i], Encode(distanceToSea[i]), sand, 255);
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false, linear: true)
            {
                name = "Terrain water distance",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            int seed = WorldTerrain.Current.Seed;
            Shader.SetGlobalTexture("_XCityTerrainField", texture);
            Shader.SetGlobalVector("_XCityTerrainParams",
                new Vector4(1f / (size * _cellSize), seed & 255, (seed >> 8) & 255, WorldTerrain.Current.WideBeaches ? 1f : 0f));
            return texture;

            static byte Encode(float distance) =>
                (byte)Mathf.RoundToInt(Mathf.Clamp01(1f - distance / WetlandRange) * 255f);
        }

        private float MoistureAt(float x, float z)
        {
            const int size = CitySimulation.GridSize;
            x = Mathf.Clamp(x - 0.5f, 0f, size - 1);
            z = Mathf.Clamp(z - 0.5f, 0f, size - 1);
            int x0 = (int)x, z0 = (int)z;
            int x1 = Mathf.Min(x0 + 1, size - 1), z1 = Mathf.Min(z0 + 1, size - 1);
            return Mathf.Lerp(
                Mathf.Lerp(_wetland[z0 * size + x0], _wetland[z0 * size + x1], x - x0),
                Mathf.Lerp(_wetland[z1 * size + x0], _wetland[z1 * size + x1], x - x0), z - z0) / 255f;
        }

        private void AddNaturalScenery(int x, int z, TerrainPatch surface, bool full)
        {
            if (WorldTerrain.SandCoverage(x, z) >= 192 || _city.TryGetBridgeProfile(x, z, out _) ||
                _city.ThroughStationTrack(x, z) != RoadConnections.None)
                return;

            // Keep frontages clear, including roads and buildings reached diagonally by a crown.
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (dx == 0 && dz == 0 || !CitySimulation.IsInBounds(x + dx, z + dz)) continue;
                if (_city.GetCell(x + dx, z + dz).Type != CellType.Empty) return;
            }

            int salt = WorldTerrain.Current.Seed & 1023;
            float center = surface.Sample(0.5f, 0.5f);

            var tree = WorldTerrain.ScenerySite(x, z, 0);
            float thicket = 0.62f * WorldTerrain.Noise(x + tree.X + salt, z + tree.Z, 19)
                + 0.38f * WorldTerrain.Noise(x + tree.X, z + tree.Z + salt, 6);
            float damp = MoistureAt(x + tree.X, z + tree.Z);
            float slope = Grade(tree.X, tree.Z);
            float canopy = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.73f, thicket));
            float density = canopy * (0.38f + damp * 0.18f)
                * (1f - Mathf.InverseLerp(0.15f, 0.55f, slope)) * (1f - Mathf.InverseLerp(0.78f, 0.92f, damp));
            if (tree.Chance < density)
            {
                uint seed = BuildingMeshFactory.Hash(x, z, unchecked(921 + WorldTerrain.Current.Seed));
                float size = Mathf.Lerp(0.72f, 1.14f, (seed & 255u) / 255f);
                Vector3 position = Position(tree.X, tree.Z);
                if (full) TreeMeshFactory.AddWildTree(_props, position, size, seed, thicket);
                else TreeMeshFactory.AddWildTreeOverview(_props, position, size, seed, thicket);
            }

            if (!full) return;
            var ground = WorldTerrain.ScenerySite(x, z, 1);
            float wet = MoistureAt(x + ground.X, z + ground.Z);
            float grade = Grade(ground.X, ground.Z);
            float meadow = WorldTerrain.Noise(x + ground.X + salt, z + ground.Z, 7);
            Vector3 foot = Position(ground.X, ground.Z);
            if (ground.Chance < 0.04f + Mathf.InverseLerp(0.15f, 0.55f, grade) * 0.23f ||
                wet > 0.64f && ground.Chance < 0.19f)
            {
                float radius = (0.09f + meadow * 0.26f) * (0.65f + grade);
                _props.AddCylinder(foot - Vector3.up * 0.025f, radius, radius * 0.58f, radius * 0.76f, 5,
                    new Color32(110, 111, 101, 255), true, new Color32(148, 146, 133, 255));
            }
            else if (ground.Chance < Mathf.InverseLerp(0.33f, 0.76f, meadow) * 0.68f &&
                grade < 0.34f && wet < 0.86f)
            {
                bool flowers = meadow > 0.60f && thicket < 0.56f && grade < 0.18f;
                bool shrub = !flowers && thicket > 0.57f && ground.Chance < 0.16f;
                if (shrub)
                {
                    uint seed = BuildingMeshFactory.Hash(x, z, unchecked(347 + WorldTerrain.Current.Seed));
                    TreeMeshFactory.AddWildTreeOverview(_props, foot - Vector3.up * 0.20f, 0.33f + meadow * 0.17f, seed, thicket);
                }
                else
                {
                    for (int i = 0; i < 3; i++)
                    {
                        var tuft = WorldTerrain.ScenerySite(x, z, 2 + i);
                        float u = Mathf.Lerp(ground.X, tuft.X, 0.37f), v = Mathf.Lerp(ground.Z, tuft.Z, 0.37f);
                        AddTuft(Position(u, v), tuft.Chance, flowers);
                    }
                }
            }

            Vector3 Position(float u, float v) => new Vector3((u - 0.5f) * _cellSize,
                surface.Sample(u, v) - center + GroundLift, (v - 0.5f) * _cellSize);

            float Grade(float u, float v)
            {
                var gradient = surface.SlopeAt(u, v);
                return Mathf.Sqrt(gradient.X * gradient.X + gradient.Z * gradient.Z) / _cellSize;
            }
        }

        private void AddTuft(Vector3 foot, float variation, bool flowers)
        {
            float angle = variation * Mathf.PI * 2f;
            float height = 0.17f + variation * 0.24f;
            var side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Color32 tipColor = MeshBuilder.WithSway(new Color32(142, 165, 91, 255), 0.46f);
            Color32 baseColor = new Color32(81, 111, 56, 255);
            for (int i = -1; i <= 1; i++)
            {
                Vector3 a = foot + side * (i * 0.075f - 0.028f);
                Vector3 b = a + side * 0.056f;
                Vector3 tip = foot + side * (i * 0.13f) + Vector3.up * (height * (i == 0 ? 1.14f : 0.84f));
                Vector3 normal = new Vector3(-side.z, 0.35f, side.x);
                _props.AddTriangleColors(a, b, tip, baseColor, baseColor, tipColor, normal);
                _props.AddTriangleColors(a, b, tip, baseColor, baseColor, tipColor, -normal);
            }
            if (!flowers) return;
            Color32 petal = variation > 0.55f ? new Color32(225, 192, 77, 255) :
                variation > 0.27f ? new Color32(213, 192, 237, 255) : new Color32(243, 231, 202, 255);
            _props.AddCylinder(foot + Vector3.up * height, 0.045f, 0.088f, 0.026f, 5,
                MeshBuilder.WithSway(petal, 0.46f), true, MeshBuilder.WithSway(petal, 0.46f));
        }
    }
}
