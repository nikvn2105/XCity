using System;
using System.Collections.Generic;
using System.Linq;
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
        public void BusAcceptsCurbStopOnCenteredOneWayLane()
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(140, 0, 20);
            var edge = _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b),
                RoadKind.OneWay, laneFlags: RoadProfile.EncodeLaneFlags(0, 1, false));
            Build();
            var lane = Assert.Single(_graph.EdgeLanes);
            Assert.Equal(0f, lane.LateralOffset);
            var bus = _cars.Spawn(VehicleRole.Bus, new[] { lane.Id });
            Assert.True(_cars.SetBusStop(bus, new BusStopV2(edge, 50f, 1), 2f));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(1)]
        public void QueuedMergeLeavesRoomForLeaderOnShorterInnerLane(int bend)
        {
            var curve = new CubicBezier3D(new Vec3(20, 0, 100), new Vec3(60, 0, 100),
                new Vec3(100, 0, 100 + bend * 40), new Vec3(100, 0, 100 + bend * 80));
            _net.AddEdge(_net.AddNode(curve.P0), _net.AddNode(curve.P3), curve, RoadKind.OneWay);
            Build();
            var a = _graph.EdgeLanes[0];
            var b = _graph.EdgeLanes[1];
            var (outer, inner) = a.Length > b.Length ? (a, b) : (b, a);
            var route = new[] { outer.Id, inner.Id };
            float stop = outer.Length - VehicleSimulationV2.StopMargin - VehicleSimulationV2.VehicleLength(VehicleRole.Car) * .5f;
            float beside = inner.Geometry.DistanceAtParameter(outer.Geometry.ParameterAt(stop));
            var leader = _cars.Spawn(VehicleRole.Car, route, stop);
            var follower = _cars.Spawn(VehicleRole.Car, route, stop - 6f, visualVariant: 7);
            var passing = _cars.Spawn(VehicleRole.Car, new[] { inner.Id }, beside + 1f);
            Assert.True(leader.IsValid && follower.IsValid && passing.IsValid);

            for (int i = 0; i < 100; i++)
            {
                _cars.Step(.1f);
                var front = Agent(leader);
                var rear = Agent(follower);
                var through = Agent(passing);
                if (through.Active) Assert.Equal(outer.Id, front.CurrentLane);
                if (front.Active && rear.CurrentLane == front.CurrentLane)
                    Assert.True(front.Distance - rear.Distance >= (front.Length + rear.Length) * .5f + .999f);
            }
            foreach (var id in new[] { passing, leader, follower })
            {
                Assert.Equal(inner.Id, Agent(id).CurrentLane);
                Assert.False(Agent(id).Active);
            }
        }

        [Theory]
        [InlineData(59.92332f, 59.9342f, false)]
        [InlineData(60f, 60f, true)]
        public void ConsecutiveLaneChangesFinishAtNearbyDestination(float start, float end, bool reverse)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(180, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b),
                RoadKind.OneWay, laneFlags: RoadProfile.EncodeLaneFlags(0, 3, false));
            Build();
            var source = _graph.EdgeLanes[reverse ? 2 : 0].Id;
            var middle = _graph.EdgeLanes[1].Id;
            var target = _graph.EdgeLanes[reverse ? 0 : 2].Id;
            var car = _cars.Spawn(VehicleRole.Car, new[] { source, middle, target }, start, destination: end);
            var follower = _cars.Spawn(VehicleRole.Car, new[] { source }, start - 6);
            var passing = _cars.Spawn(VehicleRole.Emergency, new[] { target }, start - 15);
            Assert.True(car.IsValid && follower.IsValid && passing.IsValid);
            Assert.True(_cars.SampleVehiclePose(car, out var previous, out _, out _));

            for (int i = 0; i < 200; i++)
            {
                _cars.Step(.1f);
                var front = Agent(car);
                if (i == 0) Assert.Equal(middle, front.CurrentLane);
                Assert.True(_cars.SampleVehiclePose(car, out var position, out _, out _));
                Assert.True((position - previous).Length < .5f);
                previous = position;
                if (front.CurrentLane == middle && front.LateralPullOffset != 0)
                    Assert.True(front.Distance - Agent(follower).Distance >= front.Length + .999f);
                if (front.CurrentLane == target && Agent(passing).Active)
                    Assert.True(Math.Abs(Agent(passing).Distance - front.Distance) >=
                        (front.Length + Agent(passing).Length) * .5f + .999f);
            }
            Assert.Equal(target, Agent(car).CurrentLane);
            Assert.InRange(Math.Abs(Agent(car).Distance - end), 0, .001f);
            Assert.InRange(Math.Abs(Agent(car).Travelled - (end - start)), 0, .001f);
            Assert.False(Agent(car).Active);
            Assert.False(Agent(follower).Active);
            Assert.False(Agent(passing).Active);
        }

        [Fact]
        public void ConsecutiveLaneChangesRespectAccelerationAtAStandstill()
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(180, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b),
                RoadKind.Highway, laneFlags: RoadProfile.EncodeOneWayHighwayFlags(3));
            Build();
            var route = new[] { _graph.EdgeLanes[0].Id, _graph.EdgeLanes[1].Id, _graph.EdgeLanes[2].Id };
            var car = _cars.Spawn(VehicleRole.Car, route, 60, destination: 60);
            Assert.True(car.IsValid);
            const float dt = .05f;
            Assert.True(_cars.SampleVehiclePose(car, out var previous, out _, out _));
            float speed = 0;
            for (int i = 0; i < 120; i++)
            {
                _cars.Step(dt);
                Assert.True(_cars.SampleVehiclePose(car, out var position, out _, out _));
                float nextSpeed = (position - previous).Length / dt;
                Assert.InRange(Math.Abs(nextSpeed - speed) / dt, 0, VehicleSimulationV2.BaseAcceleration);
                previous = position;
                speed = nextSpeed;
            }
            Assert.Equal(route[2], Agent(car).CurrentLane);
            Assert.False(Agent(car).Active);
        }

        [Theory]
        [InlineData(VehicleScaleCatalog.ResidentScooterVariantStart)]
        [InlineData(0)]
        public void ConsecutiveLaneChangesFinishAtJunctionStopLine(byte variant)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(310, 0, 20);
            var c = new Vec3(410, 0, 20);
            var junction = _net.AddNode(b);
            var flags = RoadProfile.EncodeLaneFlags(0, 3, false);
            _net.AddEdge(_net.AddNode(a), junction, CubicBezier3D.Line(a, b), RoadKind.OneWay, laneFlags: flags);
            _net.AddEdge(junction, _net.AddNode(c), CubicBezier3D.Line(b, c), RoadKind.OneWay, laneFlags: flags);
            Build();
            var source = _graph.EdgeLanes[0];
            var middle = _graph.EdgeLanes[1];
            var target = _graph.EdgeLanes[2];
            var turn = Assert.Single(_graph.Connectors, x => x.Incoming == target.Id);
            float start = source.Length - 8.75f;
            var car = _cars.Spawn(VehicleRole.Car, new[] { source.Id, middle.Id, target.Id, turn.Id, turn.Outgoing },
                start, variant);
            var behind = _cars.Spawn(VehicleRole.Car, new[] { source.Id }, start - 6);
            var beside = _cars.Spawn(VehicleRole.Car, new[] { middle.Id }, start - 6);
            Assert.True(car.IsValid && behind.IsValid && beside.IsValid);

            int stopped = 0;
            float offset = float.PositiveInfinity;
            for (int i = 0; i < 250; i++)
            {
                _cars.Step(.1f);
                var front = Agent(car);
                if (i == 0) Assert.Equal(middle.Id, front.CurrentLane);
                if (front.CurrentLane == middle.Id)
                {
                    float stop = middle.Length - front.Length * .5f - VehicleSimulationV2.StopMargin;
                    Assert.True(front.Distance <= stop + .001f);
                    if (Math.Abs(front.Distance - stop) < .001f) stopped++;
                    Assert.True(Math.Abs(front.LateralPullOffset) <= offset);
                    offset = Math.Abs(front.LateralPullOffset);
                    if (offset > 0) CheckGap(Agent(behind));
                    CheckGap(Agent(beside));
                }
                if (front.CurrentLane == target.Id && front.LateralPullOffset != 0)
                    CheckGap(Agent(beside));

                void CheckGap(VehicleAgent follower) =>
                    Assert.True(front.Distance - follower.Distance >= (front.Length + follower.Length) * .5f + .999f);
            }
            Assert.True(stopped > 1);
            Assert.Equal(turn.Outgoing, Agent(car).CurrentLane);
            Assert.False(Agent(car).Active);
            Assert.False(Agent(behind).Active);
            Assert.False(Agent(beside).Active);
        }

        [Fact]
        public void LaneEntryWaitsForVehicleStraddlingConnectorStart()
        {
            Junction(4, false, false);
            var turn = _graph.Connectors[0];
            var route = new[] { turn.Incoming, turn.Id, turn.Outgoing };
            var end = _graph.EdgeLanes[turn.Incoming.Index].Length;
            var truck = _cars.Spawn(VehicleRole.Garbage, route, end);
            var fire = _cars.SpawnParked(VehicleRole.Emergency, 0, default, new Vec3(1, 0, 0));
            _cars.Step(.1f);
            Assert.Equal(turn.Id, Agent(truck).CurrentLane);
            Assert.False(_cars.UnparkAndRoute(fire, route, end));
            Assert.True(Agent(fire).Parked);
            Assert.False(_cars.Spawn(VehicleRole.Car, route, end).IsValid);
            for (int i = 0; i < 30; i++) _cars.Step(.1f);
            Assert.True(_cars.UnparkAndRoute(fire, route, end));
            for (int i = 0; i < 150; i++) _cars.Step(.1f);
            Assert.False(Agent(fire).Active);
        }

        [Fact]
        public void MergeWaitsForBusStraddlingConnectorExit()
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(110, 0, 20);
            var c = new Vec3(210, 0, 20);
            var junction = _net.AddNode(b);
            var flags = RoadProfile.EncodeLaneFlags(0, 2, false);
            _net.AddEdge(_net.AddNode(a), junction, CubicBezier3D.Line(a, b), RoadKind.OneWay, laneFlags: flags);
            _net.AddEdge(junction, _net.AddNode(c), CubicBezier3D.Line(b, c), RoadKind.OneWay, laneFlags: flags);
            Build();
            var exit = _graph.EdgeLanes[2].Id;
            var source = _graph.EdgeLanes[3].Id;
            var turn = Assert.Single(_graph.Connectors, x => x.Outgoing == exit);
            var bus = _cars.Spawn(VehicleRole.Bus, new[] { turn.Incoming, turn.Id, exit },
                _graph.EdgeLanes[turn.Incoming.Index].Length);
            var car = _cars.Spawn(VehicleRole.Car, new[] { source, exit });
            _cars.Step(.1f);
            Assert.Equal(turn.Id, Agent(bus).CurrentLane);
            Assert.Equal(source, Agent(car).CurrentLane);
            for (int i = 0; i < 200; i++)
            {
                _cars.Step(.1f);
                var x = Agent(car);
                var y = Agent(bus);
                if (x.Active && y.Active && x.CurrentLane == exit && y.CurrentLane == exit)
                    Assert.True(Math.Abs(x.Distance - y.Distance) >= (x.Length + y.Length) * .5f + .999f);
            }
            Assert.False(Agent(car).Active);
            Assert.False(Agent(bus).Active);
        }

        [Fact]
        public void ConsecutiveLaneChangesClearTheUpstreamConnector()
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(110, 0, 20);
            var c = new Vec3(210, 0, 20);
            var junction = _net.AddNode(b);
            var flags = RoadProfile.EncodeLaneFlags(0, 3, false);
            _net.AddEdge(_net.AddNode(a), junction, CubicBezier3D.Line(a, b), RoadKind.OneWay, laneFlags: flags);
            _net.AddEdge(junction, _net.AddNode(c), CubicBezier3D.Line(b, c), RoadKind.OneWay, laneFlags: flags);
            Build();
            var exit = _graph.EdgeLanes[3].Id;
            var turn = Assert.Single(_graph.Connectors, x => x.Outgoing == exit);
            var target = _graph.EdgeLanes[5].Id;
            var car = _cars.Spawn(VehicleRole.Car, new[] { exit, _graph.EdgeLanes[4].Id, target }, 2, destination: 2.01f);
            var through = SpawnTurn(turn, 6);
            var merging = _cars.Spawn(VehicleRole.Car, new[] { _graph.EdgeLanes[1].Id, turn.Incoming, turn.Id, exit },
                _graph.EdgeLanes[1].Length - 6);
            Assert.True(car.IsValid && merging.IsValid);
            _cars.Step(.1f);
            Assert.Equal(_graph.EdgeLanes[1].Id, Agent(merging).CurrentLane);
            for (int i = 0; i < 200; i++) _cars.Step(.1f);
            foreach (var id in new[] { through, merging })
            {
                Assert.Equal(exit, Agent(id).CurrentLane);
                Assert.False(Agent(id).Active);
            }
            Assert.Equal(target, Agent(car).CurrentLane);
            Assert.False(Agent(car).Active);
        }

        [Theory]
        [InlineData(.3f, false, false, 0)]
        [InlineData(.1f, true, false, 0)]
        [InlineData(.05f, false, false, 0)]
        [InlineData(.3f, false, true, 0)]
        [InlineData(.1f, true, false, 1)]
        [InlineData(.05f, false, false, 1)]
        [InlineData(.05f, true, false, -1)]
        [InlineData(.1f, false, false, -1)]
        public void ShadowPreservesMergeClearanceAtTheStopLine(float dt, bool reverse, bool leaderFirst, int bend)
        {
            var curve = bend == 0 ? CubicBezier3D.Line(new Vec3(10, 0, 20), new Vec3(79.202f, 0, 20)) :
                new CubicBezier3D(new Vec3(20, 0, 100), new Vec3(60, 0, 100),
                    new Vec3(100, 0, 100 + bend * 40), new Vec3(100, 0, 100 + bend * 80));
            _net.AddEdge(_net.AddNode(curve.P0), _net.AddNode(curve.P3), curve, RoadKind.OneWay);
            Build();
            var source = _graph.EdgeLanes[reverse ? 1 : 0];
            var target = _graph.EdgeLanes[reverse ? 0 : 1];
            var route = new[] { source.Id, target.Id };
            const float clearance = (4.6f + 1.75f) * .5f + 1f;
            float stop = source.Length - VehicleSimulationV2.StopMargin - 4.6f * .5f;
            // A few float steps of clearance on the straight. On bends, passing traffic
            // keeps the leader waiting while the follower closes the gap over several steps.
            if (bend != 0)
            {
                Assert.NotEqual(source.Length, target.Length);
                float beside = target.Geometry.DistanceAtParameter(source.Geometry.ParameterAt(stop));
                Assert.True(_cars.Spawn(VehicleRole.Car, new[] { target.Id }, beside + 1f).IsValid);
            }
            EntityId leader = default;
            if (leaderFirst) leader = _cars.Spawn(VehicleRole.Car, route, stop, 4);
            float extra = bend == 0 ? .000025f : .4f;
            var follower = _cars.Spawn(VehicleRole.Car, route, stop - clearance - extra, 15);
            if (!leaderFirst) leader = _cars.Spawn(VehicleRole.Car, route, stop, 4);
            Assert.True(leader.IsValid && follower.IsValid);

            for (int i = 0; i < 200; i++)
            {
                _cars.Step(dt);
                var front = Agent(leader);
                var rear = Agent(follower);
                if (!front.Active) continue;
                if (front.CurrentLane == source.Id && rear.CurrentLane == target.Id)
                {
                    float ahead = target.Geometry.DistanceAtParameter(source.Geometry.ParameterAt(front.Distance));
                    Assert.True(ahead - rear.Distance >= clearance);
                }
                if (front.CurrentLane == rear.CurrentLane)
                    Assert.True(front.Distance - rear.Distance >= clearance);
            }
            Assert.False(Agent(leader).Active);
            Assert.False(Agent(follower).Active);
        }

        [Theory]
        [InlineData(291.0871f)]
        [InlineData(275.78937f)]
        public void MergingPickupLeavesRoomForScooterToCrossItsShadow(float length)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(10 + length, 0, 20);
            _net.AddEdge(_net.AddNode(a, isMapGate: true), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.OneWay);
            Build();
            var left = _graph.EdgeLanes[0];
            var right = _graph.EdgeLanes[1];
            const float clearance = (2f + 5.35f) * .5f + 1f;
            float stop = left.Length - VehicleSimulationV2.StopMargin - 1f;
            // The pickup merges first and brakes behind the scooter. Its shadow still occupies the right lane.
            var pickup = _cars.Spawn(VehicleRole.Car, new[] { right.Id, left.Id }, stop - clearance - .2f, 7);
            var scooter = _cars.Spawn(VehicleRole.Car, new[] { left.Id, right.Id }, stop, VehicleScaleCatalog.ResidentScooterVariantStart);
            Assert.True(pickup.IsValid && scooter.IsValid);
            Assert.Equal(5.35f, Agent(pickup).Length);
            Assert.Equal(2f, Agent(scooter).Length);

            long start = GC.GetAllocatedBytesForCurrentThread();
            _cars.Step(.1f);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.Equal(left.Id, Agent(pickup).CurrentLane);
            Assert.NotEqual(0f, Agent(pickup).LateralPullOffset);
            float separation = stop - Agent(pickup).Distance;
            for (int i = 0; i < 100; i++) _cars.Step(.1f);
            var front = Agent(scooter);
            var rear = Agent(pickup);
            Assert.True(!front.Active && !rear.Active,
                $"Scooter {front.Distance:R}, pickup {rear.Distance:R}, gap {front.Distance - rear.Distance - clearance:R}");
            Assert.Equal(right.Id, front.CurrentLane);
            Assert.Equal(left.Id, rear.CurrentLane);
            Assert.True(separation >= clearance);
            Assert.Equal(0, bytes);
        }

        [Fact]
        public void FollowerCanStartMergingWhenLeaderStillFits()
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(180, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.OneWay);
            Build();
            var lane = _graph.EdgeLanes[0];
            var target = _graph.EdgeLanes[1].Id;
            var route = new[] { lane.Id, target };
            float stop = lane.Length - VehicleSimulationV2.StopMargin - VehicleSimulationV2.VehicleLength(VehicleRole.Car) * .5f;
            var leader = _cars.Spawn(VehicleRole.Car, route, stop);
            var follower = _cars.Spawn(VehicleRole.Car, route, stop - 12f);
            var passing = _cars.Spawn(VehicleRole.Car, new[] { target }, stop + 1f);
            Assert.True(leader.IsValid && follower.IsValid && passing.IsValid);

            _cars.Step(.1f);
            Assert.Equal(lane.Id, Agent(leader).CurrentLane);
            Assert.Equal(target, Agent(follower).CurrentLane);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(6)]
        public void ReciprocalMergePreservesSpaceForCarAtStopLine(byte variant)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(74, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.OneWay);
            Build();
            var left = _graph.EdgeLanes[0];
            var right = _graph.EdgeLanes[1];
            float stop = left.Length - VehicleSimulationV2.StopMargin - VehicleSimulationV2.VehicleLength(VehicleRole.Car, variant) * .5f;
            const byte scooter = VehicleScaleCatalog.ResidentScooterVariantStart;
            var car = _cars.Spawn(VehicleRole.Car, new[] { left.Id, right.Id }, stop, variant);
            var passing = _cars.Spawn(VehicleRole.Car, new[] { right.Id }, stop, scooter);
            var behind = _cars.Spawn(VehicleRole.Car, new[] { left.Id }, stop - 5, scooter);
            var swapping = _cars.Spawn(VehicleRole.Car, new[] { right.Id, left.Id }, stop - 5, scooter);
            Assert.True(car.IsValid && passing.IsValid && behind.IsValid && swapping.IsValid);
            for (int i = 0; i < 100; i++) _cars.Step(.1f);
            Assert.Equal(right.Id, Agent(car).CurrentLane);
            Assert.Equal(left.Id, Agent(swapping).CurrentLane);
            foreach (var id in new[] { car, passing, behind, swapping }) Assert.False(Agent(id).Active);
        }

        [Theory]
        [InlineData(5.6f, false)]
        [InlineData(5.6f, true)]
        [InlineData(5.95f, false)]
        public void DoubleMergeCannotTrapThroughCarAtStopLine(float separation, bool reverse)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(310, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b),
                RoadKind.OneWay, laneFlags: RoadProfile.EncodeLaneFlags(0, 3, false));
            Build();
            var from = _graph.EdgeLanes[reverse ? 2 : 0];
            var middle = _graph.EdgeLanes[1].Id;
            var to = _graph.EdgeLanes[reverse ? 0 : 2].Id;
            float stop = from.Length - VehicleSimulationV2.StopMargin - 4.85f * .5f;
            var turn = _cars.Spawn(VehicleRole.Car, new[] { from.Id, middle, to }, stop, 6);
            var through = _cars.Spawn(VehicleRole.Car, new[] { to, middle }, stop - separation, 6);
            Assert.True(turn.IsValid && through.IsValid);
            for (int i = 0; i < 200; i++)
            {
                _cars.Step(.1f);
                var x = Agent(turn);
                var y = Agent(through);
                if (x.Active && y.Active && x.CurrentLane == y.CurrentLane)
                    Assert.True(Math.Abs(x.Distance - y.Distance) >= 5.85f);
            }
            Assert.False(Agent(turn).Active);
            Assert.False(Agent(through).Active);
        }

        [Theory]
        [InlineData(.05f)]
        [InlineData(.1f)]
        [InlineData(.3f)]
        public void OpposingDoubleMergesKeepTheirGapWhileMiddleLaneIsBusy(float dt)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(310, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b),
                RoadKind.OneWay, laneFlags: RoadProfile.EncodeLaneFlags(0, 3, false));
            Build();
            var left = _graph.EdgeLanes[0];
            var middle = _graph.EdgeLanes[1].Id;
            var right = _graph.EdgeLanes[2].Id;
            float stop = left.Length - VehicleSimulationV2.StopMargin - 4.85f * .5f;
            var turn = _cars.Spawn(VehicleRole.Car, new[] { left.Id, middle, right }, stop, 6);
            var other = _cars.Spawn(VehicleRole.Car, new[] { right, middle, left.Id }, stop - 5.95f, 6);
            var passing = _cars.Spawn(VehicleRole.Car, new[] { middle }, stop - 1f);
            Assert.True(turn.IsValid && other.IsValid && passing.IsValid);
            for (int i = 0; i < 200; i++)
            {
                _cars.Step(dt);
                var x = Agent(turn);
                var y = Agent(other);
                if (x.Active && y.Active && x.CurrentLane == y.CurrentLane)
                    Assert.True(x.Distance - y.Distance >= 5.85f);
            }
            Assert.False(Agent(passing).Active);
            Assert.False(Agent(turn).Active);
            Assert.False(Agent(other).Active);
        }

        [Theory]
        [InlineData(15f, 3.93635f, 5.7f, false)]
        [InlineData(12f, 1f, 11f, false)]
        [InlineData(20f, .0001f, 0f, true)]
        [InlineData(15f, 5.95f, 3f, true)]
        [InlineData(15f, 1f, 0f, true, false)]
        public void OpposingMergesKeepOneCarAbleToClearTheOtherBeforeTheLine(
            float approach, float separation, float offset, bool rearFirst, bool occupied = true)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(310, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b),
                RoadKind.OneWay, laneFlags: RoadProfile.EncodeLaneFlags(0, 3, false));
            Build();
            var left = _graph.EdgeLanes[0];
            var middle = _graph.EdgeLanes[1].Id;
            var right = _graph.EdgeLanes[2].Id;
            float stop = left.Length - VehicleSimulationV2.StopMargin - 4.85f * .5f;
            float start = stop - approach;
            if (occupied)
                Assert.True(_cars.Spawn(VehicleRole.Car, new[] { middle }, start + offset, 4).IsValid);
            var rearRoute = new[] { right, middle, left.Id };
            EntityId rear = default;
            if (rearFirst) rear = _cars.Spawn(VehicleRole.Car, rearRoute, start - separation, 6);
            var front = _cars.Spawn(VehicleRole.Car, new[] { left.Id, middle, right }, start, 6);
            if (!rearFirst) rear = _cars.Spawn(VehicleRole.Car, rearRoute, start - separation, 6);
            Assert.True(front.IsValid && rear.IsValid);
            for (int i = 0; i < 200; i++)
            {
                _cars.Step(.1f);
                var x = Agent(front);
                var y = Agent(rear);
                if (!x.Active || !y.Active) continue;
                if (x.CurrentLane == y.CurrentLane)
                    Assert.True(Math.Abs(x.Distance - y.Distance) >= 5.85f);
                if (x.CurrentLane != right && y.CurrentLane != left.Id)
                    Assert.True(stop - Math.Min(x.Distance, y.Distance) >= 5.85f);
            }
            Assert.False(Agent(front).Active);
            Assert.False(Agent(rear).Active);
            Assert.Equal(right, Agent(front).CurrentLane);
            Assert.Equal(left.Id, Agent(rear).CurrentLane);
        }

        [Theory]
        [InlineData(3, false)]
        [InlineData(4, false)]
        [InlineData(3, true)]
        [InlineData(4, true)]
        [InlineData(2, false)]
        [InlineData(5, false)]
        public void ReciprocalQueueClearsWithoutCuttingOffThePriorityScooter(int count, bool reverse)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(310, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b),
                RoadKind.OneWay, laneFlags: RoadProfile.EncodeLaneFlags(0, 3, false));
            Build();
            var inner = _graph.EdgeLanes[0].Id;
            var middle = _graph.EdgeLanes[1].Id;
            var outer = _graph.EdgeLanes[2].Id;
            var across = new[] { inner, middle, outer };
            var back = new[] { middle, inner };
            // Node 36 at step 11279: 156, 199, 409, optionally 411.
            var ids = new EntityId[count];
            var positions = new[] { 90.4763947f, 92.36364f, 93.4763947f, 96.485054f, 97.03865f };
            var old = new LaneId[count];
            if (reverse)
            {
                // Reuse slots in reverse order to preserve ID priority while reversing updates.
                for (int i = 0; i < count; i++)
                    ids[i] = _cars.SpawnParked(VehicleRole.Car, 0, a, new Vec3(1, 0, 0));
                foreach (var id in ids) Assert.True(_cars.Despawn(id));
            }
            for (int k = 0; k < count; k++)
            {
                int i = reverse ? count - k - 1 : k;
                var route = i == 1 ? back : count == 5 && i >= 3 ? new[] { i == 3 ? inner : middle } : across;
                old[i] = route[0];
                ids[i] = _cars.Spawn(VehicleRole.Car, route, positions[i],
                    (byte)(i == 1 ? 7 : VehicleScaleCatalog.ResidentScooterVariantStart));
                Assert.True(ids[i].IsValid);
                Assert.Equal(i == 1 ? 5.35f : 2f, Agent(ids[i]).Length);
            }
            for (int i = 1; i < count; i++) Assert.True(ids[i - 1].CompareTo(ids[i]) < 0);
            long allocated = 0;
            for (int step = 0; step < 300; step++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                _cars.Step(.1f);
                allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                if (step == 0 && count == 2)
                {
                    Assert.True(Agent(ids[0]).Speed > 0);
                    Assert.Equal(0f, Agent(ids[1]).Speed);
                }
                if (step == 0 && count == 5)
                {
                    Assert.Equal(positions[0], Agent(ids[0]).Distance);
                    Assert.InRange(Agent(ids[1]).Distance, positions[1], positions[1] + .0001f);
                }
                for (int i = 0; i < count; i++)
                {
                    var x = Agent(ids[i]);
                    if (x.LateralPullOffset == 0) old[i] = x.CurrentLane;
                }
                for (int i = 0; i < count; i++)
                for (int j = 0; j < i; j++)
                {
                    var x = Agent(ids[i]);
                    var y = Agent(ids[j]);
                    if (x.Active && y.Active && (x.CurrentLane == y.CurrentLane || old[i] == y.CurrentLane ||
                        x.CurrentLane == old[j] || old[i] == old[j]))
                        Assert.True(Math.Abs(x.Distance - y.Distance) >= (x.Length + y.Length) * .5f + .999f);
                }
            }
            Assert.Equal(0, allocated);
            foreach (var id in ids) Assert.False(Agent(id).Active);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(true, true)]
        [InlineData(false, false)]
        [InlineData(false, true)]
        public void ReciprocalMergeLetsThroughVehiclePassCarAtDestination(bool scooter, bool withFollower)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(310, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b),
                RoadKind.OneWay, laneFlags: RoadProfile.EncodeLaneFlags(0, 3, false));
            Build();
            var inner = _graph.EdgeLanes[0].Id;
            var middle = _graph.EdgeLanes[1].Id;
            var outer = _graph.EdgeLanes[2].Id;
            float goal = scooter ? 64.52122f : 59.9342f;
            var car = _cars.Spawn(VehicleRole.Car, new[] { middle, outer }, goal, scooter ? (byte)6 : (byte)0, goal);
            var through = scooter
                ? _cars.Spawn(VehicleRole.Car, new[] { outer, middle, inner }, 60.47388f, VehicleScaleCatalog.ResidentScooterVariantStart)
                : _cars.Spawn(VehicleRole.Emergency, new[] { outer, middle, inner }, 54.5032768f, (byte)EmergencyServiceV2.Police);
            Assert.True(car.IsValid && through.IsValid);
            EntityId follower = default;
            if (withFollower)
            {
                // The ambulance stays in the middle. The sedan leaves its shadow there.
                // Start it just outside the spawn gap, which rounds down at 54.3342 m.
                follower = scooter
                    ? _cars.Spawn(VehicleRole.Emergency, new[] { middle }, 58.1462173f, (byte)EmergencyServiceV2.Medical)
                    : _cars.Spawn(VehicleRole.Car, new[] { middle, inner }, 54.33419f);
                Assert.True(follower.IsValid);
            }
            float clearance = (Agent(car).Length + Agent(through).Length) * .5f + 1f;
            Assert.Equal(scooter ? .37766f : .21908f, clearance - (goal - Agent(through).Distance), 4);
            long start = GC.GetAllocatedBytesForCurrentThread();
            _cars.Step(.1f);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.Equal(0, bytes);
            for (int i = 0; i < 300; i++)
            {
                _cars.Step(.1f);
                var passing = Agent(through);
                if (Agent(car).CurrentLane == outer || passing.CurrentLane != outer)
                    Assert.True(passing.Distance - goal >= clearance - .001f);
            }
            Assert.False(Agent(car).Active,
                $"Blocked at {Agent(car).Distance:R} m, passing vehicle at {Agent(through).Distance:R} m.");
            Assert.Equal(outer, Agent(car).CurrentLane);
            Assert.Equal(goal, Agent(car).Distance, 3);
            Assert.Equal(inner, Agent(through).CurrentLane);
            Assert.False(Agent(through).Active);
            if (withFollower) Assert.False(Agent(follower).Active);
        }

        [Theory]
        [InlineData(55.6f, true)]
        [InlineData(75f, false)]
        public void ReciprocalMergeYieldsOnlyIfPriorityCarCanClearTheGap(float goal, bool mustPass)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(266, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.OneWay);
            Build();
            var left = _graph.EdgeLanes[0].Id;
            var right = _graph.EdgeLanes[1].Id;
            // At 55.6 m, subtracting 50 m leaves just under the required 5.6 m.
            var car = _cars.Spawn(VehicleRole.Car, new[] { left, right }, 53f, 0, goal);
            var other = _cars.Spawn(VehicleRole.Car, new[] { right, left }, 50f);
            Assert.True(car.IsValid && other.IsValid);
            _cars.Step(.1f);
            Assert.Equal(mustPass, Agent(other).Distance > 50f);
            for (int i = 0; i < 300; i++) _cars.Step(.1f);
            Assert.False(Agent(car).Active);
            Assert.False(Agent(other).Active);
        }

        [Theory]
        [InlineData(false, true, 371.75f, false)]
        [InlineData(true, true, 371.75f, false)]
        [InlineData(false, false, 372.25f, false)]
        [InlineData(true, false, 371.75f, true)]
        public void PullingOutCannotTrapAReciprocalMergeAtTheLine(bool parkedFirst, bool ambulance, float start, bool fits)
        {
            BuildSwapApproach();
            var left = _graph.EdgeLanes[0];
            var right = _graph.EdgeLanes[1];
            var route = new[] { right.Id, left.Id };
            EntityId ParkedCar() => _cars.SpawnParked(VehicleRole.Car, 2, left.StartPos, new Vec3(1, 0, 0));
            var car = parkedFirst ? ParkedCar() : default;
            // L140/L141: the ambulance was already at its line when the sedan pulled out.
            float stop = ambulance ? 376.954681f : 377.604675f;
            var waiting = _cars.Spawn(ambulance ? VehicleRole.Emergency : VehicleRole.Car,
                new[] { left.Id, right.Id }, stop, ambulance ? (byte)EmergencyServiceV2.Medical : (byte)2, 110.005974f);
            if (!parkedFirst) car = ParkedCar();
            Assert.True(waiting.IsValid && car.IsValid);
            Assert.Equal(stop, left.Length - Agent(waiting).Length * .5f - VehicleSimulationV2.StopMargin, 3);
            Assert.Equal(377.604675f, right.Length - Agent(car).Length * .5f - VehicleSimulationV2.StopMargin, 3);
            bool entered = _cars.UnparkAndRoute(car, route, start);
            if (!entered)
            {
                Assert.True(Agent(car).Parked);
                Assert.False(_cars.Spawn(VehicleRole.Car, route, start, 2).IsValid);
            }
            _cars.Step(.3f);
            if (!entered) Assert.True(_cars.UnparkAndRoute(car, route, start));
            for (int i = 0; i < 40; i++) _cars.Step(.3f);
            Assert.False(Agent(waiting).Active || Agent(car).Active,
                $"Reciprocal merge blocked at {Agent(waiting).Distance:R} and {Agent(car).Distance:R} m.");
            Assert.Equal(fits, entered);
            Assert.Equal(right.Id, Agent(waiting).CurrentLane);
            Assert.Equal(left.Id, Agent(car).CurrentLane);
        }

        private void BuildSwapApproach()
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(392.8046875f, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.OneWay);
            Build();
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void ReciprocalMergeDoesNotYieldBothWaysNearTheLine(bool ambulanceFirst, bool sedanAhead)
        {
            BuildSwapApproach();
            var left = _graph.EdgeLanes[0].Id;
            var right = _graph.EdgeLanes[1].Id;
            // L140/L141, step 24000. The ambulance has already passed its destination.
            const float front = 370.9546f, back = 370.703674f;
            EntityId Ambulance() => _cars.Spawn(VehicleRole.Emergency, new[] { left, right },
                sedanAhead ? back : front, (byte)EmergencyServiceV2.Medical, 110.005974f);
            var ambulance = ambulanceFirst ? Ambulance() : default;
            var sedan = _cars.Spawn(VehicleRole.Car, new[] { right, left }, sedanAhead ? front : back, 2);
            if (!ambulanceFirst) ambulance = Ambulance();
            Assert.True(ambulance.IsValid && sedan.IsValid);
            Assert.Equal(5.9f, Agent(ambulance).Length);
            Assert.Equal(4.6f, Agent(sedan).Length);
            for (int i = 0; i < 40; i++) _cars.Step(.3f);
            Assert.True(Agent(ambulance).CurrentLane == right && Agent(sedan).CurrentLane == left,
                $"Ambulance at {Agent(ambulance).Distance:R}, sedan at {Agent(sedan).Distance:R}");
            Assert.False(Agent(ambulance).Active || Agent(sedan).Active);
        }

        [Fact]
        public void ReciprocalMergeSweepCompletesWhenEitherVehicleCanPass()
        {
            BuildSwapApproach();
            var lane = _graph.EdgeLanes[0];
            var next = _graph.EdgeLanes[1].Id;
            var across = new[] { lane.Id, next };
            var back = new[] { next, lane.Id };
            var vehicles = new (VehicleRole role, byte variant)[] {
                (VehicleRole.Car, 15), (VehicleRole.Car, 8), (VehicleRole.Car, 2), (VehicleRole.Car, 7),
                (VehicleRole.Emergency, (byte)EmergencyServiceV2.Medical), (VehicleRole.Garbage, 0),
                (VehicleRole.Bus, VehicleScaleCatalog.BusVariantElectric), (VehicleRole.Freight, 1)
            };
            foreach (var x in vehicles)
            foreach (var y in vehicles)
            foreach (float offset in new[] { -3f, -.251f, -.0005f, 0f, .0005f, .251f, 3f })
            foreach (float spare in new[] { .001f, .5f, 8f })
            foreach (bool reverse in new[] { false, true })
            {
                float lx = VehicleSimulationV2.VehicleLength(x.role, x.variant);
                float ly = VehicleSimulationV2.VehicleLength(y.role, y.variant);
                float gap = (lx + ly) * .5f + 1f;
                float line = lane.Length - VehicleSimulationV2.StopMargin;
                // Put one vehicle just within reach of a pass, with the other offset along the road.
                float start = line - lx * .5f - gap - spare;
                float other = start + offset;
                if (other > line - ly * .5f || line - ly * .5f - start < gap && line - lx * .5f - other < gap) continue;
                var second = reverse ? _cars.Spawn(y.role, back, other, y.variant) : default;
                var first = _cars.Spawn(x.role, across, start, x.variant);
                if (!reverse) second = _cars.Spawn(y.role, back, other, y.variant);
                Assert.True(first.IsValid && second.IsValid);
                Assert.Equal(reverse, first.CompareTo(second) > 0);
                for (int i = 0; i < 100; i++)
                {
                    _cars.Step(.3f);
                    var a = Agent(first);
                    var b = Agent(second);
                    if (!a.Active && !b.Active) break;
                    if (a.Active && b.Active && a.CurrentLane == b.CurrentLane)
                        Assert.True(Math.Abs(a.Distance - b.Distance) >= gap - .001f);
                }
                Assert.True(!Agent(first).Active && !Agent(second).Active &&
                    Agent(first).CurrentLane == next && Agent(second).CurrentLane == lane.Id,
                    $"Lengths {lx}/{ly}, start {start:R}/{other:R}, reverse {reverse}");
                Assert.True(_cars.Despawn(reverse ? first : second));
                Assert.True(_cars.Despawn(reverse ? second : first));
            }
        }

        [Fact]
        public void ReciprocalLaneChangesResolveWithoutRemovingEitherVehicle()
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(180, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.OneWay);
            Build();
            var left = _graph.EdgeLanes[0].Id;
            var right = _graph.EdgeLanes[1].Id;
            var first = _cars.Spawn(VehicleRole.Car, new[] { left, right }, 50);
            var second = _cars.Spawn(VehicleRole.Car, new[] { right, left }, 50);
            Assert.True(first.IsValid && second.IsValid);
            for (int i = 0; i < 220; i++) _cars.Step(.05f);
            Assert.Equal(right, Agent(first).CurrentLane);
            Assert.Equal(left, Agent(second).CurrentLane);
        }

        [Fact]
        public void ReroutingMovingVehicleOnSameLaneDoesNotCollideWithItself()
        {
            Junction(3, false, false);
            var lane = _graph.EdgeLanes[0].Id;
            var route = new[] { lane };
            var id = _cars.Spawn(VehicleRole.Car, route, 20);
            Assert.True(id.IsValid);
            Assert.True(_cars.UnparkAndRoute(id, route, 20));
            Assert.True(_cars.UnparkAndRoute(id, route, 50));
            Assert.True(_cars.Spawn(VehicleRole.Car, route, 20).IsValid);
            Assert.False(_cars.Spawn(VehicleRole.Car, route, 50).IsValid);
            Assert.Equal(50, Agent(id).Distance);
        }

        [Theory]
        [InlineData(.05f)]
        [InlineData(.1f)]
        [InlineData(.3f)]
        public void StopsAtDestinationDespiteDistantStoppedLeader(float dt)
        {
            Junction(4, false, true);
            var turn = AssertFirst(c => _signals.GetConnectorAspect(c.Id) == SignalAspect.Red);
            var front = SpawnTurn(turn, VehicleSimulationV2.StopMargin + 2.3f);
            const float goal = 50f;
            var rear = _cars.Spawn(VehicleRole.Car, new[] { turn.Incoming }, goal - .01f, 15, goal);
            Assert.True(rear.IsValid);
            Assert.True(Agent(front).Distance > goal + 20f);
            for (int i = 0; i < 200; i++) _cars.Step(dt);
            Assert.True(Agent(front).Active);
            Assert.False(Agent(rear).Active);
            Assert.Equal(goal, Agent(rear).Distance);
        }

        [Theory]
        [InlineData(78.30856f, .1f)]
        [InlineData(78.30855f, .1f)]
        [InlineData(78.30856f, .3f)]
        [InlineData(78.3077f, .05f)]
        public void TruckFinishesLastFractionOfAMillimetreBehindStoppedScooter(float start, float dt)
        {
            BuildSwapApproach();
            var route = new[] { _graph.EdgeLanes[0].Id };
            var truck = _cars.Spawn(VehicleRole.Garbage, route, start, destination: 78.30859f);
            var scooter = _cars.Spawn(VehicleRole.Car, route, 95.29714f, VehicleScaleCatalog.ResidentScooterVariantStart);
            Assert.True(truck.IsValid && scooter.IsValid);
            Assert.Equal(8.5f, Agent(truck).Length);
            Assert.Equal(2f, Agent(scooter).Length);
            _cars.Step(dt);
            Assert.False(Agent(truck).Active);
            Assert.Equal(78.30859f, Agent(truck).Distance);
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(true, false)]
        [InlineData(false, false)]
        public void FinalMillimetreRespectsLeaderClearanceAtStopOrDestination(bool scheduled, bool clear)
        {
            BuildSwapApproach();
            var lane = _graph.EdgeLanes.First(l => l.Forward);
            var route = new[] { lane.Id };
            var stop = new BusStopV2(lane.EdgeId, 78.30859f, (sbyte)Math.Sign(lane.LateralOffset));
            float goal = lane.Geometry.DistanceAtReference(stop.Distance);
            var bus = _cars.Spawn(VehicleRole.Bus, route, goal - .0008f,
                destination: scheduled ? float.PositiveInfinity : goal);
            Assert.True(bus.IsValid);
            if (scheduled) Assert.True(_cars.SetBusStop(bus, stop, 2));
            float gap = (Agent(bus).Length + 2f) * .5f + 1;
            var car = _cars.Spawn(VehicleRole.Car, route, goal + gap + (clear ? 1 : -.0004f),
                VehicleScaleCatalog.ResidentScooterVariantStart);
            Assert.True(car.IsValid);
            _cars.Step(.1f);
            Assert.Equal(clear, Agent(bus).DwellTimer > 0);
            Assert.True(Agent(bus).Active);
            if (clear) Assert.Equal(goal, Agent(bus).Distance);
            else Assert.True(Agent(bus).Distance <= goal - .00039f);
        }

        [Fact]
        public void DestinationInsideStoppedLeadersGapMustWait()
        {
            Junction(4, false, true);
            var turn = AssertFirst(c => _signals.GetConnectorAspect(c.Id) == SignalAspect.Red);
            var front = SpawnTurn(turn, VehicleSimulationV2.StopMargin + 2.3f);
            float goal = Agent(front).Distance - 4f;
            var rear = _cars.Spawn(VehicleRole.Car, new[] { turn.Incoming }, goal - 3f, 15, goal);
            Assert.True(rear.IsValid);
            for (int i = 0; i < 200; i++) _cars.Step(.3f);
            Assert.True(Agent(rear).Active);
            Assert.True(Agent(front).Distance - Agent(rear).Distance >= 4.175f);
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
        [Theory]
        [InlineData(9.49f, true)]
        [InlineData(9.649f, true)]
        [InlineData(9.651f, false)]
        [InlineData(10.25f, false)]
        public void ConflictFreeTurnKeepsCrosswalkOpenUntilExitFits(float queue, bool canWalk)
        {
            var a = new Vec3(10, 0, 120);
            var b = new Vec3(160, 0, 120);
            var c = new Vec3(310, 0, 120);
            var d = new Vec3(160, 0, 240);
            var node = _net.AddNode(b);
            var road = _net.AddEdge(_net.AddNode(a), node, CubicBezier3D.Line(a, b), RoadKind.OneWay);
            _net.AddEdge(node, _net.AddNode(c), CubicBezier3D.Line(b, c), RoadKind.OneWay);
            _net.AddEdge(node, _net.AddNode(d), CubicBezier3D.Line(b, d), RoadKind.OneWay);
            Build();
            var turn = AssertFirst(x => x.Conflicts.Count == 0);
            Assert.True(_signals.HasPedestrianConflict(node, road));
            float stop = _graph.EdgeLanes[turn.Incoming.Index].Length - VehicleSimulationV2.StopMargin - 5.35f * .5f;
            var car = _cars.Spawn(VehicleRole.Car, new[] { turn.Incoming, turn.Id, turn.Outgoing }, stop, 7);
            var leader = _cars.Spawn(VehicleRole.Car, new[] { turn.Outgoing }, queue, 4);
            Assert.True(car.IsValid && leader.IsValid);
            _cars.Step(.1f);
            Assert.Equal(canWalk, _signals.CanStartCrossing(node, road));
            if (canWalk)
            {
                _signals.ChangePedestrians(node, road, 1);
                for (int i = 0; i < 30; i++) _cars.Step(.1f);
                Assert.Equal(turn.Incoming, Agent(car).CurrentLane);
                _signals.ChangePedestrians(node, road, -1);
                _cars.Step(.1f);
                Assert.False(_signals.CanStartCrossing(node, road));
            }
            for (int i = 0; i < 300; i++) _cars.Step(.1f);
            Assert.False(Agent(car).Active);
            Assert.True(_signals.CanStartCrossing(node, road));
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
        [Theory]
        [InlineData(VehicleRole.Car)]
        [InlineData(VehicleRole.Emergency)]
        public void PlatoonLeavesConflictingTurnOpenWhenOnlyOneVehicleFitsBeyondJunction(VehicleRole role)
        {
            Junction(4, false, false);
            bool Straight(ConnectorLane c) => Vec3.Dot(_graph.EdgeLanes[c.Incoming.Index].EndTangent,
                _graph.EdgeLanes[c.Outgoing.Index].StartTangent) > .99f;
            var turn = AssertFirst(Straight);
            var cross = AssertFirst(c => Straight(c) && c.Incoming != turn.Incoming &&
                turn.ConflictIndices.Contains(c.Id.Index));
            var exit = _graph.EdgeLanes[turn.Outgoing.Index];
            var bus = _cars.Spawn(VehicleRole.Bus, new[] { exit.Id });
            Assert.True(exit.Forward && bus.IsValid);
            // A bus at the curb leaves room for one car to clear the intersection.
            var stop = new BusStopV2(exit.EdgeId, exit.StartTrim + 16, (sbyte)Math.Sign(exit.LateralOffset));
            Assert.True(_cars.SetBusStop(bus, stop, 40));
            for (int i = 0; i < 100; i++) _cars.Step(.1f);
            Assert.True(Agent(bus).DwellTimer > 0);
            Assert.InRange(Agent(bus).Distance, 15.9f, 16.1f);

            var first = SpawnTurn(turn, 6);
            var second = _cars.Spawn(role, new[] { turn.Incoming, turn.Id, turn.Outgoing },
                _graph.EdgeLanes[turn.Incoming.Index].Length - 13, (byte)EmergencyServiceV2.Police);
            Assert.True(second.IsValid);
            if (role == VehicleRole.Emergency) _cars.SetPriority(second, true);
            for (int i = 0; i < 100; i++) _cars.Step(.1f);
            Assert.Equal(turn.Outgoing, Agent(first).CurrentLane);
            Assert.Equal(turn.Incoming, Agent(second).CurrentLane);

            var crossing = SpawnTurn(cross, 10);
            for (int i = 0; i < 100; i++) _cars.Step(.1f);
            Assert.True(Agent(bus).DwellTimer > 0);
            Assert.Equal(cross.Outgoing, Agent(crossing).CurrentLane);
            Assert.Equal(turn.Incoming, Agent(second).CurrentLane);
            for (int i = 0; i < 450; i++) _cars.Step(.1f);
            Assert.Equal(turn.Outgoing, Agent(second).CurrentLane);
            Assert.False(Agent(second).Active);
        }

        private EntityId Responding(LaneId[] route, float distance)
        {
            var id = _cars.Spawn(VehicleRole.Emergency, route, distance, (byte)EmergencyServiceV2.Medical);
            Assert.True(id.IsValid);
            _cars.SetPriority(id, true);
            return id;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PrioritySignalClearsQueueAfterYellowAllRedAndTheLastWalker(bool custom)
        {
            Junction(4, false, true);
            if (custom) _signals.SetJunctionSignalConfig(_center, SignalPhaseMode.SplitLeftTurn, 20, 12);
            var previous = AssertFirst(c => _signals.GetConnectorAspect(c.Id) == SignalAspect.Green);
            var turn = AssertFirst(c => _signals.GetConnectorAspect(c.Id) == SignalAspect.Red &&
                c.Incoming != previous.Incoming && _signals.CrossesWalk(c.Id.Index));
            var crossing = _graph.EdgeLanes[turn.Outgoing.Index].EdgeId;
            _signals.ChangePedestrians(_center, crossing, 1);
            Assert.True(_signals.PedestriansOccupy(turn.Id.Index));
            var queue = SpawnTurn(turn, 6);
            var unit = Responding(new[] { turn.Incoming, turn.Id, turn.Outgoing }, _graph.EdgeLanes[turn.Incoming.Index].Length - 16);
            _cars.Step(.1f);
            _signals.Step(.1f);
            Assert.Equal(SignalAspect.Yellow, _signals.GetConnectorAspect(previous.Id));
            _signals.Step(.375f);
            Assert.Equal(SignalAspect.Yellow, _signals.GetConnectorAspect(previous.Id));
            _signals.Step(.125f);
            _signals.Step(.875f);
            Assert.All(_graph.Connectors, c => Assert.Equal(SignalAspect.Red, _signals.GetConnectorAspect(c.Id)));
            _signals.Step(1);
            _cars.Step(.3f);
            Assert.Equal(SignalAspect.Red, _signals.GetConnectorAspect(turn.Id));
            Assert.Equal(turn.Incoming, Agent(queue).CurrentLane);
            _signals.ChangePedestrians(_center, crossing, -1);
            _signals.ChangeCrossingUsers(previous.Id.Index, 1);
            _signals.Step(.3f);
            Assert.Equal(SignalAspect.Red, _signals.GetConnectorAspect(turn.Id));
            _signals.ChangeCrossingUsers(previous.Id.Index, -1);
            _signals.Step(.3f);
            Assert.Equal(SignalAspect.Green, _signals.GetConnectorAspect(turn.Id));
            for (int i = 0; i < 100 && Agent(unit).CurrentLane != turn.Outgoing; i++)
            {
                Assert.Equal(SignalAspect.Green, _signals.GetConnectorAspect(turn.Id));
                _cars.Step(.1f);
                _signals.Step(.1f);
            }
            Assert.Equal(turn.Outgoing, Agent(unit).CurrentLane);
            Assert.Equal(turn.Outgoing, Agent(queue).CurrentLane);
            var waiting = SpawnTurn(previous, 12);
            for (int i = 0; i < 400 && Agent(waiting).CurrentLane == previous.Incoming; i++)
            {
                _cars.Step(.1f);
                _signals.Step(.1f);
            }
            Assert.NotEqual(previous.Incoming, Agent(waiting).CurrentLane);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ContinuousTargetTrafficOpensAGapOnlyForAnActiveCall(bool active)
        {
            BuildSwapApproach();
            var from = _graph.EdgeLanes[0];
            var to = _graph.EdgeLanes[1].Id;
            float s = from.Length - 5.85f;
            var unit = Responding(new[] { from.Id, to }, s);
            if (!active) _cars.SetPriority(unit, false);
            var stream = new EntityId[24];
            for (int i = 0; i < stream.Length; i++)
            {
                stream[i] = _cars.Spawn(VehicleRole.Car, new[] { to }, s - i * 6.5f, 2);
                Assert.True(stream[i].IsValid);
            }
            for (int i = 0; i < 30; i++)
            {
                _cars.Step(.1f);
                if (Agent(unit).CurrentLane == to && Agent(unit).Active)
                    foreach (var id in stream)
                        if (Agent(id).Active) Assert.True(Math.Abs(Agent(id).Distance - Agent(unit).Distance) >= 6.249f);
            }
            Assert.Equal(active ? to : from.Id, Agent(unit).CurrentLane);
            for (int i = 0; i < 1200; i++) _cars.Step(.1f);
            Assert.All(stream, id => Assert.False(Agent(id).Active));
            Assert.False(Agent(unit).Active);
        }

        [Fact]
        public void ReciprocalMergersStillUseTheSameOrderAfterBothHaveWaited()
        {
            BuildSwapApproach();
            var left = _graph.EdgeLanes[0];
            var right = _graph.EdgeLanes[1];
            foreach (var lane in new[] { left, right })
            {
                var bus = _cars.Spawn(VehicleRole.Bus, new[] { lane.Id }, 149.3f, 1);
                Assert.True(_cars.SetBusStop(bus, new BusStopV2(lane.EdgeId,
                    lane.StartTrim + 149.4f, (sbyte)Math.Sign(lane.LateralOffset)), 13));
            }
            var a = _cars.Spawn(VehicleRole.Car, new[] { left.Id, right.Id }, 140, 2);
            var b = _cars.Spawn(VehicleRole.Car, new[] { right.Id, left.Id }, 140, 2);
            for (int i = 0; i < 120; i++) _cars.Step(.1f);
            Assert.Equal(left.Id, Agent(a).CurrentLane);
            Assert.Equal(right.Id, Agent(b).CurrentLane);
            for (int i = 0; i < 350; i++) _cars.Step(.1f);
            Assert.Equal(right.Id, Agent(a).CurrentLane);
            Assert.Equal(left.Id, Agent(b).CurrentLane);
            Assert.False(Agent(a).Active || Agent(b).Active);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void OnlyAnActiveCallCanTakeAnAlreadyPromisedGap(bool active)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(392, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b),
                RoadKind.OneWay, laneFlags: RoadProfile.EncodeLaneFlags(0, 3, false));
            Build();
            var left = _graph.EdgeLanes[0];
            var middle = _graph.EdgeLanes[1].Id;
            var right = _graph.EdgeLanes[2].Id;
            float at = left.Length - 8.8f;
            var bus = _cars.Spawn(VehicleRole.Bus, new[] { left.Id, middle }, at, 1);
            for (int i = 0; i < 64; i++)
                Assert.True(_cars.Spawn(VehicleRole.Car, new[] { middle }, at - i * 5.61f, 2).IsValid);
            for (int i = 0; i < 102; i++) _cars.Step(.1f);
            Assert.Equal(left.Id, Agent(bus).CurrentLane);
            var unit = Responding(new[] { right, middle }, at + 2.95f);
            if (!active) _cars.SetPriority(unit, false);
            for (int i = 0; i < 40 && Agent(bus).CurrentLane != middle && Agent(unit).CurrentLane != middle; i++)
                _cars.Step(.1f);
            Assert.Equal(middle, Agent(active ? unit : bus).CurrentLane);
            for (int i = 0; i < 400; i++) _cars.Step(.1f);
            Assert.False(Agent(unit).Active || Agent(bus).Active);
        }

        [Theory]
        [InlineData("merge", true)]
        [InlineData("bus", true)]
        [InlineData("shoulder", true)]
        [InlineData("destination", true)]
        [InlineData("red", false)]
        [InlineData("queue", false)]
        public void MergeTurnProtectsOnlyThroughTraffic(string reason, bool expectGap)
        {
            SplitApproach();
            var turn = AssertFirst(c => _signals.GetConnectorAspect(c.Id) == SignalAspect.Red &&
                !_graph.EdgeLanes[c.Incoming.Index].RightAdjacentLane.IsValid);
            var lane = _graph.EdgeLanes[turn.Incoming.Index];
            var from = lane.LeftAdjacentLane;
            var to = lane.Id;
            EntityId StoppedBus(EdgeLane road, float at)
            {
                var bus = _cars.Spawn(VehicleRole.Bus, new[] { road.Id }, at, 1);
                Assert.True(_cars.SetBusStop(bus, new BusStopV2(road.EdgeId,
                    road.StartTrim + at + .0005f, (sbyte)Math.Sign(road.LateralOffset)), 30));
                return bus;
            }

            // Hold an ordinary merger at 60 m just short of its ten-second wait.
            StoppedBus(lane, 65);
            var waiting = _cars.Spawn(VehicleRole.Car, new[] { from, to }, 60, 2, 60);
            for (int i = 0; i < 98; i++) _cars.Step(.1f);
            Assert.Equal(from, Agent(waiting).CurrentLane);

            // A reserved merge near the red light gives the next car its turn.
            float at = lane.Length - (reason == "queue" ? 12.11f : 17);
            var first = Responding(new[] { from, to, turn.Id, turn.Outgoing }, lane.Length - 5.85f);
            if (reason == "shoulder") Responding(new[] { to }, at - 12);
            if (reason == "merge") StoppedBus(_graph.EdgeLanes[from.Index], at);
            var follower = reason switch
            {
                "bus" => StoppedBus(lane, at),
                "merge" => _cars.Spawn(VehicleRole.Car, new[] { to, from }, at, 2, at),
                "destination" => _cars.Spawn(VehicleRole.Car, new[] { to }, at, 2, at + .0005f),
                "red" => _cars.Spawn(VehicleRole.Car, new[] { to, turn.Id, turn.Outgoing }, lane.Length - 12.11f, 2),
                _ => _cars.Spawn(VehicleRole.Car, new[] { to }, at, 2)
            };
            _cars.Step(.1f);
            Assert.Equal(to, Agent(first).CurrentLane);
            _cars.SetPriority(first, false);
            for (int i = 0; i < 16; i++) _cars.Step(.1f);
            var car = Agent(follower);
            Assert.Equal(to, car.CurrentLane);
            Assert.Equal(reason != "destination", car.Active);
            if (!expectGap || reason == "merge") Assert.True(car.Speed < .4f);
            if (reason == "shoulder") Assert.True(car.PullingOver);
            if (reason == "bus") Assert.True(car.DwellTimer > 0);
            Assert.Equal(SignalAspect.Red, _signals.GetConnectorAspect(turn.Id));
            // At 55 m a sedan clears the stopped bus but would fill the requested gap.
            Assert.Equal(expectGap, !_cars.Spawn(VehicleRole.Car, new[] { to }, 55, 2).IsValid);
        }

        [Fact]
        public void WaitingElectricBusesAlternateWithContinuousTargetTraffic()
        {
            BuildSwapApproach();
            var from = _graph.EdgeLanes[0];
            var to = _graph.EdgeLanes[1].Id;
            var route = new[] { from.Id, to };
            float at = from.Length - 8.8f;
            var first = _cars.Spawn(VehicleRole.Bus, route, at, 1);
            var second = _cars.Spawn(VehicleRole.Bus, route, at - 12.81f, 1);
            Assert.Equal(11.8f, Agent(first).Length);
            Assert.True(second.IsValid);
            var stream = new EntityId[64];
            for (int i = 0; i < stream.Length; i++)
            {
                stream[i] = _cars.Spawn(VehicleRole.Car, new[] { to }, at - i * 5.61f, 2);
                Assert.True(stream[i].IsValid);
            }
            _cars.Step(.1f);
            int one = -1, two = -1;
            long before = GC.GetAllocatedBytesForCurrentThread();
            // Moving up to the first bus's stop resets the second driver's wait.
            for (int j = 0; j < 300; j++)
            {
                _cars.Step(.1f);
                _cars.TryGetVehicle(first, out var a);
                _cars.TryGetVehicle(second, out var b);
                int passed = 0;
                foreach (var id in stream)
                {
                    _cars.TryGetVehicle(id, out var car);
                    if (!car.Active || car.Distance > at) passed++;
                    if (car.Active && a.Active && a.CurrentLane == to && Math.Abs(car.Distance - a.Distance) < 9.199f)
                        throw new InvalidOperationException("Bus entered an unsafe gap");
                }
                if (one < 0 && j < 180 && a.CurrentLane == to) one = passed;
                if (two < 0 && b.CurrentLane == to) two = passed;
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.InRange(one, 1, stream.Length - 2);
            Assert.InRange(two, one + 1, stream.Length - 1);
            Assert.Equal(0, bytes);
            for (int j = 0; j < 600; j++) _cars.Step(.1f);
            Assert.All(stream, id => Assert.False(Agent(id).Active));
            Assert.False(Agent(first).Active || Agent(second).Active);
        }

        // L198, L141 and L148. A service vehicle or a different turn can sit
        // between the responder and the driver who needs a gap.
        [Theory]
        [InlineData(0, 3.775f, 15, 22.425f)]
        [InlineData(1, 5.2f, 2, 41.4f)]
        [InlineData(1, 37.575f, 5, 15.075f)]
        public void OnlyTheBlockedHeadInheritsAGapAcrossAContinuousStream(int side, float back, byte variant, float distance)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(392.8046875f, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.OneWay,
                editFlags: RoadEditFlags.BikeLane);
            Build();
            var lane = _graph.EdgeLanes[side];
            var to = _graph.EdgeLanes[1 - side].Id;
            float at = lane.Length - back;
            var head = _cars.Spawn(VehicleRole.Car, new[] { lane.Id, to }, at, variant);
            var middle = _cars.Spawn(VehicleRole.Car, new[] { lane.Id }, at - 7, 2);
            var unit = Responding(new[] { lane.Id }, at - distance);
            Assert.True(head.IsValid && middle.IsValid);
            if (back > 30)
            {
                var bus = _cars.Spawn(VehicleRole.Bus, new[] { lane.Id }, at + 11);
                Assert.True(bus.IsValid);
                Assert.True(_cars.SetBusStop(bus, new BusStopV2(lane.EdgeId,
                    lane.StartTrim + at + 11.1f, (sbyte)Math.Sign(lane.LateralOffset)), 10));
            }
            for (int i = 0; i < 25; i++)
                Assert.True(_cars.Spawn(VehicleRole.Car, new[] { to }, at - i * 6.5f, 2).IsValid);
            _cars.Step(.1f);
            Assert.False(Agent(head).HasPriority || Agent(middle).HasPriority);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 30; i++) _cars.Step(.1f);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, bytes);
            Assert.Equal(to, Agent(head).CurrentLane);
            for (int i = 0; i < 600; i++) _cars.Step(.1f);
            Assert.False(Agent(unit).Active || Agent(head).Active || Agent(middle).Active);
        }

        private (ConnectorLane left, ConnectorLane straight) SplitApproach()
        {
            var center = new Vec3(300, 0, 300);
            _center = _net.AddNode(center, true);
            foreach (var p in new[] { new Vec3(100,0,300), new Vec3(500,0,300), new Vec3(300,0,100), new Vec3(300,0,500) })
                _net.AddEdge(_net.AddNode(p), _center, CubicBezier3D.Line(p, center), RoadKind.Street, laneFlags: 4);
            Build();
            _signals.SetJunctionSignalConfig(_center, SignalPhaseMode.SplitLeftTurn, 20, 20);
            var left = AssertFirst(c => c.Turn == LaneTurnMask.Left &&
                _signals.GetConnectorAspect(c.Id) == SignalAspect.Red &&
                _graph.Connectors.Any(x => x.Incoming == _graph.EdgeLanes[c.Incoming.Index].RightAdjacentLane &&
                    _signals.GetConnectorAspect(x.Id) == SignalAspect.Green));
            var old = _graph.EdgeLanes[left.Incoming.Index];
            var straight = AssertFirst(x => x.Incoming == old.RightAdjacentLane &&
                _signals.GetConnectorAspect(x.Id) == SignalAspect.Green);
            return (left, straight);
        }

        [Fact]
        public void BlockedMergeFirstClearsTheRedLightInTheTargetLane()
        {
            var (left, straight) = SplitApproach();
            float end = _graph.EdgeLanes[left.Incoming.Index].Length;
            var blocker = SpawnTurn(left, 5.2f);
            var merging = _cars.Spawn(VehicleRole.Car,
                new[] { straight.Incoming, left.Incoming, left.Id, left.Outgoing }, end - 3.8f, 15);
            var unit = Responding(new[] { straight.Incoming, straight.Id, straight.Outgoing }, end - 26.2f);
            Assert.True(merging.IsValid);
            _cars.Step(.1f);
            for (int i = 0; i < 40; i++)
            {
                _signals.Step(.1f);
                _cars.Step(.1f);
            }
            Assert.NotEqual(left.Incoming, Agent(blocker).CurrentLane);
            Assert.NotEqual(straight.Incoming, Agent(merging).CurrentLane);
            Assert.False(Agent(merging).HasPriority);
            for (int i = 0; i < 500; i++) { _signals.Step(.1f); _cars.Step(.1f); }
            Assert.False(Agent(unit).Active || Agent(merging).Active || Agent(blocker).Active);
        }

        [Theory]
        [InlineData(0f, true)]
        [InlineData(14f, false)]
        public void OnlyAContinuousQueueCarriesTheCallToTheFront(float breakInQueue, bool clears)
        {
            Junction(4, false, true);
            _signals.SetJunctionSignalConfig(_center, SignalPhaseMode.SplitLeftTurn, 20, 20);
            var through = AssertFirst(c => _signals.GetConnectorAspect(c.Id) == SignalAspect.Green &&
                _graph.Connectors.Any(x => x.Incoming == c.Incoming && x.Turn == LaneTurnMask.Left &&
                    _signals.GetConnectorAspect(x.Id) == SignalAspect.Red));
            var left = AssertFirst(x => x.Incoming == through.Incoming && x.Turn == LaneTurnMask.Left);
            var head = SpawnTurn(left, 5.2f);
            var route = new[] { through.Incoming, through.Id, through.Outgoing };
            float at = Agent(head).Distance;
            for (int i = 0; i < 8; i++)
                Assert.True(_cars.Spawn(VehicleRole.Car, route, at -= 5.61f, 2).IsValid);
            // A hearse cannot pull onto the shoulder, even on a two-lane street.
            Assert.True(_cars.Spawn(VehicleRole.Hearse, route, at -= 6.01f + breakInQueue).IsValid);
            Responding(route, at - 6.66f);
            _cars.Step(.1f);
            _signals.Step(.1f);
            Assert.Equal(clears ? SignalAspect.Yellow : SignalAspect.Green, _signals.GetConnectorAspect(through.Id));
            if (!clears) return;
            for (int i = 0; i < 40; i++) { _cars.Step(.1f); _signals.Step(.1f); }
            Assert.NotEqual(left.Incoming, Agent(head).CurrentLane);
        }

        [Fact]
        public void RearResponderCannotHoldItsOwnGreenAgainstTheFirstResponderInTheQueue()
        {
            Junction(4, false, true);
            _signals.SetJunctionSignalConfig(_center, SignalPhaseMode.SplitLeftTurn, 20, 20);
            var through = AssertFirst(c => _signals.GetConnectorAspect(c.Id) == SignalAspect.Green &&
                _graph.Connectors.Any(x => x.Incoming == c.Incoming && x.Turn == LaneTurnMask.Left &&
                    _signals.GetConnectorAspect(x.Id) == SignalAspect.Red));
            var left = AssertFirst(x => x.Incoming == through.Incoming && x.Turn == LaneTurnMask.Left);
            float end = _graph.EdgeLanes[left.Incoming.Index].Length;
            var rear = Responding(new[] { through.Incoming, through.Id, through.Outgoing }, end - 16);
            var first = Responding(new[] { left.Incoming, left.Id, left.Outgoing }, end - 6);
            for (int i = 0; i < 40; i++) { _cars.Step(.1f); _signals.Step(.1f); }
            Assert.NotEqual(left.Incoming, Agent(first).CurrentLane);
            for (int i = 0; i < 500; i++) { _cars.Step(.1f); _signals.Step(.1f); }
            Assert.False(Agent(rear).Active || Agent(first).Active);
        }

        [Fact]
        public void StraddlingCarPassesSignalRequestToTheLeaderInItsOldLane()
        {
            var (left, straight) = SplitApproach();
            var old = _graph.EdgeLanes[left.Incoming.Index];
            var scooter = _cars.Spawn(VehicleRole.Car, new[] { left.Incoming, left.Id, left.Outgoing },
                old.Length - 3.9f, 8);
            var straddling = _cars.Spawn(VehicleRole.Car, new[] { old.Id, straight.Incoming, straight.Id, straight.Outgoing },
                old.Length - 8.21f, 2);
            var unit = Responding(new[] { straight.Incoming, straight.Id, straight.Outgoing }, old.Length - 17);
            Assert.True(scooter.IsValid && straddling.IsValid);
            _cars.Step(.1f);
            Assert.Equal(straight.Incoming, Agent(straddling).CurrentLane);
            Assert.NotEqual(0, Agent(straddling).LateralPullOffset);
            for (int i = 0; i < 36; i++)
            {
                _signals.Step(.1f);
                _cars.Step(.1f);
            }
            Assert.NotEqual(left.Incoming, Agent(scooter).CurrentLane);
            Assert.False(Agent(scooter).HasPriority || Agent(straddling).HasPriority);
            for (int i = 0; i < 500; i++) { _signals.Step(.1f); _cars.Step(.1f); }
            Assert.False(Agent(unit).Active || Agent(straddling).Active);
        }

        [Fact]
        public void TwoRespondersUseOneReciprocalMergeOrder()
        {
            BuildSwapApproach();
            var a = _graph.EdgeLanes[0].Id;
            var b = _graph.EdgeLanes[1].Id;
            var first = Responding(new[] { a, b }, 368.7f);
            var second = Responding(new[] { b, a }, 368.95f);
            _cars.Step(.1f);
            Assert.True(Agent(first).Distance > 368.7f);
            Assert.Equal(368.95f, Agent(second).Distance);
            for (int i = 0; i < 120; i++) _cars.Step(.1f);
            Assert.False(Agent(first).Active || Agent(second).Active);
            Assert.Equal(b, Agent(first).CurrentLane);
            Assert.Equal(a, Agent(second).CurrentLane);
        }

        [Theory]
        [InlineData(2)]
        [InlineData(4)]
        [InlineData(6)]
        public void StoppedQueueUsesEmptyShoulderAndReturnsInOrder(int lanes)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(210, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street,
                laneFlags: RoadProfile.EncodeLaneFlags(0, lanes, false));
            Build();
            var lane = _graph.EdgeLanes.Single(l => l.Forward && !l.RightAdjacentLane.IsValid);
            var route = new[] { lane.Id };
            var unit = Responding(route, 35);
            var row = new EntityId[4];
            for (int i = 0; i < row.Length; i++)
                row[i] = _cars.Spawn(VehicleRole.Car, route, 46 + i * 6, 2);
            _cars.Step(.1f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 5; i++) _cars.Step(.1f);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, bytes);
            Assert.InRange(Agent(row[0]).LateralPullOffset, .1f, 2.4f);
            for (int step = 0; step < 90; step++)
            {
                _cars.Step(.1f);
                var responder = Agent(unit);
                for (int i = 0; i < row.Length; i++)
                {
                    var car = Agent(row[i]);
                    if (Math.Abs(car.Distance - responder.Distance) < 5.25f)
                        Assert.True(car.LateralPullOffset >= (2.05f + 1.82f) * .5f);
                    if (i > 0 && Agent(row[i]).Active)
                        Assert.True(car.Distance - Agent(row[i - 1]).Distance >= 5.599f);
                }
            }
            Assert.True(Agent(unit).Distance > Agent(row[3]).Distance);
            Assert.All(row, id => Assert.Equal(0, Agent(id).LateralPullOffset));
            for (int i = 0; i < 300; i++) _cars.Step(.1f);
            Assert.All(row, id => Assert.False(Agent(id).Active));
        }

        [Theory]
        [InlineData(2, .1f)]
        [InlineData(4, .3f)]
        [InlineData(6, .1f)]
        public void ShoulderSteeringFollowsBothStrokesAndKeepsTheBodyInsideTheRoad(int lanes, float dt)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(210, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street,
                laneFlags: RoadProfile.EncodeLaneFlags(0, lanes, false));
            Build();
            var lane = _graph.EdgeLanes.Single(l => l.Forward && !l.RightAdjacentLane.IsValid);
            var route = new[] { lane.Id };
            var unit = Responding(route, 35);
            var back = _cars.Spawn(VehicleRole.Car, route, 46, 7);
            var front = _cars.Spawn(VehicleRole.Car, route, 52.351f, 7);
            float before = 0, priorSide = 0, priorS = 52.351f, parkedAt = 0;
            bool outwards = false, inwards = false;
            for (int i = 0; i < 12 / dt; i++)
            {
                _cars.Step(dt);
                var car = Agent(front);
                Assert.True(_cars.SampleVehiclePose(front, out var pose, out var dir, out _));
                float side = car.LateralPullOffset;
                float yaw = MathF.Atan2(-dir.Z, dir.X);
                Assert.InRange(Math.Abs(yaw - before), 0, dt * .95f);
                Assert.InRange(Math.Abs(side - priorSide), 0, dt * 2f);
                Assert.InRange(Math.Abs(pose.X - a.X - car.Distance), 0, .002f);
                Assert.InRange(car.Distance - priorS, -.001f, 2 * dt);
                float lateral = .95f * Math.Abs(dir.X) + 2.675f * Math.Abs(dir.Z);
                float longitudinal = 2.675f * Math.Abs(dir.X) + .95f * Math.Abs(dir.Z);
                Assert.True(side + lateral <= lane.Width * .5f + RoadProfile.DefaultParkingShoulder);
                Assert.True(car.Distance - Agent(back).Distance >= longitudinal + 2.84f);
                if (Math.Abs(Agent(unit).Distance - car.Distance) < longitudinal + 2.95f)
                    Assert.True(side >= lateral + 1.025f);
                if (side == 2.5f)
                {
                    Assert.InRange(Math.Abs(yaw), 0, .001f);
                    parkedAt = car.Distance;
                }
                outwards |= yaw > .12f && side > priorSide && car.Distance > priorS;
                inwards |= yaw < -.12f && side < priorSide && car.Distance > priorS;
                before = yaw;
                priorSide = side;
                priorS = car.Distance;
                if (parkedAt > 0 && side == 0) break;
            }
            Assert.True(outwards && inwards);
            Assert.True(parkedAt > 53 && priorS > parkedAt + .5f);
            Assert.Equal(0, priorSide);
            Assert.Equal(0, before);
            Assert.Equal(lane.Id, Agent(front).CurrentLane);
        }

        [Theory]
        [InlineData(EmergencyServiceV2.Police)]
        [InlineData(EmergencyServiceV2.Fire)]
        public void FreeCurbDepartureRollsForwardAlongTheSteeredHeading(EmergencyServiceV2 service)
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(210, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Build();
            var lane = _graph.EdgeLanes.Single(l => l.Forward);
            _graph.SampleLane(lane.Id, 20, out var point, out var heading);
            var pos = point + new Vec3(heading.Z, 0, -heading.X) * EmergencyDispatchV2.CurbOffset;
            var car = _cars.SpawnParked(VehicleRole.Emergency, (byte)service, pos, heading);
            Assert.True(_cars.LeaveScene(car, new[] { lane.Id }, 20, 150, pos, heading));
            float speed = 0;
            for (int i = 0; i < 40 && Agent(car).PullingOver; i++)
            {
                _cars.Step(.1f);
                Assert.True(_cars.SampleVehiclePose(car, out var current, out var forward, out _));
                Assert.True(Vec3.Dot((current - pos).Normalized, forward) > MathF.Cos(.1f));
                Assert.InRange(Agent(car).Speed - speed, -.1f, .7f);
                pos = current;
                speed = Agent(car).Speed;
            }
            Assert.False(Agent(car).PullingOver);
            Assert.InRange(Agent(car).Distance - 20, 9, 12);
            Assert.True(speed > 5);
        }

        [Fact]
        public void FireEngineWaitsForAnApproachingResponderThenMergesFromTheCurb()
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(210, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Build();
            var lane = _graph.EdgeLanes.Single(l => l.Forward);
            var route = new[] { lane.Id };
            var responder = Responding(route, 20);
            _cars.Step(2);
            float start = Agent(responder).Distance + 12;
            _graph.SampleLane(lane.Id, start, out var point, out var heading);
            var curb = point + new Vec3(heading.Z, 0, -heading.X) * EmergencyDispatchV2.CurbOffset;
            var engine = _cars.SpawnParked(VehicleRole.Emergency, (byte)EmergencyServiceV2.Fire, curb, heading);
            Assert.False(_cars.LeaveScene(engine, route, start, 150, curb, heading));
            Assert.True(Agent(engine).Parked);
            for (int i = 0; i < 50 && Agent(engine).Parked; i++)
            {
                _cars.Step(.1f);
                _cars.LeaveScene(engine, route, start, 150, curb, heading);
            }
            Assert.False(Agent(engine).Parked);
            Assert.True(Agent(responder).Distance > start);
            float lastSpeed = 0;
            for (int i = 0; i < 30; i++)
            {
                _cars.Step(.1f);
                Assert.True(_cars.SampleVehiclePose(engine, out var current, out var forward, out _));
                float speed = Agent(engine).Speed;
                Assert.True((current - curb).Length <= .1f * Math.Max(speed, lastSpeed) + .1f);
                Assert.True(Vec3.Dot(heading, forward) >= MathF.Cos(MathF.PI / 12));
                lastSpeed = speed;
                curb = current;
                heading = forward;
            }
            Assert.Equal(0, Agent(engine).LateralPullOffset);
            Assert.True(Agent(engine).Distance > start);
        }

        [Fact]
        public void ShoulderSteeringReversesSmoothlyWhenCancelledWithNoRoomToRoll()
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(210, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Build();
            var lane = _graph.EdgeLanes.Single(l => l.Forward);
            var route = new[] { lane.Id };
            var unit = Responding(route, 35);
            var car = _cars.Spawn(VehicleRole.Car, route, 46, 2, 46);
            float previous = 0, highest = 0, lowest = 0;
            for (int i = 0; i < 40; i++)
            {
                if (i == 12) _cars.SetPriority(unit, false);
                _cars.Step(.1f);
                Assert.True(_cars.SampleVehiclePose(car, out _, out var dir, out _));
                Assert.Equal(46, Agent(car).Distance);
                Assert.InRange(Math.Abs(dir.Z - previous), 0, .055f);
                previous = dir.Z;
                highest = Math.Max(highest, dir.Z);
                lowest = Math.Min(lowest, dir.Z);
                if (i >= 12 && !Agent(car).PullingOver) break;
            }
            Assert.InRange(highest, .01f, .10f);
            Assert.InRange(lowest, -.10f, -.01f);
            Assert.Equal(0, previous);
            Assert.Equal(0, Agent(car).LateralPullOffset);
        }

        [Fact]
        public void ShoulderSteeringWaitsForTheRearBumperEvenIfTheCallEndsAlongside()
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(210, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Build();
            var route = new[] { _graph.EdgeLanes.Single(l => l.Forward).Id };
            var unit = Responding(route, 35);
            var car = _cars.Spawn(VehicleRole.Car, route, 46, 2);
            bool cancelled = false;
            for (int i = 0; i < 95; i++)
            {
                _cars.Step(.1f);
                if (cancelled && !Agent(car).PullingOver) break;
                float gap = Agent(car).Distance - Agent(unit).Distance;
                if (Math.Abs(gap) < 5.25f)
                {
                    if (!cancelled) _cars.SetPriority(unit, false);
                    cancelled = true;
                    Assert.Equal(2.5f, Agent(car).LateralPullOffset);
                }
            }
            Assert.True(cancelled);
            Assert.True(Agent(unit).Distance > Agent(car).Distance);
            Assert.Equal(0, Agent(car).LateralPullOffset);
            for (int i = 0; i < 250; i++)
            {
                _cars.Step(.1f);
                if (Agent(unit).Active) Assert.True(Agent(unit).Distance - Agent(car).Distance >= 6.249f);
            }
            Assert.False(Agent(unit).Active || Agent(car).Active);
        }

        [Fact]
        public void ShoulderQueueResumesWhenATruckComesBetweenItAndTheResponder()
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(210, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Build();
            var route = new[] { _graph.EdgeLanes.Single(l => l.Forward).Id };
            var unit = Responding(route, 35);
            var car = _cars.Spawn(VehicleRole.Car, route, 73, 2);
            for (int i = 0; i < 8; i++) _cars.Step(.1f);
            Assert.True(Agent(car).LateralPullOffset > 0);
            var truck = _cars.Spawn(VehicleRole.Garbage, route, 53);
            Assert.True(truck.IsValid);
            for (int i = 0; i < 300; i++) _cars.Step(.1f);
            Assert.False(Agent(car).Active || Agent(truck).Active || Agent(unit).Active);
        }

        [Fact]
        public void AnOccupiedCurbPreventsPassingEvenWithAnActiveCall()
        {
            var a = new Vec3(10, 0, 20);
            var b = new Vec3(210, 0, 20);
            _net.AddEdge(_net.AddNode(a), _net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Build();
            var lane = _graph.EdgeLanes.Single(l => l.Forward);
            int slot = Enumerable.Range(0, _cars.ParkingSlots.Count).First(i =>
                _cars.ParkingSlots[i].Lane == lane.Id && _cars.ParkingSlots[i].Distance > 40);
            float at = _cars.ParkingSlots[slot].Distance;
            var parked = _cars.SpawnParked(VehicleRole.Car, 2, default, lane.StartTangent);
            Assert.True(_cars.ParkAtSlot(parked, slot));
            var unit = Responding(new[] { lane.Id }, at - 9);
            var car = _cars.Spawn(VehicleRole.Car, new[] { lane.Id }, at, 2);
            for (int i = 0; i < 90; i++)
            {
                _cars.Step(.1f);
                Assert.Equal(0, Agent(car).LateralPullOffset);
                if (Agent(car).Active) Assert.True(Agent(car).Distance - Agent(unit).Distance >= 6.249f);
            }
        }

        [Fact]
        public void PersistentPriorityDemandStillServesEveryOtherArm()
        {
            Junction(4, false, true);
            var calls = _graph.Connectors.GroupBy(c => _signals.GetConnectorPhase(c.Id)).Select(g => g.First()).ToArray();
            Assert.True(calls.Length >= 3);
            var seen = new float[calls.Length];
            for (int step = 0; step < 1000; step++)
            {
                _signals.ResetDemand();
                foreach (var c in calls) _signals.ReportConnectorDemand(c.Id.Index);
                _signals.RequestGreen(calls[0].Id.Index, new EntityId(2, 1), false);
                _signals.Step(.1f);
                for (int i = 0; i < calls.Length; i++)
                    if (_signals.GetConnectorAspect(calls[i].Id) == SignalAspect.Green) seen[i] += .1f;
            }
            Assert.All(seen, green => Assert.True(green >= 2f));
        }

        [Fact]
        public void OffDutyUnitAcceleratesLikeAnOrdinaryCar()
        {
            var lane = Bend();
            var unit = _cars.Spawn(VehicleRole.Emergency, new[] { lane.Id }, 40);
            var car = _cars.Spawn(VehicleRole.Car, new[] { lane.Id }, 5);
            _cars.Step(.1f);
            Assert.Equal(Agent(car).Speed, Agent(unit).Speed);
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
            _cars.SetPriority(emergency, true);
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
                Assert.InRange((after - before).Length, 0, .95f);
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
        [Fact]
        public void VehiclesAccelerateBrisklyCruiseFasterAndStillStopSafely()
        {
            Junction(4, false, true);
            var redTurn = AssertFirst(c => _signals.GetConnectorAspect(c.Id) == SignalAspect.Red);
            var lane = _graph.EdgeLanes[redTurn.Incoming.Index];

            // Spawn a lead car and a following scooter (motorbike variant) far enough upstream to measure launch & cruise.
            var lead = _cars.Spawn(VehicleRole.Car, new[] { redTurn.Incoming, redTurn.Id, redTurn.Outgoing }, 20f, 0);
            var follower = _cars.Spawn(VehicleRole.Car, new[] { redTurn.Incoming, redTurn.Id, redTurn.Outgoing }, 5f, 4);
            Assert.True(lead.IsValid && follower.IsValid);

            // After 1 second of acceleration from rest, car should launch briskly (> 6.0 m/s, vs old 2.5 m/s).
            for (int i = 0; i < 20; i++) _cars.Step(0.05f);
            float speedAfter1s = Agent(lead).Speed;
            Assert.True(speedAfter1s >= 6.0f, $"Expected brisk 1s launch speed >= 6.0 m/s, got {speedAfter1s}");

            // Continue driving toward the red light: peak cruise speed should exceed old 11.11 m/s street limit (~17.8 m/s).
            float peakSpeed = speedAfter1s;
            for (int i = 0; i < 200; i++)
            {
                _cars.Step(0.05f);
                var aLead = Agent(lead);
                var aFollow = Agent(follower);
                if (aLead.Speed > peakSpeed) peakSpeed = aLead.Speed;
                Assert.True(float.IsFinite(aLead.Speed) && float.IsFinite(aLead.Distance));
                Assert.True(float.IsFinite(aFollow.Speed) && float.IsFinite(aFollow.Distance));
                float minSep = (aLead.Length + aFollow.Length) * 0.5f + 0.99f;
                Assert.True(aLead.Distance - aFollow.Distance >= minSep,
                    $"Follower clipped lead vehicle: gap={aLead.Distance - aFollow.Distance}, min={minSep}");
            }
            Assert.True(peakSpeed >= 15.0f, $"Expected snappier cruise speed >= 15.0 m/s, got {peakSpeed}");

            // Both vehicles must come to a full stop safely before the red light stop line without overlapping.
            var stoppedLead = Agent(lead);
            var stoppedFollower = Agent(follower);
            Assert.Equal(redTurn.Incoming, stoppedLead.CurrentLane);
            Assert.Equal(0f, stoppedLead.Speed);
            Assert.Equal(0f, stoppedFollower.Speed);
            Assert.InRange(lane.Length - stoppedLead.Distance - stoppedLead.Length * 0.5f,
                VehicleSimulationV2.StopMargin - 0.002f, VehicleSimulationV2.StopMargin + 0.002f);
        }
        [Fact]
        public void PlatoonFlowsSmoothlyThroughEmptyBendAndUnsignalizedTurnWithoutQueuing()
        {
            // 2-arm 90-degree bend with no traffic light and no cross-traffic.
            var a = _net.AddNode(new Vec3(100, 2, 100));
            var corner = _net.AddNode(new Vec3(220, 2, 100));
            var b = _net.AddNode(new Vec3(220, 2, 220));
            _net.AddEdge(a, corner, CubicBezier3D.Line(new Vec3(100, 2, 100), new Vec3(220, 2, 100)), RoadKind.Street);
            _net.AddEdge(corner, b, CubicBezier3D.Line(new Vec3(220, 2, 100), new Vec3(220, 2, 220)), RoadKind.Street);
            Build();

            ConnectorLane bend = null;
            foreach (var c in _graph.Connectors)
            {
                if (c.NodeId == corner && _graph.EdgeLanes[c.Incoming.Index].FromNode == a)
                {
                    bend = c;
                    break;
                }
            }
            Assert.NotNull(bend);
            Assert.Empty(bend.ConflictIndices);

            var route = new[] { bend.Incoming, bend.Id, bend.Outgoing };
            var ids = new[]
            {
                _cars.Spawn(VehicleRole.Car, route, 50f),
                _cars.Spawn(VehicleRole.Car, route, 34f),
                _cars.Spawn(VehicleRole.Car, route, 18f)
            };
            foreach (var id in ids) Assert.True(id.IsValid);

            // Warm up for 1.5s so all 3 cars are cruising toward the bend.
            for (int i = 0; i < 30; i++) _cars.Step(0.05f);

            bool allExited = false;
            float minPlatoonSpeed = float.PositiveInfinity;
            for (int step = 0; step < 300; step++)
            {
                _cars.Step(0.05f);
                int exited = 0;
                for (int i = 0; i < ids.Length; i++)
                {
                    var ag = Agent(ids[i]);
                    if (ag.CurrentLane == bend.Outgoing || !ag.Active) exited++;
                    // While approaching or traversing the bend, no vehicle should brake to a stop.
                    if (ag.Active && (ag.CurrentLane == bend.Incoming || ag.CurrentLane == bend.Id))
                    {
                        if (ag.Speed < minPlatoonSpeed) minPlatoonSpeed = ag.Speed;
                    }
                }
                if (exited == ids.Length) { allExited = true; break; }
            }
            Assert.True(allExited, "All 3 platoon vehicles should smoothly clear the bend.");
            Assert.True(minPlatoonSpeed >= 6.0f,
                $"Platoon should flow continuously through empty bend without stopping/queuing, minSpeed={minPlatoonSpeed:F2} m/s.");
        }

        [Fact]
        public void FourWayTwoLaneHasAtMostFourPhasesAndNoHeadOfLineBlocking()
        {
            Junction(4, false, true);
            Assert.InRange(_signals.GetPhaseCount(_center), 2, 4);

            // Pick an incoming lane that starts green and verify ALL connectors from that lane are green simultaneously.
            var greenConnector = AssertFirst(c => _signals.GetConnectorAspect(c.Id) == SignalAspect.Green);
            var incomingLane = greenConnector.Incoming;
            ConnectorLane leftTurn = null, straight = null;
            int totalFromLane = 0;
            foreach (var c in _graph.Connectors)
            {
                if (c.Incoming != incomingLane) continue;
                totalFromLane++;
                Assert.Equal(SignalAspect.Green, _signals.GetConnectorAspect(c.Id));
                var inTan = _graph.EdgeLanes[c.Incoming.Index].EndTangent;
                var outTan = _graph.EdgeLanes[c.Outgoing.Index].StartTangent;
                float cross = inTan.X * outTan.Z - inTan.Z * outTan.X;
                if (Vec3.Dot(inTan, outTan) > 0.9f) straight = c;
                else if (cross < -0.35f || cross > 0.35f) leftTurn ??= c;
            }
            Assert.Equal(3, totalFromLane);
            Assert.NotNull(leftTurn);
            Assert.NotNull(straight);

            // Lead car turns while trailing car goes straight on the same single lane: both clear on the SAME green phase.
            var lead = SpawnTurn(leftTurn, 12f);
            var trailer = SpawnTurn(straight, 24f);
            for (int i = 0; i < 120; i++) // 6 seconds < 8s green duration
            {
                _signals.Step(0.05f);
                _cars.Step(0.05f);
            }
            Assert.Equal(leftTurn.Outgoing, Agent(lead).CurrentLane);
            Assert.Equal(straight.Outgoing, Agent(trailer).CurrentLane);
        }

        [Theory]
        [InlineData(RoadKind.Street, (byte)4, false)]
        [InlineData(RoadKind.Avenue, (byte)0, true)]
        [InlineData(RoadKind.Street, (byte)6, false)]
        public void FourWayMultiLaneJunctionKeepsAtMostFourPhases(RoadKind kind, byte laneFlags, bool openMedian)
        {
            var p = new Vec3(300, 2, 300);
            _center = _net.AddNode(p, true);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f * MathF.PI / 180f;
                var end = p + new Vec3(MathF.Sin(a) * 100f, 0, MathF.Cos(a) * 100f);
                var edgeId = _net.AddEdge(_center, _net.AddNode(end), CubicBezier3D.Line(p, end), kind);
                if (laneFlags != 0 || openMedian)
                {
                    _net.TryGetEdge(edgeId, out var edge);
                    if (laneFlags != 0) edge.LaneFlags = laneFlags;
                    if (openMedian) edge.EditFlags |= RoadEditFlags.OpenMedian;
                    _net.UpdateEdge(edge);
                }
            }
            Build();
            int phases = _signals.GetPhaseCount(_center);
            Assert.InRange(phases, 2, 4);
            Assert.True(_graph.Connectors.Count <= 28,
                $"Expected pruned multi-lane connectors without fan-out explosion, got {_graph.Connectors.Count}.");
        }

        [Fact]
        public void ActuatedSignalAdvancesEarlyWhenGreenPhaseIsEmptyAndOtherPhaseWaits()
        {
            Junction(4, false, true);
            var waitingTurn = AssertFirst(c => _signals.GetConnectorAspect(c.Id) == SignalAspect.Red);
            var id = SpawnTurn(waitingTurn, 14f);

            // Step cars + signals: Phase 0 has 0 demand, waitingTurn's phase has 1 car waiting.
            // Without actuation, waitingTurn would wait >= 9.5s (8s green + 0.5s yellow + 1.0s all-red).
            // With actuation (1.5s idle + 0.5s yellow + 1.0s all-red), it should turn green in <= 4.0s.
            float elapsed = 0f;
            bool turnedGreen = false;
            for (int i = 0; i < 120; i++)
            {
                _signals.Step(0.05f);
                _cars.Step(0.05f);
                elapsed += 0.05f;
                if (_signals.GetConnectorAspect(waitingTurn.Id) == SignalAspect.Green)
                {
                    turnedGreen = true;
                    break;
                }
            }
            Assert.True(turnedGreen, "Waiting phase should turn green.");
            Assert.True(elapsed <= 4.0f, $"Expected actuated early phase advance <= 4.0s (full green is 8s), got {elapsed:F2}s.");
            Assert.True(_cars.TryGetVehicle(id, out _));
        }

        [Fact]
        public void QueuedFourWaySignalizedIntersectionClearsHighThroughputWithoutDeadlockOrOverlap()
        {
            var p = new Vec3(300, 2, 300);
            _center = _net.AddNode(p, true);
            var edges = new EntityId[4];
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f * MathF.PI / 180f;
                var end = p + new Vec3(MathF.Sin(a) * 120f, 0, MathF.Cos(a) * 120f);
                edges[i] = _net.AddEdge(_center, _net.AddNode(end), CubicBezier3D.Line(p, end), RoadKind.Street);
            }
            _graph.Build(_net);
            _signals = new TrafficSignalSystemV2(_net, _graph);
            _cars = new VehicleSimulationV2(_net, _graph, _signals);

            var byArm = new Dictionary<EntityId, List<ConnectorLane>>();
            foreach (var c in _graph.Connectors)
            {
                var arm = _graph.EdgeLanes[c.Incoming.Index].EdgeId;
                if (!byArm.TryGetValue(arm, out var list)) byArm[arm] = list = new List<ConnectorLane>();
                list.Add(c);
            }

            var tracked = new List<(EntityId Id, LaneId Outgoing)>();
            foreach (var arm in edges)
            {
                var list = byArm[arm];
                for (int k = 0; k < 6; k++)
                {
                    var c = list[k % list.Count];
                    var lane = _graph.EdgeLanes[c.Incoming.Index];
                    float dist = lane.Length - 10f - k * 10f;
                    var id = _cars.Spawn(VehicleRole.Car, new[] { c.Incoming, c.Id, c.Outgoing }, dist);
                    Assert.True(id.IsValid);
                    tracked.Add((id, c.Outgoing));
                }
            }

            for (int step = 0; step < 600; step++) // 30 seconds
            {
                _signals.Step(0.05f);
                _cars.Step(0.05f);

                // Verify zero same-lane overlaps across all active vehicles.
                for (int i = 0; i < tracked.Count; i++)
                {
                    var a = Agent(tracked[i].Id);
                    if (!a.Active) continue;
                    for (int j = i + 1; j < tracked.Count; j++)
                    {
                        var b = Agent(tracked[j].Id);
                        if (!b.Active || a.CurrentLane != b.CurrentLane) continue;
                        float minSep = (a.Length + b.Length) * 0.5f + 0.9f;
                        Assert.True(MathF.Abs(a.Distance - b.Distance) >= minSep,
                            $"Overlap detected on lane {a.CurrentLane}: gap={MathF.Abs(a.Distance - b.Distance):F2}, min={minSep:F2}");
                    }
                }
            }

            int cleared = 0;
            foreach (var (id, outgoing) in tracked)
            {
                var ag = Agent(id);
                if (ag.CurrentLane == outgoing || !ag.Active) cleared++;
            }
            Assert.True(cleared >= 18, $"Expected >= 18/24 queued vehicles to clear in 30s (old baseline was 8/24), got {cleared}/24.");
        }
    }
}


