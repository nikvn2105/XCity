using System;
using System.Collections.Generic;
using System.IO;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    public sealed partial class V2EconomyBalanceBench
    {
        [Fact]
        public void ExpansionDeathcareOptionallyReports()
        {
            if (Environment.GetEnvironmentVariable("XCITY_BALANCE_BENCH") != "1") return;

            using var csv = File.CreateText(Path.Combine(ReportDirectory(), "deathcare-expansion.csv"));
            csv.WriteLine("seed,cemetery,coverage_pct,warning_pct,pending_pct,wait_age_ticks_mean,natural_and_incident_deaths,buried,capacity,pickups,hearses_active_mean,peak_pending,pending_end");
            foreach (uint seed in Seeds)
            foreach (bool cemetery in new[] { true, false })
            {
                var city = new V2EconomyBalanceCity(BalanceScenario.Expansion, seed, new DistrictManagerV2(512)) { BuildCemetery = cemetery };
                city.InitializeAuditTransit();
                var economy = city.Economy;
                var ids = new List<EntityId>();
                var waitingSince = new Dictionary<EntityId, int>();
                long residents = 0, covered = 0, warned = 0, pendingResidents = 0, waitAge = 0;
                int deaths = 0, hearseTicks = 0, peakPending = 0, buried = 0, capacity = 0;
                for (int tick = 1; tick <= FullTicks; tick++)
                {
                    if (tick == DecisionTick) city.ApplyDecision(PlayerDecision.Control);
                    if (IsExpansionTick(tick)) city.Expand(tick);
                    city.StepServiceVehicles();
                    economy.Tick();
                    if (GameClock.DayAt(tick) != GameClock.DayAt(tick - 1)) deaths += economy.YesterdayDeaths;
                    ids.Clear();
                    economy.Buildings.CopyIds(ids);
                    foreach (var id in ids)
                    {
                        ref var building = ref economy.Buildings.GetSimulationRef(id);
                        if (building.Model == BuildingModel.Cemetery && tick == FullTicks)
                        {
                            buried += building.BuriedCount;
                            capacity += DeathcareDispatchV2.CemeteryCapacity(economy.Buildings, id);
                        }
                        if (building.Type != CellType.Residential) continue;
                        if (building.PendingDeceased == 0) waitingSince.Remove(id);
                        else waitingSince.TryAdd(id, tick);

                        if (tick < DecisionTick || building.ResidentCount == 0) continue;
                        int count = building.ResidentCount;
                        residents += count;
                        if ((building.Coverage & CoverageV2.Deathcare) != 0) covered += count;
                        economy.HomeHappiness(building, out var penalties);
                        if ((penalties & HomeHappinessPenalty.Deathcare) != 0) warned += count;
                        if (building.PendingDeceased == 0) continue;
                        pendingResidents += count;
                        waitAge += (long)count * (tick - waitingSince[id]);
                    }
                    if (tick < DecisionTick) continue;
                    hearseTicks += city.ActiveHearses;
                    peakPending = Math.Max(peakPending, economy.WaitingForHearse);
                }

                double warningPercent = 100.0 * warned / residents;
                double waitTicks = pendingResidents > 0 ? (double)waitAge / pendingResidents : 0;
                csv.WriteLine(FormattableString.Invariant(
                    $"{seed},{cemetery},{100.0 * covered / residents:F2},{warningPercent:F2},{100.0 * pendingResidents / residents:F2},{waitTicks:F2},{deaths + economy.TodayDeaths},{buried},{capacity},{city.CompletedDeathcarePickups},{(double)hearseTicks / (FullTicks - DecisionTick + 1):F2},{peakPending},{economy.WaitingForHearse}"));
                if (cemetery)
                {
                    Assert.Equal(residents, covered);
                    Assert.True(warningPercent < 10, $"Seed {seed}: {warningPercent:F2}% warned");
                    Assert.True(waitTicks < 40, $"Seed {seed}: {waitTicks:F2} ticks waiting");
                }
                else
                {
                    Assert.Equal(0, covered);
                    Assert.True(warningPercent >= 10, $"Seed {seed}: only {warningPercent:F2}% warned without a cemetery");
                }
            }
        }
    }
}
