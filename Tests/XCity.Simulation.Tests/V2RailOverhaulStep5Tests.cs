using System;
using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2RailOverhaulStep5Tests
    {
        private static Vec3 P(float x, float z) => new Vec3(x, 0f, z);

        private static (RestoredCityV2 city, TrafficSignalSystemV2 signals, VehicleSimulationV2 fleet,
            FreightLogisticsV2 freight, CitizenSimulationV2 walkers, TransitOperationsV2 ops,
            SavedId stationA, SavedId stationB) BuildPassengerRailCity(
                BuildingModel stationModelA = BuildingModel.RailStation,
                BuildingModel stationModelB = BuildingModel.LargeRailStation,
                int residentsPerBuilding = 80,
                bool bindWalkers = true)
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var rail = new RailNetworkV2(512);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);

            var pA = P(20, 90);
            var pB = P(460, 90);
            var pC = P(460, 290);
            var pD = P(20, 290);
            var na = roads.AddNode(pA);
            var nb = roads.AddNode(pB);
            var nc = roads.AddNode(pC);
            var nd = roads.AddNode(pD);
            var mainEdge = roads.AddEdge(na, nb, CubicBezier3D.Line(pA, pB), RoadKind.Street);
            roads.AddEdge(nb, nc, CubicBezier3D.Line(pB, pC), RoadKind.Street);
            roads.AddEdge(nc, nd, CubicBezier3D.Line(pC, pD), RoadKind.Street);
            roads.AddEdge(nd, na, CubicBezier3D.Line(pD, pA), RoadKind.Street);

            RoadAccessPoint Access(float x, float direction = -1) => new RoadAccessPoint
            {
                EdgeId = mainEdge,
                Distance = x - 20f,
                Side = (sbyte)direction,
                RoadPoint = new Vec3(x, 0f, 90f),
                OutwardNormal = new Vec3(0f, 0f, direction)
            };

            int nextId = 1;
            SavedId AddBuilding(CellType type, BuildingModel model, float x, float z, int residents = 0, byte level = 2)
            {
                var id = new EntityId(nextId++, 1);
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = id,
                    Type = type,
                    Model = model,
                    Level = level,
                    Height = 6f,
                    Width = 10f,
                    Depth = 10f,
                    Position = new Vec3(x, 0f, z),
                    Access = Access(x, z < 90f ? -1f : 1f),
                    ResidentCount = (ushort)residents,
                    Footprint = Obb2D.FromAngle(new Vec2(x, z), 8f, 8f, 0f)
                });
                return new SavedId(id);
            }

            var railFrom = P(110, 62);
            var railTo = P(350, 62);
            Assert.True(rail.AddEdge(rail.AddNode(railFrom), rail.AddNode(railTo),
                CubicBezier3D.Line(railFrom, railTo), isDoubleTrack: true).IsValid);

            var stationA = AddBuilding(CellType.CivicService, stationModelA, 110f, 62f, 0, 1);
            var stationB = AddBuilding(CellType.CivicService, stationModelB, 350f, 62f, 0, 1);

            foreach (float x in new[] { 95f, 110f, 125f, 335f, 350f, 365f })
            {
                AddBuilding(CellType.Residential, BuildingModel.Default, x, 76f, residentsPerBuilding, 2);
                AddBuilding(CellType.Commercial, BuildingModel.Default, x, 106f, 0, 2);
            }

            var economy = new CityEconomyV2(buildings);
            var city = new RestoredCityV2(economy, MapSpec.Classic, rail, null, null, default);

            var signals = new TrafficSignalSystemV2(roads, city.Lanes);
            var fleet = new VehicleSimulationV2(roads, city.Lanes, signals);
            var freight = new FreightLogisticsV2(buildings, city.Lanes, fleet, rail);
            economy.FreightLogistics = freight;
            var walkers = bindWalkers ? new CitizenSimulationV2(city.Lanes, signals) : null;
            var ops = new TransitOperationsV2(city);
            ops.BindFleet(fleet, freight);
            if (walkers != null) ops.BindWalkers(walkers);

            return (city, signals, fleet, freight, walkers, ops, stationA, stationB);
        }

        [Fact]
        public void WaitingCitizensBoardPassengerRailUpToExactCarCapacityAndAlightAtDestination()
        {
            var (city, signals, fleet, freight, walkers, ops, stationA, stationB) =
                BuildPassengerRailCity(BuildingModel.RailStation, BuildingModel.LargeRailStation, residentsPerBuilding: 96, bindWalkers: true);

            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.RailPassenger,
                new[] { stationA, stationB }, "Tuyến Khách A-B", out var routeId));

            // 1 Sleeper car = exact capacity 40.
            var cars = new[] { RailStockId.PassengerSleeper };
            int expectedCapacity = RailStockCatalog.ComputePassengerCapacity(cars);
            Assert.Equal(40, expectedCapacity);
            Assert.True(city.Transit.TryAddConsist(routeId.Value, RailStockId.LocomotiveDiesel, cars, out _));

            int peakWaiting = 0;
            int peakVisibleWalkers = 0;
            int peakOnboard = 0;
            bool waitingDecrementedOnBoard = false;
            int prevWaiting = 0;

            for (int i = 0; i < 1200; i++)
            {
                signals.Step(0.1f);
                walkers.Step(0.1f);
                fleet.Step(0.1f);
                city.Rails.StepTrains(0.1f);
                freight.Step(0.1f);
                ops.Step(0.1f);

                int waiting = ops.WaitingAtStop(stationA.Value) + ops.WaitingAtStop(stationB.Value);
                int visible = ops.VisibleWaitingWalkersAtStop(stationA.Value) + ops.VisibleWaitingWalkersAtStop(stationB.Value);
                int onboard = ops.RouteOnboardRiders(routeId.Value);

                Assert.InRange(onboard, 0, expectedCapacity);
                if (waiting < prevWaiting && onboard > 0) waitingDecrementedOnBoard = true;

                peakWaiting = Math.Max(peakWaiting, waiting);
                peakVisibleWalkers = Math.Max(peakVisibleWalkers, visible);
                peakOnboard = Math.Max(peakOnboard, onboard);
                prevWaiting = waiting;
            }

            Assert.Equal(expectedCapacity, ops.ServiceCapacity(routeId.Value, 0));
            Assert.True(peakWaiting > 0, "Expected waiting citizens to accumulate on rail station platforms.");
            Assert.True(peakVisibleWalkers > 0, "Expected visible walking citizens waiting at rail stations.");
            Assert.True(peakOnboard > 0 && peakOnboard <= expectedCapacity,
                $"Expected onboard riders in (0, {expectedCapacity}], got {peakOnboard}.");
            Assert.True(waitingDecrementedOnBoard, "Expected rail boarding to decrement station waiting count.");
            Assert.True(ops.Delivered(TransitModeV2.RailPassenger) > 0, "Expected passenger rail riders to alight at destination.");
            Assert.True(ops.TotalAlightedPedestriansSpawned > 0, "Expected alighting riders to spawn as walking citizens.");

            // Operating upkeep from RailStockCatalog.ComputeTrainUpkeep is deducted cleanly in CityEconomyV2 / BudgetReport.
            int expectedUpkeep = RailStockCatalog.ComputeTrainUpkeep(RailStockId.LocomotiveDiesel, cars);
            Assert.Equal(85 + 32, expectedUpkeep);
            city.Economy.Tick();
            Assert.Equal(expectedUpkeep, city.Economy.Budget.RailOperations);
            Assert.Equal(0, city.Economy.Budget.FreightRailOperations);
            Assert.True(city.Economy.Budget.RailFares > 0, "Expected passenger rail fares to credit Budget.RailFares.");
        }

        [Fact]
        public void SleeperAndSoftAcCarsYieldProportionallyHigherFareRevenueThanHardSeat()
        {
            // Verify weighted fare multiplier math first (including mixed consist).
            Assert.Equal(1.0f, RailStockCatalog.ComputeWeightedFareMultiplier(new[] { RailStockId.PassengerHardSeat }), 3);
            Assert.Equal(1.4f, RailStockCatalog.ComputeWeightedFareMultiplier(new[] { RailStockId.PassengerSoftAc }), 3);
            Assert.Equal(2.5f, RailStockCatalog.ComputeWeightedFareMultiplier(new[] { RailStockId.PassengerSleeper }), 3);
            float expectedMixed = (64f * 1.0f + 40f * 2.5f) / (64f + 40f);
            Assert.Equal(expectedMixed,
                RailStockCatalog.ComputeWeightedFareMultiplier(new[] { RailStockId.PassengerHardSeat, RailStockId.PassengerSleeper }), 4);

            // Run identical simulations with HardSeat (x1.0), SoftAc (x1.4), and Sleeper (x2.5) both with walkers and headless.
            (int riders, int revenue) RunFareScenario(RailStockId car, bool bindWalkers)
            {
                var (city, signals, fleet, freight, walkers, ops, stA, stB) =
                    BuildPassengerRailCity(BuildingModel.RailStation, BuildingModel.RailStation, residentsPerBuilding: 96, bindWalkers: bindWalkers);
                Assert.True(city.Transit.TryCreateRoute(TransitModeV2.RailPassenger,
                    new[] { stA, stB }, "Tuyến So Sánh Giá Vé", out var routeId));
                Assert.True(city.Transit.TryAddConsist(routeId.Value, RailStockId.LocomotiveElectric, new[] { car }, out _));

                for (int i = 0; i < 800; i++)
                {
                    signals.Step(0.1f);
                    walkers?.Step(0.1f);
                    fleet.Step(0.1f);
                    city.Rails.StepTrains(0.1f);
                    freight.Step(0.1f);
                    ops.Step(0.1f);
                }

                Assert.True(city.Transit.TryGetRoute(routeId.Value, out var route));
                return (route.LastRidership, route.LastRevenue);
            }

            foreach (bool withWalkers in new[] { true, false })
            {
                var hard = RunFareScenario(RailStockId.PassengerHardSeat, withWalkers);
                var soft = RunFareScenario(RailStockId.PassengerSoftAc, withWalkers);
                var sleeper = RunFareScenario(RailStockId.PassengerSleeper, withWalkers);

                Assert.True(hard.riders > 0 && soft.riders > 0 && sleeper.riders > 0,
                    $"Expected delivered riders for all car classes (withWalkers={withWalkers}).");

                float hardPerRider = (float)hard.revenue / hard.riders;
                float softPerRider = (float)soft.revenue / soft.riders;
                float sleeperPerRider = (float)sleeper.revenue / sleeper.riders;

                Assert.InRange(hardPerRider, 4.9f, 5.1f);     // 5 * 1.0 = 5.0
                Assert.InRange(softPerRider, 6.9f, 7.1f);     // 5 * 1.4 = 7.0
                Assert.InRange(sleeperPerRider, 12.2f, 12.8f); // 5 * 2.5 = 12.5
                Assert.True(sleeperPerRider > softPerRider && softPerRider > hardPerRider);
                Assert.InRange(softPerRider / hardPerRider, 1.35f, 1.45f);
                Assert.InRange(sleeperPerRider / hardPerRider, 2.40f, 2.60f);
            }
        }

        [Fact]
        public void FreightConsistCargoCapacityEqualsSumOfCarsAndCreditsFreightDeliveries()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var rail = new RailNetworkV2(512);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);

            var pA = P(20, 90);
            var pB = P(460, 90);
            var mainEdge = roads.AddEdge(roads.AddNode(pA), roads.AddNode(pB), CubicBezier3D.Line(pA, pB), RoadKind.Street);

            RoadAccessPoint Access(float x, float direction = -1) => new RoadAccessPoint
            {
                EdgeId = mainEdge,
                Distance = x - 20f,
                Side = (sbyte)direction,
                RoadPoint = new Vec3(x, 0f, 90f),
                OutwardNormal = new Vec3(0f, 0f, direction)
            };

            int nextId = 1;
            SavedId AddBuilding(CellType type, BuildingModel model, float x, float z, byte level = 2, bool freightStation = false)
            {
                var id = new EntityId(nextId++, 1);
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = id,
                    Type = type,
                    Model = model,
                    Level = level,
                    Height = 6f,
                    Width = 10f,
                    Depth = 10f,
                    Position = new Vec3(x, 0f, z),
                    Access = Access(x, z < 90f ? -1f : 1f),
                    FreightStation = freightStation,
                    Footprint = Obb2D.FromAngle(new Vec2(x, z), 8f, 8f, 0f)
                });
                return new SavedId(id);
            }

            var railFrom = P(100, 62);
            var railTo = P(360, 62);
            Assert.True(rail.AddEdge(rail.AddNode(railFrom), rail.AddNode(railTo),
                CubicBezier3D.Line(railFrom, railTo), isDoubleTrack: true).IsValid);

            var freightStationA = AddBuilding(CellType.CivicService, BuildingModel.RailStation, 100f, 62f, 1, freightStation: true);
            var cargoPortB = AddBuilding(CellType.CivicService, BuildingModel.CargoPort, 360f, 62f, 1);

            // Ample industrial supply near station A (> 30 units: 5 * level 2 * 4 = 40).
            foreach (float x in new[] { 70f, 85f, 100f, 115f, 130f })
                AddBuilding(CellType.Industrial, BuildingModel.Default, x, 108f, level: 2);

            var economy = new CityEconomyV2(buildings);
            var city = new RestoredCityV2(economy, MapSpec.Classic, rail, null, null, default);
            var signals = new TrafficSignalSystemV2(roads, city.Lanes);
            var fleet = new VehicleSimulationV2(roads, city.Lanes, signals);
            var freight = new FreightLogisticsV2(buildings, city.Lanes, fleet, rail);
            economy.FreightLogistics = freight;

            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.RailFreight,
                new[] { freightStationA, cargoPortB }, "Tuyến Hàng Công Nghiệp", out var routeId));

            var freightCars = new[] { RailStockId.FreightOpen, RailStockId.FreightTanker, RailStockId.FreightContainer };
            int expectedCargoCapacity = RailStockCatalog.ComputeCargoCapacity(freightCars);
            Assert.Equal(30, expectedCargoCapacity); // 8 + 10 + 12 = 30
            Assert.True(city.Transit.TryAddConsist(routeId.Value, RailStockId.LocomotiveDiesel, freightCars, out _));

            var ops = new TransitOperationsV2(city);
            ops.BindFleet(fleet, freight);
            ops.Step(0.1f); // Sync & depart with full 30-unit freight load

            Assert.Equal(30, ops.ServiceCapacity(routeId.Value, 0));
            Assert.Equal(30, ops.RouteOnboardRiders(routeId.Value));

            // Step until the freight train completes its delivery to CargoPort.
            for (int i = 0; i < 400 && ops.Delivered(TransitModeV2.RailFreight) == 0; i++)
            {
                city.Rails.StepTrains(0.1f);
                ops.Step(0.1f);
            }

            Assert.Equal(30, ops.Delivered(TransitModeV2.RailFreight));
            Assert.Equal(30, freight.ExportedUnits);

            // Economy tick syncs FreightLogisticsV2 -> SupplyChainV2 export flow & deducts freight train upkeep.
            economy.Tick();
            int expectedUpkeep = RailStockCatalog.ComputeTrainUpkeep(RailStockId.LocomotiveDiesel, freightCars);
            Assert.Equal(85 + 10 + 14 + 20, expectedUpkeep);
            Assert.Equal(expectedUpkeep, economy.Budget.RailOperations);
            Assert.Equal(expectedUpkeep, economy.Budget.FreightRailOperations);
            Assert.True(economy.SupplyChain.ExportedUnits >= 30,
                $"Expected SupplyChain.ExportedUnits >= 30, got {economy.SupplyChain.ExportedUnits}.");
            Assert.True(economy.SupplyChain.ExportRevenue > 0, "Expected positive SupplyChain export revenue.");
            Assert.Equal(economy.SupplyChain.GoodsExportRevenue, economy.Budget.CargoExportIncome);
        }

        [Fact]
        public void SteadyStateRailPassengerAndFreightSteppingIsZeroAllocation()
        {
            var (city, signals, fleet, freight, walkers, ops, stA, stB) =
                BuildPassengerRailCity(BuildingModel.RailStation, BuildingModel.LargeRailStation, residentsPerBuilding: 64, bindWalkers: true);

            // Add industrial cargo supply near station A so the freight train carries real cargo.
            Assert.True(city.Buildings.TryGet(stA.Value, out var stABuilding));
            city.Buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(900, 1),
                Type = CellType.Industrial,
                Model = BuildingModel.Default,
                Level = 2,
                Height = 6f,
                Width = 10f,
                Depth = 10f,
                Position = new Vec3(100f, 0f, 108f),
                Access = stABuilding.Access,
                Footprint = Obb2D.FromAngle(new Vec2(100f, 108f), 5f, 5f, 0f)
            });

            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.RailPassenger,
                new[] { stA, stB }, "Tuyến 0-Alloc Khách", out var passRoute));
            Assert.True(city.Transit.TryAddConsist(passRoute.Value, RailStockId.LocomotiveElectric,
                new[] { RailStockId.PassengerHardSeat, RailStockId.PassengerSoftAc, RailStockId.PassengerSleeper }, out _));

            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.RailFreight,
                new[] { stA, stB }, "Tuyến 0-Alloc Hàng", out var freightRoute));
            Assert.True(city.Transit.TryAddConsist(freightRoute.Value, RailStockId.LocomotiveDiesel,
                new[] { RailStockId.FreightOpen, RailStockId.FreightTanker, RailStockId.FreightContainer }, out _));

            // Warm up walker pool, stop queues, and complete at least one full trip + dwell cycle.
            for (int i = 0; i < 1600; i++)
            {
                signals.Step(0.1f);
                walkers.Step(0.1f);
                city.Rails.StepTrains(0.1f);
                ops.Step(0.1f);
            }
            Assert.True(ops.Delivered(TransitModeV2.RailPassenger) > 0);
            Assert.True(ops.Delivered(TransitModeV2.RailFreight) > 0);

            // Advance until both routes are dwelling with >6s remaining (active platform boarding, no train dispatch in 5s window).
            bool aligned = false;
            for (int i = 0; i < 6000; i++)
            {
                if (ops.ActiveVehicles(passRoute.Value) == 0 && ops.ActiveVehicles(freightRoute.Value) == 0 &&
                    ops.ServiceDepartureDelay(passRoute.Value, 0) > 6f &&
                    ops.ServiceDepartureDelay(freightRoute.Value, 0) > 6f)
                {
                    aligned = true;
                    break;
                }
                signals.Step(0.05f);
                walkers.Step(0.05f);
                city.Rails.StepTrains(0.05f);
                ops.Step(0.05f);
            }
            Assert.True(aligned, "Expected both rail routes to enter a shared dwell window.");

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                signals.Step(0.05f);
                walkers.Step(0.05f);
                city.Rails.StepTrains(0.05f);
                ops.Step(0.05f);
            }
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.Equal(0, allocAfter - allocBefore);
        }
    }
}
