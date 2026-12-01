using System.Collections.Generic;
using System.Linq;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    public sealed class MetroTransitTests
    {
        [Fact]
        public void TunnelHasTheSameBendInBothDirectionsAndDoesNotChangeSurfaceCells()
        {
            var city = Street(18, out int x, out int z);
            Assert.False(city.TrySetCell(x + 4, z, CellType.CivicService, BuildingModel.MetroStation));
            Assert.False(city.TrySetCell(x + 2, z, CellType.CivicService, BuildingModel.MetroStation));
            int a = Station(city, x + 1, z + 1), b = Station(city, x + 3, z + 15);
            Assert.True(city.TrySetCell(x + 3, z + 9, CellType.Residential));
            Assert.False(city.TryCreateMetroRoute(new[] { a, a }));
            Assert.True(city.TryPlanMetroPath(new[] { a, b }, out var forward));
            Assert.True(city.TryPlanMetroPath(new[] { b, a }, out var backward));
            Assert.Equal(forward.Cells, backward.Cells.Reverse());
            Assert.Equal(16, forward.Length);
            int before = city.Money;
            Assert.True(city.TryCreateMetroRoute(new[] { a, b }));
            Assert.Equal(before - forward.Length * CitySimulation.MetroTunnelCost, city.Money);
            Assert.Equal(CellType.Road, city.GetCell(x + 2, z + 1).Type);
            Assert.Equal(CellType.Residential, city.GetCell(x + 3, z + 9).Type);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(before, city.Money);
            Assert.Empty(city.MetroRoutes);

            var snapshot = city.CreateSnapshot();
            snapshot.money = forward.Length * CitySimulation.MetroTunnelCost - 1;
            Assert.True(CitySimulation.TryRestore(snapshot, out var lowBudget));
            Assert.False(lowBudget.TryCreateMetroRoute(new[] { a, b }));
            Assert.Empty(lowBudget.MetroRoutes);
            Assert.Equal(snapshot.money, lowBudget.Money);
        }

        [Fact]
        public void OnlyAccessAtStationsMattersAndDeletingTheRouteCanBeUndone()
        {
            var city = Street(18, out int x, out int z);
            int a = Station(city, x + 1, z + 1), b = Station(city, x + 1, z + 15);
            Assert.True(city.TryCreateMetroRoute(new[] { a, b }));
            var route = Assert.Single(city.MetroRoutes);
            Assert.True(city.TrySetCell(x + 2, z + 8, CellType.Empty));
            Assert.True(Assert.Single(city.MetroRoutes).Active);
            city.Tick();
            Assert.Equal(0, city.LastBudget.MetroFares);
            Assert.True(city.LastBudget.MetroOperations > 0);
            Assert.Equal(0, city.Jobs);
            Assert.Equal(0, city.UnpoweredZones);

            Assert.True(city.TrySetCell(x + 2, z + 1, CellType.Empty));
            city.Tick();
            Assert.False(Assert.Single(city.MetroRoutes).Active);
            Assert.Equal(0, city.LastBudget.MetroOperations);
            Assert.True(city.TryUndoBuild());
            Assert.True(Assert.Single(city.MetroRoutes).Active);
            Assert.True(city.TrySetCell(x + 1, z + 1, CellType.Empty));
            Assert.False(Assert.Single(city.MetroRoutes).Active);
            Assert.True(city.TryUndoBuild());
            Assert.True(Assert.Single(city.MetroRoutes).Active);
            Assert.True(city.TryRemoveMetroRoute(route.Id));
            Assert.Empty(city.MetroRoutes);
            Assert.True(city.TryUndoBuild());
            Assert.Same(route, Assert.Single(city.MetroRoutes));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MetroCarriesAtMostItsCapacityAndReducesRoadLoadInEitherDirection(bool reverse)
        {
            var city = Street(34, out int x, out int z, commutes: true);
            int without = city.GetPrivateTrafficLoad(x + 2, z + 17);
            int originalEmployment = city.EmploymentPercent;
            int a = Station(city, x + 1, z + 4), b = Station(city, x + 1, z + 29);
            Assert.True(city.TryCreateMetroRoute(reverse ? new[] { b, a } : new[] { a, b }));
            int before = city.Money;
            city.Tick();
            var route = Assert.Single(city.MetroRoutes);
            Assert.Equal(CitySimulation.MetroCapacity, city.MetroRiders(route.Id));
            Assert.Equal(CitySimulation.MetroCapacity, city.MetroStationUsage(a));
            Assert.Equal(CitySimulation.MetroCapacity, city.MetroStationUsage(b));
            Assert.InRange(city.GetPrivateTrafficLoad(x + 2, z + 17), 0, without - 1);
            Assert.True(city.EmploymentPercent >= originalEmployment);
            Assert.Equal(CitySimulation.MetroCapacity * CitySimulation.MetroFare, city.LastBudget.MetroFares);
            Assert.Equal(CitySimulation.MetroOperations(route), city.LastBudget.MetroOperations);
            Assert.Equal(city.LastBudget.Income - city.LastBudget.Spending, city.Money - before);
        }

        [Fact]
        public void StationsNearOnlyHomesCarryNobodyAndRouteEditsDiscardPendingResults()
        {
            var city = Street(54, out int x, out int z, commutes: true);
            int a = Station(city, x + 1, z + 4), b = Station(city, x + 1, z + 18);
            Assert.True(city.TryCreateMetroRoute(new[] { a, b }));
            var route = Assert.Single(city.MetroRoutes);
            city.Tick();
            Assert.Equal(0, city.MetroRiders(route.Id));
            Assert.Equal(0, city.MetroStationUsage(a));
            int c = Station(city, x + 1, z + 49);
            Assert.True(city.TryCreateMetroRoute(new[] { a, c }));
            var commuteRoute = city.MetroRoutes[1];
            int version = city.TrafficVersion;
            Assert.False(city.AdvanceTraffic(7));
            Assert.True(city.TryRemoveMetroRoute(commuteRoute.Id));
            while (!city.AdvanceTraffic(7)) Assert.Equal(version, city.TrafficVersion);
            Assert.Equal(version + 1, city.TrafficVersion);
            Assert.Equal(0, city.MetroRiders(commuteRoute.Id));
            Assert.Equal(0, city.MetroStationUsage(c));
        }

        [Fact]
        public void MetroCatchmentIncludesEightTileWalkButExcludesNine()
        {
            int length = 42;
            var (x, z) = FindLand(196, 6, length);
            var cells = new Dictionary<(int, int), CityCell> { [(x + 1, z)] = Plant };
            for (int i = 0; i < length; i++) cells[(x + 2, z + i)] = Road;
            cells[(x + 3, z + 1)] = Apartment(3);
            cells[(x + 3, z + 39)] = Factory();
            var city = City(cells);
            int reachable = Station(city, x + 1, z + 7);
            int tooFar = Station(city, x + 1, z + 8);
            int jobs = Station(city, x + 1, z + 39);
            Assert.True(city.TryCreateMetroRoute(new[] { tooFar, jobs }));
            city.Tick();
            Assert.Equal(0, city.MetroRiders(Assert.Single(city.MetroRoutes).Id));
            Assert.True(city.TryCreateMetroRoute(new[] { reachable, jobs }));
            city.Tick();
            Assert.True(city.MetroRiders(city.MetroRoutes[1].Id) > 0);
        }

        [Fact]
        public void MetroAndBusShareCommutersAndJobOpenings()
        {
            var city = Street(54, out int x, out int z, commutes: true);
            int a = Station(city, x + 1, z + 4), b = Station(city, x + 1, z + 49);
            Assert.True(city.TryCreateMetroRoute(new[] { a, b }));
            Assert.True(city.TrySetCell(x + 1, z + 5, CellType.CivicService, BuildingModel.BusStop));
            Assert.True(city.TrySetCell(x + 1, z + 48, CellType.CivicService, BuildingModel.BusStop));
            Assert.True(city.TrySetCell(x + 1, z + 10, CellType.CivicService, BuildingModel.BusDepot));
            Assert.True(city.TryCreateBusRoute(new[] { CitySimulation.CellIndex(x + 1, z + 5), CitySimulation.CellIndex(x + 1, z + 48) }));
            city.Tick();
            int metro = city.MetroRiders(Assert.Single(city.MetroRoutes).Id);
            int bus = city.BusRiders(Assert.Single(city.BusRoutes).Id);
            Assert.Equal(CitySimulation.MetroCapacity, metro);
            Assert.InRange(bus, 1, CitySimulation.BusCapacity);
            Assert.InRange(metro + bus, 1, System.Math.Min(city.Workers, city.Jobs));
            Assert.Equal(metro, city.MetroStationUsage(a));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void BusMetroTransferRequiresBothActiveLinesAndReservesBothLegs(bool startsOnMetro)
        {
            var (x, z) = FindLand(196, 8, 52);
            var cells = new Dictionary<(int, int), CityCell>();
            int street = x + 3;
            for (int i = 0; i <= 19; i++) cells[(street, z + i)] = Road;
            for (int i = 23; i <= 50; i++) cells[(street, z + i)] = Road;
            cells[(street - 1, z + 1)] = Plant;
            cells[(street - 1, z + 49)] = Plant;
            for (int i = 2; i <= 6; i++)
            {
                cells[(street + 1, z + i)] = startsOnMetro ? Factory() : Apartment(3);
                cells[(street + 1, z + 50 - i)] = startsOnMetro ? Apartment(3) : Factory();
            }

            var city = City(cells);
            Assert.True(city.TrySetCell(street - 1, z + 9, CellType.CivicService, BuildingModel.BusDepot));
            Assert.True(city.TrySetCell(street - 1, z + 5, CellType.CivicService, BuildingModel.BusStop));
            Assert.True(city.TrySetCell(street, z + 20, CellType.CivicService, BuildingModel.BusStop));
            Assert.True(city.TryCreateBusRoute(new[]
            {
                CitySimulation.CellIndex(street - 1, z + 5),
                CitySimulation.CellIndex(street, z + 20)
            }));
            int bus = Assert.Single(city.BusRoutes).Id;
            int metroA = Station(city, street, z + 22);
            int metroB = Station(city, street - 1, z + 46);
            Assert.True(city.TryCreateMetroRoute(new[] { metroA, metroB }));
            int metro = Assert.Single(city.MetroRoutes).Id;
            city.Tick();

            int transfers = city.TransferRiders(false, bus);
            Assert.InRange(transfers, 1, CitySimulation.BusCapacity);
            Assert.Equal(transfers, city.TransferRiders(true, metro));
            Assert.Equal(transfers, city.BusRiders(bus));
            Assert.Equal(transfers, city.MetroRiders(metro));
            Assert.True(city.TryRemoveBusRoute(bus));
            city.Tick();
            Assert.Equal(0, city.TransferRiders(true, metro));
            Assert.Equal(0, city.MetroRiders(metro));
        }

        private static CitySimulation Street(int length, out int x, out int z, bool commutes = false)
        {
            (x, z) = FindLand(196, 6, length);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int i = 0; i < length; i++) cells[(x + 2, z + i)] = Road;
            if (commutes)
            {
                cells[(x + 1, z)] = Plant;
                for (int i = 1; i <= 8; i++)
                {
                    cells[(x + 3, z + i)] = Apartment(3);
                    cells[(x + 3, z + length - 1 - i)] = Factory();
                }
            }
            return City(cells);
        }

        private static int Station(CitySimulation city, int x, int z)
        {
            Assert.True(city.TrySetCell(x, z, CellType.CivicService, BuildingModel.MetroStation));
            return CitySimulation.CellIndex(x, z);
        }
    }
}
