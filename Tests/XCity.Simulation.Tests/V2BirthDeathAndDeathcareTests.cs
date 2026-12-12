using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2BirthDeathAndDeathcareTests
    {
        [Fact]
        public void NaturalBirthsRespondToHousingTypeHealthcareHappinessAndTax()
        {
            int familyBirths = 0, studioBirths = 0, healthyBirths = 0, unservicedBirths = 0, highTaxBirths = 0;
            for (long cycle = 0; cycle < 24; cycle++)
            {
                familyBirths += HousingRules.ComputeNaturalBirths(
                    BuildingModel.VnTownhouseRow, 40, 60, 120, true, true, 78, 10, true, 0f, 0u, cycle);
                studioBirths += HousingRules.ComputeNaturalBirths(
                    BuildingModel.VnMiniApartment, 40, 60, 120, true, true, 78, 10, true, 0f, 0u, cycle);
                healthyBirths += HousingRules.ComputeNaturalBirths(
                    BuildingModel.VnSocialHousing, 50, 80, 180, true, true, 75, 10, true, 0f, 3u, cycle);
                unservicedBirths += HousingRules.ComputeNaturalBirths(
                    BuildingModel.VnSocialHousing, 50, 80, 180, false, false, 50, 10, true, 0f, 3u, cycle);
                highTaxBirths += HousingRules.ComputeNaturalBirths(
                    BuildingModel.VnSocialHousing, 50, 80, 180, true, true, 75, 18, true, 0f, 3u, cycle);
            }

            Assert.True(familyBirths > studioBirths, $"Family housing ({familyBirths}) should exceed studio ({studioBirths}).");
            Assert.True(healthyBirths > unservicedBirths, $"Healthy/educated/happy ({healthyBirths}) should exceed unserviced ({unservicedBirths}).");
            Assert.True(healthyBirths > highTaxBirths, $"Normal tax ({healthyBirths}) should exceed high tax ({highTaxBirths}).");
            Assert.Equal(0, HousingRules.ComputeNaturalBirths(
                BuildingModel.VnTownhouseRow, 40, 120, 120, true, true, 85, 10, true, 0f, 0u, 1));
        }

        [Fact]
        public void NaturalDeathsDecreaseWithHealthcareIncreaseWithDirtyWaterAndAvoidDeathWaves()
        {
            int healthyDeaths = 0, noHealthDeaths = 0, dirtyWaterDeaths = 0;
            for (long cycle = 0; cycle < 48; cycle++)
            {
                healthyDeaths += HousingRules.ComputeNaturalDeaths(30, 150, hasHealth: true, dirtyWater: false, 0f, 0, 5u, cycle);
                noHealthDeaths += HousingRules.ComputeNaturalDeaths(30, 150, hasHealth: false, dirtyWater: false, 0f, 0, 5u, cycle);
                dirtyWaterDeaths += HousingRules.ComputeNaturalDeaths(30, 150, hasHealth: false, dirtyWater: true, 25f, 2, 5u, cycle);
            }

            Assert.True(healthyDeaths > 0);
            Assert.True(noHealthDeaths > healthyDeaths, $"No-healthcare deaths ({noHealthDeaths}) should exceed healthcare deaths ({healthyDeaths}).");
            Assert.True(dirtyWaterDeaths > noHealthDeaths, $"Dirty water/pollution deaths ({dirtyWaterDeaths}) should exceed clean ({noHealthDeaths}).");

            // Anti-death-wave: 48 identical buildings settled on the same tick have staggered phases,
            // so no single tick suffers a simultaneous death spike across all buildings.
            int maxDeathsInSingleCycle = 0;
            int totalAcrossCycles = 0;
            for (long cycle = 0; cycle < 24; cycle++)
            {
                int deathsThisCycle = 0;
                for (int id = 0; id < 48; id++)
                {
                    uint phase = HousingRules.BuildingPhaseHash(id);
                    deathsThisCycle += HousingRules.ComputeNaturalDeaths(8, 40, hasHealth: true, dirtyWater: false, 0f, 0, phase, cycle);
                }
                if (deathsThisCycle > maxDeathsInSingleCycle) maxDeathsInSingleCycle = deathsThisCycle;
                totalAcrossCycles += deathsThisCycle;
            }
            Assert.True(totalAcrossCycles > 0);
            Assert.True(maxDeathsInSingleCycle < 12, $"Anti-death-wave should spread deaths across cycles; max single cycle was {maxDeathsInSingleCycle}.");
        }

        [Fact]
        public void SmallHealthyHomesDoNotRoundEveryFractionalDeathUp()
        {
            for (int id = 0; id < 48; id++)
            {
                uint phase = HousingRules.BuildingPhaseHash(id);
                int deaths = 0;
                const int month = 30 * GameClock.TicksPerDay / HousingRules.HousingInterval;
                for (int cycle = 0; cycle < month; cycle++)
                    deaths += HousingRules.ComputeNaturalDeaths(1, 8, hasHealth: true, dirtyWater: false, 0f, 0, phase, cycle);

                Assert.InRange(deaths, 1, 2);
            }
        }

        [Fact]
        public void AgeGroupInvariantHoldsAcrossAllShiftsAndModels()
        {
            foreach (BuildingModel model in new[] { BuildingModel.VnRuralHome, BuildingModel.VnMiniApartment, BuildingModel.VnSocialHousing, BuildingModel.Apartment })
            {
                for (int residents = 0; residents <= 120; residents += 7)
                {
                    for (int shift = -10; shift <= 10; shift += 5)
                    {
                        var ages = HousingRules.DivideAges(model, residents, healthcare: true, ageShiftPercent: shift);
                        Assert.True(ages.Children >= 0 && ages.Workers >= 0 && ages.Seniors >= 0);
                        Assert.Equal(residents, ages.Children + ages.Workers + ages.Seniors);
                    }
                }
            }
        }

        [Fact]
        public void DeathcareCatalogSpecsAndHearseDimensionsMatchContract()
        {
            var cemData = BuildingCatalog.Get(BuildingModel.Cemetery);
            var cemFp = BuildingCatalog.Footprint(BuildingModel.Cemetery);
            Assert.Equal(CellType.CivicService, cemData.Type);
            Assert.Equal(2200, cemData.Cost);
            Assert.Equal(6.5f, cemData.Height, 2);
            Assert.Equal(12, cemFp.Width);
            Assert.Equal(9, cemFp.Depth);
            Assert.Equal(32, BuildingCatalog.ServiceUpkeep(BuildingModel.Cemetery));
            Assert.Equal(1500, BuildingCatalog.UnlockPopulation(BuildingModel.Cemetery));
            Assert.Equal(12, ServiceCatalog.Jobs(new BuildingFacts { Type = CellType.CivicService, Model = BuildingModel.Cemetery, Level = 1 }));
            Assert.Equal((ServiceCoverage.Deathcare, 1200), ServiceCatalog.Get(BuildingModel.Cemetery));
            Assert.True(CampusCatalog.TryGet(BuildingModel.Cemetery, out var cemCampus));
            Assert.Equal(48, cemCampus.WidthM);
            Assert.Equal(36, cemCampus.DepthM);
            Assert.Equal(3, cemCampus.BaseVehicles);
            Assert.Equal(7, cemCampus.MaxVehicles);

            var cremData = BuildingCatalog.Get(BuildingModel.Crematorium);
            var cremFp = BuildingCatalog.Footprint(BuildingModel.Crematorium);
            Assert.Equal(CellType.CivicService, cremData.Type);
            Assert.Equal(4800, cremData.Cost);
            Assert.Equal(12.0f, cremData.Height, 2);
            Assert.Equal(8, cremFp.Width);
            Assert.Equal(6, cremFp.Depth);
            Assert.Equal(68, BuildingCatalog.ServiceUpkeep(BuildingModel.Crematorium));
            Assert.Equal(4000, BuildingCatalog.UnlockPopulation(BuildingModel.Crematorium));
            Assert.Equal(18, ServiceCatalog.Jobs(new BuildingFacts { Type = CellType.CivicService, Model = BuildingModel.Crematorium, Level = 1 }));
            Assert.True(CampusCatalog.TryGet(BuildingModel.Crematorium, out var cremCampus));
            Assert.Equal(32, cremCampus.WidthM);
            Assert.Equal(24, cremCampus.DepthM);
            Assert.Equal(5, cremCampus.BaseVehicles);
            Assert.Equal(9, cremCampus.MaxVehicles);

            var hearseDim = VehicleScaleCatalog.Get(VehicleModelKind.Hearse);
            Assert.Equal(5.40f, hearseDim.Length, 2);
            Assert.Equal(1.90f, hearseDim.Width, 2);
            Assert.Equal(2.10f, hearseDim.Height, 2);
            Assert.Equal(5.40f, VehicleSimulationV2.VehicleLength(VehicleRole.Hearse, 0), 2);
            Assert.False(string.IsNullOrWhiteSpace(UiText.FollowVehicleLabel(VehicleRole.Hearse, 0)));
            Assert.Contains("Sinh +3", UiText.OverviewDemographics(3, 1, 5));
        }

        [Fact]
        public void CemeteryAndCrematoriumDispatchHearsePickUpDeceasedReturnAndZeroAlloc()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            roads.Execute(net =>
            {
                var n0 = net.AddNode(new Vec3(40, 0, 120));
                var n1 = net.AddNode(new Vec3(360, 0, 120));
                net.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(40, 0, 120), new Vec3(360, 0, 120)), RoadKind.Street);
            });
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, 500000, zones) { BypassPollutionSeparation = true };
            var economy = new CityEconomyV2(buildings);

            // Power + Cemetery + Crematorium + Residential along the street
            Assert.True(buildings.TryPlaceManual(BuildingModel.DieselPlant, new Vec2(60, 134), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Cemetery, new Vec2(130, 146), 0, 1, out var cemReceipt));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Crematorium, new Vec2(210, 140), 0, 1, out var cremReceipt));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Apartment, new Vec2(280, 134), 0, 1, out var homeReceipt));

            Assert.True(buildings.TryGet(cemReceipt.BuildingId, out var cem));
            Assert.Equal(48f, cem.Width, 1);
            Assert.Equal(36f, cem.Depth, 1);
            Assert.True(buildings.TryGet(cremReceipt.BuildingId, out var crem));
            Assert.Equal(32f, crem.Width, 1);
            Assert.Equal(24f, crem.Depth, 1);

            economy.Utilities.RefreshUtilities(12);
            economy.Services.Refresh(buildings);

            // Place pending deceased on the home; Crematorium is closer (210 vs 130) so it should dispatch first
            ref var homeRef = ref buildings.GetSimulationRef(homeReceipt.BuildingId);
            homeRef.ResidentCount = 40;
            homeRef.PendingDeceased = 2;
            homeRef.DeceasedWaitTicks = 1;
            Assert.False(homeRef.HasDeathcareWarning);
            economy.HomeHappiness(homeRef, out var penalties);
            Assert.False(penalties.HasFlag(HomeHappinessPenalty.Deathcare));
            homeRef.DeceasedWaitTicks = 2;
            Assert.True(homeRef.HasDeathcareWarning);
            economy.HomeHappiness(homeRef, out penalties);
            Assert.True(penalties.HasFlag(HomeHappinessPenalty.Deathcare));

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            var dispatch = new DeathcareDispatchV2(buildings, lanes, fleet);

            // First step triggers immediate dispatch
            dispatch.Step(0.1f);
            Assert.Equal(1, dispatch.ActiveHearses);
            Assert.Equal(1, dispatch.Deployed(cremReceipt.BuildingId));

            // Advance simulation until hearse picks up and returns to Crematorium
            for (int i = 0; i < 600 && dispatch.CompletedPickups < 2; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                dispatch.Step(0.1f);
            }

            Assert.Equal(2, dispatch.CompletedPickups);
            Assert.Equal(0, dispatch.ActiveHearses);
            Assert.True(buildings.TryGet(homeReceipt.BuildingId, out var homeAfter));
            Assert.Equal(0, homeAfter.PendingDeceased);
            Assert.Equal(0, homeAfter.DeceasedWaitTicks);
            Assert.False(homeAfter.HasDeathcareWarning);
            Assert.True(buildings.TryGet(cremReceipt.BuildingId, out var cremAfter));
            Assert.Equal(2, cremAfter.DailyProcessed);

            // Now fill Crematorium's daily capacity and verify Cemetery dispatches & increments BuriedCount
            ref var cremRef = ref buildings.GetSimulationRef(cremReceipt.BuildingId);
            cremRef.DailyProcessed = (ushort)DeathcareDispatchV2.CrematoriumCapacity(buildings, cremReceipt.BuildingId);
            ref var homeRef2 = ref buildings.GetSimulationRef(homeReceipt.BuildingId);
            homeRef2.PendingDeceased = 2;

            for (int i = 0; i < 800 && dispatch.CompletedPickups < 4; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                dispatch.Step(0.1f);
            }

            Assert.Equal(4, dispatch.CompletedPickups);
            Assert.True(buildings.TryGet(cemReceipt.BuildingId, out var cemAfter));
            Assert.Equal(2, cemAfter.BuriedCount);

            // 0-alloc steady-state check on DeathcareDispatchV2.Step
            dispatch.Step(0.1f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 40; i++) dispatch.Step(0.1f);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, allocated);
        }

        [Fact]
        public void SaveLoadRoundTripPreservesBirthsDeathsPendingDeceasedBuriedCountAndFacilities()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            roads.Execute(net =>
            {
                var n0 = net.AddNode(new Vec3(40, 0, 120));
                var n1 = net.AddNode(new Vec3(420, 0, 120));
                net.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(40, 0, 120), new Vec3(420, 0, 120)), RoadKind.Street);
            });
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, 500000, zones) { BypassPollutionSeparation = true };
            var economy = new CityEconomyV2(buildings);

            Assert.True(buildings.TryPlaceManual(BuildingModel.DieselPlant, new Vec2(60, 134), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Cemetery, new Vec2(130, 146), 0, 1, out var cemReceipt));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Crematorium, new Vec2(210, 140), 0, 1, out var cremReceipt));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Apartment, new Vec2(300, 134), 0, 1, out var homeReceipt));

            ref var cem = ref buildings.GetSimulationRef(cemReceipt.BuildingId);
            cem.BuriedCount = 17;
            ref var crem = ref buildings.GetSimulationRef(cremReceipt.BuildingId);
            crem.DailyProcessed = 5;
            ref var home = ref buildings.GetSimulationRef(homeReceipt.BuildingId);
            home.ResidentCount = 120;
            home.PendingDeceased = 3;

            // Tick past one housing interval so natural births/deaths record
            for (int i = 0; i < HousingRules.HousingInterval * 2; i++) economy.Tick();
            Assert.Equal(economy.Population, economy.Children + economy.Workers + economy.Seniors);

            int expectedTodayBirths = economy.TodayBirths;
            int expectedTodayDeaths = economy.TodayDeaths;
            int expectedPending = buildings.GetSimulationRef(homeReceipt.BuildingId).PendingDeceased;
            Assert.True(expectedPending >= 3);

            var snapshot = CitySnapshotV2.Capture(economy, new MapSpec(MapStyle.RiverDelta, 77));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));

            Assert.Equal(expectedTodayBirths, restored.Economy.TodayBirths);
            Assert.Equal(expectedTodayDeaths, restored.Economy.TodayDeaths);
            Assert.True(restored.Buildings.TryGet(cemReceipt.BuildingId, out var restoredCem));
            Assert.Equal(BuildingModel.Cemetery, restoredCem.Model);
            Assert.Equal(17, restoredCem.BuriedCount);
            Assert.True(restored.Buildings.TryGet(cremReceipt.BuildingId, out var restoredCrem));
            Assert.Equal(BuildingModel.Crematorium, restoredCrem.Model);
            Assert.Equal(5, restoredCrem.DailyProcessed);
            Assert.True(restored.Buildings.TryGet(homeReceipt.BuildingId, out var restoredHome));
            Assert.Equal(expectedPending, restoredHome.PendingDeceased);
        }
    }
}
