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
        FerryStagingLot, MarinaPierWing
    }

    public enum CampusIssue { None, InvalidSlot, Blocked, Funds, OutsideMap, Water, Slope, Road }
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
            [BuildingModel.BusDepot] = new CampusDefinition(24, 24, L, 6, 14, 4, CampusRoof.None,
                Sides(24, 24, 12, 8, BuildingExtensionKind.BusShed), R),
            [BuildingModel.RailStation] = FreightYard(),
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

        private static readonly CampusDefinition CompactWaterWorks = WaterWorks(8, 8);
        private static readonly CampusDefinition CompactLandfill = Waste(24, 24, L);
        private static readonly CampusDefinition CompactIncinerator = Waste(16, 16, R);
        private static readonly CampusDefinition CompactRecycling = Waste(16, 16, L);

        internal static bool TryLayout(in BuildingEntity building, out CampusDefinition layout)
        {
            if (building.Model == BuildingModel.RailStation && !building.FreightStation)
            {
                layout = null;
                return false;
            }
            if (!TryLayout(building.Model, out layout)) return false;
            if (building.Width >= layout.WidthM && building.Depth >= layout.DepthM) return true;
            // Preserve existing campus slots in saves authored before the metric utility lots.
            layout = building.Model switch
            {
                BuildingModel.LargeWaterPump or BuildingModel.WastewaterWorks => CompactWaterWorks,
                BuildingModel.Landfill => CompactLandfill,
                BuildingModel.Incinerator => CompactIncinerator,
                BuildingModel.RecyclingCentre => CompactRecycling,
                _ => layout
            };
            return true;
        }

        internal static Vec2 GatePoint(in Obb2D footprint, CampusGate gate) =>
            footprint.Center + footprint.Axis.PerpLeft * footprint.HalfDepth +
            footprint.Axis * ((int)gate * footprint.HalfWidth * .65f);

        internal static Obb2D Yard(in BuildingEntity building)
        {
            var box = building.Footprint;
            if (building.Model == BuildingModel.CargoPort)
                return new Obb2D(box.Center + box.Axis.PerpLeft * (box.HalfDepth - 6), box.HalfWidth, 6, box.Cos, box.Sin);
            if (!building.FreightStation) return box;
            return new Obb2D(box.Center + box.Axis.PerpLeft * (box.HalfDepth - 6), 8, 6, box.Cos, box.Sin);
        }

        private static readonly Dictionary<BuildingModel, CampusDefinition> AnnexLayouts = new Dictionary<BuildingModel, CampusDefinition>
        {
            [BuildingModel.Preschool] = School(BuildingModel.Preschool),
            [BuildingModel.PrimarySchool] = School(BuildingModel.PrimarySchool),
            [BuildingModel.HighSchool] = School(BuildingModel.HighSchool),
            [BuildingModel.University] = School(BuildingModel.University),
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
            var size = BuildingCatalog.Footprint(model);
            int w = size.Width * 8, d = size.Depth * 8;
            int depth = BuildingRules.SchoolWing(model).Length * 4;
            return new CampusDefinition(w, d, M, 0, 0, 0, CampusRoof.None,
                Sides(w, d, 4, depth, BuildingExtensionKind.SchoolWing));
        }

        private static CampusDefinition WaterWorks(BuildingModel model)
        {
            var size = BuildingCatalog.Footprint(model);
            int w = size.Width * (int)ZoneStripSystem.ZoneUnit, d = size.Depth * (int)ZoneStripSystem.ZoneUnit;
            return WaterWorks(w, d);
        }

        private static CampusDefinition WaterWorks(int w, int d) =>
            new CampusDefinition(w, d, M, 0, 0, 0, CampusRoof.None,
                new[] { Side("P", w, d, 4, 4, BuildingExtensionKind.PumpModule) });

        internal static int CapacityBonusPercent(BuildingExtensionKind kind) => kind switch
        {
            BuildingExtensionKind.ProcessingHall or BuildingExtensionKind.Silo => 25,
            BuildingExtensionKind.FactoryAnnex or BuildingExtensionKind.LogisticsYard => 30,
            BuildingExtensionKind.ParkingTowerAnnex or BuildingExtensionKind.RetailAnnex => 25,
            BuildingExtensionKind.ResidentialTowerAnnex => 35,
            BuildingExtensionKind.EcoTreatmentWing => 40,
            _ => 0
        };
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
            _ => 600
        };

        internal static bool AddsVehicles(BuildingExtensionKind kind) => kind is BuildingExtensionKind.Garage
            or BuildingExtensionKind.BusShed or BuildingExtensionKind.TractorGarage or BuildingExtensionKind.GarbageGarage
            or BuildingExtensionKind.ProcessingHall;

        private static CampusDefinition Small(int w, int d, CampusGate gate, int vehicles) =>
            new CampusDefinition(w, d, gate, vehicles, vehicles + 1, 0, CampusRoof.ExtraVehicle, Array.Empty<CampusSlot>());

        private static CampusDefinition Service(int w, int d, CampusGate gate, int vehicles)
        {
            int bonus = vehicles == 6 ? 3 : 2;
            return new CampusDefinition(w, d, gate, vehicles, vehicles + 2 * bonus, bonus, CampusRoof.Helipad,
                Sides(w, d, vehicles == 6 ? 12 : 8, 12, Garage));
        }

        // Freight dimensions describe the road yard. The platform or quay retains its own connection geometry.
        private static CampusDefinition FreightYard() => new CampusDefinition(16, 12, M, 2, 8, 3, CampusRoof.None, new[] {
            Side("T", 16, 12, 12, 12, BuildingExtensionKind.ContainerYard),
            Side("P", 16, 12, 12, 12, BuildingExtensionKind.ContainerYard),
            new CampusSlot("S", 12, 12, -14, -12, BuildingExtensionKind.ContainerYard),
            Side("T2", 40, 12, 8, 12, BuildingExtensionKind.TractorGarage),
            Side("P2", 40, 12, 8, 12, BuildingExtensionKind.TractorGarage) });

        private static CampusDefinition CargoPortYard() => new CampusDefinition(128, 12, M, 2, 8, 3, CampusRoof.None, new[] {
            Side("T", 128, 12, 12, 12, BuildingExtensionKind.ContainerYard),
            Side("P", 128, 12, 12, 12, BuildingExtensionKind.ContainerYard),
            new CampusSlot("S", 12, 12, -70, -12, BuildingExtensionKind.ContainerYard),
            Side("T2", 152, 12, 8, 12, BuildingExtensionKind.TractorGarage),
            Side("P2", 152, 12, 8, 12, BuildingExtensionKind.TractorGarage) });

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
