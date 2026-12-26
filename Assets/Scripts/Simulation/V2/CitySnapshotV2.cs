using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using static XCity.V2.CitySnapshotV2;

namespace XCity.V2
{
    [Serializable]
    public struct SavedId
    {
        public int Index;
        public ushort Generation;
        internal EntityId Value => Generation == 0 ? default : Index >= 0 && Index < 1048576
            ? new EntityId(Index, Generation) : throw new ArgumentException("Invalid entity index.");
        public SavedId(EntityId id) => (Index, Generation) = (id.Index, id.Generation);
    }

    [Serializable]
    public struct SavedPoint
    {
        public float X, Y, Z;
        internal Vec3 Value => new Vec3(X, Y, Z);
        internal SavedPoint(Vec3 p) => (X, Y, Z) = (Quantize(p.X), Quantize(p.Y), Quantize(p.Z));
        internal SavedPoint(Vec2 p) => (X, Y, Z) = (Quantize(p.X), 0, Quantize(p.Z));
    }

    // An emergency unit out of its station; its vehicle respawns at Position on load and carries on.
    [Serializable]
    public struct SavedEmergencyUnit
    {
        public SavedId Station, Incident, Target, Origin;
        public byte Service, Phase;
        public float Timer, Waited, SecondEngineRetry, RoadsideOffset;
        public SavedPoint Position, Forward;
        public bool Resolved, Leaving, Patrolling;
        public bool ManagedIncident, ArrestReservation, CarryingDetainee, CarryingPatient;
        public SavedId LastPatrolEdge;
    }

    [Serializable]
    public struct SavedMap
    {
        public MapStyle Style;
        public int Seed;
        public bool CoastalProfiles, WideBeaches;
        public int GeneratorVersion;
        internal SavedMap(MapSpec map) => (Style, Seed, CoastalProfiles, WideBeaches, GeneratorVersion) =
            (map.Style, map.Seed, map.CoastalProfiles, map.WideBeaches, map.GeneratorVersion);
        internal MapSpec Value => new MapSpec(Style, Seed, CoastalProfiles, WideBeaches, GeneratorVersion);
    }

    [Serializable]
    public struct SavedFootprint
    {
        public SavedPoint Center;
        public float HalfWidth, HalfDepth, Cos, Sin;
        internal SavedFootprint(Obb2D box) => (Center, HalfWidth, HalfDepth, Cos, Sin) =
            (new SavedPoint(box.Center), Quantize(box.HalfWidth), Quantize(box.HalfDepth), Quantize(box.Cos, 7), Quantize(box.Sin, 7));
        internal Obb2D Value => new Obb2D(new Vec2(Center.X, Center.Z), HalfWidth, HalfDepth, Cos, Sin);
    }

    [Serializable]
    public struct SavedSpline
    {
        public SavedPoint P0, P1, P2, P3;
        internal CubicBezier3D Value => new CubicBezier3D(P0.Value, P1.Value, P2.Value, P3.Value);
        internal SavedSpline(CubicBezier3D curve) => (P0, P1, P2, P3) =
            (new SavedPoint(curve.P0), new SavedPoint(curve.P1), new SavedPoint(curve.P2), new SavedPoint(curve.P3));
    }

    [Serializable]
    public struct SavedRoadNode
    {
        public SavedId Id;
        public SavedPoint Position;
        public bool HasTrafficLight, IsMapGate;
        internal SavedRoadNode(RoadNode v)
        {
            Id = new SavedId(v.Id);
            Position = new SavedPoint(v.Position);
            HasTrafficLight = v.HasTrafficLight;
            IsMapGate = v.IsMapGate;
        }
        internal RoadNode Value => new RoadNode
        {
            Id = Id.Value,
            Position = Position.Value,
            HasTrafficLight = HasTrafficLight,
            IsMapGate = IsMapGate,
        };
    }

    [Serializable]
    public struct SavedRoadEdge
    {
        public SavedId Id, StartNode, EndNode;
        public SavedSpline Curve;
        public float Length;
        public RoadKind Kind;
        public RoadElevationMode Elevation;
        public byte LaneFlags;
        public RoadEditFlags EditFlags;
        public RoadBridgeStyle BridgeStyle;
        public float BridgeFrom, BridgeTo, BridgeSpanLength;
        internal SavedRoadEdge(RoadEdge v)
        {
            Id = new SavedId(v.Id);
            StartNode = new SavedId(v.StartNode);
            EndNode = new SavedId(v.EndNode);
            Curve = new SavedSpline(v.Curve);
            Length = Quantize(Curve.Value.Length);
            Kind = v.Kind;
            Elevation = v.Elevation;
            LaneFlags = v.LaneFlags;
            EditFlags = v.EditFlags;
            BridgeStyle = v.Bridge.Style;
            BridgeFrom = v.Bridge.From;
            BridgeTo = v.Bridge.To;
            BridgeSpanLength = v.Bridge.SpanLength;
        }
        internal RoadEdge Value => new RoadEdge
        {
            Id = Id.Value,
            StartNode = StartNode.Value,
            EndNode = EndNode.Value,
            Curve = Curve.Value,
            Length = Length,
            Kind = Kind,
            Elevation = Elevation,
            LaneFlags = LaneFlags,
            EditFlags = EditFlags,
            Bridge = Elevation == RoadElevationMode.Bridge
                ? RoadBridgeDesign.Restore(BridgeStyle, BridgeFrom, BridgeTo, BridgeSpanLength) : default,
        };
    }

    [Serializable]
    public struct SavedRoadAccess
    {
        public SavedId EdgeId;
        public float Distance;
        public sbyte Side;
        public SavedPoint RoadPoint, OutwardNormal;
        internal SavedRoadAccess(RoadAccessPoint v)
        {
            EdgeId = new SavedId(v.EdgeId);
            Distance = Quantize(v.Distance);
            Side = v.Side;
            RoadPoint = new SavedPoint(v.RoadPoint);
            OutwardNormal = new SavedPoint(v.OutwardNormal);
        }
        internal RoadAccessPoint Value => new RoadAccessPoint
        {
            EdgeId = EdgeId.Value,
            Distance = Distance,
            Side = Side,
            RoadPoint = RoadPoint.Value,
            OutwardNormal = OutwardNormal.Value,
        };
    }

    [Serializable]
    public struct SavedBuildingEntity
    {
        public SavedId Id, OwnerParcel, DistrictId, ParentBuildingId;
        public CellType Type;
        public BuildingModel Model;
        public SavedPoint Position;
        public float YawRadians, Width, Depth, Height;
        public sbyte RailPlatformOffset;
        public SavedId UpgradeStop;
        public byte Level, Style, UtilityOutput, EducationLevel, HousingStress;
        public byte RuleLotWidth, RuleLotDepth;
        public Density Density;
        public SavedRoadAccess Access;
        public SavedFootprint Footprint;
        public bool HasUtilityModule, RoofUpgraded, FreightStation, Abandoned;
        public byte AbandonmentCounter;
        public BuildingUpgradeFlags UpgradeFlags;
        public BuildingExtensionKind ExtensionKind;
        public string SlotName;
        public bool Collapsed, ActiveCrime;
        public byte CollapseCleanupDays, IllnessKindMask, IllnessTickProgress, HealthPenaltyTicks, CrimeRisk, CrimeLossTicks;
        public ushort MildIllnessCount, SevereIllnessCount, DetainedCount;
        public float FireRemaining, FireWorkRemaining, FireSpreadRemaining, SevereWaitRemaining, CrimeWaitRemaining;
        public byte HealthPenaltyLevel;
        public ushort ResidentCount;
        public byte ResidentHappiness;
        public ushort PendingDeceased;
        public ushort BuriedCount;
        public ushort DailyProcessed;
        public byte DeceasedWaitTicks;
        public sbyte AgeShift;
        public SavedPoint[] CustomPolygon;
        internal SavedBuildingEntity(BuildingEntity v)
        {
            Id = new SavedId(v.Id);
            OwnerParcel = new SavedId(v.OwnerParcel);
            DistrictId = new SavedId(v.DistrictId);
            ParentBuildingId = new SavedId(v.ParentBuildingId);
            Type = v.Type;
            Model = v.Model;
            Position = new SavedPoint(v.Position);
            YawRadians = Quantize(v.YawRadians, 4);
            Width = Quantize(v.Width);
            Depth = Quantize(v.Depth);
            Height = Quantize(v.Height);
            Level = v.Level;
            Style = v.Style;
            UtilityOutput = v.UtilityOutput;
            EducationLevel = v.EducationLevel;
            HousingStress = v.HousingStress;
            RuleLotWidth = v.RuleLotWidth;
            RuleLotDepth = v.RuleLotDepth;
            Density = v.Density;
            Access = new SavedRoadAccess(v.Access);
            Footprint = new SavedFootprint(v.Footprint);
            FreightStation = v.FreightStation;
            RailPlatformOffset = v.RailPlatformOffset;
            UpgradeStop = new SavedId(v.UpgradeStop);
            RoofUpgraded = v.RoofUpgraded;
            Abandoned = v.Abandoned;
            AbandonmentCounter = v.AbandonmentCounter;
            UpgradeFlags = v.UpgradeFlags;
            SlotName = v.SlotName ?? "";
            ExtensionKind = v.ExtensionKind;
            HasUtilityModule = v.HasUtilityModule;
            Collapsed = v.Collapsed;
            ActiveCrime = v.ActiveCrime;
            CollapseCleanupDays = v.CollapseCleanupDays;
            IllnessKindMask = v.IllnessKindMask;
            IllnessTickProgress = v.IllnessTickProgress;
            HealthPenaltyTicks = v.HealthPenaltyTicks;
            CrimeRisk = v.CrimeRisk;
            CrimeLossTicks = v.CrimeLossTicks;
            MildIllnessCount = v.MildIllnessCount;
            SevereIllnessCount = v.SevereIllnessCount;
            DetainedCount = v.DetainedCount;
            FireRemaining = v.FireRemaining;
            FireWorkRemaining = v.FireWorkRemaining;
            FireSpreadRemaining = v.FireSpreadRemaining;
            SevereWaitRemaining = v.SevereWaitRemaining;
            CrimeWaitRemaining = v.CrimeWaitRemaining;
            HealthPenaltyLevel = v.HealthPenaltyLevel;
            ResidentCount = v.ResidentCount;
            ResidentHappiness = 0;
            PendingDeceased = v.PendingDeceased;
            BuriedCount = v.BuriedCount;
            DailyProcessed = v.DailyProcessed;
            DeceasedWaitTicks = v.DeceasedWaitTicks;
            AgeShift = v.AgeShift;
            CustomPolygon = CitySnapshotV2.SavePoints(v.CustomPolygon);
        }
        internal BuildingEntity Value => new BuildingEntity
        {
            Id = Id.Value,
            OwnerParcel = OwnerParcel.Value,
            DistrictId = DistrictId.Value,
            ParentBuildingId = ParentBuildingId.Value,
            Type = Type,
            Model = Model,
            Position = Position.Value,
            YawRadians = YawRadians,
            Width = Width,
            Depth = Depth,
            Height = Height,
            Level = Level,
            Style = Style,
            UtilityOutput = UtilityOutput,
            EducationLevel = EducationLevel,
            HousingStress = HousingStress,
            RuleLotWidth = RuleLotWidth,
            RuleLotDepth = RuleLotDepth,
            Density = Density,
            Access = Access.Value,
            Footprint = Footprint.Value,
            FreightStation = FreightStation,
            RailPlatformOffset = (sbyte)Math.Clamp((int)RailPlatformOffset, -65, 65),
            UpgradeStop = UpgradeStop.Value,
            RoofUpgraded = RoofUpgraded,
            Abandoned = Abandoned,
            AbandonmentCounter = AbandonmentCounter,
            UpgradeFlags = UpgradeFlags,
            ExtensionKind = ExtensionKind,
            SlotName = SlotName,
            HasUtilityModule = HasUtilityModule,
            Collapsed = Collapsed,
            ActiveCrime = ActiveCrime,
            CollapseCleanupDays = CollapseCleanupDays,
            IllnessKindMask = IllnessKindMask,
            IllnessTickProgress = IllnessTickProgress,
            HealthPenaltyTicks = HealthPenaltyTicks,
            CrimeRisk = CrimeRisk,
            CrimeLossTicks = CrimeLossTicks,
            MildIllnessCount = MildIllnessCount,
            SevereIllnessCount = SevereIllnessCount,
            DetainedCount = DetainedCount,
            FireRemaining = FireRemaining,
            FireWorkRemaining = FireWorkRemaining,
            FireSpreadRemaining = FireSpreadRemaining,
            SevereWaitRemaining = SevereWaitRemaining,
            CrimeWaitRemaining = CrimeWaitRemaining,
            HealthPenaltyLevel = HealthPenaltyLevel,
            ResidentCount = Collapsed ? (ushort)0 : ResidentCount,
            PendingDeceased = PendingDeceased,
            BuriedCount = BuriedCount,
            DailyProcessed = DailyProcessed,
            DeceasedWaitTicks = DeceasedWaitTicks,
            AgeShift = AgeShift,
            CustomPolygon = CitySnapshotV2.ReadPoints(CustomPolygon),
        };
    }

    [Serializable]
    public struct SavedDistrictPolygon
    {
        public SavedId Id;
        public string Name;
        public byte ColorIndex;
        public uint PolicyFlags;
        public DistrictSpecialization Specialization;
        public SavedPoint[] Vertices;
        internal SavedDistrictPolygon(DistrictPolygon v)
        {
            Id = new SavedId(v.Id);
            Name = v.Name;
            ColorIndex = v.ColorIndex;
            PolicyFlags = v.PolicyFlags;
            Specialization = v.Specialization;
            Vertices = CitySnapshotV2.SavePoints(v.Vertices);
        }
        internal DistrictPolygon Value => new DistrictPolygon
        {
            Id = Id.Value,
            Name = Name,
            ColorIndex = ColorIndex,
            PolicyFlags = PolicyFlags,
            Specialization = Specialization,
            Vertices = CitySnapshotV2.ReadPoints(Vertices),
        };
    }

    [Serializable]
    public struct SavedZoneStripSlot
    {
        public SavedId Id, EdgeId, OccupyingBuilding;
        public sbyte Side;
        public ushort Col;
        public byte Row;
        public ZoneCategory Category;
        public ZoneDensity Density;
        internal SavedZoneStripSlot(ZoneSlot v)
        {
            Id = new SavedId(v.Id);
            EdgeId = new SavedId(v.EdgeId);
            OccupyingBuilding = new SavedId(v.OccupyingBuilding);
            Side = v.Side;
            Col = v.Col;
            Row = v.Row;
            Category = v.Category;
            Density = v.Density;
        }
        internal ZoneSlot Value => new ZoneSlot
        {
            Id = Id.Value,
            EdgeId = EdgeId.Value,
            OccupyingBuilding = OccupyingBuilding.Value,
            Side = Side,
            Col = Col,
            Row = Row,
            Category = Category,
            Density = Density,
        };
    }

    [Serializable]
    public struct SavedParcel
    {
        public SavedId Id, EdgeId;
        public sbyte Side;
        public ushort StartCol;
        public byte WidthCols, DepthRows;
        public SavedFootprint Footprint;
        public float FrontageDistance, YawRadians;
        public ZoneCategory Category;
        public ZoneDensity Density;
        public SavedId[] SlotIds;
        internal SavedParcel(ZoneParcel v)
        {
            Id = new SavedId(v.Id);
            EdgeId = new SavedId(v.EdgeId);
            Side = v.Side;
            StartCol = v.StartCol;
            WidthCols = v.WidthCols;
            DepthRows = v.DepthRows;
            Footprint = new SavedFootprint(v.Footprint);
            FrontageDistance = Quantize(v.FrontageDistance);
            YawRadians = Quantize(v.YawRadians, 4);
            Category = v.Category;
            Density = v.Density;
            SlotIds = Array.ConvertAll(v.SlotIds, id => new SavedId(id));
        }
        internal ZoneParcel Value => new ZoneParcel
        {
            Id = Id.Value,
            EdgeId = EdgeId.Value,
            Side = Side,
            StartCol = StartCol,
            WidthCols = WidthCols,
            DepthRows = DepthRows,
            Footprint = Footprint.Value,
            FrontageDistance = FrontageDistance,
            YawRadians = YawRadians,
            Category = Category,
            Density = Density,
            SlotIds = Array.ConvertAll(SlotIds ?? Array.Empty<SavedId>(), id => id.Value),
        };
    }

    [Serializable]
    public struct SavedRailNode
    {
        public SavedId Id;
        public SavedPoint Position;
        public bool IsUnderground;
        internal SavedRailNode(RailNode v)
        {
            Id = new SavedId(v.Id);
            Position = new SavedPoint(v.Position);
            IsUnderground = v.IsUnderground;
        }
        internal RailNode Value => new RailNode
        {
            Id = Id.Value,
            Position = Position.Value,
            IsUnderground = IsUnderground,
        };
    }

    [Serializable]
    public struct SavedRailEdge
    {
        public SavedId Id, Start, End;
        public SavedSpline Curve;
        public bool IsDoubleTrack;
        public bool IsUnderground;
        internal SavedRailEdge(RailEdge v)
        {
            Id = new SavedId(v.Id);
            Start = new SavedId(v.Start);
            End = new SavedId(v.End);
            Curve = new SavedSpline(v.Curve);
            IsDoubleTrack = v.IsDoubleTrack;
            IsUnderground = v.IsUnderground;
        }
        internal RailEdge Value => new RailEdge
        {
            Id = Id.Value,
            Start = Start.Value,
            End = End.Value,
            Curve = Curve.Value,
            IsDoubleTrack = IsDoubleTrack,
            IsUnderground = IsUnderground,
        };
    }

    [Serializable]
    public struct SavedBusStop
    {
        public SavedId Id, EdgeId;
        public float Distance;
        public sbyte Side;
    }

    [Serializable]
    public struct SavedTransitRoute
    {
        public SavedId Id;
        public string Name;
        public int Mode;
        public SavedId[] Stops;
        public int ColorIndex;
        public int TargetVehicles;
        public bool IsLoop;
        public int TicketPrice;
        public bool HasCustomTicketPrice;
        [NonSerialized] public int LastRidership;
        [NonSerialized] public int LastRevenue;
    }

    [Serializable]
    public struct SavedTrainConsist
    {
        public SavedId Id;
        public RailStockId Locomotive;
        public RailStockId[] Cars;
        public SavedId RouteId;
    }

    [Serializable]
    public struct SavedPolicy
    {
        public int Rate;
    }

    [Serializable]
    public struct HeightDeltaRecord
    {
        public int Index;
        public float Height;
    }

    [Serializable]
    public struct SavedBudget
    {
        public int ResidentialTax, CommercialTax, IndustrialTax, Roads, Power, Education, Health, Police, Fire, Garbage, Other, Admin, Loan, WaterAndSewage, BusFares, BusOperations, CargoExportIncome, FarmIncome, TradeImportCost, MetroFares, MetroOperations, RailFares, RailOperations, FerryFares, FerryOperations, AirportRevenue, FreightRailOperations, CargoPortUpkeep, AirportUpkeep, Policies, TaxIncentiveLoss, TourismIncome;
        public int PowerFeeIncome, WaterFeeIncome, UtilityExportIncome, GovernmentSubsidy, ParkingIncome;
        internal SavedBudget(BudgetReport v)
        {
            ResidentialTax = v.ResidentialTax;
            CommercialTax = v.CommercialTax;
            IndustrialTax = v.IndustrialTax;
            Roads = v.Roads;
            Power = v.Power;
            Education = v.Education;
            Health = v.Health;
            Police = v.Police;
            Fire = v.Fire;
            Garbage = v.Garbage;
            Other = v.Other;
            Admin = v.Admin;
            Loan = v.Loan;
            WaterAndSewage = v.WaterAndSewage;
            BusFares = v.BusFares;
            BusOperations = v.BusOperations;
            CargoExportIncome = v.CargoExportIncome;
            FarmIncome = v.FarmIncome;
            TradeImportCost = v.TradeImportCost;
            MetroFares = v.MetroFares;
            MetroOperations = v.MetroOperations;
            RailFares = v.RailFares;
            RailOperations = v.RailOperations;
            FerryFares = v.FerryFares;
            FerryOperations = v.FerryOperations;
            AirportRevenue = v.AirportRevenue;
            FreightRailOperations = v.FreightRailOperations;
            CargoPortUpkeep = v.CargoPortUpkeep;
            AirportUpkeep = v.AirportUpkeep;
            Policies = v.Policies;
            TaxIncentiveLoss = v.TaxIncentiveLoss;
            TourismIncome = v.TourismIncome;
            PowerFeeIncome = v.PowerFeeIncome;
            WaterFeeIncome = v.WaterFeeIncome;
            UtilityExportIncome = v.UtilityExportIncome;
            GovernmentSubsidy = v.GovernmentSubsidy;
            ParkingIncome = v.ParkingIncome;
        }
        internal BudgetReport Value => new BudgetReport
        {
            ResidentialTax = ResidentialTax,
            CommercialTax = CommercialTax,
            IndustrialTax = IndustrialTax,
            Roads = Roads,
            Power = Power,
            Education = Education,
            Health = Health,
            Police = Police,
            Fire = Fire,
            Garbage = Garbage,
            Other = Other,
            Admin = Admin,
            Loan = Loan,
            WaterAndSewage = WaterAndSewage,
            BusFares = BusFares,
            BusOperations = BusOperations,
            CargoExportIncome = CargoExportIncome,
            FarmIncome = FarmIncome,
            TradeImportCost = TradeImportCost,
            MetroFares = MetroFares,
            MetroOperations = MetroOperations,
            RailFares = RailFares,
            RailOperations = RailOperations,
            FerryFares = FerryFares,
            FerryOperations = FerryOperations,
            AirportRevenue = AirportRevenue,
            FreightRailOperations = FreightRailOperations,
            CargoPortUpkeep = CargoPortUpkeep,
            AirportUpkeep = AirportUpkeep,
            Policies = Policies,
            TaxIncentiveLoss = TaxIncentiveLoss,
            TourismIncome = TourismIncome,
            PowerFeeIncome = PowerFeeIncome,
            WaterFeeIncome = WaterFeeIncome,
            UtilityExportIncome = UtilityExportIncome,
            GovernmentSubsidy = GovernmentSubsidy,
            ParkingIncome = ParkingIncome,
        };
    }

    [Serializable]
    public struct SavedSupplyChain
    {
        public int RawProduced, GoodsProduced, GoodsDemand, ExportedUnits, ImportedUnits;
        public int ExportRevenue, ImportCost, NetTradeBalance, SelfSufficiencyPercent;
        public int FarmExportRevenue, GoodsExportRevenue;
        public bool HasPortOrRailTradeHub;
        public bool HasAirTradeHub;
        public int AirFreightBonus;
        public long CumulativeExportRevenue, CumulativeImportCost;
        internal SavedSupplyChain(SupplyChainReport v, long cumulativeExportRevenue, long cumulativeImportCost)
        {
            RawProduced = v.RawProduced;
            GoodsProduced = v.GoodsProduced;
            GoodsDemand = v.GoodsDemand;
            ExportedUnits = v.ExportedUnits;
            ImportedUnits = v.ImportedUnits;
            ExportRevenue = v.ExportRevenue;
            ImportCost = v.ImportCost;
            NetTradeBalance = v.NetTradeBalance;
            SelfSufficiencyPercent = v.SelfSufficiencyPercent;
            FarmExportRevenue = v.FarmExportRevenue;
            GoodsExportRevenue = v.GoodsExportRevenue;
            HasPortOrRailTradeHub = v.HasPortOrRailTradeHub;
            HasAirTradeHub = v.HasAirTradeHub;
            AirFreightBonus = v.AirFreightBonus;
            CumulativeExportRevenue = cumulativeExportRevenue;
            CumulativeImportCost = cumulativeImportCost;
        }
        internal SupplyChainReport Value => new SupplyChainReport(
            RawProduced, GoodsProduced, GoodsDemand, ExportedUnits, ImportedUnits,
            ExportRevenue, ImportCost, NetTradeBalance, SelfSufficiencyPercent,
            HasPortOrRailTradeHub, FarmExportRevenue, GoodsExportRevenue,
            hasAirTradeHub: HasAirTradeHub, airFreightBonus: AirFreightBonus);
    }

    [Serializable]
    public struct SavedCityStatistics
    {
        public int Population, Children, Workers, Seniors, EducatedResidents, Happiness, ResidentialDemand, CommercialDemand, IndustrialDemand;
        public int TodayBirths, TodayDeaths, YesterdayBirths, YesterdayDeaths;
        public int UniversityResidents, OfficeDemand, OfficeJobs, TodayArrivals, YesterdayArrivals;
        public int TouristAttractiveness, DailyTourists;
        public SavedBudget Budget;
        public SavedSupplyChain SupplyChain;
    }

    [Serializable]
    public struct SavedGameClock
    {
        public float TickRemainder;
        public int Speed;
    }

    [Serializable]
    public struct SavedTransitSubsidy
    {
        public SavedId District;
        public int Amount;
    }

    [Serializable]
    public struct SavedDistrictMigration
    {
        public SavedId District;
        public int Arrived, Displaced, Road, Power, Water, Sewage, Jobs, Happiness, LowDemand;

        internal SavedDistrictMigration(EntityId district, MigrationCounts counts)
        {
            District = new SavedId(district);
            (Arrived, Displaced, Road, Power, Water, Sewage, Jobs, Happiness, LowDemand) =
                (counts.arrived, counts.displaced, counts.road, counts.power, counts.water, counts.sewage,
                    counts.jobs, counts.happiness, counts.lowDemand);
        }

        internal MigrationCounts Counts => new MigrationCounts
        {
            arrived = Arrived, displaced = Displaced, road = Road, power = Power, water = Water,
            sewage = Sewage, jobs = Jobs, happiness = Happiness, lowDemand = LowDemand
        };
    }

    [Serializable]
    public struct SavedCamera
    {
        public bool Valid;
        public SavedPoint Target;
        public float Yaw, Pitch, Distance;

        public bool IsFinite =>
            float.IsFinite(Target.X) && float.IsFinite(Target.Y) && float.IsFinite(Target.Z) &&
            float.IsFinite(Yaw) && float.IsFinite(Pitch) && float.IsFinite(Distance);

        public static SavedCamera Create(Vec3 target, float yaw, float pitch, float distance)
        {
            if (!float.IsFinite(target.X) || !float.IsFinite(target.Y) || !float.IsFinite(target.Z) ||
                !float.IsFinite(yaw) || !float.IsFinite(pitch) || !float.IsFinite(distance))
                return default;
            return new SavedCamera
            {
                Valid = true,
                Target = new SavedPoint(target),
                Yaw = Quantize(yaw),
                Pitch = Quantize(pitch),
                Distance = Quantize(distance),
            };
        }

        internal SavedCamera Sanitize() =>
            Valid && IsFinite ? Create(Target.Value, Yaw, Pitch, Distance) : default;
    }

    public sealed class RestoredCityV2
    {
        public CityEconomyV2 Economy { get; }
        public MapSpec Map { get; }
        public RoadNetworkV2 Roads => Buildings.Roads;
        public BuildingManagerV2 Buildings => Economy.Buildings;
        public ZoneStripSystem Zones => Buildings.Zones;
        public DistrictManagerV2 Districts => Economy.Districts;
        public ContinuousHeightmap Terrain => Buildings.Terrain;
        public RailNetworkV2 Rails { get; }
        public LaneGraph Lanes { get; }
        public TransitSystemV2 Transit { get; }
        public SavedBusStop[] BusStops => Transit.StopArray();
        public SavedTransitRoute[] TransitRoutes => Transit.RouteArray();
        public SavedTrainConsist[] TrainConsists => Transit.ConsistArray();
        public SavedGameClock Clock { get; set; }
        public SavedCamera Camera;
        public SavedTimelapseConfig Timelapse;
        // Units read from the save until the world's dispatcher takes them; while it runs, it answers for them.
        public SavedEmergencyUnit[] EmergencyUnits { get; set; } = Array.Empty<SavedEmergencyUnit>();
        internal Func<SavedEmergencyUnit[]> CaptureEmergencyUnits { get; set; }
        public SavedPropChunk[] PropChunks { get; set; } = Array.Empty<SavedPropChunk>();
        internal Func<SavedPropChunk[]> CapturePropChunks { get; set; }
        public SavedStandaloneQuay[] StandaloneQuays { get; set; } = Array.Empty<SavedStandaloneQuay>();
        internal Func<SavedStandaloneQuay[]> CaptureStandaloneQuays { get; set; }

        internal RestoredCityV2(CityEconomyV2 economy, MapSpec map, RailNetworkV2 rails,
            SavedBusStop[] stops, SavedTransitRoute[] routes, SavedGameClock clock, SavedYard[] yards = null,
            SavedTrainConsist[] consists = null)
        {
            Economy = economy;
            Map = map;
            Rails = rails;
            Buildings.BindStationRails(this);
            Transit = new TransitSystemV2(stops, routes, yards, consists) { Buildings = Buildings };
            Economy.Transit = Transit;
            Economy.Fields.RefreshLand(Buildings, Transit);
            Clock = clock;
            Lanes = new LaneGraph();
            Lanes.Build(Roads, Terrain);
            var ids = new List<EntityId>();
            Buildings.CopyIds(ids);
            foreach (var id in ids) StationChanged(id);
            Rails.TrackAdded += bounds =>
            {
                Buildings.QueryBuildings(bounds, ids);
                foreach (var id in ids) StationChanged(id);
            };
            Buildings.BuildingChanged += StationChanged;
            Buildings.BuildingMoved += RefreshMovedStation;
            Buildings.PlacementUndone += id =>
            {
                if (!_stationNodes.TryGetValue(id, out var node)) return;
                _ownedSplits.TryGetValue(id, out var splits);
                StationChanged(id);
                if (splits != null)
                    for (int i = splits.Count - 1; i >= 0; i--) Rails.UndoPlatformSplit(splits[i]);
            };
        }

        private readonly List<EntityId> _platformNodes = new List<EntityId>();
        private readonly Dictionary<EntityId, EntityId> _stationNodes = new Dictionary<EntityId, EntityId>();

        private readonly Dictionary<EntityId, EntityId> _alternateNodes = new Dictionary<EntityId, EntityId>();
        private readonly Dictionary<EntityId, List<EntityId>> _ownedSplits = new Dictionary<EntityId, List<EntityId>>();
        private readonly List<EntityId> _platformTracks = new List<EntityId>();
        private EntityId SplitTrack(EntityId station, RailEdge edge, float parameter)
        {
            var node = Rails.SplitPlatform(edge, parameter);
            if (!_ownedSplits.TryGetValue(station, out var splits)) _ownedSplits.Add(station, splits = new List<EntityId>(2));
            splits.Add(node);
            return node;
        }

        private Func<bool> _restoreRemovedTrains;
        internal bool RemoveStation(EntityId id, out Func<bool> undo) => RemoveStation(id, out undo, out _);

        internal bool RemoveStation(EntityId id, out Func<bool> undo, out Func<bool> redo)
        {
            undo = redo = null;
            Func<bool> restoreStation = null, restoreTrains = null, removeStation = null;
            if (!Remove()) return false;
            undo = () =>
            {
                if (!restoreStation()) return false;
                if (restoreTrains == null || restoreTrains()) return true;
                removeStation();
                return false;
            };
            redo = Remove;
            return true;

            bool Remove()
            {
                _restoreRemovedTrains = null;
                if (!Buildings.TryRemoveBuilding(id, out restoreStation, out removeStation)) return false;
                restoreTrains = _restoreRemovedTrains;
                _restoreRemovedTrains = null;
                return true;
            }
        }

        private void RefreshMovedStation(EntityId station)
        {
            if (_stationNodes.Remove(station, out var node))
                ClearSignalBoundary(node);
            if (_alternateNodes.Remove(station, out var alternate))
                ClearSignalBoundary(alternate);
            // Existing platform splits remain usable by trains already en route.
            StationChanged(station);
        }

        private void StationChanged(EntityId station)
        {
            if (Buildings.TryGet(station, out var building))
            {
                if (BuildingRules.IsRailStation(building.Model))
                {
                    var primary = PlatformNode(station);
                    Rails.SetPlatformSignalBoundary(primary, true);
                    Rails.SetPlatformSignalBoundary(AlternatePlatform(station, primary), true);
                }
                else if (building.Model == BuildingModel.MetroStation)
                {
                    if (_stationNodes.TryGetValue(station, out var existing) &&
                        Rails.TryGetNode(existing, out var existingNode) && !existingNode.IsUnderground)
                    {
                        _stationNodes.Remove(station);
                    }
                    PlatformNode(station);
                }
            }
            else if (_stationNodes.TryGetValue(station, out var node))
            {
                _restoreRemovedTrains = Rails.RemoveStationTrains(node);
                _stationNodes.Remove(station);
                _alternateNodes.Remove(station, out var alternate);
                ClearSignalBoundary(node);
                ClearSignalBoundary(alternate);
                _ownedSplits.Remove(station);
            }
        }

        private void ClearSignalBoundary(EntityId node)
        {
            if (!node.IsValid || _alternateNodes.ContainsValue(node)) return;
            foreach (var binding in _stationNodes)
                if (binding.Value == node && Buildings.TryGet(binding.Key, out var building) &&
                    BuildingRules.IsRailStation(building.Model)) return;
            Rails.SetPlatformSignalBoundary(node, false);
        }

        public EntityId StationNode(EntityId station) => PlatformNode(station);

        internal bool TryGetRailPlatformNodes(EntityId station, out RailNode primary, out RailNode alternate)
        {
            primary = alternate = default;
            if (!_stationNodes.TryGetValue(station, out var id) || !Rails.TryGetNode(id, out primary)) return false;
            if (_alternateNodes.TryGetValue(station, out id)) Rails.TryGetNode(id, out alternate);
            return true;
        }

        public bool TryBuildRailRouteWithIntermediates(IReadOnlyList<EntityId> pickedStations, TransitModeV2 mode,
            List<SavedId> resolvedStops, List<Vec3> previewPoints, out RailRoutePlanIssue issue)
            => Transit.TryBuildRailRouteWithIntermediates(Rails, StationNode, pickedStations, mode, resolvedStops, previewPoints, out issue);

        private EntityId PlatformNode(EntityId station)
        {
            if (!Buildings.TryGet(station, out var b) ||
                !BuildingRules.IsRailStation(b.Model) && b.Model != BuildingModel.MetroStation && b.Model != BuildingModel.CargoPort) return default;
            if (_stationNodes.TryGetValue(station, out var bound) && Rails.TryGetNode(bound, out _)) return bound;
            var box = Obb2D.FromAngle(b.Footprint.Center, b.Footprint.HalfWidth + 4, b.Footprint.HalfDepth + 4, -b.YawRadians);
            float reuseRadius = Math.Max(b.Footprint.HalfWidth, b.Footprint.HalfDepth);
            EntityId best = default;
            if (b.Model == BuildingModel.LargeRailStation && b.UpgradeStop.IsValid &&
                Rails.TryGetNode(b.UpgradeStop, out var stop) && !stop.IsUnderground &&
                box.ContainsPoint(new Vec2(stop.Position.X, stop.Position.Z)) &&
                Math.Abs(stop.Position.Y - b.Position.Y) <= 4f)
                best = stop.Id;
            if (b.Model == BuildingModel.MetroStation)
                best = FindPlatformNodeOnLayer(station, b, box, reuseRadius, underground: true);
            if (!best.IsValid)
                best = FindPlatformNodeOnLayer(station, b, box, reuseRadius, underground: false);
            if (best.IsValid)
            {
                _stationNodes[station] = best;
                if (BuildingRules.IsRailStation(b.Model)) Rails.SetPlatformSignalBoundary(best, true);
            }
            return best;
        }

        private EntityId FindPlatformNodeOnLayer(EntityId station, BuildingEntity b, Obb2D box, float reuseRadius, bool underground)
        {
            float targetY = underground ? b.Position.Y + RailNetworkV2.UndergroundDepthMeters : b.Position.Y;
            float maxDeltaY = underground ? 6f : 4f;
            Rails.CopyNodeIds(_platformNodes);
            EntityId best = default;
            float nearest = float.PositiveInfinity;
            foreach (var id in _platformNodes)
            {
                Rails.TryGetNode(id, out var n);
                if (n.IsUnderground != underground) continue;
                var point = new Vec2(n.Position.X, n.Position.Z);
                float d = Vec2.DistanceSq(point, box.Center);
                if (!box.ContainsPoint(point) || d >= nearest || Math.Abs(n.Position.Y - targetY) > maxDeltaY) continue;
                best = id; nearest = d;
            }
            if (!best.IsValid || nearest >= reuseRadius * reuseRadius)
            {
                RailEdge candidate = default;
                float split = 0;
                Rails.QueryRails(box.GetBounds(), _platformTracks);
                foreach (var edgeId in _platformTracks)
                {
                    Rails.TryGetEdge(edgeId, out var edge);
                    if (edge.IsUnderground != underground) continue;
                    edge.Curve.ClosestPoint(box.Center, out float t, out float d);
                    var point = edge.Curve.Evaluate(t);
                    if (t <= .0001f || t >= .9999f || d >= nearest ||
                        !box.ContainsPoint(new Vec2(point.X, point.Z)) || Math.Abs(point.Y - targetY) > maxDeltaY) continue;
                    nearest = d;
                    split = t;
                    candidate = edge;
                }
                if (candidate.Id.IsValid) best = SplitTrack(station, candidate, split);
            }
            return best;
        }
        private EntityId AlternatePlatform(EntityId station, EntityId primary)
        {
            if (!primary.IsValid || !Buildings.TryGet(station, out var building) || !Rails.TryGetNode(primary, out var main)) return primary;
            if (_alternateNodes.TryGetValue(station, out var bound) && Rails.TryGetNode(bound, out _)) return bound;
            var box = building.Footprint;
            RailEdge candidate = default;
            float parameter = 0, nearest = float.PositiveInfinity;
            EntityId existing = default;
            Rails.QueryRails(box.GetBounds(), _platformTracks);
            foreach (var id in _platformTracks)
            {
                Rails.TryGetEdge(id, out var edge);
                if (edge.IsUnderground != main.IsUnderground || edge.Start == primary || edge.End == primary) continue;
                edge.Curve.ClosestPoint(box.Center, out float t, out float distance);
                var point = edge.Curve.Evaluate(t);
                if (distance >= nearest || !box.ContainsPoint(new Vec2(point.X, point.Z)) ||
                    Math.Abs(point.Y - main.Position.Y) > 4) continue;
                nearest = distance;
                candidate = edge;
                parameter = t;
                float limit = Math.Max(box.HalfWidth, box.HalfDepth);
                existing = Vec3.DistanceSq(point, edge.Curve.P0) < limit * limit ? edge.Start :
                    Vec3.DistanceSq(point, edge.Curve.P3) < limit * limit ? edge.End : default;
            }
            var alternate = existing.IsValid ? existing : candidate.Id.IsValid ? SplitTrack(station, candidate, parameter) : primary;
            if (alternate != primary) _alternateNodes[station] = alternate;
            Rails.BindPlatform(primary, alternate);
            return alternate;
        }

        public static RestoredCityV2 Create(MapSpec map, int budget = CityBuildRules.StartingMoney, bool sandbox = false)
        {
            var terrain = ContinuousHeightmap.FromMapSpec(map);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, budget, zones, districts, sandbox);
            StarterHighwayV2.TryInstall(map, terrain, roads, buildings, zones, null);
            zones.SyncWithRoadNetwork();
            return new RestoredCityV2(new CityEconomyV2(buildings, residentSeed: unchecked((uint)map.Seed)), map, new RailNetworkV2(terrain.WorldSize),
                Array.Empty<SavedBusStop>(), Array.Empty<SavedTransitRoute>(), new SavedGameClock { Speed = 1 });
        }
    }

    [Serializable]
    public sealed class CitySnapshotV2
    {
        public const int MinSupportedFormat = 3;
        public const int ResidentFormat = 5;
        public const int CurrentFormat = ResidentFormat;
        public int FormatVersion = CurrentFormat;
        public int BuildingScaleVersion;
        // Missing on older V2 saves. Heights remain relative to the generator that created the city.
        public int TerrainRevision;
        public SavedMap Map;
        public int HeightResolution, StartingCash, Money;
        public float HeightSpacing;
        public bool GeneratedTerrain, Sandbox;
        public uint RandomState;
        public long TickCount, OperatingResult, CapitalSpending;
        public SavedId IncidentAirStation, IncidentAirTarget;
        public float IncidentAirSeconds, IncidentDispatchClock;
        public byte IncidentAirService;
        public bool IncidentAirReturning, IncidentAirDetaining;
        public int IncidentSpreadSerial, IncidentPatrolPick;
        public float IncidentPatrolClock, IncidentIndustryEmploymentShare;
        public SavedGameClock GameClock;
        public SavedCityStatistics Statistics;
        public ForestStockRecord[] ForestStock = Array.Empty<ForestStockRecord>();
        public int WoodCredit;
        public SavedId[] WoodReceivers = Array.Empty<SavedId>();
        public HeightDeltaRecord[] HeightDeltas = Array.Empty<HeightDeltaRecord>();
        public WaterSourceV2[] WaterSources = Array.Empty<WaterSourceV2>();
        public SavedRoadNode[] RoadNodes = Array.Empty<SavedRoadNode>();
        public SavedRoadEdge[] RoadEdges = Array.Empty<SavedRoadEdge>();
        public SavedZoneStripSlot[] ZoneSlots = Array.Empty<SavedZoneStripSlot>();
        public SavedParcel[] Parcels = Array.Empty<SavedParcel>();
        public SavedBuildingEntity[] Buildings = Array.Empty<SavedBuildingEntity>();
        public SavedPopulationV2 ResidentPopulation;
        public SavedResidentAssignmentV2[] ResidentAssignments;
        public SavedDistrictPolygon[] Districts = Array.Empty<SavedDistrictPolygon>();
        public SavedRailNode[] RailNodes = Array.Empty<SavedRailNode>();
        public SavedRailEdge[] RailEdges = Array.Empty<SavedRailEdge>();
        public SavedBusStop[] BusStops = Array.Empty<SavedBusStop>();
        public SavedTransitRoute[] TransitRoutes = Array.Empty<SavedTransitRoute>();
        public SavedTrainConsist[] TrainConsists = Array.Empty<SavedTrainConsist>();
        public SavedPolicy[] Policies = Array.Empty<SavedPolicy>();
        public SavedYard[] Yards = Array.Empty<SavedYard>();
        // Added in Step 14 D. Older FormatVersion 2 saves load with no loan and default service funding.
        public int LoanBalance;
        // A missing or zero peak falls back to the saved population.
        public int PeakPopulation, TicksInDebt;
        // The flag distinguishes an expressly free service from a missing setting in older V2 saves.
        public bool UtilityFeesConfigured;
        public int PowerFeePercent, WaterFeePercent, PendingParkingIncome;
        public int PendingRailFares;
        public SavedTransitSubsidy[] PendingTransitSubsidies = Array.Empty<SavedTransitSubsidy>();
        public SavedDistrictMigration[] TodayMigration = Array.Empty<SavedDistrictMigration>();
        public SavedDistrictMigration[] YesterdayMigration = Array.Empty<SavedDistrictMigration>();
        public bool HasPreviousMigrationDay;
        public long DayTrafficFlowSum;
        public int DayTrafficFlowTicks;
        public int[] ServiceFunding = Array.Empty<int>();
        public int[] ServiceFundingNight = Array.Empty<int>();
        public SavedUtilityLine[] UtilityLines = Array.Empty<SavedUtilityLine>();
        // Added with the closed fleets; saves without it load with every unit at home.
        public SavedEmergencyUnit[] EmergencyUnits = Array.Empty<SavedEmergencyUnit>();
        // Added for camera persistence; older saves deserialize with Camera.Valid == false.
        public SavedCamera Camera;
        // Added for Phase 2A city milestones; older saves deserialize with 0 and initialize silently from population.
        public int HighestMilestoneReached;
        // Added in Phase 2C; older saves deserialize with no active bank loans and empty 30-day history.
        public CityLoanV2[] BankLoans = Array.Empty<CityLoanV2>();
        public DailyHistorySampleV2[] DailyHistory = Array.Empty<DailyHistorySampleV2>();
        public ResidentTrendSampleV2[] ResidentTrends = Array.Empty<ResidentTrendSampleV2>();
        public ResidentTrendSampleV2[] ResidentFlowsToday = Array.Empty<ResidentTrendSampleV2>();
        // Added in Wave 2; older saves deserialize with empty arrays.
        public SavedLaneTurnMask[] LaneTurnMasks = Array.Empty<SavedLaneTurnMask>();
        public SavedJunctionSignalConfig[] JunctionSignalConfigs = Array.Empty<SavedJunctionSignalConfig>();
        public SavedPropChunk[] PropChunks = Array.Empty<SavedPropChunk>();
        public SavedStandaloneQuay[] StandaloneQuays = Array.Empty<SavedStandaloneQuay>();
        // Added in Wave 3; older saves deserialize with 0 (GlobalPolicies = None, UnlockedTileMask = legacy auto-unlock).
        public int GlobalPolicies;
        public uint UnlockedTileMask;
        public SavedCityEvent CityEvent;
        // Added in Wave 5A; older saves deserialize with Kind = 0 (ScenarioKindV2.None).
        public SavedScenarioState Scenario;
        // Added in Wave 5B; older saves deserialize with Timelapse.HasData == false.
        public SavedTimelapseConfig Timelapse;
        // Added in Wave 5C; older saves & demo city deserialize with DisastersEnabled = false and default CityDisaster.
        public bool DisastersEnabled;
        public SavedCityDisaster CityDisaster;

        internal static SavedPoint[] SavePoints(Vec2[] points) => points == null
            ? Array.Empty<SavedPoint>() : Array.ConvertAll(points, p => new SavedPoint(p));
        internal static Vec2[] ReadPoints(SavedPoint[] points) => points == null || points.Length == 0
            ? null : Array.ConvertAll(points, p => new Vec2(p.X, p.Z));

        // World distances are stored in metres. Unit axes retain extra precision for large footprints.
        internal static float Quantize(float value, int digits = 3)
        {
            float rounded = (float)Math.Round(value, digits, MidpointRounding.ToEven);
            return rounded == 0 ? 0 : rounded;
        }

        public static CitySnapshotV2 Capture(RestoredCityV2 city)
        {
            var snapshot = Capture(city.Economy, city.Map, city.Rails, city.Clock, city.BusStops, city.TransitRoutes, city.Transit.YardArray(), city.Transit.ConsistArray());
            snapshot.EmergencyUnits = city.CaptureEmergencyUnits?.Invoke() ?? city.EmergencyUnits;
            snapshot.PropChunks = city.CapturePropChunks?.Invoke() ?? city.PropChunks ?? Array.Empty<SavedPropChunk>();
            snapshot.StandaloneQuays = city.CaptureStandaloneQuays?.Invoke() ?? city.StandaloneQuays ?? Array.Empty<SavedStandaloneQuay>();
            snapshot.Camera = city.Camera.Sanitize();
            snapshot.Timelapse = city.Timelapse.Sanitize();
            return snapshot;
        }

        public static CitySnapshotV2 Capture(CityEconomyV2 economy, MapSpec map, RailNetworkV2 rails = null,
            SavedGameClock clock = default, SavedBusStop[] stops = null, SavedTransitRoute[] routes = null, SavedYard[] yards = null,
            SavedTrainConsist[] consists = null)
        {
            clock.TickRemainder = Quantize(clock.TickRemainder, 6);
            economy.SyncResidentialBuildings(syncPatients: true);
            var buildings = economy.Buildings;
            var roads = buildings.Roads;
            var zones = buildings.Zones;
            zones.SyncWithRoadNetwork();
            var ids = new List<EntityId>();
            var deltas = new List<HeightEdit>();
            buildings.Terrain.ExtractHeightDeltas(deltas);
            // An edit that rounds back to its base height would vanish on reload; drop it now so saves round-trip.
            deltas.RemoveAll(e => Quantize(e.NewHeight) == e.OldHeight);
            bool feesConfigured = economy.PowerFeePercent != CityEconomyV2.DefaultUtilityFeePercent ||
                economy.WaterFeePercent != CityEconomyV2.DefaultUtilityFeePercent;
            var snapshot = new CitySnapshotV2
            {
                BuildingScaleVersion = 1,
                ResidentPopulation = economy.Residents.Capture(),
                ResidentAssignments = economy.Assignments.Capture(),
                TerrainRevision = buildings.Terrain.TerrainRevision,
                Map = new SavedMap(map), HeightResolution = buildings.Terrain.VertexResolution,
                HeightSpacing = Quantize(buildings.Terrain.VertexSpacing), GeneratedTerrain = buildings.Terrain.UsesMapGenerator, TickCount = economy.TickCount, Money = economy.Money, Sandbox = economy.Sandbox,
                RandomState = economy.RandomState, GameClock = clock, StartingCash = economy.StartingCash,
                OperatingResult = economy.CumulativeOperatingResult, CapitalSpending = economy.CumulativeCapex,
                ForestStock = buildings.Terrain.Resources?.CaptureForest() ?? Array.Empty<ForestStockRecord>(),
                WoodCredit = buildings.Terrain.Resources?.WoodCredit ?? 0,
                WoodReceivers = buildings.Terrain.Resources?.CaptureWoodReceivers() ?? Array.Empty<SavedId>(),
                HeightDeltas = deltas.ConvertAll(e => new HeightDeltaRecord { Index = e.VertexIndex, Height = Quantize(e.NewHeight) }).ToArray(),
                WaterSources = buildings.Terrain.WaterSources.Count == 0 ? Array.Empty<WaterSourceV2>() : new List<WaterSourceV2>(buildings.Terrain.WaterSources).ToArray(),
                Policies = Array.ConvertAll(economy.CaptureTaxRates(), rate => new SavedPolicy { Rate = rate }),
                BusStops = stops == null ? Array.Empty<SavedBusStop>() : (SavedBusStop[])stops.Clone(),
                TransitRoutes = routes == null ? Array.Empty<SavedTransitRoute>() : Array.ConvertAll(routes, CopyRoute),
                TrainConsists = consists == null ? Array.Empty<SavedTrainConsist>() : Array.ConvertAll(consists, CopyConsist),
                Yards = yards == null ? Array.Empty<SavedYard>() : (SavedYard[])yards.Clone(),
                UtilityLines = economy.Utilities.CaptureLines(),
                PeakPopulation = economy.PeakPopulation > economy.Population ? economy.PeakPopulation : 0,
                HighestMilestoneReached = economy.HighestMilestoneReached > CityMilestoneV2.TierForPopulation(economy.Population) ? economy.HighestMilestoneReached : 0,
                GlobalPolicies = (int)economy.GlobalPolicies,
                UnlockedTileMask = economy.UnlockedTileMask,
                CityEvent = economy.Events.Capture(),
                Scenario = economy.Scenario.Capture(),
                DisastersEnabled = economy.Disasters.Enabled,
                CityDisaster = economy.Disasters.Capture(),
                TicksInDebt = economy.TicksInDebt, LoanBalance = economy.LegacyLoanBalance, ServiceFunding = economy.CaptureFunding(),
                UtilityFeesConfigured = feesConfigured,
                PowerFeePercent = feesConfigured ? economy.PowerFeePercent : 0,
                WaterFeePercent = feesConfigured ? economy.WaterFeePercent : 0,
                PendingParkingIncome = economy.PendingParkingIncome,
                ServiceFundingNight = economy.CaptureNightFunding(),
                BankLoans = economy.CaptureBankLoans(), DailyHistory = economy.DailyHistory.Capture(),
                ResidentTrends = economy.ResidentStatistics.CaptureHistory(),
                ResidentFlowsToday = economy.ResidentStatistics.CaptureToday(),
                Statistics = new SavedCityStatistics
                {
                    Population = economy.Population, Children = economy.Children, Workers = economy.Workers, Seniors = economy.Seniors,
                    EducatedResidents = economy.EducatedResidents, Happiness = economy.Happiness, ResidentialDemand = economy.ResidentialDemand,
                    CommercialDemand = economy.CommercialDemand, IndustrialDemand = economy.IndustrialDemand,
                    UniversityResidents = economy.UniversityResidents, OfficeDemand = economy.OfficeDemand,
                    OfficeJobs = economy.OfficeJobs, TodayArrivals = economy.TodayArrivals, YesterdayArrivals = economy.YesterdayArrivals,
                    TodayBirths = economy.TodayBirths, TodayDeaths = economy.TodayDeaths,
                    YesterdayBirths = economy.YesterdayBirths, YesterdayDeaths = economy.YesterdayDeaths,
                    TouristAttractiveness = economy.TouristAttractiveness, DailyTourists = economy.DailyTourists,
                    Budget = new SavedBudget(economy.Budget),
                    SupplyChain = new SavedSupplyChain(economy.SupplyChain, economy.CumulativeExportRevenue, economy.CumulativeImportCost)
                }
            };
            for (int i = 0; i < snapshot.BusStops.Length; i++)
                snapshot.BusStops[i].Distance = Quantize(snapshot.BusStops[i].Distance);
            roads.CopyNodeIds(ids);
            snapshot.RoadNodes = ids.ConvertAll(id => { roads.TryGetNode(id, out var n); return new SavedRoadNode(n); }).ToArray();
            roads.CopyEdgeIds(ids);
            snapshot.RoadEdges = ids.ConvertAll(id => { roads.TryGetEdge(id, out var e); return new SavedRoadEdge(e); }).ToArray();
            snapshot.LaneTurnMasks = roads.CaptureLaneTurnMasks();
            snapshot.JunctionSignalConfigs = roads.CaptureJunctionSignalConfigs();
            zones.CopySlotIds(ids);
            var savedSlots = new List<SavedZoneStripSlot>();
            foreach (var id in ids)
                if (zones.TryGetSlot(id, out var slot) && (slot.Category != ZoneCategory.None || slot.OccupyingBuilding.IsValid))
                    savedSlots.Add(new SavedZoneStripSlot(slot));
            snapshot.ZoneSlots = savedSlots.ToArray();
            buildings.CopyIds(ids);
            var parcels = new List<SavedParcel>();
            economy.Incidents.Capture(snapshot);
            economy.CapturePendingEconomy(snapshot);
            snapshot.IncidentIndustryEmploymentShare = economy.IndustryEmploymentShare;
            snapshot.Buildings = ids.ConvertAll(id =>
            {
                buildings.TryGet(id, out var b);
                if (b.OwnerParcel.IsValid && zones.TryGetParcel(b.OwnerParcel, out var parcel)) parcels.Add(new SavedParcel(parcel));
                return new SavedBuildingEntity(b) { ResidentHappiness = economy.Residents.HomeHappiness(id) };
            }).ToArray();
            snapshot.Parcels = parcels.ToArray();
            if (economy.Districts != null)
            {
                economy.Districts.CopyDistrictIds(ids);
                snapshot.Districts = ids.ConvertAll(id =>
                {
                    economy.Districts.TryGetSnapshot(id, out var district);
                    district.Name ??= "";
                    return new SavedDistrictPolygon(district);
                }).ToArray();
            }
            if (rails != null)
            {
                rails.CopyNodeIds(ids);
                snapshot.RailNodes = ids.ConvertAll(id => { rails.TryGetNode(id, out var n); return new SavedRailNode(n); }).ToArray();
                snapshot.RailEdges = new SavedRailEdge[rails.Edges.Count];
                for (int i = 0; i < snapshot.RailEdges.Length; i++)
                {
                    rails.TryGetEdge(rails.Edges[i], out var edge);
                    snapshot.RailEdges[i] = new SavedRailEdge(edge);
                }
            }
            return snapshot;
        }

        private static SavedTransitRoute CopyRoute(SavedTransitRoute route)
        {
            route.Name ??= "";
            route.Stops = route.Stops == null ? Array.Empty<SavedId>() : (SavedId[])route.Stops.Clone();
            route.ColorIndex = Math.Max(0, route.ColorIndex);
            route.TargetVehicles = Math.Clamp(route.TargetVehicles, 0, TransitSystemV2.MaxTargetVehicles);
            return route;
        }

        private static SavedTrainConsist CopyConsist(SavedTrainConsist consist)
        {
            consist.Cars = consist.Cars == null ? Array.Empty<RailStockId>() : (RailStockId[])consist.Cars.Clone();
            return consist;
        }

        internal bool HasUnsupportedLot()
        {
            foreach (var b in Buildings ?? Array.Empty<SavedBuildingEntity>())
            {
                // A pump slot, a field or the bounds of a drawn park are not standalone building lots.
                if (b.Width == 4f && b.Depth == 4f && !b.ParentBuildingId.Value.IsValid &&
                    b.Type is not (CellType.BuildingPart or CellType.FarmField) && b.CustomPolygon is not { Length: > 0 })
                    return true;
            }
            return false;
        }

        public static SnapshotLoadResult Restore(CitySnapshotV2 snapshot, out RestoredCityV2 city)
        {
            city = null;
            if (snapshot == null) return SnapshotLoadResult.Invalid;
            if (snapshot.HasUnsupportedLot()) return SnapshotLoadResult.UnsupportedLot;
            if (snapshot.FormatVersion < CitySnapshotV2.MinSupportedFormat || snapshot.FormatVersion > CitySnapshotV2.CurrentFormat || snapshot.BuildingScaleVersion > 1 || snapshot.TerrainRevision > RealTerrainCatalog.Revision) return SnapshotLoadResult.Incompatible;
            if (snapshot.HeightResolution < 2 || snapshot.HeightResolution > MapGenerator.Size + 1 ||
                !float.IsFinite(snapshot.HeightSpacing) || snapshot.HeightSpacing < .25f ||
                snapshot.HeightSpacing * (snapshot.HeightResolution - 1) > MapGenerator.Size * 4f ||
                !Enum.IsDefined(typeof(MapStyle), snapshot.Map.Style)) return SnapshotLoadResult.Invalid;
            // Generated maps depend on the original generator and on the source grid geometry.
            int generator = snapshot.Map.GeneratorVersion;
            if (generator != 0 && (generator != RealTerrainCatalog.Revision ||
                snapshot.Map.Style == MapStyle.Classic || !snapshot.GeneratedTerrain))
                return SnapshotLoadResult.Incompatible;
            int revision = generator == 0 ? ContinuousHeightmap.ContinuousTerrainRevision : RealTerrainCatalog.Revision;
            if (snapshot.GeneratedTerrain && (snapshot.HeightResolution != MapGenerator.Size + 1 ||
                snapshot.HeightSpacing != 4 || snapshot.TerrainRevision != revision))
                return SnapshotLoadResult.Incompatible;
            if (!snapshot.GeneratedTerrain && snapshot.TerrainRevision == RealTerrainCatalog.Revision)
                return SnapshotLoadResult.Incompatible;
            try
            {
                MapSpec map = snapshot.Map.Value;
                var terrain = snapshot.GeneratedTerrain
                    ? ContinuousHeightmap.CreateBaseTerrain(map)
                    : new ContinuousHeightmap(snapshot.HeightResolution, snapshot.HeightSpacing);
                terrain.Resources?.RestoreForest(snapshot.ForestStock, snapshot.WoodReceivers, snapshot.TickCount, snapshot.WoodCredit);
                foreach (var delta in snapshot.HeightDeltas ?? Array.Empty<HeightDeltaRecord>())
                {
                    if ((uint)delta.Index >= terrain.VertexResolution * terrain.VertexResolution || !float.IsFinite(delta.Height))
                        return SnapshotLoadResult.Invalid;
                    terrain.SetHeight(delta.Index, delta.Height);
                }
                terrain.RebuildSand();
                if (snapshot.WaterSources != null && snapshot.WaterSources.Length > 0)
                    terrain.SetWaterSources(snapshot.WaterSources);
                var roads = new RoadNetworkV2(terrain.WorldSize);
                foreach (var n in snapshot.RoadNodes ?? Array.Empty<SavedRoadNode>()) roads.RestoreNode(n.Value);
                foreach (var e in snapshot.RoadEdges ?? Array.Empty<SavedRoadEdge>())
                {
                    var edge = e.Value;
                    edge.Length = edge.Curve.Length;
                    roads.RestoreEdge(edge);
                }
                roads.RestoreLaneTurnMasks(snapshot.LaneTurnMasks);
                roads.RestoreJunctionSignalConfigs(snapshot.JunctionSignalConfigs);
                var districts = new DistrictManagerV2(terrain.WorldSize);
                var districtIndices = new HashSet<int>();
                foreach (var saved in snapshot.Districts ?? Array.Empty<SavedDistrictPolygon>())
                {
                    var district = saved.Value;
                    if (!districtIndices.Add(district.Id.Index)) return SnapshotLoadResult.Invalid;
                    districts.RestoreAt(district);
                }
                var zones = new ZoneStripSystem(roads, terrain);
                zones.SyncWithRoadNetwork();
                zones.RestoreSlots(snapshot.ZoneSlots ?? Array.Empty<SavedZoneStripSlot>());
                var buildings = new BuildingManagerV2(roads, terrain, snapshot.Money, zones, districts, snapshot.Sandbox);
                foreach (var b in snapshot.Buildings ?? Array.Empty<SavedBuildingEntity>()) buildings.RestoreBuilding(b.Value);
                foreach (var saved in snapshot.Parcels ?? Array.Empty<SavedParcel>())
                {
                    var parcel = saved.Value;
                    foreach (var slotId in parcel.SlotIds)
                        if (!zones.TryGetSlot(slotId, out var slot) || !buildings.TryGet(slot.OccupyingBuilding, out var owner) ||
                            owner.OwnerParcel != parcel.Id) return SnapshotLoadResult.Invalid;
                    zones.RestoreParcel(parcel);
                }
                if (snapshot.BuildingScaleVersion == 0)
                {
                    zones.ExtendLegacyZoning();
                    foreach (var saved in snapshot.Buildings ?? Array.Empty<SavedBuildingEntity>())
                        buildings.MigrateBuildingScale(saved.Id.Value);
                }
                var rail = new RailNetworkV2(terrain.WorldSize);
                foreach (var saved in snapshot.RailNodes ?? Array.Empty<SavedRailNode>())
                    rail.RestoreNode(saved.Id.Value, saved.Position.Value, saved.IsUnderground);
                foreach (var saved in snapshot.RailEdges ?? Array.Empty<SavedRailEdge>())
                {
                    if (!saved.Id.Value.IsValid) return SnapshotLoadResult.Invalid;
                    rail.RestoreEdge(saved.Id.Value, saved.Start.Value, saved.End.Value, saved.Curve.Value, saved.IsDoubleTrack, saved.IsUnderground);
                }
                if (terrain.UsesMapGenerator && !StarterHighwayV2.HasMapGate(roads) &&
                    StarterHighwayV2.TryInstall(map, terrain, roads, buildings, zones, rail))
                    zones.SyncWithRoadNetwork();
                if (snapshot.TickCount < 0) return SnapshotLoadResult.Invalid;
                long day = XCity.GameClock.DayAt(snapshot.TickCount);
                bool hasResidents = snapshot.FormatVersion >= ResidentFormat;
                var residents = hasResidents
                    ? ResidentRegistryV2.Restore(snapshot.ResidentPopulation, day, id => buildings.TryGet(id, out var home) &&
                        home.Type == CellType.Residential && !buildings.IsRuined(in home))
                    : new ResidentRegistryV2(unchecked((uint)map.Seed));
                residents.StepAges(day, 0);
                var economy = new CityEconomyV2(buildings, districts, snapshot.RandomState, residents, hasResidents);
                if (!economy.Utilities.RestoreLines(snapshot.UtilityLines)) return SnapshotLoadResult.Invalid;
                economy.RestoreState(snapshot);
                foreach (var saved in snapshot.Buildings ?? Array.Empty<SavedBuildingEntity>())
                {
                    if (saved.Type != CellType.Residential || saved.Collapsed || !buildings.TryGet(saved.Id.Value, out var home)) continue;
                    residents.SetHomeHappiness(home.Id, hasResidents ? saved.ResidentHappiness : economy.HomeHappiness(home));
                }
                economy.Incidents.Restore(snapshot);
                city = new RestoredCityV2(economy, map, rail, snapshot.BusStops ?? Array.Empty<SavedBusStop>(),
                    Array.ConvertAll(snapshot.TransitRoutes ?? Array.Empty<SavedTransitRoute>(), CopyRoute), snapshot.GameClock,
                    snapshot.Yards ?? Array.Empty<SavedYard>(),
                    Array.ConvertAll(snapshot.TrainConsists ?? Array.Empty<SavedTrainConsist>(), CopyConsist));
                city.EmergencyUnits = snapshot.EmergencyUnits ?? Array.Empty<SavedEmergencyUnit>();
                city.PropChunks = snapshot.PropChunks ?? Array.Empty<SavedPropChunk>();
                city.StandaloneQuays = snapshot.StandaloneQuays ?? Array.Empty<SavedStandaloneQuay>();
                city.Camera = snapshot.Camera.Sanitize();
                city.Timelapse = snapshot.Timelapse.Sanitize();
                return SnapshotLoadResult.Success;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException or KeyNotFoundException or IOException or InvalidDataException)
            {
                return SnapshotLoadResult.Invalid;
            }
        }
    }

    public enum SnapshotLoadResult { Missing, Success, RecoveredBackup, Incompatible, Invalid, UnsupportedLot }

    internal sealed class CitySnapshotStoreV2
    {
        internal const int SlotCount = 3;
        [Serializable]
        internal sealed class Document
        {
            public CitySaveSummary summary;
            public CitySnapshotV2 city;
        }

        private readonly string _path;
        private readonly Func<object, string> _encode;
        private readonly Func<string, Type, object> _decode;
        private readonly int _retryDelayMilliseconds;
        internal CitySnapshotStoreV2(string path, Func<object, string> encode, Func<string, Type, object> decode,
            int retryDelayMilliseconds = 50)
        { _path = path; _encode = encode; _decode = decode; _retryDelayMilliseconds = retryDelayMilliseconds; }

        private string LegacyBackup => _path + ".legacy.bak";
        internal bool Exists => File.Exists(_path) || File.Exists(_path + ".bak") || File.Exists(LegacyBackup);

        internal CitySaveSummary ReadSummary()
        {
            return ReadHeader(_path) ?? ReadHeader(_path + ".bak") ?? ReadHeader(LegacyBackup);
        }

        private CitySaveSummary ReadHeader(string path) => ReadHeader(path, out _);

        private CitySaveSummary ReadHeader(string path, out bool keepFile)
        {
            keepFile = true;
            try
            {
                if (!File.Exists(path)) { keepFile = false; return null; }
                var doc = (Document)_decode(File.ReadAllText(path), typeof(Document));
                keepFile = doc?.city?.HasUnsupportedLot() == true;
                return doc?.summary;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or FormatException or InvalidOperationException)
            { return null; }
        }

        internal void Delete()
        {
            File.Delete(_path);
            File.Delete(_path + ".bak");
            File.Delete(LegacyBackup);
            File.Delete(_path + ".tmp");
        }

        internal SnapshotLoadResult Load(out RestoredCityV2 city)
        {
            var result = Read(_path, out city);
            if (result is SnapshotLoadResult.Success or SnapshotLoadResult.Incompatible or SnapshotLoadResult.UnsupportedLot)
                return result;
            var backup = Read(_path + ".bak", out city);
            if (backup == SnapshotLoadResult.Success) return SnapshotLoadResult.RecoveredBackup;
            if (backup == SnapshotLoadResult.UnsupportedLot) return backup;
            var legacy = Read(LegacyBackup, out city);
            if (legacy == SnapshotLoadResult.Success) return SnapshotLoadResult.RecoveredBackup;
            if (legacy == SnapshotLoadResult.UnsupportedLot) return legacy;
            return result == SnapshotLoadResult.Missing ? backup : result;
        }

        private SnapshotLoadResult Read(string path, out RestoredCityV2 city) => Read(path, out city, out _);

        private SnapshotLoadResult Read(string path, out RestoredCityV2 city, out int format, bool throwOnIoError = false)
        {
            city = null;
            format = 0;
            try
            {
                if (!File.Exists(path)) return SnapshotLoadResult.Missing;
                var document = (Document)_decode(File.ReadAllText(path), typeof(Document));
                if (document?.city?.HasUnsupportedLot() == true) return SnapshotLoadResult.UnsupportedLot;
                if (document?.summary == null) return SnapshotLoadResult.Invalid;
                if (document.summary.FormatVersion < CitySnapshotV2.MinSupportedFormat ||
                    document.summary.FormatVersion > CitySnapshotV2.CurrentFormat)
                    return SnapshotLoadResult.Incompatible;
                if (document.city == null || document.summary.FormatVersion != document.city.FormatVersion)
                    return SnapshotLoadResult.Invalid;
                format = document.city.FormatVersion;
                return CitySnapshotV2.Restore(document.city, out city);
            }
            catch (Exception ex) when ((!throwOnIoError && ex is IOException) ||
                ex is UnauthorizedAccessException or ArgumentException or FormatException or InvalidOperationException)
            { return SnapshotLoadResult.Invalid; }
        }

        internal void Write(RestoredCityV2 city, string name) => Persist(Capture(city, name));

        // Capture reads the live city, so it stays on the main thread; Persist touches only the copy and may run on a worker.
        internal Document Capture(RestoredCityV2 city, string name)
        {
            var snapshot = CitySnapshotV2.Capture(city);
            return new Document
            {
                city = snapshot,
                summary = new CitySaveSummary { FormatVersion = snapshot.FormatVersion, name = name ?? "", money = snapshot.Money,
                    population = snapshot.Statistics.Population, day = 1 + (int)XCity.GameClock.TimeAt(snapshot.TickCount, 0), savedUtcTicks = DateTime.UtcNow.Ticks }
            };
        }

        internal void Persist(Document document)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path)));
            string temporary = _path + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    var bytes = Encoding.UTF8.GetBytes(_encode(document));
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                RetryFileOperation(() =>
                {
                    if (!File.Exists(_path)) File.Move(temporary, _path);
                    else
                    {
                        var status = Read(_path, out _, out int previousFormat, throwOnIoError: true);
                        if (status == SnapshotLoadResult.UnsupportedLot)
                            throw new InvalidOperationException(UiText.UnsupportedLot);
                        bool valid = status == SnapshotLoadResult.Success;
                        // Never rotate a protected backup out when a newer, supported city is saved.
                        var header = ReadHeader(_path + ".bak", out bool keepBackup);
                        string backup = valid && !keepBackup ? _path + ".bak" : null;
                        if (!File.Exists(LegacyBackup))
                        {
                            if (valid && previousFormat < CitySnapshotV2.ResidentFormat) backup = LegacyBackup;
                            else if (!keepBackup && header is { FormatVersion: >= CitySnapshotV2.MinSupportedFormat and < CitySnapshotV2.ResidentFormat })
                                File.Copy(_path + ".bak", LegacyBackup);
                        }
                        File.Replace(temporary, _path, backup);
                    }
                });
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private void RetryFileOperation(Action operation)
        {
            const int maxRetries = 5;
            // Windows can briefly lock a save file while scanning or indexing it.
            for (int retries = 0; ; retries++)
            {
                try { operation(); return; }
                catch (IOException) when (retries < maxRetries) { Thread.Sleep(_retryDelayMilliseconds); }
            }
        }
    }
}
