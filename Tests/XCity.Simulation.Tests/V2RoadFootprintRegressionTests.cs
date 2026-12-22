using System;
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

        [Theory]
        [InlineData(6, false)]
        [InlineData(20, true)]
        public void JunctionOnlyAllowsOverlapAtTheSharedMouth(float offset, bool canBuild)
        {
            var roads = new RoadNetworkV2(512);
            var edge = AddRoad(roads, CubicBezier3D.Line(P(80, 250), P(490, 250)), RoadElevationMode.Ground);
            var request = new RoadBuildRequest
            {
                Curve = new CubicBezier3D(P(120, 250), P(120, 300), P(390, 250 + offset), P(460, 250 + offset)),
                StartSplitEdge = edge
            };

            Assert.Equal(canBuild, RoadBuilderV2.QuoteRoad(roads, null, request, out var plan));
            Assert.Equal(canBuild ? RoadBuildFailure.None : RoadBuildFailure.RoadFootprintOverlap, plan.Failure);
            Assert.Equal(canBuild, RoadBuilderV2.CommitRoad(roads, null, plan, out _));
            Assert.Equal(canBuild ? 3 : 1, roads.EdgeCount);
        }

        [Theory]
        [InlineData(15.9f, false)]
        [InlineData(20f, true)]
        public void WideningRoadRequiresRoomForItsNewFootprint(float spacing, bool canWiden)
        {
            var roads = new RoadNetworkV2(512);
            var edge = AddRoad(roads, CubicBezier3D.Line(P(100, 150), P(300, 150)), RoadElevationMode.Ground);
            AddRoad(roads, CubicBezier3D.Line(P(100, 150 + spacing), P(300, 150 + spacing)), RoadElevationMode.Ground);
            var version = roads.Version;

            Assert.Equal(canWiden, RoadBuilderV2.TryEditEdge(roads, edge, RoadKind.Avenue, RoadEditFlags.None,
                out var undo, out var failure));
            Assert.Equal(canWiden ? RoadBuildFailure.None : RoadBuildFailure.RoadFootprintOverlap, failure);
            Assert.True(roads.TryGetEdge(edge, out var current));
            Assert.Equal(canWiden ? RoadKind.Avenue : RoadKind.Street, current.Kind);
            if (!canWiden)
            {
                Assert.Null(undo);
                Assert.Equal(version, roads.Version);
                Assert.False(RoadBuilderV2.TryUpgradeEdge(roads, edge, RoadKind.Avenue, out failure));
                Assert.Equal(RoadBuildFailure.RoadFootprintOverlap, failure);
                Assert.Equal(version, roads.Version);
            }
        }

        [Theory]
        [InlineData(-.003f, false)]
        [InlineData(.003f, true)]
        public void InsideBendChecksWidthBetweenTwoMeterSamples(float margin, bool valid)
        {
            var roads = new RoadNetworkV2(512);
            AddRoad(roads, CubicBezier3D.Line(P(90, 150), P(140, 150)), RoadElevationMode.Ground);
            float width = 2 * RoadProfile.Get(RoadKind.Street).HalfWidth;
            float z = 150 + width + margin;
            var curve = new CubicBezier3D(P(100, z + .8f), P(100 + 20f / 3, z - .8f / 3),
                P(120 - 20f / 3, z - .8f / 3), P(120, z + .8f));
            AssertCoarseSamplesClear(curve, point => point.Z - 150 - width);

            CheckQuoteAndCommit(roads, curve, valid, RoadBuildFailure.RoadFootprintOverlap);
        }

        [Theory]
        [InlineData(false, -.001f, false)]
        [InlineData(false, .001f, true)]
        [InlineData(true, -.001f, false)]
        [InlineData(true, .001f, true)]
        public void DeckClearanceBetweenSamplesIncludesBridgeHeadStructure(bool arch, float margin, bool valid)
        {
            var roads = new RoadNetworkV2(512);
            var existing = CubicBezier3D.Line(P(99.5f, 150, 8), P(120.5f, 150, 8));
            var design = arch ? RoadBridgeDesign.Restore(RoadBridgeStyle.SteelArch, 0, .08f, 22) : default;
            roads.AddEdge(roads.AddNode(existing.P0), roads.AddNode(existing.P3), existing, RoadKind.Street,
                arch ? RoadElevationMode.Bridge : RoadElevationMode.Elevated, bridge: design);

            float start = Height(100), mid = Height(110), end = Height(120);
            float control = 2 * mid - (start + end) * .5f;
            var curve = new CubicBezier3D(P(100, 156, start), P(100 + 20f / 3, 156, (start + 2 * control) / 3),
                P(120 - 20f / 3, 156, (end + 2 * control) / 3), P(120, 156, end));
            AssertCoarseSamplesClear(curve, point => point.Y - Minimum(point.X));
            AssertCoarseSamplesClear(existing, point =>
            {
                curve.ClosestPoint(new Vec2(point.X, 156), out float t, out _);
                var projected = curve.Evaluate(t);
                return projected.Y - Minimum(point.X);
            });

            CheckQuoteAndCommit(roads, curve, valid, RoadBuildFailure.InsufficientClearance);

            float Minimum(float x) => 8 + RoadIntersectionMath.MinVerticalClearance +
                design.StructureHeight(design.Position((x - 99.5f) / 21));
            float Height(float x) => Minimum(x) + margin + .004f * (x - 110) * (x - 110);
        }

        private static void AssertCoarseSamplesClear(CubicBezier3D curve, Func<Vec3, float> clearance)
        {
            int count = (int)Math.Ceiling(curve.Length / 2);
            for (int i = 0; i <= count; i++)
            {
                curve.SampleAtDistance(curve.Length * i / count, out var point, out _);
                Assert.True(clearance(point) > 0, $"Coarse sample {i} must clear the threshold");
            }
        }

        private static void CheckQuoteAndCommit(RoadNetworkV2 roads, CubicBezier3D curve, bool valid, RoadBuildFailure failure)
        {
            var request = new RoadBuildRequest { Curve = curve };
            Assert.Equal(valid, RoadBuilderV2.QuoteRoad(roads, null, request, out var plan));
            Assert.Equal(valid ? RoadBuildFailure.None : failure, plan.Failure);
            Assert.Empty(plan.SplitEdges);
            Assert.Equal(valid, RoadBuilderV2.CommitRoad(roads, null, plan, out _));
            Assert.Equal(valid ? 2 : 1, roads.EdgeCount);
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
