using System;
using System.Collections.Generic;
using Xunit;
using Xunit.Abstractions;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class FreshWaterGeometryTests
    {
        private readonly ITestOutputHelper _output;

        public FreshWaterGeometryTests(ITestOutputHelper output) => _output = output;

        [Fact]
        public void ShorePatchesFillEachTileWithoutCrossingAndShareTheSameCut()
        {
            int maxWet = 0, maxBank = 0;
            Span<FreshWaterOutline.Point> wet = stackalloc FreshWaterOutline.Point[FreshWaterOutline.MaxPolygonPoints];
            Span<FreshWaterOutline.Point> bank = stackalloc FreshWaterOutline.Point[FreshWaterOutline.MaxPolygonPoints];
            for (int mask = 0; mask < 256; mask++)
            {
                var outline = new FreshWaterOutline((byte)mask);
                var segments = new List<(FreshWaterOutline.Point A, FreshWaterOutline.Point B)>();
                float area = 0f;
                int wetTriangles = 0, bankTriangles = 0;
                for (int i = 0; i < outline.PatchCount; i++)
                {
                    outline.Patch(i, wet, bank, out int wc, out int bc);
                    if (wc >= 3) { wetTriangles += wc - 2; area += Area(wet.Slice(0, wc)); }
                    if (bc >= 3) { bankTriangles += bc - 2; area += Area(bank.Slice(0, bc)); }
                    for (int j = 0; j < wc; j++)
                    {
                        var a = wet[j];
                        var b = wet[(j + 1) % wc];
                        if (!a.Waterline || !b.Waterline) continue;
                        Assert.True(segments.TrueForAll(segment => !Crosses(a, b, segment.A, segment.B)));
                        segments.Add((a, b));
                    }
                    foreach (var point in wet.Slice(0, wc))
                    {
                        if (!point.Waterline) continue;
                        bool shared = false;
                        foreach (var other in bank.Slice(0, bc))
                            if (other.Waterline && point.U == other.U && point.V == other.V) shared = true;
                        Assert.True(shared);
                    }
                }
                Assert.Equal(1f, area, 5);
                maxWet = Math.Max(maxWet, wetTriangles);
                maxBank = Math.Max(maxBank, bankTriangles);
            }
            _output.WriteLine($"Per tile: {maxWet} water triangles, {maxBank} bank triangles (upper bounds).");
            _output.WriteLine($"Per 8×8 chunk: {maxWet * 64} water triangles (upper bound), 128 on an open-water chunk.");
        }

        [Fact]
        public void VaryingTheBankWidthKeepsStraightReachesSmooth()
        {
            Span<FreshWaterOutline.Point> wet = stackalloc FreshWaterOutline.Point[FreshWaterOutline.MaxPolygonPoints];
            Span<FreshWaterOutline.Point> bank = stackalloc FreshWaterOutline.Point[FreshWaterOutline.MaxPolygonPoints];
            for (int z = 0; z < 64; z++)
            {
                const byte westShore = 0b00000111;
                var outline = new FreshWaterOutline(westShore, x: 216, z: z);
                for (int i = 0; i < outline.PatchCount; i++)
                {
                    outline.Patch(i, wet, bank, out int count, out _);
                    int cutPoints = 0;
                    foreach (var point in wet.Slice(0, count))
                        if (point.Waterline) cutPoints++;
                    Assert.True(cutPoints <= 2);
                }
            }
        }

        [Fact]
        public void TheDownstreamFilterSpreadsAStepAcrossThreeCells()
        {
            float[] nominal = { 4f, 4f, 4f, 0f, 0f, 0f };
            float previous = nominal[0];
            int changes = 0;
            for (int i = 0; i + 2 < nominal.Length; i++)
            {
                float y = FreshWaterProfile.Filter(nominal[i], nominal[i + 1], nominal[i + 2]);
                Assert.InRange(y, 0f, previous);
                Assert.True(previous - y < 4f);
                if (y < previous) changes++;
                previous = y;
            }
            Assert.Equal(3, changes);
            Assert.Equal(0f, previous);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void SeededLakeAndRiverPatchesShareEveryWaterEdge(int seed)
        {
            WorldTerrain.Use(new MapSpec(MapStyle.Continent, seed));
            try
            {
                int riverSlopes = 0, lakes = 0, joins = 0, flowing = 0;
                for (int x = 1; x < CitySimulation.GridSize - 1; x++)
                for (int z = 1; z < CitySimulation.GridSize - 1; z++)
                {
                    if (!WorldTerrain.IsFreshWater(x, z)) continue;
                    FreshWaterPatch patch = FreshWaterProfile.At(x, z);
                    if (WorldTerrain.WaterKind(x, z) == WaterKind.Lake)
                    {
                        Assert.False(patch.IsSlope);
                        lakes++;
                    }
                    else if (patch.IsSlope) riverSlopes++;

                    if (WorldTerrain.IsFreshWater(x + 1, z)) CheckEdge(x + 1, z, east: true);
                    if (WorldTerrain.IsFreshWater(x, z + 1)) CheckEdge(x, z + 1, east: false);
                    int downstream = WorldTerrain.Downstream(x, z);
                    if (downstream >= 0)
                    {
                        flowing++;
                        int nx = downstream / CitySimulation.GridSize, nz = downstream % CitySimulation.GridSize;
                        var other = FreshWaterProfile.At(nx, nz);
                        float center = patch.Sample(0.5f, 0.5f);
                        float mouth = patch.Sample(0.5f + (nx - x) * 0.5f, 0.5f + (nz - z) * 0.5f);
                        Assert.InRange(mouth, other.Sample(0.5f, 0.5f) - 1e-5f, center + 1e-5f);
                    }

                    void CheckEdge(int nx, int nz, bool east)
                    {
                        joins++;
                        FreshWaterPatch next = FreshWaterProfile.At(nx, nz);
                        var currentEdge = WetEdge(FreshWaterOutline.SurfaceAt(x, z, patch), east, 1f);
                        var nextEdge = WetEdge(FreshWaterOutline.SurfaceAt(nx, nz, next), east, 0f);
                        Assert.Equal(currentEdge, nextEdge);
                        foreach (float t in currentEdge)
                            Assert.Equal(east ? patch.Sample(1f, t) : patch.Sample(t, 1f),
                                east ? next.Sample(0f, t) : next.Sample(t, 0f));
                        for (int step = 0; step <= 4; step++)
                        {
                            float t = step / 4f;
                            float first = east ? patch.Sample(1f, t) : patch.Sample(t, 1f);
                            float second = east ? next.Sample(0f, t) : next.Sample(t, 0f);
                            Assert.InRange(Math.Abs(first - second), 0f, 1e-5f);
                        }
                    }
                }
                Assert.True(joins > 0 && flowing > 0 && riverSlopes > 0 && lakes > 0);
                _output.WriteLine($"Seed {seed}: {riverSlopes} ramp tiles, {lakes} lake tiles, {joins} joined edges; {flowing} downhill links checked.");
            }
            finally
            {
                WorldTerrain.Use(MapSpec.Classic);
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        public void ShaderChannelsPreserveShoreRapidsAndDownstreamDirection(int seed)
        {
            WorldTerrain.Use(new MapSpec(MapStyle.Continent, seed));
            try
            {
                int rivers = 0, lakes = 0;
                for (int x = 0; x < CitySimulation.GridSize; x++)
                for (int z = 0; z < CitySimulation.GridSize; z++)
                {
                    if (!WorldTerrain.IsFreshWater(x, z)) continue;
                    var flow = FreshWaterVertexData.FlowAt(x, z);
                    var water = FreshWaterProfile.At(x, z);
                    var shore = FreshWaterVertexData.Pack(water, new FreshWaterOutline.Point(0.25f, 0.5f, true), 1f, flow);
                    var interior = FreshWaterVertexData.Pack(water, new FreshWaterOutline.Point(0.25f, 0.5f), 1f, flow);
                    Assert.Equal((byte)255, shore.Edge);
                    Assert.Equal((byte)0, interior.Edge);
                    Assert.Equal(interior.Rapid, shore.Rapid);
                    Assert.Equal(flow, (shore.X, shore.Z));

                    int size = CitySimulation.GridSize;
                    int next = WorldTerrain.Downstream(x, z);
                    if (next < 0)
                    {
                        Assert.Equal(((byte)128, (byte)128), flow);
                        if (WorldTerrain.WaterKind(x, z) != WaterKind.Lake) continue;
                        lakes++;
                        Assert.Equal((byte)0, shore.Rapid);
                        continue;
                    }

                    int after = WorldTerrain.Downstream(next / size, next % size);
                    int target = after < 0 ? next : after;
                    double dx = target / size - x, dz = target % size - z;
                    double length = Math.Sqrt(dx * dx + dz * dz);
                    Assert.InRange(Math.Abs((shore.X - 128) / 127.0 - dx / length), 0, 0.004);
                    Assert.InRange(Math.Abs((shore.Z - 128) / 127.0 - dz / length), 0, 0.004);
                    rivers++;
                }
                Assert.True(rivers > 0 && lakes > 0);

                var steep = new FreshWaterPatch(0, 0, 0, 0, 0, 0, 0, 0, 2);
                Assert.Equal((byte)255, FreshWaterVertexData.Pack(steep,
                    new FreshWaterOutline.Point(0.375f, 0.5f), 1f, (128, 128)).Rapid);
            }
            finally
            {
                WorldTerrain.Use(MapSpec.Classic);
            }
        }

        private static SortedSet<float> WetEdge(FreshWaterOutline outline, bool alongZ, float side)
        {
            Span<FreshWaterOutline.Point> wet = stackalloc FreshWaterOutline.Point[FreshWaterOutline.MaxPolygonPoints];
            Span<FreshWaterOutline.Point> bank = stackalloc FreshWaterOutline.Point[FreshWaterOutline.MaxPolygonPoints];
            var vertices = new SortedSet<float>();
            for (int i = 0; i < outline.PatchCount; i++)
            {
                outline.Patch(i, wet, bank, out int count, out _);
                foreach (var p in wet.Slice(0, count))
                    if ((alongZ ? p.U : p.V) == side) vertices.Add(alongZ ? p.V : p.U);
            }
            return vertices;
        }

        private static bool Crosses(FreshWaterOutline.Point a, FreshWaterOutline.Point b,
            FreshWaterOutline.Point c, FreshWaterOutline.Point d) =>
            Cross(a, b, c) * Cross(a, b, d) < -1e-10f &&
            Cross(c, d, a) * Cross(c, d, b) < -1e-10f;

        private static float Cross(FreshWaterOutline.Point a, FreshWaterOutline.Point b, FreshWaterOutline.Point c) =>
            (b.U - a.U) * (c.V - a.V) - (b.V - a.V) * (c.U - a.U);

        private static float Area(ReadOnlySpan<FreshWaterOutline.Point> polygon)
        {
            float area = 0f;
            for (int i = 2; i < polygon.Length; i++)
            {
                float cross = Cross(polygon[0], polygon[i - 1], polygon[i]);
                Assert.True(cross < 0f);
                area -= cross * 0.5f;
            }
            return area;
        }
    }
}
