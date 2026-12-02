using System.Collections.Generic;
using static XCity.Tests.NetworkTests;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public class PowerTests
    {
        [Fact]
        public void WindCapacityUsesTheSameElevationBonusInAllReports()
        {
            var (x, z) = EconomyTests.FindLand(3, 4);
            var city = UnlockTests.UnlockedCity();
            Assert.True(city.TrySetCell(x, z, CellType.Road));
            Assert.True(city.TrySetCell(x + 1, z, CellType.PowerPlant, BuildingModel.WindPlant));
            int efficiency = UtilityCatalog.WindEfficiencyPercent(x + 1, z);
            Assert.InRange(efficiency, 100, 130);
            int capacity = (CitySimulation.PowerCapacity(BuildingModel.WindPlant) * efficiency + 50) / 100;
            Assert.Equal(capacity, city.GetUtilityReport(x + 1, z).Capacity);
            Assert.Equal(capacity, city.UtilityNetworkAt(x, z).Power);
            Assert.Equal(capacity, city.PowerNetworkTotals().Capacity);
        }

        [Fact]
        public void UtilityHoursChangeEveryFortyTicksAndAgreeWithTheDisplayedClock()
        {
            for (int hour = 0; hour < 24; hour++)
            {
                long tick = GameClock.FirstMidnightTick + hour * 40L;
                Assert.Equal(hour, GameClock.ClockHourAt(tick));
                Assert.Equal(hour * 60, (int)GameClock.ClockMinutes(GameClock.CycleAt(tick, 0f)));
                Assert.Equal(hour, GameClock.ClockHourAt(tick + 39));
                Assert.Equal(hour * 60 + 59, (int)GameClock.ClockMinutes(GameClock.CycleAt(tick + 39, 1f)));
            }
            Assert.Equal(0, GameClock.ClockHourAt(GameClock.FirstMidnightTick + GameClock.TicksPerDay));
        }

        [Fact]
        public void UtilityDemandRefreshesAfterAHomeDevelopsWithinTheSameHour()
        {
            var (x, z) = FindLand(196, 4, 6);
            var city = new CitySimulation();
            Assert.True(city.TrySetCell(x + 1, z, CellType.Road));
            Assert.True(city.TrySetCell(x + 2, z, CellType.PowerPlant));
            Assert.True(city.TrySetCell(x, z, CellType.Residential));
            Assert.Equal(30, city.PowerNetworkTotals().Used);
            Assert.Equal(default, city.GetCellUtilityDemand(x + 1, z));
            Assert.Equal(default, city.GetCellUtilityDemand(x + 2, z));

            for (int i = 0; i < 180; i++)
            {
                int before = city.CurrentUtilityHour;
                city.Tick();
                if (city.GetCell(x, z).Level == 0) continue;
                Assert.Equal(before, city.CurrentUtilityHour);
                int demand = city.GetCellUtilityDemand(x, z).PowerKw;
                Assert.NotEqual(30, demand);
                Assert.Equal(demand, city.PowerNetworkTotals().Used);
                return;
            }
            Assert.Fail("Expected the connected residential plot to develop.");
        }

        [Fact]
        public void CityWidePowerHasSpareCapacityWhileAnotherNetworkLacksSupply()
        {
            var (x, z) = FindLand(196, 6, 7);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int i = 0; i < 6; i++)
            {
                cells[(x + 1, z + i)] = Road;
                cells[(x + 4, z + i)] = Road;
            }
            cells[(x + 3, z + 2)] = Plant;
            cells[(x + 5, z + 3)] = Apartment(3);
            cells[(x, z + 3)] = Apartment(3);

            var city = City(cells);
            var totals = city.PowerNetworkTotals();
            Assert.InRange(totals.Used, 1, totals.Capacity - 1);
            Assert.True(city.HasPowerSupply(x + 5, z + 3));
            Assert.False(city.HasPowerSupply(x, z + 3));
            var disconnected = city.UtilityNetworkAt(x + 1, z + 3);
            Assert.True(disconnected.Connected);
            Assert.Equal(0, disconnected.Power);
            var supplied = city.UtilityNetworkAt(x + 4, z + 3);
            Assert.Equal(totals.Capacity, supplied.Power);
            Assert.Equal(totals.Capacity - totals.Used, supplied.PowerSpare);
        }

        [Fact]
        public void GasPlant_UnlocksAt2000AndOutpowersTheBasicPlant()
        {
            var (x, z) = EconomyTests.FindLand(3, 4);
            var fresh = new CitySimulation(2);
            Assert.True(fresh.TryApplyBuild(Enumerable.Range(z, 4).Select(dz => (x, dz)), CellType.Road));
            Assert.False(fresh.TrySetCell(x + 1, z, CellType.PowerPlant, BuildingModel.GasPlant)); // locked

            var city = UnlockTests.UnlockedCity();
            Assert.True(city.TryApplyBuild(Enumerable.Range(z, 4).Select(dz => (x, dz)), CellType.Road));
            int money = city.Money;
            Assert.True(city.TrySetCell(x + 1, z, CellType.PowerPlant, BuildingModel.GasPlant));
            Assert.Equal(CitySimulation.GasPlantCost, money - city.Money);
            Assert.Equal(BuildingModel.GasPlant, city.GetCell(x + 1, z).Model);
            Assert.True(CitySimulation.PowerCapacity(BuildingModel.GasPlant) > 4 * CitySimulation.PowerPlantCapacity);

            city.Tick();
            Assert.Equal(CitySimulation.GasPlantUpkeep, city.LastBudget.Power);

            CitySnapshot snapshot = city.CreateSnapshot();
            snapshot.schemaVersion = 45;
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.Equal(BuildingModel.GasPlant, restored.GetCell(x + 1, z).Model);
            Assert.Equal((7500, 300), (restored.GetUtilityReport(x + 1, z).Capacity, restored.GetUtilityReport(x + 1, z).Upkeep));
            snapshot.schemaVersion = 14;
            Assert.False(CitySimulation.TryRestore(snapshot, out _));
        }

        [Fact]
        public void DieselSliderUpdatesSupplyAndBudgetAndRoundTripsThroughJson()
        {
            var (x, z) = EconomyTests.FindLand(4, 23);
            var city = new CitySimulation();
            Assert.True(city.TryApplyBuild(Enumerable.Range(z, 23).Select(dz => (x + 1, dz)), CellType.Road));
            int before = city.Money;
            Assert.True(city.TrySetCell(x + 2, z, CellType.PowerPlant, BuildingModel.DieselPlant));
            Assert.Equal(700, before - city.Money);
            for (int i = 1; i < 21; i++)
            {
                Assert.True(city.TrySetCell(x, z + i, CellType.Residential));
                Assert.True(city.TrySetCell(x + 2, z + i, CellType.Residential));
            }
            foreach (var expected in new[] { (50, 900, 33), (100, 1800, 50), (150, 2700, 84), (200, 3600, 150) })
            {
                Assert.True(city.TrySetUtilityOutput(x + 2, z, expected.Item1));
                UtilityReport report = city.GetUtilityReport(x + 2, z);
                Assert.Equal(expected, (report.Output, report.Capacity, report.Upkeep));
                Assert.Equal(System.Math.Min(1200, report.Capacity), report.Used);
                Assert.Equal((report.Used, report.Capacity), city.PowerNetworkTotals());
                Assert.True(city.HasSupplierOnNetwork(x, z + 20, UtilityKind.Power));
                Assert.Equal(report.Capacity <= 1200 ? UtilityIssue.Capacity : UtilityIssue.None, report.Issue);
            }
            city.Tick();
            Assert.Equal(150, city.LastBudget.Power);
            var options = new JsonSerializerOptions { IncludeFields = true };
            var snapshot = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.Equal(200, loaded.GetUtilityReport(x + 2, z).Output);
            Assert.True(loaded.TrySetCell(x + 1, z, CellType.Empty));
            Assert.Equal(UtilityIssue.Road, loaded.GetUtilityReport(x + 2, z).Issue);
        }

        [Fact]
        public void ResidentialGrowthDistinguishesDisconnectedPowerFromAnExhaustedPlant()
        {
            var (x, z) = EconomyTests.FindLand(4, 23);
            var city = new CitySimulation();
            Assert.True(city.TryApplyBuild(Enumerable.Range(z, 22).Select(dz => (x + 1, dz)), CellType.Road));
            for (int i = 1; i <= 20; i++)
            {
                Assert.True(city.TrySetCell(x, z + i, CellType.Residential));
                Assert.True(city.TrySetCell(x + 2, z + i, CellType.Residential));
            }
            Assert.Equal(ResidentialGrowthStatus.NoPowerSource, city.GetResidentialGrowthStatus(x + 2, z + 20));

            Assert.True(city.TrySetCell(x + 2, z, CellType.PowerPlant, BuildingModel.DieselPlant));
            Assert.True(city.TrySetUtilityOutput(x + 2, z, 50));
            Assert.Equal(ResidentialGrowthStatus.PowerCapacity, city.GetResidentialGrowthStatus(x + 2, z + 20));
            Assert.True(city.TrySetUtilityOutput(x + 2, z, 200));
            Assert.Equal(ResidentialGrowthStatus.Ready, city.GetResidentialGrowthStatus(x + 2, z + 20));

            Assert.True(city.TrySetCell(x + 1, z + 20, CellType.Empty));
            Assert.Equal(ResidentialGrowthStatus.NeedsRoad, city.GetResidentialGrowthStatus(x + 2, z + 20));
        }

        [Theory]
        [InlineData(BuildingModel.CoalPlant, 2000, 2, 9000, 6000)]
        [InlineData(BuildingModel.FusionPlant, 12000, 3, 36000, 20000)]
        public void LargerGeneratorsUseTheirMilestonesAndFootprints(BuildingModel model, int peak, int width, int capacity, int cost)
        {
            var (x, z) = EconomyTests.FindLand(5, 6);
            var save = new CitySimulation().CreateSnapshot();
            save.peakPopulation = peak - 1;
            Assert.True(CitySimulation.TryRestore(save, out var locked));
            Assert.True(locked.TrySetCell(x, z + 1, CellType.Road));
            Assert.False(locked.TrySetCell(x + 1, z + 1, CellType.PowerPlant, model));
            save.peakPopulation = peak;
            Assert.True(CitySimulation.TryRestore(save, out var city));
            Assert.True(city.TrySetCell(x, z + 1, CellType.Road));
            int before = city.Money;
            Assert.True(city.TrySetCell(x + 1, z + 1, CellType.PowerPlant, model));
            Assert.Equal(cost, before - city.Money);
            BuildingLot lot = city.GetBuildingLot(x + 2, z + 2);
            Assert.Equal((2, width), (lot.Width, lot.Depth));
            Assert.Equal(capacity, city.GetUtilityReport(x + 2, z + 2).Capacity);
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out _));
        }

        [Fact]
        public void LargeIntakeAndTreatmentHaveSeparatePoweredNetworkCapacities()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = (from ix in Enumerable.Range(40, CitySimulation.GridSize - 45)
                          from iz in Enumerable.Range(2, CitySimulation.GridSize - 7)
                          where !WorldTerrain.IsLand(ix, iz - 2) &&
                              Enumerable.Range(0, 2).All(dx => Enumerable.Range(-1, 3)
                                  .All(dz => CitySimulation.IsBuildable(ix + dx, iz + dz))) &&
                              CitySimulation.IsBuildable(ix - 1, iz + 1) &&
                              Enumerable.Range(2, 3).All(dz => CitySimulation.IsBuildable(ix, iz + dz)) &&
                              Enumerable.Range(3, 2).All(dz => CitySimulation.IsBuildable(ix + 1, iz + dz))
                          select (ix, iz)).First();
            var city = UnlockTests.UnlockedCity();
            Assert.True(city.TryApplyBuild(Enumerable.Range(1, 4).Select(dz => (x, z + dz)), CellType.Road));
            Assert.True(city.TrySetCell(x - 1, z + 1, CellType.PowerPlant, BuildingModel.DieselPlant));
            Assert.True(city.TrySetCell(x, z, CellType.CivicService, BuildingModel.LargeWaterPump));
            Assert.True(city.TrySetCell(x + 1, z + 3, CellType.CivicService, BuildingModel.WastewaterWorks));
            Assert.Equal((1080, 1080), (city.WaterNetworkTotals().CleanCapacity, city.WaterNetworkTotals().SewageCapacity));
            Assert.True(city.TrySetUtilityOutput(x + 1, z - 1, 150));
            Assert.True(city.TrySetUtilityOutput(x + 1, z + 4, 50));
            Assert.Equal((1620, 540), (city.WaterNetworkTotals().CleanCapacity, city.WaterNetworkTotals().SewageCapacity));

            CitySnapshot legacy = city.CreateSnapshot();
            legacy.schemaVersion = CitySimulation.UtilitySchemaVersion;
            Assert.True(CitySimulation.TryRestore(legacy, out var beforeUpgrade));
            Assert.Equal((1620, 540), (beforeUpgrade.WaterNetworkTotals().CleanCapacity, beforeUpgrade.WaterNetworkTotals().SewageCapacity));

            int money = city.Money;
            Assert.True(city.TryInstallUtilityModule(x + 1, z - 1));
            Assert.True(city.TryInstallUtilityModule(x + 1, z + 4));
            Assert.False(city.TryInstallUtilityModule(x + 1, z + 4));
            Assert.Equal(2750, money - city.Money);
            Assert.Equal((2160, 720), (city.WaterNetworkTotals().CleanCapacity, city.WaterNetworkTotals().SewageCapacity));
            Assert.Equal(59, city.GetUtilityReport(x + 1, z + 4).Upkeep);

            var options = new JsonSerializerOptions { IncludeFields = true };
            var snapshot = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.Equal(2160, loaded.GetUtilityReport(x + 1, z - 1).Capacity);
            Assert.Equal(720, loaded.GetUtilityReport(x + 1, z + 4).Capacity);
            snapshot.schemaVersion = CitySimulation.UtilitySchemaVersion;
            Assert.False(CitySimulation.TryRestore(snapshot, out _));

            Assert.True(city.TryUndoBuild());
            Assert.Equal(540, city.WaterNetworkTotals().SewageCapacity);
            Assert.True(city.TrySetCell(x - 1, z + 1, CellType.Empty));
            Assert.Equal(UtilityIssue.Power, city.GetUtilityReport(x, z).Issue);
            Assert.Equal((0, 0), (city.WaterNetworkTotals().CleanCapacity, city.WaterNetworkTotals().SewageCapacity));
        }

        [Fact]
        public void UtilityDemandScalesWithBuildingTypeSizeAndHourOfDay()
        {
            var house = new CityCell { Type = CellType.Residential, Level = 1 };
            var tower = new CityCell { Type = CellType.Residential, Level = 3 };
            var industry = new CityCell { Type = CellType.Industrial, Level = 1 };
            var pump = new CityCell { Type = CellType.CivicService, Model = BuildingModel.WaterPump, Level = 1 };

            CityCell vacantTower = tower;
            vacantTower.ResidentCountPlusOne = 1;
            var farm = new CityCell { Type = CellType.CivicService, Model = BuildingModel.RiceFarm, Level = 1 };
            Assert.True(UtilityCatalog.PowerDemandKw(tower, 19) > UtilityCatalog.PowerDemandKw(vacantTower, 19));
            Assert.True(UtilityCatalog.WaterDemandM3h(tower, 19) > UtilityCatalog.WaterDemandM3h(vacantTower, 19));
            Assert.True(UtilityCatalog.PowerDemandKw(farm, 10, 16) > UtilityCatalog.PowerDemandKw(farm, 10));
            Assert.True(UtilityCatalog.WaterDemandM3h(farm, 10, 16) > UtilityCatalog.WaterDemandM3h(farm, 10));
            Assert.True(UtilityCatalog.PowerDemandKw(tower, 19) > UtilityCatalog.PowerDemandKw(house, 19));
            Assert.True(UtilityCatalog.PowerDemandKw(house, 19) > UtilityCatalog.PowerDemandKw(house, 2));
            Assert.True(UtilityCatalog.WaterDemandM3h(tower, 19) > UtilityCatalog.WaterDemandM3h(tower, 2));
            Assert.True(UtilityCatalog.PowerDemandKw(industry, 10) > UtilityCatalog.PowerDemandKw(house, 10));
            Assert.True(UtilityCatalog.PowerDemandKw(pump, 10) > 0);
            Assert.Equal(0, UtilityCatalog.WaterDemandM3h(pump, 10));
            Assert.Equal(0, UtilityCatalog.SewageDemandM3h(pump, 0));
        }

        [Fact]
        public void PriorityTierProtectsWaterPumpsDuringPowerShortage()
        {
            var (x, z) = EconomyTests.FindShore(24, 22);
            var city = new CitySimulation();
            Assert.True(city.TryApplyBuild(Enumerable.Range(z, 24).Select(dz => (x, dz)), CellType.Road));
            Assert.True(city.TrySetCell(x - 1, z, CellType.PowerPlant, BuildingModel.DieselPlant));
            // Reduce DieselPlant output to 50% (600 kW) and place 36 industrial plots (720 kW) before the water pump.
            Assert.True(city.TrySetUtilityOutput(x - 1, z, 50));
            for (int i = 1; i <= 18; i++)
            {
                Assert.True(city.TrySetCell(x - 1, z + i, CellType.Industrial));
                Assert.True(city.TrySetCell(x + 1, z + i, CellType.Industrial));
            }
            // WaterPump is placed at higher grid coordinates than all industrial plots (on shore).
            Assert.True(city.TrySetCell(x + 1, z + 22, CellType.CivicService, BuildingModel.WaterPump));
            Assert.True(city.HasPowerSupply(x + 1, z + 22));
            Assert.Equal(CitySimulation.UtilityCapacity, city.WaterNetworkTotals().CleanCapacity);
        }
    }
}
