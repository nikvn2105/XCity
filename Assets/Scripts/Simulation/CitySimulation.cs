using System;
using System.Collections.Generic;

namespace XCity
{
    public enum CellType
    {
        Empty,
        Road,
        Residential,
        Commercial,
        Industrial,
        PowerPlant,
        School,
        CivicService,
        BuildingPart,
        Rail,
        RailPlatform,
        FarmField,
        Sidewalk,
        RailYard,
        PortYard
    }

    public enum BuildingModel
    {
        Default,
        RowHouse,
        Villa,
        Apartment,
        Preschool,
        PrimarySchool,
        HighSchool,
        University,
        Workshop,
        Warehouse,
        Factory,
        Office,
        OfficeTower,
        Market,
        ShoppingMall,
        HighStreet,
        PoliceStation,
        Hospital,
        FireStation,
        Harbor,
        WaterPump,
        SewagePlant,
        PolicePost,
        Clinic,
        FireStationSmall,
        SmallPark,
        Plaza,
        LargePark,
        Landfill,
        Incinerator,
        GasPlant,
        BusStop,
        BotanicalGarden,
        ClockTower,
        CityTheatre,
        HistoryMuseum,
        WindPlant,
        RecyclingCentre,
        NightMarket,
        MetroStation,
        BusDepot,
        ParkingLot,
        RailStation,
        RiceFarm,
        VegetableFarm,
        FarmWarehouse,
        CargoPort,
        FerryTerminal,
        Marina,
        ProvincialPolice,
        ProvincialHospital,
        ProvincialFireStation,
        DieselPlant,
        CoalPlant,
        FusionPlant,
        LargeWaterPump,
        WastewaterWorks,
        RiceMill
    }

    public enum Density
    {
        Low,
        Medium,
        High
    }

    internal static class BuildingCatalog
    {
        public static BuildingFootprint Footprint(BuildingModel model) => model switch
        {
            BuildingModel.BusDepot or BuildingModel.ParkingLot or BuildingModel.PrimarySchool or BuildingModel.FarmWarehouse or BuildingModel.RiceMill or
                BuildingModel.PoliceStation or BuildingModel.Hospital or BuildingModel.FireStation or
                BuildingModel.CoalPlant or BuildingModel.LargeWaterPump or BuildingModel.WastewaterWorks => new BuildingFootprint(2, 2),
            BuildingModel.HighSchool or BuildingModel.FusionPlant or BuildingModel.ProvincialPolice or
                BuildingModel.ProvincialHospital or BuildingModel.ProvincialFireStation => new BuildingFootprint(3, 2),
            BuildingModel.University or BuildingModel.CargoPort => new BuildingFootprint(4, 3),
            BuildingModel.FerryTerminal => new BuildingFootprint(3, 2),
            BuildingModel.Marina => new BuildingFootprint(2, 2),
            _ => new BuildingFootprint(1, 1)
        };

        // Homes and shops only: industry lowers land value itself, so gating it would block every factory row.
        public static Density DensityOf(BuildingModel model) => model switch
        {
            BuildingModel.RowHouse or BuildingModel.HighStreet => Density.Medium,
            BuildingModel.Apartment or BuildingModel.Office or BuildingModel.OfficeTower or
                BuildingModel.ShoppingMall => Density.High,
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
                BuildingModel.Villa => (CellType.Residential, "Biệt thự", 100, 2.5f, 0),
                BuildingModel.Apartment => (CellType.Residential, "Chung cư", 130, 4.6f, 0),
                BuildingModel.Preschool => (CellType.School, "Mầm non", 350, 2.2f, 60),
                BuildingModel.PrimarySchool => (CellType.School, "Tiểu học", 700, 3.0f, 180),
                BuildingModel.HighSchool => (CellType.School, "Trung học", 1200, 4.0f, 360),
                BuildingModel.University => (CellType.School, "Đại học", 2200, 5.0f, 700),
                BuildingModel.Workshop => (CellType.Industrial, "Xưởng sản xuất", 60, 2.4f, 0),
                BuildingModel.Warehouse => (CellType.Industrial, "Kho vận", 100, 2.8f, 0),
                BuildingModel.Factory => (CellType.Industrial, "Nhà máy", 160, 3.8f, 0),
                BuildingModel.Office => (CellType.Commercial, "Văn phòng", 90, 4.2f, 0),
                BuildingModel.OfficeTower => (CellType.Commercial, "Tháp văn phòng", 200, 7.2f, 0),
                BuildingModel.Market => (CellType.Commercial, "Chợ khu phố", 60, 2.3f, 0),
                BuildingModel.NightMarket => (CellType.Commercial, UiText.NightMarket, 60, 2.3f, 0),
                BuildingModel.ShoppingMall => (CellType.Commercial, "Trung tâm thương mại", 240, 4.5f, 0),
                BuildingModel.HighStreet => (CellType.Commercial, "Phố cửa hàng", 95, 3.2f, 0),
                BuildingModel.PoliceStation => (CellType.CivicService, UiText.DistrictPoliceStation, 900, 3.6f, 0),
                BuildingModel.Hospital => (CellType.CivicService, UiText.DistrictHospital, 1800, 5.0f, 0),
                BuildingModel.FireStation => (CellType.CivicService, UiText.DistrictFireStation, 1150, 3.4f, 0),
                BuildingModel.ProvincialPolice => (CellType.CivicService, UiText.ProvincialPolice, 3150, 5.8f, 0),
                BuildingModel.ProvincialHospital => (CellType.CivicService, UiText.ProvincialHospital, 6300, 7.0f, 0),
                BuildingModel.ProvincialFireStation => (CellType.CivicService, UiText.ProvincialFireStation, 4025, 5.3f, 0),
                BuildingModel.Harbor => (CellType.CivicService, "Cảng tàu thuyền", 1450, 2.4f, 0),
                BuildingModel.CargoPort => (CellType.CivicService, UiText.CargoPort, 4600, 5.2f, 0),
                BuildingModel.FerryTerminal => (CellType.CivicService, UiText.FerryTerminal, 1650, 2.4f, 0),
                BuildingModel.Marina => (CellType.CivicService, UiText.Marina, 950, 1.8f, 0),
                BuildingModel.WaterPump => (CellType.CivicService, UiText.SmallWaterPump, 900, 2.6f, 0),
                BuildingModel.SewagePlant => (CellType.CivicService, "Xử lý nước thải", 1000, 2.2f, 0),
                BuildingModel.LargeWaterPump => (CellType.CivicService, UiText.LargeWaterPump, 4000, 3.5f, 0),
                BuildingModel.WastewaterWorks => (CellType.CivicService, UiText.WastewaterWorks, 2400, 3.2f, 0),
                BuildingModel.PolicePost => (CellType.CivicService, UiText.NeighborhoodPolicePost, 400, 2.6f, 0),
                BuildingModel.Clinic => (CellType.CivicService, UiText.NeighborhoodClinic, 700, 2.8f, 0),
                BuildingModel.FireStationSmall => (CellType.CivicService, UiText.NeighborhoodFireStation, 500, 2.8f, 0),
                _ when ParkCatalog.IsPark(model) => ParkCatalog.Building(model),
                _ when GarbageCatalog.IsFacility(model) => GarbageCatalog.Building(model),
                BuildingModel.GasPlant => (CellType.PowerPlant, "Nhà máy điện khí", CitySimulation.GasPlantCost,
                    CitySimulation.PowerPlantHeight, 0),
                BuildingModel.BusDepot => (CellType.CivicService, UiText.BusDepot, CitySimulation.BusDepotCost, 2.6f, 0),
                BuildingModel.ParkingLot => (CellType.CivicService, UiText.ParkingLot, CitySimulation.ParkingLotCost, 1.8f, 0),
                BuildingModel.BusStop => (CellType.CivicService, UiText.BusStop, CitySimulation.BusStopCost, 0.8f, 0),
                BuildingModel.MetroStation => (CellType.CivicService, UiText.MetroStation, CitySimulation.MetroStationCost, 1.25f, 0),
                BuildingModel.RiceFarm => (CellType.CivicService, UiText.RiceFarm, 450, 1.65f, 0),
                BuildingModel.VegetableFarm => (CellType.CivicService, UiText.VegetableFarm, 450, 1.65f, 0),
                BuildingModel.FarmWarehouse => (CellType.CivicService, UiText.FarmWarehouse, 900, 2.8f, 0),
                BuildingModel.RiceMill => (CellType.CivicService, UiText.RiceMill, 1200, 3.2f, 0),
                BuildingModel.RailStation => (CellType.CivicService, UiText.RailStation, CitySimulation.RailStationCost, 1.55f, 0),
                BuildingModel.WindPlant => (CellType.PowerPlant, UiText.WindPlant, 4500, CitySimulation.PowerPlantHeight, 0),
                BuildingModel.DieselPlant => (CellType.PowerPlant, UiText.DieselPlant, 700, CitySimulation.PowerPlantHeight, 0),
                BuildingModel.CoalPlant => (CellType.PowerPlant, UiText.CoalPlant, 6000, CitySimulation.PowerPlantHeight, 0),
                BuildingModel.FusionPlant => (CellType.PowerPlant, UiText.FusionPlant, 20000, CitySimulation.PowerPlantHeight, 0),
                _ => default
            };

        // Harbors dock boats; pumps draw from and treatment plants drain into the water beside them.
        public static bool NeedsShore(BuildingModel model) =>
            model == BuildingModel.Harbor || model == BuildingModel.WaterPump || model == BuildingModel.SewagePlant;

        public static bool IsPublicService(CellType type) => type == CellType.School || type == CellType.CivicService;

        public static int ServiceUpkeep(BuildingModel model) => model switch
        {
            BuildingModel.RiceFarm or BuildingModel.VegetableFarm => 6,
            BuildingModel.FarmWarehouse => 12,
            BuildingModel.RiceMill => 18,
            BuildingModel.BusDepot => CitySimulation.BusDepotUpkeep,
            BuildingModel.ParkingLot => CitySimulation.ParkingLotUpkeep,
            BuildingModel.PoliceStation => 90,
            BuildingModel.Hospital => 175,
            BuildingModel.FireStation => 120,
            BuildingModel.ProvincialPolice => 200,
            BuildingModel.ProvincialHospital => 385,
            BuildingModel.ProvincialFireStation => 265,
            BuildingModel.Harbor => 22,
            BuildingModel.CargoPort => 48,
            BuildingModel.FerryTerminal => 12,
            BuildingModel.Marina => 6,
            BuildingModel.WaterPump => 20,
            BuildingModel.SewagePlant => 25,
            BuildingModel.LargeWaterPump => 75,
            BuildingModel.WastewaterWorks => 65,
            BuildingModel.PolicePost => 16,
            BuildingModel.Clinic => 28,
            BuildingModel.FireStationSmall => 20,
            _ when ParkCatalog.IsPark(model) => ParkCatalog.Get(model).Upkeep,
            _ when GarbageCatalog.IsFacility(model) => GarbageCatalog.Get(model).Upkeep,
            _ => Get(model).Seats / 15
        };

        public static int UnlockPopulation(BuildingModel model) => model switch
        {
            BuildingModel.Apartment or BuildingModel.Office or BuildingModel.Factory or
                BuildingModel.Preschool or BuildingModel.PrimarySchool => 500,
            BuildingModel.PoliceStation or BuildingModel.HighSchool or BuildingModel.Hospital or BuildingModel.FireStation or BuildingModel.GasPlant or
                BuildingModel.Harbor or BuildingModel.CargoPort or BuildingModel.CoalPlant or BuildingModel.LargeWaterPump => 2000,
            BuildingModel.FusionPlant => 12000,
            BuildingModel.University or BuildingModel.OfficeTower or BuildingModel.ShoppingMall => 5000,
            BuildingModel.ProvincialPolice or BuildingModel.ProvincialHospital or BuildingModel.ProvincialFireStation => 8000,
            BuildingModel.WindPlant or BuildingModel.NightMarket => 3000,
            _ when ParkCatalog.IsPark(model) => ParkCatalog.Get(model).UnlockPopulation,
            _ when GarbageCatalog.IsFacility(model) => GarbageCatalog.Get(model).Unlock,
            _ => 0
        };

        public static int Residents(CityCell cell) => Residents(cell.Facts);

        internal static int Residents(BuildingFacts cell)
        {
            int residentsPerLevel = cell.Model switch
            {
                BuildingModel.Villa => 8,
                BuildingModel.Apartment => 20,
                _ => HousingRules.ResidentsPerLevel
            };
            int residents = cell.Level * residentsPerLevel;
            return cell.IsZoneLot ? BuildingRules.WithZoneLotBonus(residents * cell.LotWidth * cell.LotDepth) : residents;
        }
    }

    public enum ZoneStatus
    {
        NotZoned,
        NeedsRoad,
        NeedsPower,
        WaitingForDevelopment,
        DevelopedWithoutRoad,
        DevelopedWithoutPower,
        Developed,
        NeedsWater,
        UnderConstruction
    }

    [Serializable]
    public struct CityCell
    {
        public CellType Type;
        public BuildingModel Model;
        public int Level;
        public float Height;
        public RoadConnections BridgeAxis, OverpassAxis, AvenueOverpassMedian;
        public byte AvenueOverpassStep;
        public RoadType RoadType;
        public RoadConnections OneWayExit;
        public RoadConnections PedestrianTwin;
        public RoadConnections RailLinks;
        internal byte UtilityOutput;
        internal bool HasUtilityModule;
        internal ushort ResidentCountPlusOne;
        internal byte HousingStress, HousingServicesSeen;
        public RoadConnections RailStationFacing;
        public byte RailStationLayout;
        public RailCurveSpan RailCurve;
        public int RailStationOwner, RailYardAnchor;
        public int PortOwner, PortYardAnchor;
        public byte LotWidth, LotDepth, LotTurns;
        public int SchoolWingOrigin;
        public byte SchoolFront;
        public bool SchoolWingAlongX;
        internal bool HasSchoolWing => SchoolWingOrigin != 0;
        public byte PlannedZoneDensity, ZoneConstruction;
        internal bool IsPlannedZone => PlannedZoneDensity != 0;
        [NonSerialized] public byte Style;
        [NonSerialized] internal RoadsideStation Roadside;
        internal int LotAnchor;
        internal bool IsBuildingPart => Type is CellType.BuildingPart or CellType.FarmField;
        internal bool HasBuildingLot => LotWidth > 1 || LotDepth > 1 || Roadside.HasFrontage;
        internal BuildingFacts Facts => new BuildingFacts
        {
            Type = Type, Model = Model, Level = Level, Height = Height,
            LotWidth = LotWidth, LotDepth = LotDepth, HasFrontage = Roadside.HasFrontage,
            PlannedZoneDensity = PlannedZoneDensity, UtilityOutput = UtilityOutput,
            HasUtilityModule = HasUtilityModule, ResidentCountPlusOne = ResidentCountPlusOne
        };
        internal bool IsBridge => BridgeAxis != RoadConnections.None;
    }

    public sealed partial class CitySimulation
    {
        internal const int LegacySize = 32;
        public const int GridSize = MapGenerator.Size;
        internal const int MetersPerCell = 4;
        internal const int LegacyOffset = (GridSize - LegacySize) / 2;
        public const int RoadCost = 100;
        public const int ZoneCost = BuildingRules.ZoneCost;
        private readonly CityCell[,] _cells = new CityCell[GridSize, GridSize];
        private readonly SortedSet<int> _occupied = new SortedSet<int>();
        public const int PowerPlantCost = 1000;
        // Phase 2e power rebalance: the basic plant served 24 cells, so a 10,000-person city needed ~96 plants.
        public const int PowerPlantCapacity = BuildingRules.PowerPlantCapacity;
        public const int GasPlantCost = 6000;
        public const int GasPlantCapacity = BuildingRules.GasPlantCapacity;
        internal const int GasPlantUpkeep = BuildingRules.GasPlantUpkeep;

        public static int PowerCapacity(BuildingModel model) => BuildingRules.PowerCapacity(model);

        internal static int PowerUpkeep(BuildingModel model) => BuildingRules.PowerUpkeep(model);
        public const int ResidentsPerLevel = HousingRules.ResidentsPerLevel;
        private const int MaxResidentialLevel = 3;
        internal const int PowerPlantUpkeep = BuildingRules.PowerPlantUpkeep;
        internal const int RoadUpkeep = 2;
        internal const float PowerPlantHeight = 3.2f;
        // 11: tax rates and service funding; 12: parks; 13: garbage facilities and funding; 14: map style and seed;
        // 15: gas power plant.
        internal const int CivicServiceTierSchemaVersion = 46;
        internal const int WideAvenueCurveSchemaVersion = PlacementFacingSchemaVersion + 1;
        internal const int BudgetLedgerSchemaVersion = WideAvenueCurveSchemaVersion + 1;
        internal const int RoadsideStationSchemaVersion = SmartDiamondSchemaVersion + 1;
        internal const int CoastalProfilesSchemaVersion = RoadsideStationSchemaVersion + 1;
        internal const int WideBeachesSchemaVersion = CoastalProfilesSchemaVersion + 1;
        internal const int RoadFrontageSchemaVersion = WideBeachesSchemaVersion + 1;
        internal const int DiagonalBridgeSchemaVersion = RoadFrontageSchemaVersion + 1;
        internal const int CurrentSchemaVersion = DiagonalBridgeSchemaVersion;
        private readonly HashSet<BuildingModel> _builtLandmarks = new HashSet<BuildingModel>();

        internal bool IsLandmarkBuilt(BuildingModel model) => _builtLandmarks.Contains(model);
        public const int UtilityCapacity = BuildingRules.UtilityCapacity; // m³/h at rated output.
        // Fixed grid-sized buffers so a power refresh after every build allocates nothing.
        private readonly bool[] _powered = new bool[GridSize * GridSize];
        private readonly bool[] _watered = new bool[GridSize * GridSize];
        private readonly bool[] _sewered = new bool[GridSize * GridSize];
        private readonly int[] _roadComponent = new int[GridSize * GridSize];
        private readonly int[] _pendingRoads = new int[GridSize * GridSize];
        private readonly HashSet<int> _utilityRoads = new HashSet<int>();
        private readonly SortedSet<int> _utilityConsumers = new SortedSet<int>();
        private readonly List<int> _orderedConsumers = new List<int>();
        private int _lastUtilityHour = -1, _lastUtilityTerrain = -1;
        private Comparison<int> _compareUtilityConsumers;
        private bool _consumerOrderDirty = true;
        private readonly HashSet<int> _utilitySources = new HashSet<int>();
        private long[] _powerCapacity = new long[1];
        private long[] _waterCapacity = new long[1];
        private long[] _sewageCapacity = new long[1];
        private int _componentRoadVersion = -1;
        private Dictionary<int, (int Water, int Sewage)> _alternateUtilityNetworks;
        private bool _powerDirty = true;
        private int _unpoweredZones;
        private int _unwateredZones;
        private uint _randomState;
        internal const int MaxUndoSteps = 20;
        private const int DemolishCost = 10;
        private readonly List<UndoStep> _undoSteps = new List<UndoStep>();

        private sealed class UndoStep
        {
            internal bool RoadTypeUpgrade;
            internal int HighwayAdded, DeckAdded, RoadSegmentAdded;
            internal DiamondInterchange DiamondAdded;
            internal HighwayRamp PresetRampAdded, PresetRampRemoved;
            internal List<DiamondInterchange> DiamondsRemoved;
            internal (int Id, ElevatedHighway Deck) DeckRemoved;
            internal List<(int Id, HighwayGeometry Geometry)> HighwaysRemoved;
            internal List<(int Gate, CustomPark Previous)> CustomParks;
            internal List<SavedFarmStock> FarmStock;
            internal List<(int District, int Residents)> HousingDisplaced;
            internal long HousingDay;
            public List<(int X, int Z, CityCell Cell)> Cells;
            public List<(int X, int Z, byte Tier)> Terrain;
            public List<(int Id, RoadSegment Segment)> Segments;
            public int Spent;
            public List<int> Lights, DroppedLights;
            public bool InstalledLights;
            public List<SavedRoadEdit> RoadEdits, SignalSplits;
            public List<DistrictTile> DistrictTiles;
            public List<HomeEducationData> Education;
            public MetroRoute MetroRoute;
            public bool RemovedMetroRoute;
            public RailRoute RailRoute;
            public bool RemovedRailRoute;
            internal RailRoute RailPurchase;
            internal RailEngine PriorRailEngine;
            internal byte PriorRailWagons;
            internal bool ExtraRailPurchase;
        }

        public bool CanUndoBuild => _undoSteps.Count > 0;

        /// <summary>Cells discarded while loading because they no longer fit the current terrain.</summary>
        internal int DroppedCellsOnLoad { get; private set; }

        public int UnpoweredZones
        {
            get
            {
                RefreshPower();
                return _unpoweredZones;
            }
        }

        internal int UnwateredZones
        {
            get
            {
                RefreshPower();
                return _unwateredZones;
            }
        }

        /// <summary>The map this city is built on: the world map active when it was created or restored.</summary>
        public MapSpec Map { get; private set; } = WorldTerrain.Current;

        public CitySimulation(uint seed = 1)
        {
            Roads = new RoadGraph(GridSize, AvenueTwin);
            _randomState = seed == 0 ? 1u : seed;
            UpdateDemand(0, default, 0);
        }

        // Sandbox: money never runs out and every building is unlocked (for testing). Saved with the city.
        internal const int SandboxMoney = 99_999_999;
        public bool Sandbox { get; internal set; }
        public const int StartingMoney = 50000;
        private int _money = StartingMoney;
        private int _peakPopulation;
        public int Money { get => Sandbox ? SandboxMoney : _money; private set => _money = value; }
        public int Population { get; private set; }
        public int PeakPopulation { get => Sandbox ? int.MaxValue / 2 : _peakPopulation; private set => _peakPopulation = value; }
        public long TickCount { get; private set; }
        public int LastTaxIncome { get; private set; }
        public int LastNetIncome { get; private set; }
        public event Action<int, int> CellChanged;
        public RoadGraph Roads { get; }

        internal IEnumerable<int> OccupiedIndices => _occupied;

        internal static int CellIndex(int x, int z) => x * GridSize + z;

        internal const float MaxLotSlopeRise = 0.6f;

        internal static bool IsBuildable(int x, int z, CellType type = CellType.Road) =>
            WorldTerrain.IsLand(x, z) &&
            (type is CellType.Road or CellType.Rail or CellType.Empty || CanSupportLot(WorldTerrain.SlopeRise(x, z)));

        private static bool CanSupportLot(float rise) => rise <= MaxLotSlopeRise;

        private void TrackCell(int x, int z, CellType type, CityCell previous = default,
            bool preserveRoadEdits = false)
        {
            int index = CellIndex(x, z);
            TrackSegmentCell(index, type);
            CityCell current = _cells[x, z];
            if (previous.Roadside.HasFrontage != current.Roadside.HasFrontage)
            {
                if (current.Roadside.HasFrontage) _frontageAnchors.Add(index);
                else _frontageAnchors.Remove(index);
            }
            ForgetRemovedFoundation(index, previous);
            if (type == CellType.RailYard || previous.Type == CellType.RailYard)
            {
                TrackRailYard(index, previous, current);
                _railDirty = true;
            }
            if (type == CellType.PortYard || previous.Type == CellType.PortYard) TrackPortYard(index, previous, current);
            if (type == CellType.Empty || current.IsBuildingPart) _occupied.Remove(index);
            else _occupied.Add(index);
            TrackFarm(index, previous, current);
            TrackMarinePort(index, previous.Model, current.Model);
            if (previous.Type == CellType.Residential && (current.Type != CellType.Residential ||
                current.Model != previous.Model || current.Level == 0)) DropHomeEducation(index);
            if (previous.Model != current.Model)
            {
                if (ParkCatalog.IsLandmark(previous.Model)) _builtLandmarks.Remove(previous.Model);
                if (ParkCatalog.IsLandmark(current.Model)) _builtLandmarks.Add(current.Model);
            }
            bool serviceChanged = BuildingCatalog.IsPublicService(type) && !IsTransitStop(current.Model) ?
                _serviceCells.Add(index) : _serviceCells.Remove(index);
            _coverageServiceOrderDirty |= serviceChanged;
            TrackZoneLotCandidate(x, z, previous, current);
            TrackTransportLot(x, z, previous, current);
            TrackBusAccess(x, z, type, previous, current);
            TrackMetroAccess(type, previous, current);
            TrackRailAccess(type, previous, current);
            bool keepsLowerRoad = previous.Type == CellType.Road && type == CellType.Road &&
                !previous.IsBridge && !current.IsBridge && (previous.OverpassAxis != current.OverpassAxis ||
                    previous.AvenueOverpassStep != current.AvenueOverpassStep);
            if (previous.AvenueOverpassStep != current.AvenueOverpassStep) Roads.InvalidateAvenuePairing();
            if (previous.Type == CellType.Road && !keepsLowerRoad && !preserveRoadEdits)
            {
                DropRoadEdit(index);
                if (_signalSplits.Count != 0 && _lightAnchors.TryGetValue(index, out int anchor))
                    SetSignalSplit(anchor, 0);
            }
            TrackSignalRoad(x, z, type);
            TrackLandValueCell(x, z, previous, current);
            TrackGarbageCell(index, previous, current);
            TrackHousing(index, previous, current);
            bool consumes = UtilityCatalog.IsConsumer(current);
            bool usedPower = UtilityCatalog.IsConsumer(previous);
            int source = UtilitySource(current);
            int previousSource = UtilitySource(previous);
            if (type == CellType.Road) _utilityRoads.Add(index);
            else _utilityRoads.Remove(index);
            if (source != 0) _utilitySources.Add(index);
            else _utilitySources.Remove(index);
            bool consumersChanged = consumes ? _utilityConsumers.Add(index) : _utilityConsumers.Remove(index);
            _consumerOrderDirty |= consumersChanged || consumes && usedPower &&
                UtilityCatalog.PriorityTier(previous) != UtilityCatalog.PriorityTier(current);
            if (!consumes)
            {
                _powered[index] = _watered[index] = _sewered[index] = _dirtyWater[index] = false;
                _cellComponent[index] = 0;
            }

            if (consumes != usedPower || source != previousSource || (consumes || source != 0) &&
                (previous.Type != current.Type || previous.Model != current.Model || previous.Level != current.Level ||
                 previous.LotWidth != current.LotWidth || previous.LotDepth != current.LotDepth || previous.LotTurns != current.LotTurns ||
                 previous.HasUtilityModule != current.HasUtilityModule || previous.UtilityOutput != current.UtilityOutput))
                _powerDirty = true;
            InvalidateTraffic();
            if (previous.SchoolWingOrigin != current.SchoolWingOrigin || _coverageChangedByGrowth ||
                (previous.Model != current.Model &&
                 (ServiceCatalog.Get(previous.Model).Coverage != ServiceCoverage.None ||
                  ServiceCatalog.Get(current.Model).Coverage != ServiceCoverage.None)) ||
                (previous.Type != type && (previous.Type == CellType.Residential || type == CellType.Residential)) ||
                (type == CellType.Residential && OccupiedResidents(previous) != OccupiedResidents(current)))
                _coverageDirty = true;

            if ((type == CellType.Sidewalk) != (previous.Type == CellType.Sidewalk))
            {
                Roads.SetSidewalk(x, z, type == CellType.Sidewalk);
                _powerDirty = _coverageDirty = true;
            }
            RoadConnections axis = current.BridgeAxis;
            bool highway = type == CellType.Road && current.RoadType == RoadType.Highway;
            Roads.SetOverpassCrossing(x, z, current.IsBridge ? RoadConnections.None : current.OverpassAxis);
            Roads.SetRoad(x, z, type == CellType.Road, highway ? RoadConnections.None : axis == RoadConnections.None ? RoadConnections.All : axis,
                current.OneWayExit, type == CellType.Road && !highway && RoadCatalog.IsPaired(current.RoadType),
                type == CellType.Road && current.RoadType == RoadType.Pedestrian, highway);
            if (type == CellType.Road && previous.Type == CellType.Road && previous.RoadType != current.RoadType)
                _componentRoadVersion = -1;
        }

        public CityCell GetCell(int x, int z) => _cells[x, z];

        public ZoneStatus GetZoneStatus(int x, int z)
        {
            if (!IsInBounds(x, z)) return ZoneStatus.NotZoned;
            int anchor = BuildingAnchorIndex(x, z);
            x = anchor / GridSize;
            z = anchor % GridSize;
            CityCell cell = _cells[x, z];
            if (ParkCatalog.IsPark(cell.Model) || cell.Model == BuildingModel.Landfill || IsTransitStop(cell.Model) || IsTransportLot(cell.Model))
                return ZoneStatus.Developed;
            if (IsMarinePort(cell.Model))
                return PortRoad(GetBuildingLot(x, z)) >= 0 ? ZoneStatus.Developed : ZoneStatus.DevelopedWithoutRoad;
            if (cell.Model == BuildingModel.FarmWarehouse)
                return FarmRoad(anchor) >= 0 ? ZoneStatus.Developed : ZoneStatus.DevelopedWithoutRoad;
            if (!UsesPower(cell.Type)) return ZoneStatus.NotZoned;
            if ((IsFarm(cell.Model) ? FarmRoad(anchor) : BuildingAccessRoad(x, z)) < 0)
                return cell.Level == 0 ? ZoneStatus.NeedsRoad : ZoneStatus.DevelopedWithoutRoad;
            RefreshPower();
            if (!_powered[CellIndex(x, z)])
                return cell.Level == 0 ? ZoneStatus.NeedsPower : ZoneStatus.DevelopedWithoutPower;
            if (cell.IsPlannedZone && cell.Level == 0)
            {
                if (!_watered[CellIndex(x, z)]) return ZoneStatus.NeedsWater;
                if (cell.ZoneConstruction != 0) return ZoneStatus.UnderConstruction;
            }
            return cell.Level == 0 ? ZoneStatus.WaitingForDevelopment : ZoneStatus.Developed;
        }

        public bool TrySetCell(int x, int z, CellType type, BuildingModel model = BuildingModel.Default) =>
            TryApplyBuild(new[] { (x, z) }, type, model);

        public bool TryApplyBuild(IEnumerable<(int X, int Z)> points, CellType type, BuildingModel model = BuildingModel.Default)
        {
            if (type == CellType.Road && model == BuildingModel.Default) return TryBuildRoad(points, RoadType.Street);
            if (type == CellType.Sidewalk && model == BuildingModel.Default)
            {
                using var stroke = points.GetEnumerator();
                var tiles = new List<(int, int)>();
                while (tiles.Count <= MaxSidewalkStroke && stroke.MoveNext()) tiles.Add(stroke.Current);
                return TryBuildSidewalks(tiles);
            }
            if (IsBankrupt) return false;
            if (type == CellType.Empty && _presetRamps.Count != 0)
            {
                var selection = new List<(int X, int Z)>();
                foreach (var point in points)
                {
                    if (PresetRampAt(point.X, point.Z) != null) return TryRemovePresetRamp(point.X, point.Z);
                    selection.Add(point);
                }
                points = selection;
            }
            if (type != CellType.Empty && BuildingCatalog.UnlockPopulation(model) > PeakPopulation) return false;
            int moneyBefore = Money;
            var changed = new List<(int X, int Z, CityCell Cell)>();
            BuildingFootprint size = BuildingCatalog.Footprint(model);
            // A demolition sweep selecting a node removes its ramps and bridge as one unit.
            // Keep the highway and any pre-existing street selected under it intact.
            if (type == CellType.Empty && _diamonds.Count != 0)
            {
                var selection = new List<(int X, int Z)>();
                var nodes = new HashSet<DiamondInterchange>();
                foreach (var point in points)
                {
                    selection.Add(point);
                    var diamond = DiamondAt(point.X, point.Z);
                    if (diamond != null) nodes.Add(diamond);
                }
                if (nodes.Count > 0)
                {
                    foreach (var node in nodes) RemoveDiamond(node, AffordableDemolition(node.Tiles.Count), changed);
                    PushUndo(changed, moneyBefore - Money);
                    return true;
                }
                points = selection;
            }
            foreach (var point in points)
            {
                if (size.IsMultiTile && type != CellType.Empty)
                    TryBuildLot(point.X, point.Z, type, model, size, changed);
                else
                    TrySetCell(point.X, point.Z, type, model, changed);
            }

            if (changed.Count == 0 && _removedDiamonds == null) return false;
            PushUndo(changed, moneyBefore - Money);
            return true;
        }

        public bool TryBuildRoad(IEnumerable<(int X, int Z)> points, RoadType roadType) =>
            roadType == RoadType.Highway ? TryBuildHighwayPath(points) :
            RoadCatalog.IsPaired(roadType) ? TryBuildWideRoad(points, roadType) : TryBuildSingleWidthRoad(points, roadType);

        private bool TryBuildSingleWidthRoad(IEnumerable<(int X, int Z)> points, RoadType roadType,
            RoadConnections pedestrianAxis = RoadConnections.None, int pedestrianAnchor = 0, int? segmentCost = null)
        {
            if (IsBankrupt || roadType > RoadType.Pedestrian || segmentCost > Money) return false;
            using var path = points.GetEnumerator();
            if (!path.MoveNext()) return false;

            int moneyBefore = Money;
            var changed = new List<(int X, int Z, CityCell Cell)>();
            var point = path.Current;
            var exit = RoadConnections.None;
            while (path.MoveNext())
            {
                var next = path.Current;
                exit = RoadCatalog.ExitForStep(roadType, next.X - point.X, next.Z - point.Z, exit);
                TrySetRoadPoint();
                point = next;
            }
            TrySetRoadPoint();
            if (changed.Count == 0 && !(segmentCost > 0)) return false;
            if (segmentCost.HasValue) Money -= segmentCost.Value;
            PushUndo(changed, moneyBefore - Money);
            return true;

            void TrySetRoadPoint()
            {
                RoadConnections twin = pedestrianAxis switch
                {
                    BridgeAlongX => point.Z == pedestrianAnchor ? RoadConnections.North : RoadConnections.South,
                    BridgeAlongZ => point.X == pedestrianAnchor ? RoadConnections.East : RoadConnections.West,
                    _ => RoadConnections.None
                };
                TrySetCell(point.X, point.Z, CellType.Road, BuildingModel.Default, changed, roadType, exit, twin,
                    waiveRoadCost: segmentCost.HasValue);
            }
        }

        private void PushUndo(List<(int X, int Z, CityCell Cell)> cells, int spent,
            List<(int X, int Z, byte Tier)> terrain = null, List<int> lights = null, bool installedLights = false)
        {
            if (_undoSteps.Count == MaxUndoSteps) _undoSteps.RemoveAt(0);
            _undoSteps.Add(new UndoStep
            {
                Cells = cells, Spent = spent, Terrain = terrain, Segments = TakeDroppedSegments(),
                HighwaysRemoved = _removedHighways, DiamondsRemoved = _removedDiamonds,
                Lights = lights, InstalledLights = installedLights, DroppedLights = TakeDroppedLights(),
                RoadEdits = TakeChanges(ref _droppedRoadEdits), SignalSplits = TakeChanges(ref _droppedSignalSplits),
                Education = TakeDroppedEducation(), CustomParks = TakeCustomParkChanges(),
                FarmStock = TakeRemovedFarmStock(),
                HousingDisplaced = TakeHousingDisplacements(), HousingDay = GameClock.DayAt(TickCount)
            });
            _removedHighways = null;
            _removedDiamonds = null;
        }

        // Steps are undone newest first, so each restored cell is exactly the state that step replaced.
        // Growth from later ticks is discarded with it; the money spent on the step is refunded in full.
        public bool TryUndoBuild()
        {
            if (_undoSteps.Count == 0) return false;

            UndoStep step = _undoSteps[_undoSteps.Count - 1];
            if ((IsBankrupt && step.DistrictTiles == null) || !CanUndoRailLogistics(step) || !CanUndoPortYards(step) ||
                step.RailPurchase != null && HasRailShipments(step.RailPurchase.Id)) return false;
            _undoSteps.RemoveAt(_undoSteps.Count - 1);
            if (step.MetroRoute != null) return UndoMetroRoute(step);
            if (step.RailRoute != null) return UndoRailRoute(step);
            if (step.RailPurchase != null) return UndoRailTrain(step);
            if (step.DistrictTiles != null)
            {
                foreach (var tile in step.DistrictTiles)
                    SetDistrictTile(tile.index, tile.districtId);
                DistrictVersion++;
                return true;
            }
            if (step.Terrain != null)
            {
                foreach (var (x, z, tier) in step.Terrain) SetTerrainTier(x, z, tier);
                Money += step.Spent;
                NotifyTerrainChanged(step.Terrain);
                return true;
            }
            if (step.PresetRampAdded != null) SetPresetRamp(step.PresetRampAdded, false);
            if (step.PresetRampRemoved != null) SetPresetRamp(step.PresetRampRemoved, true);
            if (step.DiamondAdded != null) SetDiamond(step.DiamondAdded, false);
            if (step.HighwayAdded != 0) DetachHighway(step.HighwayAdded);
            if (step.RoadSegmentAdded != 0) DetachSegment(step.RoadSegmentAdded);
            if (step.DeckAdded != 0) SetElevatedHighway(step.DeckAdded, _elevatedHighways[step.DeckAdded], false);
            if (step.DeckRemoved.Deck != null) SetElevatedHighway(step.DeckRemoved.Id, step.DeckRemoved.Deck, true);
            UndoCustomParks(step.CustomParks);
            UndoHousingDisplacements(step);
            bool sidewalkUndo = false;
            for (int i = step.Cells.Count - 1; i >= 0; i--)
            {
                var entry = step.Cells[i];
                ref CityCell cell = ref _cells[entry.X, entry.Z];
                int residentDifference = OccupiedResidents(entry.Cell) - OccupiedResidents(cell);
                if (residentDifference < 0) _migrationToday[DistrictAt(entry.X, entry.Z)].displaced -= residentDifference;
                Population += residentDifference;
                CityCell previous = cell;
                cell = entry.Cell;
                TrackCell(entry.X, entry.Z, entry.Cell.Type, previous, preserveRoadEdits: step.RoadTypeUpgrade);
                sidewalkUndo |= entry.Cell.Type == CellType.Sidewalk || previous.Type == CellType.Sidewalk;
            }

            Money += step.Spent;
            if (step.RoadTypeUpgrade) RoadUpgradeVersion++;
            RestoreRemovedFarmStock(step.FarmStock);
            RestoreDroppedSegments(step.Segments);
            if (step.HighwaysRemoved != null)
                foreach (var (id, geometry) in step.HighwaysRemoved) AttachHighway(geometry, id);
            if (step.DiamondsRemoved != null)
                foreach (var diamond in step.DiamondsRemoved) SetDiamond(diamond, true);
            UndoTrafficLights(step);
            TakeDroppedLights();
            UndoRoadEdits(step);
            TakeDroppedEducation();
            if (step.Education != null)
                foreach (var education in step.Education) _homeEducation[education.index] = education.level;
            foreach (var entry in step.Cells)
            {
                if (sidewalkUndo) NotifySidewalkChange(entry.X, entry.Z);
                else CellChanged?.Invoke(entry.X, entry.Z);
            }
            return true;
        }

        // Demolition never pushes the treasury below zero, so a broke city can still clear costly buildings.
        private int AffordableDemolition(int tiles, int? budget = null) =>
            Math.Min(DemolishCost * tiles, Math.Max(0, budget ?? Money));

        // Demolition charges at most the remaining cash.
        internal bool TryQuoteCell(int x, int z, CellType type, BuildingModel model, out int cost,
            out int bridgeGroup, int? budget = null, RoadType roadType = RoadType.Street,
            RoadConnections exit = RoadConnections.None)
        {
            cost = 0;
            bridgeGroup = -1;
            if (IsBankrupt || !IsInBounds(x, z) || type < CellType.Empty || type > CellType.CivicService)
                return false;

            if (PresetRampAt(x, z) != null) return false;
            var diamond = DiamondAt(x, z);
            if (diamond != null)
            {
                if (type != CellType.Empty) return false;
                bridgeGroup = DiamondDemolitionOffset + CellIndex(diamond.Saved.x, diamond.Saved.z);
                cost = AffordableDemolition(diamond.Tiles.Count, budget);
                return true;
            }
            CityCell cell = _cells[x, z];
            if (cell.RoadType == RoadType.Highway)
            {
                if (type != CellType.Empty || !QuoteHighwayDemolition(x, z, out int highway, out int tiles)) return false;
                bridgeGroup = HighwayDemolitionOffset + highway;
                cost = AffordableDemolition(tiles, budget);
                return true;
            }
            if (roadType == RoadType.Highway || !CanBuildUnderHighway(x, z, type, model)) return false;
            if (cell.OverpassAxis != RoadConnections.None || cell.AvenueOverpassStep != 0) return false;
            if (cell.Type is CellType.Rail or CellType.Sidewalk && type != CellType.Empty) return false;
            if (cell.Type == CellType.PortYard)
            {
                int anchor = cell.PortYardAnchor - 1;
                if (type != CellType.Empty || !CanRemovePortYard(cell.PortOwner - 1, anchor)) return false;
                bridgeGroup = PortYardDemolitionOffset + anchor;
                cost = AffordableDemolition(PortYardSize * PortYardSize, budget);
                return true;
            }
            if (cell.Type == CellType.RailYard)
            {
                int anchor = cell.RailYardAnchor - 1;
                if (type != CellType.Empty || !CanRemoveRailYard(cell.RailStationOwner - 1, anchor)) return false;
                bridgeGroup = RailYardDemolitionOffset + anchor;
                cost = AffordableDemolition(4, budget);
                return true;
            }
            int station = ResolveRailStation(CellIndex(x, z));
            if (station >= 0 && _cells[station / GridSize, station % GridSize].RailStationFacing != RoadConnections.None)
            {
                if (type != CellType.Empty || HasRailYards(station)) return false;
                bridgeGroup = StationDemolitionOffset + station;
                cost = AffordableDemolition(6, budget);
                return cost >= 0;
            }
            var customPark = (cell.IsBuildingPart || ParkCatalog.IsPark(cell.Model)) ? CustomParkAt(x, z) : null;
            if (customPark != null)
            {
                if (type != CellType.Empty) return false;
                bridgeGroup = customPark.Gate;
                cost = AffordableDemolition(customPark.Tiles.Length, budget);
                return true;
            }
            if (cell.Type == CellType.FarmField || IsFarm(cell.Model))
            {
                if (type != CellType.Empty) return false;
                int selected = CellIndex(x, z);
                bridgeGroup = BuildingAnchorIndex(x, z);
                Span<int> removed = stackalloc int[MaxFarmFields + 1];
                cost = AffordableDemolition(FarmDemolitionTiles(bridgeGroup, selected, removed), budget);
                return true;
            }
            if (cell.IsBuildingPart || cell.HasBuildingLot || cell.HasSchoolWing)
            {
                if (type != CellType.Empty) return false;
                BuildingLot lot = GetBuildingLot(x, z);
                bridgeGroup = BuildingAnchorIndex(x, z);
                CityCell anchor = _cells[bridgeGroup / GridSize, bridgeGroup % GridSize];
                if (anchor.Model == BuildingModel.CargoPort && HasPortYards(bridgeGroup)) return false;
                int tiles = anchor.Roadside.HasFrontage ? anchor.LotWidth * anchor.LotDepth : lot.Width * lot.Depth;
                if (anchor.HasSchoolWing)
                {
                    BuildingLot wing = SchoolWingLot(anchor);
                    tiles = (Contains(wing, x, z) ? 0 : tiles) + wing.Width * wing.Depth;
                }
                cost = AffordableDemolition(tiles, budget);
                return true;
            }
            if (TryDiagonalBridgeSegment(x, z, out int diagonal, out _))
            {
                if (type != CellType.Empty) return false;
                bridgeGroup = CellIndex(x, z);
                cost = AffordableDemolition(BridgeWaterCellCount(diagonal), budget);
                return true;
            }
            if (cell.IsBridge)
            {
                if (type != CellType.Empty) return false;
                RoadConnections axis = cell.BridgeAxis;
                int dx = axis == BridgeAlongX ? 1 : 0;
                int dz = axis == BridgeAlongZ ? 1 : 0;
                while (IsInBounds(x - dx, z - dz) && _cells[x - dx, z - dz].BridgeAxis == axis)
                {
                    x -= dx;
                    z -= dz;
                }

                bridgeGroup = CellIndex(x, z);
                int count = 1;
                while (IsInBounds(x + dx * count, z + dz * count) &&
                    _cells[x + dx * count, z + dz * count].BridgeAxis == axis)
                    count++;
                cost = AffordableDemolition(count, budget);
                return true;
            }

            if (!IsBuildable(x, z, type) || (BuildingCatalog.NeedsShore(model) && !CanPlaceWaterfront(x, z, model))) return false;
            if (model == BuildingModel.RailStation)
            {
                if (type != CellType.CivicService || !TryQuoteRailStation(x, z, out _)) return false;
                cost = RailStationCost;
                return true;
            }
            if (IsTransitStop(model) && (cell.Type != CellType.Empty || !Roads.HasRoadAccess(x, z))) return false;
            if (IsFarm(model) && QuoteFarmHouse(x, z, model) != LotIssue.None) return false;
            var option = BuildingCatalog.Get(model);
            if (model == BuildingModel.Default ? BuildingCatalog.IsPublicService(type) : option.Cost == 0 || option.Type != type)
                return false;
            if (type != CellType.Empty && BuildingCatalog.UnlockPopulation(model) > PeakPopulation) return false;
            if (IsLandmarkBuilt(model)) return false;
            if (type == CellType.Road && (!RoadCatalog.IsValid(roadType, exit) ||
                (cell.RoadType == RoadType.Pedestrian && !RoadCatalog.IsPaired(roadType)))) return false;
            if (cell.Type == type && cell.Model == model &&
                (type != CellType.Road || (cell.RoadType == roadType && cell.OneWayExit == exit))) return false;

            cost = type switch
            {
                CellType.Road => cell.Type == CellType.Road ? RoadCatalog.UpgradeCost(cell.RoadType, roadType) : RoadCatalog.Cost(roadType),
                CellType.Empty => AffordableDemolition(1, budget),
                CellType.PowerPlant => model == BuildingModel.Default ? PowerPlantCost : option.Cost,
                _ => model == BuildingModel.Default ? ZoneCost : option.Cost
            };
            return true;
        }

        private bool TrySetCell(int x, int z, CellType type, BuildingModel model,
            List<(int X, int Z, CityCell Cell)> changed, RoadType roadType = RoadType.Street,
            RoadConnections exit = RoadConnections.None, RoadConnections pedestrianTwin = RoadConnections.None, byte style = 0,
            byte placementFacing = 0, bool waiveRoadCost = false)
        {
            if (!TryQuoteCell(x, z, type, model, out int cost, out int bridgeGroup, roadType: roadType, exit: exit)) return false;
            if (bridgeGroup >= DiamondDemolitionOffset) return RemoveDiamond(_diamonds[bridgeGroup - DiamondDemolitionOffset], cost, changed);
            if (bridgeGroup >= HighwayDemolitionOffset) return RemoveHighway(bridgeGroup - HighwayDemolitionOffset, cost, changed);
            if (bridgeGroup >= PortYardDemolitionOffset) return RemovePortYard(bridgeGroup - PortYardDemolitionOffset, cost, changed);
            if (bridgeGroup >= RailYardDemolitionOffset) return RemoveRailYard(bridgeGroup - RailYardDemolitionOffset, cost, changed);
            if (bridgeGroup >= StationDemolitionOffset) return RemoveRailStation(bridgeGroup - StationDemolitionOffset, cost, changed);
            if (bridgeGroup >= 0)
            {
                if (_cells[x, z].IsBridge || TryDiagonalBridgeSegment(x, z, out _, out _)) return RemoveBridge(x, z, changed);
                if (_customParks.TryGetValue(bridgeGroup, out var park)) return RemoveCustomPark(park, cost, changed);
                int anchorX = bridgeGroup / GridSize, anchorZ = bridgeGroup % GridSize;
                CityCell anchor = _cells[anchorX, anchorZ];
                if (IsFarm(anchor.Model)) return RemoveFarmTiles(bridgeGroup, CellIndex(x, z), cost, changed);
                RecordDisplacement(anchorX, anchorZ, anchor);
                Money -= cost;
                CityCell replacement = IsZoneLot(anchor) && !anchor.Roadside.HasFrontage ?
                    new CityCell { Type = anchor.Type, Style = anchor.Style } : default;
                if (BuildingStyleCatalog.IndustrialLotModelIndex(anchor, anchor.Style) >= 0) replacement.Style = 0;
                BuildingLot campus = GetBuildingLot(x, z);
                if (!anchor.HasSchoolWing)
                {
                    SetBuildingLot(anchorX, anchorZ, replacement, campus, changed);
                    return true;
                }
                BuildingLot wing = SchoolWingLot(anchor);
                bool onlyWing = Contains(wing, x, z);
                ClearSchoolWing(bridgeGroup, wing, onlyWing, changed);
                if (!onlyWing) SetBuildingLot(anchorX, anchorZ, replacement, campus, changed);
                NotifySchoolWing(bridgeGroup, wing);
                return true;
            }
            if (waiveRoadCost && type == CellType.Road) cost = 0;
            if (cost > 0 && Money < cost) return false;
            if (model == BuildingModel.RailStation) return PlaceRailStation(x, z, cost, changed);

            var option = BuildingCatalog.Get(model);
            ref CityCell cell = ref _cells[x, z];
            CityCell previous = cell;
            changed.Add((x, z, previous));
            RecordDisplacement(x, z, previous);
            cell = type == CellType.Road
                ? new CityCell { Type = type, RoadType = roadType, OneWayExit = exit, PedestrianTwin = pedestrianTwin }
                : MakeBuildingCell(type, model, option.Height);
            cell.Style = style;
            if (placementFacing != 0)
            {
                cell.LotWidth = cell.LotDepth = 1;
                cell.LotTurns = (byte)(placementFacing - 1);
            }
            Money -= cost;
            TrackCell(x, z, type, previous);
            if (previous.Type == CellType.Sidewalk) NotifySidewalkChange(x, z);
            else CellChanged?.Invoke(x, z);
            return true;
        }

        private static CityCell MakeBuildingCell(CellType type, BuildingModel model, float height) => type switch
        {
            CellType.PowerPlant => new CityCell { Type = type, Model = model, Level = 1, Height = PowerPlantHeight },
            CellType.School or CellType.CivicService => new CityCell { Type = type, Model = model, Level = 1, Height = height },
            _ => new CityCell { Type = type, Model = model }
        };

        public void Tick()
        {
            if (IsBankrupt) return;
            ConsiderZoneLot(TickCount + 1);
            // Apply residential growth from the previous tick before assigning school seats.
            _coverageDirty |= _coverageChangedByGrowth;
            RefreshCoverage();
            AdvanceHousing();
            RefreshCoverage();
            long day = GameClock.DayAt(TickCount);
            bool captureStatistics = day != GameClock.DayAt(TickCount + 1);
            if (captureStatistics) AdvanceEducation();
            RefreshTraffic();
            UpdateHarborManifests();
            int farmIncome = ShipFarmProduce();
            PublishFreightMissions();
            RefreshQualifiedJobs();
            RefreshGarbage();
            _garbageTickSnapshot = true;
            bool utilityDemandChanged = false;
            int population = 0;
            int elevatedMaintenance = (_elevatedTiles.Count - _starterDeckTiles) * ElevatedUpkeep;
            var budget = new BudgetReport { FarmIncome = farmIncome, Roads = elevatedMaintenance };
            // Untaxed base per zone, before the rate is applied (10% = the base amount).
            int residentialBase = 0, commercialBase = 0, industrialBase = 0;
            int commercialIncentiveBase = 0, industrialIncentiveBase = 0, recyclingUnits = 0;
            int parkingCommercialBase = 0, parkingIncentiveBase = 0;
            bool policiesOn = AnyPolicy();
            int jobs = 0;
            var business = new GrowthBusiness();
            long happiness = 0;
            if (captureStatistics) Array.Clear(_dailyDistricts, 0, _dailyDistricts.Length);
            foreach (int index in _occupied)
            {
                int x = index / GridSize;
                int z = index % GridSize;
                ref CityCell cell = ref _cells[x, z];
                int district = captureStatistics ? DistrictAt(x, z) : 0;
                ref DistrictTotals totals = ref _dailyDistricts[district];
                if (policiesOn && (PolicyAt(x, z) & CityPolicy.Recycling) != 0) recyclingUnits += GarbageUnits(cell);
                if (cell.Type == CellType.Road)
                {
                    int upkeep = (cell.RoadType == RoadType.Highway && IsStarterHighwayAt(x, z, 0)) || IsStarterDiamondBank(x, z)
                        ? 0 : RoadCatalog.Upkeep(cell.RoadType);
                    budget.Roads += upkeep;
                    if (captureStatistics)
                    {
                        totals.Roads++;
                        if (GetTrafficLoad(x, z) > JammedRoadLoad) totals.Jammed++;
                    }
                    continue;
                }

                if (cell.Type == CellType.PowerPlant)
                {
                    int powerUpkeep = UtilityCatalog.Upkeep(cell, PowerUpkeep(cell.Model));
                    budget.Power += powerUpkeep;
                    continue;
                }

                if (IsTransitStop(cell.Model) || cell.Type is CellType.Rail or CellType.RailPlatform or CellType.Sidewalk) continue;

                if (BuildingCatalog.IsPublicService(cell.Type))
                {
                    int upkeep = ParkCatalog.IsPark(cell.Model) && _customParks.TryGetValue(index, out var park)
                        ? park.Upkeep : BuildingServiceUpkeep(cell);
                    switch (ServiceOf(cell.Model))
                    {
                        case BudgetService.Education: budget.Education += upkeep; break;
                        case BudgetService.Health: budget.Health += upkeep; break;
                        case BudgetService.Police: budget.Police += upkeep; break;
                        case BudgetService.Fire: budget.Fire += upkeep; break;
                        case BudgetService.Garbage: budget.Garbage += upkeep; break;
                        default:
                            if (UtilityCatalog.Kind(cell) is UtilityKind.Water or UtilityKind.Sewage) budget.WaterAndSewage += upkeep;
                            else budget.Other += upkeep;
                            break;
                    }
                    if (cell.Model == BuildingModel.CargoPort) budget.CargoPortUpkeep += upkeep;
                    int serviceJobs = OperatingJobs(x, z, cell);
                    jobs += serviceJobs;
                    if (captureStatistics)
                    {
                        totals.Services++;
                        totals.Jobs += serviceJobs;
                    }
                    continue;
                }

                ZoneStatus status = GetZoneStatus(x, z);
                bool planned = cell.IsPlannedZone && cell.Level == 0;
                if (planned)
                {
                    status = AdvancePlannedZone(index, x, z, ref cell, status);
                    utilityDemandChanged |= cell.Level != 0;
                }
                bool operating = status == ZoneStatus.Developed || (!planned && status == ZoneStatus.WaitingForDevelopment);
                // The land-value check comes after the roll so blocked cells consume the same random numbers.
                if (!planned && status == ZoneStatus.WaitingForDevelopment && NextRandom() < DevelopmentChance(cell, IncentiveDemandBonus(x, z, cell.Type)) &&
                    !LandValueBlocksGrowth(x, z))
                {
                    CityCell previous = cell;
                    cell.Level = 1;
                    utilityDemandChanged = true;
                    _housingReportTick = -1;
                    cell.Height = cell.Model != BuildingModel.Default
                        ? BuildingCatalog.Get(cell.Model).Height : cell.Type switch
                    {
                        CellType.Residential => 2.4f + NextRandom() * 2.1f,
                        CellType.Commercial => 4f + NextRandom() * 3.5f,
                        _ => 2.2f + NextRandom() * 1.6f
                    };
                    if (cell.Type == CellType.Residential)
                    {
                        SetResidentCount(ref cell, 0);
                        _housingReportTick = -1;
                        _coverageChangedByGrowth = true;
                        _peopleDirty = true;
                    }
                    TrackZoneLotCandidate(x, z, previous, cell);
                    TrackProduceMarket(index, previous, cell);
                    if (IsOffice(cell.Model)) _officeWorkerSurplus = Math.Max(0, _officeWorkerSurplus - ServiceCatalog.Jobs(cell));
                    TrackGarbageDemand(index, cell);
                    CellChanged?.Invoke(x, z);
                }

                else if (!planned && status == ZoneStatus.Developed && cell.Type == CellType.Residential && !cell.HasBuildingLot &&
                         cell.Level < MaxResidentialLevel && CanUpgradeResidence(x, z, cell.Level) &&
                         NextRandom() < 0.12f && !LandValueBlocksGrowth(x, z))
                {
                    int residents = OccupiedResidents(cell);
                    cell.Level++;
                    utilityDemandChanged = true;
                    SetResidentCount(ref cell, residents);
                    _housingReportTick = -1;
                    cell.Height = Math.Min(cell.Height + 0.9f, 7.5f);
                    if (cell.Style != 0) cell.Style = BuildingStyleCatalog.NormalizeStyle(cell, cell.Style);
                    _coverageChangedByGrowth = true;
                    _peopleDirty = true;
                    TrackGarbageDemand(index, cell);
                    CellChanged?.Invoke(x, z);
                }

                if (cell.Type == CellType.Residential)
                {
                    int residents = OccupiedResidents(cell);
                    long satisfaction = (long)GetHappiness(x, z) * residents;
                    population += residents;
                    happiness += satisfaction;
                    if (captureStatistics)
                    {
                        totals.Population += residents;
                        totals.Happiness += satisfaction;
                    }
                }
                else if (status == ZoneStatus.Developed)
                {
                    int cellJobs = ServiceCatalog.Jobs(cell);
                    jobs += cellJobs;
                    if (captureStatistics) totals.Jobs += cellJobs;
                    CountGrowthBusiness(ref business, x, z, cell, cellJobs);
                }
                if (operating)
                {
                    // Homes and shops pay more on valuable land (100% at land value 50, 50%-150% overall).
                    if (cell.Type == CellType.Residential)
                    {
                        int taxable = ResidentialTaxBase(x, z, cell);
                        residentialBase += taxable;
                        if (captureStatistics) totals.ResidentialTax += (long)taxable * EffectiveTaxRate(TaxZone.Residential);
                    }
                    else
                    {
                        int taxable = BusinessTaxBase(x, z, cell, out int parkingBase);
                        bool incentive = (PolicyAt(x, z) & CityPolicy.TaxIncentive) != 0;
                        if (captureStatistics)
                        {
                            var zone = cell.Type == CellType.Commercial ? TaxZone.Commercial : TaxZone.Industrial;
                            int rate = incentive ? IncentiveTaxRate(zone) : EffectiveTaxRate(zone);
                            if (zone == TaxZone.Commercial)
                                totals.CommercialTax += (100L * taxable + (long)parkingBase * ParkingTaxBonus) * rate;
                            else totals.IndustrialTax += (long)taxable * rate;
                        }
                        if (incentive) parkingIncentiveBase += parkingBase;
                        else parkingCommercialBase += parkingBase;
                        if (incentive)
                        {
                            if (cell.Type == CellType.Commercial) commercialIncentiveBase += taxable;
                            else industrialIncentiveBase += taxable;
                        }
                        else if (cell.Type == CellType.Commercial) commercialBase += taxable;
                        else industrialBase += taxable;
                    }
                }
            }

            Population = population;
            _peakPopulation = Math.Max(_peakPopulation, Population);
            UpdateDemand(jobs, business, happiness, sample: true);
            budget.ResidentialTax = residentialBase * EffectiveTaxRate(TaxZone.Residential) / (2 * DefaultTaxRate);
            int commercialRate = EffectiveTaxRate(TaxZone.Commercial), incentiveRate = IncentiveTaxRate(TaxZone.Commercial);
            budget.CommercialTax = (int)(((long)commercialBase * commercialRate * 100 +
                (long)commercialIncentiveBase * incentiveRate * 100 +
                ((long)parkingCommercialBase * commercialRate + (long)parkingIncentiveBase * incentiveRate) * ParkingTaxBonus) /
                (2 * DefaultTaxRate * 100));
            budget.IndustrialTax = (industrialBase * EffectiveTaxRate(TaxZone.Industrial) +
                industrialIncentiveBase * IncentiveTaxRate(TaxZone.Industrial)) / (2 * DefaultTaxRate);
            budget.TaxIncentiveLoss =
                (int)(((100L * commercialIncentiveBase + (long)parkingIncentiveBase * ParkingTaxBonus) *
                    (commercialRate - incentiveRate) +
                    100L * industrialIncentiveBase * (EffectiveTaxRate(TaxZone.Industrial) - IncentiveTaxRate(TaxZone.Industrial))) /
                    (2 * DefaultTaxRate * 100));
            budget.Policies = recyclingUnits * RecyclingFeePer100Units / 100;
            AddBusBudget(ref budget);
            AddMetroBudget(ref budget);
            AddRailBudget(ref budget);
            AddFerryBudget(ref budget);
            RefreshIndustrialGateExports();
            budget.CargoExportIncome = IndustrialPortExports * CargoExportIncome + IndustrialGateExports * GateExportIncome;
            LastTaxIncome = budget.TaxIncome;
            int repayment = Math.Min(LoanBalance, LoanRepayment);
            budget.Loan = repayment;
            budget.Admin = AdministrationCost(population);
            LastBudget = budget;
            LoanBalance -= repayment;
            LastNetIncome = budget.Net;
            Money += LastNetIncome;
            RecordBudgetTick(budget, captureStatistics);
            RecordLogisticsTick(budget);
            TicksInDebt = Money < 0 ? TicksInDebt + 1 : 0;
            TickCount++;
            ScheduleFire();
            CompleteStatisticsTick(captureStatistics, day, budget);
            _garbageTickSnapshot = false;
            // Finish the turn with the same allocation used for the budget and growth decisions.
            _powerDirty |= utilityDemandChanged;
            _consumerOrderDirty |= utilityDemandChanged;
        }

        internal CitySnapshot CreateSnapshot()
        {
            var snapshot = new CitySnapshot
            {
                schemaVersion = CurrentSchemaVersion,
                money = Money,
                tick = TickCount,
                randomState = _randomState,
                lastTaxIncome = LastTaxIncome,
                lastNetIncome = LastNetIncome,
                loanBalance = LoanBalance,
                ticksInDebt = TicksInDebt,
                peakPopulation = _peakPopulation,
                sandbox = Sandbox,
                taxRates = (int[])_taxRates.Clone(),
                serviceFunding = (int[])_funding.Clone(),
                mapStyle = (int)Map.Style,
                mapSeed = Map.Seed,
                coastalProfiles = Map.CoastalProfiles,
                wideBeaches = Map.WideBeaches,
                cells = new CityCell[_occupied.Count],
                cellIndices = new int[_occupied.Count]
            };
            int offset = 0;
            List<SavedBuildingStyle> styles = null;
            List<SavedUtilityOutput> output = null;
            List<SavedRoadsideStation> roadside = null;
            foreach (int index in _occupied)
            {
                snapshot.cellIndices[offset] = index;
                CityCell cell = _cells[index / GridSize, index % GridSize];
                if (cell.Roadside.Exists)
                {
                    (roadside ??= new List<SavedRoadsideStation>()).Add(new SavedRoadsideStation { index = index, pose = cell.Roadside });
                    cell.Roadside = default;
                }
                if (cell.UtilityOutput != 0 || cell.HasUtilityModule)
                {
                    (output ??= new List<SavedUtilityOutput>()).Add(new SavedUtilityOutput
                        { index = index, percent = (byte)UtilityCatalog.Output(cell), module = cell.HasUtilityModule });
                    cell.UtilityOutput = 0;
                    cell.HasUtilityModule = false;
                }
                if (cell.Style != 0)
                {
                    (styles ??= new List<SavedBuildingStyle>()).Add(new SavedBuildingStyle { index = index, style = cell.Style });
                    cell.Style = 0;
                }
                cell.ResidentCountPlusOne = 0;
                cell.HousingStress = cell.HousingServicesSeen = 0;
                snapshot.cells[offset++] = cell;
            }
            snapshot.buildingStyles = styles?.ToArray();
            snapshot.utilityOutputs = output?.ToArray();
            snapshot.roadsideStations = roadside?.ToArray();
            WriteTerrainEdits(snapshot);
            WriteRoadSegments(snapshot);
            WriteHighways(snapshot);
            WriteElevatedHighways(snapshot);
            WriteDiamonds(snapshot);
            SaveMoveIns(snapshot);
            WritePresetRamps(snapshot);
            WriteBusRoutes(snapshot);
            WriteMetroRoutes(snapshot);
            WriteRailRoutes(snapshot);
            WriteRailLogistics(snapshot);
            WriteFerryRoutes(snapshot);
            WriteHarborManifests(snapshot);
            WritePortStocks(snapshot);
            WriteTrafficLights(snapshot);
            WriteRoadEdits(snapshot);
            WriteDistricts(snapshot);
            WritePolicies(snapshot);
            WriteStatistics(snapshot);
            WriteBudgetLedger(snapshot);
            WriteGrowthDemand(snapshot);
            WriteLogisticsReport(snapshot);
            SaveRiceTrucks(snapshot);
            WriteHousing(snapshot);
            WriteHomeEducation(snapshot);
            WriteCustomParks(snapshot);
            SaveFarmFields(snapshot);
            SaveFarmStock(snapshot);
            return snapshot;
        }

        internal static bool TryRestore(CitySnapshot snapshot, out CitySimulation city, bool deferTraffic = false)
        {
            city = null;
            snapshot?.NormalizeOmittedArrays();
            if (snapshot == null || (snapshot.schemaVersion < 1 || snapshot.schemaVersion > CurrentSchemaVersion) || snapshot.tick < 0 ||
                snapshot.randomState <= 0 || snapshot.randomState > uint.MaxValue ||
                snapshot.cells == null || snapshot.loanBalance < 0 || snapshot.loanBalance > MaxLoanBalance ||
                snapshot.ticksInDebt < 0 || snapshot.ticksInDebt > BankruptcyTicks || snapshot.peakPopulation < 0)
                return false;

            // The terrain decides which saved cells still fit, so switch to the city's map first.
            if (snapshot.schemaVersion >= 14 &&
                (snapshot.mapStyle < (int)MapStyle.Classic || snapshot.mapStyle > (int)MapStyle.HighlandValley)) return false;
            var map = snapshot.schemaVersion >= 14 ? new MapSpec((MapStyle)snapshot.mapStyle, snapshot.mapSeed,
                snapshot.schemaVersion >= CoastalProfilesSchemaVersion && snapshot.coastalProfiles,
                snapshot.schemaVersion >= WideBeachesSchemaVersion && snapshot.wideBeaches) : MapSpec.Classic;

            bool legacy = snapshot.schemaVersion < 6;
            if (legacy ? snapshot.cells.Length != LegacySize * LegacySize :
                snapshot.cellIndices == null || snapshot.cells.Length != snapshot.cellIndices.Length ||
                snapshot.cells.Length > GridSize * GridSize) return false;

            MapSpec previousMap = WorldTerrain.Current;
            var previousEdits = WorldTerrain.CopyEdits();
            try
            {
                WorldTerrain.Use(map);
                var restored = new CitySimulation((uint)snapshot.randomState)
                {
                    DeferTraffic = deferTraffic,
                    Sandbox = snapshot.sandbox,
                    Money = snapshot.money,
                    LastTaxIncome = snapshot.schemaVersion >= 3 ? snapshot.lastTaxIncome : 0,
                    LastNetIncome = snapshot.schemaVersion >= 3 ? snapshot.lastNetIncome : 0,
                    LoanBalance = snapshot.loanBalance,
                    TicksInDebt = snapshot.ticksInDebt,
                    TickCount = snapshot.tick
                };
                if (!restored.RestoreTerrainEdits(snapshot)) return false;
                if (!ReadRoadsideStations(snapshot, out var roadside)) return false;
                int previous = -1;
                List<int> schoolWings = null;
                for (int i = 0; i < snapshot.cells.Length; i++)
                {
                    CityCell cell = snapshot.cells[i];
                    cell.UtilityOutput = 0;
                    cell.HasUtilityModule = false;
                    cell.ResidentCountPlusOne = 0;
                    cell.HousingStress = cell.HousingServicesSeen = 0;
                    cell.Style = 0;
                    cell.Roadside = default;
                    RestoreLegacyRailCell(ref cell, snapshot.schemaVersion);
                    if (snapshot.schemaVersion < 16)
                    {
                        cell.RoadType = RoadType.Street;
                        cell.OneWayExit = RoadConnections.None;
                    }
                    if (snapshot.schemaVersion < BuildingLotSchemaVersion)
                        cell.LotWidth = cell.LotDepth = cell.LotTurns = 0;
                    int index = legacy ? CellIndex(i / LegacySize + LegacyOffset, i % LegacySize + LegacyOffset) :
                        snapshot.cellIndices[i];
                    if (index <= previous || index >= GridSize * GridSize || (!legacy && cell.Type == CellType.Empty))
                        return false;
                    previous = index;
                    int x = index / GridSize;
                    int z = index % GridSize;
                    if (roadside != null && roadside.TryGetValue(index, out var pose))
                    {
                        cell.Roadside = pose;
                        if (!ValidSavedRoadside(cell, x, z)) return false;
                    }
                    if (!IsValidSavedCell(cell, snapshot.schemaVersion)) return false;
                    if (cell.Type == CellType.Empty) continue;
                    if (restored._cells[x, z].Type != CellType.Empty) return false;
                    if (cell.HasSchoolWing) (schoolWings ??= new List<int>()).Add(index);
                    if (cell.HasBuildingLot)
                    {
                        if (restored.IsLandmarkBuilt(cell.Model) || !restored.RestoreBuildingLot(x, z, cell)) return false;
                        continue;
                    }
                    // Drop saved buildings that no longer fit the land or the foundation grade limit.
                    if (cell.IsBridge && cell.OverpassAxis == RoadConnections.None ?
                        IsBuildable(x, z) : !IsBuildable(x, z, cell.Type))
                    {
                        restored.DroppedCellsOnLoad++;
                        continue;
                    }
                    if (restored.IsLandmarkBuilt(cell.Model)) return false;
                    restored._cells[x, z] = cell;
                    restored.TrackCell(x, z, cell.Type);
                    if (cell.Type == CellType.Residential) restored.Population += BuildingCatalog.Residents(cell);
                }

                if (!restored.ValidateSavedOverpasses() || !restored.ValidateSavedAvenueOverpasses()) return false;
                if (!restored.RestoreSchoolWings(schoolWings) || !restored.RestoreCustomParks(snapshot) ||
                    !restored.RestoreFarmFields(snapshot) || !restored.RestoreFarmStock(snapshot) || !restored.RestoreRiceTrucks(snapshot)) return false;
                var strandedWaterfront = new List<int>();
                foreach (int index in restored._occupied)
                {
                    int x = index / GridSize;
                    int z = index % GridSize;
                    BuildingModel model = restored._cells[x, z].Model;
                    if (BuildingCatalog.NeedsShore(model) && !restored.CanPlaceWaterfront(x, z, model))
                        strandedWaterfront.Add(index);
                }
                foreach (int index in strandedWaterfront)
                {
                    restored._cells[index / GridSize, index % GridSize] = default;
                    restored.TrackCell(index / GridSize, index % GridSize, CellType.Empty);
                    restored.DroppedCellsOnLoad++;
                }
                restored._peakPopulation = snapshot.peakPopulation;
                if (!restored.RestoreBuildingStyles(snapshot)) return false;
                restored.RestoreBudget(snapshot);
                if (!restored.RestoreUtilityOutputs(snapshot)) return false;
                restored.RestoreRoadSegments(snapshot);
                if (!restored.RestoreFrontageClaims()) return false;
                if (!restored.RestoreHighways(snapshot) || !restored.RestoreElevatedHighways(snapshot) || !restored.RestoreDiamonds(snapshot) || !restored.RestoreMoveIns(snapshot) || !restored.RestorePresetRamps(snapshot)) return false;
                if (!restored.RestoreBusRoutes(snapshot)) return false;
                if (!restored.RestoreMetroRoutes(snapshot)) return false;
                if (!restored.RestoreRailRoutes(snapshot) || !restored.RestorePortStocks(snapshot) || !restored.RestoreRailLogistics(snapshot) || !restored.RestoreFerryRoutes(snapshot) ||
                    !restored.RestoreHarborManifests(snapshot)) return false;
                if (snapshot.schemaVersion >= RailStationSchemaVersion && !restored.ValidateRailStationFootprints()) return false;
                if (!restored.RestoreTrafficLights(snapshot)) return false;
                if (!restored.RestoreRoadEdits(snapshot) || !restored.RestoreDistricts(snapshot) ||
                    !restored.RestorePolicies(snapshot) || !restored.RestoreStatistics(snapshot) ||
                    !restored.RestoreBudgetLedger(snapshot) || !restored.RestoreGrowthDemand(snapshot) ||
                    !restored.RestoreLogisticsReport(snapshot) ||
                    !restored.RestoreHomeEducation(snapshot) || !restored.RestoreHousing(snapshot)) return false;
                restored._peakPopulation = Math.Max(snapshot.peakPopulation, restored.Population);
                restored.RecalculateEconomy();
                city = restored;
                return true;
            }
            finally
            {
                if (city == null) WorldTerrain.Use(previousMap, previousEdits);
            }
        }

        private static bool IsValidSavedCell(CityCell cell, int version)
        {
            if ((cell.AvenueOverpassStep == 0) != (cell.AvenueOverpassMedian == RoadConnections.None)) return false;
            if (cell.AvenueOverpassStep != 0 &&
                (version < AvenueOverpassSchemaVersion || cell.Type != CellType.Road || cell.RoadType != RoadType.Avenue ||
                    cell.IsBridge || cell.OverpassAxis != RoadConnections.None || cell.AvenueOverpassStep > OverpassLength + 1 ||
                    cell.AvenueOverpassMedian is not (RoadConnections.West or RoadConnections.East or RoadConnections.South or RoadConnections.North)))
                return false;
            if (cell.OverpassAxis != RoadConnections.None &&
                (version < OverpassSchemaVersion || cell.Type != CellType.Road ||
                cell.Model != BuildingModel.Default || cell.HasBuildingLot || cell.Height != 0f ||
                cell.Level != 0 || cell.RoadType != RoadType.Street ||
                (cell.OverpassAxis != BridgeAlongX && cell.OverpassAxis != BridgeAlongZ) ||
                (cell.IsBridge && cell.BridgeAxis != cell.OverpassAxis))) return false;
            if (cell.Roadside.HasFrontage)
            {
                if (version < RoadFrontageSchemaVersion || cell.Type == CellType.Empty) return false;
            }
            else if (HasManualFacing(cell))
            {
                if (version < PlacementFacingSchemaVersion || cell.LotTurns >= BuildingFronts.Length ||
                    !CanStoreManualFacing(cell.Type, cell.Model) || BuildingCatalog.Footprint(cell.Model).IsMultiTile) return false;
            }
            else if (cell.LotWidth != 0 || cell.LotDepth != 0 || cell.LotTurns != 0)
            {
                if (!cell.HasBuildingLot || cell.Type is CellType.Empty or CellType.Road or CellType.BuildingPart or CellType.Rail or CellType.RailPlatform ||
                    cell.LotWidth < 1 || cell.LotWidth > BuildingFootprint.MaxSize ||
                    cell.LotDepth < 1 || cell.LotDepth > BuildingFootprint.MaxSize || cell.LotTurns >= BuildingFronts.Length ||
                    BuildingCatalog.NeedsShore(cell.Model) || IsTransitStop(cell.Model))
                    return false;
            }
            if (cell.IsBuildingPart || !ValidSavedSchoolWing(cell, version) || !IsValidPlannedZone(cell, version) ||
                (IsZoneLot(cell) && !IsValidZoneLot(cell, version))) return false;
            if (cell.RailStationLayout != 0 && (version < ThroughRailSchemaVersion ||
                cell.RailStationLayout > 2 || cell.Model != BuildingModel.RailStation ||
                cell.RailStationFacing == RoadConnections.None)) return false;
            if (!cell.RailCurve.IsDefault && (version < ThroughRailSchemaVersion || cell.Type != CellType.Rail ||
                !cell.RailCurve.IsValid(cell.RailLinks))) return false;
            if (cell.Type == CellType.PortYard)
                return version >= PortYardSchemaVersion && cell.Model == BuildingModel.Default && cell.Level == 0 &&
                    cell.Height == 0f && !cell.IsBridge && cell.RoadType == RoadType.Street && !cell.HasSchoolWing &&
                    cell.OneWayExit == RoadConnections.None && cell.PedestrianTwin == RoadConnections.None &&
                    cell.RailLinks == RoadConnections.None && cell.RailStationFacing == RoadConnections.None &&
                    cell.RailStationOwner == 0 && cell.RailYardAnchor == 0 &&
                    cell.PortOwner > 0 && cell.PortOwner <= GridSize * GridSize &&
                    cell.PortYardAnchor > 0 && cell.PortYardAnchor <= GridSize * GridSize;
            if (cell.PortOwner != 0 || cell.PortYardAnchor != 0) return false;
            if (cell.Type == CellType.RailYard)
                return version >= RailLogisticsSchemaVersion && cell.Model == BuildingModel.Default && cell.Level == 0 &&
                    cell.Height == 0f && !cell.IsBridge && cell.RoadType == RoadType.Street &&
                    cell.OneWayExit == RoadConnections.None && cell.PedestrianTwin == RoadConnections.None &&
                    cell.RailLinks == RoadConnections.None && cell.RailStationFacing == RoadConnections.None &&
                    cell.RailStationOwner > 0 && cell.RailStationOwner <= GridSize * GridSize &&
                    cell.RailYardAnchor > 0 && cell.RailYardAnchor <= GridSize * GridSize;
            if (cell.RailYardAnchor != 0) return false;
            if (cell.Type == CellType.RailPlatform)
                return version >= RailStationSchemaVersion && cell.Model == BuildingModel.Default && cell.Level == 0 &&
                    cell.Height == 0f && !cell.IsBridge && cell.RoadType == RoadType.Street &&
                    cell.OneWayExit == RoadConnections.None && cell.PedestrianTwin == RoadConnections.None &&
                    cell.RailLinks == RoadConnections.None && cell.RailStationFacing == RoadConnections.None &&
                    cell.RailStationOwner > 0 && cell.RailStationOwner <= GridSize * GridSize;
            if (cell.RailStationOwner != 0 || (cell.RailStationFacing != RoadConnections.None &&
                (version < RailStationSchemaVersion || cell.Model != BuildingModel.RailStation ||
                 !RoadCatalog.IsValid(RoadType.OneWay, cell.RailStationFacing)))) return false;
            if (cell.Type == CellType.Sidewalk)
                return version >= SidewalkSchemaVersion && cell.Model == BuildingModel.Default && cell.Level == 0 &&
                    cell.Height == 0f && !cell.HasBuildingLot && !cell.IsBridge && cell.RoadType == RoadType.Street &&
                    cell.OneWayExit == RoadConnections.None && cell.PedestrianTwin == RoadConnections.None &&
                    cell.RailLinks == RoadConnections.None;
            if (cell.Type == CellType.Rail)
                return version >= RailSchemaVersion && cell.Model == BuildingModel.Default && cell.Level == 0 &&
                    cell.Height == 0f && !cell.IsBridge && cell.RoadType == RoadType.Street &&
                    cell.OneWayExit == RoadConnections.None && cell.PedestrianTwin == RoadConnections.None &&
                    cell.RailLinks != RoadConnections.None && (cell.RailLinks & ~RoadConnections.All) == 0;
            if (cell.RailLinks != RoadConnections.None) return false;
            if (cell.RoadType == RoadType.Pedestrian && (version < 25 || cell.IsBridge)) return false;
            if (cell.RoadType == RoadType.Highway && (version < HighwaySchemaVersion || cell.IsBridge ||
                cell.Model != BuildingModel.Default || cell.Level != 0 || cell.Height != 0f)) return false;
            if (cell.PedestrianTwin != RoadConnections.None &&
                (cell.RoadType != RoadType.Pedestrian || !RoadCatalog.IsValid(RoadType.OneWay, cell.PedestrianTwin)))
                return false;
            if (cell.Type == CellType.Road)
            {
                if (!RoadCatalog.IsValid(cell.RoadType, cell.OneWayExit) ||
                    (cell.IsBridge && cell.RoadType == RoadType.OneWay && (cell.BridgeAxis & cell.OneWayExit) == 0))
                    return false;
            }
            else if (cell.RoadType != RoadType.Street || cell.OneWayExit != RoadConnections.None) return false;
            if (cell.IsBridge)
                return version >= 7 && cell.Type == CellType.Road && cell.Model == BuildingModel.Default &&
                    cell.Height == 0f && cell.Level == 0 &&
                    (cell.BridgeAxis == BridgeAlongX || cell.BridgeAxis == BridgeAlongZ ||
                        version >= DiagonalBridgeSchemaVersion && cell.OverpassAxis == RoadConnections.None &&
                        (cell.BridgeAxis & BridgeAlongX) is RoadConnections.West or RoadConnections.East &&
                        (cell.BridgeAxis & BridgeAlongZ) is RoadConnections.South or RoadConnections.North &&
                        (cell.BridgeAxis & ~RoadConnections.All) == 0);

            if (cell.Model != BuildingModel.Default)
            {
                var option = BuildingCatalog.Get(cell.Model);
                if (UtilityCatalog.IsNewModel(cell.Model))
                {
                    var size = BuildingCatalog.Footprint(cell.Model);
                    if (version < UtilitySchemaVersion || cell.Type != option.Type || cell.Level != 1 ||
                        cell.Height != option.Height || (size.IsMultiTile
                            ? cell.LotWidth != size.Width || cell.LotDepth != size.Depth
                            : cell.HasBuildingLot && !cell.Roadside.HasFrontage)) return false;
                }
                int civicTier = ServiceCatalog.CivicTier(cell.Model);
                if (civicTier == 3)
                {
                    var footprint = BuildingCatalog.Footprint(cell.Model);
                    if (cell.LotWidth != footprint.Width || cell.LotDepth != footprint.Depth) return false;
                }
                if (IsFarm(cell.Model) && cell.HasBuildingLot) return false;
                if ((IsTransportLot(cell.Model) || IsFarmFreightBuilding(cell.Model)) && (cell.LotWidth != BuildingCatalog.Footprint(cell.Model).Width ||
                    cell.LotDepth != BuildingCatalog.Footprint(cell.Model).Depth)) return false;
                if (IsMarinePort(cell.Model) && (!cell.HasBuildingLot ||
                    cell.LotWidth != BuildingCatalog.Footprint(cell.Model).Width ||
                    cell.LotDepth != BuildingCatalog.Footprint(cell.Model).Depth)) return false;
                int modelVersion = cell.Model == BuildingModel.RiceMill ? RiceMillSchemaVersion :
                    civicTier == 3 ? CivicServiceTierSchemaVersion :
                    IsMarinePort(cell.Model) ? HarborSchemaVersion : IsFarm(cell.Model) || cell.Model == BuildingModel.FarmWarehouse ? FarmSchemaVersion :
                    IsTransportLot(cell.Model) ? TransportLotsSchemaVersion :
                    cell.Model == BuildingModel.RailStation ? RailSchemaVersion :
                    cell.Model == BuildingModel.MetroStation ? MetroSchemaVersion :
                    cell.Model >= BuildingModel.BotanicalGarden ? 20 :
                    cell.Model == BuildingModel.BusStop ? 19 : cell.Model == BuildingModel.GasPlant ? 15 :
                    GarbageCatalog.IsFacility(cell.Model) ? 13 : ParkCatalog.IsPark(cell.Model) ? 12 : cell.Model >= BuildingModel.PolicePost ? 10 : cell.Model >= BuildingModel.WaterPump ? 8 :
                    cell.Model == BuildingModel.Harbor ? 7 :
                    cell.Model >= BuildingModel.HighStreet ? 5 : 4;
                if (version < modelVersion || option.Cost == 0 || option.Type != cell.Type) return false;
                if (BuildingCatalog.IsPublicService(cell.Type))
                    return cell.Level == 1 && cell.Height == option.Height;
            }

            if (cell.Type == CellType.PowerPlant)
                return version >= 2 && cell.Level == 1 && cell.Height == PowerPlantHeight;
            int maxLevel = version >= 3 && cell.Type == CellType.Residential ? MaxResidentialLevel : 1;
            if (cell.Type < CellType.Empty || cell.Type > CellType.Industrial || cell.Level < 0 || cell.Level > maxLevel)
                return false;
            return cell.Level == 0 ? cell.Height == 0f : UsesPower(cell.Type) && cell.Height >= 2.2f && cell.Height <= 7.5f;
        }

        private static int UtilitySource(CityCell cell)
        {
            UtilityKind kind = UtilityCatalog.Kind(cell);
            return kind is UtilityKind.Power or UtilityKind.Water or UtilityKind.Sewage ? (int)kind : 0;
        }

        private void RefreshPower()
        {
            int hour = GameClock.ClockHourAt(TickCount);
            bool topologyChanged = _componentRoadVersion != Roads.TopologyVersion;
            bool terrainChanged = _lastUtilityTerrain != TerrainVersion;
            bool networksChanged = _powerDirty || topologyChanged || terrainChanged;
            if (!networksChanged && hour == _lastUtilityHour) return;
            _lastUtilityHour = hour;
            _lastUtilityTerrain = TerrainVersion;
            if (topologyChanged) RebuildRoadComponents();

            int networks = _componentRoadCapacity.Count;
            ClearCapacity(ref _powerCapacity, networks);
            ClearCapacity(ref _waterCapacity, networks);
            ClearCapacity(ref _sewageCapacity, networks);
            ClearCapacity(ref _dirtyWaterCapacity, networks);
            if (networksChanged) RebuildRiverPollution();
            foreach (int index in _utilitySources)
            {
                int sx = index / GridSize, sz = index % GridSize;
                if (_cells[sx, sz].Type != CellType.PowerPlant) continue;
                int network = AdjacentComponent(index);
                if (network != 0) _powerCapacity[network] += UtilityCatalog.CapacityAt(_cells[sx, sz], sx, sz);
            }
            if (topologyChanged) _garbageDirty = true;

            _unpoweredZones = 0;
            if (_consumerOrderDirty)
            {
                _orderedConsumers.Clear();
                _orderedConsumers.AddRange(_utilityConsumers);
                _orderedConsumers.Sort(_compareUtilityConsumers ??= CompareUtilityConsumers);
                _consumerOrderDirty = false;
            }

            bool supplyChanged = topologyChanged;
            foreach (int index in _orderedConsumers)
            {
                int network = AdjacentComponent(index);
                int x = index / GridSize, z = index % GridSize;
                CityCell cell = _cells[x, z];
                if (IsFarm(cell.Model))
                {
                    int road = FarmRoad(index);
                    network = road < 0 ? 0 : _roadComponent[road];
                }
                int fields = IsFarm(cell.Model) ? FarmFieldsAt(index).Count : 0;
                int powerDemand = UtilityCatalog.PowerDemandKw(cell, hour, fields);
                int required = Math.Max(1, powerDemand);
                if (IsZoneLot(cell) && !cell.IsPlannedZone) network = LotUtilityNetwork(x, z, network, _powerCapacity, required);
                supplyChanged |= _cellComponent[index] != network;
                _cellComponent[index] = network;
                bool powered = network != 0 && (powerDemand <= 0 ? _powerCapacity[network] > 0 : _powerCapacity[network] >= powerDemand);
                if (network != 0 && !powered) _unpoweredZones++;
                if (powered && powerDemand > 0) _powerCapacity[network] -= powerDemand;

                if (_powered[index] != powered && _serviceCells.Contains(index))
                {
                    _coverageDirty = true;
                    if (GarbageCatalog.NeedsPower(cell.Model)) _garbageDirty = true;
                }
                supplyChanged |= _powered[index] != powered;
                _powered[index] = powered;
            }

            foreach (int index in _utilitySources)
            {
                if (!_powered[index]) continue;
                int sx = index / GridSize, sz = index % GridSize;
                CityCell source = _cells[sx, sz];
                int network = _cellComponent[index];
                if (UtilityCatalog.Kind(source) == UtilityKind.Water)
                {
                    if (source.Model == BuildingModel.LargeWaterPump &&
                        !TryUtilityIntake(GetBuildingLot(sx, sz), out _)) continue;
                    if (PumpDrawsPollutedWater(index)) _dirtyWaterCapacity[network] += UtilityCatalog.Capacity(source);
                    else _waterCapacity[network] += UtilityCatalog.Capacity(source);
                }
                else if (UtilityCatalog.Kind(source) == UtilityKind.Sewage) _sewageCapacity[network] += UtilityCatalog.Capacity(source);
            }

            _unwateredZones = 0;
            _alternateUtilityNetworks?.Clear();
            foreach (int index in _orderedConsumers)
            {
                int network = _cellComponent[index];
                int x = index / GridSize, z = index % GridSize;
                CityCell cell = _cells[x, z];
                int fields = IsFarm(cell.Model) ? FarmFieldsAt(index).Count : 0;
                int waterDemand = UtilityCatalog.WaterDemandM3h(cell, hour, fields);
                int sewageDemand = UtilityCatalog.SewageDemandM3h(cell, waterDemand);

                int waterNetwork = network, sewageNetwork = network;
                bool zoneLot = IsZoneLot(cell) && !cell.IsPlannedZone;
                if (zoneLot)
                {
                    if (waterDemand > 0)
                    {
                        waterNetwork = LotUtilityNetwork(x, z, network, _waterCapacity, waterDemand);
                        if (_waterCapacity[waterNetwork] < waterDemand)
                            waterNetwork = LotUtilityNetwork(x, z, network, _dirtyWaterCapacity, waterDemand);
                    }
                    if (sewageDemand > 0)
                        sewageNetwork = LotUtilityNetwork(x, z, network, _sewageCapacity, sewageDemand);
                }

                if (waterNetwork != network || sewageNetwork != network)
                    (_alternateUtilityNetworks ??= new Dictionary<int, (int, int)>())[index] = (waterNetwork, sewageNetwork);

                bool clean, water;
                if (waterDemand <= 0)
                {
                    clean = true;
                    water = true;
                }
                else
                {
                    clean = _waterCapacity[waterNetwork] >= waterDemand;
                    water = clean || _dirtyWaterCapacity[waterNetwork] >= waterDemand;
                    if (network != 0 && !water && IsZoneBuildingType(cell.Type)) _unwateredZones++;
                    if (clean) _waterCapacity[waterNetwork] -= waterDemand;
                    else if (water) _dirtyWaterCapacity[waterNetwork] -= waterDemand;
                }

                bool sewage;
                if (sewageDemand <= 0)
                {
                    sewage = true;
                }
                else
                {
                    sewage = _sewageCapacity[sewageNetwork] >= sewageDemand;
                    if (sewage) _sewageCapacity[sewageNetwork] -= sewageDemand;
                }

                bool dirty = water && !clean;
                supplyChanged |= _watered[index] != water || _dirtyWater[index] != dirty || _sewered[index] != sewage;
                _watered[index] = water;
                _dirtyWater[index] = dirty;
                _sewered[index] = sewage;
            }

            if (supplyChanged)
            {
                InvalidateTraffic();
                _housingReportTick = -1;
            }
            _powerDirty = false;
        }

        private int CompareUtilityConsumers(int a, int b)
        {
            int first = UtilityCatalog.PriorityTier(_cells[a / GridSize, a % GridSize]);
            int second = UtilityCatalog.PriorityTier(_cells[b / GridSize, b % GridSize]);
            return first != second ? first.CompareTo(second) : a.CompareTo(b);
        }

        private void RebuildRoadComponents()
        {
            _componentRoadVersion = Roads.TopologyVersion;
            int[] components = _roadComponent;
            Array.Clear(components, 0, components.Length);
            _componentRoadCapacity.Clear();
            _componentRoadCapacity.Add(0);
            const int upperOffset = GridSize * GridSize;
            int[] pending = _pendingRoads;
            var crossings = Roads.OverpassCrossings;
            var upperComponents = crossings.Count > 0 ? new Dictionary<int, int>(crossings.Count) : null;

            foreach (int index in _utilityRoads)
                if (components[index] == 0) Flood(index);
            foreach (int crossing in crossings)
                if (!upperComponents.ContainsKey(crossing)) Flood(crossing + upperOffset);

            void Flood(int start)
            {
                int component = _componentRoadCapacity.Count;
                int head = 0, tail = 0;
                Visit(start);
                int capacity = 0;
                while (head < tail)
                {
                    int node = pending[head++];
                    bool upper = node >= upperOffset;
                    int road = upper ? node - upperOffset : node;
                    int x = road / GridSize, z = road % GridSize;
                    capacity += RoadCatalog.Capacity(_cells[x, z].RoadType);
                    RoadConnections edges = Roads.GetConnections(x, z);
                    if (upperComponents != null)
                    {
                        RoadConnections axis = Roads.OverpassCrossing(x, z);
                        edges &= upper ? axis : ~axis;
                    }
                    if ((edges & RoadConnections.West) != 0) Link(road - GridSize, RoadConnections.East);
                    if ((edges & RoadConnections.East) != 0) Link(road + GridSize, RoadConnections.West);
                    if ((edges & RoadConnections.South) != 0) Link(road - 1, RoadConnections.North);
                    if ((edges & RoadConnections.North) != 0) Link(road + 1, RoadConnections.South);
                }
                _componentRoadCapacity.Add(capacity);

                void Link(int next, RoadConnections approach)
                {
                    if (upperComponents != null &&
                        (Roads.OverpassCrossing(next / GridSize, next % GridSize) & approach) != 0)
                        next += upperOffset;
                    Visit(next);
                }

                void Visit(int next)
                {
                    if (next >= upperOffset)
                    {
                        if (!upperComponents.TryAdd(next - upperOffset, component)) return;
                    }
                    else
                    {
                        if (components[next] != 0) return;
                        components[next] = component;
                    }
                    if (tail == pending.Length) Array.Resize(ref pending, pending.Length + crossings.Count);
                    pending[tail++] = next;
                }
            }
        }

        private int AdjacentComponent(int index)
        {
            int road = BuildingAccessRoad(index / GridSize, index % GridSize);
            return road >= 0 ? _roadComponent[road] : 0;
        }

        private static void ClearCapacity<T>(ref T[] buffer, int count)
        {
            if (buffer.Length < count) buffer = new T[Math.Max(count, buffer.Length * 2)];
            else Array.Clear(buffer, 0, count);
        }

        private static bool UsesPower(CellType type) =>
            (type >= CellType.Residential && type <= CellType.Industrial) || BuildingCatalog.IsPublicService(type);

        internal static bool IsInBounds(int x, int z) =>
            x >= 0 && x < GridSize && z >= 0 && z < GridSize;

        private float NextRandom()
        {
            _randomState ^= _randomState << 13;
            _randomState ^= _randomState >> 17;
            _randomState ^= _randomState << 5;
            return (_randomState >> 8) * (1f / 16777216f);
        }
    }
}
