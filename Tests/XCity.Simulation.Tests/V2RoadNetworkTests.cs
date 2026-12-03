using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public class V2RoadNetworkTests
    {
        private static CubicBezier3D Hill => new CubicBezier3D(new Vec3(1, 2, 3), new Vec3(12, 14, 50),
            new Vec3(83, -4, -20), new Vec3(100, 10, 8));

        [Theory]
        [InlineData(.1f)]
        [InlineData(.37f)]
        [InlineData(.5f)]
        [InlineData(.85f)]
        public void DeCasteljauPreservesGeometryAndDistance(float at)
        {
            var curve = Hill;
            curve.Split(at, out var a, out var b);
            Assert.InRange(Math.Abs(a.Length + b.Length - curve.Length), 0, .001f);
            for (int i = 0; i <= 64; i++)
            {
                float t = i / 64f;
                var part = t <= at ? a : b;
                float u = t <= at ? t / at : (t - at) / (1 - at);
                Assert.InRange(Vec3.Distance(curve.Evaluate(t), part.Evaluate(u)), 0, .0001f);
                Assert.InRange(Vec3.Distance(curve.Tangent(t), part.Tangent(u)), 0, .0001f);
            }
        }

        [Fact]
        public void CurvatureAndGradePeakInsideTheFirstOrLastSampleInterval()
        {
            // x=t, y=2t, z=100t²-0.8t. At t=.004 the XZ speed is 1 and z'' is 200.
            var curve = new CubicBezier3D(default, new Vec3(1f / 3, 2f / 3, -.8f / 3),
                new Vec3(2f / 3, 4f / 3, 98.4f / 3), new Vec3(1, 2, 99.2f));
            foreach (var direction in new[] { curve, curve.Reversed() })
            {
                Assert.InRange(direction.MinHorizontalRadius(), .00499f, .00501f);
                Assert.InRange(direction.MaxGrade(), 1.9999f, 2.0001f);
            }
        }

        [Fact]
        public void ProjectedDistanceAndGradeRespectElevation()
        {
            var line = CubicBezier3D.Line(default, new Vec3(0, 12, 16));
            Assert.Equal(20, line.Length, 4);
            line.SampleAtDistance(5, out var pos, out var forward);
            Assert.Equal(3, pos.Y, 4);
            Assert.Equal(.8f, forward.Z, 5);
            Assert.Equal(5, line.ClosestPoint(new Vec2(7, 4), out var t, out var error), 4);
            Assert.Equal(.25f, t, 5);
            Assert.Equal(49, error, 4);
            Assert.Equal(.75f, line.MaxGrade(), 5);
            Assert.True(float.IsPositiveInfinity(line.MinHorizontalRadius()));
            var curve = Hill;
            Assert.InRange(curve.MinHorizontalRadius(), 1, 100);
            var p = curve.Evaluate(.33f);
            float s = curve.ClosestPoint(new Vec2(p.X, p.Z), out t, out error);
            curve.SampleAtDistance(s, out var q, out _);
            Assert.InRange(Vec3.Distance(q, p), 0, .0001f);
            Assert.InRange(error, 0, 1e-8f);
            Assert.InRange(Vec3.Distance(curve.Reversed().Evaluate(.67f), p), 0, .0001f);
        }

        [Fact]
        public void AllProfilesFitLanesAndAgentRules()
        {
            foreach (RoadKind kind in Enum.GetValues(typeof(RoadKind)))
            {
                var p = RoadProfile.Get(kind);
                Assert.Equal(kind, p.Kind);
                Assert.Equal(p.HalfWidth, p.RoadwayHalfWidth + p.SidewalkWidth);
                Assert.Equal(kind != RoadKind.Highway && kind != RoadKind.HighwayRamp, p.AllowsZoning);
                foreach (var lane in p.Lanes)
                {
                    Assert.True(Math.Abs(lane.LateralOffset) + lane.Width / 2 <= p.RoadwayHalfWidth);
                    if (kind == RoadKind.OneWay || kind == RoadKind.HighwayRamp) Assert.True(lane.Forward);
                    if (kind == RoadKind.Pedestrian) Assert.Equal(RoadLaneAgents.Pedestrian | RoadLaneAgents.Service, lane.AllowedAgents);
                }
            }
            Assert.Equal(4, RoadProfile.Get(RoadKind.Avenue).Lanes.Length);
        }

        [Fact]
        public void AtomicHistoryRestoresHandlesAdjacencyAndSpatialIndex()
        {
            var net = new RoadNetworkV2();
            EntityId a = default, b = default, edge = default;
            var curve = Hill;
            int notified = 0;
            net.EdgeChanged += _ => notified++;
            net.Execute(n =>
            {
                a = n.AddNode(curve.P0, isMapGate: true);
                b = n.AddNode(curve.P3);
                edge = n.AddEdge(a, b, curve, RoadKind.Avenue);
            });
            Assert.Equal(1, net.Version);
            var hits = new List<EntityId>();
            CheckEdge();
            Assert.False(net.RemoveNode(a));
            Assert.True(net.RemoveEdge(edge));
            Assert.Equal(1, net.NodeCount);
            Assert.True(net.TryGetNode(a, out _));
            Assert.False(net.TryGetNode(b, out _));
            Assert.True(net.Undo());
            CheckEdge();
            Assert.True(net.Redo());
            net.QueryEdgesInBounds(curve.ComputeBounds2D(), hits);
            Assert.Empty(hits);
            Assert.True(net.Undo());
            CheckEdge();
            Assert.Equal(5, notified);
            Assert.Throws<ArgumentException>(() => net.Execute(n =>
            {
                n.RemoveEdge(edge);
                n.AddEdge(a, b, curve, RoadKind.Street);
            }));
            CheckEdge();
            Assert.Equal(5, net.Version);
            Assert.True(net.TryGetNode(b, out var node));
            node.Position += new Vec3(35, 5, 5);
            net.UpdateNode(node);
            net.QueryNodesInRadius(new Vec2(node.Position.X, node.Position.Z), .01f, hits);
            Assert.Equal(b, Assert.Single(hits));
            Assert.True(net.TryGetEdge(edge, out var moved));
            Assert.Equal(node.Position.X, moved.Curve.P3.X);
            Assert.True(net.Undo());
            CheckEdge();
            void CheckEdge()
            {
                net.GetConnectedEdges(b, hits);
                Assert.Equal(edge, Assert.Single(hits));
                Assert.True(net.TryGetEdge(edge, out var e));
                Assert.Equal(curve.Length, e.Length);
                net.QueryEdgesInBounds(curve.ComputeBounds2D(), hits);
                Assert.Equal(edge, Assert.Single(hits));
            }
        }

        [Fact]
        public void ReusedSlotsRestoreBothGenerationsAndIncidentOrder()
        {
            var net = new RoadNetworkV2();
            var a = net.AddNode(default);
            var b = net.AddNode(new Vec3(20, 0, 0));
            var c = net.AddNode(new Vec3(0, 0, 20));
            var first = net.AddEdge(a, b, CubicBezier3D.Line(default, new Vec3(20, 0, 0)), RoadKind.Street);
            var second = net.AddEdge(a, c, CubicBezier3D.Line(default, new Vec3(0, 0, 20)), RoadKind.Street);
            EntityId replacement = default;
            net.Execute(n =>
            {
                n.RemoveEdge(first);
                var d = n.AddNode(new Vec3(18, 0, 2));
                replacement = n.AddEdge(a, d, CubicBezier3D.Line(default, new Vec3(18, 0, 2)), RoadKind.OneWay);
            });
            Assert.Equal(first.Index, replacement.Index);
            Assert.NotEqual(first, replacement);
            Assert.True(net.Undo());
            var hits = new List<EntityId>();
            net.GetConnectedEdges(a, hits);
            Assert.Equal(new[] { first, second }, hits);
            Assert.True(net.TryGetNode(b, out _));
            Assert.False(net.TryGetEdge(replacement, out _));
            Assert.True(net.Redo());
            net.GetConnectedEdges(a, hits);
            Assert.Equal(new[] { replacement, second }, hits);
            Assert.False(net.TryGetEdge(first, out _));
        }

        [Fact]
        public void ChunkQueriesMatchBruteForceAndReuseStorage()
        {
            var net = new RoadNetworkV2();
            var curve = Hill;
            var end = net.AddNode(curve.P3);
            var edge = net.AddEdge(net.AddNode(curve.P0), end, curve, RoadKind.Street);
            var hits = new List<EntityId>(16);
            int chunks = (int)Math.Ceiling(curve.Length / 16);
            // Independent dense sampling builds reference section bounds without consulting the index or SectionBounds.
            var reference = new Bounds2D[chunks];
            for (int i = 0; i < chunks; i++)
            {
                curve.SampleAtDistance(curve.Length * i / chunks, out var start, out _);
                var box = new Bounds2D(start.X, start.Z, start.X, start.Z);
                for (int sample = 1; sample <= 128; sample++)
                {
                    curve.SampleAtDistance(curve.Length * ((i + sample / 128f) / chunks), out var p, out _);
                    box = box.Encapsulate(new Vec2(p.X, p.Z));
                }
                reference[i] = box.Expand(RoadProfile.Get(RoadKind.Street).HalfWidth);
            }
            for (int x = -10; x <= 110; x += 3)
            for (int z = -20; z < 50; z += 3)
            {
                var bounds = new Bounds2D(x, z, x + 1, z + 1);
                bool expected = false;
                foreach (var box in reference) expected |= box.Intersects(bounds);
                net.QueryEdgesInBounds(bounds, hits);
                Assert.Equal(expected ? 1 : 0, hits.Count);
                if (expected) Assert.Equal(edge, hits[0]);
            }
            RunQueries();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 25; i++) RunQueries();
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.Equal(before, after);
            void RunQueries()
            {
                var center = new Vec2(curve.P3.X, curve.P3.Z);
                net.QueryNodesInRadius(center, 3, hits);
                net.QueryEdgesInRadius(center, 3, hits);
                net.QueryEdgesInObb(Obb2D.FromAngle(center, 1, 1, .6f), hits);
                net.QueryEdgesInBounds(curve.ComputeBounds2D(), hits);
                curve.SampleAtDistance(4, out _, out _);
                curve.ClosestPoint(center, out _, out _);
            }
        }
    }
}
