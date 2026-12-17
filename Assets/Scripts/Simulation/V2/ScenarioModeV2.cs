using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum ScenarioKindV2 : byte
    {
        None = 0,
        TrafficRescue = 1,
        IslandMetropolis = 2,
        DebtRecovery = 3
    }

    public enum ScenarioStatusV2 : byte
    {
        Inactive = 0,
        Active = 1,
        Won = 2,
        Lost = 3
    }

    [Serializable]
    public struct SavedScenarioState
    {
        public int Kind;
        public int Status;
        public long StartTick;
        public int TimeLimitDays;
        public int BaselinePopulation;
        public int ElapsedDays;
    }

    public readonly struct ScenarioDefinitionV2
    {
        public readonly ScenarioKindV2 Kind;
        public readonly MapSpec Map;
        public readonly int StartingMoney;
        public readonly int TimeLimitDays;
        public readonly int TargetValue;

        public ScenarioDefinitionV2(ScenarioKindV2 kind, MapSpec map, int startingMoney, int timeLimitDays, int targetValue)
        {
            Kind = kind;
            Map = map;
            StartingMoney = startingMoney;
            TimeLimitDays = timeLimitDays;
            TargetValue = targetValue;
        }
    }

    public static class ScenarioCatalogV2
    {
        public const int TrafficRescueTimeLimitDays = 30;
        public const int TrafficRescueTargetFlowPercent = 75;
        public const int TrafficRescueMinPopPercent = 80;
        public const int TrafficRescueDefaultMinPopulation = 100;

        public const int IslandMetropolisTimeLimitDays = 60;
        public const int IslandMetropolisTargetPopulation = 5000;

        public const int DebtRecoveryTimeLimitDays = 45;
        public const int DebtRecoveryTargetCash = 30000;

        public static readonly ScenarioDefinitionV2 TrafficRescue = new ScenarioDefinitionV2(
            ScenarioKindV2.TrafficRescue,
            MapSpec.Classic,
            35000,
            TrafficRescueTimeLimitDays,
            TrafficRescueTargetFlowPercent);

        public static readonly ScenarioDefinitionV2 IslandMetropolis = new ScenarioDefinitionV2(
            ScenarioKindV2.IslandMetropolis,
            new MapSpec(MapStyle.Islands, 4201, coastalProfiles: true),
            65000,
            IslandMetropolisTimeLimitDays,
            IslandMetropolisTargetPopulation);

        public static readonly ScenarioDefinitionV2 DebtRecovery = new ScenarioDefinitionV2(
            ScenarioKindV2.DebtRecovery,
            new MapSpec(MapStyle.RiverDelta, 7309, coastalProfiles: true),
            8000,
            DebtRecoveryTimeLimitDays,
            DebtRecoveryTargetCash);

        public static ScenarioDefinitionV2 Get(ScenarioKindV2 kind) => kind switch
        {
            ScenarioKindV2.TrafficRescue => TrafficRescue,
            ScenarioKindV2.IslandMetropolis => IslandMetropolis,
            ScenarioKindV2.DebtRecovery => DebtRecovery,
            _ => default
        };
    }

    /// <summary>
    /// Challenge scenario state machine (TrafficRescue, IslandMetropolis, DebtRecovery)
    /// with deterministic day-based win/lose evaluation, 0-alloc per-tick stepping,
    /// and backward-compatible CitySnapshotV2 serialization (defaults to None for normal saves).
    /// </summary>
    public sealed class ScenarioModeV2
    {
        private readonly List<EntityId> _edgeScratch = new List<EntityId>(64);
        private readonly List<EntityId> _buildingScratch = new List<EntityId>(64);
        private int _cachedRoadVersion = -1;
        private int _cachedBuildingVersion = -1;
        private bool _hasBridge;
        private bool _hasFerryTerminal;

        public ScenarioKindV2 Kind { get; private set; }
        public ScenarioStatusV2 Status { get; private set; }
        public long StartTick { get; private set; }
        public int TimeLimitDays { get; private set; }
        public int BaselinePopulation { get; private set; }
        public int ElapsedDays { get; private set; }
        public bool HasWaterLink { get; private set; }

        public ScenarioStatusV2 PendingOutcome { get; private set; }

        public bool HasScenario => Kind != ScenarioKindV2.None;
        public bool IsActive => Kind != ScenarioKindV2.None && Status == ScenarioStatusV2.Active;
        public int RemainingDays => TimeLimitDays > 0 ? Math.Max(0, TimeLimitDays - ElapsedDays) : 0;

        public int RequiredStablePopulation => BaselinePopulation > 0
            ? Math.Max(1, (int)((long)BaselinePopulation * ScenarioCatalogV2.TrafficRescueMinPopPercent / 100L))
            : ScenarioCatalogV2.TrafficRescueDefaultMinPopulation;

        public void Start(ScenarioKindV2 kind, long currentTick, int baselinePopulation = 0, int customTimeLimitDays = 0)
        {
            if (kind == ScenarioKindV2.None)
            {
                Reset();
                return;
            }

            var def = ScenarioCatalogV2.Get(kind);
            Kind = kind;
            Status = ScenarioStatusV2.Active;
            StartTick = Math.Max(0L, currentTick);
            TimeLimitDays = customTimeLimitDays > 0 ? customTimeLimitDays : def.TimeLimitDays;
            BaselinePopulation = Math.Max(0, baselinePopulation);
            ElapsedDays = 0;
            HasWaterLink = false;
            PendingOutcome = ScenarioStatusV2.Inactive;
            InvalidateWaterLinkCache();
        }

        public void Reset()
        {
            Kind = ScenarioKindV2.None;
            Status = ScenarioStatusV2.Inactive;
            StartTick = 0;
            TimeLimitDays = 0;
            BaselinePopulation = 0;
            ElapsedDays = 0;
            HasWaterLink = false;
            PendingOutcome = ScenarioStatusV2.Inactive;
            InvalidateWaterLinkCache();
        }

        public bool TryConsumeOutcome(out ScenarioStatusV2 outcome)
        {
            outcome = PendingOutcome;
            if (outcome != ScenarioStatusV2.Won && outcome != ScenarioStatusV2.Lost)
                return false;
            PendingOutcome = ScenarioStatusV2.Inactive;
            return true;
        }

        public SavedScenarioState Capture()
        {
            if (Kind == ScenarioKindV2.None)
                return default;

            return new SavedScenarioState
            {
                Kind = (int)Kind,
                Status = (int)Status,
                StartTick = StartTick,
                TimeLimitDays = TimeLimitDays,
                BaselinePopulation = BaselinePopulation,
                ElapsedDays = ElapsedDays
            };
        }

        public void Restore(SavedScenarioState saved)
        {
            if (saved.Kind <= 0 || saved.Kind > (int)ScenarioKindV2.DebtRecovery)
            {
                Reset();
                return;
            }

            Kind = (ScenarioKindV2)saved.Kind;
            Status = saved.Status >= (int)ScenarioStatusV2.Active && saved.Status <= (int)ScenarioStatusV2.Lost
                ? (ScenarioStatusV2)saved.Status
                : ScenarioStatusV2.Active;
            StartTick = Math.Max(0L, saved.StartTick);
            var def = ScenarioCatalogV2.Get(Kind);
            TimeLimitDays = saved.TimeLimitDays > 0 ? saved.TimeLimitDays : def.TimeLimitDays;
            BaselinePopulation = Math.Max(0, saved.BaselinePopulation);
            ElapsedDays = Math.Max(0, saved.ElapsedDays);
            HasWaterLink = false;
            PendingOutcome = ScenarioStatusV2.Inactive;
            InvalidateWaterLinkCache();
        }

        /// <summary>
        /// Zero-allocation per-tick scenario evaluation called from CityEconomyV2.Tick().
        /// </summary>
        public void Step(CityEconomyV2 economy)
        {
            if (!IsActive || economy == null)
                return;

            long startDay = GameClock.DayAt(StartTick);
            long currentDay = GameClock.DayAt(economy.TickCount);
            ElapsedDays = currentDay > startDay ? (int)Math.Min(int.MaxValue, currentDay - startDay) : 0;

            if (Kind == ScenarioKindV2.IslandMetropolis)
                RefreshWaterLink(economy);

            if (economy.IsBankrupt)
            {
                Status = ScenarioStatusV2.Lost;
                PendingOutcome = ScenarioStatusV2.Lost;
                return;
            }

            if (IsWinConditionMet(economy))
            {
                Status = ScenarioStatusV2.Won;
                PendingOutcome = ScenarioStatusV2.Won;
                return;
            }

            if (TimeLimitDays > 0 && ElapsedDays >= TimeLimitDays)
            {
                Status = ScenarioStatusV2.Lost;
                PendingOutcome = ScenarioStatusV2.Lost;
            }
        }

        public bool IsWinConditionMet(CityEconomyV2 economy)
        {
            if (economy == null || Kind == ScenarioKindV2.None)
                return false;

            switch (Kind)
            {
                case ScenarioKindV2.TrafficRescue:
                    return economy.TickCount > StartTick
                        && economy.EffectiveTrafficFlowPercent >= ScenarioCatalogV2.TrafficRescueTargetFlowPercent
                        && economy.Population >= RequiredStablePopulation;

                case ScenarioKindV2.IslandMetropolis:
                    RefreshWaterLink(economy);
                    return economy.Population >= ScenarioCatalogV2.IslandMetropolisTargetPopulation
                        && HasWaterLink
                        && economy.Budget.Net > 0;

                case ScenarioKindV2.DebtRecovery:
                    return economy.LoanBalance <= 0
                        && economy.Money >= ScenarioCatalogV2.DebtRecoveryTargetCash;

                default:
                    return false;
            }
        }

        private void InvalidateWaterLinkCache()
        {
            _cachedRoadVersion = -1;
            _cachedBuildingVersion = -1;
            _hasBridge = false;
            _hasFerryTerminal = false;
        }

        private void RefreshWaterLink(CityEconomyV2 economy)
        {
            bool hasFerryRoute = economy.Transit != null && economy.Transit.CountRoutes(TransitModeV2.Ferry) > 0;
            if (hasFerryRoute)
            {
                HasWaterLink = true;
                return;
            }

            var roads = economy.Buildings.Roads;
            if (roads.Version != _cachedRoadVersion)
            {
                _cachedRoadVersion = roads.Version;
                _hasBridge = false;
                roads.CopyEdgeIds(_edgeScratch);
                for (int i = 0; i < _edgeScratch.Count; i++)
                {
                    if (roads.TryGetEdge(_edgeScratch[i], out var edge) && edge.Elevation == RoadElevationMode.Bridge)
                    {
                        _hasBridge = true;
                        break;
                    }
                }
            }

            if (_hasBridge)
            {
                HasWaterLink = true;
                return;
            }

            var buildings = economy.Buildings;
            if (buildings.Version != _cachedBuildingVersion)
            {
                _cachedBuildingVersion = buildings.Version;
                _hasFerryTerminal = false;
                buildings.CopyIds(_buildingScratch);
                for (int i = 0; i < _buildingScratch.Count; i++)
                {
                    if (buildings.TryGet(_buildingScratch[i], out var b) && b.Model == BuildingModel.FerryTerminal)
                    {
                        _hasFerryTerminal = true;
                        break;
                    }
                }
            }

            HasWaterLink = _hasFerryTerminal;
        }
    }

    public static class ScenarioFactoryV2
    {
        public static RestoredCityV2 CreateCity(ScenarioKindV2 kind)
        {
            var def = ScenarioCatalogV2.Get(kind);
            if (kind == ScenarioKindV2.None)
                return RestoredCityV2.Create(MapSpec.Classic);

            switch (kind)
            {
                case ScenarioKindV2.TrafficRescue:
                    return CreateTrafficRescueCity(def);

                case ScenarioKindV2.IslandMetropolis:
                    return CreateIslandMetropolisCity(def);

                case ScenarioKindV2.DebtRecovery:
                    return CreateDebtRecoveryCity(def);

                default:
                    return RestoredCityV2.Create(MapSpec.Classic);
            }
        }

        private static RestoredCityV2 CreateTrafficRescueCity(ScenarioDefinitionV2 def)
        {
            var terrain = new ContinuousHeightmap(257, 8);
            // Narrow river on the east edge for water & sewage utilities.
            for (int x = 150; x <= 158; x++)
                for (int z = 0; z < terrain.VertexResolution; z++)
                    terrain.SetHeight(x * terrain.VertexResolution + z, -4.5f);

            var roads = new RoadNetworkV2(terrain.WorldSize);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var zones = new ZoneStripSystem(roads, terrain);
            // Temporary large construction budget, reset to StartingMoney after placing starter structures.
            var buildings = new BuildingManagerV2(roads, terrain, 2000000, zones, districts, sandbox: false);
            var rail = new RailNetworkV2(terrain.WorldSize);

            // Single narrow street bottleneck linking dense residential blocks on the west to jobs on the east.
            var westTop = roads.AddNode(new Vec3(360, 0, 560));
            var westMid = roads.AddNode(new Vec3(360, 0, 480));
            var westBot = roads.AddNode(new Vec3(360, 0, 400));
            var neckWest = roads.AddNode(new Vec3(460, 0, 480), hasTrafficLight: true);
            var neckEast = roads.AddNode(new Vec3(700, 0, 480), hasTrafficLight: true);
            var eastTop = roads.AddNode(new Vec3(840, 0, 560));
            var eastMid = roads.AddNode(new Vec3(840, 0, 480));
            var eastBot = roads.AddNode(new Vec3(840, 0, 400));
            var riverRoad = roads.AddNode(new Vec3(1170, 0, 480));
            var riverNorth = roads.AddNode(new Vec3(1170, 0, 580));

            Connect(roads, westTop, westMid, RoadKind.Street);
            Connect(roads, westMid, westBot, RoadKind.Street);
            Connect(roads, westMid, neckWest, RoadKind.Street);
            Connect(roads, neckWest, neckEast, RoadKind.Street);
            Connect(roads, neckEast, eastMid, RoadKind.Street);
            Connect(roads, eastTop, eastMid, RoadKind.Street);
            Connect(roads, eastMid, eastBot, RoadKind.Street);
            Connect(roads, eastMid, riverRoad, RoadKind.Street);
            Connect(roads, riverRoad, riverNorth, RoadKind.Street);

            // Dense residential blocks on the west side.
            for (int i = 0; i < 6; i++)
            {
                float z = 412 + i * 26;
                PlaceStarter(buildings, BuildingModel.Apartment, new Vec2(346, z));
                PlaceStarter(buildings, BuildingModel.Apartment, new Vec2(374, z));
            }

            // Commercial and industrial employers on the east side.
            for (int i = 0; i < 5; i++)
            {
                float z = 416 + i * 30;
                PlaceStarter(buildings, BuildingModel.Market, new Vec2(824, z));
                PlaceStarter(buildings, BuildingModel.Factory, new Vec2(856, z));
            }

            // Utilities so the city is healthy aside from heavy traffic congestion.
            PlaceStarter(buildings, BuildingModel.GasPlant, new Vec2(1020, 496));
            PlaceStarterShore(buildings, BuildingModel.LargeWaterPump, 560f);
            PlaceStarterShore(buildings, BuildingModel.WastewaterWorks, 500f);
            PlaceStarter(buildings, BuildingModel.Landfill, new Vec2(960, 496));

            zones.SyncWithRoadNetwork();
            var economy = new CityEconomyV2(buildings, districts, residentSeed: unchecked((uint)def.Map.Seed));
            economy.Tick();
            // Reset cash to exact scenario starting money (after the baseline tick charged upkeep).
            buildings.ApplyOperatingResult(def.StartingMoney - buildings.Money);
            int baselinePop = Math.Max(economy.Population, ScenarioCatalogV2.TrafficRescueDefaultMinPopulation);
            economy.Scenario.Start(ScenarioKindV2.TrafficRescue, economy.TickCount, baselinePop, def.TimeLimitDays);

            return new RestoredCityV2(economy, def.Map, rail,
                Array.Empty<SavedBusStop>(), Array.Empty<SavedTransitRoute>(), new SavedGameClock { Speed = 1 });
        }

        private static RestoredCityV2 CreateIslandMetropolisCity(ScenarioDefinitionV2 def)
        {
            var city = RestoredCityV2.Create(def.Map, def.StartingMoney, sandbox: false);
            city.Economy.Scenario.Start(ScenarioKindV2.IslandMetropolis, city.Economy.TickCount, 0, def.TimeLimitDays);
            return city;
        }

        private static RestoredCityV2 CreateDebtRecoveryCity(ScenarioDefinitionV2 def)
        {
            var city = RestoredCityV2.Create(def.Map, def.StartingMoney, sandbox: false);
            // Start with heavy existing bank debt (already spent before the player took office)
            // and slightly elevated utility funding creating mild budget pressure.
            var loans = new[]
            {
                CityLoanV2.Create(LoanTierV2.Development),
                CityLoanV2.Create(LoanTierV2.Small)
            };
            city.Economy.RestoreBankLoans(loans);
            city.Economy.SetFunding(BudgetService.Power, 115);
            city.Economy.SetFunding(BudgetService.Water, 115);
            city.Economy.Scenario.Start(ScenarioKindV2.DebtRecovery, city.Economy.TickCount, 0, def.TimeLimitDays);
            return city;
        }

        private static EntityId Connect(RoadNetworkV2 roads, EntityId a, EntityId b, RoadKind kind)
        {
            roads.TryGetNode(a, out var start);
            roads.TryGetNode(b, out var end);
            return roads.AddEdge(a, b, CubicBezier3D.Line(start.Position, end.Position), kind);
        }

        private static void PlaceStarter(BuildingManagerV2 buildings, BuildingModel model, Vec2 pos)
        {
            if (!buildings.TryPlaceManual(model, pos, 0f, 1f, out var placed))
                return;
            ref var building = ref buildings.GetSimulationRef(placed.BuildingId);
            if (model == BuildingModel.Apartment)
            {
                building.Level = 2;
                building.ResidentCount = (ushort)Math.Min(ushort.MaxValue, HousingRules.Capacity(UtilitiesV2.Facts(building)));
            }
        }

        private static void PlaceStarterShore(BuildingManagerV2 buildings, BuildingModel model, float z)
        {
            for (float x = 1200f; x >= 1170f; x -= 1f)
            {
                if (buildings.TryPlaceFixedShoreBuilding(model, new Vec2(x, z), -MathF.PI / 2f, out _))
                    return;
            }
        }
    }
}
