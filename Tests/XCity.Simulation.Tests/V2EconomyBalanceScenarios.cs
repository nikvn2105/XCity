using System;
using System.Collections.Generic;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    internal enum BalanceScenario { Starter, HousingHeavy, IndustryHeavy, Expansion, RoadsOnly }

    // The utility tests' City prebuilds its roads and bypasses pollution separation.
    // Use a separate coast fixture so these runs can charge all construction and enforce siting.
    internal sealed class V2EconomyBalanceCity
    {
        internal const int ExpansionInterval = 180;
        private const int MainStreet = 400;
        private const int Junction = 250;
        private const int BlockDepth = 110;
        private const int ExpansionReserve = 5_000;

        private readonly ContinuousHeightmap _terrain = new ContinuousHeightmap(257, 2);
        private readonly RoadNetworkV2 _roads = new RoadNetworkV2(512);
        private readonly BuildingManagerV2 _buildings;
        private readonly List<EntityId> _nearbyNodes = new List<EntityId>();
        private readonly Queue<Func<bool>> _construction = new Queue<Func<bool>>();
        private readonly HashSet<BuildingModel> _servicesBuilt = new HashSet<BuildingModel>();
        private int _nextWave;

        private readonly LaneGraph _lanes = new LaneGraph();
        private VehicleSimulationV2 _fleet;
        private TrafficSignalSystemV2 _signals;
        private EmergencyDispatchV2 _emergency;
        private int _fleetRoadVersion = -1;

        internal CityEconomyV2 Economy { get; }

        internal V2EconomyBalanceCity(BalanceScenario scenario, uint seed)
        {
            int resolution = _terrain.VertexResolution;
            for (int x = 0; x < resolution; x++)
            {
                const float shore = 424;
                for (int z = 0; z < resolution; z++)
                    _terrain.SetHeight(x * resolution + z, (shore - z * 2) * .05f);
            }

            var zones = new ZoneStripSystem(_roads, _terrain);
            _buildings = new BuildingManagerV2(_roads, _terrain, CityBuildRules.StartingMoney, zones);
            Economy = new CityEconomyV2(_buildings, seed: seed);

            var roadKind = scenario == BalanceScenario.RoadsOnly ? RoadKind.Avenue : RoadKind.Street;
            Assert.True(BuildRoad(20, MainStreet, Junction, MainStreet, roadKind));
            Assert.True(BuildRoad(Junction, MainStreet, 480, MainStreet, roadKind));
            if (scenario == BalanceScenario.RoadsOnly) return;

            Place(BuildingModel.WaterPump, 45, 413.9f);
            Place(BuildingModel.SewagePlant, 390, 415.9f);
            Place(BuildingModel.DieselPlant, 465, 390);
            Place(BuildingModel.Market, 211, 390);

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

        internal void StepEmergencyFleet()
        {
            if (_fleetRoadVersion != _roads.Version)
            {
                _fleetRoadVersion = _roads.Version;
                _lanes.Build(_roads, _terrain);
                _signals = new TrafficSignalSystemV2(_roads, _lanes);
                _fleet = new VehicleSimulationV2(_roads, _lanes, _signals);
                if (_emergency == null)
                {
                    _emergency = new EmergencyDispatchV2(_buildings, _lanes, _fleet);
                    Economy.Incidents.Bind(_emergency);
                }
                else _emergency.Rebind(_lanes, _fleet);
            }
            // Advance the same systems and in the same order as CityWorldV2.
            const float frameSeconds = .125f;
            for (int frame = 0; frame < GameClock.TickSeconds / frameSeconds; frame++)
            {
                _signals.Step(frameSeconds);
                _fleet.Step(frameSeconds);
                Economy.Incidents.Step(frameSeconds);
                _emergency.Step(frameSeconds);
            }
        }

        internal void AddJobsForHousingRecovery()
        {
            Place(BuildingModel.Workshop, 315, 390);
            Place(BuildingModel.VnMechanicalPlant, 365, 390);
        }

        internal void Expand()
        {
            if (Economy.IsBankrupt) return;

            AddService(BuildingModel.PrimarySchool, 175, 390);
            AddService(BuildingModel.Clinic, 43, 390);
            AddService(BuildingModel.Landfill, 405, 390);
            AddService(BuildingModel.PolicePost, 280, 390);
            AddService(BuildingModel.FireStationSmall, 350, 390);
            AddService(BuildingModel.Cemetery, 461, MainStreet - BlockDepth + 11);

            // One wave per interval. If funds run low, resume the same wave at the next interval.
            const int waves = 6;
            if (_construction.Count == 0 && _nextWave < waves) PlanWave(_nextWave++);
            while (_construction.TryPeek(out var build) && build()) _construction.Dequeue();
        }

        private void PlanWave(int wave)
        {
            int street = MainStreet - (wave / 2 + 1) * BlockDepth;
            if (wave % 2 == 0)
            {
                _construction.Enqueue(() => BuildRoad(Junction, street + BlockDepth, Junction, street, reserve: ExpansionReserve));
                _construction.Enqueue(() => BuildRoad(Junction, street, 20, street, reserve: ExpansionReserve));
                _construction.Enqueue(() => BuildRoad(Junction, street, 480, street, reserve: ExpansionReserve));
            }

            if (wave == 2)
            {
                // The next district sits outside the starter services' coverage.
                QueueBuilding(BuildingModel.Clinic, 37, street - 11);
                QueueBuilding(BuildingModel.PolicePost, 225, street + 11);
            }

            // Residential : commercial : industrial = 6 : 2 : 1 per wave.
            int lotZ = street + (wave % 2 == 0 ? -11 : 11);
            for (int i = 0; i < 6; i++) QueueBuilding(BuildingModel.VnMiniApartment, 61 + i * 27, lotZ);
            QueueBuilding(BuildingModel.Market, 328, lotZ);
            QueueBuilding(BuildingModel.Market, 279, lotZ);
            // Keep the larger plants on the same side of each street to leave room between blocks.
            QueueBuilding(wave % 2 == 0 ? BuildingModel.VnMechanicalPlant : BuildingModel.Workshop, 390, lotZ);
        }

        private void QueueBuilding(BuildingModel model, float x, float z) =>
            _construction.Enqueue(() => Build(model, x, z, ExpansionReserve));

        private void AddService(BuildingModel model, float x, float z)
        {
            if (!_servicesBuilt.Contains(model) && Economy.UnlockPopulation >= BuildingCatalog.UnlockPopulation(model) &&
                Build(model, x, z, ExpansionReserve)) _servicesBuilt.Add(model);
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
