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

        [Theory]
        [InlineData(4, "Tropical")]
        [InlineData(27, "Temperate")]
        [InlineData(8, "Dry")]
        [InlineData(25, "Cold")]
        public void ClimateEvidenceSeedsSelectAllFourCatalogClimates(int seed, string expected)
        {
            var spec = new MapSpec(MapStyle.CoastalBay, seed, generatorVersion: RealTerrainCatalog.Revision);
            Assert.Equal(expected, Catalog.Select(spec).Climate.ToString());
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(1, false)]
        [InlineData(2, false)]
        [InlineData(3, false)]
        [InlineData(0, true)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        [InlineData(3, true)]
        public void CoverFollowsTheTerrainCropAndBlendsAdjacentClasses(int rotation, bool mirror)
        {
            const int side = RealTerrainCatalog.Samples;
            const int size = RealTerrainCatalog.TileSize;
            const int row = 116, col = 92;
            const float spacing = size / (float)side;
            int first = 10 + 3 * side * side + row * side + col;
            var tile = new byte[10 + 4 * side * side];
            tile[first] = tile[first + side] = 10;
            tile[first + 1] = tile[first + side + 1] = 70;
            var crop = new Vec2(740.25f, 851.5f);
            var placement = new RealTerrainCatalog.Placement(tile, crop, default, rotation, mirror, 14, TerrainClimate.Cold);
            Assert.Equal((byte)10, placement.LandCover(WorldAt(col)));
            Assert.Equal((byte)70, placement.LandCover(WorldAt(col + 1)));
            placement.SurfaceCover(WorldAt(col + .5f), out float forest, out float snow);
            Assert.Equal(.5f, forest, 3);
            Assert.Equal(.5f, snow, 3);

            Vec2 WorldAt(float column)
            {
                float x = (column + .5f) * spacing;
                float z = size - (row + .5f) * spacing;
                if (mirror) x = size - x;
                return (rotation switch
                {
                    1 => new Vec2(size - z, x),
                    2 => new Vec2(size - x, size - z),
                    3 => new Vec2(z, size - x),
                    _ => new Vec2(x, z)
                }) - crop;
            }
        }

        [Fact]
        public void StarterHighwayConnectsToLocalStreetsOnRealTerrainAcrossStylesAndSeeds()
        {
            var previous = RealTerrainCatalog.Installed;
            RealTerrainCatalog.Installed = Catalog;
            try
            {
                var styles = new[] { MapStyle.RiverDelta, MapStyle.CoastalBay, MapStyle.HighlandValley,
                    MapStyle.Continent, MapStyle.Islands };
                foreach (var style in styles)
                foreach (int seed in new[] { 0, 3, 41, 295, 91324 })
                {
                    var spec = new MapSpec(style, seed, generatorVersion: RealTerrainCatalog.Revision);
                    var terrain = ContinuousHeightmap.FromMapSpec(spec);
                    var roads = new RoadNetworkV2(terrain.WorldSize);
                    Assert.True(StarterHighwayV2.TryInstall(spec, terrain, roads), $"No starter highway: {style}/{seed}");
                    var nodes = new List<EntityId>();
                    roads.CopyNodeIds(nodes);
                    EntityId gate = default;
                    foreach (var id in nodes)
                        if (roads.TryGetNode(id, out var node) && node.IsMapGate)
                            gate = id;
                    Assert.True(gate.IsValid);
                    var graph = new LaneGraph();
                    graph.Build(roads, terrain);
                    var path = new List<LaneId>();
                    bool canEnter = false, canExit = false;
                    foreach (var outside in graph.EdgeLanes)
                    {
                        if (outside.FromNode != gate && outside.ToNode != gate) continue;
                        foreach (var local in graph.EdgeLanes)
                        {
                            if (!roads.TryGetEdge(local.EdgeId, out var edge) || edge.Kind != RoadKind.Street) continue;
                            if (outside.FromNode == gate && !canEnter)
                                canEnter = graph.FindVehiclePath(outside.Id, local.Id, RoadLaneAgents.Car, path);
                            if (outside.ToNode == gate && !canExit)
                                canExit = graph.FindVehiclePath(local.Id, outside.Id, RoadLaneAgents.Car, path);
                        }
                    }
                    Assert.True(canEnter && canExit, $"Missing travel direction: {style}/{seed} (in: {canEnter}, out: {canExit})");
                }
            }
            finally
            {
                RealTerrainCatalog.Installed = previous;
            }
        }

        [Fact]
        public void RealExportUsesNavigableWaterOnBothSidesOfTheMapBoundary()
        {
            var previous = RealTerrainCatalog.Installed;
            RealTerrainCatalog.Installed = Catalog;
            try
            {
                var spec = new MapSpec(MapStyle.CoastalBay, 91324, generatorVersion: RealTerrainCatalog.Revision);
                var terrain = ContinuousHeightmap.FromMapSpec(spec);
                float size = terrain.WorldSize;
                int land = 0, beaches = 0, stride = terrain.VertexResolution;
                for (int i = 0; i < stride * stride; i++)
                {
                    if (terrain.Height(i) >= 0) land++;
                    if (terrain.VertexSandCoverage(i) == 0) continue;
                    beaches++;
                    Assert.True(terrain.Height(i) >= 0);
                    Assert.InRange(terrain.SampleSlope(i / stride * terrain.VertexSpacing,
                        i % stride * terrain.VertexSpacing), 0f, ContinuousHeightmap.MaximumBeachGrade);
                }
                Assert.InRange(beaches, 1, land * 15 / 100);
                for (float along = 64; along < size - 64; along += 32)
                {
                    var berth = new Vec2(along, size - 24);
                    if (terrain.WaterDepth(berth.X, berth.Z) < HarborDockV2.NavigationDepth ||
                        !HarborDockV2.TryCourse(terrain, berth, null, out var route, out int gate)) continue;
                    Assert.InRange(gate, 1, route.Length - 2);
                    Vec3 border = route[gate];
                    Assert.True(border.X == 0 || border.Z == 0 || border.X == size || border.Z == size);
                    float edge = terrain.SampleSurroundings(border.X, border.Z, out _, out bool inSource);
                    Assert.True(inSource);
                    Assert.Equal(terrain.SampleHeight(border.X, border.Z), edge, 4);
                    Assert.NotEqual(terrain.SampleHeight(route[route.Length - 1].X, route[route.Length - 1].Z),
                        terrain.SampleSurroundings(route[route.Length - 1].X, route[route.Length - 1].Z, out _, out _));

                    for (int i = 1; i < route.Length; i++)
                    {
                        int samples = Math.Max(1, (int)Math.Ceiling((route[i] - route[i - 1]).Length / 2));
                        for (int j = 0; j <= samples; j++)
                        {
                            var point = Vec3.Lerp(route[i - 1], route[i], j / (float)samples);
                            bool inside = point.X >= 0 && point.Z >= 0 && point.X <= size && point.Z <= size;
                            if (inside)
                                Assert.True(terrain.WaterDepth(point.X, point.Z) >= HarborDockV2.NavigationDepth);
                            else
                            {
                                float height = terrain.SampleSurroundings(point.X, point.Z, out var water, out inSource);
                                Assert.True(inSource && water != WaterKind.Land && height <= -HarborDockV2.NavigationDepth);
                            }
                        }
                    }
                    return;
                }
                Assert.Fail("The coastal fixture has no navigable outlet on its north boundary.");
            }
            finally
            {
                RealTerrainCatalog.Installed = previous;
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
                Assert.Equal(city.Terrain.Climate, restored.Terrain.Climate);
                Assert.Equal(city.Terrain.SampleLandCover(city.Terrain.StartPosition),
                    restored.Terrain.SampleLandCover(restored.Terrain.StartPosition));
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
