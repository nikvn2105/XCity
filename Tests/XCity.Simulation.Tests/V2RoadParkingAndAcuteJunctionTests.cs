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
        [InlineData(RoadKind.OneWay, 25f)]
        [InlineData(RoadKind.Boulevard, 18f)]
        public void ParkingRuleDoesNotChangeTheBendGeometry(RoadKind kind, float bendDeg)
        {
            var net = new RoadNetworkV2(512f, 16f);
            var joint = net.AddNode(new Vec3(160f, 0f, 160f));
            AddStraightArm(net, joint, 0f, 60f, kind, reverse: true);
            var id = AddStraightArm(net, joint, 180f - bendDeg, 60f, kind);
            var before = JunctionSolver.SolveForRendering(net, joint);
            Assert.Equal(JunctionKind.Bend, before.Kind);
            Assert.True(net.TryGetEdge(id, out var edge));
            edge.EditFlags |= RoadEditFlags.NoCurbParking;
            net.UpdateEdge(edge);
            var after = JunctionSolver.SolveForRendering(net, joint);
            Assert.Equal(before.Kind, after.Kind);
            Assert.Equal(before.Arms, after.Arms);
            Assert.Equal(before.RoadwayPolygon, after.RoadwayPolygon);
            Assert.Equal(before.OuterPolygon, after.OuterPolygon);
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
        public void GroundBridgeIntersectionAndDeadEndMouthsUseFullProfile(RoadKind kind)
        {
            var net = new RoadNetworkV2(512f, 16f);
            var joint = net.AddNode(new Vec3(160f, 0f, 160f));
            var groundId = AddStraightArm(net, joint, 180f, 60f, kind, reverse: true);
            var bridgeId = AddStraightArm(net, joint, 90f, 60f, kind, RoadEditFlags.NoCurbParking);
            Assert.True(net.TryGetEdge(bridgeId, out var bridge));
            var bridgeStart = bridge.StartNode;
            var bridgeEnd = bridge.EndNode;
            var bridgeCurve = bridge.Curve;
            net.RemoveEdge(bridgeId, pruneOrphanNodes: false);
            net.AddEdge(bridgeStart, bridgeEnd, bridgeCurve, kind, RoadElevationMode.Bridge, 0, RoadEditFlags.NoCurbParking);

            var transition = JunctionSolver.SolveForRendering(net, joint);
            Assert.Equal(JunctionKind.Transition, transition.Kind);
            ValidateMouths(transition);

            AddStraightArm(net, joint, 0f, 60f, kind);
            var intersection = JunctionSolver.SolveForRendering(net, joint);
            Assert.Equal(JunctionKind.Intersection, intersection.Kind);
            ValidateMouths(intersection);
            Assert.All(intersection.Crosswalks, walk =>
            {
                var arm = Array.Find(intersection.Arms, match => match.EdgeId == walk.EdgeId);
                Assert.Equal(arm.RoadwayHalfWidth * 2f, (walk.Right - walk.Left).Length, 3);
                Assert.True(Vec3.Dot(walk.Center - arm.CenterAtTrim, arm.OutwardTangent) > 0f);
                Assert.Equal(0f, Vec3.Dot(walk.Right - walk.Left, walk.OutwardTangent), 3);
            });

            Assert.True(net.TryGetEdge(groundId, out var ground));
            var deadEnd = JunctionSolver.SolveForRendering(net, ground.StartNode);
            Assert.Equal(JunctionKind.DeadEnd, deadEnd.Kind);
            ValidateMouths(deadEnd);
            var mouth = Assert.Single(deadEnd.Arms);
            Assert.Equal(mouth.RightRoadwayEdge, deadEnd.RoadwayPolygon[0]);
            Assert.Equal(mouth.LeftRoadwayEdge, deadEnd.RoadwayPolygon[^1]);
            Assert.Equal(mouth.RightOuterEdge, deadEnd.OuterPolygon[0]);
            Assert.Equal(mouth.LeftOuterEdge, deadEnd.OuterPolygon[^1]);
            Assert.All(deadEnd.RoadwayPolygon, point =>
                Assert.Equal(mouth.RoadwayHalfWidth, (point - mouth.CenterAtTrim).Length, 3));
            Assert.All(deadEnd.OuterPolygon, point =>
                Assert.Equal(mouth.HalfWidth, (point - mouth.CenterAtTrim).Length, 3));

            void ValidateMouths(JunctionGeometry geometry)
            {
                var profile = RoadProfile.Get(kind);
                foreach (var arm in geometry.Arms)
                {
                    Assert.Equal(profile.RoadwayHalfWidth, arm.RoadwayHalfWidth);
                    Assert.Equal(profile.HalfWidth, arm.HalfWidth);
                    Assert.Equal(arm.RoadwayHalfWidth * 2f, (arm.RightRoadwayEdge - arm.LeftRoadwayEdge).Length, 3);
                    Assert.Equal(arm.HalfWidth * 2f, (arm.RightOuterEdge - arm.LeftOuterEdge).Length, 3);
                }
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
