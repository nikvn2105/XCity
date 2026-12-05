using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2TransitSystemTests
    {
        private static SavedId Id(int index) => new SavedId(new EntityId(index, 1));

        [Fact]
        public void FiveServicesDeliverPassengersAndCargoAtTheSameTime()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            for (int x = 0; x < terrain.VertexResolution; x++)
            for (int z = 33; z < terrain.VertexResolution; z++)
                terrain.SetHeight(x * terrain.VertexResolution + z, -4);

            var roads = new RoadNetworkV2(512);
            var rail = new RailNetworkV2(512);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);
            var a = new Vec3(20, 0, 90);
            var b = new Vec3(420, 0, 90);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            RoadAccessPoint Access(float x, float direction = 1) => new RoadAccessPoint
            {
                EdgeId = edge, Distance = x - 20, Side = (sbyte)direction,
                RoadPoint = new Vec3(x, 0, 90), OutwardNormal = new Vec3(0, 0, direction)
            };
            int nextId = 1;
            SavedId Building(CellType type, BuildingModel model, float x, float z, int residents = 0)
            {
                var id = new EntityId(nextId++, 1);
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = id, Type = type, Model = model, Level = 1, Height = 4, Width = 10, Depth = 10,
                    Position = new Vec3(x, 0, z), Access = Access(x), ResidentCount = (ushort)residents,
                    Footprint = Obb2D.FromAngle(new Vec2(x, z), 5, 5, 0)
                });
                return new SavedId(id);
            }
            void Track(float z)
            {
                var from = new Vec3(105, 0, z);
                var to = new Vec3(305, 0, z);
                Assert.True(rail.AddEdge(rail.AddNode(from), rail.AddNode(to), CubicBezier3D.Line(from, to)).IsValid);
            }

            Track(61);
            Track(32);
            var metro = new[] { Building(CellType.CivicService, BuildingModel.MetroStation, 105, 61),
                Building(CellType.CivicService, BuildingModel.MetroStation, 305, 61) };
            var trains = new[] { Building(CellType.CivicService, BuildingModel.RailStation, 105, 32),
                Building(CellType.CivicService, BuildingModel.RailStation, 305, 32) };
            var ferry = new[] { Building(CellType.CivicService, BuildingModel.FerryTerminal, 105, 115),
                Building(CellType.CivicService, BuildingModel.FerryTerminal, 305, 115) };
            foreach (float x in new[] { 105, 305 })
            {
                Building(CellType.Residential, BuildingModel.Default, x, 79, 32);
                Building(CellType.Industrial, BuildingModel.Factory, x + 18, 68);
            }
            var economy = new CityEconomyV2(buildings);
            var city = new RestoredCityV2(economy, MapSpec.Classic, rail, null, null, default);
            var bus = new[] { city.Transit.FindOrAddStop(edge, 85, 1, out _),
                city.Transit.FindOrAddStop(edge, 285, 1, out _) };
            var stops = new[] { bus, metro, ferry, trains, trains };
            for (int i = 0; i < stops.Length; i++)
                Assert.True(city.Transit.TryCreateRoute((TransitModeV2)i, stops[i], "", out _));
            Assert.Equal(5, city.Transit.Routes.Count);

            var signals = new TrafficSignalSystemV2(roads, city.Lanes);
            var fleet = new VehicleSimulationV2(roads, city.Lanes, signals);
            var freight = new FreightLogisticsV2(buildings, city.Lanes, fleet, rail);
            var service = new TransitOperationsV2(city);
            service.BindFleet(fleet, freight);
            for (int i = 0; i < 700; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                rail.StepTrains(.1f);
                freight.Step(.1f);
                service.Step(.1f);
            }
            for (int i = 0; i < stops.Length; i++)
                Assert.True(service.Delivered((TransitModeV2)i) > 0, ((TransitModeV2)i).ToString());
            var sample = new CityDaySample
            {
                day = 1,
                busRiders = service.Delivered(TransitModeV2.Bus),
                metroRiders = service.Delivered(TransitModeV2.Metro),
                railRiders = service.Delivered(TransitModeV2.RailPassenger),
                ferryRiders = service.Delivered(TransitModeV2.Ferry)
            };
            Assert.Equal(sample.busRiders + sample.metroRiders + sample.railRiders + sample.ferryRiders, sample.PublicTransportRiders);
            Assert.Contains($"Phà {sample.ferryRiders:N0}", UiText.StatsPoint(sample, 5));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ADepotBusKeepsOneVehicleAndReturnsByTheEntrance(bool overnight)
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);
            var a = new Vec3(20, 0, 90);
            var b = new Vec3(420, 0, 90);
            var c = new Vec3(420, 0, 490);
            var d = new Vec3(20, 0, 490);
            var na = roads.AddNode(a);
            var nb = roads.AddNode(b);
            var nc = roads.AddNode(c);
            var nd = roads.AddNode(d);
            // A closed block, so the bus can turn round to reach its stops and its depot.
            var edge = roads.AddEdge(na, nb, CubicBezier3D.Line(a, b), RoadKind.Street);
            roads.AddEdge(nb, nc, CubicBezier3D.Line(b, c), RoadKind.Street);
            roads.AddEdge(nc, nd, CubicBezier3D.Line(c, d), RoadKind.Street);
            roads.AddEdge(nd, na, CubicBezier3D.Line(d, a), RoadKind.Street);
            Assert.True(buildings.TryPlaceManual(BuildingModel.BusDepot, new Vec2(330, 112), 0, 1, out var placed));
            Assert.True(buildings.TryGet(placed.BuildingId, out var depot));
            for (int i = 0; i < 2; i++)
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = new EntityId(900 + i, 1), Type = CellType.Residential, Model = BuildingModel.Default, Level = 1,
                    Height = 4, Width = 10, Depth = 10, Position = new Vec3(85 + 200 * i, 0, 70), ResidentCount = 40,
                    Access = new RoadAccessPoint { EdgeId = edge, Distance = 65 + 200 * i, Side = -1,
                        RoadPoint = new Vec3(85 + 200 * i, 0, 90), OutwardNormal = new Vec3(0, 0, -1) },
                    Footprint = Obb2D.FromAngle(new Vec2(85 + 200 * i, 70), 5, 5, 0)
                });
            var city = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic, new RailNetworkV2(512), null, null, default);
            var stops = new[] { city.Transit.FindOrAddStop(edge, 65, 1, out _), city.Transit.FindOrAddStop(edge, 265, 1, out _) };
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, stops, "", out var route));

            var signals = new TrafficSignalSystemV2(roads, city.Lanes);
            var fleet = new VehicleSimulationV2(roads, city.Lanes, signals);
            var service = new TransitOperationsV2(city);
            Assert.Equal(BusDepotStatus.Assigned, service.DepotStatus(city.Transit.Routes[0]));
            service.BindFleet(fleet, new FreightLogisticsV2(buildings, city.Lanes, fleet, city.Rails));
            float minute = 22 * 60 + 29;
            void Tick() { signals.Step(.1f); fleet.Step(.1f); service.Step(.1f, minute); }

            var exit = service.Gate(depot, true);
            var entrance = service.Gate(depot, false);
            Assert.InRange(System.Math.Abs(exit.Distance - entrance.Distance), 15, 16);
            EntityId bus = default;
            for (int i = 0; i < 50 && fleet.Count == 0; i++) Tick();
            Assert.Equal(1, fleet.Count);
            Assert.True(service.HasDepot(route.Value));
            Assert.Equal(1, service.DepotRoutes(depot.Id));
            bus = fleet.GetVehicle(0).Id;
            Assert.True(fleet.SampleVehiclePose(bus, out var start, out _, out _));
            Assert.Equal(a.X + exit.Distance, start.X, 1);
            Assert.True(depot.Footprint.ContainsPoint(new Vec2(start.X, start.Z)));
            for (int i = 0; i < 3000; i++)
            {
                Tick();
                Assert.Equal(1, fleet.Count);
                Assert.Equal(bus, fleet.GetVehicle(0).Id);
            }
            Assert.True(service.Delivered(TransitModeV2.Bus) > 0);

            if (overnight) minute++;
            else Assert.True(city.Transit.RemoveRoute(route));
            Vec3 last = default;
            for (int i = 0; i < 6000 && fleet.Count > 0; i++)
            {
                fleet.SampleVehiclePose(bus, out last, out _, out _);
                Tick();
            }
            Assert.Equal(0, fleet.Count);
            Assert.InRange(last.X, a.X + entrance.Distance - 3, a.X + entrance.Distance + 3);
            Assert.True(depot.Footprint.ContainsPoint(new Vec2(last.X, last.Z)));
            if (overnight)
            {
                for (int i = 0; i < 100; i++) Tick();
                Assert.Equal(0, fleet.Count);
                minute = 5 * 60;
                Tick();
                Assert.Equal(1, fleet.Count);
                return;
            }
            for (int i = 0; i < buildings.MaxVehicles(depot.Id) + 1; i++)
                Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, stops, "", out _));
            Tick();
            Assert.Equal(buildings.MaxVehicles(depot.Id), service.DepotRoutes(depot.Id));
            Assert.Equal(BusDepotStatus.Waiting, service.DepotStatus(city.Transit.Routes[city.Transit.Routes.Count - 1]));
            Assert.True(buildings.RemoveBuilding(depot.Id));
            Assert.False(buildings.TryGet(depot.Id, out _));
        }

        [Fact]
        public void TheGraphicsBudgetTrimsBackgroundTrafficFirstAndNeverEmergencyUnits()
        {
            Assert.Equal(new[] { 400, 700, 1000, 1400 },
                new[] { VehicleSimulationV2.BudgetForGraphics(0), VehicleSimulationV2.BudgetForGraphics(1),
                    VehicleSimulationV2.BudgetForGraphics(2), VehicleSimulationV2.BudgetForGraphics(3) });
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var a = new Vec3(20, 0, 90);
            var b = new Vec3(420, 0, 90);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var fleet = new VehicleSimulationV2(roads, lanes, new TrafficSignalSystemV2(roads, lanes)) { Budget = 20 };
            Assert.True(lanes.FindNearestLane(new Vec2(30, 90), RoadLaneAgents.Car, out var lane, out _));
            var route = new[] { lane };
            EntityId Spawn(VehicleRole role, int slot) => fleet.Spawn(role, route, 6 + slot * 14);

            int slot = 0;
            while (Spawn(VehicleRole.Car, slot).IsValid) slot++;
            Assert.Equal(18, fleet.Count);
            Assert.False(Spawn(VehicleRole.OutsideTraffic, slot).IsValid);
            Assert.True(Spawn(VehicleRole.Bus, slot++).IsValid);
            Assert.True(Spawn(VehicleRole.Freight, slot++).IsValid);
            Assert.False(Spawn(VehicleRole.Bus, slot).IsValid);
            Assert.True(Spawn(VehicleRole.Emergency, slot++).IsValid);
            Assert.Equal(21, fleet.Count);
        }

        [Fact]
        public void StopsAreReusedAndRoutesValidated()
        {
            var transit = new TransitSystemV2(null, null);
            var edge = new EntityId(3, 1);
            var a = transit.FindOrAddStop(edge, 10, 1, out bool created);
            Assert.True(created);
            var again = transit.FindOrAddStop(edge, 18, 1, out created);
            Assert.False(created);
            Assert.Equal(a.Index, again.Index);
            var b = transit.FindOrAddStop(edge, 60, -1, out created);
            Assert.True(created);
            Assert.Equal(2, transit.Stops.Count);

            Assert.False(transit.CanCreateRoute(TransitModeV2.Bus, new[] { a }));
            Assert.False(transit.CanCreateRoute(TransitModeV2.Bus, new[] { a, a }));
            Assert.False(transit.CanCreateRoute(TransitModeV2.Bus, new[] { a, Id(77) }));
            int version = transit.Version;
            Assert.True(transit.TryCreateRoute(TransitModeV2.Bus, new List<SavedId> { a, b }, "Tuyến buýt 1", out var route));
            Assert.True(transit.Version > version);
            Assert.Equal(1, transit.CountRoutes(TransitModeV2.Bus));
            Assert.True(transit.TryCreateRoute(TransitModeV2.Metro, new[] { Id(5), Id(6) }, "Tuyến metro 1", out _));
            Assert.True(transit.RemoveRoute(route));
            Assert.Equal(0, transit.CountRoutes(TransitModeV2.Bus));
            Assert.Single(transit.Routes);
        }

        [Fact]
        public void YardsAreCappedAndLengthenFreightTrains()
        {
            var transit = new TransitSystemV2(null, null);
            var station = new EntityId(9, 1);
            var port = new EntityId(10, 1);
            Assert.Equal(4, transit.FreightCars(station, port));
            for (int i = 0; i < TransitSystemV2.MaxYardsPerOwner; i++) Assert.True(transit.AddYard(station));
            Assert.False(transit.AddYard(station));
            Assert.True(transit.AddYard(port));
            Assert.Equal(12, transit.FreightCars(station, port));
            Assert.True(transit.RemoveYard(port));
            Assert.Equal(0, transit.YardCount(port));
        }

        [Fact]
        public void BuildingAndUndoingTransitRouteReconcilesBalanceAndCapitalSpending()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 5000);
            var stops = new[] { Id(1), Id(2) };
            int price = TransitSystemV2.RouteCost(TransitModeV2.Ferry, stops.Length);
            Assert.False(city.Economy.TryBuildTransitRoute(city.Transit, TransitModeV2.Metro, stops, "", out _));
            Assert.Empty(city.Transit.Routes);
            Assert.Equal(5000, city.Economy.Money);

            Assert.True(city.Economy.TryBuildTransitRoute(city.Transit, TransitModeV2.Ferry, stops, "Tuyến phà", out var undo));
            Assert.Single(city.Transit.Routes);
            Assert.Equal(5000 - price, city.Economy.Money);
            Assert.Equal(price, city.Economy.CumulativeCapex);
            Assert.True(undo());
            Assert.False(undo());
            Assert.Empty(city.Transit.Routes);
            Assert.Equal(5000, city.Economy.Money);
            Assert.Equal(0, city.Economy.CumulativeCapex);
        }

        [Fact]
        public void RoutesAndYardsSurviveSnapshotAndOldSavesLoad()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic);
            var stop = city.Transit.FindOrAddStop(new EntityId(1, 1), 5, 1, out _);
            var stop2 = city.Transit.FindOrAddStop(new EntityId(1, 1), 40, 1, out _);
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, new[] { stop, stop2 }, "Tuyến buýt 1", out _));
            Assert.True(city.Transit.AddYard(new EntityId(4, 1)));
            var snapshot = CitySnapshotV2.Capture(city);
            Assert.Equal(3, snapshot.FormatVersion);
            Assert.Single(snapshot.Yards);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Single(restored.Transit.Routes);
            Assert.Equal(2, restored.Transit.Stops.Count);
            Assert.Equal(1, restored.Transit.YardCount(new EntityId(4, 1)));

            snapshot.Yards = null;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var legacy));
            Assert.Empty(legacy.Transit.Yards);
        }

        [Fact]
        public void RouteCustomizationTargetVehiclesStatsAndSnapshotRoundTripWork()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);
            var a = new Vec3(20, 0, 90);
            var b = new Vec3(420, 0, 90);
            var c = new Vec3(420, 0, 490);
            var d = new Vec3(20, 0, 490);
            var na = roads.AddNode(a);
            var nb = roads.AddNode(b);
            var nc = roads.AddNode(c);
            var nd = roads.AddNode(d);
            var edge = roads.AddEdge(na, nb, CubicBezier3D.Line(a, b), RoadKind.Street);
            roads.AddEdge(nb, nc, CubicBezier3D.Line(b, c), RoadKind.Street);
            roads.AddEdge(nc, nd, CubicBezier3D.Line(c, d), RoadKind.Street);
            roads.AddEdge(nd, na, CubicBezier3D.Line(d, a), RoadKind.Street);
            Assert.True(buildings.TryPlaceManual(BuildingModel.BusDepot, new Vec2(330, 112), 0, 1, out var placed));
            var depotId = placed.BuildingId;
            for (int i = 0; i < 2; i++)
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = new EntityId(920 + i, 1), Type = CellType.Residential, Model = BuildingModel.Default, Level = 1,
                    Height = 4, Width = 10, Depth = 10, Position = new Vec3(85 + 200 * i, 0, 70), ResidentCount = 40,
                    Access = new RoadAccessPoint { EdgeId = edge, Distance = 65 + 200 * i, Side = -1,
                        RoadPoint = new Vec3(85 + 200 * i, 0, 90), OutwardNormal = new Vec3(0, 0, -1) },
                    Footprint = Obb2D.FromAngle(new Vec2(85 + 200 * i, 70), 5, 5, 0)
                });

            var economy = new CityEconomyV2(buildings);
            var city = new RestoredCityV2(economy, MapSpec.Classic, new RailNetworkV2(512), null, null, default);
            var stops = new[] { city.Transit.FindOrAddStop(edge, 65, 1, out _), city.Transit.FindOrAddStop(edge, 265, 1, out _) };
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, stops, "Tuyến 1", out var r1));
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, stops, "Tuyến 2", out var r2));

            // Default color index follows route order, TargetVehicles defaults to 0
            Assert.True(city.Transit.TryGetRoute(r1.Value, out var route1));
            Assert.True(city.Transit.TryGetRoute(r2.Value, out var route2));
            Assert.Equal(0, route1.ColorIndex);
            Assert.Equal(1, route2.ColorIndex);
            Assert.Equal(0, route1.TargetVehicles);

            // TrySetRouteColor & TrySetRouteVehicles increment Version and validate bounds
            int ver = city.Transit.Version;
            Assert.False(city.Transit.TrySetRouteColor(r1.Value, -1));
            Assert.False(city.Transit.TrySetRouteVehicles(r1.Value, -1));
            Assert.False(city.Transit.TrySetRouteVehicles(r1.Value, 13));
            Assert.Equal(ver, city.Transit.Version);

            Assert.True(city.Transit.TrySetRouteColor(r1.Value, 5));
            Assert.Equal(ver + 1, city.Transit.Version);
            Assert.True(city.Transit.TrySetRouteVehicles(r1.Value, 2));
            Assert.Equal(ver + 2, city.Transit.Version);

            // Remove second route so depot focuses on route 1 with TargetVehicles = 2
            Assert.True(city.Transit.RemoveRoute(r2));
            var signals = new TrafficSignalSystemV2(roads, city.Lanes);
            var fleet = new VehicleSimulationV2(roads, city.Lanes, signals);
            var service = new TransitOperationsV2(city);
            service.BindFleet(fleet, new FreightLogisticsV2(buildings, city.Lanes, fleet, city.Rails));
            for (int i = 0; i < 2500; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                service.Step(.1f);
            }
            int expectedCap = System.Math.Min(2, buildings.MaxVehicles(depotId));
            Assert.Equal(expectedCap, service.ActiveVehicles(r1.Value));
            Assert.True(city.Transit.TryGetRoute(r1.Value, out var updated));
            Assert.True(updated.LastRidership > 0);
            Assert.True(updated.LastRevenue > 0);

            // Snapshot round-trip preserves ColorIndex and TargetVehicles
            var snapshot = CitySnapshotV2.Capture(city);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.True(restored.Transit.TryGetRoute(r1.Value, out var loaded));
            Assert.Equal(5, loaded.ColorIndex);
            Assert.Equal(2, loaded.TargetVehicles);
        }

        [Fact]
        public void FreePublicTransitPolicySetsZeroFareAndBoostsRidershipBy25Percent()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var districts = new DistrictManagerV2(512);
            var dId = districts.CreateDistrict("Trung tâm", 0, new[]
            {
                new Vec2(40, 40), new Vec2(360, 40), new Vec2(360, 140), new Vec2(40, 140)
            }, (uint)CityPolicy.FreePublicTransit);
            Assert.True(dId.IsValid);

            var a = new Vec3(20, 0, 90);
            var b = new Vec3(420, 0, 90);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000, districts: districts);
            for (int i = 0; i < 2; i++)
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = new EntityId(950 + i, 1), Type = CellType.Residential, Model = BuildingModel.Default, Level = 1,
                    Height = 4, Width = 10, Depth = 10, Position = new Vec3(105 + 200 * i, 0, 75), ResidentCount = 24,
                    Access = new RoadAccessPoint { EdgeId = edge, Distance = 85 + 200 * i, Side = -1,
                        RoadPoint = new Vec3(105 + 200 * i, 0, 90), OutwardNormal = new Vec3(0, 0, -1) },
                    Footprint = Obb2D.FromAngle(new Vec2(105 + 200 * i, 75), 5, 5, 0)
                });

            var city = new RestoredCityV2(new CityEconomyV2(buildings, districts), MapSpec.Classic, new RailNetworkV2(512), null, null, default);
            var stops = new[] { city.Transit.FindOrAddStop(edge, 85, 1, out _), city.Transit.FindOrAddStop(edge, 285, 1, out _) };
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, stops, "Buýt miễn phí", out var routeId));

            var signals = new TrafficSignalSystemV2(roads, city.Lanes);
            var fleet = new VehicleSimulationV2(roads, city.Lanes, signals);
            var service = new TransitOperationsV2(city);
            service.BindFleet(fleet, new FreightLogisticsV2(buildings, city.Lanes, fleet, city.Rails));
            for (int i = 0; i < 600; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                service.Step(.1f);
            }
            Assert.True(city.Transit.TryGetRoute(routeId.Value, out var freeRoute));
            Assert.True(freeRoute.LastRidership >= 30); // 24 * 1.25 = 30 per leg
            Assert.Equal(0, freeRoute.LastRevenue);
        }
    }
}
