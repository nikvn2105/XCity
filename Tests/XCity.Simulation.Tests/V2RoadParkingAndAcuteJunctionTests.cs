using System;
using System.Collections.Generic;
using System.Diagnostics;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2RoadParkingAndAcuteJunctionTests
    {
        private static EntityId AddStraightArm(RoadNetworkV2 net, EntityId node, float degrees, float length,
            RoadKind kind = RoadKind.Street, RoadEditFlags editFlags = RoadEditFlags.None, bool reverse = false)
        {
            net.TryGetNode(node, out var n);
            float rad = degrees * MathF.PI / 180f;
            var delta = new Vec3(MathF.Sin(rad), 0f, MathF.Cos(rad)) * length;
            var end = net.AddNode(n.Position + delta);
            var curve = CubicBezier3D.Line(n.Position, n.Position + delta);
            return reverse
                ? net.AddEdge(end, node, curve.Reversed(), kind, RoadElevationMode.Ground, 0, editFlags)
                : net.AddEdge(node, end, curve, kind, RoadElevationMode.Ground, 0, editFlags);
        }

        [Theory]
        [InlineData(RoadKind.Street, 20f)]
        [InlineData(RoadKind.Street, 2f)]
        [InlineData(RoadKind.OneWay, 25f)]
        [InlineData(RoadKind.Boulevard, 18f)]
        public void TwoConnectedParkingSegmentsHaveContinuousVisualWidthAcrossJoint(RoadKind kind, float bendDeg)
        {
            var net = new RoadNetworkV2(512f, 16f);
            var joint = net.AddNode(new Vec3(160f, 0f, 160f));
            var edgeA = AddStraightArm(net, joint, 0f, 60f, kind, reverse: true);
            var edgeB = AddStraightArm(net, joint, 180f - bendDeg, 60f, kind);

            Assert.True(JunctionSolver.HasContinuousParkingJoint(net, joint, edgeA));
            Assert.True(JunctionSolver.HasContinuousParkingJoint(net, joint, edgeB));

            Assert.True(net.TryGetEdge(edgeA, out var a));
            Assert.True(net.TryGetEdge(edgeB, out var b));
            var profileA = RoadProfile.Get(a);
            var profileB = RoadProfile.Get(b);
            profileA.GetVisualHalfWidths(parkingBay: true, out float roadA, out float halfA);
            profileB.GetVisualHalfWidths(parkingBay: true, out float roadB, out float halfB);

            Assert.Equal(roadA, roadB, 3);
            Assert.Equal(halfA, halfB, 3);
            Assert.True(roadA >= profileA.TravelHalfWidth + RoadProfile.DefaultParkingShoulder - 1e-3f);

            // Dead-end opposite terminals do not have a continuous parking joint.
            Assert.False(JunctionSolver.HasContinuousParkingJoint(net, a.StartNode, edgeA));
            Assert.False(JunctionSolver.HasContinuousParkingJoint(net, b.EndNode, edgeB));
        }

        [Fact]
        public void MixedParkingAndNoParkingSegmentsDoNotFormContinuousParkingBend()
        {
            var net = new RoadNetworkV2(512f, 16f);
            var joint = net.AddNode(new Vec3(160f, 0f, 160f));
            var parked = AddStraightArm(net, joint, 0f, 60f, RoadKind.Street, RoadEditFlags.None, reverse: true);
            var noParking = AddStraightArm(net, joint, 160f, 60f, RoadKind.Street, RoadEditFlags.NoCurbParking);

            Assert.False(JunctionSolver.HasContinuousParkingJoint(net, joint, parked));
            Assert.False(JunctionSolver.HasContinuousParkingJoint(net, joint, noParking));

            var geometry = JunctionSolver.SolveForRendering(net, joint);
            Assert.Equal(JunctionKind.Transition, geometry.Kind);
        }

        [Theory]
        [InlineData(25f, 30f, RoadKind.Street, RoadEditFlags.None)]
        [InlineData(30f, 30f, RoadKind.Street, RoadEditFlags.None)]
        [InlineData(30f, 35f, RoadKind.Boulevard, RoadEditFlags.None)]
        [InlineData(25f, 28f, RoadKind.OneWay, RoadEditFlags.None)]
        [InlineData(15f, 25f, RoadKind.Street, RoadEditFlags.None)]
        [InlineData(30f, 24f, RoadKind.Street, RoadEditFlags.NoCurbParking)]
        public void AcuteTJunctionSolvesBuildsLanesZonesAndTicksWithoutNaNOrFreeze(
            float acuteDeg, float armLength, RoadKind kind, RoadEditFlags editFlags)
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 2f);

            var net = new RoadNetworkV2(512f, 16f);
            var center = net.AddNode(new Vec3(200f, 2f, 200f));
            var arm1 = AddStraightArm(net, center, 0f, armLength, kind, editFlags, reverse: true);
            var arm2 = AddStraightArm(net, center, 180f, armLength, kind, editFlags);
            var arm3 = AddStraightArm(net, center, acuteDeg, armLength, kind, editFlags);

            var sw = Stopwatch.StartNew();
            var solved = JunctionSolver.Solve(net, center, terrain);
            var rendered = JunctionSolver.SolveForRendering(net, center, terrain);

            AssertValidJunction(solved);
            AssertValidJunction(rendered);

            var lanes = new LaneGraph();
            lanes.Build(net, terrain);
            Assert.Equal(net.Version, lanes.BuiltNetworkVersion);
            Assert.NotEmpty(lanes.EdgeLanes);
            foreach (var lane in lanes.EdgeLanes)
            {
                Assert.True(float.IsFinite(lane.Length) && lane.Length >= 0f);
                AssertFinite(lane.StartPos);
                AssertFinite(lane.EndPos);
                AssertFinite(lane.StartTangent);
                AssertFinite(lane.EndTangent);
            }
            foreach (var conn in lanes.Connectors)
            {
                Assert.True(float.IsFinite(conn.Length) && conn.Length >= 0f);
                lanes.SampleLane(conn.Id, conn.Length * 0.5f, out var midPos, out var midTan);
                AssertFinite(midPos);
                AssertFinite(midTan);
            }

            var zones = new ZoneStripSystem(net, terrain);
            zones.SyncWithRoadNetwork();

            var signals = new TrafficSignalSystemV2(net, lanes);
            var fleet = new VehicleSimulationV2(net, lanes, signals);
            for (int tick = 0; tick < 60; tick++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
            }
            sw.Stop();
            Assert.True(sw.ElapsedMilliseconds < 2000, $"Acute {acuteDeg} deg T-junction took too long: {sw.ElapsedMilliseconds} ms");
            Assert.True(net.TryGetEdge(arm1, out _) && net.TryGetEdge(arm2, out _) && net.TryGetEdge(arm3, out _));
        }

        [Theory]
        [InlineData(RoadKind.Street)]
        [InlineData(RoadKind.OneWay)]
        [InlineData(RoadKind.Boulevard)]
        [InlineData(RoadKind.Avenue)]
        public void VisualHalfWidthsInterpolateMonotonicallyWithoutNaNAndMatchBaseAtZero(RoadKind kind)
        {
            var profile = RoadProfile.Get(kind);
            profile.GetVisualHalfWidths(0f, out float road0, out float half0);
            profile.GetVisualHalfWidths(1f, out float road1, out float half1);
            profile.GetVisualHalfWidths(parkingBay: false, out float boolRoad0, out float boolHalf0);
            profile.GetVisualHalfWidths(parkingBay: true, out float boolRoad1, out float boolHalf1);

            Assert.Equal(profile.RoadwayHalfWidth, road0, 4);
            Assert.Equal(profile.HalfWidth, half0, 4);
            Assert.Equal(boolRoad0, road0, 4);
            Assert.Equal(boolHalf0, half0, 4);
            Assert.Equal(boolRoad1, road1, 4);
            Assert.Equal(boolHalf1, half1, 4);

            float prevRoad = road0;
            float prevHalf = half0;
            for (int step = 1; step <= 10; step++)
            {
                float factor = step / 10f;
                profile.GetVisualHalfWidths(factor, out float r, out float h);
                Assert.True(float.IsFinite(r) && float.IsFinite(h));
                Assert.True(r >= prevRoad - 1e-5f);
                Assert.True(h >= prevHalf - 1e-5f);
                Assert.True(r <= road1 + 1e-5f);
                Assert.True(h <= half1 + 1e-5f);
                prevRoad = r;
                prevHalf = h;
            }

            // Out-of-range and non-finite factors clamp safely without NaN.
            profile.GetVisualHalfWidths(-2f, out float rNeg, out float hNeg);
            profile.GetVisualHalfWidths(5f, out float rHi, out float hHi);
            profile.GetVisualHalfWidths(float.NaN, out float rNan, out float hNan);
            Assert.Equal(road0, rNeg, 4);
            Assert.Equal(half0, hNeg, 4);
            Assert.Equal(road1, rHi, 4);
            Assert.Equal(half1, hHi, 4);
            Assert.Equal(road0, rNan, 4);
            Assert.Equal(half0, hNan, 4);
        }

        [Fact]
        public void SmoothParkingTaperFactorMatchesMouthsBaysShortSegmentsAndContinuousJoints()
        {
            // Non-continuous at both ends (e.g. between two intersections)
            const float start = 6.5f, end = 53.5f;
            Assert.Equal(0f, RoadProfile.ComputeParkingTaperFactor(start, start, end, false, false), 4);
            Assert.Equal(0f, RoadProfile.ComputeParkingTaperFactor(end, start, end, false, false), 4);
            Assert.Equal(0.5f, RoadProfile.ComputeParkingTaperFactor(start + RoadProfile.ParkingTaperLength * 0.5f, start, end, false, false), 4);
            Assert.Equal(1f, RoadProfile.ComputeParkingTaperFactor(start + RoadProfile.ParkingTaperLength, start, end, false, false), 4);
            Assert.Equal(1f, RoadProfile.ComputeParkingTaperFactor((start + end) * 0.5f, start, end, false, false), 4);
            Assert.Equal(1f, RoadProfile.ComputeParkingTaperFactor(end - RoadProfile.ParkingTaperLength, start, end, false, false), 4);
            Assert.Equal(0.5f, RoadProfile.ComputeParkingTaperFactor(end - RoadProfile.ParkingTaperLength * 0.5f, start, end, false, false), 4);

            // Continuous across a 2-segment parking joint at start, non-continuous at end
            Assert.Equal(1f, RoadProfile.ComputeParkingTaperFactor(start, start, end, true, false), 4);
            Assert.Equal(1f, RoadProfile.ComputeParkingTaperFactor(end - RoadProfile.ParkingTaperLength, start, end, true, false), 4);
            Assert.Equal(0f, RoadProfile.ComputeParkingTaperFactor(end, start, end, true, false), 4);

            // Continuous at both ends stays 1.0 everywhere
            Assert.Equal(1f, RoadProfile.ComputeParkingTaperFactor(start, start, end, true, true), 4);
            Assert.Equal(1f, RoadProfile.ComputeParkingTaperFactor(end, start, end, true, true), 4);

            // Short segment clamps taper to <= usableLength * 0.45f without NaN
            const float shortStart = 4f, shortEnd = 9f; // usableLength = 5m -> taper = 2.25m
            float mid = RoadProfile.ComputeParkingTaperFactor(6.5f, shortStart, shortEnd, false, false);
            Assert.True(float.IsFinite(mid));
            Assert.Equal(1f, mid, 4);
            Assert.Equal(0f, RoadProfile.ComputeParkingTaperFactor(shortStart, shortStart, shortEnd, false, false), 4);
            Assert.Equal(0f, RoadProfile.ComputeParkingTaperFactor(shortEnd, shortStart, shortEnd, false, false), 4);
        }

        [Fact]
        public void GroundToBridgeBendAndIntersectionMouthsMatchZeroTaperWidthWithinOneCentimeter()
        {
            var net = new RoadNetworkV2(512f, 16f);

            // 1. Ground parking street bending into a Bridge street
            var joint = net.AddNode(new Vec3(160f, 0f, 160f));
            var groundEnd = net.AddNode(new Vec3(160f, 0f, 100f));
            var bridgeEnd = net.AddNode(new Vec3(220f, 0f, 160f));
            var groundEdge = net.AddEdge(groundEnd, joint, CubicBezier3D.Line(new Vec3(160f, 0f, 100f), new Vec3(160f, 0f, 160f)),
                RoadKind.Street, RoadElevationMode.Ground);
            var bridgeEdge = net.AddEdge(joint, bridgeEnd, CubicBezier3D.Line(new Vec3(160f, 0f, 160f), new Vec3(220f, 0f, 160f)),
                RoadKind.Street, RoadElevationMode.Bridge);

            Assert.False(JunctionSolver.HasContinuousParkingJoint(net, joint, groundEdge));
            Assert.False(JunctionSolver.HasContinuousParkingJoint(net, joint, bridgeEdge));

            var transition = JunctionSolver.SolveForRendering(net, joint);
            Assert.Equal(JunctionKind.Transition, transition.Kind);
            var profile = RoadProfile.Get(RoadKind.Street);
            foreach (var arm in transition.Arms)
            {
                float factor = RoadProfile.ComputeParkingTaperFactor(
                    arm.TrimDistance, arm.TrimDistance, 60f - arm.TrimDistance, continuousStart: false, continuousEnd: false);
                Assert.Equal(0f, factor, 4);
                profile.GetVisualHalfWidths(factor, out float roadAtMouth, out float halfAtMouth);
                Assert.True(MathF.Abs(roadAtMouth - arm.RoadwayHalfWidth) < 0.01f);
                Assert.True(MathF.Abs(halfAtMouth - arm.HalfWidth) < 0.01f);
                float mouthOuterDist = (arm.RightOuterEdge - arm.CenterAtTrim).Length;
                Assert.True(MathF.Abs(halfAtMouth - mouthOuterDist) < 0.01f);
            }

            // 2. T-junction intersection with parking-enabled streets
            var tNode = net.AddNode(new Vec3(320f, 0f, 320f));
            var armA = AddStraightArm(net, tNode, 0f, 60f, RoadKind.Street, reverse: true);
            var armB = AddStraightArm(net, tNode, 180f, 60f, RoadKind.Street);
            var armC = AddStraightArm(net, tNode, 90f, 60f, RoadKind.Street);

            Assert.False(JunctionSolver.HasContinuousParkingJoint(net, tNode, armA));
            Assert.False(JunctionSolver.HasContinuousParkingJoint(net, tNode, armB));
            Assert.False(JunctionSolver.HasContinuousParkingJoint(net, tNode, armC));

            var intersection = JunctionSolver.SolveForRendering(net, tNode);
            Assert.Equal(JunctionKind.Intersection, intersection.Kind);
            foreach (var arm in intersection.Arms)
            {
                profile.GetVisualHalfWidths(0f, out float roadAtMouth, out float halfAtMouth);
                Assert.True(MathF.Abs(roadAtMouth - arm.RoadwayHalfWidth) < 0.01f);
                Assert.True(MathF.Abs(halfAtMouth - arm.HalfWidth) < 0.01f);
                float mouthOuterDist = (arm.LeftOuterEdge - arm.CenterAtTrim).Length;
                Assert.True(MathF.Abs(halfAtMouth - mouthOuterDist) < 0.01f);
            }
        }

        private static void AssertValidJunction(JunctionGeometry geometry)
        {
            Assert.NotNull(geometry.RoadwayPolygon);
            Assert.NotNull(geometry.OuterPolygon);
            Assert.NotEmpty(geometry.RoadwayTriangles);
            Assert.NotEmpty(geometry.OuterTriangles);
            AssertFinite(geometry.Center);
            AssertFinite(geometry.PlaneNormal);
            foreach (var p in geometry.RoadwayPolygon) AssertFinite(p);
            foreach (var p in geometry.OuterPolygon) AssertFinite(p);
            foreach (var idx in geometry.RoadwayTriangles)
                Assert.InRange(idx, 0, geometry.RoadwayPolygon.Length - 1);
            foreach (var idx in geometry.OuterTriangles)
                Assert.InRange(idx, 0, geometry.OuterPolygon.Length - 1);
        }

        private static void AssertFinite(Vec3 v)
        {
            Assert.True(float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z), $"Non-finite Vec3: ({v.X}, {v.Y}, {v.Z})");
        }
    }
}
