using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2JunctionSolverTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HighwayTaperClipsAtTheActualMainlineShoulder(bool oneWay)
        {
            var highway = new RoadEdge
            {
                Curve = CubicBezier3D.Line(new Vec3(20f, 5f, 100f), new Vec3(220f, 5f, 100f)),
                Kind = RoadKind.Highway,
                LaneFlags = CustomHighwayFlags(oneWay)
            };
            float shoulder = RoadProfile.Get(highway).RoadwayHalfWidth;
            var center = new Vec3(120f, 5f, 100f + shoulder);
            JunctionSolver.ClipHighwayTaper(highway, center, new Vec3(0f, 0f, 1f), 2f,
                out float left, out float right, out _, out bool joined);
            Assert.Equal(0f, left, 3);
            Assert.Equal(2f, right);
            Assert.True(joined);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HighwayTaperTrimsRampToTheActualMainlineOuterLane(bool oneWay)
        {
            var network = new RoadNetworkV2();
            var center = new Vec3(100f, 0f, 100f);
            var highwayEnd = new Vec3(220f, 0f, 100f);
            var rampEnd = new Vec3(100f, 0f, 220f);
            var node = network.AddNode(center);
            byte flags = CustomHighwayFlags(oneWay);
            network.AddEdge(node, network.AddNode(highwayEnd), CubicBezier3D.Line(center, highwayEnd), RoadKind.Highway,
                RoadElevationMode.Ground, flags);
            network.AddEdge(node, network.AddNode(rampEnd), CubicBezier3D.Line(center, rampEnd), RoadKind.HighwayRamp,
                RoadElevationMode.Ground, RoadNetworkV2.HighwayTaperFlag);

            var geometry = JunctionSolver.Solve(network, node);
            Assert.Equal(JunctionKind.HighwayTaper, geometry.Kind);
            var ramp = Assert.Single(geometry.Arms, arm => arm.Kind == RoadKind.HighwayRamp);
            var lanes = RoadProfile.Get(RoadKind.Highway, flags).Lanes;
            Assert.Equal(MathF.Ceiling(lanes[lanes.Length - 1].LateralOffset), ramp.TrimDistance);
        }

        private static byte CustomHighwayFlags(bool oneWay) => oneWay ? RoadProfile.EncodeOneWayHighwayFlags(2) :
            RoadProfile.EncodeLaneFlags(0, 6, hasTrees: false);

        private static EntityId Arm(RoadNetworkV2 net, EntityId node, float degrees, RoadKind kind,
            bool reverse = false, RoadElevationMode elevation = RoadElevationMode.Ground, float grade = 0, float bend = 0, float length = 180, byte lanes = 0)
        {
            net.TryGetNode(node, out var n);
            float angle = degrees * MathF.PI / 180;
            var delta = new Vec3(MathF.Sin(angle), grade, MathF.Cos(angle)) * length;
            var offset = new Vec3(MathF.Cos(angle), 0, -MathF.Sin(angle)) * bend;
            var p = n.Position;
            var curve = new CubicBezier3D(p, p + delta / 3, p + delta * (2f / 3) + offset, p + delta);
            var end = net.AddNode(curve.P3);
            return reverse ? net.AddEdge(end, node, curve.Reversed(), kind, elevation, lanes) : net.AddEdge(node, end, curve, kind, elevation, lanes);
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

        private static double Area(Vec3[] points)
        {
            double area = 0;
            for (int i = 1; i + 1 < points.Length; i++)
                area += Turn(Flat(points[0]), Flat(points[i]), Flat(points[i + 1])) / 2;
            return Math.Abs(area);
        }

        [Theory]
        [InlineData(20, 73, false)]
        [InlineData(25, 0, true)]
        [InlineData(45, 37, true)]
        [InlineData(90, 0, true)]
        public void DiamondRampTerminalHasCompactFootprintAndRampOnlyStopLine(float angle, float heading, bool separateRamp)
        {
            var network = new RoadNetworkV2();
            var node = network.AddNode(new Vec3(160, 0, 160));
            Arm(network, node, heading, RoadKind.Avenue);
            Arm(network, node, heading + 180, RoadKind.Avenue, reverse: true);
            var ramp = Arm(network, node, heading + angle, RoadKind.HighwayRamp, reverse: true);
            var g = JunctionSolver.SolveForRendering(network, node);
            float avenue = RoadProfile.Get(RoadKind.Avenue).HalfWidth;
            float rampWidth = RoadProfile.Get(RoadKind.HighwayRamp).HalfWidth;
            if (angle >= RoadIntersectionMath.MinIntersectionAngleDeg)
                Console.WriteLine(Describe("Original", JunctionSolver.Solve(network, node)));
            var diagnostics = Describe("Rendered", g);
            Console.WriteLine(diagnostics);
            float limit = 2 * (avenue + rampWidth);
            // One avenue width times the combined avenue and ramp widths.
            Assert.True(Area(g.RoadwayPolygon) <= 2 * avenue * limit, diagnostics);
            float radiusLimit = MathF.Sqrt(limit * limit + avenue * avenue) + .01f;
            Bounded(g.RoadwayPolygon);
            Bounded(g.OuterPolygon);
            Polygon(g.RoadwayPolygon, g.RoadwayTriangles);
            Polygon(g.OuterPolygon, g.OuterTriangles);
            if (separateRamp) Assert.Equal(ramp, Assert.Single(g.StopLines).EdgeId);
            else Assert.Empty(g.StopLines);
            Assert.Empty(g.Crosswalks);
            Assert.Equal(3, g.Fillets.Length);
            CheckRenderMouths(network, g);

            void Bounded(Vec3[] polygon)
            {
                foreach (var point in polygon)
                    Assert.True((Flat(point) - Flat(g.Center)).Length <= radiusLimit, diagnostics);
            }

            string Describe(string phase, JunctionGeometry geometry) =>
                $"{phase}: angle={angle} deg, widths={2 * avenue:F2}/{2 * rampWidth:F2} m, " +
                $"area={Area(geometry.RoadwayPolygon):F2} m^2, trims=[{string.Join(", ", Array.ConvertAll(geometry.Arms, a => a.TrimDistance.ToString("F2")))}] m, " +
                $"polygon=[{string.Join(", ", Array.ConvertAll(geometry.RoadwayPolygon, p => $"({p.X - g.Center.X:F2}, {p.Z - g.Center.Z:F2})"))}]";
        }

        [Fact]
        public void RiverDeltaDiamondCurbsClearTheRampOpenings()
        {
            var city = RestoredCityV2.Create(new MapSpec(MapStyle.RiverDelta, 720461,
                generatorVersion: RealTerrainCatalog.Revision), 80000);
            Assert.Equal(RealTerrainCatalog.Revision, city.Terrain.TerrainRevision);
            var nodes = new List<EntityId>();
            city.Roads.CopyNodeIds(nodes);
            int terminals = 0;
            var overlaps = new List<string>();
            foreach (var id in nodes)
            {
                var junction = JunctionSolver.SolveForRendering(city.Roads, id, city.Terrain);
                if (junction.ThroughArmA < 0) continue;
                terminals++;
                Assert.Equal(4, junction.Fillets.Length);
                Polygon(junction.RoadwayPolygon, junction.RoadwayTriangles);
                foreach (var ramp in junction.Arms)
                {
                    if (ramp.Kind != RoadKind.HighwayRamp) continue;
                    Assert.True(city.Roads.TryGetEdge(ramp.EdgeId, out var edge));
                    int samples = (int)MathF.Ceiling(Math.Min(ramp.TrimDistance + 3, edge.Length) / .25f);
                    for (int i = 0; i <= samples; i++)
                    {
                        float d = Math.Min(i * .25f, edge.Length);
                        edge.Curve.SampleAtDistance(ramp.IsStartOfEdge ? d : edge.Length - d, out var center, out var tangent);
                        var right = new Vec3(tangent.Z, 0, -tangent.X).Normalized;
                        for (float offset = -ramp.RoadwayHalfWidth + .1f; offset < ramp.RoadwayHalfWidth - .1f; offset += .25f)
                        {
                            var point = center + right * offset;
                            if (!WithinCurb(junction, Flat(point))) continue;
                            overlaps.Add($"Ramp {ramp.EdgeId}, d={d:F2}/{ramp.TrimDistance:F2} m, offset={offset:F2} m, at ({point.X:F2}, {point.Z:F2})");
                            break;
                        }
                    }
                }
            }
            Assert.Equal(2, terminals);
            Assert.True(overlaps.Count == 0, string.Join(Environment.NewLine, overlaps));

            static bool WithinCurb(JunctionGeometry junction, Vec2 point)
            {
                foreach (var arc in junction.Fillets)
                    for (int i = 1; i < arc.RoadwayPoints.Length; i++)
                    {
                        var a = Flat(arc.RoadwayPoints[i - 1]); var b = Flat(arc.RoadwayPoints[i]);
                        var c = Flat(arc.OuterPoints[i]); var d = Flat(arc.OuterPoints[i - 1]);
                        if (Inside(a, b, c) || Inside(a, c, d)) return true;
                    }
                return false;

                bool Inside(Vec2 a, Vec2 b, Vec2 c)
                {
                    double sign = Math.Sign(Turn(a, b, c));
                    return sign * Turn(a, b, point) > .001 && sign * Turn(b, c, point) > .001 &&
                        sign * Turn(c, a, point) > .001;
                }
            }
        }

        private static void CheckRenderMouths(RoadNetworkV2 network, JunctionGeometry geometry)
        {
            foreach (var arm in geometry.Arms)
            {
                JunctionSolver.GetRenderEdgeTrims(network, arm.EdgeId, out float start, out float end,
                    out bool throughStart, out bool throughEnd);
                Assert.InRange(Math.Abs((arm.IsStartOfEdge ? start : end) - arm.TrimDistance), 0, .001f);
                Assert.Equal(arm.Kind != RoadKind.HighwayRamp, arm.IsStartOfEdge ? throughStart : throughEnd);
                CheckMouth(geometry.RoadwayPolygon, arm.LeftRoadwayEdge, arm.RightRoadwayEdge);
                CheckMouth(geometry.OuterPolygon, arm.LeftOuterEdge, arm.RightOuterEdge);
            }

            static void CheckMouth(Vec3[] polygon, Vec3 left, Vec3 right)
            {
                int i = Array.FindIndex(polygon, point => Vec3.Distance(point, left) < .001f);
                Assert.True(i >= 0);
                Close(right, polygon[(i + 1) % polygon.Length]);
            }
        }

        [Fact]
        public void OrdinaryFourWayHasRoundedFullWidthMouths()
        {
            var network = new RoadNetworkV2();
            var node = network.AddNode(new Vec3(160, 0, 160));
            for (int i = 0; i < 4; i++) Arm(network, node, 90 * i, RoadKind.Street);
            var g = JunctionSolver.Solve(network, node);
            var rendered = JunctionSolver.SolveForRendering(network, node);
            var profile = RoadProfile.Get(RoadKind.Street);
            float roadway = profile.RoadwayHalfWidth * 2f;
            float sidewalkEdge = profile.HalfWidth * 2f;
            Assert.InRange(Area(rendered.RoadwayPolygon), roadway * roadway, 4 * roadway * roadway);
            Assert.InRange(Area(rendered.OuterPolygon), sidewalkEdge * sidewalkEdge, 4 * sidewalkEdge * sidewalkEdge);
            Assert.Equal(4, rendered.Fillets.Length);
            foreach (var corner in rendered.Fillets)
            {
                var middle = corner.RoadwayPoints[4];
                Assert.True(Vec3.Cross(middle - corner.RoadwayPoints[1],
                    corner.RoadwayPoints[7] - middle).Length > 1f);
            }
            SameOutline(g.RoadwayPolygon, rendered.RoadwayPolygon);
            SameOutline(g.OuterPolygon, rendered.OuterPolygon);
            Assert.Equal(4, rendered.StopLines.Length);
            Seams(network, rendered);

            static void SameOutline(Vec3[] expected, Vec3[] actual)
            {
                Assert.Equal(expected.Length, actual.Length);
                for (int i = 0; i < expected.Length; i++) Close(expected[i], actual[i]);
            }
        }

        public static IEnumerable<object[]> SkewedStreetCorners()
        {
            foreach (int degree in new[] { 3, 4 })
            foreach (int angle in new[] { 25, 45, 135, 155 })
            foreach (var widths in new[] { (2, 2), (4, 4), (6, 6), (2, 4), (2, 6), (4, 6) })
                yield return new object[] { degree, angle, widths.Item1, widths.Item2 };
        }

        [Theory]
        [MemberData(nameof(SkewedStreetCorners))]
        public void SkewedStreetJunctionKeepsPairedCurbsAndNoOverlappingCrosswalk(int degree, int angle, int lanesA, int lanesB)
        {
            var network = new RoadNetworkV2(512);
            var node = network.AddNode(new Vec3(256, 0, 256));
            byte a = RoadProfile.EncodeLaneFlags(0, lanesA, false), b = RoadProfile.EncodeLaneFlags(0, lanesB, false);
            Arm(network, node, 0, RoadKind.Street, length: 215, lanes: a);
            Arm(network, node, 180, RoadKind.Street, length: 215, lanes: a);
            Arm(network, node, angle, RoadKind.Street, length: 215, lanes: b);
            if (degree == 4) Arm(network, node, 180 + angle, RoadKind.Street, length: 215, lanes: b);
            var g = JunctionSolver.SolveForRendering(network, node);
            Assert.Equal(degree, g.Fillets.Length);
            var road = Array.ConvertAll(g.RoadwayPolygon, p => new Vec2(p.X, p.Z));
            var outer = Array.ConvertAll(g.OuterPolygon, p => new Vec2(p.X, p.Z));
            var triangles = new List<int>();
            Assert.True(JunctionSolver.TriangulatePolygon(road, triangles));
            Assert.Equal((road.Length - 2) * 3, g.RoadwayTriangles.Length);
            Assert.True(JunctionSolver.TriangulatePolygon(outer, triangles));
            Assert.Equal((outer.Length - 2) * 3, g.OuterTriangles.Length);
            Seams(network, g);
            foreach (var f in g.Fillets)
            {
                Assert.Equal(f.RoadwayPoints.Length, f.OuterPoints.Length);
                var start = g.Arms[f.ArmIndexA];
                var end = g.Arms[f.ArmIndexB];
                Assert.InRange(Vec3.Dot((f.RoadwayPoints[1] - f.RoadwayPoints[0]).Normalized,
                    start.OutwardTangent * -1), .998f, 1.00001f);
                int last = f.RoadwayPoints.Length - 1;
                Assert.InRange(Vec3.Dot((f.RoadwayPoints[last] - f.RoadwayPoints[last - 1]).Normalized,
                    end.OutwardTangent), .998f, 1.00001f);
                for (int i = 1; i < last; i++)
                    Assert.InRange((f.RoadwayPoints[i] - f.OuterPoints[i]).Length,
                        Math.Min(start.SidewalkWidth, end.SidewalkWidth) - .02f,
                        Math.Max(start.SidewalkWidth, end.SidewalkWidth) + .02f);
            }
            Assert.Equal(degree, g.Crosswalks.Length);
            foreach (var crossing in g.Crosswalks)
            {
                Assert.InRange(Vec3.Dot((crossing.Right - crossing.Left).Normalized, crossing.OutwardTangent), -.001f, .001f);
                Assert.False(Geometry2D.PointInPolygon(new Vec2(crossing.Center.X, crossing.Center.Z), road));
            }
        }

        [Theory]
        [InlineData(2, 4, 60)]
        [InlineData(2, 4, 90)]
        [InlineData(2, 4, 120)]
        [InlineData(4, 6, 60)]
        [InlineData(4, 6, 90)]
        [InlineData(4, 6, 120)]
        [InlineData(2, 6, 60)]
        [InlineData(2, 6, 90)]
        [InlineData(2, 6, 120)]
        public void MixedWidthTCurbsFollowOneArcAndKeepTheirSeams(byte mainLanes, byte branchLanes, float angle)
        {
            var network = new RoadNetworkV2();
            var node = network.AddNode(new Vec3(256, 0, 256));
            var main = Arm(network, node, 0, RoadKind.Street, lanes: mainLanes, length: 70);
            Arm(network, node, 180, RoadKind.Street, reverse: true, lanes: mainLanes, length: 70);
            var branch = Arm(network, node, angle, RoadKind.Street, lanes: branchLanes, length: 50);
            var geometry = JunctionSolver.SolveForRendering(network, node);
            Assert.Equal(3, geometry.Fillets.Length);
            Seams(network, geometry);
            var corner = Assert.Single(geometry.Fillets, arc => geometry.Arms[arc.ArmIndexA].EdgeId == main &&
                geometry.Arms[arc.ArmIndexB].EdgeId == branch);
            var road = corner.RoadwayPoints;
            var curb = corner.OuterPoints;
            // Corresponding samples follow the same radial directions, without skewed sidewalk quads.
            for (int i = 3; i <= 5; i++)
                Assert.InRange(MathF.Abs(Vec3.Dot((curb[i] - road[i]).Normalized,
                    (road[i + 1] - road[i - 1]).Normalized)), 0f, .002f);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MedianEndsBesideOneCrosswalkAtTheDividedMouth(bool reverse)
        {
            var network = new RoadNetworkV2();
            var node = network.AddNode(new Vec3(256, 0, 256));
            Arm(network, node, 0, RoadKind.Street, !reverse, lanes: 2);
            var divided = Arm(network, node, 110, RoadKind.Street, reverse, lanes: 6);
            var geometry = JunctionSolver.SolveForRendering(network, node);
            Assert.Equal(JunctionKind.Transition, geometry.Kind);
            var crossing = Assert.Single(geometry.Crosswalks);
            var arm = Assert.Single(geometry.Arms, candidate => candidate.EdgeId == divided);
            Assert.Equal(divided, crossing.EdgeId);
            Assert.Equal(JunctionSolver.JunctionMedianSetback, arm.MedianSetback);
            Assert.True(network.TryGetEdge(divided, out var edge));
            JunctionSolver.GetRenderEdgeMouths(network, edge, out var start, out var end, out _, out _);
            Assert.Equal(arm.MedianSetback, (arm.IsStartOfEdge ? start : end).MedianSetback);
            Assert.Equal(0f, (arm.IsStartOfEdge ? end : start).MedianSetback);
            Assert.True(crossing.Width + (crossing.Center - arm.CenterAtTrim).Length < arm.MedianSetback);
            Assert.InRange(Vec3.Dot(crossing.Center - arm.CenterAtTrim, arm.OutwardTangent), .01f, .5f);
            Assert.Equal(arm.RoadwayHalfWidth * 2, (crossing.Right - crossing.Left).Length, 3);
            Assert.Empty(geometry.StopLines);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SharpTwoToSixLaneBendStartsTheInsideCurbBeforeTheCorner(bool reverse)
        {
            var network = new RoadNetworkV2();
            var node = network.AddNode(new Vec3(256, 0, 256));
            var narrow = Arm(network, node, 0, RoadKind.Street, !reverse, length: 70, lanes: 2);
            var wide = Arm(network, node, 110, RoadKind.Street, reverse, length: 70, lanes: 6);

            var geometry = JunctionSolver.SolveForRendering(network, node);
            Assert.Equal(JunctionKind.Transition, geometry.Kind);
            var inner = Assert.Single(geometry.Fillets, arc => geometry.Arms[arc.ArmIndexA].EdgeId == narrow &&
                geometry.Arms[arc.ArmIndexB].EdgeId == wide);
            Assert.InRange(geometry.Arms[inner.ArmIndexA].TrimDistance, 24f, 29.4f);
            Assert.True(inner.OuterPoints.Length >= 15);
            var road = inner.RoadwayPoints;
            var curb = inner.OuterPoints;
            int midpoint = road.Length / 2;
            Assert.InRange(MathF.Abs(Vec3.Dot((curb[midpoint] - road[midpoint]).Normalized,
                (road[midpoint + 1] - road[midpoint - 1]).Normalized)), 0f, .002f);
            Seams(network, geometry);
            Assert.Equal(wide, Assert.Single(geometry.Crosswalks).EdgeId);
        }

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
                Check(arc.ArmIndexB, -1, arc.OuterPoints.Length - 1);
                void Check(int index, int side, int sample)
                {
                    var a = g.Arms[index];
                    Assert.True(net.TryGetEdge(a.EdgeId, out var edge));
                    edge.Curve.SampleAtDistance(a.IsStartOfEdge ? a.TrimDistance : edge.Length - a.TrimDistance, out var p, out var t);
                    if (!a.IsStartOfEdge) t = t * -1;
                    var offset = new Vec3(t.Z, 0, -t.X).Normalized * side;
                    Close(p, a.CenterAtTrim); Close(t, a.OutwardTangent);
                    int neighbor = sample == 0 ? 1 : sample - 1;
                    CheckTangent(arc.OuterPoints[sample] - arc.OuterPoints[neighbor], t);
                    CheckTangent(arc.RoadwayPoints[sample] - arc.RoadwayPoints[neighbor], t);
                    Close(p + offset * RoadProfile.Get(edge).HalfWidth, arc.OuterPoints[sample]);
                    Close(p + offset * RoadProfile.Get(edge).RoadwayHalfWidth, arc.RoadwayPoints[sample]);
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

        [Theory]
        [InlineData(5)]
        [InlineData(10)]
        public void ElevatedDiamondMeetsTheAvenueAtItsTrimmedMouths(float height)
        {
            var network = new RoadNetworkV2();
            var terrain = new ContinuousHeightmap();
            var from = new Vec3(100, height, 300); var to = new Vec3(600, height, 300);
            var highway = network.AddEdge(network.AddNode(from), network.AddNode(to),
                CubicBezier3D.Line(from, to), RoadKind.Highway, RoadElevationMode.Elevated);
            Assert.True(RoadBuilderV2.TryPlaceDiamondInterchange(network, terrain, highway, .5f, 80, RoadKind.Avenue,
                out _, out var failure), failure.ToString());
            var nodes = new List<EntityId>();
            network.QueryNodesInRadius(new Vec2(350, 300), 53, nodes);
            Assert.Equal(2, nodes.Count);
            foreach (var node in nodes)
            {
                var junction = JunctionSolver.Solve(network, node, terrain);
                Assert.Equal(4, junction.Arms.Length);
                Seams(network, junction);
                Bounded(junction.RoadwayPolygon, false);
                Bounded(junction.OuterPolygon, true);
                CheckGuardrails(junction, false);

                var rendered = JunctionSolver.SolveForRendering(network, node, terrain);
                Assert.Equal(4, rendered.Fillets.Length);
                var stop = Assert.Single(rendered.StopLines);
                Assert.Equal(RoadKind.HighwayRamp, Array.Find(rendered.Arms, a => a.EdgeId == stop.EdgeId).Kind);
                Polygon(rendered.RoadwayPolygon, rendered.RoadwayTriangles);
                Polygon(rendered.OuterPolygon, rendered.OuterTriangles);
                CheckRenderMouths(network, rendered);
                CheckGuardrails(rendered, true);

                void Bounded(Vec3[] polygon, bool outer)
                {
                    float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
                    foreach (var arm in junction.Arms)
                    {
                        var left = outer ? arm.LeftOuterEdge : arm.LeftRoadwayEdge;
                        var right = outer ? arm.RightOuterEdge : arm.RightRoadwayEdge;
                        minX = Math.Min(minX, Math.Min(left.X, right.X));
                        minZ = Math.Min(minZ, Math.Min(left.Z, right.Z));
                        maxX = Math.Max(maxX, Math.Max(left.X, right.X));
                        maxZ = Math.Max(maxZ, Math.Max(left.Z, right.Z));
                        int i = Array.FindIndex(polygon, p => Vec3.Distance(p, left) < .001f);
                        Assert.True(i >= 0);
                        Close(right, polygon[(i + 1) % polygon.Length]);
                    }
                    foreach (var p in polygon)
                    {
                        Assert.InRange(p.X, minX - .001f, maxX + .001f);
                        Assert.InRange(p.Z, minZ - .001f, maxZ + .001f);
                    }
                }

                void CheckGuardrails(JunctionGeometry geometry, bool forRendering)
                {
                    int count = 0;
                    foreach (var arm in geometry.Arms)
                    {
                        if (arm.Kind != RoadKind.HighwayRamp) continue;
                        Assert.True(network.TryGetEdge(arm.EdgeId, out var ramp));
                        float trimStart, trimEnd;
                        if (forRendering)
                            JunctionSolver.GetRenderEdgeTrims(network, ramp.Id, out trimStart, out trimEnd, out _, out _);
                        else
                            JunctionSolver.GetEdgeTrims(network, ramp.Id, out trimStart, out trimEnd, terrain);
                        float start = trimStart + JunctionSolver.GuardrailSetback;
                        float end = ramp.Length - trimEnd - JunctionSolver.GuardrailSetback;
                        for (float s = start; s < end;)
                        {
                            float next = Math.Min(end, s + 2);
                            foreach (int side in new[] { -1, 1 })
                            {
                                var a = Side(s, side); var b = Side(next, side);
                                if (!JunctionSolver.TryGuardrailSpan(terrain, a, b, out float first, out float last)) continue;
                                count++;
                                var left = Vec3.Lerp(a, b, first); var right = Vec3.Lerp(a, b, last);
                                Assert.True(left.Y >= .999f && right.Y >= .999f);
                                for (int i = 0; i < geometry.OuterPolygon.Length; i++)
                                    Assert.False(Geometry2D.SegmentsIntersect(Flat(left), Flat(right), Flat(geometry.OuterPolygon[i]),
                                        Flat(geometry.OuterPolygon[(i + 1) % geometry.OuterPolygon.Length]), out _, out _, out _));
                                foreach (var other in geometry.Arms)
                                {
                                    if (other.EdgeId == arm.EdgeId) continue;
                                    Assert.True(network.TryGetEdge(other.EdgeId, out var road));
                                    var far = other.IsStartOfEdge ? road.Curve.P3 : road.Curve.P0;
                                    var direction = (Flat(far) - Flat(other.CenterAtTrim)).Normalized;
                                    var sideOffset = direction.PerpLeft * (other.RoadwayHalfWidth + .1f);
                                    var mouth = Flat(other.CenterAtTrim); var tip = Flat(far);
                                    var corners = new[] { mouth - sideOffset, tip - sideOffset, tip + sideOffset, mouth + sideOffset };
                                    for (int i = 0; i < corners.Length; i++)
                                        Assert.False(Geometry2D.SegmentsIntersect(Flat(left), Flat(right), corners[i],
                                            corners[(i + 1) % corners.Length], out _, out _, out _));
                                    var relative = Flat(left) - mouth;
                                    Assert.False(Vec2.Dot(relative, direction) >= 0 && Vec2.Dot(Flat(left) - tip, direction) <= 0 &&
                                        Math.Abs(Vec2.Dot(relative, direction.PerpLeft)) <= other.RoadwayHalfWidth + .1f);
                                }
                            }
                            s = next;
                        }

                        Vec3 Side(float distance, int side)
                        {
                            ramp.Curve.SampleAtDistance(distance, out var p, out var t);
                            return p + new Vec3(t.Z, 0, -t.X).Normalized * (arm.HalfWidth * side);
                        }
                    }
                    Assert.True(count > 0);
                }
            }
        }

        [Fact]
        public void GuardrailEndsAtOneMeterOfLocalTerrainClearance()
        {
            var terrain = new ContinuousHeightmap();
            var high = new Vec3(30, 1.1f, 20);
            var low = new Vec3(32, .9f, 20);
            Assert.True(JunctionSolver.TryGuardrailSpan(terrain, high, low, out float start, out float end));
            Assert.Equal(0, start);
            Assert.InRange(end, .498f, .5f);
            Assert.True(JunctionSolver.TryGuardrailSpan(terrain, low, high, out start, out end));
            Assert.InRange(start, .5f, .502f);
            Assert.Equal(1, end);
            Assert.False(JunctionSolver.TryGuardrailSpan(terrain, low, new Vec3(34, .8f, 20), out _, out _));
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
        public void StraightStreetWithDifferentLaneCountsHasAFullWidthTransition()
        {
            var roads = new RoadNetworkV2();
            var joint = roads.AddNode(new Vec3(100, 0, 100));
            Arm(roads, joint, 0, RoadKind.Street);
            var wider = Arm(roads, joint, 180, RoadKind.Street, true);
            Assert.True(roads.TryGetEdge(wider, out var edge));
            edge.LaneFlags = RoadProfile.EncodeLaneFlags(edge.LaneFlags, 4, false);
            roads.UpdateEdge(edge);

            var junction = JunctionSolver.SolveForRendering(roads, joint);
            Assert.Equal(JunctionKind.Transition, junction.Kind);
            Assert.NotEmpty(junction.RoadwayTriangles);
            Seams(roads, junction);
        }

        [Theory]
        [InlineData(4, 0, false, 4)]
        [InlineData(4, .3f, false, 4)]
        [InlineData(4, .3f, true, 4)]
        [InlineData(4, 1.35f, false, 4)]
        [InlineData(4, 1.35f, true, 4)]
        [InlineData(2, .45f, false, 4)]
        [InlineData(4, .3f, false, 2)]
        [InlineData(4, .3f, true, 6)]
        [InlineData(4, 1.35f, true, 4, .04f)]
        [InlineData(4, 0, false, 4, .04f)]
        public void FillGapBetweenTwoTerminals(float run, float shift, bool reverse, int lanes, float grade = 0)
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var kind = lanes == 2 ? RoadKind.Street : RoadKind.Avenue;
            byte flags = RoadProfile.EncodeLaneFlags(0, lanes, false, false);
            if (grade > 0)
                for (int i = 0; i < 129 * 129; i++)
                    terrain.SetHeight(i, (i / 129) * 4 * grade);
            var center = new Vec3(240, 240 * grade, 240);
            var a = center - new Vec3(run, run * grade, shift) * .5f;
            var b = center + new Vec3(run, run * grade, shift) * .5f;
            var west = new Vec3(105, 105 * grade, 240);
            var east = new Vec3(375, 375 * grade, 240);
            var left = roads.AddNode(a);
            var right = roads.AddNode(b);
            roads.AddEdge(roads.AddNode(west), left, CubicBezier3D.Line(west, a), kind, RoadElevationMode.Ground, flags);
            roads.AddEdge(right, roads.AddNode(east), CubicBezier3D.Line(b, east), kind, RoadElevationMode.Ground, flags);
            var request = new RoadBuildRequest
            {
                Kind = kind, LaneFlags = flags, Budget = 100000,
                Curve = reverse ? CubicBezier3D.Line(b, a) : CubicBezier3D.Line(a, b),
                StartNode = reverse ? right : left, EndNode = reverse ? left : right
            };
            RoadBuilderV2.QuoteRoad(roads, terrain, request, out var plan);
            Assert.True(plan.IsValid, plan.Failure.ToString());
            Assert.Empty(plan.SplitEdges);
            Assert.Single(plan.NewEdges);
            var preview = RoadBuilderV2.MakePreview(plan, out _);
            Assert.True(RoadBuilderV2.CommitRoad(roads, terrain, plan, out var undo));
            Check(roads);
            Check(preview);
            // Filling the gap must not raise the terrain through the existing downhill lanes.
            if (grade > 0)
                for (int x = 220; x <= 236; x += 4)
                    for (int z = 232; z <= 248; z += 4)
                        Assert.True(terrain.SampleHeight(x, z) <= x * grade + .01f,
                            $"Raised approach at ({x},{z}) by {terrain.SampleHeight(x, z) - x * grade:F3} m");
            Assert.True(undo.Undo());
            Assert.Equal(2, roads.EdgeCount);
            Assert.True(undo.Redo());
            Check(roads);

            void Check(RoadNetworkV2 network)
            {
                Assert.Equal(4, network.NodeCount);
                Assert.Equal(3, network.EdgeCount);
                float trimmed = 0;
                foreach (var id in new[] { left, right })
                {
                    var joint = JunctionSolver.SolveForRendering(network, id);
                    Assert.Equal(2, joint.Arms.Length);
                    Assert.Equal(shift == 0 ? JunctionKind.StraightThrough : JunctionKind.Bend, joint.Kind);
                    foreach (var arm in joint.Arms)
                    {
                        Assert.True(network.TryGetEdge(arm.EdgeId, out var edge));
                        if (edge.StartNode == request.StartNode && edge.EndNode == request.EndNode)
                            trimmed += arm.TrimDistance;
                    }
                    if (shift == 0) continue;
                    foreach (var side in joint.Fillets)
                    {
                        var first = joint.Arms[side.ArmIndexA];
                        var last = joint.Arms[side.ArmIndexB];
                        Close(first.RightOuterEdge, side.OuterPoints[0]);
                        Close(last.LeftOuterEdge, side.OuterPoints[^1]);
                        Close(first.RightRoadwayEdge, side.RoadwayPoints[0]);
                        Close(last.LeftRoadwayEdge, side.RoadwayPoints[^1]);
                    }
                    var leftSide = joint.Fillets[0].OuterPoints;
                    var rightSide = joint.Fillets[1].OuterPoints;
                    for (int i = 1; i < leftSide.Length; i++)
                    {
                        var l0 = leftSide[i - 1]; var l1 = leftSide[i];
                        var r0 = rightSide[^i]; var r1 = rightSide[^(i + 1)];
                        Assert.True(Vec3.Cross(l1 - l0, r1 - l0).Y > 0);
                        Assert.True(Vec3.Cross(r1 - l0, r0 - l0).Y > 0);
                    }
                }
                Assert.True(trimmed < request.Curve.Length);
            }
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
        [InlineData(120, 0, RoadElevationMode.Ground)]
        [InlineData(90, 0, RoadElevationMode.Ground)]
        [InlineData(90, 0, RoadElevationMode.Ground, 13)]
        [InlineData(150, 0, RoadElevationMode.Ground)]
        [InlineData(240, 6, RoadElevationMode.Bridge)]
        public void TwoStreetArmsUseOneContinuousBend(float angle, float bend, RoadElevationMode elevation, float length = 180)
        {
            var network = new RoadNetworkV2();
            var node = network.AddNode(new Vec3(100, 12, 100));
            Arm(network, node, 0, RoadKind.Street, elevation: elevation, length: length);
            Arm(network, node, angle, RoadKind.Street, true, elevation, bend: bend, length: length);
            var junction = JunctionSolver.Solve(network, node);
            Assert.Equal(JunctionKind.Bend, junction.Kind);
            Assert.Empty(junction.RoadwayPolygon); Assert.Empty(junction.RoadwayTriangles);
            Assert.Empty(junction.OuterPolygon); Assert.Empty(junction.OuterTriangles);
            Assert.Empty(junction.Crosswalks); Assert.Empty(junction.StopLines);
            Assert.True(junction.Bend.Radius >= RoadProfile.Get(RoadKind.Street).MinTurnRadius);

            foreach (var arc in junction.Fillets)
            {
                var a = junction.Arms[arc.ArmIndexA]; var b = junction.Arms[arc.ArmIndexB];
                CheckBoundary(arc.OuterPoints, a.RightOuterEdge, b.LeftOuterEdge, a.HalfWidth);
                CheckBoundary(arc.RoadwayPoints, a.RightRoadwayEdge, b.LeftRoadwayEdge, a.RoadwayHalfWidth);

                void CheckBoundary(Vec3[] points, Vec3 from, Vec3 to, float width)
                {
                    Close(from, points[0]); Close(to, points[points.Length - 1]);
                    var center = junction.Bend.Center;
                    float radius = Vec2.Distance(RoadIntersectionMath.XZ(from), center);
                    Assert.InRange(Math.Abs(radius - junction.Bend.Radius), width - .001f, width + .001f);
                    for (int i = 0; i < points.Length; i++)
                    {
                        Assert.InRange(Math.Abs(Vec2.Distance(RoadIntersectionMath.XZ(points[i]), center) - radius), 0, .001f);
                        if (i > 0) Assert.InRange((points[i] - points[i - 1]).Length, .01f, 1.01f);
                    }
                }
            }

            var graph = new LaneGraph();
            graph.Build(network);
            Assert.Equal(2, graph.Connectors.Count);
            foreach (var connector in graph.Connectors)
            {
                var incoming = graph.EdgeLanes[connector.Incoming.Index];
                var outgoing = graph.EdgeLanes[connector.Outgoing.Index];
                graph.SampleLane(connector.Id, 0, out var start, out var tangent);
                Close(incoming.EndPos, start); Close(incoming.EndTangent, tangent);
                graph.SampleLane(connector.Id, connector.Length, out var end, out tangent);
                Close(outgoing.StartPos, end); Close(outgoing.StartTangent, tangent);
                float radius = Vec2.Distance(RoadIntersectionMath.XZ(start), junction.Bend.Center);
                for (int i = 1; i < 8; i++)
                {
                    graph.SampleLane(connector.Id, connector.Length * i / 8, out var point, out _);
                    Assert.InRange(Math.Abs(Vec2.Distance(RoadIntersectionMath.XZ(point), junction.Bend.Center) - radius), 0, .001f);
                }
            }
        }

        [Theory]
        [InlineData(RoadKind.Avenue, RoadElevationMode.Ground, false, 30, 120)]
        [InlineData(RoadKind.OneWay, RoadElevationMode.Ground, false, 30, 120)]
        [InlineData(RoadKind.Street, RoadElevationMode.Elevated, false, 30, 120)]
        [InlineData(RoadKind.Street, RoadElevationMode.Ground, true, 30, 120)]
        [InlineData(RoadKind.Street, RoadElevationMode.Ground, false, 13, 90)]
        public void IneligibleBendKeepsTransitionMesh(RoadKind kind, RoadElevationMode elevation, bool trafficLight, float length, float angle)
        {
            var network = new RoadNetworkV2();
            var node = network.AddNode(default, trafficLight);
            var first = Arm(network, node, 0, RoadKind.Street, length: length);
            var second = Arm(network, node, angle, kind, true, elevation, length: length);
            if (length == 13)
            {
                network.TryGetEdge(first, out var a);
                network.TryGetEdge(second, out var b);
                Arm(network, a.EndNode, 0, RoadKind.Avenue);
                Arm(network, b.StartNode, angle, RoadKind.Avenue);
            }
            var junction = JunctionSolver.Solve(network, node);
            Assert.Equal(JunctionKind.Transition, junction.Kind);
            Assert.NotEmpty(junction.RoadwayTriangles);
            Seams(network, junction);
        }

        [Fact]
        public void HighwayBendRetainsThroughLanesWhenArmsMeetAtAnAcuteAngle()
        {
            var network = new RoadNetworkV2();
            var node = network.AddNode(new Vec3(400, 0, 400));
            Arm(network, node, 0, RoadKind.Highway);
            Arm(network, node, 75, RoadKind.Highway, true);
            var junction = JunctionSolver.Solve(network, node);
            Assert.Equal(JunctionKind.Bend, junction.Kind);
            Assert.True(junction.Bend.Radius >= RoadProfile.Get(RoadKind.Highway).MinTurnRadius);

            var graph = new LaneGraph();
            graph.Build(network);
            Assert.Equal(4, graph.Connectors.Count);
            foreach (var connector in graph.Connectors)
            {
                var path = new List<LaneId>();
                Assert.True(graph.FindVehiclePath(connector.Incoming, connector.Outgoing, RoadLaneAgents.Car, path));
                Assert.Contains(connector.Id, path);
            }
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
