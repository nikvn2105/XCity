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
        public void MigrantCarEntersFromMapGateParksAtDrivewayThenCurbAndDoesNotBlockTraffic()
        {
            var (_, roads, buildings, lanes, signals, fleet) = CreateRoadTown(withParkingLot: false);
            // Bump residents so 2 cars spawn for the same house: #1 takes Driveway, #2 takes 1.8m Curb shoulder.
            var bIds = new List<EntityId>();
            buildings.CopyIds(bIds);
            for (int i = 0; i < bIds.Count; i++)
                if (buildings.TryGet(bIds[i], out var b) && b.Type == CellType.Residential)
                    buildings.GetSimulationRef(bIds[i]).ResidentCount = 30;
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 2);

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

            // Drive until car #1 parks in the home driveway and car #2 parks along the dedicated 1.8m curb shoulder.
            for (int i = 0; i < 400 && (traffic.DrivewayParkedCount == 0 || traffic.CurbParkedCount == 0); i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
            }
            Assert.True(traffic.DrivewayParkedCount >= 1, "First car should prefer the home driveway when no ParkingLot exists.");
            Assert.True(traffic.CurbParkedCount >= 1, "Second car should park along the 1.8m curb shoulder when driveway is occupied.");

            VehicleAgent parked = default;
            for (int i = 0; i < fleet.Count; i++)
            {
                var v = fleet.GetVehicle(i);
                if (v.Parked && System.MathF.Abs(v.LateralPullOffset) > 1.5f) { parked = v; break; }
            }
            Assert.True(parked.Id.IsValid && parked.Active && parked.Parked);
            var parkedLane = lanes.EdgeLanes[parked.CurrentLane.Index];
            Assert.True(System.MathF.Abs(parked.LateralPullOffset) >= parkedLane.Width * 0.5f + RoadProfile.DefaultParkingShoulder * 0.5f - 0.01f,
                $"Curb-parked car must sit completely outside the driving lane in the 1.8m shoulder, got {parked.LateralPullOffset}");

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
        public void ParkingPriorityPrefersDrivewayBeforeCurbWhenNoParkingLotExists()
        {
            var (_, _, buildings, lanes, signals, fleet) = CreateRoadTown(withParkingLot: false);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 1);

            for (int i = 0; i < 350 && traffic.ParkedVehicleCount == 0; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
            }
            Assert.Equal(1, traffic.DrivewayParkedCount);
            Assert.Equal(0, traffic.CurbParkedCount);
            Assert.Equal(0, traffic.LotParkedCount);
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
