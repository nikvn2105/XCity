using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2LaneGraphTests
    {
        private readonly RoadNetworkV2 _net = new RoadNetworkV2();
        private readonly LaneGraph _graph = new LaneGraph();
        private readonly List<LaneId> _path = new List<LaneId>();
        private EntityId Node(float x, float z, float y = 0) => _net.AddNode(new Vec3(x, y, z));
        private EntityId Road(EntityId a, EntityId b, RoadKind k = RoadKind.Street)
        {
            _net.TryGetNode(a, out var start);
            _net.TryGetNode(b, out var end);
            return _net.AddEdge(a, b, CubicBezier3D.Line(start.Position, end.Position), k);
        }
        private EdgeLane Lane(EntityId edge, bool forward = true)
        {
            foreach (var lane in _graph.EdgeLanes)
                if (lane.EdgeId == edge && lane.Forward == forward) return lane;
            throw new InvalidOperationException("Missing lane");
        }
        private bool Route(EntityId from, EntityId to, bool a = true, bool b = true) =>
            _graph.FindVehiclePath(Lane(from, a).Id, Lane(to, b).Id, RoadLaneAgents.Car, _path);

        [Fact]
        public void ReversingOneWayChangesBothLanesAndUndoRestoresDirection()
        {
            var start = Node(50, 70);
            var end = Node(120, 70);
            var edge = Road(start, end, RoadKind.OneWay);
            Assert.True(RoadBuilderV2.TryEditEdge(_net, edge, RoadKind.OneWay, RoadEditFlags.ReverseOneWay,
                out var edit, out _));
            Check(end, start);
            Assert.True(edit.Undo());
            Check(start, end);
            Assert.True(edit.Redo());
            Check(end, start);

            void Check(EntityId from, EntityId to)
            {
                _graph.Build(_net);
                Assert.Equal(2, _graph.EdgeLanes.Count);
                foreach (var lane in _graph.EdgeLanes)
                {
                    Assert.Equal(from, lane.FromNode);
                    Assert.Equal(to, lane.ToNode);
                }
            }
        }

        [Theory]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        public void ConnectorsMatchTrimmedLaneEndsAndTangents(int count)
        {
            var center = Node(100, 100, 3);
            for (int i = 0; i < count; i++)
            {
                float angle = i * 2 * MathF.PI / count + .14f * i;
                Road(center, Node(100 + 70 * MathF.Cos(angle), 100 + 70 * MathF.Sin(angle), i),
                    i == 1 ? RoadKind.Avenue : RoadKind.Street);
            }
            _graph.Build(_net);
            Assert.NotEmpty(_graph.Connectors);
            foreach (var c in _graph.Connectors)
            {
                var from = _graph.EdgeLanes[c.Incoming.Index];
                var to = _graph.EdgeLanes[c.Outgoing.Index];
                _graph.SampleLane(c.Id, 0, out var p, out var t);
                Assert.True((from.EndPos - p).Length < .001f);
                Assert.True(Vec3.Dot(from.EndTangent, t) > .995f);
                _graph.SampleLane(c.Id, c.Curve.Length, out p, out t);
                Assert.True((to.StartPos - p).Length < .001f);
                Assert.True(Vec3.Dot(to.StartTangent, t) > .995f);
            }
        }

        [Fact]
        public void CrossingMovementsConflictAndOpposingThroughLanesDoNot()
        {
            var c = Node(100, 100);
            var n = Road(Node(100, 160), c);
            var s = Road(c, Node(100, 40));
            var e = Road(Node(160, 100), c);
            var w = Road(c, Node(40, 100));
            _graph.Build(_net);
            ConnectorLane Movement(EdgeLane a, EdgeLane b) =>
                Assert.Single(_graph.Connectors, v => v.Incoming == a.Id && v.Outgoing == b.Id);
            var ns = Movement(Lane(n), Lane(s));
            var ew = Movement(Lane(e), Lane(w));
            var sn = Movement(Lane(s, false), Lane(n, false));
            var onConnector = ns.Curve.Evaluate(.33f);
            Assert.True(_graph.FindNearestLane(new Vec2(onConnector.X, onConnector.Z), RoadLaneAgents.Service, out var nearest, out _));
            Assert.Equal(ns.Id, nearest);
            Assert.Contains(ew.Id.Index, ns.ConflictIndices);
            Assert.Contains(ns.Id.Index, ew.ConflictIndices);
            Assert.DoesNotContain(sn.Id.Index, ns.ConflictIndices);
            var walk = _graph.Sidewalks;
            var opposite = Assert.Single(walk.Edges, v => v.RoadEdgeId == n && v.IsCrosswalk);
            var far = Assert.Single(walk.Edges, v => v.RoadEdgeId == s && v.IsCrosswalk);
            var path = new List<int>();
            Assert.True(walk.FindPedestrianPath(opposite.From, far.From, path));
            Assert.Contains(path, i => walk.Edges[i].IsFillet);
            // Reach the other side of the *same* incoming road across its zebra.
            Assert.True(walk.FindPedestrianPath(opposite.From, opposite.To, path));
            Assert.True(walk.Edges[Assert.Single(path)].IsCrosswalk);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TurnBanAppliesAtCorrectEndAndOneWayHasNoReturn(bool reverse)
        {
            var c = Node(100, 100);
            var west = Node(40, 100);
            var a = reverse ? Road(c, west) : Road(west, c);
            var b = Road(c, Node(100, 160), RoadKind.OneWay);
            _graph.Build(_net);
            Assert.True(Route(a, b, !reverse));
            Assert.False(Route(b, a, true, reverse));
            _net.TryGetEdge(a, out var edge);
            edge.EditFlags = reverse ? RoadEditFlags.NoLeftTurnStart : RoadEditFlags.NoLeftTurnEnd;
            Assert.True(_net.UpdateEdge(edge));
            _graph.Build(_net);
            Assert.Equal(_net.Version, _graph.BuiltNetworkVersion);
            Assert.False(Route(a, b, !reverse));
        }

        [Fact]
        public void ContinuousMedianBlocksCrossTraffic()
        {
            var c = Node(100, 100);
            Road(Node(30, 100), c, RoadKind.Avenue);
            Road(c, Node(170, 100), RoadKind.Avenue);
            var a = Road(Node(100, 30), c);
            var b = Road(c, Node(100, 170));
            _graph.Build(_net);
            Assert.False(Route(a, b));
        }

        [Fact]
        public void MedianOpeningKeepsLaterAvenueVerticesAndMidblockRouteAligned()
        {
            var opened = Road(Node(30, 100), Node(170, 100), RoadKind.Avenue);
            Assert.True(_net.TryGetEdge(opened, out var edge));
            edge.EditFlags |= RoadEditFlags.OpenMedian;
            Assert.True(_net.UpdateEdge(edge));
            var later = Road(Node(30, 200), Node(170, 200), RoadKind.Avenue);
            _graph.Build(_net);

            var laterInner = Inner(later, true);
            Assert.True(_graph.FindVehiclePath(laterInner.Id, laterInner.RightAdjacentLane, RoadLaneAgents.Car, _path));
            Assert.Equal(new[] { laterInner.Id, laterInner.RightAdjacentLane }, _path);

            var inLane = Inner(opened, true).Id;
            var outLane = Inner(opened, false).Id;
            var turn = Assert.Single(_graph.Connectors, c => c.Incoming == inLane && c.Outgoing == outLane && !c.NodeId.IsValid);
            Assert.True(_graph.FindVehiclePath(inLane, outLane, RoadLaneAgents.Car, _path));
            Assert.Equal(new[] { inLane, turn.Id, outLane }, _path);

            const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var routes = (RouteGraph)typeof(LaneGraph).GetField("_routes", fields).GetValue(_graph);
            var positions = (List<Vec3>)typeof(RouteGraph).GetField("_positions", fields).GetValue(routes);
            for (int i = 0; i < _graph.EdgeLanes.Count; i++)
            {
                Assert.Equal(i, _graph.EdgeLanes[i].Id.Index);
                Assert.Equal(_graph.EdgeLanes[i].EndPos, positions[i]);
            }

            EdgeLane Inner(EntityId id, bool forward) => Assert.Single(_graph.EdgeLanes,
                lane => lane.EdgeId == id && lane.Forward == forward && !lane.LeftAdjacentLane.IsValid);
        }

        [Fact]
        public void CongestionChangesShortestTimeRoute()
        {
            var a = Node(60, 100);
            var b = Node(160, 100);
            var c = Node(110, 145);
            var entry = Road(Node(20, 100), a);
            var direct = Road(a, b);
            Road(a, c);
            Road(c, b);
            var exit = Road(b, Node(200, 100));
            _graph.Build(_net);
            Assert.True(Route(entry, exit));
            Assert.Contains(Lane(direct).Id, _path);
            _net.TryGetEdge(direct, out var road);
            road.TrafficLoad = 5;
            Assert.True(_net.UpdateEdge(road));
            _graph.Build(_net);
            Assert.True(Route(entry, exit));
            Assert.DoesNotContain(Lane(direct).Id, _path);
        }

        [Fact]
        public void RouteCrossesTwoActualDiamondInterchanges()
        {
            var h = Road(Node(40, 240), Node(940, 240), RoadKind.Highway);
            void Diamond(EntityId highway, float t) =>
                Assert.True(RoadBuilderV2.TryPlaceDiamondInterchange(_net, null, highway, t, 80, RoadKind.Street,
                    out _, out var failure), failure.ToString());
            Diamond(h, .25f);
            var ids = new List<EntityId>();
            _net.CopyEdgeIds(ids);
            foreach (var id in ids)
            {
                _net.TryGetEdge(id, out var edge);
                if (edge.Kind == RoadKind.Highway && edge.Length > 400) { Diamond(id, .6f); break; }
            }
            _graph.Build(_net);
            bool found = false;
            foreach (var a in _graph.EdgeLanes)
            foreach (var b in _graph.EdgeLanes)
            {
                _net.TryGetEdge(a.EdgeId, out var from);
                _net.TryGetEdge(b.EdgeId, out var to);
                if (from.Kind != RoadKind.Street || to.Kind != RoadKind.Street || a.StartPos.X + 200 >= b.EndPos.X ||
                    !_graph.FindVehiclePath(a.Id, b.Id, RoadLaneAgents.Freight, _path)) continue;
                var kinds = new List<RoadKind>();
                foreach (var lane in _path)
                {
                    if (lane.IsConnector) continue;
                    _net.TryGetEdge(_graph.EdgeLanes[lane.Index].EdgeId, out var road);
                    if (kinds.Count == 0 || kinds[kinds.Count - 1] != road.Kind) kinds.Add(road.Kind);
                }
                Assert.Equal(new[] { RoadKind.Street, RoadKind.HighwayRamp, RoadKind.Highway,
                    RoadKind.HighwayRamp, RoadKind.Street }, kinds);
                found = true;
                break;
            }
            Assert.True(found);
            foreach (var walk in _graph.Sidewalks.Edges)
                if (_net.TryGetEdge(walk.RoadEdgeId, out var road)) Assert.Equal(RoadKind.Street, road.Kind);
        }

        [Fact]
        public void WorldPositionsCannotTravelUpstreamOnAnIsolatedOneWay()
        {
            Road(Node(20, 60), Node(120, 60), RoadKind.OneWay);
            _graph.Build(_net);
            var start = new Vec2(40, 58.5f);
            var end = new Vec2(100, 58.5f);
            Assert.True(_graph.FindVehiclePath(start, end, RoadLaneAgents.Car, _path));
            Assert.False(_graph.FindVehiclePath(end, start, RoadLaneAgents.Car, _path));
            Assert.Empty(_path);
        }

        [Fact]
        public void SlopedCurvedOffsetSamplesFollowBothTravelDirections()
        {
            var curve = new CubicBezier3D(new Vec3(50, 2, 50), new Vec3(50, 3, 80),
                new Vec3(70, 5, 100), new Vec3(100, 7, 100));
            _net.AddEdge(_net.AddNode(curve.P0), _net.AddNode(curve.P3), curve, RoadKind.Avenue);
            _graph.Build(_net);
            foreach (var lane in _graph.EdgeLanes)
            {
                _graph.SampleLane(lane.Id, lane.Length / 2, out var middle, out var tangent);
                curve.ClosestPoint(new Vec2(middle.X, middle.Z), out float t, out _);
                var right = Vec3.Cross(new Vec3(0, 1, 0), curve.Tangent(t)).Normalized;
                Assert.True((middle - (curve.Evaluate(t) + right * lane.LateralOffset)).Length < .001f);
                _graph.SampleLane(lane.Id, lane.Length / 2 + .05f, out var ahead, out _);
                Assert.True(Vec3.Dot((ahead - middle).Normalized, tangent) > .999f);
                Assert.True(lane.LeftAdjacentLane.IsValid ^ lane.RightAdjacentLane.IsValid);
                int steps = (int)Math.Ceiling(lane.Length / 4);
                float distance = lane.Length * (steps / 2) / steps;
                _graph.SampleLane(lane.Id, distance, out var point, out _);
                Assert.True(_graph.FindNearestLane(new Vec2(point.X, point.Z), RoadLaneAgents.Car,
                    out var nearest, out float along));
                Assert.Equal(lane.Id, nearest);
                Assert.Equal(distance, along, 4);
            }
        }

        [Fact]
        public void SamplingAndBothSearchesAllocateZeroAfterWarmup()
        {
            var c = Node(80, 80);
            var a = Road(Node(20, 80), c);
            var b = Road(c, Node(80, 140));
            _graph.Build(_net);
            var start = Lane(a).Id;
            var end = Lane(b).Id;
            var walk = _graph.Sidewalks.Edges[0];
            var steps = new List<int>();
            bool Query(int i)
            {
                _graph.SampleLane(start, i % 37, out var p, out _);
                _graph.SampleLane(_graph.Connectors[0].Id, i % 11, out _, out _);
                return p.X > 0 && _graph.FindNearestLane(new Vec2(p.X, p.Z), RoadLaneAgents.Car, out _, out _) &&
                    _graph.FindVehiclePath(start, end, RoadLaneAgents.Car, _path) &&
                    _graph.FindPedestrianPath(walk.From, walk.To, steps);
            }
            for (int i = 0; i < 128; i++) Assert.True(Query(i));
            bool ok = true;
            Action measured = () => { for (int i = 0; i < 1024; i++) ok &= Query(i); };
            long bytes = AllocationProbe.Measure(measured);
            Assert.True(ok);
            Assert.Equal(0, bytes);
        }
    }
}
