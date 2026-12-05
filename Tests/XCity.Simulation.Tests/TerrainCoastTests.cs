using System;
using System.Collections.Generic;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    public class TerrainCoastTests
    {
        public static IEnumerable<object[]> Maps()
        {
            foreach (MapStyle style in Enum.GetValues(typeof(MapStyle)))
                foreach (int seed in new[] { 0, 17, 42 })
                    yield return new object[] { style, seed };
        }

        [Fact]
        public void LegacySaveRebuildsSandAfterHeightDeltas()
        {
            var spec = new MapSpec(MapStyle.CoastalBay, 17, wideBeaches: true);
            var legacyTerrain = ContinuousHeightmap.CreateBaseTerrain(spec);
            legacyTerrain.RebuildSand();
            int count = legacyTerrain.VertexResolution * legacyTerrain.VertexResolution;
            int beach = 0;
            while (beach < count && legacyTerrain.VertexSandCoverage(beach) <= 128) beach++;
            Assert.True(beach < count);
            var snapshot = new CitySnapshotV2
            {
                Map = new SavedMap(spec),
                GeneratedTerrain = true,
                HeightResolution = legacyTerrain.VertexResolution,
                HeightSpacing = legacyTerrain.VertexSpacing,
                HeightDeltas = new[] { new HeightDeltaRecord { Index = beach, Height = -2 } }
            };
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var loaded));
            Assert.Equal(-2f, loaded.Terrain.Height(beach));
            Assert.Equal(0, loaded.Terrain.VertexSandCoverage(beach));

            // Restore applies the saved height delta before installing the starter highway.
            legacyTerrain.SetHeight(beach, -2);
            legacyTerrain.RebuildSand();
            var roads = new RoadNetworkV2(legacyTerrain.WorldSize);
            Assert.True(StarterHighwayV2.TryInstall(spec, legacyTerrain, roads));
            for (int i = 0; i < count; i++)
                Assert.Equal(legacyTerrain.Height(i), loaded.Terrain.Height(i));
        }

        [Fact]
        public void NewCityPersistsQuaysAsOrdinaryHeightDeltas()
        {
            var city = RestoredCityV2.Create(new MapSpec(MapStyle.Classic, 0, wideBeaches: true));
            var snapshot = CitySnapshotV2.Capture(city);
            Assert.True(snapshot.Map.WideBeaches);
            Assert.NotEmpty(snapshot.HeightDeltas);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var loaded));
            // Capture uses the default three decimal places in CitySnapshotV2.Quantize.
            const float heightQuantizationStep = 0.001f;
            int count = city.Terrain.VertexResolution * city.Terrain.VertexResolution;
            for (int i = 0; i < count; i++)
            {
                Assert.Equal(city.Terrain.Height(i), loaded.Terrain.Height(i), tolerance: heightQuantizationStep);
                Assert.Equal(city.Terrain.VertexWaterKind(i), loaded.Terrain.VertexWaterKind(i));
                Assert.Equal(city.Terrain.VertexSandCoverage(i), loaded.Terrain.VertexSandCoverage(i));
            }
        }

        [Theory]
        [MemberData(nameof(Maps))]
        public void CoastMatrix(MapStyle style, int seed)
        {
            var spec = new MapSpec(style, seed, wideBeaches: true);
            var map = ContinuousHeightmap.FromMapSpec(spec, revision: 0);
            int land = 0, sand = 0, painted = 0;
            int n = map.VertexResolution;
            float spacing = map.VertexSpacing;
            for (int x = 0; x < n; x++)
                for (int z = 0; z < n; z++)
                {
                    int i = x * n + z;
                    if (map.Height(i) >= 0) land++;
                    int coverage = map.VertexSandCoverage(i);
                    if (coverage == 0) continue;
                    Assert.True(map.Height(i) >= 0);
                    painted++;
                    if (coverage > 128) sand++;
                    Assert.InRange(map.SampleSlope(x * spacing, z * spacing), 0, .25f);
                    Assert.True(HasShallowSeaNearby(x, z), $"Sand outside the beach at ({x}, {z})");
                }

            var roads = new RoadNetworkV2(map.WorldSize);
            var buildings = new BuildingManagerV2(roads, map, 50000);
            Assert.True(BuildingRules.IsMarinePort(BuildingModel.CargoPort));
            var frontages = new List<Vec2>();
            for (int side = 0; side < 4; side++)
            {
                int dx = side == 0 ? 1 : side == 1 ? -1 : 0;
                int dz = side == 2 ? 1 : side == 3 ? -1 : 0;
                for (int depth = 2; depth < n - 2; depth++)
                {
                    int run = 0;
                    for (int across = 2; across < n - 2; across++)
                    {
                        int x = dx == 0 ? across : depth;
                        int z = dz == 0 ? across : depth;
                        int beach = x * n + z;
                        int sea = (x + dx) * n + z + dz;
                        if (map.Height(beach) < 0 || map.VertexSandCoverage(beach) != 0 ||
                            map.VertexWaterKind(sea) != WaterKind.Sea || -map.Height(sea) < MapGenerator.MinimumPortDepth)
                        {
                            run = 0;
                            continue;
                        }
                        run++;
                        if ((run - 1) * spacing < 60) continue;

                        // The entire 60 m frontage has dry, unsanded land and deep sea one sample away.
                        // Quote at three points wide enough for independent cargo port footprints.
                        var along = new Vec2(Math.Abs(dz), Math.Abs(dx));
                        var outward = new Vec2(dx, dz);
                        var center = new Vec2(x * spacing, z * spacing) - along * 30;
                        var berth = center - outward * 6;
                        float yaw = dx == 0 ? 0 : MathF.PI / 2;
                        if (frontages.Exists(p => (p - center).Length < 80) ||
                            !buildings.TryQuoteManualPlacement(BuildingModel.CargoPort, berth - along * 20, yaw, 0, out _) ||
                            !buildings.TryQuoteManualPlacement(BuildingModel.CargoPort, berth, yaw, 0, out _) ||
                            !buildings.TryQuoteManualPlacement(BuildingModel.CargoPort, berth + along * 20, yaw, 0, out _))
                            continue;
                        frontages.Add(center);
                    }
                }
            }

            Console.WriteLine($"{style} {seed} {land} {sand} {painted} {100.0 * sand / land:F3}% " +
                              $"{100.0 * painted / land:F3}% {frontages.Count} port frontages");
            Assert.True(100 * painted <= 15 * land, $"{painted} of {land} land vertices contain sand");
            Assert.True(frontages.Count >= 2, $"Found {frontages.Count} port frontages");

            bool HasShallowSeaNearby(int x, int z)
            {
                int radius = (int)(24 / spacing);
                for (int dx = -radius; dx <= radius; dx++)
                    for (int dz = -radius; dz <= radius; dz++)
                    {
                        int sx = x + dx, sz = z + dz;
                        if ((uint)sx >= n || (uint)sz >= n || (dx * dx + dz * dz) * spacing * spacing > 24 * 24) continue;
                        int i = sx * n + sz;
                        if (map.VertexWaterKind(i) == WaterKind.Sea && map.Height(i) >= -.75f && map.Height(i) < 0)
                            return true;
                    }
                return false;
            }
        }
    }
}
