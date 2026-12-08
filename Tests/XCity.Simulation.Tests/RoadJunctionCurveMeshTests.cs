using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class RoadJunctionCurveMeshTests
    {
        private static Vec2 Flat(Vec3 p) => new Vec2(p.Z, p.X);

        private static double SignedTurnZX(Vec2 a, Vec2 b, Vec2 c) =>
            ((double)b.X - a.X) * ((double)c.Z - a.Z) - ((double)b.Z - a.Z) * ((double)c.X - a.X);

        private static double PolygonAreaZX(Vec3[] polygon)
        {
            double twice = 0;
            for (int i = 0; i < polygon.Length; i++)
            {
                int next = (i + 1) % polygon.Length;
                twice += SignedTurnZX(Flat(polygon[0]), Flat(polygon[i]), Flat(polygon[next]));
            }
            return Math.Abs(twice) * 0.5;
        }

        private static void AssertPositiveWindingAndCoverage(Vec3[] polygon, int[] triangles)
        {
            Assert.NotNull(polygon);
            Assert.NotNull(triangles);
            Assert.True(polygon.Length >= 3, "Polygon must have at least 3 vertices.");
            Assert.True(triangles.Length >= 3 && triangles.Length % 3 == 0, "Triangle index buffer must be non-empty and a multiple of 3.");

            double sumTriArea = 0;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var a = Flat(polygon[triangles[i]]);
                var b = Flat(polygon[triangles[i + 1]]);
                var c = Flat(polygon[triangles[i + 2]]);
                double twiceArea = SignedTurnZX(a, b, c);
                Assert.True(twiceArea > 1e-6, $"Triangle {i / 3} has non-positive winding/area: {twiceArea:E4}");
                sumTriArea += twiceArea * 0.5;
            }

            double polyArea = PolygonAreaZX(polygon);
            Assert.True(polyArea > 1.0, $"Expected meaningful junction area, got {polyArea:F3}");
            Assert.InRange(Math.Abs(sumTriArea - polyArea), 0, Math.Max(0.05, polyArea * 0.01));
        }

        [Theory]
        [InlineData(60f, true)]
        [InlineData(34f, false)]
        [InlineData(26f, false)]
        public void TwoArmRightAngleSixLaneBoulevard_HasPositiveWindingAndFullArea(float armLength, bool hasTrafficLight)
        {
            var net = new RoadNetworkV2(512f);
            byte sixLaneFlags = RoadProfile.EncodeLaneFlags(0, 6, hasTrees: true);
            var corner = net.AddNode(new Vec3(200f, 0f, 200f), hasTrafficLight: hasTrafficLight);
            var west = net.AddNode(new Vec3(200f - armLength, 0f, 200f));
            var south = net.AddNode(new Vec3(200f, 0f, 200f - armLength));

            // Add extra stub edges at west/south so both arms are shared edges (trim limit 0.42 * L)
            var westFar = net.AddNode(new Vec3(200f - armLength - 30f, 0f, 200f));
            var southFar = net.AddNode(new Vec3(200f, 0f, 200f - armLength - 30f));

            net.AddEdge(corner, west, CubicBezier3D.Line(new Vec3(200f, 0f, 200f), new Vec3(200f - armLength, 0f, 200f)),
                RoadKind.Boulevard, RoadElevationMode.Ground, sixLaneFlags);
            net.AddEdge(corner, south, CubicBezier3D.Line(new Vec3(200f, 0f, 200f), new Vec3(200f, 0f, 200f - armLength)),
                RoadKind.Boulevard, RoadElevationMode.Ground, sixLaneFlags);
            net.AddEdge(west, westFar, CubicBezier3D.Line(new Vec3(200f - armLength, 0f, 200f), new Vec3(200f - armLength - 30f, 0f, 200f)),
                RoadKind.Boulevard, RoadElevationMode.Ground, sixLaneFlags);
            net.AddEdge(south, southFar, CubicBezier3D.Line(new Vec3(200f, 0f, 200f - armLength), new Vec3(200f, 0f, 200f - armLength - 30f)),
                RoadKind.Boulevard, RoadElevationMode.Ground, sixLaneFlags);

            var g = JunctionSolver.SolveForRendering(net, corner);
            Assert.Equal(JunctionKind.Transition, g.Kind);
            AssertPositiveWindingAndCoverage(g.RoadwayPolygon, g.RoadwayTriangles);
            AssertPositiveWindingAndCoverage(g.OuterPolygon, g.OuterTriangles);
        }

        [Theory]
        [InlineData(1f)]
        [InlineData(-1f)]
        public void ClampRibbonQuad_SharpCurveInnerFoldover_NeverInvertsOrFoldsBackward(float turnSign)
        {
            // 6-lane Boulevard: RoadwayHalfWidth = 12.95m, HalfWidth = 14.95m.
            // Simulate a sharp curve with centerline radius R = 8.0m (< HalfWidth) turning left (-1) or right (+1).
            float radius = 8.0f;
            float theta0 = 0f;
            float theta1 = 0.20f * turnSign;

            // Center of curvature at (turnSign * radius, 0, 0)
            Vec3 SampleCenter(float th)
            {
                float x = turnSign * radius * (1f - MathF.Cos(th));
                float z = radius * MathF.Sin(MathF.Abs(th));
                return new Vec3(x, 0f, z);
            }

            Vec3 SampleRight(float th)
            {
                // Forward tangent at th is (turnSign * sin(|th|), 0, cos(th))
                float fx = turnSign * MathF.Sin(MathF.Abs(th));
                float fz = MathF.Cos(th);
                return new Vec3(fz, 0f, -fx);
            }

            var cA = SampleCenter(theta0);
            var rA = SampleRight(theta0);
            var cB = SampleCenter(theta1);
            var rB = SampleRight(theta1);
            var fwd = new Vec2(cB.X - cA.X, cB.Z - cA.Z);

            float[] bandEdges = { -14.95f, -12.95f, -6.975f, -1.0f, 1.0f, 6.975f, 12.95f, 14.95f };
            int validCount = 0;
            int collapsedCount = 0;

            for (int i = 0; i + 1 < bandEdges.Length; i++)
            {
                float lo = bandEdges[i];
                float hi = bandEdges[i + 1];
                bool ok = JunctionSolver.ClampRibbonQuad(cA, rA, lo, hi, cB, rB, lo, hi,
                    out var p0, out var p1, out var p2, out var p3,
                    out bool collapsedLeft, out bool collapsedRight);

                if (!ok)
                {
                    // Must only skip strips lying completely beyond the center of curvature.
                    float innerDist = turnSign > 0 ? MathF.Min(lo, hi) : MathF.Min(-lo, -hi);
                    Assert.True(innerDist >= radius - 0.5f, $"Unexpectedly skipped strip [{lo}, {hi}] at R={radius}");
                    continue;
                }

                validCount++;
                if (collapsedLeft || collapsedRight) collapsedCount++;

                // Verify neither surviving longitudinal edge folds backward against forward motion.
                if (!collapsedLeft)
                    Assert.True(Vec2.Dot(new Vec2(p1.X - p0.X, p1.Z - p0.Z), fwd) >= -1e-5f);
                if (!collapsedRight)
                    Assert.True(Vec2.Dot(new Vec2(p2.X - p3.X, p2.Z - p3.Z), fwd) >= -1e-5f);

                // Verify positive upward normal (positive signed area in ZX) for emitted triangle(s).
                if (collapsedLeft)
                {
                    Assert.True(SignedTurnZX(Flat(p0), Flat(p2), Flat(p3)) > 1e-6);
                }
                else if (collapsedRight)
                {
                    Assert.True(SignedTurnZX(Flat(p0), Flat(p1), Flat(p2)) > 1e-6);
                }
                else
                {
                    Assert.True(SignedTurnZX(Flat(p0), Flat(p1), Flat(p2)) > 1e-6);
                    Assert.True(SignedTurnZX(Flat(p0), Flat(p2), Flat(p3)) > 1e-6);
                }
            }

            Assert.True(validCount >= 5, "Outer and centerline bands must remain valid.");
            Assert.True(collapsedCount >= 1, "Band straddling the center of curvature should collapse cleanly to a triangle.");
        }

        [Fact]
        public void CurvedTJunctionSixLaneBoulevard_GradesFilletsBelowSurfaceAndUndoesCleanly()
        {
            var map = new ContinuousHeightmap(65, 4f);
            float mid = map.WorldSize * 0.5f;
            for (int x = 0; x < map.VertexResolution; x++)
                for (int z = 0; z < map.VertexResolution; z++)
                {
                    float wx = x * map.VertexSpacing;
                    float wz = z * map.VertexSpacing;
                    // Cross-slope rising to the right (+X) and slightly south (-Z)
                    map.SetHeight(x * map.VertexResolution + z, 8f + (wx - mid) * 0.06f + (mid - wz) * 0.03f);
                }

            var net = new RoadNetworkV2(map.WorldSize);
            byte sixLaneFlags = RoadProfile.EncodeLaneFlags(0, 6, hasTrees: true);

            var mainStart = new Vec3(mid - 72f, map.SampleHeight(mid - 72f, mid), mid);
            var mainEnd = new Vec3(mid + 72f, map.SampleHeight(mid + 72f, mid), mid);
            Assert.True(RoadBuilderV2.QuoteRoad(net, map, new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(mainStart, mainEnd),
                Kind = RoadKind.Boulevard,
                LaneFlags = sixLaneFlags
            }, out var mainPlan));
            Assert.True(RoadBuilderV2.CommitRoad(net, map, mainPlan, out _));

            var edges = new List<EntityId>();
            net.QueryEdgesInBounds(new Bounds2D(0, 0, map.WorldSize, map.WorldSize), edges);
            EntityId mainEdge = Assert.Single(edges);

            // Curved southward branch connecting into the main 6-lane boulevard
            var branchStart = new Vec3(mid, map.SampleHeight(mid, mid), mid);
            var branchEnd = new Vec3(mid - 20f, map.SampleHeight(mid - 20f, mid - 72f), mid - 72f);
            var branchCurve = new CubicBezier3D(
                branchStart,
                new Vec3(mid, branchStart.Y, mid - 26f),
                new Vec3(mid - 6f, branchEnd.Y, mid - 50f),
                branchEnd);

            float sampleBeforeBranch = map.SampleHeight(mid + 18f, mid - 18f);

            Assert.True(RoadBuilderV2.QuoteRoad(net, map, new RoadBuildRequest
            {
                Curve = branchCurve,
                Kind = RoadKind.Boulevard,
                LaneFlags = sixLaneFlags,
                StartSplitEdge = mainEdge
            }, out var branchPlan));
            Assert.True(RoadBuilderV2.CommitRoad(net, map, branchPlan, out var undo));

            var nodes = new List<EntityId>();
            net.QueryNodesInRadius(new Vec2(mid, mid), 1f, nodes);
            EntityId tNode = Assert.Single(nodes);
            var g = JunctionSolver.SolveForRendering(net, tNode, map);

            Assert.Equal(JunctionKind.Intersection, g.Kind);
            AssertPositiveWindingAndCoverage(g.RoadwayPolygon, g.RoadwayTriangles);
            AssertPositiveWindingAndCoverage(g.OuterPolygon, g.OuterTriangles);

            // Every outer fillet sidewalk vertex must clear the graded terrain with curb + lift.
            const float sidewalkLift = 0.09f + 0.12f;
            foreach (var fillet in g.Fillets)
            {
                foreach (var pt in fillet.OuterPoints)
                {
                    float groundY = map.SampleHeight(pt.X, pt.Z);
                    Assert.True(groundY <= pt.Y + sidewalkLift + 0.05f,
                        $"Terrain ({groundY:F3}) buried junction fillet sidewalk ({pt.Y + sidewalkLift:F3}) at ({pt.X:F1},{pt.Z:F1})");
                }
            }

            Assert.True(undo.Undo());
            Assert.Equal(sampleBeforeBranch, map.SampleHeight(mid + 18f, mid - 18f), 3);
        }
    }
}
