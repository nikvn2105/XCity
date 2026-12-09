using System;
using System.Collections.Generic;
using XCity.V2;

namespace XCity
{
    internal static class ServiceCatalog
    {
        internal const float HelipadDeckHeight = 0.17f;

        internal static int CivicTier(BuildingModel model) => model switch
        {
            BuildingModel.PolicePost or BuildingModel.Clinic or BuildingModel.FireStationSmall => 1,
            BuildingModel.PoliceStation or BuildingModel.Hospital or BuildingModel.FireStation => 2,
            BuildingModel.ProvincialPolice or BuildingModel.ProvincialHospital or BuildingModel.ProvincialFireStation => 3,
            _ => 0
        };

        internal static bool HasHelipad(BuildingModel model) => CivicTier(model) >= 2;

        public static (ServiceCoverage Coverage, int Radius) Get(BuildingModel model) => model switch
        {
            _ when SchoolCatalog.TryGet(model, out var school) =>
                (ServiceCoverage.Education, (int)MathF.Round(school.BaseRadiusUnits * school.RadiusScale)),
            BuildingModel.HistoryMuseum => (ServiceCoverage.Education, 8),
            BuildingModel.CityMuseum => (ServiceCoverage.Education, 18),
            BuildingModel.PoliceStation => (ServiceCoverage.Police, 14),
            BuildingModel.Hospital => (ServiceCoverage.Health, 18),
            BuildingModel.FireStation => (ServiceCoverage.Fire, 14),
            // Small starter versions: open from the start, cheaper, with a shorter reach.
            BuildingModel.PolicePost => (ServiceCoverage.Police, 8),
            BuildingModel.Clinic => (ServiceCoverage.Health, 10),
            BuildingModel.FireStationSmall => (ServiceCoverage.Fire, 8),
            BuildingModel.ProvincialPolice => (ServiceCoverage.Police, 24),
            BuildingModel.ProvincialHospital => (ServiceCoverage.Health, 28),
            BuildingModel.ProvincialFireStation => (ServiceCoverage.Fire, 24),
            BuildingModel.Cemetery => (ServiceCoverage.Deathcare, 20),
            BuildingModel.Crematorium => (ServiceCoverage.Deathcare, 24),
            _ => (ServiceCoverage.None, 0)
        };


        internal static int Jobs(BuildingFacts cell)
        {
            if (cell.Level <= 0 || cell.IsBuildingPart) return 0;
            if (cell.Model == BuildingModel.Default && cell.Type == CellType.Commercial)
            {
                int area = Math.Max(Math.Max(1, cell.LotWidth * cell.LotDepth), cell.CommercialAreaCells);
                int perCell = 8 + 4 * (int)cell.ZoneDensity;
                int jobs = area > 1 ? BuildingRules.WithZoneLotBonus(perCell * area) : perCell;
                return BuildingCatalog.LevelScale(jobs, cell.Level);
            }
            if (cell.WorkshopAreaCells > 0)
            {
                // Staffing scales with floor area within the 8–16 m frontage range.
                int area = Math.Clamp(cell.WorkshopAreaCells - 4, 0, 12);
                return cell.Level switch
                {
                    1 => 8 + area / 2,
                    2 => 16 + area * 10 / 12,
                    _ => 28 + area
                };
            }
            int baseJobs = cell.Model switch
            {
                // Standard Commercial (Level-1 base)
                BuildingModel.Market or BuildingModel.NightMarket => 8,
                BuildingModel.HighStreet => 12,
                BuildingModel.Office => 18,
                BuildingModel.ShoppingMall => 36,
                BuildingModel.OfficeTower => 48,
                // Vietnam Commercial (Level-1 base)
                BuildingModel.VnWholesaleMarket => 85,
                BuildingModel.VnSupermarket => 75,
                BuildingModel.VnShophouseRow => 96,
                BuildingModel.VnShoppingPlaza => 220,
                BuildingModel.VnMegaMall => 360,
                BuildingModel.VnGradeATower => 480,
                // Standard Industrial (Level-1 base)
                BuildingModel.Workshop => 10,
                BuildingModel.Warehouse => 12,
                BuildingModel.Factory => 24,
                // Vietnam Industrial (Level-1 base)
                BuildingModel.VnMechanicalPlant => 90,
                BuildingModel.VnGarmentFactory => 140,
                BuildingModel.VnLogisticsCenter => 110,
                BuildingModel.VnFoodFactory => 150,
                BuildingModel.VnElectronicsPlant => 320,
                BuildingModel.VnIndustrialComplex => 520,
                // Mixed-use Residential Podium Jobs
                BuildingModel.VnMidriseCondo => 16,
                BuildingModel.VnLuxuryCondo => 32,
                BuildingModel.VnMegaUrban => 80,
                _ when BuildingRules.IsVietnamResidential(cell.Model) => 0,
                _ when SchoolCatalog.TryGet(cell.Model, out var school) => school.Jobs,
                // Civic Tier 1
                BuildingModel.PolicePost => 8,
                BuildingModel.FireStationSmall => 8,
                BuildingModel.Clinic => 12,
                // Civic Tier 2
                BuildingModel.PoliceStation => 24,
                BuildingModel.FireStation => 24,
                BuildingModel.Hospital => 48,
                // Civic Tier 3
                BuildingModel.ProvincialPolice => 60,
                BuildingModel.ProvincialFireStation => 56,
                BuildingModel.EmergencyShelter => 14,
                BuildingModel.ProvincialHospital => 120,
                // Deathcare
                BuildingModel.Cemetery => 12,
                BuildingModel.Crematorium => 18,
                // Transit
                BuildingModel.BusDepot => 18,
                BuildingModel.RailStation => 24,
                BuildingModel.LargeRailStation => 48,
                BuildingModel.MetroStation => 16,
                BuildingModel.ParkingLot => 4,
                BuildingModel.ParkingGarage => 8,
                BuildingModel.BusStop => 0,
                // Ports
                BuildingModel.Marina => 12,
                BuildingModel.FerryTerminal => 20,
                BuildingModel.Harbor => 28,
                BuildingModel.CargoPort => 90,
                BuildingModel.RegionalAirport => 140,
                // Farms
                BuildingModel.RiceFarm or BuildingModel.VegetableFarm => 8,
                BuildingModel.FarmWarehouse => 14,
                BuildingModel.RiceMill => 22,
                // Utilities (Power, Water, Sewage, Waste)
                BuildingModel.DieselPlant => 12,
                BuildingModel.WindPlant => 8,
                BuildingModel.GasPlant => 28,
                BuildingModel.CoalPlant => 45,
                BuildingModel.FusionPlant => 80,
                BuildingModel.WaterPump => 8,
                BuildingModel.LargeWaterPump => 22,
                BuildingModel.SewagePlant => 10,
                BuildingModel.WastewaterWorks => 26,
                BuildingModel.Landfill => 12,
                BuildingModel.Incinerator => 28,
                BuildingModel.RecyclingCentre => 32,
                // Unique Landmarks
                BuildingModel.HeritageSquare => 18,
                BuildingModel.CityMuseum => 36,
                BuildingModel.GrandOperaHouse => 52,
                BuildingModel.ObservationTower => 68,
                // Parks
                _ when ParkCatalog.IsPark(cell.Model) => 0,
                _ => cell.Type switch
                {
                    CellType.Commercial => 8,
                    CellType.Industrial => 12,
                    CellType.School or CellType.CivicService => 10,
                    _ => 0
                }
            };
            if (cell.IsZoneLot)
            {
                int zonedBase = BuildingRules.WithZoneLotBonus(baseJobs * cell.LotWidth * cell.LotDepth);
                return BuildingCatalog.LevelScale(zonedBase, cell.Level);
            }
            if (cell.Type is CellType.Commercial or CellType.Industrial)
                return BuildingCatalog.LevelScale(baseJobs, cell.Level);
            return baseJobs;
        }

        public static int Count(ServiceCoverage coverage)
        {
            int count = 0;
            for (int bits = (int)coverage; bits != 0; bits &= bits - 1) count++;
            return count;
        }
    }
}
