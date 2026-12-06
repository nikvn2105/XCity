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
