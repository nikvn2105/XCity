using System;
using System.Collections.Generic;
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
        public void BusModeShiftCreditsOneActiveRouteForAnEligibleCarDeparture()
        {
            var (city, signals, fleet, _, walkers, ops, stopA, stopB, busRoute, _, _, _) =
                BuildTransitTestCity(includeMetro: false);
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, new[] { stopA, stopB }, "Tuyến trùng", out var overlappingRoute));
            Assert.True(city.Transit.TryGetStop(stopA, out var stop));
            Assert.True(city.Lanes.TryFindBusStopLane(stop, out var lane, out _));
            var busLane = city.Lanes.EdgeLanes[lane.Index];
            var path = new List<LaneId>();
            foreach (var carLane in city.Lanes.EdgeLanes)
                if (carLane.EdgeId == busLane.EdgeId && carLane.Forward != busLane.Forward &&
                    (carLane.AllowedAgents & RoadLaneAgents.Car) != 0) path.Add(carLane.Id);
            Assert.Single(path);
            var origin = new Vec2(105, 76);
            var destination = new Vec2(305, 106);

            var trip = new TransitOperationsV2.BusTrip();
            Assert.False(ops.TryShiftCarTripToBus(origin, destination, path, trip));
            for (int i = 0; i < 1000 && ops.Delivered(TransitModeV2.Bus) == 0; i++)
            {
                signals.Step(.1f);
                walkers.Step(.1f);
                fleet.Step(.1f);
                ops.Step(.1f);
            }
            Assert.True(ops.Delivered(TransitModeV2.Bus) > 0);
            Assert.Equal(0, ops.RouteCarTripsShiftedToBus(busRoute.Value));
            ops.GetNonBusRoadDemand(out int hubs, out int riders);
            Assert.Equal(0, hubs);
            Assert.Equal(0, riders);
            Assert.False(ops.TryShiftCarTripToBus(origin, new Vec2(305, 290), path, trip));
            Assert.False(ops.TryShiftCarTripToBus(origin, new Vec2(110, 106), path, trip));
            Assert.False(ops.TryShiftCarTripToBus(origin, destination, new List<LaneId>(), trip));

            int priorDelivered = ops.Delivered(TransitModeV2.Bus);
            Assert.True(ops.TryShiftCarTripToBus(origin, destination, path, trip));
            Assert.True(trip.Pending);
            Assert.False(ops.TryShiftCarTripToBus(origin, destination, path, trip));
            Assert.Equal(0, ops.RouteCarTripsShiftedToBus(busRoute.Value));
            Assert.Equal(0, ops.RouteCarTripsShiftedToBus(overlappingRoute.Value));

            var trips = new TransitOperationsV2.BusTrip[20];
            for (int i = 0; i < trips.Length; i++) trips[i] = new TransitOperationsV2.BusTrip();
            int accepted = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < trips.Length; i++)
                if (ops.TryShiftCarTripToBus(origin, destination, path, trips[i])) accepted++;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, allocated);
            Assert.Equal(20, accepted);

            for (int i = 0; i < 1800 && ops.RouteCarTripsShiftedToBus(busRoute.Value) < 21; i++)
            {
                signals.Step(.1f);
                walkers.Step(.1f);
                fleet.Step(.1f);
                ops.Step(.1f);
                Assert.InRange(ops.RouteOnboardRiders(busRoute.Value), 0, TransitOperationsV2.BusCapacity);
            }
            Assert.False(trip.Pending);
            Assert.Equal(21, ops.RouteCarTripsShiftedToBus(busRoute.Value));
            Assert.Equal(0, ops.RouteCarTripsShiftedToBus(overlappingRoute.Value));
            Assert.True(ops.Delivered(TransitModeV2.Bus) - priorDelivered >= 21);

            ops.Step(.1f, clockMinutes: 23 * 60);
            Assert.False(ops.TryShiftCarTripToBus(origin, destination, path, trip));
            ops.Step(.1f);
            Assert.True(ops.TryShiftCarTripToBus(origin, destination, path, trip));
            Assert.True(city.Transit.RemoveRoute(busRoute));
            Assert.True(city.Transit.RemoveRoute(overlappingRoute));
            ops.Step(.1f);
            Assert.False(trip.Pending);
            Assert.False(ops.TryShiftCarTripToBus(origin, destination, path, trip));
            Assert.Equal(0, ops.RouteCarTripsShiftedToBus(busRoute.Value));
        }

        [Fact]
        public void ProfiledRiderKeepsTheSameDestinationThroughBusBoardingAndAlighting()
        {
            var (_, signals, fleet, _, walkers, ops, _, _, route, _, _, _) = BuildTransitTestCity(includeMetro: false);
            var origin = new Vec2(105, 76);
            var destination = new Vec2(305, 76);
            int start = walkers.FindNearestNode(origin);
            int goal = walkers.FindNearestNode(destination);
            Assert.NotEqual(start, goal);
            var profile = new ResidentTripV2(73, new EntityId(1, 1), new EntityId(6, 1), 7, ResidentTripPurposeV2.Work, false);
            TransitOperationsV2.BusTrip trip = null;
            for (int i = 0; i < 1800 && trip == null; i++)
            {
                Step();
                if (i % 10 == 0)
                    trip = ops.TryStartResidentBusTrip(profile, origin, destination, start, goal, 35, 2.8f);
            }
            Assert.NotNull(trip);
            var boardingWalker = trip.Walker;
            Assert.True(walkers.TryGetResidentTrip(boardingWalker, out var boarding));
            Assert.Equal(profile, boarding);
            Assert.Equal(35, walkers.GetArchetype(boardingWalker));

            bool onboard = false;
            for (int i = 0; i < 3600 && trip.Pending; i++)
            {
                Step();
                onboard |= trip.Pending && !trip.Walker.IsValid;
            }
            Assert.True(onboard);
            Assert.False(trip.Pending);
            Assert.False(walkers.IsAlive(boardingWalker));
            Assert.True(walkers.TryGetResidentTrip(trip.Walker, out var alighting));
            Assert.Equal(profile, alighting);
            Assert.Equal(35, walkers.GetArchetype(trip.Walker));
            Assert.Equal(0, ops.RouteCarTripsShiftedToBus(route.Value));
            Assert.Contains(walkers.Citizens, id => !walkers.TryGetResidentTrip(id, out _));
            for (int i = 0; i < 1900 && walkers.IsAlive(trip.Walker); i++) Step();
            Assert.False(walkers.IsAlive(trip.Walker));

            void Step()
            {
                signals.Step(.1f);
                walkers.Step(.1f);
                fleet.Step(.1f);
                ops.Step(.1f);
            }
        }

        [Fact]
        public void ShiftedBusPassengerStaysOnboardPastTheIntermediateStop()
        {
            var (city, signals, fleet, _, walkers, ops, stopA, stopB, oldRoute, _, _, _) =
                BuildTransitTestCity(includeMetro: false);
            Assert.True(city.Transit.RemoveRoute(oldRoute));
            Assert.True(city.Transit.TryGetStop(stopA, out var stop));
            var middle = city.Transit.FindOrAddStop(stop.EdgeId.Value, 185, 1, out _);
            Assert.True(city.Lanes.TryFindBusStopLane(stop, out var lane, out _));
            bool forward = city.Lanes.EdgeLanes[lane.Index].Forward;
            var stops = forward ? new[] { stopA, middle, stopB } : new[] { stopB, middle, stopA };
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, stops, "Ba trạm", out var route));
            Assert.True(city.Transit.TrySetRouteLoop(route.Value, true));
            var origin = new Vec2(forward ? 105 : 305, 76);
            var destination = new Vec2(forward ? 305 : 105, 106);
            var path = new List<LaneId> { lane };
            var trip = new TransitOperationsV2.BusTrip();

            // Establish service on both legs before asking for the complete trip.
            for (int i = 0; i < 1800 && ops.ServiceStopIndex(route.Value, 0) != 2; i++)
                Step();
            Assert.Equal(2, ops.ServiceStopIndex(route.Value, 0));
            Assert.True(ops.TryShiftCarTripToBus(origin, destination, path, trip));
            bool passedMiddle = false;
            for (int i = 0; i < 1800 && trip.Pending; i++)
            {
                Step();
                if (ops.ServiceStopIndex(route.Value, 0) != 1) continue;
                passedMiddle = true;
                Assert.Equal(0, ops.RouteCarTripsShiftedToBus(route.Value));
            }
            Assert.True(passedMiddle);
            Assert.False(trip.Pending);
            Assert.Equal(1, ops.RouteCarTripsShiftedToBus(route.Value));
            Assert.Equal(2, ops.ServiceStopIndex(route.Value, 0));

            void Step()
            {
                signals.Step(.1f);
                walkers.Step(.1f);
                fleet.Step(.1f);
                ops.Step(.1f);
            }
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
        public void TransitRidersWalkContinuouslyIntoQueueOntoVehicleAndOffIt()
        {
            var (city, signals, fleet, freight, walkers, ops, _, _, _, _, _, _) =
                BuildTransitTestCity(residentsPerBuilding: 80);
            const float dt = 0.1f;
            // Fastest walker is 3.2 m/s; anything beyond one step of that plus slack is a teleport.
            const float maxStep = 3.2f * dt + 0.05f;
            var last = new System.Collections.Generic.Dictionary<EntityId, Vec3>();
            var seen = new System.Collections.Generic.Dictionary<EntityId, Vec3>();
            int tracked = 0;
            float worst = 0f;
            EntityId worstId = default;

            for (int i = 0; i < 1400; i++)
            {
                signals.Step(dt);
                walkers.Step(dt);
                fleet.Step(dt);
                city.Rails.StepTrains(dt);
                freight.Step(dt);
                ops.Step(dt);

                seen.Clear();
                foreach (var id in walkers.Citizens)
                {
                    if (!walkers.SampleCitizenPose(id, out var pos, out var forward, out _)) continue;
                    Assert.True(float.IsFinite(pos.X + pos.Y + pos.Z));
                    Assert.InRange(forward.Length, 0.99f, 1.01f);
                    seen[id] = pos;
                    if (last.TryGetValue(id, out var prev))
                    {
                        tracked++;
                        float step = (pos - prev).Length;
                        if (step > worst) { worst = step; worstId = id; }
                    }
                }
                (last, seen) = (seen, last);
            }

            Assert.True(tracked > 1000, "Expected transit and roaming walkers to be sampled across frames.");
            Assert.True(ops.TotalAlightedPedestriansSpawned > 0);
            Assert.True(worst <= maxStep, $"Walker {worstId} jumped {worst:0.00} m in one {dt}s step.");
        }

        [Fact]
        public void ResidentAtEndOfStopRouteWaitsUntilReservationExpires()
        {
            var (_, signals, _, _, walkers, ops, _, _, _, _, _, _) = BuildTransitTestCity(includeMetro: false);
            int node = walkers.FindNearestNode(new Vec2(200, 80));
            var profile = new ResidentTripV2(73, new EntityId(1, 1), new EntityId(6, 1), 7, ResidentTripPurposeV2.Work, false);
            var point = signals.Graph.Sidewalks.Nodes[node].Position;
            var slot = point + new Vec3(4, 0, 0);
            var rider = walkers.SpawnToTransitStop(node, node, new EntityId(99, 1), slot, new Vec3(0, 0, 1), 35, 2f, profile);
            walkers.Step(.5f);
            Assert.True(walkers.IsAlive(rider));
            Assert.False(walkers.IsWaitingAtStop(rider));
            walkers.Step(2f);
            walkers.Step(1f);
            Assert.True(walkers.IsWaitingAtStop(rider));
            var bus = new TransitOperationsV2.BusTrip { Pending = true, Walker = rider, Walkers = walkers, WaitingUntil = 0 };
            ops.ExpireResidentWait(bus);
            Assert.False(bus.Pending);
            Assert.False(walkers.IsAlive(rider));
        }

        [Fact]
        public void ResidentAlightingAtGoalFinishesDelayedWalkFromDoor()
        {
            var (_, signals, _, _, walkers, _, _, _, _, _, _, _) = BuildTransitTestCity(includeMetro: false);
            int node = walkers.FindNearestNode(new Vec2(200, 80));
            var profile = new ResidentTripV2(73, new EntityId(1, 1), new EntityId(6, 1), 7, ResidentTripPurposeV2.Work, false);
            var door = signals.Graph.Sidewalks.Nodes[node].Position + new Vec3(4, 0, 0);
            var alighting = walkers.SpawnAlightingWalker(node, 35, 2f, 30f, door, true, 1f, profile, node);
            walkers.Step(.5f);
            Assert.True(walkers.IsAlive(alighting));
            Assert.False(walkers.SampleCitizenPose(alighting, out _, out _, out _));
            walkers.Step(.5f);
            Assert.True(walkers.SampleCitizenPose(alighting, out _, out _, out _));
            walkers.Step(2f);
            walkers.Step(.1f);
            Assert.False(walkers.IsAlive(alighting));
        }

        [Fact]
        public void RiderWalksIntoFarQueueSlotThenToDoorAndOutOfAnotherDoorWithoutJumps()
        {
            var (_, signals, _, _, walkers, _, _, _, _, _, _, _) = BuildTransitTestCity(includeMetro: false);
            signals.Step(0.1f);
            int node = walkers.FindNearestNode(new Vec2(200, 80));
            Assert.True(node >= 0);
            Assert.True(walkers.SampleCitizenPose(walkers.SpawnAlightingWalker(node, 0, 2f, 30f, default, false, 0f), out var nodePos, out _, out _));
            var facing = new Vec3(0, 0, 1);
            var slot = nodePos + new Vec3(6f, 0f, 0f);
            const float dt = 0.1f, maxStep = 2f * dt + 0.01f;

            var rider = walkers.SpawnToTransitStop(node, node, new EntityId(99, 1), slot, facing, 3, 2f);
            Assert.True(rider.IsValid);
            Assert.False(walkers.IsWaitingAtStop(rider));
            Assert.Equal(0f, walkers.WalkingSpeed(rider));
            Assert.True(walkers.SampleCitizenPose(rider, out var prev, out _, out _));
            Assert.True((prev - nodePos).Length < 0.01f, "Rider must appear on the sidewalk node, not at the slot.");
            Vec3 lastForward = default;
            for (int i = 0; i < 60 && !walkers.IsWaitingAtStop(rider); i++)
            {
                walkers.Step(dt);
                Assert.True(walkers.SampleCitizenPose(rider, out var pos, out lastForward, out _));
                Assert.True((pos - prev).Length <= maxStep, $"Approach jumped {(pos - prev).Length:0.00} m");
                if (i == 0) Assert.Equal(2f, walkers.WalkingSpeed(rider));
                prev = pos;
            }
            Assert.True(walkers.IsWaitingAtStop(rider));
            Assert.Equal(0f, walkers.WalkingSpeed(rider));
            Assert.True((prev - slot).Length < 0.05f);
            Assert.True(Vec3.Dot(lastForward, facing) > 0.99f, "Rider should end facing the street.");

            var door = slot + new Vec3(2f, 0f, 1.5f);
            Assert.True(walkers.BeginBoarding(rider, door));
            bool removed = false;
            for (int i = 0; i < 40; i++)
            {
                walkers.Step(dt);
                if (!walkers.SampleCitizenPose(rider, out var pos, out _, out _)) { removed = true; break; }
                Assert.True((pos - prev).Length <= maxStep, $"Boarding jumped {(pos - prev).Length:0.00} m");
                prev = pos;
            }
            Assert.True(removed, "Boarded rider should vanish once at the door.");
            Assert.True((prev - door).Length <= maxStep + 0.05f, "Rider must reach the door before vanishing.");

            var exitDoor = nodePos + new Vec3(-5f, 0f, 1f);
            var leaver = walkers.SpawnAlightingWalker(node, 4, 2f, 30f, exitDoor, true, 0.3f);
            Assert.True(leaver.IsValid);
            Assert.False(walkers.SampleCitizenPose(leaver, out _, out _, out _), "Hidden until it steps off.");
            walkers.Step(dt); walkers.Step(dt); walkers.Step(dt); walkers.Step(dt);
            Assert.True(walkers.SampleCitizenPose(leaver, out prev, out _, out _));
            Assert.True((prev - exitDoor).Length <= maxStep, "Alighting rider must appear at the door.");
            for (int i = 0; i < 60; i++)
            {
                walkers.Step(dt);
                if (!walkers.SampleCitizenPose(leaver, out var pos, out _, out _)) break;
                Assert.True((pos - prev).Length <= maxStep, $"Alighting jumped {(pos - prev).Length:0.00} m");
                prev = pos;
            }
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
