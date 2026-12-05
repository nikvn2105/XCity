using System;
using System.Collections.Generic;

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
            BuildingModel.Preschool => (ServiceCoverage.Education, 6),
            BuildingModel.PrimarySchool => (ServiceCoverage.Education, 10),
            BuildingModel.HighSchool => (ServiceCoverage.Education, 14),
            BuildingModel.University => (ServiceCoverage.Education, 20),
            BuildingModel.HistoryMuseum => (ServiceCoverage.Education, 8),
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
            _ => (ServiceCoverage.None, 0)
        };


        internal static int Jobs(BuildingFacts cell)
        {
            if (cell.Level == 0) return 0;
            int jobs = cell.Model switch
            {
                BuildingModel.Market or BuildingModel.NightMarket => 6,
                BuildingModel.HighStreet => 10,
                BuildingModel.Office => 12,
                BuildingModel.ShoppingMall => 24,
                BuildingModel.OfficeTower => 30,
                BuildingModel.VnWholesaleMarket => 110,
                BuildingModel.VnSupermarket => 130,
                BuildingModel.VnShophouseRow => 180,
                BuildingModel.VnShoppingPlaza => 360,
                BuildingModel.VnMegaMall => 520,
                BuildingModel.VnGradeATower => 640,
                BuildingModel.Workshop => 10,
                BuildingModel.Warehouse => 12,
                BuildingModel.Factory => 20,
                BuildingModel.VnMechanicalPlant => 120,
                BuildingModel.VnGarmentFactory => 180,
                BuildingModel.VnLogisticsCenter => 160,
                BuildingModel.VnFoodFactory => 220,
                BuildingModel.VnElectronicsPlant => 420,
                BuildingModel.VnIndustrialComplex => 680,
                BuildingModel.VnMidriseCondo => 12,
                BuildingModel.VnLuxuryCondo => 24,
                BuildingModel.VnMegaUrban => 60,
                _ when BuildingRules.IsVietnamResidential(cell.Model) => 0,
                _ when ParkCatalog.IsPark(cell.Model) || GarbageCatalog.IsFacility(cell.Model) => 0,
                BuildingModel.BusStop or BuildingModel.MetroStation or BuildingModel.BusDepot or BuildingModel.ParkingLot or BuildingModel.RailStation => 0,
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
                int zoned = BuildingRules.WithZoneLotBonus(jobs * cell.LotWidth * cell.LotDepth);
                if (cell.Type == CellType.Commercial && cell.Level > 1)
                    zoned = (zoned * (100 + 25 * (cell.Level - 1)) + 50) / 100;
                return zoned;
            }
            return jobs;
        }

        public static int Count(ServiceCoverage coverage)
        {
            int count = 0;
            for (int bits = (int)coverage; bits != 0; bits &= bits - 1) count++;
            return count;
        }
    }
}
