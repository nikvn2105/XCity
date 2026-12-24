using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2AmbientTrafficTests
    {
        private static (ContinuousHeightmap terrain, RoadNetworkV2 roads, BuildingManagerV2 buildings, LaneGraph lanes,
            TrafficSignalSystemV2 signals, VehicleSimulationV2 fleet) CreateRoadTown(bool withParkingLot, RoadKind lastStreet = RoadKind.Street)
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 2f);
            var roads = new RoadNetworkV2(512f, 16f);
            var gate = roads.AddNode(new Vec3(40, 2, 120), isMapGate: true);
            var mid = roads.AddNode(new Vec3(140, 2, 120));
            var end = roads.AddNode(new Vec3(260, 2, 120));
            roads.AddEdge(gate, mid, CubicBezier3D.Line(new Vec3(40, 2, 120), new Vec3(140, 2, 120)), RoadKind.Street);
            roads.AddEdge(mid, end, CubicBezier3D.Line(new Vec3(140, 2, 120), new Vec3(260, 2, 120)), lastStreet);

            var zones = new ZoneStripSystem(roads, terrain);
            zones.SyncWithRoadNetwork();
            var buildings = new BuildingManagerV2(roads, terrain, 200000, zones);

            Assert.True(buildings.TryPlaceManual(BuildingModel.RowHouse, new Vec2(lastStreet == RoadKind.OneWay ? 100 : 190, 134), 0, 1, out var homeCmd));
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
        public void FullMarketWithoutReturnRouteKeepsTheResidentOffTheStreetAndOutOfView()
        {
            var (_, _, buildings, lanes, signals, fleet) = CreateRoadTown(false, RoadKind.OneWay);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 1);
            traffic.Step(.1f);
            var car = fleet.GetVehicle(0).Id;
            for (int i = 0; i < fleet.ParkingSlots.Count; i++)
                Assert.True(fleet.TryReserveParkingSlot(car, i));

            bool leftHome = false;
            for (int i = 0; i < 1000; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                traffic.Step(.1f);
                leftHome |= traffic.CommutingVehicleCount > 0;
                Assert.True(fleet.TryGetVehicle(car, out var state));
                if (!leftHome || !state.Parked) continue;
                Assert.True(state.ConcealedInParking, $"step {i}, driveway {traffic.DrivewayParkedCount}, curb {traffic.CurbParkedCount}, lot {traffic.LotParkedCount}, lane {state.CurrentLane}, travelled {state.Travelled}");
                return;
            }
            Assert.Fail("The resident never parked at the full market.");
        }

        [Fact]
        public void EveningRushShortensTheSameShoppingStopExactlyOnce()
        {
            static int ShoppingSteps(float hour)
            {
                var (_, _, buildings, lanes, signals, fleet) = CreateRoadTown(withParkingLot: false);
                var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 1) { TimeOfDayHours = 12f };
                int steps = 0;
                for (int i = 0; i < 4000; i++)
                {
                    signals.Step(.1f);
                    fleet.Step(.1f);
                    // Both runs depart home at noon with the same seed. Change the hour before arrival.
                    if (traffic.CommutingVehicleCount > 0) traffic.TimeOfDayHours = hour;
                    traffic.Step(.1f);
                    if (traffic.CurbParkedCount > 0) steps++;
                    else if (steps > 0) return steps;
                }
                Assert.Fail("Resident did not finish a curbside visit to the market.");
                return 0;
            }

            float expected = ShoppingSteps(12f) * DayRhythmV2.Sample(18f).DestinationDwellMultiplier;
            Assert.InRange((float)ShoppingSteps(18f), expected - 1f, expected + 1f);
        }

        [Fact]
        public void FullCurbKeepsOneVisibleDrivewayCarAndConcealsOverflowUntilDeparture()
        {
            var (_, _, buildings, lanes, signals, fleet) = CreateRoadTown(withParkingLot: false);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 2);
            traffic.Step(.1f);
            var first = fleet.GetVehicle(0).Id;
            for (int i = 0; i < fleet.ParkingSlots.Count; i++)
                Assert.True(fleet.TryReserveParkingSlot(first, i));

            for (int i = 0; i < 400 && traffic.ParkedVehicleCount < 2; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                traffic.Step(.1f);
            }
            Assert.Equal(2, traffic.ParkedVehicleCount);
            Assert.Equal(1, traffic.DrivewayParkedCount);
            Assert.NotEqual(fleet.GetVehicle(0).ConcealedInParking, fleet.GetVehicle(1).ConcealedInParking);
            var hidden = fleet.GetVehicle(fleet.GetVehicle(0).ConcealedInParking ? 0 : 1).Id;
            for (int i = 0; i < 400; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                traffic.Step(.1f);
                Assert.True(fleet.TryGetVehicle(hidden, out var vehicle));
                if (vehicle.Parked) continue;
                Assert.False(vehicle.ConcealedInParking);
                return;
            }
            Assert.Fail("Overflow resident never left the house.");
        }

        [Fact]
        public void ResidentMarketVisitLastsMinutesAndReturnHomeLastsHours()
        {
            var (_, _, buildings, lanes, signals, fleet) = CreateRoadTown(withParkingLot: false);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 1) { TimeOfDayHours = 12f };
            int stops = 0, parkedSteps = 0;
            for (int step = 0; step < 8000; step++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                traffic.Step(.1f);
                if (fleet.Count > 0 && fleet.GetVehicle(0).Parked)
                {
                    if (parkedSteps++ == 0) stops++;
                    if (stops == 3 && parkedSteps == 2400) return;
                }
                else if (parkedSteps > 0)
                {
                    if (stops == 1) Assert.InRange(parkedSteps, 149, 251);
                    if (stops == 2) Assert.InRange(parkedSteps, 300, 1800);
                    Assert.True(stops < 3, "Resident departed home before four game hours.");
                    parkedSteps = 0;
                }
            }
            Assert.Fail($"Expected a return home after shopping, observed {stops} stops.");
        }

        [Fact]
        public void SavingDuringParkingRestoresTownWithoutOrphanedVehicleReservations()
        {
            var (_, _, buildings, lanes, signals, fleet) = CreateRoadTown(withParkingLot: false);
            var economy = new CityEconomyV2(buildings);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 2);
            for (int i = 0; i < 400 && traffic.HomeCurbParkedCount == 0; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                traffic.Step(.1f);
            }
            Assert.Equal(1, traffic.HomeCurbParkedCount);
            var snapshot = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var town));
            var restoredSignals = new TrafficSignalSystemV2(town.Roads, town.Lanes);
            var restoredFleet = new VehicleSimulationV2(town.Roads, town.Lanes, restoredSignals);
            var restored = new AmbientTrafficV2(town.Buildings, town.Lanes, restoredFleet, maxVehicles: 2);
            Assert.Equal(0, restored.ParkedVehicleCount);
            restored.Step(.1f);
            Assert.Equal(1, restored.ActiveVehicleCount);
            for (int i = 0; i < 400 && restored.HomeCurbParkedCount == 0; i++)
            {
                restoredSignals.Step(.1f);
                restoredFleet.Step(.1f);
                restored.Step(.1f);
            }
            Assert.Equal(1, restored.HomeCurbParkedCount);
            Assert.Equal(1, restored.DrivewayParkedCount);
        }

        [Fact]
        public void GatePresentationSignalsPreserveVehicleAndLaneWithoutExtendingTheGraph()
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            var roads = new RoadNetworkV2(512f);
            var start = new Vec3(2, 2, 220);
            var end = new Vec3(510, 2, 220);
            var entry = roads.AddNode(start, isMapGate: true);
            var exit = roads.AddNode(end, isMapGate: true);
            var edge = roads.AddEdge(entry, exit, CubicBezier3D.Line(start, end), RoadKind.Highway);
            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);

            EdgeLane lane = null;
            foreach (var candidate in lanes.EdgeLanes)
                if (candidate.FromNode == entry && candidate.ToNode == exit) { lane = candidate; break; }
            Assert.NotNull(lane);
            EntityId entered = default, exited = default;
            fleet.EnteredGate += (agent, sampled) =>
            {
                Assert.Same(lane, sampled);
                entered = agent.Id;
            };
            fleet.ExitedGate += (agent, sampled) =>
            {
                Assert.Same(lane, sampled);
                Assert.True(agent.Active);
                exited = agent.Id;
            };
            var id = fleet.Spawn(VehicleRole.OutsideTraffic, new[] { lane.Id }, lane.Length - 20);
            Assert.True(id.IsValid);
            Assert.Equal(id, entered);
            for (int i = 0; i < 150 && !exited.IsValid; i++) { signals.Step(.1f); fleet.Step(.1f); }
            Assert.Equal(id, exited);
            Assert.True(fleet.TryGetVehicle(id, out var completed));
            Assert.False(completed.Active);
            Assert.True(roads.TryGetEdge(edge, out _));
        }

        [Fact]
        public void GarageUsesMetricFootprintAndChargesItsCatalogPrice()
        {
            var (_, _, buildings, _, _, _) = CreateRoadTown(withParkingLot: false);
            int before = buildings.Money;
            Assert.True(buildings.TryPlaceManual(BuildingModel.ParkingGarage, new Vec2(100, 141), 0, 1, out var receipt));
            Assert.True(buildings.TryGet(receipt.BuildingId, out var garage));
            Assert.True(garage.Access.IsValid);
            Assert.Equal(32f, garage.Width);
            Assert.Equal(20f, garage.Depth);
            Assert.Equal(17f, garage.Height);
            Assert.Equal(2400, before - buildings.Money);
            Assert.Equal(24, BuildingCatalog.ServiceUpkeep(garage.Model));
            Assert.Equal(1000, BuildingCatalog.UnlockPopulation(garage.Model));
            Assert.Equal(60, CityBuildRules.ParkingGarageCapacity);

            var facts = new BuildingFacts { Model = garage.Model, Type = garage.Type, Level = 1, LotWidth = 8, LotDepth = 5 };
            Assert.Equal(8, ServiceCatalog.Jobs(facts));
            Assert.InRange(UtilityCatalog.PowerDemandKw(facts, 12), 10, 50);
            Assert.InRange(UtilityCatalog.WaterDemandM3h(facts, 12), 1, 4);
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
                $"Curb-parked car must sit completely outside the driving lane in the parking shoulder, got {parked.LateralPullOffset}");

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
        public void MunicipalParkingChargesWhenACustomerFinishesParking()
        {
            var (_, _, buildings, lanes, signals, fleet) = CreateRoadTown(withParkingLot: true);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 4);
            var economy = new CityEconomyV2(buildings);
            traffic.MunicipalParkingVisit += economy.RecordMunicipalParkingVisit;
            for (int i = 0; i < 1500 && economy.PendingParkingIncome == 0; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                traffic.Step(.1f);
            }

            Assert.True(economy.PendingParkingIncome >= 2);
            economy.Tick();
            Assert.True(economy.Budget.ParkingIncome >= 2);
            Assert.Equal(0, economy.PendingParkingIncome);
        }

        [Fact]
        public void LotArrivalAndDepartureFollowMarkedGatesAndKeepBaysExclusive()
        {
            var (terrain, roads, buildings, _, _, _) = CreateRoadTown(withParkingLot: true);
            var roadNodes = new List<EntityId>();
            roads.CopyNodeIds(roadNodes);
            var left = new Vec3(140, 2, 120);
            var right = new Vec3(260, 2, 120);
            var backLeft = new Vec3(140, 2, 195);
            var backRight = new Vec3(260, 2, 195);
            var a = roads.AddNode(backLeft);
            var rear = roads.AddNode(backRight);
            roads.AddEdge(roadNodes[1], a, CubicBezier3D.Line(left, backLeft), RoadKind.Street);
            roads.AddEdge(a, rear, CubicBezier3D.Line(backLeft, backRight), RoadKind.Street);
            roads.AddEdge(rear, roadNodes[2], CubicBezier3D.Line(backRight, right), RoadKind.Street);
            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            BuildingEntity lot = default;
            foreach (var id in ids)
                if (buildings.TryGet(id, out var b) && b.Model == BuildingModel.ParkingLot) lot = b;
            Assert.True(lot.Id.IsValid);
            Assert.True(ParkingGeometryV2.TryGet(lot, 0, out var first));
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 4);
            EntityId observed = default;
            int stage = 0;
            for (int frame = 0; frame < 2000 && stage < 4; frame++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                traffic.Step(.1f);
                for (int i = 0; i < fleet.Count; i++)
                {
                    var agent = fleet.GetVehicle(i);
                    if (!agent.Parked || !fleet.SampleVehiclePose(agent.Id, out var p, out _, out _)) continue;
                    Assert.True(float.IsFinite(p.LengthSq));
                    if (!observed.IsValid && Vec3.DistanceSq(p, first.GateIn) < .25f) observed = agent.Id;
                    if (agent.Id == observed)
                    {
                        if (stage == 0 && Vec3.DistanceSq(p, first.GateIn) < .25f) stage++;
                        if (stage == 1 && Vec3.DistanceSq(p, first.AisleBay) < .25f) stage++;
                        if (stage == 2 && Vec3.DistanceSq(p, first.Bay) < .04f) stage++;
                        if (stage == 3 && Vec3.DistanceSq(p, first.GateOut) < .25f) stage++;
                    }

                    for (int j = i + 1; j < fleet.Count; j++)
                    {
                        var other = fleet.GetVehicle(j);
                        if (!other.Parked || !fleet.SampleVehiclePose(other.Id, out var q, out _, out _)) continue;
                        for (int bay = 0; bay < ParkingGeometryV2.Capacity(lot); bay++)
                        {
                            Assert.True(ParkingGeometryV2.TryGet(lot, bay, out var layout));
                            if (Vec3.DistanceSq(p, layout.Bay) < .01f)
                                Assert.True(Vec3.DistanceSq(q, layout.Bay) >= .01f, "Two parked agents used the same marked bay.");
                        }
                    }
                }
            }
            Assert.Equal(4, stage);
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
        [Fact]
        public void MigratingCarParksBrieflyAtCurbThenDepartsToCommuteAndDoesNotDefaultToHomeCurbOnReturn()
        {
            var (_, _, buildings, lanes, signals, fleet) = CreateRoadTown(withParkingLot: false);
            var bIds = new List<EntityId>();
            buildings.CopyIds(bIds);
            for (int i = 0; i < bIds.Count; i++)
                if (buildings.TryGet(bIds[i], out var b) && b.Type == CellType.Residential)
                    buildings.GetSimulationRef(bIds[i]).ResidentCount = 30;
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 2);

            // Wait until the second migrating car temporarily unloads at the home curb (first took driveway).
            for (int i = 0; i < 400 && traffic.HomeCurbParkedCount == 0; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
            }
            Assert.True(traffic.HomeCurbParkedCount >= 1,
                "Second migrating resident should briefly unload at the home curb when driveway is occupied.");

            // After the short 15-25s move-in unloading timer, it must depart to commute and clear the home curb.
            bool sawCommuting = false;
            for (int i = 0; i < 400; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
                if (traffic.CommutingVehicleCount > 0) sawCommuting = true;
                if (sawCommuting && traffic.HomeCurbParkedCount == 0) break;
            }
            Assert.True(sawCommuting, "Resident vehicle should automatically depart to commute after brief move-in unloading.");
            Assert.Equal(0, traffic.HomeCurbParkedCount);

            // Continue simulating through full commute and return-home cycles: returning cars must NOT re-park on home curb.
            for (int i = 0; i < 900; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
                Assert.Equal(0, traffic.HomeCurbParkedCount);
            }
        }

        [Fact]
        public void PlacingBuildingDoesNotDispatchConstructionFreightAndResidentsStillMoveIn()
        {
            var (_, _, buildings, lanes, signals, fleet) = CreateRoadTown(withParkingLot: false);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 4);

            Assert.True(buildings.TryPlaceManual(BuildingModel.RowHouse, new Vec2(160, 134), 0, 1, out _));

            bool sawMoveInAtCurb = false;
            for (int i = 0; i < 450; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                traffic.Step(.1f);
                for (int v = 0; v < fleet.Count; v++)
                    Assert.NotEqual(VehicleRole.Freight, fleet.GetVehicle(v).Role);
                sawMoveInAtCurb |= traffic.HomeCurbParkedCount > 0;
            }
            Assert.True(sawMoveInAtCurb);
        }
    }
}

