using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Xunit;
using Xunit.Abstractions;
using XCity.V2;
using static XCity.Tests.V2EconomyBalanceTargets;

namespace XCity.Tests
{
    public sealed class V2EconomyBalanceBench
    {
        private const int FullTicks = 3_000;
        private const int SmokeTicks = 200;
        private const int SampleInterval = 100;
        private static readonly uint[] Seeds = { 42, 1337, 2027 };
        private readonly ITestOutputHelper _output;

        public V2EconomyBalanceBench(ITestOutputHelper output) => _output = output;

        [Fact]
        public void ScenariosReconcileAndOptionallyReport()
        {
            bool full = Environment.GetEnvironmentVariable("XCITY_BALANCE_BENCH") == "1";
            string directory = null;
            List<string> summary = null;
            if (full)
            {
                directory = Environment.GetEnvironmentVariable("XCITY_BALANCE_OUT");
                if (string.IsNullOrWhiteSpace(directory))
                    directory = Path.Combine(Path.GetTempPath(), "xcity-balance-bench");
                directory = Path.GetFullPath(directory);
                Directory.CreateDirectory(directory);
                summary = StartSummary();
                _output.WriteLine($"Balance reports: {directory}");
            }

            foreach (var scenario in Enum.GetValues<BalanceScenario>())
            {
                using var csv = full ? File.CreateText(Path.Combine(directory, $"{scenario}.csv")) : null;
                csv?.WriteLine(CsvHeader);
                foreach (uint seed in full ? Seeds : Seeds.Take(1))
                    Run(scenario, seed, full ? FullTicks : SmokeTicks, csv, summary);
            }

            if (full) File.WriteAllLines(Path.Combine(directory, "summary.md"), summary);
        }

        private static void Run(BalanceScenario scenario, uint seed, int ticks, TextWriter csv, List<string> summary)
        {
            var city = new V2EconomyBalanceCity(scenario, seed);
            var economy = city.Economy;
            int minCash = Math.Min(economy.StartingCash, economy.Money);
            int midCash = economy.Money;
            long? bankruptTick = null;
            var milestones = new long?[CityMilestoneV2.Count];
            milestones[0] = 0;
            int nextTier = 1, negativeTicks = 0, longestNegative = 0;
            Reconcile(economy, scenario, seed);
            if (csv != null) WriteSample(csv, seed, 0, economy);

            for (int tick = 1; tick <= ticks; tick++)
            {
                if (!economy.IsBankrupt)
                {
                    if (scenario == BalanceScenario.Expansion && tick % V2EconomyBalanceCity.ExpansionInterval == 0)
                    {
                        city.Expand();
                        Reconcile(economy, scenario, seed);
                        minCash = Math.Min(minCash, economy.Money);
                    }
                    economy.Tick();
                    Assert.Equal(tick, economy.TickCount);
                    Reconcile(economy, scenario, seed);
                    minCash = Math.Min(minCash, economy.Money);
                    if (economy.IsBankrupt) bankruptTick = economy.TickCount;

                    while (nextTier < milestones.Length && economy.Population >= CityMilestoneV2.GetTier(nextTier).Population)
                        milestones[nextTier++] = economy.TickCount;

                    if (Minutes(tick) > CashFlowGraceMinutes)
                    {
                        negativeTicks = economy.Budget.OperatingNet < 0 ? negativeTicks + 1 : 0;
                        longestNegative = Math.Max(longestNegative, negativeTicks);
                    }
                }

                if (tick == ticks / 2) midCash = economy.Money;
                if (csv != null && tick % SampleInterval == 0) WriteSample(csv, seed, tick, economy);
            }

            if (summary == null) return;
            var hitTicks = string.Join(" / ", milestones.Select(tick => Show(tick)));
            string targets = scenario == BalanceScenario.Expansion
                ? $"| {Status((bankruptTick.HasValue ? 1 : 0) <= AllowedBankruptcies)} " +
                  $"| {Status(InWindow(milestones[1], MinMinutesTo500, MaxMinutesTo500))} " +
                  $"| {Status(InWindow(milestones[2], MinMinutesTo1500, MaxMinutesTo1500))} " +
                  $"| {Status(midCash <= economy.StartingCash * MidgameCashMultiple)} " +
                  $"| {Status(Minutes(longestNegative) <= MaxNegativeMinutes)} |"
                : "| — | — | — | — | — |";
            summary.Add(FormattableString.Invariant(
                $"| {scenario} | {seed} | {economy.Money} | {minCash} | {midCash} | {Show(bankruptTick)} | {economy.Population} | {economy.PeakPopulation} | {economy.Jobs} | {economy.UnemploymentPercent} | {economy.Happiness} | {economy.Budget.Net} | {hitTicks} | {Minutes(longestNegative):0.##} {targets}"));
        }

        private static void Reconcile(CityEconomyV2 economy, BalanceScenario scenario, uint seed)
        {
            long expected = economy.StartingCash + economy.CumulativeOperatingResult - economy.CumulativeCapex;
            Assert.True(economy.Money == expected,
                $"{scenario}, seed {seed}, tick {economy.TickCount}: cash {economy.Money}, ledger {expected}");
        }

        private const string CsvHeader =
            "seed,sample_tick,simulation_tick,bankrupt,cash,cumulative_operating_result,cumulative_capex," +
            "residential_tax,commercial_tax,industrial_tax,power_fees,water_sewage_fees,utility_exports,subsidy,other_income,total_income," +
            "roads,power,water_sewage,garbage,education,health,police,fire,admin,other_operating_spending,loan,total_spending," +
            "operating_net,net,population,jobs,workers,unemployment_percent,happiness,residential_demand,commercial_demand,industrial_demand,abandoned_buildings";

        private static void WriteSample(TextWriter csv, uint seed, int tick, CityEconomyV2 city)
        {
            var b = city.Budget;
            int otherIncome = b.Income - b.TaxIncome - b.PowerFeeIncome - b.WaterFeeIncome - b.UtilityExportIncome - b.GovernmentSubsidy;
            int otherSpending = b.OperatingSpending - b.Roads - b.Power - b.WaterAndSewage - b.Garbage
                - b.Education - b.Health - b.Police - b.Fire - b.Admin;
            csv.WriteLine(FormattableString.Invariant(
                $"{seed},{tick},{city.TickCount},{(city.IsBankrupt ? 1 : 0)},{city.Money},{city.CumulativeOperatingResult},{city.CumulativeCapex},") +
                FormattableString.Invariant(
                $"{b.ResidentialTax},{b.CommercialTax},{b.IndustrialTax},{b.PowerFeeIncome},{b.WaterFeeIncome},{b.UtilityExportIncome},{b.GovernmentSubsidy},{otherIncome},{b.Income},") +
                FormattableString.Invariant(
                $"{b.Roads},{b.Power},{b.WaterAndSewage},{b.Garbage},{b.Education},{b.Health},{b.Police},{b.Fire},{b.Admin},{otherSpending},{b.Loan},{b.Spending},") +
                FormattableString.Invariant(
                $"{b.OperatingNet},{b.Net},{city.Population},{city.Jobs},{city.Workers},{city.UnemploymentPercent},{city.Happiness},{city.ResidentialDemand},{city.CommercialDemand},{city.IndustrialDemand},{city.AbandonedBuildings}"));
        }

        private static bool InWindow(long? tick, int min, int max) =>
            tick.HasValue && Minutes(tick.Value) >= min && Minutes(tick.Value) <= max;
        private static string Show(long? tick) => tick?.ToString(CultureInfo.InvariantCulture) ?? "—";
        private static string Status(bool met) => met ? "Đạt" : "Không đạt";

        private static List<string> StartSummary() => new List<string>
        {
            "# Kết quả đo kinh tế V2",
            "",
            FormattableString.Invariant($"Mỗi seed có {FullTicks} tick theo lịch đo ({Minutes(FullTicks):0.##} phút ở 1×), lấy mẫu mỗi {SampleInterval} tick. Tick 0 là sau khi xây ban đầu."),
            "V2 dừng cập nhật khi phá sản. CSV tiếp tục ghi trạng thái cuối, với tick mô phỏng đứng yên. Ngân sách mỗi dòng là số của tick mô phỏng đó.",
            "Cột mốc ghi tick chạm ngưỡng lần đầu theo thứ tự của CityMilestoneV2. Dấu — nghĩa là chưa chạm hoặc mục tiêu không áp dụng.",
            FormattableString.Invariant($"Khung mở rộng báo số lần phá sản (tối đa {AllowedBankruptcies}), mốc 500 dân ({MinMinutesTo500}–{MaxMinutesTo500} phút), mốc 1.500 dân ({MinMinutesTo1500}–{MaxMinutesTo1500} phút), trần quỹ ở phút {Minutes(FullTicks / 2):0.##} ({MidgameCashMultiple}× vốn đầu) và chuỗi ròng vận hành âm dài nhất sau phút {CashFlowGraceMinutes} (tối đa {MaxNegativeMinutes} phút)."),
            "",
            "| Kịch bản | Seed | Quỹ cuối | Quỹ thấp nhất | Quỹ giữa kỳ | Tick phá sản | Dân cuối | Dân đỉnh | Việc làm cuối | Thất nghiệp cuối (%) | Hạnh phúc cuối | Ròng tick cuối | Tick các mốc | Phút âm liên tiếp | Phá sản | Mốc 500 | Mốc 1.500 | Trần quỹ | Ròng vận hành |",
            "|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|---|---|---|---|---|"
        };
    }
}
