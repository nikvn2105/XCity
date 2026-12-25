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
                        float h = Math.Min(2f, (756 + RoadProfile.Get(RoadKind.Street).HalfWidth +
                            2 + (x * 4 < 480 ? 24 : 36) - wz) * .025f);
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
                Buildings = new BuildingManagerV2(Roads, Terrain, 5_000_000, Zones, Districts, sandbox: sandbox) { BypassPollutionSeparation = true };
                Economy = new CityEconomyV2(Buildings, Districts, seed: 1337);

                Place(BuildingModel.CoalPlant, 90, 280);
                Place(BuildingModel.LargeWaterPump, 420, 776);
                Place(BuildingModel.WastewaterWorks, 540, 781.9f);
            }

            internal void ParkStreet(float x0, float x1, float centerZ)
            {
                float offset = RoadProfile.Get(RoadKind.Street).HalfWidth + 1 +
                    BuildingManagerV2.ManualDimensions(BuildingModel.SmallPark).Depth / 2;
                float z = centerZ < 300 ? centerZ - offset : centerZ + offset;
                var a = new Vec3(x0, 2, z);
                var b = new Vec3(x1, 2, z);
                var start = Roads.AddNode(a);
                Roads.AddEdge(start, Roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
                if (centerZ < 300)
                {
                    Assert.True(Roads.TryGetEdge(EastRoad, out var road));
                    Roads.AddEdge(road.StartNode, start, CubicBezier3D.Line(road.Curve.P0, a), RoadKind.Street);
                }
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
        public void EducationProgressionRequiresBothSecondaryTiers()
        {
            var city = new Wave2TestCity();
            city.Place(BuildingModel.Preschool, 220, 290);
            var home = city.Place(BuildingModel.VnMidriseCondo, 220, 310);
            city.Buildings.GetSimulationRef(home).ResidentCount = 320;
            city.Place(BuildingModel.Clinic, 179, 310);
            city.ParkStreet(160, 285, 364);
            city.Place(BuildingModel.SmallPark, 220, 364);

            city.Economy.SetFunding(BudgetService.Education, 50);
            city.Tick(HousingRules.HousingInterval * 2);
            Assert.Equal(60, city.Economy.Services.GetEducationSeats(EducationTierV2.Preschool));
            Assert.Equal(1, city.Buildings.GetSimulationRef(home).EducationLevel);

            city.Economy.SetFunding(BudgetService.Education, 100);
            city.Tick(HousingRules.HousingInterval * 2);
            Assert.Equal(120, city.Economy.Services.GetEducationSeats(EducationTierV2.Preschool));
            var educated = city.Buildings.GetSimulationRef(home);
            Assert.True(educated.EducationLevel == 1,
                $"Education={educated.EducationLevel}, enrolled={city.Economy.Services.GetEducationEnrolled(EducationTierV2.Preschool)}, coverage={educated.Coverage}, happiness={city.Economy.HomeHappiness(educated)}, residents={educated.ResidentCount}.");

            // Without HighSchool, the block stays at EducationLevel 1.
            city.Tick(HousingRules.HousingInterval * 2);
            Assert.Equal(1, city.Buildings.GetSimulationRef(home).EducationLevel);

            city.Place(BuildingModel.HighSchool, 154, 290);
            city.Tick(HousingRules.HousingInterval * 2);
            Assert.Equal(1, city.Buildings.GetSimulationRef(home).EducationLevel);
            city.Place(BuildingModel.MiddleSchool, 395, 290);
            city.Tick(HousingRules.HousingInterval * 2);
            Assert.Equal(2, city.Buildings.GetSimulationRef(home).EducationLevel);

            city.Place(BuildingModel.University, 300, 290);
            city.Tick(HousingRules.HousingInterval * 2);
            Assert.Equal(3, city.Buildings.GetSimulationRef(home).EducationLevel);
            Assert.True(city.Economy.UniversityResidents > 0);
        }

        [Fact]
        public void IndustrialUpgradesLevel1To3WithEducationFreightAndLandValueLoweringPollutionAndRaisingTax()
        {
            var city = new Wave2TestCity();
            // Place industrial factory without freight hub first, surrounded within 48m by parks & civic services
            // so EffectiveLandValue exceeds 48 even with L1/L2 pollution.
            var factoryId = city.Place(BuildingModel.Factory, 600, 290);
            city.ParkStreet(480, 670, 260);
            city.Place(BuildingModel.SmallPark, 600, 260);
            city.Place(BuildingModel.SmallPark, 575, 260);
            city.Place(BuildingModel.SmallPark, 625, 260);
            city.Place(BuildingModel.Clinic, 575, 290);
            city.Place(BuildingModel.PolicePost, 625, 290);
            city.Place(BuildingModel.FireStationSmall, 640, 290);

            // Educated residential cluster.
            city.Place(BuildingModel.PrimarySchool, 250, 290);
            city.Place(BuildingModel.HighSchool, 310, 290);
            city.Place(BuildingModel.MiddleSchool, 395, 290);
            city.Place(BuildingModel.Clinic, 210, 310);
            city.ParkStreet(160, 285, 364);
            city.Place(BuildingModel.SmallPark, 250, 364);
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
            city.Place(BuildingModel.HighSchool, 310, 290);
            city.Place(BuildingModel.MiddleSchool, 395, 290);
            city.Place(BuildingModel.University, 166, 290);
            city.Place(BuildingModel.Clinic, 210, 310);
            city.ParkStreet(160, 285, 364);
            city.Place(BuildingModel.SmallPark, 250, 364);
            city.Place(BuildingModel.VnSocialHousing, 250, 310);

            // High land-value corridor along EastRoad (parks + civic services lifting land value well above 65).
            city.Place(BuildingModel.Clinic, 540, 310);
            city.Place(BuildingModel.PolicePost, 580, 310);
            city.Place(BuildingModel.FireStationSmall, 620, 310);
            // Keep the two zoning strips separate so a 28 m deep office lot fits.
            city.ParkStreet(480, 670, 220);
            city.Place(BuildingModel.SmallPark, 530, 220);
            city.Place(BuildingModel.SmallPark, 570, 220);
            city.Place(BuildingModel.SmallPark, 610, 220);
            city.Place(BuildingModel.SmallPark, 650, 220);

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
            bool grewLowDensityOffice = false;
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
                if (b.Model == BuildingModel.Office && b.Density == Density.Low && b.Width == 24f && b.Depth == 28f)
                    grewLowDensityOffice = true;
            }
            float sampleLand = city.Economy.EffectiveLandValue(new Vec2(660, 292));
            Assert.True(officeCount > 0,
                $"Expected OfficeDemand ({city.Economy.OfficeDemand}) to spawn/upgrade office buildings " +
                $"(commercialCount={commercialCount}, x=[{minCommX:F0}..{maxCommX:F0}], z={sampleZ:F1}, maxCommLand={maxCommLand:F1}, " +
                $"sampleLand={sampleLand:F1}, uni={city.Economy.UniversityResidents}).");
            Assert.True(grewLowDensityOffice, "Expected direct Office growth on a 24×28 m low-density parcel.");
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
