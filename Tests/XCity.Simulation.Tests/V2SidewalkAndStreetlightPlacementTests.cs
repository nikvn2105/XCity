using System;
using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class V2SidewalkAndStreetlightPlacementTests
    {
        [Theory]
        [InlineData(RoadKind.Street, RoadElevationMode.Ground)]
        [InlineData(RoadKind.Street, RoadElevationMode.Bridge)]
        [InlineData(RoadKind.OneWay, RoadElevationMode.Elevated)]
        [InlineData(RoadKind.Boulevard, RoadElevationMode.Bridge)]
        [InlineData(RoadKind.Avenue, RoadElevationMode.Bridge)]
        [InlineData(RoadKind.Pedestrian, RoadElevationMode.Ground)]
        public void StraightAndElevatedSidewalksStayStrictlyInsideSidewalkBand(RoadKind kind, RoadElevationMode elevation)
        {
            var net = new RoadNetworkV2();
            float y = elevation == RoadElevationMode.Ground ? 0f : 8f;
            var a = net.AddNode(new Vec3(20f, y, 50f));
            var b = net.AddNode(new Vec3(140f, y, 50f));
            var edgeId = net.AddEdge(a, b, CubicBezier3D.Line(new Vec3(20f, y, 50f), new Vec3(140f, y, 50f)), kind, elevation);

            var graph = new LaneGraph();
            graph.Build(net);

            Assert.True(net.TryGetEdge(edgeId, out var edge));
            var profile = RoadProfile.Get(edge);
            float minOffset = profile.RoadwayHalfWidth + 0.35f;
            float maxOffset = profile.HalfWidth - 0.35f;

            int checkedEdges = 0;
            foreach (var walk in graph.Sidewalks.Edges)
            {
                if (walk.RoadEdgeId != edgeId || walk.IsCrosswalk) continue;
                checkedEdges++;
                foreach (var pt in walk.Points)
                {
                    float lateral = MathF.Abs(pt.Z - 50f);
                    Assert.True(lateral >= minOffset - 1e-3f && lateral <= maxOffset + 1e-3f,
                        $"{kind} ({elevation}): sidewalk point lateral offset {lateral:F3}m fell outside [{minOffset:F3}, {maxOffset:F3}] (Roadway={profile.RoadwayHalfWidth:F2}, HalfWidth={profile.HalfWidth:F2}).");
                }
            }

            Assert.Equal(2, checkedEdges);
        }

        [Fact]
        public void CurvedElevatedBridgeSidewalksStayStrictlyInsideSidewalkBand()
        {
            var net = new RoadNetworkV2();
            var curve = new CubicBezier3D(
                new Vec3(40f, 6f, 40f),
                new Vec3(40f, 8f, 90f),
                new Vec3(90f, 8f, 130f),
                new Vec3(140f, 6f, 130f));
            var a = net.AddNode(curve.P0);
            var b = net.AddNode(curve.P3);
            var edgeId = net.AddEdge(a, b, curve, RoadKind.Boulevard, RoadElevationMode.Bridge);

            var graph = new LaneGraph();
            graph.Build(net);

            Assert.True(net.TryGetEdge(edgeId, out var edge));
            var profile = RoadProfile.Get(edge);
            float minOffset = profile.RoadwayHalfWidth + 0.35f;
            float maxOffset = profile.HalfWidth - 0.35f;

            int checkedEdges = 0;
            foreach (var walk in graph.Sidewalks.Edges)
            {
                if (walk.RoadEdgeId != edgeId || walk.IsCrosswalk) continue;
                checkedEdges++;
                foreach (var pt in walk.Points)
                {
                    curve.ClosestPoint(new Vec2(pt.X, pt.Z), out float t, out _);
                    var center = curve.Evaluate(t);
                    var dx = pt.X - center.X;
                    var dz = pt.Z - center.Z;
                    float lateral = MathF.Sqrt(dx * dx + dz * dz);
                    Assert.True(lateral >= minOffset - 0.02f && lateral <= maxOffset + 0.02f,
                        $"Curved bridge sidewalk lateral offset {lateral:F3}m fell outside [{minOffset:F3}, {maxOffset:F3}].");
                }
            }

            Assert.Equal(2, checkedEdges);
        }

        [Fact]
        public void JunctionSidewalkFilletsConnectInteriorMouthsWithoutSteppingToOuterEdge()
        {
            var net = new RoadNetworkV2();
            var center = net.AddNode(new Vec3(100f, 0f, 100f));
            var west = net.AddNode(new Vec3(40f, 0f, 100f));
            var east = net.AddNode(new Vec3(160f, 0f, 100f));
            var north = net.AddNode(new Vec3(100f, 0f, 160f));
            var south = net.AddNode(new Vec3(100f, 0f, 40f));

            net.AddEdge(west, center, CubicBezier3D.Line(new Vec3(40f, 0f, 100f), new Vec3(100f, 0f, 100f)), RoadKind.Street);
            net.AddEdge(center, east, CubicBezier3D.Line(new Vec3(100f, 0f, 100f), new Vec3(160f, 0f, 100f)), RoadKind.Street);
            net.AddEdge(south, center, CubicBezier3D.Line(new Vec3(100f, 0f, 40f), new Vec3(100f, 0f, 100f)), RoadKind.Street);
            net.AddEdge(center, north, CubicBezier3D.Line(new Vec3(100f, 0f, 100f), new Vec3(100f, 0f, 160f)), RoadKind.Street);

            var graph = new LaneGraph();
            graph.Build(net);

            int filletCount = 0;
            foreach (var walk in graph.Sidewalks.Edges)
            {
                if (!walk.IsFillet) continue;
                filletCount++;
                var fromPos = graph.Sidewalks.Nodes[walk.From].Position;
                var toPos = graph.Sidewalks.Nodes[walk.To].Position;
                Assert.True((walk.Points[0] - fromPos).Length < 1e-4f, "Fillet start must match interior sidewalk mouth.");
                Assert.True((walk.Points[walk.Points.Count - 1] - toPos).Length < 1e-4f, "Fillet end must match interior sidewalk mouth.");
            }

            Assert.Equal(4, filletCount);
        }

        [Theory]
        [InlineData(RoadKind.Street)]
        [InlineData(RoadKind.OneWay)]
        [InlineData(RoadKind.Boulevard)]
        [InlineData(RoadKind.Avenue)]
        public void NonDividedStreetlightOffsetSitsAtCurbEdgeWithClearPedestrianWalkway(RoadKind kind)
        {
            var profile = RoadProfile.Get(kind);
            float lampOffset = RoadProfile.StreetlightLateralOffset(profile, divided: false);
            float walkOffset = RoadProfile.SidewalkCenterOffset(profile);

            Assert.InRange(lampOffset, profile.RoadwayHalfWidth + 0.15f, profile.RoadwayHalfWidth + 0.35f);
            float separation = walkOffset - lampOffset;
            Assert.True(separation >= 0.45f,
                $"{kind}: separation between curb streetlight ({lampOffset:F3}m) and pedestrian centerline ({walkOffset:F3}m) is {separation:F3}m, expected >= 0.45m.");
            Assert.True(walkOffset < profile.HalfWidth - 0.45f,
                $"{kind}: pedestrian centerline ({walkOffset:F3}m) must stay strictly inside HalfWidth - 0.45m ({profile.HalfWidth - 0.45f:F3}m).");
        }

        [Fact]
        public void OpenMedianDisablesCenterMedianStreetlights()
        {
            var net = new RoadNetworkV2();
            var a = net.AddNode(new Vec3(20f, 0f, 60f));
            var b = net.AddNode(new Vec3(140f, 0f, 60f));
            var edgeId = net.AddEdge(a, b, CubicBezier3D.Line(new Vec3(20f, 0f, 60f), new Vec3(140f, 0f, 60f)), RoadKind.Avenue);

            Assert.True(net.TryGetEdge(edgeId, out var closedEdge));
            var profile = RoadProfile.Get(closedEdge);
            Assert.True(RoadProfile.UsesCenterMedianStreetlights(profile, closedEdge));
            Assert.Equal(0f, RoadProfile.StreetlightLateralOffset(profile, divided: true));

            Assert.True(net.TrySetMedianOpen(edgeId, true));
            Assert.True(net.TryGetEdge(edgeId, out var openEdge));
            Assert.False(RoadProfile.UsesCenterMedianStreetlights(profile, openEdge));

            float curbLampOffset = RoadProfile.StreetlightLateralOffset(profile, divided: false);
            Assert.InRange(curbLampOffset, profile.RoadwayHalfWidth + 0.15f, profile.RoadwayHalfWidth + 0.35f);
        }
    }
}
