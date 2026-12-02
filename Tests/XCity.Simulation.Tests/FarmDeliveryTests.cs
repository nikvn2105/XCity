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
        public void HarvestedRiceCanEnterTheMillWhileVegetablesCannot()
        {
            var city = WithMarkets(Create(), (26, BuildingModel.Market));
            int mill = Market(22);
            Assert.True(city.TrySetCell(_x + 22, _z, CellType.CivicService, BuildingModel.RiceMill));
            Assert.True(city.TrySetCell(_x + 3, _z, CellType.CivicService, BuildingModel.RiceFarm));
            Assert.True(city.TryAddFarmFields(Market(3), _x + 3, _z + 1, _x + 3, _z + 1, new List<int>()));
            Assert.True(city.TrySetCell(_x + 7, _z, CellType.CivicService, BuildingModel.VegetableFarm));
            Assert.True(city.TryAddFarmFields(Market(7), _x + 7, _z + 1, _x + 7, _z + 1, new List<int>()));
            city.Tick();
            int rice = city.GetFarmReport(_x + 3, _z).Accepted;
            int vegetables = city.GetFarmReport(_x + 7, _z).Accepted;
            Assert.True(rice > 0 && vegetables > 0);
            Assert.Equal(rice, city.GetFarmWarehouseReport(mill).Stock);
            Assert.Equal(vegetables, city.ProduceMarketReceived(Market(26)));
            Assert.Equal(vegetables, city.LastBudget.FarmIncome);
        }

        [Fact]
        public void RiceTruckSaveResumesTheReservedDeliveryAndOnlyArrivalEarnsRevenue()
        {
            var city = WithMarkets(Create(), (26, BuildingModel.NightMarket));
            int mill = Market(22);
            Assert.True(city.TrySetCell(_x + 22, _z, CellType.CivicService, BuildingModel.RiceMill));
            city = WithStock(city, 24, rice: 24);
            city.Tick();

            Assert.Equal(0, city.LastBudget.FarmIncome);
            Assert.Equal(0, city.GetFarmWarehouseReport(Warehouse).Stock);
            Assert.Equal(24, city.GetFarmWarehouseReport(mill).Stock);
            Assert.Equal(24, city.GetFarmWarehouseReport(mill).Received);
            var intake = Assert.Single(city.FarmShipments);
            Assert.Equal((Warehouse, mill, 24), (intake.Warehouse, intake.Market, intake.Units));
            CheckInspectedRoads(city, intake);
            var view = new FarmDeliveryInspection();
            Assert.True(view.Open(city, Warehouse));
            Assert.Equal(mill, Assert.Single(view.Rows).Market);

            city.Tick();
            var loaded = city.RiceTrucks[mill];
            Assert.Equal(RiceTruckPhase.Loading, loaded.State.phase);
            Assert.Equal(24, city.RiceTruckMarketReserved(Market(26)));
            Assert.Equal(0, city.LastBudget.FarmIncome);
            Assert.Equal(0, city.ProduceMarketRiceReceived(Market(26)));
            Assert.True(view.Open(city, Market(26)));
            Assert.True(Assert.Single(view.Rows).InTransit);
            var save = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(save);
            Assert.True(CitySimulation.TryRestore(save, out var restored, deferTraffic: true));
            AdvanceUntil(restored, () => restored.LastBudget.FarmIncome != 0);
            Assert.Equal(48, restored.LastBudget.FarmIncome);
            Assert.Equal(24, restored.ProduceMarketRiceReceived(Market(26)));
            Assert.Equal(0, restored.GetFarmWarehouseReport(mill).Stock);
            Assert.Equal(24, restored.RecentLogistics.Totals.milledRiceUnits);
            Assert.Equal(24, restored.RecentLogistics.Totals.farmUnits);
            Assert.True(view.Open(restored, Market(26)));
            CheckInspectedRoads(restored, Assert.Single(view.Rows));
            Assert.Equal(mill, view.Selected.Value.Warehouse);
            Assert.Equal(RiceTruckPhase.LeavingMarket, restored.RiceTrucks[mill].State.phase);
            AdvanceUntil(restored, () => !restored.RiceTrucks.ContainsKey(mill));
            Assert.Equal(0, restored.LastBudget.FarmIncome);
            Assert.Equal(24, restored.RecentLogistics.Totals.milledRiceUnits);
        }

        [Fact]
        public void MilledStockWaitsForRoadAndUndoRestoresOnlyUnsoldStock()
        {
            var city = WithMarkets(Create(), (26, BuildingModel.Market));
            int mill = Market(22);
            Assert.True(city.TrySetCell(_x + 22, _z, CellType.CivicService, BuildingModel.RiceMill));
            city = WithStock(city, 24, rice: 24);
            city.Tick();
            Assert.True(city.TrySetCell(_x + 24, _z - 1, CellType.Empty));
            city.Tick();
            Assert.Equal(0, city.LastBudget.FarmIncome);
            Assert.Equal(24, city.GetFarmWarehouseReport(mill).Stock);
            Assert.True(city.TrySetCell(_x + 22, _z, CellType.Empty));
            Assert.Null(city.CreateSnapshot().farmStock);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(24, city.GetFarmWarehouseReport(mill).Stock);
            Assert.True(city.TryUndoBuild());
            AdvanceUntil(city, () => city.LastBudget.FarmIncome != 0);
            Assert.Equal(48, city.LastBudget.FarmIncome);
            Assert.Equal(0, city.GetFarmWarehouseReport(mill).Stock);
        }

        [Fact]
        public void RawMixedStockAndMilledRiceShareTheSameMarketLimit()
        {
            var city = WithMarkets(Create(), (26, BuildingModel.Market));
            int mill = Market(22);
            Assert.True(city.TrySetCell(_x + 22, _z, CellType.CivicService, BuildingModel.RiceMill));
            var save = city.CreateSnapshot();
            save.farmStock = new[]
            {
                new SavedFarmStock { warehouse = Warehouse, stock = 50 },
                new SavedFarmStock { warehouse = mill, stock = 24 }
            };
            Assert.True(CitySimulation.TryRestore(save, out city, deferTraffic: true));
            city.Tick();
            Assert.Equal(8, city.ProduceMarketReceived(Market(26)));
            Assert.Equal(24, city.RiceTruckMarketReserved(Market(26)));
            Assert.Equal(8, city.LastBudget.FarmIncome);
            Assert.Equal(42, city.GetFarmWarehouseReport(Warehouse).Stock);
            AdvanceUntil(city, () => city.ProduceMarketRiceReceived(Market(26)) != 0);
            Assert.InRange(city.ProduceMarketReceived(Market(26)), 24, 32);
            Assert.Equal(24, city.ProduceMarketRiceReceived(Market(26)));
            Assert.Equal(0, city.GetFarmWarehouseReport(mill).Received);
        }

        [Fact]
        public void MultipleMillsReserveOnlyRealMarketDemandAndWaitForAFreeTruck()
        {
            var city = WithMarkets(Create(), (27, BuildingModel.Market));
            int[] mills = { Market(11), Market(14), Market(22) };
            foreach (int offset in new[] { 11, 14, 22 })
                Assert.True(city.TrySetCell(_x + offset, _z, CellType.CivicService, BuildingModel.RiceMill));
            var save = city.CreateSnapshot();
            save.farmStock = mills.Select(mill => new SavedFarmStock { warehouse = mill, stock = 48 }).ToArray();
            Assert.True(CitySimulation.TryRestore(save, out city, deferTraffic: true));
            city.Tick();

            Assert.Equal(2, city.RiceTrucks.Count);
            Assert.Equal(24, city.RiceTrucks[mills[0]].State.units);
            Assert.Equal(8, city.RiceTrucks[mills[1]].State.units);
            Assert.Equal(48, city.GetFarmWarehouseReport(mills[2]).Stock);
            Assert.Equal(32, city.RiceTruckMarketReserved(Market(27)));
            Assert.Equal(0, city.LastBudget.FarmIncome);
            var trip = city.RiceTrucks[mills[0]];
            AdvanceUntil(city, () => !trip.GoingToMarket);
            Assert.Same(trip, city.RiceTrucks[mills[0]]);
            Assert.True(city.GetFarmWarehouseReport(mills[0]).Stock > 0);
        }

        [Fact]
        public void LoadedTruckWaitsForARepairedRoadThenReturnsAfterDelivery()
        {
            var city = WithMarkets(Create(), (26, BuildingModel.Market));
            int mill = Market(22);
            Assert.True(city.TrySetCell(_x + 22, _z, CellType.CivicService, BuildingModel.RiceMill));
            var save = city.CreateSnapshot();
            save.farmStock = new[] { new SavedFarmStock { warehouse = mill, stock = 24 } };
            Assert.True(CitySimulation.TryRestore(save, out city, deferTraffic: true));
            city.Tick();
            var trip = city.RiceTrucks[mill];
            city.Tick();
            Assert.True(city.TrySetCell(_x + 24, _z - 1, CellType.Empty));
            city.Tick();
            Assert.True(trip.Waiting);
            Assert.Equal(24, trip.State.units);
            Assert.Equal(0, city.LastBudget.FarmIncome);
            int stoppedAt = trip.State.road;
            city.Tick();
            Assert.Equal(stoppedAt, trip.State.road);

            Assert.True(city.TryUndoBuild());
            AdvanceUntil(city, () => city.LastBudget.FarmIncome != 0);
            Assert.Equal(48, city.LastBudget.FarmIncome);
            Assert.Same(trip, city.RiceTrucks[mill]);
            AdvanceUntil(city, () => !city.RiceTrucks.ContainsKey(mill));
            Assert.Equal(0, city.LastBudget.FarmIncome);
        }

        [Fact]
        public void DemolishedMarketReleasesReservationAndReroutesTheSameLoad()
        {
            var city = WithMarkets(Create(), (26, BuildingModel.Market), (29, BuildingModel.NightMarket));
            int mill = Market(22);
            Assert.True(city.TrySetCell(_x + 22, _z, CellType.CivicService, BuildingModel.RiceMill));
            var save = city.CreateSnapshot();
            save.farmStock = new[] { new SavedFarmStock { warehouse = mill, stock = 24 } };
            Assert.True(CitySimulation.TryRestore(save, out city, deferTraffic: true));
            city.Tick();
            var trip = city.RiceTrucks[mill];
            Assert.Equal(Market(26), trip.State.market);
            Assert.True(city.TrySetCell(_x + 26, _z, CellType.Empty));
            city.Tick();
            Assert.Same(trip, city.RiceTrucks[mill]);
            Assert.Equal(Market(29), trip.State.market);
            Assert.Equal(0, city.RiceTruckMarketReserved(Market(26)));
            Assert.Equal(24, city.RiceTruckMarketReserved(Market(29)));
            AdvanceUntil(city, () => city.LastBudget.FarmIncome != 0);
            Assert.Equal(48, city.LastBudget.FarmIncome);
            Assert.Equal(24, city.ProduceMarketRiceReceived(Market(29)));
        }

        [Fact]
        public void NoReplacementMarketSendsTheLoadedTruckHomeWithoutRevenue()
        {
            var city = WithMarkets(Create(), (26, BuildingModel.Market));
            int mill = Market(22);
            Assert.True(city.TrySetCell(_x + 22, _z, CellType.CivicService, BuildingModel.RiceMill));
            var save = city.CreateSnapshot();
            save.farmStock = new[] { new SavedFarmStock { warehouse = mill, stock = 24 } };
            Assert.True(CitySimulation.TryRestore(save, out city, deferTraffic: true));
            city.Tick();
            Assert.True(city.TrySetCell(_x + 26, _z, CellType.Empty));
            AdvanceUntil(city, () => !city.RiceTrucks.ContainsKey(mill));
            Assert.Equal(24, city.GetFarmWarehouseReport(mill).Stock);
            Assert.Equal(0, city.RecentLogistics.Totals.milledRiceUnits);
        }

        [Fact]
        public void OneWayTruckUsesADifferentRoadHomeAndWaitsIfThatRoadIsCut()
        {
            var city = WithMarkets(Create(), (26, BuildingModel.Market));
            int mill = Market(22);
            Assert.True(city.TrySetCell(_x + 22, _z, CellType.CivicService, BuildingModel.RiceMill));
            int z = _z - 1;
            Assert.True(city.TryBuildRoad(new[] { (_x + 23, z), (_x + 24, z), (_x + 25, z) }, RoadType.OneWay));
            var save = city.CreateSnapshot();
            save.farmStock = new[] { new SavedFarmStock { warehouse = mill, stock = 24 } };
            Assert.True(CitySimulation.TryRestore(save, out city, deferTraffic: true));
            city.Tick();
            Assert.True(city.RiceTrucks == null || city.RiceTrucks.Count == 0);
            Assert.Equal(24, city.GetFarmWarehouseReport(mill).Stock);

            Assert.True(city.TryBuildRoad(new[] { (_x + 25, z), (_x + 25, z - 1), (_x + 24, z - 1),
                (_x + 23, z - 1), (_x + 22, z - 1), (_x + 22, z) }, RoadType.Street));
            city.Tick();
            var trip = city.RiceTrucks[mill];
            Assert.DoesNotContain(2, trip.Path);
            AdvanceUntil(city, () => city.LastBudget.FarmIncome > 0);
            Assert.Equal(48, city.LastBudget.FarmIncome);

            Assert.True(city.TrySetCell(_x + 24, z - 1, CellType.Empty));
            AdvanceUntil(city, () => trip.Waiting);
            Assert.Equal(RiceTruckPhase.Returning, trip.State.phase);
            Assert.Equal(0, trip.State.units);
            Assert.Same(trip, city.RiceTrucks[mill]);
            Assert.True(city.TryUndoBuild());
            var returnRoads = new HashSet<int>();
            AdvanceUntil(city, () =>
            {
                returnRoads.Add(trip.State.road);
                return !city.RiceTrucks.ContainsKey(mill);
            });
            Assert.Contains(Index(_x + 24, z - 1), returnRoads);
            Assert.Equal(24, city.RecentLogistics.Totals.milledRiceUnits);
        }

        [Fact]
        public void RemovingTheOriginReleasesItsReservationAndUndoRecoversUnsoldRice()
        {
            var city = WithMarkets(Create(), (26, BuildingModel.Market));
            int mill = Market(22);
            Assert.True(city.TrySetCell(_x + 22, _z, CellType.CivicService, BuildingModel.RiceMill));
            var save = city.CreateSnapshot();
            save.farmStock = new[] { new SavedFarmStock { warehouse = mill, stock = 24 } };
            Assert.True(CitySimulation.TryRestore(save, out city, deferTraffic: true));
            city.Tick();
            Assert.Equal(24, city.RiceTruckMarketReserved(Market(26)));
            Assert.True(city.TrySetCell(_x + 22, _z, CellType.Empty));
            Assert.Empty(city.RiceTrucks);
            Assert.Equal(0, city.RiceTruckMarketReserved(Market(26)));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(24, city.GetFarmWarehouseReport(mill).Stock);
            Assert.Empty(city.RiceTrucks);
            Assert.Equal(0, city.LastBudget.FarmIncome);
        }

        private static void AdvanceUntil(CitySimulation city, Func<bool> done)
        {
            for (int i = 0; i < 60 && !done(); i++) city.Tick();
            Assert.True(done());
        }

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
        public void MarketUsesItsAssignedWarehouseBeforeIndustrialTruck()
        {
            var city = WithMarkets(Create(), (23, BuildingModel.Market));
            int factory = Market(12);
            Assert.True(city.TrySetCell(_x + 12, _z, CellType.Industrial));
            var save = city.CreateSnapshot();
            int index = Array.BinarySearch(save.cellIndices, factory);
            save.cells[index].Level = 1;
            save.cells[index].Height = 4f;
            Assert.True(CitySimulation.TryRestore(save, out city, deferTraffic: true));

            var supplied = WithStock(city, 32);
            supplied.DeferTraffic = false;
            supplied.Tick();
            Assert.Equal(Warehouse, Assert.Single(supplied.FarmShipments).Warehouse);
            Assert.Equal(0, supplied.FreightMissions.PendingCount);

            city.DeferTraffic = false;
            city.Tick();
            Assert.True(city.FreightMissions.TryDispatch(_ => true, out var order));
            Assert.Equal((FreightSource.Industry, factory, Market(23)), (order.Source, order.Origin, order.Destination));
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
            Assert.True(city.TryFindLogisticsIssue(out int issueAt, out var issue));
            Assert.Equal((Warehouse, LogisticsIssue.NoMarketRoute), (issueAt, issue));

            Assert.True(city.TryUndoBuild());
            city.Tick();
            Assert.Equal(32, city.LastBudget.FarmIncome);
            Assert.Equal(68, city.GetFarmWarehouseReport(Warehouse).Stock);
            Assert.False(city.TryFindLogisticsIssue(out _, out _));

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

        [Fact]
        public void WarehouseInspectorShowsActualDeliveriesAndKeepsTheChosenMarket()
        {
            var city = WithStock(WithMarkets(Create(), (23, BuildingModel.Market), (27, BuildingModel.NightMarket)), 120);
            city.Tick();
            var view = new FarmDeliveryInspection();
            Assert.True(view.Open(city, Warehouse));
            Assert.True(view.Warehouse);
            Assert.Equal(64, view.Units);
            Assert.Collection(view.Rows, first => Assert.Equal(Market(23), first.Market),
                second => Assert.Equal(Market(27), second.Market));
            Assert.Equal(Market(23), view.Selected.Value.Market);
            view.Select(1);
            Assert.Equal(Market(27), view.Selected.Value.Market);

            city.Tick();
            Assert.True(view.Refresh(city));
            Assert.Equal(56, view.Units);
            Assert.Equal(Market(27), view.Selected.Value.Market);
            Assert.Equal(24, view.Selected.Value.Units);
            Assert.Equal(FarmDeliveryStatus.WarehouseEmpty, view.Status);
            CheckInspectedRoads(city, view.Selected.Value);
            Assert.False(view.Refresh(city));
        }

        [Fact]
        public void MarketInspectorShowsBothWarehousesAndTheirSharedDemand()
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

            var view = new FarmDeliveryInspection();
            Assert.True(view.Open(city, Market(23)));
            Assert.Equal(view.Status, city.ReadFarmDelivery(Market(23), false, null, out int marketUnits));
            Assert.Equal(view.Units, marketUnits);
            Assert.False(view.Warehouse);
            Assert.Equal(CitySimulation.FarmMarketDemand, view.Units);
            Assert.Equal(FarmDeliveryStatus.MarketFull, view.Status);
            Assert.Equal(other, view.Selected.Value.Warehouse);
            Assert.Collection(view.Rows, first => Assert.Equal((other, 20), (first.Warehouse, first.Units)),
                second => Assert.Equal((Warehouse, 12), (second.Warehouse, second.Units)));
            foreach (var shipment in view.Rows) CheckInspectedRoads(city, shipment);
        }

        [Fact]
        public void RoadEditsHideTheOldLineBeforePublishingTheDetour()
        {
            var city = WithStock(WithMarkets(Create(), (24, BuildingModel.Market)), 160);
            city.Tick();
            var view = new FarmDeliveryInspection();
            Assert.True(view.Open(city, Warehouse));
            var road = new List<int>();
            view.Selected.Value.CopyRoadsTo(road);
            int missing = Index(_x + 21, _z - 1);
            Assert.Contains(missing, road);

            Assert.True(city.TrySetCell(_x + 21, _z - 1, CellType.Empty));
            // The existing building panel may refresh route availability before the simulation ticks.
            city.GetFarmWarehouseReport(Warehouse);
            Assert.True(view.Refresh(city));
            Assert.Equal(FarmDeliveryStatus.Updating, view.Status);
            Assert.Equal(view.Status, city.ReadFarmDelivery(Warehouse, true, null, out int updatingUnits));
            Assert.Equal(view.Units, updatingUnits);
            Assert.Null(view.Selected);
            city.Tick();
            Assert.True(view.Refresh(city));
            Assert.Equal(FarmDeliveryStatus.NoRoute, view.Status);
            Assert.Equal(view.Status, city.ReadFarmDelivery(Warehouse, true, null, out int disconnectedUnits));
            Assert.Equal(view.Units, disconnectedUnits);
            Assert.Empty(view.Rows);

            Assert.True(city.TryBuildRoad(new[] { (_x + 20, _z - 1), (_x + 20, _z - 2),
                (_x + 21, _z - 2), (_x + 22, _z - 2), (_x + 22, _z - 1) }, RoadType.Street));
            Assert.True(view.Refresh(city));
            Assert.Equal(FarmDeliveryStatus.Updating, view.Status);
            city.Tick();
            Assert.True(view.Refresh(city));
            CheckInspectedRoads(city, view.Selected.Value);
            view.Selected.Value.CopyRoadsTo(road);
            Assert.DoesNotContain(missing, road);
            Assert.Contains(Index(_x + 21, _z - 2), road);

            Assert.True(city.TrySetCell(_x + WarehouseOffset, _z, CellType.Empty));
            Assert.True(view.Refresh(city));
            Assert.False(view.IsOpen);
            Assert.Null(view.Selected);
        }

        [Fact]
        public void EmptyInspectionAndRepeatedReadsLeaveDispatchAndMoneyUntouched()
        {
            var city = WithMarkets(Create(), (23, BuildingModel.Market));
            var view = new FarmDeliveryInspection();
            Assert.True(view.Open(city, Warehouse));
            Assert.Equal(FarmDeliveryStatus.NoResult, view.Status);
            city.Tick();

            Assert.True(view.Refresh(city));
            Assert.Equal(FarmDeliveryStatus.WarehouseEmpty, view.Status);
            Assert.True(view.Open(city, Market(23)));
            Assert.Equal(FarmDeliveryStatus.NoDeliveries, view.Status);
            Assert.Empty(view.Rows);
            Assert.Equal(0, view.Units);

            city = WithStock(city, 44);
            var save = city.CreateSnapshot();
            Assert.True(CitySimulation.TryRestore(save, out var control, deferTraffic: true));
            Assert.True(view.Open(city, Warehouse));
            for (int i = 0; i < 2; i++)
            {
                city.Tick();
                control.Tick();
                int balance = city.Money, farmIncome = city.LastBudget.FarmIncome;
                Assert.True(view.Refresh(city));
                Assert.True(view.Open(city, Market(23)));
                Assert.Equal(city.ProduceMarketReceived(Market(23)), view.Units);
                view.Select(0);
                Assert.Equal(balance, city.Money);
                Assert.Equal(farmIncome, city.LastBudget.FarmIncome);
                Assert.Equal(control.Money, balance);
                Assert.Equal(control.LastBudget.FarmIncome, farmIncome);
                Assert.Equal(control.GetFarmWarehouseReport(Warehouse).Stock, city.GetFarmWarehouseReport(Warehouse).Stock);
                Assert.True(view.Open(city, Warehouse));
            }
        }

        private static void CheckInspectedRoads(CitySimulation city, FarmShipment row)
        {
            var actual = Assert.Single(city.FarmShipments, s => s.Warehouse == row.Warehouse && s.Market == row.Market);
            Assert.Equal(actual.Units, row.Units);
            var cells = new List<int>();
            row.CopyRoadsTo(cells);
            int expected = actual.Road;
            Assert.Equal(actual.Directions.Count + 1, cells.Count);
            Assert.Equal(expected, cells[0]);
            for (int step = 0; step < actual.Directions.Count; step++)
            {
                expected += actual.Directions[step] switch { 0 => -CitySimulation.GridSize, 1 => CitySimulation.GridSize, 2 => -1, _ => 1 };
                Assert.Equal(expected, cells[step + 1]);
                Assert.Equal(CellType.Road, city.GetCell(expected / CitySimulation.GridSize, expected % CitySimulation.GridSize).Type);
            }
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

        private CitySimulation WithStock(CitySimulation city, int stock, int rice = 0)
        {
            var save = city.CreateSnapshot();
            save.farmStock = new[] { new SavedFarmStock { warehouse = Warehouse, stock = stock, rice = rice } };
            Assert.True(CitySimulation.TryRestore(save, out var loaded, deferTraffic: true));
            return loaded;
        }

        private int Warehouse => Market(WarehouseOffset);
        private int Market(int offset) => Index(_x + offset, _z);
        private static int Index(int x, int z) => CitySimulation.CellIndex(x, z);
    }
}
