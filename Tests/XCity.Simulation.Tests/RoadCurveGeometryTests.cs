using System;
using Xunit;
using Xunit.Abstractions;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class RoadCurveGeometryTests
    {
        private readonly ITestOutputHelper _output;

        public RoadCurveGeometryTests(ITestOutputHelper output) => _output = output;

        [Fact]
        public void EqualArcStepsProduceNearlyEqualDistanceEvenWithUnevenControlPoint()
        {
            var arc = new RoadArc(new RoadSegment(1.5f, 2.5f, 1.8f, 2.5f, 10.5f, 9.5f, RoadType.Street));
            float step = arc.Length / 32;
            RoadPoint previous = arc.Sample(0f, out _);
            for (int i = 1; i <= 32; i++)
            {
                RoadPoint point = arc.Sample(i * step, out RoadPoint tangent);
                Assert.InRange((point - previous).Length, step * 0.97f, step * 1.03f);
                Assert.InRange(tangent.Length, 0.999f, 1.001f);
                previous = point;
            }
            Assert.InRange((previous - new RoadPoint(10.5f, 9.5f)).Length, 0f, 0.0001f);
        }

        [Fact]
        public void JunctionMouthUsesTheSharedEdgeForBothDirectionsAndLaneOffsets()
        {
            var arc = new RoadArc(new RoadSegment(1.5f, 2.5f, 4.5f, 2.5f, 6.5f, 7.5f, RoadType.Avenue));
            var previous = new RoadPoint(1.5f, 2.5f);
            var center = new RoadPoint(2.5f, 2.5f);
            var next = new RoadPoint(2.5f, 3.5f);
            var span = new RoadCurveCell(arc, center, previous, next, true, true, 0.42f, 1.19f);

            AssertMouth(span.Sample(0f, 0.29f, true, true, startSide: 0.17f), 2f, 2.33f);
            AssertMouth(span.Sample(1f, -0.29f, true, true, endSide: -0.17f), 2.33f, 3f);

            static void AssertMouth(RoadPoint point, float x, float z)
            {
                Assert.Equal(x, point.X, 5);
                Assert.Equal(z, point.Z, 5);
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void FreeStreetIntersectionKeepsItsAuthoredAsphaltAndCurb(bool reverseBranch, bool crossing)
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(30, 20);
            var a = new RoadPoint(x + 2.2f, z + 4.7f);
            var b = new RoadPoint(x + 24.8f, z + 12.1f);
            var axis = (b - a).Unit;
            var meet = a + (b - a) * .61f;
            var far = new RoadPoint(x + 23.2f, z + 17.3f);
            var end = crossing ? meet - (far - meet) * .65f : meet;
            Assert.True(city.TryBuildSliderRoad(RoadSegment.FromBend(a, b, RoadType.Street, 0f)));
            Assert.True(city.TryBuildSliderRoad(RoadSegment.FromBend(reverseBranch ? end : far,
                reverseBranch ? far : end, RoadType.Street, crossing ? 0f : reverseBranch ? -1f : 1f)));
            Verify(city);
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var restored));
            Verify(restored);
            Assert.True(city.TryUndoBuild());
            Assert.False(city.RoadCurves.TryGetStreetSurface((int)meet.X, (int)meet.Z, out _));

            void Verify(CitySimulation sim)
            {
                var geometry = sim.RoadCurves;
                Assert.True(geometry.TryGetStreetSurface((int)meet.X, (int)meet.Z, out _));
                // Also cover the raster contacts farther down the street, visible in the Unity capture.
                for (int tx = x; tx < x + 30; tx++)
                for (int tz = z; tz < z + 20; tz++)
                    if (geometry.IsJunction(tx, tz)) Assert.True(geometry.TryGetStreetSurface(tx, tz, out _));
                for (int i = -10; i <= 10; i++)
                {
                    RoadPoint p = meet + axis * (i * .113f + .007f);
                    AssertSurface(p + axis.Right * .31f, StreetLayer.Asphalt);
                    AssertSurface(p - axis.Right * .31f, StreetLayer.Asphalt);
                    if (!crossing)
                    {
                        AssertSurface(p + axis.Right * .39f, StreetLayer.Curb);
                        AssertSurface(p + axis.Right * .49f, null);
                    }
                }

                void AssertSurface(RoadPoint point, StreetLayer? expected)
                {
                    var hits = new System.Collections.Generic.List<StreetLayer>();
                    for (int tx = (int)point.X - 2; tx <= (int)point.X + 2; tx++)
                    for (int tz = (int)point.Z - 2; tz <= (int)point.Z + 2; tz++)
                    {
                        if (!geometry.TryGetStreetSurface(tx, tz, out var faces)) continue;
                        foreach (var face in faces)
                            if ((face.Layer == StreetLayer.Asphalt || face.Layer == StreetLayer.Curb) &&
                                RoadRibbonClip.Contains(face.Points, point)) hits.Add(face.Layer);
                    }
                    if (expected.HasValue) Assert.Equal(expected.Value, Assert.Single(hits));
                    else Assert.Empty(hits);
                }
            }
        }

        [Theory]
        [InlineData(0, 1)]
        [InlineData(1, 0)]
        [InlineData(2, 0)]
        [InlineData(0, 2)]
        [InlineData(1, 2)]
        [InlineData(2, 1)]
        public void RoutedJunctionLanesStayOnTheRoadAcrossRasterShortcuts(int from, int to)
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(30, 20);
            var ends = new[] { new RoadPoint(x + 2.2f, z + 4.7f), new RoadPoint(x + 24.8f, z + 12.1f),
                new RoadPoint(x + 23.2f, z + 17.3f) };
            var road = RoadSegment.FromBend(ends[0], ends[1], RoadType.Street, 0f);
            var main = new RoadArc(road);
            var meet = main.Sample(main.Length * .61f, out _);
            var turn = RoadSegment.FromBend(ends[2], meet, RoadType.Street, 1f);
            var branch = new RoadArc(turn);
            Assert.True(city.TryBuildSliderRoad(road));
            Assert.True(city.TryBuildSliderRoad(turn));
            var route = new System.Collections.Generic.List<int>();
            int cx = (int)ends[from].X, cz = (int)ends[from].Z;
            Assert.True(city.Roads.TryFindPath(cx, cz, (int)ends[to].X, (int)ends[to].Z, route));
            int checkedCells = 0;
            RoadPoint? previous = null;
            var lane = new RoutedStreetLane();
            for (int i = 0; i < route.Count; i++)
            {
                if (i > 0 && city.RoadCurves.IsJunction(cx, cz))
                {
                    Assert.True(city.RoadCurves.TryStreetPass(cx, cz, route[i - 1], route[i], out var pass));
                    if (previous.HasValue) Assert.InRange((previous.Value - pass.Sample(0f, .17f)).Length, 0f, .001f);
                    for (int sample = 0; sample <= 32; sample++)
                    {
                        float t = sample / 32f;
                        Assert.InRange(Distance(pass.Sample(t, .17f)), 0f, RoadCatalog.StreetHalfWidth);
                        Assert.InRange(Distance(pass.Sample(t, .39f)), 0f, RoadCatalog.StreetShoulder);
                    }
                    previous = pass.Sample(1f, .17f);
                    checkedCells++;
                }
                else previous = null;
                if (from < 2 && to < 2 && i > 0 && city.RoadCurves.HasStreetSurface(cx, cz))
                {
                    Assert.True(city.RoadCurves.TryThroughLane(cx, cz, route[i - 1], route[i], route, i, ref lane, out var through));
                    var delta = through.Sample(1f, .39f) - through.Sample(0f, .39f);
                    Assert.True(RoadPoint.Dot(delta, ends[to] - ends[from]) > 0f);
                }
                var dir = RoadCurveGeometry.Step(route[i]);
                cx += (int)dir.X;
                cz += (int)dir.Z;
            }
            Assert.True(checkedCells > 0);

            float Distance(RoadPoint p) => System.Math.Min((main.Sample(main.ClosestDistance(p), out _) - p).Length,
                (branch.Sample(branch.ClosestDistance(p), out _) - p).Length);
        }

        [Theory]
        [InlineData(0.335f, 0.335f)]
        [InlineData(0.445f, 0.5f)]
        [InlineData(-0.445f, -0.5f)]
        public void ShortCurveApproachTurnsGraduallyFromTheStraightJunctionEdge(float side, float mouthSide)
        {
            // First curved slice outside the T-junction. The raster path turns south
            // in this cell, so the entry alignment is compressed into a short span.
            var arc = new RoadArc(new RoadSegment(255.5f, 244.5f, 261.5f, 242.5f, 257.5f, 238.5f, RoadType.Street));
            var previous = new RoadPoint(255.5f, 244.5f);
            var center = new RoadPoint(256.5f, 244.5f);
            var next = new RoadPoint(256.5f, 243.5f);
            var span = new RoadCurveCell(arc, center, previous, next, true, true,
                arc.ClosestDistance(RoadArc.Edge(previous, center)), arc.ClosestDistance(RoadArc.Edge(center, next)));

            int steps = span.RibbonSteps(true);
            RoadPoint last = span.Sample(0f, side, true, false, startSide: mouthSide);
            RoadPoint direction = center - previous;
            for (int i = 1; i <= steps; i++)
            {
                RoadPoint point = span.Sample(i / (float)steps, side, true, false, startSide: mouthSide);
                RoadPoint nextDirection = (point - last).Unit;
                Assert.True(RoadPoint.Dot(direction, nextDirection) >= Math.Cos(Math.PI / 10),
                    $"Road edge turns more than 18 degrees at ribbon section {i} of {steps}.");
                direction = nextDirection;
                last = point;
            }

            Assert.InRange((last - span.Sample(1f, side, false, false)).Length, 0f, 0.00001f);
        }

        [Fact]
        public void OffGridStreetElbowKeepsBothApproachesStraight()
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(14, 14);
            float elbowX = x + 8.36f, elbowZ = z + 5.62f;
            var elbow = new RoadPoint(elbowX, elbowZ);
            Assert.True(city.TryBuildSliderRoad(RoadSegment.FromBend(
                new RoadPoint(x + 2.5f, elbowZ), elbow, RoadType.Street, 0f)));
            Assert.True(city.TryBuildSliderRoad(RoadSegment.FromBend(
                elbow, new RoadPoint(elbowX, z + 11.5f), RoadType.Street, 0f)));

            VerifyApproaches(city.RoadCurves);
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var restored));
            VerifyApproaches(restored.RoadCurves);

            void VerifyApproaches(RoadCurveGeometry geometry)
            {
                Assert.True(geometry.IsJunction(x + 8, z + 5));
                Assert.True(geometry.TryGet(x + 7, z + 5, out var west));
                Assert.True(geometry.TryGet(x + 8, z + 6, out var north));
                Assert.False(geometry.IsJunction(x + 7, z + 5));
                Assert.False(geometry.IsJunction(x + 8, z + 6));
                var tile = new RoadPoint(x + 8.5f, z + 5.5f);
                var intersection = tile + geometry.JunctionApproachShift(x + 8, z + 5, -1, 0) +
                    geometry.JunctionApproachShift(x + 8, z + 5, 0, 1);
                Assert.InRange((intersection - elbow).Length, 0f, .001f);

                for (int i = 0; i <= 12; i++)
                {
                    float t = i / 12f;
                    foreach (float side in new[] { -RoadCatalog.StreetHalfWidth, 0f, RoadCatalog.StreetHalfWidth })
                    {
                        Assert.InRange(west.Sample(t, side, false, true).Z - (elbowZ - side), -0.001f, 0.001f);
                        Assert.InRange(north.Sample(t, side, true, false).X - (elbowX + side), -0.001f, 0.001f);
                    }
                }
            }
        }

        [Theory]
        [InlineData(.5f, .5f)]
        [InlineData(.36f, .62f)]
        [InlineData(.335f, .335f)]
        public void RoundedBendFitsItsTileAndRetainsFullWidthAtBothMouths(float x, float z)
        {
            var bend = new RoadBend(new RoadPoint(.5f, .5f), new RoadPoint(x, z),
                new RoadPoint(-1f, 0f), new RoadPoint(0f, 1f));
            const float half = RoadCatalog.StreetHalfWidth;
            float outside = bend.Radius + half, inside = bend.Radius - half;
            Assert.Equal(2f * half, (bend.Point(0f, 1f, outside, outside) -
                bend.Point(0f, 1f, inside, inside)).Length, 5);
            Assert.Equal(2f * half, (bend.Point(1f, 0f, outside, outside) -
                bend.Point(1f, 0f, inside, inside)).Length, 5);
            for (int i = 0; i <= 20; i++)
            {
                float angle = i / 20f * (MathF.PI * .5f);
                RoadPoint edge = bend.Point(MathF.Sin(angle), MathF.Cos(angle), outside, outside);
                Assert.InRange(edge.X, -.0001f, 1.0001f);
                Assert.InRange(edge.Z, -.0001f, 1.0001f);
            }
        }

        [Fact]
        public void RoundedCapRetainsWidthAtTheShaftAndStaysWithinTheSetback()
        {
            var center = new RoadPoint(.5f, .5f);
            var outward = new RoadPoint(1f, 0f);
            const float half = RoadCatalog.StreetHalfWidth;
            const float depth = .26f;
            Assert.Equal(.5f - half, RoadBend.CapPoint(center, outward, 0f, 1f, half, depth).Z, 5);
            Assert.Equal(.5f + half, RoadBend.CapPoint(center, outward, 0f, -1f, half, depth).Z, 5);
            RoadPoint nose = RoadBend.CapPoint(center, outward, 1f, 0f, half, depth);
            Assert.Equal(.5f + depth, nose.X, 5);
            Assert.Equal(.5f, nose.Z, 5);
        }

        [Fact]
        public void ClosingTriangleDoesNotTurnItsDiagonalApproachIntoExtraJunctions()
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(24, 24);
            var a = new RoadPoint(x + 2.4f, z + 2.4f);
            var b = new RoadPoint(x + 18.4f, z + 2.4f);
            var c = new RoadPoint(x + 18.4f, z + 18.4f);
            Assert.True(city.TryBuildSliderRoad(Side(a, b)));
            Assert.True(city.TryBuildSliderRoad(Side(b, c)));
            Assert.True(city.RoadCurves.TryProjectRoadCenter(a + new RoadPoint(.16f, .09f), .32f,
                RoadType.Street, false, out var snappedEnd, out _));
            Assert.Equal(a, snappedEnd);
            Assert.True(city.TryBuildSliderRoad(Side(c, snappedEnd)));

            Assert.True(city.RoadCurves.IsJunction(x + 18, z + 18));
            Assert.True(city.RoadCurves.TryGet(x + 17, z + 18, out var approach));
            Assert.True(city.RoadCurves.Join(approach.Previous, approach.HasPrevious));
            Assert.False(city.RoadCurves.IsJunction(x + 17, z + 18));
            Assert.True(city.RoadCurves.TryGetStreetCorner(x + 18, z + 18, out var corner));
            Assert.Equal(c, corner.Point);
            Assert.Same(corner, CornerAt(x + 17, z + 18));
            Assert.True(RoadPoint.Dot(corner.First.Direction, corner.Split) > 0f);
            Assert.True(RoadPoint.Dot(corner.Second.Direction, corner.Split) < 0f);
            Assert.True(RoadPoint.Dot(corner.FirstOutside, corner.Second.Direction) < 0f);
            Assert.True(RoadPoint.Dot(corner.SecondOutside, corner.First.Direction) < 0f);
            Assert.Equal(0f, corner.BendRadius);
            Assert.True(city.RoadCurves.TryGetStreetCorner(x + 18, z + 2, out var squareCorner));
            Assert.Equal(b, squareCorner.Point);
            Assert.Equal(0f, RoadPoint.Dot(squareCorner.First.Direction, squareCorner.Second.Direction), 5);
            Assert.Same(squareCorner, CornerAt(x + 17, z + 2));
            Assert.Same(squareCorner, CornerAt(x + 18, z + 3));
            Assert.True(squareCorner.BendRadius > RoadCatalog.StreetShoulder);
            CheckTangent(squareCorner.First.Direction, squareCorner.FirstOutside, 0f);
            CheckTangent(squareCorner.Second.Direction, squareCorner.SecondOutside, 1f);
            RoadPoint radial = squareCorner.BendOutsideAt(.5f);
            Assert.Equal(1f, radial.Length, 5);
            Assert.Equal(0f, RoadPoint.Dot(radial, squareCorner.Split), 5);
            Assert.Equal(RoadCatalog.StreetShoulder,
                (squareCorner.BendPoint(RoadCatalog.StreetShoulder, radial) - b).Length, 4);
            RoadPoint innerPaving = squareCorner.BendPoint(-RoadCatalog.StreetShoulder, radial);
            RoadPoint innerAsphalt = squareCorner.BendPoint(-RoadCatalog.StreetHalfWidth, radial);
            Assert.Equal(RoadCatalog.StreetShoulder - RoadCatalog.StreetHalfWidth,
                (innerAsphalt - innerPaving).Length, 4);

            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var restored));
            Assert.True(restored.RoadCurves.IsJunction(x + 18, z + 18));
            Assert.False(restored.RoadCurves.IsJunction(x + 17, z + 18));
            Assert.True(restored.RoadCurves.TryGetStreetCorner(x + 18, z + 18, out _));
            Assert.True(restored.RoadCurves.TryGetStreetCorner(x + 18, z + 2, out _));
            Assert.True(restored.TrySetCell(x + 19, z + 18, CellType.Road));
            Assert.False(restored.RoadCurves.TryGetStreetCorner(x + 18, z + 18, out _)); // A real branch keeps the junction.

            static RoadSegment Side(RoadPoint start, RoadPoint end) => RoadSegment.FromBend(start, end, RoadType.Street, 0f);
            StreetCorner CornerAt(int tx, int tz) => city.RoadCurves.TryGetStreetCorner(tx, tz, out var found) ? found : null;

            void CheckTangent(RoadPoint arm, RoadPoint outside, float fraction)
            {
                foreach (float offset in new[] { -RoadCatalog.StreetShoulder, -RoadCatalog.StreetHalfWidth,
                    0f, RoadCatalog.StreetHalfWidth, RoadCatalog.StreetShoulder })
                {
                    RoadPoint bend = squareCorner.BendPoint(offset, squareCorner.BendOutsideAt(fraction));
                    RoadPoint straight = squareCorner.Point + arm * squareCorner.BendStart(offset) + outside * offset;
                    Assert.True((bend - straight).Length < 0.0001f);
                }
            }
        }

        [Fact]
        public void DiagonalRoadStaysAboveEachGroundTriangleOnRoundedTerrain()
        {
            var patch = new TerrainPatch(new TerrainPatch(0f, 1f, 0f, 1f),
                (2f, 0f), (-1f, 0f), (2f, 0f), (-1f, 0f));
            var road = new[] { new RoadPoint(.1f, .2f), new RoadPoint(.7f, .35f),
                new RoadPoint(.6f, .85f), new RoadPoint(0f, .7f) };
            foreach (int divisions in new[] { 2, TerrainPatch.GroundSubdivisions })
            {
                float area = 0f;
                RoadRibbonClip.DrapeOverTile(road, patch, 0, 0, divisions, (a, b, c, ay, by, cy) =>
                {
                    RoadPoint ab = b - a, ac = c - a;
                    area += Math.Abs(ab.X * ac.Z - ab.Z * ac.X) * .5f;
                    RoadPoint midpoint = (a + b + c) / 3f;
                    Assert.Equal(GroundHeight(midpoint, divisions), (ay + by + cy) / 3f, 5);
                });
                Assert.Equal(.315f, area, 5);
            }

            float GroundHeight(RoadPoint point, int divisions)
            {
                int x = (int)(point.X * divisions), z = (int)(point.Z * divisions);
                float sw = patch.Sample(x / (float)divisions, z / (float)divisions);
                float ne = patch.Sample((x + 1f) / divisions, (z + 1f) / divisions);
                float u = point.X * divisions - x, v = point.Z * divisions - z;
                if (u > v)
                    return sw * (1f - u) + ne * v + patch.Sample((x + 1f) / divisions, z / (float)divisions) * (u - v);
                return sw * (1f - v) + ne * u + patch.Sample(x / (float)divisions, (z + 1f) / divisions) * (v - u);
            }
        }

        [Fact]
        public void ClipEndsExactlyOnGridEdge()
        {
            var quad = new[] { new RoadPoint(1.5f, 1.25f), new RoadPoint(2.5f, 1.75f),
                new RoadPoint(2.5f, 2.25f), new RoadPoint(1.5f, 1.75f) };
            var output = new RoadPoint[6];
            int count = RoadRibbonClip.HalfPlane(quad, output, true, 2f, false);
            Assert.Equal(4, count);
            Assert.Equal(2f, output[1].X);
            Assert.Equal(1.5f, output[1].Z);
            Assert.Equal(2f, output[2].X);
            Assert.Equal(2f, output[2].Z);
        }

        [Theory]
        [InlineData(3.5f, 1.5f)]
        [InlineData(3.5f, 5.5f)]
        public void LotFacesAcrossTheClosestTangent(float x, float z)
        {
            var arc = new RoadArc(new RoadSegment(1.5f, 2.5f, 4.5f, 2.5f, 6.5f, 7.5f, RoadType.Street));
            var lot = new RoadPoint(x, z);
            RoadPoint facing = arc.Facing(lot, out float squared);
            RoadPoint onRoad = arc.Sample(arc.ClosestDistance(lot), out RoadPoint tangent);
            Assert.InRange(Math.Abs(RoadPoint.Dot(tangent, facing)), 0f, 0.00001f);
            Assert.True(RoadPoint.Dot(onRoad - lot, facing) > 0f);
            Assert.Equal((onRoad - lot).LengthSquared, squared, 5);
            Assert.InRange(Math.Abs(facing.X), 0.01f, 0.99f);
        }

        [Fact]
        public void MapMeasurementsUseMetersKilometersAndSquareMeters()
        {
            Assert.Equal("20 m", UiText.FormatMapDistance(5f));
            Assert.Equal("996 m", UiText.FormatMapDistance(249f));
            Assert.Equal("1 km", UiText.FormatMapDistance(250f));
            Assert.Equal("64 m²", UiText.DistrictLandCells(4));
            Assert.Contains("$50/16 m² mỗi 2 m cao độ", UiText.TerraformPrice(50));
            Assert.Equal("40 m · 90° · Dốc " + 0f.ToString("0.0") + "%", UiText.RoadMeasurements(10.1f, 90f, 0f));
        }

        [Fact]
        public void FreeRoadPlacementRoundsLengthWithoutTurningTheRoad()
        {
            var start = new RoadPoint(2f, 3f);
            var aim = new RoadPoint(7f, 8f);
            var end = RoadSegment.RoundPlacementEnd(start, aim);
            var delta = end - start;
            Assert.InRange(delta.Length * CitySimulation.MetersPerCell, 27.999f, 28.001f);
            Assert.Equal(delta.X, delta.Z, 5);
            Assert.Equal(start, RoadSegment.RoundPlacementEnd(start, start));
        }

        [Fact]
        public void RightAngleSnapUsesTheLocalTangentAndReleasesWhenMovedAway()
        {
            var arc = new RoadArc(new RoadSegment(0f, 0f, 4f, 0f, 7f, 4f, RoadType.Street));
            float distance = arc.Length * .45f;
            var expected = arc.Sample(distance, out var tangent);
            var anchor = expected + tangent.Right * 3f;
            var nearby = Candidate(distance + .12f);
            Assert.True(nearby.TryPerpendicular(anchor, .30f, out var snapped));
            Assert.InRange((snapped.Point - expected).Length, 0f, .001f);
            Assert.InRange(Math.Abs(RoadPoint.Dot(snapped.Heading, anchor - snapped.Point)), 0f, .001f);
            Assert.False(Candidate(distance + .65f).TryPerpendicular(anchor, .45f, out _));
            Assert.False(Candidate(0f, endpoint: true).TryPerpendicular(anchor, .45f, out _));

            RoadSnapCandidate Candidate(float at, bool endpoint = false) =>
                new RoadSnapCandidate(arc.Sample(at, out var heading), heading, arc, 1, 0, endpoint);
        }

        [Fact]
        public void StreetSnapCandidatesKeepTheSameSegmentWhileSlidingPastAnotherStreet()
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(22, 18);
            var center = new RoadPoint(x + 12.5f, z + 8.56f);
            var along = new RoadPoint(1f, .19f).Unit;
            var across = along.Right * -1f;
            var offset = across * 1.65f;
            var near = RoadSegment.FromBend(center - along * 8f, center + along * 8f, RoadType.Street, 0f);
            var far = RoadSegment.FromBend(center + offset - along * 8f, center + offset + along * 8f, RoadType.Street, 0f);
            Assert.True(city.TryBuildSliderRoad(near));
            Assert.True(city.TrySetCell(x + 12, z + 7, CellType.CivicService, BuildingModel.FireStationSmall));
            Assert.True(city.TryBuildSliderRoad(far));
            Assert.True(city.TrySnapBuildingEntrance(center, center + across * 4.7f, .75f, out _));

            var candidates = new System.Collections.Generic.List<RoadSnapCandidate>();
            var geometry = city.RoadCurves;
            geometry.CollectStreetSnapCandidates(center, .95f, candidates);
            var first = Assert.Single(candidates);
            geometry.CollectStreetSnapCandidates(center + along * .65f + offset * .5f, .95f, candidates);
            var slid = Assert.Single(candidates, candidate => candidate.SameRoad(first));
            Assert.Single(candidates, candidate => !candidate.SameRoad(first));
            Assert.InRange((slid.Point - (center + along * .65f)).Length, 0f, .001f);
            Assert.True(city.TryUndoBuild());
            geometry.CollectStreetSnapCandidates(center + offset * .5f, .95f, candidates);
            Assert.True(Assert.Single(candidates).SameRoad(first));
        }

        [Fact]
        public void ConsecutiveSlicesShareBothLanePointsAndRemovalInvalidatesWholeArc()
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(12, 12);
            var segment = new RoadSegment(x + 0.5f, z + 0.5f, x + 5.5f, z + 0.5f,
                x + 5.5f, z + 4.5f, RoadType.Street);
            var geometry = city.RoadCurves;
            Assert.True(city.TryBuildSegment(segment, out _));
            var path = CitySimulation.RasterizeSegment(segment);
            Assert.Equal(10, path.Count);
            RoadCurveCell previous = null;
            int steps = 0, dashes = 0, arrows = 0;
            foreach (var tile in path)
            {
                Assert.True(geometry.TryGet(tile.X, tile.Z, out var span));
                Assert.False(geometry.IsJunction(tile.X, tile.Z));
                if (previous != null)
                {
                    foreach (float lane in new[] { -0.17f, 0.17f, 0.39f })
                        Assert.InRange((previous.Sample(1f, lane, false, false) -
                            span.Sample(0f, lane, false, false)).Length, 0f, 0.00001f);
                }
                int sections = span.RibbonSteps(false);
                steps += sections;
                for (int i = 0; i < sections; i++)
                    if (span.DashAt(i, sections)) dashes++;
                if (span.End - span.Start >= 0.32f) arrows++;
                previous = span;
            }
            _output.WriteLine($"Steps {steps}; dashes {dashes}; arrow marks {arrows}.");
            _output.WriteLine($"Street/Boulevard {6 * steps + 2 * dashes}; Avenue {8 * steps + 4 * dashes}; OneWay {10 * steps + 3 * arrows} ribbon triangles.");

            Assert.True(city.TrySetCell(x - 1, z, CellType.Road));
            Assert.True(geometry.IsJunction(x, z));
            Assert.True(city.TrySetCell(x, z, CellType.Empty));
            foreach (var tile in path) Assert.False(geometry.TryGet(tile.X, tile.Z, out _));
            Assert.False(geometry.IsJunction(x + 1, z));
        }
    }
}
