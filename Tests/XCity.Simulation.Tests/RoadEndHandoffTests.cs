using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    // Remaining PR #182 cases: two cars at the lane drop, joins close together, a building in the
    // bend, redrawing a road after it is built, and curbs folding over each other far apart.
    [Collection("WorldMap")]
    public class RoadEndHandoffTests
    {
        [Theory]
        [InlineData(0f)]
        [InlineData(.01f)]
        [InlineData(.1f)]
        [InlineData(-.1f)]
        [InlineData(.3f)]
        [InlineData(-.45f)]
        public void TwoCarsReachingTheTaperTogetherFunnelOneAtATime(float outerAhead)
        {
            var origin = new RoadPoint(20, 20);
            Assert.True(RoadEndJoin.TryCreate(Arm(origin, new RoadPoint(-16, 0)), true, true,
                Arm(origin, new RoadPoint(16, 0)), true, false, out var join, out _));
            const float clearance = .5f, speed = .02f;
            float length = join.TrimA + join.TrimB;
            var cars = new[]
            {
                new Car(new RoadEndPass(join, -join.TrimA, join.TrimB, false, false, false), 1, Math.Max(0f, -outerAhead)),
                new Car(new RoadEndPass(join, -join.TrimA, join.TrimB, true, false, false), 2, Math.Max(0f, outerAhead)),
            };
            Assert.True(cars[0].Pass.Merging && cars[1].Pass.Merging);
            int firstOut = -1;
            for (int step = 0; step < 5000 && cars.Any(c => c.Travelled < length + 1.5f); step++)
            {
                bool[] yields = new bool[2];
                for (int i = 0; i < 2; i++)
                {
                    var me = cars[i];
                    var other = cars[1 - i];
                    yields[i] = RoadEndMergeRules.Yields(me.Remaining(length), me.Pass.Outer, me.Committed(length), me.Id,
                        other.Remaining(length), other.Pass.Outer, other.Committed(length), other.Id, clearance);
                }
                Assert.False(yields[0] && yields[1], $"Both cars stopped at step {step}");
                for (int i = 0; i < 2; i++)
                    if (!yields[i]) cars[i].Travelled += speed;
                for (int i = 0; i < 2; i++)
                    if (firstOut < 0 && cars[i].Travelled >= length) firstOut = i;
                // Past the start of the single lane the two cars keep a car length apart.
                float ra = cars[0].Remaining(length), rb = cars[1].Remaining(length);
                if (ra < .05f && rb < .05f)
                    Assert.True(Math.Abs(ra - rb) >= clearance - speed - .0001f,
                        $"Cars side by side in the single lane: {ra} vs {rb}");
            }
            Assert.All(cars, c => Assert.True(c.Travelled >= length + 1.5f, "A car never got through the taper"));
            // Side by side, the inner lane goes first; a car clearly ahead keeps its place.
            int expected = outerAhead > RoadEndMergeRules.TieTolerance ? 1 : 0;
            Assert.Equal(expected, firstOut);
        }

        [Fact]
        public void TwoCarsWideningTwoToFourNeverWaitAndSplitIntoTheirLanes()
        {
            var origin = new RoadPoint(20, 20);
            Assert.True(RoadEndJoin.TryCreate(Arm(origin, new RoadPoint(-16, 0)), true, true,
                Arm(origin, new RoadPoint(16, 0)), true, false, out var join, out _));
            var inner = new RoadEndPass(join, join.TrimB, -join.TrimA, false, false, false);
            var outer = new RoadEndPass(join, join.TrimB, -join.TrimA, true, false, false);
            // VehicleSystem.YieldsAtLaneDrop only stops merging passes, so no car waits here.
            Assert.False(inner.Merging || outer.Merging);
            Assert.Equal(inner.Lateral(0f), outer.Lateral(0f), 4);
            Assert.True(outer.Lateral(1f) - inner.Lateral(1f) > .3f, "The two lanes did not open up");
            for (int i = 0; i <= 20; i++)
                Assert.True(outer.Lateral(i / 20f) >= inner.Lateral(i / 20f) - .00001f, "Lanes cross while widening");
        }

        [Fact]
        public void TwoJoinsOnAShortRoadAreRejectedAtTheSharedTile()
        {
            var (x, z) = EconomyTests.FindLand(40, 12);
            var knot = new RoadPoint(x + 12.5f, z + 5.4f);
            foreach (float length in new[] { 1.5f, 9f })
            {
                var city = new CitySimulation();
                var far = knot + new RoadPoint(length, 0);
                Assert.True(city.TryBuildSliderRoad(HighwayGeometry.AvenueCenterline(
                    RoadSegment.FromBend(knot - new RoadPoint(9, 0), knot, RoadType.Avenue, 0f), true)));
                Assert.True(city.TryBuildSliderRoad(HighwayGeometry.AvenueCenterline(
                    RoadSegment.FromBend(far + new RoadPoint(9, 0), far, RoadType.Avenue, 0f), true)));
                var street = RoadSegment.FromBend(knot, far, RoadType.Street, 0f);
                bool quoted = city.RoadCurves.QuoteEndJoins(street, out var first, out var last, out _, out var issue);
                Assert.NotNull(first);
                Assert.NotNull(last);
                var a = first.MakeTiles();
                var b = last.MakeTiles();
                if (length < 3f)
                {
                    Assert.False(quoted, "Two joins that rebuild the same tile were accepted");
                    int key = CitySimulation.CellIndex((int)MathF.Floor(issue.X), (int)MathF.Floor(issue.Z));
                    Assert.True(a.ContainsKey(key) && b.ContainsKey(key), "The preview marks a tile neither join shares");
                    Assert.False(city.TryBuildSliderRoad(street));
                    continue;
                }
                Assert.True(quoted);
                Assert.Empty(a.Keys.Intersect(b.Keys));
                Assert.True(city.TryBuildSliderRoad(street));
                Assert.True(city.RoadCurves.TryEndTile((int)knot.X, (int)knot.Z, out var start));
                Assert.True(city.RoadCurves.TryEndTile((int)far.X, (int)far.Z, out var end));
                Assert.NotSame(start.Join, end.Join);
                Assert.True(city.TryUndoBuild());
                Assert.False(city.RoadCurves.TryEndTile((int)knot.X, (int)knot.Z, out _));
                Assert.False(city.RoadCurves.TryEndTile((int)far.X, (int)far.Z, out _));
            }
        }

        [Fact]
        public void BuildingInTheBendBlocksTheJoinAndThePreviewMarksItsTile()
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(30, 16);
            var knot = new RoadPoint(x + 12.5f, z + 8.4f);
            Assert.True(city.TryBuildSliderRoad(HighwayGeometry.AvenueCenterline(
                RoadSegment.FromBend(knot - new RoadPoint(9, 0), knot, RoadType.Avenue, 0f), true)));
            float r = 60f * MathF.PI / 180f;
            var street = RoadSegment.FromBend(knot, knot + new RoadPoint(MathF.Cos(r), MathF.Sin(r)) * 9f, RoadType.Street, 0f);
            Assert.True(city.RoadCurves.QuoteEndJoins(street, out var a, out var b, out _, out _));
            var join = a ?? b;
            Assert.NotNull(join);
            // Put a building on the empty land the join would pave, nearest the middle of the bend first.
            var belly = join.Section(.5f).Center;
            int placed = -1;
            foreach (int key in join.MakeTiles().Keys.OrderBy(k => (Center(k) - belly).LengthSquared))
            {
                int cx = key / CitySimulation.GridSize, cz = key % CitySimulation.GridSize;
                if (city.GetCell(cx, cz).Type != CellType.Empty) continue;
                if (city.TrySetCell(cx, cz, CellType.Residential) && city.GetCell(cx, cz).Type != CellType.Empty)
                {
                    placed = key;
                    break;
                }
            }
            Assert.True(placed >= 0, "No empty join tile could take a building");

            Assert.False(city.RoadCurves.QuoteEndJoins(street, out _, out _, out _, out var issue));
            Assert.Equal(placed, CitySimulation.CellIndex((int)MathF.Floor(issue.X), (int)MathF.Floor(issue.Z)));
            Assert.False(city.TryBuildSliderRoad(street));

            Assert.True(city.TrySetCell(placed / CitySimulation.GridSize, placed % CitySimulation.GridSize, CellType.Empty));
            Assert.True(city.RoadCurves.QuoteEndJoins(street, out _, out _, out _, out _));
        }

        [Fact]
        public void RedrawingTheRoadAfterBuildReplacesTheWholeSurface()
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(30, 16);
            var knot = new RoadPoint(x + 12.5f, z + 8.4f);
            Assert.True(city.TryBuildSliderRoad(HighwayGeometry.AvenueCenterline(
                RoadSegment.FromBend(knot - new RoadPoint(9, 0), knot, RoadType.Avenue, 0f), true)));
            RoadPoint[] previous = null;
            foreach (float degrees in new[] { 30f, -55f, 0f })
            {
                float r = degrees * MathF.PI / 180f;
                var street = RoadSegment.FromBend(knot, knot + new RoadPoint(MathF.Cos(r), MathF.Sin(r)) * 9f, RoadType.Street, 0f);
                Assert.True(city.RoadCurves.QuoteEndJoins(street, out var a, out var b, out _, out _));
                var preview = a ?? b;
                Assert.NotNull(preview);
                Assert.True(city.TryBuildSliderRoad(street), $"Build failed at {degrees} degrees");
                var expected = new HashSet<int>(preview.MakeTiles().Keys);
                var built = EndTiles(city, x, z);
                Assert.True(expected.SetEquals(built), $"Built end tiles differ from the preview at {degrees} degrees");
                // The taper tiles can coincide between angles; the stored surface itself must follow the new road.
                var shape = Shape(preview);
                foreach (int key in built)
                {
                    Assert.True(city.RoadCurves.TryEndTile(key / CitySimulation.GridSize, key % CitySimulation.GridSize, out var tile));
                    Assert.True(Distance(Shape(tile.Join), shape) < 1e-3f, $"A stored end tile keeps another surface at {degrees} degrees");
                }
                if (previous != null) Assert.True(Distance(previous, shape) > .05f, "The surface did not change with the road");
                previous = shape;
                Assert.True(city.TryUndoBuild());
                Assert.Empty(EndTiles(city, x, z));
            }
        }

        [Fact]
        public void CurbCrossingFarApartIsDetected()
        {
            // A figure eight crosses itself between samples that are far apart; every step still moves on.
            var loop = Enumerable.Range(0, 65).Select(i =>
            {
                float t = (i + .5f) / 64f * MathF.PI * 2f;
                return new RoadPoint(MathF.Sin(t) * 3f, MathF.Sin(t) * MathF.Cos(t) * 2f);
            }).ToArray();
            Assert.True(RoadEndJoin.PolylinesCross(loop, loop, true));
            var arc = Enumerable.Range(0, 33).Select(i =>
            {
                float t = i / 32f * MathF.PI * .8f;
                return new RoadPoint(MathF.Cos(t) * 2f, MathF.Sin(t) * 2f);
            }).ToArray();
            Assert.False(RoadEndJoin.PolylinesCross(arc, arc, true));
            var inner = arc.Select(p => p * .5f).ToArray();
            Assert.False(RoadEndJoin.PolylinesCross(inner, arc, false));

            var origin = new RoadPoint(60, 60);
            foreach (bool wideA in new[] { false, true })
            foreach (int sign in new[] { -1, 1 })
            for (int degrees = 0; degrees <= 175; degrees += 5)
            {
                float radians = sign * degrees * MathF.PI / 180f;
                var a = Arm(origin, new RoadPoint(-48, 0));
                var b = Arm(origin, new RoadPoint(MathF.Cos(radians), MathF.Sin(radians)) * 48);
                if (!RoadEndJoin.TryCreate(a, true, wideA, b, true, false, out var join, out _)) continue;
                Assert.False(join.CurbsCross(), $"Accepted a join whose curbs cross at {degrees} degrees");
            }
        }

        private static RoadPoint[] Shape(RoadEndJoin join) => new[]
        {
            join.Section(0f).Forward, join.Section(.5f).Center, join.Section(.5f).Forward, join.Section(1f).Forward,
        };

        private static float Distance(RoadPoint[] a, RoadPoint[] b)
        {
            float worst = 0f;
            for (int i = 0; i < a.Length; i++) worst = MathF.Max(worst, (a[i] - b[i]).Length);
            return worst;
        }

        private static HashSet<int> EndTiles(CitySimulation city, int x, int z)
        {
            var tiles = new HashSet<int>();
            for (int cx = x - 4; cx < x + 34; cx++)
            for (int cz = z - 4; cz < z + 20; cz++)
                if (city.RoadCurves.TryEndTile(cx, cz, out _)) tiles.Add(CitySimulation.CellIndex(cx, cz));
            return tiles;
        }

        private static RoadPoint Center(int key) =>
            new RoadPoint(key / CitySimulation.GridSize + .5f, key % CitySimulation.GridSize + .5f);

        private static RoadArc Arm(RoadPoint origin, RoadPoint direction, float bend = 0) =>
            new RoadArc(RoadSegment.FromBend(origin, origin + direction, RoadType.Street, bend));

        private sealed class Car
        {
            internal readonly RoadEndPass Pass;
            internal readonly int Id;
            internal float Travelled;

            internal Car(RoadEndPass pass, int id, float travelled)
            {
                Pass = pass; Id = id; Travelled = travelled;
            }

            private float T(float length) => Math.Min(1f, Travelled / length);

            // Beyond the narrow end the car runs on along the street, so the distance goes negative.
            internal float Remaining(float length) => Pass.Remaining(T(length)) - Math.Max(0f, Travelled - length);
            internal bool Committed(float length) => Pass.Committed(T(length));
        }
    }
}
