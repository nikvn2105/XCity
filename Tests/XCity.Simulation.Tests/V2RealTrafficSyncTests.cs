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
            int spawned = 0;
            for (float s = 4f; s <= 62f; s += 6.2f)
            {
                if (fleet.Spawn(VehicleRole.Car, new[] { laneA }, s, visualVariant: 0).IsValid)
                    spawned++;
            }
            Assert.True(spawned >= 8, $"Expected dense queue of >=8 sedans, spawned {spawned}");

            var traffic = new TrafficCalculationV2(buildings);
            traffic.BindPhysicalFleet(lanes, fleet);
            traffic.SyncPhysicalTraffic();

            Assert.True(roads.TryGetEdge(street68m, out var jammedEdge));
            Assert.True(jammedEdge.TrafficLoad >= TrafficCalculationV2.JamLoadThreshold,
                $"Dense stopped queue should report >=85% load, got {jammedEdge.TrafficLoad * 100f:F1}%");
            Assert.True(traffic.HasTrafficJam, "Dense stopped queue must trigger global Kẹt xe alert.");
            Assert.True(traffic.IsEdgeJammed(street68m), "Dense stopped queue must mark segment jammed.");
            Assert.Equal(1, traffic.CongestedRoadCount);
        }

        [Fact]
        public void UncappedFleetScalesDynamicallyWithCitySizeAndRunsZeroAllocSteadyState()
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
                buildings.GetSimulationRef(cmd.BuildingId).ResidentCount = 120;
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
                $"DesiredVehicleCount should scale past old 96 cap for a 720-resident + commercial/industrial city, got {ambient.DesiredVehicleCount}");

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
