namespace XCity
{
    internal enum StartingBudgetTier { Easy, Normal, Hard }

    internal static class CityBuildRules
    {
        internal const CityPolicy AllPolicies = CityPolicy.TaxIncentive | CityPolicy.Recycling;
        internal const int BusCatchment = 5;
        internal const int BusDepotCost = 1200;
        internal const int BusDepotRouteCapacity = 10;
        internal const int BusDepotUpkeep = 20;
        internal const int BusStopCost = 150;
        internal const int BusyRoadLoad = 70;
        internal const int CargoPortRate = 24, ContainerShipCapacity = 8, SuperContainerShipCapacity = 16;
        internal const int CommutersPerRoad = 10;
        internal const int DiamondCost = 8600;
        internal const int ElevatedUpkeep = 8;
        internal const int FarmFieldCost = BuildingRules.FarmFieldCost;
        internal const int FarmMarketDemand = 32;
        internal const int FarmStockCapacity = 192;
        internal const int FarmWarehouseCapacity = 96;
        internal const int FerryCapacity = 60, MaxFerryRoutes = 24;
        internal const int GridSize = MapGenerator.Size;
        internal const int JammedRoadLoad = 100;
        internal const int MaxCustomParkArea = 16;
        internal const int MaxFarmFields = 16;
        internal const int MaxSidewalkStroke = 64;
        internal const int MaxZoneBrushDepth = 4;
        internal const int MetersPerCell = 4;
        internal const int MetroCatchment = 8;
        internal const int MetroStationCost = 1200;
        internal const int MetroTunnelCostPerMeter = 10;
        internal const int OverpassLength = 10;
        internal const int ParkingLotCost = 400;
        internal const int ParkingLotUpkeep = 4;
        internal const int ParkingGarageCost = 2400;
        internal const int ParkingGarageUpkeep = 24;
        internal const int ParkingGarageCapacity = 60;
        internal const float ParkingGarageRadiusMeters = 90f;
        internal const int ParkingRadius = 6;
        internal const int PowerPlantCost = 1000;
        internal const int RailStationCost = 1600;
        internal const int LargeRailStationCost = 3800;
        internal const int RegionalAirportCost = 16000;
        internal const int RegionalAirportUpkeep = 120;
        internal const int RegionalAirportUnlockPopulation = 4000;
        internal const int RegionalAirportPassengerCapacity = 320;
        internal const int RegionalAirportCargoCapacity = 140;
        internal const int RailCostPerMeter = 14;
        internal const int RailYardCost = 850;
        internal const int RiceMillCapacity = 48;
        internal const int RiceMillRate = 24;
        internal const int RoadUpkeep = 2;
        internal const int SandboxMoney = 99_999_999;
        internal const int BankruptcyTicks = 120;
        internal const int StartingMoney = 80_000;
        internal const int TerraformCostPerLevel = 50;
        internal const int TrafficLightCost = 120;
        internal const int ZoneCost = BuildingRules.ZoneCost;

        internal const int GasPlantCost = 6000;

        internal const float PowerPlantHeight = 3.2f;

        internal static int StartingBudget(StartingBudgetTier tier) => tier switch
        {
            StartingBudgetTier.Easy => 120_000,
            StartingBudgetTier.Hard => 40_000,
            _ => StartingMoney
        };

        internal static BudgetService? ServiceOf(BuildingModel model) => GarbageCatalog.IsFacility(model)
            ? BudgetService.Garbage : ParkCatalog.IsPark(model) ? null : ServiceCatalog.Get(model).Coverage switch
        {
            ServiceCoverage.Education => BudgetService.Education,
            ServiceCoverage.Health => BudgetService.Health,
            ServiceCoverage.Police => BudgetService.Police,
            ServiceCoverage.Fire => BudgetService.Fire,
            _ => null
        };

        internal static BuildingModel ResidentialDensityModel(Density density) => density switch
        {
            Density.High => BuildingModel.Apartment,
            Density.Medium => BuildingModel.RowHouse,
            _ => BuildingModel.Villa
        };

        internal static bool IsZoneLotSize(CellType type, Density density, int size) => (type, density) switch
        {
            (CellType.Residential or CellType.Commercial, Density.Low) => size == 2,
            (CellType.Residential or CellType.Commercial, Density.Medium) => size is 2 or 3,
            (CellType.Industrial, Density.Low) => size is 2 or 3,
            (CellType.Residential or CellType.Commercial or CellType.Industrial, Density.Medium or Density.High) => size is 3 or 4,
            _ => false
        };
    }
}
