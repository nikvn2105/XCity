using System;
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
        public void ShorePatchesFillEachTileAndShareTheSameCut()
        {
            int maxWet = 0, maxBank = 0;
            Span<FreshWaterOutline.Point> wet = stackalloc FreshWaterOutline.Point[4];
            Span<FreshWaterOutline.Point> bank = stackalloc FreshWaterOutline.Point[4];
            for (int mask = 0; mask < 256; mask++)
            {
                var outline = new FreshWaterOutline((byte)mask);
                float area = 0f;
                int wetTriangles = 0, bankTriangles = 0;
                for (int i = 0; i < outline.PatchCount; i++)
                {
                    outline.Patch(i, wet, bank, out int wc, out int bc);
                    if (wc >= 3) { wetTriangles += wc - 2; area += Area(wet.Slice(0, wc)); }
                    if (bc >= 3) { bankTriangles += bc - 2; area += Area(bank.Slice(0, bc)); }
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
                        var currentEdge = WetEdge(FreshWaterOutline.At(x, z, patch.IsSlope), east, 1f);
                        var nextEdge = WetEdge(FreshWaterOutline.At(nx, nz, next.IsSlope), east, 0f);
                        Assert.Equal(currentEdge.Min, nextEdge.Min, 5);
                        Assert.Equal(currentEdge.Max, nextEdge.Max, 5);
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

        private static (float Min, float Max) WetEdge(FreshWaterOutline outline, bool alongZ, float side)
        {
            Span<FreshWaterOutline.Point> wet = stackalloc FreshWaterOutline.Point[4];
            Span<FreshWaterOutline.Point> bank = stackalloc FreshWaterOutline.Point[4];
            float min = 1f, max = 0f;
            for (int i = 0; i < outline.PatchCount; i++)
            {
                outline.Patch(i, wet, bank, out int count, out _);
                foreach (var p in wet.Slice(0, count))
                {
                    if ((alongZ ? p.U : p.V) != side) continue;
                    float t = alongZ ? p.V : p.U;
                    min = Math.Min(min, t);
                    max = Math.Max(max, t);
                }
            }
            return (min, max);
        }

        private static float Area(ReadOnlySpan<FreshWaterOutline.Point> polygon)
        {
            float sum = 0f;
            for (int i = 0; i < polygon.Length; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Length];
                sum += a.U * b.V - b.U * a.V;
            }
            return Math.Abs(sum) * 0.5f;
        }
    }
}
