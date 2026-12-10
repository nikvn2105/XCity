using System;
using System.Collections.Generic;

namespace XCity
{
    internal static class UtilityCatalog
    {
        internal const int MinOutput = 50, DefaultOutput = 100, MaxOutput = 150, OutputStep = 5;

        internal static int ClampOutput(int percent) =>
            (Math.Max(MinOutput, Math.Min(MaxOutput, percent)) + OutputStep / 2) / OutputStep * OutputStep;

        internal static UtilityKind Kind(BuildingFacts cell) =>
            cell.Type == CellType.PowerPlant ? UtilityKind.Power :
            cell.Model is BuildingModel.WaterPump or BuildingModel.LargeWaterPump ? UtilityKind.Water :
            cell.Model is BuildingModel.SewagePlant or BuildingModel.WastewaterWorks ? UtilityKind.Sewage :
            GarbageCatalog.IsFacility(cell.Model) ? UtilityKind.Garbage : UtilityKind.None;

        internal static bool IsConsumer(BuildingFacts cell) =>
            !cell.IsBuildingPart && (cell.Type is CellType.Residential or CellType.Commercial or CellType.Industrial ||
                BuildingCatalog.IsPublicService(cell.Type)) && !ParkCatalog.IsPark(cell.Model) &&
            cell.Model is not (BuildingModel.Landfill or BuildingModel.FarmWarehouse) &&
            !BuildingRules.IsTransitStop(cell.Model) && !BuildingRules.IsTransportLot(cell.Model) &&
            !BuildingRules.IsMarinePort(cell.Model);

        internal static bool IsNewModel(BuildingModel model) => model is BuildingModel.DieselPlant or BuildingModel.CoalPlant or
            BuildingModel.FusionPlant or BuildingModel.LargeWaterPump or BuildingModel.WastewaterWorks;

        internal static int BaseCapacity(BuildingFacts cell) => Kind(cell) switch
        {
            UtilityKind.Power => BuildingRules.PowerCapacity(cell.Model),
            UtilityKind.Water => cell.Model == BuildingModel.LargeWaterPump ? 2400 : BuildingRules.UtilityCapacity,
            UtilityKind.Sewage => cell.Model == BuildingModel.WastewaterWorks ? 2400 : BuildingRules.UtilityCapacity,
            UtilityKind.Garbage => GarbageCatalog.Get(cell.Model).Capacity,
            _ => 0
        };

        internal const int ModuleCapacity = 800;
        internal static int ModuleBonus(BuildingModel model) =>
            model is BuildingModel.WaterPump or BuildingModel.SewagePlant ? BuildingRules.UtilityCapacity / 2 : ModuleCapacity;
        internal const int ModuleUpkeep = 25;

        internal static int ModuleCost(BuildingModel model) => model switch
        {
            BuildingModel.WaterPump => 700,
            BuildingModel.SewagePlant => 600,
            BuildingModel.LargeWaterPump => 1600,
            BuildingModel.WastewaterWorks => 1150,
            _ => 0
        };

        internal static int Output(BuildingFacts cell) => cell.UtilityOutput == 0 ? DefaultOutput : cell.UtilityOutput;
        internal static int Capacity(BuildingFacts cell) =>
            (BaseCapacity(cell) + (cell.HasUtilityModule ? ModuleBonus(cell.Model) : 0)) * Output(cell) / DefaultOutput;


        internal static int HourlyPowerPercent(CellType type, int hour)
        {
            int h = ((hour % 24) + 24) % 24;
            return type switch
            {
                CellType.Residential => h < 5 ? 75 : h < 8 ? 105 : h < 17 ? 85 : h < 22 ? 120 : 90,
                CellType.Commercial => h < 6 ? 60 : h < 18 ? 100 : h < 22 ? 115 : 75,
                CellType.Industrial => h < 6 ? 85 : h < 20 ? 105 : 90,
                CellType.School => h >= 7 && h < 17 ? 100 : 60,
                CellType.CivicService => h < 6 ? 90 : 100,
                _ => 100
            };
        }

        internal static int HourlyWaterPercent(CellType type, int hour)
        {
            int h = ((hour % 24) + 24) % 24;
            return type switch
            {
                CellType.Residential => h < 5 ? 65 : h < 8 ? 115 : h < 17 ? 85 : h < 22 ? 115 : 80,
                CellType.Commercial => h < 6 ? 60 : h < 18 ? 100 : h < 22 ? 110 : 70,
                CellType.Industrial => h < 6 ? 85 : h < 20 ? 105 : 90,
                CellType.School => h >= 7 && h < 17 ? 100 : 60,
                CellType.CivicService => h < 6 ? 85 : 100,
                _ => 100
            };
        }

        internal static int PriorityTier(BuildingFacts cell)
        {
            UtilityKind kind = Kind(cell);
            if (kind is UtilityKind.Water or UtilityKind.Sewage) return 0;
            if (cell.Type is CellType.School or CellType.CivicService) return 1;
            if (cell.Type == CellType.Residential) return cell.Level > 0 ? 2 : 3;
            return cell.Level > 0 ? 4 : 5;
        }

        internal static int PowerDemandKw(BuildingFacts cell, int hour, int farmFields = 0)
        {
            int kw = RawPowerDemandKw(cell, hour, farmFields);
            if (kw > 0 && (cell.UpgradeFlags & (byte)V2.BuildingUpgradeFlags.SolarRoof) != 0)
                return Math.Max(1, (kw * 65 + 50) / 100);
            return kw;
        }

        private static int RawPowerDemandKw(BuildingFacts cell, int hour, int farmFields = 0)
        {
            UtilityKind kind = Kind(cell);
            if (!IsConsumer(cell)) return 0;
            if (kind == UtilityKind.Water)
            {
                int baseKw = cell.Model == BuildingModel.LargeWaterPump
                    ? (cell.HasUtilityModule ? 135 : 100)
                    : 30;
                return Math.Max(10, baseKw * Output(cell) / DefaultOutput);
            }
            if (kind == UtilityKind.Sewage)
            {
                int baseKw = cell.Model == BuildingModel.WastewaterWorks
                    ? (cell.HasUtilityModule ? 145 : 110)
                    : 25;
                return Math.Max(10, baseKw * Output(cell) / DefaultOutput);
            }
            if (kind == UtilityKind.Garbage)
                return GarbageCatalog.NeedsPower(cell.Model) ? Math.Max(15, 50 * Output(cell) / DefaultOutput) : 0;

            int lotTiles = cell.HasBuildingLot ? Math.Max(1, cell.LotWidth * cell.LotDepth) : 1;
            int hourly = HourlyPowerPercent(cell.Type, hour);

            if (cell.Type == CellType.Residential)
            {
                if (cell.Level == 0) return 30;
                int residents = ResidentialLoad(cell);
                if (BuildingRules.IsVietnamResidential(cell.Model))
                {
                    int vnKw = (residents * 52 + 50) / 100;
                    if (cell.Model is BuildingModel.VnLuxuryCondo or BuildingModel.VnMegaUrban)
                        vnKw = vnKw * 92 / 100;
                    return ScaleDemand(vnKw, hourly, 8);
                }
                int baseKw = (residents * 65 + 50) / 100;
                if (cell.ZoneDensity == Density.High) baseKw = baseKw * 85 / 100;
                return Math.Max(6, (baseKw * hourly + 50) / 100);
            }
            if (cell.Type == CellType.Commercial)
            {
                if (cell.Level == 0) return 30;
                if (BuildingRules.IsVietnamCommercial(cell.Model))
                {
                    int vnKw = cell.Model switch
                    {
                        BuildingModel.VnWholesaleMarket => 180,
                        BuildingModel.VnSupermarket => 240,
                        BuildingModel.VnShophouseRow => 280,
                        BuildingModel.VnShoppingPlaza => 540,
                        BuildingModel.VnMegaMall => 760,
                        _ => 880
                    };
                    return ScaleDemand(vnKw, hourly, 80);
                }
                int jobs = Math.Max(4, ServiceCatalog.Jobs(cell));
                int baseKw = jobs + lotTiles * 5;
                return Math.Max(8, (baseKw * hourly + 50) / 100);
            }
            if (cell.Type == CellType.Industrial)
            {
                if (cell.Level == 0) return 30;
                if (BuildingRules.IsVietnamIndustrial(cell.Model))
                {
                    int vnKw = cell.Model switch
                    {
                        BuildingModel.VnMechanicalPlant => 260,
                        BuildingModel.VnGarmentFactory => 220,
                        BuildingModel.VnLogisticsCenter => 320,
                        BuildingModel.VnFoodFactory => 380,
                        BuildingModel.VnElectronicsPlant => 580,
                        _ => 860
                    };
                    return ScaleDemand(vnKw, hourly, 120);
                }
                int jobs = Math.Max(6, ServiceCatalog.Jobs(cell));
                int baseKw = jobs * 2 + lotTiles * 8;
                return Math.Max(12, (baseKw * hourly + 50) / 100);
            }
            if (BuildingRules.IsFarm(cell.Model)) return ScaleDemand(20 + farmFields * 2, hourly, 10);
            if (cell.Model == BuildingModel.RiceMill) return ScaleDemand(55, hourly, 20);
            if (cell.Type == CellType.School)
            {
                int baseKw = V2.SchoolCatalog.TryGet(cell.Model, out var school) ? school.PowerKw : 35;
                return Math.Max(15, (baseKw * hourly + 50) / 100);
            }
            if (cell.Type == CellType.CivicService)
            {
                int baseKw = cell.Model switch
                {
                    BuildingModel.RegionalAirport => 260,
                    BuildingModel.LargeRailStation => 190,
                    BuildingModel.Hospital or BuildingModel.Harbor or BuildingModel.RailStation or BuildingModel.MetroStation => 110,
                    BuildingModel.FireStation or BuildingModel.PoliceStation => 75,
                    BuildingModel.ProvincialHospital => 245,
                    BuildingModel.ProvincialPolice => 120,
                    BuildingModel.ProvincialFireStation => 135,
                    BuildingModel.ParkingGarage => 28,
                    BuildingModel.Cemetery => 18,
                    BuildingModel.Crematorium => 85,
                    BuildingModel.HeritageSquare => 65,
                    BuildingModel.EmergencyShelter => 45,
                    BuildingModel.CityMuseum => 120,
                    BuildingModel.GrandOperaHouse => 180,
                    BuildingModel.ObservationTower => 240,
                    _ => 30 * Math.Min(lotTiles, 4)
                };
                return Math.Max(12, (baseKw * hourly + 50) / 100);
            }
            return 10;
        }

        internal static int WaterDemandM3h(BuildingFacts cell, int hour, int farmFields = 0)
        {
            UtilityKind kind = Kind(cell);
            if (!IsConsumer(cell) || kind is UtilityKind.Water or UtilityKind.Sewage) return 0;
            if (kind == UtilityKind.Garbage) return GarbageCatalog.NeedsPower(cell.Model) ? 4 : 1;

            int lotTiles = cell.HasBuildingLot ? Math.Max(1, cell.LotWidth * cell.LotDepth) : 1;
            int hourly = HourlyWaterPercent(cell.Type, hour);

            if (cell.Type == CellType.Residential)
            {
                if (cell.Level == 0) return 3;
                int residents = ResidentialLoad(cell);
                if (BuildingRules.IsVietnamResidential(cell.Model))
                {
                    int vnM3 = Math.Max(1, (residents + 34) / 35);
                    return ScaleDemand(vnM3, hourly, 1);
                }
                int baseM3 = Math.Max(1, (residents + 29) / 30);
                return Math.Max(1, (baseM3 * hourly + 50) / 100);
            }
            if (cell.Type == CellType.Commercial)
            {
                if (cell.Level == 0) return 3;
                if (BuildingRules.IsVietnamCommercial(cell.Model))
                {
                    int vnM3 = cell.Model switch
                    {
                        BuildingModel.VnWholesaleMarket => 26,
                        BuildingModel.VnSupermarket => 22,
                        BuildingModel.VnShophouseRow => 30,
                        BuildingModel.VnShoppingPlaza => 54,
                        BuildingModel.VnMegaMall => 72,
                        _ => 82
                    };
                    return ScaleDemand(vnM3, hourly, 10);
                }
                int jobs = Math.Max(4, ServiceCatalog.Jobs(cell));
                int baseM3 = Math.Max(1, (jobs + 14) / 15);
                return Math.Max(1, (baseM3 * hourly + 50) / 100);
            }
            if (cell.Type == CellType.Industrial)
            {
                if (cell.Level == 0) return 3;
                if (BuildingRules.IsVietnamIndustrial(cell.Model))
                {
                    int vnM3 = cell.Model switch
                    {
                        BuildingModel.VnMechanicalPlant => 28,
                        BuildingModel.VnGarmentFactory => 32,
                        BuildingModel.VnLogisticsCenter => 24,
                        BuildingModel.VnFoodFactory => 48,
                        BuildingModel.VnElectronicsPlant => 56,
                        _ => 84
                    };
                    return ScaleDemand(vnM3, hourly, 12);
                }
                int jobs = Math.Max(6, ServiceCatalog.Jobs(cell));
                int baseM3 = Math.Max(2, (jobs + 7) / 8);
                return Math.Max(1, (baseM3 * hourly + 50) / 100);
            }
            if (BuildingRules.IsFarm(cell.Model)) return ScaleDemand(10 + (farmFields + 1) / 2, hourly, 1);
            if (cell.Model == BuildingModel.RiceMill) return ScaleDemand(6, hourly, 1);
            if (cell.Type == CellType.School)
            {
                int baseM3 = V2.SchoolCatalog.TryGet(cell.Model, out var school) ? school.WaterM3h : 6;
                return ScaleDemand(baseM3, hourly, 1);
            }
            if (cell.Type == CellType.CivicService)
            {
                int baseM3 = cell.Model switch
                {
                    BuildingModel.Hospital => 28,
                    BuildingModel.RegionalAirport => 45,
                    BuildingModel.LargeRailStation => 32,
                    BuildingModel.Harbor or BuildingModel.RailStation or BuildingModel.MetroStation => 18,
                    BuildingModel.FireStation or BuildingModel.PoliceStation => 12,
                    BuildingModel.ProvincialHospital => 55,
                    BuildingModel.ProvincialPolice => 18,
                    BuildingModel.ProvincialFireStation => 24,
                    BuildingModel.ParkingGarage => 2,
                    BuildingModel.Cemetery => 4,
                    BuildingModel.Crematorium => 10,
                    BuildingModel.HeritageSquare => 12,
                    BuildingModel.EmergencyShelter => 8,
                    BuildingModel.CityMuseum => 18,
                    BuildingModel.GrandOperaHouse => 26,
                    BuildingModel.ObservationTower => 34,
                    _ => 4 * Math.Min(lotTiles, 4)
                };
                return ScaleDemand(baseM3, hourly, 1);
            }
            return 1;
        }

        // Even an empty finished lot needs common-area services. Occupants drive the rest of the load.
        private static int ResidentialLoad(BuildingFacts cell) =>
            Math.Max(6, (3 * cell.OccupiedResidents + BuildingCatalog.Residents(cell) + 2) / 4);

        private static int ScaleDemand(int demand, int percent, int minimum) =>
            Math.Max(minimum, (demand * percent + 50) / 100);

        internal static int SewageDemandM3h(BuildingFacts cell, int waterM3h)
        {
            if (waterM3h <= 0) return 0;
            if (BuildingRules.IsFarm(cell.Model)) return Math.Max(1, (waterM3h * 20 + 50) / 100);
            if (ParkCatalog.IsPark(cell.Model)) return 0;
            int pct = cell.Type == CellType.Industrial ? 95 : 85;
            return Math.Max(1, (waterM3h * pct + 50) / 100);
        }

        internal static int Upkeep(BuildingFacts cell, int baseUpkeep)
        {
            int output = Output(cell), excess = Math.Max(output - DefaultOutput, 0);
            if (cell.HasUtilityModule) baseUpkeep += ModuleUpkeep;
            // 30% fixed costs, 70% proportional operation, and a quadratic surcharge above rated output.
            return (int)((baseUpkeep * (30000L + 700L * output + 13L * excess * excess) + 50000) / 100000);
        }
    }
}
