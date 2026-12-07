using System;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2TransitPassengerBoardingTests
    {
        private static (RestoredCityV2 city, TrafficSignalSystemV2 signals, VehicleSimulationV2 fleet,
            FreightLogisticsV2 freight, CitizenSimulationV2 walkers, TransitOperationsV2 ops,
            SavedId busStopA, SavedId busStopB, SavedId busRoute,
            SavedId metroA, SavedId metroB, SavedId metroRoute) BuildTransitTestCity(int residentsPerBuilding = 48, bool includeMetro = true)
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var rail = new RailNetworkV2(512);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);

            var pA = new Vec3(20, 0, 90);
            var pB = new Vec3(420, 0, 90);
            var pC = new Vec3(420, 0, 290);
            var pD = new Vec3(20, 0, 290);
            var na = roads.AddNode(pA);
            var nb = roads.AddNode(pB);
            var nc = roads.AddNode(pC);
            var nd = roads.AddNode(pD);
            var mainEdge = roads.AddEdge(na, nb, CubicBezier3D.Line(pA, pB), RoadKind.Street);
            roads.AddEdge(nb, nc, CubicBezier3D.Line(pB, pC), RoadKind.Street);
            roads.AddEdge(nc, nd, CubicBezier3D.Line(pC, pD), RoadKind.Street);
            roads.AddEdge(nd, na, CubicBezier3D.Line(pD, pA), RoadKind.Street);

            RoadAccessPoint Access(float x, float direction = -1) => new RoadAccessPoint
            {
                EdgeId = mainEdge,
                Distance = x - 20,
                Side = (sbyte)direction,
                RoadPoint = new Vec3(x, 0, 90),
                OutwardNormal = new Vec3(0, 0, direction)
            };

            int nextId = 1;
            SavedId AddBuilding(CellType type, BuildingModel model, float x, float z, int residents = 0)
            {
                var id = new EntityId(nextId++, 1);
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = id,
                    Type = type,
                    Model = model,
                    Level = 2,
                    Height = 6,
                    Width = 10,
                    Depth = 10,
                    Position = new Vec3(x, 0, z),
                    Access = Access(x, z < 90 ? -1 : 1),
                    ResidentCount = (ushort)residents,
                    Footprint = Obb2D.FromAngle(new Vec2(x, z), 5, 5, 0)
                });
                return new SavedId(id);
            }

            SavedId metroA = default;
            SavedId metroB = default;
            if (includeMetro)
            {
                // Metro track connecting two stations near the same street corridor.
                var railFrom = new Vec3(105, 0, 61);
                var railTo = new Vec3(305, 0, 61);
                Assert.True(rail.AddEdge(rail.AddNode(railFrom), rail.AddNode(railTo), CubicBezier3D.Line(railFrom, railTo)).IsValid);

                metroA = AddBuilding(CellType.CivicService, BuildingModel.MetroStation, 105, 61);
                metroB = AddBuilding(CellType.CivicService, BuildingModel.MetroStation, 305, 61);
            }

            // Homes and workplaces around both stops so commuters walk to stops and alight at destinations.
            foreach (float x in new[] { 95f, 115f, 295f, 315f })
            {
                AddBuilding(CellType.Residential, BuildingModel.Default, x, 76, residentsPerBuilding);
                AddBuilding(CellType.Commercial, BuildingModel.Default, x, 106);
            }

            var economy = new CityEconomyV2(buildings);
            var city = new RestoredCityV2(economy, MapSpec.Classic, rail, null, null, default);
            var busStopA = city.Transit.FindOrAddStop(mainEdge, 85, 1, out _);
            var busStopB = city.Transit.FindOrAddStop(mainEdge, 285, 1, out _);
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, new[] { busStopA, busStopB }, "Tuyến buýt 1", out var busRoute));
            SavedId metroRoute = default;
            if (includeMetro)
                Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Metro, new[] { metroA, metroB }, "Tuyến metro 1", out metroRoute));

            var signals = new TrafficSignalSystemV2(roads, city.Lanes);
            var fleet = new VehicleSimulationV2(roads, city.Lanes, signals);
            var freight = new FreightLogisticsV2(buildings, city.Lanes, fleet, rail);
            var walkers = new CitizenSimulationV2(city.Lanes, signals);
            var ops = new TransitOperationsV2(city);
            ops.BindFleet(fleet, freight);
            ops.BindWalkers(walkers);

            return (city, signals, fleet, freight, walkers, ops, busStopA, busStopB, busRoute, metroA, metroB, metroRoute);
        }

        [Fact]
        public void WaitingCitizensAccumulateAtBusAndMetroStopsAndBoardWithinCapacity()
        {
            var (city, signals, fleet, freight, walkers, ops, busStopA, busStopB, busRoute, metroA, metroB, metroRoute) =
                BuildTransitTestCity(residentsPerBuilding: 80);

            int peakBusWaiting = 0;
            int peakMetroWaiting = 0;
            int peakBusOnboard = 0;
            int peakMetroOnboard = 0;
            int peakVisibleWalkers = 0;
            bool busWaitingDecrementedOnBoard = false;
            bool metroWaitingDecrementedOnBoard = false;

            int prevBusWaiting = 0;
            int prevMetroWaiting = 0;

            for (int i = 0; i < 1200; i++)
            {
                signals.Step(0.1f);
                walkers.Step(0.1f);
                fleet.Step(0.1f);
                city.Rails.StepTrains(0.1f);
                freight.Step(0.1f);
                ops.Step(0.1f);

                int busWaiting = ops.WaitingAtStop(busStopA.Value) + ops.WaitingAtStop(busStopB.Value);
                int metroWaiting = ops.WaitingAtStop(metroA.Value) + ops.WaitingAtStop(metroB.Value);
                int busOnboard = ops.RouteOnboardRiders(busRoute.Value);
                int metroOnboard = ops.RouteOnboardRiders(metroRoute.Value);
                int visibleWalkers = ops.VisibleWaitingWalkersAtStop(busStopA.Value) + ops.VisibleWaitingWalkersAtStop(busStopB.Value)
                    + ops.VisibleWaitingWalkersAtStop(metroA.Value) + ops.VisibleWaitingWalkersAtStop(metroB.Value);

                Assert.InRange(busOnboard, 0, TransitOperationsV2.BusCapacity);
                Assert.InRange(metroOnboard, 0, TransitOperationsV2.MetroCapacity);
                Assert.Equal(busWaiting + metroWaiting, ops.TotalWaitingRiders);
                Assert.Equal(busOnboard + metroOnboard, ops.TotalOnboardRiders);

                if (busWaiting < prevBusWaiting && busOnboard > 0) busWaitingDecrementedOnBoard = true;
                if (metroWaiting < prevMetroWaiting && metroOnboard > 0) metroWaitingDecrementedOnBoard = true;

                peakBusWaiting = Math.Max(peakBusWaiting, busWaiting);
                peakMetroWaiting = Math.Max(peakMetroWaiting, metroWaiting);
                peakBusOnboard = Math.Max(peakBusOnboard, busOnboard);
                peakMetroOnboard = Math.Max(peakMetroOnboard, metroOnboard);
                peakVisibleWalkers = Math.Max(peakVisibleWalkers, visibleWalkers);

                prevBusWaiting = busWaiting;
                prevMetroWaiting = metroWaiting;
            }

            Assert.True(peakBusWaiting > 0, "Expected waiting passengers to accumulate at bus stops.");
            Assert.True(peakMetroWaiting > 0, "Expected waiting passengers to accumulate at metro stations.");
            Assert.True(peakVisibleWalkers > 0, "Expected visible waiting citizens at active transit stops.");
            Assert.True(peakBusOnboard > 0 && peakBusOnboard <= TransitOperationsV2.BusCapacity);
            Assert.True(peakMetroOnboard > 0 && peakMetroOnboard <= TransitOperationsV2.MetroCapacity);
            Assert.True(busWaitingDecrementedOnBoard, "Expected bus boarding to decrement waiting count.");
            Assert.True(metroWaitingDecrementedOnBoard, "Expected metro boarding to decrement waiting count.");

            // Verify bilingual HUD formatting in UiText.
            Assert.Contains("Chờ 12", UiText.TransitRouteSummary(TransitModeV2.Bus, 2, 40, 80, 12, 18));
            Assert.Contains("Trên xe 18", UiText.TransitRouteSummary(TransitModeV2.Bus, 2, 40, 80, 12, 18));
            Assert.Contains("Waiting 12", UiText.TransitRouteSummaryEnglish(TransitModeV2.Metro, 2, 40, 160, 12, 18));
            Assert.Contains("Onboard 18", UiText.TransitRouteSummaryEnglish(TransitModeV2.Metro, 2, 40, 160, 12, 18));
            Assert.Contains("12", UiText.TransitStopWaiting(12));
            Assert.Contains("Waiting: 12", UiText.TransitStopWaitingEnglish(12));
        }

        [Fact]
        public void AlightingRidersSpawnVisiblePedestriansAndIncrementRidershipRevenueAndDelivered()
        {
            var (city, signals, fleet, freight, walkers, ops, _, _, busRoute, _, _, metroRoute) =
                BuildTransitTestCity(residentsPerBuilding: 48);

            for (int i = 0; i < 1400; i++)
            {
                signals.Step(0.1f);
                walkers.Step(0.1f);
                fleet.Step(0.1f);
                city.Rails.StepTrains(0.1f);
                freight.Step(0.1f);
                ops.Step(0.1f);
            }

            int busDelivered = ops.Delivered(TransitModeV2.Bus);
            int metroDelivered = ops.Delivered(TransitModeV2.Metro);
            Assert.True(busDelivered > 0, "Expected bus riders to complete trips and alight.");
            Assert.True(metroDelivered > 0, "Expected metro riders to complete trips and alight.");
            Assert.True(ops.TotalAlightedPedestriansSpawned > 0, "Expected visible alighting pedestrians to spawn at destination stops.");

            Assert.True(city.Transit.TryGetRoute(busRoute.Value, out var busStats));
            Assert.Equal(busDelivered, busStats.LastRidership);
            Assert.Equal(busDelivered * TransitOperationsV2.FarePerRider(TransitModeV2.Bus), busStats.LastRevenue);

            Assert.True(city.Transit.TryGetRoute(metroRoute.Value, out var metroStats));
            Assert.Equal(metroDelivered, metroStats.LastRidership);
            Assert.Equal(metroDelivered * TransitOperationsV2.FarePerRider(TransitModeV2.Metro), metroStats.LastRevenue);
        }

        [Fact]
        public void SteadyStateTransitBoardingAndAlightingIsZeroAlloc()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var rail = new RailNetworkV2(512);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);

            var pA = new Vec3(20, 0, 90);
            var pB = new Vec3(220, 0, 90);
            var pC = new Vec3(220, 0, 290);
            var pD = new Vec3(20, 0, 290);
            var na = roads.AddNode(pA);
            var nb = roads.AddNode(pB);
            var nc = roads.AddNode(pC);
            var nd = roads.AddNode(pD);
            var edgeTop = roads.AddEdge(na, nb, CubicBezier3D.Line(pA, pB), RoadKind.Street);
            roads.AddEdge(nb, nc, CubicBezier3D.Line(pB, pC), RoadKind.Street);
            var edgeBot = roads.AddEdge(nc, nd, CubicBezier3D.Line(pC, pD), RoadKind.Street);
            roads.AddEdge(nd, na, CubicBezier3D.Line(pD, pA), RoadKind.Street);

            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(1, 1), Type = CellType.Residential, Model = BuildingModel.Default,
                Level = 2, Height = 6, Width = 10, Depth = 10, Position = new Vec3(120, 0, 76), ResidentCount = 60,
                Access = new RoadAccessPoint { EdgeId = edgeTop, Distance = 100, Side = -1, RoadPoint = new Vec3(120, 0, 90), OutwardNormal = new Vec3(0, 0, -1) },
                Footprint = Obb2D.FromAngle(new Vec2(120, 76), 5, 5, 0)
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(2, 1), Type = CellType.Commercial, Model = BuildingModel.Default,
                Level = 2, Height = 6, Width = 10, Depth = 10, Position = new Vec3(120, 0, 304), ResidentCount = 0,
                Access = new RoadAccessPoint { EdgeId = edgeBot, Distance = 100, Side = -1, RoadPoint = new Vec3(120, 0, 290), OutwardNormal = new Vec3(0, 0, 1) },
                Footprint = Obb2D.FromAngle(new Vec2(120, 304), 5, 5, 0)
            });

            var city = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic, rail, null, null, default);
            var stopA = city.Transit.FindOrAddStop(edgeTop, 100, 1, out _);
            var stopB = city.Transit.FindOrAddStop(edgeBot, 100, 1, out _);
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, new[] { stopA, stopB }, "Loop Bus", out _));

            var signals = new TrafficSignalSystemV2(roads, city.Lanes);
            var fleet = new VehicleSimulationV2(roads, city.Lanes, signals);
            var freight = new FreightLogisticsV2(buildings, city.Lanes, fleet, rail);
            var walkers = new CitizenSimulationV2(city.Lanes, signals);
            var ops = new TransitOperationsV2(city);
            ops.BindFleet(fleet, freight);
            ops.BindWalkers(walkers);

            void StepAll()
            {
                signals.Step(0.1f);
                walkers.Step(0.1f);
                fleet.Step(0.1f);
                freight.Step(0.1f);
                ops.Step(0.1f);
            }

            // Warm up pools, routes, stop queues, walker pool, and pathfinding buffers.
            for (int i = 0; i < 1600; i++) StepAll();
            int beforeDelivered = ops.Delivered(TransitModeV2.Bus);
            Assert.True(beforeDelivered > 0);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 600; i++) StepAll();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(0, allocated);
            Assert.True(ops.Delivered(TransitModeV2.Bus) > beforeDelivered,
                "Expected active bus boarding/alighting during the 0-alloc measurement window.");
        }
    }
}
