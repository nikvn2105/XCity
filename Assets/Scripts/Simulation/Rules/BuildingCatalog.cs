using System;
using System.Collections.Generic;
using XCity.V2;

namespace XCity
{
    internal static class BuildingCatalog
    {
        internal static readonly BuildingFootprint StarterSewageLot = new BuildingFootprint(4, 3);

        internal static bool IsStarterSewage(BuildingModel model, float width, float depth) =>
            model == BuildingModel.SewagePlant && width == StarterSewageLot.Width * V2.ZoneStripSystem.ZoneUnit &&
            depth == StarterSewageLot.Depth * V2.ZoneStripSystem.ZoneUnit;

        public static BuildingFootprint Footprint(BuildingModel model) => model switch
        {
            BuildingModel.BusDepot => new BuildingFootprint(14, 10),
            _ when SchoolCatalog.TryGet(model, out var school) =>
                new BuildingFootprint(school.Width / 4, school.Depth / 4),
            BuildingModel.ForestryDepot => new BuildingFootprint(3, 3),
            BuildingModel.LargePark => new BuildingFootprint(6, 6),
            BuildingModel.BotanicalGarden => new BuildingFootprint(9, 7),
            BuildingModel.CityTheatre => new BuildingFootprint(8, 6),
            BuildingModel.HistoryMuseum => new BuildingFootprint(7, 6),
            BuildingModel.FestivalStage => new BuildingFootprint(6, 4),
            BuildingModel.FarmWarehouse or BuildingModel.RiceMill or
                BuildingModel.PoliceStation or BuildingModel.Hospital or BuildingModel.FireStation => new BuildingFootprint(2, 2),
            BuildingModel.ProvincialPolice or
                BuildingModel.ProvincialHospital or BuildingModel.ProvincialFireStation => new BuildingFootprint(3, 2),
            BuildingModel.DieselPlant => new BuildingFootprint(6, 4),
            BuildingModel.WindPlant => new BuildingFootprint(4, 4),
            BuildingModel.GasPlant => new BuildingFootprint(12, 8),
            BuildingModel.CoalPlant => new BuildingFootprint(16, 12),
            BuildingModel.FusionPlant => new BuildingFootprint(20, 16),
            BuildingModel.WaterPump => new BuildingFootprint(4, 3),
            BuildingModel.LargeWaterPump => new BuildingFootprint(8, 6),
            BuildingModel.SewagePlant => new BuildingFootprint(6, 4),
            BuildingModel.WastewaterWorks => new BuildingFootprint(12, 9),
            BuildingModel.Landfill => new BuildingFootprint(12, 9),
            BuildingModel.Incinerator => new BuildingFootprint(10, 8),
            BuildingModel.RecyclingCentre => new BuildingFootprint(9, 7),
            BuildingModel.CargoPort => new BuildingFootprint(32, 16),
            BuildingModel.FerryTerminal => new BuildingFootprint(16, 10),
            BuildingModel.Marina => new BuildingFootprint(16, 12),
            BuildingModel.ParkingLot => new BuildingFootprint(6, 6),
            BuildingModel.ParkingGarage => new BuildingFootprint(8, 5),
            BuildingModel.Cemetery => new BuildingFootprint(12, 9),
            BuildingModel.Crematorium => new BuildingFootprint(8, 6),
            BuildingModel.LargeRailStation => new BuildingFootprint(10, 5),
            BuildingModel.RegionalAirport => new BuildingFootprint(36, 18),
            BuildingModel.ObservationTower => new BuildingFootprint(10, 10),
            BuildingModel.CityMuseum => new BuildingFootprint(12, 9),
            BuildingModel.GrandOperaHouse => new BuildingFootprint(14, 10),
            BuildingModel.HeritageSquare => new BuildingFootprint(12, 12),
            BuildingModel.EmergencyShelter => new BuildingFootprint(6, 5),
            BuildingModel.VnMechanicalPlant or BuildingModel.VnGarmentFactory => new BuildingFootprint(16, 12),
            BuildingModel.VnLogisticsCenter or BuildingModel.VnFoodFactory => new BuildingFootprint(24, 16),
            BuildingModel.VnElectronicsPlant => new BuildingFootprint(32, 20),
            BuildingModel.VnIndustrialComplex => new BuildingFootprint(40, 25),
            BuildingModel.Market => new BuildingFootprint(6, 8),
            BuildingModel.NightMarket => new BuildingFootprint(6, 10),
            BuildingModel.VnWholesaleMarket => new BuildingFootprint(12, 9),
            BuildingModel.VnSupermarket => new BuildingFootprint(12, 8),
            BuildingModel.VnShophouseRow => new BuildingFootprint(16, 8),
            BuildingModel.VnShoppingPlaza => new BuildingFootprint(24, 16),
            BuildingModel.VnMegaMall => new BuildingFootprint(32, 20),
            BuildingModel.VnGradeATower => new BuildingFootprint(20, 16),
            BuildingModel.VnRuralHome => new BuildingFootprint(6, 5),
            BuildingModel.VnTownhouseRow => new BuildingFootprint(8, 5),
            BuildingModel.VnMiniApartment => new BuildingFootprint(6, 6),
            BuildingModel.VnSocialHousing or BuildingModel.VnMidriseCondo => new BuildingFootprint(16, 12),
            BuildingModel.VnVillaCompound => new BuildingFootprint(12, 9),
            BuildingModel.VnLuxuryCondo => new BuildingFootprint(24, 16),
            BuildingModel.VnMegaUrban => new BuildingFootprint(40, 30),
            _ => new BuildingFootprint(1, 1)
        };

        // Physical envelope of the native metre-scale mesh, including permanent stacks and the turbine rotor.
        internal static float MetricUtilityHeight(BuildingModel model) => model switch
        {
            BuildingModel.DieselPlant => 10.5f,
            BuildingModel.WindPlant => 64f,
            BuildingModel.GasPlant => 27f,
            BuildingModel.CoalPlant => 48f,
            BuildingModel.FusionPlant => 33f,
            BuildingModel.WaterPump => 5.6f,
            BuildingModel.LargeWaterPump => 8.5f,
            BuildingModel.SewagePlant => 5f,
            BuildingModel.WastewaterWorks => 11f,
            BuildingModel.Landfill => 8f,
            BuildingModel.Incinerator => 32f,
            BuildingModel.RecyclingCentre => 10.5f,
            _ => 0f
        };

        internal static int UtilityPipeCount(BuildingModel model) => model == BuildingModel.LargeWaterPump ? 4 :
            HasShoreUtilityPipes(model) ? 2 : 0;

        internal static float UtilityPipeOffset(BuildingModel model, int index) => model switch
        {
            BuildingModel.WaterPump => (index - .5f) * 2.8f,
            BuildingModel.LargeWaterPump => (index - 1.5f) * 2.3f - 5f,
            BuildingModel.SewagePlant => -1.1f + index * 3.1f,
            BuildingModel.WastewaterWorks => 8.3f + index * 5.3f,
            _ => 0f
        };

        internal const float UtilityPipeReach = 5f;

        internal static bool HasShoreUtilityPipes(BuildingModel model) =>
            model is BuildingModel.WaterPump or BuildingModel.LargeWaterPump or
                BuildingModel.SewagePlant or BuildingModel.WastewaterWorks;

        // Homes and shops only: industry lowers land value itself, so gating it would block every factory row.
        public static Density DensityOf(BuildingModel model) => model switch
        {
            BuildingModel.VnWholesaleMarket or BuildingModel.VnShophouseRow => Density.Low,
            BuildingModel.RowHouse or BuildingModel.HighStreet or BuildingModel.VnSupermarket or
                BuildingModel.VnShoppingPlaza or
                BuildingModel.VnTownhouseRow or BuildingModel.VnMiniApartment or
                BuildingModel.VnVillaCompound => Density.Medium,
            BuildingModel.Apartment or BuildingModel.Office or BuildingModel.OfficeTower or
                BuildingModel.ShoppingMall or BuildingModel.VnMegaMall or BuildingModel.VnGradeATower or BuildingModel.VnSocialHousing or
                BuildingModel.VnMidriseCondo or BuildingModel.VnLuxuryCondo or
                BuildingModel.VnMegaUrban => Density.High,
            _ => Density.Low
        };

        public static int MinLandValue(Density density) => density switch
        {
            Density.High => 60,
            Density.Medium => 30,
            _ => 0
        };

        public static (CellType Type, string Name, int Cost, float Height, int Seats) Get(BuildingModel model) =>
            model switch
            {
                BuildingModel.RowHouse => (CellType.Residential, "Nhà phố", 50, 2.7f, 0),
                BuildingModel.TubeHouse => (CellType.Residential, UiText.TubeHouse, 25, 9.6f, 0),
                BuildingModel.Villa => (CellType.Residential, "Biệt thự", 100, 2.5f, 0),
                BuildingModel.Apartment => (CellType.Residential, "Chung cư", 130, 4.6f, 0),
                BuildingModel.VnRuralHome => (CellType.Residential, UiText.VnRuralHome, 120, 6.2f, 0),
                BuildingModel.VnTownhouseRow => (CellType.Residential, UiText.VnTownhouseRow, 420, 14.4f, 0),
                BuildingModel.VnMiniApartment => (CellType.Residential, UiText.VnMiniApartment, 680, 19.2f, 0),
                BuildingModel.VnSocialHousing => (CellType.Residential, UiText.VnSocialHousing, 2200, 26.5f, 0),
                BuildingModel.VnVillaCompound => (CellType.Residential, UiText.VnVillaCompound, 2800, 11.2f, 0),
                BuildingModel.VnMidriseCondo => (CellType.Residential, UiText.VnMidriseCondo, 4600, 52.0f, 0),
                BuildingModel.VnLuxuryCondo => (CellType.Residential, UiText.VnLuxuryCondo, 8800, 82.0f, 0),
                BuildingModel.VnMegaUrban => (CellType.Residential, UiText.VnMegaUrban, 18500, 108.0f, 0),
                _ when SchoolCatalog.TryGet(model, out var school) =>
                    (CellType.School, UiText.SchoolName(model), school.Cost, school.Height, school.Seats),
                BuildingModel.Workshop => (CellType.Industrial, "Xưởng sản xuất", 60, 2.4f, 0),
                BuildingModel.Warehouse => (CellType.Industrial, "Kho vận", 100, 2.8f, 0),
                BuildingModel.Factory => (CellType.Industrial, "Nhà máy", 160, 3.8f, 0),
                BuildingModel.VnMechanicalPlant => (CellType.Industrial, UiText.VnMechanicalPlant, 3200, 10.5f, 0),
                BuildingModel.VnGarmentFactory => (CellType.Industrial, UiText.VnGarmentFactory, 3000, 9.8f, 0),
                BuildingModel.VnLogisticsCenter => (CellType.Industrial, UiText.VnLogisticsCenter, 5400, 11.5f, 0),
                BuildingModel.VnFoodFactory => (CellType.Industrial, UiText.VnFoodFactory, 5800, 12.0f, 0),
                BuildingModel.VnElectronicsPlant => (CellType.Industrial, UiText.VnElectronicsPlant, 9500, 14.5f, 0),
                BuildingModel.VnIndustrialComplex => (CellType.Industrial, UiText.VnIndustrialComplex, 14500, 16.0f, 0),
                BuildingModel.Office => (CellType.Commercial, "Văn phòng", 90, 4.2f, 0),
                BuildingModel.OfficeTower => (CellType.Commercial, "Tháp văn phòng", 200, 7.2f, 0),
                BuildingModel.Market => (CellType.Commercial, UiText.Market, 60, 2.3f, 0),
                BuildingModel.NightMarket => (CellType.Commercial, UiText.NightMarket, 60, 2.3f, 0),
                BuildingModel.ShoppingMall => (CellType.Commercial, "Trung tâm thương mại", 240, 4.5f, 0),
                BuildingModel.HighStreet => (CellType.Commercial, "Phố cửa hàng", 95, 3.2f, 0),
                BuildingModel.VnWholesaleMarket => (CellType.Commercial, UiText.VnWholesaleMarket, 2400, 11.5f, 0),
                BuildingModel.VnSupermarket => (CellType.Commercial, UiText.VnSupermarket, 2800, 12.0f, 0),
                BuildingModel.VnShophouseRow => (CellType.Commercial, UiText.VnShophouseRow, 4200, 18.5f, 0),
                BuildingModel.VnShoppingPlaza => (CellType.Commercial, UiText.VnShoppingPlaza, 8500, 24.0f, 0),
                BuildingModel.VnMegaMall => (CellType.Commercial, UiText.VnMegaMall, 12500, 19.5f, 0),
                BuildingModel.VnGradeATower => (CellType.Commercial, UiText.VnGradeATower, 16000, 68.0f, 0),
                BuildingModel.PoliceStation => (CellType.CivicService, UiText.DistrictPoliceStation, 900, 3.6f, 0),
                BuildingModel.Hospital => (CellType.CivicService, UiText.DistrictHospital, 1800, 5.0f, 0),
                BuildingModel.FireStation => (CellType.CivicService, UiText.DistrictFireStation, 1150, 3.4f, 0),
                BuildingModel.ProvincialPolice => (CellType.CivicService, UiText.ProvincialPolice, 3150, 5.8f, 0),
                BuildingModel.ProvincialHospital => (CellType.CivicService, UiText.ProvincialHospital, 6300, 7.0f, 0),
                BuildingModel.ProvincialFireStation => (CellType.CivicService, UiText.ProvincialFireStation, 4025, 5.3f, 0),
                BuildingModel.Harbor => (CellType.CivicService, "Cảng tàu thuyền", 1450, 2.4f, 0),
                BuildingModel.CargoPort => (CellType.CivicService, UiText.CargoPort, 4600, 12.0f, 0),
                BuildingModel.FerryTerminal => (CellType.CivicService, UiText.FerryTerminal, 1650, 7.5f, 0),
                BuildingModel.Marina => (CellType.CivicService, UiText.Marina, 950, 6.8f, 0),
                BuildingModel.WaterPump => (CellType.CivicService, UiText.SmallWaterPump, 900, 2.6f, 0),
                BuildingModel.SewagePlant => (CellType.CivicService, "Xử lý nước thải", 1000, 2.2f, 0),
                BuildingModel.LargeWaterPump => (CellType.CivicService, UiText.LargeWaterPump, 4000, 3.5f, 0),
                BuildingModel.WastewaterWorks => (CellType.CivicService, UiText.WastewaterWorks, 2400, 3.2f, 0),
                BuildingModel.PolicePost => (CellType.CivicService, UiText.NeighborhoodPolicePost, 400, 2.6f, 0),
                BuildingModel.Clinic => (CellType.CivicService, UiText.NeighborhoodClinic, 700, 2.8f, 0),
                BuildingModel.FireStationSmall => (CellType.CivicService, UiText.NeighborhoodFireStation, 500, 2.8f, 0),
                _ when ParkCatalog.IsPark(model) => ParkCatalog.Building(model),
                _ when GarbageCatalog.IsFacility(model) => GarbageCatalog.Building(model),
                BuildingModel.GasPlant => (CellType.PowerPlant, "Nhà máy điện khí", CityBuildRules.GasPlantCost,
                    CityBuildRules.PowerPlantHeight, 0),
                BuildingModel.BusDepot => (CellType.CivicService, UiText.BusDepot, CityBuildRules.BusDepotCost, 8.5f, 0),
                BuildingModel.ParkingLot => (CellType.CivicService, UiText.ParkingLot, CityBuildRules.ParkingLotCost, 1.8f, 0),
                BuildingModel.ParkingGarage => (CellType.CivicService, UiText.ParkingGarage, CityBuildRules.ParkingGarageCost, 17f, 0),
                BuildingModel.Cemetery => (CellType.CivicService, UiText.Cemetery, 2200, 6.5f, 0),
                BuildingModel.Crematorium => (CellType.CivicService, UiText.Crematorium, 4800, 12.0f, 0),
                BuildingModel.BusStop => (CellType.CivicService, UiText.BusStop, CityBuildRules.BusStopCost, 0.8f, 0),
                BuildingModel.MetroStation => (CellType.CivicService, UiText.MetroStation, CityBuildRules.MetroStationCost, 1.25f, 0),
                BuildingModel.RiceFarm => (CellType.CivicService, UiText.RiceFarm, 450, 1.65f, 0),
                BuildingModel.VegetableFarm => (CellType.CivicService, UiText.VegetableFarm, 450, 1.65f, 0),
                BuildingModel.FarmWarehouse => (CellType.CivicService, UiText.FarmWarehouse, 900, 2.8f, 0),
                BuildingModel.ForestryDepot => (CellType.CivicService, UiText.ForestryDepot, 850, 2.8f, 0),
                BuildingModel.RiceMill => (CellType.CivicService, UiText.RiceMill, 1200, 3.2f, 0),
                BuildingModel.RailStation => (CellType.CivicService, UiText.RailStation, CityBuildRules.RailStationCost, 1.55f, 0),
                BuildingModel.LargeRailStation => (CellType.CivicService, UiText.LargeRailStation, CityBuildRules.LargeRailStationCost, 4.2f, 0),
                BuildingModel.RegionalAirport => (CellType.CivicService, UiText.RegionalAirport, CityBuildRules.RegionalAirportCost, 18.0f, 0),
                BuildingModel.WindPlant => (CellType.PowerPlant, UiText.WindPlant, 4500, CityBuildRules.PowerPlantHeight, 0),
                BuildingModel.DieselPlant => (CellType.PowerPlant, UiText.DieselPlant, 700, CityBuildRules.PowerPlantHeight, 0),
                BuildingModel.CoalPlant => (CellType.PowerPlant, UiText.CoalPlant, 6000, CityBuildRules.PowerPlantHeight, 0),
                BuildingModel.FusionPlant => (CellType.PowerPlant, UiText.FusionPlant, 20000, CityBuildRules.PowerPlantHeight, 0),
                BuildingModel.ObservationTower => (CellType.CivicService, UiText.ObservationTower, 65000, 128.0f, 0),
                BuildingModel.CityMuseum => (CellType.CivicService, UiText.CityMuseum, 22000, 18.5f, 0),
                BuildingModel.GrandOperaHouse => (CellType.CivicService, UiText.GrandOperaHouse, 38000, 24.0f, 0),
                BuildingModel.HeritageSquare => (CellType.CivicService, UiText.HeritageSquare, 12000, 16.0f, 0),
                BuildingModel.EmergencyShelter => (CellType.CivicService, UiText.EmergencyShelter, 1800, 6.2f, 0),
                _ => default
            };

        // Waterfront buildings share the shoreline placement rule.
        public static bool NeedsShore(BuildingModel model) =>
            model is BuildingModel.Harbor or BuildingModel.WaterPump or BuildingModel.SewagePlant or BuildingModel.FestivalStage;

        public static bool IsPublicService(CellType type) => type == CellType.School || type == CellType.CivicService;

        public static int AirportPassengerCapacity(BuildingModel model) =>
            model == BuildingModel.RegionalAirport ? CityBuildRules.RegionalAirportPassengerCapacity : 0;

        public static int AirportCargoCapacity(BuildingModel model) =>
            model == BuildingModel.RegionalAirport ? CityBuildRules.RegionalAirportCargoCapacity : 0;

        internal static int EducationTierOf(BuildingModel model) =>
            SchoolCatalog.TryGet(model, out var school) ? (int)school.Tier : -1;

        public static int ServiceUpkeep(BuildingModel model) => model switch
        {
            _ when SchoolCatalog.TryGet(model, out var school) => school.Upkeep,
            BuildingModel.RiceFarm or BuildingModel.VegetableFarm => 6,
            BuildingModel.FarmWarehouse => 12,
            BuildingModel.RiceMill => 18,
            BuildingModel.ForestryDepot => 8,
            BuildingModel.BusDepot => CityBuildRules.BusDepotUpkeep,
            BuildingModel.ParkingLot => CityBuildRules.ParkingLotUpkeep,
            BuildingModel.ParkingGarage => CityBuildRules.ParkingGarageUpkeep,
            BuildingModel.Cemetery => 32,
            BuildingModel.Crematorium => 68,
            BuildingModel.PoliceStation => 58,
            BuildingModel.Hospital => 110,
            BuildingModel.FireStation => 75,
            BuildingModel.ProvincialPolice => 130,
            BuildingModel.ProvincialHospital => 250,
            BuildingModel.ProvincialFireStation => 170,
            BuildingModel.Harbor => 22,
            BuildingModel.CargoPort => 48,
            BuildingModel.LargeRailStation => 42,
            BuildingModel.RegionalAirport => CityBuildRules.RegionalAirportUpkeep,
            BuildingModel.ObservationTower => 180,
            BuildingModel.CityMuseum => 80,
            BuildingModel.GrandOperaHouse => 125,
            BuildingModel.HeritageSquare => 45,
            BuildingModel.EmergencyShelter => 55,
            BuildingModel.FerryTerminal => 12,
            BuildingModel.Marina => 6,
            BuildingModel.WaterPump => 12,
            BuildingModel.SewagePlant => 15,
            BuildingModel.LargeWaterPump => 45,
            BuildingModel.WastewaterWorks => 40,
            BuildingModel.PolicePost => 10,
            BuildingModel.Clinic => 18,
            BuildingModel.FireStationSmall => 12,
            _ when ParkCatalog.IsPark(model) => ParkCatalog.Get(model).Upkeep,
            _ when GarbageCatalog.IsFacility(model) => GarbageCatalog.Get(model).Upkeep,
            _ => Get(model).Seats / 30
        };

        public static int UnlockPopulation(BuildingModel model) => model switch
        {
            _ when SchoolCatalog.TryGet(model, out var school) => school.UnlockPopulation,
            BuildingModel.Clinic => 200,
            BuildingModel.PolicePost or BuildingModel.FireStationSmall => 500,
            BuildingModel.Apartment or BuildingModel.Office or BuildingModel.Factory or
                BuildingModel.VnSocialHousing or BuildingModel.VnVillaCompound => 500,
            BuildingModel.VnMidriseCondo or BuildingModel.Cemetery => 1500,
            BuildingModel.Crematorium or BuildingModel.RegionalAirport => CityBuildRules.RegionalAirportUnlockPopulation,
            BuildingModel.PoliceStation or BuildingModel.Hospital or BuildingModel.FireStation or BuildingModel.GasPlant or
                BuildingModel.Harbor or BuildingModel.CargoPort or BuildingModel.LargeRailStation or BuildingModel.CoalPlant or BuildingModel.LargeWaterPump => 2000,
            BuildingModel.VnLogisticsCenter or BuildingModel.VnFoodFactory => 500,
            BuildingModel.VnElectronicsPlant => 2000,
            BuildingModel.VnIndustrialComplex => 4000,
            BuildingModel.ParkingGarage => 1000,
            BuildingModel.VnShophouseRow => 500,
            BuildingModel.VnShoppingPlaza => 2000,
            BuildingModel.VnMegaMall => 3500,
            BuildingModel.VnGradeATower => 5000,
            BuildingModel.WindPlant or BuildingModel.NightMarket => 3000,
            BuildingModel.VnLuxuryCondo => 3500,
            BuildingModel.OfficeTower or BuildingModel.ShoppingMall => 5000,
            BuildingModel.VnMegaUrban => 6000,
            BuildingModel.ProvincialPolice or BuildingModel.ProvincialHospital or BuildingModel.ProvincialFireStation => 8000,
            BuildingModel.FusionPlant => 12000,
            BuildingModel.HeritageSquare => 1500,
            BuildingModel.EmergencyShelter => 500,
            BuildingModel.CityMuseum => 4000,
            BuildingModel.GrandOperaHouse => 8000,
            BuildingModel.ObservationTower => 15000,
            _ when ParkCatalog.IsPark(model) => ParkCatalog.Get(model).UnlockPopulation,
            _ when GarbageCatalog.IsFacility(model) => GarbageCatalog.Get(model).Unlock,
            _ => 0
        };

        // Realistic upgrade curve: L1 = 100%, L2 = 135%, L3 = 175% (rounded integer math, 0-alloc).
        internal static int LevelScale(int baseVal, int level) => level switch
        {
            <= 0 => 0,
            1 => baseVal,
            2 => (baseVal * 135 + 50) / 100,
            _ => (baseVal * 175 + 50) / 100
        };

        internal static int Residents(BuildingFacts cell)
        {
            if (cell.Level <= 0) return 0;
            int baseResidents = cell.Model switch
            {
                BuildingModel.TubeHouse => 5,
                BuildingModel.VnRuralHome => 6,
                BuildingModel.Villa => 6,
                BuildingModel.RowHouse => 10,
                BuildingModel.Apartment => 24,
                BuildingModel.VnVillaCompound => 28,
                BuildingModel.VnTownhouseRow => 56,
                BuildingModel.VnMiniApartment => 64,
                BuildingModel.VnSocialHousing => 180,
                BuildingModel.VnMidriseCondo => 320,
                BuildingModel.VnLuxuryCondo => 560,
                BuildingModel.VnMegaUrban => 1200,
                BuildingModel.Default when cell.PlannedZoneDensity == (byte)Density.Medium + 1 => 24,
                BuildingModel.Default when cell.PlannedZoneDensity == (byte)Density.High + 1 => 64,
                _ => HousingRules.ResidentsPerLevel
            };
            int residents = LevelScale(baseResidents, cell.Level);
            return cell.IsZoneLot ? BuildingRules.WithZoneLotBonus(residents * cell.LotWidth * cell.LotDepth) : residents;
        }
        internal readonly struct LandmarkSpec
        {
            public readonly int Attractiveness;
            public readonly float LandValueRadius;
            public readonly float LandValueBoost;
            public readonly int TicketValue;
            public readonly bool IsUnique;

            public LandmarkSpec(int attractiveness, float landValueRadius, float landValueBoost, int ticketValue, bool isUnique)
            {
                Attractiveness = attractiveness;
                LandValueRadius = landValueRadius;
                LandValueBoost = landValueBoost;
                TicketValue = ticketValue;
                IsUnique = isUnique;
            }
        }

        public static bool IsUnique(BuildingModel model) => BuildingRules.IsUniqueLandmark(model);

        internal static LandmarkSpec Landmark(BuildingModel model) => model switch
        {
            BuildingModel.HeritageSquare => new LandmarkSpec(24, 160f, 22f, 2, true),
            BuildingModel.CityMuseum => new LandmarkSpec(34, 190f, 26f, 3, true),
            BuildingModel.GrandOperaHouse => new LandmarkSpec(46, 220f, 30f, 4, true),
            BuildingModel.ObservationTower => new LandmarkSpec(64, 260f, 34f, 5, true),
            BuildingModel.ClockTower => new LandmarkSpec(8, 72f, 8f, 1, false),
            BuildingModel.HistoryMuseum => new LandmarkSpec(10, 80f, 10f, 1, false),
            BuildingModel.CityTheatre => new LandmarkSpec(12, 88f, 12f, 2, false),
            _ => default
        };

        public static int TouristAttractiveness(BuildingModel model) => model switch
        {
            BuildingModel.HeritageSquare => 24,
            BuildingModel.CityMuseum => 34,
            BuildingModel.GrandOperaHouse => 46,
            BuildingModel.ObservationTower => 64,
            BuildingModel.ClockTower => 8,
            BuildingModel.HistoryMuseum => 10,
            BuildingModel.CityTheatre => 12,
            BuildingModel.BotanicalGarden => 6,
            BuildingModel.LargePark => 5,
            BuildingModel.Plaza => 3,
            BuildingModel.SmallPark => 2,
            BuildingModel.NightMarket => 4,
            BuildingModel.Marina => 4,
            _ => 0
        };
    }
}
