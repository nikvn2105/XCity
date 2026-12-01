using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class CargoTests
    {
        private static CityCell Shop => new CityCell { Type = CellType.Commercial, Model = BuildingModel.Market, Level = 1, Height = 4f };
        private static CityCell Harbor => new CityCell { Type = CellType.CivicService, Model = BuildingModel.Harbor, Level = 1, Height = 2.4f };

        [Fact]
        public void TrucksDeliverAlongTheTwoWayPedestrianStreet()
        {
            var (x, z) = FindLand(196, 4, 18);
            var cells = new Dictionary<(int, int), CityCell>
            {
                [(x + 3, z + 2)] = Factory(),
                [(x + 3, z + 15)] = Shop
            };
            var city = City(cells);
            var path = new List<(int, int)>();
            for (int dz = 0; dz < 18; dz++) path.Add((x + 1, z + dz));
            Assert.True(city.TryBuildRoad(path, RoadType.Pedestrian));
            city.Tick();
            Assert.False(city.NeedsCargoDelivery(x + 3, z + 15));
            Assert.Equal(1, city.FreightMissions.PendingCount);
            Assert.True(city.FreightMissions.TryDispatch(_ => true, out var delivery));
            Assert.Equal(FreightSource.Industry, delivery.Source);
            Assert.Equal(CitySimulation.CellIndex(x + 3, z + 2), delivery.Origin);
            Assert.Equal(CitySimulation.CellIndex(x + 3, z + 15), delivery.Destination);
            Assert.Equal(1, city.GetCargoTraffic(x + 2, z + 10));
            Assert.Equal(RoadConnections.North, city.GetCargoExits(x + 2, z + 10, out _));
        }

        [Fact]
        public void ConnectedStoresReceiveFreightAndDisconnectionCutsBothBusinessTaxes()
        {
            var (x, z) = FindLand(196, 3, 24);
            var cells = Street(x, z, 24);
            cells[(x, z + 2)] = Factory();
            cells[(x + 2, z + 4)] = Apartment(3);
            cells[(x, z)] = Plant;
            cells[(x, z + 21)] = Shop;
            cells[(x + 2, z + 19)] = Apartment(3);
            cells[(x, z + 23)] = Plant;

            var connected = WithEducatedWorkforce();
            connected.Tick();
            Assert.False(connected.CannotShipCargo(x, z + 2));
            Assert.False(connected.NeedsCargoDelivery(x, z + 21));
            Assert.True(connected.LastBudget.IndustrialTax > 0);
            Assert.True(connected.LastBudget.CommercialTax > 0);

            cells.Remove((x + 1, z + 12));
            var disconnected = WithEducatedWorkforce();
            disconnected.Tick();
            Assert.True(disconnected.CannotShipCargo(x, z + 2));
            Assert.True(disconnected.NeedsCargoDelivery(x, z + 21));
            Assert.Equal(100, disconnected.EmploymentAt(x, z + 2));
            Assert.Equal(100, disconnected.EmploymentAt(x, z + 21));
            Assert.Equal(connected.LastBudget.IndustrialTax * 75 / 100, disconnected.LastBudget.IndustrialTax);
            Assert.Equal(connected.LastBudget.CommercialTax * 75 / 100, disconnected.LastBudget.CommercialTax);
            GrowthPressure clear = Assert.Single(connected.CreateSnapshot().growthPressure);
            GrowthPressure blocked = Assert.Single(disconnected.CreateSnapshot().growthPressure);
            Assert.Equal(0, clear.shopShortage);
            Assert.Equal(0, clear.blockedFreight);
            Assert.True(blocked.shopShortage > 0);
            Assert.True(blocked.blockedFreight > 0);
            Assert.True(disconnected.CommercialDemand < connected.CommercialDemand);

            CitySimulation WithEducatedWorkforce()
            {
                var snapshot = City(cells).CreateSnapshot();
                snapshot.homeEducation = new[]
                {
                    new HomeEducationData { index = CitySimulation.CellIndex(x + 2, z + 4), level = 1 },
                    new HomeEducationData { index = CitySimulation.CellIndex(x + 2, z + 19), level = 1 }
                };
                Assert.True(CitySimulation.TryRestore(snapshot, out var result));
                return result;
            }
        }

        [Theory]
        [InlineData(RoadType.Street, 6)]
        [InlineData(RoadType.Avenue, 3)]
        [InlineData(RoadType.OneWay, 4)]
        public void OneTruckCountsAsTwoCarsAndRespectsCapacity(RoadType roadType, int expectedLoad)
        {
            var (x, z) = FindLand(196, 3, 18);
            var cells = Street(x, z, 18, roadType);
            cells[(x, z + 2)] = Factory();
            var noFreight = City(cells);
            Assert.Equal(0, noFreight.GetTrafficLoad(x + 1, z + 10));

            cells[(x, z + 15)] = Shop;
            var freight = City(cells);
            Assert.Equal(1, freight.GetCargoTraffic(x + 1, z + 10));
            Assert.Equal(expectedLoad, freight.GetTrafficLoad(x + 1, z + 10));
            Assert.Equal(RoadConnections.North, freight.GetCargoExits(x + 1, z + 10, out int truckShare));
            Assert.Equal(100, truckShare);

            if (roadType != RoadType.OneWay) return;
            cells.Remove((x, z + 2));
            cells.Remove((x, z + 15));
            cells[(x, z + 15)] = Factory();
            cells[(x, z + 2)] = Shop;
            var reverse = City(cells);
            Assert.True(reverse.CannotShipCargo(x, z + 15));
            Assert.True(reverse.NeedsCargoDelivery(x, z + 2));
            Assert.Equal(0, reverse.GetTrafficLoad(x + 1, z + 10));
        }

        [Fact]
        public void ShopWithNearestAvailableEntranceReceivesTheOnlyShipment()
        {
            var (x, z) = FindLand(196, 3, 18);
            var cells = Street(x, z, 18);
            cells[(x, z + 2)] = Factory();
            cells[(x, z + 5)] = Shop;
            cells[(x, z + 15)] = Shop;
            var city = City(cells);
            Assert.False(city.NeedsCargoDelivery(x, z + 5));
            Assert.True(city.NeedsCargoDelivery(x, z + 15));
            Assert.Equal(0, city.GetCargoTraffic(x + 1, z + 14));
        }

        [Fact]
        public void FreightBeyondTheRoadSearchLimitDoesNotServeEitherLot()
        {
            var (x, z) = FindLand(196, 3, 146);
            var cells = Street(x, z, 146);
            cells[(x, z)] = Factory();
            cells[(x, z + 145)] = Shop;
            var city = City(cells);
            Assert.True(city.CannotShipCargo(x, z));
            Assert.True(city.NeedsCargoDelivery(x, z + 145));
        }

        [Fact]
        public void HarborExportsSurplusForIncomeAndSuppliesShopsWithoutIndustry()
        {
            var (x, z, dx, dz) = CoastalStreet();
            var cells = new Dictionary<(int, int), CityCell>
            {
                [(x, z)] = Harbor,
                [(x + dx, z + dz)] = Road,
                [(x + 2 * dx, z + 2 * dz)] = Road,
                [(x + 3 * dx, z + 3 * dz)] = Factory()
            };
            var exporter = City(cells);
            exporter.Tick();
            Assert.False(exporter.CannotShipCargo(x + 3 * dx, z + 3 * dz));
            Assert.Equal(1, exporter.CargoExports);
            Assert.Equal(CitySimulation.CargoExportIncome, exporter.LastBudget.CargoExportIncome);
            Assert.Equal(exporter.LastBudget.Income - exporter.LastBudget.Spending, exporter.LastNetIncome);
            Assert.Equal(1, exporter.GetCargoTraffic(x + dx, z + dz));

            cells[(x + 3 * dx, z + 3 * dz)] = Shop;
            var importer = City(cells);
            Assert.False(importer.NeedsCargoDelivery(x + 3 * dx, z + 3 * dz));
            Assert.Equal(0, importer.CargoExports);
            Assert.Equal(1, importer.GetCargoTraffic(x + dx, z + dz));
        }

        [Fact]
        public void DeferredRefreshPublishesFreightAndWarningsAtomicallyAndReloadRebuildsThem()
        {
            var (x, z) = FindLand(196, 3, 24);
            var cells = Street(x, z, 24);
            cells[(x, z + 2)] = Factory();
            cells[(x, z + 21)] = Shop;
            var city = City(cells, deferTraffic: true);
            while (!city.AdvanceTraffic(5))
                Assert.Equal(0, city.GetCargoTraffic(x + 1, z + 10));
            Assert.Equal(1, city.GetCargoTraffic(x + 1, z + 10));

            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var restored));
            Assert.Equal(1, restored.GetCargoTraffic(x + 1, z + 10));
            Assert.False(restored.NeedsCargoDelivery(x, z + 21));

            Assert.True(city.TrySetCell(x + 1, z + 12, CellType.Empty));
            while (!city.AdvanceTraffic(5)) Assert.False(city.NeedsCargoDelivery(x, z + 21));
            Assert.True(city.CannotShipCargo(x, z + 2));
            Assert.True(city.NeedsCargoDelivery(x, z + 21));
            Assert.Equal(0, city.GetCargoTraffic(x + 1, z + 10));
        }

        [Fact]
        public async Task CargoOnlyWorkerDiscardsStaleResultsAfterARoadEdit()
        {
            const int length = 104;
            var (x, z) = FindLand(196, 3, length);
            var cells = Street(x, z, length, RoadType.OneWay);
            for (int i = 0; i < length; i++) cells[(x, z + i)] = i % 2 == 0 ? Factory() : Shop;
            var city = City(cells, deferTraffic: true);

            Assert.False(city.AdvanceTrafficFrame()); // More than 48 independent cargo clusters.
            Assert.Equal(0, city.TrafficVersion);
            Assert.True(city.TrySetCell(x + 1, z + 1, CellType.Empty));

            var timeout = Stopwatch.StartNew();
            while (!city.AdvanceTrafficFrame())
            {
                Assert.Equal(0, city.TrafficVersion);
                Assert.True(timeout.ElapsedMilliseconds < 10000, "Cargo worker did not finish after the road edit.");
                await Task.Delay(1);
            }
            Assert.Equal(1, city.TrafficVersion);
            Assert.True(city.CannotShipCargo(x, z));
            Assert.True(city.NeedsCargoDelivery(x, z + 1));
            Assert.Equal(0, city.GetCargoTraffic(x + 1, z));
            Assert.Equal(1, city.GetCargoTraffic(x + 1, z + 2));
        }

        private static Dictionary<(int X, int Z), CityCell> Street(int x, int z, int length, RoadType type = RoadType.Street)
        {
            var cells = new Dictionary<(int X, int Z), CityCell>();
            for (int i = 0; i < length; i++)
                cells[(x + 1, z + i)] = new CityCell
                {
                    Type = CellType.Road, RoadType = type,
                    OneWayExit = type == RoadType.OneWay ? RoadConnections.North : RoadConnections.None
                };
            return cells;
        }

        private static (int X, int Z, int Dx, int Dz) CoastalStreet()
        {
            for (int x = 4; x < CitySimulation.GridSize - 4; x++)
            for (int z = 4; z < CitySimulation.GridSize - 4; z++)
            {
                if (!CitySimulation.IsBuildable(x, z) ||
                    !CitySimulation.TryHarborFacing(x, z, out _, out int wx, out int wz)) continue;
                int dx = x - wx, dz = z - wz;
                if (CitySimulation.IsBuildable(x + dx, z + dz) &&
                    CitySimulation.IsBuildable(x + 2 * dx, z + 2 * dz) &&
                    CitySimulation.IsBuildable(x + 3 * dx, z + 3 * dz, CellType.Industrial))
                    return (x, z, dx, dz);
            }
            throw new System.InvalidOperationException("No shore with three buildable tiles inland.");
        }
    }
}
