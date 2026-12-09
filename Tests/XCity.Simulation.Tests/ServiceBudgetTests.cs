using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class ServiceBudgetTests
    {
        [Fact]
        public void FundingCurveHasExactDefaultAndDiminishingReturns()
        {
            Assert.Equal(1.0f, CityEconomyV2.FundingEfficiency(100));
            Assert.Equal(100, CityEconomyV2.FundingEfficiencyPercent(100));

            Assert.Equal(0.5f, CityEconomyV2.FundingEfficiency(50), 4);
            Assert.Equal(50, CityEconomyV2.FundingEfficiencyPercent(50));

            float high = CityEconomyV2.FundingEfficiency(150);
            Assert.Equal(1.25f, high, 4);
            Assert.True(high > 1.0f && high < 1.5f, $"Expected diminishing returns at 150%, got {high}.");
            Assert.Equal(125, CityEconomyV2.FundingEfficiencyPercent(150));
        }

        [Fact]
        public void LoweringFundingTo50ShrinksCoverageRadiusFleetLimitsUtilitiesAndHappiness()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            roads.Execute(net =>
            {
                var n0 = net.AddNode(new Vec3(20, 0, 160));
                var n1 = net.AddNode(new Vec3(460, 0, 160));
                net.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(20, 0, 160), new Vec3(460, 0, 160)), RoadKind.Street);
            });
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, 500000, zones) { BypassPollutionSeparation = true };
            var economy = new CityEconomyV2(buildings);

            Assert.True(buildings.TryPlaceManual(BuildingModel.DieselPlant, new Vec2(50, 174), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.FireStation, new Vec2(100, 176), 0, 1, out var fireReceipt));
            Assert.True(buildings.TryPlaceManual(BuildingModel.ProvincialPolice, new Vec2(150, 178), 0, 1, out var policeReceipt));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Crematorium, new Vec2(205, 178), 0, 1, out var cremReceipt));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Landfill, new Vec2(260, 180), 0, 1, out var wasteReceipt));
            Assert.True(buildings.TryPlaceManual(BuildingModel.BusDepot, new Vec2(365, 185), 0, 1, out var depotReceipt));

            // FireStation base radius is ServiceCatalog.Get(FireStation).Radius * 5.5f.
            // Place home at ~50% of that radius (plus ~32m curbWalk) so it is covered at 100% and uncovered at 50%.
            float fireBaseRadius = ServiceCatalog.Get(BuildingModel.FireStation).Radius * ServiceCoverageV2.CivicServiceMetersPerRadiusUnit;
            float homeX = 100f + fireBaseRadius * 0.50f;
            Assert.True(buildings.TryPlaceManual(BuildingModel.Apartment, new Vec2(homeX, 144), 0, 1, out var homeReceipt));
            buildings.GetSimulationRef(homeReceipt.BuildingId).ResidentCount = 24;

            economy.Utilities.RefreshUtilities(12);
            economy.Services.Refresh(buildings);

            int baseFireVehicles = buildings.MaxVehicles(fireReceipt.BuildingId);
            int basePoliceVehicles = buildings.MaxVehicles(policeReceipt.BuildingId);
            int baseCremVehicles = buildings.MaxVehicles(cremReceipt.BuildingId);
            int baseWasteVehicles = buildings.MaxVehicles(wasteReceipt.BuildingId);
            int baseDepotVehicles = buildings.MaxVehicles(depotReceipt.BuildingId);
            int baseCremCap = DeathcareDispatchV2.CrematoriumCapacity(buildings, cremReceipt.BuildingId);
            long basePowerCap = economy.Utilities.PowerCapacityKw;
            var homeAt100 = buildings.GetSimulationRef(homeReceipt.BuildingId);
            int baseHappiness = economy.HomeHappiness(homeAt100);

            Assert.Equal(0, economy.ServiceFundingHappinessDelta());
            Assert.True((homeAt100.Coverage & CoverageV2.Fire) != 0, "Home should be within Fire coverage at 100% funding.");
            Assert.True(baseFireVehicles >= 3);
            Assert.True(basePoliceVehicles >= 6);
            Assert.True(baseCremVehicles >= 5);
            Assert.True(baseWasteVehicles >= 2);
            Assert.True(baseDepotVehicles >= 4);

            economy.SetFunding(BudgetService.Fire, 50);
            economy.SetFunding(BudgetService.Police, 50);
            economy.SetFunding(BudgetService.Health, 50);
            economy.SetFunding(BudgetService.Garbage, 50);
            economy.SetFunding(BudgetService.Power, 50);
            economy.SetFunding(BudgetService.Water, 50);
            economy.SetFunding(BudgetService.Transit, 50);

            economy.Utilities.RefreshUtilities(12);
            economy.Services.Refresh(buildings);

            var homeAt50 = buildings.GetSimulationRef(homeReceipt.BuildingId);
            Assert.True((homeAt50.Coverage & CoverageV2.Fire) == 0, "Fire coverage radius should shrink at 50% funding.");
            Assert.InRange(buildings.MaxVehicles(fireReceipt.BuildingId), 1, baseFireVehicles - 1);
            Assert.InRange(buildings.MaxVehicles(policeReceipt.BuildingId), 1, basePoliceVehicles - 1);
            Assert.InRange(buildings.MaxVehicles(cremReceipt.BuildingId), 1, baseCremVehicles - 1);
            Assert.InRange(buildings.MaxVehicles(wasteReceipt.BuildingId), 1, baseWasteVehicles - 1);
            Assert.InRange(buildings.MaxVehicles(depotReceipt.BuildingId), 1, baseDepotVehicles - 1);
            Assert.True(DeathcareDispatchV2.CrematoriumCapacity(buildings, cremReceipt.BuildingId) < baseCremCap);
            Assert.True(economy.Utilities.PowerCapacityKw < basePowerCap);
            Assert.True(economy.HomeHappiness(homeAt50) < baseHappiness, "HomeHappiness should drop when service funding is at 50%.");
        }

        [Fact]
        public void RaisingFundingTo150GivesDiminishingReturnsAndBoostsHappiness()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            roads.Execute(net =>
            {
                var n0 = net.AddNode(new Vec3(20, 0, 160));
                var n1 = net.AddNode(new Vec3(460, 0, 160));
                net.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(20, 0, 160), new Vec3(460, 0, 160)), RoadKind.Street);
            });
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, 500000, zones);
            var economy = new CityEconomyV2(buildings);

            Assert.True(buildings.TryPlaceManual(BuildingModel.DieselPlant, new Vec2(50, 174), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.ProvincialPolice, new Vec2(100, 178), 0, 1, out var policeReceipt));
            Assert.True(buildings.TryPlaceManual(BuildingModel.FireStation, new Vec2(150, 176), 0, 1, out _));

            float fireBaseRadius = ServiceCatalog.Get(BuildingModel.FireStation).Radius * ServiceCoverageV2.CivicServiceMetersPerRadiusUnit;
            // Accounting for ~32m curbWalk: at 0.85x road distance (~116m total), uncovered at 100% (~99m) and covered at 150% (~124m).
            Assert.True(buildings.TryPlaceManual(BuildingModel.Apartment, new Vec2(150f + fireBaseRadius * 0.85f, 144), 0, 1, out var midHomeReceipt));
            // At 1.15x road distance (~146m total), remains uncovered at 150% (~124m) whereas linear 1.5x (~148.5m) would cover it.
            Assert.True(buildings.TryPlaceManual(BuildingModel.Apartment, new Vec2(150f + fireBaseRadius * 1.15f, 144), 0, 1, out var farHomeReceipt));

            buildings.GetSimulationRef(midHomeReceipt.BuildingId).ResidentCount = 20;

            economy.Utilities.RefreshUtilities(12);
            economy.Services.Refresh(buildings);

            int basePoliceVehicles = buildings.MaxVehicles(policeReceipt.BuildingId);
            long basePowerCap = economy.Utilities.PowerCapacityKw;
            int baseHappiness = economy.HomeHappiness(buildings.GetSimulationRef(midHomeReceipt.BuildingId));
            Assert.True((buildings.GetSimulationRef(midHomeReceipt.BuildingId).Coverage & CoverageV2.Fire) == 0);

            economy.SetFunding(BudgetService.Fire, 150);
            economy.SetFunding(BudgetService.Police, 150);
            economy.SetFunding(BudgetService.Power, 150);
            economy.SetFunding(BudgetService.Health, 150);

            economy.Utilities.RefreshUtilities(12);
            economy.Services.Refresh(buildings);

            int boostedPoliceVehicles = buildings.MaxVehicles(policeReceipt.BuildingId);
            Assert.True(boostedPoliceVehicles > basePoliceVehicles);
            Assert.True(boostedPoliceVehicles < basePoliceVehicles * 1.5f,
                $"Expected diminishing fleet scaling (<1.5x of {basePoliceVehicles}), got {boostedPoliceVehicles}.");
            Assert.True(economy.Utilities.PowerCapacityKw > basePowerCap);
            Assert.True(economy.Utilities.PowerCapacityKw < basePowerCap * 1.5,
                $"Expected diminishing power scaling (<1.5x of {basePowerCap}), got {economy.Utilities.PowerCapacityKw}.");
            Assert.True((buildings.GetSimulationRef(midHomeReceipt.BuildingId).Coverage & CoverageV2.Fire) != 0,
                "Mid-range home should gain Fire coverage at 150% funding.");
            Assert.True((buildings.GetSimulationRef(farHomeReceipt.BuildingId).Coverage & CoverageV2.Fire) == 0,
                "Far home should stay uncovered at 150% funding (1.25x diminishing curve).");
            Assert.True(economy.HomeHappiness(buildings.GetSimulationRef(midHomeReceipt.BuildingId)) > baseHappiness,
                "HomeHappiness should increase when service funding is raised to 150%.");
        }

        [Fact]
        public void DayNightBudgetSplitSwitchesActiveFundingFromDayRhythm()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            roads.Execute(net =>
            {
                var n0 = net.AddNode(new Vec3(20, 0, 160));
                var n1 = net.AddNode(new Vec3(260, 0, 160));
                net.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(20, 0, 160), new Vec3(260, 0, 160)), RoadKind.Street);
            });
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, 500000, zones);
            var economy = new CityEconomyV2(buildings);

            Assert.True(buildings.TryPlaceManual(BuildingModel.DieselPlant, new Vec2(60, 174), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.ProvincialPolice, new Vec2(120, 178), 0, 1, out var policeReceipt));

            // Default is Day
            Assert.False(economy.IsNightBudgetActive);
            economy.SetFunding(BudgetService.Police, 150, night: false);
            economy.SetFunding(BudgetService.Police, 50, night: true);
            economy.SetFunding(BudgetService.Power, 100, night: false);
            economy.SetFunding(BudgetService.Power, 50, night: true);

            // Daytime (Midday = 12:00)
            economy.SetTimeOfDay(12f);
            Assert.False(economy.IsNightBudgetActive);
            Assert.Equal(150, economy.GetFunding(BudgetService.Police));
            economy.Utilities.RefreshUtilities(12);
            int dayPoliceVehicles = buildings.MaxVehicles(policeReceipt.BuildingId);
            long dayPowerCap = economy.Utilities.PowerCapacityKw;

            // QuietNight (23:30)
            Assert.Equal(DayPeriod.QuietNight, DayRhythmV2.PeriodAt(23.5f));
            economy.SetTimeOfDay(23.5f);
            Assert.True(economy.IsNightBudgetActive);
            Assert.Equal(50, economy.GetFunding(BudgetService.Police));
            Assert.Equal(50, economy.GetFunding(BudgetService.Power));
            economy.Utilities.RefreshUtilities(23);
            int nightPoliceVehicles = buildings.MaxVehicles(policeReceipt.BuildingId);
            long nightPowerCap = economy.Utilities.PowerCapacityKw;

            Assert.True(nightPoliceVehicles < dayPoliceVehicles,
                $"Expected night police fleet ({nightPoliceVehicles}) < day fleet ({dayPoliceVehicles}).");
            Assert.True(nightPowerCap < dayPowerCap,
                $"Expected night power capacity ({nightPowerCap}) < day capacity ({dayPowerCap}).");

            // MorningRush (08:00) switches back to Day
            Assert.Equal(DayPeriod.MorningRush, DayRhythmV2.PeriodAt(8f));
            economy.SetTimeOfDay(8f);
            Assert.False(economy.IsNightBudgetActive);
            Assert.Equal(150, economy.GetFunding(BudgetService.Police));
            Assert.Equal(dayPoliceVehicles, buildings.MaxVehicles(policeReceipt.BuildingId));
        }

        [Fact]
        public void LegacySnapshotWithShortFundingAndNullNightFundingDefaultsCleanlyTo100()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic);
            var economy = city.Economy;

            // Test full Day + Night round-trip across all 8 services
            economy.SetFunding(BudgetService.Education, 120, night: false);
            economy.SetFunding(BudgetService.Power, 140, night: false);
            economy.SetFunding(BudgetService.Transit, 60, night: false);
            economy.SetFunding(BudgetService.Fire, 80, night: true);
            economy.SetFunding(BudgetService.Water, 70, night: true);
            economy.SetFunding(BudgetService.Garbage, 50, night: true);

            var snapshot = CitySnapshotV2.Capture(city);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(120, restored.Economy.GetFunding(BudgetService.Education, night: false));
            Assert.Equal(140, restored.Economy.GetFunding(BudgetService.Power, night: false));
            Assert.Equal(60, restored.Economy.GetFunding(BudgetService.Transit, night: false));
            Assert.Equal(80, restored.Economy.GetFunding(BudgetService.Fire, night: true));
            Assert.Equal(70, restored.Economy.GetFunding(BudgetService.Water, night: true));
            Assert.Equal(50, restored.Economy.GetFunding(BudgetService.Garbage, night: true));

            // Simulate a legacy save with only 4 ServiceFunding entries and null ServiceFundingNight
            snapshot.ServiceFunding = new[] { 120, 80, 50, 150 };
            snapshot.ServiceFundingNight = null;

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var legacy));
            Assert.Equal(120, legacy.Economy.GetFunding(BudgetService.Education, night: false));
            Assert.Equal(80, legacy.Economy.GetFunding(BudgetService.Health, night: false));
            Assert.Equal(50, legacy.Economy.GetFunding(BudgetService.Police, night: false));
            Assert.Equal(150, legacy.Economy.GetFunding(BudgetService.Fire, night: false));
            Assert.Equal(CityEconomyV2.DefaultFunding, legacy.Economy.GetFunding(BudgetService.Garbage, night: false));
            Assert.Equal(CityEconomyV2.DefaultFunding, legacy.Economy.GetFunding(BudgetService.Power, night: false));
            Assert.Equal(CityEconomyV2.DefaultFunding, legacy.Economy.GetFunding(BudgetService.Water, night: false));
            Assert.Equal(CityEconomyV2.DefaultFunding, legacy.Economy.GetFunding(BudgetService.Transit, night: false));

            for (int i = 0; i < CityEconomyV2.BudgetServiceCount; i++)
                Assert.Equal(CityEconomyV2.DefaultFunding, legacy.Economy.GetFunding((BudgetService)i, night: true));
        }
    }
}
