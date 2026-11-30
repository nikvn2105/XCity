using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class FarmDeliveryTests : IDisposable
    {
        private readonly int _x, _z;
        private const int WarehouseOffset = 18;

        public FarmDeliveryTests()
        {
            WorldTerrain.Use(MapSpec.Classic);
            (_x, _z) = FindLand(205, 32, 10);
        }

        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Fact]
        public void HarvestFillsStorageButOnlySuccessfulMarketDeliveryEarnsIncome()
        {
            var city = Create(farms: true);
            int opening = city.Money;
            Assert.Equal(0, city.GetFarmWarehouseReport(Warehouse).Stock);
            Assert.Equal(0, city.GetFarmReport(_x, _z).Accepted);
            Assert.Equal(opening, city.Money);
            city.Tick();
            var stored = city.GetFarmWarehouseReport(Warehouse);
            Assert.InRange(stored.Received, 1, CitySimulation.FarmWarehouseCapacity);
            Assert.Equal(stored.Received, stored.Stock);
            Assert.False(stored.HasMarketRoute);
            Assert.Equal(0, stored.Delivered);
            Assert.Equal(0, city.LastBudget.FarmIncome);
            Assert.Equal(0, city.GetFarmWarehouseReport(Warehouse).Delivered);

            var connected = WithMarkets(city, (23, BuildingModel.Market));
            connected.Tick();
            var report = connected.GetFarmWarehouseReport(Warehouse);
            Assert.True(report.HasMarketRoute);
            Assert.Equal(32, report.Delivered);
            Assert.Equal(report.Delivered, connected.LastBudget.FarmIncome);
            Assert.Equal(32, connected.ProduceMarketReceived(Market(23)));
            Assert.Equal(stored.Stock + report.Received - 32, report.Stock);
        }

        [Fact]
        public void ChoosesNearestMarketAndBreaksTiesByTileWithOneSharedDemandPerMarket()
        {
            var city = WithMarkets(Create(), (15, BuildingModel.Market), (22, BuildingModel.NightMarket), (28, BuildingModel.Market));
            city = WithStock(city, 80);
            city.Tick();

            Assert.Equal(80, city.LastBudget.FarmIncome);
            Assert.Equal(0, city.GetFarmWarehouseReport(Warehouse).Stock);
            Assert.Collection(city.FarmShipments, delivery => Check(delivery, 15, 32),
                delivery => Check(delivery, 22, 32), delivery => Check(delivery, 28, 16));
            Assert.Equal(32, city.ProduceMarketReceived(Market(22)));

            void Check(FarmShipment shipment, int offset, int amount)
            {
                Assert.Equal(Warehouse, shipment.Warehouse);
                Assert.Equal(Market(offset), shipment.Market);
                Assert.Equal(amount, shipment.Units);
                int road = shipment.Road;
                foreach (int step in shipment.Directions)
                    road += step == 0 ? -CitySimulation.GridSize : step == 1 ? CitySimulation.GridSize : step == 2 ? -1 : 1;
                Assert.Equal(Index(_x + offset, _z - 1), road);
            }
        }

        [Fact]
        public void MultipleWarehousesCannotDoubleFillOneMarket()
        {
            var city = WithMarkets(Create(), (23, BuildingModel.NightMarket));
            int other = Market(26);
            Assert.True(city.TrySetCell(_x + 26, _z, CellType.CivicService, BuildingModel.FarmWarehouse));
            var save = city.CreateSnapshot();
            save.farmStock = new[]
            {
                new SavedFarmStock { warehouse = Warehouse, stock = 12 },
                new SavedFarmStock { warehouse = other, stock = 48 }
            };
            Assert.True(CitySimulation.TryRestore(save, out city, deferTraffic: true));
            city.Tick();

            Assert.Equal(32, city.LastBudget.FarmIncome);
            Assert.Equal(32, city.ProduceMarketReceived(Market(23)));
            Assert.Equal(12, city.GetFarmWarehouseReport(Warehouse).Delivered);
            Assert.Equal(20, city.GetFarmWarehouseReport(other).Delivered);
            Assert.Equal(28, city.GetFarmWarehouseReport(other).Stock);
            Assert.True(city.GetFarmWarehouseReport(other).MarketDemandMet);
            Assert.False(city.GetFarmWarehouseReport(Warehouse).MarketDemandMet);
        }

        [Fact]
        public void FullStorageRejectsExcessEvenWhenTheNewMarketFreesSpaceLaterThatTick()
        {
            var city = Create(farms: true);
            for (int i = 0; i < 6; i++)
            {
                city.Tick();
                Assert.InRange(city.GetFarmWarehouseReport(Warehouse).Received, 0, 96);
            }
            var full = city.GetFarmWarehouseReport(Warehouse);
            Assert.Equal(192, full.Stock);
            Assert.Equal(0, full.Received);
            Assert.Equal(0, city.GetFarmReport(_x, _z).Accepted);
            Assert.Equal(FarmDeliveryIssue.WarehouseFull, city.GetFarmReport(_x, _z).Issue);

            city = WithMarkets(city, (23, BuildingModel.Market));
            city.Tick();
            var freed = city.GetFarmWarehouseReport(Warehouse);
            Assert.Equal(0, freed.Received);
            Assert.Equal(32, freed.Delivered);
            Assert.Equal(160, freed.Stock);
            city.Tick();
            Assert.InRange(city.GetFarmWarehouseReport(Warehouse).Received, 1, 32);
        }

        [Fact]
        public void ReconnectingARoadReleasesStoredStockOnceAndOneWayCanBlockDelivery()
        {
            var city = WithStock(WithMarkets(Create(), (24, BuildingModel.Market)), 100);
            Assert.True(city.TrySetCell(_x + 21, _z - 1, CellType.Empty));
            city.Tick();
            Assert.Equal(0, city.LastBudget.FarmIncome);
            Assert.Equal(100, city.GetFarmWarehouseReport(Warehouse).Stock);
            Assert.False(city.GetFarmWarehouseReport(Warehouse).HasMarketRoute);

            Assert.True(city.TryUndoBuild());
            city.Tick();
            Assert.Equal(32, city.LastBudget.FarmIncome);
            Assert.Equal(68, city.GetFarmWarehouseReport(Warehouse).Stock);

            Assert.True(city.TryBuildRoad(new[] { (_x + 22, _z - 1), (_x + 21, _z - 1), (_x + 20, _z - 1) },
                RoadType.OneWay));
            city.Tick();
            Assert.Equal(0, city.LastBudget.FarmIncome);
            Assert.Equal(68, city.GetFarmWarehouseReport(Warehouse).Stock);
            Assert.False(city.GetFarmWarehouseReport(Warehouse).HasMarketRoute);
            Assert.Empty(city.FarmShipments);

            Assert.True(city.TryUndoBuild());
            city.Tick();
            Assert.Equal(32, city.LastBudget.FarmIncome);
            Assert.Equal(36, city.GetFarmWarehouseReport(Warehouse).Stock);
        }

        [Fact]
        public void PedestrianStreetBlocksFarmFreightWithoutChangingOtherCargoRules()
        {
            var city = WithStock(WithMarkets(Create(), (24, BuildingModel.Market)), 48);
            var path = new[] { (_x + 20, _z - 1), (_x + 21, _z - 1), (_x + 22, _z - 1) };
            Assert.True(city.TryBuildRoad(path, RoadType.Pedestrian));
            city.Tick();
            Assert.Equal(0, city.LastBudget.FarmIncome);
            Assert.Equal(48, city.GetFarmWarehouseReport(Warehouse).Stock);
            Assert.False(city.GetFarmWarehouseReport(Warehouse).HasMarketRoute);
        }

        [Fact]
        public void DestroyingAWarehouseDiscardsStockAndUndoRestoresOnlyUndeliveredStock()
        {
            var city = WithStock(WithMarkets(Create(), (24, BuildingModel.Market)), 80);
            city.Tick();
            Assert.Equal(32, city.LastBudget.FarmIncome);
            Assert.True(city.TrySetCell(_x + WarehouseOffset, _z, CellType.Empty));
            city.Tick();
            Assert.Equal(0, city.LastBudget.FarmIncome);
            Assert.Equal(0, city.ProduceMarketReceived(Market(24)));
            Assert.Null(city.CreateSnapshot().farmStock);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(48, city.GetFarmWarehouseReport(Warehouse).Stock);

            Assert.True(city.TrySetCell(_x + 24, _z, CellType.Empty));
            city.Tick();
            Assert.Equal(0, city.LastBudget.FarmIncome);
            Assert.Equal(48, city.GetFarmWarehouseReport(Warehouse).Stock);
        }

        [Fact]
        public void SaveRoundTripResumesDeterministicallyAndOlderSavesStartWithEmptyWarehouses()
        {
            var city = WithStock(WithMarkets(Create(), (24, BuildingModel.Market)), 80);
            city.Tick();
            var options = new JsonSerializerOptions { IncludeFields = true };
            var save = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
            Assert.Equal(CitySimulation.CurrentSchemaVersion, save.schemaVersion);
            Assert.Equal(48, Assert.Single(save.farmStock).stock);

            Assert.True(CitySimulation.TryRestore(save, out var loaded, deferTraffic: true));
            Assert.Equal(city.Money, loaded.Money);
            Assert.Equal(48, loaded.GetFarmWarehouseReport(Warehouse).Stock);
            Assert.Equal(0, loaded.ProduceMarketReceived(Market(24)));
            Assert.Null(loaded.FarmShipments);

            for (int i = 0; i < 4; i++)
            {
                city.Tick();
                loaded.Tick();
                Assert.Equal(city.Money, loaded.Money);
                Assert.Equal(city.LastBudget.FarmIncome, loaded.LastBudget.FarmIncome);
                Assert.Equal(city.GetFarmWarehouseReport(Warehouse).Stock, loaded.GetFarmWarehouseReport(Warehouse).Stock);
                Assert.Equal(city.CreateSnapshot().randomState, loaded.CreateSnapshot().randomState);
            }
            Assert.Equal(0, loaded.GetFarmWarehouseReport(Warehouse).Stock);

            save.schemaVersion = 37;
            save.farmStock = null;
            Assert.True(CitySimulation.TryRestore(save, out var legacy, deferTraffic: true));
            Assert.Equal(save.money, legacy.Money);
            Assert.Equal(BuildingModel.FarmWarehouse, legacy.GetCell(_x + WarehouseOffset, _z).Model);
            Assert.Equal(0, legacy.GetFarmWarehouseReport(Warehouse).Stock);
        }

        private CitySimulation Create(bool farms = false)
        {
            var city = new CitySimulation { DeferTraffic = true };
            var saved = city.CreateSnapshot();
            saved.money = 50000;
            saved.peakPopulation = 3000;
            Assert.True(CitySimulation.TryRestore(saved, out city, deferTraffic: true));
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 31).Select(dx => (_x + dx, _z - 1)), RoadType.Street));
            Assert.True(city.TrySetCell(_x + 1, _z - 2, CellType.PowerPlant));
            Assert.True(city.TrySetCell(_x + WarehouseOffset, _z, CellType.CivicService, BuildingModel.FarmWarehouse));
            if (!farms) return city;
            var selection = new List<int>();
            for (int dx = 0; dx <= 12; dx += 4)
            {
                int x = _x + dx;
                Assert.True(city.TrySetCell(x, _z, CellType.CivicService, BuildingModel.VegetableFarm));
                Assert.True(city.TryAddFarmFields(Index(x, _z), x, _z + 1, x + 3, _z + 4, selection));
            }
            return city;
        }

        private CitySimulation WithMarkets(CitySimulation city, params (int Offset, BuildingModel Model)[] markets)
        {
            foreach (var market in markets)
                Assert.True(city.TrySetCell(_x + market.Offset, _z, CellType.Commercial, market.Model));
            var save = city.CreateSnapshot();
            foreach (var market in markets)
            {
                int index = Array.BinarySearch(save.cellIndices, Market(market.Offset));
                save.cells[index].Level = 1;
                save.cells[index].Height = BuildingCatalog.Get(market.Model).Height;
            }
            Assert.True(CitySimulation.TryRestore(save, out CitySimulation loaded, deferTraffic: true));
            return loaded;
        }

        private CitySimulation WithStock(CitySimulation city, int stock)
        {
            var save = city.CreateSnapshot();
            save.farmStock = new[] { new SavedFarmStock { warehouse = Warehouse, stock = stock } };
            Assert.True(CitySimulation.TryRestore(save, out var loaded, deferTraffic: true));
            return loaded;
        }

        private int Warehouse => Market(WarehouseOffset);
        private int Market(int offset) => Index(_x + offset, _z);
        private static int Index(int x, int z) => CitySimulation.CellIndex(x, z);
    }
}
