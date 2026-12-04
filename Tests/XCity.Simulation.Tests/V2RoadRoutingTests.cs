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

        [Fact]
        public void CarLeavesHighwayThroughFreeRampOntoStreet()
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
            Assert.True(RoadBuilderV2.CommitRoad(n, null, plan, out var undo));
            var graph = new LaneGraph();
            graph.Build(n);
            var path = new List<LaneId>();
            Assert.True(graph.FindVehiclePath(new Vec2(100, 240), new Vec2(650, 400), RoadLaneAgents.Car, path));
            bool usedRamp = false;
            foreach (var lane in path)
            {
                if (lane.IsConnector) continue;
                n.TryGetEdge(graph.EdgeLanes[lane.Index].EdgeId, out var road);
                usedRamp |= road.Kind == RoadKind.HighwayRamp;
            }
            Assert.True(usedRamp);
            Assert.True(undo.Undo());
            graph.Build(n);
            Assert.False(graph.FindVehiclePath(new Vec2(100, 240), new Vec2(650, 400), RoadLaneAgents.Car, path));
        }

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
