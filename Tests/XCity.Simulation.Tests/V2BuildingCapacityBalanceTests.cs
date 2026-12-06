using System;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2BuildingCapacityBalanceTests
    {
        private static BuildingFacts MakeFacts(CellType type, BuildingModel model, byte level = 1,
            byte lotW = 1, byte lotD = 1, bool isZoneLot = false) =>
            new BuildingFacts
            {
                Type = type,
                Model = model,
                Level = level,
                LotWidth = isZoneLot ? lotW : (byte)0,
                LotDepth = isZoneLot ? lotD : (byte)0
            };

        [Fact]
        public void LevelScaleReturnsZeroForNonPositiveAndRealisticCurveForLevels1To3()
        {
            Assert.Equal(0, BuildingCatalog.LevelScale(100, 0));
            Assert.Equal(0, BuildingCatalog.LevelScale(100, -1));
            Assert.Equal(100, BuildingCatalog.LevelScale(100, 1));
            Assert.Equal(135, BuildingCatalog.LevelScale(100, 2));
            Assert.Equal(175, BuildingCatalog.LevelScale(100, 3));
        }

        [Fact]
        public void VietnamResidentialTiersAreStrictlyMonotonicAcrossAllLevels()
        {
            var tiers = new[]
            {
                BuildingModel.VnRuralHome,
                BuildingModel.VnVillaCompound,
                BuildingModel.VnTownhouseRow,
                BuildingModel.VnMiniApartment,
                BuildingModel.VnSocialHousing,
                BuildingModel.VnMidriseCondo,
                BuildingModel.VnLuxuryCondo,
                BuildingModel.VnMegaUrban
            };

            for (byte level = 1; level <= 3; level++)
            {
                int prev = 0;
                for (int i = 0; i < tiers.Length; i++)
                {
                    int cap = BuildingCatalog.Residents(MakeFacts(CellType.Residential, tiers[i], level));
                    Assert.True(cap > prev, $"Expected {tiers[i]} L{level} ({cap}) > previous tier ({prev}).");
                    prev = cap;
                }
            }
        }

        [Theory]
        [InlineData(BuildingModel.TubeHouse, 5, 7, 9)]
        [InlineData(BuildingModel.VnRuralHome, 6, 8, 11)]
        [InlineData(BuildingModel.Villa, 6, 8, 11)]
        [InlineData(BuildingModel.RowHouse, 10, 14, 18)]
        [InlineData(BuildingModel.Apartment, 24, 32, 42)]
        [InlineData(BuildingModel.VnVillaCompound, 28, 38, 49)]
        [InlineData(BuildingModel.VnTownhouseRow, 56, 76, 98)]
        [InlineData(BuildingModel.VnMiniApartment, 64, 86, 112)]
        [InlineData(BuildingModel.VnSocialHousing, 180, 243, 315)]
        [InlineData(BuildingModel.VnMidriseCondo, 320, 432, 560)]
        [InlineData(BuildingModel.VnLuxuryCondo, 560, 756, 980)]
        [InlineData(BuildingModel.VnMegaUrban, 1200, 1620, 2100)]
        [InlineData(BuildingModel.Default, 8, 11, 14)]
        public void ResidentialCapacitiesMatchRebalancedLevelProgression(
            BuildingModel model, int expectedL1, int expectedL2, int expectedL3)
        {
            Assert.Equal(0, BuildingCatalog.Residents(MakeFacts(CellType.Residential, model, 0)));
            Assert.Equal(expectedL1, BuildingCatalog.Residents(MakeFacts(CellType.Residential, model, 1)));
            Assert.Equal(expectedL2, BuildingCatalog.Residents(MakeFacts(CellType.Residential, model, 2)));
            Assert.Equal(expectedL3, BuildingCatalog.Residents(MakeFacts(CellType.Residential, model, 3)));
            // Level 3 must never jump to 3x Level 1.
            Assert.True(expectedL3 < expectedL1 * 2, $"L3 ({expectedL3}) must stay below 2x L1 ({expectedL1}).");
        }

        [Theory]
        [InlineData(CellType.Commercial, BuildingModel.Market, 8, 11, 14)]
        [InlineData(CellType.Commercial, BuildingModel.NightMarket, 8, 11, 14)]
        [InlineData(CellType.Commercial, BuildingModel.HighStreet, 12, 16, 21)]
        [InlineData(CellType.Commercial, BuildingModel.Office, 18, 24, 32)]
        [InlineData(CellType.Commercial, BuildingModel.ShoppingMall, 36, 49, 63)]
        [InlineData(CellType.Commercial, BuildingModel.OfficeTower, 48, 65, 84)]
        [InlineData(CellType.Commercial, BuildingModel.VnWholesaleMarket, 85, 115, 149)]
        [InlineData(CellType.Commercial, BuildingModel.VnSupermarket, 75, 101, 131)]
        [InlineData(CellType.Commercial, BuildingModel.VnShophouseRow, 96, 130, 168)]
        [InlineData(CellType.Commercial, BuildingModel.VnShoppingPlaza, 220, 297, 385)]
        [InlineData(CellType.Commercial, BuildingModel.VnMegaMall, 360, 486, 630)]
        [InlineData(CellType.Commercial, BuildingModel.VnGradeATower, 480, 648, 840)]
        [InlineData(CellType.Industrial, BuildingModel.Workshop, 10, 14, 18)]
        [InlineData(CellType.Industrial, BuildingModel.Warehouse, 12, 16, 21)]
        [InlineData(CellType.Industrial, BuildingModel.Factory, 24, 32, 42)]
        [InlineData(CellType.Industrial, BuildingModel.VnMechanicalPlant, 90, 122, 158)]
        [InlineData(CellType.Industrial, BuildingModel.VnGarmentFactory, 140, 189, 245)]
        [InlineData(CellType.Industrial, BuildingModel.VnLogisticsCenter, 110, 149, 193)]
        [InlineData(CellType.Industrial, BuildingModel.VnFoodFactory, 150, 203, 263)]
        [InlineData(CellType.Industrial, BuildingModel.VnElectronicsPlant, 320, 432, 560)]
        [InlineData(CellType.Industrial, BuildingModel.VnIndustrialComplex, 520, 702, 910)]
        public void CommercialAndIndustrialJobsScaleRealisticallyWithLevel(
            CellType type, BuildingModel model, int expectedL1, int expectedL2, int expectedL3)
        {
            Assert.Equal(0, ServiceCatalog.Jobs(MakeFacts(type, model, 0)));
            Assert.Equal(expectedL1, ServiceCatalog.Jobs(MakeFacts(type, model, 1)));
            Assert.Equal(expectedL2, ServiceCatalog.Jobs(MakeFacts(type, model, 2)));
            Assert.Equal(expectedL3, ServiceCatalog.Jobs(MakeFacts(type, model, 3)));
        }

        [Fact]
        public void ZoneLotCommercialAndIndustrialJobsApplyBonusAndLevelScaleWithoutDoubleMultiplying()
        {
            // Commercial zone lot (Model=Default, base 8) on 2x2 lot: 8 * 4 = 32 -> +10% = 35 -> L1: 35, L2: 47, L3: 61.
            var comL1 = MakeFacts(CellType.Commercial, BuildingModel.Default, 1, 2, 2, isZoneLot: true);
            var comL2 = MakeFacts(CellType.Commercial, BuildingModel.Default, 2, 2, 2, isZoneLot: true);
            var comL3 = MakeFacts(CellType.Commercial, BuildingModel.Default, 3, 2, 2, isZoneLot: true);
            Assert.True(comL1.IsZoneLot);
            Assert.Equal(35, ServiceCatalog.Jobs(comL1));
            Assert.Equal(47, ServiceCatalog.Jobs(comL2));
            Assert.Equal(61, ServiceCatalog.Jobs(comL3));

            // Industrial zone lot (Model=Default, base 12) on 2x2 lot: 12 * 4 = 48 -> +10% = 52 -> L1: 52, L2: 70, L3: 91.
            var indL1 = MakeFacts(CellType.Industrial, BuildingModel.Default, 1, 2, 2, isZoneLot: true);
            var indL2 = MakeFacts(CellType.Industrial, BuildingModel.Default, 2, 2, 2, isZoneLot: true);
            var indL3 = MakeFacts(CellType.Industrial, BuildingModel.Default, 3, 2, 2, isZoneLot: true);
            Assert.True(indL1.IsZoneLot);
            Assert.Equal(52, ServiceCatalog.Jobs(indL1));
            Assert.Equal(70, ServiceCatalog.Jobs(indL2));
            Assert.Equal(91, ServiceCatalog.Jobs(indL3));
        }

        [Fact]
        public void MixedUseResidentialPodiumJobsMatchTier()
        {
            Assert.Equal(16, ServiceCatalog.Jobs(MakeFacts(CellType.Residential, BuildingModel.VnMidriseCondo)));
            Assert.Equal(32, ServiceCatalog.Jobs(MakeFacts(CellType.Residential, BuildingModel.VnLuxuryCondo)));
            Assert.Equal(80, ServiceCatalog.Jobs(MakeFacts(CellType.Residential, BuildingModel.VnMegaUrban)));
            Assert.Equal(0, ServiceCatalog.Jobs(MakeFacts(CellType.Residential, BuildingModel.VnRuralHome)));
            Assert.Equal(0, ServiceCatalog.Jobs(MakeFacts(CellType.Residential, BuildingModel.VnTownhouseRow)));
        }

        [Fact]
        public void PublicServicesTransitPortsFarmsAndUtilitiesHaveTieredRealisticJobs()
        {
            // Schools: Preschool < Primary < HighSchool < University
            int pre = ServiceCatalog.Jobs(MakeFacts(CellType.School, BuildingModel.Preschool));
            int pri = ServiceCatalog.Jobs(MakeFacts(CellType.School, BuildingModel.PrimarySchool));
            int high = ServiceCatalog.Jobs(MakeFacts(CellType.School, BuildingModel.HighSchool));
            int uni = ServiceCatalog.Jobs(MakeFacts(CellType.School, BuildingModel.University));
            Assert.Equal(14, pre);
            Assert.Equal(28, pri);
            Assert.Equal(52, high);
            Assert.Equal(120, uni);
            Assert.True(pre < pri && pri < high && high < uni);

            // Civic Tier 1 < Tier 2 < Tier 3
            Assert.True(ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.PolicePost)) <
                        ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.PoliceStation)));
            Assert.True(ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.PoliceStation)) <
                        ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.ProvincialPolice)));
            Assert.True(ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.FireStationSmall)) <
                        ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.FireStation)));
            Assert.True(ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.FireStation)) <
                        ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.ProvincialFireStation)));
            Assert.True(ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.Clinic)) <
                        ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.Hospital)));
            Assert.True(ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.Hospital)) <
                        ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.ProvincialHospital)));

            // Exact civic tier values
            Assert.Equal(8, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.PolicePost)));
            Assert.Equal(8, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.FireStationSmall)));
            Assert.Equal(12, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.Clinic)));
            Assert.Equal(24, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.PoliceStation)));
            Assert.Equal(24, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.FireStation)));
            Assert.Equal(48, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.Hospital)));
            Assert.Equal(60, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.ProvincialPolice)));
            Assert.Equal(56, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.ProvincialFireStation)));
            Assert.Equal(120, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.ProvincialHospital)));

            // Transit
            Assert.Equal(18, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.BusDepot)));
            Assert.Equal(24, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.RailStation)));
            Assert.Equal(16, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.MetroStation)));
            Assert.Equal(4, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.ParkingLot)));
            Assert.Equal(0, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.BusStop)));

            // Ports
            Assert.Equal(12, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.Marina)));
            Assert.Equal(20, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.FerryTerminal)));
            Assert.Equal(28, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.Harbor)));
            Assert.Equal(90, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.CargoPort)));

            // Farms
            Assert.Equal(8, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.RiceFarm)));
            Assert.Equal(8, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.VegetableFarm)));
            Assert.Equal(14, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.FarmWarehouse)));
            Assert.Equal(22, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.RiceMill)));

            // Utilities
            Assert.Equal(12, ServiceCatalog.Jobs(MakeFacts(CellType.PowerPlant, BuildingModel.DieselPlant)));
            Assert.Equal(8, ServiceCatalog.Jobs(MakeFacts(CellType.PowerPlant, BuildingModel.WindPlant)));
            Assert.Equal(28, ServiceCatalog.Jobs(MakeFacts(CellType.PowerPlant, BuildingModel.GasPlant)));
            Assert.Equal(45, ServiceCatalog.Jobs(MakeFacts(CellType.PowerPlant, BuildingModel.CoalPlant)));
            Assert.Equal(80, ServiceCatalog.Jobs(MakeFacts(CellType.PowerPlant, BuildingModel.FusionPlant)));
            Assert.Equal(8, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.WaterPump)));
            Assert.Equal(22, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.LargeWaterPump)));
            Assert.Equal(10, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.SewagePlant)));
            Assert.Equal(26, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.WastewaterWorks)));
            Assert.Equal(12, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.Landfill)));
            Assert.Equal(28, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.Incinerator)));
            Assert.Equal(32, ServiceCatalog.Jobs(MakeFacts(CellType.CivicService, BuildingModel.RecyclingCentre)));
        }

        [Fact]
        public void SchoolsHaveBalancedSeatsWingsAndUnchangedUpkeep()
        {
            Assert.Equal(120, BuildingCatalog.Get(BuildingModel.Preschool).Seats);
            Assert.Equal(360, BuildingCatalog.Get(BuildingModel.PrimarySchool).Seats);
            Assert.Equal(720, BuildingCatalog.Get(BuildingModel.HighSchool).Seats);
            Assert.Equal(1600, BuildingCatalog.Get(BuildingModel.University).Seats);

            Assert.Equal(4, BuildingCatalog.ServiceUpkeep(BuildingModel.Preschool));
            Assert.Equal(12, BuildingCatalog.ServiceUpkeep(BuildingModel.PrimarySchool));
            Assert.Equal(24, BuildingCatalog.ServiceUpkeep(BuildingModel.HighSchool));
            Assert.Equal(48, BuildingCatalog.ServiceUpkeep(BuildingModel.University));

            var preWing = BuildingRules.SchoolWing(BuildingModel.Preschool);
            var priWing = BuildingRules.SchoolWing(BuildingModel.PrimarySchool);
            var highWing = BuildingRules.SchoolWing(BuildingModel.HighSchool);
            var uniWing = BuildingRules.SchoolWing(BuildingModel.University);

            Assert.Equal(40, preWing.Seats);
            Assert.Equal(120, priWing.Seats);
            Assert.Equal(240, highWing.Seats);
            Assert.Equal(480, uniWing.Seats);

            Assert.Equal(1, preWing.Upkeep);
            Assert.Equal(4, priWing.Upkeep);
            Assert.Equal(8, highWing.Upkeep);
            Assert.Equal(16, uniWing.Upkeep);
        }

        [Fact]
        public void CapacityLookupsAllocateZeroBytes()
        {
            var res = MakeFacts(CellType.Residential, BuildingModel.VnTownhouseRow, 2);
            var com = MakeFacts(CellType.Commercial, BuildingModel.VnGradeATower, 3);
            var ind = MakeFacts(CellType.Industrial, BuildingModel.VnElectronicsPlant, 2);
            var svc = MakeFacts(CellType.CivicService, BuildingModel.ProvincialHospital, 1);

            // Warm up JIT
            int sum = BuildingCatalog.Residents(res) + ServiceCatalog.Jobs(com) +
                      ServiceCatalog.Jobs(ind) + ServiceCatalog.Jobs(svc);
            Assert.True(sum > 0);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                sum += BuildingCatalog.Residents(res);
                sum += ServiceCatalog.Jobs(com);
                sum += ServiceCatalog.Jobs(ind);
                sum += ServiceCatalog.Jobs(svc);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, allocated);
            Assert.True(sum > 0);
        }
    }
}
