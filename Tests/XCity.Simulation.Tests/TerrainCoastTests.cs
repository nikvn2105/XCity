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
        public void SaveRebuildsSandAfterHeightDeltas()
        {
            var spec = new MapSpec(MapStyle.CoastalBay, 17, wideBeaches: true);
            var terrain = ContinuousHeightmap.CreateBaseTerrain(spec);
            terrain.RebuildSand();
            int count = terrain.VertexResolution * terrain.VertexResolution;
            int beach = 0;
            while (beach < count && terrain.VertexSandCoverage(beach) <= 128) beach++;
            Assert.True(beach < count);
            var snapshot = new CitySnapshotV2
            {
                FormatVersion = 4,
                Map = new SavedMap(spec),
                GeneratedTerrain = true,
                TerrainRevision = ContinuousHeightmap.ContinuousTerrainRevision,
                HeightResolution = terrain.VertexResolution,
                HeightSpacing = terrain.VertexSpacing,
                HeightDeltas = new[] { new HeightDeltaRecord { Index = beach, Height = -2 } }
            };
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var loaded));
            Assert.Equal(-2f, loaded.Terrain.Height(beach));
            Assert.Equal(0, loaded.Terrain.VertexSandCoverage(beach));

            // Restore applies the saved height delta before installing the starter highway.
            terrain.SetHeight(beach, -2);
            terrain.RebuildSand();
            var roads = new RoadNetworkV2(terrain.WorldSize);
            Assert.True(StarterHighwayV2.TryInstall(spec, terrain, roads));
            for (int i = 0; i < count; i++)
                Assert.Equal(terrain.Height(i), loaded.Terrain.Height(i));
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
            var map = ContinuousHeightmap.FromMapSpec(spec);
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

            Console.WriteLine($"{style} {seed} {land} {sand} {painted} {100.0 * sand / land:F3}% " +
                              $"{100.0 * painted / land:F3}%");
            Assert.True(100 * painted <= 15 * land, $"{painted} of {land} land vertices contain sand");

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
