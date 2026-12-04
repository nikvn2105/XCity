using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2TrafficSignalTests
    {
        private readonly RoadNetworkV2 _net = new RoadNetworkV2();
        private readonly LaneGraph _graph = new LaneGraph();
        private TrafficSignalSystemV2 _signals;
        private VehicleSimulationV2 _cars;
        private EntityId _center;
        private void Build()
        {
            _graph.Build(_net);
            _signals = new TrafficSignalSystemV2(_net, _graph, 8);
            _cars = new VehicleSimulationV2(_net, _graph, _signals);
        }
        private void Junction(int degree, bool skew, bool light)
        {
            var p = new Vec3(300, 2, 300);
            _center = _net.AddNode(p, light);
            for (int i = 0; i < degree; i++)
            {
                float a = (i * 360f / degree - (skew && i % 2 == 1 ? 40 : 0)) * MathF.PI / 180;
                var end = p + new Vec3(MathF.Sin(a) * 100, i * .1f, MathF.Cos(a) * 100);
                _net.AddEdge(_center, _net.AddNode(end), CubicBezier3D.Line(p, end), RoadKind.Street);
            }
            Build();
        }
        [Theory]
        [InlineData(3, false)]
        [InlineData(4, false)]
        [InlineData(4, true)]
        [InlineData(5, false)]
        [InlineData(6, false)]
        public void EntireCycleHasSafeFairPhasesAndExactClearanceWindows(int degree, bool skew)
        {
            Junction(degree, skew, true);
            int count = _signals.GetPhaseCount(_center);
            Assert.True(count >= 2);
            var served = new HashSet<LaneId>();
            var greens = new List<LaneId>();
            var walks = JunctionSolver.Solve(_net, _center).Crosswalks;
            for (int phase = 0; phase < count; phase++)
            {
                greens.Clear();
                foreach (var c in _graph.Connectors)
                {
                    if (_signals.GetConnectorAspect(c.Id) != SignalAspect.Green) continue;
                    Assert.True(served.Add(c.Id));
                    greens.Add(c.Id);
                    Assert.Equal(SignalAspect.Green, _signals.GetIncomingLaneAspect(c.Incoming));
                    foreach (int conflict in c.ConflictIndices)
                        Assert.Equal(SignalAspect.Red, _signals.GetConnectorAspect(_graph.Connectors[conflict].Id));
                    Assert.False(_signals.IsPedestrianCrosswalkGreen(_center, _graph.EdgeLanes[c.Outgoing.Index].EdgeId));
                }
                Assert.NotEmpty(greens);
                _signals.Step(7.875f); Check(SignalAspect.Green);
                _signals.Step(.125f); Check(SignalAspect.Yellow);
                _signals.Step(.375f); Check(SignalAspect.Yellow);
                _signals.Step(.125f); Check(SignalAspect.Red);
                foreach (var walk in walks) Assert.False(_signals.IsPedestrianCrosswalkGreen(_center, walk.EdgeId));
                _signals.Step(.875f); Check(SignalAspect.Red);
                _signals.Step(.125f);
            }
            Assert.Equal(_graph.Connectors.Count, served.Count);
            void Check(SignalAspect active)
            {
                foreach (var c in _graph.Connectors)
                    Assert.Equal(greens.Contains(c.Id) ? active : SignalAspect.Red, _signals.GetConnectorAspect(c.Id));
            }
        }
        private EntityId SpawnTurn(ConnectorLane c, float back)
        {
            var id = _cars.Spawn(VehicleRole.Car, new[] { c.Incoming, c.Id, c.Outgoing },
                _graph.EdgeLanes[c.Incoming.Index].Length - back);
            Assert.True(id.IsValid);
            return id;
        }
        private VehicleAgent Agent(EntityId id)
        {
            Assert.True(_cars.TryGetVehicle(id, out var a));
            return a;
        }
        [Fact]
        public void RedStopsTheFrontBumperBeforePaintThenReleases()
        {
            Junction(4, true, true);
            var turn = AssertFirst(c => _signals.GetConnectorAspect(c.Id) == SignalAspect.Red);
            var id = SpawnTurn(turn, 30);
            for (int i = 0; i < 400; i++) _cars.Step(.05f);
            var stopped = Agent(id);
            Assert.Equal(turn.Incoming, stopped.CurrentLane);
            Assert.Equal(0f, stopped.Speed);
            Assert.InRange(_graph.EdgeLanes[turn.Incoming.Index].Length - stopped.Distance - stopped.Length / 2,
                VehicleSimulationV2.StopMargin - .001f, VehicleSimulationV2.StopMargin + .001f);
            bool entered = false;
            for (int i = 0; i < 6000 && Agent(id).CurrentLane != turn.Outgoing; i++)
            {
                _signals.Step(.05f); _cars.Step(.05f);
                entered |= Agent(id).CurrentLane == turn.Id;
            }
            Assert.True(entered);
            Assert.Equal(turn.Outgoing, Agent(id).CurrentLane);
        }
        private ConnectorLane AssertFirst(Predicate<ConnectorLane> match)
        {
            foreach (var c in _graph.Connectors) if (match(c)) return c;
            throw new InvalidOperationException("Missing movement");
        }
        [Fact]
        public void UnsignalizedConflictIsReservedUntilRearClears()
        {
            Junction(4, false, false);
            bool Straight(ConnectorLane c) => Vec3.Dot(_graph.EdgeLanes[c.Incoming.Index].EndTangent,
                _graph.EdgeLanes[c.Outgoing.Index].StartTangent) > .99f;
            var a = AssertFirst(Straight);
            var b = AssertFirst(c => Straight(c) && Contains(a.ConflictIndices, c.Id.Index));
            var first = SpawnTurn(a, 12);
            var second = SpawnTurn(b, 12);
            bool sawFirst = false, sawSecond = false;
            for (int i = 0; i < 800; i++)
            {
                _cars.Step(.05f);
                var x = Agent(first); var y = Agent(second);
                sawFirst |= x.CurrentLane == a.Id;
                sawSecond |= y.CurrentLane == b.Id;
                if (x.CurrentLane == a.Id || x.CurrentLane == a.Outgoing && x.Distance < x.Length * .5f)
                    Assert.Equal(b.Incoming, y.CurrentLane);
            }
            Assert.True(sawFirst && sawSecond);
            static bool Contains(IReadOnlyList<int> ids, int value)
            { for (int i = 0; i < ids.Count; i++) if (ids[i] == value) return true; return false; }
        }
        [Fact]
        public void EmergencyGetsTheFirstClearGapAtAnUnsignalizedIntersection()
        {
            Junction(4, false, false);
            bool Straight(ConnectorLane c) => Vec3.Dot(_graph.EdgeLanes[c.Incoming.Index].EndTangent,
                _graph.EdgeLanes[c.Outgoing.Index].StartTangent) > .99f;
            var a = AssertFirst(Straight);
            ConnectorLane b = null;
            foreach (int i in a.ConflictIndices)
                if (Straight(_graph.Connectors[i])) { b = _graph.Connectors[i]; break; }
            Assert.NotNull(b);
            var car = SpawnTurn(a, 11);
            var emergency = _cars.Spawn(VehicleRole.Emergency, new[] { b.Incoming, b.Id, b.Outgoing },
                _graph.EdgeLanes[b.Incoming.Index].Length - 11);
            Assert.True(emergency.IsValid);
            bool passed = false;
            for (int i = 0; i < 100; i++)
            {
                _cars.Step(.05f);
                if (Agent(emergency).CurrentLane == b.Id) { passed = true; break; }
                Assert.Equal(a.Incoming, Agent(car).CurrentLane);
            }
            Assert.True(passed);
            Assert.Equal(a.Incoming, Agent(car).CurrentLane);
        }

        private EdgeLane Bend()
        {
            var curve = new CubicBezier3D(new Vec3(40, 2, 80), new Vec3(100, 4, 85), new Vec3(150, 6, 130), new Vec3(140, 7, 220));
            _net.AddEdge(_net.AddNode(curve.P0), _net.AddNode(curve.P3), curve, RoadKind.Street);
            Build();
            foreach (var lane in _graph.EdgeLanes) if (lane.Forward) return lane;
            throw new InvalidOperationException();
        }
        [Fact]
        public void FollowersOnGradedBendDoNotPassOrJump()
        {
            var lane = Bend();
            var ids = new EntityId[6];
            for (int i = 0; i < ids.Length; i++)
                ids[i] = _cars.Spawn(VehicleRole.Car, new[] { lane.Id }, 8 * i);
            for (int step = 0; step < 320; step++)
            {
                _cars.SampleVehiclePose(ids[0], out var before, out _, out _);
                _cars.Step(.05f);
                _cars.SampleVehiclePose(ids[0], out var after, out _, out _);
                Assert.InRange((after - before).Length, 0, .58f);
                for (int i = 1; i < ids.Length; i++)
                    if (Agent(ids[i]).Active) Assert.True(Agent(ids[i]).Distance - Agent(ids[i - 1]).Distance >= 5.49f);
            }
            Assert.True(Agent(ids[0]).Travelled > 30);
        }
        [Fact]
        public void ParkingAndBusUseTrimmedDirectedLaneMetres()
        {
            var lane = Bend();
            var id = _cars.Spawn(VehicleRole.Bus, new[] { lane.Id });
            Assert.NotEmpty(_cars.ParkingSlots);
            foreach (var slot in _cars.ParkingSlots)
                Assert.InRange(slot.Distance, 6 + slot.Length / 2, _graph.EdgeLanes[slot.Lane.Index].Length - 6 - slot.Length / 2);
            Assert.True(_cars.TryReserveParkingSlot(id, 0));
            Assert.False(_cars.TryReserveParkingSlot(id, 0));
            Assert.True(_cars.ReleaseParkingSlot(id, 0));
            Assert.True(_cars.SetBusStop(id, new BusStopV2(lane.EdgeId, 45, 1), 2));
            bool stopped = false, departed = false;
            float previous = 0;
            for (int i = 0; i < 600; i++)
            {
                _cars.Step(.05f);
                var a = Agent(id);
                Assert.True(Math.Abs(a.LateralPullOffset - previous) < .2f);
                previous = a.LateralPullOffset;
                if (a.DwellTimer > 0)
                { stopped = true; Assert.True(a.PullingOver); Assert.Equal(0, a.Speed); Assert.True(previous > 1); }
                if (stopped && !a.PullingOver && a.Speed > 0) departed = true;
            }
            Assert.True(stopped && departed);
        }
        [Fact]
        public void ChangingLanesPreservesPositionOnACurvedAvenue()
        {
            var c = new CubicBezier3D(new Vec3(20, 3, 60), new Vec3(50, 5, 65), new Vec3(60, 8, 120), new Vec3(140, 6, 140));
            _net.AddEdge(_net.AddNode(c.P0), _net.AddNode(c.P3), c, RoadKind.Avenue);
            Build();
            var from = _graph.EdgeLanes[2];
            var to = from.RightAdjacentLane;
            Assert.True(to.IsValid);
            var id = _cars.Spawn(VehicleRole.Car, new[] { from.Id, to }, from.Length * .4f);
            Assert.True(_cars.SampleVehiclePose(id, out var start, out _, out _));
            _cars.Step(.01f);
            Assert.Equal(to, Agent(id).CurrentLane);
            Assert.True(_cars.SampleVehiclePose(id, out var next, out _, out _));
            Assert.True((next - start).Length < .002f);
            for (int i = 0; i < 150; i++) _cars.Step(.05f);
            Assert.Equal(0, Agent(id).LateralPullOffset);
        }

        [Fact]
        public void StepsWithActiveVehiclesAndSignalTransitionsAllocateZero()
        {
            Junction(5, false, true);
            var c = _graph.Connectors[0];
            var id = SpawnTurn(c, 75);
            for (int i = 0; i < 100; i++) { _signals.Step(.25f); _cars.Step(.01f); }
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1600; i++) { _signals.Step(.05f); _cars.Step(.01f); }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.Equal(0, bytes);
            Assert.True(Agent(id).Travelled > 10);
        }
    }
}
