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

        private static RoadArc Arm(RoadPoint origin, RoadPoint direction, float bend = 0) =>
            new RoadArc(RoadSegment.FromBend(origin, origin + direction, RoadType.Street, bend));
    }
}
