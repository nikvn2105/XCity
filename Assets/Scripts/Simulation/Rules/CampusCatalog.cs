using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum BuildingExtensionKind : byte
    {
        None, Garage, BusShed, ContainerYard, TractorGarage, Silo, GarbageGarage,
        ProcessingHall, PumpModule, SchoolWing, FarmField,
        FactoryAnnex, LogisticsYard, EcoTreatmentWing,
        ParkingTowerAnnex, RetailAnnex,
        ResidentialTowerAnnex, CommunityAmenityWing,
        FerryStagingLot, MarinaPierWing,
        PassengerPlatformWing, FreightPlatformWing
    }

    public enum CampusIssue { None, InvalidSlot, Blocked, Funds, OutsideMap, Water, Slope, Road, Locked, Pollution, Rail }
    public enum CampusRoof : byte { None, ExtraVehicle, Helipad }
    public enum CampusGate : sbyte { Left = -1, Middle = 0, Right = 1 }

    public readonly struct CampusSlot
    {
        public readonly string Name;
        public readonly int WidthM, DepthM;
        public readonly Vec2 Offset;
        public readonly BuildingExtensionKind Kind, Alternative;
        public bool OwnFrontage => Name != "S";

        internal CampusSlot(string name, int w, int d, float x, float z, BuildingExtensionKind kind,
            BuildingExtensionKind alternative = BuildingExtensionKind.None)
        {
            Name = name;
            WidthM = w;
            DepthM = d;
            Offset = new Vec2(x, z);
            Kind = kind;
            Alternative = alternative;
        }

        public bool Allows(BuildingExtensionKind kind) =>
            kind != BuildingExtensionKind.None && (kind == Kind || kind == Alternative);

        public Obb2D Footprint(in Obb2D parent)
        {
            var center = parent.Center + parent.Axis * Offset.X + parent.Axis.PerpLeft * Offset.Z;
            return new Obb2D(center, WidthM * .5f, DepthM * .5f, parent.Cos, parent.Sin);
        }
    }

    public sealed class CampusDefinition
    {
        public readonly int WidthM, DepthM, BaseVehicles, MaxVehicles, GarageBonus;
        public int ParkingSpots => BaseVehicles;
        public readonly CampusGate Entrance;
        public readonly CampusGate? Exit;
        public readonly CampusRoof RoofUpgrade;
        public int RoofUpgradeCost => RoofUpgrade switch
        {
            CampusRoof.Helipad => 1200,
            CampusRoof.ExtraVehicle => 300,
            _ => 0
        };
        private readonly CampusSlot[] _slots;
        public ReadOnlySpan<CampusSlot> Slots => _slots;

        internal CampusDefinition(int width, int depth, CampusGate entrance, int vehicles, int limit,
            int garageBonus, CampusRoof roof, CampusSlot[] slots, CampusGate? exit = null)
        {
            WidthM = width;
            DepthM = depth;
            Entrance = entrance;
            BaseVehicles = vehicles;
            MaxVehicles = limit;
            GarageBonus = garageBonus;
            RoofUpgrade = roof;
            _slots = slots;
            Exit = exit;
        }
    }

    public sealed class CityFleetLimits
    {
        private readonly BuildingManagerV2 _buildings;
        internal CityFleetLimits(BuildingManagerV2 buildings) => _buildings = buildings;
        public int MaxVehicles(EntityId buildingId) => _buildings.MaxVehicles(buildingId);
    }

    public static class CampusCatalog
    {
        private const CampusGate L = CampusGate.Left, M = CampusGate.Middle, R = CampusGate.Right;
        private const BuildingExtensionKind Garage = BuildingExtensionKind.Garage;
        private static readonly Dictionary<BuildingModel, CampusDefinition> Definitions = new Dictionary<BuildingModel, CampusDefinition>
        {
            [BuildingModel.FireStationSmall] = Small(12, 16, M, 1),
            [BuildingModel.FireStation] = Service(20, 20, L, 3),
            [BuildingModel.ProvincialFireStation] = Service(28, 24, M, 6),
            [BuildingModel.Clinic] = Small(12, 12, R, 1),
            [BuildingModel.Hospital] = Service(24, 20, R, 3),
            [BuildingModel.ProvincialHospital] = Service(32, 28, R, 6),
            [BuildingModel.PolicePost] = Small(8, 12, M, 2),
            [BuildingModel.PoliceStation] = Service(20, 16, L, 3),
            [BuildingModel.ProvincialPolice] = Service(28, 24, M, 6),
            [BuildingModel.BusDepot] = new CampusDefinition(56, 40, L, CityBuildRules.BusDepotRouteCapacity, 22, 6, CampusRoof.None,
                new[] { new CampusSlot("T", 24, 20, -40, 4, BuildingExtensionKind.BusShed),
                        new CampusSlot("P", 24, 20, 40, 4, BuildingExtensionKind.BusShed) }, R),
            [BuildingModel.RailStation] = SmallRailStationYard(),
            [BuildingModel.LargeRailStation] = LargeRailStationYard(),
            [BuildingModel.CargoPort] = CargoPortYard(),
            [BuildingModel.FarmWarehouse] = new CampusDefinition(20, 16, R, 3, 7, 2, CampusRoof.None, new[] {
                Side("T", 20, 16, 8, 8, Garage), Rear(16, 8, 8, BuildingExtensionKind.Silo),
                Side("P", 20, 16, 8, 8, Garage, BuildingExtensionKind.Silo) }),
            [BuildingModel.RiceMill] = new CampusDefinition(16, 16, L, 2, 6, 2, CampusRoof.None, Sides(16, 16, 8, 8, Garage)),
            [BuildingModel.Landfill] = Waste(BuildingModel.Landfill, L),
            [BuildingModel.Incinerator] = Waste(BuildingModel.Incinerator, R),
            [BuildingModel.RecyclingCentre] = Waste(BuildingModel.RecyclingCentre, L),
            [BuildingModel.Cemetery] = new CampusDefinition(48, 36, M, 3, 7, 2, CampusRoof.None, Sides(48, 36, 8, 12, Garage)),
            [BuildingModel.Crematorium] = new CampusDefinition(32, 24, M, 5, 9, 2, CampusRoof.None, Sides(32, 24, 8, 12, Garage))
        };

        public static bool TryGet(BuildingModel model, out CampusDefinition campus) => Definitions.TryGetValue(model, out campus);

        private static readonly CampusDefinition CompactBusDepot = new CampusDefinition(24, 24, L, 6, 14, 4,
            CampusRoof.None, Sides(24, 24, 12, 8, BuildingExtensionKind.BusShed), R);

        internal const float BusBayWidth = 3.6f, BusBayLength = 13f, BusBayAisleZ = 13f;
        internal static bool HasMetricBusYard(in BuildingEntity building) => building.Width >= 56 && building.Depth >= 40;

        internal static Vec2 BusBayLocal(int bay, int count) =>
            new Vec2((bay - (count - 1) * .5f) * BusBayWidth, count == 6 ? -2.5f : -6.5f);

        internal static bool TryBusBay(in BuildingEntity yard, int bay, out Vec3 position)
        {
            bool shed = yard.ExtensionKind == BuildingExtensionKind.BusShed;
            int count = shed ? 6 : 10;
            position = default;
            if ((uint)bay >= count || (shed ? yard.Width < 24 || yard.Depth < 20 :
                yard.Model != BuildingModel.BusDepot || !HasMetricBusYard(yard))) return false;
            var local = BusBayLocal(bay, count);
            var footprint = yard.Footprint;
            var world = footprint.Center + footprint.Axis * local.X + footprint.Axis.PerpLeft * local.Z;
            position = new Vec3(world.X, yard.Position.Y + .12f, world.Z);
            return true;
        }

        private static readonly CampusDefinition CompactWaterWorks = WaterWorks(8, 8);
        private static readonly CampusDefinition StarterSewage = WaterWorks(16, 12);
        private static readonly CampusDefinition CompactLandfill = Waste(24, 24, L);
        private static readonly CampusDefinition CompactIncinerator = Waste(16, 16, R);
        private static readonly CampusDefinition CompactRecycling = Waste(16, 16, L);

        internal static bool TryLayout(in BuildingEntity building, out CampusDefinition layout)
        {
            if (!TryLayout(building.Model, out layout)) return false;
            if (building.Width >= layout.WidthM && building.Depth >= layout.DepthM) return true;
            // Preserve existing campus slots in saves authored before the metric utility lots.
            layout = building.Model switch
            {
                BuildingModel.SewagePlant when BuildingCatalog.IsStarterSewage(building.Model, building.Width, building.Depth) => StarterSewage,
                BuildingModel.RailStation => LegacyStation,
                BuildingModel.BusDepot => CompactBusDepot,
                _ when BuildingCatalog.HasShoreUtilityPipes(building.Model) && building.Width == 8 && building.Depth == 8 => CompactWaterWorks,
                BuildingModel.LargeWaterPump or BuildingModel.WastewaterWorks => CompactWaterWorks,
                BuildingModel.Landfill => CompactLandfill,
                BuildingModel.Incinerator => CompactIncinerator,
                BuildingModel.RecyclingCentre => CompactRecycling,
                _ => layout
            };
            return true;
        }

        internal static float GateLocalX(float width, CampusGate gate) => (int)gate * width * .325f;

        internal static Vec2 GatePoint(in Obb2D footprint, CampusGate gate) =>
            footprint.Center + footprint.Axis.PerpLeft * footprint.HalfDepth +
            footprint.Axis * GateLocalX(footprint.HalfWidth * 2f, gate);

        internal static Obb2D Yard(in BuildingEntity building)
        {
            var box = building.Footprint;
            if (building.Model == BuildingModel.CargoPort)
                return new Obb2D(box.Center + box.Axis.PerpLeft * (box.HalfDepth - 12), box.HalfWidth, 12, box.Cos, box.Sin);
            return box;
        }

        private static readonly Dictionary<BuildingModel, CampusDefinition> AnnexLayouts = new Dictionary<BuildingModel, CampusDefinition>
        {
            [BuildingModel.Preschool] = School(BuildingModel.Preschool),
            [BuildingModel.UrbanPreschool] = School(BuildingModel.UrbanPreschool),
            [BuildingModel.ModernPreschool] = School(BuildingModel.ModernPreschool),
            [BuildingModel.PrimarySchool] = School(BuildingModel.PrimarySchool),
            [BuildingModel.UrbanPrimarySchool] = School(BuildingModel.UrbanPrimarySchool),
            [BuildingModel.ModernPrimarySchool] = School(BuildingModel.ModernPrimarySchool),
            [BuildingModel.MiddleSchool] = School(BuildingModel.MiddleSchool),
            [BuildingModel.UrbanMiddleSchool] = School(BuildingModel.UrbanMiddleSchool),
            [BuildingModel.HighSchool] = School(BuildingModel.HighSchool),
            [BuildingModel.UrbanHighSchool] = School(BuildingModel.UrbanHighSchool),
            [BuildingModel.ModernHighSchool] = School(BuildingModel.ModernHighSchool),
            [BuildingModel.University] = School(BuildingModel.University),
            [BuildingModel.UrbanUniversity] = School(BuildingModel.UrbanUniversity),
            [BuildingModel.ModernUniversity] = School(BuildingModel.ModernUniversity),
            [BuildingModel.WaterPump] = WaterWorks(BuildingModel.WaterPump),
            [BuildingModel.SewagePlant] = WaterWorks(BuildingModel.SewagePlant),
            [BuildingModel.LargeWaterPump] = WaterWorks(BuildingModel.LargeWaterPump),
            [BuildingModel.WastewaterWorks] = WaterWorks(BuildingModel.WastewaterWorks),
            // 6 Nhà máy KCN Việt Nam
            [BuildingModel.VnMechanicalPlant] = VietnamIndustrialCampus(BuildingModel.VnMechanicalPlant, 28, 20),
            [BuildingModel.VnGarmentFactory] = VietnamIndustrialCampus(BuildingModel.VnGarmentFactory, 28, 20),
            [BuildingModel.VnLogisticsCenter] = VietnamIndustrialCampus(BuildingModel.VnLogisticsCenter, 28, 20),
            [BuildingModel.VnFoodFactory] = VietnamIndustrialCampus(BuildingModel.VnFoodFactory, 28, 20),
            [BuildingModel.VnElectronicsPlant] = VietnamIndustrialCampus(BuildingModel.VnElectronicsPlant, 32, 24),
            [BuildingModel.VnIndustrialComplex] = VietnamIndustrialCampus(BuildingModel.VnIndustrialComplex, 32, 24),
            // 3 Tổ hợp Thương mại lớn
            [BuildingModel.VnShoppingPlaza] = VietnamCommercialCampus(BuildingModel.VnShoppingPlaza, 28, 24),
            [BuildingModel.VnMegaMall] = VietnamCommercialCampus(BuildingModel.VnMegaMall, 32, 24),
            [BuildingModel.VnGradeATower] = VietnamCommercialCampus(BuildingModel.VnGradeATower, 28, 24),
            // 4 Khu Dân cư lớn
            [BuildingModel.VnSocialHousing] = VietnamResidentialCampus(BuildingModel.VnSocialHousing, 28, 24),
            [BuildingModel.VnMidriseCondo] = VietnamResidentialCampus(BuildingModel.VnMidriseCondo, 28, 24),
            [BuildingModel.VnLuxuryCondo] = VietnamResidentialCampus(BuildingModel.VnLuxuryCondo, 32, 24),
            [BuildingModel.VnMegaUrban] = VietnamResidentialCampus(BuildingModel.VnMegaUrban, 32, 24),
            // 2 Bến thủy còn lại
            [BuildingModel.FerryTerminal] = MarinePortCampus(BuildingModel.FerryTerminal, BuildingExtensionKind.FerryStagingLot),
            [BuildingModel.Marina] = MarinePortCampus(BuildingModel.Marina, BuildingExtensionKind.MarinaPierWing)
        };

        public static bool TryLayout(BuildingModel model, out CampusDefinition layout) =>
            TryGet(model, out layout) || AnnexLayouts.TryGetValue(model, out layout);

        private static CampusDefinition VietnamIndustrialCampus(BuildingModel model, int sideW, int sideD)
        {
            var fp = BuildingCatalog.Footprint(model);
            int w = fp.Width * (int)ZoneStripSystem.ZoneUnit;
            int d = fp.Depth * (int)ZoneStripSystem.ZoneUnit;
            return new CampusDefinition(w, d, M, 0, 0, 0, CampusRoof.None, new[]
            {
                Side("T", w, d, sideW, sideD, BuildingExtensionKind.FactoryAnnex, BuildingExtensionKind.LogisticsYard),
                Side("P", w, d, sideW, sideD, BuildingExtensionKind.LogisticsYard, BuildingExtensionKind.FactoryAnnex),
                Rear(d, Math.Min(32, sideW), 20, BuildingExtensionKind.EcoTreatmentWing)
            });
        }

        private static CampusDefinition VietnamCommercialCampus(BuildingModel model, int retailW, int retailD)
        {
            var fp = BuildingCatalog.Footprint(model);
            int w = fp.Width * (int)ZoneStripSystem.ZoneUnit;
            int d = fp.Depth * (int)ZoneStripSystem.ZoneUnit;
            return new CampusDefinition(w, d, M, 0, 0, 0, CampusRoof.None, new[]
            {
                Side("T", w, d, 24, 20, BuildingExtensionKind.ParkingTowerAnnex),
                Side("P", w, d, retailW, retailD, BuildingExtensionKind.RetailAnnex),
                new CampusSlot("S", 28, 20, 0, -(d + 20) * .5f, BuildingExtensionKind.ParkingTowerAnnex, BuildingExtensionKind.RetailAnnex)
            });
        }

        private static CampusDefinition VietnamResidentialCampus(BuildingModel model, int towerW, int towerD)
        {
            var fp = BuildingCatalog.Footprint(model);
            int w = fp.Width * (int)ZoneStripSystem.ZoneUnit;
            int d = fp.Depth * (int)ZoneStripSystem.ZoneUnit;
            return new CampusDefinition(w, d, M, 0, 0, 0, CampusRoof.None, new[]
            {
                Side("T", w, d, towerW, towerD, BuildingExtensionKind.ResidentialTowerAnnex),
                Side("P", w, d, 24, 20, BuildingExtensionKind.CommunityAmenityWing),
                new CampusSlot("S", towerW, towerD, 0, -(d + towerD) * .5f, BuildingExtensionKind.ResidentialTowerAnnex, BuildingExtensionKind.ParkingTowerAnnex)
            });
        }

        private static CampusDefinition MarinePortCampus(BuildingModel model, BuildingExtensionKind kind)
        {
            var fp = BuildingCatalog.Footprint(model);
            int w = fp.Width * (int)ZoneStripSystem.ZoneUnit;
            int d = fp.Depth * (int)ZoneStripSystem.ZoneUnit;
            return new CampusDefinition(w, d, M, 0, 0, 0, CampusRoof.None, new[]
            {
                Side("T", w, d, 24, 20, kind),
                Side("P", w, d, 24, 20, kind)
            });
        }

        private static CampusDefinition School(BuildingModel model)
        {
            var school = SchoolCatalog.Get(model);
            int width = 12 + (int)school.DesignTier * 4;
            int depth = BuildingRules.SchoolWing(model).Length * 4;
            return new CampusDefinition(school.Width, school.Depth, M, 0, 0, 0, CampusRoof.None,
                Sides(school.Width, school.Depth, width, depth, BuildingExtensionKind.SchoolWing));
        }

        private static CampusDefinition WaterWorks(BuildingModel model)
        {
            var size = BuildingCatalog.Footprint(model);
            int w = size.Width * (int)ZoneStripSystem.ZoneUnit, d = size.Depth * (int)ZoneStripSystem.ZoneUnit;
            return WaterWorks(w, d);
        }

        private static CampusDefinition WaterWorks(int w, int d) =>
            new CampusDefinition(w, d, M, 0, 0, 0, CampusRoof.None,
                new[] { Side("P", w, d, 8, 8, BuildingExtensionKind.PumpModule) });

        internal static int CapacityBonusPercent(BuildingExtensionKind kind) => kind switch
        {
            BuildingExtensionKind.ProcessingHall or BuildingExtensionKind.Silo => 25,
            BuildingExtensionKind.FactoryAnnex or BuildingExtensionKind.LogisticsYard => 30,
            BuildingExtensionKind.ParkingTowerAnnex or BuildingExtensionKind.RetailAnnex => 25,
            BuildingExtensionKind.ResidentialTowerAnnex => 35,
            BuildingExtensionKind.EcoTreatmentWing => 40,
            BuildingExtensionKind.PassengerPlatformWing or BuildingExtensionKind.FreightPlatformWing => 40,
            _ => 0
        };

        public static float RailPlatformLength(BuildingModel model) => BuildingRules.RailPlatformLength(model);

        public static int RailPassengerCapacity(BuildingManagerV2 buildings, EntityId stationId)
        {
            if (buildings == null || !buildings.TryGet(stationId, out var b) || !BuildingRules.IsRailStation(b.Model)) return 0;
            int baseCap = b.Model == BuildingModel.LargeRailStation ? 240 : 90;
            int wings = buildings.CountExtensions(stationId, BuildingExtensionKind.PassengerPlatformWing);
            return baseCap + wings * 80;
        }

        public static int RailFreightCapacity(BuildingManagerV2 buildings, EntityId stationId)
        {
            if (buildings == null || !buildings.TryGet(stationId, out var b) || !BuildingRules.IsRailStation(b.Model)) return 0;
            int baseCap = b.Model == BuildingModel.LargeRailStation ? 36 : (b.FreightStation ? 24 : 12);
            int wings = buildings.CountExtensions(stationId, BuildingExtensionKind.FreightPlatformWing);
            int yards = buildings.CountExtensions(stationId, BuildingExtensionKind.ContainerYard);
            return baseCap + wings * 18 + yards * ContainersPerYard;
        }
        internal const int ContainersPerYard = 8;

        internal static int Upkeep(BuildingExtensionKind kind) => kind switch
        {
            BuildingExtensionKind.ContainerYard or BuildingExtensionKind.ProcessingHall => 8,
            BuildingExtensionKind.Silo => 3,
            BuildingExtensionKind.PumpModule => 0, // Accounted for on the parent utility.
            BuildingExtensionKind.FactoryAnnex => 16,
            BuildingExtensionKind.LogisticsYard => 14,
            BuildingExtensionKind.EcoTreatmentWing => 12,
            BuildingExtensionKind.ParkingTowerAnnex => 10,
            BuildingExtensionKind.RetailAnnex => 18,
            BuildingExtensionKind.ResidentialTowerAnnex => 14,
            BuildingExtensionKind.CommunityAmenityWing => 15,
            BuildingExtensionKind.FerryStagingLot => 8,
            BuildingExtensionKind.MarinaPierWing => 9,
            BuildingExtensionKind.PassengerPlatformWing => 10,
            BuildingExtensionKind.FreightPlatformWing => 12,
            _ => 5
        };

        public static int ExtensionCost(BuildingExtensionKind kind, BuildingModel parent = BuildingModel.Default) => kind switch
        {
            BuildingExtensionKind.ContainerYard => 800,
            BuildingExtensionKind.ProcessingHall => 750,
            BuildingExtensionKind.Silo => 400,
            BuildingExtensionKind.PumpModule => UtilityCatalog.ModuleCost(parent),
            BuildingExtensionKind.SchoolWing => BuildingRules.SchoolWing(parent).Cost,
            BuildingExtensionKind.FactoryAnnex => 1800,
            BuildingExtensionKind.LogisticsYard => 1600,
            BuildingExtensionKind.EcoTreatmentWing => 1400,
            BuildingExtensionKind.ParkingTowerAnnex => 1500,
            BuildingExtensionKind.RetailAnnex => 2200,
            BuildingExtensionKind.ResidentialTowerAnnex => 2400,
            BuildingExtensionKind.CommunityAmenityWing => 1600,
            BuildingExtensionKind.FerryStagingLot => 900,
            BuildingExtensionKind.MarinaPierWing => 1100,
            BuildingExtensionKind.PassengerPlatformWing => 950,
            BuildingExtensionKind.FreightPlatformWing => 1100,
            _ => 600
        };

        internal static bool AddsVehicles(BuildingExtensionKind kind) => kind is BuildingExtensionKind.Garage
            or BuildingExtensionKind.BusShed or BuildingExtensionKind.TractorGarage or BuildingExtensionKind.GarbageGarage
            or BuildingExtensionKind.ProcessingHall or BuildingExtensionKind.FreightPlatformWing;

        private static CampusDefinition Small(int w, int d, CampusGate gate, int vehicles) =>
            new CampusDefinition(w, d, gate, vehicles, vehicles + 1, 0, CampusRoof.ExtraVehicle, Array.Empty<CampusSlot>());

        private static CampusDefinition Service(int w, int d, CampusGate gate, int vehicles)
        {
            int bonus = vehicles == 6 ? 3 : 2;
            return new CampusDefinition(w, d, gate, vehicles, vehicles + 2 * bonus, bonus, CampusRoof.Helipad,
                Sides(w, d, vehicles == 6 ? 12 : 8, 12, Garage));
        }

        // Unified rail stations support modular passenger & freight wings alongside container yards and tractor depots.
        internal static bool RoadsideStation(in BuildingEntity b) =>
            b.Model == BuildingModel.RailStation && b.Width == 40 && b.Depth == 36;

        internal static bool RoadsideShed(in BuildingEntity b) =>
            b.ExtensionKind == BuildingExtensionKind.FreightPlatformWing && b.Width == 16 && b.Depth == 12;

        // Street at +18, paired track centrelines at +/-2. Keep the loading yard
        // beyond the full 4.62 m boarding strip and outside the upgrade envelope.
        private static CampusDefinition SmallRailStationYard() => new CampusDefinition(40, 36, M, 2, 8, 2, CampusRoof.None, new[]
        {
            new CampusSlot("T", 16, 12, -28, 12, BuildingExtensionKind.PassengerPlatformWing, BuildingExtensionKind.ContainerYard),
            new CampusSlot("P", 16, 12, 28, 12, BuildingExtensionKind.FreightPlatformWing, BuildingExtensionKind.ContainerYard),
            new CampusSlot("T2", 8, 8, -40, 14, BuildingExtensionKind.TractorGarage, BuildingExtensionKind.ContainerYard),
            new CampusSlot("P2", 8, 8, 40, 14, BuildingExtensionKind.TractorGarage, BuildingExtensionKind.ContainerYard)
        });

        private static readonly CampusDefinition LegacyStation = new CampusDefinition(12, 8, M, 2, 8, 2, CampusRoof.None, new[]
        {
            new CampusSlot("T", 12, 8, -10, -20, BuildingExtensionKind.PassengerPlatformWing, BuildingExtensionKind.ContainerYard),
            new CampusSlot("P", 12, 8, 10, -20, BuildingExtensionKind.FreightPlatformWing, BuildingExtensionKind.ContainerYard),
            new CampusSlot("T2", 8, 8, -26, -20, BuildingExtensionKind.TractorGarage, BuildingExtensionKind.ContainerYard),
            new CampusSlot("P2", 8, 8, 26, -20, BuildingExtensionKind.TractorGarage, BuildingExtensionKind.ContainerYard)
        });

        private static CampusDefinition LargeRailStationYard() => new CampusDefinition(40, 20, M, 4, 10, 2, CampusRoof.None, new[]
        {
            new CampusSlot("T", 16, 16, -10, -18, BuildingExtensionKind.PassengerPlatformWing, BuildingExtensionKind.FreightPlatformWing),
            new CampusSlot("P", 16, 16, 10, -18, BuildingExtensionKind.FreightPlatformWing, BuildingExtensionKind.PassengerPlatformWing),
            new CampusSlot("T2", 16, 16, -26, -18, BuildingExtensionKind.ContainerYard, BuildingExtensionKind.PassengerPlatformWing),
            new CampusSlot("P2", 16, 16, 26, -18, BuildingExtensionKind.ContainerYard, BuildingExtensionKind.FreightPlatformWing),
            new CampusSlot("T3", 12, 12, -40, -18, BuildingExtensionKind.TractorGarage, BuildingExtensionKind.ContainerYard),
            new CampusSlot("P3", 12, 12, 40, -18, BuildingExtensionKind.TractorGarage, BuildingExtensionKind.ContainerYard)
        });

        // CargoPort (128x64 m) yard strip along its landward frontage with 1:1 proportioned 32x24 m container yards and 24x20 m tractor depots.
        private static CampusDefinition CargoPortYard() => new CampusDefinition(128, 24, M, 2, 8, 3, CampusRoof.None, new[]
        {
            Side("T", 128, 24, 32, 24, BuildingExtensionKind.ContainerYard),
            Side("P", 128, 24, 32, 24, BuildingExtensionKind.ContainerYard),
            new CampusSlot("S", 32, 24, -80, -24, BuildingExtensionKind.ContainerYard),
            Side("T2", 192, 24, 24, 20, BuildingExtensionKind.TractorGarage),
            Side("P2", 192, 24, 24, 20, BuildingExtensionKind.TractorGarage)
        });

        private static CampusDefinition Waste(BuildingModel model, CampusGate gate)
        {
            var size = BuildingCatalog.Footprint(model);
            int w = size.Width * (int)ZoneStripSystem.ZoneUnit, d = size.Depth * (int)ZoneStripSystem.ZoneUnit;
            return Waste(w, d, gate);
        }

        private static CampusDefinition Waste(int w, int d, CampusGate gate) =>
            new CampusDefinition(w, d, gate, 4, 10, 3, CampusRoof.None, new[] {
                Side("T", w, d, 8, 12, BuildingExtensionKind.GarbageGarage),
                Side("P", w, d, 12, 8, BuildingExtensionKind.ProcessingHall) });

        private static CampusSlot[] Sides(int w, int d, int sw, int sd, BuildingExtensionKind kind) =>
            new[] { Side("T", w, d, sw, sd, kind), Side("P", w, d, sw, sd, kind) };

        private static CampusSlot Side(string name, int w, int d, int sw, int sd, BuildingExtensionKind kind,
            BuildingExtensionKind alternative = BuildingExtensionKind.None) =>
            new CampusSlot(name, sw, sd, (name[0] == 'T' ? -1 : 1) * (w + sw) * .5f, (d - sd) * .5f, kind, alternative);

        private static CampusSlot Rear(int d, int sw, int sd, BuildingExtensionKind kind) =>
            new CampusSlot("S", sw, sd, 0, -(d + sd) * .5f, kind);
    }
}
