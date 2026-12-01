using System.Linq;
using System.Text.Json;
using Xunit;

namespace XCity.Tests
{
    public class BudgetTests
    {
        // A grown street of homes and businesses, so every tax line has a base.
        private static CitySimulation GrownStreet()
        {
            var (x, z) = EconomyTests.FindLand(3, 20);
            var city = EconomyTests.PoweredStreet(x, z, 20);
            for (int dz = 1; dz < 20; dz++)
            {
                city.TrySetCell(x + 1, z + dz, CellType.Residential);
                city.TrySetCell(x - 1, z + dz, dz % 3 == 0 ? CellType.Commercial : CellType.Industrial);
            }
            for (int i = 0; i < 200; i++) city.Tick();
            Assert.True(city.Population > 0);
            return city;
        }

        private static CitySimulation Copy(CitySimulation city)
        {
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var copy));
            return copy;
        }

        [Fact]
        public void LedgerSeparatesConstructionRefundsAndBorrowingFromOperations()
        {
            var (x, z) = EconomyTests.FindLand(2, 4);
            var city = new CitySimulation();
            Assert.True(city.TrySetCell(x, z, CellType.Road));
            Assert.Equal(CitySimulation.RoadCost, city.BudgetCapitalSpendingToday);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(0, city.BudgetCapitalSpendingToday);
            Assert.True(city.TrySetCell(x, z, CellType.Road));
            Assert.True(city.TryTakeLoan());
            int cash = city.Money;
            city.Tick();

            Assert.Equal(CitySimulation.LoanAmount, city.BudgetBorrowedToday);
            Assert.Equal(CitySimulation.RoadCost, city.BudgetCapitalSpendingToday);
            Assert.Equal(city.LastBudget.Net, city.Money - cash);
            Assert.Equal(city.LastBudget.Income - city.LastBudget.Spending, city.LastNetIncome);
            Assert.Equal(city.LastBudget.OperatingNet, city.AverageOperatingNet);

            var options = new JsonSerializerOptions { IncludeFields = true };
            string json = JsonSerializer.Serialize(city.CreateSnapshot(), options);
            Assert.True(CitySimulation.TryRestore(JsonSerializer.Deserialize<CitySnapshot>(json, options), out var loaded));
            Assert.Equal(city.Money, loaded.Money);
            Assert.Equal(city.LoanBalance, loaded.LoanBalance);
            Assert.Equal(city.BudgetCapitalSpendingToday, loaded.BudgetCapitalSpendingToday);
            Assert.Equal(city.BudgetBorrowedToday, loaded.BudgetBorrowedToday);
            Assert.Equal(city.AverageOperatingNet, loaded.AverageOperatingNet);
            while (loaded.TickCount < GameClock.FirstMidnightTick) loaded.Tick();
            Assert.Equal(0, loaded.BudgetCapitalSpendingToday);
            Assert.Equal(0, loaded.BudgetBorrowedToday);
            Assert.Equal(-RoadCatalog.Upkeep(RoadType.Street), loaded.AverageOperatingNet);
        }

        [Fact]
        public void LegacyBudgetStartsRecordingFromLoadAndPreservesFinances()
        {
            var city = new CitySimulation();
            city.SetTaxRate(TaxZone.Commercial, 13);
            Assert.True(city.TryTakeLoan());
            city.Tick();
            CitySnapshot save = city.CreateSnapshot();
            save.schemaVersion = CitySimulation.PopulationSchemaVersion;
            Assert.True(CitySimulation.TryRestore(save, out var legacy));
            Assert.Equal(city.Money, legacy.Money);
            Assert.Equal(city.LoanBalance, legacy.LoanBalance);
            Assert.Equal(13, legacy.GetTaxRate(TaxZone.Commercial));
            Assert.Equal(0, legacy.BudgetSampleCount);
            Assert.Equal(0, legacy.BudgetBorrowedToday);
            Assert.Equal(0, legacy.BudgetCapitalSpendingToday);
            legacy.Tick();
            Assert.Equal(1, legacy.BudgetSampleCount);
        }

        [Theory]
        [InlineData(250, 0, -2, 126)]
        [InlineData(1, 500, 249, 2)]
        [InlineData(200, 500, 249, -1)]
        [InlineData(10, 251, 0, 1)]
        public void RunwayAccountsForPaymentsEndingAndFirstNegativeCash(int cash, int debt, int operating, int expected)
        {
            CitySnapshot save = new CitySimulation().CreateSnapshot();
            save.money = cash;
            save.loanBalance = debt;
            save.budgetOperatingSamples = new[] { operating };
            Assert.True(CitySimulation.TryRestore(save, out var city));
            Assert.Equal(expected < 0 ? (long?)null : expected, city.TicksUntilCashShortfall());
        }

        [Fact]
        public void OperatingAverageDropsOldSamplesEvenAfterReload()
        {
            int count = CitySimulation.BudgetOperatingWindow;
            CitySnapshot save = new CitySimulation().CreateSnapshot();
            save.budgetOperatingSamples = Enumerable.Range(1, count).ToArray();
            Assert.True(CitySimulation.TryRestore(save, out var city));
            city.Tick();
            city = Copy(city);
            city.Tick();
            Assert.Equal(count, city.BudgetSampleCount);
            Assert.Equal((Enumerable.Range(3, count - 2).Sum()) / (decimal)count, city.AverageOperatingNet);
            save.budgetOperatingSamples = new int[count + 1];
            Assert.False(CitySimulation.TryRestore(save, out _));
        }

        [Fact]
        public void TaxRate_ScalesThatZonesIncome()
        {
            var city = GrownStreet();
            var none = Copy(city);
            var normal = Copy(city);
            var high = Copy(city);
            none.SetTaxRate(TaxZone.Residential, 0);
            high.SetTaxRate(TaxZone.Residential, CitySimulation.MaxTaxRate);
            none.Tick();
            normal.Tick();
            high.Tick();

            Assert.Equal(0, none.LastBudget.ResidentialTax);
            Assert.True(normal.LastBudget.ResidentialTax > 0);
            // 20% collects like 16%: the points above 12% bring in half each.
            Assert.True(high.LastBudget.ResidentialTax > normal.LastBudget.ResidentialTax * 3 / 2);
            Assert.True(high.LastBudget.ResidentialTax < normal.LastBudget.ResidentialTax * 17 / 10);
            Assert.Equal(high.LastBudget.Income, high.LastTaxIncome);
        }

        [Fact]
        public void HighTax_LowersDemandAndResidentHappiness()
        {
            var city = GrownStreet();
            var normal = Copy(city);
            var high = Copy(city);
            foreach (TaxZone zone in new[] { TaxZone.Residential, TaxZone.Commercial, TaxZone.Industrial })
                high.SetTaxRate(zone, CitySimulation.MaxTaxRate);
            normal.Tick();
            high.Tick();

            // Residential demand on this street sits at the +100 cap, so only commercial is compared strictly.
            Assert.True(high.ResidentialDemand <= normal.ResidentialDemand);
            Assert.True(high.CommercialDemand < normal.CommercialDemand);
            Assert.True(high.IndustrialDemand <= normal.IndustrialDemand);
            Assert.Equal(-(CitySimulation.MaxTaxRate - CitySimulation.DefaultTaxRate) * CitySimulation.DemandPerTaxPointAbove,
                high.TaxDemandShift(TaxZone.Residential));
            var home = city.OccupiedIndices.Select(i => (X: i / CitySimulation.GridSize, Z: i % CitySimulation.GridSize))
                .First(p => city.GetCell(p.X, p.Z).Type == CellType.Residential);
            Assert.Equal(normal.GetHappiness(home.X, home.Z) -
                (CitySimulation.MaxTaxRate - CitySimulation.DefaultTaxRate) * CitySimulation.HappinessPerTaxPointAbove,
                high.GetHappiness(home.X, home.Z));
        }

        [Fact]
        public void Funding_ChangesServiceReachAndUpkeep()
        {
            var (x, z) = EconomyTests.FindLand(3, 4);
            var city = UnlockTests.UnlockedCity();
            Assert.True(city.TryApplyBuild(Enumerable.Range(z, 4).Select(dz => (x, dz)), CellType.Road));
            Assert.True(city.TrySetCell(x + 1, z, CellType.PowerPlant));
            Assert.True(city.TrySetCell(x + 1, z + 1, CellType.CivicService, BuildingModel.PoliceStation));
            int radius = ServiceCatalog.Get(BuildingModel.PoliceStation).Radius;
            Assert.Equal(ServiceCoverage.Police, city.GetCoverage(x + 1 + radius, z + 1));

            city.SetFunding(BudgetService.Police, CitySimulation.MinFunding);
            Assert.Equal(ServiceCoverage.None, city.GetCoverage(x + 1 + radius, z + 1));
            city.Tick();
            int lowUpkeep = city.LastBudget.Police;

            city.SetFunding(BudgetService.Police, CitySimulation.MaxFunding);
            Assert.Equal(ServiceCoverage.Police, city.GetCoverage(x + 2 + radius, z + 1));
            city.Tick();
            Assert.Equal(BuildingCatalog.ServiceUpkeep(BuildingModel.PoliceStation) * 3 / 2, city.LastBudget.Police);
            Assert.True(lowUpkeep < city.LastBudget.Police);
        }

        [Fact]
        public void TaxAndFunding_RoundTripThroughSaves()
        {
            var city = new CitySimulation(5);
            city.SetTaxRate(TaxZone.Commercial, 14);
            city.SetFunding(BudgetService.Health, 70);
            var restored = Copy(city);
            Assert.Equal(14, restored.GetTaxRate(TaxZone.Commercial));
            Assert.Equal(70, restored.GetFunding(BudgetService.Health));

            CitySnapshot old = city.CreateSnapshot();
            old.schemaVersion = 10;
            old.taxRates = null;
            old.serviceFunding = null;
            Assert.True(CitySimulation.TryRestore(old, out var legacy));
            Assert.Equal(CitySimulation.DefaultTaxRate, legacy.GetTaxRate(TaxZone.Commercial));
            Assert.Equal(CitySimulation.DefaultFunding, legacy.GetFunding(BudgetService.Health));
        }

        [Fact]
        public void Administration_GrowsWithTheSquareOfPopulation()
        {
            Assert.Equal(0, CitySimulation.AdministrationCost(0));
            Assert.Equal(4, CitySimulation.AdministrationCost(300));
            Assert.Equal(50, CitySimulation.AdministrationCost(1000));
            Assert.Equal(450, CitySimulation.AdministrationCost(3000));
            Assert.Equal(5700, CitySimulation.AdministrationCost(10000));
            Assert.Equal(63700, CitySimulation.AdministrationCost(50000));

            var city = GrownStreet();
            city.Tick();
            Assert.Equal(CitySimulation.AdministrationCost(city.Population), city.LastBudget.Admin);
            Assert.Equal(city.LastBudget.Income - city.LastBudget.Spending, city.LastNetIncome);
        }

        [Fact]
        public void Rates_AreClampedToTheirRange()
        {
            var city = new CitySimulation(5);
            city.SetTaxRate(TaxZone.Industrial, 99);
            city.SetFunding(BudgetService.Fire, 5);
            Assert.Equal(CitySimulation.MaxTaxRate, city.GetTaxRate(TaxZone.Industrial));
            Assert.Equal(CitySimulation.MinFunding, city.GetFunding(BudgetService.Fire));
        }
    }
}
