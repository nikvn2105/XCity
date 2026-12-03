using System;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public class RoadEndJoinTests
    {
        [Fact]
        public void TapersOnWideSideAndBothLanesArriveAtSameLane()
        {
            var origin = new RoadPoint(20, 20);
            var wide = Arm(origin, new RoadPoint(-16, 0));
            var street = Arm(origin, new RoadPoint(16, 0));
            Assert.True(RoadEndJoin.TryCreate(wide, true, true, street, true, false, out var join, out _));
            Assert.Equal(0f, join.TrimB);
            Assert.Equal(origin, join.Section(1).Center);
            float previous = 2f;
            for (int i = 0; i <= 100; i++)
            {
                var s = join.Section(i / 100f);
                Assert.Equal(origin.Z, s.Center.Z, 4);
                Assert.InRange(s.Shoulder, RoadCatalog.StreetShoulder - .00001f, previous + .00001f);
                Assert.True(s.Lane(true) <= s.Asphalt && s.Lane(false) > 0);
                previous = s.Shoulder;
            }
            Assert.Equal(join.Section(1).Lane(false), join.Section(1).Lane(true));
        }

        [Fact]
        public void AngleSweepFitsBothCurbsOrReportsInsufficientSpace()
        {
            var origin = new RoadPoint(60, 60);
            foreach (float bend in new[] { 0f, 1f })
            foreach (int sign in new[] { -1, 1 })
            for (int i = 0; i < 360; i++)
            {
                float degrees = i * .5f;
                float radians = sign * degrees * MathF.PI / 180f;
                var a = Arm(origin, new RoadPoint(-48, 0), bend);
                var b = Arm(origin, new RoadPoint(MathF.Cos(radians), MathF.Sin(radians)) * 48, -bend);
                if (!RoadEndJoin.TryCreate(a, true, true, b, true, false, out var join, out float missing))
                {
                    Assert.True(degrees > 130 && missing > 0, $"Rejected {degrees} degrees, bend {bend}");
                    continue;
                }
                var previous = join.Section(0);
                for (int step = 1; step <= 80; step++)
                {
                    var s = join.Section(step / 80f);
                    foreach (int side in new[] { -1, 1 })
                        Assert.True(RoadPoint.Dot(s.At(side * s.Shoulder) - previous.At(side * previous.Shoulder),
                            previous.Forward + s.Forward) > 0, $"Fold at {degrees} degrees");
                    previous = s;
                }
            }
        }

        [Theory]
        [InlineData(false, 0f)]
        [InlineData(true, 0f)]
        [InlineData(false, 1.25f)]
        [InlineData(true, 1.25f)]
        public void PreviewMatchesBuiltSurfaceAndSurvivesReload(bool wideFirst, float bend)
        {
            var city = new CitySimulation();
            var (x,z) = EconomyTests.FindLand(25,12);
            var knot = new RoadPoint(x+12.5f,z+5.4f);
            var wide = HighwayGeometry.AvenueCenterline(RoadSegment.FromBend(knot-new RoadPoint(9,0),knot,RoadType.Avenue,bend),true);
            var street = RoadSegment.FromBend(knot,knot+new RoadPoint(9,0),RoadType.Street,bend);
            var last = wideFirst ? street : wide;
            Assert.True(city.TryBuildSliderRoad(wideFirst ? wide : street));
            Assert.True(city.RoadCurves.QuoteEndJoins(last,out var a,out var b,out _,out _));
            var preview = a ?? b;
            Assert.NotNull(preview);
            Assert.True(city.TryBuildSliderRoad(last));
            Check(city);
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(),out var restored));
            Check(restored);
            Assert.True(city.TryUndoBuild());
            Assert.False(city.RoadCurves.TryEndTile((int)knot.X,(int)knot.Z,out _));

            void Check(CitySimulation sim)
            {
                Assert.True(sim.RoadCurves.TryEndTile((int)knot.X,(int)knot.Z,out var tile));
                Assert.NotEmpty(tile.Strips);
                for(int i=0;i<=20;i++)
                {
                    float t=i/20f;
                    var expected=preview.Section(t);
                    var actual=tile.Join.Section(tile.Join.WideA == preview.WideA ? t : 1f-t);
                    Assert.InRange((expected.Center-actual.Center).Length,0f,.0001f);
                    Assert.Equal(expected.Shoulder,actual.Shoulder,4);
                }
            }
        }

        [Fact]
        public void MergeRulesLetExactlyOneOfTwoVehiclesGo()
        {
            const float clearance = .5f;
            var remaining = new[] { -.6f, -.1f, 0f, .01f, .2f, .21f, .45f, .8f, 1.6f };
            foreach (float ra in remaining) foreach (float rb in remaining)
            foreach (bool oa in new[] { false, true }) foreach (bool ob in new[] { false, true })
            foreach (bool ca in new[] { false, true }) foreach (bool cb in new[] { false, true })
            foreach (var (ia, ib) in new[] { (1, 2), (2, 1) })
            {
                bool a = RoadEndMergeRules.Yields(ra, oa, ca, ia, rb, ob, cb, ib, clearance);
                bool b = RoadEndMergeRules.Yields(rb, ob, cb, ib, ra, oa, ca, ia, clearance);
                Assert.False(a && b, $"Deadlock {ra} {rb}");
                bool close = Math.Abs(ra - rb) < clearance && ra >= -clearance && rb >= -clearance;
                if (close) Assert.True(a || b, $"Collision {ra}/{oa}/{ca} vs {rb}/{ob}/{cb}");
            }
            // Arriving side by side: the inner lane keeps going and the outer lane gives way.
            Assert.True(RoadEndMergeRules.Yields(.4f, true, false, 1, .4f, false, false, 2, clearance));
            Assert.False(RoadEndMergeRules.Yields(.4f, false, false, 2, .4f, true, false, 1, clearance));
            // A car already squeezed into the single lane is never stopped beside another.
            Assert.False(RoadEndMergeRules.Yields(.3f, true, true, 9, .1f, false, false, 1, clearance));
        }

        [Fact]
        public void LaneDropFunnelsBothLanesAndReverseKeepsTheLane()
        {
            var origin = new RoadPoint(20, 20);
            Assert.True(RoadEndJoin.TryCreate(Arm(origin, new RoadPoint(-16, 0)), true, true,
                Arm(origin, new RoadPoint(16, 0)), true, false, out var join, out _));
            foreach (bool outer in new[] { false, true })
            {
                var merge = new RoadEndPass(join, -join.TrimA, join.TrimB, outer, false, false);
                var widen = new RoadEndPass(join, join.TrimB, -join.TrimA, outer, false, false);
                Assert.True(merge.Merging && !merge.Widening);
                Assert.True(widen.Widening && !widen.Merging);
                Assert.Equal(outer, widen.Outer);
                Assert.Equal(RoadEndPass.StreetLane, merge.Lateral(1f), 4);
                Assert.Equal(RoadEndPass.StreetLane, widen.Lateral(0f), 4);
                Assert.Equal(join.Sample(-join.TrimA).Lane(outer), merge.Lateral(0f), 4);
                Assert.Equal(join.Sample(-join.TrimA).Lane(outer), widen.Lateral(1f), 4);
                Assert.True(merge.Remaining(0f) > 0f && Math.Abs(merge.Remaining(1f)) < .0001f);
                // The reverse pass opens toward the lane the car already holds; it never crosses over.
                float previous = widen.Lateral(0f);
                for (int i = 1; i <= 40; i++)
                {
                    float lateral = widen.Lateral(i / 40f);
                    Assert.True(lateral >= previous - .00001f);
                    previous = lateral;
                }
                // Driving on the right: the reverse pass stays on its own side of the centreline.
                var mid = widen.Sample(.5f, out var forward);
                var section = join.Sample(widen.Station(.5f));
                Assert.True(RoadPoint.Dot(mid - section.Center, forward.Right) > 0f);
            }
        }

        [Fact]
        public void VehiclePathIsEvenAndSmoothAtEveryAngle()
        {
            var origin = new RoadPoint(60, 60);
            foreach (bool wideA in new[] { false, true })
            foreach (int sign in new[] { -1, 1 })
            for (int degrees = 0; degrees <= 130; degrees++)
            {
                float radians = sign * degrees * MathF.PI / 180f;
                var a = Arm(origin, new RoadPoint(-48, 0));
                var b = Arm(origin, new RoadPoint(MathF.Cos(radians), MathF.Sin(radians)) * 48);
                Assert.True(RoadEndJoin.TryCreate(a, true, wideA, b, true, false, out var join, out _), $"{degrees}");
                foreach (bool outer in new[] { false, true })
                foreach (bool forward in new[] { false, true })
                {
                    var pass = forward ? new RoadEndPass(join, -join.TrimA, join.TrimB, outer, false, false)
                        : new RoadEndPass(join, join.TrimB, -join.TrimA, outer, false, false);
                    const int count = 96;
                    var prev = pass.Sample(0f, out var prevForward);
                    float shortest = float.MaxValue, longest = 0f;
                    for (int i = 1; i <= count; i++)
                    {
                        var next = pass.Sample(i / (float)count, out var nextForward);
                        var step = next - prev;
                        Assert.True(RoadPoint.Dot(step, prevForward + nextForward) > 0f,
                            $"Backwards at {degrees} deg wide {wideA} outer {outer} forward {forward}");
                        Assert.True(RoadPoint.Dot(prevForward, nextForward) > MathF.Cos(12f * MathF.PI / 180f),
                            $"Kink at {degrees} deg");
                        shortest = Math.Min(shortest, step.Length);
                        longest = Math.Max(longest, step.Length);
                        prev = next; prevForward = nextForward;
                    }
                    Assert.True(longest < shortest * 3.2f, $"Uneven speed {longest / shortest} at {degrees} deg");
                }
            }
        }

        [Theory]
        [InlineData(false, 0f)]
        [InlineData(true, 0f)]
        [InlineData(false, 1.25f)]
        [InlineData(true, -1.25f)]
        public void BuiltJoinPassesMeetAtEveryTileEdge(bool wideFirst, float bend)
        {
            var city = new CitySimulation();
            var (x,z) = EconomyTests.FindLand(25,12);
            var knot = new RoadPoint(x+12.5f,z+5.4f);
            var wide = HighwayGeometry.AvenueCenterline(RoadSegment.FromBend(knot-new RoadPoint(9,0),knot,RoadType.Avenue,bend),true);
            var street = RoadSegment.FromBend(knot,knot+new RoadPoint(9,0),RoadType.Street,bend);
            Assert.True(city.TryBuildSliderRoad(wideFirst ? wide : street));
            Assert.True(city.TryBuildSliderRoad(wideFirst ? street : wide));
            int passes = 0, shared = 0;
            for (int cx = x; cx < x + 25; cx++)
            for (int cz = z; cz < z + 12; cz++)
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
                int nx = cx + (int)step.X, nz = cz + (int)step.Z;
                for (int after = 0; after < 4; after++)
                {
                    if (!city.RoadCurves.TryEndPass(nx, nz, outgoing, after, outer, out var next) || next.NativeEnter) continue;
                    Assert.InRange((next.Sample(0f, out _) - pass.Sample(1f, out _)).Length, 0f, .0005f);
                    shared++;
                }
            }
            Assert.True(passes > 0, "No vehicle passes over the join");
            Assert.True(shared > 0, "No shared tile edge checked");
        }

        private static RoadArc Arm(RoadPoint origin, RoadPoint direction, float bend = 0) =>
            new RoadArc(RoadSegment.FromBend(origin, origin + direction, RoadType.Street, bend));
    }
}
