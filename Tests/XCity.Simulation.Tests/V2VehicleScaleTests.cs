using System;
using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class V2VehicleScaleTests
    {
        [Fact]
        public void AllFourteenRoadVehiclesFitInsideStandardThreeMetreLane()
        {
            VehicleModelKind[] roadKinds =
            {
                VehicleModelKind.Scooter,
                VehicleModelKind.Sedan,
                VehicleModelKind.Police,
                VehicleModelKind.Suv,
                VehicleModelKind.Pickup,
                VehicleModelKind.DeliveryVan,
                VehicleModelKind.Ambulance,
                VehicleModelKind.BoxTruck,
                VehicleModelKind.DumpTruck,
                VehicleModelKind.GarbageTruck,
                VehicleModelKind.FireTruck,
                VehicleModelKind.Bus,
                VehicleModelKind.TankerSemi,
                VehicleModelKind.ContainerSemi
            };

            Assert.Equal(VehicleScaleCatalog.RoadVehicleCount, roadKinds.Length);

            for (int i = 0; i < roadKinds.Length; i++)
            {
                VehicleDimensions dim = VehicleScaleCatalog.Get(roadKinds[i]);
                Assert.True(dim.Width > 0f && dim.Width < VehicleScaleCatalog.StandardLaneWidth,
                    $"{roadKinds[i]} width {dim.Width}m must be strictly inside {VehicleScaleCatalog.StandardLaneWidth}m lane.");
                Assert.True(dim.Width <= 2.55f,
                    $"{roadKinds[i]} width {dim.Width}m must not exceed 2.55m legal road width.");
                Assert.True(dim.Length >= 2.0f && dim.Length <= 15.8f,
                    $"{roadKinds[i]} length {dim.Length}m out of expected 1:1 range.");
                Assert.True(dim.Height >= 1.48f && dim.Height <= 3.95f,
                    $"{roadKinds[i]} height {dim.Height}m out of expected 1:1 range.");
            }
        }

        [Theory]
        [InlineData(VehicleModelKind.Scooter, 2.00f, 0.75f, 1.55f)]
        [InlineData(VehicleModelKind.Underbone, 1.95f, 0.72f, 1.48f)]
        [InlineData(VehicleModelKind.UrbanScooter, 2.05f, 0.76f, 1.56f)]
        [InlineData(VehicleModelKind.DeliveryScooter, 2.05f, 0.78f, 1.56f)]
        [InlineData(VehicleModelKind.SportMotorcycle, 2.15f, 0.80f, 1.52f)]
        [InlineData(VehicleModelKind.Sedan, 4.60f, 1.82f, 1.48f)]
        [InlineData(VehicleModelKind.Police, 4.70f, 1.85f, 1.62f)]
        [InlineData(VehicleModelKind.Suv, 4.85f, 1.90f, 1.78f)]
        [InlineData(VehicleModelKind.Pickup, 5.35f, 1.90f, 1.85f)]
        [InlineData(VehicleModelKind.DeliveryVan, 5.50f, 2.00f, 2.40f)]
        [InlineData(VehicleModelKind.Ambulance, 5.90f, 2.05f, 2.55f)]
        [InlineData(VehicleModelKind.BoxTruck, 7.50f, 2.35f, 2.95f)]
        [InlineData(VehicleModelKind.DumpTruck, 8.20f, 2.50f, 3.10f)]
        [InlineData(VehicleModelKind.GarbageTruck, 8.50f, 2.50f, 3.20f)]
        [InlineData(VehicleModelKind.FireTruck, 9.20f, 2.50f, 3.30f)]
        [InlineData(VehicleModelKind.Bus, 11.50f, 2.55f, 3.20f)]
        [InlineData(VehicleModelKind.TankerSemi, 13.50f, 2.55f, 3.55f)]
        [InlineData(VehicleModelKind.ContainerSemi, 15.80f, 2.55f, 3.95f)]
        [InlineData(VehicleModelKind.Forklift, 2.60f, 1.15f, 2.10f)]
        [InlineData(VehicleModelKind.Helicopter, 11.50f, 2.40f, 3.40f)]
        [InlineData(VehicleModelKind.Hatchback, 4.05f, 1.74f, 1.48f)]
        [InlineData(VehicleModelKind.Mpv, 4.75f, 1.85f, 1.72f)]
        [InlineData(VehicleModelKind.Taxi, 4.60f, 1.82f, 1.54f)]
        [InlineData(VehicleModelKind.TouringSedan, 4.65f, 1.82f, 1.46f)]
        [InlineData(VehicleModelKind.Crossover, 4.85f, 1.92f, 1.78f)]
        [InlineData(VehicleModelKind.Bicycle, 1.75f, 0.60f, 1.45f)]
        [InlineData(VehicleModelKind.IntercityCoach, 12.20f, 2.55f, 3.60f)]
        [InlineData(VehicleModelKind.ConcreteMixer, 8.60f, 2.50f, 3.45f)]
        [InlineData(VehicleModelKind.MaintenanceTruck, 7.20f, 2.35f, 2.85f)]
        [InlineData(VehicleModelKind.ElectricBus, 11.80f, 2.55f, 3.25f)]
        public void CatalogMatchesApprovedOneToOneDimensions(
            VehicleModelKind kind, float length, float width, float height)
        {
            VehicleDimensions dim = VehicleScaleCatalog.Get(kind);
            Assert.Equal(length, dim.Length, 3);
            Assert.Equal(width, dim.Width, 3);
            Assert.Equal(height, dim.Height, 3);
        }

        [Fact]
        public void NonUniformScaleKeepsBusAndContainerSemiInsideThreeMetreLane()
        {
            // Bus authored mesh is ~1.05 wide x 1.15 high x 2.81 long.
            VehicleDimensions bus = VehicleScaleCatalog.Get(VehicleModelKind.Bus);
            VehicleScaleCatalog.ComputeNonUniformScale(
                bus.Width, bus.Height, bus.Length,
                1.05f, 1.15f, 2.81f,
                out float busSx, out float busSy, out float busSz);
            Assert.Equal(bus.Width, 1.05f * busSx, 3);
            Assert.Equal(bus.Height, 1.15f * busSy, 3);
            Assert.Equal(bus.Length, 2.81f * busSz, 3);
            Assert.True(1.05f * busSx < VehicleScaleCatalog.StandardLaneWidth);
            // Uniform scale by length would have bloated width to 1.05 * (11.5 / 2.81) = 4.30m > 3m!
            Assert.True(busSx < busSz);

            // ContainerSemi authored mesh is ~0.88 wide x 1.14 high x 3.28 long.
            VehicleDimensions semi = VehicleScaleCatalog.Get(VehicleModelKind.ContainerSemi);
            VehicleScaleCatalog.ComputeNonUniformScale(
                semi.Width, semi.Height, semi.Length,
                0.88f, 1.14f, 3.28f,
                out float semiSx, out float semiSy, out float semiSz);
            Assert.Equal(semi.Width, 0.88f * semiSx, 3);
            Assert.Equal(semi.Height, 1.14f * semiSy, 3);
            Assert.Equal(semi.Length, 3.28f * semiSz, 3);
            Assert.True(0.88f * semiSx < VehicleScaleCatalog.StandardLaneWidth);
        }

        [Fact]
        public void SimulationAssignsMatchingOneToOneVehicleLengthsByRoleAndVariant()
        {
            Assert.Equal(4.60f, VehicleSimulationV2.VehicleLength(VehicleRole.Car, 0), 3);
            Assert.Equal(4.60f, VehicleSimulationV2.VehicleLength(VehicleRole.OutsideTraffic, 2), 3);
            Assert.Equal(11.50f, VehicleSimulationV2.VehicleLength(VehicleRole.Bus, 0), 3);
            Assert.Equal(8.50f, VehicleSimulationV2.VehicleLength(VehicleRole.Garbage, 0), 3);
            Assert.Equal(7.50f, VehicleSimulationV2.VehicleLength(VehicleRole.Freight, 0), 3);
            Assert.Equal(15.80f, VehicleSimulationV2.VehicleLength(VehicleRole.Freight, 1), 3);
            Assert.Equal(9.20f, VehicleSimulationV2.VehicleLength(VehicleRole.Emergency, (byte)EmergencyServiceV2.Fire), 3);
            Assert.Equal(5.90f, VehicleSimulationV2.VehicleLength(VehicleRole.Emergency, (byte)EmergencyServiceV2.Medical), 3);
            Assert.Equal(4.70f, VehicleSimulationV2.VehicleLength(VehicleRole.Emergency, (byte)EmergencyServiceV2.Police), 3);
        }

        [Fact]
        public void MixedOneToOneFleetMaintainsSafeFollowingGapWithoutRearEnding()
        {
            var network = new RoadNetworkV2();
            var a = network.AddNode(new Vec3(100, 0, 100));
            var b = network.AddNode(new Vec3(360, 0, 100));
            network.AddEdge(a, b, CubicBezier3D.Line(new Vec3(100, 0, 100), new Vec3(360, 0, 100)), RoadKind.Avenue);

            var graph = new LaneGraph();
            graph.Build(network);
            var signals = new TrafficSignalSystemV2(network, graph, 8);
            var sim = new VehicleSimulationV2(network, graph, signals);

            EdgeLane lane = default;
            bool found = false;
            for (int i = 0; i < graph.EdgeLanes.Count; i++)
            {
                var candidate = graph.EdgeLanes[i];
                if (candidate.Forward && (candidate.AllowedAgents & (RoadLaneAgents.Car | RoadLaneAgents.Bus | RoadLaneAgents.Freight | RoadLaneAgents.Service)) ==
                    (RoadLaneAgents.Car | RoadLaneAgents.Bus | RoadLaneAgents.Freight | RoadLaneAgents.Service))
                {
                    lane = candidate;
                    found = true;
                    break;
                }
            }
            Assert.True(found);

            // Spawn a convoy: ContainerSemi (15.8m) -> Bus (11.5m) -> FireTruck (9.2m) -> Car (4.6m) stopping ahead.
            var carId = sim.Spawn(VehicleRole.Car, new[] { lane.Id }, 90f, 0, 140f);
            var fireId = sim.Spawn(VehicleRole.Emergency, new[] { lane.Id }, 74f, (byte)EmergencyServiceV2.Fire);
            var busId = sim.Spawn(VehicleRole.Bus, new[] { lane.Id }, 52f, 0);
            var semiId = sim.Spawn(VehicleRole.Freight, new[] { lane.Id }, 24f, 1);

            Assert.True(carId.IsValid);
            Assert.True(fireId.IsValid);
            Assert.True(busId.IsValid);
            Assert.True(semiId.IsValid);

            Assert.True(sim.TryGetVehicle(carId, out var car));
            Assert.True(sim.TryGetVehicle(fireId, out var fire));
            Assert.True(sim.TryGetVehicle(busId, out var bus));
            Assert.True(sim.TryGetVehicle(semiId, out var semi));

            Assert.Equal(4.60f, car.Length, 3);
            Assert.Equal(9.20f, fire.Length, 3);
            Assert.Equal(11.50f, bus.Length, 3);
            Assert.Equal(15.80f, semi.Length, 3);

            EntityId[] convoy = { semiId, busId, fireId, carId };
            for (int step = 0; step < 240; step++)
            {
                sim.Step(0.1f);
                for (int i = 0; i < convoy.Length - 1; i++)
                {
                    Assert.True(sim.TryGetVehicle(convoy[i], out var follower));
                    Assert.True(sim.TryGetVehicle(convoy[i + 1], out var leader));
                    if (!leader.Active || !follower.Active) continue;
                    float bumperGap = (leader.Distance - follower.Distance) - (leader.Length + follower.Length) * 0.5f;
                    Assert.True(bumperGap >= 0.95f,
                        $"Step {step}: bumper gap between {follower.Role} ({follower.Length}m) and {leader.Role} ({leader.Length}m) collapsed to {bumperGap:F3}m.");
                }
            }
        }
        [Fact]
        public void ResidentVehicleVariantTableHasRoughlyHalfScootersWithTwoMetreLength()
        {
            int scooterCount = 0;
            float expectedScooterLength = VehicleScaleCatalog.Get(VehicleModelKind.Scooter).Length;
            float expectedBicycleLength = VehicleScaleCatalog.Get(VehicleModelKind.Bicycle).Length;
            Assert.Equal(2.00f, expectedScooterLength, 3);
            Assert.Equal(1.75f, expectedBicycleLength, 3);

            for (byte v = 0; v < VehicleScaleCatalog.ResidentVariantCount; v++)
            {
                bool isScooter = VehicleScaleCatalog.IsResidentScooterVariant(v);
                bool isBicycle = VehicleScaleCatalog.IsResidentBicycleVariant(v);
                float simLength = VehicleSimulationV2.VehicleLength(VehicleRole.Car, v);
                if (isBicycle)
                {
                    scooterCount++;
                    Assert.Equal(expectedBicycleLength, simLength, 3);
                }
                else if (isScooter)
                {
                    scooterCount++;
                    Assert.Equal(expectedScooterLength, simLength, 3);
                }
                else
                {
                    Assert.True(simLength >= 4.60f,
                        $"Non-scooter resident variant {v} expected >= 4.60m, got {simLength}m.");
                }
            }

            float scooterRatio = (float)scooterCount / VehicleScaleCatalog.ResidentVariantCount;
            Assert.InRange(scooterRatio, 0.45f, 0.55f);
        }

        [Fact]
        public void ScooterConvoySimulatesWithTwoMetreLengthAndSmoothCloseSpacing()
        {
            var network = new RoadNetworkV2();
            var a = network.AddNode(new Vec3(100, 0, 100));
            var b = network.AddNode(new Vec3(300, 0, 100));
            network.AddEdge(a, b, CubicBezier3D.Line(new Vec3(100, 0, 100), new Vec3(300, 0, 100)), RoadKind.Street);

            var graph = new LaneGraph();
            graph.Build(network);
            var signals = new TrafficSignalSystemV2(network, graph, 8);
            var sim = new VehicleSimulationV2(network, graph, signals);

            EdgeLane lane = default;
            for (int i = 0; i < graph.EdgeLanes.Count; i++)
            {
                if (graph.EdgeLanes[i].Forward && (graph.EdgeLanes[i].AllowedAgents & RoadLaneAgents.Car) != 0)
                {
                    lane = graph.EdgeLanes[i];
                    break;
                }
            }
            Assert.True(lane.Id.IsValid);

            // Spawn 3 Vietnamese urban scooters (variants 8, 9, 10) closely spaced on the same lane.
            var s0 = sim.Spawn(VehicleRole.Car, new[] { lane.Id }, 60f, 8, 120f);
            var s1 = sim.Spawn(VehicleRole.Car, new[] { lane.Id }, 55f, 9, 120f);
            var s2 = sim.Spawn(VehicleRole.Car, new[] { lane.Id }, 50f, 10, 120f);

            Assert.True(s0.IsValid && s1.IsValid && s2.IsValid);
            Assert.True(sim.TryGetVehicle(s0, out var a0));
            Assert.True(sim.TryGetVehicle(s1, out var a1));
            Assert.True(sim.TryGetVehicle(s2, out var a2));
            Assert.Equal(2.00f, a0.Length, 3);
            Assert.Equal(2.00f, a1.Length, 3);
            Assert.Equal(2.00f, a2.Length, 3);

            for (int step = 0; step < 120; step++)
            {
                sim.Step(0.1f);
                Assert.True(sim.TryGetVehicle(s0, out a0));
                Assert.True(sim.TryGetVehicle(s1, out a1));
                Assert.True(sim.TryGetVehicle(s2, out a2));
                if (a0.Active && a1.Active)
                    Assert.True((a0.Distance - a1.Distance) - 2.00f >= 0.95f);
                if (a1.Active && a2.Active)
                    Assert.True((a1.Distance - a2.Distance) - 2.00f >= 0.95f);
            }
        }
    }
}

