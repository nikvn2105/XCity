using System;
using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class V2VehicleFleetVariantTests
    {
        [Fact]
        public void EveryVehicleModelKindHasValidOneToOneDimensionsAndPreservesLegacyEnumIndices()
        {
            Assert.Equal(0, (int)VehicleModelKind.Scooter);
            Assert.Equal(13, (int)VehicleModelKind.ContainerSemi);
            Assert.Equal(25, (int)VehicleModelKind.Hearse);
            Assert.Equal(26, (int)VehicleModelKind.Bicycle);
            Assert.Equal(27, (int)VehicleModelKind.IntercityCoach);
            Assert.Equal(28, (int)VehicleModelKind.ConcreteMixer);
            Assert.Equal(29, (int)VehicleModelKind.MaintenanceTruck);
            Assert.Equal(30, (int)VehicleModelKind.ElectricBus);

            foreach (VehicleModelKind kind in Enum.GetValues(typeof(VehicleModelKind)))
            {
                VehicleDimensions dim = VehicleScaleCatalog.Get(kind);
                Assert.True(dim.Length > 0f && dim.Width > 0f && dim.Height > 0f,
                    $"{kind} must have positive 1:1 dimensions.");
                Assert.True(dim.Width < VehicleScaleCatalog.StandardLaneWidth,
                    $"{kind} width {dim.Width}m must fit inside {VehicleScaleCatalog.StandardLaneWidth}m lane.");
                Assert.True(dim.Width <= 2.55f,
                    $"{kind} width {dim.Width}m exceeds 2.55m legal road width.");
            }
        }

        [Fact]
        public void FreightVariantRoundTripAndBoundsSafety()
        {
            Assert.Equal(VehicleModelKind.BoxTruck, VehicleScaleCatalog.ResolveFreightKind(0));
            Assert.Equal(VehicleModelKind.ContainerSemi, VehicleScaleCatalog.ResolveFreightKind(1));
            Assert.False(VehicleScaleCatalog.IsEmptyContainerVariant(1));
            Assert.Equal(0, VehicleScaleCatalog.ContainerTractorIndex(1));

            VehicleModelKind[] rigids =
            {
                VehicleModelKind.BoxTruck,
                VehicleModelKind.DeliveryVan,
                VehicleModelKind.DumpTruck,
                VehicleModelKind.ConcreteMixer,
                VehicleModelKind.TankerSemi,
                VehicleModelKind.Pickup,
                VehicleModelKind.MaintenanceTruck
            };
            for (int i = 0; i < rigids.Length; i++)
            {
                byte variant = VehicleScaleCatalog.FreightVariant(rigids[i]);
                Assert.Equal(rigids[i], VehicleScaleCatalog.ResolveFreightKind(variant));
                Assert.Equal(VehicleScaleCatalog.Get(rigids[i]).Length,
                    VehicleSimulationV2.VehicleLength(VehicleRole.Freight, variant), 3);
            }

            for (int tractor = 0; tractor < 3; tractor++)
            {
                byte loaded = VehicleScaleCatalog.FreightVariant(VehicleModelKind.ContainerSemi, tractor, loaded: true);
                byte empty = VehicleScaleCatalog.FreightVariant(VehicleModelKind.ContainerSemi, tractor, loaded: false);
                Assert.Equal(VehicleModelKind.ContainerSemi, VehicleScaleCatalog.ResolveFreightKind(loaded));
                Assert.Equal(VehicleModelKind.ContainerSemi, VehicleScaleCatalog.ResolveFreightKind(empty));
                Assert.False(VehicleScaleCatalog.IsEmptyContainerVariant(loaded));
                Assert.True(VehicleScaleCatalog.IsEmptyContainerVariant(empty));
                Assert.Equal(tractor, VehicleScaleCatalog.ContainerTractorIndex(loaded));
                Assert.Equal(tractor, VehicleScaleCatalog.ContainerTractorIndex(empty));
            }

            for (int raw = 0; raw <= byte.MaxValue; raw++)
            {
                byte v = (byte)raw;
                VehicleModelKind kind = VehicleScaleCatalog.ResolveFreightKind(v);
                float len = VehicleSimulationV2.VehicleLength(VehicleRole.Freight, v);
                Assert.Equal(VehicleScaleCatalog.Get(kind).Length, len, 3);
                Assert.False(string.IsNullOrWhiteSpace(UiText.FollowVehicleLabel(VehicleRole.Freight, v)));
            }
        }

        [Fact]
        public void BusAndOutsideVariantMappingAndBoundsSafety()
        {
            Assert.Equal(VehicleModelKind.Bus, VehicleScaleCatalog.ResolveBusKind(0));
            Assert.False(VehicleScaleCatalog.IsSchoolBusVariant(0));
            Assert.True(VehicleScaleCatalog.IsSchoolBusVariant(VehicleScaleCatalog.BusVariantSchool));
            Assert.Equal(VehicleModelKind.Bus, VehicleScaleCatalog.ResolveBusKind(VehicleScaleCatalog.BusVariantSchool));

            for (int color = 0; color < 16; color++)
            {
                byte ev = VehicleScaleCatalog.ElectricBusVariant(color);
                Assert.Equal(VehicleModelKind.ElectricBus, VehicleScaleCatalog.ResolveBusKind(ev));
                Assert.Equal(color, VehicleScaleCatalog.ElectricBusTintIndex(ev));
                Assert.Equal(VehicleScaleCatalog.Get(VehicleModelKind.ElectricBus).Length,
                    VehicleSimulationV2.VehicleLength(VehicleRole.Bus, ev), 3);
            }

            Assert.Equal(VehicleModelKind.IntercityCoach,
                VehicleScaleCatalog.ResolveOutsideKind(VehicleScaleCatalog.OutsideCoachVariant));
            Assert.Equal(12.20f,
                VehicleSimulationV2.VehicleLength(VehicleRole.OutsideTraffic, VehicleScaleCatalog.OutsideCoachVariant), 3);
            for (byte v = 0; v < 8; v++)
            {
                Assert.Equal(VehicleModelKind.Sedan, VehicleScaleCatalog.ResolveOutsideKind(v));
                Assert.Equal(4.60f, VehicleSimulationV2.VehicleLength(VehicleRole.OutsideTraffic, v), 3);
            }

            for (int raw = 0; raw <= byte.MaxValue; raw++)
            {
                byte v = (byte)raw;
                Assert.True(VehicleSimulationV2.VehicleLength(VehicleRole.Bus, v) > 0f);
                Assert.True(VehicleSimulationV2.VehicleLength(VehicleRole.OutsideTraffic, v) > 0f);
                Assert.True(VehicleSimulationV2.VehicleLength(VehicleRole.Car, v) > 0f);
                Assert.False(string.IsNullOrWhiteSpace(UiText.FollowVehicleLabel(VehicleRole.Bus, v)));
                Assert.False(string.IsNullOrWhiteSpace(UiText.FollowVehicleLabel(VehicleRole.OutsideTraffic, v)));
                Assert.False(string.IsNullOrWhiteSpace(UiText.FollowVehicleLabel(VehicleRole.Car, v)));
            }
        }

        [Fact]
        public void BicycleSimulatesAsNarrowSlowerTwoWheelerOnSharedLane()
        {
            Assert.True(VehicleScaleCatalog.IsResidentBicycleVariant((byte)VehicleScaleCatalog.ResidentBicycleSlot));
            Assert.True(VehicleScaleCatalog.IsResidentScooterVariant((byte)VehicleScaleCatalog.ResidentBicycleSlot));
            Assert.Equal(VehicleModelKind.Bicycle,
                VehicleScaleCatalog.ResolveResidentVehicleKind((byte)VehicleScaleCatalog.ResidentBicycleSlot));

            var network = new RoadNetworkV2(512f);
            var a = network.AddNode(new Vec3(40, 0, 120));
            var b = network.AddNode(new Vec3(360, 0, 120));
            network.AddEdge(a, b, CubicBezier3D.Line(new Vec3(40, 0, 120), new Vec3(360, 0, 120)), RoadKind.Street);

            var graph = new LaneGraph();
            graph.Build(network);
            var signals = new TrafficSignalSystemV2(network, graph);
            var sim = new VehicleSimulationV2(network, graph, signals);

            EdgeLane forwardLane = null, returnLane = null;
            for (int i = 0; i < graph.EdgeLanes.Count; i++)
            {
                var l = graph.EdgeLanes[i];
                if (l.Forward && forwardLane == null) forwardLane = l;
                if (!l.Forward && returnLane == null) returnLane = l;
            }
            Assert.NotNull(forwardLane);
            Assert.NotNull(returnLane);

            var bikeId = sim.Spawn(VehicleRole.Car, new[] { forwardLane.Id }, 10f, (byte)VehicleScaleCatalog.ResidentBicycleSlot, 280f);
            var scooterId = sim.Spawn(VehicleRole.Car, new[] { returnLane.Id }, 10f, (byte)VehicleScaleCatalog.ResidentScooterVariantStart, 280f);
            Assert.True(bikeId.IsValid && scooterId.IsValid);

            for (int i = 0; i < 40; i++)
            {
                signals.Step(0.1f);
                sim.Step(0.1f);
            }

            Assert.True(sim.TryGetVehicle(bikeId, out var bike));
            Assert.True(sim.TryGetVehicle(scooterId, out var scooter));
            Assert.Equal(1.75f, bike.Length, 3);
            Assert.Equal(2.00f, scooter.Length, 3);
            Assert.True(bike.Travelled > 5f && bike.Travelled < scooter.Travelled * 0.55f,
                $"Bicycle travelled {bike.Travelled:F2}m should be much slower than scooter {scooter.Travelled:F2}m.");
        }

        [Fact]
        public void LogisticsDispatchesContextualFreightAndFlipsEmptyReturnContainer()
        {
            var map = new ContinuousHeightmap(129, 4f);
            var roads = new RoadNetworkV2(512f);
            var start = roads.AddNode(new Vec3(20, 0, 90));
            var mid = roads.AddNode(new Vec3(220, 0, 90));
            var end = roads.AddNode(new Vec3(460, 0, 90), isMapGate: true);
            roads.AddEdge(start, mid, CubicBezier3D.Line(new Vec3(20, 0, 90), new Vec3(220, 0, 90)), RoadKind.Street);
            roads.AddEdge(mid, end, CubicBezier3D.Line(new Vec3(220, 0, 90), new Vec3(460, 0, 90)), RoadKind.Street);

            var buildings = new BuildingManagerV2(roads, map, 2000000);
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(360, 105), 0, 1, out var stCmd));
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnSupermarket, new Vec2(280, 105), 0, 1, out var marketCmd));

            EntityId containerFactory = default, tankerFactory = default;
            for (int k = 0; k < 4; k++)
            {
                Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(60 + k * 42, 105), 0, 1, out var facCmd));
                if ((facCmd.BuildingId.Index & 3) == 0 && !tankerFactory.IsValid) tankerFactory = facCmd.BuildingId;
                if ((facCmd.BuildingId.Index & 3) != 0 && !containerFactory.IsValid) containerFactory = facCmd.BuildingId;
            }
            Assert.True(containerFactory.IsValid && tankerFactory.IsValid);
            Assert.True(buildings.TryGet(stCmd.BuildingId, out var station));
            buildings.GetSimulationRef(stCmd.BuildingId).FreightStation = true;

            // Also place farm chain for FarmLogisticsV2 BoxTruck / Pickup check.
            Assert.True(buildings.TryPlaceManual(BuildingModel.RiceFarm, new Vec2(80, 75), 0, 1, out var farmCmd));
            Assert.True(buildings.TryPlaceManual(BuildingModel.FarmWarehouse, new Vec2(160, 75), 0, 1, out var whCmd));
            Assert.True(buildings.TryPlaceManual(BuildingModel.RiceMill, new Vec2(240, 75), 0, 1, out var millCmd));
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnWholesaleMarket, new Vec2(330, 75), 0, 1, out var wholesaleCmd));

            var graph = new LaneGraph();
            graph.Build(roads, map);
            var signals = new TrafficSignalSystemV2(roads, graph);
            var fleet = new VehicleSimulationV2(roads, graph, signals);
            var rail = new RailNetworkV2(512f);
            var rStart = rail.AddNode(new Vec3(360, 0, 130));
            var rExit = rail.AddNode(new Vec3(512, 0, 130));
            rail.AddEdge(rStart, rExit, CubicBezier3D.Line(new Vec3(360, 0, 130), new Vec3(512, 0, 130)));
            var freight = new FreightLogisticsV2(buildings, graph, fleet, rail);
            var farmLog = new FarmLogisticsV2(buildings, graph, fleet);

            var exportContainer = freight.Ship(containerFactory,
                new RailStationAccess { BuildingId = station.Id, RailNodeId = rStart, Road = station.Access }, rExit, 18);
            var exportTanker = freight.Ship(tankerFactory,
                new RailStationAccess { BuildingId = station.Id, RailNodeId = rStart, Road = station.Access }, rExit, 18);
            var commercialDrop = freight.DeliverToCommercial(containerFactory, marketCmd.BuildingId, 12);
            var farmDrop = farmLog.Ship(farmCmd.BuildingId, whCmd.BuildingId, millCmd.BuildingId, wholesaleCmd.BuildingId, 10);
            Assert.NotNull(exportContainer);
            Assert.NotNull(exportTanker);
            Assert.NotNull(commercialDrop);
            Assert.NotNull(farmDrop);

            bool sawLoadedOutbound = false;
            bool sawEmptyReturn = false;
            bool sawTanker = false;
            bool sawCommercialRigid = false;
            bool sawFarmTruckOrPickup = false;

            for (int step = 0; step < 2600 && (freight.Active.Count > 0 || farmLog.PendingCount > 0); step++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                rail.StepTrains(0.1f);
                freight.Step(0.1f);
                farmLog.Step(0.1f);

                for (int v = 0; v < fleet.Count; v++)
                {
                    var agent = fleet.GetVehicle(v);
                    if (agent.Role != VehicleRole.Freight) continue;
                    var kind = VehicleScaleCatalog.ResolveFreightKind(agent.VisualVariant);
                    if (kind == VehicleModelKind.ContainerSemi)
                    {
                        if (VehicleScaleCatalog.IsEmptyContainerVariant(agent.VisualVariant)) sawEmptyReturn = true;
                        else sawLoadedOutbound = true;
                    }
                    else if (kind == VehicleModelKind.TankerSemi) sawTanker = true;
                    else if (kind == VehicleModelKind.DeliveryVan || kind == VehicleModelKind.BoxTruck) sawCommercialRigid = true;
                    if (agent.Id == farmDrop.Truck && (kind == VehicleModelKind.BoxTruck || kind == VehicleModelKind.Pickup))
                        sawFarmTruckOrPickup = true;
                }
            }

            Assert.True(sawLoadedOutbound, "Container export must depart loaded.");
            Assert.True(sawEmptyReturn, "Container export must return empty after unloading.");
            Assert.True(sawTanker, "Industrial/fuel export must dispatch TankerSemi.");
            Assert.True(sawCommercialRigid, "Commercial drop must dispatch DeliveryVan or BoxTruck.");
            Assert.True(sawFarmTruckOrPickup, "Farm logistics must dispatch BoxTruck or Pickup.");
        }

        [Fact]
        public void SchoolBusSpawnsDuringRushHoursNearSchoolsAndStaysIdleAtMidday()
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 2f);
            var roads = new RoadNetworkV2(512f, 16f);
            var gate = roads.AddNode(new Vec3(40, 2, 120), isMapGate: true);
            var mid = roads.AddNode(new Vec3(180, 2, 120));
            var exit = roads.AddNode(new Vec3(360, 2, 120), isMapGate: true);
            roads.AddEdge(gate, mid, CubicBezier3D.Line(new Vec3(40, 2, 120), new Vec3(180, 2, 120)), RoadKind.Street);
            roads.AddEdge(mid, exit, CubicBezier3D.Line(new Vec3(180, 2, 120), new Vec3(360, 2, 120)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, terrain);
            zones.SyncWithRoadNetwork();
            var buildings = new BuildingManagerV2(roads, terrain, 200000, zones);
            Assert.True(buildings.TryPlaceManual(BuildingModel.PrimarySchool, new Vec2(220, 140), 0, 1, out _));

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 8) { TimeOfDayHours = 12f };

            // Midday and QuietNight must not spawn school buses.
            for (int i = 0; i < 150; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
                Assert.Equal(0, traffic.SchoolBusCount);
            }
            traffic.TimeOfDayHours = 2f;
            for (int i = 0; i < 100; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
                Assert.Equal(0, traffic.SchoolBusCount);
            }

            // Morning rush spawns a school bus without affecting construction vehicle count.
            traffic.TimeOfDayHours = 8f;
            bool sawMorningBus = false;
            for (int i = 0; i < 200; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
                Assert.InRange(traffic.SchoolBusCount, 0, 1);
                if (traffic.SchoolBusCount > 0) sawMorningBus = true;
            }
            Assert.True(sawMorningBus, "School bus should spawn during MorningRush near PrimarySchool.");
            Assert.Equal(0, traffic.ConstructionVehicleCount);

            // Let morning bus finish and depart, then confirm EveningRush also spawns a school bus.
            traffic.TimeOfDayHours = 18f;
            for (int i = 0; i < 450 && traffic.SchoolBusCount > 0; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
            }
            bool sawEveningBus = false;
            for (int i = 0; i < 250; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
                Assert.InRange(traffic.SchoolBusCount, 0, 1);
                if (traffic.SchoolBusCount > 0)
                {
                    sawEveningBus = true;
                    break;
                }
            }
            Assert.True(sawEveningBus, "School bus should spawn during EveningRush near PrimarySchool.");

            bool foundAgent = false;
            for (int i = 0; i < fleet.Count; i++)
            {
                var v = fleet.GetVehicle(i);
                if (v.Role == VehicleRole.Bus && VehicleScaleCatalog.IsSchoolBusVariant(v.VisualVariant))
                    foundAgent = true;
            }
            Assert.True(foundAgent);
        }

        [Fact]
        public void TransitOperationsMixesRouteBusAndRouteTintedElectricBus()
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            var roads = new RoadNetworkV2(512f);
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
            Assert.True(buildings.TryPlaceManual(BuildingModel.BusDepot, new Vec2(330, 112), 0, 1, out _));

            var city = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic, new RailNetworkV2(512), null, null, default);
            var stops = new[]
            {
                city.Transit.FindOrAddStop(edge, 65, 1, out _),
                city.Transit.FindOrAddStop(edge, 265, 1, out _)
            };
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, stops, "", out var routeId));
            Assert.True(city.Transit.TrySetRouteColor(routeId.Value, 5));
            Assert.True(city.Transit.TrySetRouteVehicles(routeId.Value, 2));

            var signals = new TrafficSignalSystemV2(roads, city.Lanes);
            var fleet = new VehicleSimulationV2(roads, city.Lanes, signals);
            var service = new TransitOperationsV2(city);
            service.BindFleet(fleet, new FreightLogisticsV2(buildings, city.Lanes, fleet, city.Rails));

            for (int i = 0; i < 120 && fleet.Count < 2; i++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                service.Step(0.1f, 10 * 60f);
            }

            Assert.Equal(2, fleet.Count);
            bool sawRouteBus = false, sawElectricBus = false;
            for (int i = 0; i < fleet.Count; i++)
            {
                var v = fleet.GetVehicle(i);
                Assert.Equal(VehicleRole.Bus, v.Role);
                if (VehicleScaleCatalog.ResolveBusKind(v.VisualVariant) == VehicleModelKind.ElectricBus)
                {
                    sawElectricBus = true;
                    Assert.Equal(5, VehicleScaleCatalog.ElectricBusTintIndex(v.VisualVariant));
                }
                else
                {
                    sawRouteBus = true;
                }
            }
            Assert.True(sawRouteBus && sawElectricBus, "Expected mix of classic RouteBus and ElectricBus on multi-bus route.");
        }
    }
}
