using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2RoadFootprintRegressionTests
    {
        private static Vec3 P(float x, float z, float y = 0) => new Vec3(x, y, z);

        private static EntityId AddRoad(RoadNetworkV2 roads, CubicBezier3D curve, RoadElevationMode elevation)
        {
            return roads.AddEdge(roads.AddNode(curve.P0), roads.AddNode(curve.P3), curve, RoadKind.Street, elevation);
        }

        [Theory]
        [InlineData(RoadKind.Street, 12, 16)]
        [InlineData(RoadKind.Avenue, 16, 24)]
        public void ParallelRoadsNeedRoomForBothFullWidths(RoadKind kind, float narrow, float wide)
        {
            var roads = new RoadNetworkV2(512);
            var request = new RoadBuildRequest { Curve = CubicBezier3D.Line(P(100, 150), P(300, 150)), Kind = kind };

            Assert.False(RoadBuilderV2.QuoteParallelRoad(roads, null, request, narrow, false, out var blocked));
            Assert.Equal(RoadBuildFailure.RoadFootprintOverlap, blocked.Failure);
            Assert.False(RoadBuilderV2.CommitParallelRoad(roads, null, blocked, out _));
            Assert.Equal(0, roads.EdgeCount);

            Assert.True(RoadBuilderV2.QuoteParallelRoad(roads, null, request, wide, false, out var plan));
            Assert.True(RoadBuilderV2.CommitParallelRoad(roads, null, plan, out _));
            Assert.Equal(2, roads.EdgeCount);
        }

        [Fact]
        public void ManuallyDrawnParallelRoadCannotCoverTheExistingStrip()
        {
            var roads = new RoadNetworkV2(512);
            AddRoad(roads, CubicBezier3D.Line(P(100, 150), P(300, 150)), RoadElevationMode.Ground);
            var request = new RoadBuildRequest { Curve = CubicBezier3D.Line(P(120, 151), P(260, 151)) };
            Assert.False(RoadBuilderV2.QuoteRoad(roads, null, request, out var blocked));
            Assert.Equal(RoadBuildFailure.RoadFootprintOverlap, blocked.Failure);

            request.Curve = CubicBezier3D.Line(P(120, 166), P(260, 166));
            Assert.True(RoadBuilderV2.QuoteRoad(roads, null, request, out var plan));
            Assert.True(RoadBuilderV2.CommitRoad(roads, null, plan, out _));
        }

        [Fact]
        public void OffsetCurvesCanOverlapEvenWhenEndpointSpacingIsWideEnough()
        {
            var roads = new RoadNetworkV2(512);
            var request = new RoadBuildRequest
            {
                Curve = new CubicBezier3D(P(100, 150), P(130, 210), P(170, 210), P(200, 150))
            };
            Assert.True(RoadProfile.Get(RoadKind.Street).HalfWidth * 2 < 16);
            Assert.False(RoadBuilderV2.QuoteParallelRoad(roads, null, request, 16, true, out var blocked));
            Assert.Equal(RoadBuildFailure.RoadFootprintOverlap, blocked.Failure);
            Assert.True(RoadBuilderV2.QuoteParallelRoad(roads, null, request, 24, true, out var plan));
            Assert.True(RoadBuilderV2.CommitParallelRoad(roads, null, plan, out _));
        }

        [Fact]
        public void ClearCenterlineCrossingCannotHideAnAdjacentDeckCollision()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            AddRoad(roads, CubicBezier3D.Line(P(100, 150), P(300, 150)), RoadElevationMode.Ground);
            var request = new RoadBuildRequest
            {
                Curve = new CubicBezier3D(P(100, 158), P(150, 158, 1), P(250, 160, 6), P(300, 138, 8))
            };
            Assert.False(RoadBuilderV2.QuoteRoad(roads, terrain, request, out var blocked));
            Assert.Equal(RoadBuildFailure.InsufficientClearance, blocked.Failure);
            Assert.Equal(1, roads.EdgeCount);

            request.ElevationOffset = 3;
            Assert.True(RoadBuilderV2.QuoteRoad(roads, terrain, request, out var plan), plan.Failure.ToString());
            Assert.Empty(plan.SplitEdges);
            Assert.True(RoadBuilderV2.CommitRoad(roads, terrain, plan, out _));
        }

        [Fact]
        public void SameHeightDeckJunctionCanStillShareItsMouth()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var road = AddRoad(roads, CubicBezier3D.Line(P(100, 150, 8), P(300, 150, 8)), RoadElevationMode.Elevated);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(P(200, 150, 8), P(200, 250, 8)),
                StartSplitEdge = road
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, terrain, request, out var plan), plan.Failure.ToString());
            Assert.Single(plan.SplitEdges);
            Assert.True(RoadBuilderV2.CommitRoad(roads, terrain, plan, out _));
            Assert.Equal(3, roads.EdgeCount);
        }

        [Fact]
        public void CollinearDescentCannotOverlapTheGroundRoadPastTheFirstClearPoint()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            AddRoad(roads, CubicBezier3D.Line(P(100, 150), P(300, 150)), RoadElevationMode.Ground);
            var request = new RoadBuildRequest { Curve = CubicBezier3D.Line(P(80, 150, 5), P(280, 150)) };
            Assert.False(RoadBuilderV2.QuoteRoad(roads, terrain, request, out var blocked));
            Assert.Equal(RoadBuildFailure.AngleTooSharp, blocked.Failure);
            Assert.Equal(1, roads.EdgeCount);
        }

        [Fact]
        public void CollinearCurvesWithDifferentControlSpacingReportTheWholeOverlap()
        {
            var first = new CubicBezier3D(Diagonal(0), Diagonal(6), Diagonal(50), Diagonal(200));
            var second = CubicBezier3D.Line(Diagonal(160), Diagonal(20));
            var hits = new List<CurveIntersection>();
            RoadIntersectionMath.FindIntersectionsXZ(first, second, hits);
            Assert.Equal(3, hits.Count);
            Assert.All(hits, hit =>
            {
                Assert.True(hit.IsOverlap);
                Assert.InRange(Vec3.Distance(first.Evaluate(hit.TA), second.Evaluate(hit.TB)), 0, .002f);
            });
            Assert.InRange(hits[0].PointA.X, 4119.999f, 4120.001f);
            Assert.InRange(hits[2].PointA.X, 4259.999f, 4260.001f);

            var roads = new RoadNetworkV2(5120);
            AddRoad(roads, first, RoadElevationMode.Ground);
            Assert.False(RoadBuilderV2.QuoteRoad(roads, null, new RoadBuildRequest { Curve = second }, out var blocked));
            Assert.Equal(RoadBuildFailure.AngleTooSharp, blocked.Failure);

            static Vec3 Diagonal(float offset) => P(4100 + offset, 4100 + offset * .371f);
        }
    }
}
