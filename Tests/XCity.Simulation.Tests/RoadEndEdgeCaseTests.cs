using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public class RoadEndEdgeCaseTests
    {
        private const int ChunkSize = 8; // ChunkRenderScheduler.Size, which lives in the Unity assembly
        [Fact]
        public void ThirdRoadAtTheKnotMakesAJunctionAndUndoRestoresTheJoin()
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(25, 16);
            var knot = new RoadPoint(x + 12.5f, z + 8.4f);
            var wide = HighwayGeometry.AvenueCenterline(RoadSegment.FromBend(knot - new RoadPoint(9, 0), knot, RoadType.Avenue, 0f), true);
            var street = RoadSegment.FromBend(knot, knot + new RoadPoint(9, 0), RoadType.Street, 0f);
            Assert.True(city.TryBuildSliderRoad(wide));
            Assert.True(city.TryBuildSliderRoad(street));
            int kx = (int)knot.X, kz = (int)knot.Z;
            Assert.True(city.RoadCurves.TryEndTile(kx, kz, out var before));

            var third = RoadSegment.FromBend(knot, knot + new RoadPoint(0, 7), RoadType.Street, 0f);
            Assert.True(city.RoadCurves.QuoteEndJoins(third, out var a, out var b, out _, out _));
            Assert.Null(a ?? b); // two ends already meet there: a third makes a junction, never a join
            Assert.True(city.TryBuildSliderRoad(third), "The third road should build as a junction");
            for (int cx = x; cx < x + 25; cx++)
            for (int cz = z; cz < z + 16; cz++)
                Assert.False(city.RoadCurves.TryEndTile(cx, cz, out _), "A three-way knot kept a two-arm join");
            Assert.True(city.TryUndoBuild());
            Assert.True(city.RoadCurves.TryEndTile(kx, kz, out var restored));
            Assert.Equal(before.Join.TrimA, restored.Join.TrimA, 5);
            Assert.Equal(before.Join.TrimB, restored.Join.TrimB, 5);
        }

        [Fact]
        public void GridRoadBranchingIntoThePatchKeepsTheJunction()
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(25, 16);
            var knot = new RoadPoint(x + 12.5f, z + 8.4f);
            var wide = HighwayGeometry.AvenueCenterline(RoadSegment.FromBend(knot - new RoadPoint(9, 0), knot, RoadType.Avenue, 0f), true);
            Assert.True(city.TryBuildSliderRoad(wide));
            // A plain street already enters the cell where the taper would land.
            int kx = (int)knot.X;
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 5).Select(i => (kx + 1, (int)knot.Z + 1 + i)), RoadType.Street));
            var street = RoadSegment.FromBend(knot, knot + new RoadPoint(9, 0), RoadType.Street, 0f);
            bool quoted = city.RoadCurves.QuoteEndJoins(street, out var a, out var b, out _, out _);
            Assert.True(!quoted || (a ?? b) is null, "A join was quoted over a cell a grid road enters");
            if (!city.TryBuildSliderRoad(street)) return; // the occupied cell may also block the slider itself
            for (int cx = x; cx < x + 25; cx++)
            for (int cz = z; cz < z + 16; cz++)
                Assert.False(city.RoadCurves.TryEndTile(cx, cz, out _), "A grid arm runs into a join patch");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RedrawListCoversEveryTouchedTileIncludingOldRoadsAndChunkBorders(bool legacy)
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(40, 16);
            var drawn = new Dictionary<int, int>();
            var changed = new List<int>();
            city.RoadCurves.ChangedEndTiles(drawn, changed);
            Assert.Empty(changed);

            // Put the knot right on a chunk border so the patch straddles two chunks.
            int border = (x / ChunkSize + 1) * ChunkSize;
            RoadPoint knot;
            if (legacy)
            {
                Assert.True(city.TryBuildRoad(Enumerable.Range(0, 6).Select(i => (border - 7 + i, z + 6)), RoadType.Avenue));
                var twin = city.AvenueTwin(border - 2, z + 6);
                knot = new RoadPoint(border - .5f, z + 6.5f + RoadGraph.Offset(twin).Z * .5f);
            }
            else
            {
                knot = new RoadPoint(border + .5f, z + 6.4f);
                Assert.True(city.TryBuildSliderRoad(HighwayGeometry.AvenueCenterline(
                    RoadSegment.FromBend(knot - new RoadPoint(9, 0), knot, RoadType.Avenue, 0f), true)));
            }
            city.RoadCurves.ChangedEndTiles(drawn, changed);
            changed.Clear();
            Assert.True(city.TryBuildSliderRoad(RoadSegment.FromBend(knot, knot + new RoadPoint(9, 3), RoadType.Street, 0f)));

            city.RoadCurves.ChangedEndTiles(drawn, changed);
            var tiles = new HashSet<int>();
            for (int cx = x; cx < x + 40; cx++)
            for (int cz = z; cz < z + 16; cz++)
                if (city.RoadCurves.TryEndTile(cx, cz, out _)) tiles.Add(CitySimulation.CellIndex(cx, cz));
            Assert.NotEmpty(tiles);
            Assert.Subset(changed.ToHashSet(), tiles);
            Assert.True(tiles.Select(k => k / CitySimulation.GridSize / ChunkSize).Distinct().Count() > 1,
                "The test patch should straddle a chunk border");
            if (legacy)
                Assert.Contains(tiles, k => city.SegmentAt(k / CitySimulation.GridSize, k % CitySimulation.GridSize) == 0 &&
                    city.GetCell(k / CitySimulation.GridSize, k % CitySimulation.GridSize).Type == CellType.Road);

            city.RoadCurves.ChangedEndTiles(drawn, changed);
            Assert.Empty(changed); // nothing moved: no chunk redraw

            Assert.True(city.TryUndoBuild());
            city.RoadCurves.ChangedEndTiles(drawn, changed);
            Assert.Subset(changed.ToHashSet(), tiles);
            Assert.Empty(drawn);
        }

        [Fact]
        public void EndTilesCoverTheUntrimmedArmsAtEveryAngle()
        {
            // The renderer draws only the tile strips on an end tile, so the strips must cover the
            // rest of each arm that passes through the tile.
            var origin = new RoadPoint(60.5f, 60.5f);
            foreach (bool wide in new[] { false, true })
            for (int degrees = -125; degrees <= 125; degrees += 5)
            {
                float r = degrees * MathF.PI / 180f;
                var a = new RoadArc(RoadSegment.FromBend(origin, origin + new RoadPoint(-12, 0), RoadType.Street, 0f));
                var b = new RoadArc(RoadSegment.FromBend(origin, origin + new RoadPoint(MathF.Cos(r), MathF.Sin(r)) * 12, RoadType.Street, 0f));
                if (!RoadEndJoin.TryCreate(a, true, wide, b, true, false, out var join, out _)) continue;
                var tiles = join.MakeTiles();
                foreach (var (arc, trim, armWide) in new[] { (a, join.TrimA, wide), (b, join.TrimB, false) })
                for (int i = 0; i <= 60; i++)
                {
                    float station = trim + .02f + 3f * i / 60f;
                    if (station > arc.Length) break;
                    var center = RoadEndJoin.EndSample(arc, true, station, out var away);
                    float half = .8f * new RoadEndJoin.CrossSection(center, away, armWide ? 1f : 0f).Asphalt;
                    foreach (var p in new[] { center, center + away.Right * half, center - away.Right * half })
                    {
                        int key = CitySimulation.CellIndex((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z));
                        if (!tiles.TryGetValue(key, out var tile)) continue;
                        Assert.True(tile.Strips.Any(s => Inside(s, p)),
                            $"Hole in end tile at {degrees} degrees, wide {wide}, station {station:0.00}");
                    }
                }
            }
        }

        [Fact]
        public void VehiclesMoveEvenlyThroughSharpCorners()
        {
            var (x, z) = EconomyTests.FindLand(25, 16);
            foreach (int degrees in new[] { 0, 30, 60, 90, 120 })
            {
                var city = new CitySimulation();
                var knot = new RoadPoint(x + 12.5f, z + 8.4f);
                float r = degrees * MathF.PI / 180f;
                var wide = HighwayGeometry.AvenueCenterline(RoadSegment.FromBend(knot - new RoadPoint(9, 0), knot, RoadType.Avenue, 0f), true);
                var street = RoadSegment.FromBend(knot, knot + new RoadPoint(MathF.Cos(r), MathF.Sin(r)) * 7, RoadType.Street, 0f);
                Assert.True(city.TryBuildSliderRoad(wide));
                if (!city.TryBuildSliderRoad(street)) continue;
                for (int cx = x; cx < x + 25; cx++)
                for (int cz = z; cz < z + 16; cz++)
                for (int incoming = 0; incoming < 4; incoming++)
                for (int outgoing = 0; outgoing < 4; outgoing++)
                foreach (bool outer in new[] { false, true })
                {
                    if (!city.RoadCurves.TryEndPass(cx, cz, incoming, outgoing, outer, out var pass)) continue;
                    var steps = new List<float>();
                    var prev = pass.Sample(0f, out _);
                    for (int i = 1; i <= 32; i++)
                    {
                        var next = pass.Sample(i / 32f, out _);
                        steps.Add((next - prev).Length);
                        prev = next;
                    }
                    float mean = steps.Average();
                    if (mean < .005f) continue;
                    Assert.True(steps.Max() < mean * 2.5f,
                        $"Uneven motion at {degrees} degrees in {cx - x},{cz - z}: max {steps.Max():0.000}, mean {mean:0.000}");
                }
            }
        }

        private static bool Inside(RoadEndJoin.Strip strip, RoadPoint p)
        {
            var quad = new[]
            {
                strip.From.At(-strip.From.Shoulder), strip.To.At(-strip.To.Shoulder),
                strip.To.At(strip.To.Shoulder), strip.From.At(strip.From.Shoulder)
            };
            bool? sign = null;
            for (int i = 0; i < 4; i++)
            {
                var e = quad[(i + 1) % 4] - quad[i];
                float cross = e.X * (p.Z - quad[i].Z) - e.Z * (p.X - quad[i].X);
                if (Math.Abs(cross) < 1e-4f) continue;
                if (sign.HasValue && sign.Value != cross > 0) return false;
                sign = cross > 0;
            }
            return true;
        }
    }
}
