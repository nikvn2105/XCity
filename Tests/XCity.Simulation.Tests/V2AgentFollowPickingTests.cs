using System;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2AgentFollowPickingTests
    {
        private static (RoadNetworkV2 Roads, LaneGraph Graph, TrafficSignalSystemV2 Signals) BuildStreet()
        {
            var roads = new RoadNetworkV2(512);
            var a = roads.AddNode(new Vec3(40, 0, 120));
            var b = roads.AddNode(new Vec3(240, 0, 120));
            roads.AddEdge(a, b, CubicBezier3D.Line(new Vec3(40, 0, 120), new Vec3(240, 0, 120)), RoadKind.Street);
            var graph = new LaneGraph();
            graph.Build(roads);
            var signals = new TrafficSignalSystemV2(roads, graph);
            return (roads, graph, signals);
        }

        [Fact]
        public void TryPickVehicle_HitsActiveVehiclesAndAllocatesZeroBytes()
        {
            var (roads, graph, signals) = BuildStreet();
            var fleet = new VehicleSimulationV2(roads, graph, signals);
            var lane = graph.EdgeLanes[0].Id;

            var carId = fleet.Spawn(VehicleRole.Car, new[] { lane }, distance: 30f, visualVariant: 0);
            var busId = fleet.Spawn(VehicleRole.Bus, new[] { lane }, distance: 80f, visualVariant: 0);
            Assert.True(carId.IsValid);
            Assert.True(busId.IsValid);

            Assert.True(fleet.SampleVehiclePose(carId, out var carPos, out _, out _));
            Assert.True(fleet.SampleVehiclePose(busId, out var busPos, out _, out _));

            // Overhead camera ray slightly offset from the car should still hit via generous mobile tap radius.
            var camOrigin = new Vec3(carPos.X + 2.8f, 90f, carPos.Z - 40f);
            var aimPoint = new Vec3(carPos.X + 2.8f, carPos.Y + 0.9f, carPos.Z);
            var rayDir = (aimPoint - camOrigin).Normalized;

            // Warmup JIT before measuring allocations.
            Assert.True(fleet.TryPickVehicle(camOrigin, rayDir, 450f, out var pickedWarmup, out _, out _));
            Assert.Equal(carId, pickedWarmup);

            long before = GC.GetAllocatedBytesForCurrentThread();
            bool hit = fleet.TryPickVehicle(camOrigin, rayDir, 450f, out var pickedId, out float score, out float rayDist);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.True(hit);
            Assert.Equal(carId, pickedId);
            Assert.InRange(score, 0f, 1f);
            Assert.True(rayDist > 0f);
            Assert.Equal(0, allocated);

            // Aiming at the bus picks the bus rather than the car.
            var busOrigin = new Vec3(busPos.X, 40f, busPos.Z - 20f);
            var busDir = (new Vec3(busPos.X, busPos.Y + 1.35f, busPos.Z) - busOrigin).Normalized;
            Assert.True(fleet.TryPickVehicle(busOrigin, busDir, 450f, out var pickedBus, out _, out _));
            Assert.Equal(busId, pickedBus);

            // Ray pointing away from all vehicles returns false.
            Assert.False(fleet.TryPickVehicle(camOrigin, new Vec3(0f, 1f, 0f), 450f, out _, out _, out _));

            // Despawning removes the vehicle from picking.
            Assert.True(fleet.Despawn(carId));
            Assert.False(fleet.TryPickVehicle(camOrigin, rayDir, 450f, out _, out _, out _));
        }

        [Fact]
        public void TryPickCitizen_HitsWalkingPedestrianAndStopsAfterDespawn_ZeroAlloc()
        {
            var (_, graph, signals) = BuildStreet();
            var citizens = new CitizenSimulationV2(graph, signals);

            SidewalkEdge walkEdge = null;
            foreach (var edge in graph.Sidewalks.Edges)
            {
                if (!edge.IsCrosswalk && !edge.IsFillet && edge.Length >= 8f)
                {
                    walkEdge = edge;
                    break;
                }
            }
            Assert.NotNull(walkEdge);

            var citizenId = citizens.Spawn(walkEdge.From, walkEdge.To, archetype: 3);
            Assert.True(citizenId.IsValid);
            citizens.Step(2.0f);

            Assert.True(citizens.SampleCitizenPose(citizenId, out var pos, out _, out float phase));
            Assert.True(phase > 0f);

            var camOrigin = new Vec3(pos.X, 25f, pos.Z - 18f);
            var aimPoint = new Vec3(pos.X + 0.6f, pos.Y + 1.05f, pos.Z);
            var rayDir = (aimPoint - camOrigin).Normalized;

            // Warmup JIT.
            Assert.True(citizens.TryPickCitizen(camOrigin, rayDir, 300f, out var warmupId, out _, out _));
            Assert.Equal(citizenId, warmupId);

            long before = GC.GetAllocatedBytesForCurrentThread();
            bool hit = citizens.TryPickCitizen(camOrigin, rayDir, 300f, out var pickedId, out float score, out float rayDist);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.True(hit);
            Assert.Equal(citizenId, pickedId);
            Assert.InRange(score, 0f, 1f);
            Assert.True(rayDist > 0f);
            Assert.Equal(0, allocated);

            // Graceful handling when citizen despawns / is removed.
            Assert.True(citizens.Remove(citizenId));
            Assert.False(citizens.SampleCitizenPose(citizenId, out _, out _, out _));
            Assert.False(citizens.TryPickCitizen(camOrigin, rayDir, 300f, out _, out _, out _));
        }

        [Fact]
        public void UiText_FollowLabelsArePopulatedForVehiclesAndPedestrians()
        {
            Assert.False(string.IsNullOrWhiteSpace(UiText.FollowFirstPerson));
            Assert.False(string.IsNullOrWhiteSpace(UiText.FollowOutsideView));
            Assert.False(string.IsNullOrWhiteSpace(UiText.StopFollowing));
            Assert.False(string.IsNullOrWhiteSpace(UiText.FollowPedestrian));

            Assert.NotEqual(
                UiText.FollowVehicleLabel(VehicleRole.Car, 0),
                UiText.FollowVehicleLabel(VehicleRole.Car, (byte)VehicleScaleCatalog.ResidentScooterVariantStart));
            Assert.False(string.IsNullOrWhiteSpace(UiText.FollowVehicleLabel(VehicleRole.Bus, 0)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.FollowVehicleLabel(VehicleRole.Freight, 0)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.FollowVehicleLabel(VehicleRole.Freight, 1)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.FollowVehicleLabel(VehicleRole.Garbage, 0)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.FollowVehicleLabel(VehicleRole.Emergency, (byte)EmergencyServiceV2.Fire)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.FollowVehicleLabel(VehicleRole.Emergency, (byte)EmergencyServiceV2.Medical)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.FollowVehicleLabel(VehicleRole.Emergency, (byte)EmergencyServiceV2.Police)));
        }
    }
}
