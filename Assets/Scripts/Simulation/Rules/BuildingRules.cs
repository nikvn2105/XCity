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

        internal static bool IsFarm(BuildingModel model) => model is BuildingModel.RiceFarm or BuildingModel.VegetableFarm;

        internal static bool IsFarmFreightBuilding(BuildingModel model) =>
            model is BuildingModel.FarmWarehouse or BuildingModel.RiceMill;

        internal static bool IsSmallIndustrial(BuildingModel model) =>
            model is BuildingModel.Workshop or BuildingModel.Factory or BuildingModel.Warehouse;

        internal static bool IsVietnamIndustrial(BuildingModel model) =>
            model is BuildingModel.VnMechanicalPlant or BuildingModel.VnGarmentFactory or
                BuildingModel.VnLogisticsCenter or BuildingModel.VnFoodFactory or
                BuildingModel.VnElectronicsPlant or BuildingModel.VnIndustrialComplex;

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
            int cost = school.Tier switch
            {
                V2.EducationTierV2.Preschool => 160,
                V2.EducationTierV2.Primary => 320,
                V2.EducationTierV2.HighSchool => 550,
                _ => 1000
            };
            int seats = school.Tier == V2.EducationTierV2.University ? school.Seats * 3 / 10 :
                school.Seats / 3;
            return new SchoolWingSpec((int)school.Tier + 3, seats, cost * school.Rank);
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
            BuildingModel.DieselPlant => 50,
            BuildingModel.CoalPlant => 210,
            BuildingModel.FusionPlant => 650,
            BuildingModel.WindPlant => 120,
            _ => PowerPlantUpkeep
        };

        public static int PowerCapacity(BuildingModel model) => model switch
        {
            BuildingModel.GasPlant => GasPlantCapacity,
            BuildingModel.CoalPlant => 9000,
            BuildingModel.FusionPlant => 36000,
            BuildingModel.WindPlant => 3600,
            _ => PowerPlantCapacity
        };

        public const int UtilityCapacity = 480;

        public const int PowerPlantCapacity = 1800;

        public const int GasPlantCapacity = 7500;

        internal const int PowerPlantUpkeep = 90;

        internal const int GasPlantUpkeep = 300;

        internal const int ZoneConstructionDuration = 3;

        public const float MinConstructionDurationSeconds = 4.5f;
        public const float MaxConstructionDurationSeconds = 90.0f;

        /// <summary>
        /// Scales visual construction duration smoothly with building footprint and height so
        /// small homes finish briskly, mid-large buildings allow 1-2 delivery trucks to arrive,
        /// and mega complexes (industrial parks, ports, skyscrapers) span a longer two-wave build.
        /// </summary>
        public static float ConstructionDurationSeconds(float footprintWidth, float footprintDepth, float height, bool isCustomPolygon = false)
        {
            float area = Math.Max(1f, footprintWidth) * Math.Max(1f, footprintDepth);
            float span = (float)Math.Sqrt(area);
            if (isCustomPolygon)
            {
                float parkSeconds = 4.0f + span * 0.30f;
                return Math.Min(18.0f, Math.Max(4.0f, parkSeconds));
            }

            float h = Math.Max(1f, height);
            float areaTerm = Math.Max(0f, span - 6f) * 1.15f;
            float megaSpanBonus = Math.Max(0f, span - 22f) * 2.20f;
            float heightTerm = Math.Max(0f, h - 5f) * 0.90f;
            float duration = MinConstructionDurationSeconds + areaTerm + megaSpanBonus + heightTerm;
            return Math.Min(MaxConstructionDurationSeconds, Math.Max(MinConstructionDurationSeconds, duration));
        }

        public const float MaxConstructionDeliveryWaitSeconds = 22.0f;

        /// <summary>
        /// First-wave construction supply trucks dispatched when a building site opens.
        /// </summary>
        public static int ConstructionTruckCount(float footprintWidth, float footprintDepth, float height, bool isCustomPolygon = false)
        {
            float duration = ConstructionDurationSeconds(footprintWidth, footprintDepth, height, isCustomPolygon);
            if (duration >= 42.0f) return 3;
            if (duration >= 20.0f) return 2;
            return 1;
        }

        /// <summary>
        /// Second-wave construction supply trucks dispatched at 50% progress for mega complexes
        /// (large industrial complexes, ports, power plants, and skyscrapers).
        /// </summary>
        public static int ConstructionHalfwayTruckCount(float footprintWidth, float footprintDepth, float height, bool isCustomPolygon = false)
        {
            if (isCustomPolygon) return 0;
            float duration = ConstructionDurationSeconds(footprintWidth, footprintDepth, height, isCustomPolygon: false);
            if (duration >= 62.0f) return 3;
            if (duration >= 42.0f) return 2;
            return 0;
        }

        /// <summary>
        /// Only large buildings wait in a foundation/staging phase until the first dump truck or
        /// concrete mixer arrives at the site (with a safety fallback timeout).
        /// </summary>
        public static bool RequiresConstructionDeliveryToStart(float footprintWidth, float footprintDepth, float height, bool isCustomPolygon = false)
            => !isCustomPolygon && ConstructionTruckCount(footprintWidth, footprintDepth, height, isCustomPolygon) >= 2;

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
