using System;
using System.IO;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed partial class V2EconomyBalanceBench
    {
        private const int TaxCutTick = 2_251;

        [Fact]
        public void ExpansionResidentialTaxOptionallyReports()
        {
            if (Environment.GetEnvironmentVariable("XCITY_BALANCE_BENCH") != "1") return;

            string path = Path.Combine(ReportDirectory(), "residential-tax-expansion.csv");
            using var csv = File.CreateText(path);
            csv.WriteLine("seed,initial_rate,cut_to_default,tick,rate,residential_tax,population,happiness,residential_demand");
            foreach (uint seed in Seeds)
            {
                Run(5, false);
                Run(TaxRules.DefaultTaxRate, false);
                Run(15, false);
                Run(20, false);
                Run(15, true);

                void Run(int rate, bool cutToDefault)
                {
                    var city = new V2EconomyBalanceCity(BalanceScenario.Expansion, seed, new DistrictManagerV2(512));
                    var economy = city.Economy;
                    for (int tick = 1; tick <= FullTicks; tick++)
                    {
                        if (tick == DecisionTick)
                        {
                            city.ApplyDecision(PlayerDecision.Control);
                            economy.ResidentialTaxRate = rate;
                        }
                        if (cutToDefault && tick == TaxCutTick)
                            economy.ResidentialTaxRate = TaxRules.DefaultTaxRate;

                        if (IsExpansionTick(tick)) city.Expand(tick);
                        city.StepServiceVehicles();
                        economy.Tick();
                        Assert.Equal(tick, economy.TickCount);
                        Reconcile(economy, BalanceScenario.Expansion, seed);
                        Assert.False(economy.IsBankrupt, $"Seed {seed}, residential tax {rate}%, cut {cutToDefault}, tick {tick}");

                        if (tick >= DecisionTick)
                            csv.WriteLine(FormattableString.Invariant(
                                $"{seed},{rate},{cutToDefault},{tick},{economy.ResidentialTaxRate},{economy.Budget.ResidentialTax},{economy.Population},{economy.Happiness},{economy.ResidentialDemand}"));
                    }
                }
            }
            _output.WriteLine($"Residential tax report: {path}");
        }
    }
}
