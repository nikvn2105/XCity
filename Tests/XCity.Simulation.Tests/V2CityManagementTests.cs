using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2CityManagementTests
    {
        [Fact]
        public void LoansPayOutAreCappedAndRepaidEachTick()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic);
            var economy = city.Economy;
            int money = economy.Money;
            Assert.True(economy.TryTakeLoan());
            Assert.Equal(money + CityEconomyV2.LoanAmount, economy.Money);
            Assert.Equal(CityEconomyV2.LoanRepaid, economy.LoanBalance);
            Assert.True(economy.TryTakeLoan());
            Assert.True(economy.TryTakeLoan());
            Assert.False(economy.CanTakeLoan);
            Assert.False(economy.TryTakeLoan());
            economy.Tick();
            Assert.Equal(CityEconomyV2.MaxLoanBalance - CityEconomyV2.LoanRepayment, economy.LoanBalance);
            Assert.Equal(CityEconomyV2.LoanRepayment, economy.Budget.Loan);
        }

        [Fact]
        public void FundingIsClampedAndSurvivesSnapshotWhileOldSavesLoadDefaults()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic);
            var economy = city.Economy;
            Assert.Equal(CityEconomyV2.DefaultFunding, economy.GetFunding(BudgetService.Health));
            economy.SetFunding(BudgetService.Health, 400);
            Assert.Equal(CityEconomyV2.MaxFunding, economy.GetFunding(BudgetService.Health));
            economy.SetFunding(BudgetService.Police, 10);
            Assert.Equal(CityEconomyV2.MinFunding, economy.GetFunding(BudgetService.Police));
            Assert.True(economy.TryTakeLoan());

            var snapshot = CitySnapshotV2.Capture(city);
            Assert.Equal(CitySnapshotV2.CurrentFormat, snapshot.FormatVersion);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(CityEconomyV2.MaxFunding, restored.Economy.GetFunding(BudgetService.Health));
            Assert.Equal(CityEconomyV2.MinFunding, restored.Economy.GetFunding(BudgetService.Police));
            Assert.Equal(CityEconomyV2.LoanRepaid, restored.Economy.LoanBalance);

            snapshot.ServiceFunding = null;
            snapshot.LoanBalance = 0;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var legacy));
            Assert.Equal(CityEconomyV2.DefaultFunding, legacy.Economy.GetFunding(BudgetService.Health));
            Assert.Equal(0, legacy.Economy.LoanBalance);
        }

        [Fact]
        public void RegionalMapShowsTerrainAndRoads()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic);
            const int resolution = 64;
            var pixels = new RegionalMapPixel[resolution * resolution];
            RegionalMapV2.Rasterize(city.Buildings.Terrain, city.Roads, city.Buildings, resolution, pixels, new List<EntityId>());
            int land = 0, roads = 0;
            foreach (var pixel in pixels)
            {
                if (pixel == RegionalMapPixel.Land) land++;
                if (pixel == RegionalMapPixel.Road || pixel == RegionalMapPixel.ElevatedRoad || pixel == RegionalMapPixel.MapGate) roads++;
            }
            Assert.True(land > 0);
            var ids = new List<EntityId>();
            city.Roads.CopyEdgeIds(ids);
            if (ids.Count > 0) Assert.True(roads > 0);
        }

        [Fact]
        public void RegionalMapMarksGatesOnAllFourEdgesOfTheFiveKilometreWorld()
        {
            const float span = 5120;
            const int resolution = 32;
            var terrain = new ContinuousHeightmap(129, 40);
            var roads = new RoadNetworkV2(span);
            roads.AddNode(new Vec3(0, 0, span * .5f), isMapGate: true);
            roads.AddNode(new Vec3(span, 0, span * .5f), isMapGate: true);
            roads.AddNode(new Vec3(span * .5f, 0, 0), isMapGate: true);
            roads.AddNode(new Vec3(span * .5f, 0, span), isMapGate: true);
            var pixels = new RegionalMapPixel[resolution * resolution];

            RegionalMapV2.Rasterize(terrain, roads, null, resolution, pixels, new List<EntityId>());

            int mid = resolution / 2;
            Assert.Equal(RegionalMapPixel.MapGate, pixels[mid * resolution]);
            Assert.Equal(RegionalMapPixel.MapGate, pixels[mid * resolution + resolution - 1]);
            Assert.Equal(RegionalMapPixel.MapGate, pixels[mid]);
            Assert.Equal(RegionalMapPixel.MapGate, pixels[(resolution - 1) * resolution + mid]);
            Assert.Equal(RegionalMapPixel.Land, pixels[mid * resolution + mid]);
        }

        [Fact]
        public void LogisticsReportHandlesMissingSystems()
        {
            var report = LogisticsReportV2.Capture(null, null, null);
            Assert.Equal(0, report.FarmTrucks + report.FreightJobs + report.EmergencyResponses + report.ExportedUnits);
        }
    }
}
