using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class DynamicRoutingTests
    {
        private static ContinuousHeightmap FlatTerrain(int samples = 129, float spacing = 4f)
        {
            var terrain = new ContinuousHeightmap(samples, spacing);
            for (int i = 0; i < samples * samples; i++) terrain.SetHeight(i, 2f);
            return terrain;
        }

        private static EdgeLane FindLane(LaneGraph lanes, EntityId edgeId, bool forward = true)
        {
            for (int i = 0; i < lanes.EdgeLanes.Count; i++)
            {
                var lane = lanes.EdgeLanes[i];
                if (lane.EdgeId == edgeId && lane.Forward == forward && (lane.AllowedAgents & RoadLaneAgents.Car) != 0)
                    return lane;
            }
            throw new InvalidOperationException("Expected driving lane not found.");
        }

        private static bool RouteUsesEdge(LaneGraph lanes, IReadOnlyList<LaneId> route, EntityId edgeId)
        {
            for (int i = 0; i < route.Count; i++)
            {
                var id = route[i];
                if (!id.IsConnector && lanes.EdgeLanes[id.Index].EdgeId == edgeId)
                    return true;
            }
            return false;
        }

        [Fact]
        public void RefreshDynamicCostsUpdatesInPlaceZeroAllocAndDivertsNewVehiclesToParallelRoad()
        {
            var terrain = FlatTerrain();
            var roads = new RoadNetworkV2(512f, 16f);
            var nStart = roads.AddNode(new Vec3(20f, 2f, 100f));
            var nSplit = roads.AddNode(new Vec3(100f, 2f, 100f));
            var nMerge = roads.AddNode(new Vec3(220f, 2f, 100f));
            var nDetour = roads.AddNode(new Vec3(160f, 2f, 150f));
            var nEnd = roads.AddNode(new Vec3(300f, 2f, 100f));

            var entry = roads.AddEdge(nStart, nSplit, CubicBezier3D.Line(new Vec3(20f, 2f, 100f), new Vec3(100f, 2f, 100f)), RoadKind.Street);
            var mainRoad = roads.AddEdge(nSplit, nMerge, CubicBezier3D.Line(new Vec3(100f, 2f, 100f), new Vec3(220f, 2f, 100f)), RoadKind.Street);
            var detourA = roads.AddEdge(nSplit, nDetour, CubicBezier3D.Line(new Vec3(100f, 2f, 100f), new Vec3(160f, 2f, 150f)), RoadKind.Street);
            var detourB = roads.AddEdge(nDetour, nMerge, CubicBezier3D.Line(new Vec3(160f, 2f, 150f), new Vec3(220f, 2f, 100f)), RoadKind.Street);
            var exit = roads.AddEdge(nMerge, nEnd, CubicBezier3D.Line(new Vec3(220f, 2f, 100f), new Vec3(300f, 2f, 100f)), RoadKind.Street);

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            int builtVersion = lanes.BuiltNetworkVersion;

            var entryLane = FindLane(lanes, entry);
            var exitLane = FindLane(lanes, exit);
            var path = new List<LaneId>();

            // Baseline: low/zero traffic load picks the shorter main road.
            Assert.True(lanes.FindVehiclePath(entryLane.Id, exitLane.Id, RoadLaneAgents.Car, path));
            Assert.True(RouteUsesEdge(lanes, path, mainRoad), "Uncongested route should use shorter main road.");
            Assert.False(RouteUsesEdge(lanes, path, detourA));

            // Light traffic below free-flow threshold keeps base costs unchanged.
            roads.SetTrafficLoad(mainRoad, 0.25f);
            lanes.RefreshDynamicCosts(roads);
            Assert.Equal(builtVersion, lanes.BuiltNetworkVersion);
            Assert.True(lanes.FindVehiclePath(entryLane.Id, exitLane.Id, RoadLaneAgents.Car, path));
            Assert.True(RouteUsesEdge(lanes, path, mainRoad), "Light traffic should preserve base route.");

            // High traffic load on mainRoad diverts new routes onto parallel road without calling Build().
            roads.SetTrafficLoad(mainRoad, 1.25f);
            lanes.RefreshDynamicCosts(roads);
            Assert.Equal(builtVersion, lanes.BuiltNetworkVersion);
            Assert.True(lanes.FindVehiclePath(entryLane.Id, exitLane.Id, RoadLaneAgents.Car, path));
            Assert.False(RouteUsesEdge(lanes, path, mainRoad), "Congested main road should be avoided after RefreshDynamicCosts.");
            Assert.True(RouteUsesEdge(lanes, path, detourA) && RouteUsesEdge(lanes, path, detourB),
                "New vehicle should choose the uncongested parallel detour.");

            // Clearing traffic load and refreshing restores main road.
            roads.SetTrafficLoad(mainRoad, 0f);
            lanes.RefreshDynamicCosts(roads);
            Assert.True(lanes.FindVehiclePath(entryLane.Id, exitLane.Id, RoadLaneAgents.Car, path));
            Assert.True(RouteUsesEdge(lanes, path, mainRoad), "Clearing congestion should restore shortest main road.");

            // Verify RefreshDynamicCosts is 0-alloc in steady state.
            lanes.RefreshDynamicCosts(roads);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++)
                lanes.RefreshDynamicCosts(roads);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, allocated);
        }

        [Fact]
        public void MovingVehicleReroutesOntoParallelRoadWhenAheadJamsAndRespectsCooldown()
        {
            var terrain = FlatTerrain();
            var roads = new RoadNetworkV2(512f, 16f);
            var nStart = roads.AddNode(new Vec3(20f, 2f, 100f));
            var nSplit = roads.AddNode(new Vec3(180f, 2f, 100f));
            var nMerge = roads.AddNode(new Vec3(280f, 2f, 100f));
            var nDetour = roads.AddNode(new Vec3(230f, 2f, 145f));
            var nEnd = roads.AddNode(new Vec3(360f, 2f, 100f));

            var entry = roads.AddEdge(nStart, nSplit, CubicBezier3D.Line(new Vec3(20f, 2f, 100f), new Vec3(180f, 2f, 100f)), RoadKind.Street);
            var mainRoad = roads.AddEdge(nSplit, nMerge, CubicBezier3D.Line(new Vec3(180f, 2f, 100f), new Vec3(280f, 2f, 100f)), RoadKind.Street);
            var detourA = roads.AddEdge(nSplit, nDetour, CubicBezier3D.Line(new Vec3(180f, 2f, 100f), new Vec3(230f, 2f, 145f)), RoadKind.Street);
            var detourB = roads.AddEdge(nDetour, nMerge, CubicBezier3D.Line(new Vec3(230f, 2f, 145f), new Vec3(280f, 2f, 100f)), RoadKind.Street);
            var exit = roads.AddEdge(nMerge, nEnd, CubicBezier3D.Line(new Vec3(280f, 2f, 100f), new Vec3(360f, 2f, 100f)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, 500000, zones);
            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            var traffic = new TrafficCalculationV2(buildings);
            traffic.BindPhysicalFleet(lanes, fleet);

            var entryLane = FindLane(lanes, entry);
            var mainLane = FindLane(lanes, mainRoad);
            var exitLane = FindLane(lanes, exit);

            var initialRoute = new List<LaneId>();
            Assert.True(lanes.FindVehiclePath(entryLane.Id, exitLane.Id, RoadLaneAgents.Car, initialRoute));
            Assert.True(RouteUsesEdge(lanes, initialRoute, mainRoad));

            var movingCar = fleet.Spawn(VehicleRole.Car, initialRoute, distance: 4f, visualVariant: 0);
            Assert.True(movingCar.IsValid);

            // Step briefly so the car is moving on the entry road well before the split junction.
            for (int i = 0; i < 10; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
            }
            Assert.Equal(0, fleet.RerouteCount);
            Assert.True(fleet.TryGetVehicle(movingCar, out var movingAgent));
            Assert.Equal(entryLane.Id, movingAgent.CurrentLane);

            // Create a real physical traffic jam on mainRoad (dense queue of stopped vehicles).
            float spacing = VehicleSimulationV2.VehicleLength(VehicleRole.Car, 0) + 1.15f;
            int blockers = 0;
            for (float s = 3f; s <= mainLane.Length - 3f; s += spacing)
            {
                if (fleet.Spawn(VehicleRole.Car, new[] { mainLane.Id }, s, visualVariant: 0).IsValid)
                    blockers++;
            }
            Assert.True(blockers >= 6, $"Expected dense jam queue on mainRoad, spawned {blockers}");

            Assert.True(traffic.SyncPhysicalTraffic());
            Assert.True(traffic.IsEdgeJammed(mainRoad), "Dense stopped queue should mark mainRoad jammed.");
            Assert.True(traffic.RefreshBoundDynamicCosts());

            // Step once: the moving car detects the jammed upcoming edge and reroutes onto the parallel road.
            signals.Step(0.1f);
            fleet.Step(0.1f);
            Assert.Equal(1, fleet.RerouteCount);

            var updatedRoute = new List<LaneId>();
            Assert.True(fleet.TryCopyVehicleRoute(movingCar, updatedRoute));
            Assert.False(RouteUsesEdge(lanes, updatedRoute, mainRoad), "Rerouted vehicle should no longer plan to use jammed mainRoad.");
            Assert.True(RouteUsesEdge(lanes, updatedRoute, detourA) && RouteUsesEdge(lanes, updatedRoute, detourB),
                "Rerouted vehicle should divert onto parallel detour.");

            // Cooldown check: immediately flipping congestion to detourA must NOT cause thrashing during cooldown.
            roads.SetTrafficLoad(mainRoad, 0f);
            roads.SetTrafficLoad(detourA, 1.5f);
            lanes.RefreshDynamicCosts(roads);
            for (int i = 0; i < 15; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
            }
            Assert.Equal(1, fleet.RerouteCount);

            // Clear detourA and verify the vehicle physically drives onto the parallel detour road.
            roads.SetTrafficLoad(detourA, 0f);
            lanes.RefreshDynamicCosts(roads);
            bool enteredDetour = false;
            bool reachedExit = false;
            for (int i = 0; i < 400; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                if (!fleet.TryGetVehicle(movingCar, out var agent)) break;
                if (!agent.CurrentLane.IsConnector)
                {
                    var curEdge = lanes.EdgeLanes[agent.CurrentLane.Index].EdgeId;
                    if (curEdge == detourA || curEdge == detourB) enteredDetour = true;
                    if (curEdge == exit) reachedExit = true;
                }
                if (!agent.Active) break;
            }
            Assert.True(enteredDetour, "Rerouted vehicle should physically traverse the parallel detour road.");
            Assert.True(reachedExit, "Rerouted vehicle should still reach its original exit road.");
        }

        [Fact]
        public void VehicleCanRerouteAgainAfterCooldownExpires()
        {
            var terrain = FlatTerrain();
            var roads = new RoadNetworkV2(512f, 16f);
            var nStart = roads.AddNode(new Vec3(10f, 2f, 100f));
            var nSplit = roads.AddNode(new Vec3(290f, 2f, 100f));
            var nMerge = roads.AddNode(new Vec3(390f, 2f, 100f));
            var nDetour = roads.AddNode(new Vec3(340f, 2f, 145f));
            var nEnd = roads.AddNode(new Vec3(470f, 2f, 100f));

            var entry = roads.AddEdge(nStart, nSplit, CubicBezier3D.Line(new Vec3(10f, 2f, 100f), new Vec3(290f, 2f, 100f)), RoadKind.Street);
            var mainRoad = roads.AddEdge(nSplit, nMerge, CubicBezier3D.Line(new Vec3(290f, 2f, 100f), new Vec3(390f, 2f, 100f)), RoadKind.Street);
            var detourA = roads.AddEdge(nSplit, nDetour, CubicBezier3D.Line(new Vec3(290f, 2f, 100f), new Vec3(340f, 2f, 145f)), RoadKind.Street);
            var detourB = roads.AddEdge(nDetour, nMerge, CubicBezier3D.Line(new Vec3(340f, 2f, 145f), new Vec3(390f, 2f, 100f)), RoadKind.Street);
            var exit = roads.AddEdge(nMerge, nEnd, CubicBezier3D.Line(new Vec3(390f, 2f, 100f), new Vec3(470f, 2f, 100f)), RoadKind.Street);

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);

            var entryLane = FindLane(lanes, entry);
            var exitLane = FindLane(lanes, exit);

            var route = new List<LaneId>();
            Assert.True(lanes.FindVehiclePath(entryLane.Id, exitLane.Id, RoadLaneAgents.Car, route));
            var car = fleet.Spawn(VehicleRole.Car, route, distance: 4f, visualVariant: 0);
            Assert.True(car.IsValid);

            // First jam on mainRoad triggers first reroute onto detour.
            roads.SetTrafficLoad(mainRoad, 1.5f);
            lanes.RefreshDynamicCosts(roads);
            fleet.Step(0.1f);
            Assert.Equal(1, fleet.RerouteCount);

            // Flip jam to detourA while mainRoad clears. During cooldown (< 8s), no second reroute occurs.
            roads.SetTrafficLoad(mainRoad, 0f);
            roads.SetTrafficLoad(detourA, 1.5f);
            lanes.RefreshDynamicCosts(roads);

            for (int i = 0; i < 40; i++) // 4.0s < RerouteCooldownSeconds (8.0s)
                fleet.Step(0.1f);
            Assert.Equal(1, fleet.RerouteCount);

            // Advance past the 8s cooldown while still on the long 280m entry road -> triggers second reroute back to mainRoad.
            for (int i = 0; i < 45; i++) // +4.5s (total 8.5s > 8.0s)
                fleet.Step(0.1f);
            Assert.Equal(2, fleet.RerouteCount);

            Assert.True(fleet.TryCopyVehicleRoute(car, route));
            Assert.True(RouteUsesEdge(lanes, route, mainRoad),
                "After cooldown expires and detourA jams, vehicle should reroute back to clear mainRoad.");
        }
    }
}
