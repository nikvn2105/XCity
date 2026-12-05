using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2AmbientTrafficTests
    {
        private static (ContinuousHeightmap terrain, RoadNetworkV2 roads, BuildingManagerV2 buildings, LaneGraph lanes,
            TrafficSignalSystemV2 signals, VehicleSimulationV2 fleet) CreateRoadTown(bool withParkingLot)
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 2f);
            var roads = new RoadNetworkV2(512f, 16f);
            var gate = roads.AddNode(new Vec3(40, 2, 120), isMapGate: true);
            var mid = roads.AddNode(new Vec3(140, 2, 120));
            var end = roads.AddNode(new Vec3(260, 2, 120));
            roads.AddEdge(gate, mid, CubicBezier3D.Line(new Vec3(40, 2, 120), new Vec3(140, 2, 120)), RoadKind.Street);
            roads.AddEdge(mid, end, CubicBezier3D.Line(new Vec3(140, 2, 120), new Vec3(260, 2, 120)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, terrain);
            zones.SyncWithRoadNetwork();
            var buildings = new BuildingManagerV2(roads, terrain, 200000, zones);

            Assert.True(buildings.TryPlaceManual(BuildingModel.RowHouse, new Vec2(190, 134), 0, 1, out var homeCmd));
            buildings.GetSimulationRef(homeCmd.BuildingId).ResidentCount = 18;
            Assert.True(buildings.TryPlaceManual(BuildingModel.Market, new Vec2(230, 134), 0, 1, out _));
            if (withParkingLot)
                Assert.True(buildings.TryPlaceManual(BuildingModel.ParkingLot, new Vec2(170, 134), 0, 1, out _));

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            return (terrain, roads, buildings, lanes, signals, fleet);
        }

        [Fact]
        public void MigrantCarEntersFromMapGateParksAtCurbAndDoesNotBlockTraffic()
        {
            var (_, roads, buildings, lanes, signals, fleet) = CreateRoadTown(withParkingLot: false);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 1);

            // Step until the first migrating car spawns at the map gate.
            for (int i = 0; i < 20 && traffic.ActiveVehicleCount == 0; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
            }
            Assert.True(traffic.ActiveVehicleCount >= 1);
            var firstAgent = fleet.GetVehicle(0);
            Assert.False(firstAgent.CurrentLane.IsConnector);
            var startLane = lanes.EdgeLanes[firstAgent.CurrentLane.Index];
            Assert.True(roads.TryGetNode(startLane.FromNode, out var fromNode) && fromNode.IsMapGate,
                "Migrating starter vehicle should spawn at the map-edge gate.");

            // Drive until the car arrives at the home and parks along the curb.
            for (int i = 0; i < 300 && traffic.CurbParkedCount == 0; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
            }
            Assert.True(traffic.CurbParkedCount >= 1, "Car should park along the curb in front of the house.");
            Assert.True(fleet.TryGetVehicle(firstAgent.Id, out var parked));
            Assert.True(parked.Active && parked.Parked);
            Assert.True(parked.LateralPullOffset > 0.5f);

            // Spawn another moving car on the exact same lane and verify it passes the curb-parked car freely.
            var passer = fleet.Spawn(VehicleRole.Car, new[] { parked.CurrentLane }, 1f);
            Assert.True(passer.IsValid);
            for (int i = 0; i < 250; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
            }
            Assert.True(fleet.TryGetVehicle(passer, out var passerState));
            Assert.False(passerState.Active, "Moving vehicle should pass curb-parked car and finish its route.");
        }

        [Fact]
        public void ArrivingCarPrefersNearbyParkingLotOverCurb()
        {
            var (_, _, buildings, lanes, signals, fleet) = CreateRoadTown(withParkingLot: true);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 2);

            for (int i = 0; i < 350 && traffic.LotParkedCount == 0; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
            }
            Assert.True(traffic.LotParkedCount >= 1, "Car should prefer parking inside a nearby ParkingLot.");
        }

        [Fact]
        public void ArrivingCarNeverVanishesInCityWhenAllCurbSlotsAreFull()
        {
            var (_, _, buildings, lanes, signals, fleet) = CreateRoadTown(withParkingLot: false);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 1);

            // Spawn the migrant car first, then occupy every curb slot on the map.
            for (int i = 0; i < 20 && traffic.ActiveVehicleCount == 0; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
            }
            Assert.Equal(1, traffic.ActiveVehicleCount);
            var carId = fleet.GetVehicle(0).Id;
            for (int s = 0; s < fleet.ParkingSlots.Count; s++)
                fleet.TryReserveParkingSlot(carId, s);

            // Run well past arrival: car must NOT vanish mid-city; it must stay parked in its home driveway.
            for (int i = 0; i < 300; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
            }
            Assert.Equal(1, traffic.ActiveVehicleCount);
            Assert.True(fleet.TryGetVehicle(carId, out var state));
            Assert.True(state.Active && state.Parked, "Car must park in home driveway instead of vanishing in the street.");
        }
    }
}
