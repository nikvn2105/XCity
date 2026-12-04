using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    // Step 14 A: vehicles route through a free ramp, and lifted highways are elevated decks.
    public sealed class V2RoadRoutingTests
    {
        private static Vec3 P(float x, float z) => new Vec3(x, 0, z);

        private static EntityId Existing(RoadNetworkV2 n, float x, float z, float u, float v, RoadKind kind) =>
            n.AddEdge(n.AddNode(P(x, z)), n.AddNode(P(u, v)), CubicBezier3D.Line(P(x, z), P(u, v)), kind, RoadElevationMode.Ground);

        [Theory]
        [InlineData(30, false)]
        [InlineData(45, false)]
        [InlineData(60, false)]
        [InlineData(45, true)]
        public void CarLeavesHighwayThroughFreeRampOntoStreet(int angle, bool westbound)
        {
            var n = new RoadNetworkV2();
            // Mirror both axes for the westbound exit to stay on the right-hand side.
            Vec3 Point(float x, float z) => westbound ? P(980 - x, 480 - z) : P(x, z);
            var highway = Existing(n, 40, 240, 940, 240, RoadKind.Highway);
            var a = Point(300, 80);
            var b = Point(700, 80);
            var street = Existing(n, a.X, a.Z, b.X, b.Z, RoadKind.Street);
            float radians = angle * MathF.PI / 180;
            var request = new RoadBuildRequest
            {
                Curve = new CubicBezier3D(Point(400, 240), Point(400 + 80 * MathF.Cos(radians), 240 - 80 * MathF.Sin(radians)),
                    Point(500, 140), Point(500, 80)),
                Kind = RoadKind.HighwayRamp,
                StartSplitEdge = highway,
                EndSplitEdge = street
            };
            Assert.True(RoadBuilderV2.QuoteRoad(n, null, request, out var plan), plan.Failure.ToString());
            Assert.True(RoadBuilderV2.CommitRoad(n, null, plan, out var undo));
            var graph = new LaneGraph();
            graph.Build(n);
            var path = new List<LaneId>();
            var start = XZ(Point(100, 236.625f)); // Inner highway lane.
            var destination = XZ(Point(650, 78.5f)); // Street lane travelling away from the ramp.
            Assert.True(graph.FindVehiclePath(start, destination, RoadLaneAgents.Car, path));
            var kinds = new List<RoadKind>();
            foreach (var laneId in path)
            {
                if (laneId.IsConnector) continue;
                var lane = graph.EdgeLanes[laneId.Index];
                Assert.True(n.TryGetEdge(lane.EdgeId, out var road));
                kinds.Add(road.Kind);
                if (road.Kind == RoadKind.Highway) Assert.Equal(!westbound, lane.Forward);
            }
            Assert.Equal(new[] { RoadKind.Highway, RoadKind.Highway, RoadKind.HighwayRamp, RoadKind.Street }, kinds);
            foreach (var connector in graph.Connectors)
            {
                var incoming = graph.EdgeLanes[connector.Incoming.Index];
                var outgoing = graph.EdgeLanes[connector.Outgoing.Index];
                n.TryGetEdge(incoming.EdgeId, out var source);
                n.TryGetEdge(outgoing.EdgeId, out var target);
                if (source.Kind == RoadKind.Highway && target.Kind == RoadKind.HighwayRamp)
                {
                    Assert.Equal(!westbound, incoming.Forward);
                    Assert.False(incoming.RightAdjacentLane.IsValid);
                }
            }
            var signals = new TrafficSignalSystemV2(n, graph);
            var fleet = new VehicleSimulationV2(n, graph, signals);
            Assert.True(graph.FindNearestLane(start, RoadLaneAgents.Car, out _, out float startDistance));
            var car = fleet.Spawn(VehicleRole.Car, path, startDistance);
            Assert.True(car.IsValid);
            bool droveRamp = false, reachedStreet = false;
            for (int i = 0; i < 2400 && !reachedStreet; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                if (!fleet.TryGetVehicle(car, out var agent) || agent.CurrentLane.IsConnector) continue;
                var lane = graph.EdgeLanes[agent.CurrentLane.Index];
                n.TryGetEdge(lane.EdgeId, out var road);
                droveRamp |= road.Kind == RoadKind.HighwayRamp;
                reachedStreet = road.Kind == RoadKind.Street;
            }
            Assert.True(droveRamp);
            Assert.True(reachedStreet);
            Assert.True(undo.Undo());
            graph.Build(n);
            Assert.False(graph.FindVehiclePath(start, destination, RoadLaneAgents.Car, path));
        }

        [Fact]
        public void CarCannotReachWrongSideRampByCrossingHighwayMedian()
        {
            var n = new RoadNetworkV2();
            var highway = Existing(n, 40, 240, 940, 240, RoadKind.Highway);
            var street = Existing(n, 300, 400, 700, 400, RoadKind.Street);
            var request = new RoadBuildRequest
            {
                Curve = new CubicBezier3D(P(400, 240), P(440, 280), P(500, 340), P(500, 400)),
                Kind = RoadKind.HighwayRamp,
                StartSplitEdge = highway,
                EndSplitEdge = street
            };
            Assert.True(RoadBuilderV2.QuoteRoad(n, null, request, out var plan), plan.Failure.ToString());
            Assert.True(RoadBuilderV2.CommitRoad(n, null, plan, out _));
            var graph = new LaneGraph();
            graph.Build(n);
            var path = new List<LaneId>();
            Assert.False(graph.FindVehiclePath(new Vec2(100, 232.875f), new Vec2(650, 398.5f), RoadLaneAgents.Car, path));
        }

        private static Vec2 XZ(Vec3 point) => new Vec2(point.X, point.Z);

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void LiftedHighwayLevelsQuoteAsElevatedDecks(int level)
        {
            var n = new RoadNetworkV2();
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(P(100, 300), P(600, 300)),
                Kind = RoadKind.Highway,
                ElevationOffset = 6 * level
            };
            Assert.True(RoadBuilderV2.QuoteRoad(n, null, request, out var plan), plan.Failure.ToString());
            Assert.Equal(RoadElevationMode.Elevated, plan.Elevation);
            Assert.True(RoadBuilderV2.CommitRoad(n, null, plan, out _));
            var ids = new List<EntityId>();
            n.CopyEdgeIds(ids);
            n.TryGetEdge(Assert.Single(ids), out var deck);
            Assert.Equal(RoadElevationMode.Elevated, deck.Elevation);
        }
    }
}
