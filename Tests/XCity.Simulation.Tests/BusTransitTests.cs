using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    public sealed class BusTransitTests
    {
        [Theory]
        [InlineData(25)]
        [InlineData(CitySimulation.CurrentSchemaVersion)]
        public void BusBoardsOnPedestrianStreetAndSaveKeepsBothRoadFeatures(int schema)
        {
            var (x, z) = FindLand(196, 8, 10);
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 10).Select(i => (x + 1, z + i)), RoadType.Pedestrian));
            int south = PlaceStop(city, x, z + 2);
            int north = PlaceStop(city, x + 3, z + 7);
            Assert.True(city.TryCreateBusRoute(new[] { south, north }));
            CheckBoarding(city);

            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 10).Select(i => (x + 5, z + i)), RoadType.Street));
            PlaceStop(city, x + 4, z + 4);
            Assert.Equal(RoadConnections.West, city.BusBaySide(x + 5, z + 4));
            Assert.True(city.TrySetRoadEdit(x + 5, z + 4, RoadEditRules.DisableBusBay));
            int otherStop = PlaceStop(city, x + 4, z + 6);

            var options = new JsonSerializerOptions { IncludeFields = true };
            var snapshot = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
            Assert.Equal(CitySimulation.CurrentSchemaVersion, snapshot.schemaVersion);
            snapshot.schemaVersion = schema;
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            CheckBoarding(loaded);
            Assert.Equal(RoadConnections.East, loaded.AvenueTwin(x + 1, z + 2));
            Assert.Equal(RoadEditRules.DisableBusBay, loaded.Roads.GetEdit(x + 5, z + 4));
            Assert.Equal(RoadConnections.None, loaded.BusBaySide(x + 5, z + 4));
            Assert.True(loaded.IsBusStop(otherStop));
            Assert.Equal(RoadConnections.West, loaded.BusBaySide(x + 5, z + 6));

            void CheckBoarding(CitySimulation sim)
            {
                var bus = Assert.Single(sim.BusRoutes).Path;
                Assert.NotNull(bus);
                CheckStop(south, 0, 2);
                CheckStop(north, 1, 3);

                void CheckStop(int stop, int ordinal, int heading)
                {
                    Assert.True(sim.TryGetBusBoarding(stop, out int road, out var headings));
                    int step = bus.StopSteps[ordinal];
                    Assert.Equal(road, bus.Roads[step]);
                    int arrival = bus.Directions[(step + bus.Directions.Length - 1) % bus.Directions.Length];
                    Assert.Equal((RoadConnections)(1 << heading), headings);
                    Assert.Equal(heading, arrival);
                    Assert.Equal(heading, bus.Directions[step]);
                    Assert.Equal(0.5f, VehicleLaneRules.BusStopProgress(arrival, bus.Directions[step]));
                    Assert.Equal(RoadType.Pedestrian, sim.GetCell(road / CitySimulation.GridSize, road % CitySimulation.GridSize).RoadType);
                    Assert.False(sim.CanBoardInBusBay(road / CitySimulation.GridSize, road % CitySimulation.GridSize, heading));
                }
            }
        }

        [Theory]
        [InlineData(RoadType.Street)]
        [InlineData(RoadType.OneWay)]
        [InlineData(RoadType.Boulevard)]
        public void BusBayIsDerivedFromBoardingTileAndRemovedWithStop(RoadType type)
        {
            var (x, z) = FindLand(196, 5, 6);
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 6).Reverse().Select(i => (x + 1, z + i)), type));
            int stop = PlaceStop(city, x, z + 2);
            Assert.True(city.TryGetBusBoarding(stop, out int board, out _));
            Assert.Equal(CitySimulation.CellIndex(x + 1, z + 2), board);
            Assert.Equal(RoadConnections.West, city.BusBaySide(x + 1, z + 2));
            Assert.Equal(RoadConnections.None, city.BusBaySide(x + 1, z + 3));
            Assert.True(city.TrySetCell(x, z + 2, CellType.Empty));
            Assert.Equal(RoadConnections.None, city.BusBaySide(x + 1, z + 2));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(RoadConnections.West, city.BusBaySide(x + 1, z + 2));
        }

        [Fact]
        public void RoadEditSwitchControlsPassingAndPersistsThroughSave()
        {
            var city = Street(8, false, out int x, out int z);
            PlaceStop(city, x, z + 2);
            int rx = x + 1, rz = z + 2;
            Assert.False(Blocks(city));
            Assert.True(city.TrySetRoadEdit(rx, rz, RoadEditRules.DisableBusBay));
            Assert.True(Blocks(city));

            CitySnapshot snapshot = city.CreateSnapshot();
            Assert.Equal(CitySimulation.CurrentSchemaVersion, snapshot.schemaVersion);
            Assert.Equal(RoadEditRules.DisableBusBay, Assert.Single(snapshot.roadEdits).flags);
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.True(Blocks(loaded));
            Assert.True(loaded.TrySetRoadEdit(rx, rz, 0));
            Assert.False(Blocks(loaded));
            Assert.Null(loaded.CreateSnapshot().roadEdits);
            Assert.True(CitySimulation.TryRestore(loaded.CreateSnapshot(), out var reenabled));
            Assert.False(Blocks(reenabled));

            Assert.True(loaded.TrySetRoadEdit(rx, rz, RoadEditRules.DisableBusBay));
            Assert.True(loaded.TrySetCell(rx, rz, CellType.Empty));
            Assert.Equal(0, loaded.Roads.GetEdit(rx, rz));
            Assert.True(loaded.TrySetCell(rx, rz, CellType.Road));
            Assert.False(Blocks(loaded));

            snapshot.schemaVersion = 24;
            snapshot.roadEdits = null;
            Assert.True(CitySimulation.TryRestore(snapshot, out var legacy));
            Assert.False(Blocks(legacy));

            bool Blocks(CitySimulation sim) =>
                VehicleLaneRules.BlocksLaneWhileBoarding(sim.CanBoardInBusBay(rx, rz, 2));
        }

        [Fact]
        public void AvenueBoardingDoesNotHaveABay()
        {
            var city = Avenue(out int x, out int z);
            int stop = PlaceStop(city, x, z + 5);
            Assert.True(city.TryGetBusBoarding(stop, out int board, out _));
            int rx = board / CitySimulation.GridSize, rz = board % CitySimulation.GridSize;
            Assert.Equal(RoadConnections.None, city.BusBaySide(rx, rz));
            Assert.False(city.TrySetRoadEdit(rx, rz, RoadEditRules.DisableBusBay));
        }

        [Fact]
        public void StopNeedsAnEmptyRoadsideLotAndDoesNotConsumePowerOrCreateJobs()
        {
            var city = Street(12, false, out int x, out int z);
            int cash = city.Money;
            Assert.False(city.TrySetCell(x + 3, z + 1, CellType.CivicService, BuildingModel.BusStop));
            Assert.False(city.TrySetCell(x + 1, z + 1, CellType.CivicService, BuildingModel.BusStop));
            int stop = PlaceStop(city, x, z + 1);
            Assert.Equal(cash - CitySimulation.BusStopCost, city.Money);
            Assert.True(city.IsBusStop(stop));
            city.Tick();
            Assert.Equal(0, city.Jobs);
            Assert.Equal(0, city.UnpoweredZones);
            Assert.True(city.TryUndoBuild());
            Assert.False(city.IsBusStop(stop));
        }

        [Fact]
        public void AOneWayRouteNeedsAReturnPathAndRejectsRepeatedStops()
        {
            var (x, z) = FindLand(196, 6, 16);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int dz = 0; dz < 16; dz++)
                cells[(x + 1, z + dz)] = new CityCell
                {
                    Type = CellType.Road, RoadType = RoadType.OneWay, OneWayExit = RoadConnections.North
                };
            var city = City(cells);
            int first = PlaceStop(city, x, z + 1), last = PlaceStop(city, x, z + 14);
            Assert.True(city.TryPlanBusPath(new[] { first, last }, closed: false, out _));
            Assert.False(city.TryPlanBusPath(new[] { first, last }, closed: true, out _, out int interrupted));
            Assert.Equal(1, interrupted);
            Assert.False(city.TryCreateBusRoute(new[] { first, last }));
            Assert.False(city.TryCreateBusRoute(new[] { first, first }));
            // The one-way corridor must end at a junction that can turn onto the return road.
            Assert.True(city.TryBuildRoad(new[] { (x + 1, z + 15) }, RoadType.Street));
            for (int dz = 0; dz < 16; dz++) Assert.True(city.TrySetCell(x + 4, z + dz, CellType.Road));
            for (int dx = 2; dx <= 3; dx++)
            {
                Assert.True(city.TrySetCell(x + dx, z, CellType.Road));
                Assert.True(city.TrySetCell(x + dx, z + 15, CellType.Road));
            }
            Assert.True(city.TryCreateBusRoute(new[] { first, last }));
            var loop = Assert.Single(city.BusRoutes).Path;
            Assert.Contains(CitySimulation.CellIndex(x + 4, z + 8), loop.Roads);
            Assert.All(loop.Roads.Zip(loop.Directions, (road, direction) => (road, direction)), step =>
                Assert.NotEqual(0, (int)city.Roads.GetVehicleExits(step.road / CitySimulation.GridSize,
                    step.road % CitySimulation.GridSize) & (1 << step.direction)));
        }

        [Fact]
        public void BoardingPrefersAStraightRoadOverAnEarlierJunction()
        {
            var (x, z) = FindLand(196, 5, 5);
            var city = City(new Dictionary<(int, int), CityCell>
            {
                [(x, z + 2)] = Road, [(x + 1, z + 1)] = Road, [(x + 1, z + 2)] = Road,
                [(x + 1, z + 3)] = Road, [(x + 2, z + 3)] = Road, [(x + 3, z + 3)] = Road
            });
            int stop = PlaceStop(city, x + 2, z + 2);
            Assert.True(city.TryGetBusBoarding(stop, out int road, out var headings));
            Assert.Equal(CitySimulation.CellIndex(x + 2, z + 3), road);
            Assert.Equal(RoadConnections.All, headings);
        }

        [Fact]
        public void OppositeAvenueStopsUseTheirOwnCurbsInBothDirectionsAndAfterReload()
        {
            var city = Avenue(out int x, out int z);
            int north = PlaceStop(city, x + 3, z + 2), south = PlaceStop(city, x, z + 5);
            var stops = new[] { north, south };
            Assert.True(city.TryCreateBusRoute(stops));
            var route = Assert.Single(city.BusRoutes);
            CheckRoute(route.Path);

            var save = city.CreateSnapshot();
            Assert.Equal(CitySimulation.CurrentSchemaVersion, save.schemaVersion);
            Assert.True(CitySimulation.TryRestore(save, out var restored));
            CheckRoute(Assert.Single(restored.BusRoutes).Path);

            Assert.True(city.TrySetCell(x + 1, z + 4, CellType.Empty));
            Assert.True(city.TrySetCell(x + 2, z + 4, CellType.Empty));
            route = Assert.Single(city.BusRoutes);
            Assert.Null(route.Path);
            Assert.Equal(0, route.InterruptedLeg);
            Assert.True(city.TryUndoBuild());
            Assert.True(city.TryUndoBuild());
            CheckRoute(Assert.Single(city.BusRoutes).Path);

            void CheckRoute(BusPath path)
            {
                Assert.NotNull(path);
                CheckStop(path, 0, x + 2, z + 2, 3);
                CheckStop(path, 1, x + 1, z + 5, 2);
                for (int i = 0; i < path.Roads.Length; i++)
                {
                    int road = path.Roads[i], dir = path.Directions[i];
                    if (dir == 0 || dir == 1)
                        Assert.True(city.Roads.IsAvenueCrossing(road / CitySimulation.GridSize, road % CitySimulation.GridSize));
                }
            }

            static void CheckStop(BusPath path, int stop, int rx, int rz, int dir)
            {
                int step = path.StopSteps[stop];
                Assert.Equal(CitySimulation.CellIndex(rx, rz), path.Roads[step]);
                Assert.Equal(dir, path.Directions[(step + path.Directions.Length - 1) % path.Directions.Length]);
                Assert.Equal(dir, path.Directions[step]);
            }
        }

        private static CitySimulation Avenue(out int x, out int z)
        {
            var origin = FindLand(196, 5, 9);
            x = origin.X;
            z = origin.Z;
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 9).Select(i => (origin.X + 1, origin.Z + i)), RoadType.Avenue));
            return city;
        }

        [Fact]
        public void TurnsAroundTheBlockWhenBothStopsAreOnTheSameStreet()
        {
            const int length = 10;
            var (x, z) = FindLand(196, 6, length);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int dz = 0; dz < length; dz++)
            {
                cells[(x + 1, z + dz)] = Road;
                cells[(x + 4, z + dz)] = Road;
            }
            for (int dx = 2; dx <= 3; dx++)
            {
                cells[(x + dx, z)] = Road;
                cells[(x + dx, z + length - 1)] = Road;
            }
            var city = City(cells);
            int a = PlaceStop(city, x, z + 2), b = PlaceStop(city, x, z + length - 3);
            Assert.True(city.TryCreateBusRoute(new[] { a, b }));
            var path = Assert.Single(city.BusRoutes).Path;
            Assert.Contains(CitySimulation.CellIndex(x + 4, z + 4), path.Roads);
            Assert.All(path.StopSteps, step =>
            {
                int enter = path.Directions[(step + path.Directions.Length - 1) % path.Directions.Length];
                Assert.False(VehicleLaneRules.IsUTurn(enter, path.Directions[step]));
            });
        }

        [Fact]
        public void BusesCarryAtMostTheirCapacityAndReduceNetRoadLoadNearBothEnds()
        {
            var city = Street(52, true, out int x, out int z);
            int without = city.GetTrafficLoad(x + 1, z + 26);
            Assert.Equal(without, city.GetPrivateTrafficLoad(x + 1, z + 26));
            int originalEmployment = city.EmploymentPercent;
            int a = PlaceStop(city, x, z + 2), b = PlaceStop(city, x, z + 49);
            Assert.True(city.TrySetCell(x, z + 10, CellType.CivicService, BuildingModel.BusDepot));
            Assert.True(city.TryCreateBusRoute(new[] { a, b }));
            int before = city.Money;
            city.Tick();
            var route = Assert.Single(city.BusRoutes);
            Assert.Equal(CitySimulation.BusCapacity, city.BusRiders(route.Id));
            Assert.InRange(city.GetTrafficLoad(x + 1, z + 26), 1, without - 1);
            Assert.True(city.GetPrivateTrafficLoad(x + 1, z + 26) < city.GetTrafficLoad(x + 1, z + 26));
            Assert.Equal(originalEmployment, city.EmploymentPercent);
            Assert.Equal(CitySimulation.BusCapacity * CitySimulation.BusFare, city.LastBudget.BusFares);
            Assert.Equal(CitySimulation.BusUpkeep, city.LastBudget.BusOperations);
            Assert.Equal(city.LastBudget.TaxIncome, city.LastTaxIncome);
            Assert.Equal(city.LastBudget.Income - city.LastBudget.Spending, city.Money - before);
            Assert.InRange((double)city.LastBudget.BusFares / city.LastBudget.BusOperations, 0.5, 0.8);
        }

        [Fact]
        public void ARouteNearHomesAloneRunsAndCostsMoneyWithoutAttractingCommuters()
        {
            var city = Street(52, true, out int x, out int z);
            int a = PlaceStop(city, x, z + 2), b = PlaceStop(city, x, z + 16);
            Assert.True(city.TrySetCell(x, z + 10, CellType.CivicService, BuildingModel.BusDepot));
            Assert.True(city.TryCreateBusRoute(new[] { a, b }));
            while (!city.AdvanceTraffic(4)) { }
            Assert.Equal(0, city.BusRiders(Assert.Single(city.BusRoutes).Id));
            Assert.Equal(0, city.LastBudget.BusOperations);
            city.Tick();
            Assert.Equal(CitySimulation.BusUpkeep, city.LastBudget.BusOperations);
            Assert.Equal(0, city.LastBudget.BusFares);
        }

        [Fact]
        public void RoadCutAndStopDemolitionSuspendServiceAndUndoRestoresIt()
        {
            var city = Street(18, false, out int x, out int z);
            int a = PlaceStop(city, x, z + 1), b = PlaceStop(city, x, z + 16);
            Assert.True(city.TrySetCell(x, z + 5, CellType.CivicService, BuildingModel.BusDepot));
            Assert.True(city.TryCreateBusRoute(new[] { a, b }));
            var route = Assert.Single(city.BusRoutes);
            Assert.All(route.Path.StopSteps, step =>
            {
                int enter = route.Path.Directions[(step + route.Path.Directions.Length - 1) % route.Path.Directions.Length];
                Assert.True(VehicleLaneRules.IsUTurn(enter, route.Path.Directions[step]));
            });
            city.Tick();
            Assert.True(city.GetTrafficLoad(x + 1, z + 8) > 0);
            Assert.Equal(0, city.GetPrivateTrafficLoad(x + 1, z + 8));
            Assert.True(city.TrySetCell(x + 1, z + 8, CellType.Empty));
            city.Tick();
            Assert.Null(route.Path);
            Assert.Equal(0, city.LastBudget.BusOperations);
            Assert.True(city.TryUndoBuild());
            Assert.NotNull(Assert.Single(city.BusRoutes).Path);
            Assert.True(city.TrySetCell(x, z + 1, CellType.Empty));
            Assert.Null(Assert.Single(city.BusRoutes).Path);
            Assert.True(city.TryUndoBuild());
            Assert.NotNull(Assert.Single(city.BusRoutes).Path);
        }

        [Fact]
        public void RestoringSchema19RebuildsRoutesAndSchema18LoadsWithoutTransit()
        {
            var legacy = Street(18, false, out int x, out int z);
            var snapshot = legacy.CreateSnapshot();
            snapshot.schemaVersion = 18;
            Assert.True(CitySimulation.TryRestore(snapshot, out var city));
            Assert.Empty(city.BusRoutes);
            int a = PlaceStop(city, x, z + 1), b = PlaceStop(city, x, z + 7), c = PlaceStop(city, x, z + 15);
            Assert.True(city.TryCreateBusRoute(new[] { c, a, b }));
            var current = city.CreateSnapshot();
            Assert.Equal(CitySimulation.CurrentSchemaVersion, current.schemaVersion);
            Assert.True(CitySimulation.TryRestore(current, out var restored));
            var route = Assert.Single(restored.BusRoutes);
            Assert.Equal(new[] { c, a, b }, route.Stops);
            Assert.NotNull(route.Path);
            Assert.True(restored.IsBusStop(b));
            current.busRoutes[0].stops[1] = c;
            Assert.False(CitySimulation.TryRestore(current, out _));
        }

        [Fact]
        public void EditingATransitRouteInvalidatesUnpublishedTraffic()
        {
            var city = Street(52, true, out int x, out int z);
            int a = PlaceStop(city, x, z + 2), b = PlaceStop(city, x, z + 49);
            Assert.True(city.TryCreateBusRoute(new[] { a, b }));
            int version = city.TrafficVersion;
            Assert.False(city.AdvanceTraffic(7));
            Assert.True(city.TryRemoveBusRoute(Assert.Single(city.BusRoutes).Id));
            while (!city.AdvanceTraffic(7)) Assert.Equal(version, city.TrafficVersion);
            Assert.Equal(version + 1, city.TrafficVersion);
            city.Tick();
            Assert.Equal(0, city.LastBudget.BusFares);
            Assert.Equal(0, city.LastBudget.BusOperations);
        }

        [Fact]
        public void OverlappingRoutesDoNotDuplicateWorkersAndUnmatchedSeatsDoNotEarnFares()
        {
            var city = Street(52, true, out int x, out int z);
            int a = PlaceStop(city, x, z + 2), b = PlaceStop(city, x, z + 49);
            int alternate = PlaceStop(city, x, z + 48);
            Assert.True(city.TrySetCell(x, z + 10, CellType.CivicService, BuildingModel.BusDepot));
            Assert.True(city.TryCreateBusRoute(new[] { a, b }));
            Assert.True(city.TryCreateBusRoute(new[] { a, alternate }));
            city.Tick();
            int riders = city.BusRoutes.Sum(route => city.BusRiders(route.Id));
            Assert.Equal(System.Math.Min(city.Workers, city.Jobs), riders);
            Assert.All(city.BusRoutes, route => Assert.InRange(city.BusRiders(route.Id), 0, CitySimulation.BusCapacity));
            Assert.Equal(riders * CitySimulation.BusFare, city.LastBudget.BusFares);
            Assert.Equal(2 * CitySimulation.BusUpkeep, city.LastBudget.BusOperations);
        }

        private static CitySimulation Street(int length, bool housing, out int x, out int z)
        {
            (x, z) = FindLand(196, 5, length);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int dz = 0; dz < length; dz++) cells[(x + 1, z + dz)] = Road;
            if (housing)
            {
                cells[(x + 2, z + 1)] = Apartment(3);
                cells[(x + 2, z + 2)] = Plant;
                cells[(x + 2, z + length - 2)] = Factory();
                cells[(x + 2, z + length - 3)] = Factory();
            }
            return City(cells);
        }

        internal static int PlaceStop(CitySimulation city, int x, int z)
        {
            Assert.True(city.TrySetCell(x, z, CellType.CivicService, BuildingModel.BusStop));
            return CitySimulation.CellIndex(x, z);
        }
    }
}
