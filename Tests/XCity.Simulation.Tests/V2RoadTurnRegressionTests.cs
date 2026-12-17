using System;
using System.Collections.Generic;
using System.Linq;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2RoadTurnRegressionTests
    {
        private static readonly Vec3 Center = new Vec3(300, 0, 300);
        private readonly RoadNetworkV2 _roads = new RoadNetworkV2();
        private readonly LaneGraph _graph = new LaneGraph();
        private readonly List<LaneId> _path = new List<LaneId>();
        private readonly EntityId _junction;

        public V2RoadTurnRegressionTests() => _junction = _roads.AddNode(Center);

        private EntityId AddArm(float degrees, bool incoming = false, RoadKind kind = RoadKind.Street,
            byte laneFlags = 0, RoadEditFlags editFlags = RoadEditFlags.None)
        {
            float angle = degrees * MathF.PI / 180;
            var point = Center + new Vec3(MathF.Cos(angle), 0, MathF.Sin(angle)) * 120;
            var outer = _roads.AddNode(point);
            return incoming
                ? _roads.AddEdge(outer, _junction, CubicBezier3D.Line(point, Center), kind, laneFlags: laneFlags, editFlags: editFlags)
                : _roads.AddEdge(_junction, outer, CubicBezier3D.Line(Center, point), kind, laneFlags: laneFlags, editFlags: editFlags);
        }

        private EdgeLane ForwardLane(EntityId edge) => _graph.EdgeLanes.First(lane => lane.EdgeId == edge && lane.Forward);

        private bool CarRoute(EntityId from, EntityId to) =>
            _graph.FindVehiclePath(ForwardLane(from).Id, ForwardLane(to).Id, RoadLaneAgents.Car, _path);

        [Fact]
        public void LeftTurnBanKeepsSlightlyAngledThroughLaneOpen()
        {
            var approach = AddArm(180, incoming: true);
            var through = AddArm(10);
            var left = AddArm(90);
            _graph.Build(_roads);
            Assert.True(CarRoute(approach, through));
            Assert.True(CarRoute(approach, left));

            Assert.True(RoadBuilderV2.TryEditEdge(_roads, approach, RoadKind.Street, RoadEditFlags.NoLeftTurnEnd,
                out _, out var failure), failure.ToString());
            _graph.Build(_roads);
            Assert.True(CarRoute(approach, through));
            Assert.False(CarRoute(approach, left));
        }

        [Theory]
        [InlineData(30, LaneTurnMask.Left)]
        [InlineData(45, LaneTurnMask.Left)]
        [InlineData(-30, LaneTurnMask.Right)]
        public void ObliqueMovementExposesTheTurnThatControlsRouting(float angle, LaneTurnMask turn)
        {
            var approach = AddArm(180, incoming: true);
            var through = AddArm(0);
            var branch = AddArm(angle);
            _graph.Build(_roads);

            var connector = Assert.Single(_graph.Connectors, c => c.Incoming == ForwardLane(approach).Id &&
                c.Outgoing == ForwardLane(branch).Id);
            Assert.Equal(turn, connector.Turn);

            Assert.True(_roads.SetLaneTurnMask(approach, ForwardLane(approach).LaneIndex, turn));
            _graph.Build(_roads);
            Assert.True(CarRoute(approach, branch));
            Assert.False(CarRoute(approach, through));
        }

        [Theory]
        [InlineData(0, JunctionKind.StraightThrough, LaneTurnMask.Straight, LaneTurnMask.Left)]
        [InlineData(30, JunctionKind.Bend, LaneTurnMask.Left, LaneTurnMask.Straight)]
        public void MatchedLaneConnectionRespectsItsConfiguredTurn(float angle, JunctionKind kind,
            LaneTurnMask allowedTurn, LaneTurnMask otherTurn)
        {
            var approach = AddArm(180, incoming: true);
            var continuation = AddArm(angle);
            Assert.Equal(kind, JunctionSolver.Solve(_roads, _junction).Kind);
            _graph.Build(_roads);
            int laneIndex = ForwardLane(approach).LaneIndex;
            Assert.True(CarRoute(approach, continuation));

            Assert.True(_roads.SetLaneTurnMask(approach, laneIndex, otherTurn));
            _graph.Build(_roads);
            Assert.False(CarRoute(approach, continuation));

            Assert.True(_roads.SetLaneTurnMask(approach, laneIndex, allowedTurn));
            _graph.Build(_roads);
            Assert.True(CarRoute(approach, continuation));
        }

        [Fact]
        public void RightOnlyHighwayLanesCanExitAtTaperButCannotContinueStraight()
        {
            var approach = AddArm(180, incoming: true, kind: RoadKind.Highway);
            var through = AddArm(0, kind: RoadKind.Highway);
            var ramp = AddArm(-30, kind: RoadKind.HighwayRamp, laneFlags: RoadNetworkV2.HighwayTaperFlag);
            Assert.Equal(JunctionKind.HighwayTaper, JunctionSolver.Solve(_roads, _junction).Kind);
            _graph.Build(_roads);
            Assert.True(CarRoute(approach, through));
            Assert.True(CarRoute(approach, ramp));

            foreach (var lane in _graph.EdgeLanes.Where(lane => lane.EdgeId == approach && lane.Forward))
                Assert.True(_roads.SetLaneTurnMask(approach, lane.LaneIndex, LaneTurnMask.Right));
            _graph.Build(_roads);
            Assert.False(CarRoute(approach, through));
            Assert.True(CarRoute(approach, ramp));
        }

        [Fact]
        public void TramDeadEndTurnbackRemainsReachable()
        {
            var track = AddArm(180, incoming: true, kind: RoadKind.Boulevard, editFlags: RoadEditFlags.TramTrack);
            _graph.Build(_roads);
            var turnback = Assert.Single(_graph.Connectors, connector => connector.NodeId == _junction);
            Assert.Equal(RoadLaneAgents.Tram, turnback.AllowedAgents);
            Assert.Equal(LaneTurnMask.None, turnback.Turn);
            Assert.Equal(track, _graph.EdgeLanes[turnback.Outgoing.Index].EdgeId);
            Assert.True(_graph.FindVehiclePath(turnback.Incoming, turnback.Outgoing, RoadLaneAgents.Tram, _path));
        }
    }
}
