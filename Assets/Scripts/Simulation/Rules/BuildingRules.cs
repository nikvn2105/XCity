using System;

namespace XCity
{
    internal readonly struct SchoolWingSpec
    {
        internal readonly int Length, Seats, Cost;
        internal int Upkeep => Seats / 30;

        internal SchoolWingSpec(int length, int seats, int cost)
        {
            Length = length;
            Seats = seats;
            Cost = cost;
        }
    }

    internal static class BuildingRules
    {
        internal static bool IsMarinePort(BuildingModel model) =>
            model is BuildingModel.CargoPort or BuildingModel.FerryTerminal or BuildingModel.Marina;

        internal static bool IsAirport(BuildingModel model) =>
            model == BuildingModel.RegionalAirport;

        internal static bool IsDeathcare(BuildingModel model) =>
            model is BuildingModel.Cemetery or BuildingModel.Crematorium;

        internal static bool IsUniqueLandmark(BuildingModel model) =>
            model is BuildingModel.ObservationTower or BuildingModel.CityMuseum or
                BuildingModel.GrandOperaHouse or BuildingModel.HeritageSquare;

        internal static bool IsEmergencyShelter(BuildingModel model) =>
            model == BuildingModel.EmergencyShelter;

        internal const int CemeteryBaseCapacity = 400;
        internal const int CemeteryExtensionCapacity = 100;
        internal const int CrematoriumDailyCapacity = 24;
        internal const int CrematoriumExtensionCapacity = 6;
        internal const int DeathcareUnlockPopulation = 1500;

        internal const int FarmFieldCost = 25;

        internal static bool NeedsRealTerrain(BuildingModel model) => model == BuildingModel.ForestryDepot;

        internal static bool IsFarm(BuildingModel model) => model is BuildingModel.RiceFarm or BuildingModel.VegetableFarm;

        internal static bool IsFarmFreightBuilding(BuildingModel model) =>
            model is BuildingModel.FarmWarehouse or BuildingModel.RiceMill;

        internal static bool IsSmallIndustrial(BuildingModel model) =>
            model is BuildingModel.Workshop or BuildingModel.Factory or BuildingModel.Warehouse;

        internal static bool IsVietnamIndustrial(BuildingModel model) =>
            model is BuildingModel.VnMechanicalPlant or BuildingModel.VnGarmentFactory or
                BuildingModel.VnLogisticsCenter or BuildingModel.VnFoodFactory or
                BuildingModel.VnElectronicsPlant or BuildingModel.VnIndustrialComplex;

        internal static bool IsMarket(BuildingModel model) =>
            model is BuildingModel.Market or BuildingModel.NightMarket or BuildingModel.VnWholesaleMarket;

        internal static bool IsVietnamCommercial(BuildingModel model) =>
            model is BuildingModel.VnWholesaleMarket or BuildingModel.VnSupermarket or
                BuildingModel.VnShophouseRow or BuildingModel.VnShoppingPlaza or
                BuildingModel.VnMegaMall or BuildingModel.VnGradeATower;

        internal static bool IsVietnamResidential(BuildingModel model) =>
            model is BuildingModel.VnRuralHome or BuildingModel.VnTownhouseRow or
                BuildingModel.VnMiniApartment or BuildingModel.VnSocialHousing or
                BuildingModel.VnVillaCompound or BuildingModel.VnMidriseCondo or
                BuildingModel.VnLuxuryCondo or BuildingModel.VnMegaUrban;

        internal static bool SupportsInPlaceUpgrades(BuildingModel model) =>
            model is BuildingModel.TubeHouse or BuildingModel.VnRuralHome or
                BuildingModel.VnTownhouseRow or BuildingModel.VnMiniApartment or
                BuildingModel.VnVillaCompound or BuildingModel.VnWholesaleMarket or
                BuildingModel.VnSupermarket or BuildingModel.VnShophouseRow;

        internal static SchoolWingSpec SchoolWing(BuildingModel model)
        {
            if (!V2.SchoolCatalog.TryGet(model, out var school)) return default;
            int cost = school.DesignTier switch
            {
                V2.EducationTierV2.Preschool => 160,
                V2.EducationTierV2.Primary => 320,
                V2.EducationTierV2.HighSchool => 550,
                _ => 1000
            };
            int seats = school.Tier == V2.EducationTierV2.University ? school.Seats * 3 / 10 :
                school.Seats / 3;
            return new SchoolWingSpec((int)school.DesignTier + 3, seats, cost * school.Rank);
        }

        public const float SmallRailStationPlatformLength = 130f;
        public const float LargeRailStationPlatformLength = 260f;

        internal static bool IsRailStation(BuildingModel model) =>
            model is BuildingModel.RailStation or BuildingModel.LargeRailStation;

        public static float RailPlatformLength(BuildingModel model) => model switch
        {
            BuildingModel.RailStation => SmallRailStationPlatformLength,
            BuildingModel.LargeRailStation => LargeRailStationPlatformLength,
            BuildingModel.CargoPort => LargeRailStationPlatformLength,
            _ => 0f
        };

        internal static bool IsTransitStop(BuildingModel model) =>
            model is BuildingModel.BusStop or BuildingModel.MetroStation or BuildingModel.RailStation or BuildingModel.LargeRailStation;

        internal static bool IsTransportLot(BuildingModel model) =>
            model is BuildingModel.BusDepot or BuildingModel.ParkingLot;

        internal static bool IsZoneBuildingType(CellType type) =>
            type is CellType.Residential or CellType.Commercial or CellType.Industrial;

        internal const int ZoneLotBonusPercent = 10;

        internal static int WithZoneLotBonus(int amount) => amount + amount * ZoneLotBonusPercent / 100;

        public const int ZoneCost = 50;

        internal static int PowerUpkeep(BuildingModel model) => model switch
        {
            BuildingModel.GasPlant => GasPlantUpkeep,
            BuildingModel.DieselPlant => 28,
            BuildingModel.CoalPlant => 125,
            BuildingModel.FusionPlant => 400,
            BuildingModel.WindPlant => 70,
            _ => PowerPlantUpkeep
        };

        public static int PowerCapacity(BuildingModel model) => model switch
        {
            BuildingModel.GasPlant => GasPlantCapacity,
            BuildingModel.CoalPlant => 12000,
            BuildingModel.FusionPlant => 36000,
            BuildingModel.WindPlant => 4800,
            _ => PowerPlantCapacity
        };

        public const int UtilityCapacity = 900;

        public const int PowerPlantCapacity = 3200;

        public const int GasPlantCapacity = 10000;

        internal const int PowerPlantUpkeep = 55;

        internal const int GasPlantUpkeep = 180;

        public const float MinConstructionDurationSeconds = 4.5f;
        public const float MaxConstructionDurationSeconds = 90f;
        public const float StarterMaxConstructionDurationSeconds = 10f;

        // Construction visuals scale with the footprint and height. Starter models use a shorter animation.
        public static float ConstructionDurationSeconds(float footprintWidth, float footprintDepth, float height,
            bool isCustomPolygon = false, BuildingModel model = BuildingModel.Default)
        {
            float area = Math.Max(1f, footprintWidth) * Math.Max(1f, footprintDepth);
            float span = (float)Math.Sqrt(area);
            float duration;
            if (isCustomPolygon)
            {
                duration = Math.Clamp(4f + span * .30f, 4f, 18f);
            }
            else
            {
                float areaTerm = Math.Max(0f, span - 6f) * 1.15f;
                float megaSpanBonus = Math.Max(0f, span - 22f) * 2.20f;
                float heightTerm = Math.Max(0f, height - 5f) * .90f;
                duration = Math.Min(MaxConstructionDurationSeconds,
                    MinConstructionDurationSeconds + areaTerm + megaSpanBonus + heightTerm);
            }

            // Milestones delay access to basic services while preserving their short construction animations.
            bool basicService = model is BuildingModel.Landfill or BuildingModel.Clinic or
                BuildingModel.PolicePost or BuildingModel.FireStationSmall ||
                V2.SchoolCatalog.TryGet(model, out var school) && school.Tier <= V2.EducationTierV2.Primary;
            if (model is BuildingModel.Default or BuildingModel.WastewaterWorks ||
                !basicService && BuildingCatalog.UnlockPopulation(model) != 0)
                return duration;

            const float starterScale = .18f;
            float starter = MinConstructionDurationSeconds +
                (duration - MinConstructionDurationSeconds) * starterScale;
            return Math.Clamp(starter, MinConstructionDurationSeconds, StarterMaxConstructionDurationSeconds);
        }

        internal static float ZoneLotHeightScale(CellType type, Density density, int size)
        {
            float perTile = type == CellType.Industrial ? .3f : density == Density.Low ? .45f : .8f;
            return 1f + perTile * (Math.Max(1, size) - 1);
        }

        internal static float ZoneLotHeight(CellType type, Density density) => type switch
        {
            CellType.Residential => 2.8f + (int)density * 1.4f,
            CellType.Commercial => 4.6f + (int)density * 1.2f,
            _ => 2.45f + (int)density * 0.55f
        };

    }
}
