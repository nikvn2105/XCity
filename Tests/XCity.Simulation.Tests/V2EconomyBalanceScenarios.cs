using System;
using System.Collections.Generic;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    internal enum BalanceScenario { Starter, HousingHeavy, IndustryHeavy, Expansion, RoadsOnly }

    // The utility tests' City prebuilds its roads and bypasses pollution separation.
    // Use a separate coast fixture so these runs can charge all construction and enforce siting.
    internal sealed partial class V2EconomyBalanceCity
    {
        internal const int ExpansionInterval = 180;
        private const int MainStreet = 400;
        private const int Junction = 250;
        private const int BlockDepth = 110;
        private const int ExpansionReserve = 5_000;

        private readonly ContinuousHeightmap _terrain;
        private readonly RoadNetworkV2 _roads;
        private readonly BuildingManagerV2 _buildings;
        private readonly List<EntityId> _nearbyNodes = new List<EntityId>();
        private readonly Queue<Func<bool>> _roadsToBuild = new Queue<Func<bool>>();
        private readonly List<Vec2> _homeSites = new List<Vec2>();
        private readonly List<Vec2> _shopSites = new List<Vec2>();
        private readonly List<Vec2> _industrySites = new List<Vec2>();
        private readonly HashSet<(BuildingModel Model, float X, float Z)> _servicesBuilt = new HashSet<(BuildingModel, float, float)>();
        private int _blocks, _backupPlants;
        internal bool BuildCemetery { get; set; } = true;
        internal int ActiveHearses => _deathcare.ActiveHearses;
        internal int CompletedDeathcarePickups => _deathcare.CompletedPickups;

        private readonly LaneGraph _lanes = new LaneGraph();
        private VehicleSimulationV2 _fleet;
        private TrafficSignalSystemV2 _signals;
        private EmergencyDispatchV2 _emergency;
        private DeathcareDispatchV2 _deathcare;
        private int _fleetRoadVersion = -1;

        internal CityEconomyV2 Economy { get; }

        internal V2EconomyBalanceCity(BalanceScenario scenario, uint seed, DistrictManagerV2 districts = null,
            bool reserveCoverageLots = false)
        {
            _terrain = new ContinuousHeightmap(reserveCoverageLots ? 385 : 257, 2);
            _roads = new RoadNetworkV2(_terrain.WorldSize);
            int resolution = _terrain.VertexResolution;
            for (int x = 0; x < resolution; x++)
            {
                const float shore = 424;
                for (int z = 0; z < resolution; z++)
                    _terrain.SetHeight(x * resolution + z, (shore - z * 2) * .05f);
            }

            var zones = new ZoneStripSystem(_roads, _terrain);
            _buildings = new BuildingManagerV2(_roads, _terrain, CityBuildRules.StartingMoney, zones, districts);
            Economy = new CityEconomyV2(_buildings, seed: seed);

            var roadKind = scenario == BalanceScenario.RoadsOnly ? RoadKind.Avenue : RoadKind.Street;
            Assert.True(BuildRoad(20, MainStreet, Junction, MainStreet, roadKind));
            Assert.True(BuildRoad(Junction, MainStreet, 480, MainStreet, roadKind));
            if (scenario == BalanceScenario.RoadsOnly) return;

            Place(BuildingModel.WaterPump, 45, 413.9f);
            Place(BuildingModel.SewagePlant, 390, 415.9f);
            Place(BuildingModel.DieselPlant, 465, 390);
            // Keep the 24 m frontage clear of the future school ending at x = 199 m.
            Place(BuildingModel.Market, 216, 390);

            if (scenario == BalanceScenario.HousingHeavy)
            {
                for (int i = 0; i < 6; i++) Place(BuildingModel.VnMiniApartment, 40 + i * 28, 390);
                return;
            }

            for (int i = 0; i < 5; i++) Place(BuildingModel.RowHouse, 70 + i * 15, 390);
            Place(BuildingModel.Workshop, 315, 390);
            if (scenario == BalanceScenario.IndustryHeavy)
            {
                Place(BuildingModel.VnMechanicalPlant, 365, 390);
                Assert.True(BuildRoad(Junction, MainStreet, Junction, 326));
                Assert.True(BuildRoad(Junction, 326, 480, 326));
                for (int i = 0; i < 7; i++) Place(BuildingModel.Workshop, 285 + i * 23, 315);
            }
        }

        internal void StepServiceVehicles()
        {
            if (_fleetRoadVersion != _roads.Version)
            {
                _fleetRoadVersion = _roads.Version;
                var lanes = _transitCity?.Lanes ?? _lanes;
                lanes.Build(_roads, _terrain);
                _signals = new TrafficSignalSystemV2(_roads, lanes);
                _fleet = new VehicleSimulationV2(_roads, lanes, _signals);
                if (_deathcare == null) _deathcare = new DeathcareDispatchV2(_buildings, lanes, _fleet);
                else _deathcare.Rebind(lanes, _fleet);
                if (_emergency == null)
                {
                    _emergency = new EmergencyDispatchV2(_buildings, lanes, _fleet);
                    Economy.Incidents.Bind(_emergency);
                }
                else _emergency.Rebind(lanes, _fleet);
                BindAuditTransit();
            }
            // Advance the same systems and in the same order as CityWorldV2.
            const float frameSeconds = .125f;
            for (int frame = 0; frame < GameClock.TickSeconds / frameSeconds; frame++)
            {
                _signals.Step(frameSeconds);
                _transitWalkers?.Step(frameSeconds);
                _fleet.Step(frameSeconds);
                StepBusCorridor(frameSeconds, frame);
                _deathcare.Step(frameSeconds);
                StepAuditTransit(frameSeconds, frame);
                Economy.Incidents.Step(frameSeconds);
                _emergency.Step(frameSeconds);
                SampleBusCorridor(frame);
            }
        }

        internal void AddJobsForHousingRecovery()
        {
            Place(BuildingModel.Workshop, 315, 390);
            Place(BuildingModel.VnMechanicalPlant, 365, 390);
        }

        internal void Expand(int tick)
        {
            if (tick % ExpansionInterval == 0)
            {
                AddService(BuildingModel.PrimarySchool, 175, 390);
                AddService(BuildingModel.Clinic, 43, 390);
                AddService(BuildingModel.Landfill, 405, 390);
                AddService(BuildingModel.PolicePost, 280, 390);
                AddService(BuildingModel.FireStationSmall, 350, 390);
                if (BuildCemetery)
                    AddService(BuildingModel.Cemetery, 461, MainStreet - BlockDepth + 11);

                if (_roadsToBuild.Count == 0 && _blocks < 3) PlanBlock();
                while (_roadsToBuild.TryPeek(out var build) && build()) _roadsToBuild.Dequeue();
            }
            if (_roadsToBuild.Count != 0) return;
            if (_blocks >= 2)
            {
                AddService(BuildingModel.Clinic, 37, MainStreet - 2 * BlockDepth - 11);
                AddService(BuildingModel.PolicePost, 225, MainStreet - 2 * BlockDepth + 11);
                AddService(BuildingModel.FireStationSmall, 465, MainStreet - 2 * BlockDepth - 11);
            }

            if (_blocks == 3 && Economy.Population >= 1_000)
                AddService(BuildingModel.Clinic, 37, MainStreet - 3 * BlockDepth - 11);

            // Reserve headroom for daily peaks before the next investment decision.
            var utilities = Economy.Utilities;
            if (_backupPlants < 2 && utilities.PowerDemandKw * 100 >= utilities.PowerCapacityKw * 85)
            {
                float x = _backupPlants == 0 ? 465 : 330;
                if (Build(BuildingModel.DieselPlant, x, MainStreet + 13, ExpansionReserve)) _backupPlants++;
            }

            // Read the latest demand between purchases, allowing a housing cycle for move-ins.
            int residential = _homeSites.Count > 0 ? Economy.ResidentialDemand : 0;
            int commercial = _shopSites.Count > 0 ? Economy.CommercialDemand : 0;
            int industrial = _industrySites.Count > 0 ? Economy.IndustrialDemand : 0;
            int demand = Math.Max(residential, Math.Max(commercial, industrial));
            if (demand <= 0) return;
            if (demand == residential) BuildNext(_homeSites, BuildingModel.VnMiniApartment);
            else if (demand == commercial) BuildNext(_shopSites, BuildingModel.VnSupermarket);
            else BuildNext(_industrySites, BuildingModel.VnMechanicalPlant);
        }

        private void PlanBlock()
        {
            int previousStreet = MainStreet - _blocks * BlockDepth;
            int street = previousStreet - BlockDepth;
            _roadsToBuild.Enqueue(() => BuildRoad(Junction, previousStreet, Junction, street, reserve: ExpansionReserve));
            _roadsToBuild.Enqueue(() => BuildRoad(Junction, street, 20, street, reserve: ExpansionReserve));
            _roadsToBuild.Enqueue(() => BuildRoad(Junction, street, 480, street, reserve: ExpansionReserve));
            // Give the first two districts a second way out instead of routing every trip via one junction.
            if (_blocks < 2)
                _roadsToBuild.Enqueue(() => BuildRoad(20, previousStreet, 20, street, RoadKind.Avenue, ExpansionReserve));
            for (int side = -1; side <= 1; side += 2)
            {
                int lotZ = street + side * 11;
                for (int i = 0; i < 6; i++) _homeSites.Add(new Vec2(61 + i * 27, lotZ));
                _shopSites.Add(new Vec2(282, lotZ));
                _shopSites.Add(new Vec2(332, lotZ));
                _industrySites.Add(new Vec2(side < 0 || _blocks == 0 ? 390 : 458, lotZ));
            }
            _blocks++;
        }

        private void BuildNext(List<Vec2> sites, BuildingModel model)
        {
            var site = sites[0];
            // An audit intervention can occupy an otherwise planned development parcel.
            if (_transitCity != null &&
                !_buildings.TryQuoteManualPlacement(model, site, 0, 1, out _, out var failure) &&
                failure == BuildingPlacementFailure.InvalidSite)
            {
                BlockedGrowthSites++;
                sites.RemoveAt(0);
                return;
            }
            if (Build(model, site.X, site.Z, ExpansionReserve)) sites.RemoveAt(0);
        }

        private void AddService(BuildingModel model, float x, float z)
        {
            var site = (model, x, z);
            if (!_servicesBuilt.Contains(site) && Economy.UnlockPopulation >= BuildingCatalog.UnlockPopulation(model) &&
                Build(model, x, z, ExpansionReserve)) _servicesBuilt.Add(site);
        }

        private void Place(BuildingModel model, float x, float z) =>
            Assert.True(Build(model, x, z, 0), $"Thiếu vốn xây {model} tại ({x}, {z}).");

        private bool Build(BuildingModel model, float x, float z, int reserve)
        {
            Assert.True(Economy.UnlockPopulation >= BuildingCatalog.UnlockPopulation(model), $"{model} chưa mở khóa.");
            var position = new Vec2(x, z);
            if (!_buildings.TryQuoteManualPlacement(model, position, 0, 1, out var quote, out var failure))
            {
                Assert.True(failure == BuildingPlacementFailure.InsufficientFunds, $"{model} tại ({x}, {z}): {failure}");
                return false;
            }
            Assert.True(quote.Access.IsValid, $"{model} tại ({x}, {z}) thiếu đường vào.");
            if (BuildingCatalog.Get(model).Cost > Economy.AvailableFunds - reserve) return false;
            Assert.True(_buildings.TryPlaceManual(model, position, 0, 1, out _), $"{model} tại ({x}, {z}).");
            return true;
        }

        private bool BuildRoad(float x1, float z1, float x2, float z2, RoadKind kind = RoadKind.Street, int reserve = 0)
        {
            var start = NodeAt(x1, z1);
            var end = NodeAt(x2, z2);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(RoadPoint(x1, z1, start), RoadPoint(x2, z2, end)), Kind = kind,
                StartNode = start, EndNode = end,
                Budget = Economy.AvailableFunds - reserve, IsBlocked = _buildings.OverlapsRoadSite
            };
            if (!RoadBuilderV2.QuoteRoad(_roads, _terrain, request, out var quote))
            {
                Assert.True(quote.Failure == RoadBuildFailure.InsufficientFunds, $"Đường tại ({x1}, {z1}) tới ({x2}, {z2}): {quote.Failure}");
                return false;
            }
            Assert.True(Economy.TryBuildRoad(quote), $"Đường tại ({x1}, {z1}) tới ({x2}, {z2}).");
            return true;
        }

        // A snapped endpoint uses the node elevation. Construction may have graded the terrain below it.
        private Vec3 RoadPoint(float x, float z, EntityId node) =>
            _roads.TryGetNode(node, out var existing) ? existing.Position : new Vec3(x, _terrain.SampleHeight(x, z), z);

        private EntityId NodeAt(float x, float z)
        {
            _nearbyNodes.Clear();
            _roads.QueryNodesInRadius(new Vec2(x, z), .1f, _nearbyNodes);
            return _nearbyNodes.Count == 0 ? default : Assert.Single(_nearbyNodes);
        }
    }
}
