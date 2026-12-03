using System;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    // Straight streets and two-half avenues from old saves are grid cells with no segment.
    // An authored road that ends on one must share the same tapered end surface.
    [Collection("WorldMap")]
    public class LegacyRoadEndTests
    {
        private const int Length = 6;

        [Theory]
        [InlineData(false, false, 0f)]
        [InlineData(false, false, 35f)]
        [InlineData(true, false, 0f)]
        [InlineData(true, false, 35f)]
        [InlineData(true, false, -60f)]
        [InlineData(false, true, 0f)]
        [InlineData(false, true, 25f)]
        public void AuthoredEndJoinsOldGridRoad(bool legacyWide, bool authoredWide, float degrees)
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(30, 16);
            var knot = BuildLegacy(city, x + 4, z + 6, legacyWide);
            var authored = Authored(knot, degrees, authoredWide);
            Assert.True(city.RoadCurves.QuoteEndJoins(authored, out var a, out var b, out _, out _));
            var preview = a ?? b;
            Assert.NotNull(preview);
            Assert.True(city.TryBuildSliderRoad(authored));
            int legacyTiles = Check(city, preview, x, z);
            Assert.True(legacyTiles > 0, "The old road got no share of the end surface");

            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var restored));
            Check(restored, preview, x, z);

            Assert.True(city.TryUndoBuild());
            for (int cx = x; cx < x + 30; cx++)
            for (int cz = z; cz < z + 16; cz++)
                Assert.False(city.RoadCurves.TryEndTile(cx, cz, out _), "Undo left a join behind");
        }

        [Fact]
        public void AngleSweepAgainstOldAvenueEitherJoinsSmoothlyOrStaysGrid()
        {
            var (x, z) = EconomyTests.FindLand(30, 16);
            for (int degrees = -80; degrees <= 80; degrees += 10)
            {
                var city = new CitySimulation();
                var knot = BuildLegacy(city, x + 4, z + 6, true);
                var authored = Authored(knot, degrees, false);
                Assert.True(city.RoadCurves.QuoteEndJoins(authored, out var a, out var b, out _, out _),
                    $"An old road must never block the build ({degrees} degrees)");
                Assert.True(city.TryBuildSliderRoad(authored), $"Build failed at {degrees} degrees");
                if ((a ?? b) is null) continue;
                Check(city, a ?? b, x, z);
            }
        }

        [Fact]
        public void OldAvenueDrawnAgainstExistingAuthoredStreetUsesSameSurface()
        {
            // Reverse build order: the authored street already exists and the old road is loaded with it.
            var (x, z) = EconomyTests.FindLand(30, 16);
            var first = new CitySimulation();
            var knot = BuildLegacy(first, x + 4, z + 6, true);
            var authored = Authored(knot, 20f, false);
            Assert.True(first.TryBuildSliderRoad(authored));
            Assert.True(first.RoadCurves.TryEndTile((int)MathF.Floor(knot.X), (int)MathF.Floor(knot.Z), out var built));

            var second = new CitySimulation();
            Assert.True(second.TryBuildSliderRoad(authored));
            BuildLegacy(second, x + 4, z + 6, true);
            Assert.True(second.RoadCurves.TryEndTile((int)MathF.Floor(knot.X), (int)MathF.Floor(knot.Z), out var late));
            for (int i = 0; i <= 20; i++)
            {
                var p = built.Join.Section(i / 20f);
                var q = late.Join.Section(i / 20f);
                Assert.InRange((p.Center - q.Center).Length, 0f, .0005f);
                Assert.Equal(p.Shoulder, q.Shoulder, 4);
            }
        }

        [Theory]
        [InlineData("oneway")]
        [InlineData("crosswalk")]
        [InlineData("busstop")]
        [InlineData("marking")]
        public void GridRulesNearTheEndKeepTheOldRoadAsGrid(string rule)
        {
            var (x, z) = EconomyTests.FindLand(30, 16);
            int sx = x + 4, sz = z + 6;
            int endX = sx + Length - 1;
            // Find an old-road cell the surface would cover, then put the rule right there.
            // A crosswalk only fits a straight cell; a street join covers just its dead end, so the
            // crosswalk case uses an old avenue whose taper reaches straight cells.
            bool wide = rule == "crosswalk";
            (int X, int Z) covered = (-1, -1);
            float degrees = 0f;
            foreach (float angle in new[] { 30f, 50f, 70f, 85f, -50f, -85f })
            {
                var probe = new CitySimulation();
                var probeKnot = BuildLegacy(probe, sx, sz, wide);
                Assert.True(probe.TryBuildSliderRoad(Authored(probeKnot, angle, false)));
                covered = (from cx in Enumerable.Range(sx, Length)
                           from cz in new[] { sz - 1, sz, sz + 1 }
                           where probe.GetCell(cx, cz).Type == CellType.Road && probe.SegmentAt(cx, cz) == 0 &&
                               probe.RoadCurves.TryEndTile(cx, cz, out _) &&
                               (rule != "crosswalk" || probe.CanMarkCrosswalk(cx, cz))
                           select (cx, cz)).DefaultIfEmpty((-1, -1)).First();
                degrees = angle;
                if (covered.X >= 0) break;
            }
            Assert.True(covered.X >= 0, "No join covers an old-road cell that can carry this rule");

            var city = new CitySimulation();
            var knot = BuildLegacy(city, sx, sz, wide);
            switch (rule)
            {
                case "oneway":
                    Assert.True(city.TryBuildRoad(Enumerable.Range(0, Length).Select(i => (sx + i, sz)), RoadType.OneWay));
                    break;
                case "crosswalk":
                    Assert.True(city.TrySetRoadEdit(covered.X, covered.Z, RoadEditRules.Crosswalk));
                    break;
                case "marking":
                    Assert.True(city.TrySetRoadEdit(covered.X, covered.Z, RoadEditRules.Solid));
                    break;
                default:
                    Assert.True(BusTransitTests.PlaceStop(city, covered.X, covered.Z + 1) >= 0);
                    break;
            }
            var authored = Authored(knot, degrees, false);
            Assert.True(city.RoadCurves.QuoteEndJoins(authored, out var a, out var b, out _, out _));
            Assert.Null(a ?? b);
            Assert.True(city.TryBuildSliderRoad(authored));
            for (int cx = sx; cx <= endX; cx++)
            for (int cz = sz - 1; cz <= sz + 1; cz++)
                Assert.False(city.RoadCurves.TryEndTile(cx, cz, out _), $"{rule} cell {cx},{cz} lost its grid rules");
        }

        [Fact]
        public void TurnBanAtAJunctionNextToTheEndStaysOnTheGrid()
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(30, 16);
            int sx = x + 4, sz = z + 6;
            var knot = BuildLegacy(city, sx, sz, false);
            // A side street makes a T junction two cells before the dead end; ban a left turn there.
            int jx = sx + 2;
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 5).Select(i => (jx, sz + i)), RoadType.Street));
            Assert.True(city.Roads.IsJunction(jx, sz));
            int ban = 0;
            for (int heading = 0; heading < 4 && ban == 0; heading++)
                if (city.TrySetRoadEdit(jx, sz, RoadEditRules.LeftBan(heading))) ban = RoadEditRules.LeftBan(heading);
            Assert.NotEqual(0, ban);

            foreach (float degrees in new[] { 0f, 30f, -60f })
            {
                var authored = Authored(knot, degrees, false);
                Assert.True(city.RoadCurves.QuoteEndJoins(authored, out _, out _, out _, out _));
                Assert.True(city.TryBuildSliderRoad(authored), $"Build failed at {degrees} degrees");
                Assert.False(city.RoadCurves.TryEndTile(jx, sz, out _), "The junction became part of an end surface");
                Assert.True(city.Roads.IsJunction(jx, sz));
                Assert.Equal(ban, city.Roads.GetEdit(jx, sz) & RoadEditRules.TurnMask);
                Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var restored));
                Assert.Equal(ban, restored.Roads.GetEdit(jx, sz) & RoadEditRules.TurnMask);
                Assert.True(city.TryUndoBuild());
                Assert.Equal(ban, city.Roads.GetEdit(jx, sz) & RoadEditRules.TurnMask);
            }
        }

        // Builds a straight old road running east that dead-ends; returns the authored knot just past it.
        private static RoadPoint BuildLegacy(CitySimulation city, int x, int z, bool wide)
        {
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, Length).Select(i => (x + i, z)),
                wide ? RoadType.Avenue : RoadType.Street));
            int end = x + Length - 1;
            Assert.Equal(0, city.SegmentAt(end, z));
            float lateral = z + .5f;
            if (wide)
            {
                var twin = city.AvenueTwin(end, z);
                Assert.NotEqual(RoadConnections.None, twin);
                lateral += RoadGraph.Offset(twin).Z * .5f;
            }
            return new RoadPoint(end + 1.5f, lateral);
        }

        private static RoadSegment Authored(RoadPoint knot, float degrees, bool wide)
        {
            float r = degrees * MathF.PI / 180f;
            var far = knot + new RoadPoint(MathF.Cos(r), MathF.Sin(r)) * 10f;
            var segment = RoadSegment.FromBend(knot, far, wide ? RoadType.Avenue : RoadType.Street, 0f);
            return wide ? HighwayGeometry.AvenueCenterline(segment, true) : segment;
        }

        // The built join matches the preview, every vehicle pass is continuous, and passes meet
        // exactly at shared tile edges, including the old-road cells. Returns old-road join tiles.
        private static int Check(CitySimulation city, RoadEndJoin preview, int x, int z)
        {
            int legacy = 0, passes = 0, shared = 0;
            RoadEndJoin join = null;
            for (int cx = x; cx < x + 30; cx++)
            for (int cz = z; cz < z + 16; cz++)
            {
                if (!city.RoadCurves.TryEndTile(cx, cz, out var tile)) continue;
                join ??= tile.Join;
                if (city.SegmentAt(cx, cz) == 0 && city.GetCell(cx, cz).Type == CellType.Road) legacy++;
                for (int incoming = 0; incoming < 4; incoming++)
                for (int outgoing = 0; outgoing < 4; outgoing++)
                foreach (bool outer in new[] { false, true })
                {
                    if (!city.RoadCurves.TryEndPass(cx, cz, incoming, outgoing, outer, out var pass)) continue;
                    passes++;
                    var prev = pass.Sample(0f, out _);
                    for (int i = 1; i <= 24; i++)
                    {
                        var next = pass.Sample(i / 24f, out _);
                        Assert.InRange((next - prev).Length, 0f, .2f);
                        prev = next;
                    }
                    if (pass.NativeExit) continue;
                    var step = RoadCurveGeometry.Step(outgoing);
                    for (int after = 0; after < 4; after++)
                    {
                        if (!city.RoadCurves.TryEndPass(cx + (int)step.X, cz + (int)step.Z, outgoing, after, outer,
                            out var following) || following.NativeEnter) continue;
                        Assert.InRange((following.Sample(0f, out _) - pass.Sample(1f, out _)).Length, 0f, .0005f);
                        shared++;
                    }
                }
            }
            Assert.NotNull(join);
            Assert.True(passes > 0, "No vehicle passes over the join");
            Assert.True(shared > 0, "No shared tile edge checked");
            for (int i = 0; i <= 20; i++)
            {
                var expected = preview.Section(i / 20f);
                var actual = join.Section(i / 20f);
                Assert.InRange((expected.Center - actual.Center).Length, 0f, .0005f);
                Assert.Equal(expected.Shoulder, actual.Shoulder, 4);
            }
            return legacy;
        }
    }
}
