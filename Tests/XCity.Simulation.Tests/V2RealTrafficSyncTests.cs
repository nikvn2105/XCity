using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2RealTrafficSyncTests
    {
        private static ContinuousHeightmap FlatTerrain(int samples = 129, float spacing = 4f)
        {
            var terrain = new ContinuousHeightmap(samples, spacing);
            for (int i = 0; i < samples * samples; i++) terrain.SetHeight(i, 2f);
            return terrain;
        }

        [Fact]
        public void TwoTrucksOn68mTwoLaneRoadReportLowLoadAndNeverTriggerTrafficJam()
        {
            var terrain = FlatTerrain();
            var roads = new RoadNetworkV2(512f, 16f);
            var n0 = roads.AddNode(new Vec3(100f, 2f, 200f));
            var n1 = roads.AddNode(new Vec3(168.1f, 2f, 200f));
            var n2 = roads.AddNode(new Vec3(260f, 2f, 200f));
            var street68m = roads.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(100f, 2f, 200f), new Vec3(168.1f, 2f, 200f)), RoadKind.Street);
            roads.AddEdge(n1, n2, CubicBezier3D.Line(new Vec3(168.1f, 2f, 200f), new Vec3(260f, 2f, 200f)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, terrain);
            zones.SyncWithRoadNetwork();
            var buildings = new BuildingManagerV2(roads, terrain, 500000, zones);

            // Populate heavy residential + commercial/industrial buildings that previously caused macro assignment to report 276% jam.
            Assert.True(buildings.TryPlaceManual(BuildingModel.Apartment, new Vec2(130f, 214f), 0f, 1f, out var aptCmd));
            buildings.GetSimulationRef(aptCmd.BuildingId).ResidentCount = 353;
            Assert.True(buildings.TryPlaceManual(BuildingModel.Market, new Vec2(210f, 214f), 0f, 1f, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(236f, 214f), 0f, 1f, out _));

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);

            // Spawn literally 2 freight trucks on the 68.1m 2-lane road (matching user screenshot).
            LaneId forwardLane = default;
            for (int i = 0; i < lanes.EdgeLanes.Count; i++)
            {
                var l = lanes.EdgeLanes[i];
                if (l.EdgeId == street68m && (l.AllowedAgents & RoadLaneAgents.Freight) != 0)
                {
                    forwardLane = l.Id;
                    break;
                }
            }
            Assert.True(forwardLane.IsValid);
            var t1 = fleet.Spawn(VehicleRole.Freight, new[] { forwardLane }, 12f, visualVariant: 0);
            var t2 = fleet.Spawn(VehicleRole.Freight, new[] { forwardLane }, 32f, visualVariant: 0);
            Assert.True(t1.IsValid && t2.IsValid);

            // Step briefly so trucks accelerate smoothly on the open road.
            for (int i = 0; i < 12; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
            }

            var traffic = new TrafficCalculationV2(buildings);
            traffic.BindPhysicalFleet(lanes, fleet);
            // Calling Compute() must NOT overwrite physical road load with fake 276% macro value.
            traffic.Compute();

            Assert.True(roads.TryGetEdge(street68m, out var edge));
            Assert.True(edge.TrafficLoad > 0.05f && edge.TrafficLoad < 0.40f,
                $"2 trucks on a 68.1m 2-lane road should report ~15-35% load (<40%), got {edge.TrafficLoad * 100f:F1}%");
            Assert.False(traffic.HasTrafficJam, "2 trucks on a 68.1m road must NEVER trigger global Kẹt xe alert.");
            Assert.False(traffic.IsEdgeJammed(street68m), "2 trucks on a 68.1m road must NOT mark the segment jammed.");
            Assert.Equal(0, traffic.CongestedRoadCount);
            Assert.InRange(TrafficCalculationV2.DelayRatio(edge.TrafficLoad), 0f, 0.10f);
            Assert.InRange(traffic.TrafficFlowPercent, 90, 100);
        }

        [Fact]
        public void DenseQueueOfStoppedVehiclesTriggersRealCongestionAndClearsWhenFlowing()
        {
            var terrain = FlatTerrain();
            var roads = new RoadNetworkV2(512f, 16f);
            var n0 = roads.AddNode(new Vec3(100f, 2f, 200f));
            var n1 = roads.AddNode(new Vec3(168f, 2f, 200f));
            var street68m = roads.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(100f, 2f, 200f), new Vec3(168f, 2f, 200f)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, 500000, zones);
            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);

            LaneId laneA = default;
            for (int i = 0; i < lanes.EdgeLanes.Count; i++)
            {
                var l = lanes.EdgeLanes[i];
                if (l.EdgeId == street68m && (l.AllowedAgents & RoadLaneAgents.Car) != 0)
                {
                    laneA = l.Id;
                    break;
                }
            }
            Assert.True(laneA.IsValid);

            // Pack 9 sedans bumper-to-bumper on one 68m lane (all starting at speed 0 = queued/stopped).
            var spawned = new List<EntityId>();
            for (float s = 4f; s <= 62f; s += 6.2f)
            {
                var car = fleet.Spawn(VehicleRole.Car, new[] { laneA }, s, visualVariant: 0);
                if (car.IsValid) spawned.Add(car);
            }
            Assert.True(spawned.Count >= 8, $"Expected dense queue of >=8 sedans, spawned {spawned.Count}");

            var traffic = new TrafficCalculationV2(buildings);
            traffic.BindPhysicalFleet(lanes, fleet);
            traffic.SyncPhysicalTraffic();

            Assert.True(roads.TryGetEdge(street68m, out var jammedEdge));
            Assert.True(jammedEdge.TrafficLoad >= TrafficCalculationV2.JamLoadThreshold,
                $"Dense stopped queue should report >=85% load, got {jammedEdge.TrafficLoad * 100f:F1}%");
            Assert.True(traffic.HasTrafficJam, "Dense stopped queue must trigger global Kẹt xe alert.");
            Assert.True(traffic.IsEdgeJammed(street68m), "Dense stopped queue must mark segment jammed.");
            Assert.Equal(1, traffic.CongestedRoadCount);
            Assert.True(TrafficCalculationV2.DelayRatio(jammedEdge.TrafficLoad) > 0.5f);
            int jammedFlow = traffic.TrafficFlowPercent;

            foreach (var car in spawned) Assert.True(fleet.Despawn(car));
            Assert.True(traffic.SyncPhysicalTraffic());
            Assert.True(roads.TryGetEdge(street68m, out var clearedEdge));
            Assert.Equal(0f, TrafficCalculationV2.DelayRatio(clearedEdge.TrafficLoad));
            Assert.False(traffic.IsEdgeJammed(street68m));
            Assert.True(traffic.TrafficFlowPercent > jammedFlow);
            Assert.Equal(100, traffic.TrafficFlowPercent);
        }

        [Fact]
        public void VehicleEntersHighwayAtCruisingSpeedAndMatchesACloseLeader()
        {
            var roads = new RoadNetworkV2(512f);
            var start = new Vec3(4, 2, 200);
            var end = new Vec3(180, 2, 200);
            var gate = roads.AddNode(start, isMapGate: true);
            roads.AddEdge(gate, roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Highway);
            var lanes = new LaneGraph();
            lanes.Build(roads, FlatTerrain());
            var fleet = new VehicleSimulationV2(roads, lanes, new TrafficSignalSystemV2(roads, lanes));
            var lane = Assert.Single(lanes.EdgeLanes, l => l.FromNode == gate && !l.RightAdjacentLane.IsValid);
            var route = new[] { lane.Id };
            var leader = fleet.Spawn(VehicleRole.Freight, route, 28, destination: 28);
            Assert.True(leader.IsValid);
            Assert.True(fleet.TryGetVehicle(leader, out var entering));
            Assert.Equal(lane.SpeedLimit / 3.6f * .75f, entering.Speed, 3);
            Assert.Equal(0, entering.SpawnAge);

            var other = fleet.Spawn(VehicleRole.Car, route, 4);
            Assert.True(other.IsValid);
            Assert.True(fleet.TryGetVehicle(other, out var follower));
            Assert.InRange(follower.Speed, 0f, entering.Speed);
            fleet.Step(.1f);
            Assert.True(fleet.TryGetVehicle(other, out follower));
            Assert.InRange(follower.SpawnAge, .099f, .101f);
        }

        [Theory]
        [InlineData(75)]
        [InlineData(530)]
        public void NormalGateFlowUsesMultipleLanesWithoutAFalseJam(int residents)
        {
            var terrain = FlatTerrain();
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var start = new Vec3(4, 2, 200);
            var junction = new Vec3(164, 2, 200);
            var end = new Vec3(420, 2, 200);
            var gate = roads.AddNode(start, isMapGate: true);
            var middle = roads.AddNode(junction);
            var entryEdge = roads.AddEdge(gate, middle, CubicBezier3D.Line(start, junction), RoadKind.Highway);
            roads.AddEdge(middle, roads.AddNode(end), CubicBezier3D.Line(junction, end), RoadKind.Avenue);
            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            Assert.True(buildings.TryPlaceManual(BuildingModel.Apartment, new Vec2(280, 218), 0, 1, out var home));
            buildings.GetSimulationRef(home.BuildingId).ResidentCount = (ushort)residents;
            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            var ambient = new AmbientTrafficV2(buildings, lanes, fleet);
            var traffic = new TrafficCalculationV2(buildings);
            traffic.BindPhysicalFleet(lanes, fleet);
            var usedEntryLanes = new HashSet<LaneId>();
            int entrants = 0;
            fleet.EnteredGate += (agent, lane) =>
            {
                Assert.Equal(entryEdge, lane.EdgeId);
                usedEntryLanes.Add(lane.Id);
                entrants++;
            };
            for (int i = 0; i < 150; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                ambient.Step(.1f);
                traffic.SyncPhysicalTraffic();
                Assert.False(traffic.HasTrafficJam);
                Assert.Equal(0, traffic.CongestedRoadCount);
            }
            Assert.True(entrants > 10);
            Assert.True(usedEntryLanes.Count >= 2);
        }

        [Fact]
        public void HighwayGateLetsAPlatoonExitAtSpeedWithoutAFalseJam()
        {
            var terrain = FlatTerrain();
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var start = new Vec3(200, 2, 220);
            var end = new Vec3(500, 2, 220);
            var gate = roads.AddNode(end, isMapGate: true);
            var edge = roads.AddEdge(roads.AddNode(start), gate, CubicBezier3D.Line(start, end), RoadKind.Highway);
            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            var lane = Assert.Single(lanes.EdgeLanes, l => l.ToNode == gate && !l.RightAdjacentLane.IsValid);
            var traffic = new TrafficCalculationV2(buildings);
            traffic.BindPhysicalFleet(lanes, fleet);
            var route = new[] { lane.Id };
            int exited = 0;
            fleet.ExitedGate += (vehicle, exitLane) =>
            {
                Assert.Equal(edge, exitLane.EdgeId);
                Assert.True(vehicle.Speed >= 70 / 3.6f, $"Exited at {vehicle.Speed * 3.6f:F1} km/h");
                exited++;
            };
            for (int i = 0; i < 8; i++)
                Assert.True(fleet.Spawn(i % 2 == 0 ? VehicleRole.Freight : VehicleRole.OutsideTraffic, route, i * 23f).IsValid);
            for (int i = 0; i < 250 && exited < 8; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                traffic.SyncPhysicalTraffic();
                Assert.False(traffic.HasTrafficJam);
            }
            Assert.Equal(8, exited);
        }

        private static RoadNetworkV2 BuildRoundabout(ContinuousHeightmap terrain, float radius)
        {
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var center = new Vec3(240, 2, 240);
            var junction = roads.AddNode(center);
            foreach (var heading in new[] { new Vec3(1, 0, 0), new Vec3(0, 0, 1), new Vec3(-1, 0, 0), new Vec3(0, 0, -1) })
            {
                var end = center + heading * 110;
                roads.AddEdge(junction, roads.AddNode(end), CubicBezier3D.Line(center, end), RoadKind.Street);
            }
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, terrain, junction, radius, out _, out _));
            return roads;
        }

        [Theory]
        [InlineData(14f)]
        [InlineData(20f)]
        public void TrucksWithOppositeLaneChangesContinueAroundTheRoundaboutAndExit(float radius)
        {
            var terrain = FlatTerrain();
            var roads = BuildRoundabout(terrain, radius);
            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            foreach (var exit in lanes.Connectors)
            {
                var outer = lanes.EdgeLanes[exit.Incoming.Index];
                if (!outer.LeftAdjacentLane.IsValid || !IsRing(outer.Id) || IsRing(exit.Outgoing) ||
                    (exit.AllowedAgents & RoadLaneAgents.Freight) == 0) continue;
                var inner = lanes.EdgeLanes[outer.LeftAdjacentLane.Index];
                foreach (var through in lanes.Connectors)
                {
                    if (through.Incoming != inner.Id || !IsRing(through.Outgoing)) continue;
                    var path = new List<LaneId>();
                    if (!lanes.FindVehiclePath(through.Outgoing, exit.Outgoing, RoadLaneAgents.Freight, path)) continue;
                    path.InsertRange(0, new[] { outer.Id, inner.Id, through.Id });
                    float startDistance = outer.Length * .75f;
                    float parameter = outer.Geometry.ParameterAt(startDistance);
                    var a = fleet.Spawn(VehicleRole.Freight, path, startDistance);
                    var b = fleet.Spawn(VehicleRole.Freight, new[] { inner.Id, outer.Id, exit.Id, exit.Outgoing },
                        inner.Geometry.DistanceAtParameter(parameter));
                    Assert.True(a.IsValid && b.IsValid);
                    for (int i = 0; i < 900; i++)
                    {
                        signals.Step(.1f);
                        fleet.Step(.1f);
                        if (!Active(a) && !Active(b)) break;
                    }
                    Assert.False(Active(a));
                    Assert.False(Active(b));
                    Assert.True(fleet.RerouteCount > 0);
                    return;
                }
            }
            Assert.Fail("Fixture has no two-lane ring with a freight exit and a continuation.");

            bool IsRing(LaneId id) => roads.TryGetEdge(lanes.EdgeLanes[id.Index].EdgeId, out var edge) &&
                JunctionSolver.TryGetRoundaboutCenter(roads, edge, out _);
            bool Active(EntityId id) => fleet.TryGetVehicle(id, out var vehicle) && vehicle.Active;
        }

        [Theory]
        [InlineData(VehicleRole.Emergency, false)]
        [InlineData(VehicleRole.Car, true)]
        public void RoundaboutEntryDoesNotWaitForNonBlockingCirculation(VehicleRole role, bool exiting)
        {
            var terrain = FlatTerrain();
            var roads = BuildRoundabout(terrain, 28f);
            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            foreach (var entry in lanes.Connectors)
            {
                var mask = role == VehicleRole.Emergency ? RoadLaneAgents.Service : RoadLaneAgents.Car;
                if (IsRing(entry.Incoming) || !IsRing(entry.Outgoing) || (entry.AllowedAgents & mask) == 0) continue;
                foreach (var turn in lanes.Connectors)
                {
                    if (turn.NodeId != entry.NodeId || !IsRing(turn.Incoming) || IsRing(turn.Outgoing) == exiting ||
                        (turn.AllowedAgents & RoadLaneAgents.Car) == 0) continue;
                    if (exiting && entry.Conflicts.Contains(turn.Id.Index)) continue;
                    var circulating = fleet.Spawn(VehicleRole.Car, new[] { turn.Incoming, turn.Id, turn.Outgoing },
                        Math.Max(0f, lanes.EdgeLanes[turn.Incoming.Index].Length - 15f));
                    var arriving = fleet.Spawn(role, new[] { entry.Incoming, entry.Id, entry.Outgoing },
                        lanes.EdgeLanes[entry.Incoming.Index].Length - 4.5f);
                    Assert.True(circulating.IsValid && arriving.IsValid);
                    if (role == VehicleRole.Emergency) fleet.SetPriority(arriving, true);
                    for (int i = 0; i < 120; i++)
                    {
                        signals.Step(.05f);
                        fleet.Step(.05f);
                        Assert.True(fleet.TryGetVehicle(circulating, out var ringCar));
                        Assert.Equal(turn.Incoming, ringCar.CurrentLane);
                        Assert.True(fleet.TryGetVehicle(arriving, out var car));
                        if (car.CurrentLane == entry.Id) return;
                    }
                    Assert.Fail("The entry waited even though the ring connector was clear.");
                }
            }
            Assert.Fail("No suitable entry and circulating turn were found.");

            bool IsRing(LaneId id) => roads.TryGetEdge(lanes.EdgeLanes[id.Index].EdgeId, out var edge) &&
                JunctionSolver.TryGetRoundaboutCenter(roads, edge, out _);
        }

        [Fact]
        public void CirculatingTruckGoesBeforeAnEnteringTruckAtTheRoundabout()
        {
            var terrain = FlatTerrain();
            var roads = BuildRoundabout(terrain, 20f);
            var ids = new List<EntityId>();
            roads.CopyEdgeIds(ids);
            foreach (var id in ids)
            {
                Assert.True(roads.TryGetEdge(id, out var edge));
                if (edge.Kind == RoadKind.OneWay) continue;
                // Roundabout priority must also work on old approaches saved without a yield flag.
                edge.EditFlags &= ~(RoadEditFlags.YieldStart | RoadEditFlags.YieldEnd);
                Assert.True(roads.UpdateEdge(edge));
            }
            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            foreach (var entry in lanes.Connectors)
            {
                if (IsRing(entry.Incoming) || !IsRing(entry.Outgoing) || (entry.AllowedAgents & RoadLaneAgents.Freight) == 0) continue;
                foreach (var turn in lanes.Connectors)
                {
                    if (turn.NodeId != entry.NodeId || !IsRing(turn.Incoming) || !IsRing(turn.Outgoing) ||
                        (turn.AllowedAgents & RoadLaneAgents.Freight) == 0) continue;
                    var arriving = Spawn(entry);
                    var circulating = Spawn(turn);
                    for (int i = 0; i < 100; i++)
                    {
                        signals.Step(.1f);
                        fleet.Step(.1f);
                        Assert.True(fleet.TryGetVehicle(arriving, out var waiting));
                        Assert.Equal(entry.Incoming, waiting.CurrentLane);
                        if (fleet.TryGetVehicle(circulating, out var moving) && moving.CurrentLane == turn.Id) return;
                    }
                    Assert.Fail("The circulating truck did not clear the conflict.");
                }
            }
            Assert.Fail("Fixture has no entry beside circulating traffic.");

            bool IsRing(LaneId id) => roads.TryGetEdge(lanes.EdgeLanes[id.Index].EdgeId, out var edge) &&
                JunctionSolver.TryGetRoundaboutCenter(roads, edge, out _);

            EntityId Spawn(ConnectorLane turn)
            {
                var lane = lanes.EdgeLanes[turn.Incoming.Index];
                var vehicle = fleet.Spawn(VehicleRole.Freight, new[] { turn.Incoming, turn.Id, turn.Outgoing },
                    Math.Max(0, lane.Length - 6.5f));
                Assert.True(vehicle.IsValid);
                return vehicle;
            }
        }

        [Fact]
        public void ALongStoppedQueueOnAGateEdgeStillTriggersAJam()
        {
            var terrain = FlatTerrain();
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var start = new Vec3(100, 2, 200);
            var end = new Vec3(168, 2, 200);
            var interior = roads.AddNode(start);
            var gateEdge = roads.AddEdge(interior, roads.AddNode(end, isMapGate: true),
                CubicBezier3D.Line(start, end), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var fleet = new VehicleSimulationV2(roads, lanes, new TrafficSignalSystemV2(roads, lanes));
            var lane = Assert.Single(lanes.EdgeLanes, l => l.FromNode == interior && (l.AllowedAgents & RoadLaneAgents.Car) != 0);
            var route = new[] { lane.Id };
            const float stop = 55;
            var bus = fleet.Spawn(VehicleRole.Bus, route, lane.Geometry.DistanceAtReference(stop) - .05f);
            Assert.True(bus.IsValid);
            int arrivals = 0;
            fleet.BusArrived += id => { Assert.Equal(bus, id); arrivals++; };
            Assert.True(fleet.SetBusStop(bus, new BusStopV2(gateEdge, stop, (sbyte)Math.Sign(lane.LateralOffset)), 15));
            for (float distance = 2; distance <= 44; distance += 6)
                Assert.True(fleet.Spawn(VehicleRole.Car, route, distance).IsValid, $"Queue position {distance} m");
            var traffic = new TrafficCalculationV2(buildings);
            traffic.BindPhysicalFleet(lanes, fleet);
            fleet.Step(2.1f);
            for (int i = 0; i < 5; i++) traffic.SyncPhysicalTraffic();
            Assert.False(traffic.HasTrafficJam);

            for (int i = 0; i < 13; i++)
            {
                fleet.Step(.25f);
                traffic.SyncPhysicalTraffic();
                Assert.False(traffic.HasTrafficJam);
            }
            fleet.Step(.5f);
            traffic.SyncPhysicalTraffic();
            Assert.Equal(1, arrivals);
            Assert.True(traffic.IsEdgeJammed(gateEdge));
            Assert.True(traffic.HasTrafficJam);
            Assert.Equal(1, traffic.CongestedRoadCount);
        }

        [Theory]
        [InlineData(120)]
        [InlineData(400)]
        public void UncappedFleetScalesDynamicallyWithCitySizeAndRunsZeroAllocSteadyState(ushort perHome)
        {
            Assert.True(AmbientTrafficV2.DefaultMaxVehicles >= 2000,
                $"DefaultMaxVehicles should allow uncapped realistic city scale (>=2000), got {AmbientTrafficV2.DefaultMaxVehicles}");

            var terrain = FlatTerrain(129, 4f);
            var roads = new RoadNetworkV2(512f, 16f);
            var g0 = roads.AddNode(new Vec3(30f, 2f, 160f), isMapGate: true);
            var m0 = roads.AddNode(new Vec3(220f, 2f, 160f));
            var g1 = roads.AddNode(new Vec3(470f, 2f, 160f), isMapGate: true);
            roads.AddEdge(g0, m0, CubicBezier3D.Line(new Vec3(30f, 2f, 160f), new Vec3(220f, 2f, 160f)), RoadKind.Avenue);
            roads.AddEdge(m0, g1, CubicBezier3D.Line(new Vec3(220f, 2f, 160f), new Vec3(470f, 2f, 160f)), RoadKind.Avenue);

            var zones = new ZoneStripSystem(roads, terrain);
            zones.SyncWithRoadNetwork();
            var buildings = new BuildingManagerV2(roads, terrain, 5000000, zones) { BypassPollutionSeparation = true };

            // Place multiple dense residential towers + commercial + industrial so desired vehicles scales well past old 96 cap.
            for (int i = 0; i < 6; i++)
            {
                Assert.True(buildings.TryPlaceManual(BuildingModel.Apartment, new Vec2(90f + i * 22f, 178f), 0f, 1f, out var cmd));
                buildings.GetSimulationRef(cmd.BuildingId).ResidentCount = perHome;
            }
            for (int i = 0; i < 4; i++)
            {
                Assert.True(buildings.TryPlaceManual(BuildingModel.Market, new Vec2(260f + i * 24f, 178f), 0f, 1f, out _));
                Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(260f + i * 28f, 140f), 0f, 1f, out _));
            }

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            var ambient = new AmbientTrafficV2(buildings, lanes, fleet);
            var traffic = new TrafficCalculationV2(buildings);
            traffic.BindPhysicalFleet(lanes, fleet);

            Assert.True(ambient.DesiredVehicleCount > 200,
                $"Expected over 200 vehicles for {6 * perHome} residents plus workplaces, got {ambient.DesiredVehicleCount}");

            // Warm up fleet & buffers.
            for (int i = 0; i < 60; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                ambient.Step(0.1f);
                traffic.SyncPhysicalTraffic();
            }
            Assert.True(ambient.ActiveVehicleCount >= 10,
                $"Adaptive spawning should rapidly populate active vehicles, got {ambient.ActiveVehicleCount}");

            // Verify 0-alloc steady state for SyncPhysicalTraffic().
            traffic.SyncPhysicalTraffic();
            long beforeSync = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++)
                traffic.SyncPhysicalTraffic();
            long syncAlloc = GC.GetAllocatedBytesForCurrentThread() - beforeSync;
            Assert.Equal(0, syncAlloc);
        }
    }
}
