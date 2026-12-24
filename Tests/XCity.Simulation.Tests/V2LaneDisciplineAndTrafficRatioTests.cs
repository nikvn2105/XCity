using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2LaneDisciplineAndTrafficRatioTests
    {
        private static ContinuousHeightmap FlatTerrain(int samples = 129, float spacing = 4f)
        {
            var terrain = new ContinuousHeightmap(samples, spacing);
            for (int i = 0; i < samples * samples; i++) terrain.SetHeight(i, 2f);
            return terrain;
        }

        private static EdgeLane FindLane(LaneGraph graph, EntityId edgeId, bool forward, bool outermost)
        {
            for (int i = 0; i < graph.EdgeLanes.Count; i++)
            {
                var lane = graph.EdgeLanes[i];
                if (lane.EdgeId != edgeId || lane.Forward != forward) continue;
                bool isOuter = !lane.RightAdjacentLane.IsValid;
                if (isOuter == outermost) return lane;
            }
            return null;
        }

        [Fact]
        public void FourLaneAvenueInnerLaneCruisesInnerAndMergesToOuterOnlyOnFinalApproach()
        {
            var terrain = FlatTerrain();
            var roads = new RoadNetworkV2(512f, 16f);
            var n0 = roads.AddNode(new Vec3(40f, 2f, 200f), isMapGate: true);
            var n1 = roads.AddNode(new Vec3(140f, 2f, 200f));
            var n2 = roads.AddNode(new Vec3(240f, 2f, 200f));
            var n3 = roads.AddNode(new Vec3(340f, 2f, 200f));
            var n4 = roads.AddNode(new Vec3(440f, 2f, 200f));

            var e0 = roads.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(40f, 2f, 200f), new Vec3(140f, 2f, 200f)), RoadKind.Avenue);
            var e1 = roads.AddEdge(n1, n2, CubicBezier3D.Line(new Vec3(140f, 2f, 200f), new Vec3(240f, 2f, 200f)), RoadKind.Avenue);
            var e2 = roads.AddEdge(n2, n3, CubicBezier3D.Line(new Vec3(240f, 2f, 200f), new Vec3(340f, 2f, 200f)), RoadKind.Avenue);
            var e3 = roads.AddEdge(n3, n4, CubicBezier3D.Line(new Vec3(340f, 2f, 200f), new Vec3(440f, 2f, 200f)), RoadKind.Avenue);

            var graph = new LaneGraph();
            graph.Build(roads, terrain);

            var startInner = FindLane(graph, e0, forward: true, outermost: false);
            var startOuter = FindLane(graph, e0, forward: true, outermost: true);
            var mid1Inner = FindLane(graph, e1, forward: true, outermost: false);
            var mid1Outer = FindLane(graph, e1, forward: true, outermost: true);
            var mid2Inner = FindLane(graph, e2, forward: true, outermost: false);
            var mid2Outer = FindLane(graph, e2, forward: true, outermost: true);
            var endInner = FindLane(graph, e3, forward: true, outermost: false);
            var endOuter = FindLane(graph, e3, forward: true, outermost: true);

            Assert.NotNull(startInner);
            Assert.NotNull(startOuter);
            Assert.NotNull(endOuter);

            var carPath = new List<LaneId>();
            Assert.True(graph.FindVehiclePath(startInner.Id, endOuter.Id, RoadLaneAgents.Car, carPath, LanePreference.InnerLane));
            Assert.Contains(mid1Inner.Id, carPath);
            Assert.Contains(mid2Inner.Id, carPath);
            Assert.DoesNotContain(mid1Outer.Id, carPath);
            Assert.DoesNotContain(mid2Outer.Id, carPath);
            Assert.Contains(endInner.Id, carPath);
            Assert.Equal(endOuter.Id, carPath[carPath.Count - 1]);

            // Even if a car starts from the outer curb lane on a long corridor, it merges into the inner lane to cruise
            // and only merges back to the outer curb lane on the final approach edge.
            var carFromCurbPath = new List<LaneId>();
            Assert.True(graph.FindVehiclePath(startOuter.Id, endOuter.Id, RoadLaneAgents.Car, carFromCurbPath, LanePreference.InnerLane));
            Assert.Contains(mid1Inner.Id, carFromCurbPath);
            Assert.Contains(mid2Inner.Id, carFromCurbPath);
            Assert.DoesNotContain(mid1Outer.Id, carFromCurbPath);
            Assert.DoesNotContain(mid2Outer.Id, carFromCurbPath);
            Assert.Equal(endOuter.Id, carFromCurbPath[carFromCurbPath.Count - 1]);

            // Motorbikes and buses with OuterLane preference stay in the outer curb lane throughout.
            var bikePath = new List<LaneId>();
            Assert.True(graph.FindVehiclePath(startOuter.Id, endOuter.Id, RoadLaneAgents.Car, bikePath, LanePreference.OuterLane));
            Assert.Contains(mid1Outer.Id, bikePath);
            Assert.Contains(mid2Outer.Id, bikePath);
            Assert.DoesNotContain(mid1Inner.Id, bikePath);
            Assert.DoesNotContain(mid2Inner.Id, bikePath);

            var busPath = new List<LaneId>();
            Assert.True(graph.FindVehiclePath(startOuter.Id, endOuter.Id, RoadLaneAgents.Bus, busPath, LanePreference.OuterLane));
            Assert.Contains(mid1Outer.Id, busPath);
            Assert.Contains(mid2Outer.Id, busPath);
            Assert.DoesNotContain(mid1Inner.Id, busPath);
            Assert.DoesNotContain(mid2Inner.Id, busPath);

            // Verify 0-alloc steady state for FindVehiclePath with InnerLane and OuterLane.
            graph.FindVehiclePath(startInner.Id, endOuter.Id, RoadLaneAgents.Car, carPath, LanePreference.InnerLane);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++)
            {
                graph.FindVehiclePath(startInner.Id, endOuter.Id, RoadLaneAgents.Car, carPath, LanePreference.InnerLane);
                graph.FindVehiclePath(startOuter.Id, endOuter.Id, RoadLaneAgents.Car, bikePath, LanePreference.OuterLane);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, allocated);
        }

        [Fact]
        public void CarOnFourLaneAvenueCruisesInnerThenMergesToOuterOnlyBeforeRightTurn()
        {
            var terrain = FlatTerrain();
            var roads = new RoadNetworkV2(512f, 16f);
            var n0 = roads.AddNode(new Vec3(40f, 2f, 240f), isMapGate: true);
            var n1 = roads.AddNode(new Vec3(140f, 2f, 240f));
            var n2 = roads.AddNode(new Vec3(240f, 2f, 240f));
            var n3 = roads.AddNode(new Vec3(340f, 2f, 240f));
            var nRight = roads.AddNode(new Vec3(340f, 2f, 120f)); // right turn (-Z) when heading +X

            var e0 = roads.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(40f, 2f, 240f), new Vec3(140f, 2f, 240f)), RoadKind.Avenue);
            var e1 = roads.AddEdge(n1, n2, CubicBezier3D.Line(new Vec3(140f, 2f, 240f), new Vec3(240f, 2f, 240f)), RoadKind.Avenue);
            var e2 = roads.AddEdge(n2, n3, CubicBezier3D.Line(new Vec3(240f, 2f, 240f), new Vec3(340f, 2f, 240f)), RoadKind.Avenue);
            var eSide = roads.AddEdge(n3, nRight, CubicBezier3D.Line(new Vec3(340f, 2f, 240f), new Vec3(340f, 2f, 120f)), RoadKind.Street);

            var graph = new LaneGraph();
            graph.Build(roads, terrain);

            var startInner = FindLane(graph, e0, forward: true, outermost: false);
            var midInner = FindLane(graph, e1, forward: true, outermost: false);
            var midOuter = FindLane(graph, e1, forward: true, outermost: true);
            var approachInner = FindLane(graph, e2, forward: true, outermost: false);
            var approachOuter = FindLane(graph, e2, forward: true, outermost: true);
            var sideLane = FindLane(graph, eSide, forward: true, outermost: true);

            Assert.NotNull(startInner);
            Assert.NotNull(approachOuter);
            Assert.NotNull(sideLane);

            var path = new List<LaneId>();
            Assert.True(graph.FindVehiclePath(startInner.Id, sideLane.Id, RoadLaneAgents.Car, path, LanePreference.InnerLane));
            Assert.Contains(midInner.Id, path);
            Assert.DoesNotContain(midOuter.Id, path);
            Assert.Contains(approachInner.Id, path);
            Assert.Contains(approachOuter.Id, path);
            Assert.Equal(sideLane.Id, path[path.Count - 1]);
        }

        [Fact]
        public void SixLaneBoulevardSeparatesInnerMiddleCarsAndOuterMotorbikes()
        {
            var terrain = FlatTerrain();
            var roads = new RoadNetworkV2(512f, 16f);
            var n0 = roads.AddNode(new Vec3(40f, 2f, 200f), isMapGate: true);
            var n1 = roads.AddNode(new Vec3(180f, 2f, 200f));
            var n2 = roads.AddNode(new Vec3(320f, 2f, 200f));
            var n3 = roads.AddNode(new Vec3(460f, 2f, 200f));

            byte sixLaneFlags = RoadProfile.EncodeLaneFlags(0, 6, hasTrees: false);
            var e0 = roads.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(40f, 2f, 200f), new Vec3(180f, 2f, 200f)), RoadKind.Boulevard, laneFlags: sixLaneFlags);
            var e1 = roads.AddEdge(n1, n2, CubicBezier3D.Line(new Vec3(180f, 2f, 200f), new Vec3(320f, 2f, 200f)), RoadKind.Boulevard, laneFlags: sixLaneFlags);
            var e2 = roads.AddEdge(n2, n3, CubicBezier3D.Line(new Vec3(320f, 2f, 200f), new Vec3(460f, 2f, 200f)), RoadKind.Boulevard, laneFlags: sixLaneFlags);

            var graph = new LaneGraph();
            graph.Build(roads, terrain);

            var startOuter = FindLane(graph, e0, forward: true, outermost: true);
            var midOuter = FindLane(graph, e1, forward: true, outermost: true);
            var endOuter = FindLane(graph, e2, forward: true, outermost: true);
            Assert.NotNull(startOuter);
            Assert.NotNull(midOuter);
            Assert.NotNull(endOuter);

            // Find middle/inner lane on e1 (any lane with RightAdjacentLane.IsValid)
            var midInnerLanes = new List<LaneId>();
            for (int i = 0; i < graph.EdgeLanes.Count; i++)
            {
                var l = graph.EdgeLanes[i];
                if (l.EdgeId == e1 && l.Forward && l.RightAdjacentLane.IsValid)
                    midInnerLanes.Add(l.Id);
            }
            Assert.Equal(2, midInnerLanes.Count);

            var carPath = new List<LaneId>();
            Assert.True(graph.FindVehiclePath(startOuter.Id, endOuter.Id, RoadLaneAgents.Car, carPath, LanePreference.InnerLane));
            Assert.DoesNotContain(midOuter.Id, carPath);
            bool usedInnerOrMiddle = false;
            for (int i = 0; i < midInnerLanes.Count; i++)
                if (carPath.Contains(midInnerLanes[i])) usedInnerOrMiddle = true;
            Assert.True(usedInnerOrMiddle, "Car on 6-lane boulevard must cruise in inner or middle lane.");

            var bikePath = new List<LaneId>();
            Assert.True(graph.FindVehiclePath(startOuter.Id, endOuter.Id, RoadLaneAgents.Car, bikePath, LanePreference.OuterLane));
            Assert.Contains(midOuter.Id, bikePath);
        }

        [Fact]
        public void ResidentialDemandKeepsSmallTownMinimumAndGrowsWithoutACap()
        {
            var roads = new RoadNetworkV2(512f, 16f);
            var a = new Vec3(30, 2, 200);
            var b = new Vec3(470, 2, 200);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Avenue);
            var buildings = new BuildingManagerV2(roads, FlatTerrain(), 500000);
            var lanes = new LaneGraph();
            lanes.Build(roads);
            var fleet = new VehicleSimulationV2(roads, lanes, new TrafficSignalSystemV2(roads, lanes));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Apartment, new Vec2(90, 218), 0, 1, out var first));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Apartment, new Vec2(114, 218), 0, 1, out var second));
            Assert.Equal(0, new AmbientTrafficV2(buildings, lanes, fleet).DesiredVehicleCount);
            buildings.GetSimulationRef(first.BuildingId).ResidentCount = 1;
            Assert.Equal(2, new AmbientTrafficV2(buildings, lanes, fleet).DesiredVehicleCount);
            buildings.GetSimulationRef(second.BuildingId).ResidentCount = 1;
            var ambient = new AmbientTrafficV2(buildings, lanes, fleet);
            int previous = 2;
            for (int residents = 2; residents <= 100000; residents++)
            {
                buildings.GetSimulationRef(first.BuildingId).ResidentCount = (ushort)(residents / 2);
                buildings.GetSimulationRef(second.BuildingId).ResidentCount = (ushort)(residents - residents / 2);
                int desired = ambient.DesiredVehicleCount;
                Assert.True(desired >= previous);
                if (residents <= 300) Assert.Equal(Math.Max(4, (residents * 7 + 5) / 10), desired);
                if (residents == 500) Assert.Equal(271, desired);
                if (residents == 505) Assert.Equal(272, desired); // Rounding before scaling would give 273.
                if (residents == 10500) Assert.Equal(1242, desired);
                if (residents == 14200) Assert.Equal(1445, desired);
                if (residents == 100000) Assert.Equal(3834, desired);
                previous = desired;
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(20)]
        [InlineData(700)]
        [InlineData(1200)]
        public void FixedWorkplacesNeverLoseTrafficAsPopulationGrows(int workplaces)
        {
            int previous = AmbientTrafficV2.ComputeLocalDemand(0, 0, workplaces);
            for (int residents = 1; residents <= 100000; residents++)
            {
                int desired = AmbientTrafficV2.ComputeLocalDemand(residents, Math.Min(2, residents), workplaces);
                Assert.True(desired >= previous);
                previous = desired;
            }
            Assert.True(previous > AmbientTrafficV2.ComputeLocalDemand(14200, 2, workplaces));
        }

        [Fact]
        public void CombinedDemandKeepsTheSmallTownFloorAndRoundsOnce()
        {
            Assert.Equal(400, AmbientTrafficV2.ComputeLocalDemand(200, 200, 0));
            Assert.Equal(210, AmbientTrafficV2.ComputeLocalDemand(200, 10, 70));
            Assert.Equal(437, AmbientTrafficV2.ComputeLocalDemand(300, 10, 700));
            Assert.Equal(470, AmbientTrafficV2.ComputeLocalDemand(500, 10, 700));
            Assert.Equal(1339, AmbientTrafficV2.ComputeLocalDemand(10491, 94, 1200));
            Assert.Equal(1528, AmbientTrafficV2.ComputeLocalDemand(14174, 94, 1200));
        }

        [Fact]
        public void HomesAndJobsScaleTogetherAndSpawnSmoothlyFromHighwayGates()
        {
            var terrain = FlatTerrain();
            var roads = new RoadNetworkV2(512f, 16f);
            var gateIn = roads.AddNode(new Vec3(30f, 2f, 200f), isMapGate: true);
            var mid = roads.AddNode(new Vec3(220f, 2f, 200f));
            var gateOut = roads.AddNode(new Vec3(470f, 2f, 200f), isMapGate: true);
            roads.AddEdge(gateIn, mid, CubicBezier3D.Line(new Vec3(30f, 2f, 200f), new Vec3(220f, 2f, 200f)), RoadKind.Avenue);
            roads.AddEdge(mid, gateOut, CubicBezier3D.Line(new Vec3(220f, 2f, 200f), new Vec3(470f, 2f, 200f)), RoadKind.Avenue);

            var zones = new ZoneStripSystem(roads, terrain);
            zones.SyncWithRoadNetwork();
            var buildings = new BuildingManagerV2(roads, terrain, 5000000, zones) { BypassPollutionSeparation = true };

            // Five apartments put this town above the full-demand threshold.
            for (int i = 0; i < 5; i++)
            {
                Assert.True(buildings.TryPlaceManual(BuildingModel.Apartment, new Vec2(90f + i * 24f, 218f), 0f, 1f, out var cmd));
                buildings.GetSimulationRef(cmd.BuildingId).ResidentCount = 100;
            }
            // Add commercial + industrial workplaces.
            int commercialJobs = 0;
            int industrialJobs = 0;
            for (int i = 0; i < 3; i++)
            {
                Assert.True(buildings.TryPlaceManual(BuildingModel.Market, new Vec2(260f + i * 24f, 218f), 0f, 1f, out var cCmd));
                Assert.True(buildings.TryGet(cCmd.BuildingId, out var cB));
                commercialJobs += ServiceCatalog.Jobs(UtilitiesV2.Facts(cB));

                Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(260f + i * 28f, 180f), 0f, 1f, out var iCmd));
                Assert.True(buildings.TryGet(iCmd.BuildingId, out var iB));
                industrialJobs += ServiceCatalog.Jobs(UtilitiesV2.Facts(iB));
            }

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            var ambient = new AmbientTrafficV2(buildings, lanes, fleet);

            int workplaces = commercialJobs / 4 + industrialJobs / 5;
            Assert.Equal((int)Math.Round(Math.Sqrt((350 + workplaces) * 210d)), ambient.DesiredVehicleCount);

            // Start with a short burst so the first arrivals do not fill the gate in one frame.
            signals.Step(0.1f);
            fleet.Step(0.1f);
            ambient.Step(0.1f);
            Assert.InRange(ambient.ActiveVehicleCount, 2, 3);

            // Every newly spawned vehicle must originate from a map-edge highway gate (100% real migration).
            for (int i = 0; i < fleet.Count; i++)
            {
                var v = fleet.GetVehicle(i);
                Assert.False(v.CurrentLane.IsConnector);
                var lane = lanes.EdgeLanes[v.CurrentLane.Index];
                Assert.True(roads.TryGetNode(lane.FromNode, out var fromNode) && fromNode.IsMapGate,
                    "Every migrating vehicle must enter from a real map-edge highway gate.");
            }

            // Subsequent waves continue to fill the fleet after the first burst.
            for (int i = 0; i < 50; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                ambient.Step(0.1f);
            }
            Assert.True(ambient.ActiveVehicleCount >= 25,
                $"Real highway-gate migration should ramp smoothly to >=25 vehicles within 5s, got {ambient.ActiveVehicleCount}");
        }
    }
}
