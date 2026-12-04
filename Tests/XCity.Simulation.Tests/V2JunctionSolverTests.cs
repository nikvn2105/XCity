using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2JunctionSolverTests
    {
        private static EntityId Arm(RoadNetworkV2 net, EntityId node, float degrees, RoadKind kind,
            bool reverse = false, RoadElevationMode elevation = RoadElevationMode.Ground, float grade = 0, float bend = 0, float length = 180)
        {
            net.TryGetNode(node, out var n);
            float angle = degrees * MathF.PI / 180;
            var delta = new Vec3(MathF.Sin(angle), grade, MathF.Cos(angle)) * length;
            var offset = new Vec3(MathF.Cos(angle), 0, -MathF.Sin(angle)) * bend;
            var p = n.Position;
            var curve = new CubicBezier3D(p, p + delta / 3, p + delta * (2f / 3) + offset, p + delta);
            var end = net.AddNode(curve.P3);
            return reverse ? net.AddEdge(end, node, curve.Reversed(), kind, elevation) : net.AddEdge(node, end, curve, kind, elevation);
        }

        private static void Close(Vec3 a, Vec3 b) => Assert.True((a - b).Length < .001f);
        private static void CheckTangent(Vec3 segment, Vec3 outward)
        {
            Assert.True(Vec3.Dot(segment, outward) > 0);
            Assert.True(Vec3.Cross(segment, outward).Length < .001f);
        }

        private static Vec2 Flat(Vec3 p) => new Vec2(p.Z, p.X);
        private static double Turn(Vec2 a, Vec2 b, Vec2 c) =>
            ((double)b.X - a.X) * ((double)c.Z - a.Z) - ((double)b.Z - a.Z) * ((double)c.X - a.X);

        private static void Polygon(Vec3[] points, int[] indices)
        {
            Assert.Equal(3 * (points.Length - 2), indices.Length);
            double polygonArea = 0, triangleArea = 0;
            for (int i = 0; i < points.Length; i++)
            {
                int next = (i + 1) % points.Length;
                polygonArea += Turn(Flat(points[0]), Flat(points[i]), Flat(points[next])) / 2;
                for (int j = i + 2; j < points.Length; j++)
                {
                    int end = (j + 1) % points.Length;
                    if (end != i) Assert.False(Geometry2D.SegmentsIntersect(Flat(points[i]), Flat(points[next]),
                        Flat(points[j]), Flat(points[end]), out _, out _, out _));
                }
            }
            for (int i = 0; i < indices.Length; i += 3)
            {
                double area = Turn(Flat(points[indices[i]]), Flat(points[indices[i + 1]]), Flat(points[indices[i + 2]])) / 2;
                Assert.True(area > 1e-5);
                triangleArea += area;
            }
            Assert.InRange(Math.Abs(Math.Abs(polygonArea) - triangleArea), 0, .00099999);
        }

        private static void Seams(RoadNetworkV2 net, JunctionGeometry g)
        {
            foreach (var arc in g.Fillets)
            {
                Check(arc.ArmIndexA, 1, 0);
                Check(arc.ArmIndexB, -1, 8);
                void Check(int index, int side, int sample)
                {
                    var a = g.Arms[index];
                    Assert.True(net.TryGetEdge(a.EdgeId, out var edge));
                    edge.Curve.SampleAtDistance(a.IsStartOfEdge ? a.TrimDistance : edge.Length - a.TrimDistance, out var p, out var t);
                    if (!a.IsStartOfEdge) t = t * -1;
                    var offset = new Vec3(t.Z, 0, -t.X).Normalized * side;
                    Close(p, a.CenterAtTrim); Close(t, a.OutwardTangent);
                    int neighbor = sample == 0 ? 1 : 7;
                    CheckTangent(arc.OuterPoints[sample] - arc.OuterPoints[neighbor], t);
                    CheckTangent(arc.RoadwayPoints[sample] - arc.RoadwayPoints[neighbor], t);
                    Close(p + offset * RoadProfile.Get(edge.Kind).HalfWidth, arc.OuterPoints[sample]);
                    Close(p + offset * RoadProfile.Get(edge.Kind).RoadwayHalfWidth, arc.RoadwayPoints[sample]);
                }
            }
            Polygon(g.OuterPolygon, g.OuterTriangles);
            Polygon(g.RoadwayPolygon, g.RoadwayTriangles);
        }

        [Fact]
        public void StreetAvenueTapersAtEveryApproachAngle()
        {
            for (int angle = 120; angle <= 240; angle++)
            {
                var network = new RoadNetworkV2();
                var node = network.AddNode(default);
                Arm(network, node, 0, RoadKind.Avenue);
                Arm(network, node, angle, RoadKind.Street);
                var junction = JunctionSolver.Solve(network, node);
                Seams(network, junction);
                var a = junction.Arms[0]; var b = junction.Arms[1];
                float difference = MathF.Abs(a.HalfWidth - b.HalfWidth) * 2;
                Assert.InRange(a.TrimDistance + b.TrimDistance, 1.5f * difference, 2 * difference);
                for (int i = 0; i < 9; i++)
                {
                    var outer = (junction.Fillets[0].OuterPoints[i] + junction.Fillets[1].OuterPoints[8-i]) * .5f;
                    var inner = (junction.Fillets[0].RoadwayPoints[i] + junction.Fillets[1].RoadwayPoints[8-i]) * .5f;
                    Assert.InRange((outer - inner).Length, 0, .05f);
                }
            }
        }

        [Theory]
        [InlineData(RoadKind.Street, RoadKind.Street, 3)]
        [InlineData(RoadKind.Street, RoadKind.Avenue, 3)]
        [InlineData(RoadKind.Avenue, RoadKind.Avenue, 3)]
        [InlineData(RoadKind.Highway, RoadKind.HighwayRamp, 3)]
        [InlineData(RoadKind.Street, RoadKind.Street, 4)]
        [InlineData(RoadKind.Street, RoadKind.Avenue, 5)]
        public void HalfDegreeSurvey(RoadKind first, RoadKind second, int degree)
        {
            for (int step = 50; step <= 670; step++)
            {
                float angle = step * .5f;
                var n = new RoadNetworkV2(512, 64); var id = n.AddNode(default);
                Arm(n, id, 0, first);
                Arm(n, id, angle, second, true);
                // Distribute remaining arms through the larger sector so all requested angles are
                // exercised, including 180 degrees, without inserting two coincident roads.
                float start = angle <= 180 ? angle : 0;
                float span = Math.Max(angle, 360 - angle);
                for (int j = 1; j <= degree - 2; j++)
                    Arm(n, id, start + span * j / (degree - 1), j % 2 == 0 ? second : first);
                try { Seams(n, JunctionSolver.Solve(n, id)); }
                catch (Exception e) { throw new InvalidOperationException($"Survey {first}/{second}, degree {degree}, {angle} degrees.", e); }
            }
        }

        [Theory]
        [InlineData(4)]
        [InlineData(6)]
        public void CrossingThroughRoutes(int degree)
        {
            var n = new RoadNetworkV2();
            var id = n.AddNode(new Vec3(1400, 0, 1500));
            for (int i = 0; i < degree / 2; i++)
            {
                float angle = 25 + 47 * i;
                var kind = i == 0 ? RoadKind.Avenue : RoadKind.Street;
                Arm(n, id, angle, kind, bend: 9);
                Arm(n, id, angle + 180, kind, true, bend: -6);
            }
            var geometry = JunctionSolver.Solve(n, id);
            Assert.Equal(degree, geometry.StopLines.Length);
            Seams(n, geometry);
        }

        [Fact]
        public void ReflexJunctionAt720Headings()
        {
            for (int i = 0; i < 720; i++)
            {
                float heading = i * .5f;
                var n = new RoadNetworkV2(512, 64);
                var id = n.AddNode(new Vec3(96, 0, 96));
                Arm(n, id, heading, RoadKind.Highway);
                Arm(n, id, heading + 42, RoadKind.HighwayRamp, true);
                Arm(n, id, heading + 135, RoadKind.Street);
                Seams(n, JunctionSolver.Solve(n, id));
            }
        }

        [Fact]
        public void ShortEdgeKeepsBodyBetweenTwoTapers()
        {
            var n = new RoadNetworkV2(); var id = n.AddNode(default);
            var middle = Arm(n, id, 0, RoadKind.Street, length: 6);
            n.TryGetEdge(middle, out var edge);
            Arm(n, id, 180, RoadKind.Avenue);
            Arm(n, edge.EndNode, 0, RoadKind.Avenue);
            JunctionSolver.GetEdgeTrims(n, middle, out float start, out float end);
            Assert.Equal(edge.Length * .42f, start); Assert.Equal(start, end);
            Seams(n, JunctionSolver.Solve(n, id)); Seams(n, JunctionSolver.Solve(n, edge.EndNode));
        }

        [Fact]
        public void StandaloneClippingAcceptsEitherWindingAndRejectsCrossings()
        {
            var p = new[] { new Vec2(0, 0), new Vec2(4, 0), new Vec2(4, 2), new Vec2(2, 1), new Vec2(0, 2) };
            var indices = new List<int>();
            for (int i = 0; i < 2; i++)
            {
                Assert.True(JunctionSolver.TriangulatePolygon(p, indices)); Assert.Equal(9, indices.Count);
                for (int j = 0; j < indices.Count; j += 3) Assert.True(Turn(p[indices[j]], p[indices[j + 1]], p[indices[j + 2]]) > 0);
                Array.Reverse(p);
            }
            Assert.False(JunctionSolver.TriangulatePolygon(new[] { p[0], p[2], p[4], p[1] }, indices));
            Assert.Empty(indices);
        }

        [Theory]
        [InlineData(RoadKind.Street, RoadElevationMode.Ground, true)]
        [InlineData(RoadKind.Highway, RoadElevationMode.Ground, false)]
        [InlineData(RoadKind.HighwayRamp, RoadElevationMode.Elevated, false)]
        [InlineData(RoadKind.Street, RoadElevationMode.Bridge, false)]
        public void Terminal(RoadKind kind, RoadElevationMode elevation, bool round)
        {
            var n = new RoadNetworkV2(); var id = n.AddNode(default);
            Arm(n, id, 0, kind, true, elevation);
            var g = JunctionSolver.Solve(n, id);
            Assert.Equal(JunctionKind.DeadEnd, g.Kind);
            Assert.Equal(0, g.Arms[0].TrimDistance);
            if (round)
            {
                Assert.InRange(g.OuterPolygon.Length, 13, 17);
                Seams(n, g);
                foreach (var p in g.OuterPolygon) Assert.InRange(p.Length, g.Arms[0].HalfWidth - .001f, g.Arms[0].HalfWidth + .001f);
            }
            else { Assert.Empty(g.OuterPolygon); Assert.Empty(g.RoadwayTriangles); }
        }

        [Fact]
        public void SlopingCapFollowsTheElevatedRoadGrade()
        {
            var network = new RoadNetworkV2();
            var node = network.AddNode(new Vec3(30, 12, 20));
            Arm(network, node, 73, RoadKind.Street, elevation: RoadElevationMode.Elevated, grade: .09f);
            var geometry = JunctionSolver.Solve(network, node);
            foreach (var point in geometry.OuterPolygon)
                Assert.InRange(Math.Abs(Vec3.Dot(point - geometry.Center, geometry.PlaneNormal)), 0, .001f);
        }

        [Fact]
        public void StraightAndTaper()
        {
            var n = new RoadNetworkV2(); var id = n.AddNode(default);
            var e = Arm(n, id, 0, RoadKind.Street); var other = Arm(n, id, 179, RoadKind.Street, true);
            var g = JunctionSolver.Solve(n, id);
            Assert.Equal(JunctionKind.StraightThrough, g.Kind); Assert.Empty(g.RoadwayPolygon);
            Assert.True(n.TryGetEdge(other, out var edge)); edge.Kind = RoadKind.Avenue; n.UpdateEdge(edge);
            g = JunctionSolver.Solve(n, id); Assert.Equal(JunctionKind.Transition, g.Kind);
            JunctionSolver.GetEdgeTrims(n, e, out float start, out float end);
            Assert.InRange(start, 6, 8); Assert.Equal(0, end);
            Seams(n, g);
        }

        [Theory]
        [InlineData(RoadElevationMode.Ground)]
        [InlineData(RoadElevationMode.Elevated)]
        public void SlopingCurvedMouthsAndMarkings(RoadElevationMode mode)
        {
            var terrain = new ContinuousHeightmap(65, 4);
            for (int i = 0; i < 65 * 65; i++) terrain.SetHeight(i, (i % 65) * .4f);
            var n = new RoadNetworkV2(); float y = terrain.SampleHeight(50, 50) + (mode == RoadElevationMode.Ground ? 0 : 14);
            var id = n.AddNode(new Vec3(50, y, 50));
            var kinds = new[] { RoadKind.Street, RoadKind.Avenue, RoadKind.Boulevard, RoadKind.Highway, RoadKind.HighwayRamp };
            for (int i = 0; i < 5; i++) Arm(n, id, 72 * i, kinds[i], i % 2 == 1, mode, .1f * MathF.Sin(72 * i * MathF.PI / 180), 5);
            var g = JunctionSolver.Solve(n, id, terrain);
            Assert.Equal(y, g.Center.Y); Assert.True(g.PlaneNormal.Y > .98f && g.PlaneNormal.X < -.08f);
            Assert.Equal(5, g.StopLines.Length); Assert.Equal(3, g.Crosswalks.Length);
            foreach (var s in g.StopLines) Assert.InRange(Math.Abs(Vec3.Dot(s.Left - s.Right, s.OutwardTangent)), 0, .0001f);
            foreach (var c in g.Crosswalks)
            {
                n.TryGetEdge(c.EdgeId, out var edge); Assert.True(RoadProfile.Get(edge.Kind).SidewalkWidth > 0);
                Assert.InRange(Math.Abs(Vec3.Dot(c.Left - c.Right, c.OutwardTangent)), 0, .0001f);
            }
            Seams(n, g);
        }
    }
}
