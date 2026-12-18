using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2TerrainTests
    {
        [Fact]
        public void RenderInvalidationObservesCommittedAndRestoredVertexHeights()
        {
            var map = new ContinuousHeightmap(33, 4);
            int index = 8 * map.VertexResolution + 8; // Four chunks share this vertex at (32,32).
            var heights = new List<float>();
            map.VertexChanged += changed =>
            {
                Assert.Equal(index, changed);
                heights.Add(map.SampleHeight(32, 32));
            };
            var patch = new TerrainPatchDiff(new List<HeightEdit> { new HeightEdit(index, 0, 3) });
            patch.Apply(map);
            patch.Apply(map);
            patch.Revert(map);
            patch.Apply(map);
            Assert.Equal(new[] { 3f, 0f, 3f }, heights);
        }

        [Fact]
        public void HeightSampleInvalidationReachesTheNeighborUsedForTheCurbTangent()
        {
            var map = new ContinuousHeightmap(129, 4f);
            int vertex = 26 * map.VertexResolution + 38;
            map.SetHeight(vertex - 2, .5f);
            map.SetHeight(vertex - 1, 1f);
            map.SetHeight(vertex, 1.5f);
            float before = map.SampleHeight(104f, 145f);
            var editedVertices = new List<int>();

            map.VertexChanged += changed =>
            {
                editedVertices.Add(changed);
                var affected = map.HeightSampleBoundsAffectedBy(changed);
                Assert.True(affected.Intersects(new Bounds2D(104f, 145f, 104f, 145f)));
                Assert.False(affected.Intersects(new Bounds2D(264f, 145f, 264f, 145f)));
                Assert.True(map.SampleHeight(104f, 145f) > before + .01f);
            };
            map.SetHeight(vertex, 1f);
            Assert.Equal(new[] { vertex }, editedVertices);
        }

        [Theory]
        [InlineData(MapStyle.Classic, 0)]
        [InlineData(MapStyle.Continent, 9)]
        [InlineData(MapStyle.Islands, 17)]
        [InlineData(MapStyle.RiverDelta, 42)]
        [InlineData(MapStyle.CoastalBay, 611068)]
        [InlineData(MapStyle.HighlandValley, 294)]
        public void GeneratedTerrainMatchesCellAverages(MapStyle style, int seed)
        {
            const int n = MapGenerator.Size;
            var spec = new MapSpec(style, seed, coastalProfiles: style == MapStyle.CoastalBay);
            var map = ContinuousHeightmap.CreateBaseTerrain(spec);
            var cells = MapGenerator.GenerateContinuous(spec, out var start, out var water);
            Assert.Equal(n + 1, map.VertexResolution);
            Assert.Equal(n * 4f, map.WorldSize);
            Assert.Equal((start.X + .5f) * 4, map.StartPosition.X);
            Assert.Equal((start.Z + .5f) * 4, map.StartPosition.Z);
            Assert.True(map.IsLand(map.StartPosition.X, map.StartPosition.Z));
            Assert.Equal(cells[0], map.SampleHeight(-10, -10));
            Assert.Equal(cells[cells.Length - 1], map.SampleHeight(n * 4f + 10, n * 4f + 10));
            Assert.Equal(water[0], map.VertexWaterKind(0));
            bool land = false, wet = false;
            for (int x = 1; x < n; x += 27)
                for (int z = 1; z < n; z += 31)
                {
                    int i = x * n + z;
                    float h = map.SampleHeight(4 * x, 4 * z);
                    Assert.Equal((cells[i - n - 1] + cells[i - n] + cells[i - 1] + cells[i]) / 4, h);
                    Assert.InRange(Math.Abs(map.SampleHeight(4 * x + .05f, 4 * z) - map.SampleHeight(4 * x - .05f, 4 * z)), 0, .25f);
                    var normal = map.SampleNormal(4 * x + .75f, 4 * z + .25f);
                    Assert.True(normal.Y > 0);
                    Assert.InRange(normal.Length, .99999f, 1.00001f);
                    Assert.Equal(h >= 0, map.IsLand(4 * x, 4 * z));
                    Assert.Equal(Math.Max(0, -h), map.WaterDepth(4 * x, 4 * z));
                    land |= h >= 0;
                    wet |= h < 0;
                }
            Assert.True(land && wet);
        }

        [Theory]
        [InlineData(MapStyle.Classic, 0)]
        [InlineData(MapStyle.Continent, 9)]
        [InlineData(MapStyle.Islands, 17)]
        [InlineData(MapStyle.RiverDelta, 42)]
        [InlineData(MapStyle.CoastalBay, 611068)]
        [InlineData(MapStyle.HighlandValley, 294)]
        [InlineData(MapStyle.HighlandValley, 295)]
        public void NewTerrainHasDeepNavigableWaterAndFlatStartingLand(MapStyle style, int seed)
        {
            var terrain = ContinuousHeightmap.FromMapSpec(new MapSpec(style, seed));
            int n = terrain.VertexResolution;
            bool inland = style == MapStyle.HighlandValley;
            bool eastWest = inland && (seed & 1) == 0;
            int riverRows = 0, ocean = 0;
            for (int along = 0; along < n; along++)
            {
                int run = 0, longest = 0;
                for (int q = 0; q < n; q++)
                {
                    int vertex = eastWest ? along * n + q : q * n + along;
                    var kind = terrain.VertexWaterKind(vertex);
                    if (kind == WaterKind.Sea) ocean++;
                    if (kind == WaterKind.River && terrain.Height(vertex) <= -3.5f)
                        longest = Math.Max(longest, ++run);
                    else run = 0;
                }
                if (longest >= 15) riverRows++;
                if (inland) Assert.True(longest >= 15, $"River loses its 60 m channel at row {along}.");
            }
            Assert.True(riverRows >= 90, $"Only {riverRows} rows carry a deep river on {style}.");
            Assert.Equal(!inland, ocean > 0);
            var start = terrain.StartPosition;
            for (int dx = -52; dx <= 52; dx += 13)
            for (int dz = -52; dz <= 52; dz += 13)
            {
                Assert.True(terrain.IsLand(start.X + dx, start.Z + dz), $"Starting area floods on {style} at {start.X}, {start.Z}.");
                Assert.InRange(terrain.SampleSlope(start.X + dx, start.Z + dz), 0, .18f);
            }
            bool waterNearby = false;
            for (int dx = -116; dx <= 116 && !waterNearby; dx += 4)
            for (int dz = -116; dz <= 116 && !waterNearby; dz += 4)
                waterNearby = terrain.WaterDepth(start.X + dx, start.Z + dz) >= 3.5f;
            Assert.True(waterNearby);
        }

        [Theory]
        [InlineData(MapStyle.HighlandValley, 295)]
        [InlineData(MapStyle.Continent, 7)]
        public void NorthernRiverAndItsBanksContinueThroughMapEdge(MapStyle style, int seed)
        {
            var spec = new MapSpec(style, seed);
            var terrain = ContinuousHeightmap.FromMapSpec(spec);
            float size = terrain.WorldSize;
            float river = 4 * MapGenerator.V2RiverCenter(spec, MapGenerator.Size);
            Assert.True(terrain.SampleHeight(river, size) <= -3.5f);
            Assert.True(terrain.SampleHeight(river + 110, size) > 0);
            for (int z = (int)size - 120; z <= size; z += 8)
            {
                float x = 4 * MapGenerator.V2RiverCenter(spec, z / 4f);
                Assert.True(terrain.WaterDepth(x, z) >= 3.5f);
                Assert.True(terrain.IsLand(x + 110, z), $"A second coast interrupts the floodplain at Z={z}.");
            }
            for (int offset = 0; offset <= 3000; offset += 16)
            {
                float x = 4 * MapGenerator.V2RiverCenter(spec, (size + offset) / 4);
                Assert.True(MapGenerator.OutsideHeight(spec, x, size + offset, terrain.SampleHeight(x, size)) < 0);
                Assert.True(MapGenerator.OutsideHeight(spec, x + 110, size + offset, terrain.SampleHeight(x + 110, size)) > 0);
            }
            Assert.Equal(terrain.SampleHeight(river + 96, size),
                MapGenerator.OutsideHeight(spec, river + 96, size, terrain.SampleHeight(river + 96, size)));
        }

        [Fact]
        public void MapsOwnTheirEditsAndGradingLeavesWaterUntouched()
        {
            var a = ContinuousHeightmap.FromMapSpec(MapSpec.Classic);
            var b = ContinuousHeightmap.FromMapSpec(new MapSpec(MapStyle.CoastalBay, 611068, true));
            var start = a.StartPosition;
            float before = b.SampleHeight(start.X, start.Z);
            var edits = new List<HeightEdit>();
            var parcel = Obb2D.FromAngle(start, 16, 12, .3f);
            TerrainCutAndFill.ApplyParcelGrading(a, parcel, 30, 4, edits);
            Assert.NotEmpty(edits);
            Assert.Equal(before, b.SampleHeight(start.X, start.Z));

            // Cross from the sea border into the dry start area in one stroke.
            var path = new[] { new Vec3(0, 7, start.Z), new Vec3(start.X, 7, start.Z) };
            var wet = new Dictionary<int, int>();
            int row = (int)(start.Z / 4);
            for (int x = 0; x <= start.X / 4; x++)
                for (int z = row - 3; z <= row + 3; z++)
                {
                    int i = x * 513 + z;
                    if (a.VertexWaterKind(i) != WaterKind.Land || a.Height(i) < 0)
                        wet.Add(i, BitConverter.SingleToInt32Bits(a.Height(i)));
                }
            Assert.NotEmpty(wet);
            TerrainCutAndFill.ApplyRoadGrading(a, path, 6, 8, edits);
            Assert.NotEmpty(edits);
            TerrainCutAndFill.ApplyParcelGrading(a, Obb2D.FromAngle(new Vec2(start.X / 2, start.Z), start.X / 2, 12, 0), 8, 4, edits);
            foreach (var pair in wet) Assert.Equal(pair.Value, BitConverter.SingleToInt32Bits(a.Height(pair.Key)));
        }

        [Fact]
        public void RoadUsesNearestSegmentGradeAndSmoothShoulders()
        {
            var map = new ContinuousHeightmap(48, 1);
            var line = new[] { new Vec3(4, 2, 8), new Vec3(20, 6, 8), new Vec3(28, 8, 16), new Vec3(28, 11, 28) };
            var edits = new List<HeightEdit>();
            TerrainCutAndFill.ApplyRoadGrading(map, line, 3, 4, edits);
            Assert.InRange(Math.Abs(map.SampleHeight(12.5f, 8.5f) - 4.125f), 0, .01f);
            Assert.InRange(map.SampleSlope(12.5f, 8.5f), .249f, .251f);
            Assert.Equal(7, map.SampleHeight(24, 12));
            Assert.Equal(9, map.SampleHeight(28, 20));
            Assert.Equal(2, map.SampleHeight(12, 13)); // halfway up the 4 m shoulder
            Assert.Equal(0, map.SampleHeight(12, 15));
            var seen = new HashSet<int>();
            foreach (var e in edits) Assert.True(seen.Add(e.VertexIndex));
            CheckPatch(map, edits);
        }

        [Fact]
        public void RotatedFoundationAndEarthworkUseWorldMetres()
        {
            var map = new ContinuousHeightmap(33, 2);
            var parcel = Obb2D.FromAngle(new Vec2(32, 32), 12, 7, 37 * MathF.PI / 180);
            var edits = new List<HeightEdit>();
            TerrainCutAndFill.ApplyParcelGrading(map, parcel, 5, 6, edits);
            Assert.InRange(Math.Abs(map.SampleHeight(32.4f, 31.7f) - 5), 0, .01f);
            for (int x = 0; x < 33; x++)
                for (int z = 0; z < 33; z++)
                    if (parcel.ContainsPoint(new Vec2(2 * x, 2 * z))) Assert.Equal(5, map.SampleHeight(2 * x, 2 * z));
            Assert.Equal(0, map.SampleHeight(0, 0));
            CheckPatch(map, edits);
            var cutAndFill = new[] { new HeightEdit(0, 3, 1), new HeightEdit(1, 2, 5) };
            Assert.Equal(20, TerrainCutAndFill.ComputeEarthworkVolumeM3(map, cutAndFill));
            Assert.Equal(60, TerrainCutAndFill.QuoteGradingCost(map, cutAndFill, 3));
        }

        private static void CheckPatch(ContinuousHeightmap map, List<HeightEdit> edits)
        {
            var patch = new TerrainPatchDiff(edits);
            var originals = edits.ToArray();
            patch.Revert(map);
            map.ExtractHeightDeltas(edits);
            Assert.Empty(edits);
            foreach (var e in originals) Assert.Equal(BitConverter.SingleToInt32Bits(e.OldHeight), BitConverter.SingleToInt32Bits(map.Height(e.VertexIndex)));
            patch.Apply(map);
            foreach (var e in originals) Assert.Equal(BitConverter.SingleToInt32Bits(e.NewHeight), BitConverter.SingleToInt32Bits(map.Height(e.VertexIndex)));
            map.ExtractHeightDeltas(edits);
            Assert.Equal(originals.Length, edits.Count);
        }

        [Fact]
        public void WarmQueriesAndBothGradingToolsAllocateNothing()
        {
            var map = new ContinuousHeightmap(33, 1);
            var edits = new List<HeightEdit>(33 * 33);
            var parcel = Obb2D.FromAngle(new Vec2(16, 16), 8, 7, .6f);
            var line = new[] { new Vec3(1, 2, 16), new Vec3(31, 5, 16) };
            float sum = 0;
            _ = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 64; i++) sum += Cycle();
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 32; i++) sum += Cycle();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.Equal(0, bytes);
            Assert.True(sum > 0);

            float Cycle()
            {
                TerrainCutAndFill.ApplyRoadGrading(map, line, 3, 2, edits);
                TerrainCutAndFill.ApplyParcelGrading(map, parcel, 8, 3, edits);
                float total = 0;
                for (int i = 0; i < 32; i++)
                    total += map.SampleHeight(i + .2f, 16) + map.SampleSlope(i, 16) + map.SampleNormal(i, 16).Y +
                        map.WaterDepth(i, 16) + (map.IsLand(i, 16) ? 1 : 0);
                return total;
            }
        }

        [Fact]
        public void ElevatedWaterSourceFloodFillsBasinOnlyAndSurvivesSnapshotRoundTrip()
        {
            var map = new ContinuousHeightmap(65, 4);
            for (int x = 0; x < map.VertexResolution; x++)
            for (int z = 0; z < map.VertexResolution; z++)
            {
                float dx = x * 4f - 128f;
                float dz = z * 4f - 128f;
                float d = MathF.Sqrt(dx * dx + dz * dz);
                float h = d < 20f ? 9f : 12f;
                map.SetHeight(x * map.VertexResolution + z, h);
            }

            Assert.Equal(0f, map.SampleWaterElevation(128f, 128f));
            Assert.True(map.IsLand(128f, 128f));

            int added = map.AddWaterSource(128f, 128f, 11f, 36f);
            Assert.Equal(0, added);
            Assert.Equal(11f, map.SampleWaterElevation(128f, 128f), 2);
            Assert.False(map.IsLand(128f, 128f));
            Assert.True(map.WaterDepth(128f, 128f) > 1.5f);
            Assert.Equal(0f, map.SampleWaterElevation(168f, 128f));
            Assert.True(map.IsLand(168f, 128f));

            var roads = new RoadNetworkV2(map.WorldSize);
            var zones = new ZoneStripSystem(roads, map);
            var buildings = new BuildingManagerV2(roads, map, 10000, zones);
            var economy = new CityEconomyV2(buildings);
            var snap = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            Assert.NotNull(snap.WaterSources);
            Assert.Single(snap.WaterSources);

            var res = CitySnapshotV2.Restore(snap, out var restored);
            Assert.Equal(SnapshotLoadResult.Success, res);
            Assert.Single(restored.Terrain.WaterSources);
            Assert.Equal(11f, restored.Terrain.SampleWaterElevation(128f, 128f), 2);
            Assert.Equal(0f, restored.Terrain.SampleWaterElevation(168f, 128f));
        }
    }
}
