using System;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2FinanceAndHistoryTests
    {
        private static RestoredCityV2 CreateDevelopedCity()
        {
            var city = XCityPreviewCityV2.BuildDemoCity();
            city.Economy.Tick();
            return city;
        }

        private static CityEconomyV2 CreateFastEconomy(int budget = 50000)
        {
            var terrain = new ContinuousHeightmap(17, 4f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, budget, zones, districts, sandbox: false);
            return new CityEconomyV2(buildings, districts, seed: 42);
        }

        [Fact]
        public void SplitRciTaxRatesAffectZoneRevenueAndDemandIndependently()
        {
            var city = CreateDevelopedCity();
            var economy = city.Economy;

            // Clamping to [5%, 20%].
            economy.ResidentialTaxRate = 1;
            economy.CommercialTaxRate = 35;
            economy.IndustrialTaxRate = 10;
            Assert.Equal(TaxRules.MinTaxRate, economy.ResidentialTaxRate);
            Assert.Equal(TaxRules.MaxTaxRate, economy.CommercialTaxRate);
            Assert.Equal(10, economy.IndustrialTaxRate);

            // Baseline at 10% across all three zones.
            economy.ResidentialTaxRate = 10;
            economy.CommercialTaxRate = 10;
            economy.IndustrialTaxRate = 10;
            economy.Tick();
            var baseBudget = economy.Budget;
            int baseResDemand = economy.ResidentialDemand;
            int baseComDemand = economy.CommercialDemand;
            int baseIndDemand = economy.IndustrialDemand;
            int baseHappiness = economy.Happiness;
            Assert.True(baseBudget.ResidentialTax > 0);
            Assert.True(baseBudget.CommercialTax > 0);
            Assert.True(baseBudget.IndustrialTax > 0);

            // Raise Commercial tax only -> CommercialTax increases, CommercialDemand drops, R and I stay unaffected.
            economy.CommercialTaxRate = 16;
            economy.Tick();
            Assert.True(economy.Budget.CommercialTax > baseBudget.CommercialTax);
            Assert.Equal(baseBudget.ResidentialTax, economy.Budget.ResidentialTax);
            Assert.Equal(baseBudget.IndustrialTax, economy.Budget.IndustrialTax);
            Assert.True(economy.CommercialDemand < baseComDemand);
            Assert.Equal(baseResDemand, economy.ResidentialDemand);
            Assert.Equal(baseIndDemand, economy.IndustrialDemand);
            Assert.Equal(baseHappiness, economy.Happiness);

            // Raise Industrial tax only -> IndustrialTax increases, IndustrialDemand drops, R and C stay unaffected.
            economy.CommercialTaxRate = 10;
            economy.IndustrialTaxRate = 15;
            economy.Tick();
            Assert.True(economy.Budget.IndustrialTax > baseBudget.IndustrialTax);
            Assert.Equal(baseBudget.ResidentialTax, economy.Budget.ResidentialTax);
            Assert.Equal(baseBudget.CommercialTax, economy.Budget.CommercialTax);
            Assert.True(economy.IndustrialDemand < baseIndDemand);
            Assert.Equal(baseResDemand, economy.ResidentialDemand);
            Assert.Equal(baseComDemand, economy.CommercialDemand);

            // Raise Residential tax only -> ResidentialTax increases, ResidentialDemand & Happiness drop, C and I taxes unaffected.
            economy.IndustrialTaxRate = 10;
            // The V7 sample can still hit the 100 happiness cap at 15% with all school tiers covered.
            economy.ResidentialTaxRate = TaxRules.MaxTaxRate;
            economy.Tick();
            Assert.True(economy.Budget.ResidentialTax > baseBudget.ResidentialTax);
            Assert.Equal(baseBudget.CommercialTax, economy.Budget.CommercialTax);
            Assert.Equal(baseBudget.IndustrialTax, economy.Budget.IndustrialTax);
            Assert.True(economy.ResidentialDemand < baseResDemand);
            Assert.True(economy.Happiness < baseHappiness);

            economy.ResidentialTaxRate = 10;
            economy.Tick();
            Assert.Equal(baseBudget.ResidentialTax, economy.Budget.ResidentialTax);
            Assert.Equal(baseResDemand, economy.ResidentialDemand);
            Assert.Equal(baseHappiness, economy.Happiness);
        }

        [Fact]
        public void ResidentialTaxAdjustsHappinessOnePointPerPercentAndFlagsHighRates()
        {
            var economy = CreateFastEconomy();
            var home = new BuildingEntity { Type = CellType.Residential, Model = BuildingModel.Apartment, ResidentCount = 10 };
            int baseline = economy.HomeHappiness(home);

            for (int rate = TaxRules.MinTaxRate; rate <= TaxRules.MaxTaxRate; rate++)
            {
                economy.ResidentialTaxRate = rate;
                Assert.Equal(baseline + 10 - rate, economy.HomeHappiness(home, out var penalties));
                Assert.Equal(rate > 10, (penalties & HomeHappinessPenalty.Taxes) != 0);
            }
        }

        [Fact]
        public void BankLoansCreditFundsRepayOverDaysAndSupportEarlyPayoff()
        {
            var economy = CreateFastEconomy(budget: 50000);

            // Verify catalog terms.
            Assert.Equal(20000, CityLoanCatalogV2.Small.Principal);
            Assert.Equal(5, CityLoanCatalogV2.Small.InterestPercent);
            Assert.Equal(15, CityLoanCatalogV2.Small.TermDays);
            Assert.Equal(21000, CityLoanCatalogV2.Small.TotalRepayment);
            Assert.Equal(1400, CityLoanCatalogV2.Small.DailyPayment);

            Assert.Equal(60000, CityLoanCatalogV2.Development.Principal);
            Assert.Equal(7, CityLoanCatalogV2.Development.InterestPercent);
            Assert.Equal(25, CityLoanCatalogV2.Development.TermDays);

            Assert.Equal(150000, CityLoanCatalogV2.Infrastructure.Principal);
            Assert.Equal(9, CityLoanCatalogV2.Infrastructure.InterestPercent);
            Assert.Equal(40, CityLoanCatalogV2.Infrastructure.TermDays);

            // Take Small loan: credits principal immediately, cannot duplicate same tier.
            int cashBefore = economy.Money;
            Assert.True(economy.TryTakeBankLoan(LoanTierV2.Small));
            Assert.Equal(cashBefore + 20000, economy.Money);
            Assert.Equal(21000, economy.BankLoanBalance);
            Assert.Equal(1, economy.ActiveBankLoanCount);
            Assert.Equal(1400, economy.DailyBankLoanPayment);
            Assert.False(economy.CanTakeBankLoan(LoanTierV2.Small));
            Assert.False(economy.TryTakeBankLoan(LoanTierV2.Small));

            // Advance across 1 full day boundary -> 1 scheduled daily payment deducted & recorded in Budget.Loan.
            int loanPaidOnDayFlip = 0;
            for (int t = 0; t < GameClock.FirstMidnightTick; t++)
            {
                economy.Tick();
                if (economy.Budget.Loan > 0) loanPaidOnDayFlip += economy.Budget.Loan;
            }
            Assert.Equal(1400, loanPaidOnDayFlip);
            var afterDay1 = economy.GetBankLoan(LoanTierV2.Small);
            Assert.True(afterDay1.IsActive);
            Assert.Equal(14, afterDay1.DaysRemaining);
            Assert.Equal(21000 - 1400, afterDay1.RemainingBalance);

            // Advance remaining 14 days -> loan reaches 0 balance and becomes inactive.
            for (int d = 0; d < 14; d++)
            {
                for (int t = 0; t < GameClock.TicksPerDay; t++)
                    economy.Tick();
            }
            Assert.False(economy.GetBankLoan(LoanTierV2.Small).IsActive);
            Assert.Equal(0, economy.BankLoanBalance);
            Assert.Equal(0, economy.ActiveBankLoanCount);

            // Early payoff test with Development + Infrastructure concurrent loans.
            Assert.True(economy.TryTakeBankLoan(LoanTierV2.Development));
            Assert.True(economy.TryTakeBankLoan(LoanTierV2.Infrastructure));
            Assert.Equal(2, economy.ActiveBankLoanCount);
            int earlyCost = economy.GetBankLoan(LoanTierV2.Development).EarlyPayoffCost;
            Assert.Equal(60000, earlyCost);
            int fundsBeforePayoff = economy.Money;
            Assert.True(economy.CanRepayLoanEarly(LoanTierV2.Development));
            Assert.True(economy.TryRepayLoanEarly(LoanTierV2.Development));
            Assert.Equal(fundsBeforePayoff - earlyCost, economy.Money);
            Assert.False(economy.GetBankLoan(LoanTierV2.Development).IsActive);
            Assert.True(economy.GetBankLoan(LoanTierV2.Infrastructure).IsActive);
            Assert.Equal(1, economy.ActiveBankLoanCount);

            // Insufficient funds blocks early payoff cleanly.
            var poorEconomy = CreateFastEconomy(budget: 1000);
            Assert.True(poorEconomy.TryTakeBankLoan(LoanTierV2.Small));
            Assert.True(poorEconomy.TrySpend(15000));
            Assert.False(poorEconomy.CanRepayLoanEarly(LoanTierV2.Small));
            Assert.False(poorEconomy.TryRepayLoanEarly(LoanTierV2.Small));
            Assert.True(poorEconomy.GetBankLoan(LoanTierV2.Small).IsActive);
        }

        [Fact]
        public void DailyHistoryRingBufferWrapsCleanlyAfter30DaysWithoutAllocation()
        {
            var history = new DailyHistoryV2();
            Assert.Equal(0, history.Count);

            for (int day = 1; day <= 45; day++)
            {
                history.Record(new DailyHistorySampleV2
                {
                    Day = day,
                    Population = day * 100,
                    Funds = 50000 + day * 500,
                    NetIncome = day % 2 == 0 ? 300 : -150,
                    TrafficFlowPercent = 60 + (day % 35)
                });
            }

            Assert.Equal(DailyHistoryV2.Capacity, history.Count);
            Assert.Equal(16, history[0].Day);
            Assert.Equal(45, history[29].Day);
            Assert.Equal(4500, history.Latest.Population);

            history.GetMinMaxLatest(DailyHistoryV2.MetricPopulation, out int minPop, out int maxPop, out int latestPop);
            Assert.Equal(1600, minPop);
            Assert.Equal(4500, maxPop);
            Assert.Equal(4500, latestPop);

            history.GetMinMaxLatest(DailyHistoryV2.MetricNetIncome, out int minNet, out int maxNet, out int latestNet);
            Assert.Equal(-150, minNet);
            Assert.Equal(300, maxNet);
            Assert.Equal(-150, latestNet);

            // Verify 0-alloc steady-state recording on the current thread.
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int day = 46; day <= 145; day++)
            {
                history.Record(new DailyHistorySampleV2
                {
                    Day = day,
                    Population = day * 100,
                    Funds = 50000,
                    NetIncome = 100,
                    TrafficFlowPercent = 85
                });
            }
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.Equal(0, allocAfter - allocBefore);
            Assert.Equal(DailyHistoryV2.Capacity, history.Count);
            Assert.Equal(116, history[0].Day);
            Assert.Equal(145, history[29].Day);

            // Verify CityEconomyV2 records daily samples automatically on day transitions.
            var fastEconomy = CreateFastEconomy(budget: 50000);
            for (int t = 0; t < GameClock.FirstMidnightTick; t++)
                fastEconomy.Tick();
            Assert.Equal(1, fastEconomy.DailyHistory.Count);
            Assert.Equal(1, fastEconomy.DailyHistory[0].Day);
            Assert.InRange(fastEconomy.DailyHistory[0].TrafficFlowPercent, 0, 100);
        }

        [Fact]
        public void SnapshotRoundTripPreservesSplitTaxesBankLoansAndHistoryWhileLegacyLoadsCleanly()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, budget: 80000);
            var economy = city.Economy;

            economy.ResidentialTaxRate = 7;
            economy.CommercialTaxRate = 13;
            economy.IndustrialTaxRate = 18;
            Assert.True(economy.TryTakeBankLoan(LoanTierV2.Small));
            Assert.True(economy.TryTakeBankLoan(LoanTierV2.Development));

            for (int day = 1; day <= 35; day++)
            {
                economy.DailyHistory.Record(new DailyHistorySampleV2
                {
                    Day = day,
                    Population = 200 + day * 25,
                    Funds = 80000 + day * 1000,
                    NetIncome = 250 - day * 5,
                    TrafficFlowPercent = Math.Clamp(95 - day, 0, 100)
                });
            }

            var snapshot = CitySnapshotV2.Capture(city);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));

            // Split tax rates preserved.
            Assert.Equal(7, restored.Economy.ResidentialTaxRate);
            Assert.Equal(13, restored.Economy.CommercialTaxRate);
            Assert.Equal(18, restored.Economy.IndustrialTaxRate);

            // Active bank loans preserved without double-counting legacy loan balance.
            Assert.Equal(2, restored.Economy.ActiveBankLoanCount);
            Assert.Equal(economy.BankLoanBalance, restored.Economy.BankLoanBalance);
            Assert.Equal(economy.LoanBalance, restored.Economy.LoanBalance);
            Assert.Equal(CityLoanCatalogV2.Small.TotalRepayment, restored.Economy.GetBankLoan(LoanTierV2.Small).RemainingBalance);
            Assert.Equal(CityLoanCatalogV2.Development.TotalRepayment, restored.Economy.GetBankLoan(LoanTierV2.Development).RemainingBalance);
            Assert.False(restored.Economy.GetBankLoan(LoanTierV2.Infrastructure).IsActive);

            // 30-day history preserved in chronological order (days 6..35).
            Assert.Equal(DailyHistoryV2.Capacity, restored.Economy.DailyHistory.Count);
            Assert.Equal(6, restored.Economy.DailyHistory[0].Day);
            Assert.Equal(35, restored.Economy.DailyHistory[29].Day);
            Assert.Equal(200 + 35 * 25, restored.Economy.DailyHistory[29].Population);
            Assert.Equal(60, restored.Economy.DailyHistory[29].TrafficFlowPercent);

            // Legacy save compatibility (null BankLoans & null DailyHistory).
            snapshot.BankLoans = null;
            snapshot.DailyHistory = null;
            snapshot.LoanBalance = 0;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var legacy));
            Assert.Equal(0, legacy.Economy.ActiveBankLoanCount);
            Assert.Equal(0, legacy.Economy.BankLoanBalance);
            Assert.Equal(0, legacy.Economy.LoanBalance);
            Assert.Equal(0, legacy.Economy.DailyHistory.Count);
        }
    }
}
