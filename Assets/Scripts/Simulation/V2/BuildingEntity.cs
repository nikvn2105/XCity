using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public struct RoadAccessPoint : IEquatable<RoadAccessPoint>
    {
        public EntityId EdgeId;
        public float Distance;
        public sbyte Side;
        public Vec3 RoadPoint, OutwardNormal;
        public bool IsValid => EdgeId.IsValid;

        // Placement previews compare these on each drag without boxing the access or its vectors.
        public readonly bool Equals(RoadAccessPoint other) =>
            EdgeId == other.EdgeId && Side == other.Side && Distance.Equals(other.Distance) &&
            SamePoint(RoadPoint, other.RoadPoint) && SamePoint(OutwardNormal, other.OutwardNormal);

        private static bool SamePoint(Vec3 a, Vec3 b) => a.X.Equals(b.X) && a.Y.Equals(b.Y) && a.Z.Equals(b.Z);
        public override readonly bool Equals(object obj) => obj is RoadAccessPoint other && Equals(other);
        public override readonly int GetHashCode() => HashCode.Combine(EdgeId, Side, Distance,
            RoadPoint.X, RoadPoint.Y, RoadPoint.Z, HashCode.Combine(OutwardNormal.X, OutwardNormal.Y, OutwardNormal.Z));
    }

    public enum RailStationUpgradeIssue : byte
    {
        None = 0,
        NotFound = 1,
        NotSmallStation = 2,
        Stage1Incomplete = 3,
        InsufficientFunds = 4,
        ObstructedBothEnds = 5,
        RoadBlocked = 6,
        TerrainBlocked = 7
    }

    [Flags]
    public enum BuildingUpgradeFlags : byte
    {
        None = 0,
        SolarRoof = 1 << 0,
        ParkingOrDockBoost = 1 << 1,
        EfficiencyOrGlow = 1 << 2
    }

    public struct BuildingEntity
    {
        public EntityId Id, OwnerParcel, DistrictId, ParentBuildingId;
        public BuildingExtensionKind ExtensionKind;
        public string SlotName;
        public bool RoofUpgraded, FreightStation;
        public sbyte RailPlatformOffset;
        internal EntityId UpgradeStop;
        public BuildingUpgradeFlags UpgradeFlags;
        public CellType Type;
        public BuildingModel Model;
        public Vec3 Position;
        public float YawRadians, Width, Depth, Height;
        public byte Level, Style, UtilityOutput, EducationLevel, HousingStress;
        public byte VisualVariant => Style;
        // Grown workshop parcels are at least 8 m wide and deep, with one rule tile.
        // Explicit placements store the claimed lot dimensions in rule tiles.
        internal bool IsSmallIndustrialWorkshop => Type == CellType.Industrial && OwnerParcel.IsValid &&
            RuleLotWidth == 1 && RuleLotDepth == 1 &&
            Width >= ZoneStripSystem.MinWorkshopCells * ZoneStripSystem.ZoneUnit &&
            Depth >= ZoneStripSystem.MinWorkshopCells * ZoneStripSystem.ZoneUnit &&
            BuildingRules.IsSmallIndustrial(Model);
        internal byte RuleLotWidth, RuleLotDepth;
        public Density Density;
        public RoadAccessPoint Access;
        public Obb2D Footprint;
        public bool HasUtilityModule, Powered, Watered, Sewered, DirtyWater, Abandoned;
        public byte AbandonmentCounter;
        public bool Collapsed, ActiveCrime;
        public byte CollapseCleanupDays, IllnessKindMask, IllnessTickProgress, HealthPenaltyTicks, CrimeRisk, CrimeLossTicks;
        public ushort MildIllnessCount, SevereIllnessCount, DetainedCount;
        public float FireRemaining, FireWorkRemaining, FireSpreadRemaining, SevereWaitRemaining, CrimeWaitRemaining;
        public byte HealthPenaltyLevel;
        private ushort _residentCount, _profileChildren, _profileSeniors;
        private bool _hasResidentProfiles;
        internal bool ResidentCountNeedsImport { get; private set; }
        public ushort ResidentCount
        {
            get => _residentCount;
            internal set { _residentCount = value; ResidentCountNeedsImport = true; }
        }
        internal AgeGroups ResidentAges(bool healthcare) => _hasResidentProfiles && !ResidentCountNeedsImport
            ? new AgeGroups(_profileChildren, ResidentCount - _profileChildren - _profileSeniors, _profileSeniors)
            : HousingRules.DivideAges(Model, ResidentCount, healthcare, AgeShift);
        internal void ProjectResidentAges(AgeGroups ages)
        {
            _residentCount = (ushort)(ages.Children + ages.Workers + ages.Seniors);
            _profileChildren = (ushort)ages.Children;
            _profileSeniors = (ushort)ages.Seniors;
            _hasResidentProfiles = true;
            ResidentCountNeedsImport = false;
        }
        public ushort PendingDeceased;
        public ushort BuriedCount;
        public ushort DailyProcessed;
        // Saved in housing cycles. The first sample starts the wait; the next makes it overdue.
        public byte DeceasedWaitTicks;
        public bool HasDeathcareWarning => PendingDeceased > 0 && DeceasedWaitTicks >= 2;
        public sbyte AgeShift;
        public int NetworkId;
        internal int DistrictVersion;
        public CoverageV2 Coverage;
        public byte EducationTierMask;
        internal SchoolDemandV2 Pupils;
        internal bool HasPupilProfile => _hasResidentProfiles && !ResidentCountNeedsImport;
        internal int MissingSchoolMask => Pupils.Mask & ~EducationTierMask;
        internal bool HasUnservedPupils(int unlockPopulation)
        {
            int missing = MissingSchoolMask;
            if (missing == 0) return false;
            foreach (var spec in SchoolCatalog.All)
                if (spec.Rank == 1 && (missing & (1 << (int)spec.Tier)) != 0 &&
                    unlockPopulation >= spec.UnlockPopulation) return true;
            return false;
        }
        internal byte HealthcareTier;
        internal byte SchoolHappinessBonus;
        public Vec2[] CustomPolygon;
    }

    public sealed class BuildingPlacementUndo
    {
        internal BuildingManagerV2 Owner;
        internal BuildingEntity Entity;
        internal TerrainPatchDiff Patch;
        internal ZoneParcel Parcel;
        internal int Cost;
        internal BuildingEntity[] TransferDestination, TransferOrigin;
        public EntityId BuildingId => Entity.Id;
        public bool Undo() => Owner.Undo(this);
        public bool Redo() => Owner.Redo(this);
    }

    public enum BuildingPlacementFailure { InvalidSite, NeedsShore, NeedsRoad, InsufficientFunds, AlreadyBuilt, Unsupported, TooCloseToResidential, TooCloseToWaterSource, PollutedSite, NeedsForest, Road, Water, Slope, Blocked, OutsideMap, Rail, Gate }

    public sealed partial class BuildingManagerV2
    {
        internal const float ResidentialStorey = 3.2f, CommercialStorey = 3.75f, CommercialGround = 4.5f;
        internal const float IndustrialHall = 5f;

        internal static float SmallIndustrialEave(int level) => level >= 3 ? 4.1f : level == 2 ? 3.7f : 3.5f;

        private static float SmallIndustrialHeight(int level) => level >= 3 ? 6.75f : level == 2 ? 6.65f : 4.7f;
        internal const int MinTubeHouseStoreys = 3, MaxTubeHouseStoreys = 5;
        internal const byte MaxTubeHouseLevel = MaxTubeHouseStoreys - MinTubeHouseStoreys + 1;
        internal const byte TubeHouseMinDepthCells = 4, TubeHouseMaxDepthCells = 5;
        internal const byte RuralHomeMinWidthCells = 4, RuralHomeMaxWidthCells = 6;
        internal const byte RuralHomeMinDepthCells = 4, RuralHomeMaxDepthCells = 5;

        internal static int TubeHouseStoreys(byte level) =>
            Math.Clamp(MinTubeHouseStoreys + Math.Max(0, level - 1), MinTubeHouseStoreys, MaxTubeHouseStoreys);

        internal static float TubeHouseHeight(byte level) => TubeHouseStoreys(level) * ResidentialStorey;

        private const float RoadSnapRadius = 24;
        private readonly RoadNetworkV2 _roads;
        private readonly ZoneStripSystem _zones;
        private readonly DistrictManagerV2 _districts;
        private readonly EntityPool<BuildingEntity> _entities = new EntityPool<BuildingEntity>();
        private readonly SpatialHash2D _index;
        private readonly List<EntityId> _hits = new List<EntityId>();
        private readonly Stack<BuildingPlacementUndo> _undo = new Stack<BuildingPlacementUndo>();
        private readonly Stack<BuildingPlacementUndo> _redo = new Stack<BuildingPlacementUndo>();
        private readonly int[] _serviceEfficiencyPercent = { 100, 100, 100, 100, 100, 100, 100, 100 };
        public CityFleetLimits FleetLimits { get; }
        public ContinuousHeightmap Terrain { get; }
        public int Money { get; private set; }
        public bool Sandbox { get; }
        internal int AvailableFunds => Sandbox ? int.MaxValue : Money;
        public int Version { get; private set; }
        internal int FundingVersion { get; private set; }
        public event Action<EntityId> BuildingChanged;
        internal event Action<EntityId> ResidenceRemoving;
        internal event Action<EntityId> PlacementUndone;

        internal int ServiceEfficiencyPercent(BudgetService service)
        {
            int index = (int)service;
            return (uint)index < (uint)_serviceEfficiencyPercent.Length ? _serviceEfficiencyPercent[index] : 100;
        }

        internal float ServiceEfficiency(BudgetService service)
        {
            int eff = ServiceEfficiencyPercent(service);
            return eff == 100 ? 1f : eff * 0.01f;
        }

        internal void SetServiceEfficiencyPercent(BudgetService service, int efficiencyPercent)
        {
            int index = (int)service;
            if ((uint)index >= (uint)_serviceEfficiencyPercent.Length) return;
            if (_serviceEfficiencyPercent[index] == efficiencyPercent) return;
            _serviceEfficiencyPercent[index] = efficiencyPercent;
            FundingVersion++;
        }

        public BuildingManagerV2(RoadNetworkV2 roads, ContinuousHeightmap terrain, int budget,
            ZoneStripSystem zones = null, DistrictManagerV2 districts = null, bool sandbox = false)
        {
            FleetLimits = new CityFleetLimits(this);
            _roads = roads ?? throw new ArgumentNullException(nameof(roads));
            Terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
            _zones = zones ?? new ZoneStripSystem(roads, terrain);
            _districts = districts;
            _zones.PollutionBuildings = this;
            _index = new SpatialHash2D(roads.WorldSize);
            Money = budget;
            Sandbox = sandbox;
        }

        internal bool TryGetAudioSource(EntityId id, out Vec3 position, out CellType type, out bool park)
        {
            bool found = _entities.TryGet(id, out var building);
            position = building.Position;
            type = building.Type;
            park = found && ParkCatalog.IsPark(building.Model);
            return found;
        }

        internal bool TryGetAudioSource(EntityId id, out Vec3 position, out CellType type, out bool park, out BuildingModel model)
        {
            bool found = _entities.TryGet(id, out var building);
            position = building.Position;
            type = building.Type;
            model = building.Model;
            park = found && ParkCatalog.IsPark(building.Model);
            return found;
        }

        private readonly List<EntityId> _modelCheckIds = new List<EntityId>(64);

        public void CopyIds(List<EntityId> ids) => _entities.CopyAliveIds(ids);
        internal EntityId NextBuildingId => _entities.NextId;

        public bool HasBuildingOfModel(BuildingModel model)
        {
            _entities.CopyAliveIds(_modelCheckIds);
            for (int i = 0; i < _modelCheckIds.Count; i++)
            {
                ref var existing = ref _entities.GetRef(_modelCheckIds[i]);
                if (!existing.ParentBuildingId.IsValid && existing.Model == model) return true;
            }
            return false;
        }
        public bool TryGet(EntityId id, out BuildingEntity b)
        {
            if (!_entities.TryGet(id, out b)) return false;
            if (_districts != null && b.DistrictVersion != _districts.Version)
            {
                ref var stored = ref _entities.GetRef(id);
                RefreshDistrict(ref stored, _districts);
                b = stored;
            }
            if (b.CustomPolygon != null) b.CustomPolygon = (Vec2[])b.CustomPolygon.Clone();
            return true;
        }

        internal static void RefreshDistrict(ref BuildingEntity building, DistrictManagerV2 districts)
        {
            building.DistrictId = default;
            if (districts == null) return;
            districts.TryFindDistrictAt(new Vec2(building.Position.X, building.Position.Z), out building.DistrictId);
            building.DistrictVersion = districts.Version;
        }

        internal DistrictManagerV2 Districts => _districts;
        internal ZoneStripSystem Zones => _zones;
        internal RoadNetworkV2 Roads => _roads;
        internal bool IsRuined(in BuildingEntity b) => b.Collapsed ||
            b.ParentBuildingId.IsValid && _entities.IsAlive(b.ParentBuildingId) && _entities.GetRef(b.ParentBuildingId).Collapsed;

        internal bool IsAlive(EntityId id) => _entities.IsAlive(id);
        internal void IncidentBuildingChanged(EntityId id) => Notify(id);

        internal ref BuildingEntity GetSimulationRef(EntityId id) => ref _entities.GetRef(id);
        internal void ApplyOperatingResult(int value)
        {
            if (!Sandbox) Money = checked(Money + value);
        }
        internal bool CanRestoreStation(BuildingEntity station) => !_entities.IsIndexOccupied(station.Id.Index) && Fits(station);
        internal void RestoreBuilding(BuildingEntity building)
        {
            if (!building.Id.IsValid || _entities.IsIndexOccupied(building.Id.Index) ||
                !float.IsFinite(building.Position.LengthSq) || !float.IsFinite(building.YawRadians) ||
                !float.IsFinite(building.Width + building.Depth + building.Height) ||
                building.Width <= 0 || building.Depth <= 0 || building.Height < 0 ||
                !Enum.IsDefined(typeof(BuildingModel), building.Model) || !Enum.IsDefined(typeof(CellType), building.Type))
                throw new ArgumentException("Invalid saved building.");
            // Old saves added a commercial floor per level. Keep the lot, jobs and level intact.
            if (BuildingRules.IsMarket(building.Model)) building.Height = MarketHeight(building.Model);
            building.DistrictVersion = _districts?.Version ?? 0;
            _entities.RestoreAt(building.Id, building);
            TrackExtension(building, 1);
            _index.Insert(building.Id, building.Footprint.GetBounds());
            Version++;
        }

        public void QueryBuildings(Bounds2D bounds, List<EntityId> results) => _index.QueryBounds(bounds, results);

        internal bool FindAlongRay(Vec3 origin, Vec3 direction, float reach, out BuildingEntity building,
            Predicate<EntityId> include = null)
        {
            building = default;
            float near = 0f, far = reach;
            float size = Terrain.WorldSize;
            if (!Clip(origin.X, direction.X, 0f, size, ref near, ref far) ||
                !Clip(origin.Z, direction.Z, 0f, size, ref near, ref far)) return false;
            var from = origin + direction * near;
            var to = origin + direction * far;
            QueryBuildings(new Bounds2D(Math.Min(from.X, to.X), Math.Min(from.Z, to.Z),
                Math.Max(from.X, to.X), Math.Max(from.Z, to.Z)).Expand(.001f), _hits);

            float closest = far;
            var horizontal = new Vec2(direction.X, direction.Z);
            foreach (var id in _hits)
            {
                if ((include != null && !include(id)) || !_entities.TryGet(id, out var candidate)) continue;
                float enter = near, exit = closest;
                if (candidate.CustomPolygon != null)
                {
                    if (Math.Abs(direction.Y) < 1e-6f) continue;
                    enter = (candidate.Position.Y + .05f - origin.Y) / direction.Y;
                    if (enter < near || enter > exit) continue;
                    var point = origin + direction * enter;
                    if (!Geometry2D.PointInPolygon(new Vec2(point.X, point.Z), candidate.CustomPolygon)) continue;
                }
                else
                {
                    var box = candidate.Footprint;
                    var local = new Vec2(origin.X, origin.Z) - box.Center;
                    if (!Clip(Vec2.Dot(local, box.Axis), Vec2.Dot(horizontal, box.Axis),
                            -box.HalfWidth, box.HalfWidth, ref enter, ref exit) ||
                        !Clip(Vec2.Dot(local, box.Axis.PerpLeft), Vec2.Dot(horizontal, box.Axis.PerpLeft),
                            -box.HalfDepth, box.HalfDepth, ref enter, ref exit) ||
                        !Clip(origin.Y, direction.Y, candidate.Position.Y,
                            candidate.Position.Y + Math.Max(candidate.Collapsed ? 1.4f : candidate.Height, 1.5f), ref enter, ref exit)) continue;
                }
                if (enter == closest && building.Id.IsValid && building.Id.CompareTo(id) < 0) continue;
                closest = enter;
                building = candidate;
            }
            return building.Id.IsValid;
        }

        private static bool Clip(float origin, float direction, float min, float max, ref float enter, ref float exit)
        {
            if (Math.Abs(direction) < 1e-6f) return origin >= min && origin <= max;
            float a = (min - origin) / direction, b = (max - origin) / direction;
            enter = Math.Max(enter, Math.Min(a, b));
            exit = Math.Min(exit, Math.Max(a, b));
            return enter <= exit;
        }

        internal long NetConstructionSpending { get; private set; }

        internal bool SetUtilityOutput(EntityId id, int percent)
        {
            if (!_entities.TryGet(id, out var b) || b.ParentBuildingId.IsValid ||
                (UtilityCatalog.Kind(UtilitiesV2.Facts(b)) == UtilityKind.None && !CampusCatalog.TryGet(b.Model, out _))) return false;
            int output = UtilityCatalog.ClampOutput(percent);
            if (output == UtilityCatalog.Output(UtilitiesV2.Facts(b))) return false;
            _entities.GetRef(id).UtilityOutput = output == UtilityCatalog.DefaultOutput ? (byte)0 : (byte)output;
            Notify(id);
            return true;
        }

        internal bool InstallUtilityModule(EntityId id) =>
            TryAttachExtension(id, "P", BuildingExtensionKind.PumpModule, out _);

        internal const byte MaxVietnamZonedLevel = 3;

        internal void Upgrade(ref BuildingEntity building)
        {
            if (building.Type == CellType.Residential)
            {
                if (building.Level >= MaxVietnamZonedLevel) return;
                building.Level++;
                building.Height = ResidentialShellHeight(building);
                Notify(building.Id);
                return;
            }
            if (building.Type == CellType.Commercial)
            {
                if (building.Level >= MaxVietnamZonedLevel) return;
                building.Level++;
                building.Height = BuildingRules.IsMarket(building.Model)
                    ? MarketHeight(building.Model) : building.Height + CommercialStorey;
                Notify(building.Id);
                return;
            }
            if (building.Type == CellType.Industrial)
            {
                if (building.Level >= MaxVietnamZonedLevel) return;
                building.Level++;
                building.Height = building.IsSmallIndustrialWorkshop
                    ? SmallIndustrialHeight(building.Level)
                    : building.Height + IndustrialHall * .5f;
                Notify(building.Id);
                return;
            }
            if (building.Type == CellType.Residential && building.Level >= MaxVietnamZonedLevel) return;
            building.Level++;
            float addedStoreys = 1f;
            if (BuildingRules.IsVietnamResidential(building.Model))
            {
                float baseHeight = BuildingCatalog.Get(building.Model).Height;
                int baseStoreys = Math.Max(2, (int)MathF.Round(baseHeight / ResidentialStorey));
                int previousStoreys = BuildingCatalog.LevelScale(baseStoreys, building.Level - 1);
                int nextStoreys = BuildingCatalog.LevelScale(baseStoreys, building.Level);
                addedStoreys = Math.Max(1, nextStoreys - previousStoreys);
            }
            building.Height += addedStoreys * ResidentialStorey;
            Notify(building.Id);
        }

        internal void UpgradeCommercialToOffice(ref BuildingEntity building, BuildingModel targetModel)
        {
            if (building.Type != CellType.Commercial || building.Level >= MaxVietnamZonedLevel) return;
            if (BuildingRules.IsMarket(building.Model))
            {
                Upgrade(ref building);
                return;
            }
            building.Model = targetModel;
            building.Density = BuildingCatalog.DensityOf(targetModel);
            building.Level++;
            float targetHeight = BuildingCatalog.Get(targetModel).Height * CatalogHeightScale(targetModel, CellType.Commercial);
            building.Height = Math.Max(building.Height + CommercialStorey, targetHeight);
            Notify(building.Id);
        }

        private static float ResidentialShellHeight(in BuildingEntity home)
        {
            int style = home.Style % 3;
            byte level = home.Level;
            float baseHeight = BuildingCatalog.Get(home.Model).Height;
            return home.Model switch
            {
                BuildingModel.TubeHouse => ResidentialFloorPlan.ForLevel(2, level, .60f).TotalStoreys * ResidentialStorey,
                BuildingModel.VnRuralHome => .44f + ResidentialFloorPlan.ForLevel(home.Style % 4 == 2 ? 2 : 1, level).TotalStoreys * ResidentialStorey,
                BuildingModel.VnTownhouseRow => ResidentialFloorPlan.ForLevel(4, level, .60f).TotalStoreys * ResidentialStorey,
                BuildingModel.VnVillaCompound => .30f + ResidentialFloorPlan.ForLevel(2, level).TotalStoreys * ResidentialStorey,
                BuildingModel.VnMiniApartment => 3.85f + ResidentialFloorPlan.TowerShellHeight(Math.Max(13.5f, baseHeight - 3.85f), 4 + style, level),
                BuildingModel.VnSocialHousing => ResidentialFloorPlan.TowerShellHeight(24f + style * 3f, 7 + style, level),
                BuildingModel.VnMidriseCondo => 7.4f + ResidentialFloorPlan.TowerShellHeight(Math.Max(38f, baseHeight - 7.4f), 14 + style * 2, level),
                BuildingModel.VnLuxuryCondo => 8.4f + ResidentialFloorPlan.TowerShellHeight(Math.Max(66f, baseHeight - 8.4f), 22 + style * 3, level),
                BuildingModel.VnMegaUrban => 9f + ResidentialFloorPlan.TowerShellHeight(Math.Max(92f, baseHeight - 9f), 28 + style * 3, level),
                _ => ResidentialFloorPlan.ForLevel(ResidentialFloorPlan.LegacyBaseStoreys(home.Model, home.Density), level).TotalStoreys * ResidentialStorey
            };
        }

        internal static int ZoneStoreys(Density density) => density == Density.High ? 6 : 5;

        private static float ZonedHeight(CellType type, Density density, int level) => type switch
        {
            CellType.Residential => ((density == Density.Low ? 2 : ZoneStoreys(density)) + Math.Max(0, level - 1)) * ResidentialStorey,
            CellType.Commercial => CommercialGround + (ZoneStoreys(density) - 1) * CommercialStorey,
            _ => IndustrialHall
        };

        internal static float MarketHeight(BuildingModel model) =>
            BuildingCatalog.Get(model).Height * CatalogHeightScale(model, CellType.Commercial);

        internal static float CatalogHeightScale(BuildingModel model, CellType type) => model switch
        {
            BuildingModel.TubeHouse => 1f,
            _ when BuildingRules.IsVietnamIndustrial(model) => 1f,
            _ when BuildingRules.IsVietnamCommercial(model) => 1f,
            _ when BuildingRules.IsVietnamResidential(model) => 1f,
            _ when BuildingRules.IsUniqueLandmark(model) => 1f,
            _ when BuildingRules.IsEmergencyShelter(model) => 1f,
            BuildingModel.Office or BuildingModel.OfficeTower => CommercialGround / .91f,
            _ when BuildingRules.IsZoneBuildingType(type) => type == CellType.Residential ? 3f : 2.5f,
            _ when ServiceCatalog.HasHelipad(model) => 2.2f,
            _ when model is BuildingModel.Clinic or BuildingModel.PolicePost or BuildingModel.FireStationSmall => 2.2f,
            BuildingModel.LargeWaterPump or BuildingModel.WastewaterWorks => IndustrialHall / 1.3f,
            _ when type == CellType.PowerPlant => 2f,
            _ => 1f
        };

        private static (byte Width, byte Depth) DevelopmentCells(CellType type, Density density) =>
            type == CellType.Residential && density == Density.Low ? ((byte)2, (byte)ZoneStripSystem.MinimumDevelopmentDepth) :
            ((byte)((type == CellType.Residential ? 3 : 4) + (int)density), (byte)(ZoneStripSystem.MinimumDevelopmentDepth + (int)density));

        internal static (float Width, float Depth) ManualDimensions(BuildingModel model) =>
            ManualDimensions(model, model == BuildingModel.Default ? CellType.Residential : BuildingCatalog.Get(model).Type,
                BuildingCatalog.DensityOf(model));

        // Physical sites only. Service capacity and prices still use the original rule lot.
        internal static (float Width, float Depth) ExpandedSite(BuildingModel model) => model switch
        {
            BuildingModel.BusStop => (8, 4),
            BuildingModel.MetroStation => (16, 12),
            BuildingModel.Harbor => (32, 24),
            BuildingModel.RiceFarm or BuildingModel.VegetableFarm => (24, 20),
            BuildingModel.ClockTower => (12, 12),
            BuildingModel.Plaza => (32, 32),
            BuildingModel.SmallPark => (16, 16),
            _ => default
        };

        private static (float Width, float Depth) ManualDimensions(BuildingModel model, CellType type, Density density)
        {
            var site = ExpandedSite(model);
            if (site.Width > 0) return site;
            if (SchoolCatalog.TryGet(model, out var school))
                return (school.Width, school.Depth);
            if (model != BuildingModel.CargoPort && CampusCatalog.TryGet(model, out var campus))
                return (campus.WidthM, campus.DepthM);
            if (model == BuildingModel.TubeHouse)
                return (ZoneStripSystem.ZoneUnit, TubeHouseMaxDepthCells * ZoneStripSystem.ZoneUnit);
            if (BuildingRules.IsMarket(model) || BuildingRules.IsVietnamIndustrial(model) || BuildingRules.IsVietnamCommercial(model) || BuildingRules.IsVietnamResidential(model) || BuildingRules.IsUniqueLandmark(model) || BuildingRules.IsEmergencyShelter(model))
            {
                var fp = BuildingCatalog.Footprint(model);
                return (fp.Width * ZoneStripSystem.ZoneUnit, fp.Depth * ZoneStripSystem.ZoneUnit);
            }
            if (BuildingRules.IsZoneBuildingType(type))
            {
                var lotDensity = model == BuildingModel.RowHouse ? Density.Low : density;
                var cells = DevelopmentCells(type, lotDensity);
                return (cells.Width * ZoneStripSystem.ZoneUnit, cells.Depth * ZoneStripSystem.ZoneUnit);
            }
            // Stations, shore buildings and custom shapes retain their connection geometry.
            var size = CatalogLot(model);
            float unit = ServiceCatalog.HasHelipad(model) ||
                model is BuildingModel.Clinic or BuildingModel.PolicePost or BuildingModel.FireStationSmall ? 8f : 4f;
            return (size.Width * unit, size.Depth * unit);
        }

        private static BuildingFootprint CatalogLot(BuildingModel model) => model == BuildingModel.RailStation
            ? new BuildingFootprint(3, 2) : BuildingCatalog.Footprint(model);

        public static bool NeedsShore(BuildingModel m) => BuildingCatalog.NeedsShore(m) ||
            BuildingRules.IsMarinePort(m) || m == BuildingModel.LargeWaterPump || m == BuildingModel.WastewaterWorks;
        public static bool NeedsRoad(BuildingModel m) =>
            m != BuildingModel.WindPlant && m != BuildingModel.WaterPump && m != BuildingModel.LargeWaterPump &&
            m != BuildingModel.SewagePlant && m != BuildingModel.WastewaterWorks;

        private static BuildingEntity Create(BuildingModel m, bool starterSewage = false)
        {
            var data = BuildingCatalog.Get(m);
            var type = m == BuildingModel.Default ? CellType.Residential : data.Type;
            var density = BuildingCatalog.DensityOf(m);
            var size = ManualDimensions(m, type, density);
            // These two retail models retain their original economic unit regardless of physical frontage.
            var ruleLot = m is BuildingModel.Market or BuildingModel.NightMarket ? new BuildingFootprint(1, 1) : CatalogLot(m);
            if (starterSewage && m == BuildingModel.SewagePlant)
            {
                ruleLot = BuildingCatalog.StarterSewageLot;
                size = (ruleLot.Width * ZoneStripSystem.ZoneUnit, ruleLot.Depth * ZoneStripSystem.ZoneUnit);
            }
            float utilityHeight = BuildingCatalog.MetricUtilityHeight(m);
            float height = m == BuildingModel.Default ? ZonedHeight(type, density, 1) :
                utilityHeight > 0 ? utilityHeight : data.Height * CatalogHeightScale(m, type);
            return new BuildingEntity
            {
                Model = m,
                Type = type,
                Width = size.Width,
                Depth = size.Depth,
                RuleLotWidth = (byte)ruleLot.Width,
                RuleLotDepth = (byte)ruleLot.Depth,
                Height = height,
                Density = density,
                Level = 1
            };
        }

        private static int Cost(BuildingEntity b) => b.ExtensionKind != BuildingExtensionKind.None && b.ExtensionKind != BuildingExtensionKind.FarmField && b.ExtensionKind != BuildingExtensionKind.SchoolWing ? CampusCatalog.ExtensionCost(b.ExtensionKind, b.Model) : b.ParentBuildingId.IsValid && b.Type == CellType.School
            ? BuildingRules.SchoolWing(b.Model).Cost : b.Type == CellType.FarmField ? BuildingRules.FarmFieldCost : b.Model == BuildingModel.Default ? BuildingRules.ZoneCost : BuildingCatalog.Get(b.Model).Cost;

        internal int QuoteDemolitionRefund(EntityId id)
        {
            if (Sandbox || !_entities.TryGet(id, out var building) || building.Collapsed) return 0;
            int cost = building.OwnerParcel.IsValid ? 0 : Cost(building);
            if (CountExtensions(id) == 0) return cost / 2;

            _entities.CopyAliveIds(_slotCheckIds);
            foreach (var childId in _slotCheckIds)
            {
                ref var child = ref _entities.GetRef(childId);
                if (child.ParentBuildingId == id) cost += Cost(child);
            }
            return cost / 2;
        }

        public byte PickStyleContinuous(Vec2 p)
        {
            _index.QueryRadius(p, 24, _hits);
            int mask = 0;
            foreach (var id in _hits) mask |= 1 << _entities.GetRef(id).Style;
            for (byte i = 0; i < 3; i++) if ((mask & (1 << i)) == 0) return i;
            return 0;
        }

        private static RoadAccessPoint Access(RoadEdge edge, float s, sbyte side)
        {
            edge.Curve.SampleAtDistance(s, out var p, out var t);
            Vec2 n = new Vec2(t.X, t.Z).Normalized.PerpRight * side;
            float w = RoadProfile.Get(edge).HalfWidth;
            return new RoadAccessPoint
            {
                EdgeId = edge.Id,
                Side = side,
                Distance = s,
                RoadPoint = new Vec3(p.X + n.X * w, p.Y, p.Z + n.Z * w),
                OutwardNormal = new Vec3(n.X, 0, n.Z)
            };
        }

        internal RoadAccessPoint FindNearbyRoadAccess(Vec2 p, float radius, float centerToCurb = 0)
        {
            RoadAccessPoint access = default;
            // Indexed bounds already include the road half-width. Allow 1 cm for round-trip float error.
            float curbReach = centerToCurb > 0 ? centerToCurb + .01f : 0;
            _roads.QueryEdgesInRadius(p, Math.Max(radius, curbReach), _hits);
            float best = float.PositiveInfinity;
            foreach (var id in _hits)
            {
                _roads.TryGetEdge(id, out var edge);
                if (edge.Elevation != RoadElevationMode.Ground || !RoadProfile.Get(edge.Kind).AllowsZoning) continue;
                float s = edge.Curve.ClosestPoint(p, out float t, out float d);
                float limit = curbReach > 0 ? Math.Max(radius, curbReach + RoadProfile.Get(edge).HalfWidth) : radius;
                if (d >= best || d > limit * limit) continue;
                var point = edge.Curve.Evaluate(t);
                var tangent = edge.Curve.Tangent(t);
                sbyte side = (sbyte)(Vec2.Dot(p - new Vec2(point.X, point.Z), new Vec2(tangent.X, tangent.Z).PerpRight) >= 0 ? 1 : -1);
                access = Access(edge, s, side);
                best = d;
            }
            return access;
        }

        internal void RefreshStaleRoadAccess(List<EntityId> ids)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                ref var b = ref _entities.GetRef(ids[i]);
                ReattachStaleRoadAccess(ref b);
            }
        }

        internal bool ReattachStaleRoadAccess(ref BuildingEntity b, bool updateParent = true)
        {
            if (CampusCatalog.RoadsideShed(b))
            {
                if (b.Access.IsValid && _roads.TryGetEdge(b.Access.EdgeId, out _)) return false;
                var gate = FindFrontageAccess(b);
                if (gate.Equals(b.Access)) return false;
                b.Access = gate;
                if (updateParent) Notify(b.Id);
                return true;
            }
            if (b.ParentBuildingId.IsValid)
            {
                if (b.ParentBuildingId != b.Id && _entities.IsAlive(b.ParentBuildingId))
                {
                    ref var parent = ref _entities.GetRef(b.ParentBuildingId);
                    var access = parent.Access;
                    if (!parent.ParentBuildingId.IsValid)
                    {
                        if (updateParent)
                        {
                            ReattachStaleRoadAccess(ref parent);
                            access = parent.Access;
                        }
                        else
                        {
                            var copy = parent;
                            ReattachStaleRoadAccess(ref copy, updateParent: false);
                            access = copy.Access;
                        }
                    }
                    if (access.IsValid)
                    {
                        if (b.Access.EdgeId == access.EdgeId &&
                            b.Access.Distance == access.Distance &&
                            b.Access.Side == access.Side)
                            return false;
                        b.Access = access;
                        return true;
                    }
                }
                if (b.Access.IsValid && !_roads.TryGetEdge(b.Access.EdgeId, out _))
                {
                    b.Access = default;
                    return true;
                }
                return false;
            }

            bool hasAccess = b.Access.IsValid;
            if (hasAccess && _roads.TryGetEdge(b.Access.EdgeId, out _)) return false;
            if (!NeedsRoad(b.Model))
            {
                var access = FindFrontageAccess(b);
                if (access.Equals(b.Access)) return false;
                b.Access = access;
                if (updateParent) Notify(b.Id);
                return true;
            }

            const float MaxBoundaryDistance = 14f;
            RoadAccessPoint found = default;

            if (hasAccess)
            {
                var oldCurb = new Vec2(b.Access.RoadPoint.X, b.Access.RoadPoint.Z);
                _roads.QueryEdgesInRadius(oldCurb, 16f, _hits);
                found = PickNearestRoadAccessToFootprint(b.Footprint, oldCurb, MaxBoundaryDistance);
            }

            if (!found.IsValid)
            {
                _roads.QueryEdgesInBounds(b.Footprint.GetBounds().Expand(MaxBoundaryDistance + 2f), _hits);
                found = PickNearestRoadAccessToFootprint(b.Footprint, b.Footprint.Center, MaxBoundaryDistance);
            }

            if (!found.IsValid && !hasAccess) return false;
            b.Access = found;
            // TubeHouse meshes keep the old curb until the renderer hears about the new access.
            if (updateParent && b.Model == BuildingModel.TubeHouse) Notify(b.Id);
            return true;
        }

        // Match the manual 1 m setback plus its three curved-road retries. Only probe the actual entrance.
        private RoadAccessPoint FindFrontageAccess(in BuildingEntity b)
        {
            const float maxGap = 4f;
            var box = b.Footprint;
            var facing = box.Axis.PerpLeft;
            var gate = box.Center + facing * box.HalfDepth;
            bool campus = CampusCatalog.TryLayout(b, out var layout) && layout.ParkingSpots > 0;
            if (campus) gate = CampusCatalog.GatePoint(box, layout.Entrance);
            var access = FindNearbyRoadAccess(gate, RoadSnapRadius);
            if (!access.IsValid || Vec2.Dot(facing, new Vec2(access.OutwardNormal.X, access.OutwardNormal.Z)) > -.5f)
                return default;
            var curb = new Vec2(access.RoadPoint.X, access.RoadPoint.Z);
            var gap = curb - gate;
            if (gap.LengthSq > maxGap * maxGap || Vec2.Dot(facing, gap) < -Geometry2D.Tolerance) return default;
            if (campus && layout.Exit.HasValue && !TryConnectGate(box, layout.Exit.Value, access, 1, out _))
                return default;

            return ClearEntrance(gate, curb, b.Id) ? access : default;
        }

        private bool ClearEntrance(Vec2 gate, Vec2 curb, EntityId owner)
        {
            var gap = curb - gate;
            // O(k) over the local spatial query, reusing scratch storage on topology changes.
            _index.QueryBounds(new Bounds2D(Math.Min(gate.X, curb.X), Math.Min(gate.Z, curb.Z),
                Math.Max(gate.X, curb.X), Math.Max(gate.Z, curb.Z)).Expand(Geometry2D.Tolerance), _hits);
            foreach (var id in _hits)
            {
                ref var other = ref _entities.GetRef(id);
                if (id == owner || owner.IsValid && other.ParentBuildingId == owner) continue;
                var blocker = other.Footprint;
                var start = gate - blocker.Center;
                var side = blocker.Axis.PerpLeft;
                float near = 0, far = 1;
                if (Clip(Vec2.Dot(start, blocker.Axis), Vec2.Dot(gap, blocker.Axis), -blocker.HalfWidth, blocker.HalfWidth, ref near, ref far) &&
                    Clip(Vec2.Dot(start, side), Vec2.Dot(gap, side), -blocker.HalfDepth, blocker.HalfDepth, ref near, ref far))
                    return false;
            }
            return true;
        }

        private RoadAccessPoint PickNearestRoadAccessToFootprint(in Obb2D footprint, Vec2 queryPoint, float maxBoundaryDistance)
        {
            RoadAccessPoint access = default;
            if (_hits.Count == 0) return access;
            _hits.Sort();
            float maxDistSq = maxBoundaryDistance * maxBoundaryDistance;
            float bestCurbDistSq = float.PositiveInfinity;
            float bestQueryDistSq = float.PositiveInfinity;
            for (int i = 0; i < _hits.Count; i++)
            {
                if (!_roads.TryGetEdge(_hits[i], out var edge)) continue;
                if (edge.Elevation != RoadElevationMode.Ground || !RoadProfile.Get(edge.Kind).AllowsZoning) continue;
                float s = edge.Curve.ClosestPoint(queryPoint, out float t, out _);
                var point = edge.Curve.Evaluate(t);
                var tangent = edge.Curve.Tangent(t);
                var road2D = new Vec2(point.X, point.Z);
                sbyte side = (sbyte)(Vec2.Dot(footprint.Center - road2D, new Vec2(tangent.X, tangent.Z).PerpRight) >= 0 ? 1 : -1);
                var candidate = Access(edge, s, side);
                var curb2D = new Vec2(candidate.RoadPoint.X, candidate.RoadPoint.Z);
                float curbDistSq = footprint.DistanceSqToPoint(curb2D);
                if (curbDistSq > maxDistSq) continue;
                float queryDistSq = Vec2.DistanceSq(curb2D, queryPoint);
                if (curbDistSq < bestCurbDistSq - 1e-4f ||
                    (MathF.Abs(curbDistSq - bestCurbDistSq) <= 1e-4f && queryDistSq < bestQueryDistSq))
                {
                    bestCurbDistSq = curbDistSq;
                    bestQueryDistSq = queryDistSq;
                    access = candidate;
                }
            }
            return access;
        }

        public bool TryQuoteManualPlacement(BuildingModel model, Vec2 p, float yaw, float setback, out BuildingEntity b)
            => TryQuoteManualPlacement(model, p, yaw, setback, out b, out _);

        internal bool TryQuoteManualPlacement(BuildingModel model, Vec2 p, float yaw, float setback,
            out BuildingEntity b, out BuildingPlacementFailure failure, bool freightStation = false, byte residentialStyleChoice = 0,
            bool starterSewage = false)
        {
            bool valid = TryQuoteManualSite(model, p, yaw, setback, out b, out failure, freightStation, starterSewage);
            ApplyManualResidentialStyle(ref b, residentialStyleChoice);
            return valid;
        }

        private static void ApplyManualResidentialStyle(ref BuildingEntity building, byte choice)
        {
            if (building.Type != CellType.Residential ||
                !BuildingStyleCatalog.TryGetResidentialStyle(building.Model, choice, out byte style)) return;
            building.Style = style;
            building.Height = ResidentialShellHeight(building);
        }

        // Keep the authored V5 parcels and deterministic placement order when rebuilding its asset.
        internal bool TryQuoteDemoStation(Vec2 point, float yaw, bool freight, out BuildingEntity station)
        {
            station = Create(BuildingModel.RailStation);
            station.Width = 12;
            station.Depth = 8;
            station.FreightStation = freight;
            return TryQuoteSite(point, yaw, 1, ref station, out _);
        }

        internal BuildingPlacementUndo PlaceDemoStation(BuildingEntity station) => CommitManual(station);

        private bool TryQuoteManualSite(BuildingModel model, Vec2 p, float yaw, float setback,
            out BuildingEntity b, out BuildingPlacementFailure failure, bool freightStation, bool starterSewage)
        {
            b = Create(model, starterSewage);
            if (model == BuildingModel.RailStation && freightStation)
                b.FreightStation = true;
            return TryQuoteSite(p, yaw, setback, ref b, out failure);
        }

        internal bool BypassPollutionSeparation { get; set; }
        internal readonly List<EntityId> PollutionQueryScratch = new List<EntityId>();

        internal bool PollutionViolation(in BuildingEntity building, out EntityId blocking, out float distance,
            out BuildingPlacementFailure failure, EntityId ignore = default, EntityId extensionOwner = default, bool small = false) =>
            PollutionSeparationRules.FindNearestViolation(building, PollutionSeparationRules.FootprintRadius(building.Footprint),
                this, _districts, ignore, extensionOwner, small || building.IsSmallIndustrialWorkshop,
                out blocking, out distance, out failure);

        private bool TryQuoteSite(Vec2 p, float yaw, float setback, ref BuildingEntity b,
            out BuildingPlacementFailure failure, EntityId moveGroup = default, bool charge = true,
            bool oppositeSide = false, EntityId extensionOwner = default)
        {
            if (!TryQuoteSiteGeometry(p, yaw, setback, ref b, out failure, moveGroup, charge, oppositeSide))
            {
                if (b.Model == BuildingModel.ForestryDepot && b.Access.IsValid &&
                    (Terrain.Resources?.ForestNear(b.Footprint.Center) ?? -1) < 0)
                    failure = BuildingPlacementFailure.NeedsForest;
                return false;
            }
            if (b.Model == BuildingModel.ForestryDepot && (Terrain.Resources?.ForestNear(b.Footprint.Center) ?? -1) < 0)
            {
                failure = BuildingPlacementFailure.NeedsForest;
                return false;
            }
            return !PollutionViolation(b, out _, out _, out failure, moveGroup, extensionOwner);
        }

        private bool TryQuoteSiteGeometry(Vec2 p, float yaw, float setback, ref BuildingEntity b,
            out BuildingPlacementFailure failure, EntityId moveGroup = default, bool charge = true, bool oppositeSide = false)
        {
            var model = b.Model;
            failure = BuildingPlacementFailure.InvalidSite;
            if ((uint)model > (uint)BuildingModel.UrbanMiddleSchool || !float.IsFinite(p.X) || !float.IsFinite(p.Z) ||
                !float.IsFinite(yaw) || !(setback >= 0) || !float.IsFinite(setback)) return false;
            if (!moveGroup.IsValid && BuildingCatalog.IsUnique(model) && HasBuildingOfModel(model))
            {
                failure = BuildingPlacementFailure.AlreadyBuilt;
                return false;
            }
            if (NeedsShore(model)) return TryQuoteShorePlacement(p, yaw, setback, ref b, out failure, moveGroup, charge);
            if (NeedsRoad(model))
            {
                // Preserve the wider pick tolerance for large facilities on narrow streets.
                float radius = BuildingCatalog.MetricUtilityHeight(b.Model) > 0 || BuildingRules.IsDeathcare(b.Model) ||
                    b.Model == BuildingModel.LargeRailStation || BuildingRules.IsAirport(b.Model) || BuildingRules.IsUniqueLandmark(b.Model) || BuildingRules.IsEmergencyShelter(b.Model)
                    ? Math.Max(RoadSnapRadius, b.Depth * .5f + 8f) : RoadSnapRadius;
                // Match QuoteAtRoad: the snapped center is half a footprint plus the setback from the curb.
                var access = FindNearbyRoadAccess(p, radius + setback, b.Depth * .5f + setback);
                if (access.IsValid)
                {
                    if (oppositeSide && _roads.TryGetEdge(access.EdgeId, out var edge))
                        access = Access(edge, access.Distance, (sbyte)-access.Side);
                    if (QuoteAtRoad(ref b, access, setback, out var roadIssue, moveGroup, charge)) return true;
                    // On curved roads, wide buildings (e.g. ParkingLot) can clip the curb at the base setback.
                    if (roadIssue == CampusIssue.Road && (!charge || AvailableFunds >= Cost(b)))
                    {
                        for (int extra = 1; extra <= 3; extra++)
                        {
                            var retry = b;
                            if (QuoteAtRoad(ref retry, access, setback + extra, out _, moveGroup, charge))
                            {
                                b = retry;
                                return true;
                            }
                        }
                    }
                    failure = charge && AvailableFunds < Cost(b) ? BuildingPlacementFailure.InsufficientFunds : roadIssue switch
                    {
                        CampusIssue.Road => BuildingPlacementFailure.Road,
                        CampusIssue.Slope => BuildingPlacementFailure.Slope,
                        CampusIssue.Water => BuildingPlacementFailure.Water,
                        CampusIssue.Blocked => BuildingPlacementFailure.Blocked,
                        CampusIssue.OutsideMap => BuildingPlacementFailure.OutsideMap,
                        CampusIssue.Rail => BuildingPlacementFailure.Rail,
                        CampusIssue.None => BuildingPlacementFailure.Gate,
                        _ => BuildingPlacementFailure.InvalidSite
                    };
                    return false;
                }
                failure = BuildingPlacementFailure.NeedsRoad;
                return false;
            }
            SetPlacementPose(ref b, p, yaw);
            if (Prepare(ref b, out _, charge, moveGroup)) return true;
            if (charge && AvailableFunds < Cost(b)) failure = BuildingPlacementFailure.InsufficientFunds;
            return false;
        }

        private bool QuoteAtRoad(ref BuildingEntity b, RoadAccessPoint access, float setback, out CampusIssue issue,
            EntityId moveGroup = default, bool charge = true)
        {
            issue = CampusIssue.None;
            b.Access = access;
            var normal = new Vec2(access.OutwardNormal.X, access.OutwardNormal.Z);
            var center = new Vec2(access.RoadPoint.X, access.RoadPoint.Z) + normal * (setback + b.Depth / 2);
            SetPlacementPose(ref b, center, MathF.Atan2(-normal.X, -normal.Z));
            bool hasGates = CampusCatalog.TryLayout(b, out var campus) && campus.ParkingSpots > 0;
            if (hasGates)
            {
                if (!TryConnectGate(b.Footprint, campus.Entrance, access, setback, out b.Access)) return false;
                if (campus.Exit.HasValue && !TryConnectGate(b.Footprint, campus.Exit.Value, access, setback, out _)) return false;
            }
            if (!Prepare(ref b, out issue, charge, moveGroup)) return false;
            var entrance = hasGates ? CampusCatalog.GatePoint(b.Footprint, campus.Entrance) :
                center - normal * (b.Depth * .5f);
            var curb = new Vec2(b.Access.RoadPoint.X, b.Access.RoadPoint.Z);
            if (ClearEntrance(entrance, curb, moveGroup)) return true;
            issue = CampusIssue.Blocked;
            return false;
        }

        private bool TryConnectGate(in Obb2D box, CampusGate gate, RoadAccessPoint centerAccess,
            float setback, out RoadAccessPoint connected)
        {
            var point = CampusCatalog.GatePoint(box, gate);
            connected = FindNearbyRoadAccess(point, RoadSnapRadius + setback);
            return connected.IsValid && Vec3.Dot(connected.OutwardNormal, centerAccess.OutwardNormal) > .5f &&
                Vec2.DistanceSq(point, new Vec2(connected.RoadPoint.X, connected.RoadPoint.Z)) <= (setback + 2) * (setback + 2);
        }

        private bool TryQuoteShorePlacement(Vec2 p, float yaw, float setback, ref BuildingEntity b,
            out BuildingPlacementFailure failure, EntityId moveGroup, bool charge)
        {
            failure = BuildingPlacementFailure.InvalidSite;
            if (charge && AvailableFunds < Cost(b))
            {
                failure = BuildingPlacementFailure.InsufficientFunds;
                return false;
            }
            bool marinePort = BuildingRules.IsMarinePort(b.Model);
            bool shoreUtility = BuildingCatalog.HasShoreUtilityPipes(b.Model);
            float snapRadius = marinePort || shoreUtility ? Math.Max(RoadSnapRadius, b.Depth * 0.5f + 12f) : RoadSnapRadius;
            var access = FindNearbyRoadAccess(p, snapRadius);
            if (access.IsValid)
            {
                if (QuoteAtRoad(ref b, access, setback, out _, moveGroup, charge)) return true;
                _roads.TryGetEdge(access.EdgeId, out var edge);
                float backward = Math.Min(snapRadius, access.Distance);
                float forward = Math.Min(snapRadius, edge.Length - access.Distance);
                // Search outwards in one-metre steps, including the ends of the search interval.
                for (int offset = 1; offset <= MathF.Ceiling(Math.Max(backward, forward)); offset++)
                {
                    if (offset - 1 < backward && QuoteAtRoad(ref b,
                        Access(edge, access.Distance - Math.Min(offset, backward), access.Side), setback, out _, moveGroup, charge)) return true;
                    if (offset - 1 < forward && QuoteAtRoad(ref b,
                        Access(edge, access.Distance + Math.Min(offset, forward), access.Side), setback, out _, moveGroup, charge)) return true;
                }
            }

            b.Access = default;
            if (NeedsRoad(b.Model))
            {
                failure = access.IsValid ? BuildingPlacementFailure.NeedsShore : BuildingPlacementFailure.NeedsRoad;
                return false;
            }
            SetPlacementPose(ref b, p, yaw);
            var candidate = b;
            float limit = Math.Min(Terrain.WorldSize, _roads.WorldSize);
            Span<Vec2> corners = stackalloc Vec2[4];
            Span<float> inlandOffsets = stackalloc float[3];
            int offsetCount = 1;
            inlandOffsets[0] = 0f;
            if (marinePort)
            {
                inlandOffsets[0] = Math.Max(0f, candidate.Depth * 0.5f - 6f);
                inlandOffsets[1] = 0f;
                inlandOffsets[2] = candidate.Depth * 0.5f;
                offsetCount = 3;
            }
            if (shoreUtility)
            {
                inlandOffsets[1] = Math.Max(0, candidate.Depth * .5f - Terrain.VertexSpacing * .5f);
                inlandOffsets[2] = candidate.Depth * .5f + Terrain.VertexSpacing * .5f;
                offsetCount = 3;
            }
            int bestScore = 0;
            failure = BuildingPlacementFailure.NeedsShore;
            for (int turn = 0; turn < 8; turn++)
            {
                float turnYaw = yaw + turn * (MathF.PI / 4);
                var inland = new Vec2(MathF.Sin(turnYaw), MathF.Cos(turnYaw));
                for (int oi = 0; oi < offsetCount; oi++)
                {
                    var center = p + inland * inlandOffsets[oi];
                    SetPlacementPose(ref candidate, center, turnYaw);
                    candidate.Footprint.GetCorners(corners);
                    int score = 0;
                    if (UsesDeepBerth(candidate.Model))
                        score = HasDeepBerth(candidate) ? 6 : 0;
                    else if (shoreUtility)
                        score = HasUtilityWaterAccess(candidate, limit) ? 6 : 0;
                    else
                        for (int i = 0; i < corners.Length; i++)
                            if (TouchesShore(corners[i], center, limit)) score += i < 2 ? 3 : -1;
                    if (score <= bestScore) continue;
                    failure = BuildingPlacementFailure.InvalidSite;
                    if (!Prepare(ref candidate, out _, charge, moveGroup)) continue;
                    b = candidate;
                    bestScore = score;
                    if (bestScore == 6) return true;
                }
            }
            return bestScore > 0;
        }

        private static void SetPlacementPose(ref BuildingEntity b, Vec2 p, float yaw)
        {
            b.YawRadians = yaw;
            b.Footprint = Obb2D.FromAngle(p, b.Width / 2, b.Depth / 2, -yaw);
        }

        private byte PickTubeHouseStyle(Vec2 p)
        {
            _index.QueryRadius(p, 5.5f, _hits);
            int mask = 0;
            foreach (var id in _hits)
            {
                ref var other = ref _entities.GetRef(id);
                if (other.Style < 4) mask |= 1 << other.Style;
            }
            int start = _entities.Count & 3;
            for (int i = 0; i < 4; i++)
            {
                byte candidate = (byte)((start + i) & 3);
                if ((mask & (1 << candidate)) == 0) return candidate;
            }
            return (byte)start;
        }

        private byte PickVietnamResidentialStyle(Vec2 p, BuildingModel model, float searchRadius)
        {
            int count = BuildingStyleCatalog.ResidentialCount(model);
            _index.QueryRadius(p, searchRadius, _hits);
            int mask = 0;
            foreach (var id in _hits)
            {
                ref var other = ref _entities.GetRef(id);
                if (other.Model == model && other.Style < count) mask |= 1 << other.Style;
            }
            int start = _entities.Count % count;
            for (int i = 0; i < count; i++)
            {
                byte candidate = (byte)((start + i) % count);
                if ((mask & (1 << candidate)) == 0) return candidate;
            }
            return (byte)start;
        }

        private bool Prepare(ref BuildingEntity b, bool charge = true) => Prepare(ref b, out _, charge);

        private bool Prepare(ref BuildingEntity b, out CampusIssue issue, bool charge = true, EntityId moveGroup = default)
        {
            issue = CampusIssue.None;
            Vec2 p = b.Footprint.Center;
            if (b.Model == BuildingModel.ForestryDepot && (Terrain.Resources?.ForestNear(p) ?? -1) < 0)
                return false;
            float groundY = Terrain.SampleHeight(p.X, p.Z);
            if (!b.ParentBuildingId.IsValid && BuildingRules.IsMarinePort(b.Model) && groundY < 0.35f)
            {
                var inland = b.Footprint.Center + b.Footprint.Axis.PerpLeft * (b.Footprint.HalfDepth * 0.75f);
                float inlandY = Terrain.SampleHeight(inland.X, inland.Z);
                groundY = Math.Max(0.5f, inlandY);
            }
            b.Position = new Vec3(p.X, groundY, p.Z);
            b.Style = b.Model == BuildingModel.TubeHouse
                ? PickTubeHouseStyle(p)
                : BuildingRules.IsVietnamResidential(b.Model)
                    ? PickVietnamResidentialStyle(p, b.Model, MathF.Max(b.Width, b.Depth) + 16f)
                    : b.Type == CellType.Residential && b.Model != BuildingModel.Default
                        ? PickVietnamResidentialStyle(p, b.Model, MathF.Max(b.Width, b.Depth) + 16f)
                        : PickStyleContinuous(p);
            if (b.Type == CellType.Residential) b.Height = ResidentialShellHeight(b);
            if (charge && AvailableFunds < Cost(b))
            {
                issue = CampusIssue.Funds;
                return false;
            }
            return Fits(b, out issue, moveGroup);
        }

        private bool Fits(BuildingEntity b) => Fits(b,out _);

        private bool Fits(BuildingEntity b, out CampusIssue issue, EntityId moveGroup = default)
        {
            if (ObstructsRail(b) || CampusCatalog.RoadsideStation(b) && IntersectsExistingTrack(b))
            { issue = CampusIssue.Rail; return false; }
            if (CampusCatalog.RoadsideStation(b) || CampusCatalog.RoadsideShed(b))
            {
                issue = CampusIssue.Road;
                if (!HasStationFrontage(b, moveGroup)) return false;
            }
            issue = CampusIssue.OutsideMap;
            var box = b.Footprint;
            Span<Vec2> corners = stackalloc Vec2[4];
            box.GetCorners(corners);
            ReadOnlySpan<Vec2> shape = b.CustomPolygon == null ? corners : b.CustomPolygon;
            float limit = Math.Min(Terrain.WorldSize, _roads.WorldSize);
            bool marinePort = (!b.ParentBuildingId.IsValid && BuildingRules.IsMarinePort(b.Model)) || b.ExtensionKind == BuildingExtensionKind.MarinaPierWing;
            var outward = box.Axis.PerpRight;
            float maxSlope = marinePort ? ZoneStripSystem.MaxSlope * 2.2f : ZoneStripSystem.MaxSlope;
            bool shore = false;
            foreach (var v in shape)
            {
                if (!(v.X >= 0 && v.X <= limit && v.Z >= 0 && v.Z <= limit)) return false;
                bool isLand = Terrain.IsLand(v.X, v.Z);
                if (!isLand)
                {
                    bool seawardCorner = marinePort && Vec2.Dot(v - box.Center, outward) > 0f;
                    if (!seawardCorner) { issue = CampusIssue.Water; return false; }
                    shore = true;
                }
                else if (Terrain.SampleSlope(v.X, v.Z) > maxSlope) { issue = CampusIssue.Slope; return false; }
                shore |= TouchesShore(v, box.Center, limit);
            }
            if (!b.ParentBuildingId.IsValid && NeedsShore(b.Model))
            {
                bool waterAccess = BuildingCatalog.HasShoreUtilityPipes(b.Model) ? HasUtilityWaterAccess(b, limit) :
                    UsesDeepBerth(b.Model) ? HasDeepBerth(b) : shore;
                // Check the actual pier tip instead of extrapolating the two dry corners.
                if (b.Model == BuildingModel.Harbor && b.Width == ExpandedSite(b.Model).Width &&
                    Terrain.TerrainRevision != 0)
                {
                    var pier = box.Center + outward * (box.HalfDepth + 8);
                    waterAccess = !Terrain.IsLand(pier.X, pier.Z) && HasDeepBerth(b);
                }
                if (!waterAccess) return false;
            }
            var bounds = box.GetBounds();
            // Hermite terrain can have a horizontal tangent at a sharp peak. Sample the spans too.
            float spacing = marinePort ? Terrain.VertexSpacing : Terrain.VertexSpacing * .5f;
            int totalSamples = 0, landSamples = 0;
            for (int x = (int)MathF.Ceiling(bounds.MinX / spacing); x * spacing <= bounds.MaxX; x++)
                for (int z = (int)MathF.Ceiling(bounds.MinZ / spacing); z * spacing <= bounds.MaxZ; z++)
                {
                    var vertex = new Vec2(x * spacing, z * spacing);
                    if (!(b.CustomPolygon == null ? box.ContainsPoint(vertex) : Geometry2D.PointInPolygon(vertex, shape))) continue;
                    totalSamples++;
                    bool isLand = Terrain.IsLand(vertex.X, vertex.Z);
                    if (isLand)
                    {
                        landSamples++;
                        if (Terrain.SampleSlope(vertex.X, vertex.Z) > maxSlope) { issue = CampusIssue.Slope; return false; }
                    }
                    else if (!marinePort)
                    {
                        issue = CampusIssue.Water;
                        return false;
                    }
                    else if (Vec2.Dot(vertex - box.Center, outward) < -box.HalfDepth * 0.25f)
                    {
                        issue = CampusIssue.Water;
                        return false;
                    }
                }
            if (marinePort && totalSamples > 0 && landSamples * 100 < totalSamples * 40)
            {
                issue = CampusIssue.Water;
                return false;
            }
            // Shared curb and parcel boundaries may touch.
            var inside = new Obb2D(box.Center, Math.Max(0, box.HalfWidth - .01f), Math.Max(0, box.HalfDepth - .01f), box.Cos, box.Sin);
            issue = CampusIssue.Road;
            if (_zones.IntersectsRoad(inside, b.CustomPolygon)) return false;
            issue = CampusIssue.Blocked;
            _index.QueryBounds(box.GetBounds(), _hits);
            foreach (var id in _hits)
            {
                if (id == b.Id) continue;
                var other = _entities.GetRef(id);
                if (moveGroup.IsValid && (id == moveGroup || other.ParentBuildingId == moveGroup)) continue;
                if (b.CustomPolygon != null && other.CustomPolygon != null)
                { if (Geometry2D.PolygonsOverlap(b.CustomPolygon, other.CustomPolygon)) return false; }
                else if (other.CustomPolygon != null)
                { if (Geometry2D.OverlapsPolygon(inside, other.CustomPolygon)) return false; }
                else if (b.CustomPolygon != null)
                { if (Geometry2D.OverlapsPolygon(other.Footprint, b.CustomPolygon)) return false; }
                else if (Geometry2D.Overlaps(inside, other.Footprint)) return false;
            }
            issue = CampusIssue.None;
            return true;
        }

        private bool UsesDeepBerth(BuildingModel model) =>
            Terrain.TerrainRevision != 0 && BuildingRules.IsMarinePort(model);

        private bool HasDeepBerth(in BuildingEntity building)
        {
            var box = building.Footprint;
            var outward = box.Axis.PerpRight;
            return HarborDockV2.TryFindChannel(Terrain, box.Center + outward * box.HalfDepth, outward, out _,
                maximumOffset: HarborDockV2.ChannelReach(building));
        }

        // +Z is the frontage. Check the actual XZ position of each outfall on the rear edge.
        private bool HasUtilityWaterAccess(in BuildingEntity building, float limit)
        {
            var box = building.Footprint;
            var mouth = box.Center + box.Axis.PerpRight * (box.HalfDepth + BuildingCatalog.UtilityPipeReach);
            int count = BuildingCatalog.UtilityPipeCount(building.Model);
            for (int i = 0; i < count; i++)
            {
                var point = mouth + box.Axis * BuildingCatalog.UtilityPipeOffset(building.Model, i);
                if (point.X < 0 || point.X > limit || point.Z < 0 || point.Z > limit ||
                    Terrain.IsLand(point.X, point.Z)) return false;
            }
            return true;
        }

        private bool TouchesShore(Vec2 corner, Vec2 center, float limit)
        {
            var outside = corner + (corner - center).Normalized * Terrain.VertexSpacing;
            return outside.X >= 0 && outside.X <= limit && outside.Z >= 0 && outside.Z <= limit &&
                !Terrain.IsLand(outside.X, outside.Z);
        }

        // The sample city already has an exact curb sample. Projecting it back onto a curve a second
        // time shifts the foundation by centimetres and changes the saved terrain grading.
        internal bool TryPlaceSampledFrontage(BuildingModel model, EntityId edgeId, float distance, sbyte side,
            out BuildingPlacementUndo command)
        {
            command = null;
            if (NeedsShore(model) || !(ParkCatalog.IsPark(model) || BuildingRules.IsFarm(model)) ||
                !_roads.TryGetEdge(edgeId, out var road) || road.Elevation != RoadElevationMode.Ground ||
                !RoadProfile.Get(road).AllowsZoning || !(distance >= 0 && distance <= road.Length) ||
                (side != 1 && side != -1)) return false;
            var curb = Access(road, distance, side);
            var touch = new Vec2(curb.RoadPoint.X + curb.OutwardNormal.X, curb.RoadPoint.Z + curb.OutwardNormal.Z);
            if (!TryQuoteManualPlacement(model, touch, 0, 1, out var building) || building.Access.EdgeId != edgeId ||
                building.Access.Side != side || MathF.Abs(building.Access.Distance - distance) > .1f) return false;
            var access = building.Access;
            if (!QuoteAtRoad(ref building, curb, 1, out _) || PollutionViolation(building, out _, out _, out _)) return false;
            building.Access = access;
            command = CommitManual(building);
            return true;
        }

        public bool TryPlaceManual(BuildingModel m, Vec2 p, float yaw, float setback, out BuildingPlacementUndo command,
            bool freightStation = false, byte residentialStyleChoice = 0, bool starterSewage = false)
        {
            command = null;
            if (!TryQuoteManualPlacement(m, p, yaw, setback, out var b, out _, freightStation, residentialStyleChoice, starterSewage)) return false;
            command = CommitManual(b);
            return true;
        }

        internal bool OverlapsRoadSite(Vec3 point, float radius)
        {
            var p = new Vec2(point.X, point.Z);
            _index.QueryBounds(new Bounds2D(p.X - radius, p.Z - radius, p.X + radius, p.Z + radius), _hits);
            foreach (var id in _hits)
            {
                ref var other = ref _entities.GetRef(id);
                if (point.Y >= other.Position.Y - 1 && point.Y < other.Position.Y + other.Height + 1 &&
                    other.Footprint.DistanceSqToPoint(p) <= radius * radius) return true;
            }
            return false;
        }

        internal bool TryQuoteDetachedAccess(BuildingModel model, Vec2 point, bool freightStation,
            out BuildingEntity building, out int buildingCost, byte residentialStyleChoice, bool starterSewage = false)
        {
            buildingCost = 0;
            building = default;
            if (NeedsRoad(model) ||
                !TryQuoteManualPlacement(model, point, 0, 1, out building, out _, freightStation, residentialStyleChoice, starterSewage) ||
                building.Access.IsValid) return false;
            buildingCost = Cost(building);
            return true;
        }

        internal bool TryPlaceDetached(BuildingModel model, Vec2 point, bool freightStation,
            byte residentialStyleChoice, out BuildingPlacementUndo command, bool starterSewage = false)
        {
            command = null;
            if (!TryQuoteDetachedAccess(model, point, freightStation, out var building, out _, residentialStyleChoice, starterSewage))
                return false;
            command = CommitManual(building);
            return true;
        }

        internal static RoadAccessPoint DetachedRoadAccess(in BuildingEntity building, RoadEdge road)
        {
            var target = building.Footprint.Center;
            if (CampusCatalog.TryLayout(building, out var campus) && campus.ParkingSpots > 0)
                target = CampusCatalog.GatePoint(building.Footprint, campus.Entrance);
            float distance = road.Curve.ClosestPoint(target, out float t, out _);
            var roadPoint = road.Curve.Evaluate(t);
            var tangent = road.Curve.Tangent(t);
            sbyte side = (sbyte)(Vec2.Dot(building.Footprint.Center - new Vec2(roadPoint.X, roadPoint.Z),
                new Vec2(tangent.X, tangent.Z).PerpRight) >= 0 ? 1 : -1);
            return Access(road, distance, side);
        }

        internal bool TryPlaceFixedShoreBuilding(BuildingModel model, Vec2 point, float yaw, out BuildingPlacementUndo command)
        {
            command = null;
            if (NeedsRoad(model) || !NeedsShore(model)) return false;
            var b = Create(model);
            SetPlacementPose(ref b, point, yaw);
            if (!Prepare(ref b) || PollutionViolation(b, out _, out _, out _)) return false;
            command = CommitManual(b);
            return true;
        }

        private BuildingPlacementUndo CommitManual(BuildingEntity b)
        {
            b.Id = _entities.Allocate();
            return Commit(b, default);
        }

        public bool TryPlaceOnParcel(EntityId edge, sbyte side, ushort col, byte width, byte depth, BuildingModel m, out BuildingPlacementUndo command)
        {
            command = null;
            return (m == BuildingModel.Default || Enum.IsDefined(typeof(BuildingModel), m)) &&
                TryPlaceOnParcel(edge, side, col, width, depth, m, false, out command);
        }

        private bool TryPlaceOnParcel(EntityId edge, sbyte side, ushort col, byte width, byte depth, BuildingModel m,
            bool grows, out BuildingPlacementUndo command, byte initialLevel = 1)
        {
            command = null;
            if (!TryQuoteParcel(edge, side, col, width, depth, m, grows, initialLevel, out var b, out var parcel)) return false;
            command = CommitParcel(b, parcel, grows);
            return true;
        }

        private bool TryQuoteParcel(EntityId edge, sbyte side, ushort col, byte width, byte depth, BuildingModel m,
            bool grows, byte initialLevel, out BuildingEntity b, out ZoneParcel parcel)
        {
            b = default;
            parcel = default;
            if (width == 1 && depth == 1) return false;
            if (BuildingRules.IsMarket(m))
            {
                var required = BuildingCatalog.Footprint(m);
                if (width != required.Width || depth != required.Depth) return false;
            }
            if (!_roads.TryGetEdge(edge, out var road) ||
                !_zones.TryPlanParcel(edge, side, col, width, depth, out parcel)) return false;
            b = Create(m);
            b.Access = Access(road, parcel.FrontageDistance, side);
            b.Footprint = parcel.Footprint;
            b.Width = 2 * parcel.Footprint.HalfWidth;
            b.Depth = 2 * parcel.Footprint.HalfDepth;
            b.RuleLotWidth = grows ? (byte)1 : width;
            b.RuleLotDepth = grows ? (byte)1 : depth;
            b.YawRadians = parcel.YawRadians;
            b.Density = parcel.Density == ZoneDensity.AutomaticResidential ? b.Density : (Density)parcel.Density;
            if (m == BuildingModel.Default)
            {
                b.Type = parcel.Category == ZoneCategory.Industrial ? CellType.Industrial : parcel.Category == ZoneCategory.Commercial ? CellType.Commercial : CellType.Residential;
                b.Height = ZonedHeight(b.Type, b.Density, b.Level);
            }
            else if (m == BuildingModel.TubeHouse)
            {
                b.Level = Math.Clamp(initialLevel, (byte)1, MaxTubeHouseLevel);
                b.Height = TubeHouseHeight(b.Level);
            }
            var category = b.Type == CellType.Residential ? ZoneCategory.Residential : b.Type == CellType.Commercial ?
                ZoneCategory.Commercial : b.Type == CellType.Industrial ? ZoneCategory.Industrial : ZoneCategory.None;
            return category == parcel.Category && Prepare(ref b, charge: !grows) &&
                !PollutionViolation(b, out _, out _, out _, small: grows && category == ZoneCategory.Industrial &&
                    parcel.Density == ZoneDensity.Low && BuildingRules.IsSmallIndustrial(m));
        }

        internal static BuildingFootprint ResidentialDevelopmentFootprint(BuildingModel model)
        {
            var size = ManualDimensions(model, CellType.Residential, BuildingCatalog.DensityOf(model));
            return new BuildingFootprint((int)(size.Width / ZoneStripSystem.ZoneUnit),
                (int)(size.Depth / ZoneStripSystem.ZoneUnit));
        }

        internal bool TryQuoteResidentialDevelopment(in ZoneSlot frontage, BuildingModel model, byte width, byte depth,
            out BuildingEntity building, out ZoneParcel parcel) =>
            TryQuoteParcel(frontage.EdgeId, frontage.Side, frontage.Col, width, depth, model, true, 1, out building, out parcel);

        internal BuildingPlacementUndo CommitParcel(BuildingEntity building, ZoneParcel parcel, bool grows)
        {
            building.Id = _entities.Allocate();
            _zones.ClaimParcel(ref parcel, building.Id);
            building.OwnerParcel = parcel.Id;
            return Commit(building, parcel, charge: !grows, record: !grows);
        }

        internal bool TryDevelop(in ZoneSlot frontage, out BuildingPlacementUndo command)
        {
            var type = frontage.Category == ZoneCategory.Residential ? CellType.Residential :
                frontage.Category == ZoneCategory.Commercial ? CellType.Commercial : CellType.Industrial;
            var size = DevelopmentCells(type, (Density)frontage.Density);
            // A shallow brush still reserves the minimum 20 m. Prefer the full depth when painted and buildable.
            for (byte depth = size.Depth; depth >= ZoneStripSystem.MinimumDevelopmentDepth; depth--)
                if (TryPlaceOnParcel(frontage.EdgeId, frontage.Side, frontage.Col, size.Width, depth,
                    BuildingModel.Default, true, out command)) return true;
            command = null;
            return false;
        }

        internal bool TryDevelopSmallIndustrial(in ZoneSlot frontage, int variant)
        {
            var model = (variant % 3) switch
            {
                0 => BuildingModel.Workshop,
                1 => BuildingModel.Factory,
                _ => BuildingModel.Warehouse
            };
            for (byte size = ZoneStripSystem.MaxWorkshopCells; size >= ZoneStripSystem.MinWorkshopCells; size--)
            {
                if (!TryQuoteParcel(frontage.EdgeId, frontage.Side, frontage.Col, size, size, model,
                    true, 1, out var building, out var parcel)) continue;
                building.Style = (byte)(variant / 3);
                building.Height = SmallIndustrialHeight(1);
                CommitParcel(building, parcel, grows: true);
                return true;
            }
            return false;
        }

        private static readonly BuildingModel[] MediumIndustrialModels =
            { BuildingModel.VnMechanicalPlant, BuildingModel.VnGarmentFactory, BuildingModel.VnLogisticsCenter };
        private static readonly BuildingModel[] HeavyIndustrialModels =
            { BuildingModel.VnFoodFactory, BuildingModel.VnElectronicsPlant, BuildingModel.VnIndustrialComplex };

        internal bool TryDevelopIndustrialCampus(in ZoneSlot frontage, int first, int unlockPopulation)
        {
            var models = frontage.Density == ZoneDensity.High ? HeavyIndustrialModels : MediumIndustrialModels;
            for (int i = 0; i < models.Length; i++)
            {
                var model = models[(first + i) % models.Length];
                if (unlockPopulation < BuildingCatalog.UnlockPopulation(model)) continue;
                var size = BuildingCatalog.Footprint(model);
                if (TryPlaceOnParcel(frontage.EdgeId, frontage.Side, frontage.Col, (byte)size.Width, (byte)size.Depth,
                    model, true, out _)) return true;
            }
            return false;
        }

        internal bool TryDevelopCommercialModel(in ZoneSlot frontage, BuildingModel model, out BuildingPlacementUndo command)
        {
            // A one-cell rule footprint can represent a full block, including HighStreet and offices.
            var size = ManualDimensions(model);
            return TryPlaceOnParcel(frontage.EdgeId, frontage.Side, frontage.Col,
                (byte)(size.Width / ZoneStripSystem.ZoneUnit), (byte)(size.Depth / ZoneStripSystem.ZoneUnit),
                model, true, out command);
        }

        internal bool TryDevelopTubeHouse(in ZoneSlot frontage, byte initialLevel, out BuildingPlacementUndo command)
        {
            byte level = Math.Clamp(initialLevel, (byte)1, MaxTubeHouseLevel);
            for (byte depth = TubeHouseMaxDepthCells; depth >= TubeHouseMinDepthCells; depth--)
                if (TryPlaceOnParcel(frontage.EdgeId, frontage.Side, frontage.Col, 1, depth,
                    BuildingModel.TubeHouse, true, out command, level)) return true;
            command = null;
            return false;
        }

        internal bool TryDevelopRuralHome(in ZoneSlot frontage, byte preferredWidthCells, out BuildingPlacementUndo command)
        {
            byte startWidth = Math.Clamp(preferredWidthCells, RuralHomeMinWidthCells, RuralHomeMaxWidthCells);
            for (int step = 0; step <= RuralHomeMaxWidthCells - RuralHomeMinWidthCells; step++)
            {
                byte width = (byte)(RuralHomeMinWidthCells + ((startWidth - RuralHomeMinWidthCells + step) %
                    (RuralHomeMaxWidthCells - RuralHomeMinWidthCells + 1)));
                for (byte depth = RuralHomeMaxDepthCells; depth >= RuralHomeMinDepthCells; depth--)
                    if (TryPlaceOnParcel(frontage.EdgeId, frontage.Side, frontage.Col, width, depth,
                        BuildingModel.VnRuralHome, true, out command)) return true;
            }
            command = null;
            return false;
        }

        internal void MigrateBuildingScale(EntityId id)
        {
            ref var building = ref _entities.GetRef(id);
            if (BuildingCatalog.HasShoreUtilityPipes(building.Model)) return;
            building.RuleLotWidth = (byte)(building.Width / ZoneStripSystem.ZoneUnit);
            building.RuleLotDepth = (byte)(building.Depth / ZoneStripSystem.ZoneUnit);
            // RestoreBuilding already set the market height in metres.
            if (BuildingRules.IsMarket(building.Model)) return;
            building.Height = building.Model == BuildingModel.Default
                ? ZonedHeight(building.Type, building.Density, building.Level)
                : building.Height * CatalogHeightScale(building.Model, building.Type);
            // Preserve saved parcels and curb connections for models whose new lots grew later.
            if (ExpandedSite(building.Model).Width > 0 || ParkCatalog.HasExpandedFootprint(building.Model) ||
                ParkCatalog.IsCulturalVenue(building.Model)) return;
            if (building.ParentBuildingId.IsValid || building.CustomPolygon != null) return;

            if (building.OwnerParcel.IsValid)
            {
                if (!_zones.TryGetParcel(building.OwnerParcel, out var old)) return;
                var cells = DevelopmentCells(building.Type, building.Density);
                byte width = Math.Max(cells.Width, old.WidthCols), depth = Math.Max(cells.Depth, old.DepthRows);
                if ((width == old.WidthCols && depth == old.DepthRows) ||
                    !_zones.TryPlanParcel(old.EdgeId, old.Side, old.StartCol, width, depth, out var plan, old.Id, id)) return;
                var resized = building;
                resized.Width = plan.Footprint.HalfWidth * 2;
                resized.Depth = plan.Footprint.HalfDepth * 2;
                resized.YawRadians = plan.YawRadians;
                resized.Footprint = plan.Footprint;
                _roads.TryGetEdge(plan.EdgeId, out var road);
                resized.Access = Access(road, plan.FrontageDistance, plan.Side);
                if (!Fits(resized)) return;
                _zones.ReleaseParcel(old.Id);
                plan.Id = old.Id;
                _zones.ClaimParcel(ref plan, id);
                ApplyMigratedFootprint(ref building, resized);
                return;
            }

            var size = ManualDimensions(building.Model, building.Type, building.Density);
            if (size.Width <= building.Width && size.Depth <= building.Depth) return;
            var expanded = building;
            expanded.Width = Math.Max(building.Width, size.Width);
            expanded.Depth = Math.Max(building.Depth, size.Depth);
            var center = building.Footprint.Center;
            if (building.Access.IsValid)
                center += new Vec2(building.Access.OutwardNormal.X, building.Access.OutwardNormal.Z) *
                    ((expanded.Depth - building.Depth) * .5f);
            expanded.Footprint = new Obb2D(center, expanded.Width * .5f, expanded.Depth * .5f,
                building.Footprint.Cos, building.Footprint.Sin);
            if (!Fits(expanded)) return;
            ApplyMigratedFootprint(ref building, expanded);
        }

        private void ApplyMigratedFootprint(ref BuildingEntity building, BuildingEntity expanded)
        {
            var center = expanded.Footprint.Center;
            expanded.Position = new Vec3(center.X, building.Position.Y, center.Z);
            RefreshDistrict(ref expanded, _districts);
            _index.Update(building.Id, expanded.Footprint.GetBounds());
            building = expanded;
        }

        public bool TryQuoteExtension(EntityId parentId, string slotName, BuildingExtensionKind kind,
            out BuildingEntity quote, out CampusIssue issue)
        {
            quote = default;
            issue = CampusIssue.InvalidSlot;
            if (!_entities.TryGet(parentId, out var parent) || parent.ParentBuildingId.IsValid ||
                !CampusCatalog.TryLayout(parent, out var campus)) return false;
            // Older saves can have the upgrade flag without a physical annex.
            if (kind == BuildingExtensionKind.PumpModule &&
                (parent.HasUtilityModule || CountExtensions(parentId, kind) != 0)) return false;
            foreach (var slot in campus.Slots)
            {
                if (slot.Name != slotName || !slot.Allows(kind)) continue;
                if (BuildingRules.IsRailStation(parent.Model) && IsSlotOccupied(parentId, slotName)) return false;
                if (parent.Model == BuildingModel.RailStation && !CampusCatalog.RoadsideStation(parent) &&
                    kind == BuildingExtensionKind.FreightPlatformWing) { issue = CampusIssue.Road; return false; }
                quote = ExtensionAt(parent, slot, kind);
                quote.Style = PickStyleContinuous(quote.Footprint.Center);
                if (!Fits(quote,out issue)) return false;
                if (AvailableFunds < Cost(quote)) { issue = CampusIssue.Funds; return false; }
                issue = CampusIssue.None;
                return true;
            }
            return false;
        }

        private BuildingEntity ExtensionAt(in BuildingEntity parent, in CampusSlot slot, BuildingExtensionKind kind)
        {
            var box = slot.Footprint(CampusCatalog.Yard(parent));
            var p = box.Center;
            var part = new BuildingEntity
            {
                Model = kind is BuildingExtensionKind.SchoolWing or BuildingExtensionKind.PumpModule ? parent.Model : BuildingModel.Default,
                Type = kind == BuildingExtensionKind.SchoolWing ? CellType.School : CellType.BuildingPart, ParentBuildingId = parent.Id, ExtensionKind = kind, SlotName = slot.Name,
                Position = new Vec3(p.X, Terrain.SampleHeight(p.X, p.Z), p.Z), Footprint = box,
                Width = slot.WidthM, Depth = slot.DepthM,
                Height = kind == BuildingExtensionKind.BusShed && slot.WidthM >= 24 ? 5.9f : 4,
                YawRadians = parent.YawRadians,
                Level = 1, Access = parent.Access
            };
            if (CampusCatalog.RoadsideShed(part)) part.Access = FindFrontageAccess(part);
            return part;
        }

        // V5 was authored with T on the end of the lot before track installation.
        // Reproduce that asset without changing the layout offered to players.
        internal bool TryAttachDemoContainerYard(EntityId id)
        {
            if (!_entities.TryGet(id, out var parent) || parent.Model != BuildingModel.RailStation) return false;
            var slot = new CampusSlot("T", 12, 8, -12, 0, BuildingExtensionKind.ContainerYard);
            var yard = ExtensionAt(parent, slot, slot.Kind);
            yard.Style = PickStyleContinuous(yard.Footprint.Center);
            if (!Fits(yard) || AvailableFunds < Cost(yard)) return false;
            yard.Id = _entities.Allocate();
            Commit(yard, default);
            return true;
        }

        internal CampusIssue SlotIssue(in BuildingEntity parent, in CampusSlot slot,
            BuildingExtensionKind kind = BuildingExtensionKind.None)
        {
            var part = ExtensionAt(parent, slot, slot.Allows(kind) ? kind : slot.Kind);
            if (parent.Model == BuildingModel.RailStation && !CampusCatalog.RoadsideStation(parent) &&
                part.ExtensionKind == BuildingExtensionKind.FreightPlatformWing) return CampusIssue.Road;
            if (!parent.Id.IsValid && BuildingRules.IsRailStation(parent.Model) && IntersectsExistingTrack(part))
                return CampusIssue.Rail;
            Fits(part, out var issue);
            return issue;
        }

        public bool TryAttachExtension(EntityId parentId, string slotName, BuildingExtensionKind kind,
            out BuildingPlacementUndo command)
        {
            command = null;
            if (!TryQuoteExtension(parentId, slotName, kind, out var quote, out _)) return false;
            quote.Id = _entities.Allocate();
            command = Commit(quote, default);
            return true;
        }

        internal bool TryUpgradeRoof(EntityId id, out Func<bool> undo, out Func<bool> redo)
        {
            undo = redo = null;
            if (!_entities.TryGet(id, out var b) || b.ParentBuildingId.IsValid ||
                !CampusCatalog.TryGet(b.Model, out var campus) || campus.RoofUpgrade == CampusRoof.None) return false;
            int price = campus.RoofUpgradeCost;
            bool Set(bool state)
            {
                if (!_entities.TryGet(id, out var current) || current.RoofUpgraded == state ||
                    (state && AvailableFunds < price)) return false;
                _entities.GetRef(id).RoofUpgraded = state;
                int cost = state ? price : -price;
                ApplyOperatingResult(-cost);
                NetConstructionSpending += cost;
                Notify(id);
                return true;
            }
            if (!Set(true)) return false;
            undo = () => Set(false);
            redo = () => Set(true);
            return true;
        }

        public const int RailStationUpgradeCost = CityBuildRules.LargeRailStationCost - CityBuildRules.RailStationCost;

        public bool HasCompletedRailStationStage1Modules(EntityId stationId) =>
            _entities.TryGet(stationId, out var b) &&
            !b.ParentBuildingId.IsValid &&
            b.Model == BuildingModel.RailStation &&
            !HasRemainingCampusUpgrades(b);

        internal static BuildingModel NextCivicTier(BuildingModel model) => model switch
        {
            BuildingModel.Clinic => BuildingModel.Hospital,
            BuildingModel.PolicePost => BuildingModel.PoliceStation,
            BuildingModel.FireStationSmall => BuildingModel.FireStation,
            _ => BuildingModel.Default
        };

        internal CampusIssue QuoteCivicUpgrade(EntityId id, int population, out BuildingEntity upgraded, out int cost)
        {
            upgraded = default;
            cost = 0;
            if (!_entities.TryGet(id, out var original) || original.ParentBuildingId.IsValid) return CampusIssue.InvalidSlot;
            var next = NextCivicTier(original.Model);
            if (next == BuildingModel.Default) return CampusIssue.InvalidSlot;
            cost = BuildingCatalog.Get(next).Cost - BuildingCatalog.Get(original.Model).Cost;
            if (!Sandbox && population < BuildingCatalog.UnlockPopulation(next)) return CampusIssue.Locked;
            if (!original.Access.IsValid || !_roads.TryGetEdge(original.Access.EdgeId, out var road)) return CampusIssue.Road;

            // Keep the original frontage and widen or deepen toward the back of the lot.
            var normal = new Vec2(original.Access.OutwardNormal.X, original.Access.OutwardNormal.Z);
            var front = original.Footprint.Center - normal * original.Footprint.HalfDepth;
            float distance = road.Curve.ClosestPoint(front, out _, out _);
            var frontage = Access(road, distance, original.Access.Side);
            var curb = ServiceRoadDistanceV2.Gate(in frontage);
            float setback = Math.Max(0, Vec2.Dot(front - curb, normal));
            upgraded = Create(next);
            upgraded.Id = id;
            if (!QuoteAtRoad(ref upgraded, frontage, setback, out var issue, id, charge: false))
                return issue == CampusIssue.None ? CampusIssue.Road : issue;
            if (PollutionViolation(in upgraded, out _, out _, out _, id)) return CampusIssue.Pollution;
            upgraded.UtilityOutput = original.UtilityOutput;
            upgraded.UpgradeFlags = original.UpgradeFlags;
            RefreshDistrict(ref upgraded, _districts);
            return CampusIssue.None;
        }

        internal bool TryUpgradeCivic(EntityId id, int population, out Func<bool> undo, out Func<bool> redo, out CampusIssue issue)
        {
            undo = redo = null;
            issue = QuoteCivicUpgrade(id, population, out var upgraded, out int cost);
            if (issue != CampusIssue.None) return false;
            if (AvailableFunds < cost) { issue = CampusIssue.Funds; return false; }

            var original = _entities.GetRef(id);
            TerrainPatchDiff patch = null;
            void Install(in BuildingEntity replacement, int spending)
            {
                _entities.GetRef(id) = replacement;
                _index.Update(id, replacement.Footprint.GetBounds());
                ApplyOperatingResult(-spending);
                NetConstructionSpending += spending;
                Notify(id);
            }

            bool Apply()
            {
                if (AvailableFunds < cost ||
                    QuoteCivicUpgrade(id, population, out var replacement, out _) != CampusIssue.None ||
                    replacement.Model != upgraded.Model) return false;
                var edits = new List<HeightEdit>();
                TerrainCutAndFill.ApplyParcelGrading(Terrain, replacement.Footprint, replacement.Position.Y, 1f, edits);
                patch = new TerrainPatchDiff(edits);
                Install(in replacement, cost);
                return true;
            }

            if (!Apply()) return false;
            undo = () =>
            {
                if (!_entities.TryGet(id, out var current) || current.Model != upgraded.Model ||
                    CountExtensions(id) != 0 || !patch.Matches(Terrain, applied: true) || !Fits(original)) return false;
                patch.Revert(Terrain);
                Install(in original, -cost);
                return true;
            };
            redo = Apply;
            return true;
        }

        public bool TryDryRunUpgradeRailStation(EntityId stationId, out Vec2 upgradedCenter, out RailStationUpgradeIssue issue) =>
            TryDryRunUpgradeRailStationInternal(stationId, out upgradedCenter, out issue);

        public bool TryUpgradeRailStation(EntityId stationId, out RailStationUpgradeIssue issue) =>
            TryUpgradeRailStation(stationId, out _, out _, out issue);

        public bool TryUpgradeRailStation(EntityId stationId, out Func<bool> undo, out Func<bool> redo, out RailStationUpgradeIssue issue)
        {
            undo = redo = null;
            if (!TryDryRunUpgradeRailStationInternal(stationId, out var upgradedCenter, out issue)) return false;

            var oldStation = _entities.GetRef(stationId);
            bool Apply(bool upgrade)
            {
                if (!_entities.TryGet(stationId, out var current)) return false;
                if (upgrade)
                {
                    if (!TryDryRunUpgradeRailStationInternal(stationId, out var center, out _, out var offset) ||
                        !center.Equals(upgradedCenter) || !current.Position.Equals(oldStation.Position)) return false;
                    var largeSpec = BuildingCatalog.Get(BuildingModel.LargeRailStation);
                    var largeLot = CatalogLot(BuildingModel.LargeRailStation);
                    float largeWidth = largeLot.Width * ZoneStripSystem.ZoneUnit;
                    float largeDepth = largeLot.Depth * ZoneStripSystem.ZoneUnit;
                    var largeBox = Obb2D.FromAngle(upgradedCenter, largeWidth * 0.5f, largeDepth * 0.5f, -oldStation.YawRadians);
                    ref var s = ref _entities.GetRef(stationId);
                    s.Model = BuildingModel.LargeRailStation;
                    s.Type = largeSpec.Type;
                    s.Width = largeWidth;
                    s.Depth = largeDepth;
                    s.Height = largeSpec.Height;
                    s.RuleLotWidth = (byte)largeLot.Width;
                    s.RuleLotDepth = (byte)largeLot.Depth;
                    s.FreightStation = true;
                    s.RailPlatformOffset = offset;
                    s.UpgradeStop = PlatformFrame(oldStation, out _, out _);
                    s.Footprint = largeBox;
                    s.Position = new Vec3(upgradedCenter.X, Terrain.SampleHeight(upgradedCenter.X, upgradedCenter.Z), upgradedCenter.Z);
                    RefreshDistrict(ref s, _districts);
                    _index.Update(stationId, largeBox.GetBounds());

                    ApplyOperatingResult(-RailStationUpgradeCost);
                    NetConstructionSpending += RailStationUpgradeCost;
                    Notify(stationId);
                    return true;
                }
                else
                {
                    if (current.Model != BuildingModel.LargeRailStation) return false;
                    _entities.GetRef(stationId) = oldStation;
                    _index.Update(stationId, oldStation.Footprint.GetBounds());
                    ApplyOperatingResult(RailStationUpgradeCost);
                    NetConstructionSpending -= RailStationUpgradeCost;
                    Notify(stationId);
                    return true;
                }
            }

            if (!Apply(true)) return false;
            undo = () => Apply(false);
            redo = () => Apply(true);
            return true;
        }

        private bool TryDryRunUpgradeRailStationInternal(EntityId stationId, out Vec2 upgradedCenter, out RailStationUpgradeIssue issue) =>
            TryDryRunUpgradeRailStationInternal(stationId, out upgradedCenter, out issue, out _);

        private bool TryDryRunUpgradeRailStationInternal(EntityId stationId, out Vec2 upgradedCenter,
            out RailStationUpgradeIssue issue, out sbyte platformOffset)
        {
            platformOffset = 0;
            upgradedCenter = default;
            if (!_entities.TryGet(stationId, out var station) || station.ParentBuildingId.IsValid)
            {
                issue = RailStationUpgradeIssue.NotFound;
                return false;
            }
            if (station.Model != BuildingModel.RailStation)
            {
                issue = RailStationUpgradeIssue.NotSmallStation;
                return false;
            }
            if (!station.Access.IsValid || !_roads.TryGetEdge(station.Access.EdgeId, out _))
            {
                issue = RailStationUpgradeIssue.RoadBlocked;
                return false;
            }
            if (AvailableFunds < RailStationUpgradeCost)
            {
                issue = RailStationUpgradeIssue.InsufficientFunds;
                return false;
            }

            var largeLot = CatalogLot(BuildingModel.LargeRailStation);
            float halfW = largeLot.Width * ZoneStripSystem.ZoneUnit * 0.5f;
            float halfD = largeLot.Depth * ZoneStripSystem.ZoneUnit * 0.5f;
            float platformHalfLen = BuildingRules.LargeRailStationPlatformLength * 0.5f;
            Vec2 axis = station.Footprint.Axis;
            // The frontage sample may be a few centimetres off centre along the road.
            // Grow perpendicular to the lot so that rounding cannot slide the stop.
            Vec2 awayFromRoad = axis.PerpRight;
            PlatformFrame(station, out var stop, out var railAxis);

            float perpDelta = Math.Max(0f, halfD - station.Footprint.HalfDepth);
            Span<float> perpOffsets = stackalloc float[2];
            perpOffsets[0] = 0f;
            perpOffsets[1] = perpDelta;
            int perpCount = perpDelta > 0.1f ? 2 : 1;

            // Keep the stop and entrance fixed. Only the boarding strip can grow asymmetrically.
            ReadOnlySpan<sbyte> offsets = stackalloc sbyte[] { 0, 10, -10, 20, -20, 30, -30, 40, -40, 50, -50, 60, -60, 65, -65 };

            bool sawBuildingObstruction = false;
            bool sawRoadBlock = false;
            bool sawTerrainBlock = false;

            for (int pi = 0; pi < perpCount; pi++)
            {
                var center = station.Footprint.Center + awayFromRoad * perpOffsets[pi];
                var buildingBox = Obb2D.FromAngle(center, halfW, halfD, -station.YawRadians);
                if (!FitsIgnoringSubtree(buildingBox, stationId, checkRoads: true, out var bIssue))
                {
                    if (bIssue == CampusIssue.Road) sawRoadBlock = true;
                    else if (bIssue == CampusIssue.Blocked) sawBuildingObstruction = true;
                    else sawTerrainBlock = true;
                    continue;
                }
                for (int si = 0; si < offsets.Length; si++)
                {
                    var platformBox = new Obb2D(stop + railAxis * offsets[si], platformHalfLen,
                        Math.Min(halfD, 4f), railAxis.X, railAxis.Z);
                    if (!FitsIgnoringSubtree(platformBox, stationId, checkRoads: false, out var pIssue))
                    {
                        if (pIssue == CampusIssue.Blocked) sawBuildingObstruction = true;
                        else sawTerrainBlock = true;
                        continue;
                    }

                    platformOffset = offsets[si];
                    upgradedCenter = center;
                    issue = RailStationUpgradeIssue.None;
                    return true;
                }
            }

            issue = sawBuildingObstruction
                ? RailStationUpgradeIssue.ObstructedBothEnds
                : sawRoadBlock
                    ? RailStationUpgradeIssue.RoadBlocked
                    : sawTerrainBlock ? RailStationUpgradeIssue.TerrainBlocked : RailStationUpgradeIssue.ObstructedBothEnds;
            return false;
        }

        private bool FitsIgnoringSubtree(Obb2D box, EntityId ownerId, bool checkRoads, out CampusIssue issue)
        {
            issue = CampusIssue.OutsideMap;
            Span<Vec2> corners = stackalloc Vec2[4];
            box.GetCorners(corners);
            float limit = Math.Min(Terrain.WorldSize, _roads.WorldSize);
            foreach (var v in corners)
            {
                if (!(v.X >= 0 && v.X <= limit && v.Z >= 0 && v.Z <= limit)) return false;
                if (!Terrain.IsLand(v.X, v.Z)) { issue = CampusIssue.Water; return false; }
                if (Terrain.SampleSlope(v.X, v.Z) > ZoneStripSystem.MaxSlope) { issue = CampusIssue.Slope; return false; }
            }
            var inside = new Obb2D(box.Center, Math.Max(0, box.HalfWidth - .01f), Math.Max(0, box.HalfDepth - .01f), box.Cos, box.Sin);
            if (checkRoads)
            {
                issue = CampusIssue.Road;
                if (_zones.IntersectsRoad(inside, null)) return false;
            }
            issue = CampusIssue.Blocked;
            _index.QueryBounds(box.GetBounds(), _hits);
            foreach (var id in _hits)
            {
                if (id == ownerId) continue;
                var other = _entities.GetRef(id);
                if (other.ParentBuildingId == ownerId) continue;
                if (other.CustomPolygon != null)
                {
                    if (Geometry2D.OverlapsPolygon(inside, other.CustomPolygon)) return false;
                }
                else if (Geometry2D.Overlaps(inside, other.Footprint)) return false;
            }
            issue = CampusIssue.None;
            return true;
        }

        public static bool SupportsInPlaceUpgrades(BuildingModel model) =>
            BuildingRules.SupportsInPlaceUpgrades(model);
        public const BuildingUpgradeFlags AllInPlaceUpgrades =
            BuildingUpgradeFlags.SolarRoof | BuildingUpgradeFlags.ParkingOrDockBoost | BuildingUpgradeFlags.EfficiencyOrGlow;

        public static bool HasRemainingInPlaceUpgrades(BuildingModel model, BuildingUpgradeFlags flags) =>
            SupportsInPlaceUpgrades(model) && (flags & AllInPlaceUpgrades) != AllInPlaceUpgrades;

        public static int InPlaceUpgradeCost(BuildingModel model, BuildingUpgradeFlags flag)
        {
            int baseCost = Math.Max(120, BuildingCatalog.Get(model).Cost / 4);
            return flag switch
            {
                BuildingUpgradeFlags.SolarRoof => Math.Clamp(baseCost, 120, 650),
                BuildingUpgradeFlags.ParkingOrDockBoost => Math.Clamp(baseCost * 115 / 100, 150, 750),
                BuildingUpgradeFlags.EfficiencyOrGlow => Math.Clamp(baseCost * 130 / 100, 180, 900),
                _ => 0
            };
        }

        private static bool IsSingleUpgradeFlag(BuildingUpgradeFlags flag) =>
            flag is BuildingUpgradeFlags.SolarRoof or BuildingUpgradeFlags.ParkingOrDockBoost or BuildingUpgradeFlags.EfficiencyOrGlow;

        public bool TryApplyInPlaceUpgrade(EntityId buildingId, BuildingUpgradeFlags flag, int cost, out Func<bool> undo) =>
            TryApplyInPlaceUpgrade(buildingId, flag, cost, out undo, out _);

        public bool TryApplyInPlaceUpgrade(EntityId buildingId, BuildingUpgradeFlags flag, int cost,
            out Func<bool> undo, out Func<bool> redo)
        {
            undo = redo = null;
            if (!IsSingleUpgradeFlag(flag) || cost < 0 ||
                !_entities.TryGet(buildingId, out var b) || b.ParentBuildingId.IsValid ||
                !BuildingRules.SupportsInPlaceUpgrades(b.Model))
                return false;

            bool Set(bool state)
            {
                if (!_entities.TryGet(buildingId, out var current)) return false;
                bool has = (current.UpgradeFlags & flag) != 0;
                if (has == state || (state && AvailableFunds < cost)) return false;
                if (state) _entities.GetRef(buildingId).UpgradeFlags |= flag;
                else _entities.GetRef(buildingId).UpgradeFlags &= ~flag;
                int delta = state ? cost : -cost;
                ApplyOperatingResult(-delta);
                NetConstructionSpending += delta;
                Notify(buildingId);
                return true;
            }

            if (!Set(true)) return false;
            undo = () => Set(false);
            redo = () => Set(true);
            return true;
        }

        internal void ApplyResidentialUpgradeCost(int cost)
        {
            ApplyOperatingResult(-cost);
            NetConstructionSpending += cost;
        }

        internal void RestoreResidentialLevel(ref BuildingEntity building, byte level, float height)
        {
            building.Level = level;
            building.Height = height;
            Notify(building.Id);
        }

        private const uint AllExtensionsKeyKind = 0xFFFFu;
        private const uint VehicleExtensionsKeyKind = 0xFFFEu;
        private readonly Dictionary<long, int> _extensionCounts = new Dictionary<long, int>();

        private static long ExtensionKey(EntityId parentId, uint kind) => ((long)parentId.Index << 16) | kind;

        private void AdjustExtensionCount(long key, int delta)
        {
            _extensionCounts.TryGetValue(key, out int current);
            int next = current + delta;
            if (next <= 0) _extensionCounts.Remove(key);
            else _extensionCounts[key] = next;
        }

        private void TrackExtension(in BuildingEntity building, int delta)
        {
            if (!building.ParentBuildingId.IsValid) return;
            AdjustExtensionCount(ExtensionKey(building.ParentBuildingId, AllExtensionsKeyKind), delta);
            AdjustExtensionCount(ExtensionKey(building.ParentBuildingId, (uint)building.ExtensionKind), delta);
            if (CampusCatalog.AddsVehicles(building.ExtensionKind))
                AdjustExtensionCount(ExtensionKey(building.ParentBuildingId, VehicleExtensionsKeyKind), delta);
        }

        public int CountExtensions(EntityId parentId, BuildingExtensionKind kind = BuildingExtensionKind.None)
        {
            if (!parentId.IsValid || !_entities.IsAlive(parentId)) return 0;
            long key = ExtensionKey(parentId, kind == BuildingExtensionKind.None ? AllExtensionsKeyKind : (uint)kind);
            return _extensionCounts.TryGetValue(key, out int count) ? count : 0;
        }

        private readonly List<EntityId> _slotCheckIds = new List<EntityId>(32);

        public bool IsSlotOccupied(EntityId parentId, string slotName)
        {
            if (!parentId.IsValid || string.IsNullOrEmpty(slotName) || !_entities.IsAlive(parentId)) return false;
            if (slotName == "P" && _entities.GetRef(parentId).HasUtilityModule &&
                BuildingCatalog.HasShoreUtilityPipes(_entities.GetRef(parentId).Model)) return true;
            if (CountExtensions(parentId) == 0) return false;
            _slotCheckIds.Clear();
            _entities.CopyAliveIds(_slotCheckIds);
            for (int i = 0; i < _slotCheckIds.Count; i++)
            {
                if (_entities.TryGet(_slotCheckIds[i], out var entity) &&
                    entity.ParentBuildingId == parentId && entity.SlotName == slotName)
                    return true;
            }
            return false;
        }

        public bool HasRemainingCampusUpgrades(in BuildingEntity owner)
        {
            if (!owner.Id.IsValid || owner.ParentBuildingId.IsValid || !CampusCatalog.TryLayout(owner, out var campus))
                return false;
            if (!owner.RoofUpgraded && campus.RoofUpgrade != CampusRoof.None)
                return true;
            foreach (var slot in campus.Slots)
            {
                if (IsSlotOccupied(owner.Id, slot.Name)) continue;
                bool kindAvailable = slot.Kind != BuildingExtensionKind.None &&
                    !(owner.HasUtilityModule && slot.Kind == BuildingExtensionKind.PumpModule);
                bool altAvailable = slot.Alternative != BuildingExtensionKind.None &&
                    !(owner.HasUtilityModule && slot.Alternative == BuildingExtensionKind.PumpModule);
                if (kindAvailable || altAvailable) return true;
            }
            return false;
        }

        public int MaxVehicles(EntityId parentId)
        {
            if (!_entities.TryGet(parentId, out var parent) || parent.ParentBuildingId.IsValid ||
                !CampusCatalog.TryLayout(parent, out var campus)) return 0;
            int capacity = campus.BaseVehicles + (parent.RoofUpgraded && campus.RoofUpgrade == CampusRoof.ExtraVehicle ? 1 : 0);
            if (_extensionCounts.TryGetValue(ExtensionKey(parentId, VehicleExtensionsKeyKind), out int vehicleExtensions) && vehicleExtensions > 0)
                capacity += vehicleExtensions * campus.GarageBonus;
            int output = parent.UtilityOutput == 0 ? UtilityCatalog.DefaultOutput : UtilityCatalog.ClampOutput(parent.UtilityOutput);
            int limit = parent.Model == BuildingModel.BusDepot && CampusCatalog.HasMetricBusYard(parent)
                ? Math.Min(campus.MaxVehicles, capacity) : campus.MaxVehicles;
            int baseVehicles = Math.Min(limit, (capacity * output + 50) / 100);
            if (baseVehicles <= 0) return 0;
            var service = BudgetServiceForFleet(parent.Model);
            if (!service.HasValue) return baseVehicles;
            int eff = ServiceEfficiencyPercent(service.Value);
            if (eff == 100) return baseVehicles;
            return Math.Max(1, (baseVehicles * eff + 50) / 100);
        }

        private static BudgetService? BudgetServiceForFleet(BuildingModel model)
        {
            if (GarbageCatalog.IsFacility(model)) return BudgetService.Garbage;
            if (model == BuildingModel.BusDepot || model == BuildingModel.MetroStation ||
                model == BuildingModel.FerryTerminal || BuildingRules.IsRailStation(model) ||
                BuildingRules.IsAirport(model))
                return BudgetService.Transit;
            return ServiceCatalog.Get(model).Coverage switch
            {
                ServiceCoverage.Education => BudgetService.Education,
                ServiceCoverage.Health => BudgetService.Health,
                ServiceCoverage.Deathcare => BudgetService.Health,
                ServiceCoverage.Police => BudgetService.Police,
                ServiceCoverage.Fire => BudgetService.Fire,
                _ => null
            };
        }

        public bool TryAttachSchoolWing(EntityId parent, Vec2 p, float yaw, out BuildingPlacementUndo command)
        {
            command = null;
            if (!_entities.TryGet(parent, out var school) || school.Type != CellType.School ||
                !CampusCatalog.TryLayout(school.Model, out var layout)) return false;
            foreach (var slot in layout.Slots)
                if (slot.Footprint(school.Footprint).ContainsPoint(p))
                    return TryAttachExtension(parent, slot.Name, BuildingExtensionKind.SchoolWing, out command);
            return false;
        }

        public bool TryAttachFarmField(EntityId parent, Vec2[] ring, out BuildingPlacementUndo command)
        {
            command = null;
            if (!_entities.TryGet(parent, out var farm) || farm.Type == CellType.FarmField ||
                (farm.Model != BuildingModel.RiceFarm && farm.Model != BuildingModel.VegetableFarm)) return false;
            return PlacePolygon(farm.Model, CellType.FarmField, parent, ring, out command);
        }

        public bool TryPlaceCustomPark(Vec2[] ring, out BuildingPlacementUndo command) =>
            PlacePolygon(BuildingModel.SmallPark, CellType.CivicService, default, ring, out command);

        /// <summary>Hand-drawn paved plaza. Same polygon rules as a custom park; uses the Plaza park values.</summary>
        public bool TryPlaceCustomPlaza(Vec2[] ring, out BuildingPlacementUndo command) =>
            PlacePolygon(BuildingModel.Plaza, CellType.CivicService, default, ring, out command);

        // Sample the drawn boundary, not its bounding box. A concave park can face a street on any side.
        internal RoadAccessPoint FindPolygonAccess(IReadOnlyList<Vec2> ring)
        {
            if (ring == null || ring.Count < 3) return default;
            for (int i = 0; i < ring.Count; i++)
            {
                var start = ring[i];
                var delta = ring[(i + 1) % ring.Count] - start;
                if (!(delta.Length <= _roads.WorldSize * 2f)) return default;
                int steps = Math.Max(1, (int)MathF.Ceiling(delta.Length / 4f));
                for (int j = 0; j < steps; j++)
                {
                    var point = start + delta * ((float)j / steps);
                    var access = FindNearbyRoadAccess(point, RoadSnapRadius);
                    if (!access.IsValid) continue;
                    var curb = new Vec2(access.RoadPoint.X, access.RoadPoint.Z);
                    if (Vec2.DistanceSq(curb, point) <= 4f * 4f && ClearEntrance(point, curb, default))
                        return access;
                }
            }
            return default;
        }

        private bool PlacePolygon(BuildingModel model, CellType type, EntityId parent, Vec2[] ring, out BuildingPlacementUndo command)
        {
            command = null;
            if (ring == null || ring.Length < 3) return false;
            var triangles = new List<int>();
            foreach (var v in ring) if (!float.IsFinite(v.X) || !float.IsFinite(v.Z)) return false;
            if (!JunctionSolver.TriangulatePolygon(ring, triangles)) return false;
            var bounds = new Bounds2D(ring[0].X, ring[0].Z, ring[0].X, ring[0].Z);
            foreach (var v in ring) bounds = bounds.Encapsulate(v);
            var b = Create(model);
            b.ParentBuildingId = parent;
            b.Type = type;
            if (type == CellType.FarmField) b.ExtensionKind = BuildingExtensionKind.FarmField;
            b.Width = bounds.Width;
            b.Depth = bounds.Depth;
            if (!parent.IsValid && NeedsRoad(model))
            {
                b.Access = FindPolygonAccess(ring);
                if (!b.Access.IsValid) return false;
            }
            b.CustomPolygon = (Vec2[])ring.Clone();
            b.Footprint = Obb2D.FromAngle(bounds.Center, b.Width / 2, b.Depth / 2, 0);
            if (!Prepare(ref b)) return false;
            b.Id = _entities.Allocate();
            command = Commit(b, default);
            return true;
        }

        // Spread the cut at the passenger quay over the shoulder so the graded bank remains buildable.
        private float GradingMargin(in BuildingEntity building)
        {
            if (building.ParentBuildingId.IsValid) return 1f;
            if (BuildingRules.IsMarinePort(building.Model)) return 0f;
            // Generated shores require water immediately outside the lot, unlike real beaches with a pier.
            return Terrain.TerrainRevision != 0 && building.Model == BuildingModel.Harbor &&
                building.Width == ExpandedSite(building.Model).Width ? 3f : 1f;
        }

        // Zone growth is the city's doing, not the player's: it stays off the undo history, which only undoes its top entry.
        private BuildingPlacementUndo Commit(BuildingEntity b, ZoneParcel parcel, bool charge = true, bool record = true)
        {
            var edits = new List<HeightEdit>();
            float blendMargin = GradingMargin(b);
            TerrainCutAndFill.ApplyParcelGrading(Terrain, b.Footprint, b.Position.Y, blendMargin, edits, b.CustomPolygon);
            var cmd = new BuildingPlacementUndo { Owner = this, Entity = b, Patch = new TerrainPatchDiff(edits), Parcel = parcel, Cost = charge ? Cost(b) : 0 };
            _entities.GetRef(b.Id) = b;
            TrackExtension(b, 1);
            _index.Insert(b.Id, b.Footprint.GetBounds());
            ApplyOperatingResult(-cmd.Cost);
            NetConstructionSpending += cmd.Cost;
            RefreshModule(b);
            if (record)
            {
                _undo.Push(cmd);
                _redo.Clear();
            }
            Notify(b.Id);
            return cmd;
        }

        public int CapacityPercent(EntityId id, BuildingExtensionKind kind)
        {
            int bonus = CampusCatalog.CapacityBonusPercent(kind);
            return bonus == 0 ? 100 : 100 + bonus * CountExtensions(id,kind);
        }

        private void RefreshModule(in BuildingEntity child)
        {
            if (child.ExtensionKind != BuildingExtensionKind.PumpModule || !_entities.IsAlive(child.ParentBuildingId)) return;
            _entities.GetRef(child.ParentBuildingId).HasUtilityModule = _entities.IsAlive(child.Id);
            Notify(child.ParentBuildingId);
        }

        internal int ResidentialOccupancyVersion { get; private set; }
        internal void ResidentialOccupancyChanged() => ResidentialOccupancyVersion++;

        private void Notify(EntityId id)
        {
            Version++;
            BuildingChanged?.Invoke(id);
        }

        private void ReleaseBuilding(EntityId id)
        {
            if (_entities.GetRef(id).Type == CellType.Residential) ResidenceRemoving?.Invoke(id);
            _entities.Release(id);
        }

        internal bool Undo(BuildingPlacementUndo cmd)
        {
            if (cmd.TransferDestination != null) return UndoTransfer(cmd);
            if (_undo.Count == 0 || _undo.Peek() != cmd || !cmd.Patch.Matches(Terrain, true)) return false;
            var b = cmd.Entity;
            if (!_entities.IsAlive(b.Id)) return false;
            if (b.OwnerParcel.IsValid) _zones.ReleaseParcel(b.OwnerParcel);
            _index.Remove(b.Id);
            TrackExtension(b, -1);
            ReleaseBuilding(b.Id);
            RefreshModule(b);
            cmd.Patch.Revert(Terrain);
            ApplyOperatingResult(cmd.Cost);
            NetConstructionSpending -= cmd.Cost;
            _undo.Pop();
            _redo.Push(cmd);
            PlacementUndone?.Invoke(b.Id);
            Notify(b.Id);
            return true;
        }

        internal bool Redo(BuildingPlacementUndo cmd)
        {
            if (cmd.TransferDestination != null) return RedoTransfer(cmd);
            if (_redo.Count == 0 || _redo.Peek() != cmd || AvailableFunds < cmd.Cost || !cmd.Patch.Matches(Terrain, false) || !Fits(cmd.Entity)) return false;
            var b = cmd.Entity;
            if (_entities.IsIndexOccupied(b.Id.Index) ||
                b.ParentBuildingId.IsValid && !_entities.IsAlive(b.ParentBuildingId)) return false;
            if (b.Access.IsValid)
            {
                if (!_roads.TryGetEdge(b.Access.EdgeId, out var road) || road.Elevation != RoadElevationMode.Ground ||
                    !RoadProfile.Get(road.Kind).AllowsZoning || b.Access.Distance > road.Length) return false;
                var current = Access(road, b.Access.Distance, b.Access.Side);
                if (Vec3.DistanceSq(current.RoadPoint, b.Access.RoadPoint) > 1e-6f ||
                    Vec3.Dot(current.OutwardNormal, b.Access.OutwardNormal) < .99999f) return false;
            }
            if (b.OwnerParcel.IsValid)
            {
                var p = cmd.Parcel;
                if (!_zones.CanRestoreParcel(p.Id) || !_zones.TryPlanParcel(p.EdgeId, p.Side, p.StartCol, p.WidthCols, p.DepthRows, out var renewed)) return false;
                if (renewed.Category != p.Category || renewed.Density != p.Density || !renewed.Footprint.Equals(p.Footprint))
                    return false;
                renewed.Id = p.Id;
                _zones.ClaimParcel(ref renewed, b.Id);
            }
            cmd.Patch.Apply(Terrain);
            _entities.RestoreAt(b.Id, b);
            TrackExtension(b, 1);
            _index.Insert(b.Id, b.Footprint.GetBounds());
            ApplyOperatingResult(-cmd.Cost);
            NetConstructionSpending += cmd.Cost;
            _redo.Pop();
            RefreshModule(b);
            _undo.Push(cmd);
            Notify(b.Id);
            return true;
        }

        internal void RemoveCollapsedBuilding(EntityId id, List<EntityId> ids, List<BuildingEntity> children)
        {
            if (!_entities.TryGet(id, out var building) || !building.Collapsed) return;
            CollectChildren(id, ids, children);
            RemoveWithChildren(in building, children);
        }

        private void CollectChildren(EntityId id, List<EntityId> ids, List<BuildingEntity> children)
        {
            CopyIds(ids);
            children.Clear();
            foreach (var child in ids)
                if (_entities.GetRef(child).ParentBuildingId == id) children.Add(_entities.GetRef(child));
        }

        private void RemoveWithChildren(in BuildingEntity building, List<BuildingEntity> children)
        {
            foreach (var child in children)
            {
                _index.Remove(child.Id);
                TrackExtension(child, -1);
                ReleaseBuilding(child.Id);
                Notify(child.Id);
            }
            if (building.OwnerParcel.IsValid) _zones.ReleaseParcel(building.OwnerParcel);
            _index.Remove(building.Id);
            TrackExtension(building, -1);
            ReleaseBuilding(building.Id);
            RefreshModule(in building);
            Notify(building.Id);
        }

        public bool RemoveBuilding(EntityId id) => TryRemoveBuilding(id, out _, out _);

        internal bool TryRemoveBuilding(EntityId id, out Func<bool> undo, out Func<bool> redo)
        {
            BuildingEntity removed = default;
            ZoneParcel parcel = default;
            var children = new List<BuildingEntity>();
            undo = redo = null;
            if (!Remove()) return false;
            undo = Restore;
            redo = Remove;
            return true;

            bool Remove()
            {
                if (!_entities.TryGet(id, out removed)) return false;
                CollectChildren(id, new List<EntityId>(), children);
                _zones.TryGetParcel(removed.OwnerParcel, out parcel);
                RemoveWithChildren(in removed, children);
                return true;
            }

            bool Restore()
            {
                if (_entities.IsIndexOccupied(id.Index) || !Fits(removed) ||
                    (removed.ParentBuildingId.IsValid && !_entities.IsAlive(removed.ParentBuildingId))) return false;
                foreach (var child in children)
                    if (_entities.IsIndexOccupied(child.Id.Index) || !Fits(child) ||
                        BuildingRules.IsRailStation(removed.Model) && IntersectsExistingTrack(child)) return false;
                if (parcel.Id.IsValid)
                {
                    if (!_zones.CanRestoreParcel(parcel.Id) ||
                        !_zones.TryPlanParcel(parcel.EdgeId, parcel.Side, parcel.StartCol, parcel.WidthCols, parcel.DepthRows, out var planned) ||
                        !planned.Footprint.Equals(parcel.Footprint)) return false;
                    var original = parcel;
                    _zones.ClaimParcel(ref original, id);
                }
                var restored = removed;
                ClearRestoredOccupancy(ref restored);
                RestoreBuilding(restored);
                RefreshModule(removed);
                BuildingChanged?.Invoke(id);
                foreach (var savedChild in children)
                {
                    var child = savedChild;
                    ClearRestoredOccupancy(ref child);
                    RestoreBuilding(child);
                    BuildingChanged?.Invoke(child.Id);
                }
                return true;
            }
        }

        private void ClearRestoredOccupancy(ref BuildingEntity building)
        {
            if (ResidenceRemoving == null || building.Type != CellType.Residential) return;
            building.ProjectResidentAges(default);
            building.MildIllnessCount = building.SevereIllnessCount = 0;
            building.SevereWaitRemaining = 0;
        }
    }

    // Parking surface geometry in footprint-local metres, with +Z facing the road.
    public readonly struct IntegratedParkingLayout
    {
        public const float BayWidth = 2.5f;
        public const float BayLength = 5f;
        public const float AisleWidth = 5.5f;
        public const float FrontSetback = .7f;
        private readonly float _firstBayX, _bayZ;

        private IntegratedParkingLayout(float frontage, float gateX, float left, int count)
        {
            Capacity = count;
            _firstBayX = left + BayWidth * .5f;
            _bayZ = frontage - FrontSetback - AisleWidth - BayLength * .5f;
            GateIn = GateOut = new Vec2(gateX, frontage - .02f);
            EntryAisle = ExitAisle = new Vec2(gateX, frontage - FrontSetback - AisleWidth * .5f);
        }

        public int Capacity { get; }
        public Vec2 GateIn { get; }
        public Vec2 GateOut { get; }
        public Vec2 EntryAisle { get; }
        public Vec2 ExitAisle { get; }
        public Vec2 BayForward => new Vec2(0f, -1f);
        public Vec2 BayPosition(int index) => new Vec2(_firstBayX + index * BayWidth, _bayZ);
        public Vec2 BayAisle(int index) => new Vec2(BayPosition(index).X, EntryAisle.Z);

        internal static void ComputeWorld(in BuildingEntity building, int index,
            out Vec3 gate, out Vec3 aisle, out Vec3 bay, out Vec3 forward)
        {
            if (!TryCreate(building.Model, building.Width, building.Depth, out var layout) ||
                (uint)index >= (uint)layout.Capacity)
            {
                gate = aisle = bay = building.Position;
                forward = default;
                return;
            }
            var entry = layout.GateIn;
            var localAisle = layout.BayAisle(index);
            var localBay = layout.BayPosition(index);
            gate = VietnamResidentialLayout.ToWorld(building, entry.X, entry.Z);
            aisle = VietnamResidentialLayout.ToWorld(building, localAisle.X, localAisle.Z);
            bay = VietnamResidentialLayout.ToWorld(building, localBay.X, localBay.Z);
            var axis = building.Footprint.Axis.PerpLeft;
            forward = new Vec3(-axis.X, 0f, -axis.Z);
        }

        public static bool TryCreate(BuildingModel model, float width, float depth, out IntegratedParkingLayout layout)
        {
            layout = default;
            if (!(width >= 8f && depth >= 13f)) return false;
            float left, right, gate;
            int requested;
            if (BuildingRules.IsVietnamIndustrial(model))
            {
                VietnamIndustrialLayout.ParkingBounds(width, depth, out left, out right, out _, out _);
                gate = (left + right) * .5f;
                requested = VietnamIndustrialLayout.ParkingBayCount(model);
            }
            else if (BuildingRules.IsVietnamCommercial(model))
            {
                VietnamCommercialLayout.ParkingBounds(model, width, depth, out left, out right, out _, out _);
                gate = (left + right) * .5f;
                requested = VietnamCommercialLayout.ParkingBayCount(model);
            }
            else if (BuildingRules.IsVietnamResidential(model))
            {
                VietnamResidentialLayout.ParkingBounds(model, width, depth, out left, out right, out _, out _);
                gate = VietnamResidentialLayout.GateLocalX(model, width);
                requested = VietnamResidentialLayout.ParkingBayCount(model);
                if (model == BuildingModel.VnSocialHousing) left = Math.Max(left, 1.5f);
                if (model == BuildingModel.VnMidriseCondo) { left = -.17f * width; gate = 0; }
                if (model == BuildingModel.VnLuxuryCondo)
                {
                    left = -.34f * width + 4.6f;
                    right = .34f * width - 4.6f;
                }
                if (model == BuildingModel.VnMegaUrban)
                {
                    left = -.3f * width + 4.8f;
                    right = .3f * width - 4.8f;
                }
            }
            else return false;
            int count = Math.Min(requested, (int)MathF.Floor((right - left) / BayWidth));
            if (count <= 0) return false;
            layout = new IntegratedParkingLayout(depth * .5f, gate,
                (left + right - count * BayWidth) * .5f, count);
            return true;
        }
    }

    public static class VietnamIndustrialLayout
    {
        public static int ParkingBayCount(BuildingModel model) => model switch
        {
            BuildingModel.VnMechanicalPlant or BuildingModel.VnGarmentFactory => 8,
            BuildingModel.VnLogisticsCenter or BuildingModel.VnFoodFactory => 12,
            BuildingModel.VnElectronicsPlant => 16,
            BuildingModel.VnIndustrialComplex => 20,
            _ => 0
        };

        public static int EffectiveParkingBayCount(in BuildingEntity building)
        {
            int count = ParkingBayCount(building.Model);
            if ((building.UpgradeFlags & BuildingUpgradeFlags.ParkingOrDockBoost) != 0)
                count += (count + 1) / 2;
            return count;
        }

        public static float GateLocalX(float width) => -width * 0.22f;
        public static float GateLocalZ(float depth) => depth * 0.5f - 1.5f;

        public static void ParkingBounds(float width, float depth, out float x0, out float x1, out float z0, out float z1)
        {
            x0 = width * 0.14f;
            x1 = width * 0.45f;
            z0 = depth * 0.24f;
            z1 = depth * 0.43f;
        }

        public static Vec3 ToWorld(in BuildingEntity building, float localX, float localZ)
        {
            var p = building.Footprint.Center + building.Footprint.Axis * localX + building.Footprint.Axis.PerpLeft * localZ;
            return new Vec3(p.X, building.Position.Y, p.Z);
        }

        public static void ComputeParkingManeuver(in BuildingEntity factory, int bay,
            out Vec3 gatePos, out Vec3 aislePos, out Vec3 bayPos, out Vec3 bayForward) =>
            IntegratedParkingLayout.ComputeWorld(factory, bay, out gatePos, out aislePos, out bayPos, out bayForward);

        public static void ComputeDockPose(in BuildingEntity factory,
            out Vec3 gatePos, out Vec3 dockPos, out Vec3 dockForward)
        {
            float w = factory.Width;
            float d = factory.Depth;
            var towardRoad = factory.Footprint.Axis.PerpLeft;
            gatePos = ToWorld(factory, GateLocalX(w), GateLocalZ(d));
            dockPos = ToWorld(factory, -w * 0.14f, d * 0.08f);
            dockForward = new Vec3(towardRoad.X, 0f, towardRoad.Z);
        }
    }

    public static class VietnamCommercialLayout
    {
        public static int ParkingBayCount(BuildingModel model) => model switch
        {
            BuildingModel.VnWholesaleMarket => 8,
            BuildingModel.VnSupermarket => 10,
            BuildingModel.VnShophouseRow => 12,
            BuildingModel.VnShoppingPlaza => 16,
            BuildingModel.VnMegaMall => 20,
            BuildingModel.VnGradeATower => 16,
            _ => 0
        };

        public static int EffectiveParkingBayCount(in BuildingEntity building)
        {
            int count = ParkingBayCount(building.Model);
            if ((building.UpgradeFlags & BuildingUpgradeFlags.ParkingOrDockBoost) != 0)
                count += (count + 1) / 2;
            return count;
        }

        public static float MainGateLocalX(float width) => -width * 0.22f;
        public static float MainGateLocalZ(float depth) => depth * 0.5f - 1.5f;

        public static void ParkingBounds(BuildingModel model, float width, float depth,
            out float x0, out float x1, out float z0, out float z1)
        {
            if (model == BuildingModel.VnMegaMall)
            {
                x0 = -width * 0.44f;
                x1 = width * 0.24f;
                z0 = depth * 0.16f;
                z1 = depth * 0.44f;
                return;
            }
            if (model == BuildingModel.VnShophouseRow)
            {
                x0 = -width * 0.42f;
                x1 = width * 0.42f;
                z0 = depth * 0.22f;
                z1 = depth * 0.44f;
                return;
            }
            x0 = width * 0.06f;
            x1 = width * 0.45f;
            z0 = depth * 0.22f;
            z1 = depth * 0.44f;
        }

        public static void DeliveryYardBounds(float width, float depth,
            out float x0, out float x1, out float z0, out float z1)
        {
            x0 = -width * 0.42f;
            x1 = -width * 0.04f;
            z0 = -depth * 0.46f;
            z1 = -depth * 0.28f;
        }

        public static Vec3 ToWorld(in BuildingEntity building, float localX, float localZ)
        {
            var p = building.Footprint.Center + building.Footprint.Axis * localX + building.Footprint.Axis.PerpLeft * localZ;
            return new Vec3(p.X, building.Position.Y, p.Z);
        }

        public static void ComputeParkingManeuver(in BuildingEntity building, int bay,
            out Vec3 gatePos, out Vec3 aislePos, out Vec3 bayPos, out Vec3 bayForward) =>
            IntegratedParkingLayout.ComputeWorld(building, bay, out gatePos, out aislePos, out bayPos, out bayForward);

        public static void ComputeDeliveryDockPose(in BuildingEntity building,
            out Vec3 serviceGatePos, out Vec3 dockPos, out Vec3 dockForward)
        {
            float w = building.Width;
            float d = building.Depth;
            DeliveryYardBounds(w, d, out float x0, out float x1, out float z0, out float z1);
            var towardRoad = building.Footprint.Axis.PerpLeft;
            serviceGatePos = ToWorld(building, -w * 0.44f, d * 0.44f);
            dockPos = ToWorld(building, (x0 + x1) * 0.5f, (z0 + z1) * 0.5f);
            dockForward = new Vec3(towardRoad.X, 0f, towardRoad.Z);
        }
    }

    public static class VietnamResidentialLayout
    {
        public static int ParkingBayCount(BuildingModel model) => model switch
        {
            BuildingModel.VnRuralHome => 2,
            BuildingModel.VnTownhouseRow => 6,
            BuildingModel.VnMiniApartment => 6,
            BuildingModel.VnVillaCompound => 8,
            BuildingModel.VnSocialHousing => 12,
            BuildingModel.VnMidriseCondo => 16,
            BuildingModel.VnLuxuryCondo => 20,
            BuildingModel.VnMegaUrban => 24,
            _ => 0
        };

        public static int EffectiveParkingBayCount(in BuildingEntity building)
        {
            int count = ParkingBayCount(building.Model);
            if ((building.UpgradeFlags & BuildingUpgradeFlags.ParkingOrDockBoost) != 0)
                count += (count + 1) / 2;
            return count;
        }

        public static bool HasBasementRamp(BuildingModel model) =>
            model is BuildingModel.VnMidriseCondo or BuildingModel.VnLuxuryCondo or BuildingModel.VnMegaUrban;

        public static float GateLocalX(BuildingModel model, float width) => model switch
        {
            BuildingModel.VnRuralHome => -width * 0.22f,
            BuildingModel.VnTownhouseRow => 0f,
            BuildingModel.VnMiniApartment => 0f,
            BuildingModel.VnVillaCompound => -width * 0.18f,
            BuildingModel.VnSocialHousing => 0f,
            BuildingModel.VnMidriseCondo => -width * 0.24f,
            BuildingModel.VnLuxuryCondo => 0f,
            BuildingModel.VnMegaUrban => 0f,
            _ => 0f
        };

        public static float GateLocalZ(float depth) => depth * 0.5f - 1.2f;

        public static void ParkingBounds(BuildingModel model, float width, float depth,
            out float x0, out float x1, out float z0, out float z1)
        {
            switch (model)
            {
                case BuildingModel.VnRuralHome:
                    x0 = -width * 0.34f; x1 = width * 0.10f;
                    z0 = depth * 0.14f; z1 = depth * 0.40f;
                    break;
                case BuildingModel.VnTownhouseRow:
                    x0 = -width * 0.40f; x1 = width * 0.40f;
                    z0 = depth * 0.24f; z1 = depth * 0.42f;
                    break;
                case BuildingModel.VnMiniApartment:
                    x0 = -width * 0.36f; x1 = width * 0.36f;
                    z0 = depth * 0.16f; z1 = depth * 0.40f;
                    break;
                case BuildingModel.VnVillaCompound:
                    x0 = -width * 0.38f; x1 = width * 0.38f;
                    z0 = -depth * 0.08f; z1 = depth * 0.36f;
                    break;
                case BuildingModel.VnSocialHousing:
                    x0 = -width * 0.42f; x1 = width * 0.42f;
                    z0 = depth * 0.22f; z1 = depth * 0.42f;
                    break;
                case BuildingModel.VnMidriseCondo:
                    x0 = -width * 0.42f; x1 = width * 0.42f;
                    z0 = depth * 0.20f; z1 = depth * 0.42f;
                    break;
                case BuildingModel.VnLuxuryCondo:
                    x0 = -width * 0.44f; x1 = width * 0.44f;
                    z0 = depth * 0.22f; z1 = depth * 0.43f;
                    break;
                default: // VnMegaUrban
                    x0 = -width * 0.44f; x1 = width * 0.44f;
                    z0 = depth * 0.24f; z1 = depth * 0.44f;
                    break;
            }
        }

        public static Vec3 ToWorld(in BuildingEntity building, float localX, float localZ, float localYOffset = 0f)
        {
            var right = building.Footprint.Axis;
            var towardRoad = right.PerpLeft;
            var p = building.Footprint.Center + right * localX + towardRoad * localZ;
            return new Vec3(p.X, building.Position.Y + localYOffset, p.Z);
        }

        public static void ComputeParkingManeuver(in BuildingEntity home, int bay,
            out Vec3 gatePos, out Vec3 aislePos, out Vec3 bayPos, out Vec3 bayForward) =>
            IntegratedParkingLayout.ComputeWorld(home, bay, out gatePos, out aislePos, out bayPos, out bayForward);
    }
}
