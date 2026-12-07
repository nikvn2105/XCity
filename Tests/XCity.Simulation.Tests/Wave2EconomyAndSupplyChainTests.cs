using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class Wave2EconomyAndSupplyChainTests
    {
        private sealed class Wave2TestCity
        {
            internal readonly ContinuousHeightmap Terrain = new ContinuousHeightmap(257, 4);
            internal readonly RoadNetworkV2 Roads = new RoadNetworkV2(1024);
            internal readonly ZoneStripSystem Zones;
            internal readonly BuildingManagerV2 Buildings;
            internal readonly DistrictManagerV2 Districts = new DistrictManagerV2();
            internal readonly CityEconomyV2 Economy;
            internal readonly EntityId WestRoad, EastRoad, SouthRoad;

            internal Wave2TestCity(bool sandbox = false)
            {
                // Flat land for z <= 800, water for z > 800 so shore utilities place cleanly at z ~ 800
                // while large Vietnam buildings have ample non-overlapping space along z = 300 and z = 540.
                for (int x = 0; x < 257; x++)
                {
                    for (int z = 0; z < 257; z++)
                    {
                        float wz = z * 4f;
                        float h = Math.Min(2f, (800f - wz) * 0.05f);
                        Terrain.SetHeight(x * 257 + z, h);
                    }
                }
                var w0 = Roads.AddNode(new Vec3(40, 2f, 300));
                var mid = Roads.AddNode(new Vec3(480, 2f, 300));
                var e0 = Roads.AddNode(new Vec3(960, 2f, 300));
                var sMid = Roads.AddNode(new Vec3(480, 2f, 540));
                var sEast = Roads.AddNode(new Vec3(960, 2f, 540));
                var shoreMid = Roads.AddNode(new Vec3(480, 2f, 756));
                var shoreWest = Roads.AddNode(new Vec3(360, 2f, 756));
                var shoreEast = Roads.AddNode(new Vec3(600, 2f, 756));

                WestRoad = Roads.AddEdge(w0, mid, CubicBezier3D.Line(new Vec3(40, 2f, 300), new Vec3(480, 2f, 300)), RoadKind.Street);
                EastRoad = Roads.AddEdge(mid, e0, CubicBezier3D.Line(new Vec3(480, 2f, 300), new Vec3(960, 2f, 300)), RoadKind.Street);
                Roads.AddEdge(mid, sMid, CubicBezier3D.Line(new Vec3(480, 2f, 300), new Vec3(480, 2f, 540)), RoadKind.Street);
                SouthRoad = Roads.AddEdge(sMid, sEast, CubicBezier3D.Line(new Vec3(480, 2f, 540), new Vec3(960, 2f, 540)), RoadKind.Street);
                Roads.AddEdge(sMid, shoreMid, CubicBezier3D.Line(new Vec3(480, 2f, 540), new Vec3(480, 2f, 756)), RoadKind.Street);
                Roads.AddEdge(shoreWest, shoreMid, CubicBezier3D.Line(new Vec3(360, 2f, 756), new Vec3(480, 2f, 756)), RoadKind.Street);
                Roads.AddEdge(shoreMid, shoreEast, CubicBezier3D.Line(new Vec3(480, 2f, 756), new Vec3(600, 2f, 756)), RoadKind.Street);

                Zones = new ZoneStripSystem(Roads, Terrain);
                Buildings = new BuildingManagerV2(Roads, Terrain, 5_000_000, Zones, Districts, sandbox: sandbox);
                Economy = new CityEconomyV2(Buildings, Districts, seed: 1337);

                Place(BuildingModel.CoalPlant, 90, 280);
                Place(BuildingModel.LargeWaterPump, 420, 787.9f);
                Place(BuildingModel.WastewaterWorks, 540, 781.9f);
            }

            internal EntityId Place(BuildingModel model, float x, float z)
            {
                Assert.True(Buildings.TryPlaceManual(model, new Vec2(x, z), 0f, 1, out var cmd),
                    $"Failed to place {model} at ({x}, {z})");
                return cmd.BuildingId;
            }

            internal void Tick(int count)
            {
                for (int i = 0; i < count; i++) Economy.Tick();
            }
        }

        [Fact]
        public void OverloadedSeatsBlockEducationProgressionAndAddedCapacityUnlocksIt()
        {
            var city = new Wave2TestCity();
            // Preschool has 120 base seats. Place 1 Preschool at (214, 290) and 8 compact VnTownhouseRow homes
            // (56 residents each, ~17 children each => ~136 children > 120 seats).
            city.Place(BuildingModel.Preschool, 220, 290);
            city.Place(BuildingModel.Clinic, 430, 290);
            city.Place(BuildingModel.SmallPark, 220, 255);

            var homes = new List<EntityId>
            {
                city.Place(BuildingModel.VnTownhouseRow, 180, 290),
                city.Place(BuildingModel.VnTownhouseRow, 316, 290),
                city.Place(BuildingModel.VnTownhouseRow, 180, 310),
                city.Place(BuildingModel.VnTownhouseRow, 218, 310),
                city.Place(BuildingModel.VnTownhouseRow, 256, 310)
            };

            // Cut education funding to 50% -> Preschool seats drop from 120 to 60.
            city.Economy.SetFunding(BudgetService.Education, 50);
            city.Tick(1);
            Assert.Equal(60, city.Economy.Services.GetEducationSeats(EducationTierV2.Preschool));

            // Restore 100% funding -> 120 seats. Add 3 more VnTownhouseRow so total children (~136) > 120 seats!
            city.Economy.SetFunding(BudgetService.Education, 100);
            homes.Add(city.Place(BuildingModel.VnTownhouseRow, 142, 310));
            homes.Add(city.Place(BuildingModel.VnTownhouseRow, 294, 310));
            homes.Add(city.Place(BuildingModel.VnTownhouseRow, 350, 290));

            city.Tick(HousingRules.HousingInterval * 5);
            Assert.Equal(120, city.Economy.Services.GetEducationSeats(EducationTierV2.Preschool));

            int level1Count = 0;
            int blockedCount = 0;
            foreach (var id in homes)
            {
                ref var home = ref city.Buildings.GetSimulationRef(id);
                Assert.True(home.ResidentCount > 0);
                if (home.EducationLevel == 1) level1Count++;
                else if (home.EducationLevel == 0) blockedCount++;
            }
            Assert.True(level1Count > 0, "Expected homes within Preschool seat capacity to advance to EducationLevel 1.");
            Assert.True(blockedCount > 0, "Expected overloaded Preschool seats to block excess homes at EducationLevel 0.");

            // Add PrimarySchool (360 seats, radius 55m) covering all homes within road+curb distance -> unlocks 0 -> 1.
            city.Place(BuildingModel.PrimarySchool, 154, 290);
            city.Place(BuildingModel.PrimarySchool, 206, 290);
            city.Place(BuildingModel.PrimarySchool, 291, 290);
            city.Place(BuildingModel.PrimarySchool, 324, 310);
            city.Tick(HousingRules.HousingInterval * 2);
            foreach (var id in homes)
                Assert.Equal(1, city.Buildings.GetSimulationRef(id).EducationLevel);

            // Without HighSchool, homes stay capped at EducationLevel 1.
            city.Tick(HousingRules.HousingInterval * 2);
            foreach (var id in homes)
                Assert.Equal(1, city.Buildings.GetSimulationRef(id).EducationLevel);

            // Add HighSchool (720 seats, radius 77m) -> homes advance 1 -> 2.
            city.Place(BuildingModel.HighSchool, 110, 310);
            city.Place(BuildingModel.HighSchool, 237, 290);
            city.Place(BuildingModel.HighSchool, 346, 310);
            city.Tick(HousingRules.HousingInterval * 2);
            foreach (var id in homes)
                Assert.Equal(2, city.Buildings.GetSimulationRef(id).EducationLevel);

            // Add University (1600 seats, radius 110m) -> homes advance 2 -> 3 and UniversityResidents > 0.
            city.Place(BuildingModel.University, 74, 310);
            city.Place(BuildingModel.University, 266, 290);
            city.Place(BuildingModel.University, 378, 310);
            city.Tick(HousingRules.HousingInterval * 2);
            foreach (var id in homes)
                Assert.Equal(3, city.Buildings.GetSimulationRef(id).EducationLevel);
            Assert.True(city.Economy.UniversityResidents > 0);
        }

        [Fact]
        public void IndustrialUpgradesLevel1To3WithEducationFreightAndLandValueLoweringPollutionAndRaisingTax()
        {
            var city = new Wave2TestCity();
            // Place industrial factory without freight hub first, surrounded within 48m by parks & civic services
            // so EffectiveLandValue exceeds 48 even with L1/L2 pollution.
            var factoryId = city.Place(BuildingModel.Factory, 600, 290);
            city.Place(BuildingModel.SmallPark, 600, 255);
            city.Place(BuildingModel.SmallPark, 575, 260);
            city.Place(BuildingModel.SmallPark, 625, 260);
            city.Place(BuildingModel.Clinic, 575, 290);
            city.Place(BuildingModel.PolicePost, 625, 290);
            city.Place(BuildingModel.FireStationSmall, 640, 290);

            // Educated residential cluster.
            city.Place(BuildingModel.PrimarySchool, 250, 290);
            city.Place(BuildingModel.HighSchool, 275, 290);
            city.Place(BuildingModel.Clinic, 225, 290);
            city.Place(BuildingModel.SmallPark, 250, 255);
            city.Place(BuildingModel.VnSocialHousing, 250, 310);

            city.Tick(HousingRules.HousingInterval * 4);

            ref var factoryBefore = ref city.Buildings.GetSimulationRef(factoryId);
            Assert.Equal((byte)1, factoryBefore.Level);
            float l1Air = city.Economy.Fields.SampleAirPollution(factoryBefore.Footprint.Center);
            int l1Tax = city.Economy.Budget.IndustrialTax;
            Assert.True(l1Air > 0f);
            Assert.True(l1Tax > 0);

            // Add LargeRailStation freight hub -> unlocks Industrial Level 1 -> 2 -> 3 upgrades.
            city.Place(BuildingModel.LargeRailStation, 720, 290);
            city.Tick(CityEconomyV2.GrowthInterval * 45);

            ref var factoryAfter = ref city.Buildings.GetSimulationRef(factoryId);
            Assert.Equal((byte)3, factoryAfter.Level);
            float l3Air = city.Economy.Fields.SampleAirPollution(factoryAfter.Footprint.Center);
            int l3Tax = city.Economy.Budget.IndustrialTax;

            Assert.True(l3Air < l1Air, $"Expected L3 air pollution ({l3Air}) < L1 ({l1Air}).");
            Assert.True(l3Tax > l1Tax, $"Expected L3 industrial tax ({l3Tax}) > L1 ({l1Tax}).");
        }

        [Fact]
        public void OfficeDemandDrivesOfficeModelsInHighLandValueHighEducationCommercialZones()
        {
            var city = new Wave2TestCity(sandbox: true);
            // Educated university workforce along WestRoad (PrimarySchool directly across from VnSocialHousing at x=250).
            city.Place(BuildingModel.PrimarySchool, 250, 290);
            city.Place(BuildingModel.HighSchool, 275, 290);
            city.Place(BuildingModel.University, 315, 290);
            city.Place(BuildingModel.Clinic, 225, 290);
            city.Place(BuildingModel.SmallPark, 250, 255);
            city.Place(BuildingModel.VnSocialHousing, 250, 310);

            // High land-value corridor along EastRoad (parks + civic services lifting land value well above 65).
            city.Place(BuildingModel.Clinic, 540, 310);
            city.Place(BuildingModel.PolicePost, 580, 310);
            city.Place(BuildingModel.FireStationSmall, 620, 310);
            city.Place(BuildingModel.SmallPark, 530, 260);
            city.Place(BuildingModel.SmallPark, 570, 260);
            city.Place(BuildingModel.SmallPark, 610, 260);
            city.Place(BuildingModel.SmallPark, 650, 260);

            // Advance residents to Level 3 (University) so OfficeDemand is strongly positive.
            city.Tick(HousingRules.HousingInterval * 5);
            Assert.True(city.Economy.UniversityResidents > 0);
            Assert.True(city.Economy.OfficeDemand > 0, $"Expected positive OfficeDemand, got {city.Economy.OfficeDemand}");

            // Zone commercial strip on NORTH side (side = +1) of EastRoad in the high land-value corridor.
            city.Zones.FillEdgeSide(city.EastRoad, 1, ZoneCategory.Commercial, ZoneDensity.Low);

            city.Tick(CityEconomyV2.GrowthInterval * 12);

            var ids = new List<EntityId>();
            city.Buildings.CopyIds(ids);
            int officeCount = 0;
            int commercialCount = 0;
            float maxCommLand = 0f;
            float minCommX = float.MaxValue, maxCommX = 0f, sampleZ = 0f;
            foreach (var id in ids)
            {
                ref var b = ref city.Buildings.GetSimulationRef(id);
                if (b.Type == CellType.Commercial)
                {
                    commercialCount++;
                    float lv = city.Economy.EffectiveLandValue(b.Footprint.Center);
                    if (lv > maxCommLand) maxCommLand = lv;
                    if (b.Footprint.Center.X < minCommX) minCommX = b.Footprint.Center.X;
                    if (b.Footprint.Center.X > maxCommX) maxCommX = b.Footprint.Center.X;
                    sampleZ = b.Footprint.Center.Z;
                }
                if (b.Model is BuildingModel.Office or BuildingModel.OfficeTower or BuildingModel.VnGradeATower)
                    officeCount++;
            }
            float sampleLand = city.Economy.EffectiveLandValue(new Vec2(660, 292));
            Assert.True(officeCount > 0,
                $"Expected OfficeDemand ({city.Economy.OfficeDemand}) to spawn/upgrade office buildings " +
                $"(commercialCount={commercialCount}, x=[{minCommX:F0}..{maxCommX:F0}], z={sampleZ:F1}, maxCommLand={maxCommLand:F1}, " +
                $"sampleLand={sampleLand:F1}, uni={city.Economy.UniversityResidents}).");
            Assert.True(city.Economy.OfficeJobs > 0);
        }

        [Fact]
        public void VietnameseThreeSectorSupplyChainComputesAllSectorsWithBonusAndZeroAllocations()
        {
            var city = new Wave2TestCity();

            // Sector 1: Agri-Food (RiceFarm/VegetableFarm -> RiceMill/VnFoodFactory -> Market/VnSupermarket)
            city.Place(BuildingModel.RiceFarm, 170, 290);
            city.Place(BuildingModel.VegetableFarm, 200, 290);
            city.Place(BuildingModel.RiceMill, 230, 290);
            city.Place(BuildingModel.VnFoodFactory, 310, 290);
            city.Place(BuildingModel.Market, 390, 290);
            city.Place(BuildingModel.VnSupermarket, 430, 290);

            // Sector 2: Textile-Consumer (VnGarmentFactory -> VnShoppingPlaza/VnMegaMall)
            city.Place(BuildingModel.VnGarmentFactory, 550, 290);
            city.Place(BuildingModel.VnGarmentFactory, 630, 290);
            city.Place(BuildingModel.VnGarmentFactory, 710, 290);
            city.Place(BuildingModel.VnShoppingPlaza, 620, 310);

            // Sector 3: Machinery-Electronics (VnMechanicalPlant -> LargeRailStation)
            city.Place(BuildingModel.VnMechanicalPlant, 560, 530);
            city.Place(BuildingModel.LargeRailStation, 680, 530);

            // Warm up buffers and caches.
            city.Tick(12);

            var report = city.Economy.SupplyChain;
            Assert.True(report.AgriFood.InputUnits > 0);
            Assert.True(report.AgriFood.OutputUnits > 0);
            Assert.True(report.AgriFood.DemandUnits > 0);
            Assert.Equal(100, report.AgriFood.SelfSufficiencyPercent);
            Assert.True(report.AgriFood.IsSelfSufficient);
            Assert.True(report.AgriFood.ValueAddedBonus > 0);

            Assert.True(report.TextileConsumer.OutputUnits > 0);
            Assert.True(report.TextileConsumer.DemandUnits > 0);
            Assert.Equal(100, report.TextileConsumer.SelfSufficiencyPercent);
            Assert.True(report.TextileConsumer.IsSelfSufficient);
            Assert.True(report.TextileConsumer.ValueAddedBonus > 0);

            Assert.True(report.MachineryElectronics.InputUnits > 0);
            Assert.True(report.MachineryElectronics.DemandUnits > 0);
            Assert.Equal(100, report.MachineryElectronics.SelfSufficiencyPercent);
            Assert.True(report.MachineryElectronics.IsSelfSufficient);
            Assert.True(report.MachineryElectronics.ValueAddedBonus > 0);

            int expectedBonus = report.AgriFood.ValueAddedBonus
                + report.TextileConsumer.ValueAddedBonus
                + report.MachineryElectronics.ValueAddedBonus;
            Assert.Equal(expectedBonus, report.DomesticValueAddedBonus);
            Assert.True(report.DomesticValueAddedBonus > 0);
            Assert.Equal(report.ExportRevenue, city.Economy.Budget.CargoExportIncome + city.Economy.Budget.FarmIncome);

            // Verify 0 heap allocations in steady-state economy ticks with all 3 sectors active.
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 21; i++)
                city.Economy.Tick();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(0L, allocated);
        }
    }
}
