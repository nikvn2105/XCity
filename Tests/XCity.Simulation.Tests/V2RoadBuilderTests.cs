using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [CollectionDefinition("V2 allocation measurements", DisableParallelization = true)]
    public sealed class V2AllocationMeasurements { }

    [Collection("V2 allocation measurements")]
    public class V2RoadBuilderTests
    {
        private static Vec3 P(float x, float z, float y = 0) => new Vec3(x, y, z);
        private static CubicBezier3D Line(float x, float z, float u, float v, float y = 0) => CubicBezier3D.Line(P(x, z, y), P(u, v, y));
        private static EntityId Existing(RoadNetworkV2 n, CubicBezier3D c, RoadKind kind = RoadKind.Street, RoadElevationMode mode = RoadElevationMode.Ground) =>
            n.AddEdge(n.AddNode(c.P0), n.AddNode(c.P3), c, kind, mode);
        private static RoadBuildPlan Quote(RoadNetworkV2 n, CubicBezier3D c, ContinuousHeightmap map = null, float lift = 0)
        {
            var request = new RoadBuildRequest { Curve = c, ElevationOffset = lift };
            RoadBuilderV2.QuoteRoad(n, map, request, out var p);
            return p;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CrossingUsesOneSharedNodeAndPreservesCenterlines(bool curved)
        {
            var n = new RoadNetworkV2();
            var a = curved ? new CubicBezier3D(P(20, 70), P(50, 45), P(90, 95), P(120, 70)) : Line(20, 70, 120, 70);
            var b = curved ? new CubicBezier3D(P(70, 20), P(95, 50), P(45, 90), P(70, 120)) : Line(70, 20, 70, 120);
            var id = Existing(n, a);
            var plan = Quote(n, b);
            Assert.True(plan.IsValid, plan.Failure.ToString());
            Assert.True(RoadBuilderV2.CommitRoad(n, null, plan, out var record));
            var hits = new List<EntityId>(); n.QueryNodesInRadius(new Vec2(70, 70), .001f, hits);
            n.GetConnectedEdges(Assert.Single(hits), hits);
            Assert.Equal(4, hits.Count);
            foreach (var child in hits)
            {
                Assert.True(n.TryGetEdge(child, out var e));
                for (int i = 0; i <= 10; i++)
                {
                    var p = e.Curve.Evaluate(i / 10f);
                    a.ClosestPoint(new Vec2(p.X, p.Z), out _, out float da);
                    b.ClosestPoint(new Vec2(p.X, p.Z), out _, out float db);
                    Assert.True(Math.Min(da, db) < 1e-6f);
                }
            }
            Assert.True(record.Undo());
            Assert.Equal(1, n.EdgeCount);
            Assert.True(n.TryGetEdge(id, out _));
            Assert.True(record.Redo());
            foreach (var child in hits) Assert.True(n.TryGetEdge(child, out _));
        }

        [Fact]
        public void CubicCrossesOneLineThreeTimesAtMapScale()
        {
            // z = 1800 + 100(t-.2)(t-.5)(t-.8); x = 1600 + 150t.
            var wave = new CubicBezier3D(P(1600, 1792), P(1650, 1814), P(1700, 1786), P(1750, 1808));
            var line = Line(1600, 1800, 1750, 1800, 3.4f);
            var hits = new List<CurveIntersection>();
            RoadIntersectionMath.FindIntersectionsXZ(wave, line, hits);
            Assert.Equal(3, hits.Count);
            for (int i = 0; i < hits.Count; i++)
            {
                float t = .2f + .3f * i;
                Assert.InRange(Math.Abs(hits[i].TA - t), 0, 1e-5f);
                Assert.InRange(Vec3.Distance(hits[i].PointA, P(1600 + 150 * t, 1800)), 0, .000099f);
                Assert.Equal(3.4f, hits[i].VerticalGap, 5);
            }
        }

        [Fact]
        public void TwoParallelStreetsReturnWithTheirOriginalIds()
        {
            var n = new RoadNetworkV2();
            var a = Existing(n, Line(50, 20, 50, 140));
            var b = Existing(n, Line(90, 20, 90, 140));
            var p = Quote(n, Line(20, 60, 120, 60));
            Assert.Equal(2, p.SplitEdges.Count);
            Assert.True(RoadBuilderV2.CommitRoad(n, null, p, out var record));
            Assert.Equal(7, n.EdgeCount);
            Assert.True(record.Undo());
            Assert.True(n.TryGetEdge(a, out _) && n.TryGetEdge(b, out _));
            Assert.Equal(2, n.EdgeCount);
        }

        [Fact]
        public void TwoCrossingsSplitTheSameOldCurveInParameterOrder()
        {
            var n = new RoadNetworkV2();
            var arch = new CubicBezier3D(P(30, 30), P(30, 140), P(150, 140), P(150, 30));
            Existing(n, arch);
            var p = Quote(n, Line(10, 80, 180, 80));
            Assert.True(p.IsValid, p.Failure.ToString());
            Assert.Equal(2, p.SplitEdges.Count);
            Assert.True(RoadBuilderV2.CommitRoad(n, null, p, out _));
            Assert.Equal(6, n.EdgeCount);
        }

        [Fact]
        public void VerticalClearanceAndGeometryFailures()
        {
            var n = new RoadNetworkV2(); Existing(n, Line(20, 70, 160, 70));
            var p = Quote(n, Line(70, 20, 70, 140), lift: 3.4f);
            Assert.Empty(p.SplitEdges);
            Assert.True(RoadBuilderV2.CommitRoad(n, null, p, out _));
            Assert.Equal(2, n.EdgeCount);
            Assert.Equal(RoadBuildFailure.AngleTooSharp, Quote(n, Line(30, 68, 150, 72)).Failure);
            Assert.Equal(RoadBuildFailure.SlopeTooSteep, Quote(n, CubicBezier3D.Line(P(20, 30), P(120, 30, 80))).Failure);
            Assert.Equal(RoadBuildFailure.TurnTooSharp, Quote(n, new CubicBezier3D(P(40, 40), P(42, 40), P(42, 41), P(40, 41))).Failure);
        }

        [Fact]
        public void OverlappingDeckWidthsNeedClearanceWithoutACenterlineCrossing()
        {
            var n = new RoadNetworkV2();
            Existing(n, Line(20, 70, 160, 70));
            Assert.Equal(RoadBuildFailure.InsufficientClearance, Quote(n, Line(24, 76, 155, 76), lift: 2).Failure);
            Assert.True(Quote(n, Line(24, 76, 155, 76), lift: 3.4f).IsValid);
        }

        [Fact]
        public void GradingAndNetworkShareOneUndoHistory()
        {
            var n = new RoadNetworkV2(); var map = new ContinuousHeightmap(41, 4);
            var curve = Line(20, 64, 120, 64);
            Assert.Equal(RoadElevationMode.Elevated, Quote(n, curve, map, 2).Elevation);
            Assert.Equal(RoadElevationMode.Tunnel, Quote(n, curve, map, -3).Elevation);
            map.SetHeight(16 * 41 + 16, -2);
            Assert.Equal(RoadElevationMode.Bridge, Quote(n, curve, map).Elevation);
            map.SetHeight(16 * 41 + 16, 0);
            var p = Quote(n, curve, map, 1);
            Assert.True(p.GradingCost > 0);
            Assert.Equal(0, map.SampleHeight(64, 64));
            Assert.True(RoadBuilderV2.CommitRoad(n, map, p, out var record));
            var after = new List<HeightEdit>(); map.ExtractHeightDeltas(after);
            Assert.NotEmpty(after);
            Assert.True(n.Undo());
            var current = new List<HeightEdit>(); map.ExtractHeightDeltas(current);
            Assert.Empty(current);
            Assert.True(record.Redo()); map.ExtractHeightDeltas(current); Assert.Equal(after, current);
            n.AddNode(P(5, 5));
            Assert.False(record.Undo());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DiamondHasFourDirectedRampsAndGradeSeparatedCrossing(bool elevated)
        {
            var n = new RoadNetworkV2();
            var highway = Existing(n, Line(20, 160, 320, 160, elevated ? 5 : 0), RoadKind.Highway,
                elevated ? RoadElevationMode.Elevated : RoadElevationMode.Ground);
            int edgesBefore = n.EdgeCount;
            Assert.True(RoadBuilderV2.QuoteDiamondInterchange(n, null, highway, .5f, out var preview, out var reason), reason.ToString());
            Assert.Equal(7, preview.Length);
            Assert.Equal(edgesBefore, n.EdgeCount);
            var economy = new CityEconomyV2(new BuildingManagerV2(n, new ContinuousHeightmap(), 100000));
            int cash = economy.Money;
            Assert.True(economy.TryPlaceDiamond(highway, .5f, RoadKind.Street, out var undo, out var redo, out reason), reason.ToString());
            Assert.Equal(cash - RoadBuilderV2.DiamondInterchangeCost, economy.Money);
            var edges = new List<EntityId>(); n.QueryEdgesInBounds(new Bounds2D(0, 0, 400, 400), edges);
            int ramps = 0, streets = 0;
            foreach (var id in edges)
            {
                n.TryGetEdge(id, out var e);
                if (e.Kind == RoadKind.HighwayRamp) { ramps++; Assert.InRange(e.Curve.MaxGrade(), 0, .101f); }
                if (e.Kind == RoadKind.Street) { streets++; Assert.Equal(elevated ? RoadElevationMode.Ground : RoadElevationMode.Elevated, e.Elevation); }
            }
            Assert.Equal(4, ramps); Assert.Equal(3, streets);
            Assert.True(undo());
            Assert.True(n.TryGetEdge(highway, out _));
            Assert.Equal(cash, economy.Money);
            Assert.Equal(edgesBefore, n.EdgeCount);
            Assert.True(redo());
            Assert.Equal(cash - RoadBuilderV2.DiamondInterchangeCost, economy.Money);
            Assert.Equal(edges.Count, n.EdgeCount);
        }

        [Fact]
        public void SnapToBodyBuildsATeeAndStalePlanCannotEditTheNetwork()
        {
            var n = new RoadNetworkV2();
            var edge = Existing(n, Line(20, 70, 160, 70));
            var snap = new RoadSnapEngine().Snap(n, new Vec2(80, 73));
            Assert.Equal(edge, snap.TargetEdge);
            var request = new RoadBuildRequest { Curve = CubicBezier3D.Line(P(80, 10), snap.Position), EndSplitEdge = snap.TargetEdge };
            Assert.True(RoadBuilderV2.QuoteRoad(n, null, request, out var plan));
            Assert.True(RoadBuilderV2.CommitRoad(n, null, plan, out _));
            Assert.False(RoadBuilderV2.CommitRoad(n, null, plan, out _));
            var ids = new List<EntityId>();
            n.QueryNodesInRadius(new Vec2(80, 70), .01f, ids);
            n.GetConnectedEdges(Assert.Single(ids), ids);
            Assert.Equal(3, ids.Count);
        }

        [Fact]
        public void BudgetFootprintAndObstacleChangesAreRechecked()
        {
            var n = new RoadNetworkV2(256);
            var request = new RoadBuildRequest { Curve = Line(20, 40, 160, 40), Budget = 1 };
            Assert.False(RoadBuilderV2.QuoteRoad(n, null, request, out var plan));
            Assert.Equal(RoadBuildFailure.InsufficientFunds, plan.Failure);
            request.Budget = null;
            request.Obstacles = new SpatialHash2D(256, 16);
            Assert.True(RoadBuilderV2.QuoteRoad(n, null, request, out plan));
            request.Obstacles.Insert(new EntityId(0, 1), new Bounds2D(70, 39, 71, 41));
            Assert.False(RoadBuilderV2.CommitRoad(n, null, plan, out _));
            Assert.Equal(0, n.NodeCount);
            Assert.False(RoadBuilderV2.QuoteRoad(n, null, request, out plan));
            Assert.Equal(RoadBuildFailure.ObstacleBlocked, plan.Failure);
            request.Curve = Line(0, 2, 240, 2);
            Assert.False(RoadBuilderV2.QuoteRoad(n, null, request, out plan));
            Assert.Equal(RoadBuildFailure.OutOfBounds, plan.Failure);
        }

        [Fact]
        public void UpgradePreservesCurvedEdgeHandle()
        {
            var n = new RoadNetworkV2();
            var id = Existing(n, new CubicBezier3D(P(20, 40), P(65, 30), P(90, 60), P(140, 70)));
            Assert.True(RoadBuilderV2.TryUpgradeEdge(n, id, RoadKind.Avenue, out _));
            n.TryGetEdge(id, out var e); Assert.Equal(RoadKind.Avenue, e.Kind);
            Assert.True(n.Undo()); n.TryGetEdge(id, out e); Assert.Equal(RoadKind.Street, e.Kind);
        }

        [Fact]
        public void SnapPrioritiesReleaseRadiiAndAllocation()
        {
            var n = new RoadNetworkV2(); Existing(n, Line(30, 30, 140, 30));
            var s = new RoadSnapEngine();
            Assert.Equal(RoadSnapKind.Node, s.Snap(n, new Vec2(34, 31)).Kind);
            Assert.Equal(RoadSnapKind.Node, s.Snap(n, new Vec2(37, 31)).Kind);
            Assert.Equal(RoadSnapKind.Edge, s.Snap(n, new Vec2(42, 31)).Kind);
            var anchor = P(210, 210); var dir = new Vec2(1, 0);
            Assert.Equal(RoadSnapKind.Orthogonal, s.Snap(n, new Vec2(211, 290), anchor, dir).Kind);
            Assert.Equal(RoadSnapKind.Straight, s.Snap(n, new Vec2(260, 211), anchor, dir).Kind);
            Assert.Equal(RoadSnapKind.ParallelOffset, s.Snap(n, new Vec2(90, 67), anchor, dir).Kind);
            Assert.Equal(RoadSnapKind.Guideline, s.Snap(n, new Vec2(30, 58)).Kind);
            Cycle();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) Cycle();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, bytes);
            void Cycle()
            {
                s.Snap(n, new Vec2(30, 58)); s.Snap(n, new Vec2(90, 67), anchor, dir);
                s.Snap(n, new Vec2(70, 32)); s.Snap(n, new Vec2(31, 30));
            }
        }
    }
}
