using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;
using XCity.V2;

namespace XCity.Tests
{
    public sealed class RealTerrainCatalogTests
    {
        private static readonly JsonSerializerOptions Fields = new JsonSerializerOptions { IncludeFields = true };
        private static readonly string Assets = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "../../../../../Assets/Resources/Terrain"));
        private static readonly RealTerrainCatalog Catalog = new RealTerrainCatalog(
            JsonSerializer.Deserialize<RealTerrainManifest>(File.ReadAllText(Path.Combine(Assets, "catalog.json")), Fields),
            id => File.ReadAllBytes(Path.Combine(Assets, id + ".bytes")));
        private readonly ITestOutputHelper _output;

        public RealTerrainCatalogTests(ITestOutputHelper output) => _output = output;

        [Theory]
        [InlineData(MapStyle.RiverDelta)]
        [InlineData(MapStyle.CoastalBay)]
        [InlineData(MapStyle.HighlandValley)]
        [InlineData(MapStyle.Continent)]
        [InlineData(MapStyle.Islands)]
        public void OneHundredSeedsHaveA160MeterBuildableStarterNearWater(MapStyle style)
        {
            for (int seed = 0; seed < 100; seed++)
            {
                var placement = Catalog.Select(new MapSpec(style, seed, generatorVersion: RealTerrainCatalog.Revision));
                int centerX = (int)placement.Start.X / 4, centerZ = (int)placement.Start.Z / 4;
                Assert.InRange(centerX, 100, MapGenerator.Size - 100);
                Assert.InRange(centerZ, 100, MapGenerator.Size - 100);
                for (int x = centerX - 20; x <= centerX + 20; x++)
                    for (int z = centerZ - 20; z <= centerZ + 20; z++)
                    {
                        float height = placement.Sample(x, z, out var water);
                        Assert.True(height > 0 && water == WaterKind.Land, $"Wet starter: {style}/{seed}");
                        var grade = new Vec2(placement.Sample(x + 1, z, out _) - placement.Sample(x - 1, z, out _),
                            placement.Sample(x, z + 1, out _) - placement.Sample(x, z - 1, out _)).Length / 8f;
                        Assert.True(grade <= ZoneStripSystem.MaxSlope, $"Steep starter: {style}/{seed}");
                    }

                bool shore = false;
                for (int dx = -75; dx <= 75 && !shore; dx++)
                    for (int dz = -75; dz <= 75 && !shore; dz++)
                        if (dx * dx + dz * dz <= 75 * 75)
                            shore = placement.Sample(centerX + dx, centerZ + dz, out _) < 0;
                Assert.True(shore, $"No nearby water: {style}/{seed}");
            }
        }

        [Fact]
        public void RealTerrainIsDeterministicAndRoundTripsItsGeneratorVersion()
        {
            var previous = RealTerrainCatalog.Installed;
            RealTerrainCatalog.Installed = Catalog;
            try
            {
                var spec = new MapSpec(MapStyle.RiverDelta, 91324, generatorVersion: RealTerrainCatalog.Revision);
                _ = ContinuousHeightmap.FromMapSpec(spec);
                var stopwatch = Stopwatch.StartNew();
                var map = ContinuousHeightmap.FromMapSpec(spec);
                stopwatch.Stop();
                _output.WriteLine($"One warm {map.WorldSize} m map: {stopwatch.Elapsed.TotalMilliseconds:F0} ms");

                var same = ContinuousHeightmap.FromMapSpec(spec);
                var different = ContinuousHeightmap.FromMapSpec(new MapSpec(MapStyle.RiverDelta, 91325, generatorVersion: RealTerrainCatalog.Revision));
                Assert.Equal(map.StartPosition, same.StartPosition);
                Assert.NotEqual(map.StartPosition, different.StartPosition);
                Assert.Equal(RealTerrainCatalog.Revision, map.TerrainRevision);
                bool heightChanged = false;
                for (int i = 0; i < map.VertexResolution * map.VertexResolution; i++)
                {
                    if (map.Height(i) != same.Height(i) || map.VertexWaterKind(i) != same.VertexWaterKind(i))
                        Assert.Fail($"Same seed differs at vertex {i}");
                    heightChanged |= map.Height(i) != different.Height(i);
                }
                Assert.True(heightChanged);
                for (int x = -80; x <= 80; x += 4)
                    for (int z = -80; z <= 80; z += 4)
                        Assert.InRange(map.SampleSlope(map.StartPosition.X + x, map.StartPosition.Z + z), 0f, ZoneStripSystem.MaxSlope);

                var city = RestoredCityV2.Create(spec, sandbox: true);
                var snapshot = CitySnapshotV2.Capture(city);
                var read = JsonSerializer.Deserialize<CitySnapshotV2>(JsonSerializer.Serialize(snapshot, Fields), Fields);
                Assert.Equal(RealTerrainCatalog.Revision, read.Map.GeneratorVersion);
                Assert.Equal(RealTerrainCatalog.Revision, read.TerrainRevision);
                Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(read, out var restored));
                Assert.Equal(city.Terrain.StartPosition, restored.Terrain.StartPosition);
                var deltas = new Dictionary<int, float>();
                foreach (var delta in read.HeightDeltas)
                {
                    deltas.Add(delta.Index, delta.Height);
                    Assert.Equal(delta.Height, restored.Terrain.Height(delta.Index));
                }
                for (int i = 0; i < city.Terrain.VertexResolution * city.Terrain.VertexResolution; i += 97)
                    if (!deltas.ContainsKey(i)) Assert.Equal(map.Height(i), restored.Terrain.Height(i));
                string portable = CitySavePortabilityV2.ExportToJson(city, "Terrain", value => JsonSerializer.Serialize(value, Fields));
                Assert.Equal(SavePortabilityStatus.Success, CitySavePortabilityV2.ValidateAndImport(portable,
                    (json, type) => JsonSerializer.Deserialize(json, type, Fields), out var imported, out _));
                Assert.Equal(spec, imported.Map);
                read.Map.GeneratorVersion = 0;
                Assert.Equal(SnapshotLoadResult.Incompatible, CitySnapshotV2.Restore(read, out _));
            }
            finally
            {
                RealTerrainCatalog.Installed = previous;
            }
        }

        [Theory]
        [InlineData(MapStyle.Classic, -1048576000, -1048576000, -1051948969, -1062731776, -1062218364, -1048576000)]
        [InlineData(MapStyle.RiverDelta, -1054997989, -1058081666, 1047066864, 1074139830, 1082341582, 1090583892)]
        [InlineData(MapStyle.HighlandValley, 1102488349, 1111999442, 1112606604, 1074181282, 1104883561, 1106924744)]
        public void LegacyGeneratedSaveWithoutVersionRetainsHeightSamples(MapStyle style,
            int h0, int h1, int h2, int h3, int h4, int h5)
        {
            // Recorded before the new generator was introduced. The save map JSON
            // deliberately omits GeneratorVersion, as previous real saves do.
            var map = JsonSerializer.Deserialize<SavedMap>($"{{\"Style\":{(int)style},\"Seed\":295}}", Fields);
            var legacy = new CitySnapshotV2
            {
                FormatVersion = CitySnapshotV2.CurrentFormat,
                BuildingScaleVersion = 1,
                Map = map,
                GeneratedTerrain = true,
                TerrainRevision = 1,
                HeightResolution = MapGenerator.Size + 1,
                HeightSpacing = 4f
            };
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(legacy, out var city));
            var coordinates = new[] { (0, 0), (160, 200), (1024, 900), (2576, 3024), (4124, 4184), (5120, 5120) };
            var heights = new[] { h0, h1, h2, h3, h4, h5 };
            var baseline = ContinuousHeightmap.FromMapSpec(map.Value);
            for (int i = 0; i < heights.Length; i++)
            {
                var (x, z) = coordinates[i];
                Assert.Equal(heights[i], BitConverter.SingleToInt32Bits(baseline.SampleHeight(x, z)));
                Assert.Equal(heights[i], BitConverter.SingleToInt32Bits(city.Terrain.SampleHeight(x, z)));
            }
        }
    }
}
